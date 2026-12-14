#pragma once

#include <math.h>

namespace bajols {
namespace vehicle {

struct Vector {
  float x, y, z;
  float Length() const { return sqrtf(x * x + y * y + z * z); }
};

struct Quaternion {
  float w, x, y, z;
};

struct Mahony {
  Quaternion pose = {1, 0, 0, 0};
  Vector integral = {};
  bool reverse = false;
  bool referenced = false;
  float north = 0;
  float field_strength = 0;

  Vector Up() const {
    return {2 * (pose.x * pose.z - pose.w * pose.y),
            2 * (pose.y * pose.z + pose.w * pose.x),
            1 - 2 * (pose.x * pose.x + pose.y * pose.y)};
  }

  void SetInitialTilt(const Vector& accel) {
    const float roll = 0.5f * atan2f(accel.y, accel.z);
    const float pitch = 0.5f * atan2f(-accel.x, hypotf(accel.y, accel.z));
    pose = {cosf(roll) * cosf(pitch), sinf(roll) * cosf(pitch),
            cosf(roll) * sinf(pitch), -sinf(roll) * sinf(pitch)};
  }

  float Yaw() const {
    return -atan2f(2 * (pose.w * pose.z + pose.x * pose.y),
                   1 - 2 * (pose.y * pose.y + pose.z * pose.z));
  }

  static bool CompassHeading(const Vector& up, const Vector& m, float& heading) {
    const float vertical = up.x*m.x + up.y*m.y + up.z*m.z;
    const float forward = m.x - up.x * vertical;
    const float left = up.z * m.y - up.y * m.z;
    if (forward * forward + left * left < 1.0f) return false;
    heading = atan2f(left, forward);
    return true;
  }

  // Rotate the field into the startup frame and project onto its horizontal
  // plane. Only correct about gravity, so magnetic dip cannot steer tilt.
  float MagneticError(const Vector& m) {
    const float strength = m.Length();
    if (strength < 10 || strength > 100 ||
        (referenced && fabsf(strength - field_strength) > .25f * field_strength))
      return 0;
    float heading;
    if (!CompassHeading(Up(), m, heading)) return 0;
    const float observed = (reverse ? -heading : heading) - Yaw();
    if (!referenced) {
      north = observed;
      field_strength = strength;
      referenced = true;
      return 0;
    }
    // Signed cross product of observed and reference north.
    return sinf(north - observed);
  }

  void Update(Vector gyro, const Vector& accel, float accel_norm,
              const Vector* field, float dt) {
    const Vector up = Up();
    const float yaw_error = field ? MagneticError(*field) : 0;
    Vector error = {up.x * yaw_error, up.y * yaw_error, up.z * yaw_error};
    if (fabsf(accel_norm - 1.0f) < 0.15f) {
      error.x += (accel.y * up.z - accel.z * up.y) / accel_norm;
      error.y += (accel.z * up.x - accel.x * up.z) / accel_norm;
      error.z += (accel.x * up.y - accel.y * up.x) / accel_norm;
    }
    // Mahony PI feedback. Bound residual gyro bias correction to 0.05 rad/s.
    const auto correct = [dt](float e, float& i) {
      i = fmaxf(-.05f, fminf(.05f, i + .05f * e * dt));
      return 2.0f * e + i;
    };
    gyro.x += correct(error.x, integral.x);
    gyro.y += correct(error.y, integral.y);
    gyro.z += correct(error.z, integral.z);
    const Quaternion q = pose;
    const float half_dt = 0.5f * dt;
    pose = {q.w - half_dt * (q.x * gyro.x + q.y * gyro.y + q.z * gyro.z),
            q.x + half_dt * (q.w * gyro.x + q.y * gyro.z - q.z * gyro.y),
            q.y + half_dt * (q.w * gyro.y + q.z * gyro.x - q.x * gyro.z),
            q.z + half_dt * (q.w * gyro.z + q.x * gyro.y - q.y * gyro.x)};
    const float length = sqrtf(pose.w * pose.w + pose.x * pose.x +
                               pose.y * pose.y + pose.z * pose.z);
    pose.w /= length;
    pose.x /= length;
    pose.y /= length;
    pose.z /= length;
  }
};

}  // namespace vehicle
}  // namespace bajols
