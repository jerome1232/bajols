using Bajols.Communication;
using Bajols.Core;
using Bajols.GroundStation.ViewModels;
using Bajols.GroundStation.Views;
using Bajols.Protocol;
using Xunit;

namespace Bajols.Desktop.Tests;

/// <summary>Checks the bench diagnostics display against the wire bit assignments.</summary>
public sealed class DiagnosticsTests
{
    /// <summary>Yaw excludes 360 degrees while pitch and roll include both signed endpoints.</summary>
    [Theory]
    [InlineData(MeasurementId.Heading, 0, 0.0)]
    [InlineData(MeasurementId.Heading, 36000, null)]
    [InlineData(MeasurementId.RelativeYaw, -1, null)]
    [InlineData(MeasurementId.RelativeYaw, 35999, 359.99)]
    [InlineData(MeasurementId.Pitch, -18000, -180.0)]
    [InlineData(MeasurementId.Pitch, 18001, null)]
    [InlineData(MeasurementId.Roll, 18000, 180.0)]
    [InlineData(MeasurementId.Roll, -18001, null)]
    public void DisplayAngleBounds(MeasurementId id, int raw, double? expected)
    {
        Assert.Equal(expected, MainWindowViewModel.AngleDegrees(id, raw));
    }

    /// <summary>Crossing north preserves the direction of each independent turn.</summary>
    [Theory]
    [InlineData(350, 80, 90)]
    [InlineData(10, 280, -90)]
    [InlineData(170, 260, 90)]
    public void SignedTurn(double start, double end, double expected)
    {
        Assert.Equal(expected, DiagnosticsDialog.Change(end, start));
    }

    /// <summary>Missing RF data never appears as zero dBm or fabricated simulator readings.</summary>
    [Fact]
    public void DirectionalSignalLabels()
    {
        var direct = Snapshot(0);
        Assert.Empty(MainWindowViewModel.FormatRadioStrength(direct));
        var rf = direct with { HasRadio = true, RadioRxDbm = -57, RadioTxDbm = -75 };
        Assert.Equal("RF   RX -57 dBm   TX -75 dBm", MainWindowViewModel.FormatRadioStrength(rf));
        Assert.Equal("RF   RX —   TX —", MainWindowViewModel.FormatRadioStrength(direct with { HasRadio = true }));
    }

    /// <summary>Recovery clears the live blocker while preserving the emergency cause.</summary>
    [Fact]
    public void Battery_trip_remains_visible_after_voltage_recovers()
    {
        var low = BenchDiagnostics.Read(Snapshot(0x180200), TimeProvider.System, 1000);
        Assert.Contains("pack voltage", low.Latch);
        var recovered = BenchDiagnostics.Read(Snapshot(0x100200), TimeProvider.System, 1000);
        Assert.Contains("Critical voltage", recovered.Battery);
        Assert.Contains("No current blocker", recovered.Latch);
    }

    private static ClientSnapshot Snapshot(int flags, ushort age = 0)
    {
        var status = new VehicleStatus(1, 100, SafetyState.EmergencyStopLatched, MovementOwner.Pc,
            ControlMode.None, 1, 0, 0, 0, 0, BuoyancyAction.EmergencyEvacuation, ActionStatus.Unavailable,
            SafetyCause.Startup, EstimatedBuoyancy.Unknown, AuthorizedBuoyancyTarget.None, 0, 0);
        var sample = new TelemetryRecord((MeasurementId)13, TelemetryQuality.Valid, age, flags);
        return new(ConnectionState.Connected, true, true, status, null, true,
            new Dictionary<MeasurementId, ReceivedMeasurement>
            {
                [sample.MeasurementId] = new(sample, TimeProvider.System.GetTimestamp())
            }, null, null, null) { TicketFresh = true };
    }

    /// <summary>Sensor reporting remains independent from emergency authorization.</summary>
    [Fact]
    public void Distinguishes_stop_sources_and_sensor_health()
    {
        var shield = BenchDiagnostics.Read(Snapshot(0x1FA01), TimeProvider.System, 1000);
        Assert.Contains("PCA9685", shield.Latch);
        Assert.Equal("Closed", shield.Stop);
        Assert.Contains("attitude ready", shield.Motion);
        Assert.Contains("incomplete", shield.Battery);
        var stop = BenchDiagnostics.Read(Snapshot(0x601), TimeProvider.System, 1000);
        Assert.Contains("D29", stop.Latch);
        Assert.DoesNotContain("PCA9685", stop.Latch);
        Assert.Contains("No current blocker", BenchDiagnostics.Read(Snapshot(0x11200), TimeProvider.System, 1000).Latch);
    }

    /// <summary>Unverified telemetry cannot appear as healthy switches or a clearable latch.</summary>
    [Fact]
    public void Missing_or_expired_flags_show_unknown()
    {
        var old = Snapshot(0x200) with { Capabilities = new(1, 1, 7, 0, 4095, 50, 500, 50, 500, 1000, 50) };
        Assert.Contains("does not advertise", BenchDiagnostics.Read(old, TimeProvider.System, 1000).Latch);
        foreach (var snapshot in new[] { Snapshot(0x200, 1000), Snapshot(0x200) with { StatusFresh = false }, Snapshot(-1) })
        {
            var view = BenchDiagnostics.Read(snapshot, TimeProvider.System, 1000);
            Assert.Equal("Unknown", view.Shield);
            Assert.Equal("Unknown", view.Stop);
            Assert.DoesNotContain("No current blocker", view.Latch);
        }
    }
}
