#include <Arduino.h>
#include <BajolsProtocol.h>
#include <RFM69.h>
#include <RFM69registers.h>
#include <SPI.h>
#include <string.h>

#if defined(ARDUINO_ARCH_ESP32)
#include <esp_system.h>
#elif !defined(ARDUINO_AVR_MEGA2560)
#error "The radio bridge supports classic ESP32 and Arduino Mega 2560."
#endif

#ifndef BAJOLS_RF_BUOY
#define BAJOLS_RF_BUOY 0
#endif
#if BAJOLS_RF_BUOY != 0 && BAJOLS_RF_BUOY != 1
#error "BAJOLS_RF_BUOY must be 0 (shore) or 1 (buoy)"
#endif

namespace {
namespace bcp = bajols::bcp;
constexpr bool kBuoy = BAJOLS_RF_BUOY == 1;
constexpr uint8_t kLocalNode = kBuoy ? 2 : 1;
constexpr uint8_t kPeerNode = kBuoy ? 1 : 2;
constexpr uint8_t kNetwork = 73;
// Adafruit 900 MHz RFM69HCW breakout.
constexpr uint8_t kRadioBand = RF69_915MHZ;
constexpr bool kRadioHighPower = true;  // RFM69HCW PA configuration.
#if defined(ARDUINO_ARCH_ESP32)
constexpr uint8_t kRadioSck = 18;
constexpr uint8_t kRadioMiso = 19;
constexpr uint8_t kRadioMosi = 23;
constexpr uint8_t kRadioCs = 27;
constexpr uint8_t kRadioG0 = 26;
constexpr uint8_t kRadioRst = 25;
#else
constexpr uint8_t kRadioCs = 53;
constexpr uint8_t kRadioG0 = 2;
constexpr uint8_t kRadioRst = 9;
#endif
constexpr uint32_t kFrameLifetimeMs = 50;
constexpr uint32_t kReplyWindowMs = 10;
constexpr uint32_t kReplyGuardMs = 2;
constexpr uint32_t kLatestReplyStartMs = 4;
constexpr uint8_t kProtocolTag = 0x10;
// Local USB diagnostic only. Never relay it over RF or to the tether.
constexpr bcp::MessageType kRadioSignal = static_cast<bcp::MessageType>(0xf0);
constexpr uint32_t kSignalIntervalMs = 250;

// Encode negative dBm as a magnitude. Zero means no valid sample.
uint8_t signalMagnitude(int16_t dbm) {
  return dbm >= -128 && dbm < 0 ? static_cast<uint8_t>(-dbm) : 0;
}

constexpr uint8_t kStart = 1;
constexpr uint8_t kEnd = 2;
constexpr size_t kHeaderSize = 5;
constexpr size_t kFragmentCapacity = RF69_MAX_DATA_LEN - kHeaderSize;

#if defined(ARDUINO_ARCH_ESP32)
HardwareSerial& serial_link = kBuoy ? Serial2 : Serial;
#else
HardwareSerial& serial_link = kBuoy ? Serial1 : Serial;
#endif

bool IsReplaceable(bcp::MessageType type) {
  using Type = bcp::MessageType;
  return type == Type::kPhotoChunk || type == Type::kPhotoRequest ||
         type == Type::kMovementCommand || type == Type::kBuoyancyCommand ||
         type == Type::kTelemetry || type == Type::kObjectReport ||
         type == Type::kVehicleStatus || type == Type::kControlTicket;
}

struct WireFrame {
  uint8_t bytes[bcp::kMaxWireSize];
  size_t size = 0;
  uint32_t received_at = 0;
  bool replaceable = false;
};

class FrameQueue {
 public:
  void push(const WireFrame& wire) {
    bcp::Frame decoded;
    bcp::Error error;
    if (!bcp::DecodeFrame(wire.bytes, wire.size, decoded, error) ||
        decoded.header.type == kRadioSignal) {
      return;
    }

    const bool can_replace = IsReplaceable(decoded.header.type);
    expire(millis());
    if (count_ && (decoded.header.type == bcp::MessageType::kPhotoChunk ||
                   decoded.header.type == bcp::MessageType::kPhotoRequest)) return;
    // Stop commands discard queued movement and status traffic, then join the
    // remaining FIFO. A full queue can evict only replaceable traffic.
    if (decoded.header.type == bcp::MessageType::kDisarm ||
        decoded.header.type == bcp::MessageType::kEmergencyStop) {
      for (size_t i = count_; i > 0; --i) {
        if (frames_[i - 1].replaceable) {
          erase(i - 1);
        }
      }
    }
    if (count_ == kCapacity) {
      if (can_replace) {
        return;
      }
      size_t replaceable_index = 0;
      while (replaceable_index < count_ &&
             !frames_[replaceable_index].replaceable) {
        ++replaceable_index;
      }
      if (replaceable_index == count_) {
        return;
      }
      erase(replaceable_index);
    }
    frames_[count_] = wire;
    frames_[count_].replaceable = can_replace;
    ++count_;
  }

  const WireFrame* front() const { return count_ ? &frames_[0] : nullptr; }
  void pop() { erase(0); }

  void expire(uint32_t now) {
    while (count_ && now - frames_[0].received_at >= kFrameLifetimeMs) {
      pop();
    }
  }

 private:
  void erase(size_t index) {
    --count_;
    memmove(frames_ + index, frames_ + index + 1,
            (count_ - index) * sizeof(WireFrame));
  }

  static constexpr size_t kCapacity = 8;
  WireFrame frames_[kCapacity]{};
  size_t count_ = 0;
};

class SerialFramer {
 public:
  void read(FrameQueue& queue, uint32_t now) {
    if (frame_.size && now - frame_.received_at >= kFrameLifetimeMs) {
      discard_ = true;
    }
    // Bound the work so continuous serial input cannot starve the RF schedule.
    for (size_t i = 0; i < 128; ++i) {
      const int value = serial_link.read();
      if (value < 0) {
        return;
      }
      if (!frame_.size) {
        frame_.received_at = now;
      }

      if (!discard_ && frame_.size < sizeof(frame_.bytes)) {
        frame_.bytes[frame_.size++] = static_cast<uint8_t>(value);
      } else {
        discard_ = true;
      }

      if (value == 0) {
        // Zero is the COBS delimiter. Resume framing here after a dropped frame.
        if (!discard_) {
          queue.push(frame_);
        }
        frame_.size = 0;
        discard_ = false;
      }
    }
  }

 private:
  WireFrame frame_{};
  bool discard_ = false;
};

class Radio : public RFM69 {
 public:
  Radio() : RFM69(kRadioCs, kRadioG0, kRadioHighPower) {}

  bool begin() {
    pinMode(kRadioRst, OUTPUT);
    digitalWrite(kRadioRst, HIGH);
    delay(1);
    digitalWrite(kRadioRst, LOW);
    delay(10);
#if defined(ARDUINO_ARCH_ESP32)
    SPI.begin(kRadioSck, kRadioMiso, kRadioMosi, kRadioCs);
#else
    SPI.begin();
#endif
    if (!initialize(kRadioBand, kLocalNode, kNetwork)) return false;

    setPowerDBm(0);
    // 32 MHz / 128 = 250 kbit/s. Deviation is about 125 kHz.
    writeReg(REG_BITRATEMSB, 0);
    writeReg(REG_BITRATELSB, 128);
    writeReg(REG_FDEVMSB, 0x08);
    writeReg(REG_FDEVLSB, 0);
    writeReg(REG_RXBW, RF_RXBW_DCCFREQ_010 | RF_RXBW_MANT_16 | RF_RXBW_EXP_0);
    writeReg(REG_PAYLOADLENGTH, RF69_MAX_DATA_LEN + 3);
    receiveDone();
    return true;
  }

  void transmit(const uint8_t* data, size_t size) {
    // The poll/reply schedule owns airtime. Use the driver's FIFO envelope
    // with bounded waits so a radio fault cannot stall the serial service.
    setMode(RF69_MODE_STANDBY);
    if (waitFor(REG_IRQFLAGS1, RF_IRQFLAGS1_MODEREADY, 1000)) {
      writeReg(REG_IRQFLAGS2, RF_IRQFLAGS2_FIFOOVERRUN);
      select();
      SPI.transfer(REG_FIFO | 0x80);
      SPI.transfer(static_cast<uint8_t>(size + 3));
      SPI.transfer(kPeerNode);
      SPI.transfer(kLocalNode);
      SPI.transfer(0);  // Driver control byte. No RF ACK request.
      for (size_t i = 0; i < size; ++i) SPI.transfer(data[i]);
      unselect();
      setMode(RF69_MODE_TX);
      waitFor(REG_IRQFLAGS2, RF_IRQFLAGS2_PACKETSENT, 4000);
      setMode(RF69_MODE_STANDBY);
    }
    receiveDone();
  }

 private:
  bool waitFor(uint8_t reg, uint8_t mask, uint32_t timeout_us) {
    const uint32_t start = micros();
    do {
      if (readReg(reg) & mask) return true;
    } while (micros() - start < timeout_us);
    return false;
  }
};

class Bridge {
 public:
  bool begin() {
#if defined(ARDUINO_ARCH_ESP32)
    serial_link.setRxBufferSize(512);
    if (kBuoy) {
      serial_link.begin(bcp::kSerialBaudRate, SERIAL_8N1, 16, 17);
    } else {
      serial_link.begin(bcp::kSerialBaudRate, SERIAL_8N1);
    }
    slot_ = esp_random();
#else
    serial_link.begin(bcp::kSerialBaudRate, SERIAL_8N1);
    slot_ = micros();
#endif
    return radio_.begin();
  }

  void service() {
    receiveRadio();
    uint32_t now = millis();
    serial_input_.read(to_radio_, now);
    writeSerial(now);

    // The shore opens every slot with a poll. The buoy may only respond in
    // that slot's reply window, even if it has queued data.
    now = millis();
    if (kBuoy) {
      const uint32_t age = now - slot_started_at_;
      if (slot_pending_ && age >= kReplyGuardMs) {
        slot_pending_ = false;
        if (age <= kLatestReplyStartMs) {
          transmit(now);
        } else {
          send_offset_ = 0;
        }
      }
    } else if (!has_sent_poll_ || now - slot_started_at_ >= kReplyWindowMs) {
      if (slot_pending_) {
        incoming_.size = 0;  // A missing reply breaks a fragmented frame.
      }
      ++slot_;
      transmit(now);
      slot_started_at_ = millis();
      slot_pending_ = true;
      has_sent_poll_ = true;
    }
  }

 private:
  // Report only new measurements, between complete frames, and only if
  // the entire diagnostic fits immediately in the shore USB TX buffer.
  void writeSignal(uint32_t now, size_t space) {
    if (kBuoy || space < 22 || now - reported_at_ < kSignalIntervalMs ||
        (!shore_rx_ && !buoy_rx_)) return;
    bcp::Frame signal = {};
    signal.header.type = kRadioSignal;
    signal.payload_length = 2;
    signal.payload[0] = shore_rx_;
    signal.payload[1] = buoy_rx_;
    bcp::Error error;
    size_t length;
    if (bcp::EncodeFrame(signal, serial_output_.bytes, sizeof(serial_output_.bytes),
                         length, error)) {
      serial_link.write(serial_output_.bytes, length);
      reported_at_ = now;
      shore_rx_ = buoy_rx_ = 0;
    }
  }

  void writeSerial(uint32_t now) {
    const size_t space = serial_link.availableForWrite();
    if (!space) {
      return;
    }
    to_serial_.expire(now);
    if (!serial_offset_) {
      const WireFrame* frame = to_serial_.front();
      if (!frame) {
        writeSignal(now, space);
        return;
      }
      serial_output_ = *frame;
      to_serial_.pop();
    }

    // A BCP frame can exceed the Mega's TX buffer. Finish a started frame
    // across service calls without blocking the radio or interleaving frames.
    const size_t remaining = serial_output_.size - serial_offset_;
    const size_t count = space < remaining ? space : remaining;
    serial_offset_ += serial_link.write(serial_output_.bytes + serial_offset_, count);
    if (serial_offset_ == serial_output_.size) {
      serial_offset_ = 0;
    }
  }

  void transmit(uint32_t now) {
    // Every packet starts with flags and a little-endian slot counter.
    // A header with no fragment still serves as a poll or reply.
    uint8_t packet[RF69_MAX_DATA_LEN] = {kProtocolTag};
    for (size_t i = 0; i < 4; ++i) {
      packet[1 + i] = static_cast<uint8_t>(slot_ >> (8 * i));
    }

    // Continue a fragment sequence only in consecutive slots and while fresh.
    if (send_offset_ && (now - outgoing_.received_at >= kFrameLifetimeMs ||
                         slot_ != last_sent_fragment_slot_ + 1u)) {
      send_offset_ = 0;
    }
    if (!send_offset_) {
      to_radio_.expire(now);
      outgoing_.size = 0;
      if (const WireFrame* next = to_radio_.front()) {
        outgoing_ = *next;
        to_radio_.pop();
      }
    }

    size_t length = 0;
    if (outgoing_.size) {
      const size_t remaining = outgoing_.size - send_offset_;
      length = remaining < kFragmentCapacity ? remaining : kFragmentCapacity;
      if (!send_offset_) {
        packet[0] |= kStart;
      }
      memcpy(packet + kHeaderSize, outgoing_.bytes + send_offset_, length);
      send_offset_ += length;
      last_sent_fragment_slot_ = slot_;
      if (send_offset_ == outgoing_.size) {
        packet[0] |= kEnd;
        send_offset_ = 0;
      }
    }
    // An unflagged one-byte body cannot be a BCP fragment. Use otherwise
    // empty replies for poll RSSI without reducing the 56-byte data budget.
    if (kBuoy && !length && buoy_rx_) {
      packet[kHeaderSize] = buoy_rx_;
      length = 1;
    }
    radio_.transmit(packet, kHeaderSize + length);
  }

  void receiveRadio() {
    if (!radio_.receiveDone() || radio_.SENDERID != kPeerNode ||
        radio_.TARGETID != kLocalNode || radio_.DATALEN < kHeaderSize ||
        radio_.DATALEN > RF69_MAX_DATA_LEN) {
      return;
    }

    const uint8_t* packet = radio_.DATA;
    const uint8_t flags = packet[0] & (kStart | kEnd);
    if ((packet[0] & ~(kStart | kEnd)) != kProtocolTag) {
      return;
    }

    uint32_t slot = 0;
    for (size_t i = 0; i < 4; ++i) {
      slot |= static_cast<uint32_t>(packet[1 + i]) << (8 * i);
    }
    const uint32_t now = millis();
    if (kBuoy) {
      if (has_received_poll_ && slot == slot_) {
        return;
      }
      slot_ = slot;
      slot_started_at_ = now;
      slot_pending_ = true;
      has_received_poll_ = true;
      buoy_rx_ = signalMagnitude(radio_.RSSI);
    } else {
      if (!slot_pending_ || slot != slot_ ||
          now - slot_started_at_ >= kReplyWindowMs) {
        return;
      }
      slot_pending_ = false;
      shore_rx_ = signalMagnitude(radio_.RSSI);
      if (!flags && radio_.DATALEN == kHeaderSize + 1) {
        if (packet[kHeaderSize] <= 128) buoy_rx_ = packet[kHeaderSize];
        incoming_.size = 0;
        return;
      }
    }
    acceptFragment(packet + kHeaderSize, radio_.DATALEN - kHeaderSize, flags, now);
  }

  void acceptFragment(const uint8_t* bytes, size_t length, uint8_t flags,
                      uint32_t now) {
    if (flags & kStart) {
      incoming_.size = 0;
      incoming_.received_at = now;
    } else if (!incoming_.size || slot_ != last_received_fragment_slot_ + 1u ||
               now - incoming_.received_at >= kFrameLifetimeMs) {
      incoming_.size = 0;
      return;
    }

    if (!length || (!(flags & kEnd) && length != kFragmentCapacity) ||
        length > sizeof(incoming_.bytes) - incoming_.size) {
      incoming_.size = 0;
      return;
    }

    memcpy(incoming_.bytes + incoming_.size, bytes, length);
    incoming_.size += length;
    last_received_fragment_slot_ = slot_;
    if (flags & kEnd) {
      to_serial_.push(incoming_);
      incoming_.size = 0;
    }
  }

  Radio radio_;
  SerialFramer serial_input_;
  FrameQueue to_radio_;
  FrameQueue to_serial_;
  WireFrame serial_output_{};
  WireFrame outgoing_{};
  WireFrame incoming_{};
  size_t send_offset_ = 0;
  size_t serial_offset_ = 0;
  uint8_t shore_rx_ = 0;
  uint8_t buoy_rx_ = 0;
  uint32_t reported_at_ = 0;
  uint32_t slot_ = 0;
  uint32_t slot_started_at_ = 0;
  uint32_t last_sent_fragment_slot_ = 0;
  uint32_t last_received_fragment_slot_ = 0;
  bool slot_pending_ = false;
  bool has_received_poll_ = false;
  bool has_sent_poll_ = false;
};

Bridge bridge;
bool radio_ready = false;
}  // namespace

void setup() {
  radio_ready = bridge.begin();
}

void loop() {
  if (radio_ready) {
    bridge.service();
  }
#if defined(ARDUINO_ARCH_ESP32)
  delay(1);
#endif
}
