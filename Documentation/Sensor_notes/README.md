# Mega bench sensors

Use the [USB bench flags](../../firmware/mega-bench.flags) to identify the
compiled drivers. The addresses below select devices on the Mega I²C bus.
BCP assigns its own [measurement IDs and units](../../protocol/BCP_V1_DRAFT.md).
For example, the compass at I²C address `0x0C` supplies heading in BCP
record `0x05`. BCP record `0x0C` carries relative yaw from the gyro.

| Instrument | Connection in the shared profile | What to expect |
| --- | --- | --- |
| PCA9685 output shield | I²C `0x40` | Reserves this address. Check shield status in Vehicle diagnostics. |
| INA228 | I²C `0x41`, 1 mΩ shunt | Voltage, current, charge and energy. Verify [address and shunt](../Wiring/BATTERY_MONITOR.md) against the module. |
| MPU-9250 or MPU-6500 | I²C `0x68` | Pitch, roll and startup-relative yaw. Keep the unit still during initialization. |
| AK8963 | I²C `0x0C` via MPU bypass | Magnetic heading when available. Relative yaw can drift or re-zero after interruption. |
| [Optional Adafruit #397](../DIVE_CAMERA.md#adafruit-397-vc0706) | Serial2 D16/D17, 38400 baud | Select `--camera vc0706`. Fit a voltage divider on D16. |
| [Optional ArduCAM](../DIVE_CAMERA.md#arducam-mini-2mp-plus-default) | SPI D50–D53 and I²C `0x30` | Default driver when using the camera build helper. |
| SEN0599 | [Serial3, D14/D15](../Wiring/MEGA_ACTUATORS.md#sen0599-front-sonar) | A forward object report. Range starts at the sensor face and bearing follows the beam. |
| Propulsion RPM | Computed from applied PWM | An estimate. The profile does not sample an encoder. |
| Depth | No ADC configured | Unavailable until a [depth source](../../firmware/vehicle/README.md#telemetry-and-command-boundary) is selected. |

To extend this map, follow the [water temperature example](../ADDING_SENSORS.md).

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
