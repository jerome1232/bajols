using System.Buffers.Binary;
using System.Numerics;

namespace Bajols.GroundStation;

/// <summary>
/// Stages the Mega USB calibration locally. Command builds the save request.
/// The firmware confirms persistence separately after EEPROM readback.
/// </summary>
internal sealed partial class ImuCalibration
{
    // V4 adds magnetic axis mapping after the 18 legacy calibration words.
    private readonly short[] values = new short[19];
    public const int PayloadBytes = 38;
    public int WireBytes { get; private set; } = PayloadBytes;
    public int MagneticAxes => values[18];
    public bool Reverse => values[16] == 1;
    public int BowOffset => values[17];

    public void Align(bool reverse, int offset)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(offset, 360);
        values[16] = (short)(reverse ? 1 : 0);
        values[17] = (short)offset;
    }

    public double CorrectHeading(double degrees) =>
        ((Reverse ? -degrees : degrees) + BowOffset + 360) % 360;

    public Vector3 HullField(Vector3 field) =>
        Vector3.Transform(MapField(field - new Vector3(values[9], values[10], values[11]), MagneticAxes), Mount);

    // Mirror the onboard tilt compensation using the current gravity sample
    // and staged corrections. USB calibration samples are in mg and 0.1 µT.
    public double? MagneticHeading(Vector3 accel, Vector3 field)
    {
        Vector3 gravity = HullAcceleration(accel);
        if (Math.Abs(gravity.Length() - 1000) > 120)
        {
            return null;
        }
        Vector3 up = Vector3.Normalize(gravity);
        Vector3 mag = HullField(field);
        float forward = mag.X - up.X * Vector3.Dot(up, mag);
        float left = up.Z * mag.Y - up.Y * mag.Z;
        if (forward * forward + left * left < 100)
        {
            return null;
        }
        return (Math.Atan2(left, forward) * 180 / Math.PI + 360) % 360;
    }
    private readonly Vector3[] faces = new Vector3[6];
    private readonly List<Vector3> samples = [];
    private Vector3 minimum, maximum;
    public List<Vector3> Cloud { get; } = [];
    public int Selected { get; private set; } = -1;
    public const int SamplesPerFace = 40;
    public int CompletedFaces { get; private set; }
    public string Guidance { get; private set; } = "";
    public string Remaining => string.Join("  ·  ", Orientations.Where((_, i) => !Captured(i)));
    public int Count => samples.Count;
    public static readonly string[] Orientations = ["Bow up", "Bow down", "Port up", "Starboard up", "Upright", "Upside down"];

    public void Load(string hex)
    {
        byte[] bytes = Convert.FromHexString(hex);
        if (bytes.Length is not (36 or PayloadBytes))
        {
            throw new FormatException("Invalid calibration length.");
        }

        var incoming = new short[values.Length];
        for (int i = 0; i < bytes.Length / 2; i++)
        {
            incoming[i] = BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan(i * 2));
        }

        if (incoming[18] is < 0 or >= 48 || incoming[16] is < 0 or > 1 || incoming[17] is < 0 or >= 360)
        {
            throw new FormatException("Invalid compass alignment.");
        }
        WireBytes = bytes.Length;
        incoming.CopyTo(values, 0);
        Restart();
    }

    public void Restart()
    {
        ResetHold();
        Selected = -1;
        Array.Clear(faces);
        CompletedFaces = 0;
        Guidance = "";
        Cloud.Clear();
        upSamples.Clear();
        coveredFaces = 0;
        Mapping = false;
        Level = false;
        Coverage = 0;
        Radius = 0;
    }

    public string Command()
    {
        byte[] bytes = new byte[WireBytes + 2];
        for (int i = 0; i < WireBytes / 2; i++)
        {
            BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(i * 2), values[i]);
        }

        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(WireBytes), Checksum(bytes.AsSpan(0, WireBytes)));
        return "S" + Convert.ToHexString(bytes);
    }

    internal static ushort Checksum(ReadOnlySpan<byte> bytes)
    {
        ushort crc = 0xffff;
        foreach (byte b in bytes)
        {
            crc ^= b;
            for (int bit = 0; bit < 8; bit++)
            {
                crc = (ushort)((crc >> 1) ^ ((crc & 1) == 0 ? 0 : 0xa001));
            }
        }
        return crc;
    }

    public string Summary => $"Accel (mg)  {Triple(0)}    Scale (‰ delta)  {Triple(3)}\nGyro (mdps)  {Triple(6)}    Compass (0.1 µT)  {Triple(9)}";
    private string Triple(int i) => string.Join(" / ", values[i..(i + 3)]);

    // A gap or movement invalidates only the current hold.
    public void ResetHold()
    {
        samples.Clear();
    }

    private bool Pause(string reason)
    {
        ResetHold();
        Guidance = reason;
        return false;
    }

    public bool Captured(int index) => faces[index] != Vector3.Zero;

    public void Select(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, faces.Length);
        ResetHold();
        Selected = index;
        Guidance = $"Hold still with {Orientations[index].ToLowerInvariant()}.";
    }

    public void ClearPair(int pair)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(pair);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(pair, 3);
        ResetHold();
        Selected = -1;
        faces[2 * pair] = faces[2 * pair + 1] = Vector3.Zero;
        CompletedFaces = faces.Count(v => v != Vector3.Zero);
        Guidance = $"Select {Orientations[2 * pair]} or {Orientations[2 * pair + 1]} to recapture.";
    }

    private string? CheckPosition(Vector3 sample)
    {
        // An opposite pair's midpoint estimates the bias in sensor coordinates.
        // Exclude the current pair so a bad retake cannot validate itself.
        Vector3 bias = default;
        int pairs = 0;
        for (int i = 0; i < 6; i += 2)
        {
            if (i / 2 != Selected / 2 && Captured(i) && Captured(i + 1))
            {
                bias += (faces[i] + faces[i + 1]) / 2;
                pairs++;
            }
        }
        if (pairs > 0)
        {
            bias /= pairs;
        }

        float Angle(int i)
        {
            float dot = Vector3.Dot(Vector3.Normalize(sample - bias), Vector3.Normalize(faces[i] - bias));
            return MathF.Acos(Math.Clamp(dot, -1, 1)) * 180 / MathF.PI;
        }

        int other = Selected ^ 1;
        if (Captured(other))
        {
            // Without an independent bias estimate, use the bias-free separation.
            float angle = Angle(other);
            bool misaligned = pairs > 0 ? angle < 148 : Vector3.Distance(sample, faces[other]) < 1500;
            if (misaligned)
            {
                string action = Selected / 2 == 1
                    ? "Roll the hull onto its opposite side. Turning it flat won't change gravity."
                    : "Flip the hull to the opposite position.";
                return $"{Orientations[Selected]} is about {angle:0}° from {Orientations[other]}. Aim for 180°. {action}";
            }
        }

        for (int i = 0; i < faces.Length; i++)
        {
            if (i / 2 == Selected / 2 || !Captured(i))
            {
                continue;
            }
            float angle = Angle(i);
            // Before a pair is available, reject only clear duplicates or reversals.
            if (Math.Abs(angle - 90) > (pairs == 0 ? 50 : 25))
            {
                return $"{Orientations[Selected]} is about {angle:0}° from {Orientations[i]}. Aim for 90°.";
            }
        }
        return null;
    }

    // A signed direction is supplied by the operator, independent of board orientation.
    public bool Capture(Vector3 accel, Vector3 gyro, bool gyroOnly)
    {
        if (!gyroOnly && Selected < 0)
        {
            return false;
        }
        if (gyro.Length() > 15000 || Math.Abs(accel.Length() - 1000) > 200)
        {
            return Pause("Hold still. Waiting for steady readings near 1 g.");
        }

        if (!gyroOnly && CheckPosition(accel) is string adjustment)
        {
            return Pause(adjustment);
        }

        Vector3 sample = gyroOnly ? gyro : accel;
        if (Count > 0 && Vector3.Distance(samples[0], sample) > (gyroOnly ? 1200 : 35))
        {
            return Pause("Movement detected. Rest the module on a stable surface.");
        }
        samples.Add(sample);
        Guidance = gyroOnly ? "Keep completely still for five seconds." :
            $"{Orientations[Selected]} · Hold still for two seconds ({Count}/{SamplesPerFace}).";
        if (Count < (gyroOnly ? 100 : SamplesPerFace))
        {
            return false;
        }

        Vector3 mean = samples.Aggregate(Vector3.Zero, (sum, v) => sum + v) / Count;
        samples.Clear();
        if (gyroOnly)
        {
            for (int i = 0; i < 3; i++)
            {
                values[6 + i] = (short)Math.Round(mean[i]);
            }

            return true;
        }
        int face = Selected;
        Selected = -1;
        if (!Captured(face))
        {
            CompletedFaces++;
        }
        faces[face] = mean;
        Guidance = $"{Orientations[face]} captured. Select the next position.";
        if (CompletedFaces != 6)
        {
            return false;
        }

        return FitMount();
    }

    private bool FitMount()
    {
        // Each opposite pair cancels gravity at its midpoint. The three half
        // differences are the hull basis in the original sensor coordinates.
        Vector3 center = faces.Aggregate(Vector3.Zero, (sum, v) => sum + v) / 6;
        var x = (faces[0] - faces[1]) / 2;
        var y = (faces[2] - faces[3]) / 2;
        var z = (faces[4] - faces[5]) / 2;
        var gain = new Vector3(1000) / Vector3.SquareRoot(x * x + y * y + z * z);
        float worst = 0;
        int worstPair = 0;
        for (int i = 0; i < 3; i++)
        {
            float error = Vector3.Distance((faces[2 * i] + faces[2 * i + 1]) / 2, center);
            if (error > worst)
            {
                worst = error;
                worstPair = i;
            }
        }
        if (worst > 85)
        {
            return Pause($"Largest midpoint mismatch ({worst:0} mg). Retake {Orientations[2 * worstPair]} and {Orientations[2 * worstPair + 1]}.");
        }
        for (int i = 0; i < 3; i++)
        {
            if (Math.Abs(center[i]) > 250 || !float.IsFinite(gain[i]) || gain[i] is < .75f or > 1.25f)
            {
                return Pause($"Sensor axis {"XYZ"[i]} offset or scale is outside the supported range. Check the six holds.");
            }
        }

        x = Vector3.Normalize(x * gain);
        y = Vector3.Normalize(y * gain);
        z = Vector3.Normalize(z * gain);
        if (Math.Abs(Vector3.Dot(x, y)) > .15f || Math.Abs(Vector3.Dot(y, z)) > .15f ||
            Math.Abs(Vector3.Dot(z, x)) > .15f)
        {
            return Pause("The three axes are not perpendicular. Retake tilted positions on a square support.");
        }
        if (Vector3.Dot(Vector3.Cross(x, y), z) < .96f)
        {
            return Pause("One or more opposite pairs are reversed. Check bow, port (left facing forward) and upright labels.");
        }

        // System.Numerics multiplies row vectors. Columns project into forward, left, up.
        y = Vector3.Normalize(Vector3.Cross(z, x));
        z = Vector3.Cross(x, y);
        var rotation = Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(new Matrix4x4(
            x.X, y.X, z.X, 0, x.Y, y.Y, z.Y, 0, x.Z, y.Z, z.Z, 0, 0, 0, 0, 1)));
        for (int i = 0; i < 3; i++)
        {
            values[i] = (short)Math.Round(center[i]);
            values[i + 3] = (short)Math.Round((gain[i] - 1) * 1000);
        }
        values[12] = (short)Math.Round(rotation.X * 32767);
        values[13] = (short)Math.Round(rotation.Y * 32767);
        values[14] = (short)Math.Round(rotation.Z * 32767);
        values[15] = (short)Math.Round(rotation.W * 32767);
        return true;
    }

    public const int Sectors = 24;
    public const int MinimumLevelSamples = 80;
    public int Coverage { get; private set; }
    public Vector2 CircleCenter { get; private set; }
    public float Radius { get; private set; }
    public bool Level { get; private set; }
    public bool CanFinish => Level ? Cloud.Count >= MinimumLevelSamples && Coverage == Sectors :
        Cloud.Count >= 200 && (!Mapping || coveredFaces == 63);
    public int MinimumSamples => Level ? MinimumLevelSamples : 200;

    private Quaternion Mount
    {
        get
        {
            var q = new Quaternion(values[12], values[13], values[14], values[15]);
            return q.LengthSquared() == 0 ? Quaternion.Identity : Quaternion.Normalize(q);
        }
    }

    public Vector3 HullAcceleration(Vector3 raw)
    {
        for (int i = 0; i < 3; i++)
        {
            raw[i] = (raw[i] - values[i]) * (1 + values[i + 3] / 1000f);
        }
        return Vector3.Transform(raw, Mount);
    }

    public bool IsLevel(Vector3 raw)
    {
        var a = HullAcceleration(raw);
        return Math.Abs(a.Length() - 1000) <= 120 && a.X * a.X + a.Y * a.Y <= 120 * 120;
    }

    public void BeginCompass(bool level)
    {
        Restart();
        Level = level;
    }

    // Fit in the hull's horizontal plane. Recompute coverage about the new
    // center so repeated passes or reversals cannot fill missing sectors.
    private void FitCircle()
    {
        Coverage = 0;
        Radius = 0;
        if (Cloud.Count < 3)
        {
            return;
        }
        double mx = 0, my = 0;
        foreach (var p in Cloud)
        {
            mx += p.X;
            my += p.Y;
        }
        mx /= Cloud.Count;
        my /= Cloud.Count;
        double xx = 0, yy = 0, xy = 0, xr = 0, yr = 0;
        foreach (var p in Cloud)
        {
            double x = p.X - mx, y = p.Y - my, r = x * x + y * y;
            xx += x * x;
            yy += y * y;
            xy += x * y;
            xr += x * r;
            yr += y * r;
        }
        double det = xx * yy - xy * xy;
        if (det < 1e-6)
        {
            return;
        }
        double dx = (yy * xr - xy * yr) / (2 * det);
        double dy = (xx * yr - xy * xr) / (2 * det);
        CircleCenter = new((float)(mx + dx), (float)(my + dy));
        Radius = (float)Math.Sqrt((xx + yy) / Cloud.Count + dx * dx + dy * dy);
        if (Radius is < 40 or > 800)
        {
            Radius = 0;
            return;
        }
        uint bins = 0;
        foreach (var p in Cloud)
        {
            var d = new Vector2(p.X, p.Y) - CircleCenter;
            if (Math.Abs(d.Length() - Radius) <= .2f * Radius)
            {
                var angle = MathF.Atan2(d.Y, d.X) + MathF.PI;
                bins |= 1u << ((int)(angle * Sectors / MathF.Tau) % Sectors);
            }
        }
        Coverage = BitOperations.PopCount(bins);
    }

    private bool FinishLevel()
    {
        if (!CanFinish || Span.Z > 100)
        {
            return false;
        }
        double residual = 0;
        foreach (var p in Cloud)
        {
            double error = (new Vector2(p.X, p.Y) - CircleCenter).Length() - Radius;
            residual += error * error;
        }
        if (Math.Sqrt(residual / Cloud.Count) > Radius * .12)
        {
            return false;
        }

        var mount = Mount;
        var old = Vector3.Transform(MapField(new Vector3(values[9], values[10], values[11]), MagneticAxes), mount);
        var offset = UnmapField(Vector3.Transform(new Vector3(CircleCenter, old.Z), Quaternion.Conjugate(mount)), MagneticAxes);
        if (Vector3.Abs(offset) is { X: > 5000 } or { Y: > 5000 } or { Z: > 5000 })
        {
            return false;
        }
        for (int i = 0; i < 3; i++)
        {
            values[9 + i] = (short)Math.Round(offset[i]);
        }
        return true;
    }

    public void ImportCompass(string line)
    {
        string[] fields = line.Split(' ');
        if (fields.Length is not (4 or 5) || fields[0] != "LOG" || fields[1] is not ("2" or "3") ||
            !int.TryParse(fields[2], out int count) || count is < 0 or > 300 ||
            !ushort.TryParse(fields[3], out ushort crc))
        {
            throw new FormatException("Invalid compass recording.");
        }
        byte[] data = fields.Length == 5 ? Convert.FromHexString(fields[4]) : [];
        if (data.Length != count * 6 || Checksum(data) != crc)
        {
            throw new FormatException("Incomplete or corrupted compass recording.");
        }
        BeginCompass(fields[1] == "2");
        for (int i = 0; i < data.Length; i += 6)
        {
            int Read(int index) => BinaryPrimitives.ReadInt16LittleEndian(data.AsSpan(i + index));
            AddField(new Vector3(Read(0), Read(2), Read(4)));
        }
    }

    public void AddField(Vector3 field)
    {
        if (Cloud.Count >= 3000)
        {
            return;
        }

        if (Level)
        {
            field = Vector3.Transform(MapField(field, MagneticAxes), Mount);
        }
        minimum = Cloud.Count == 0 ? field : Vector3.Min(minimum, field);
        maximum = Cloud.Count == 0 ? field : Vector3.Max(maximum, field);
        Cloud.Add(field);
        if (Level)
        {
            FitCircle();
        }
    }

    public Vector3 Span => maximum - minimum;

    public bool FinishCompass()
    {
        if (Level)
        {
            return FinishLevel();
        }
        if (Mapping)
        {
            Guidance = "Insufficient 3D field coverage. Include turns about all three axes.";
        }
        Vector3 center = (maximum + minimum) / 2;
        if (Cloud.Count < 200)
        {
            return false;
        }

        for (int i = 0; i < 3; i++)
        {
            if (Span[i] < 300 || Span[i] > 1600 || Math.Abs(center[i]) > 5000)
            {
                return false;
            }
        }
        // Require coverage on both sides of each axis, not just a flat circle.
        var directions = new HashSet<int>();
        foreach (var point in Cloud)
        {
            Vector3 unit = (point - center) * 2 / Span;
            for (int i = 0; i < 3; i++)
            {
                if (Math.Abs(unit[i]) > .85 && unit.LengthSquared() < 1.18)
                {
                    directions.Add((i + 1) * Math.Sign(unit[i]));
                }
            }
        }
        if (directions.Count < 6)
        {
            return false;
        }

        if (Mapping && !FitAxes(center))
        {
            return false;
        }
        for (int i = 0; i < 3; i++)
        {
            values[9 + i] = (short)Math.Round(center[i]);
        }

        return true;
    }
}
