#pragma once
#include <BajolsSession.h>

namespace bajols {
namespace vehicle {

// One outstanding VC0706 command. Prefetch the next chunk while the last
// reply travels over BCP, retaining the last reply for duplicate requests.
template <typename Port>
class Vc0706 final : public bcp::PhotoSource {
 public:
  explicit Vc0706(Port& port) : port_(port) {}

  void Reset() override {
    state_ = Idle;
    id_ = 0;
    cached_ = {};
  }

  bool Read(const bcp::PhotoRequest& request, uint32_t now,
            bcp::PhotoChunk& out) override {
    if (!request.id || request.resolution > 2) return false;
    if (request.id > id_ && !request.offset) {
      id_ = request.id;
      size_ = request.resolution;
      cached_ = {};
      next_ = {};
      next_.id = id_;
      state_ = Drain;
      started_ = now;
      return false;
    }
    if (request.id != id_ || request.resolution != size_) return false;
    if (cached_.id && cached_.offset == request.offset) {
      out = cached_;
      return true;
    }
    if (state_ != Ready || request.offset != next_.offset) return false;
    out = cached_ = next_;
    if (next_.state) {
      state_ = Idle;
    } else {
      next_.offset += next_.count;
      Fetch(now);
    }
    return true;
  }

  void Step(uint32_t now) {
    if (state_ == Idle || state_ == Ready) return;
    if (now - started_ >= 600) return Fail();
    if (state_ == Drain) {
      // Discard any interrupted read, including bytes still on the wire.
      for (uint8_t i = 0; i < 64 && port_.read() >= 0; ++i) {}
      if (now - started_ >= 60) {
        const uint8_t resume[] = {0x56, 0, 0x36, 1, 3};
        Send(Resume, resume, now);
      }
      return;
    }
    if (state_ == Settle) {
      if (now - started_ >= 250) {
        const uint8_t freeze[] = {0x56, 0, 0x36, 1, 0};
        Send(Freeze, freeze, now);
      }
      return;
    }
    for (uint8_t i = 0; i < 64; ++i) {
      int data = port_.read();
      if (data < 0) return;
      // READ_FBUF brackets raw JPEG bytes with identical five-byte ACKs.
      uint8_t index = received_++;
      if (state_ == Fetching && index >= 5 && index < 5 + next_.count) {
        next_.data[index - 5] = data;
      } else if (state_ == Length && index >= 5) {
        if (index < 7 && data) return Fail();
        remaining_ = (remaining_ << 8) | data;
      } else {
        if (index >= 5) index -= 5 + next_.count;
        const uint8_t ack[] = {0x76, 0, command_, 0, uint8_t(state_ == Length ? 4 : 0)};
        if (data != ack[index]) return Fail();
      }
      if (received_ == expected_) return Complete(now);
    }
  }

 private:
  enum State { Idle, Drain, Resume, Configure, Settle, Freeze, Length, Fetching, Ready };
  Port& port_;
  State state_ = Idle;
  bcp::PhotoChunk cached_{}, next_{};
  uint32_t id_ = 0, started_ = 0;
  uint16_t remaining_ = 0;
  uint8_t size_ = 0, command_ = 0, received_ = 0, expected_ = 0;

  void Fail() {
    next_.state = 2;
    next_.count = 0;
    state_ = Ready;
  }

  template <size_t N>
  void Send(State state, const uint8_t (&bytes)[N], uint32_t now) {
    if (port_.availableForWrite() < int(N)) return Fail();
    state_ = state;
    started_ = now;
    command_ = bytes[2];
    received_ = 0;
    expected_ = state == Length ? 9 : state == Fetching ? 10 + next_.count : 5;
    port_.write(bytes, N);
  }

  void Fetch(uint32_t now) {
    next_.count = remaining_ < bcp::kPhotoBytes ? remaining_ : bcp::kPhotoBytes;
    const uint8_t read[] = {0x56, 0, 0x32, 12, 0, 0x0a, 0, 0,
                            uint8_t(next_.offset >> 8), uint8_t(next_.offset),
                            0, 0, 0, next_.count, 0, 10};
    Send(Fetching, read, now);
  }

  void Complete(uint32_t now) {
    if (state_ == Resume) {
      const uint8_t configure[] = {0x56, 0, 0x31, 5, 4, 1, 0, 0x19,
                                   uint8_t((2 - size_) * 0x11)};
      Send(Configure, configure, now);
    } else if (state_ == Configure) {
      started_ = now;
      state_ = Settle;
    } else if (state_ == Freeze) {
      remaining_ = 0;
      const uint8_t length[] = {0x56, 0, 0x34, 1, 0};
      Send(Length, length, now);
    } else if (state_ == Length) {
      if (!remaining_) return Fail();
      Fetch(now);
    } else {
      remaining_ -= next_.count;
      next_.state = remaining_ ? 0 : 1;
      state_ = Ready;
    }
  }
};
}  // namespace vehicle
}  // namespace bajols
