#pragma once

#include <BajolsProtocol.h>

namespace bajols {
namespace vehicle {

// One explicit surface reference per boot. Require a released button first,
// then a stable hold with the PC selector open. Never zero on sensor startup.
class SurfaceDepth {
 public:
  void Step(bool button, bool owner_off, bool valid, int32_t pa, uint32_t at) {
    healthy_ = false;
    if (!reference_) {
      if (!button) {
        if (owner_off && ready_ && valid && at - last_ < 400 &&
            pa >= high_ - 100 && pa <= low_ + 100) {
          reference_ = sum_ / count_;
        }
        released_ = true;
        Clear();
      } else if (!owner_off || !valid || !released_) {
        Clear();
      } else if (!count_ || at != last_) {
        if (!count_ || at - last_ >= 400 || pa < low_ - 100 || pa > high_ + 100) {
          Clear();
          low_ = high_ = pa;
        }
        if (pa < low_) low_ = pa;
        if (pa > high_) high_ = pa;
        // Permit calibration from the surface through roughly 10 m depth.
        if (high_ - low_ > 100 || pa < 50000 || pa > 205000) {
          Clear();
          return;
        }
        last_ = at;
        // Keep checking stability if the operator holds the button longer.
        if (!ready_) {
          sum_ += pa;
          ready_ = ++count_ >= 20;
        }
      }
    }
    if (!reference_ || !valid) return;
    const int32_t delta = pa - reference_;
    if (delta < -200) return;
    // Fresh water, 9.80665 Pa/mm. Retain over-limit depth for intervention.
    mm_ = delta <= 0 ? 0 : static_cast<int32_t>((delta * 100000LL + 490332) / 980665);
    last_ = at;
    healthy_ = true;
  }

  bcp::TelemetryRecord Sample(uint32_t now) const {
    const auto id = bcp::MeasurementId::kDepth;
    const uint32_t age = now - last_;
    if (!healthy_ || age >= 400) return {id, 8, bcp::kUnknownAgeMs, 0};
    return {id, 1, static_cast<uint16_t>(age), mm_};
  }

 private:
  void Clear() {
    count_ = 0;
    sum_ = 0;
    ready_ = false;
  }
  uint32_t last_ = 0;
  int32_t reference_ = 0, low_ = 0, high_ = 0, sum_ = 0, mm_ = 0;
  uint8_t count_ = 0;
  bool released_ = false, ready_ = false, healthy_ = false;
};
}  // namespace vehicle
}  // namespace bajols
