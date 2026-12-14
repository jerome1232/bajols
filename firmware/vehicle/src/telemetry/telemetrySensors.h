#ifndef BAJOLS_FIRMWARE_VEHICLE_TELEMETRY_SENSORS_H_
#define BAJOLS_FIRMWARE_VEHICLE_TELEMETRY_SENSORS_H_

#include <BajolsProtocol.h>

#if defined(BAJOLS_INA219_SHUNT_UOHM) && defined(BAJOLS_INA228_SHUNT_UOHM)
#error "Select one battery monitor: INA219 or INA228."
#endif

namespace bajols {
namespace vehicle {

void BeginTelemetrySensors();
uint32_t BatteryDiagnostics(const bcp::TelemetryRecord& voltage);
void ReadTelemetrySensors(bcp::Telemetry& telemetry);

}  // namespace vehicle
}  // namespace bajols
#endif
