#ifndef BAJOLS_FIRMWARE_VEHICLE_MPU_ATTITUDE_H_
#define BAJOLS_FIRMWARE_VEHICLE_MPU_ATTITUDE_H_

#include <BajolsProtocol.h>

namespace bajols {
namespace vehicle {

#if defined(BAJOLS_MPU_USB_CALIBRATION)
bool CalibrationMode(uint32_t now);
#endif
uint32_t ImuDiagnostics(uint32_t now);
void StepImuAttitude(uint32_t now);
bcp::TelemetryRecord ReadRelativeYaw(uint32_t now);
bcp::TelemetryRecord ReadMagneticHeading(uint32_t now);
bcp::TelemetryRecord ReadImuRoll(uint32_t now);
bcp::TelemetryRecord ReadImuPitch(uint32_t now);

}  // namespace vehicle
}  // namespace bajols
#endif
