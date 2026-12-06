namespace Bajols.Input;

/// <summary>Measured SDL stick endpoints, center and neutral tolerance in raw axis units.</summary>
public readonly record struct GamepadAxisCalibration(short Minimum, short Center, short Maximum, int DeadZone)
{
    internal static GamepadAxisCalibration Default => new(short.MinValue, 0, short.MaxValue, 1638);

    /// <summary>Whether the axis has usable travel on both sides of neutral.</summary>
    public bool IsValid => Center - Minimum >= 8192 && Maximum - Center >= 8192 &&
        DeadZone >= 0 && DeadZone <= Math.Min(Center - Minimum, Maximum - Center) / 5;

    /// <summary>Maps the calibrated endpoints to ±1 and the neutral band to zero.</summary>
    public double Normalize(short value)
    {
        int offset = value - Center;
        int span = offset < 0 ? Center - Minimum : Maximum - Center;
        double effort = Math.Clamp((Math.Abs(offset) - DeadZone) / (double)(span - DeadZone), 0, 1);
        return Math.CopySign(effort, offset);
    }

    /// <summary>Derives neutral tolerance from resting samples with a margin for drift.</summary>
    public static GamepadAxisCalibration Measure(short minimum, short maximum, short restMinimum, short restMaximum)
    {
        short center = (short)((restMinimum + restMaximum) / 2);
        int travel = Math.Min(center - minimum, maximum - center);
        int jitter = Math.Max(center - restMinimum, restMaximum - center);
        return new(minimum, center, maximum, jitter + Math.Max(256, travel / 50));
    }
}

/// <summary>The three movement axes independently calibrated for a gamepad.</summary>
public readonly record struct GamepadCalibration(GamepadAxisCalibration Yaw, GamepadAxisCalibration Pitch,
    GamepadAxisCalibration Throttle)
{
    /// <summary>Whether all three axes have usable calibration data.</summary>
    public bool IsValid => Yaw.IsValid && Pitch.IsValid && Throttle.IsValid;

    internal static GamepadCalibration Default =>
        new(GamepadAxisCalibration.Default, GamepadAxisCalibration.Default, GamepadAxisCalibration.Default);
}
