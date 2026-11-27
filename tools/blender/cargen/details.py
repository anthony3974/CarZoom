"""Parts that sit on the shell: lamp light strips, panel gaps, handles, mirrors, plate, exhausts."""
import numpy as np

from .mesh import Mesh, box, grid_faces, superellipsoid


def _patch(grid, ks, js, mat, lift):
    """Strip laid on the surface. ks and js are fractional grid indices."""
    verts = [grid.sample(k, j, lift) for k in ks for j in js]
    return Mesh().add(verts, grid_faces(len(ks), len(js)), mat)


def _along(grid, k0, k1, seg, f0, f1, mat, lift=0.0025, step=0.5):
    """Band between two row fractions running along stations k0..k1."""
    ks = np.linspace(k0, k1, max(int((k1 - k0) / step) + 1, 2))
    js = np.linspace(grid.row(seg, f0), grid.row(seg, f1), 3)
    return _patch(grid, ks, js, mat, lift)


def _across(grid, x, seg_span, width, mat, lift=0.0016):
    """Thin line at constant x from one (segment, fraction) to another."""
    (s0, f0), (s1, f1) = seg_span
    js = np.linspace(grid.row(s0, f0), grid.row(s1, f1), 40)
    verts = []
    for xx in (x - width / 2, x + width / 2):
        verts += [grid.sample(grid.k_at_x(xx, j), j, lift) for j in js]
    return Mesh().add(verts, grid_faces(2, len(js)), mat)


def half_details(grid):
    """Left-side surface details. The caller mirrors them to the right side."""
    m = Mesh()
    rear = grid.end_rings("rear")       # ordered from the tail centre toward the body
    front = grid.end_rings("front")     # ordered from the body toward the nose centre

    def cap(rings, t):
        return min(rings, key=lambda k: abs(grid.info[k]["t"] - t))

    body_rear = grid.k_at_x(-2.05, grid.row("S3", 0.2))
    # Full width tail light bar, then two brighter blades toward each corner.
    m.extend(_along(grid, 0, body_rear, "S3", 0.10, 0.24, "LampRedGlow"))
    outer_start = cap(rear, 0.46)
    m.extend(_along(grid, outer_start, body_rear, "S3", 0.50, 0.62, "LampRedGlow"))
    m.extend(_along(grid, outer_start, body_rear, "S2", 0.74, 0.83, "LampRedGlow"))
    # Low reflector on the rear bumper.
    m.extend(_along(grid, cap(rear, 0.45), cap(rear, 0.10), "S1", 0.62, 0.70, "LampRed", step=0.4))

    body_front = grid.k_at_x(1.97, grid.row("S3", 0.2))
    nose = cap(front, 0.34)
    m.extend(_along(grid, body_front, nose, "S3", 0.38, 0.52, "LampWhiteGlow"))
    m.extend(_along(grid, front[3], nose, "S2", 0.72, 0.84, "LampWhiteGlow"))
    m.extend(_along(grid, body_front - 3, body_front + 1, "S2", 0.54, 0.62, "LampAmber"))

    # Door shut lines, trunk and hood shut lines.
    for x in (0.80, -0.315, -1.055):
        m.extend(_across(grid, x, (("S1", 0.14), ("S3", 1.0)), 0.005, "PanelGap"))
    m.extend(_along(grid, grid.k_at_x(-2.04, grid.row("S5", 0.0)), grid.k_at_x(-1.58, grid.row("S5", 0.0)),
                    "S4", 0.55, 0.63, "PanelGap", lift=0.0016))
    m.extend(_along(grid, grid.k_at_x(1.04, grid.row("S3", 1.0)), grid.k_at_x(1.93, grid.row("S3", 1.0)),
                    "S4", 0.30, 0.38, "PanelGap", lift=0.0016))
    # Flush door handles.
    for x in (-0.20, -0.93):
        ks = [grid.k_at_x(x + d, grid.row("S3", 0.4)) for d in np.linspace(-0.075, 0.075, 8)]
        js = np.linspace(grid.row("S3", 0.30), grid.row("S3", 0.52), 4)
        m.extend(_patch(grid, ks, js, "Chrome", 0.006))
    return m


MIRROR_X = 0.84
MIRROR_BACK = 0.044   # distance from the housing centre to its flat rear face


def mirror_center(body):
    """Centre of the left door mirror housing."""
    belt_y, belt_z = body.keypoints(MIRROR_X)["T"]
    return np.array([MIRROR_X - 0.02, belt_y + 0.132, belt_z + 0.046])


def mirror(body):
    """Left door mirror housing and stalk. The glass is a separate object per side."""
    belt_y, belt_z = body.keypoints(MIRROR_X)["T"]
    m = Mesh()
    center = mirror_center(body)
    housing = superellipsoid(tuple(center), (0.070, 0.118, 0.066), exps=(0.55, 0.65), mat="Paint")
    # Flat back face to seat the glass in.
    back = center[0] - MIRROR_BACK
    housing.verts = [(max(v[0], back), v[1], v[2]) for v in housing.verts]
    m.extend(housing.welded(1e-5))
    m.extend(box((MIRROR_X, belt_y + 0.045, belt_z + 0.048), (0.06, 0.12, 0.022), "TrimBlack"))
    return m


def _tube(x0, x1, y, z, ry, rz, wall, segments=28):
    """Open exhaust tip pointing backward from x1 to x0."""
    angles = np.linspace(0, 2 * np.pi, segments, endpoint=False)

    def ring(x, s):
        return [(x, y + ry * s * np.cos(a), z + rz * s * np.sin(a)) for a in angles]

    inner = 1 - wall
    m = Mesh()
    outer = ring(x1, 1) + ring(x0, 1) + ring(x0, (1 + inner) / 2) + ring(x0 + 0.004, inner)
    m.add(outer, grid_faces(4, segments, wrap_cols=True, flip=True), "Chrome")
    liner = ring(x0 + 0.004, inner) + ring(x1, inner * 0.9) + ring(x1, 0.02)
    m.add(liner, grid_faces(3, segments, wrap_cols=True, flip=True), "WellBlack")
    return m


def rear_hardware(body, grid):
    """Number plate (with frame) and twin exhaust tips, built for the whole car."""
    rear = grid.end_rings("rear")

    def surface_x(y, z):
        """Rearmost shell x near (y, z)."""
        pts = grid.points[rear].reshape(-1, 3)
        d = (pts[:, 1] - abs(y)) ** 2 + (pts[:, 2] - z) ** 2
        return float(pts[np.argsort(d)[:6], 0].min())

    m = Mesh()
    z = 0.665
    x = min(surface_x(y, zz) for y in (0, 0.1, 0.19) for zz in (z - 0.06, z, z + 0.06))
    m.extend(box((x - 0.004, 0, z), (0.014, 0.40, 0.135), "TrimBlack"))
    m.extend(box((x - 0.013, 0, z), (0.006, 0.372, 0.108), "Plate"))
    plate_anchor = (x - 0.0165, 0.0, z)
    tips = []
    for side in (-1, 1):
        y, tz = side * 0.52, 0.355
        sx = surface_x(y, tz)
        m.extend(_tube(sx - 0.030, sx + 0.09, y, tz, 0.078, 0.047, 0.16))
        tips.append((sx - 0.030, y, tz))
    return m, plate_anchor, tips
