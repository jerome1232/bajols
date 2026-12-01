# Stacked electronics frame

The three trays share a **128 × 70 mm** footprint and four M3 stack holes on a **118 × 60 mm** rectangle. Print the Mega base and power deck for the shortest assembly. Add the accessory deck between them when more module space is needed. The two holes halfway along the base rails provide chassis attachment on 60 mm centers. The vehicle mounting surface and hull clearance still need to be measured.

| Print | What mounts there |
| --- | --- |
| [Mega base](mega-base.stl) | Six mounting points for the Mega 2560 Rev3 and 5 mm of lift under the PCB. The UNO-format PWM shield stays plugged into the Mega. The USB and barrel jack face the short end of the frame. |
| [Power deck](power-deck.stl) | One L298N module on the left, with the heatsink facing up, and two DC-DC buck modules on the right. Separate slots near the middle take ties for the wiring. |
| [Accessory deck](accessory-deck.stl) | Optional slotted tray for items such as a receiver, tether interface, or small sensor breakout. Module placement and tie routing are adjustable. |

## Fit and assembly

- **Mega and shield.** Fasten the Mega to the raised bosses before plugging in the shield. Use M2.5 or M3 screws as permitted by your board holes, with washers and nuts below the base. Use low-profile heads where the shield overlaps. Leave room for the USB plug and for the wires from both header rows.
- **L298N.** The starting envelope is 43 × 43 mm, with screw slots for a nominal 37 × 37 mm mounting pattern. The slots give roughly ±2.5 mm of longitudinal travel per screw. Measure your driver's mounting centers and edit `driver_pitch` in the source if needed. Use short screws, nuts and insulating spacers beneath the PCB. The additional slots at each end can take a strap if it clears the board components and connectors.
- **Buck converters.** Place both boards lengthwise alongside each other. Each bay fits an estimated 46 × 22 mm board and has four 3.4 mm-wide screw slots for M3 brass standoffs. Use the two slots that match the board's diagonal pattern. The slot centers are 32 mm apart lengthwise and 16 mm across, with ±4 mm of lengthwise adjustment per standoff. If the across-board spacing differs, adjust the second value in `buck_pitch`. Check that the PCB accepts M3 screws and the brass clears nearby solder joints and exposed pads.
- **Stack.** Run four M3 threaded rods through the corners, with rigid 6–7 mm OD spacer tubes between decks and washers and locknuts at the ends. Start with 40 mm tubes above the base. Measure from the **top of the base rails** to the tallest shield plug or wire bend and increase the tube length if more clearance is needed. Allow for screw ends and nuts under whichever deck sits over the shield. If adding the accessory deck, start with another four 25 mm tubes above it and size them around the tallest accessory.
- **Envelope.** The power deck surface is 48 mm above the bottom of the base with 40 mm tubes, or 77 mm with the optional deck and both spacer sets. Add the driver's standoffs, heatsink height, wires and protruding hardware to get the installed height. For a round hull, check the installed stack at each deck height, where the available width can differ.

## Printing and editing

Print each STL at 100% in millimeters, with its large flat face on the bed. The trays have vertical holes and flat undersides and are designed to print without supports. A 0.2 mm layer height and four walls are reasonable starting settings. Use filament suited to the temperatures you measure around the powered driver and converters.

[OpenSCAD source](frame.scad) opens in assembly view. Set `with_accessory` to preview the third tray, and set `shield_gap` and `accessory_gap` to preview your spacer lengths. The translucent blocks show estimated PCB envelopes. Set `part` to `base`, `power`, or `accessory` to export a single tray after editing.

Mega mounting coordinates follow the Rev3 board layout. The driver pattern and buck bay dimensions are design assumptions because the exact module revisions and dimensions are unconfirmed. [Arduino Mega 2560 Rev3 hardware files](https://docs.arduino.cc/hardware/mega-2560)
