#if defined(BAJOLS_CAMERA_CS)
#include <BajolsMonitor.h>
#include "benchCamera.h"
#include <Wire.h>
#include <SPI.h>
#include <ArduCAM.h>
#ifndef OV2640_MINI_2MP_PLUS
#error "Use firmware/vendor/ArduCAM-OV2640.zip with the Mini 2MP Plus selected."
#endif

namespace bajols {
namespace vehicle {
namespace {
class BenchCamera final : public bcp::PhotoSource {
 public:
  bool Begin() {
    SPI.begin();
    device_.write_reg(ARDUCHIP_TEST1, 0x55);
    if (device_.read_reg(ARDUCHIP_TEST1) != 0x55) return false;
    uint8_t id = 0;
    if (!device_.wrSensorReg8_8(0xff, 1)) return false;
    device_.rdSensorReg8_8(OV2640_CHIPID_HIGH, &id);
    if (id != 0x26) return false;
    // The driver's blocking initialization is confined to startup before BCP.
    device_.set_format(JPEG);
    device_.InitCAM();
    return true;
  }

  void Reset() override {
    id_ = 0;
    state_ = Idle;
    cached_ = {};
    // A reset can interrupt a sensor table. Reapply it before the next shot.
    configured_ = 255;
  }

  void Step(uint32_t now) {
    if (state_ == Configuring) {
      // Write at most one register per loop. The library's bulk size setter
      // delays after each register and would stall the control scheduler.
      const uint16_t reg = pgm_read_word(&next_->reg);
      const uint16_t value = pgm_read_word(&next_->val);
      if (reg == 0xff && value == 0xff) {
        configured_ = resolution_;
        state_ = Settling;
        started_ = now;
      } else if (device_.wrSensorReg8_8(reg, value)) {
        ++next_;
      } else {
        configured_ = 255;
        state_ = Failed;
      }
    } else if (state_ == Settling && now - started_ >= 200) {
      device_.flush_fifo();
      device_.clear_fifo_flag();
      device_.start_capture();
      started_ = now;
      state_ = Capturing;
    } else if (state_ == Capturing) {
      if (device_.get_bit(ARDUCHIP_TRIG, CAP_DONE_MASK)) {
        remaining_ = device_.read_fifo_length();
        state_ = remaining_ && remaining_ <= 65535UL ? Ready : Failed;
      } else if (now - started_ >= 2000) {
        state_ = Failed;
      }
    }
  }

  bool Read(const bcp::PhotoRequest& request, uint32_t now,
            bcp::PhotoChunk& out) override {
    if (request.id > id_ && request.offset == 0) {
      id_ = request.id;
      resolution_ = request.resolution;
      offset_ = 0;
      previous_ = 0;
      cached_ = {};
      if (configured_ != resolution_) {
        configured_ = 255;
        next_ = resolution_ == 0 ? OV2640_160x120_JPEG :
                resolution_ == 1 ? OV2640_320x240_JPEG : OV2640_640x480_JPEG;
        state_ = Configuring;
      } else {
        state_ = Settling;
        started_ = now;
      }
      return false;
    }
    if (request.id != id_ || request.resolution != resolution_) return false;
    // A retry must not advance the hardware FIFO a second time.
    if (cached_.id == id_ && cached_.offset == request.offset) {
      out = cached_;
      return true;
    }
    if (request.offset != offset_ || (state_ != Ready && state_ != Failed))
      return false;
    cached_ = {};
    cached_.id = id_;
    cached_.offset = offset_;
    while (state_ == Ready && cached_.count < bcp::kPhotoBytes) {
      const uint8_t data = device_.read_fifo();
      cached_.data[cached_.count++] = data;
      ++offset_;
      --remaining_;
      if (previous_ == 0xff && data == 0xd9) {
        cached_.state = 1;
        state_ = Idle;
      } else if (!remaining_) {
        state_ = Failed;
      }
      previous_ = data;
    }
    if (state_ == Failed) {
      cached_.state = 2;
      cached_.count = 0;
    }
    out = cached_;
    return true;
  }

 private:
  enum State { Idle, Configuring, Settling, Capturing, Ready, Failed };
  State state_ = Idle;
  ArduCAM device_{OV2640, BAJOLS_CAMERA_CS};
  const sensor_reg* next_ = nullptr;
  bcp::PhotoChunk cached_{};
  uint32_t id_ = 0, remaining_ = 0, started_ = 0;
  uint16_t offset_ = 0;
  uint8_t configured_ = 255, resolution_ = 0, previous_ = 0;
};
BenchCamera camera;
}  // namespace

void BeginCamera(bcp::MonitoringRuntime& runtime) {
  if (camera.Begin()) runtime.AttachCamera(camera);
}
void StepCamera(uint32_t now) { camera.Step(now); }
}  // namespace vehicle
}  // namespace bajols
#endif
