using Bajols.Core;
using Bajols.Input;
using Xunit;

namespace Bajols.Desktop.Tests;

/// <summary>Verifies calibrated gamepad effort before it reaches the vehicle client.</summary>
public sealed class GamepadCalibrationTests
{
    /// <summary>Checks asymmetric travel, resting jitter and samples beyond the measured range.</summary>
    [Fact]
    public void Measured_endpoints_reach_full_effort_and_rest_is_neutral()
    {
        var axis = GamepadAxisCalibration.Measure(-24000, 28000, 800, 1200);

        Assert.True(axis.IsValid);
        Assert.Equal(-1, axis.Normalize(-24000));
        Assert.Equal(1, axis.Normalize(28000));
        Assert.Equal(1, axis.Normalize(short.MaxValue));
        Assert.Equal(0, axis.Normalize(800));
        Assert.Equal(0, axis.Normalize(1200));
        Assert.InRange(axis.Normalize(14000), 0.45, 0.50);
        Assert.False(GamepadAxisCalibration.Measure(-1000, 28000, 800, 1200).IsValid);
        Assert.False(GamepadAxisCalibration.Measure(-24000, 28000, -9000, 9000).IsValid);
    }

    /// <summary>Checks that calibrated samples keep low effort outside their own deadzone.</summary>
    [Fact]
    public void Calibrated_input_keeps_effort_below_the_station_deadzone()
    {
        var input = new OperatorInput(deadZone: 0.05);
        var effort = new MovementIntent(1, -0.02, 0.02);

        input.Update(effort, enableHeld: true, calibrated: true);
        Assert.True(input.TrySample(out var calibrated));
        Assert.Equal(effort, calibrated);

        input.Update(effort, enableHeld: true);
        Assert.True(input.TrySample(out var stationInput));
        Assert.Equal(new MovementIntent(1, 0, 0), stationInput);
    }
}
