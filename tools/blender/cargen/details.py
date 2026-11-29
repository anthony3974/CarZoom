"""Parts that sit on the shell: lamp light strips, panel gaps, handles, mirrors, plate, exhausts.
Where they go is set by the "details" block of the parameter file."""
import numpy as np

from .mesh import Mesh, box, grid_faces, superellipsoid


def _patch(grid, ks, js, mat, lift):
    """Strip laid on the surface. ks and js are fractional grid indices."""
    verts = [grid.sample(k, j, lift) for k in ks for j in js]
    return Mesh().add(verts, grid_faces(len(ks), len(js)), mat)


def _along(grid, k0, k1, rows, mat, lift, step, samples):
    """Band between two (segment, fraction) rows running along stations k0..k1."""
    ks = np.linspace(k0, k1, max(int((k1 - k0) / step) + 1, 2))
    js = np.linspace(grid.row(*rows[0]), grid.row(*rows[1]), samples)
    return _patch(grid, ks, js, mat, lift)


def _across(grid, x, seg_span, width, mat, lift=0.0016):
    """Thin line at constant x from one (segment, fraction) to another."""
    (s0, f0), (s1, f1) = seg_span
    js = np.linspace(grid.row(s0, f0), grid.row(s1, f1), 40)
    verts = []
    for xx in (x - width / 2, x + width / 2):
        verts += [grid.sample(grid.k_at_x(xx, j), j, lift) for j in js]
    return Mesh().add(verts, grid_faces(2, len(js)), mat)


def _station(grid, spec):
    """Fractional station index. {"k": n} is taken as it is; {"x": ..} is found along the row
    "at"; {"end": .., "t": ..} or {"end": .., "ring": n} picks a ring of an end cap."""
    if "k" in spec:
        return spec["k"]
    if "x" in spec:
        at = spec.get("at", ["S3", 0.2])
        return grid.k_at_x(spec["x"], grid.row(*at)) + spec.get("offset", 0)
    rings = grid.end_rings(spec["end"])    # rear: centre to body; front: body to centre
    if "ring" in spec:
        return rings[spec["ring"]]
    return min(rings, key=lambda k: abs(grid.info[k]["t"] - spec["t"]))


def _bands(grid, bands, lift):
    m = Mesh()
    for band in bands:
        m.extend(_along(grid, _station(grid, band["from"]), _station(grid, band["to"]), band["rows"], band["mat"],
                        lift, band.get("step", 0.5), band.get("samples", 3)))
    return m


def half_details(grid, spec):
    """Left-side surface details. The caller mirrors them to the right side."""
    m = _bands(grid, spec["lamps"], 0.0025)
    # Door shut lines, then boot and hood shut lines.
    for x in spec["door_lines"]:
        m.extend(_across(grid, x, (("S1", 0.14), ("S3", 1.0)), 0.005, "PanelGap"))
    m.extend(_bands(grid, spec["panel_lines"], 0.0016))
    # Flush door handles.
    for x in spec["handles"]:
        ks = [grid.k_at_x(x + d, grid.row("S3", 0.4)) for d in np.linspace(-0.075, 0.075, 8)]
        js = np.linspace(grid.row("S3", 0.30), grid.row("S3", 0.52), 4)
        m.extend(_patch(grid, ks, js, "Chrome", 0.006))
    return m


MIRROR_BACK = 0.044   # distance from the housing centre to its flat rear face


def mirror_center(body):
    """Centre of the left door mirror housing."""
    x = body.p["details"]["mirror_x"]
    belt_y, belt_z = body.keypoints(x)["T"]
    return np.array([x - 0.02, belt_y + 0.132, belt_z + 0.046])


def mirror(body):
    """Left door mirror housing and stalk. The glass is a separate object per side."""
    x = body.p["details"]["mirror_x"]
    belt_y, belt_z = body.keypoints(x)["T"]
    m = Mesh()
    center = mirror_center(body)
    housing = superellipsoid(tuple(center), (0.070, 0.118, 0.066), exps=(0.55, 0.65), mat="Paint")
    # Flat back face to seat the glass in.
    back = center[0] - MIRROR_BACK
    housing.verts = [(max(v[0], back), v[1], v[2]) for v in housing.verts]
    m.extend(housing.welded(1e-5))
    m.extend(box((x, belt_y + 0.045, belt_z + 0.048), (0.06, 0.12, 0.022), "TrimBlack"))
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

    spec = body.p["details"]
    m = Mesh()
    z = spec["plate_z"]
    x = min(surface_x(y, zz) for y in (0, 0.1, 0.19) for zz in (z - 0.06, z, z + 0.06))
    m.extend(box((x - 0.004, 0, z), (0.014, 0.40, 0.135), "TrimBlack"))
    m.extend(box((x - 0.013, 0, z), (0.006, 0.372, 0.108), "Plate"))
    plate_anchor = (x - 0.0165, 0.0, z)
    tips = []
    for y, tz, ry, rz in spec["exhausts"]:
        sx = surface_x(y, tz)
        m.extend(_tube(sx - 0.030, sx + 0.09, y, tz, ry, rz, 0.16))
        tips.append((sx - 0.030, y, tz))
    return m, plate_anchor, tips
