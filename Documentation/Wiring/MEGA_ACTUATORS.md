# Mega 2560 actuator wiring

The Mega BCP bench build uses the PCA9685 shield for the rudder, dive planes,
and the propulsion and ballast H-bridge enable inputs.

## Shared connections

Check the [bench sensor map](../Sensor_notes/README.md) before adding modules.
The PWM shield, INA228, MPU and [MS5837-30BA](../Sensor_notes/README.md#depth-and-pressure)
share D20 (SDA) and D21 (SCL). Verify breakout logic levels and bus pull-ups
before connecting the MS5837. Serial1 carries
BCP only in the [tether profile](../../firmware/BUILD_AND_PROVISION.md#mega-use-the-rf-buoy-and-rs-422-tether).
Serial3 remains dedicated to the front sonar in either actuator build.

The optional [Adafruit #397](../DIVE_CAMERA.md#adafruit-397-vc0706) uses
Serial2 in both USB and tether builds. Connect camera TX to D17 (RX2).
Route D16 (TX2) through the documented voltage divider to camera RX.
The alternative [ArduCAM](../DIVE_CAMERA.md#arducam-mini-2mp-plus-default)
uses D50–D53 and shares D20/D21 with the sensors.

## Output assignments

| Source | Destination | Signal |
| --- | --- | --- |
| PCA9685 channel 0 | Rudder servo | Position pulse |
| PCA9685 channel 1 | Dive plane servo | Position pulse |
| PCA9685 channel 2 | Main motor L298N `ENA` | Active-high duty cycle |
| Mega D22, D23 | Main motor L298N `IN1`, `IN2` | D22 high for forward, D23 high for reverse |
| L298N `OUT1`, `OUT2` | Main motor leads | Bridge A motor output |
| PCA9685 channel 3 | Ballast pump L298N `ENB` | Active-high bridge enable |
| Mega D24, D25 | Ballast pump L298N `IN3`, `IN4` | D24 high for pump-out, D25 high for pump-in, both high for brake |
| L298N `OUT3`, `OUT4` | Ballast pump leads | Bridge B motor output |

Remove the module's
`ENA` and `ENB` jumpers, then connect the shield's channel 2 and 3 **signal**
pins to `ENA` and `ENB` respectively. These jumpers are separate from the
module's 5 V regulator jumper. The Mega, shield and L298N logic share ground.
The Mega connects to the shield through SDA (D20) and SCL (D21) at I²C address
`0x40`. Channels 4–15 are unassigned. The [depth-controlled profile](../DEPTH_BUOYANCY.md) reserves D27 for surface zero.

The shield runs all channels at a shared nominal **50 Hz** for the servos.
Channel 2 provides a logic-level duty signal to the L298N's TTL-compatible
enable input. With `ENA` low, the motor coasts. Equal direction inputs with
`ENA` high apply electrical braking. Keep `ENA` low during power transitions.
Servo, motor and pump power go through their respective supplies and
drivers. [PCA9685 datasheet](../../datasheets/pca9685.pdf) ·
[L298 datasheet, table 5](../../datasheets/l298.pdf) ·
[Arduino Mega 2560 Rev3 board reference](../../datasheets/arduino-mega-2560-rev3.pdf)

## Mega BCP bench control profile

This opt-in build uses BCP to check control-surface movement and motor
direction on a dry bench with the propeller removed.

### SEN0599 front sonar

The Mega bench firmware polls the DFRobot SEN0599 on Serial3 at 115200 8N1.

| SEN0599 wire | Mega connection |
| --- | --- |
| Red (VCC) | 5 V |
| Black (GND) | Common GND |
| Yellow (sensor RX) | D14 (TX3) |
| White (sensor TX) | D15 (RX3) |

To verify the reading, submerge the sensor and place a flat target square to
its face at a measured distance between 50 mm and 6000 mm. Connect the ground
station and check for a forward object at that range. The sensor can return
zero in air. Zero and out-of-range replies produce an unavailable report.
Missing or corrupt replies produce a fault report. Both clear the displayed
observation. [DFRobot SEN0599 documentation](https://wiki.dfrobot.com/sen0599/)

### INA219 battery monitor

For voltage and accumulated mAh on the 3,000 mAh pack, see the
[INA228 battery monitor wiring](BATTERY_MONITOR.md).

Set the INA219 to I²C address `0x41` (A0 high, A1 low) so it can share
SDA (D20) and SCL (D21) with the PWM shield at `0x40`. Connect module VCC
to the Mega's 5 V logic supply and GND to common ground. Connect battery
positive to VIN+ and the positive feed to the loads to VIN−. The sensor measures
the current through that feed and the voltage at VIN−.

Set the shunt resistance in the build flags. For an R100 (0.1 Ω) shunt,
use `-DBAJOLS_INA219_SHUNT_UOHM=100000`. If you strap a different INA219
address, also pass `-DBAJOLS_INA219_ADDRESS=<address>`. Size the module and
shunt for the expected peak current and dissipation. With 0.1 Ω, the sensor's
±320 mV range corresponds to ±3.2 A, subject to the module's own rating.
[INA219 datasheet](../../datasheets/ina219.pdf)

### Physical switches

Wire each switch between its assigned Mega digital input and **Mega GND**.
The profile configures these inputs as `INPUT_PULLUP`, so closed contacts
read LOW and open contacts read HIGH.

| Mega pin | Contact type | Closed to ground (LOW) | Open (HIGH) |
| --- | --- | --- | --- |
| D27 (depth trim only) | Normally open pushbutton | Collect surface samples with D28 open | Release to accept stable zero |
| D28 | Maintained PC ownership selector | Select ground-station control | No movement owner |
| D29 | Normally closed emergency-stop loop | Stop loop healthy | Assert emergency stop, including on a broken or disconnected wire |

Restore the D29 loop before selecting **Clear emergency latch** in the ground
station. D28 must select PC ownership. The vehicle stays latched until the
ground-station request is accepted and the persistent clear is verified. D30
is unused in this bench profile. An independent hardware cutoff is required
to interrupt motor power when the controller cannot respond.

### Output limits and arming

- PCA9685 channel 0 drives yaw through the rudder and channel 1 drives pitch
  through the dive plane. Both center at **1,500 µs**. The rudder targets
  **35° each way** with **1,111–1,889 µs** endpoints. The dive plane uses
  **1,372–1,627 µs**. Measure the throw at the installed rudder and check
  for binding at both ends. Verify that positive yaw turns starboard and
  positive dive requests nose down.
- Channel 2 drives L298N `ENA`, with direction on D22/D23 as shown above.
  Allow up to **100%** motor PWM duty in either direction.
- In the direct dry bench build, while armed, **Neutral** applies electrical braking, **Positive** runs the
  ballast pump forward (out), and **Negative** runs it in reverse (in). Verify
  that D24 high pumps out with the actual motor wiring. Loss of fresh control
  input brakes the pump. Disarm and loss of ownership disable the bridge.
- After arming, 30 seconds without an accepted movement command escalates
  command-loss failsafe to a stored emergency latch.
- The 30-second command-loss latch and a ground-station **Emergency stop**
  while armed both run pump-out for up to one second with the stop loop closed
  and PC ownership selected, then disable the pump bridge. Opening D29 or deselecting PC
  ownership cuts pump drive immediately, including during the pulse. A stored
  latch leaves the pump bridge disabled at boot. Bench arming requires neither
  depth nor ballast feedback.
- Require D28 PC ownership, a verified BCP session, one continuous second of
  fresh neutral input, and an explicit Arm command. Disarm, loss of ownership,
  command timeout, or emergency stop sets propulsion PWM to zero and centers both
  servos. Reset and reconnect each require a new explicit Arm command before
  motion resumes.

The [opt-in trim profile](../DEPTH_BUOYANCY.md) requires referenced depth for
arming and replaces direct pump commands with measured corrections.

### Build and connect

Follow the [USB serial bench build, upload and actuator checks](../../firmware/BUILD_AND_PROVISION.md#mega-compile-and-upload-with-actuator-writes).
Use the EEPROM base and vehicle ID from the provisioning manifest. The ground
station connects to the Mega’s USB port at 115200 baud.

If the PCA9685 fails to initialize, loses its configuration, or rejects an
output write, the Mega sets both L298N direction inputs low and asserts the
stop latch. After fixing the shield fault, restart and clear the latch from the ground station. Motor power cutoff and servo position during a shield fault depend on
the hardware.

The [FlatSub wiring drawing](FlatSub-Wiring_bb.png) depicts an earlier setup.
See the [PDF references for its hardware](../../datasheets/README.md#flatsub-wiring-drawing).
