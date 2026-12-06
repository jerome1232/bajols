"""Generate the Pololu 37D display propeller STL. All dimensions are in mm."""

import math
from pathlib import Path
import struct

from manifold3d import Error, Manifold, OpType
import numpy as np


SWEEP_DIAMETER = 44.0
SHAFT_DIAMETER = 6.0
SHAFT_ACROSS_FLAT = 5.4
BORE_CLEARANCE = 0.20  # Diametral allowance. Tune for the printer.
HUB_HEIGHT = 13.0

# Fraction of tip radius, tangential sweep, height, chord, thickness, pitch.
BLADE_STATIONS = (
    (0.29, -0.8, 7.8, 7.0, 3.4, 26),
    (0.44, -0.4, 7.8, 9.2, 3.2, 24),
    (0.61, 0.5, 7.8, 10.4, 2.9, 20),
    (0.76, 1.9, 7.9, 9.6, 2.6, 16),
    (0.88, 3.1, 8.0, 7.2, 2.3, 12),
    (0.95, 3.9, 8.1, 4.4, 1.9, 9),
    (0.985, 4.2, 8.1, 2.1, 1.4, 8),
    (1.0, 4.2, 8.1, 0.0, 0.0, 8),
)


def blade():
    sections = []
    for fraction, sweep, height, chord, thickness, pitch in BLADE_STATIONS:
        angle = math.radians(pitch)
        radial = math.sqrt((fraction * SWEEP_DIAMETER / 2) ** 2 - sweep**2)
        section = []
        for azimuth in np.linspace(0, 2 * math.pi, 32, endpoint=False):
            along = chord / 2 * math.cos(azimuth)
            normal = thickness / 2 * math.sin(azimuth)
            tangent = sweep + along * math.cos(angle) - normal * math.sin(angle)
            z = height + along * math.sin(angle) + normal * math.cos(angle)
            section.append((radial, tangent, z))
        sections.append(section)
    spans = [
        Manifold.hull_points(np.array(start + end))
        for start, end in zip(sections, sections[1:])
    ]
    return Manifold.batch_boolean(spans, OpType.Add)


def propeller():
    hub_profile = [
        (8.4, 0), (9.0, 0.6), (9.0, 11.0), (7.0, HUB_HEIGHT),
    ]
    hub = Manifold.hull_points(np.array([
        (radius * math.cos(angle), radius * math.sin(angle), z)
        for radius, z in hub_profile
        for angle in np.linspace(0, 2 * math.pi, 120, endpoint=False)
    ]))

    radius = (SHAFT_DIAMETER + BORE_CLEARANCE) / 2
    flat = SHAFT_ACROSS_FLAT - SHAFT_DIAMETER / 2 + BORE_CLEARANCE / 2
    bore = Manifold.cylinder(HUB_HEIGHT + 2, radius, circular_segments=120)
    bore = bore.translate((0, 0, -1))
    flat_clip = Manifold.cube((flat + 10, 20, HUB_HEIGHT + 2))
    flat_clip = flat_clip.translate((-10, -10, -1))
    # The radial pilot opens onto the shaft flat for an M3 x 8 set screw.
    pilot = Manifold.cylinder(8, 1.25, circular_segments=48)
    pilot = pilot.rotate((0, 90, 0)).translate((2, 0, 3.5))

    one_blade = blade()
    rotor = Manifold.batch_boolean(
        [hub] + [one_blade.rotate((0, 0, angle)) for angle in (60, 180, 300)],
        OpType.Add,
    )
    return rotor - (bore ^ flat_clip) - pilot


def write_stl(path, solid):
    if solid.status() != Error.NoError or len(solid.decompose()) != 1:
        raise ValueError("Propeller must be a single closed solid.")
    mesh = solid.to_mesh()
    with path.open("wb") as output:
        output.write(b"Bajols Pololu 37D bench propeller, millimeters".ljust(80, b"\0"))
        output.write(struct.pack("<I", len(mesh.tri_verts)))
        for a, b, c in mesh.vert_properties[mesh.tri_verts, :3]:
            normal = np.cross(b - a, c - a)
            normal /= np.linalg.norm(normal)
            output.write(struct.pack("<12fH", *normal, *a, *b, *c, 0))


if __name__ == "__main__":
    write_stl(Path(__file__).with_suffix(".stl"), propeller())
