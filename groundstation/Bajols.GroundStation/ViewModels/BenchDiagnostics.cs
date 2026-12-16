using Bajols.Communication;
using Bajols.Protocol;

namespace Bajols.GroundStation.ViewModels;

[Flags]
internal enum BenchFlags
{
    StopAsserted = 1 << 0,
    EvacuationPending = 1 << 1,
    ResetPending = 1 << 2,
    ServiceRequired = 1 << 3,
    WritePending = 1 << 4,
    NotLatched = 1 << 5,
    TokenExhausted = 1 << 6,
    JournalFault = 1 << 7,
    JournalWriting = 1 << 8,
    OwnerClosed = 1 << 9,
    StopOpen = 1 << 10,
    ShieldFailed = 1 << 11,
    MpuEnabled = 1 << 12,
    MpuFresh = 1 << 13,
    TiltReady = 1 << 14,
    CompassFresh = 1 << 15,
    Ina228Enabled = 1 << 16,
    Ina228Responding = 1 << 17,
    VoltageFresh = 1 << 18,
    BatteryInhibit = 1 << 19,
    BatteryTrip = 1 << 20,
}

internal sealed record BenchDiagnostics(string Link, string Latch, string Owner = "Unknown",
    string Stop = "Unknown", string Shield = "Unknown", string Journal = "Unknown",
    string Motion = "Unknown", string Compass = "Unknown", string Battery = "Unknown")
{
    internal static BenchDiagnostics Read(ClientSnapshot? snapshot, TimeProvider clock, int freshnessMs)
    {
        if (snapshot is not { SessionEstablished: true, StatusFresh: true, Status: { } status })
        {
            return new("No confirmed status", "Waiting for a live vehicle session.");
        }

        const MeasurementId id = MeasurementId.BenchDiagnostics;
        if (snapshot.Capabilities is { } caps && (caps.SupportedTelemetry & (1u << ((int)id - 1))) == 0)
        {
            return new("Diagnostics unavailable", "This vehicle does not advertise bench diagnostics. Check the firmware build.");
        }

        if (!snapshot.Measurements.TryGetValue(id, out var sample))
        {
            return new("Waiting for telemetry", "No diagnostic sample received yet.");
        }

        var record = sample.Record;
        var age = clock.GetElapsedTime(sample.ReceivedAt).TotalMilliseconds + record.SampleAgeMs;
        if (record.QualityFlags != TelemetryQuality.Valid || record.SampleAgeMs == ushort.MaxValue ||
            age < 0 || age >= freshnessMs || (record.Value & ~0x1fffff) != 0)
        {
            return new("Stale or invalid diagnostics", "Waiting for a fresh, supported sample.");
        }

        var flags = (BenchFlags)record.Value;
        bool Has(BenchFlags bits) => (flags & bits) != 0;
        var reasons = new List<string>();
        void Block(bool condition, string reason)
        {
            if (condition)
            {
                reasons.Add(reason);
            }
        }

        string latch;
        if (status.HasUnknownControlValues || !snapshot.CompatibleCapabilities)
        {
            latch = "Control status or capabilities are unsupported.";
        }
        else if (Has(BenchFlags.NotLatched) != (status.SafetyState != SafetyState.EmergencyStopLatched))
        {
            latch = "Status changed. Waiting for matching telemetry.";
        }
        else if (Has(BenchFlags.NotLatched))
        {
            latch = "Emergency latch is clear.";
        }
        else
        {
            Block(Has(BenchFlags.BatteryInhibit), "Waiting for sustained healthy pack voltage.");
            Block(!snapshot.TicketFresh, "Waiting for a fresh control ticket.");
            Block(!Has(BenchFlags.OwnerClosed) || status.MovementOwner != MovementOwner.Pc, "PC control is not selected.");
            Block(Has(BenchFlags.StopOpen), "D29 stop loop is open.");
            Block(Has(BenchFlags.ShieldFailed), "PCA9685 fault asserts stop. Check the shield and restart after repair.");
            Block(Has(BenchFlags.StopAsserted) && !Has(BenchFlags.StopOpen | BenchFlags.ShieldFailed), "Vehicle stop input remains asserted.");
            Block(Has(BenchFlags.EvacuationPending) || status.BuoyancyAction != BuoyancyAction.EmergencyEvacuation ||
                status.BuoyancyActionStatus is not (ActionStatus.Completed or ActionStatus.Failed or ActionStatus.Unavailable),
                "Waiting for emergency evacuation to end.");
            Block(Has(BenchFlags.JournalFault), "EEPROM emergency journal failed verification.");
            Block(Has(BenchFlags.ServiceRequired) && !Has(BenchFlags.JournalFault), "Controller requires service.");
            Block(Has(BenchFlags.TokenExhausted), "Emergency write counter exhausted.");
            Block(Has(BenchFlags.ResetPending), "Awaiting verification of the clear request.");
            Block(Has(BenchFlags.WritePending | BenchFlags.JournalWriting) && !Has(BenchFlags.ResetPending), "Emergency journal write pending.");
            latch = reasons.Count == 0 ? "No current blocker reported. Clear requests are verified by the vehicle." :
                string.Join("\n", reasons);
        }

        return new($"Live · sample age {age:0} ms", latch,
            Has(BenchFlags.OwnerClosed) ? "Closed · PC selected" : "Open · PC deselected",
            Has(BenchFlags.StopOpen) ? "Open · stop asserted" : "Closed",
            Has(BenchFlags.ShieldFailed) ? "Fault latched" : "No shield fault",
            Has(BenchFlags.JournalFault) ? "Verification failed" :
                Has(BenchFlags.JournalWriting | BenchFlags.WritePending) ? "Write pending" : "Verified · idle",
            !Has(BenchFlags.MpuEnabled) ? "Not configured" : !Has(BenchFlags.MpuFresh) ? "No recent motion sample" :
                Has(BenchFlags.TiltReady) ? "Receiving · attitude ready" : "Receiving · awaiting gyro reference",
            !Has(BenchFlags.MpuEnabled) ? "Not configured" : Has(BenchFlags.CompassFresh) ? "Receiving" : "No recent field sample",
            Has(BenchFlags.BatteryTrip) ? "Critical voltage triggered emergency stop" :
            Has(BenchFlags.BatteryInhibit) ? "Arm inhibited · check pack voltage and monitor" :
            !Has(BenchFlags.Ina228Enabled) ? "Not configured" : !Has(BenchFlags.Ina228Responding) ? "Setup or register read incomplete" :
                Has(BenchFlags.VoltageFresh) ? "Responding · voltage ready" : "Responding · voltage unavailable");
    }
}
