using System.Buffers.Binary;
using System.Numerics;
using Bajols.GroundStation;
using Xunit;

namespace Bajols.Desktop.Tests;

/// <summary>Tests paired magnetic and gravity measurements with +Y bow and +X starboard.</summary>
public sealed class CompassOrientationTests
{
    private static readonly Vector3 Bias = new(37, -85, 114);

    // USB samples have already had the default Y and Z sign changes.
    private static Vector3 Board(Vector3 hull) => new(-hull.Y, -hull.X, -hull.Z);

    private static ImuCalibration Mounted()
    {
        var bytes = new byte[ImuCalibration.PayloadBytes];
        BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(24), 23170);
        BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(26), -23170);
        bytes[12] = 21;
        var cal = new ImuCalibration();
        cal.Load(Convert.ToHexString(bytes));
        cal.Align(true, 15);
        return cal;
    }

    private static void Capture(ImuCalibration cal, int code, bool badGravity = false, bool east = false, float variation = 0)
    {
        cal.BeginMapping();
        var random = new Random(42);
        for (int i = 0; i < 900; i++)
        {
            float Angle() => random.NextSingle() * MathF.Tau;
            Quaternion q = i < 20 ? Quaternion.Identity : Quaternion.CreateFromYawPitchRoll(Angle(), Angle(), Angle());
            Vector3 field = Vector3.Transform(east ? new(0, 210, -430) : new Vector3(210, 0, -430), q);
            field *= 1 + (i % 2 == 0 ? variation : -variation);
            Vector3 up = Vector3.Transform(Vector3.UnitZ, badGravity && i >= 20
                ? Quaternion.CreateFromYawPitchRoll(Angle(), Angle(), Angle()) : q);
            cal.AddOrientation(Board(up * 1000), ImuCalibration.MapField(Board(field), code) + Bias);
        }
    }

    /// <summary>Recover all signed permutations and preserve mounting and motion calibration.</summary>
    [Fact]
    public void MapsAllAxesAndSignsBeforeTiltCompensation()
    {
        for (int code = 0; code < 48; code++)
        {
            var cal = Mounted();
            string original = cal.Command();
            Capture(cal, code);
            Assert.True(cal.FinishCompass(), cal.Guidance);
            string saved = cal.Command();
            Assert.Equal(original[..37], saved[..37]);
            Assert.Equal(original[49..65], saved[49..65]);
            var loaded = new ImuCalibration();
            loaded.Load(saved[1..^4]);
            Assert.False(loaded.Reverse);
            Assert.Equal(0, loaded.BowOffset);
            foreach (var rotation in new[] { Quaternion.Identity, Quaternion.CreateFromAxisAngle(Vector3.UnitY, -.5f),
                Quaternion.CreateFromAxisAngle(Vector3.UnitX, .7f) })
            {
                var up = Board(Vector3.Transform(Vector3.UnitZ * 1000, rotation));
                var field = Board(Vector3.Transform(new Vector3(-150, -150, -430), rotation));
                var heading = loaded.MagneticHeading(up, ImuCalibration.MapField(field, code) + Bias);
                Assert.InRange(heading!.Value, 223, 227);
            }
        }
    }

    /// <summary>Strength variation alone should not disqualify consistent directions.</summary>
    [Fact]
    public void MapsVariableFieldStrengthWithWarning()
    {
        var cal = Mounted();
        Capture(cal, 0, variation: .25f);
        Assert.True(cal.FinishCompass(), cal.Guidance);
        Assert.Contains("High field variation", cal.Guidance);
        Assert.Equal(0, cal.MagneticAxes);
    }

    /// <summary>Insufficient tilt, inconsistent samples and an east reference must not change settings.</summary>
    [Fact]
    public void RejectsUnreliableMapping()
    {
        var cal = Mounted();
        string original = cal.Command();
        cal.BeginMapping();
        for (int i = 0; i < 300; i++)
        {
            cal.AddOrientation(Board(Vector3.UnitZ * 1000), new Vector3(200, 0, -430));
        }
        Assert.False(cal.FinishCompass());
        Capture(cal, 1, badGravity: true);
        Assert.False(cal.FinishCompass());
        Capture(cal, 1, east: true);
        Assert.False(cal.FinishCompass());
        Assert.Equal(original, cal.Command());
    }

    /// <summary>Preserve the v3 USB format on older boards and reject unknown mappings.</summary>
    [Fact]
    public void WireCompatibility()
    {
        var cal = Mounted();
        cal.Load(new string('0', 72));
        Assert.Equal(77, cal.Command().Length);
        Assert.Throws<InvalidOperationException>(cal.BeginMapping);
        Assert.Throws<FormatException>(() => cal.Load(new string('0', 72) + "3000"));
    }
}
