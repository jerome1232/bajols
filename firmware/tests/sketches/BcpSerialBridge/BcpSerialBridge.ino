#include <BajolsProtocol.h>

namespace {
// Transfer a bounded batch without consuming bytes the destination cannot queue.
void Forward(HardwareSerial& source, HardwareSerial& destination) {
  for (uint8_t count = 0; count < 32 && destination.availableForWrite() > 0; ++count) {
    const int byte = source.read();
    if (byte < 0) {
      break;
    }
    destination.write(static_cast<uint8_t>(byte));
  }
}
}  // namespace

void setup() {
  Serial.begin(bajols::bcp::kSerialBaudRate, SERIAL_8N1);
  Serial1.begin(bajols::bcp::kSerialBaudRate, SERIAL_8N1);
}

void loop() {
  Forward(Serial, Serial1);
  Forward(Serial1, Serial);
}
