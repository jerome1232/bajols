# Three-section dry bench hull

[Download the print pack](bench-hull.zip). For stationary dry fitting only. The bow is open and the trays slide freely. There are no seals or axial locks.

Print one each of [bow](bow.stl), [middle](middle.stl) and [stern](stern.stl), plus **two** [saddles](saddle.stl). The assembled tube is 497 mm long, 118 mm outside diameter and 140 mm across the flanges. Dimensions are in millimeters.

## Printing

Use the supplied orientation at 100%, 0.2 mm layers and four walls. Print the bow first to check the sliding fit. The bow and middle start on a flange. The stern starts on its motor face and needs 233 mm build height. The middle and stern upper flanges have 45° chamfers and need no added supports. Each 9 mm bolt recess closes with two short bridge layers around the hole. Use 0.2 mm layers including the first layer and check the bridges in slicer preview. Leave supports off for all parts. The servo pad rises on a 45° ramp and both cable ports have 45° roofs. Clean up hole edges before threading cables.

## Cable routing

Both openings are on top of the stern, forward of the servo seat. Dimensions below give clear rectangular space excluding the peaked roofs. Measure from the motor face toward the bow.

- The servo lead opening starts at 99 mm and clears a 14 × 10 mm plug.
- The USB or Cat6 tether opening starts at 133 mm and provides 24 × 22 mm of clearance. Check molded boots and latch covers before printing.

Route the plugs before inserting the stern tray or gluing the servo frame. Keep leads clear of the rails and tie the tether to a tray slot for strain relief.

## Assembly

1. Install the Pololu 37D from inside the stern with its shaft through the central 13 mm opening. The [original motor frame](../electronics-frame/pololu-37d-bench-frame.stl) has a 31 mm bolt circle centered 7 mm above the shaft. Use the left and right opposite holes of the six 3.4 mm holes. Allow for the 5 mm face when selecting screw length and check engagement against your motor. Check that the motor, encoder and wire bends fit within 96 mm behind the face.
2. Dry fit the [3001HB servo frame](../electronics-frame/servo-3001hb-bench-frame.stl) lengthwise on top. The 74.8 × 46.8 mm seat is recessed 1 mm. Apply a small amount of super glue to the mating surfaces around the four shallow divots after confirming orientation.
3. Slide one [existing tray](../electronics-frame/README.md) into each 132 mm bay. Load the stern from its flange end until the tray reaches the stops. Each 128 × 70 × 4 mm tray has 4 mm total length allowance. The opposed slots span 70.8 mm and are 4.6 mm high. Keep hardware clear of the outer 2 mm of each long edge. The tray underside sits 33 mm below center. Across the central 66 mm there is at least 65 mm above the tray, leaving 25 mm above a 40 mm electronics stack. Check tall connectors and cable bends separately.
4. Align rails with the servo seat up. Join each flange pair with four M3 × 16 mm bolts, washers and nuts (eight sets total). The holes are 3.4 mm on a 129 mm bolt circle. Insert socket head bolts from the chamfered side with 7 mm OD washers and use a hex key. Fit nuts on the flat side. Support the trays when moving the assembly.
5. Set the saddles under plain tube about 155 and 430 mm from the motor face. The flanges clear the bench by 11 mm. The saddles are loose supports for static fitting.

## Adjusting fit

Install numpy and manifold3d 4.0.0 in a Python environment and run `python3 hull.py`. Adjust SLOT_WIDTH and SLOT_HEIGHT for printer tolerance or MOTOR_SPACE for a longer motor. The generator checks sliding clearance, overhead space, motor space and single-solid geometry before writing the files.
