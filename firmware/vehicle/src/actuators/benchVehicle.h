#ifndef BAJOLS_FIRMWARE_VEHICLE_BENCH_VEHICLE_H_
#define BAJOLS_FIRMWARE_VEHICLE_BENCH_VEHICLE_H_

#if defined(BAJOLS_BCP_ENABLE_BENCH_CONTROL)

#include <BajolsMonitor.h>

#include "actuatorHardware.h"
#if defined(BAJOLS_DEPTH_BUOYANCY)
#include "ballastTrim.h"
#endif

namespace bajols {
namespace vehicle {

// Dry-bench Mega IO. The BCP runtime owns session authorization and latching.
class BenchHardware {
 public:
  // Initializes the switches and centers the shield outputs with thrust off.
  void Begin();
  // Samples physical inputs before serial processing and removes thrust
  // immediately on physical stop or loss of ownership.
  void ReadInputs(bcp::MonitoringRuntime& runtime, uint32_t now);
  // Applies only the authorized output intent from the current runtime step.
#if defined(BAJOLS_DEPTH_BUOYANCY)
  bool PcSelected() const { return switch_flags_ & bcp::diagnostic::kOwnerClosed; }
  void ApplyTrim(bcp::MonitoringRuntime& runtime, const bcp::TelemetryRecord& depth, uint32_t now);
#else
  void Apply(const bcp::ControlOutputs& outputs);
#endif
  bool RpmEstimateAvailable() const { return !actuators_.Failed(); }
  int32_t EstimatedRpm() const;
  uint32_t Diagnostics() const {
    return switch_flags_ | (actuators_.Failed() ? bcp::diagnostic::kShieldFailed : 0);
  }

 private:
#if defined(BAJOLS_DEPTH_BUOYANCY)
  BallastTrim trim_;
#endif
  void Drive(const bcp::ControlOutputs& outputs, legacy::Direction pump);
  ActuatorHardware actuators_;
  uint32_t switch_flags_ = 0;
  bool stop_during_boot_ = false;
  uint32_t next_shield_check_at_ = 0;
};

}  // namespace vehicle
}  // namespace bajols

#endif  // BAJOLS_BCP_ENABLE_BENCH_CONTROL
#endif  // BAJOLS_FIRMWARE_VEHICLE_BENCH_VEHICLE_H_
