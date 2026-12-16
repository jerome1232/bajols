#pragma once

#include <BajolsProtocol.h>

namespace bajols {
namespace vehicle {

// MS5837-30BA temperature and optional paired pressure. Split reset, PROM
// and conversion across loop passes so conversions never block commands.
template <typename Bus, bool WithPressure = false>
class Ms5837 {
 public:
  explicit Ms5837(Bus& bus) : bus_(bus) {}

  void Step(uint32_t now) {
    const uint32_t elapsed = now - started_;
    switch (state_) {
      case Retry:
        if (elapsed < 1000) return;
        state_ = Reset;
        return;
      case Reset:
        if (!Command(0x1e)) return Fault(now);
        started_ = now;
        index_ = 0;
        state_ = Prom;
        return;
      case Prom: {
        if (elapsed < 4) return;
        uint32_t word;
        if (!Read(0xa0 + 2 * index_, 2, word)) return Fault(now);
        prom_[index_++] = word;
        if (index_ == 7) {
          if (!ValidProm()) return Fault(now);
          state_ = Start;
        }
        return;
      }
      case Wait:
        if (elapsed < (WithPressure ? 100U : 200U)) return;
        state_ = Start;
        return;
      case Start:
        if (!Command(0x5a)) return Fault(now);  // D2, OSR 8192
        started_ = now;
        state_ = Convert;
        return;
      case Convert: {
        if (elapsed < 20) return;
        uint32_t raw;
        if (elapsed >= 400 || !Read(0, 3, raw) || !Compensate(raw)) return Fault(now);
        if (WithPressure) {
          if (!Command(0x4a)) return Fault(now);  // D1, OSR 8192
          pressure_started_ = now;
          state_ = Pressure;
          return;
        }
        Publish();
        return;
      }
      case Pressure: {
        if (now - pressure_started_ < 20) return;
        uint32_t raw;
        if (elapsed >= 400 || !Read(0, 3, raw) || !PressurePa(raw)) return Fault(now);
        Publish();
        return;
      }
    }
  }

  // A paired sample is published only after both conversions succeed.
  bool PressureSample(uint32_t now, int32_t& pa, uint32_t& at) const {
    if (!WithPressure || !valid_ || now - sampled_ >= 400) return false;
    pa = pressure_pa_;
    at = sampled_;
    return true;
  }

  bcp::TelemetryRecord Sample(uint32_t now) const {
    const auto id = bcp::MeasurementId::kWaterTemperature;
    const uint32_t age = now - sampled_;
    if (!valid_ || age >= 400) return {id, 8, bcp::kUnknownAgeMs, 0};
    return {id, 1, static_cast<uint16_t>(age), milli_c_};
  }

 private:
  void Publish() {
    sampled_ = started_;
    milli_c_ = pending_c_;
    valid_ = true;
    state_ = Wait;
  }

  enum State { Reset, Prom, Start, Convert, Pressure, Wait, Retry };
  uint32_t pressure_started_ = 0;
  int32_t pressure_pa_ = 0, pending_c_ = 0, delta_ = 0, first_ = 0;
  State state_ = Reset;
  Bus& bus_;
  static constexpr uint8_t kAddress = 0x76;
  uint16_t prom_[8] = {};  // Last word is zero for CRC-4.
  uint8_t index_ = 0;
  uint32_t started_ = 0, sampled_ = 0;
  int32_t milli_c_ = 0;
  bool valid_ = false;

  void Fault(uint32_t now) {
    valid_ = false;
    state_ = Retry;
    started_ = now;
  }

  bool Command(uint8_t cmd) {
    bus_.beginTransmission(kAddress);
    bus_.write(cmd);
    return bus_.endTransmission() == 0;
  }

  bool Read(uint8_t cmd, uint8_t length, uint32_t& value) {
    if (!Command(cmd) || bus_.requestFrom(kAddress, length) != length) return false;
    value = 0;
    for (uint8_t i = 0; i < length; ++i) {
      const int byte_value = bus_.read();
      if (byte_value < 0) return false;
      value = (value << 8) | byte_value;
    }
    return true;
  }

  bool ValidProm() const {
    if (!prom_[5] || !prom_[6]) return false;
    if (WithPressure && (!prom_[1] || !prom_[2])) return false;
    uint16_t remainder = 0;
    for (uint8_t i = 0; i < 16; ++i) {
      uint8_t data = (i & 1) ? prom_[i / 2] : prom_[i / 2] >> 8;
      if (!i) data &= 0x0f;
      remainder ^= data;
      for (uint8_t bit = 0; bit < 8; ++bit) {
        remainder = (remainder << 1) ^ ((remainder & 0x8000) ? 0x3000 : 0);
      }
    }
    return (remainder >> 12) == (prom_[0] >> 12);
  }

  bool Compensate(uint32_t raw) {
    if (!raw || raw == 0xffffffUL) return false;
    // TE MS5837-30BA first and second order temperature in hundredths °C.
    const int64_t delta = static_cast<int32_t>(raw) - 256L * prom_[5];
    // Round negative fixed-point values down as in the datasheet example.
    const int32_t first = 2000 + (delta * prom_[6] - (delta < 0 ? 8388607L : 0)) / (1LL << 23);
    const int32_t correction = first < 2000 ? 3 * delta * delta / (1LL << 33)
                                            : 2 * delta * delta / (1LL << 37);
    pending_c_ = (first - correction) * 10L;
    delta_ = delta;
    first_ = first;
    return pending_c_ >= -20000 && pending_c_ <= 85000;
  }

  // TE MS5837-30BA pp. 7–8. D1 uses the uncorrected first-order D2 result.
  bool PressurePa(uint32_t raw) {
    if (!raw || raw == 0xffffffUL) return false;
    const int64_t dt = delta_;
    int64_t offset = prom_[2] * 65536LL + prom_[4] * dt / 128;
    int64_t sensitivity = prom_[1] * 32768LL + prom_[3] * dt / 256;
    const int64_t t = first_ - 2000;
    if (t < 0) {
      offset -= 3 * t * t / 2;
      sensitivity -= 5 * t * t / 8;
      if (first_ < -1500) {
        const int64_t cold = first_ + 1500;
        offset -= 7 * cold * cold;
        sensitivity -= 4 * cold * cold;
      }
    } else {
      offset -= t * t / 16;
    }
    const int64_t tenths_mbar = (raw * sensitivity / 2097152 - offset) / 8192;
    if (tenths_mbar <= 0 || tenths_mbar > 300000) return false;
    pressure_pa_ = static_cast<int32_t>(tenths_mbar * 10);
    return true;
  }
};
}  // namespace vehicle
}  // namespace bajols
