#include "mpuAttitude.h"

#if defined(BAJOLS_MPU6500_ADDRESS)
#include <Arduino.h>
#include <Wire.h>
#ifdef BAJOLS_MPU_USB_CALIBRATION
#include <EEPROM.h>
#include <util/crc16.h>
#endif
#include <math.h>

namespace bajols {
namespace vehicle {
namespace {

static_assert(BAJOLS_MPU6500_ADDRESS == 0x68 || BAJOLS_MPU6500_ADDRESS == 0x69,
              "The MPU address must match the AD0 strap.");
constexpr uint8_t kAddress = BAJOLS_MPU6500_ADDRESS;
constexpr uint8_t kCompassAddress = 0x0C;
#ifndef BAJOLS_MPU_MAG_BIAS_UT
#define BAJOLS_MPU_MAG_BIAS_UT 0, 0, 0
#endif
constexpr uint32_t kSampleMs = 10;
constexpr uint32_t kMaxGapMs = 100;
constexpr uint16_t kBiasSamples = 200;
constexpr float kRadiansPerGyroCount = PI / (180.0f * 131.0f);
constexpr float kCentidegreesPerRadian = 18000.0f / PI;

struct Vector {
  float x, y, z;
  float Length() const { return sqrtf(x * x + y * y + z * z); }
};

struct Quaternion {
  float w, x, y, z;
};

constexpr Vector kMagBias = {BAJOLS_MPU_MAG_BIAS_UT};
#ifdef BAJOLS_MPU_USB_CALIBRATION
#include "imuCalibration.h"
#include "compassCapture.h"
#endif
enum class CompassState { Unavailable, Probe, EnterFuseMode, ReadTrim, Start, Sampling };
CompassState compass = CompassState::Unavailable;
Vector mag_trim = {};
Vector magnetic_field = {};
uint32_t last_mag_sample = 0;
bool mag_valid = false;

Quaternion pose = {1, 0, 0, 0};
Vector bias = {};
uint16_t bias_count = 0;
uint32_t last_attempt = 0;
uint32_t last_sample = 0;
bool configured = false;
bool gyro_ready = false;
bool gravity_ready = false;
Vector gravity_up = {};

bool Write(uint8_t reg, uint8_t value, uint8_t address = kAddress) {
  Wire.beginTransmission(address);
  Wire.write(reg);
  Wire.write(value);
  return Wire.endTransmission() == 0;
}

bool Read(uint8_t reg, uint8_t* bytes, uint8_t size, uint8_t address = kAddress) {
  Wire.beginTransmission(address);
  Wire.write(reg);
  if (Wire.endTransmission(false) != 0 ||
      Wire.requestFrom(address, size) != size) {
    return false;
  }
  for (uint8_t i = 0; i < size; ++i) {
    bytes[i] = static_cast<uint8_t>(Wire.read());
  }
  return true;
}

int16_t SignedWord(const uint8_t* bytes) {
  return static_cast<int16_t>((static_cast<uint16_t>(bytes[0]) << 8) | bytes[1]);
}

Vector BodyVector(const uint8_t* bytes, float scale) {
  // Mount raw X forward, raw Y starboard, raw Z down. Integrate in FLU.
  return {SignedWord(bytes) * scale, -static_cast<float>(SignedWord(bytes + 2)) * scale,
          -static_cast<float>(SignedWord(bytes + 4)) * scale};
}

void StepCompass(uint32_t now) {
  uint8_t raw[8];
  switch (compass) {
    case CompassState::Unavailable:
      return;
    case CompassState::Probe: {
      // Keep an absent compass off the 100 Hz motion sampling path.
      static uint32_t last_probe = 0;
      if (last_probe && now - last_probe < 1000) return;
      last_probe = now;
      const bool responded = Read(0x00, raw, 1, kCompassAddress);
#ifdef BAJOLS_MPU_USB_CALIBRATION
      if (calibrating) {
        Serial.print(F("AK8963 "));
        if (responded) Serial.println(raw[0], HEX);
        else Serial.println(F("NO_REPLY"));
      }
#endif
      if (responded && raw[0] == 0x48 &&
          Write(0x0A, 0, kCompassAddress)) {
        compass = CompassState::EnterFuseMode;
      }
      return;
    }
    case CompassState::EnterFuseMode:
      if (Write(0x0A, 0x0F, kCompassAddress)) {
        compass = CompassState::ReadTrim;
      } else {
        compass = CompassState::Probe;
      }
      return;
    case CompassState::ReadTrim:
      if (Read(0x10, raw, 3, kCompassAddress) &&
          Write(0x0A, 0, kCompassAddress)) {
        mag_trim = {0.15f * (1 + (raw[0] - 128) / 256.0f),
                    0.15f * (1 + (raw[1] - 128) / 256.0f),
                    0.15f * (1 + (raw[2] - 128) / 256.0f)};
        compass = CompassState::Start;
      } else {
        compass = CompassState::Probe;
      }
      return;
    case CompassState::Start:
      if (Write(0x0A, 0x16, kCompassAddress)) {
        compass = CompassState::Sampling;
      } else {
        compass = CompassState::Probe;
      }
      return;
    case CompassState::Sampling:
      if (!Read(0x02, raw, sizeof(raw), kCompassAddress)) {
        mag_valid = false;
        compass = CompassState::Probe;
        return;
      }
      if (!(raw[0] & 1)) {
        return;
      }
      if (raw[7] & 8) {
        mag_valid = false;
        return;
      }
      // The AK8963 is mounted with X/Y swapped and Z reversed relative
      // to the motion die. Transform its axes to forward, left, up.
      const auto signedLittleEndian = [&](uint8_t low) {
        return static_cast<int16_t>((static_cast<uint16_t>(raw[low + 1]) << 8) | raw[low]);
      };
      magnetic_field = {signedLittleEndian(3) * mag_trim.y - kMagBias.x,
                        -static_cast<float>(signedLittleEndian(1)) * mag_trim.x - kMagBias.y,
                        signedLittleEndian(5) * mag_trim.z - kMagBias.z};
#ifdef BAJOLS_MPU_USB_CALIBRATION
      if (!calibrating) {
        magnetic_field.x -= correction.mag[0] * .1f;
        magnetic_field.y -= correction.mag[1] * .1f;
        magnetic_field.z -= correction.mag[2] * .1f;
        magnetic_field = RotateToHull(magnetic_field);
      }
#endif
      last_mag_sample = now;
      mag_valid = true;
      return;
  }
}

Vector Up() {
  if (!gyro_ready) return gravity_up;
  return {2 * (pose.x * pose.z - pose.w * pose.y),
          2 * (pose.y * pose.z + pose.w * pose.x),
          1 - 2 * (pose.x * pose.x + pose.y * pose.y)};
}

void ResetReference() {
  bias_count = 0;
  bias = {};
  gyro_ready = false;
  gravity_ready = false;
}

void SetInitialTilt(const Vector& accel) {
  const float roll = 0.5f * atan2f(accel.y, accel.z);
  const float pitch = 0.5f * atan2f(-accel.x, hypotf(accel.y, accel.z));
  pose = {cosf(roll) * cosf(pitch), sinf(roll) * cosf(pitch),
          cosf(roll) * sinf(pitch), -sinf(roll) * sinf(pitch)};
}

void UpdatePose(Vector gyro, const Vector& accel, float accel_norm, float dt) {
  gyro.x -= bias.x;
  gyro.y -= bias.y;
  gyro.z -= bias.z;
  // Correct tilt with the measured up direction while acceleration is near 1 g.
  if (fabsf(accel_norm - 1.0f) < 0.15f) {
    const Vector up = Up();
    const float gain = 2.0f / accel_norm;
    gyro.x += gain * (accel.y * up.z - accel.z * up.y);
    gyro.y += gain * (accel.z * up.x - accel.x * up.z);
    gyro.z += gain * (accel.x * up.y - accel.y * up.x);
  }

  const Quaternion q = pose;
  const float half_dt = 0.5f * dt;
  pose = {q.w - half_dt * (q.x * gyro.x + q.y * gyro.y + q.z * gyro.z),
          q.x + half_dt * (q.w * gyro.x + q.y * gyro.z - q.z * gyro.y),
          q.y + half_dt * (q.w * gyro.y + q.z * gyro.x - q.x * gyro.z),
          q.z + half_dt * (q.w * gyro.z + q.x * gyro.y - q.y * gyro.x)};
  const float length = sqrtf(pose.w * pose.w + pose.x * pose.x +
                             pose.y * pose.y + pose.z * pose.z);
  pose.w /= length;
  pose.x /= length;
  pose.y /= length;
  pose.z /= length;
}

bcp::TelemetryRecord AngleRecord(bcp::MeasurementId id, uint32_t now,
                                 int32_t angle) {
  const uint32_t age = now - last_sample;
  const bool available = gyro_ready ||
      (gravity_ready && id != bcp::MeasurementId::kRelativeYaw);
  if (!available || age >= kMaxGapMs) {
    return {id, 8, bcp::kUnknownAgeMs, 0};
  }
  return {id, 5, static_cast<uint16_t>(age), angle};  // Valid | Estimated
}

}  // namespace
#ifdef BAJOLS_MPU_USB_CALIBRATION
// A planned compass recording can start without a USB host. Otherwise the
// first request selects maintenance during the startup window. EXIT resets
// the attitude reference and returns the serial port to BCP.
bool CalibrationMode(uint32_t now) {
  static char line[80];
  static byte length = 0;
  static uint8_t announced = 255;
  static bool finished = false;
  static bool checked_plan = false;
  if (finished) return false;
  if (!checked_plan) {
    checked_plan = true;
    if (capture::Begin(now)) {
      calibrating = true;
      Wire.setClock(50000);
      Wire.setWireTimeout(6000, true);
    }
  }
  if (!calibrating && !length && (now >= 8000 || Serial.peek() != 0xff)) return false;
  while (Serial.available()) {
    char ch = Serial.read();
    if (ch != '\n') {
      if (length < sizeof(line) - 1) line[length++] = ch;
      continue;
    }
    line[length] = 0;
    length = 0;
    if (!strcmp(line, "\377BAJOLS-IMU1")) {
      if (capture::running) {
        capture::running = false;
        digitalWrite(LED_BUILTIN, LOW);
      }
      calibrating = true;
      // Repeat identification so the USB client sees the compass response.
      configured = false;
      mag_valid = false;
      // Allow extra rise time on the bench harness during maintenance only.
      Wire.setClock(50000);
      Wire.setWireTimeout(6000, true);
      announced = 255;
    } else if (calibrating) {
      if (!strcmp(line, "EXIT")) {
        Wire.setClock(100000);
        Wire.setWireTimeout(2500, true);
        calibrating = false;
        finished = true;
        ResetReference();
        mag_valid = false;
        return false;
      }
      if (!strcmp(line, "RECORD2") || !strcmp(line, "RECORD3")) {
        if (sensor && configured && mag_valid && now - last_mag_sample < kMaxGapMs &&
            capture::Plan(line[6] - '0')) Serial.println(F("PLANNED"));
        else Serial.println(F("ERROR"));
        continue;
      }
      if (!strcmp(line, "DOWNLOAD")) {
        capture::Download();
        continue;
      }
      Calibration candidate;
      if (configured && sensor && DecodeSave(line, candidate) && StoreCalibration(candidate)) {
        Serial.println(F("SAVED"));
        PrintSettings();
      } else Serial.println(F("ERROR"));
    } else return false;
  }
  if (!calibrating) {
    if (now >= 8000) length = 0;
    return length != 0;
  }
  if (capture::running) {
    capture::Tick(now);
    return true;
  }
  if (announced != sensor) {
    PrintSettings();
    announced = sensor;
  }
  StepImuAttitude(now);
  return true;
}
#endif


uint32_t ImuDiagnostics(uint32_t now) {
  using namespace bcp::diagnostic;
  uint32_t flags = kMpuEnabled;
  if (configured && now - last_sample < kMaxGapMs) {
    flags |= kMpuFresh;
    if (gyro_ready || gravity_ready) flags |= kTiltReady;
    if (mag_valid && now - last_mag_sample < kMaxGapMs) flags |= kCompassFresh;
  }
  return flags;
}

void StepImuAttitude(uint32_t now) {
  if (now - last_attempt < (configured ? kSampleMs : 250)) {
    return;
  }
  last_attempt = now;
  if (!configured) {
    uint8_t id = 0;
    // Accept MPU-6500 and MPU-9250, whose motion registers are compatible.
    configured = Read(0x75, &id, 1) && (id == 0x70 || id == 0x71) &&
                 Write(0x6B, 1) && Write(0x6C, 0) &&
                 Write(0x1A, 3) && Write(0x19, 9) &&
                 Write(0x1B, 0) && Write(0x1C, 0) && Write(0x1D, 3);
#ifdef BAJOLS_MPU_USB_CALIBRATION
    SelectCalibration(configured ? id : 0);
    if (calibrating && !configured) {
      uint8_t other = 0;
      if (Read(0x75, &other, 1, kAddress ^ 1) && (other == 0x70 || other == 0x71)) {
        Serial.print(F("ADDRESS "));
        Serial.println(kAddress ^ 1, HEX);
      } else if (id == 0x70 || id == 0x71) {
        Serial.println(F("CONFIG"));
      } else {
        Serial.print(F("ID "));
        Serial.println(id, HEX);
      }
    }
#endif
    compass = CompassState::Unavailable;
    mag_valid = false;
    // Either motion ID can have an AK8963 on the auxiliary bus.
    if (configured && Write(0x6A, 0) && Write(0x37, 2)) {
      compass = CompassState::Probe;
    }
    return;
  }
  uint8_t raw[14];
  if (!Read(0x3B, raw, sizeof(raw))) {
    configured = false;
#ifdef BAJOLS_MPU_USB_CALIBRATION
    sensor = 0;
    if (calibrating) Serial.println(F("READ"));
#endif
    ResetReference();
    return;
  }
  StepCompass(now);
  const uint32_t elapsed = now - last_sample;
  last_sample = now;
  if (elapsed >= kMaxGapMs) {
    ResetReference();
  }
  Vector accel = BodyVector(raw, 1.0f / 16384.0f);
  Vector gyro = BodyVector(raw + 8, kRadiansPerGyroCount);
#ifdef BAJOLS_MPU_USB_CALIBRATION
  if (calibrating) {
    bool fresh = mag_valid && now - last_mag_sample < kMaxGapMs;
    if (capture::running) capture::Collect(accel, magnetic_field, fresh, now);
    else SampleCalibration(accel, gyro, magnetic_field, fresh, now);
    return;
  }
  ApplyCalibration(accel, gyro);
#endif
  const float accel_norm = accel.Length();
  if (!gyro_ready) {
    // Gravity is enough to tilt-compensate the compass before gyro bias
    // converges. Reject acceleration outside the existing stationary band.
    if (fabsf(accel_norm - 1.0f) >= 0.08f) {
      ResetReference();
      return;
    }
    gravity_up = {accel.x / accel_norm, accel.y / accel_norm, accel.z / accel_norm};
    gravity_ready = true;
    if (gyro.Length() >= 0.05f) {
      bias_count = 0;
      bias = {};
      return;
    }
    bias.x += gyro.x;
    bias.y += gyro.y;
    bias.z += gyro.z;
    if (++bias_count == kBiasSamples) {
      bias = {bias.x / bias_count, bias.y / bias_count, bias.z / bias_count};
      SetInitialTilt(accel);
      gyro_ready = true;
    }
    return;
  }
  UpdatePose(gyro, accel, accel_norm, elapsed * 0.001f);
}

bcp::TelemetryRecord ReadRelativeYaw(uint32_t now) {
  const float yaw = -atan2f(2 * (pose.w * pose.z + pose.x * pose.y),
                            1 - 2 * (pose.y * pose.y + pose.z * pose.z));
  const int32_t angle = lroundf(yaw * kCentidegreesPerRadian);
  return AngleRecord(bcp::MeasurementId::kRelativeYaw, now, (angle + 36000L) % 36000L);
}

bcp::TelemetryRecord ReadMagneticHeading(uint32_t now) {
  const Vector up = Up();
  const Vector& mag = magnetic_field;
  const float along_up = up.x * mag.x + up.y * mag.y + up.z * mag.z;
  // Both horizontal components have the same projection scale, which
  // cancels in atan2. Heading is undefined with the bow pointing straight up.
  const float forward = mag.x - up.x * along_up;
  const float left = up.z * mag.y - up.y * mag.z;
  const uint32_t mag_age = now - last_mag_sample;
  if (!mag_valid || mag_age >= kMaxGapMs ||
      forward * forward + left * left < 1.0f) {
    return {bcp::MeasurementId::kHeading, 8, bcp::kUnknownAgeMs, 0};
  }
  const int32_t angle = lroundf(atan2f(left, forward) * kCentidegreesPerRadian);
#ifdef BAJOLS_MPU_USB_CALIBRATION
  const int32_t heading = AlignCompass(angle);
#else
  const int32_t heading = (angle + 36000L) % 36000L;
#endif
  auto record = AngleRecord(bcp::MeasurementId::kHeading, now, heading);
  if (record.sample_age_ms != bcp::kUnknownAgeMs && record.sample_age_ms < mag_age) {
    record.sample_age_ms = static_cast<uint16_t>(mag_age);
  }
  return record;
}

bcp::TelemetryRecord ReadImuRoll(uint32_t now) {
  // In forward/left/up coordinates, port rising means starboard rolls down.
  const Vector up = Up();
  if (up.y * up.y + up.z * up.z < 0.0001f) {
    // Gravity cannot resolve roll when the bow points vertically.
    return {bcp::MeasurementId::kRoll, 8, bcp::kUnknownAgeMs, 0};
  }
  return AngleRecord(bcp::MeasurementId::kRoll, now,
                     lroundf(atan2f(up.y, up.z) * kCentidegreesPerRadian));
}

bcp::TelemetryRecord ReadImuPitch(uint32_t now) {
  const float up_x = Up().x;
  const float pitch = asinf(constrain(up_x, -1.0f, 1.0f));
  return AngleRecord(bcp::MeasurementId::kPitch, now,
                     lroundf(pitch * kCentidegreesPerRadian));
}

}  // namespace vehicle
}  // namespace bajols
#endif
