#include <cassert>
#include "../../vehicle/src/telemetry/ms5837.h"

struct Bus {
  uint16_t prom[7] = {0x8001, 32000, 35000, 21000, 19000, 32000, 32768};
  uint32_t raw = 8192000;
  bool connected = true;
  uint8_t command = 0, left = 0;
  uint32_t word = 0;
  void beginTransmission(uint8_t address) { assert(address == 0x76); }
  void write(uint8_t cmd) { command = cmd; }
  int endTransmission() { return connected ? 0 : 2; }
  int requestFrom(uint8_t address, uint8_t length) {
    assert(address == 0x76);
    if (command == 0) {
      assert(length == 3);
      word = raw;
    } else {
      assert(length == 2 && command >= 0xa0 && command <= 0xac);
      word = prom[(command - 0xa0) / 2];
    }
    left = length;
    return length;
  }
  int read() { return (word >> (8 * --left)) & 255; }
};

int main() {
  Bus bus;
  bajols::vehicle::Ms5837Temperature<Bus> sensor(bus);
  auto step = [&](uint32_t from, uint32_t until) {
    for (uint32_t t = from; t <= until; ++t) sensor.Step(t);
  };
  step(0, 30);
  assert(bus.command == 0x5a && sensor.Sample(30).quality_flags == 8);
  sensor.Step(31);
  auto reading = sensor.Sample(31);
  assert(reading.measurement_id == bajols::bcp::MeasurementId::kWaterTemperature);
  assert(reading.quality_flags == 1 && reading.value == 20000);
  assert(reading.sample_age_ms == 20);
  assert(sensor.Sample(411).sample_age_ms == bajols::bcp::kUnknownAgeMs);

  // Exercise both second-order corrections, including a negative result.
  bus.raw = 8192000 - 524288;
  step(411, 435);
  assert(sensor.Sample(435).value == -1440);
  bus.raw = 8192000 + 524288;
  step(436, 640);
  assert(sensor.Sample(640).value == 40440);
  bus.connected = false;
  step(641, 850);
  assert(sensor.Sample(850).quality_flags == 8);
  bus.connected = true;
  bus.prom[0] ^= 0x1000;
  step(851, 1900);
  assert(sensor.Sample(1900).quality_flags == 8);
  bus.prom[0] ^= 0x1000;
  step(1901, 2900);
  assert(sensor.Sample(2900).value == 40440);
  bus.raw = 0xffffff;
  step(2901, 3150);
  assert(sensor.Sample(3150).quality_flags == 8);
}
