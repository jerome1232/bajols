# Stacked electronics frame

[Download all three tray STLs](electronics-framing.zip). The
[servo frame](servo-3001hb-bench-frame.stl), [motor frame](pololu-37d-bench-frame.stl)
and [display propeller](bench-propeller.stl) are separate prints.

For a stationary dry fit in the [three-section bench hull](../bench-hull/README.md),
slide one tray into each section. Keep the outer 2 mm of both long edges
clear for the rails. Route the stern cables before inserting the rear tray.
The stacking instructions below apply to the freestanding frame.

The three trays share a **128 × 70 mm** footprint, 4 mm thickness and four M3 stack holes on a **118 × 60 mm** rectangle. Print the Mega base and power deck for the shortest assembly. Add the accessory deck between them when more module space is needed. The two holes halfway along the base rails provide chassis attachment on 60 mm centers. The vehicle mounting surface and hull clearance still need to be measured.

| Print | What mounts there |
| --- | --- |
| [Mega base](mega-base.stl) | Six 3.3 mm through-holes for separate Mega 2560 Rev3 standoffs. The UNO-format PWM shield stays plugged into the Mega. The USB and barrel jack face the short end of the frame. |
| [Power deck](power-deck.stl) | One L298N module on the left, with the heatsink facing up, and one D-1458 power distribution block on the right. Separate slots near the middle take ties for the wiring. |
| [Accessory deck](accessory-deck.stl) | Optional slotted tray for items such as a receiver, tether interface, or small sensor breakout. Module placement and tie routing are adjustable. |

## Fit and assembly

- **Mega and shield.** Use six 5 mm brass or nylon standoffs to retain the original PCB height. For female-female standoffs, install matching screws from below the base. For male-female standoffs, use studs long enough to pass through the 4 mm base and engage nuts underneath. Choose M2.5 or M3 hardware to suit the board holes. Check that brass standoffs clear exposed pads and solder joints. Fasten the Mega before plugging in the shield and use low-profile screw heads where the shield overlaps.
- **L298N.** The starting envelope is 43 × 43 mm, with screw slots for a nominal 37 × 37 mm mounting pattern. The slots give roughly ±2.5 mm of longitudinal travel per screw. Measure your driver's mounting centers and edit `driver_pitch` in the source if needed. Use short screws, nuts and insulating spacers beneath the PCB. The additional slots at each end can take a strap if it clears the board components and connectors.
- **Power distribution block.** The 57 × 38 mm board sits with its long side across the deck. Its four 3.2 mm PCB holes sit on 51 × 32 mm centers. Use four M3 screws through the deck’s 3.4 mm clearance holes, with 4 mm nylon spacers under the PCB and nuts below the deck. Leave room for the terminal wires and access to the terminal screws.
- **Stack.** Run four M3 threaded rods through the corners, with rigid 6–7 mm OD spacer tubes between decks and washers and locknuts at the ends. Start with 40 mm tubes above the base. Measure from the **top of the base rails** to the tallest shield plug or wire bend and increase the tube length if more clearance is needed. Allow for screw ends and nuts under whichever deck sits over the shield. If adding the accessory deck, start with another four 25 mm tubes above it and size them around the tallest accessory.
- **Envelope.** The power deck surface is 48 mm above the bottom of the base with 40 mm tubes, or 77 mm with the optional deck and both spacer sets. Add the height of the taller mounted module, wires and protruding hardware to get the installed height. For a round hull, check the installed stack at each deck height, where the available width can differ.

## Printing and editing

Print each STL at 100% in millimeters, with its large flat face on the bed. The trays have vertical holes and flat undersides and are designed to print without supports. A 0.2 mm layer height and four walls are reasonable starting settings. Use filament suited to the temperatures you measure around the powered driver and distribution block.

[OpenSCAD source](frame.scad) opens in assembly view. Set `with_accessory` to preview the third tray, and set `shield_gap` and `accessory_gap` to preview your spacer lengths. The translucent blocks show estimated PCB envelopes. Set `part` to `base`, `power`, or `accessory` to export a single tray after editing.

Mega mounting coordinates follow the Rev3 board layout. The driver pattern is nominal. The distribution block footprint and mounting pattern follow the supplied D-1458 drawing. [Arduino Mega 2560 Rev3 board reference](../../datasheets/arduino-mega-2560-rev3.pdf) · [Arduino hardware files](https://docs.arduino.cc/hardware/mega-2560)

## Display propeller for bench testing

Print the [44 mm three-blade propeller](bench-propeller.stl) for the
[motor bench frame](pololu-37d-bench-frame.stl). The hub fits a
6 mm D shaft with a 5.4 mm dimension across the flat. The frame places the
shaft axis 25 mm above the bench, leaving 3 mm of nominal clearance below
the blade tips. The swept blades are for low-speed dry-bench display.

1. Print at 100% scale with the broad rear hub face on the bed. Enable
   build-plate supports under the blades and use at least four walls.
2. Clean the bore and tap the radial 2.5 mm pilot with an M3 × 0.5 tap. Slide
   the propeller onto the shaft with the flat aligned. Set the rear hub face
   about 2 mm out from the front of the frame and secure it with an M3 × 8 mm
   set screw against the flat.
3. Secure the frame to the bench. With power off, turn the propeller by hand
   through a full revolution to check bench and fastener clearance. Confirm
   the hub has no play and the screw holds it against an axial pull before
   spinning it at low speed behind a guard.

To adjust printer fit, change `BORE_CLEARANCE` in the
[Python model](bench-propeller.py). Install `numpy` and `manifold3d` in a
Python environment, then run `python bench-propeller.py` to regenerate the STL
next to the model.
