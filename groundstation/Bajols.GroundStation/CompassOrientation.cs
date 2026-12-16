using System.Numerics;

namespace Bajols.GroundStation;

internal sealed partial class ImuCalibration
{
    private readonly List<Vector3> upSamples = [];
    private int coveredFaces;
    public string MissingFaces => string.Join(", ", Orientations.Where((_, i) => (coveredFaces & (1 << i)) == 0));
    private const int NorthSamples = 20;
    public bool Mapping { get; private set; }
    public string AxisLabel => string.Join(" ", Enumerable.Range(0, 3).Select(i =>
        ((MagneticAxes & (1 << i)) == 0 ? "+" : "-") + AxisOrder(MagneticAxes)[i]));

    // Wire order matches the Mega. Signs are applied after permutation.
    private static string AxisOrder(int code) => (code >> 3) switch
    {
        0 => "XYZ", 1 => "XZY", 2 => "YXZ", 3 => "YZX", 4 => "ZXY", 5 => "ZYX",
        _ => throw new ArgumentOutOfRangeException(nameof(code))
    };

    internal static Vector3 MapField(Vector3 v, int code)
    {
        string axes = AxisOrder(code);
        float Read(int i) => v[axes[i] - 'X'] * ((code & (1 << i)) == 0 ? 1 : -1);
        return new(Read(0), Read(1), Read(2));
    }

    private static Vector3 UnmapField(Vector3 v, int code)
    {
        string axes = AxisOrder(code);
        Vector3 result = default;
        for (int i = 0; i < 3; i++)
        {
            result[axes[i] - 'X'] = (code & (1 << i)) == 0 ? v[i] : -v[i];
        }
        return result;
    }

    public void BeginMapping()
    {
        if (WireBytes != PayloadBytes)
        {
            throw new InvalidOperationException("Update the Mega to save compass axes.");
        }
        BeginCompass(false);
        Mapping = true;
        Guidance = "Hold level facing magnetic north for one second. Wait for the rotation prompt.";
    }

    public void AddOrientation(Vector3 accel, Vector3 field)
    {
        if (!Mapping || Cloud.Count >= 3000)
        {
            return;
        }
        Vector3 gravity = HullAcceleration(accel);
        bool starting = Cloud.Count < NorthSamples;
        if (Math.Abs(gravity.Length() - 1000) > 80 ||
            (starting && (gravity.Z <= 0 || !IsLevel(accel))))
        {
            Guidance = starting ? "Hold upright and level facing magnetic north." : "Move slowly. Waiting for steady acceleration.";
            return;
        }
        AddField(field);
        Vector3 up = Vector3.Normalize(gravity);
        upSamples.Add(up);
        for (int i = 0; i < 3; i++)
        {
            if (Math.Abs(up[i]) > .8f)
            {
                coveredFaces |= 1 << (i * 2 + (up[i] < 0 ? 1 : 0));
            }
        }
        Guidance = Cloud.Count < NorthSamples
            ? $"Hold level facing magnetic north · {Cloud.Count}/{NorthSamples}"
            : coveredFaces != 63 ? $"Rotate slowly. Still needed · {MissingFaces}"
            : "Keep turning through all axes to fill the 3D plot, then choose Finish compass.";
    }

    private bool FitAxes(Vector3 center)
    {
        // The field component along gravity is constant through arbitrary rotations.
        // Opposite vectors have identical variance, so score each pair once.
        if (upSamples.Count != Cloud.Count || !CanFinish)
        {
            return false;
        }
        Vector3[] fields = Cloud.Select(v => v - center).ToArray();
        double radius = fields.Average(v => v.Length());
        if (radius < 150 || fields.Any(v => v.Length() < 1))
        {
            return Pause("Field too weak to resolve direction. Check the sensor and repeat.");
        }

        double variation = Math.Sqrt(fields.Average(v => Math.Pow(v.Length() - radius, 2))) / radius;
        // Compare magnetic inclination independently of changes in field strength.
        // Keep the original cloud for offset calibration and plotting.
        for (int i = 0; i < fields.Length; i++)
        {
            fields[i] = Vector3.Normalize(fields[i]);
        }

        var mount = Mount;
        double best = double.PositiveInfinity, second = double.PositiveInfinity;
        int winner = 0;
        for (int code = 0; code < 48; code += 2)
        {
            double sum = 0, squared = 0;
            for (int i = 0; i < fields.Length; i++)
            {
                Vector3 hull = Vector3.Transform(MapField(fields[i], code), mount);
                double vertical = Vector3.Dot(hull, upSamples[i]);
                sum += vertical;
                squared += vertical * vertical;
            }
            double mean = sum / fields.Length;
            double error = Math.Sqrt(Math.Max(0, squared / fields.Length - mean * mean));
            if (error < best)
            {
                second = best;
                best = error;
                winner = code;
            }
            else
            {
                second = Math.Min(second, error);
            }
        }
        if (best > .08 || second - best < .04)
        {
            return Pause("Axis fit uncertain. Repeat slowly with more varied turns and less magnetic interference.");
        }

        // Resolve the remaining 180° ambiguity using the known starting direction.
        Vector3 north = default;
        for (int i = 0; i < NorthSamples; i++)
        {
            Vector3 hull = Vector3.Transform(MapField(fields[i], winner), mount);
            Vector3 up = upSamples[i];
            north += hull - up * Vector3.Dot(hull, up);
        }
        if (north.Length() < NorthSamples * .1 || Math.Abs(north.X) < .866 * north.Length())
        {
            return Pause("North reference unclear. Restart with the bow level and within 30° of magnetic north.");
        }
        values[18] = (short)(north.X < 0 ? winner ^ 7 : winner);
        Align(false, 0);
        string warning = variation > .10 ? "High field variation" : "Field variation";
        Guidance = $"Staged axes {AxisLabel} · {warning} {variation:P1} · Direction scatter {best:P1}. Reversal and bow offset reset. Check tilt and a clockwise turn before saving.";
        return true;
    }
}
