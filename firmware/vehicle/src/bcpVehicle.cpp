#include "bcpVehicle.h"

#include <BajolsArduinoSerial.h>
#include <BajolsBoardStorage.h>
#include <BajolsMonitor.h>
#include "telemetry/benchCamera.h"

#if defined(BAJOLS_DEPTH_BUOYANCY)
#if !defined(BAJOLS_MS5837_30BA) || !defined(BAJOLS_BCP_ENABLE_BENCH_CONTROL) || \
    defined(BAJOLS_BCP_DEMO_TELEMETRY) || defined(BAJOLS_DEPTH_ADC_PIN)
#error "Depth trim requires the Mega actuator profile with MS5837-30BA as its only depth source."
#endif
#include "telemetry/surfaceDepth.h"
#endif

#include "telemetry/telemetrySensors.h"
#if defined(BAJOLS_MS5837_30BA)
#include <Wire.h>
#include "telemetry/ms5837.h"
#endif

#if defined(BAJOLS_MPU6500_ADDRESS)
#if defined(BAJOLS_BCP_DEMO_TELEMETRY)
#error "Select either the MPU attitude sensor or demo telemetry."
#endif
#include "telemetry/mpuAttitude.h"
#endif

#if defined(BAJOLS_BCP_ENABLE_BENCH_CONTROL)
#if !defined(__AVR_ATmega2560__) || !defined(BAJOLS_BCP_ENABLE_EEPROM_WRITES)
#error "BCP bench control requires the Mega 2560 and writable identity storage."
#endif
#include "actuators/benchVehicle.h"
#include "telemetry/frontSonar.h"
#endif

#if defined(BAJOLS_BCP_DEMO_TELEMETRY)
#ifndef BAJOLS_BCP_DEMO_DEPTH_MM
#define BAJOLS_BCP_DEMO_DEPTH_MM 2000
#endif
static_assert(BAJOLS_BCP_DEMO_DEPTH_MM >= 0 &&
                  BAJOLS_BCP_DEMO_DEPTH_MM <= INT32_MAX,
              "Simulated depth must fit a nonnegative BCP millimetre value.");
#elif defined(BAJOLS_BCP_DEMO_DEPTH_MM)
#error "BAJOLS_BCP_DEMO_DEPTH_MM requires BAJOLS_BCP_DEMO_TELEMETRY."
#endif

#if defined(BAJOLS_BCP_ENABLE_EEPROM_WRITES)
#if !defined(BAJOLS_BCP_EEPROM_BASE) || !defined(BAJOLS_BCP_WRITE_TIMEOUT_MS)
#error "Writable BCP builds require an explicit EEPROM base and byte timeout."
#endif
#else
#ifndef BAJOLS_BCP_EEPROM_BASE
#define BAJOLS_BCP_EEPROM_BASE 0
#endif
#ifndef BAJOLS_BCP_WRITE_TIMEOUT_MS
#define BAJOLS_BCP_WRITE_TIMEOUT_MS 10
#endif
#endif

static_assert(
    BAJOLS_BCP_EEPROM_BASE >= 0 &&
        BAJOLS_BCP_EEPROM_BASE <= bajols::bcp::kBoardStorageCapacity -
                                      bajols::bcp::IdentityJournal::kWindowSize,
    "The journal window must fit board storage; ESP32 uses logical base zero.");
static_assert(BAJOLS_BCP_WRITE_TIMEOUT_MS > 0 &&
                  BAJOLS_BCP_WRITE_TIMEOUT_MS < 32768,
              "The EEPROM byte timeout must fit wrap-safe bounds.");

namespace bajols {
namespace vehicle {
namespace {
namespace bcp = bajols::bcp;
using bcp::MeasurementId;

constexpr uint32_t kSampleIntervalMs = 200;

#if defined(BAJOLS_BCP_ENABLE_EEPROM_WRITES)
// Deliberate build opt-in; no automatic provisioning is performed.
constexpr bool kWritesEnabled = true;
#else
// Default firmware never starts an EEPROM write, including boot-counter
// updates.
constexpr bool kWritesEnabled = false;
#endif
// The mask advertises report types. Each record carries its own sensor health.
constexpr uint32_t kBaseTelemetryMask =
    bcp::MeasurementBit(MeasurementId::kDepth) |
    bcp::MeasurementBit(MeasurementId::kSupplyVoltage) |
    bcp::MeasurementBit(MeasurementId::kHeading) |
    bcp::MeasurementBit(MeasurementId::kPitch);

#if defined(BAJOLS_BCP_ENABLE_BENCH_CONTROL) && \
    !defined(BAJOLS_INA219_SHUNT_UOHM) && !defined(BAJOLS_INA228_SHUNT_UOHM)
constexpr bool kSimulateBenchBattery = true;
#else
constexpr bool kSimulateBenchBattery = false;
#endif
constexpr uint32_t kFullBatteryTelemetryMask =
    bcp::MeasurementBit(MeasurementId::kBatteryCurrent) |
    bcp::MeasurementBit(MeasurementId::kBatteryChargeUsed);
#if defined(BAJOLS_INA228_SHUNT_UOHM)
constexpr uint32_t kBatteryTelemetryMask =
    kFullBatteryTelemetryMask;
#elif defined(BAJOLS_INA219_SHUNT_UOHM)
constexpr uint32_t kBatteryTelemetryMask =
    bcp::MeasurementBit(MeasurementId::kBatteryCurrent);
#else
constexpr uint32_t kBatteryTelemetryMask =
    kSimulateBenchBattery ? kFullBatteryTelemetryMask : 0;
#endif
#if defined(BAJOLS_BCP_ENABLE_BENCH_CONTROL)
constexpr uint32_t kBenchTelemetryMask =
    bcp::MeasurementBit(MeasurementId::kPropulsionRpm) |
    bcp::MeasurementBit(MeasurementId::kBenchDiagnostics);
#else
constexpr uint32_t kBenchTelemetryMask = 0;
#endif
#if defined(BAJOLS_MPU6500_ADDRESS)
constexpr uint32_t kImuTelemetryMask =
    bcp::MeasurementBit(MeasurementId::kRelativeYaw) |
    bcp::MeasurementBit(MeasurementId::kRoll);
#else
constexpr uint32_t kImuTelemetryMask = 0;
#endif
#if defined(BAJOLS_MS5837_30BA)
#if defined(BAJOLS_DEPTH_BUOYANCY)
constexpr uint8_t kSurfacePin = 27;
SurfaceDepth depth;
Ms5837<TwoWire, true> water_sensor(Wire);
#else
Ms5837<TwoWire> water_sensor(Wire);
#endif
constexpr uint32_t kTemperatureMask = bcp::MeasurementBit(MeasurementId::kWaterTemperature);
#else
constexpr uint32_t kTemperatureMask = 0;
#endif
constexpr uint32_t kTelemetryMask = kTemperatureMask |
    kBaseTelemetryMask | kBatteryTelemetryMask | kBenchTelemetryMask | kImuTelemetryMask;
// Acquire emits at most one record per advertised measurement.
static_assert(__builtin_popcountl(kTelemetryMask) <= bcp::kMaxTelemetryRecords,
              "Too many measurements for one BCP snapshot.");
// BCP SensorFault bit; never accompanied by Valid for unavailable instruments.
constexpr uint8_t kUnavailableQuality = 8;
// BCP Valid and Simulated bits.
constexpr uint8_t kDemoQuality = 3;
// Exclusive, explicitly bounded journal ownership.
bcp::BoardStorage storage(BAJOLS_BCP_EEPROM_BASE,
                          bcp::IdentityJournal::kWindowSize, kWritesEnabled);
// Identity verification and durable boot/latch state precede session creation.
bcp::IdentityJournal journal(storage, BAJOLS_BCP_EEPROM_BASE,
                             BAJOLS_BCP_WRITE_TIMEOUT_MS);
#if defined(BAJOLS_BCP_ENABLE_BENCH_CONTROL)
bcp::MonitoringRuntime runtime(journal, kTelemetryMask, true, true);
BenchHardware bench_hardware;
FrontSonar front_sonar(Serial3);
#else
bcp::MonitoringRuntime runtime(journal, kTelemetryMask);
#endif
// The selected port is reserved for binary BCP.
#if defined(BAJOLS_BCP_USE_SERIAL1)
#if !defined(__AVR_ATmega2560__)
#error "BAJOLS_BCP_USE_SERIAL1 requires the Mega 2560."
#endif
auto& bcp_serial = Serial1;
#else
auto& bcp_serial = Serial;
#endif
#if defined(BAJOLS_MPU_USB_CALIBRATION)
#if !defined(BAJOLS_MPU6500_ADDRESS) || !defined(BAJOLS_BCP_ENABLE_EEPROM_WRITES) || !defined(__AVR_ATmega2560__) || defined(BAJOLS_BCP_USE_SERIAL1)
#error "USB calibration requires writable Mega USB firmware with an MPU."
#endif
static_assert(BAJOLS_BCP_EEPROM_BASE + bcp::IdentityJournal::kWindowSize <= 2048, "Compass recording and calibration reserve EEPROM bytes 2048-4095.");
// Check the first byte before allowing the runtime to consume any USB data.
struct UsbPort : bcp::BasicArduinoSerialPort<decltype(Serial)> {
  UsbPort() : BasicArduinoSerialPort(Serial) {}
  bool selected = false;
  int Read() override { return selected ? Serial.read() : -1; }
} port;
#else
bcp::BasicArduinoSerialPort<decltype(Serial)> port(bcp_serial);
#endif
#if defined(BAJOLS_BCP_SERIAL1_DIAGNOSTICS)
#if !defined(BAJOLS_BCP_USE_SERIAL1)
#error "BAJOLS_BCP_SERIAL1_DIAGNOSTICS requires BAJOLS_BCP_USE_SERIAL1."
#endif
bool reported_serial1_rx = false;
bool reported_startup = false;
#endif
// Wrapping monotonic onboard time.
bcp::ArduinoMillisecondClock clock_source;
// Last new instrument acquisition, independent of serial transmission times.
uint32_t last_sample_at = 0;

// The sensor adapters replace depth and supply in slots 0 and 1. Keep the
// first four slots stable and append optional reports after them. A missing
// configured monitor must never silently switch to simulated battery data.
bcp::Telemetry Acquire(uint32_t now) {
  bcp::Telemetry telemetry = {};
  telemetry.count = 4;
  telemetry.records[0] = {MeasurementId::kDepth, kUnavailableQuality,
                          bcp::kUnknownAgeMs, 0};
  telemetry.records[1] = {MeasurementId::kSupplyVoltage, kUnavailableQuality,
                          bcp::kUnknownAgeMs, 0};
  telemetry.records[2] = {MeasurementId::kHeading, kUnavailableQuality,
                          bcp::kUnknownAgeMs, 0};
  telemetry.records[3] = {MeasurementId::kPitch, kUnavailableQuality,
                          bcp::kUnknownAgeMs, 0};
#if defined(BAJOLS_BCP_DEMO_TELEMETRY)
  telemetry.records[0] = {bcp::MeasurementId::kDepth, kDemoQuality, 0,
                          BAJOLS_BCP_DEMO_DEPTH_MM};
#if !defined(BAJOLS_INA219_SHUNT_UOHM) && !defined(BAJOLS_INA228_SHUNT_UOHM)
  telemetry.records[1] = {bcp::MeasurementId::kSupplyVoltage, kDemoQuality, 0,
                          12000};
#endif
  telemetry.records[2] = {bcp::MeasurementId::kHeading, kDemoQuality, 0,
                          static_cast<int32_t>((now / 100) % 36000)};
  telemetry.records[3] = {bcp::MeasurementId::kPitch, kDemoQuality, 0, 0};
#else
  (void)now;
#endif
#if defined(BAJOLS_MPU6500_ADDRESS)
  telemetry.records[telemetry.count++] = ReadRelativeYaw(now);
  telemetry.records[2] = ReadMagneticHeading(now);
  telemetry.records[3] = ReadImuPitch(now);
  telemetry.records[telemetry.count++] = ReadImuRoll(now);
#endif
  ReadTelemetrySensors(telemetry);
#if defined(BAJOLS_CRITICAL_BATTERY_MV)
  runtime.UpdateBattery(telemetry.records[1], now);
#endif
#if defined(BAJOLS_DEPTH_BUOYANCY)
  telemetry.records[0] = depth.Sample(now);
#endif
  if (kSimulateBenchBattery) {
    telemetry.records[1] = {MeasurementId::kSupplyVoltage, kDemoQuality, 0, 12000};
    telemetry.records[telemetry.count++] = {
        MeasurementId::kBatteryCurrent, kDemoQuality, 0, 1000};
    telemetry.records[telemetry.count++] = {
        MeasurementId::kBatteryChargeUsed, kDemoQuality, 0, 450};
  }
#if defined(BAJOLS_MS5837_30BA)
  telemetry.records[telemetry.count++] = water_sensor.Sample(now);
#endif
#if defined(BAJOLS_BCP_ENABLE_BENCH_CONTROL)
  auto& rpm = telemetry.records[telemetry.count++];
  rpm = {MeasurementId::kPropulsionRpm, kUnavailableQuality,
         bcp::kUnknownAgeMs, 0};
  if (bench_hardware.RpmEstimateAvailable()) {
    constexpr uint8_t kValidEstimated = 5;
    rpm = {rpm.measurement_id, kValidEstimated, 0,
           bench_hardware.EstimatedRpm()};
  }
  uint32_t flags;
  if (runtime.ReadDiagnostics(flags)) {
    flags |= bench_hardware.Diagnostics() | BatteryDiagnostics(telemetry.records[1]);
#if defined(BAJOLS_MPU6500_ADDRESS)
    flags |= ImuDiagnostics(now);
#endif
    telemetry.records[telemetry.count++] = {
        MeasurementId::kBenchDiagnostics, 1, 0, static_cast<int32_t>(flags)};
  }
#endif
  return telemetry;
}
}  // namespace

void Begin() {
#if defined(BAJOLS_BCP_SERIAL1_DIAGNOSTICS)
  Serial.begin(bcp::kSerialBaudRate);
  Serial.println(F("Sub Mega: BCP on Serial1, D18 TX / D19 RX."));
#endif
#if defined(BAJOLS_BCP_ENABLE_BENCH_CONTROL)
  bench_hardware.Begin();
  front_sonar.Begin(clock_source.Now());
#endif
#if defined(BAJOLS_DEPTH_BUOYANCY)
  pinMode(kSurfacePin, INPUT_PULLUP);
  runtime.EnableDepthControl();
#endif
#if defined(BAJOLS_CRITICAL_BATTERY_MV)
#if !defined(BAJOLS_BCP_ENABLE_BENCH_CONTROL) || (!defined(BAJOLS_INA228_SHUNT_UOHM) && !defined(BAJOLS_INA219_SHUNT_UOHM))
#error "Critical battery evacuation requires bench control and a physical voltage monitor."
#endif
  static_assert(BAJOLS_CRITICAL_BATTERY_MV > 0 && BAJOLS_CRITICAL_BATTERY_MV <= 65235,
                "Specify the critical pack voltage in millivolts.");
  runtime.EnableBatteryGuard(BAJOLS_CRITICAL_BATTERY_MV);
#endif
  BeginTelemetrySensors();
#if defined(BAJOLS_CAMERA_CS) || defined(BAJOLS_CAMERA_VC0706)
  BeginCamera(runtime);
#endif
  bcp_serial.begin(bcp::kSerialBaudRate, SERIAL_8N1);
  if (bcp::InitializeBoardStorage(storage)) {
    runtime.Begin();
#if defined(BAJOLS_BCP_SERIAL1_DIAGNOSTICS)
  } else {
    Serial.println(F("Sub Mega: board storage initialization failed."));
    reported_startup = true;
#endif
  }
}

void Step() {
#if defined(BAJOLS_MPU_USB_CALIBRATION)
  // Maintenance owns USB exclusively. Do not pass its text to the BCP decoder.
  // A normal frame or an expired startup window selects BCP for this boot.
  if (!port.selected) {
    if (CalibrationMode(millis())) return;
    if ((Serial.available() && Serial.peek() != 0xff) || millis() >= 8000) port.selected = true;
  }
#endif
  const uint32_t now = clock_source.Now();
#if defined(BAJOLS_BCP_SERIAL1_DIAGNOSTICS)
  if (!reported_serial1_rx && bcp_serial.available() > 0) {
    Serial.println(F("Sub Mega: received bytes on Serial1."));
    reported_serial1_rx = true;
  }
  if (!reported_startup) {
    bcp::VehicleStatus status;
    if (runtime.GetStatus(now, status)) {
      Serial.println(F("Sub Mega: EEPROM boot verified, BCP ready."));
      reported_startup = true;
    } else if (runtime.Failed()) {
      Serial.println(F("Sub Mega: EEPROM boot verification failed."));
      reported_startup = true;
    }
  }
#endif
#if defined(BAJOLS_BCP_ENABLE_BENCH_CONTROL)
  // Give the physical stop and owner switches priority over serial commands.
  bench_hardware.ReadInputs(runtime, now);
#endif
#if defined(BAJOLS_MPU6500_ADDRESS)
  StepImuAttitude(now);
#endif
#if defined(BAJOLS_MS5837_30BA)
  water_sensor.Step(now);
#endif
#if defined(BAJOLS_DEPTH_BUOYANCY)
  int32_t pa = 0;
  uint32_t at = 0;
  const bool valid = water_sensor.PressureSample(now, pa, at);
  depth.Step(digitalRead(kSurfacePin) == LOW, !bench_hardware.PcSelected(), valid, pa, at);
  runtime.UpdateDepth(depth.Sample(now), now);
#endif
  if (now - last_sample_at >= kSampleIntervalMs) {
    last_sample_at = now;
    runtime.SetTelemetry(Acquire(now), now);
  }
  runtime.Step(port, clock_source);
#if defined(BAJOLS_BCP_ENABLE_BENCH_CONTROL)
  // Serial and storage service take time. Recheck authorization with a fresh clock.
#if defined(BAJOLS_DEPTH_BUOYANCY)
  const uint32_t control_now = clock_source.Now();
  bench_hardware.ApplyTrim(runtime, depth.Sample(control_now), control_now);
#else
  bench_hardware.Apply(runtime.BenchOutputs(clock_source.Now()));
#endif
  bcp::ObjectReport report;
  const uint32_t sonar_now = clock_source.Now();
  if (front_sonar.Step(sonar_now, report)) {
    runtime.PublishObjects(report, sonar_now);
  }
#endif
#if defined(BAJOLS_CAMERA_CS) || defined(BAJOLS_CAMERA_VC0706)
  StepCamera(clock_source.Now());
#endif
}
}  // namespace vehicle
}  // namespace bajols
