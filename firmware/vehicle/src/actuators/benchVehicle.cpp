#include "benchVehicle.h"

#if defined(BAJOLS_BCP_ENABLE_BENCH_CONTROL)
#include <Arduino.h>
namespace bajols {
namespace vehicle {
namespace {

constexpr uint8_t kOwnerPin = 28;
constexpr uint8_t kStopPin = 29;

constexpr uint32_t kFullDutyTicks = 4096;
#ifndef BAJOLS_FULL_DUTY_RPM
#define BAJOLS_FULL_DUTY_RPM 3000
#endif
static_assert(BAJOLS_FULL_DUTY_RPM > 0 && BAJOLS_FULL_DUTY_RPM <= 1000000,
              "Set a positive full-duty RPM estimate.");
constexpr uint32_t kShieldCheckIntervalMs = 50;

uint16_t ServoPulse(int16_t effort, uint16_t minimum_us,
                    uint16_t maximum_us) {
  // Use the configured endpoint for each side, since travel may be asymmetric.
  const int32_t span = effort < 0
      ? legacy::kServoCenterUs - minimum_us
      : maximum_us - legacy::kServoCenterUs;
  return legacy::kServoCenterUs + span * effort / bcp::kFullEffort;
}

}  // namespace

void BenchHardware::Begin() {
  // Open contacts read high. An open or broken stop loop asserts stop.
  pinMode(kOwnerPin, INPUT_PULLUP);
  pinMode(kStopPin, INPUT_PULLUP);
  stop_during_boot_ = digitalRead(kStopPin) == HIGH;

  actuators_.Begin();
  next_shield_check_at_ = millis();
}

void BenchHardware::ReadInputs(bcp::MonitoringRuntime& runtime, uint32_t now) {
  const bool stop_open = digitalRead(kStopPin) == HIGH;
  const bool pc_selected = digitalRead(kOwnerPin) == LOW;
  switch_flags_ = (pc_selected ? bcp::diagnostic::kOwnerClosed : 0) |
                  (stop_open ? bcp::diagnostic::kStopOpen : 0);
  if (stop_open || !pc_selected || actuators_.Failed()) {
    actuators_.DisableMotor();
    actuators_.SetPump(legacy::Direction::kCoast);
  }

  const bool stop_asserted = stop_open || stop_during_boot_ || actuators_.Failed();
  if (runtime.SetBenchInputs(pc_selected, stop_asserted, now)) {
    stop_during_boot_ = false;
  } else {
    // Until the runtime is ready, retain any stop seen during startup.
    stop_during_boot_ |= stop_open;
  }
}

int32_t BenchHardware::EstimatedRpm() const {
  // This reports a duty-based estimate. It does not read shaft speed.
  const uint32_t scaled_rpm =
      static_cast<uint32_t>(actuators_.MotorLevel()) * BAJOLS_FULL_DUTY_RPM;
  return (scaled_rpm + kFullDutyTicks / 2) / kFullDutyTicks;
}

#if defined(BAJOLS_DEPTH_BUOYANCY)
void BenchHardware::ApplyTrim(bcp::MonitoringRuntime& runtime,
                              const bcp::TelemetryRecord& depth, uint32_t now) {
  const auto outputs = runtime.BenchOutputs(now);
  const auto trim = trim_.Step(outputs, depth, now);
  auto pump = legacy::Direction::kCoast;
  if (outputs.buoyancy == bcp::BuoyancyAction::kEmergencyEvacuation) {
    // The session manager alone owns evacuation timing and stop interlocks.
    if (outputs.action_status == bcp::ActionStatus::kRunning)
      pump = legacy::Direction::kForward;
  } else if (outputs.buoyancy != bcp::BuoyancyAction::kNone) {
    runtime.ReportTrim(outputs.buoyancy, trim.status, trim.estimate, now);
    pump = trim.drive == TrimDrive::Empty ? legacy::Direction::kForward :
           trim.drive == TrimDrive::Fill ? legacy::Direction::kBackward :
                                           legacy::Direction::kStop;
  }
  Drive(outputs, pump);
}
#else
void BenchHardware::Apply(const bcp::ControlOutputs& outputs) {
  auto pump_direction = legacy::Direction::kStop;
  if (outputs.buoyancy == bcp::BuoyancyAction::kNone ||
      (outputs.buoyancy == bcp::BuoyancyAction::kEmergencyEvacuation &&
       outputs.action_status != bcp::ActionStatus::kRunning)) {
    pump_direction = legacy::Direction::kCoast;
  } else if (outputs.action_status == bcp::ActionStatus::kRunning) {
    switch (outputs.buoyancy) {
      case bcp::BuoyancyAction::kSeekPositive:
      case bcp::BuoyancyAction::kEmergencyEvacuation:
        pump_direction = legacy::Direction::kForward;
        break;
      case bcp::BuoyancyAction::kSeekNegative:
        pump_direction = legacy::Direction::kBackward;
        break;
      default:
        break;
    }
  }
  Drive(outputs, pump_direction);
}
#endif

void BenchHardware::Drive(const bcp::ControlOutputs& outputs, legacy::Direction pump_direction) {
  const uint32_t now = millis();
  if (static_cast<int32_t>(now - next_shield_check_at_) >= 0) {
    next_shield_check_at_ = now + kShieldCheckIntervalMs;
    actuators_.CheckShield();
  }

  const uint16_t magnitude =
      outputs.forward < 0 ? -outputs.forward : outputs.forward;
  const uint16_t ticks =
      static_cast<uint32_t>(magnitude) * kFullDutyTicks / bcp::kFullEffort;
  if (ticks == 0) {
    actuators_.DisableMotor();
  } else {
    const auto direction = outputs.forward > 0 ? legacy::Direction::kForward
                                               : legacy::Direction::kBackward;
    actuators_.SetMotor(direction, ticks);
  }
  actuators_.SetSurfaces(
      ServoPulse(outputs.yaw, legacy::kRudderMinUs, legacy::kRudderMaxUs),
      ServoPulse(outputs.dive, legacy::kDivePlaneMinUs, legacy::kDivePlaneMaxUs));

  actuators_.SetPump(pump_direction);
}

}  // namespace vehicle
}  // namespace bajols

#endif  // BAJOLS_BCP_ENABLE_BENCH_CONTROL
