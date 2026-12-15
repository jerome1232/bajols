#include "frontSonar.h"

#if defined(BAJOLS_BCP_ENABLE_BENCH_CONTROL)

namespace bajols {
namespace vehicle {
namespace {
constexpr uint32_t kStartupMs = 500;
constexpr uint32_t kPollIntervalMs = 200;
constexpr uint32_t kResponseTimeoutMs = 75;
constexpr uint8_t kRangeRequest = 0x55;
constexpr uint8_t kFrameHeader = 0xFF;
constexpr uint8_t kUnavailable = 0;
constexpr uint8_t kReady = 1;
constexpr uint8_t kFault = 2;
constexpr uint8_t kValidEstimated = 5;
}  // namespace

void FrontSonar::Begin(uint32_t now) {
  serial_.begin(115200, SERIAL_8N1);
  request_at_ = now;
}

bool FrontSonar::Step(uint32_t now, bcp::ObjectReport& report) {
  const uint32_t elapsed = now - request_at_;
  // Bound serial work per loop, including when the wire is noisy.
  const int available = serial_.available();
  if (!waiting_) {
    if (elapsed < (starting_ ? kStartupMs : kPollIntervalMs) ||
        scan_sequence_ == UINT32_MAX) {
      return false;
    }
    for (int i = 0; i < available; ++i) {
      serial_.read();
    }
    serial_.write(kRangeRequest);
    request_at_ = now;
    received_ = 0;
    starting_ = false;
    waiting_ = true;
    return false;
  }

  for (int i = 0; i < available && received_ < sizeof(frame_); ++i) {
    const int byte = serial_.read();
    if (received_ != 0 || byte == kFrameHeader) {
      frame_[received_++] = static_cast<uint8_t>(byte);
    }
  }
  const bool complete = received_ == sizeof(frame_);
  if (!complete && elapsed < kResponseTimeoutMs) {
    return false;
  }

  // A finished poll replaces the previous observation even on timeout.
  // A broken frame is a fault. A valid frame outside the usable range has
  // known age but cannot establish that the path is clear.
  waiting_ = false;
  report = {};
  report.format_revision = 1;
  report.sensor_id = 1;
  report.scan_sequence = ++scan_sequence_;
  report.sample_age_ms = bcp::kUnknownAgeMs;
  report.sensor_state = kFault;
  const uint8_t checksum = static_cast<uint8_t>(frame_[0] + frame_[1] + frame_[2]);
  if (!complete || elapsed >= kResponseTimeoutMs || checksum != frame_[3]) {
    return true;
  }

  const uint16_t range_mm = (static_cast<uint16_t>(frame_[1]) << 8) | frame_[2];
  report.sample_age_ms = static_cast<uint16_t>(elapsed);
  report.sensor_state = kUnavailable;
  if (range_mm >= 50 && range_mm <= 6000) {
    report.sensor_state = kReady;
    report.count = 1;
    // Use the sensor face as the bench range datum and the beam axis as bearing.
    report.observations[0] = {
        1, range_mm, range_mm, 0, INT16_MAX, UINT16_MAX, 800, UINT16_MAX,
        kValidEstimated};
  }
  return true;
}

}  // namespace vehicle
}  // namespace bajols
#endif
