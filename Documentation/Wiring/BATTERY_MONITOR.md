# INA228 wiring for the 3,000 mAh battery

Use the INA228 for pack voltage, current, and accumulated charge used. The
firmware's INA219 option reports voltage and current only. For the planned
3S pack, the nominal voltage is 11.1 V and the full-charge voltage is 12.6 V.

The [shared Mega bench flags](../../firmware/mega-bench.flags) select an INA228
at `0x41` with a 1 mΩ shunt. Match both settings to the module. To use an
[INA219](MEGA_ACTUATORS.md#ina219-battery-monitor), remove both INA228 flags
before selecting the INA219 driver.

## Critical battery evacuation

The [Mega bench build](../../firmware/mega-bench.flags) enables
`-DBAJOLS_CRITICAL_BATTERY_MV=10500`. Change the pack threshold in millivolts
and rebuild to tune it. Removing that flag disables automatic battery evacuation.
The starting value of **10.5 V under load** averages 3.5 V per cell on 3S.
It follows the voltage example in [ArduSub’s battery failsafe guide](https://ardupilot.org/sub/docs/failsafe-battery.html).
The timing below is specific to Bajols. Validate it with your pack and loads.
Pack voltage alone cannot reveal one weak cell.

- The Mega reads supply voltage every 200 ms. While armed, readings at or
  below the threshold spanning one second trigger the emergency latch,
  cancel thrust and request one second of pump-out. The same protection
  continues through command loss and depth faults with PC ownership retained.
  D29, owner selection and shield interlocks still apply. The pump timer
  cannot confirm that the vehicle surfaced.
- Invalid, simulated, zero or stale readings and gaps of 400 ms or more
  break confirmation. Losing the monitor alone does not start the pump
  or stop an armed vehicle. A low pack at startup or while disarmed keeps
  the pump idle.
- Arming, clearing a failsafe and resetting the latch require one second at
  least 300 mV above the trip threshold (10.8 V by default). A rebound
  cannot clear the latch automatically. Check the ground station diagnostics
  for the battery trip reason before cycling power. The emergency latch
  persists after a verified EEPROM write. The reason lasts until reset or reboot.

### Bench verification

1. With actuator power isolated, use a current-limited adjustable supply
   at the monitored input. Verify the displayed voltage against a meter.
   Start above 10.8 V, clear any startup latch and qualify neutral to arm.
2. Dip below 10.5 V for 400 ms and recover. Verify the latch stays clear.
   Hold below threshold for two seconds and check for emergency stop and
   a single pump-out command. Restore voltage and verify manual reset is required.
3. Before water trials, measure voltage sag during normal thrust and confirm
   that the controller and pump can finish evacuation before any power cutoff.
   Use a secured, primed pump for loaded testing. Raise the trip threshold if
   reserve is insufficient. Keep independent pack protection in place.

## High-side wiring

Use the battery-monitor module's onboard shunt. The INA228 IC measures the
voltage drop across this board-mounted resistor through its sense inputs.
Use the module's rated current terminals for the series connection.
[TI INA228 datasheet, section 7.3.1](../../datasheets/ina228.pdf)

```text
Pack + ── main fuse ── switch ── IN+ [onboard shunt] IN− ── positive load distribution

Pack − ───────────────────────── common ground and load returns
```

Route all loads you want counted through the module, including the
controller's power converter if it runs from this pack. Check the module
schematic for where `VBUS` is connected. A pack-side connection measures
the switched pack voltage before the shunt drop.

| INA228 breakout pin | Connection |
|---|---|
| `VS` (logic supply) | Regulated supply supported by the breakout. Match the I²C pull-ups to the controller's logic voltage. |
| `GND` | Common ground with pack negative and the controller |
| `SDA`, `SCL` | Vehicle controller's I²C bus. On the Mega use D20 and D21. |
| `ALERT` | Leave open for the current firmware. |

The INA228 firmware defaults to I²C address `0x40`. On a Mega with the PCA9685
shield at `0x40`, strap the INA228 to a free address such as `0x41` using the
breakout's address instructions and build with `-DBAJOLS_INA228_ADDRESS=0x41`.

## Onboard shunt rating and firmware

Check the module's onboard shunt and current-path ratings against the
combined load current, including motor startup peaks. The 3,000 mAh rating specifies capacity. Use the expected
peak current to check that `I × R` stays below the firmware's 163.84 mV shunt
range. Check continuous `I² × R` heating and the shunt's pulse rating, and
verify the ratings of the terminals, wiring, and breakout traces.

Build the vehicle sketch with `-DBAJOLS_INA228_SHUNT_UOHM=<resistance>` using
the module's actual onboard shunt resistance in microohms. The firmware accepts 1–2499 µΩ.
For example, a 1 mΩ shunt uses `-DBAJOLS_INA228_SHUNT_UOHM=1000`. Enable one
battery monitor per build.

## Charge used and estimated remaining

The ground station displays pack voltage, current and mAh used.
Water temperature replaces the energy total in the shared Mega profile.
Multiplying total mAh by the latest voltage cannot recover exact energy
when voltage varies over the run.
The charge total starts when the vehicle firmware initializes the INA228.
Start the run with a fully charged pack and calculate remaining charge as
`max(0, 3000 − mAh used)`. For example, 850 mAh used leaves an estimated
2,150 mAh. The ground station currently displays the used total.

The estimate assumes a full pack at startup and a continuous discharge session.
A vehicle restart starts a new total. A detected monitor reset or charge or math
overflow invalidates the charge total for the current run. Actual usable capacity
varies with pack age, temperature, load, and the system's low-voltage cutoff.
