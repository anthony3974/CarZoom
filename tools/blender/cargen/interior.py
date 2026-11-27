"""Hero-only cockpit: inner shell, dashboard, steering wheel, seats, screens and mirror glass.

Lighting is baked into vertex colours: red channel = ambient light (0..1), green channel =
how much of the accent LED glow reaches the vertex. The look presets pick the accent colour.
"""
import numpy as np

from .mesh import Mesh, box, grid_faces, superellipsoid

# Longitudinal extent of the cabin trim, car x.
CABIN_REAR, CABIN_FRONT = -1.50, 1.00
EYE = np.array([-0.20, 0.37, 1.17])
WHEEL_HUB = np.array([0.30, 0.37, 0.778])
WHEEL_RADIUS, WHEEL_TILT = 0.175, np.radians(20)
CLUSTER = {"center": np.array([0.492, 0.37, 0.808]), "size": (0.270, 0.102), "tilt": np.radians(14)}
CENTER_SCREEN = {"center": np.array([0.488, 0.015, 0.835]), "size": (0.25, 0.13), "tilt": np.radians(12)}
REAR_MIRROR = {"center": np.array([0.285, 0.02, 1.268]), "size": (0.235, 0.068), "yaw": np.radians(-28),
               "pitch": np.radians(-6)}


def _quad(center, size, normal, name_mat):
    """Flat rectangle facing `normal`, with UV (0,0) at the viewer's lower left."""
    n = np.asarray(normal, float) / np.linalg.norm(normal)
    right = np.cross(-n, np.array([0.0, 0.0, 1.0]))
    right /= np.linalg.norm(right)
    up = np.cross(right, -n)
    w, h = size[0] / 2, size[1] / 2
    corners = [center - right * w - up * h, center + right * w - up * h,
               center + right * w + up * h, center - right * w + up * h]
    mesh = Mesh().add(corners, [(0, 1, 2, 3)], name_mat)
    mesh.uvs = [(0, 0), (1, 0), (1, 1), (0, 1)]
    # Wind so the face normal is n.
    p = np.array(mesh.verts)
    if np.dot(np.cross(p[1] - p[0], p[2] - p[0]), n) < 0:
        mesh.faces = [(0, 3, 2, 1)]
    return mesh


def _tilted_normal(tilt):
    """Normal of a screen facing the driver (rearward), tipped upward."""
    return np.array([-np.cos(tilt), 0.0, np.sin(tilt)])


def inner_shell(body, grid):
    """Roof, pillars and door trim: the body surface pushed inward, facing into the cabin,
    with reveals closing the gap around every window opening."""
    points, rows, info = grid.points, grid.rows, grid.info
    ks = [k for k, i in enumerate(info) if i["zone"] == "body" and CABIN_REAR <= i["x"] <= CABIN_FRONT]
    n_j = len(rows)

    def face_material(k, j):
        seg, f1 = rows[j + 1]
        f0 = rows[j][1] if rows[j][0] == seg else 0.0
        a, b = info[k], info[k + 1]
        return body.material(seg, (f0 + f1) / 2, "body", (a["x"] + b["x"]) / 2, 0.0)

    first = next(j for j, (seg, f) in enumerate(rows) if seg == "S1" and f >= 0.12)
    inner = points.copy()
    for j, (seg, f) in enumerate(rows):
        depth = {"S1": 0.085, "S2": 0.080, "S3": 0.055, "S4": 0.040, "S5": 0.040}.get(seg, 0.0)
        inner[:, j] = points[:, j] - grid.normals[:, j] * depth
        inner[:, j, 1] = np.maximum(inner[:, j, 1], 0.0)
    inner[:, -1, 1] = 0.0

    verts, index = [], {}

    def vert(key, p):
        if key not in index:
            index[key] = len(verts)
            verts.append(p)
        return index[key]

    solid = {(k, j) for k in ks[:-1] for j in range(first, n_j - 1)
             if face_material(k, j) != "Glass" and not (rows[j + 1][0] == "S5" and info[k]["x"] > 0.88)}
    openings = {(k, j) for k in ks[:-1] for j in range(first, n_j - 1) if face_material(k, j) == "Glass"}
    faces, mats = [], []
    for k, j in sorted(solid):
        corners = [(k, j), (k + 1, j), (k + 1, j + 1), (k, j + 1)]
        # Reversed relative to the exterior so the face looks into the cabin.
        faces.append(tuple(vert(("i", a, b), inner[a, b]) for a, b in corners))
        seg = rows[j + 1][0]
        mats.append("Headliner" if seg in ("S4", "S5") else "DoorTrim")
        for neighbour, edge in (((k - 1, j), ((k, j), (k, j + 1))), ((k + 1, j), ((k + 1, j), (k + 1, j + 1))),
                                ((k, j - 1), ((k, j), (k + 1, j))), ((k, j + 1), ((k, j + 1), (k + 1, j + 1)))):
            if neighbour not in openings:
                continue
            (a, b), (c, d) = edge
            quad = [vert(("i", a, b), inner[a, b]), vert(("i", c, d), inner[c, d]),
                    vert(("o", c, d), points[c, d]), vert(("o", a, b), points[a, b])]
            p = np.array([verts[q] for q in quad])
            normal = np.cross(p[2] - p[0], p[3] - p[1])
            nk, nj = neighbour
            toward = points[nk:nk + 2, nj:nj + 2].reshape(-1, 3).mean(axis=0) - p.mean(axis=0)
            if np.dot(normal, toward) < 0:
                quad.reverse()
            faces.append(tuple(quad))
            mats.append("InteriorTrim")
    return Mesh().add(verts, faces, mats)


def _loft(profile, ys, shape, mat, flip=True):
    """Extrude an (x, z) profile across the cabin; shape(y, i, x, z) may bend it."""
    verts = []
    for y in ys:
        for i, (x, z) in enumerate(profile):
            nx, nz = shape(y, i, x, z)
            verts.append((nx, y, nz))
    return Mesh().add(verts, grid_faces(len(ys), len(profile), flip=flip), mat)


def dashboard(body):
    m = Mesh()
    # From the windshield base back over the top, round the lip, down the face and under.
    profile = [(0.99, 0.925), (0.86, 0.935), (0.70, 0.930), (0.575, 0.918), (0.530, 0.906), (0.505, 0.885),
               (0.502, 0.855), (0.520, 0.780), (0.510, 0.745), (0.530, 0.700), (0.600, 0.640), (0.780, 0.610),
               (0.98, 0.600)]
    ys = np.linspace(-0.785, 0.785, 65)

    def shape(y, i, x, z):
        # Instrument hood over the cluster and a recess for the screen face.
        hood = np.exp(-(((y - 0.37) / 0.175) ** 6))
        if 2 <= i <= 5:
            x -= 0.035 * hood
            z += 0.040 * hood * (1 if i < 5 else 0.7)
        if 6 <= i <= 7:
            x += 0.022 * hood
        belt = body.keypoints(0.80)["T"]
        edge = max(abs(y) - 0.55, 0) / 0.2
        if i <= 5:
            z -= 0.030 * edge * edge
        return x, min(z, belt[1] + 0.045)

    top_rows = 6
    m.extend(_loft(profile[:top_rows], ys, lambda y, i, x, z: shape(y, i, x, z), "DashTop"))
    m.extend(_loft(profile[top_rows - 1:], ys, lambda y, i, x, z: shape(y, i + top_rows - 1, x, z), "InteriorTrim"))
    # Accent LED line along the dash face and a thin metal strip below it.
    for z, mat, thickness in ((0.762, "AccentLED", 0.006), (0.744, "Satin", 0.008)):
        for a, b in ((-0.71, -0.14), (0.17, 0.21), (0.56, 0.71)):
            m.extend(box((0.503, (a + b) / 2, z), (0.008, b - a, thickness), mat))
    # Centre vents.
    for y in (-0.12, -0.28, 0.165):
        for dz in (-0.014, 0.0, 0.014):
            m.extend(box((0.505, y, 0.872 + dz), (0.008, 0.095, 0.005), "Satin"))
    for key in (CLUSTER, CENTER_SCREEN):
        c, (w, h), n = key["center"], key["size"], _tilted_normal(key["tilt"])
        back = c - n * 0.006
        frame = _quad(back, (w + 0.018, h + 0.018), n, "InteriorGloss")
        frame.uvs = None
        m.extend(frame)
    return m


def console_and_seats(body):
    m = Mesh()
    m.extend(box((0.16, 0.0, 0.44), (0.80, 0.26, 0.28), "InteriorTrim"))
    m.extend(box((0.13, 0.0, 0.587), (0.62, 0.20, 0.014), "InteriorGloss"))
    m.extend(box((0.50, 0.0, 0.62), (0.20, 0.24, 0.12), "InteriorTrim"))
    m.extend(superellipsoid((0.24, 0.0, 0.655), (0.040, 0.030, 0.050), exps=(0.6, 0.8), mat="Leather"))
    for y in (-0.137, 0.137):
        m.extend(box((0.10, y, 0.590), (0.62, 0.006, 0.006), "AccentLED"))
    for side in (-1, 1):
        y = side * 0.38
        m.extend(superellipsoid((-0.30, y, 0.42), (0.26, 0.24, 0.09), exps=(0.4, 0.5), mat="Leather"))
        m.extend(superellipsoid((-0.56, y, 0.70), (0.10, 0.23, 0.30), exps=(0.5, 0.5), mat="Leather"))
        m.extend(superellipsoid((-0.62, y, 1.07), (0.06, 0.12, 0.09), exps=(0.6, 0.6), mat="Leather"))
        # Door armrest, handle and accent line.
        k = body.keypoints(0.10)
        door = k["M"][0] - 0.115
        m.extend(box((0.02, side * (door - 0.02), 0.68), (0.80, 0.085, 0.055), "Leather"))
        m.extend(box((0.22, side * (door - 0.055), 0.725), (0.14, 0.018, 0.022), "Satin"))
        m.extend(box((0.08, side * (door - 0.045), 0.800), (1.05, 0.006, 0.007), "AccentLED"))
    # Floor, rear bulkhead and parcel shelf.
    m.extend(box((-0.22, 0.0, 0.24), (2.50, 1.66, 0.02), "Carpet"))
    m.extend(box((1.00, 0.0, 0.50), (0.04, 1.60, 0.56), "Carpet"))
    for side in (-1, 1):
        m.extend(box((0.0, side * 0.805, 0.30), (2.0, 0.02, 0.14), "Carpet"))
    m.extend(box((-1.01, 0.0, 0.60), (0.08, 1.45, 0.74), "Carpet"))
    shelf_z = body.keypoints(-1.40)["T"][1] - 0.065
    m.extend(box((-1.26, 0.0, shelf_z), (0.50, 1.28, 0.02), "Carpet"))
    return m


def steering_wheel(density=1.0):
    """Built around its hub, in a frame whose x axis is the steering column (pointing forward-down)."""
    around, across = (64, 14) if density >= 1 else (36, 8)
    m = Mesh()
    verts = []
    for i in range(around):
        a = 2 * np.pi * i / around
        radius = WHEEL_RADIUS
        bottom = np.cos(a - np.pi)
        if bottom > 0.80:            # flat bottom
            radius *= 0.80 / bottom * 0.12 + 0.88
        tube = 0.0175 + 0.0025 * max(abs(np.sin(a)) - 0.8, 0) / 0.2
        radial = np.array([0.0, np.sin(a), np.cos(a)])
        for j in range(across):
            b = 2 * np.pi * j / across
            verts.append(radial * (radius + tube * np.cos(b)) + np.array([tube * np.sin(b), 0, 0]))
    faces = []
    for i in range(around):
        n = (i + 1) % around
        for j in range(across):
            k = (j + 1) % across
            faces.append((i * across + j, i * across + k, n * across + k, n * across + j))
    m.add(verts, faces, "Leather")
    # Hub pad and three spokes.
    m.extend(superellipsoid((0.004, 0.0, -0.004), (0.026, 0.072, 0.052), exps=(0.5, 0.6), mat="InteriorTrim"))
    for sy in (-1, 1):
        m.extend(box((0.012, sy * 0.115, -0.004), (0.014, 0.105, 0.032), "InteriorTrim"))
        m.extend(box((0.001, sy * 0.110, 0.004), (0.010, 0.050, 0.012), "Satin"))
    m.extend(box((0.012, 0.0, -0.105), (0.014, 0.040, 0.100), "Satin"))
    m.extend(box((0.075, 0.0, -0.012), (0.13, 0.065, 0.06), "InteriorTrim"))
    c, s = np.cos(WHEEL_TILT), np.sin(WHEEL_TILT)
    # Tip the column nose-down: local +x -> (cos, 0, -sin).
    rotate = np.array([[c, 0, s], [0, 1, 0], [-s, 0, c]])
    return m.transformed(rotate, offset=WHEEL_HUB)


def rear_mirror():
    """Housing and glass of the mirror on the windshield, angled toward the driver."""
    c, (w, h) = REAR_MIRROR["center"], REAR_MIRROR["size"]
    to_eye = EYE - c
    n = to_eye / np.linalg.norm(to_eye)
    glass = _quad(c + n * 0.020, (w, h), n, "MirrorGlass")
    right = np.cross(-n, [0, 0, 1.0])
    right /= np.linalg.norm(right)
    up = np.cross(right, -n)
    frame = Mesh()
    local = superellipsoid((0, 0, 0), (0.019, w / 2 + 0.012, h / 2 + 0.012), exps=(0.35, 0.35), mat="InteriorTrim")
    basis = np.stack([n, -right, up], axis=1)
    frame.extend(local.transformed(basis, offset=c))
    frame.extend(box((c[0] + 0.03, c[1], c[2] + h / 2 + 0.028), (0.025, 0.022, 0.07), "InteriorTrim"))
    return frame, glass


def screens():
    out = {}
    for name, key, mat in (("Screen_Cluster", CLUSTER, "ClusterScreen"),
                           ("Screen_Center", CENTER_SCREEN, "CenterScreen")):
        out[name] = _quad(key["center"], key["size"], _tilted_normal(key["tilt"]), mat)
    return out


def _glow_sources():
    """Sample points along the accent LED lines, used to bake their spill."""
    pts = []
    for y in np.linspace(-0.71, 0.71, 40):
        if not -0.13 < y < 0.17 and not 0.22 < y < 0.55:
            pts.append((0.50, y, 0.762))
    for x in np.linspace(-0.45, 0.60, 24):
        pts += [(x, 0.74, 0.80), (x, -0.74, 0.80)]
    for x in np.linspace(-0.2, 0.4, 14):
        pts += [(x, 0.137, 0.59), (x, -0.137, 0.59)]
    return np.array(pts)


def bake_light(mesh):
    """Vertex colours: ambient from the windows (brighter high and near the glass) and accent spill."""
    v = np.asarray(mesh.verts, float)
    height = np.clip((v[:, 2] - 0.30) / 0.75, 0, 1)
    toward_glass = np.clip((v[:, 0] + 0.2) / 1.1, 0, 1)
    ambient = np.clip(0.20 + 0.55 * height + 0.30 * toward_glass * height, 0, 1)
    sources = _glow_sources()
    distance = np.array([np.sqrt(((sources - p) ** 2).sum(axis=1).min()) for p in v])
    glow = np.exp(-(distance / 0.085) ** 1.4)
    mesh.colors = [(float(a), float(g), 0.0, 1.0) for a, g in zip(ambient, glow)]
    return mesh
