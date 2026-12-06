#ifndef BAJOLS_FIRMWARE_VEHICLE_BCP_VEHICLE_H_
#define BAJOLS_FIRMWARE_VEHICLE_BCP_VEHICLE_H_

namespace bajols {
namespace vehicle {
// Starts actuator-disabled BCP integration without provisioning or blocking.
void Begin();
// Services bounded transport and persistence, publishing explicit instrument
// health.
void Step();
}  // namespace vehicle
}  // namespace bajols
#endif
