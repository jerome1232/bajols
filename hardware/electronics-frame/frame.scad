// Bajols stacked electronics frame. All dimensions are in millimeters.
part = "assembly"; // [assembly, base, power, accessory]
with_accessory = false;
shield_gap = 40; // Base top to next deck underside
accessory_gap = 25; // Accessory top to power deck underside

length = 128;
width = 70;
plate = 4;
stack_holes = [[5,5], [123,5], [5,65], [123,65]];
chassis_holes = [[64,5], [64,65]];
stack_d = 3.4;

mega_origin = [12,8.33];
// Eagle board coordinates, USB and barrel jack at the x=0 end.
mega_holes = [[13.97,2.54], [15.24,50.8], [66.04,7.62],
              [66.04,35.56], [90.17,50.8], [96.52,2.54]];
pcb_lift = 5;
pcb_boss_d = 6.5;
pcb_screw_d = 3.3;

driver_center = [35,35];
driver_pitch = [37,37];
driver_slot_travel = 5;

buck_centers = [[91,20], [91,50]];
buck_size = [46,22];
buck_pitch = [32,16]; // Estimated from the diagonal holes in the installed boards
buck_screw_d = 3.4; // M3 brass standoff clearance
buck_slot_travel = 8;

$fn = 48;

module hole(point, diameter) {
    translate(point) circle(d = diameter);
}

module rail(x, y, span_x, span_y) {
    translate([x,y]) square([span_x,span_y]);
}

module slot(start, end, diameter) {
    hull() {
        hole(start, diameter);
        hole(end, diameter);
    }
}

module outline() {
    hull() {
        for (x = [2, length-2], y = [2, width-2])
            hole([x,y], 4);
    }
}

module stack_pattern() {
    for (point = stack_holes) hole(point, stack_d);
}

module mega_pattern(diameter) {
    for (point = mega_holes) hole(mega_origin + point, diameter);
}

module base_profile() {
    difference() {
        intersection() {
            outline();
            union() {
                rail(0,0,length,15);
                rail(0,55,length,15);
                rail(0,0,10,width);
                rail(118,0,10,width);
                rail(mega_origin.x + 66.04 - 4,0,8,width);
            }
        }
        stack_pattern();
        mega_pattern(pcb_screw_d);
        for (point = chassis_holes) hole(point, stack_d);
        for (x = [44,94], y = [5,65])
            slot([x-3,y], [x+3,y], 3.4);
    }
}

module base() {
    linear_extrude(plate) base_profile();
    translate([0,0,plate])
        linear_extrude(pcb_lift)
            difference() {
                mega_pattern(pcb_boss_d);
                mega_pattern(pcb_screw_d);
            }
}

module power_profile() {
    difference() {
        outline();
        stack_pattern();

        // Four screw slots for the driver. The middle openings let air
        // through and leave two beams to support the PCB.
        for (sx = [-1,1], sy = [-1,1]) {
            point = driver_center + [sx*driver_pitch.x/2, sy*driver_pitch.y/2];
            slot(point - [driver_slot_travel/2,0],
                 point + [driver_slot_travel/2,0], 3.8);
        }
        for (y = [8,62])
            slot([17,y], [53,y], 3.4);
        for (y = [26,44])
            slot([18,y], [52,y], 10);

        for (center = buck_centers) {
            // Use the two slots that match the board's diagonal pattern.
            for (sx = [-1,1], sy = [-1,1]) {
                point = center + [sx*buck_pitch.x/2, sy*buck_pitch.y/2];
                slot(point - [buck_slot_travel/2,0],
                     point + [buck_slot_travel/2,0], buck_screw_d);
            }
            for (side = [-1,1])
                slot(center + [-7,side*12.5], center + [7,side*12.5], 3.4);
            slot(center - [19,0], center + [19,0], 5);
        }

        // Independent cable lashing points between the module zones.
        for (y = [18,35,52])
            slot([62,y-3], [62,y+3], 3.4);
    }
}

module accessory_profile() {
    difference() {
        outline();
        stack_pattern();
        // Route ties across or along the deck. The gaps between slots
        // leave continuous ribs under smaller boards.
        for (x = [13:12:113], y = [11,27,43,59])
            slot([x,y], [x+6,y], 3.4);
        for (x = [22:24:106], y = [19,35,51])
            slot([x-5,y], [x+5,y], 7);
    }
}

module power() {
    linear_extrude(plate) power_profile();
}

module accessory() {
    linear_extrude(plate) accessory_profile();
}

module hardware(z, gap) {
    color("silver")
        for (point = stack_holes)
            translate([point.x,point.y,z]) cylinder(h = gap, d = 6);
}

module assembly() {
    next_z = plate + shield_gap;
    power_z = next_z + (with_accessory ? plate + accessory_gap : 0);
    color("SlateGray") base();
    hardware(plate, shield_gap);
    if (with_accessory) {
        color("Gray") translate([0,0,next_z]) accessory();
        hardware(next_z + plate, accessory_gap);
    }
    color("SlateGray") translate([0,0,power_z]) power();

    // PCB envelopes for layout preview only. Connectors and wiring vary.
    %translate([mega_origin.x,mega_origin.y,plate + pcb_lift])
        cube([101.6,53.34,1.6]);
    %translate([mega_origin.x,mega_origin.y,plate + pcb_lift + 13])
        cube([68.58,53.34,1.6]);
    %translate([13.5,13.5,power_z + plate + 5]) cube([43,43,1.6]);
    for (center = buck_centers)
        %translate([center.x - buck_size.x/2,center.y - buck_size.y/2,
                    power_z + plate + 3]) cube([buck_size.x,buck_size.y,1.6]);
}

if (part == "base") base();
else if (part == "power") power();
else if (part == "accessory") accessory();
else if (part == "assembly") assembly();
else assert(false, str("Unknown part: ", part));
