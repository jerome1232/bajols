#include "BajolsMonitor.h"

#if defined(ARDUINO_ARCH_AVR)
#include <new.h>
#else
#include <new>
#endif

namespace bajols {
namespace bcp {
namespace {
// Minimum interval between telemetry publication attempts.
constexpr uint32_t kTelemetryIntervalMs = 200;
}  // namespace

MonitoringRuntime::ContextStorage::ContextStorage() : inactive(0) {}
MonitoringRuntime::ContextStorage::~ContextStorage() {}

MonitoringRuntime::Context::Context(IdentityJournal& journal,
                                    const VerifiedBootState& boot,
                                    uint32_t telemetry_mask, bool bench_control,
                                    bool object_reporting)
    : manager(Profile(telemetry_mask, bench_control, object_reporting), boot),
      endpoint(manager),
      persistence(journal, manager) {}

MonitoringRuntime::MonitoringRuntime(IdentityJournal& journal,
                                     uint32_t telemetry_mask, bool bench_control,
                                     bool object_reporting)
    : journal_(journal),
      storage_(),
      begun_(false),
      ready_(false),
      failed_(false),
      telemetry_mask_(telemetry_mask),
      bench_control_(bench_control),
      object_reporting_(object_reporting),
      telemetry_(),
      has_telemetry_(false),
      telemetry_at_(0),
      telemetry_sent_at_(0) {}

MonitoringRuntime::~MonitoringRuntime() {
  if (ready_) {
    storage_.active.~Context();
  }
}

ControllerProfile MonitoringRuntime::Profile(uint32_t telemetry_mask,
                                             bool bench_control,
                                             bool object_reporting) {
  ControllerProfile profile = {};
  profile.capabilities = {1, 0, 0, 0, telemetry_mask, kMovementIntervalMs,
                          kCommandTimeoutMs, kTicketIntervalMs, kTicketLifetimeMs,
                          kNeutralHoldMs, kNeutralTolerance};
  if (object_reporting) {
    profile.capabilities.supported_systems |= kObjectReportingSystem;
  }
  // Required structural fields, never used as real sensor calibration here.
  profile.intervention_depth_mm = 5000;
  profile.release_depth_mm = 0;
  profile.depth_stale_ms = 1;
  profile.pc_configured = true;
  if (bench_control) {
    profile.bench_control = true;
    profile.capabilities.supported_modes = 1;
    profile.capabilities.supported_axes = 7;
    profile.capabilities.supported_systems |= kBenchBallastSystems;
  }
  for (uint8_t i = 0; i < 7; ++i) {
    profile.fault_severity[i] = FaultSeverity::kBlocking;
  }
  return profile;
}

bool MonitoringRuntime::Begin() {
  if (begun_) {
    return false;
  }
  begun_ = true;
  if ((telemetry_mask_ & ~kSupportedMeasurementBits) != 0 || !journal_.BeginBoot()) {
    failed_ = true;
  }
  return !failed_;
}

void MonitoringRuntime::Step(BytePort& port, MillisecondClock& clock) {
  if (!begun_ || failed_) {
    return;
  }
  if (!ready_) {
    journal_.Step(clock.Now());
    if (journal_.State() == JournalState::kFailed) {
      failed_ = true;
      return;
    }
    if (journal_.State() != JournalState::kReady) {
      return;
    }
    VerifiedBootState boot = journal_.BootState();
    if (!boot.identity_verified) {
      failed_ = true;
      return;
    }
    new (static_cast<void*>(&storage_.active))
        Context(journal_, boot, telemetry_mask_, bench_control_, object_reporting_);
    if (camera_) storage_.active.manager.AttachCamera(*camera_);
    ready_ = true;
    return;  // Keep the final startup read separate from runtime storage work.
  }
  Context& context = storage_.active;
  context.endpoint.Step(port, clock);
  context.persistence.Step(clock.Now());
  uint32_t now = clock.Now();
  if (has_telemetry_ &&
      static_cast<uint32_t>(now - telemetry_sent_at_) >= kTelemetryIntervalMs) {
    telemetry_sent_at_ = now;
    Telemetry aged = telemetry_;
    uint32_t elapsed = now - telemetry_at_;
    // Every publication includes time spent waiting since acquisition.
    for (uint8_t i = 0; i < aged.count; ++i) {
      uint16_t age = aged.records[i].sample_age_ms;
      if (age != kUnknownAgeMs) {
        aged.records[i].sample_age_ms =
            elapsed >= static_cast<uint32_t>(kMaxKnownAgeMs) - age
                ? kMaxKnownAgeMs
                : static_cast<uint16_t>(age + elapsed);
      }
    }
    context.endpoint.PublishTelemetry(aged, now);
    if (elapsed >= kMaxKnownAgeMs) {
      // Retain an explicitly unknown-age tombstone across future clock wraps.
      for (uint8_t i = 0; i < telemetry_.count; ++i) {
        telemetry_.records[i].sample_age_ms = kUnknownAgeMs;
      }
    }
  }
}

bool MonitoringRuntime::ReadDiagnostics(uint32_t& flags) const {
  if (!ready_) return false;
  const SessionManager& manager = storage_.active.manager;
  flags = manager.EmergencyResetBlockers();
  if (manager.PendingEmergencyWrite().token == 0xFFFFFFFFUL)
    flags |= diagnostic::kTokenExhausted;
  if (journal_.State() == JournalState::kFailed ||
      !journal_.BootState().emergency_storage_healthy)
    flags |= diagnostic::kJournalFault;
  if (journal_.State() == JournalState::kEmergencyWriting)
    flags |= diagnostic::kJournalWriting;
  return true;
}

bool MonitoringRuntime::PublishObjects(const ObjectReport& report, uint32_t now) {
  return ready_ && storage_.active.endpoint.PublishObjects(report, now);
}

bool MonitoringRuntime::SetTelemetry(const Telemetry& telemetry, uint32_t now) {
  if (failed_ || telemetry.count > kMaxTelemetryRecords) {
    return false;
  }
  for (uint8_t i = 0; i < telemetry.count; ++i) {
    const auto id = telemetry.records[i].measurement_id;
    if ((telemetry_mask_ & MeasurementBit(id)) == 0) {
      return false;
    }
  }
  // The codec also checks duplicates, flags and limits before snapshot replacement.
  Packet packet = {};
  packet.header.type = MessageType::kTelemetry;
  packet.message.telemetry = telemetry;
  uint8_t wire[kMaxWireSize];
  size_t written;
  Error error;
  if (!Encode(packet, Direction::kVehicleToPc, wire, sizeof(wire), written,
              error)) {
    return false;
  }
  telemetry_ = telemetry;
  telemetry_at_ = now;
  has_telemetry_ = true;
  return true;
}

void MonitoringRuntime::Disconnect(uint32_t now) {
  if (ready_) {
    storage_.active.endpoint.Reset(now);
  }
}

bool MonitoringRuntime::GetStatus(uint32_t now, VehicleStatus& status) {
  if (!ready_) {
    return false;
  }
  status = storage_.active.manager.Status(now);
  return true;
}

bool MonitoringRuntime::SetBenchInputs(bool pc_selected, bool stop_asserted,
                                       uint32_t now) {
  if (!ready_ || !bench_control_) {
    return false;
  }
  SessionManager& manager = storage_.active.manager;
  manager.SetEmergencyInput(stop_asserted, now);
  manager.SetOwner(pc_selected ? MovementOwner::kPc : MovementOwner::kNone, now);
  return true;
}

ControlOutputs MonitoringRuntime::BenchOutputs(uint32_t now) {
  if (!ready_ || !bench_control_) {
    return {};
  }
  return storage_.active.manager.Outputs(now);
}

bool MonitoringRuntime::Failed() const { return failed_; }
}  // namespace bcp
}  // namespace bajols
