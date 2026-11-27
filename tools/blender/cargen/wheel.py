"""Shared wheel module: tire, rim, spokes, hub, brake disc and caliper.

Built for a left wheel in Blender axes, centred on the hub: x is the axle with +x outboard,
-y is forward, z is up. The right wheel is the mirror image.
"""
import numpy as np

from .mesh import Mesh, revolve_x


def _spoke(angle, spread, r0, r1, segments):
    """One tapered spoke from hub radius r0 to rim radius r1, dished toward the hub."""
    m = Mesh()
    ts = np.linspace(0, 1, 7 if segments >= 40 else 3)
    verts = []
    for t in ts:
        r = r0 + (r1 - r0) * t
        a = angle + spread * t
        radial = np.array([0.0, np.cos(a), np.sin(a)])
        tangent = np.array([0.0, -np.sin(a), np.cos(a)])
        half = 0.017 * (1 - t) + 0.0105 * t
        face = 0.066 + 0.045 * t ** 1.6
        for off, x in ((-half, face - 0.028), (-half * 0.72, face), (half * 0.72, face), (half, face - 0.028)):
            verts.append(radial * r + tangent * off + np.array([x, 0, 0]))
    faces, creases = [], []
    for i in range(len(ts) - 1):
        a, b = i * 4, (i + 1) * 4
        for c in range(4):
            n = (c + 1) % 4
            faces.append((a + c, b + c, b + n, a + n))
            creases.append((a + c, b + c))
    return m.add(verts, faces, "Rim", creases)


def build(p, density=1.0):
    w = p["wheel"]
    seg = max(int(round(64 * density)), 18)
    tr, half, rr = w["tire_radius"], w["tire_width"] / 2, w["rim_radius"]
    m = Mesh()

    tread = []
    if density >= 1:
        for gx in (-0.048, 0.0, 0.048):
            tread += [(gx - 0.007, tr), (gx - 0.004, tr - 0.007), (gx + 0.004, tr - 0.007), (gx + 0.007, tr)]
    tire = [(-half * 0.86, rr), (-half, rr + 0.022), (-half * 1.02, rr + 0.052), (-half * 0.95, tr - 0.016),
            (-half * 0.80, tr - 0.003), (-half * 0.62, tr), *tread, (half * 0.62, tr),
            (half * 0.80, tr - 0.003), (half * 0.95, tr - 0.016), (half * 1.02, rr + 0.052),
            (half, rr + 0.022), (half * 0.86, rr)]
    m.extend(revolve_x(tire, seg, "Tire"))

    barrel = [(half * 0.86, rr), (half * 0.93, rr - 0.004), (half * 0.93, rr - 0.012),
              (half * 0.84, rr - 0.018), (half * 0.60, rr - 0.022), (-half * 0.86, rr - 0.030)]
    # Profile runs inboard, so the faces point toward the axle: the side seen through the spokes.
    m.extend(revolve_x(barrel, seg, "Rim", crease_rings=(2, 3)))
    m.extend(revolve_x([(-half * 0.55, rr - 0.027), (-half * 0.55, 0.0)], seg, "WellBlack"))

    count = w["spokes"]
    for i in range(count):
        base = 2 * np.pi * i / count + np.pi / 2
        for twin in (-1, 1):
            m.extend(_spoke(base + twin * 0.13, twin * 0.10, 0.062, rr - 0.016, seg))

    hub = [(0.030, 0.082), (0.074, 0.080), (0.084, 0.070), (0.086, 0.036), (0.086, 0.0)]
    m.extend(revolve_x(hub, seg, "Rim", crease_rings=(1,)))
    m.extend(revolve_x([(0.086, 0.030), (0.093, 0.027), (0.095, 0.0)], seg, "Chrome"))
    if density >= 1:
        for i in range(5):
            a = 2 * np.pi * i / 5 + np.pi / 2 + np.pi / 5
            nut = revolve_x([(0.080, 0.010), (0.094, 0.009), (0.094, 0.0)], 10, "Chrome", crease_rings=(1,))
            m.extend(nut.transformed(offset=(0, 0.052 * np.cos(a), 0.052 * np.sin(a))))

    disc = [(-0.004, 0.05), (-0.004, 0.172), (0.024, 0.172), (0.024, 0.05)]
    m.extend(revolve_x(disc, seg, "Brake", crease_rings=(1, 2)))

    # Caliper: an arc segment at the trailing side of the disc.
    # Angles are measured from +y (rearward in Blender) toward +z (up).
    arc = np.linspace(np.radians(15), np.radians(105), 14)
    section = [(-0.014, 0.125), (-0.014, 0.188), (0.040, 0.188), (0.046, 0.176), (0.046, 0.125)]
    verts = [(x, r * np.cos(a), r * np.sin(a)) for a in arc for x, r in section]
    n = len(section)
    faces = []
    for i in range(len(arc) - 1):
        for c in range(n):
            d = (c + 1) % n
            faces.append((i * n + c, (i + 1) * n + c, (i + 1) * n + d, i * n + d))
    faces.append(tuple(range(n)))
    faces.append(tuple((len(arc) - 1) * n + c for c in reversed(range(n))))
    caliper = Mesh().add(verts, faces, "Caliper")
    caliper.creases = {frozenset((i * n + c, (i + 1) * n + c)) for i in range(len(arc) - 1) for c in range(n)}
    m.extend(caliper)
    return m.welded(1e-5)
