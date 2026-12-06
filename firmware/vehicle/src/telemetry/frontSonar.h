#ifndef BAJOLS_FIRMWARE_VEHICLE_FRONT_SONAR_H_
#define BAJOLS_FIRMWARE_VEHICLE_FRONT_SONAR_H_

#if defined(BAJOLS_BCP_ENABLE_BENCH_CONTROL)

#include <Arduino.h>
#include <BajolsProtocol.h>

namespace bajols {
namespace vehicle {

// DFRobot SEN0599, polled over a dedicated hardware UART.
class FrontSonar {
 public:
  explicit FrontSonar(HardwareSerial& serial) : serial_(serial) {}
  void Begin(uint32_t now);
  bool Step(uint32_t now, bcp::ObjectReport& report);

 private:
  HardwareSerial& serial_;
  uint32_t request_at_ = 0;
  uint32_t scan_sequence_ = 0;
  uint8_t frame_[4] = {};
  uint8_t received_ = 0;
  bool starting_ = true;
  bool waiting_ = false;
};

}  // namespace vehicle
}  // namespace bajols
#endif
#endif
