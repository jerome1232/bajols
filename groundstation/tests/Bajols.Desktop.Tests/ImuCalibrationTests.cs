using System.Numerics;
using Bajols.GroundStation;
using Xunit;

namespace Bajols.Desktop.Tests;

/// <summary>Checks calibration captures and wire values against synthetic measurements.</summary>
public sealed class ImuCalibrationTests
{
    /// <summary>Movement interrupts capture and the next stable interval yields signed offsets.</summary>
    [Fact]
    public void GyroNeedsConsecutiveSamples()
    {
        var cal = new ImuCalibration();
        var g = new Vector3(100, -200, 30);
        var a = Vector3.UnitZ * 1000;
        Assert.False(cal.Capture(a, g, true));
        Assert.False(cal.Capture(a, g * 100, true));
        Assert.Equal(0, cal.Count);
        for (int i = 1; i <= 100; i++)
        {
            Assert.Equal(i == 100, cal.Capture(a, g, true));
        }
        Assert.Equal("640038FF1E00", cal.Command()[25..37]);
    }

    /// <summary>Different orientations cannot share samples.</summary>
    [Fact]
    public void FacesMeasureOffsetAndScale()
    {
        var cal = new ImuCalibration();
        Assert.False(cal.Capture(Vector3.UnitY * 1000, default, false));
        Assert.Equal(0, cal.Count);
        for (int face = 0; face < 6; face++)
        {
            cal.Select(face);
            var a = new Vector3(10, -20, 0);
            a[face / 2] += face % 2 == 0 ? 950 : -950;
            for (int i = 0; i < 40; i++)
            {
                Assert.Equal(face == 5 && i == 39, cal.Capture(a, default, false));
            }
        }
        Assert.Equal("0A00ECFF0000350035003500", cal.Command()[1..25]);
        string saved = cal.Command();
        cal.Load(saved[1..^4]);
        Assert.Equal(saved, cal.Command());
    }

    /// <summary>Replay the measured resting orientation, a repeated hold, movement and a gap.</summary>
    [Fact]
    public void SixFacesPreserveProgressAndRejectDuplicates()
    {
        var cal = new ImuCalibration();
        var gyro = new Vector3(-3445, -418, -55);
        cal.Select(4);
        for (int i = 0; i < 85; i++)
        {
            Assert.False(cal.Capture(new Vector3(58 + i % 4, -27, -956), gyro, false));
        }
        Assert.Equal(1, cal.CompletedFaces);
        Assert.True(cal.Captured(4));
        Assert.Equal(-1, cal.Selected);
        cal.Select(0);
        for (int i = 0; i < 40; i++)
        {
            Assert.False(cal.Capture(new Vector3(58, -27, -956), gyro, false));
        }
        Assert.Contains("Aim for 90°", cal.Guidance);
        cal.Select(0);
        Assert.False(cal.Capture(Vector3.UnitX * 1000, gyro, false));
        cal.ResetHold();
        Assert.Equal(0, cal.Count);
        Assert.Equal(1, cal.CompletedFaces);
        Assert.False(cal.Capture(Vector3.UnitX * 1000, gyro, false));
        Assert.False(cal.Capture(Vector3.UnitX * 1000, gyro * 10, false));
        Assert.Equal(0, cal.Count);
        cal.Restart();
        Assert.Equal(0, cal.CompletedFaces);
        Assert.Contains("Upside down", cal.Remaining);
    }

    /// <summary>Raw gravity samples with a common offset can differ by less than 148 degrees.</summary>
    [Fact]
    public void OppositeSidesAcceptBiasAndAllowLocalRetry()
    {
        var cal = new ImuCalibration();
        var bias = new Vector3(202, 0, 202);
        bool Hold(int index, Vector3 direction)
        {
            cal.Select(index);
            bool done = false;
            for (int i = 0; i < 40; i++)
            {
                done = cal.Capture(bias + direction * 979, default, false);
            }
            return done;
        }

        Assert.False(Hold(2, Vector3.UnitY));
        Assert.False(Hold(3, Vector3.UnitY));
        Assert.Contains("Aim for 180°", cal.Guidance);
        Assert.Equal(1, cal.CompletedFaces);
        Assert.False(Hold(3, -Vector3.UnitY));
        Assert.Equal(2, cal.CompletedFaces);
        Assert.False(Hold(0, Vector3.UnitX));
        cal.ClearPair(1);
        Assert.Equal(1, cal.CompletedFaces);
        Assert.True(cal.Captured(0));
        Assert.False(Hold(1, -Vector3.UnitX));
        Assert.False(Hold(3, -Vector3.UnitY));
        Assert.False(Hold(2, Vector3.UnitY));
        Assert.False(Hold(4, Vector3.UnitZ));
        Assert.True(Hold(5, -Vector3.UnitZ));
    }

    /// <summary>Measurements are labeled by the operator even for an oblique or inverted board.</summary>
    [Theory]
    [InlineData(0, 0, 3.14159265f)]
    [InlineData(.73f, -.28f, .45f)]
    public void SelectedPositionsRecoverMount(float yaw, float pitch, float roll)
    {
        var cal = new ImuCalibration();
        Quaternion mount = Quaternion.CreateFromYawPitchRoll(yaw, pitch, roll);
        foreach (int face in new[] { 4, 0, 2, 3, 1, 5 })
        {
            var axis = Vector3.Zero;
            axis[face / 2] = face % 2 == 0 ? 1000 : -1000;
            Vector3 raw = Vector3.Transform(axis, Quaternion.Inverse(mount)) *
                new Vector3(.97f, 1.04f, 1.02f) + new Vector3(58, -27, 44);
            cal.Select(face);
            for (int i = 0; i < 40; i++)
            {
                Assert.Equal(face == 5 && i == 39, cal.Capture(raw, default, false));
            }
        }
        byte[] data = Convert.FromHexString(cal.Command()[1..^4]);
        float Q(int i) => BitConverter.ToInt16(data, 24 + 2 * i) / 32767f;
        var saved = new Quaternion(Q(0), Q(1), Q(2), Q(3));
        Assert.True(Math.Abs(Quaternion.Dot(saved, mount)) > .9999f);
    }

    /// <summary>Reversing a half turn must not count the other half or change the vertical bias.</summary>
    [Fact]
    public void LevelCoveragePreservesVerticalOffset()
    {
        var cal = new ImuCalibration();
        var bytes = new byte[ImuCalibration.PayloadBytes];
        bytes[22] = 67;
        cal.Load(Convert.ToHexString(bytes));
        cal.BeginCompass(true);
        Assert.False(cal.IsLevel(Vector3.UnitX * 1000));
        Assert.True(cal.IsLevel(Vector3.UnitZ * 1000));
        void Turn(int direction)
        {
            for (int step = 0; step <= 120; step++)
            {
                double angle = direction * Math.PI * step / 120;
                cal.AddField(new Vector3(31 + 210 * (float)Math.Cos(angle), -17 + 210 * (float)Math.Sin(angle), 402));
            }
        }
        Turn(1);
        Turn(1);
        Assert.False(cal.FinishCompass());
        Turn(-1);
        Assert.True(cal.FinishCompass());
        Assert.Equal("1F00EFFF4300", cal.Command()[37..49]);
    }

    /// <summary>With a sideways mount the hull's vertical bias lies along sensor Y.</summary>
    [Fact]
    public void BatteryRecordingUsesMountAndChecksTransfer()
    {
        var cal = new ImuCalibration();
        byte[] settings = new byte[ImuCalibration.PayloadBytes];
        settings[20] = 23;
        foreach (int index in new[] { 24, 30 })
        {
            System.Buffers.Binary.BinaryPrimitives.WriteInt16LittleEndian(settings.AsSpan(index), 23170);
        }
        cal.Load(Convert.ToHexString(settings));
        Assert.True(cal.IsLevel(Vector3.UnitY * 1000));
        var data = new byte[300 * 6];
        for (int i = 0; i < 300; i++)
        {
            double t = i * Math.Tau / 300;
            void Write(int offset, double value) => System.Buffers.Binary.BinaryPrimitives.WriteInt16LittleEndian(
                data.AsSpan(6 * i + offset), (short)Math.Round(value));
            Write(0, 43 + 300 * Math.Cos(t));
            Write(2, 405);
            Write(4, 25 + 300 * Math.Sin(t));
        }
        string line = $"LOG 2 300 {ImuCalibration.Checksum(data)} {Convert.ToHexString(data)}";
        Assert.Throws<FormatException>(() => cal.ImportCompass(line[..^2]));
        Assert.Throws<FormatException>(() => cal.ImportCompass(line[..^2] + "FF"));
        cal.ImportCompass(line);
        Assert.Equal(Convert.ToHexString(settings), cal.Command()[1..^4]);
        Assert.True(cal.FinishCompass());
        Assert.Equal("2B0017001900", cal.Command()[37..49]);
        cal.ImportCompass("LOG 3 0 65535");
        Assert.False(cal.Level);
        Assert.False(cal.FinishCompass());
    }

    /// <summary>A fixed southwest bearing survives pitch and roll once vertical bias is removed.</summary>
    [Fact]
    public void TiltCheckReproducesVerticalBiasAndCorrection()
    {
        var cal = new ImuCalibration();
        var settings = new byte[ImuCalibration.PayloadBytes];
        System.Buffers.Binary.BinaryPrimitives.WriteInt16LittleEndian(settings.AsSpan(22), 600);
        var bias = new Vector3(0, 0, 600);
        var southwest = new Vector3(-150, -150, -450);
        var down = Quaternion.CreateFromAxisAngle(Vector3.UnitY, -MathF.PI / 6);
        Assert.Equal(225, cal.MagneticHeading(Vector3.UnitZ * 1000, southwest + bias));
        Assert.Equal(315, cal.MagneticHeading(Vector3.Transform(Vector3.UnitZ * 1000, down),
            Vector3.Transform(southwest, down) + bias)!.Value, 3);
        cal.Load(Convert.ToHexString(settings));
        foreach (var rotation in new[] { down, Quaternion.CreateFromAxisAngle(Vector3.UnitX, .6f), Quaternion.Identity })
        {
            Vector3 up = Vector3.Transform(Vector3.UnitZ * 1000, rotation);
            Vector3 field = Vector3.Transform(southwest, rotation) + bias;
            Assert.Equal(225, cal.MagneticHeading(up, field)!.Value, 3);
            Assert.Equal(southwest.Length(), cal.HullField(field).Length(), 3);
        }
    }

    /// <summary>Reversal precedes bow offset and does not affect previously staged calibration.</summary>
    [Fact]
    public void CompassAlignmentIsIndependentAndWrapsNorth()
    {
        var cal = new ImuCalibration();
        var data = new byte[ImuCalibration.PayloadBytes];
        data[18] = 40;
        data[12] = 73;
        cal.Load(Convert.ToHexString(data));
        Assert.Equal(90, cal.MagneticHeading(Vector3.UnitZ * 1000, new Vector3(40, 260, 120)));
        Assert.Null(cal.MagneticHeading(Vector3.UnitX * 1000, new Vector3(40, 260, 120)));
        cal.Align(true, 90);
        Assert.Equal(0, cal.CorrectHeading(90));
        Assert.Equal(69.7, cal.CorrectHeading(81.1) - cal.CorrectHeading(150.8) + 360, 5);
        var restored = new ImuCalibration();
        restored.Load(cal.Command()[1..^4]);
        Assert.True(restored.Reverse);
        Assert.Equal(90, restored.BowOffset);
        restored.Align(false, 359);
        Assert.Equal(9, restored.CorrectHeading(10));
        restored.Align(false, 0);
        Assert.Equal(Convert.ToHexString(data), restored.Command()[1..^4]);
    }

    /// <summary>Rejects flat motion and accepts a full set of magnetic extrema.</summary>
    [Fact]
    public void CompassRequiresThreeAxes()
    {
        var cal = new ImuCalibration();
        var center = new Vector3(10, 20, -30);
        for (int i = 0; i < 200; i++)
        {
            cal.AddField(center + new Vector3(400 * MathF.Cos(i), 400 * MathF.Sin(i), 0));
        }
        Assert.False(cal.FinishCompass());
        cal.AddField(center + Vector3.UnitZ * 400);
        cal.AddField(center - Vector3.UnitZ * 400);
        Assert.True(cal.FinishCompass());
        Assert.Equal("0A001400E2FF", cal.Command()[37..49]);
    }
}
