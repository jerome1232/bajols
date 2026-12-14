// Included in mpuAttitude.cpp only in the writable Mega maintenance build.
// A one-shot request and the latest recording share a scratch region separate
// from both calibration slots and the BCP identity/emergency journal.
namespace capture {
constexpr int kBase = 2048;
constexpr int kPoints = kBase + 16;
constexpr uint16_t kCapacity = 300;
constexpr byte kPlanned = 0xB7;
constexpr byte kComplete = 0xD3;
struct Header {
  byte state, version, id, dimensions;
  uint16_t calibration_crc, count, data_crc, header_crc;
};
struct Point { int16_t x, y, z; };
static_assert(sizeof(Header) <= 16 && kPoints + kCapacity * sizeof(Point) <= kFirstSlot,
              "Compass log overlaps calibration slots");
Header log = {};
bool running = false;
uint32_t started = 0, last_point = 0;

bool Valid(const Header& h, byte state) {
  return h.state == state && h.version == 1 && (h.id == 0x70 || h.id == 0x71) &&
         (h.dimensions == 2 || h.dimensions == 3) && h.count <= kCapacity &&
         h.header_crc == Checksum(&h, offsetof(Header, header_crc));
}

bool Commit(byte state) {
  log.state = state;
  log.header_crc = Checksum(&log, offsetof(Header, header_crc));
  EEPROM.update(kBase, 0);
  const auto bytes = reinterpret_cast<const byte*>(&log);
  for (size_t i = 1; i < sizeof(log); ++i) EEPROM.update(kBase + i, bytes[i]);
  EEPROM.update(kBase, state);
  Header check;
  EEPROM.get(kBase, check);
  return memcmp(&log, &check, sizeof(log)) == 0;
}

bool Plan(byte dimensions) {
  log = {0, 1, sensor, dimensions, Checksum(&correction, offsetof(Calibration, reverse)),
         0, 0xffff, 0};
  return Commit(kPlanned);
}

bool Begin(uint32_t now) {
  EEPROM.get(kBase, log);
  if (!Valid(log, kPlanned) || log.count != 0) return false;
  EEPROM.update(kBase, 0);  // consume once, even if interrupted
  if (EEPROM.read(kBase) != 0) return false;
  pinMode(LED_BUILTIN, OUTPUT);
  started = now;
  running = true;
  return true;
}

void Collect(Vector a, Vector m, bool fresh, uint32_t now) {
  if (!fresh || sensor != log.id || now - started < 5000 ||
      now - last_point < 200 || log.count >= kCapacity ||
      Checksum(&correction, offsetof(Calibration, reverse)) != log.calibration_crc) return;
  if (log.dimensions == 2) {
    Vector unused = {};
    ApplyCalibration(a, unused);
    if (fabsf(a.Length() - 1) > .12f || hypotf(a.x, a.y) > .12f) return;
  }
  if (fabsf(m.x) > 3200 || fabsf(m.y) > 3200 || fabsf(m.z) > 3200) return;
  Point point = {int16_t(lroundf(m.x * 10)), int16_t(lroundf(m.y * 10)), int16_t(lroundf(m.z * 10))};
  last_point = now;
  int address = kPoints + log.count * sizeof(point);
  const auto bytes = reinterpret_cast<const byte*>(&point);
  for (size_t i = 0; i < sizeof(point); ++i) {
    EEPROM.update(address + i, bytes[i]);
    log.data_crc = _crc16_update(log.data_crc, bytes[i]);
  }
  ++log.count;
}

void Tick(uint32_t now) {
  const uint32_t elapsed = now - started;
  if (elapsed < 65000) {
    digitalWrite(LED_BUILTIN, (elapsed / (elapsed < 5000 ? 500 : 125)) & 1);
    StepImuAttitude(now);
    return;
  }
  running = false;
  digitalWrite(LED_BUILTIN, Commit(kComplete) ? HIGH : LOW);
}

void Download() {
  Header h;
  EEPROM.get(kBase, h);
  if (!Valid(h, kComplete)) {
    Serial.println(F("NOLOG"));
    return;
  }
  if (h.id != sensor || h.calibration_crc != Checksum(&correction, offsetof(Calibration, reverse))) {
    Serial.println(F("LOGMISMATCH"));
    return;
  }
  Serial.print(F("LOG "));
  Serial.print(h.dimensions);
  Serial.print(' ');
  Serial.print(h.count);
  Serial.print(' ');
  Serial.print(h.data_crc);
  Serial.print(' ');
  for (uint16_t i = 0; i < h.count * sizeof(Point); ++i) {
    byte v = EEPROM.read(kPoints + i);
    if (v < 16) Serial.print('0');
    Serial.print(v, HEX);
  }
  Serial.println();
}
}  // namespace capture
