#include <cassert>
#include "../../vehicle/src/telemetry/ms5837.h"

struct Bus {
  uint16_t prom[7] = {0x8001, 32000, 35000, 21000, 19000, 32000, 32768};
  uint32_t raw = 8192000;
  uint32_t pressure = 0;
  bool reading_pressure = false;
  bool connected = true;
  uint8_t command = 0, left = 0;
  uint32_t word = 0;
  void beginTransmission(uint8_t address) { assert(address == 0x76); }
  void write(uint8_t cmd) {
    if (cmd == 0x4a || cmd == 0x5a) reading_pressure = cmd == 0x4a;
    command = cmd;
  }
  int endTransmission() { return connected ? 0 : 2; }
  int requestFrom(uint8_t address, uint8_t length) {
    assert(address == 0x76);
    if (command == 0) {
      assert(length == 3);
      word = reading_pressure ? pressure : raw;
    } else {
      assert(length == 2 && command >= 0xa0 && command <= 0xac);
      word = prom[(command - 0xa0) / 2];
    }
    left = length;
    return length;
  }
  int read() { return (word >> (8 * --left)) & 255; }
};

void TestPressure() {
  // TE MS5837-30BA datasheet p. 7 worked example, plus CRC-4.
  Bus bus;
  const uint16_t prom[] = {0x2000, 34982, 36352, 20328, 22354, 26646, 26146};
  for (int i = 0; i < 7; ++i) bus.prom[i] = prom[i];
  bus.raw = 6815414;
  bus.pressure = 4958179;
  bajols::vehicle::Ms5837<Bus, true> sensor(bus);
  int32_t pa;
  uint32_t at;
  for (uint32_t i = 0; i < 51; ++i) sensor.Step(i);
  assert(bus.command == 0x4a && !sensor.PressureSample(50, pa, at));
  sensor.Step(51);
  assert(sensor.PressureSample(51, pa, at) && at == 11);
  assert(pa == 399980 && sensor.Sample(51).value == 19810);
  assert(!sensor.PressureSample(411, pa, at));
  bus.pressure = 0;
  for (uint32_t i = 412; i < 470; ++i) sensor.Step(i);
  assert(!sensor.PressureSample(470, pa, at));
}

int main() {
  TestPressure();
  Bus bus;
  bajols::vehicle::Ms5837<Bus> sensor(bus);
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
