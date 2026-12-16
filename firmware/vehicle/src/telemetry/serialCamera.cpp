#if defined(BAJOLS_CAMERA_VC0706)
#include <Arduino.h>
#include "benchCamera.h"
#include "vc0706.h"

namespace bajols {
namespace vehicle {
static Vc0706<HardwareSerial> camera(Serial2);

void BeginCamera(bcp::MonitoringRuntime& runtime) {
  Serial2.begin(38400);
  runtime.AttachCamera(camera);
}
void StepCamera(uint32_t now) { camera.Step(now); }
}  // namespace vehicle
}  // namespace bajols
#endif
