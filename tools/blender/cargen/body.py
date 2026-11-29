"""Body shell: a single (stations x section rows) grid lofted from the parameter profiles.

Section rows run from the underside centre line, out to the sill, up the side and over to
the roof centre line. Windows, lamps and trim are regions of that grid, so their edges
follow grid lines. Wheel arches and wheel wells are part of the same topology.
"""
import numpy as np

from .curves import Profile, smooth_max, smoothstep
from .mesh import Mesh

# Section segments in order, with the sample fractions each one uses.
SEGMENTS = [
    ("U0", [0, .5, 1]),
    ("U1", [0, .5, 1]),
    ("U2", [0, .5, 1]),
    ("S1", [0, .06, .12, .20, .30, .41, .52, .64, .76, .88, 1]),
    ("S2", [0, .06, .12, .185, .25, .38, .52, .65, .76, .88, 1]),
    ("S3", [0, .18, .35, .52, .70, .85, 1]),
    ("S4", [0, .03, .06, .10, .19, .30, .42, .54, .66, .77, .88, .93, .965, 1]),
    ("S5", [0, .02, .045, .07, .115, .18, .26, .36, .48, .62, .76, .88, 1]),
]
# Fractions that region boundaries sit on. Lower LODs must keep them.
KEEP = {"U0": {0, 1}, "U1": {0, 1}, "U2": {0, 1}, "S1": {0, .12, .52, .76, 1}, "S2": {0, .65, 1},
        "S3": {0, .35, .52, .70, 1}, "S4": {0, .06, .10, .88, .93, 1}, "S5": {0, .07, 1}}
# Row boundaries that are intentional hard edges: (segment, fraction).
CREASE_ROWS = [("U0", 1), ("U1", 1), ("U2", 1), ("S3", 1)]


def _unit(v):
    length = np.linalg.norm(v)
    return v / length if length > 1e-9 else np.array([0.0, 1.0])


def _bezier(p0, p1, p2, p3, t):
    u = 1 - t
    return u * u * u * p0 + 3 * u * u * t * p1 + 3 * u * t * t * p2 + t * t * t * p3


def _turned(v, degrees):
    """Unit vector rotated anticlockwise, i.e. further toward 'flat and inward'."""
    a = np.radians(degrees)
    return np.array([v[0] * np.cos(a) - v[1] * np.sin(a), v[0] * np.sin(a) + v[1] * np.cos(a)])


def _arc(p0, d0, h0, p3, d3, h3):
    """Bezier from p0 to p3 with end directions d0, d3. Handles are fractions of the distance
    to where the two tangent lines meet, which cannot produce an inflection."""
    chord = p3 - p0
    cross = d0[0] * d3[1] - d0[1] * d3[0]
    if abs(cross) > 1e-4:
        a = (chord[0] * d3[1] - chord[1] * d3[0]) / cross
        b = (d0[0] * chord[1] - d0[1] * chord[0]) / cross
        if a > 0 and b > 0:
            return p0, p0 + d0 * a * h0, p3 - d3 * b * h3, p3
    length = np.linalg.norm(chord)
    return p0, p0 + d0 * length / 3, p3 - d3 * length / 3, p3


class Body:
    def __init__(self, params):
        self.p = params
        self.prof = {name: Profile(ctrl) for name, ctrl in params["profiles"].items()}
        self.axles = (params["axles"]["rear_x"], params["axles"]["front_x"])
        ends = params["ends"]
        length = params["dimensions"]["length"]
        self.x_rear = -length / 2 + ends["rear"]["fillet"] + ends["rear"]["bulge"]
        self.x_front = length / 2 - ends["front"]["fillet"] - ends["front"]["bulge"]
        self.face_offset = {k: Profile(ends[k]["face_offset"]) for k in ("rear", "front")}
        self._cache = {}

    # ---- cross section -------------------------------------------------------------
    def arch_height(self, x, base):
        arch = self.p["arch"]
        z = base
        for xc in self.axles:
            d = abs(x - xc) / arch["half_length"]
            if d < 1:
                e = arch["exponent"]
                z = base + (arch["top_z"] - base) * (1 - d ** e) ** (1 / e)
        return z

    def keypoints(self, x):
        k = self._cache.get(x)
        if k is not None:
            return k
        pr = self.prof
        base = pr["bot_z"](x)
        arch = self.arch_height(x, base)
        # Widen the sill toward the wheels well before the arch starts.
        reach = self.p["arch"]["half_length"]
        w = max(smoothstep((reach + 0.24 - abs(x - xc)) / 0.30) for xc in self.axles)
        max_y = pr["max_y"](x)
        over = max(smoothstep((reach + 0.34 - abs(x - xc)) / 0.50) for xc in self.axles)
        max_z = pr["max_z"](x)
        max_z += max(self.p["arch"]["top_z"] + 0.040 - max_z, 0.0) * over
        belt_z = pr["belt_z"](x)
        sh_z = smooth_max(belt_z - self.p["shoulder_drop"], max_z + 0.035, 0.03)
        belt_z = smooth_max(belt_z, sh_z + 0.055, 0.02)
        re_z = max(pr["re_z"](x), belt_z + 0.016)
        top_z = max(pr["top_z"](x), re_z + 0.014)
        bot_y = pr["bot_y"](x) * (1 - w) + (max_y - 0.006) * w
        sill = np.array([bot_y, base])
        mid = np.array([max_y, max_z])
        lower = self._lower_side(sill, mid)
        t0 = 0.0
        if arch > base + 1e-6:
            lo, hi = 0.0, 1.0
            for _ in range(40):
                t0 = (lo + hi) / 2
                lo, hi = (t0, hi) if _bezier(*lower, t0)[1] < arch else (lo, t0)
        edge = _bezier(*lower, t0)
        k = {
            "base": base,
            "yin": min(self.p["arch"]["well_inner_y"], edge[0] - 0.05),
            "lower": lower,
            "t0": t0,
            "B": edge,
            "M": mid,
            "H": np.array([pr["sh_y"](x), sh_z]),
            "T": np.array([pr["belt_y"](x), belt_z]),
            "R": np.array([pr["re_y"](x), re_z]),
            "C": np.array([0.0, top_z]),
        }
        self._cache[x] = k
        return k

    @staticmethod
    def _lower_side(sill, mid):
        """Bezier control points of the side between the sill and the widest point."""
        tangent = _unit(np.array([max(mid[0] - sill[0], 0.0) + 0.004, 0.45 * (mid[1] - sill[1])]))
        chord = np.linalg.norm(mid - sill)
        return sill, sill + tangent * chord * 0.40, mid - np.array([0.0, 1.0]) * chord * 0.45, mid

    def section(self, x, seg, f):
        """(y, z) of the surface at station x, segment seg, fraction f."""
        k = self.keypoints(x)
        B, M, H, T, R, C = (k[n] for n in "BMHTRC")
        if seg == "U0":
            return np.array([k["yin"] * f, k["base"]])
        if seg == "U1":
            return np.array([k["yin"], k["base"] + (B[1] - k["base"]) * f])
        if seg == "U2":
            return np.array([k["yin"] + (B[0] - k["yin"]) * f, B[1]])

        t_m = np.array([0.0, 1.0])
        t_h = _unit(_unit(H - M) + _unit(T - H))
        t_tin = _turned(_unit(T - H), 14)
        t_tout = _turned(_unit(R - T), -12)
        t_r = _unit(_unit(R - T) + _unit(C - R))
        t_c = np.array([-1.0, 0.0])
        spec = {
            "S2": (M, t_m, 0.62, H, t_h, 0.62),
            "S3": (H, t_h, 0.60, T, t_tin, 0.60),
            "S4": (T, t_tout, 0.60, R, t_r, 0.70),
            "S5": (R, t_r, 0.74, C, t_c, 0.75),
        }
        if seg == "S1":
            y, z = _bezier(*k["lower"], k["t0"] + (1 - k["t0"]) * f)
        else:
            y, z = _bezier(*_arc(*spec[seg]), f)
        flare = self.p["arch"]["flare"]
        if seg in ("S1", "S2", "S3") and flare:
            y += flare * self._flare_weight(x, z)
        return np.array([y, z])

    def _flare_weight(self, x, z):
        arch = self.p["arch"]
        base = self.prof["bot_z"](x)
        e = arch["exponent"]
        total = 0.0
        for xc in self.axles:
            u = abs(x - xc) / arch["half_length"]
            v = max(z - base, 0) / (arch["top_z"] - base)
            if u < 1.6 and v < 1.6:
                rho = (u ** e + v ** e) ** (1 / e)
                total += np.exp(-((rho - 1.08) / 0.13) ** 2)
        return total

    # ---- sampling -------------------------------------------------------------------
    def rows(self, density):
        rows = []
        for index, (seg, fracs) in enumerate(SEGMENTS):
            keep = KEEP[seg]
            # A tall segment may ask for extra rows, so that its facets stay as small as elsewhere.
            parts = self.p.get("refine", {}).get(seg, 1)
            if parts > 1:
                fracs = [a + (b - a) * i / parts for a, b in zip(fracs, fracs[1:]) for i in range(parts)] + [1]
            if density < 1:
                step = max(int(round(1 / density)), 2)
                inner = [f for i, f in enumerate(fracs) if f not in keep and i % step == 0]
                fracs = sorted(set(inner) | keep)
            for i, f in enumerate(fracs):
                if i == 0 and index > 0:
                    continue
                rows.append((seg, f))
        return rows

    def stations(self, density):
        g = self.p["glass"]
        must = [self.x_rear, self.x_front,
                g["side"]["x_rear"], g["side"]["x_front"], *(x for pillar in g["side"]["pillars"] for x in pillar),
                g["windshield"]["x_rear"] - 0.03, g["windshield"]["x_rear"],
                g["windshield"]["x_front"], g["windshield"]["x_front"] + 0.03, g["windshield"]["x_front"] + 0.09]
        # A tail that carries its window in the end face has no rear window in the roof.
        if "rear_window" in g:
            must += [g["rear_window"]["x_rear"] - 0.03, g["rear_window"]["x_rear"],
                     g["rear_window"]["x_front"], g["rear_window"]["x_front"] + 0.03]
        must += [self.p["zones"]["rear_x"], self.p["zones"]["front_x"]]
        optional = []
        arch = self.p["arch"]
        count = max(int(round(32 * density)), 12)
        for xc in self.axles:
            optional += list(xc + arch["half_length"] * np.cos(np.linspace(0, np.pi, count)))
            must += [xc - arch["half_length"], xc + arch["half_length"], xc]
            optional += [xc - arch["half_length"] - 0.012, xc + arch["half_length"] + 0.012]
        spacing = 0.035 / density
        optional += list(np.arange(self.x_rear, self.x_front, spacing))
        chosen = []
        for x in must:
            if self.x_rear <= x <= self.x_front and all(abs(x - c) > 0.004 for c in chosen):
                chosen.append(x)
        for x in optional:
            near = 0.0035 if any(abs(abs(x - a) - arch["half_length"]) < 0.06 for a in self.axles) else 0.018 / density
            if self.x_rear < x < self.x_front and all(abs(x - c) > near for c in chosen):
                chosen.append(x)
        return sorted(float(x) for x in chosen)

    def _warp(self, x, seg, f):
        """Shear station positions so the C pillar edge slants without stair steps."""
        side = self.p["glass"]["side"]
        shift = {"S4": f, "S5": 1 - f}.get(seg)
        if shift is None:
            return x
        u = (x - side["x_rear"]) / 0.45
        if abs(u) >= 1:
            return x
        return x + side["c_pillar_slant"] * shift * (1 - u * u) ** 2

    def grid(self, density=1.0):
        """Return (points[k, j, 3], rows, station info) for the left half of the body."""
        rows = self.rows(density)
        xs = self.stations(density)
        body = np.array([[(self._warp(x, seg, f), *self.section(self._warp(x, seg, f), seg, f))
                          for seg, f in rows] for x in xs])
        rear, rear_info = self._end("rear", rows, density)
        front, front_info = self._end("front", rows, density)
        points = np.concatenate([rear[::-1], body, front])
        info = rear_info[::-1] + [{"zone": "body", "x": x, "t": 0.0} for x in xs] + front_info
        return points, rows, info

    def _end(self, which, rows, density):
        """Rounded corner rings then rings closing the end face, ordered outward from the body."""
        cfg = self.p["ends"][which]
        sign = -1.0 if which == "rear" else 1.0
        x0 = self.x_rear if which == "rear" else self.x_front
        base = np.array([self.section(x0, seg, f) for seg, f in rows])
        y, z = base[:, 0], base[:, 1]
        y_max, z_mid, z_half = y.max(), (z.min() + z.max()) / 2, (z.max() - z.min()) / 2
        offset = self.face_offset[which]
        r, rv = cfg["fillet"], cfg["fillet_z"]
        h = 0.01
        slope = (base - np.array([self.section(x0 - sign * h, seg, f) for seg, f in rows])) / h
        # Underside rows have no meaningful slope; arches never reach the ends.
        slope = np.clip(slope, -1.0, 1.0)
        rings, info = [], []
        fillet_steps = max(int(round((16 if which == "rear" else 26) * density)), 4)
        for i in range(1, fillet_steps + 1):
            theta = np.pi / 2 * i / fillet_steps
            turn, s = 1 - np.cos(theta), np.sin(theta)
            run = r * s * (1 - 0.5 * s)
            ry = (y + slope[:, 0] * run) * (1 - r * turn / y_max)
            rz = z_mid + (z + slope[:, 1] * run - z_mid) * (1 - rv * turn / z_half)
            crown = cfg["bulge"] * np.clip(1 - (ry / y_max) ** 2, 0, 1)
            rx = np.array([x0 + sign * (r * s + (c - offset(h)) * s * s) for h, c in zip(rz, crown)])
            rings.append(np.stack([rx, ry, rz], axis=1))
            info.append({"zone": which, "x": x0, "t": 0.0})
        qy, qz = rings[-1][:, 1].copy(), rings[-1][:, 2].copy()
        step = np.hypot(np.diff(qy), np.diff(qz))
        arc = np.concatenate([[0], np.cumsum(step)]) / step.sum()
        z_line = self._centre_heights(rows, qz, step)
        cap_steps = max(int(round(14 * density)), 5)
        for i in range(1, cap_steps + 1):
            t = i / cap_steps
            ry = qy * (1 - t)
            rz = qz * (1 - t) + z_line * t
            crown = cfg["bulge"] * np.clip(1 - (ry / y_max) ** 2, 0, 1)
            rx = np.array([x0 + sign * (r + c - offset(h)) for h, c in zip(rz, crown)])
            rings.append(np.stack([rx, ry, rz], axis=1))
            info.append({"zone": which, "x": x0, "t": t})
        return np.array(rings), info

    @staticmethod
    def _centre_heights(rows, z, step):
        """Height on the centre line that each end-cap row converges to.

        Rows stay near their own height, so lamp edges stay level. The first and last rows also
        move (up from the underside, down from the deck) so the corners of the cap do not
        collapse into slivers, and a minimum rise per row prevents folds on flat stretches."""
        widest = max(j for j, (seg, _) in enumerate(rows) if seg == "S1")
        rise = np.maximum(np.diff(z), 0.11 * step)
        out = z.copy()
        level = next(j for j, row in enumerate(rows) if row == ("S3", .52))
        spans = ((0, widest, z[0] + 0.055, z[widest]), (widest, level, z[widest], z[level]),
                 (level, len(z) - 1, z[level], z[-1] - 0.022))
        for a, b, low, high in spans:
            part = rise[a:b]
            out[a:b + 1] = low + (high - low) * np.concatenate([[0], np.cumsum(part)]) / part.sum()
        return out

    # ---- materials -------------------------------------------------------------------
    def material(self, seg, f, zone, x, t):
        """Material of the face centred at row fraction f, station x, end-cap fraction t."""
        g = self.p["glass"]
        if seg[0] == "U":
            return "WellBlack"
        for end, beyond in (("rear", x < self.p["zones"]["rear_x"]), ("front", x > self.p["zones"]["front_x"])):
            if zone == end or (zone == "body" and beyond):
                for region in self.p["end_regions"][end]:
                    if self._covers(region, seg, f, zone == end, t):
                        return region["material"]
        if seg == "S1" and f < 0.12:
            return "TrimBlack"
        if seg == "S4" and zone == "body":
            side = g["side"]
            if side["x_rear"] < x < side["x_front"]:
                if any(a < x < b for a, b in side["pillars"]) and 0.06 < f < 0.93:
                    return "TrimBlack"
                if 0.10 < f < 0.88:
                    return "Glass"
                if 0.06 < f < 0.93:
                    return "TrimBlack"
        if seg == "S5" and zone == "body":
            for key in (k for k in ("windshield", "rear_window") if k in g):
                a, b = g[key]["x_rear"], g[key]["x_front"]
                if a < x < b and f > 0.07:
                    return "Glass"
                if a - 0.03 < x < b + 0.03 and f > 0.07:
                    return "TrimBlack"
            if g["windshield"]["x_front"] < x < g["windshield"]["x_front"] + 0.09 and f > 0.07:
                return "TrimBlack"
        return "Paint"

    @staticmethod
    def _covers(region, seg, f, on_cap, t):
        """Whether an end region holds a face. "rows" gives the open range of fractions taken in
        each segment; "cap_only" leaves out the body stations next to the end; t runs from 0 at
        the corner to 1 on the centre line."""
        low, high = region["rows"].get(seg, (0, 0))
        return (low < f < high and (on_cap or not region.get("cap_only")) and
                t < region.get("t_max", 2) and t >= region.get("t_min", 0))

    def build(self, density=1.0):
        """Return (watertight shell Mesh, half grid) for one level of detail."""
        points, rows, info = self.grid(density)
        n_k, n_j = points.shape[:2]
        mats, faces = [], []
        for k in range(n_k - 1):
            a, b = info[k], info[k + 1]
            zone = a["zone"] if a["zone"] != "body" else b["zone"]
            x = (a["x"] + b["x"]) / 2
            t = (a["t"] + b["t"]) / 2
            for j in range(n_j - 1):
                seg, f1 = rows[j + 1]
                f0 = rows[j][1] if rows[j][0] == seg else 0.0
                i = k * n_j + j
                faces.append((i, i + 1, i + n_j + 1, i + n_j))
                mats.append(self.material(seg, (f0 + f1) / 2, zone, x, t))
        creases = []
        for j, row in enumerate(rows):
            if row in CREASE_ROWS:
                creases += [(k * n_j + j, (k + 1) * n_j + j) for k in range(n_k - 1)]
        half = Mesh().add(points.reshape(-1, 3), faces, mats, creases)
        shell = Mesh().extend(half).extend(half.mirrored_y()).welded()
        return shell, HalfGrid(points, rows, info)


class HalfGrid:
    """Left half of the shell, used to lay detail strips flush on the surface."""

    def __init__(self, points, rows, info):
        self.points, self.rows, self.info = points, rows, info
        dk = np.gradient(points, axis=0)
        dj = np.gradient(points, axis=1)
        n = np.cross(dj, dk)
        length = np.linalg.norm(n, axis=2, keepdims=True)
        self.normals = np.where(length > 1e-12, n / np.maximum(length, 1e-12), 0.0)
        self.normals[:, 0] = (0, 0, -1)

    def row(self, seg, f):
        """Fractional row index of (segment, fraction)."""
        indices = [j for j, (s, _) in enumerate(self.rows) if s == seg]
        lo = indices[0] - 1
        pos = [(lo, 0.0)] + [(j, self.rows[j][1]) for j in indices]
        return float(np.interp(f, [p[1] for p in pos], [p[0] for p in pos]))

    def end_rings(self, which):
        return [k for k, i in enumerate(self.info) if i["zone"] == which]

    def sample(self, k, j, lift=0.0):
        """Bilinear surface point at fractional (k, j), pushed out along the normal."""
        n_k, n_j = self.points.shape[:2]
        k0, j0 = min(int(k), n_k - 2), min(int(j), n_j - 2)
        fk, fj = k - k0, j - j0

        def lerp(a):
            return ((a[k0, j0] * (1 - fk) + a[k0 + 1, j0] * fk) * (1 - fj)
                    + (a[k0, j0 + 1] * (1 - fk) + a[k0 + 1, j0 + 1] * fk) * fj)

        normal = lerp(self.normals)
        length = np.linalg.norm(normal)
        return lerp(self.points) + (normal / length * lift if length > 1e-9 else 0)

    def k_at_x(self, x, j):
        """Fractional station index where body row j crosses x."""
        ks = [k for k, i in enumerate(self.info) if i["zone"] == "body"]
        j0 = min(int(j), self.points.shape[1] - 2)
        fj = j - j0
        xs = self.points[ks, j0, 0] * (1 - fj) + self.points[ks, j0 + 1, 0] * fj
        return float(np.interp(x, xs, ks))
