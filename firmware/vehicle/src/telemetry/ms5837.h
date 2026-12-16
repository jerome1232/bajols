#pragma once

#include <BajolsProtocol.h>

namespace bajols {
namespace vehicle {

// MS5837-30BA D2 only. Split reset, PROM and conversion across loop passes
// so a sensor conversion never blocks command processing.
template <typename Bus>
class Ms5837Temperature {
 public:
  explicit Ms5837Temperature(Bus& bus) : bus_(bus) {}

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
        if (elapsed < 200) return;
        state_ = Start;
        return;
      case Start:
        if (!Command(0x5a)) return Fault(now);  // D2, OSR 8192
        started_ = now;
        state_ = Convert;
        return;
      case Convert:
        if (elapsed < 20) return;
        uint32_t raw;
        if (elapsed >= 400 || !Read(0, 3, raw) || !Compensate(raw)) return Fault(now);
        sampled_ = started_;  // Conservative age from conversion start.
        valid_ = true;
        state_ = Wait;
        return;
    }
  }

  bcp::TelemetryRecord Sample(uint32_t now) const {
    const auto id = bcp::MeasurementId::kWaterTemperature;
    const uint32_t age = now - sampled_;
    if (!valid_ || age >= 400) return {id, 8, bcp::kUnknownAgeMs, 0};
    return {id, 1, static_cast<uint16_t>(age), milli_c_};
  }

 private:
  enum State { Reset, Prom, Start, Convert, Wait, Retry };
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
    const int32_t first = 2000 + delta * prom_[6] / (1LL << 23);
    const int32_t correction = first < 2000 ? 3 * delta * delta / (1LL << 33)
                                            : 2 * delta * delta / (1LL << 37);
    milli_c_ = (first - correction) * 10L;
    return milli_c_ >= -20000 && milli_c_ <= 85000;
  }
};
}  // namespace vehicle
}  // namespace bajols
