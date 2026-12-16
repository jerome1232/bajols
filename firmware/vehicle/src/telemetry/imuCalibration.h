// Included inside mpuAttitude's private namespace for the opt-in Mega USB build.
// Units on disk and wire: mg, scale delta in thousandths, mdps, tenths of uT.
struct Calibration {
  int16_t offset[3], scale[3], gyro[3], mag[3];
  // Unit quaternion XYZW, scaled by 32767. All zeros selects the legacy axes.
  int16_t mount[4];
  // Applied only to the tilt-compensated magnetic bearing.
  int16_t reverse, bow_degrees;
  int16_t magnetic_axes;
};
struct Slot {
  uint8_t version, sensor;
  uint16_t sequence;
  Calibration values;
  uint16_t crc;
};
static_assert(sizeof(Slot) == 44, "Unexpected AVR calibration layout");
constexpr int kFirstSlot = 3968;
Calibration correction = {};
uint8_t sensor = 0;
bool calibrating = false;
int active_slot = -1;
uint16_t sequence = 0;

uint16_t Checksum(const void* data, size_t length) {
  auto bytes = static_cast<const uint8_t*>(data);
  uint16_t crc = 0xffff;
  while (length--) crc = _crc16_update(crc, *bytes++);
  return crc;
}

bool Plausible(const Calibration& c) {
  for (byte i = 0; i < 3; ++i) {
    if (abs(long(c.offset[i])) > 250 || abs(long(c.scale[i])) > 250 ||
        abs(long(c.gyro[i])) > 15000 || abs(long(c.mag[i])) > 5000) return false;
  }
  if ((c.reverse != 0 && c.reverse != 1) || c.bow_degrees < 0 || c.bow_degrees >= 360)
    return false;
  if (c.magnetic_axes < 0 || c.magnetic_axes >= 48) return false;
  float length = 0;
  for (int16_t n : c.mount) length += float(n) * n;
  return length == 0 || (length > 1.0735e9f && length < 1.0739e9f);
}

Vector RotateToHull(Vector v) {
  const auto q = correction.mount;
  const float x = q[0] / 32767.0f, y = q[1] / 32767.0f;
  const float z = q[2] / 32767.0f, w = q[3] / 32767.0f;
  const Vector t = {2 * (y * v.z - z * v.y), 2 * (z * v.x - x * v.z),
                    2 * (x * v.y - y * v.x)};
  return {v.x + w * t.x + y * t.z - z * t.y,
          v.y + w * t.y + z * t.x - x * t.z,
          v.z + w * t.z + x * t.y - y * t.x};
}

// Match ImuCalibration.MapField. Bits 0..2 negate the output axes.
Vector MapField(Vector v) {
  const byte code = correction.magnetic_axes;
  const float input[] = {v.x, v.y, v.z};
  const byte first = code / 16;
  const byte second = (code & 8) ? (first == 2 ? 1 : 2) : (first == 0 ? 1 : 0);
  return {(code & 1) ? -input[first] : input[first],
          (code & 2) ? -input[second] : input[second],
          (code & 4) ? -input[3 - first - second] : input[3 - first - second]};
}

// Match the sensor type before comparing sequence numbers. The signed
// difference handles wraparound between consecutive saves in the two slots.
// An older record retains its original CRC coverage until a new save.
void SelectCalibration(uint8_t id) {
  sensor = id;
  active_slot = -1;
  correction = {};
  sequence = 0;
  if (!sensor) return;
  for (int address = kFirstSlot; address < 4096; address += 64) {
    Slot s;
    EEPROM.get(address, s);
    // Older slots have their CRC immediately after the last stored field.
    if (s.version >= 1 && s.version <= 3) {
      const size_t size = s.version == 1 ? offsetof(Calibration, mount)
                        : s.version == 2 ? offsetof(Calibration, reverse)
                                         : offsetof(Calibration, magnetic_axes);
      auto bytes = reinterpret_cast<byte*>(&s.values);
      uint16_t stored;
      memcpy(&stored, bytes + size, sizeof(stored));
      if (stored != Checksum(&s, offsetof(Slot, values) + size)) continue;
      memset(bytes + size, 0, sizeof(s.values) - size);
    } else if (s.version != 4 || s.crc != Checksum(&s, offsetof(Slot, crc))) {
      continue;
    }
    if (s.sensor == sensor && Plausible(s.values) &&
        (active_slot < 0 || int16_t(s.sequence - sequence) > 0)) {
      correction = s.values;
      sequence = s.sequence;
      active_slot = address;
    }
  }
}

bool StoreCalibration(const Calibration& values) {
  if (!Plausible(values)) return false;
  if (!memcmp(&values, &correction, sizeof(values))) return true;
  const int address = active_slot == kFirstSlot ? kFirstSlot + 64 : kFirstSlot;
  Slot s = {4, sensor, uint16_t(sequence + 1), values, 0};
  s.crc = Checksum(&s, offsetof(Slot, crc));
  // Invalidate first and commit last. Keep the previous slot on interrupted writes.
  EEPROM.update(address, 0);
  for (size_t i = 1; i < sizeof(s); ++i)
    EEPROM.update(address + i, reinterpret_cast<const byte*>(&s)[i]);
  EEPROM.update(address, s.version);
  SelectCalibration(sensor);
  return active_slot == address && !memcmp(&values, &correction, sizeof(values));
}

void ApplyCalibration(Vector& a, Vector& g) {
  float* acc[] = {&a.x, &a.y, &a.z};
  float* gyro[] = {&g.x, &g.y, &g.z};
  for (byte i = 0; i < 3; ++i) {
    *acc[i] = (*acc[i] - correction.offset[i] * .001f) * (1 + correction.scale[i] * .001f);
    *gyro[i] -= correction.gyro[i] * (PI / 180000.0f);
  }
  a = RotateToHull(a);
  g = RotateToHull(g);
}

int32_t AlignCompass(int32_t angle) {
  const int32_t directed = correction.reverse ? -angle : angle;
  return (directed + correction.bow_degrees * 100L + 36000L) % 36000L;
}

void PrintVector(Vector v, float scale) {
  Serial.print(' '); Serial.print(lroundf(v.x * scale));
  Serial.print(' '); Serial.print(lroundf(v.y * scale));
  Serial.print(' '); Serial.print(lroundf(v.z * scale));
}

void SampleCalibration(Vector a, Vector g, Vector m, bool fresh, uint32_t now) {
  static uint32_t sent = 0;
  if (now - sent < 50) return;
  sent = now;
  Serial.print(F("IMU "));
  Serial.print(sensor);
  PrintVector(a, 1000);
  PrintVector(g, 180000.0f / PI);
  if (fresh) PrintVector(m, 10);
  Serial.println();
}

void PrintSettings() {
  Serial.print(F("SET "));
  Serial.print(sensor);
  Serial.print(' ');
  const auto bytes = reinterpret_cast<const byte*>(&correction);
  for (size_t i = 0; i < sizeof(correction); ++i) {
    if (bytes[i] < 16) Serial.print('0');
    Serial.print(bytes[i], HEX);
  }
  Serial.println();
}

bool DecodeSave(const char* line, Calibration& c) {
  constexpr size_t size = sizeof(Calibration);
  byte bytes[size + 2] = {};
  if (strlen(line) != 1 + 2 * sizeof(bytes) || *line != 'S') return false;
  for (byte i = 0; i < 2 * sizeof(bytes); ++i) {
    const char digit = line[i + 1];
    const char* digits = "0123456789ABCDEF";
    const char* p = strchr(digits, digit);
    if (!p) return false;
    bytes[i / 2] = bytes[i / 2] * 16 + (p - digits);
  }
  if (Checksum(bytes, size) != (bytes[size] | (uint16_t(bytes[size + 1]) << 8))) return false;
  memcpy(&c, bytes, sizeof(c));
  return true;
}
