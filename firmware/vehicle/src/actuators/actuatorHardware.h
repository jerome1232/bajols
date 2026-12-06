#ifndef BAJOLS_FIRMWARE_VEHICLE_ACTUATOR_HARDWARE_H_
#define BAJOLS_FIRMWARE_VEHICLE_ACTUATOR_HARDWARE_H_

#if defined(BAJOLS_BCP_ENABLE_BENCH_CONTROL)

#include "data_utils.h"
#include "motor.h"

namespace bajols {
namespace vehicle {

class ActuatorHardware {
 public:
  ActuatorHardware();
  void Begin();
  bool Failed() const { return failed_; }
  void CheckShield();
  void DisableMotor();
  // Shield levels are 0–4096, with 4096 selecting full on.
  void SetMotor(legacy::Direction direction, uint16_t level);
  void SetPump(legacy::Direction direction);
  void SetSurfaces(uint16_t rudder_us, uint16_t dive_plane_us);

  uint16_t MotorLevel() const { return engine_.GetSpeed(); }

 private:
  void Fail();

  legacy::HBridgePwm engine_;
  legacy::HBridgePwm pump_;
  bool failed_ = false;
  uint16_t rudder_us_ = legacy::kServoCenterUs;
  uint16_t dive_plane_us_ = legacy::kServoCenterUs;
};

}  // namespace vehicle
}  // namespace bajols

#endif  // Actuator-enabled build
#endif  // BAJOLS_FIRMWARE_VEHICLE_ACTUATOR_HARDWARE_H_
