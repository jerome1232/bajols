#include "telemetrySensors.h"

#include <Arduino.h>
#include <math.h>

#if defined(BAJOLS_INA219_SHUNT_UOHM) || defined(BAJOLS_INA228_SHUNT_UOHM) || defined(BAJOLS_MPU6500_ADDRESS)
#include <Wire.h>
#endif

namespace bajols {
namespace vehicle {
namespace {
constexpr uint8_t kValid = 1;
constexpr uint8_t kSensorFault = 8;

#if defined(BAJOLS_INA219_SHUNT_UOHM)
#ifndef BAJOLS_INA219_ADDRESS
#define BAJOLS_INA219_ADDRESS 0x41
#endif
static_assert(BAJOLS_INA219_ADDRESS >= 0x40 && BAJOLS_INA219_ADDRESS <= 0x4F,
              "Use the INA219's strapped I2C address.");
#if defined(BAJOLS_BCP_ENABLE_BENCH_CONTROL)
static_assert(BAJOLS_INA219_ADDRESS != 0x40,
              "The bench PWM shield already uses I2C address 0x40.");
#endif
static_assert(BAJOLS_INA219_SHUNT_UOHM > 0 && BAJOLS_INA219_SHUNT_UOHM <= 1000000,
              "Set the INA219 shunt resistance in microohms (1 to 1000000).");
constexpr uint8_t kAddress = BAJOLS_INA219_ADDRESS;
#elif defined(BAJOLS_INA228_SHUNT_UOHM)
#ifndef BAJOLS_INA228_ADDRESS
#define BAJOLS_INA228_ADDRESS 0x40
#endif
static_assert(BAJOLS_INA228_ADDRESS >= 0x40 && BAJOLS_INA228_ADDRESS <= 0x4F,
              "Use the INA228's strapped I2C address.");
#if defined(BAJOLS_BCP_ENABLE_BENCH_CONTROL)
static_assert(BAJOLS_INA228_ADDRESS != 0x40,
              "The bench PWM shield already uses I2C address 0x40.");
#endif
static_assert(BAJOLS_INA228_SHUNT_UOHM > 0 && BAJOLS_INA228_SHUNT_UOHM < 2500,
              "The 1 mA current LSB requires a shunt below 2500 microohms.");
constexpr uint8_t kAddress = BAJOLS_INA228_ADDRESS;
#endif

#if defined(BAJOLS_INA219_SHUNT_UOHM) || defined(BAJOLS_INA228_SHUNT_UOHM)
bool ReadRegister(uint8_t reg, uint8_t size, uint64_t& value) {
  Wire.beginTransmission(kAddress);
  Wire.write(reg);
  if (Wire.endTransmission(false) != 0 ||
      Wire.requestFrom(kAddress, size) != size) {
    return false;
  }
  value = 0;
  // The INA devices send the most significant byte first.
  for (uint8_t i = 0; i < size; ++i) {
    value = (value << 8) | static_cast<uint8_t>(Wire.read());
  }
  return true;
}

bool WriteRegister(uint8_t reg, uint16_t value) {
  Wire.beginTransmission(kAddress);
  Wire.write(reg);
  Wire.write(static_cast<uint8_t>(value >> 8));
  Wire.write(static_cast<uint8_t>(value));
  return Wire.endTransmission() == 0;
}

int64_t SignedValue(uint64_t raw, uint8_t bits) {
  // Sign-extend a packed two's-complement register.
  const uint64_t sign = 1ULL << (bits - 1);
  return static_cast<int64_t>(raw ^ sign) - static_cast<int64_t>(sign);
}
#endif

#if defined(BAJOLS_INA219_SHUNT_UOHM)
constexpr uint8_t kConfig = 0x00;
constexpr uint8_t kShuntVoltage = 0x01;
constexpr uint8_t kBusVoltage = 0x02;
constexpr uint16_t kConversionReady = 0x0002;
// Continuous bus and shunt conversions, ±320 mV shunt range, 128-sample
// shunt averaging (~68 ms) to smooth the 50 Hz motor PWM.
constexpr uint16_t kContinuous = 0x39FF;
constexpr int32_t kShuntRangeCounts = 32000;
constexpr int32_t kShuntMicroOhms = BAJOLS_INA219_SHUNT_UOHM;

void ReadBattery(bcp::TelemetryRecord& voltage, bcp::Telemetry& telemetry) {
  auto& current = telemetry.records[telemetry.count++];
  current = {bcp::MeasurementId::kBatteryCurrent, kSensorFault,
             bcp::kUnknownAgeMs, 0};

  uint64_t config;
  if (!ReadRegister(kConfig, 2, config)) {
    return;
  }
  if (config != kContinuous) {
    // Reapply the setup after power-up or a sensor reset. Read next cycle.
    WriteRegister(kConfig, kContinuous);
    return;
  }
  uint64_t bus;
  if (!ReadRegister(kBusVoltage, 2, bus) || (bus & kConversionReady) == 0) {
    return;
  }
  // The bus-voltage ADC measures the load side (IN−), 4 mV per count.
  voltage = {voltage.measurement_id, kValid, 0,
             static_cast<int32_t>((bus >> 3) * 4)};

  uint64_t shunt;
  if (!ReadRegister(kShuntVoltage, 2, shunt)) {
    return;
  }
  const int32_t counts = static_cast<int32_t>(SignedValue(shunt, 16));
  if (counts <= -kShuntRangeCounts || counts >= kShuntRangeCounts) {
    return;  // A saturated shunt conversion cannot give a reliable current.
  }
  // The signed shunt ADC is 10 µV/count. Apply Ohm's law and round to mA.
  const int32_t scaled = counts * 10000L;
  const int32_t rounding = scaled < 0 ? -kShuntMicroOhms / 2 : kShuntMicroOhms / 2;
  current = {current.measurement_id, kValid, 0,
             (scaled + rounding) / kShuntMicroOhms};
}
#elif defined(BAJOLS_INA228_SHUNT_UOHM)
constexpr uint8_t kConfig = 0x00;
constexpr uint8_t kAdcConfig = 0x01;
constexpr uint8_t kShuntCal = 0x02;
constexpr uint8_t kBusVoltage = 0x05;
constexpr uint8_t kCurrent = 0x07;
constexpr uint8_t kEnergy = 0x09;
constexpr uint8_t kCharge = 0x0A;
constexpr uint8_t kDiagnostics = 0x0B;
constexpr uint8_t kDeviceId = 0x3F;
constexpr uint16_t kConversionReady = 0x0001;
constexpr uint16_t kMathOverflow = 0x0200;
constexpr uint16_t kAccumulatorFaults = 0x0E00;
constexpr uint16_t kContinuous = 0xBB6A;  // Bus and shunt, 1052 us, 16 averages.
constexpr uint16_t kCalibration =
    static_cast<uint16_t>(13.1072 * BAJOLS_INA228_SHUNT_UOHM + 0.5);
bool battery_initialized = false;
bool battery_totals_valid = true;
bool ina_responding = false;

void ReadBattery(bcp::TelemetryRecord& voltage, bcp::Telemetry& telemetry) {
  auto& current = telemetry.records[telemetry.count++];
  ina_responding = false;
  auto& charge = telemetry.records[telemetry.count++];
  auto& energy = telemetry.records[telemetry.count++];
  current = {bcp::MeasurementId::kBatteryCurrent, kSensorFault,
             bcp::kUnknownAgeMs, 0};
  charge = {bcp::MeasurementId::kBatteryChargeUsed, kSensorFault,
            bcp::kUnknownAgeMs, 0};
  energy = {bcp::MeasurementId::kBatteryEnergyUsed, kSensorFault,
            bcp::kUnknownAgeMs, 0};

  if (!battery_initialized) {
    uint64_t device;
    // Pause conversions while setting the shunt scale and clearing the totals.
    battery_initialized = ReadRegister(kDeviceId, 2, device) &&
        (device >> 4) == 0x228 && WriteRegister(kAdcConfig, 0) &&
        WriteRegister(kShuntCal, kCalibration) && WriteRegister(kConfig, 0x4000) &&
        WriteRegister(kAdcConfig, kContinuous);
    return;  // Allow the first conversion to finish before reporting.
  }

  uint64_t adc_config;
  uint64_t diagnostics;
  uint64_t raw;
  if (!ReadRegister(kAdcConfig, 2, adc_config) ||
      !ReadRegister(kDiagnostics, 2, diagnostics) ||
      !ReadRegister(kBusVoltage, 3, raw)) {
    return;
  }
  ina_responding = true;
  if (adc_config != kContinuous) {
    // A sensor reset loses the onboard totals. Restore live readings only.
    battery_initialized = false;
    battery_totals_valid = false;
    return;
  }
  if ((diagnostics & kConversionReady) == 0) {
    return;
  }
  // Bus voltage is a left-aligned 20-bit value at 195.3125 µV per count.
  const uint64_t voltage_counts = raw >> 4;
  voltage = {voltage.measurement_id, kValid, 0,
             static_cast<int32_t>((voltage_counts * 25 + 64) / 128)};
  if ((diagnostics & kAccumulatorFaults) != 0) {
    battery_totals_valid = false;
  }
  if ((diagnostics & kMathOverflow) == 0 && ReadRegister(kCurrent, 3, raw)) {
    current = {current.measurement_id, kValid, 0,
               static_cast<int32_t>(SignedValue(raw >> 4, 20))};
  }
  if (battery_totals_valid && ReadRegister(kCharge, 5, raw)) {
    // 1 mC per count, 3600 mC per mAh.
    charge = {charge.measurement_id, kValid, 0,
              static_cast<int32_t>(SignedValue(raw, 40) / 3600)};
  }
  if (battery_totals_valid && ReadRegister(kEnergy, 5, raw)) {
    // 0.0512 J per count, 3.6 J per mWh.
    const uint64_t milliwatt_hours = raw * 16 / 1125;
    if (milliwatt_hours <= INT32_MAX) {
      energy = {energy.measurement_id, kValid, 0,
                static_cast<int32_t>(milliwatt_hours)};
    }
  }
}
#endif

#if defined(BAJOLS_DEPTH_ADC_PIN) && !defined(BAJOLS_BCP_DEMO_TELEMETRY)
constexpr int kSurfaceCounts = BAJOLS_DEPTH_SURFACE_COUNTS;
constexpr int kSpanCounts = BAJOLS_DEPTH_SPAN_COUNTS;
constexpr int32_t kSpanPa = BAJOLS_DEPTH_SPAN_PA;
#if defined(ARDUINO_ARCH_ESP32)
constexpr int kAdcMax = 4095;
#else
constexpr int kAdcMax = 1023;
#endif
// The reference reading represents the surface and the span reading represents
// a positive applied differential pressure. A reversed slope is supported.
static_assert(kSurfaceCounts > 0 && kSurfaceCounts < kAdcMax &&
                  kSpanCounts > 0 && kSpanCounts < kAdcMax &&
                  kSpanCounts != kSurfaceCounts && kSpanPa > 0 && kSpanPa <= 40000,
              "Set measured XGZP040 ADC points and a positive span up to 40 kPa.");

void ReadDepth(bcp::TelemetryRecord& depth) {
  const int reading = analogRead(BAJOLS_DEPTH_ADC_PIN);
  if (reading <= 0 || reading >= kAdcMax) {
    return;
  }
  const float pressure_pa = static_cast<float>(reading - kSurfaceCounts) *
                            kSpanPa / (kSpanCounts - kSurfaceCounts);
  constexpr float kFreshwaterPaPerMm = 9.80665f;
  constexpr float kSurfaceTolerancePa = 200.0f;
  if (pressure_pa < -kSurfaceTolerancePa || pressure_pa > 40000.0f) {
    return;
  }
  // Treat a small negative offset at the surface as zero depth.
  const int32_t depth_mm = pressure_pa <= 0
      ? 0
      : static_cast<int32_t>(lroundf(pressure_pa / kFreshwaterPaPerMm));
  depth = {depth.measurement_id, kValid, 0, depth_mm};
}
#endif
}  // namespace

uint32_t BatteryDiagnostics(const bcp::TelemetryRecord& voltage) {
#if defined(BAJOLS_INA228_SHUNT_UOHM)
  using namespace bcp::diagnostic;
  return kIna228Enabled | (ina_responding ? kIna228Responding : 0) |
         (voltage.quality_flags == kValid ? kVoltageFresh : 0);
#else
  (void)voltage;
  return 0;
#endif
}

void BeginTelemetrySensors() {
  // In the bench build, the PWM shield already initializes the shared bus.
#if (defined(BAJOLS_INA219_SHUNT_UOHM) || defined(BAJOLS_INA228_SHUNT_UOHM) || \
     defined(BAJOLS_MPU6500_ADDRESS)) && \
    !defined(BAJOLS_BCP_ENABLE_BENCH_CONTROL)
  Wire.begin();
#if defined(WIRE_HAS_TIMEOUT)
  Wire.setWireTimeout(2500, true);
#elif defined(ARDUINO_ARCH_ESP32)
  Wire.setTimeOut(3);
#endif
#endif
}

void ReadTelemetrySensors(bcp::Telemetry& telemetry) {
#if defined(BAJOLS_INA219_SHUNT_UOHM) || defined(BAJOLS_INA228_SHUNT_UOHM)
  ReadBattery(telemetry.records[1], telemetry);
#endif
#if defined(BAJOLS_DEPTH_ADC_PIN) && !defined(BAJOLS_BCP_DEMO_TELEMETRY)
  ReadDepth(telemetry.records[0]);
#endif
  (void)telemetry;
}

}  // namespace vehicle
}  // namespace bajols
