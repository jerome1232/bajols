#ifndef BAJOLS_FIRMWARE_VEHICLE_BCP_VEHICLE_H_
#define BAJOLS_FIRMWARE_VEHICLE_BCP_VEHICLE_H_

namespace bajols {
namespace vehicle {
// Initializes the selected peripherals and opens existing identity storage.
void Begin();
// Services bounded transport and persistence, publishing explicit instrument
// health.
void Step();
}  // namespace vehicle
}  // namespace bajols
#endif
