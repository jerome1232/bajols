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
pcb_lift = 5; // Separate standoff height for assembly preview
pcb_screw_d = 3.3; // M3 clearance through the base

driver_center = [35,35];
driver_pitch = [37,37];
driver_slot_travel = 5;

// D-1458 distribution board, with its long side along the deck width.
distribution_center = [95,35];
distribution_size = [38,57];
distribution_pitch = [32,51];
distribution_screw_d = 3.4;
distribution_spacer_height = 4;
distribution_holes = [
    for (sx = [-1,1], sy = [-1,1])
        distribution_center + [sx*distribution_pitch.x/2, sy*distribution_pitch.y/2]
];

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

        for (point = distribution_holes)
            hole(point, distribution_screw_d);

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

    // Separate PCB standoffs and board envelopes for layout preview only.
    %translate([0,0,plate])
        linear_extrude(pcb_lift) mega_pattern(6);
    %translate([mega_origin.x,mega_origin.y,plate + pcb_lift])
        cube([101.6,53.34,1.6]);
    %translate([mega_origin.x,mega_origin.y,plate + pcb_lift + 13])
        cube([68.58,53.34,1.6]);
    %translate([13.5,13.5,power_z + plate + 5]) cube([43,43,1.6]);
    for (point = distribution_holes)
        %translate([point.x,point.y,power_z + plate])
            cylinder(h = distribution_spacer_height, d = 7);
    %translate([distribution_center.x - distribution_size.x/2,
                distribution_center.y - distribution_size.y/2,
                power_z + plate + distribution_spacer_height])
        cube([distribution_size.x,distribution_size.y,1.6]);
}

if (part == "base") base();
else if (part == "power") power();
else if (part == "accessory") accessory();
else if (part == "assembly") assembly();
else assert(false, str("Unknown part: ", part));
