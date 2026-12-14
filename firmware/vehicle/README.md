# Vehicle BCP integration

## 1. USB serial actuator bench build

Use the Mega 2560 BCP bench profile on a dry bench with the propeller removed.
It requires provisioned writable EEPROM and physical ownership, stop and reset
switches. BCP runs on the Mega’s USB serial port at 115200 baud, 8N1.
[Compile, upload and test](../BUILD_AND_PROVISION.md#mega-compile-and-upload-with-actuator-writes) · [Actuator and switch wiring](../../Documentation/Wiring/MEGA_ACTUATORS.md#mega-bcp-bench-control-profile)

## 2. Two-Mega random dive bench

A second Mega can exercise propulsion, yaw and dive effort over Serial1.
See the [controller sketch and wiring](../tests/sketches/BcpRandomDive/README.md).

## 3. RF bench build

Build the two ESP32 radio bridges and check the RF transport with an actuator-disabled
peer. For a tethered Mega, add `BAJOLS_BCP_USE_SERIAL1` to the writable vehicle build
and connect through the shore ESP32’s USB serial port.
[Radio bridge builds](../radio/README.md#build) · [Mega tether setup](../BUILD_AND_PROVISION.md#mega-use-the-rf-buoy-and-rs-422-tether)

## Build modes

| Build definition | Behavior |
|---|---|
| None | BCP binary serial at 115200/8N1; Persistent writes disabled; no actuator support |
| `BAJOLS_BCP_DEMO_TELEMETRY` | Simulated depth, changing heading and zero pitch. Supply voltage is simulated at 12 V when no battery monitor is configured. |
| `BAJOLS_BCP_DEMO_DEPTH_MM` | Fixed simulated depth in millimetres. Requires the demo flag and defaults to `2000` (2 m) |
| `BAJOLS_BCP_ENABLE_EEPROM_WRITES` | Permits verified EEPROM/NVS boot/latch journal writes; requires explicit `BAJOLS_BCP_EEPROM_BASE` and `BAJOLS_BCP_WRITE_TIMEOUT_MS` |
| `BAJOLS_BCP_ENABLE_BENCH_CONTROL` | Mega-only dry bench control for propulsion and control surfaces. Requires writable identity storage and physical switches. |
| `BAJOLS_BCP_USE_SERIAL1` | Mega-only BCP over Serial1 (D18 TX, D19 RX) for the RS-422 tether. See the [tether build guide](../BUILD_AND_PROVISION.md#mega-use-the-rf-buoy-and-rs-422-tether). |

### Monitoring builds

The default monitoring build supports the Mega 2560 and classic ESP32 Dev Module
with 4 MB flash.

On ESP32, the supplied partition table isolates BCP NVS at `0x310000`; the
`BAJOLS_BCP_EEPROM_BASE` setting is logical **0**, not this flash address.

The default read-only build cannot advance the durable boot counter and therefore
cannot establish a BCP session, even on provisioned EEPROM. A live serial session
requires the separately reviewed writable mapping/timeout, deliberate write-enabled
build and an already provisioned identity image. Blank/corrupt storage fails closed;
this sketch never provisions identity automatically. See
[offline provisioning](../tools/README.md) and
[storage policy](../../protocol/FIRMWARE_STORAGE_PROPOSAL.md).

From the repository root, compile the default path with the local library:

```sh
arduino-cli compile --fqbn arduino:avr:mega --libraries firmware/Libraries firmware/vehicle
arduino-cli compile --fqbn esp32:esp32:esp32 --libraries firmware/Libraries firmware/vehicle
```

## MPU-9250 attitude

Connect the GY-9250 over I²C with common ground. On the Mega 2560, SDA is D20
and SCL is D21. Keep the bus at the breakout's supported logic voltage and use an
I²C level shifter if the Mega bus is pulled up to 5 V. Verify the breakout's supply
and logic requirements before connecting it. Keep its mode select in I²C mode and
strap AD0 low for address `0x68` or high for `0x69`.

The default [MPU axes](../../datasheets/mpu-9250.pdf) are positive X toward
the bow, positive Y toward starboard and positive Z down. For a different
mounting orientation, use the six-position procedure below. Add
`-DBAJOLS_MPU6500_ADDRESS=0x68` to the existing vehicle build's
`compiler.cpp.extra_flags` and omit `BAJOLS_BCP_DEMO_TELEMETRY`. Use the
updated ground station and upload the resulting build using the existing vehicle
upload procedure. Keep the hull still for about two seconds after power-up while
the gyro bias is measured.

The emergency latch leaves sensor reporting active. While the gyro is
waiting for a stationary reference, fresh acceleration within 8% of 1 g
provides pitch and tilt compensation for magnetic heading. Motion can bias
this estimate. Relative yaw requires a completed gyro reference. Missing or
stale readings remain unavailable.

The 3D model pitches nose-up when the bow lifts and turns clockwise when the
bow turns starboard. Roll is measured around the bow-to-stern axis, positive
when starboard drops. Roll becomes unavailable near vertical pitch. For both MPU IDs (0x70 and 0x71), firmware enables I²C bypass and probes
address 0x0C for an AK8963 with ID 0x48. Missing devices are retried once
per second. A working AK8963 supplies magnetic heading. When its
reading is unavailable, the display uses gyro yaw relative to initialization.
That reference can reset after an IMU interruption and drifts over time. The
accelerometer corrects tilt. Acceleration is currently used onboard for attitude
estimation.

The compass applies the [AK8963](../../datasheets/ak8963.pdf) factory sensitivity adjustment. For an installed
hull with a measured hard-iron offset, add
`-DBAJOLS_MPU_MAG_BIAS_UT=forward,left,up` using numeric offsets in microteslas
in the default axes before mounting correction. Compare the heading with a known compass direction with the
hull level and pitched, and check for changes when the motor and pump run.

## Telemetry and command boundary

The sketch acquires a BCP telemetry snapshot every 200 ms. Missing or invalid
readings carry `SensorFault` and unknown age.

- **Simulated bench battery.** With neither battery monitor compiled in, the
  bench profile reports a fixed 12 V, 1 A, 450 mAh used, and 5.4 Wh used,
  all marked simulated. A build configured for a real monitor reports
  unavailable readings if the monitor is disconnected.
- **INA219 battery telemetry.** Set `BAJOLS_INA219_SHUNT_UOHM` to the
  module's actual shunt resistance in microohms. The build defaults to I²C
  address `0x41` and publishes signed battery current in mA and load-side
  voltage in mV. A missing sensor or saturated shunt reports unavailable
  current. [INA219 bench wiring](../../Documentation/Wiring/MEGA_ACTUATORS.md#ina219-battery-monitor)
- **INA228 alternative.** Set `BAJOLS_INA228_SHUNT_UOHM` to the module’s onboard
  shunt resistance in microohms (1–2499). Use the board's default I²C pins and set
  `BAJOLS_INA228_ADDRESS` if the strapped address differs from `0x40`. Wire
  the module’s IN+ terminal to the switched pack side and IN− to the load
  side. Check that the onboard shunt fits the INA228’s ±163.84 mV range
  at expected peak current and is rated for the resulting dissipation. The
  3S pack is 11.1 V nominal, 12.6 V at full charge, 3,000 mAh and 33.3 Wh.
  The ground station shows V, A, mAh used and Wh used. Totals start when
  firmware initializes the monitor, so start with a charged pack for a
  full-run total. Energy assumes discharge-only operation. A detected sensor
  reset or accumulator overflow invalidates the totals until the controller
  restarts. The monitor uses the INA228's hardware accumulators.
  [INA228 wiring and remaining-charge estimate](../../Documentation/Wiring/BATTERY_MONITOR.md)
- **Depth.** The XGZP040 is treated as a 40 kPa differential or gauge sensor
  with an analog signal conditioned for the board's ADC. At the water surface
  and at a known positive reference pressure, measure ADC counts with the
  installed amplifier and plumbing. Set `BAJOLS_DEPTH_ADC_PIN`,
  `BAJOLS_DEPTH_SURFACE_COUNTS`, `BAJOLS_DEPTH_SPAN_COUNTS` and
  `BAJOLS_DEPTH_SPAN_PA` to those readings and the reference pressure in Pa.
  The conversion assumes freshwater and a surface-referenced pressure. A
  40 kPa span covers about 4.08 m of freshwater. Confirm the exact sensor
  module and its pressure-port and electrical requirements before wiring.
  [XGZP040 module reference](https://domoticx.net/webshop/lucht-waterdruk-sensor-tot-04-bar-40-kpa-6-psi-module-xgzp040/)
- **RPM.** The bench build estimates RPM from applied PWM duty in either
  direction and marks it `Estimated`. `BAJOLS_FULL_DUTY_RPM` defaults to
  3000, the estimated RPM at full bench throttle.
- **Forward distance.** The Mega bench build polls the DFRobot SEN0599
  on Serial3 every 200 ms and publishes BCP object reports. The bench uses
  the sensor face as the range datum and estimates bearing at 0° along the
  forward beam. Dry or out-of-range readings show as unavailable. See the
  [wiring and submerged test](../../Documentation/Wiring/MEGA_ACTUATORS.md#sen0599-front-sonar).

For a demo at 4.5 m, add `-DBAJOLS_BCP_DEMO_TELEMETRY
-DBAJOLS_BCP_DEMO_DEPTH_MM=4500` to the compile flags. The depth safety
interlock remains independent of telemetry.

Trusted instrument adapters can call `MonitoringRuntime::SetTelemetry(snapshot,
acquired_at)`; each record's sample age is relative to that timestamp. Publication
adds elapsed onboard time rather than refreshing an old reading. Unknown ages stay
unknown; known ages saturate, then become unknown until a new acquisition. Counts,
IDs, duplicates, quality bits and advertised support are validated before replacing
the retained snapshot. The serial endpoint coalesces unsent telemetry frames.

A verified monitor-only session supports handshake, capabilities, status, heartbeat, command
results, Disarm and Emergency stop. Movement modes, axes, ballast systems and
movement ownership remain unavailable. Arm is rejected; the ground station must
not treat a successful connection or telemetry decode as movement authorization.
Emergency stop still follows the existing durable-latch rules. No vehicle-local
reset pin/procedure, sensor calibration or ballast completion feedback is invented.

The [Mega BCP bench build](../../Documentation/Wiring/MEGA_ACTUATORS.md#mega-bcp-bench-control-profile)
uses the shared BCP session manager with physical owner, stop and reset inputs.
The in-water profile still requires calibrated depth and ballast feedback.
