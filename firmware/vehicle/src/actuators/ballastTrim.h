#pragma once

#include <BajolsSession.h>

namespace bajols {
namespace vehicle {

enum class TrimDrive { Hold, Fill, Empty };

struct TrimResult {
  TrimDrive drive;
  bcp::ActionStatus status;
  bcp::EstimatedBuoyancy estimate;
};

// Passive vertical drift is a proxy for trim only in still water, clear of
// obstacles. No depth setpoint: once the desired tendency is seen, stop.
class BallastTrim {
  using Action = bcp::BuoyancyAction;
  using Status = bcp::ActionStatus;
  using Estimate = bcp::EstimatedBuoyancy;

 public:
  TrimResult Step(const bcp::ControlOutputs& intent,
                  const bcp::TelemetryRecord& depth, uint32_t now) {
    const Action action = intent.buoyancy;
    if (action == Action::kNone || action == Action::kEmergencyEvacuation) {
      *this = BallastTrim();
      return Hold(Status::kInactive);
    }
    if (action != target_) {
      target_ = action;
      Pause(now);
    }
    if (intent.forward || intent.dive || depth.measurement_id != bcp::MeasurementId::kDepth ||
        depth.quality_flags != 1 || depth.sample_age_ms >= 400 || depth.value < 0 ||
        depth.value > 300000) {
      Pause(now);
      return Hold(Status::kUnavailable);
    }

    // Surface contact can conceal positive buoyancy. Do not infer neutral
    // there, or try to pump out against an already surfaced boat.
    const bool surface = depth.value < 100;
    if ((surface && action != Action::kSeekNegative) ||
        (drive_ == TrimDrive::Fill && !intent.allow_fill)) {
      Pause(now);
      return Hold(Status::kUnavailable);
    }
    if (drive_ != TrimDrive::Hold) {
      if (now - started_ < kPulseMs) return {drive_, Status::kRunning, Estimate::kUnknown};
      Pause(now);
    }
    if (failed_) return Hold(Status::kFailed);

    const uint32_t at = now - depth.sample_age_ms;
    // Exclude samples taken before the settling period ended, including
    // cached samples repeated on multiple passes of the vehicle loop.
    if (now - started_ < kSettleMs + depth.sample_age_ms) return Hold(Status::kRunning);
    if (have_sample_ && at == last_) return result_;
    if (have_sample_ && at - last_ >= 400) {
      Pause(now);
      return Hold(Status::kRunning);
    }
    last_ = at;
    have_sample_ = true;
    if (!count_) window_ = at;
    sum_ += depth.value;
    ++count_;
    if (at - window_ < 1000) return result_;

    const int32_t mean = sum_ / count_;
    sum_ = 0;
    count_ = 0;
    const int32_t change = mean - previous_;
    previous_ = mean;
    if (!have_mean_) {
      have_mean_ = true;
      return Hold(Status::kRunning);
    }

    // Require two consistent differences of one-second means. Positive
    // depth change means sinking. The gap avoids chatter near the boundary.
    const Estimate candidate = change >= 25 ? Estimate::kNegative :
                               change <= -25 ? Estimate::kPositive :
                               (change >= -12 && change <= 12) ? Estimate::kNeutral :
                               Estimate::kUnknown;
    const bool confirmed = candidate != Estimate::kUnknown && candidate == prior_;
    prior_ = candidate;
    if (!confirmed) return Hold(Status::kRunning);
    const Estimate wanted = action == Action::kSeekNeutral ? Estimate::kNeutral :
                            action == Action::kSeekPositive ? Estimate::kPositive :
                            Estimate::kNegative;
    if (candidate == wanted) {
      result_ = {TrimDrive::Hold, Status::kCompleted, candidate};
      return result_;
    }
    const bool fill = wanted == Estimate::kNegative ||
                      (wanted == Estimate::kNeutral && candidate == Estimate::kPositive);
    if (fill && !intent.allow_fill) return Hold(Status::kUnavailable);
    if (pulses_ >= kMaxPulses) {
      failed_ = true;
      return Hold(Status::kFailed);
    }
    ++pulses_;
    drive_ = fill ? TrimDrive::Fill : TrimDrive::Empty;
    started_ = now;
    return {drive_, Status::kRunning, Estimate::kUnknown};
  }

 private:
  static constexpr uint32_t kPulseMs = 120;
  static constexpr uint32_t kSettleMs = 2000;
  static constexpr uint8_t kMaxPulses = 8;

  TrimResult Hold(Status status) {
    result_ = {TrimDrive::Hold, status, Estimate::kUnknown};
    return result_;
  }

  void Pause(uint32_t now) {
    drive_ = TrimDrive::Hold;
    started_ = now;
    have_sample_ = have_mean_ = false;
    count_ = 0;
    sum_ = 0;
    prior_ = Estimate::kUnknown;
    Hold(Status::kRunning);
  }

  Action target_ = Action::kNone;
  TrimDrive drive_ = TrimDrive::Hold;
  Estimate prior_ = Estimate::kUnknown;
  TrimResult result_{};
  uint32_t started_ = 0, last_ = 0, window_ = 0;
  int32_t previous_ = 0, sum_ = 0;
  uint16_t count_ = 0;
  uint8_t pulses_ = 0;
  bool have_sample_ = false, have_mean_ = false, failed_ = false;
};
}  // namespace vehicle
}  // namespace bajols
