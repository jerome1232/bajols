# Mega bench sensors

Use the [USB bench flags](../../firmware/mega-bench.flags) to identify the
compiled drivers. The addresses below select devices on the Mega I²C bus.
BCP assigns its own [measurement IDs and units](../../protocol/BCP_V1_DRAFT.md).
For example, the compass at I²C address `0x0C` supplies heading in BCP
record `0x05`. BCP record `0x0C` carries relative yaw from the gyro.

| Instrument | Connection in the shared profile | What to expect |
| --- | --- | --- |
| PCA9685 output shield | I²C `0x40` | Reserves this address. Check shield status in Vehicle diagnostics. |
| INA228 | I²C `0x41`, 1 mΩ shunt | Voltage, current and charge used. Verify [address and shunt](../Wiring/BATTERY_MONITOR.md) against the module. |
| MPU-9250 or MPU-6500 | I²C `0x68` | Pitch, roll and startup-relative yaw. Keep the unit still during initialization. |
| AK8963 | I²C `0x0C` via MPU bypass | Magnetic heading when available. Relative yaw can drift or re-zero after interruption. |
| [Optional Adafruit #397](../DIVE_CAMERA.md#adafruit-397-vc0706) | Serial2 D16/D17, 38400 baud | Select `--camera vc0706`. Fit a voltage divider on D16. |
| [Optional ArduCAM](../DIVE_CAMERA.md#arducam-mini-2mp-plus-default) | SPI D50–D53 and I²C `0x30` | Default driver when using the camera build helper. |
| SEN0599 | [Serial3, D14/D15](../Wiring/MEGA_ACTUATORS.md#sen0599-front-sonar) | A forward object report. Range starts at the sensor face and bearing follows the beam. |
| Propulsion RPM | Computed from applied PWM | An estimate. The profile does not sample an encoder. |
| [GY-MS5837-30BA](#depth-and-pressure) | I²C `0x76`, D20/D21 | Water temperature enabled. Depth remains unavailable. |

To extend this map, follow the [water temperature example](../ADDING_SENSORS.md).

## Mega bench telemetry slots

The [shared profile](../../firmware/mega-bench.flags) builds a snapshot every
200 ms. The table follows the order in [Acquire](../../firmware/vehicle/src/bcpVehicle.cpp)
when all 11 records are present. Match readings by **BCP ID** in client code.
Removing an optional driver can shift later records.

| Slot | ID | Reading | Source | Wire unit |
| ---: | --- | --- | --- | --- |
| 0 | `0x01` | Depth | Reserved, unavailable in this profile | mm |
| 1 | `0x03` | Supply voltage | INA228 | mV |
| 2 | `0x05` | Magnetic heading | AK8963 when detected | 0.01° |
| 3 | `0x06` | Pitch | MPU | 0.01° |
| 4 | `0x0C` | Relative yaw | MPU gyro | 0.01° |
| 5 | `0x07` | Roll | MPU | 0.01° |
| 6 | `0x09` | Battery current | INA228, positive on discharge | mA |
| 7 | `0x0A` | Net charge used | INA228 | mAh |
| 8 | `0x08` | Water temperature | MS5837-30BA | 0.001 °C |
| 9 | `0x04` | Propulsion speed | Estimated from applied PWM | RPM |
| 10 | `0x0D` | Bench diagnostics | Runtime, when available | Bitmask |

The [BCP measurement table](../../protocol/BCP_V1_DRAFT.md#84-telemetry)
also defines absolute pressure and battery energy. This build sends neither.
Temperature occupies the former energy slot. Sonar and camera traffic use
separate messages.

## Depth and pressure

The selected module is the [Teyleten Robot GY-MS5837-30BA](https://www.amazon.com/dp/B0CYLJQPMJ)
([ASIN cross-reference](https://www.ubuy.com.jm/product/LUCNCPUA0-gy-ms5837-30ba-high-precision-gas-liquid-waterproof-pressure-sensor-module-i2c)).
Confirm the 30BA marking on arrival. The [TE sensor](https://www.te.com/en/product-CAT-BLPS0017.html)
measures absolute pressure and temperature. The [sensor datasheet](../../datasheets/ms5837-30ba.pdf)
specifies the seven-bit I²C address `0x76`.

**Before wiring**, verify the actual breakout pinout, regulator, pull-ups
and level shifting. The sensor supply range is 1.5–3.6 V. Do not assume
the breakout accepts 5 V power or 5 V bus signals. Use a compatible supply
and bidirectional I²C level shifting where needed on the Mega’s shared
D20 (SDA) and D21 (SCL) bus. Keep the board and connections dry while
exposing the sensing port to water pressure. The sensor rating does not
establish a depth rating for the assembled vehicle.

### Temperature and depth

The shared Mega profile enables `BAJOLS_MS5837_30BA`. The
[temperature driver](../../firmware/vehicle/src/telemetry/ms5837.h) checks
the calibration CRC and reads compensated sensor temperature (ID `0x08`).
Check the dashboard against a reference thermometer in the installed housing
after thermal settling. A missing sensor or invalid conversion shows `— °C`.
Physical operation remains unverified.

### Check temperature on the bench

1. Leave actuator power disconnected. Verify the breakout wiring above
   with power off, then connect the [USB bench build](../../firmware/BUILD_AND_PROVISION.md#mega-compile-and-upload-with-actuator-writes).
2. Check **Water** in the dashboard. A live hardware reading has no
   `SIM` suffix. Compare it with a reference thermometer after both
   stabilize. Record the difference and the test conditions.
3. To check the missing-device path, power down before disconnecting the
   module. Restart and reconnect. Expect **Water — °C** while other
   instruments continue reporting. Restore the module with power off
   and check that readings return after restart.
4. If temperature stays unavailable, check the compiled flag, address
   `0x76`, common ground and logic levels. The driver retries initialization
   after a one-second pause on communication or calibration failure.

### Remaining depth work

- Interleave pressure and temperature conversions in the same driver.
  Apply the 30BA pressure compensation equations.
- Record a stable surface pressure in Pa before submerging. Keep depth
  unavailable until that reference is valid. Never assume a submerged
  restart occurred at the surface. For freshwater, use
  `depth_mm = round((pressure_pa - surface_pa) / 9.80665)` assuming
  1000 kg/m³. A rise of 9807 Pa should give about 1000 mm.
- Update the existing depth record (slot 0, BCP ID `0x01`). Preserve
  sample age and report failed reads as faults. Verify surface zero,
  known depths, disconnection and recovery against a reference.
- Keep absolute pressure onboard unless there is a separate display need.
  Sending it as `0x02` requires [telemetry capacity](../ADDING_SENSORS.md#count-the-records-before-adding-one).

## When a reading is missing

1. Check the loaded firmware profile. The tagged Serial1 monitor and USB
   actuator bench builds enable different features.
2. Open [Vehicle diagnostics](../../groundstation/README.md#vehicle-diagnostics)
   during a connected bench session. Check sample health separately from the
   displayed orientation. The gyro needs time to initialize.
3. For mounting or heading errors, disconnect the session and follow
   [Mega USB calibration](../../firmware/vehicle/README.md#usb-sensor-calibration-on-the-mega-2560).
4. Check the reported source. A bench build without either battery driver
   generates fixed simulated values. A missing configured device produces
   unavailable readings. An unavailable sonar report gives no clearance information.
