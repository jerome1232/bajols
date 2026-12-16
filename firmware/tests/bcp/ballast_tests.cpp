#include <cassert>
#include "../../vehicle/src/actuators/ballastTrim.h"
#include "../../vehicle/src/telemetry/surfaceDepth.h"

using namespace bajols;
using namespace bajols::vehicle;
using Action = bcp::BuoyancyAction;
using Status = bcp::ActionStatus;
using Estimate = bcp::EstimatedBuoyancy;

void TestReference() {
  SurfaceDepth depth;
  for (unsigned t = 0; t <= 3000; t += 100) depth.Step(true, true, true, 90000, t);
  assert(depth.Sample(3000).quality_flags == 8);  // Held through reset.
  depth.Step(false, true, true, 90000, 3100);
  for (int i = 0; i < 50; ++i) depth.Step(true, true, true, 90000, 3200);
  depth.Step(false, true, true, 90000, 3200);
  assert(depth.Sample(3200).quality_flags == 8);  // Re-reading one sample.
  for (unsigned t = 3300; t <= 5500; t += 100) depth.Step(true, false, true, 90000, t);
  depth.Step(false, true, true, 90000, 5600);
  assert(depth.Sample(5600).quality_flags == 8);  // PC selected.
  for (unsigned t = 5700; t <= 8000; t += 100)
    depth.Step(true, true, true, t % 200 ? 90000 : 90500, t);
  depth.Step(false, true, true, 90000, 8100);
  assert(depth.Sample(8100).quality_flags == 8);  // Unstable surface.
  for (unsigned t = 8200; t <= 10200; t += 100) depth.Step(true, true, true, 90000, t);
  depth.Step(false, true, true, 90000, 10300);
  assert(depth.Sample(10300).quality_flags == 1 && depth.Sample(10300).value == 0);
  depth.Step(true, true, true, 99807, 10400);
  assert(depth.Sample(10450).value == 1000 && depth.Sample(10450).sample_age_ms == 50);
  assert(depth.Sample(10800).quality_flags == 8);
  depth.Step(false, true, false, 0, 0);
  assert(depth.Sample(10900).quality_flags == 8);
  depth.Step(false, false, true, 139033, 11000);
  assert(depth.Sample(11000).value == 5000);  // Reconnect never resets zero.
}

struct Trial {
  BallastTrim trim;
  bcp::ControlOutputs cmd{};
  bcp::TelemetryRecord depth{bcp::MeasurementId::kDepth, 1, 0, 1000};
  uint32_t now = 0xfffff800UL;  // Settle across millis wrap.
  explicit Trial(Action action) {
    cmd.buoyancy = action;
    cmd.allow_fill = true;
  }
  TrimResult Run(int mm_per_sample) {
    for (unsigned i = 0; i < 60; ++i) {
      now += 100;
      depth.value += mm_per_sample;
      auto r = trim.Step(cmd, depth, now);
      if (r.drive != TrimDrive::Hold || r.status != Status::kRunning) return r;
    }
    return trim.Step(cmd, depth, now);
  }
};

void TestTrim() {
  Trial neutral(Action::kSeekNeutral);
  assert(neutral.Run(0).estimate == Estimate::kNeutral);
  Trial sink(Action::kSeekNeutral);
  assert(sink.Run(5).drive == TrimDrive::Empty);
  assert(sink.trim.Step(sink.cmd, sink.depth, sink.now + 119).drive == TrimDrive::Empty);
  assert(sink.trim.Step(sink.cmd, sink.depth, sink.now + 120).drive == TrimDrive::Hold);
  Trial rise(Action::kSeekNeutral);
  assert(rise.Run(-5).drive == TrimDrive::Fill);
  rise.cmd.allow_fill = false;
  assert(rise.trim.Step(rise.cmd, rise.depth, rise.now + 5).drive == TrimDrive::Hold);
  Trial restricted(Action::kSeekNeutral);
  restricted.cmd.allow_fill = false;
  assert(restricted.Run(-5).status == Status::kUnavailable);
  Trial positive(Action::kSeekPositive);
  assert(positive.Run(-5).status == Status::kCompleted);
  Trial negative(Action::kSeekNegative);
  assert(negative.Run(5).estimate == Estimate::kNegative);
  Trial surfaced(Action::kSeekNeutral);
  surfaced.depth.value = 0;
  assert(surfaced.Run(0).status == Status::kUnavailable);
  Trial dynamic(Action::kSeekNegative);
  assert(dynamic.Run(0).drive == TrimDrive::Fill);
  dynamic.cmd.forward = -600;
  for (int i = 0; i < 70; ++i) {
    auto r = dynamic.Run(2);
    assert(r.drive == TrimDrive::Hold && r.status == Status::kUnavailable);
  }
  dynamic.cmd.forward = 0;
  dynamic.cmd.dive = 100;
  assert(dynamic.Run(0).status == Status::kUnavailable);
  dynamic.cmd.dive = 0;
  auto stopped = dynamic.now;
  assert(dynamic.Run(0).drive == TrimDrive::Fill && dynamic.now - stopped >= 5000);
  dynamic.depth.sample_age_ms = 400;
  assert(dynamic.trim.Step(dynamic.cmd, dynamic.depth, dynamic.now + 1).drive == TrimDrive::Hold);
  Trial forward(Action::kSeekNeutral);
  forward.cmd.forward = 500;
  assert(forward.Run(-5).status == Status::kUnavailable);
  Trial uncertain(Action::kSeekNeutral);
  auto ambiguous = uncertain.Run(2);
  assert(ambiguous.drive == TrimDrive::Hold && ambiguous.estimate == Estimate::kUnknown);
  Trial change(Action::kSeekPositive);
  assert(change.Run(0).drive == TrimDrive::Empty);
  change.cmd.buoyancy = Action::kSeekNegative;
  assert(change.trim.Step(change.cmd, change.depth, change.now + 1).drive == TrimDrive::Hold);
  change.cmd.buoyancy = Action::kEmergencyEvacuation;
  assert(change.Run(0).status == Status::kInactive);
  Trial blocked(Action::kSeekNegative);
  for (int i = 0; i < 8; ++i) {
    assert(blocked.Run(0).drive == TrimDrive::Fill);
    blocked.now += 120;
    assert(blocked.trim.Step(blocked.cmd, blocked.depth, blocked.now).drive == TrimDrive::Hold);
  }
  assert(blocked.Run(0).status == Status::kFailed);
  blocked.cmd.buoyancy = Action::kSeekPositive;
  assert(blocked.Run(0).status == Status::kFailed);
}

// Simplified still-water plant: each pump pulse changes passive drift by
// 40 mm/s. Check convergence without imposing a depth setpoint.
void TestPlant(Action target, int drift, Estimate expected) {
  Trial t(target);
  int pulses = 0;
  for (int i = 0; i < 750; ++i) {
    t.now += 20;
    if (i % 5 == 0) t.depth.value += drift;
    t.depth.sample_age_ms = (i % 5) * 20;
    auto r = t.trim.Step(t.cmd, t.depth, t.now);
    if (r.drive != TrimDrive::Hold && pulses == 0) {
      drift += r.drive == TrimDrive::Fill ? 4 : -4;
      ++pulses;
    }
    if (r.status == Status::kCompleted) {
      assert(pulses == 1 && r.estimate == expected);
      return;
    }
  }
  assert(false);
}

int main() {
  TestReference();
  TestTrim();
  TestPlant(Action::kSeekNeutral, 4, Estimate::kNeutral);
  TestPlant(Action::kSeekNeutral, -4, Estimate::kNeutral);
  TestPlant(Action::kSeekPositive, 0, Estimate::kPositive);
  TestPlant(Action::kSeekNegative, 0, Estimate::kNegative);
}
