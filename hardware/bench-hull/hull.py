"""Dry bench hull, millimeters. Z runs from stern to bow, Y is up."""
from pathlib import Path
import math
import struct
import zipfile

import numpy as np
from manifold3d import Error, Manifold as M

OUT = Path(__file__).resolve().parent
BAY = 132
MOTOR_SPACE = 96
FACE = 5
SLOT_WIDTH, SLOT_HEIGHT = 70.8, 4.6
FLOOR = -33
INNER, OUTER = 56, 59
FLANGE = 5


def box(x, y, z, w, h, length):
    return M.cube((w, h, length)).translate((x, y, z))


def cylinder(radius, length, z=0, x=0, y=0):
    return M.cylinder(length, radius, quality=160 if radius > 20 else 48).translate((x, y, z))


def pattern(radius, count, start=0):
    for i in range(count):
        angle = math.radians(start + i * 360 / count)
        yield radius * math.cos(angle), radius * math.sin(angle)


def flange(z, upper=False):
    ring = cylinder(70, FLANGE, z)
    rise = 70 - OUTER
    if upper:
        ring += M.cylinder(rise, OUTER, 70, quality=160).translate((0, 0, z - rise))
    for x, y in pattern(64.5, 4, 45):
        if upper:
            # Bridge the 9 mm tool recess in two 0.2 mm steps. The first
            # leaves a slot, the second a square around the round bore.
            pocket = cylinder(4.5, rise + 1, z - rise - 1, x, y)
            slot = box(x - 1.7, y - 5, z, 3.4, 10, 0.2)
            slot ^= cylinder(4.5, 1, z, x, y)
            square = box(x - 1.7, y - 1.7, z, 3.4, 3.4, 0.4)
            ring -= pocket + slot + square
        ring -= cylinder(1.7, FLANGE + 2, z - 1, x, y)
    return ring


def servo_land():
    # 74 mm along the hull. Trim the inside with the main bore later.
    pad = box(-25, 50, 12, 50, 12, 78)
    # Start inside the shell even at the outer corners, then rise 1:1.
    ramp = box(-25, 50, 2, 50, 2, 10)
    pad = (pad + ramp).hull()
    # Slope the closing lip outward, preserving the full seat floor.
    seat = box(-23.4, 61, 13.6, 46.8, 2, 74.8)
    lip = box(-23.4, 62, 88.4, 46.8, 1, 1)
    pad -= (seat + lip).hull()
    for x in (-18, 18):
        for z in (20, 82):
            pocket = M.cube((4.2, 2, 4.2), center=True).rotate((0, 45, 0))
            pad -= pocket.translate((x, 61.5, z))
    return pad


def cable_port(z, width, height):
    # Cut radially through the crown. A diamond caps the rectangular
    # passage with two 45 degree slopes in the print direction.
    half = width / 2
    passage = box(-half, 45, z, width, 20, height)
    side = width / math.sqrt(2)
    roof = M.cube((side, 20, side), center=True).rotate((0, 45, 0))
    return passage + roof.translate((0, 55, z + height))


def section(name):
    stern = name == "stern"
    start = FACE + MOTOR_SPACE if stern else 0
    length = start + BAY
    body = cylinder(OUTER, length)
    if stern:
        body += servo_land()
    else:
        body += flange(0)
    if name != "bow":
        body += flange(length - FLANGE, upper=True)
        for x, y in pattern(64.5, 4, 45):
            tool = cylinder(4.4, 25, length - FLANGE - 25, x, y)
            bolt = cylinder(1.6, FLANGE, length - FLANGE, x, y)
            assert (body ^ (tool + bolt)).volume() < 1e-6
    body -= cylinder(INNER, length + 2, FACE if stern else -1)
    if stern:
        for z, width, height in [(99, 14, 10), (133, 24, 22)]:
            body -= cable_port(z, width, height)
            gauge = box(-width / 2, 45, z, width, 20, height)
            assert (body ^ gauge).volume() < 1e-6
        # Existing bench frame has the gearbox center 7 mm above the shaft.
        body -= cylinder(6.5, FACE + 2, -1)
        for x, y in pattern(15.5, 6):
            body -= cylinder(1.7, FACE + 2, -1, x, y + 7)

    # Clip both C rails against the shell to keep their backs continuous.
    rail = box(33, FLOOR - 3, 0, 19, SLOT_HEIGHT + 6, length)
    rail -= box(32, FLOOR, start if stern else -1, SLOT_WIDTH / 2 - 32, SLOT_HEIGHT, BAY + 2)
    rail ^= cylinder(INNER + 1, length + 2, -1)
    body += rail + rail.mirror((1, 0, 0))

    # Sweep a tray through the tracks and check clear space above its top.
    tray = box(-35, FLOOR, start, 70, 4, BAY)
    headroom = box(-33, FLOOR + SLOT_HEIGHT, start, 66, 65, BAY)
    assert (body ^ (tray + headroom)).volume() < 1e-6
    if stern:
        assert (body ^ cylinder(19, MOTOR_SPACE, FACE, 0, 7)).volume() < 1e-6
    return body


def saddle():
    # Print flat on one end. Axis height 81 leaves 11 below the flange.
    foot = box(-60, 0, 0, 120, 7, 22)
    cradle = box(-56, 5, 0, 112, 49, 22)
    return (foot + cradle) - cylinder(59.4, 24, -1, 0, 81.4)


def export(name, solid):
    assert solid.status() == Error.NoError and len(solid.decompose()) == 1
    mesh = solid.to_mesh()
    triangles = mesh.vert_properties[mesh.tri_verts, :3]
    a, b, c = triangles.transpose(1, 0, 2)
    normals = np.cross(b - a, c - a)
    sizes = np.linalg.norm(normals, axis=1)
    assert sizes.min() > 0
    path = OUT / (name + ".stl")
    with path.open("wb") as stream:
        stream.write(struct.pack("<80sI", b"Bajols dry bench hull, mm", len(a)))
        for normal, tri in zip(normals / sizes[:, None], triangles):
            stream.write(struct.pack("<12fH", *normal, *tri.flat, 0))
    return path


if __name__ == "__main__":
    paths = [export(name, section(name)) for name in ("bow", "middle", "stern")]
    paths.append(export("saddle", saddle()))
    with zipfile.ZipFile(OUT / "bench-hull.zip", "w", zipfile.ZIP_DEFLATED) as archive:
        for path in paths + [OUT / "README.md", Path(__file__)]:
            archive.write(path, path.name)
