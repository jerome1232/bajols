# Vehicle BCP integration

## 1. USB serial actuator bench build

Use the Mega 2560 BCP bench profile on a dry bench with the propeller removed.
It requires provisioned writable EEPROM and the D28 ownership selector and D29
stop loop. BCP runs on the Mega’s USB serial port at 115200 baud, 8N1.
[Compile, upload and test](../BUILD_AND_PROVISION.md#mega-compile-and-upload-with-actuator-writes) · [Actuator and switch wiring](../../Documentation/Wiring/MEGA_ACTUATORS.md#mega-bcp-bench-control-profile)

## 2. Two-Mega random dive bench

A second Mega can exercise propulsion, yaw and dive effort over Serial1.
See the [controller sketch and wiring](../tests/sketches/BcpRandomDive/README.md).

## 3. RF bench build

Build the two ESP32 radio bridges and check the RF transport with an actuator-disabled
peer. For a tethered Mega, replace `BAJOLS_MPU_USB_CALIBRATION`
with `BAJOLS_BCP_USE_SERIAL1` in the USB bench profile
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
| `BAJOLS_MPU6500_ADDRESS` | Enables MPU attitude. Choose either this driver or demo telemetry. |
| `BAJOLS_MPU_USB_CALIBRATION` | Enables USB maintenance and stored corrections on a writable Mega with the MPU driver. Incompatible with Serial1. |
| `BAJOLS_DEPTH_BUOYANCY` | [Experimental depth-based trim](../../Documentation/DEPTH_BUOYANCY.md). Requires MS5837, D27 surface zero and Mega bench control. |
| `BAJOLS_MS5837_30BA` | Read compensated temperature over I²C at `0x76`. Enabled in the shared Mega bench profile. [Sensor checks](../../Documentation/Sensor_notes/README.md#depth-and-pressure) |
| `BAJOLS_CAMERA_CS` | Mega bench SPI chip-select pin. Use the [camera build helper](../../Documentation/DIVE_CAMERA.md) for the correct driver. |
| `BAJOLS_CAMERA_VC0706` | Adafruit #397 on Mega Serial2 at 38400 baud. Select with `--camera vc0706` instead of defining a camera CS pin. |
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
That reference can reset after an IMU interruption and drifts without a compass.

After startup, the [Mahony filter](src/telemetry/mahony.h) integrates calibrated
gyro rates at a nominal 100 Hz. Accelerometer feedback corrects tilt within
15% of 1 g. Fresh tilt-compensated compass samples correct yaw only. The first
accepted field sets magnetic north relative to the startup frame, so relative
yaw stays continuous if the compass comes online later. Proportional and
integral gains are 2.0 and 0.05, with residual bias correction limited to
0.05 rad/s per axis.

Fields outside 10–100 µT or more than 25% from the initial magnitude are
ignored for feedback. Heading coasts on the gyro during such disturbances.
Interference that changes direction without changing magnitude can still
bias heading. Check heading with the thrusters running before relying on it.

The compass applies the [AK8963](../../datasheets/ak8963.pdf) factory sensitivity adjustment. For an installed
hull with a measured hard-iron offset, add
`-DBAJOLS_MPU_MAG_BIAS_UT=forward,left,up` using numeric offsets in microteslas
in the default axes before mounting correction. Compare the heading with a known compass direction with the
hull level and pitched, and check for changes when the motor and pump run.

### USB sensor calibration on the Mega 2560

The [shared USB bench profile](../mega-bench.flags) already includes
`-DBAJOLS_MPU6500_ADDRESS=0x68 -DBAJOLS_MPU_USB_CALIBRATION`. Reserve EEPROM
bytes 2048–3967 for the latest standalone compass recording and 3968–4095
for two versioned, CRC-checked calibration slots. The build
rejects overlap with the identity journal. The MPU type is stored with the
settings. Recalibrate if you replace the module with another of the same type.

1. Disconnect actuator power and disconnect the normal station session. In
   the station menu choose **Sensor calibration…**, enter the Mega's USB
   port and select **Open USB**. Opening the port resets a standard Mega.
   The dialog selects maintenance mode before any BCP session begins.
2. Select **Gyroscope** and keep the hull still for five seconds. The normal
   boot routine still measures residual gyro bias each time the board starts.
3. Choose **Six positions**. Keep the sensor fixed relative to the hull or
   a jig representing its intended orientation. Place the hull in a position,
   click its button and hold still for two seconds. Capture **Upright**,
   **Upside down**, **Bow up**, **Bow down**, **Port up** (left side up)
   and **Starboard up** (right side up) in any order. Use the hull's directions
   regardless of the markings on the board. Select a checked position to
   retake it before completion. Use **Clear pair** to redo just two positions.
   For port up, raise the left side as viewed facing the bow. Roll 180°
   about the bow-to-stern axis for starboard up. Turning on a flat surface
   leaves the gravity reading unchanged.
   The app fits accelerometer offsets, scale factors and the mounting rotation
   shared by the accelerometer, gyro and magnetometer. Repeat after remounting.
4. With a working AK8963, choose **Level** or **Full 3D** under Compass.
   For a wired bench, **Level** needs only horizontal rotation. Start in a
   comfortable position. Turn 180° clockwise, return to the start and turn
   180° counterclockwise. Keep the hull level. Cover all 24 sectors and
   collect at least 80 samples. A tilted hull pauses collection. The
   horizontal circle fit preserves the previous vertical magnetic offset
   in hull coordinates. Set the sensor mounting first. Use **Full 3D** for
   operation at varying pitch and roll. Rotate about all axes, covering
   both ends of each axis with at least 200 samples overall. Choose
   **Finish compass** to validate coverage and stage hard-iron offsets.
   These supplement any compiled magnetic bias. Keep sources of magnetic
   interference away from the sensor.
5. Review the staged values and choose **Save to EEPROM**. Wait for readback
   confirmation. To clear the stored corrections choose **Stage defaults**
   and save. Close the dialog, keep the hull stationary, then reconnect
   normally. Reset the Mega if maintenance was interrupted.

#### Map compass axes

Use **Map axes** instead of **Full 3D** if heading reverses or swings with
tilt. Complete the six-position mounting calibration first. For example,
with board +Y toward the bow and +X to starboard, keep using hull directions
for every hold. Leave the board fixed to the hull.

1. Open USB calibration with the updated Mega firmware. Battery recordings
   contain only magnetic readings. This check needs paired acceleration and
   magnetic readings throughout the capture.
2. Use an independent magnetic north reference. Hold the bow level and
   within 30° of magnetic north **before** clicking **Map axes**. Keep still
   for the first 20 samples until the rotation prompt appears. Facing south
   by mistake can reverse the result by 180°.
3. Rotate slowly about all three axes. Follow the missing orientations,
   including upside down. Collect at least 200 samples with full 3D coverage
   and choose **Finish compass**. Cancel and repeat if the fit is uncertain.
4. A successful fit stages three magnetic offsets and an independent signed
   axis permutation. It clears reversal and bow offset for the preview.
   Gyro, accelerometer and mounting settings stay intact. Verify north,
   a clockwise quarter turn and the tilt check below before **Save to EEPROM**.
   Close without saving to discard the staged result.

The fit compares the component of the magnetic field along measured up across
orientations. Opposite mappings have identical scatter, so the initial north
reference selects polarity. Strong magnetic distortion or motion during capture
can spoil the result. The correction subtracts bias, maps magnetic axes, then
applies the existing hull rotation before tilt compensation.

#### Compass alignment

After mounting and magnetic calibration, compare a level clockwise quarter turn
with gyro yaw in **Vehicle diagnostics → Mark start**. If magnetic heading
consistently decreases while gyro yaw increases, open **Sensor calibration**
and try **Reverse compass direction**. The north-up dial shows the staged bow direction with a rotating hull and
a **BOW** pointer. The hollow circle on its rim marks the bearing before
alignment. Both markers disappear when readings are unavailable.
The preview applies reversal first,
then adds the clockwise **Bow offset** (whole degrees 0–359) and wraps at north.
With the offset at zero, point the bow at a known magnetic bearing and subtract
the preview from that bearing, adding 360° if negative. For example, a preview
of 350° when pointing at magnetic north needs a 10° offset. The preview uses
the current accelerometer for tilt compensation. Hold still while checking.

Verify several directions before choosing **Save to EEPROM**. Reversal and a
constant offset cannot correct a distorted magnetic field or a turn magnitude
error. **Reset alignment** stages normal direction and zero offset while keeping
the mounting, gyro, accelerometer and magnetic corrections. **Stage defaults**
resets all calibration fields. Neither action writes until saved.

#### Compass tilt check

In **Sensor calibration**, open USB and scroll below the bow dial. Hold the
hull upright and level, point the bow at a fixed landmark and select **Mark
level**. Lower the bow about 20–30° without turning, pause and note **Change**.
Return to level and repeat with roll. Positive pitch is nose up and positive
roll is starboard down. A positive heading change is clockwise from above.
The check uses accelerometer tilt and staged calibration. Marking or clearing
a reference does not change EEPROM.

**Raw** shows the USB magnetic sample in the board frame after firmware axis
mapping, sensitivity trim and any build-time bias. **Corrected** shows the
staged bias and mounting correction in hull coordinates. The components should
change with tilt, while total field strength and heading should stay roughly
constant. A large repeatable swing can indicate residual magnetic bias,
interference or incorrect axis mapping. Level calibration preserves the
vertical offset. Compare with **Full 3D** before adjusting bow alignment.

#### Battery recording without a USB cable

1. Disconnect actuator power. Open USB in the sensor calibration dialog.
   Save any staged corrections first. Select **Record on battery…** and
   choose **Level** or **Full 3D**. This replaces the previous recording.
   Wait for confirmation that the board is ready before unplugging USB.
2. Start the Mega on battery power with USB disconnected. If the Mega was
   already powered, press reset once. The request runs on the next boot only.
   The built-in L LED blinks slowly for five seconds, then quickly while
   recording for 60 seconds. Rotate as described above during fast blinking.
   Up to 300 readings are recorded. BCP control stays inactive in this mode.
3. Wait for the L LED to stay on. Power down and reconnect USB. Open USB
   and choose **Download recording**. Check coverage, choose **Finish compass**
   and review the proposed offsets. Only **Save to EEPROM** applies them.
   A reset during capture invalidates the incomplete recording. Repeat capture
   if coverage was insufficient or if the saved calibration changed.

The maintenance commands `RECORD2` and `RECORD3` request a one-time capture.
`DOWNLOAD` returns `LOG` followed by space-separated dimensions, sample count,
decimal CRC-16/MODBUS and hex-encoded signed little-endian XYZ triples (0.1 µT).
The data CRC is checked before importing. The recording header binds the file
to the sensor type and saved settings and is committed only after recording.

USB maintenance uses the first request within eight seconds after reset
(`FF` byte followed by ASCII `BAJOLS-IMU1` and LF). A valid BCP COBS frame
cannot start with that byte. The firmware suspends BCP in maintenance mode
and returns on `EXIT` or reset. Samples are uncorrected by EEPROM and use
the default axes before mounting correction. Version 4 settings contain
19 signed little-endian 16-bit values. The first 12 are groups of three
(mg, scale change in thousandths, mdps, tenths of µT). Values 13–16 encode
the sensor-to-hull quaternion in XYZW order scaled by 32767. All zeros mean
identity. Values 17 and 18 encode reverse direction (0 or 1) and clockwise
bow offset (0–359°). Value 19 is the magnetic axis code (0–47). Divide by
eight and take the integer part to index XYZ, XZY, YXZ, YZX, ZXY, ZYX from
zero. Bits 0–2 negate the respective output components. Earlier EEPROM
versions default to identity mapping. Version 1 and 2 EEPROM records use normal direction and
zero offset. Version 1 also uses the default mounting orientation.
Use the updated desktop and firmware together for calibration.
Save sends `S` followed by the uppercase hex payload and little-endian
CRC-16/MODBUS, then LF. The board verifies the new slot before returning
`SAVED` and the active settings.

If the USB dialog responds but no readings arrive, check common ground,
breakout supply and logic levels, SDA on D20, SCL on D21, I²C mode and AD0.
The firmware probes the alternate address for diagnostics. A detected device
must also complete configuration and return motion samples to enable capture.

## Telemetry and command boundary

See [Add a telemetry sensor](../../Documentation/ADDING_SENSORS.md) for a
worked example of fitting water temperature into the 11-record limit.

The sketch acquires a BCP telemetry snapshot every 200 ms. Missing or invalid
readings carry `SensorFault` and unknown age.

- **Simulated bench battery.** With neither battery monitor compiled in, the
  bench profile reports a fixed 12 V, 1 A and 450 mAh used,
  all marked simulated. A build configured for a real monitor reports
  unavailable readings if the monitor is disconnected.
- **INA219 battery telemetry.** Set `BAJOLS_INA219_SHUNT_UOHM` to the
  module's actual shunt resistance in microohms. The build defaults to I²C
  address `0x41` and publishes signed battery current in mA and load-side
  voltage in mV. A missing sensor or saturated shunt reports unavailable
  current. [INA219 bench wiring](../../Documentation/Wiring/MEGA_ACTUATORS.md#ina219-battery-monitor)
- **INA228 (shared bench profile).** Set `BAJOLS_INA228_SHUNT_UOHM` to the module’s onboard
  shunt resistance in microohms (1–2499). Use the board's default I²C pins and set
  `BAJOLS_INA228_ADDRESS` if the strapped address differs from `0x40`. Wire
  the module’s IN+ terminal to the switched pack side and IN− to the load
  side. Check that the onboard shunt fits the INA228’s ±163.84 mV range
  at expected peak current and is rated for the resulting dissipation. The
  3S pack is 11.1 V nominal, 12.6 V at full charge, 3,000 mAh and 33.3 Wh.
  The ground station shows V, A and mAh used. The charge counter starts
  when firmware initializes the monitor. A detected sensor reset, charge
  overflow or math overflow invalidates charge until the controller restarts.
  [INA228 wiring and remaining-charge estimate](../../Documentation/Wiring/BATTERY_MONITOR.md)
- **Water temperature.** The [GY-MS5837-30BA](../../Documentation/Sensor_notes/README.md#depth-and-pressure)
  reports compensated temperature at I²C address `0x76` when
  `BAJOLS_MS5837_30BA` is enabled (shared Mega bench flags). A missing
  module reports unavailable. Enable `BAJOLS_DEPTH_BUOYANCY` for pressure conversion
  and surface-referenced depth. The ADC flags below apply only to the analog alternative.
- **Analog depth alternative.** The XGZP040 is treated as a 40 kPa differential or gauge sensor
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

For a demo at 4.5 m, remove both MPU flags and add `-DBAJOLS_BCP_DEMO_TELEMETRY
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
Emergency stop still follows the existing durable-latch rules. A monitor cannot verify ballast completion.

The [Mega BCP bench build](../../Documentation/Wiring/MEGA_ACTUATORS.md#mega-bcp-bench-control-profile)
uses the shared BCP session manager with D28 ownership and D29 stop inputs.
D30 is unused. Restore the stop loop, select PC ownership and request **Clear
emergency latch** from the ground station. Wait for confirmed disarmed status.
The in-water profile still requires calibrated depth and ballast feedback.
