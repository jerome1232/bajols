# Depth-based ballast trim for the Mega

This experimental build uses the MS5837-30BA to estimate whether a freely
moving vehicle rises, sinks or stays level in still freshwater. It controls
the existing reversible pump through short pulses. It does **not** hold a
commanded depth. The pilot still controls propulsion and the dive planes.

**Hardware validation is pending.** The pulse size, settling time, thresholds
and depth margin are initial test values. A pressure sensor cannot distinguish
neutral trim from a blocked hull, a taut tether, bottom contact or vertical
currents. There is no tank level or pump flow sensor. Do not rely on this
profile for recovery or unattended operation.

## Build separately from the dry bench

The shared bench flags alone retain direct pump operation. To build closed-loop
trim, use the [Mega prerequisites](../firmware/BUILD_AND_PROVISION.md#mega-compile-and-upload-with-actuator-writes)
and the matching provisioned EEPROM base. From the repository root run

```sh
mkdir -p build
printf '%s -DBAJOLS_DEPTH_BUOYANCY\n' "$(cat firmware/mega-bench.flags)" > build/trim-usb.flags
arduino-cli compile --fqbn arduino:avr:mega --libraries firmware/Libraries \
  --build-property "compiler.cpp.extra_flags=$(cat build/trim-usb.flags)" \
  --output-dir build/trim-usb firmware/vehicle
```

Use the resulting directory for the Mega upload. For a tether build replace
`-DBAJOLS_MPU_USB_CALIBRATION` with `-DBAJOLS_BCP_USE_SERIAL1` in a separate
copy of the flags. For the Adafruit camera and tether together use

```sh
python3 firmware/tools/build_camera.py --flags build/trim-usb.flags \
  --camera vc0706 --serial1 --output build/trim-camera-tether
```

Trim requires the Mega bench actuator profile and `BAJOLS_MS5837_30BA`.
The build rejects demo telemetry and analog depth. The existing dashboard
uses slot 0 for depth and slot 8 for temperature. No additional BCP records
or radio changes are needed.

## Establish the surface reference

1. Start with actuator power disconnected and the propeller removed. Verify
   [sensor voltage and I²C wiring](Sensor_notes/README.md#depth-and-pressure).
   Connect a normally open momentary switch between **D27 and GND**. The
   firmware enables the internal pull-up. Keep [D28](Wiring/MEGA_ACTUATORS.md#mega-bcp-bench-control-profile)
   open so the PC has no movement ownership.
2. Boot with D27 released. Connect the ground station and confirm fresh
   temperature. Depth stays unavailable and arming is blocked until zeroed.
3. With the sensing port stationary at the surface, hold D27 for about
   three seconds and release it before selecting PC ownership. The firmware
   requires 20 distinct samples within a 100 Pa spread and 50–115 kPa absolute
   pressure. If depth remains unavailable, check D28, pressure stability
   and sensor communication, then repeat.
4. Confirm near-zero depth and compare the port reading with known depths.
   A 9,807 Pa increase corresponds to about 1 m in freshwater. The accepted
   reference lasts until reset. A sensor reconnect preserves it. A Mega
   reboot requires a new deliberate surface zero, even after a USB reset.

Zeroing underwater would establish an incorrect reference. The firmware
cannot determine whether the operator is at the surface.

## What the controller does

The [driver](../firmware/vehicle/src/telemetry/ms5837.h) reads D2 temperature
and D1 pressure sequentially, validates calibration and applies the 30BA
compensation equations from [TE, pages 7–9](../datasheets/ms5837-30ba.pdf).
[SurfaceDepth](../firmware/vehicle/src/telemetry/surfaceDepth.h) converts
that pressure to millimetres below the reference. The control loop uses
the original sample time independently of dashboard publication.

[BallastTrim](../firmware/vehicle/src/actuators/ballastTrim.h) suspends normal
pump adjustments whenever forward or reverse effort is nonzero or the dive
plane is deflected. **Center both controls and keep sending fresh commands.**
There is no water-speed sensor. The two-second settling delay may need to
increase if the boat coasts longer. Depth monitoring continues under thrust.

The controller compares successive one-second mean depths. Two consecutive
changes must agree. A change within ±12 mm indicates little drift, while
25 mm or more indicates rising or sinking. Intermediate or inconsistent
changes leave the estimate unknown. Allow about five to six seconds for
the first decision after settling begins.

| Target | Pump response after a confirmed observation |
| --- | --- |
| Neutral | Empty if sinking, fill if rising, hold if stable |
| Positive | Empty unless already rising |
| Negative | Fill unless already sinking |

The pump runs at full duty for a requested 120 ms per correction, then
brakes and starts a fresh settling and measurement cycle. Pumped volume
persists after stopping, so the controller observes the effect before
adding more ballast. This avoids accumulating PID error during coasting.
Timing depends on the firmware loop. There is no independent pulse watchdog.

- **Running** includes settling, measuring and adjusting. **Completed**
  means the requested tendency was observed. Monitoring continues.
- **Unavailable** includes motion, invalid depth and prohibited corrections.
  Below 100 mm of measured depth, only negative seeking can adjust ballast.
  A stationary surface reading cannot establish neutral trim.
- **Failed** means another correction was requested after eight pulses.
  Changing targets or applying thrust does not refill the budget. Disarm and
  investigate before rearming. The budget limits normal trim only.
- At 4.5 m the session cancels negative authorization and inhibits pump-in
  and downward plane effort. The [release rules](../protocol/BCP_V1_DRAFT.md)
  require depth below 4 m and fresh neutral buoyancy with no downward effort
  for one second. Momentum and dynamic pressure can still affect depth.
- Invalid depth or a sample aged 400 ms blocks arming. While armed it trips
  fault failsafe, removes thrust and suspends trim. Restoring depth alone
  does not rearm. Failsafe neutral recovery may empty but cannot fill.
- [Critical battery evacuation](Wiring/BATTERY_MONITOR.md#critical-battery-evacuation)
  remains active during thrust, settling and depth faults. Check the pack
  voltage before diagnosing a blocked arm or latch reset.
- The emergency path bypasses normal trim and its motion pause. With PC
  ownership and a healthy stop loop, a remote emergency stop while armed
  or in either failsafe pumps out until measured depth stays at or above the
  surface for three seconds. Depth confirms surface arrival, not positive
  buoyancy. Without a valid depth sensor the pump continues for up to 60
  seconds, then reports failure and stops. Opening D29 or dropping ownership
  cuts drive immediately. Retain an independent power cutoff.

## Verification before tuning

The [developer tuning guide](README.md#tune-depth-based-ballast-trim)
walks through a timed decision, parameter selection, symptom diagnosis and
regression tests. Start there before changing controller constants.

Run `python3 firmware/tests/bcp/run_native_tests.py`. The [trim tests](../firmware/tests/bcp/ballast_tests.cpp)
use synthetic depth and a simple drift model. The desktop simulator has
its own physics and does not execute the Mega controller.

With motor and pump power disconnected, verify sensor scale, direction
outputs, stop inputs, depth loss, target changes and pause behavior. Then
measure pump displacement per pulse and maximum safe tank travel separately.
For supervised tank validation, use independent recovery, clear the hull of
contact and compare observed motion to reported estimates. Record coast time,
wave noise and response to a single correction before adjusting the constants.
