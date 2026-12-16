#include <cassert>
#include "../../vehicle/src/telemetry/mahony.h"

using namespace bajols::vehicle;

int main() {
  const Vector up = {0, 0, 1}, zero = {}, north = {24, 0, -40};
  Mahony f;
  f.SetInitialTilt({0, .5f, .8660254f});
  for (int i = 0; i < 400; ++i) f.Update(zero, up, 1, nullptr, .01f);
  assert(fabsf(f.Up().y) < .01f && !f.referenced);
  f = Mahony{};
  f.Update(zero, {2, 0, 0}, 2, nullptr, .01f);
  assert(f.Up().x == 0);
  // Residual gyro drift converges, then stays compensated without a compass.
  for (int i = 0; i < 15000; ++i)
    f.Update({0, 0, .02f}, up, 1, &north, .01f);
  assert(fabsf(f.integral.z + .02f) < .001f);
  for (int i = 0; i < 500; ++i)
    f.Update({0, 0, .02f}, up, 1, nullptr, .01f);
  assert(fabsf(f.Yaw()) < .005f);
  assert(f.MagneticError({0, 80, 0}) == 0);
  // Clockwise turn from just west of north, with either compass direction.
  for (int sign = -1; sign <= 1; sign += 2) {
    f = Mahony{};
    f.reverse = sign < 0;
    for (int i = 0; i < 200; ++i) {
      const float angle = sign * (i * .01f - .1f);
      const Vector m = {24*cosf(angle), 24*sinf(angle), -40};
      f.Update({0, 0, -1}, up, 1, &m, .01f);
    }
    assert(fabsf(f.Yaw() - 2) < .001f);
    assert(fabsf(f.north + f.Yaw() - 1.9f) < .001f);
  }
}
