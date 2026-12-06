#include "actuatorHardware.h"

#if defined(BAJOLS_BCP_ENABLE_BENCH_CONTROL)
#include <Wire.h>

namespace bajols {
namespace vehicle {
namespace {

constexpr uint8_t kEngineIn1 = 22;
constexpr uint8_t kEngineIn2 = 23;
constexpr uint8_t kPumpIn3 = 24;
constexpr uint8_t kPumpIn4 = 25;

constexpr uint8_t kShieldAddress = 0x40;
constexpr uint8_t kMode1Register = 0x00;
constexpr uint8_t kMode2Register = 0x01;
constexpr uint8_t kChannel0Register = 0x06;
constexpr uint8_t kPrescaleRegister = 0xFE;
constexpr uint8_t kAutoIncrement = 0x20;
constexpr uint8_t kSleep = 0x10;
constexpr uint8_t kRestart = 0x80;
constexpr uint8_t kPushPull = 0x04;
constexpr uint8_t kServoPrescale = 131;  // Nominal 50 Hz with a 27 MHz clock.
constexpr uint8_t kRudderChannel = 0;
constexpr uint8_t kDivePlaneChannel = 1;
constexpr uint8_t kThrottleChannel = 2;
constexpr uint8_t kPumpEnableChannel = 3;
// The PCA9685 uses bit 12 of each ON/OFF count as an override.
constexpr uint16_t kPwmFull = 4096;
constexpr uint8_t kFullOnOffRegisterStride = 4;
constexpr uint8_t kOscillatorMhz = 27;
constexpr uint8_t kServoPrescaleDivisor = kServoPrescale + 1;
constexpr uint32_t kWireTimeoutUs = 2500;

bool WriteRegister(uint8_t address, uint8_t value) {
  Wire.beginTransmission(kShieldAddress);
  Wire.write(address);
  Wire.write(value);
  return Wire.endTransmission() == 0;
}

bool CheckRegister(uint8_t address, uint8_t value, uint8_t mask = 0xFF) {
  Wire.beginTransmission(kShieldAddress);
  Wire.write(address);
  return Wire.endTransmission(false) == 0 &&
         Wire.requestFrom(kShieldAddress, static_cast<uint8_t>(1)) == 1 &&
         (Wire.read() & mask) == value;
}

bool WritePwm(uint8_t channel, uint16_t on, uint16_t off) {
  Wire.beginTransmission(kShieldAddress);
  // Each channel occupies four consecutive registers, low byte first.
  Wire.write(static_cast<uint8_t>(kChannel0Register +
                                  kFullOnOffRegisterStride * channel));
  Wire.write(static_cast<uint8_t>(on));
  Wire.write(static_cast<uint8_t>(on >> 8));
  Wire.write(static_cast<uint8_t>(off));
  Wire.write(static_cast<uint8_t>(off >> 8));
  return Wire.endTransmission() == 0;
}

bool WriteServo(uint8_t channel, uint16_t pulse_us) {
  const uint16_t ticks =
      (static_cast<uint32_t>(pulse_us) * kOscillatorMhz +
       kServoPrescaleDivisor / 2) / kServoPrescaleDivisor;
  return WritePwm(channel, 0, ticks);
}

bool WriteEnginePwm(uint16_t level) {
  if (level == kPwmFull) {
    return WritePwm(kThrottleChannel, kPwmFull, 0);
  }
  return WritePwm(kThrottleChannel, 0, level == 0 ? kPwmFull : level);
}
constexpr legacy::HBridgePwm::PwmBackend kEnginePwm{WriteEnginePwm, kPwmFull};

bool WritePumpEnable(uint16_t level) {
  return level == 0 ? WritePwm(kPumpEnableChannel, 0, kPwmFull)
                    : WritePwm(kPumpEnableChannel, kPwmFull, 0);
}
constexpr legacy::HBridgePwm::PwmBackend kPumpPwm{WritePumpEnable, kPwmFull};

}  // namespace

ActuatorHardware::ActuatorHardware()
    : engine_(kEngineIn1, kEngineIn2, kEnginePwm),
      pump_(kPumpIn3, kPumpIn4, kPumpPwm) {}

void ActuatorHardware::Begin() {
  engine_.Begin();
  pump_.Begin();
  Wire.begin();
  Wire.setWireTimeout(kWireTimeoutUs, true);
  // Set the prescaler while asleep. Wake the shield with motor enables
  // off and both servos already programmed to center.
  if (!WriteRegister(kMode1Register, kAutoIncrement | kSleep) ||
      !WriteRegister(kMode2Register, kPushPull) ||
      !WriteRegister(kPrescaleRegister, kServoPrescale) ||
      !WritePwm(kThrottleChannel, 0, kPwmFull) ||
      !WritePwm(kPumpEnableChannel, 0, kPwmFull) ||
      !WriteServo(kRudderChannel, rudder_us_) ||
      !WriteServo(kDivePlaneChannel, dive_plane_us_) ||
      !WriteRegister(kMode1Register, kAutoIncrement)) {
    Fail();
    return;
  }
  // Allow the oscillator to stabilize before requesting a restart.
  delayMicroseconds(500);
  if (!WriteRegister(kMode1Register, kAutoIncrement | kRestart)) {
    Fail();
  }
}

void ActuatorHardware::CheckShield() {
  // A reset can leave the shield responsive with the wrong PWM configuration.
  if (!failed_ &&
      (!CheckRegister(kMode1Register, kAutoIncrement, 0x7F) ||
       !CheckRegister(kMode2Register, kPushPull) ||
       !CheckRegister(kPrescaleRegister, kServoPrescale))) {
    Fail();
  }
}

void ActuatorHardware::DisableMotor() {
  SetMotor(legacy::Direction::kCoast, 0);
}

void ActuatorHardware::SetMotor(legacy::Direction direction, uint16_t level) {
  if (failed_ || (engine_.GetState() == direction &&
                  engine_.GetSpeed() == level)) {
    return;
  }
  if (direction == legacy::Direction::kCoast) {
    engine_.Off();
  } else {
    engine_.Set(direction, level);
  }
  if (engine_.Failed()) {
    Fail();
  }
}

void ActuatorHardware::SetPump(legacy::Direction direction) {
  if (failed_ || pump_.GetState() == direction) {
    return;
  }
  pump_.Set(direction, kPwmFull);
  if (pump_.Failed()) {
    Fail();
  }
}

void ActuatorHardware::SetSurfaces(uint16_t rudder_us, uint16_t dive_plane_us) {
  if (failed_) {
    return;
  }
  if ((rudder_us != rudder_us_ && !WriteServo(kRudderChannel, rudder_us)) ||
      (dive_plane_us != dive_plane_us_ &&
       !WriteServo(kDivePlaneChannel, dive_plane_us))) {
    Fail();
    return;
  }
  rudder_us_ = rudder_us;
  dive_plane_us_ = dive_plane_us;
}

void ActuatorHardware::Fail() {
  // Remove drive at the GPIOs even when the shield cannot be reached.
  engine_.HBridge::Off();
  pump_.HBridge::Off();
  failed_ = true;
}

}  // namespace vehicle
}  // namespace bajols

#endif  // Actuator-enabled build
