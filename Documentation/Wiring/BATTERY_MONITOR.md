# INA228 wiring for the 3,000 mAh battery

Use the INA228 for pack voltage, current, and accumulated charge used. The
firmware's INA219 option reports voltage and current only. For the planned
3S pack, the nominal voltage is 11.1 V and the full-charge voltage is 12.6 V.

## High-side wiring

```text
Pack + ── main fuse ── switch ──┬── shunt ──┬── positive load distribution
                                │           │
                          IN+ and VBUS     IN−

Pack − ────────────────────────── common ground and load returns
```

Put the shunt upstream of the loads you want counted, including the controller's
power converter if it runs from this pack. Connect the INA228 sense wires
directly to the two shunt terminals, using Kelvin sense points where available.
Connect `VBUS` to the pack side of the shunt as shown to measure the switched
pack bus before the shunt drop. On a breakout with a built-in shunt, use its
rated current terminals for the series path and check where `VBUS` is routed
on its schematic. [TI INA228 datasheet](https://www.ti.com/lit/ds/symlink/ina228.pdf)

| INA228 breakout pin | Connection |
|---|---|
| `VS` (logic supply) | Regulated supply supported by the breakout. Match the I²C pull-ups to the controller's logic voltage. |
| `GND` | Common ground with pack negative and the controller |
| `SDA`, `SCL` | Vehicle controller's I²C bus. On the Mega use D20 and D21. |
| `ALERT` | Leave open for the current firmware. |

The INA228 firmware defaults to I²C address `0x40`. On a Mega with the PCA9685
shield at `0x40`, strap the INA228 to a free address such as `0x41` using the
breakout's address instructions and build with `-DBAJOLS_INA228_ADDRESS=0x41`.

## Shunt sizing and firmware

Choose the shunt and current path for the combined load current, including
motor startup peaks. The 3,000 mAh rating specifies capacity. Use the expected
peak current to check that `I × R` stays below the firmware's 163.84 mV shunt
range. Check continuous `I² × R` heating and the shunt's pulse rating, and
verify the ratings of the terminals, wiring, and breakout traces.

Build the vehicle sketch with `-DBAJOLS_INA228_SHUNT_UOHM=<resistance>` using
the actual shunt resistance in microohms. The firmware accepts 1–2499 µΩ.
For example, a 1 mΩ shunt uses `-DBAJOLS_INA228_SHUNT_UOHM=1000`. Enable one
battery monitor per build.

## Charge used and estimated remaining

The ground station displays pack voltage, current, mAh used, and Wh used.
The charge total starts when the vehicle firmware initializes the INA228.
Start the run with a fully charged pack and calculate remaining charge as
`max(0, 3000 − mAh used)`. For example, 850 mAh used leaves an estimated
2,150 mAh. The ground station currently displays the used total.

The estimate assumes a full pack at startup and a continuous discharge session.
A vehicle restart starts a new total. A detected monitor reset or accumulator
overflow invalidates the totals for the current run. Actual usable capacity
varies with pack age, temperature, load, and the system's low-voltage cutoff.
