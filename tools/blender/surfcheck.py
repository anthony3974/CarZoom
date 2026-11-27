"""Surface and geometry checks for a generated car. Thresholds are frozen below.

blender -b --factory-startup --python-exit-code 1 -P surfcheck.py -- --selftest
blender -b --factory-startup --python-exit-code 1 -P surfcheck.py -- \
    --blend car.blend --params params/testcar.json --meta car.json --report report.json
"""
import argparse
import json
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
sys.dont_write_bytecode = True

import bpy  # noqa: E402
import numpy as np  # noqa: E402
from mathutils.kdtree import KDTree  # noqa: E402

from cargen.body import Body  # noqa: E402
from cargen.mesh import Mesh, grid_faces  # noqa: E402

MIN_FACE_AREA = 1e-9          # m^2
MAX_MIRROR_ERROR = 1e-4       # m
MAX_PAINT_ANGLE = 12.0        # degrees between neighbouring paint faces off declared creases
SECTION_SPACING = 0.100       # m between section cuts
SAMPLE_STEP = 0.030           # m arc length between curvature samples
TURN_DEADBAND = 1.5           # degrees per step ignored as flat
TURN_SPIKE = 5.0              # degrees of change in turning between steps (clean 2.7, dented 8.5)
FEATURE_MARGIN = 0.035        # m around a declared feature line
MAX_PROFILE_ERROR = 0.02      # fraction of car length
MAX_DIMENSION_ERROR = 0.01
MAX_PIVOT_ERROR = 0.001       # m
TRIANGLE_BUDGET = (150_000, 60_000, 60_000)


def face_normals(verts, faces):
    """Newell normals (not normalised) and areas."""
    out = np.zeros((len(faces), 3))
    for i, f in enumerate(faces):
        p = verts[list(f)]
        out[i] = np.cross(p, np.roll(p, -1, axis=0)).sum(axis=0) / 2
    return out, np.linalg.norm(out, axis=1)


def edge_table(faces):
    table = {}
    for i, f in enumerate(faces):
        for a, b in zip(f, f[1:] + f[:1]):
            table.setdefault((min(a, b), max(a, b)), []).append((i, a < b))
    return table


def check_topology(mesh):
    verts, faces = np.asarray(mesh.verts), [tuple(f) for f in mesh.faces]
    normals, areas = face_normals(verts, faces)
    table = edge_table(faces)
    open_edges = sum(1 for users in table.values() if len(users) != 2)
    flipped = sum(1 for users in table.values() if len(users) == 2 and users[0][1] == users[1][1])
    volume = sum(np.dot(verts[f[0]], np.cross(verts[f[i]], verts[f[i + 1]]))
                 for f in faces for i in range(1, len(f) - 1)) / 6
    kd = KDTree(len(verts))
    for i, v in enumerate(verts):
        kd.insert(v, i)
    kd.balance()
    mirror = max(kd.find((v[0], -v[1], v[2]))[2] for v in verts)
    ngons = sum(1 for f, m in zip(faces, mesh.mats) if m == "Paint" and len(f) > 4)

    unit = normals / np.maximum(areas[:, None], 1e-15)
    angles, bad = [], []
    for edge, users in table.items():
        if len(users) != 2 or frozenset(edge) in mesh.creases:
            continue
        a, b = users[0][0], users[1][0]
        if mesh.mats[a] != "Paint" or mesh.mats[b] != "Paint":
            continue
        angle = float(np.degrees(np.arccos(np.clip(unit[a] @ unit[b], -1, 1))))
        angles.append(angle)
        if angle > MAX_PAINT_ANGLE:
            bad.append((verts[edge[0]] + verts[edge[1]]) / 2)
    return {
        "non_manifold_edges": int(open_edges),
        "zero_area_faces": int((areas < MIN_FACE_AREA).sum()),
        "flipped_edges": int(flipped),
        "signed_volume_m3": float(volume),
        "paint_ngons": int(ngons),
        "mirror_error_m": float(mirror),
        "paint_max_angle_deg": max(angles, default=0.0),
        "paint_edges_over_angle": len(bad),
        "paint_edges_checked": len(angles),
        "worst_angle_locations": [[round(float(c), 3) for c in p] for p in bad[:12]],
    }


def section_chains(mesh, x_cut):
    """Polylines of paint faces cut by the plane x = x_cut, broken at creases."""
    verts = np.asarray(mesh.verts)
    x_cut = x_cut + 1.7e-6  # avoid cutting exactly through vertices
    segments = []
    for face, mat in zip(mesh.faces, mesh.mats):
        if mat != "Paint":
            continue
        hits = []
        for a, b in zip(face, face[1:] + face[:1]):
            pa, pb = verts[a], verts[b]
            if (pa[0] - x_cut) * (pb[0] - x_cut) < 0:
                t = (x_cut - pa[0]) / (pb[0] - pa[0])
                hits.append(((min(a, b), max(a, b)), pa + (pb - pa) * t))
        # Only the left half is cut: the halves are identical.
        if len(hits) == 2 and min(hits[0][1][1], hits[1][1][1]) >= -1e-6:
            segments.append(hits)
    points, links = {}, {}
    for (ka, pa), (kb, pb) in segments:
        points[ka], points[kb] = pa, pb
        links.setdefault(ka, []).append(kb)
        links.setdefault(kb, []).append(ka)
    # A cut point lies on a crease when the edge it cuts is a declared crease.
    creased = {key for key in points if frozenset(key) in mesh.creases}
    chains, seen = [], set()
    starts = sorted((k for k in links if len(links[k]) == 1), key=str) + sorted(links, key=str)
    for start in starts:
        if start in seen:
            continue
        chain, current = [start], start
        seen.add(start)
        while True:
            options = [n for n in links[current] if n not in seen]
            if not options:
                break
            current = options[0]
            seen.add(current)
            chain.append(current)
        piece = []
        for key in chain:
            piece.append(points[key])
            if key in creased:
                chains.append(np.array(piece))
                piece = [points[key]]
        chains.append(np.array(piece))
    return [c for c in chains if len(c) > 1]


def resample(chain, step):
    lengths = np.linalg.norm(np.diff(chain, axis=0), axis=1)
    arc = np.concatenate([[0], np.cumsum(lengths)])
    if arc[-1] < step * 3:
        return None
    s = np.linspace(0, arc[-1], int(arc[-1] / step) + 1)
    return np.stack([np.interp(s, arc, chain[:, i]) for i in range(3)], axis=1)


def check_curvature(mesh, features=lambda x, p: False):
    """Count curvature sign changes and spikes along cross sections, outside declared features."""
    verts = np.asarray(mesh.verts)
    lo, hi = verts[:, 0].min(), verts[:, 0].max()
    changes, spikes, where = 0, 0, []
    sections = 0
    for x in np.arange(lo + SECTION_SPACING / 2, hi, SECTION_SPACING):
        for chain in section_chains(mesh, x):
            if len(chain) < 3:
                continue
            if chain[0, 2] > chain[-1, 2]:
                chain = chain[::-1]
            pts = resample(chain, SAMPLE_STEP)
            if pts is None:
                continue
            sections += 1
            d = np.diff(pts[:, 1:], axis=0)
            heading = np.unwrap(np.arctan2(d[:, 1], d[:, 0]))
            turn = np.degrees(np.diff(heading))
            sign = 0
            for i, value in enumerate(turn):
                p = pts[i + 1]
                exempt = features(float(x), p)
                if abs(value) > TURN_DEADBAND:
                    current = 1 if value > 0 else -1
                    if sign and current != sign and not exempt:
                        changes += 1
                        where.append(("sign", [round(float(c), 3) for c in p]))
                    sign = current
                if i and abs(value - turn[i - 1]) > TURN_SPIKE and not exempt:
                    spikes += 1
                    where.append(("spike", [round(float(c), 3) for c in p]))
    return {"sections": sections, "curvature_sign_changes": changes, "curvature_spikes": spikes,
            "curvature_locations": where[:20]}


def car_features(body):
    """Declared inflection zones: the shoulder line, the hood/roof edge, and arch flares."""
    def declared(x, p):
        k = body.keypoints(float(x))
        for name in ("H", "R"):
            if np.hypot(p[1] - k[name][0], p[2] - k[name][1]) < FEATURE_MARGIN:
                return True
        arch = body.p["arch"]
        for xc in body.axles:
            if abs(x - xc) < arch["half_length"] + 0.14 and p[2] < arch["top_z"] + 0.12:
                return True
        return False
    return declared


def check_profiles(mesh, body, params):
    """Silhouette key points against the declared profile curves."""
    verts = np.asarray(mesh.verts)
    length = params["dimensions"]["length"]
    errors = {"side_top": 0.0, "top_width": 0.0, "side_bottom": 0.0}
    for x in np.linspace(body.x_rear + 0.05, body.x_front - 0.05, 15):
        near = verts[np.abs(verts[:, 0] - x) < 0.03]
        if not len(near):
            errors["side_top"] = 1.0
            continue
        k = body.keypoints(float(x))
        errors["side_top"] = max(errors["side_top"], abs(near[:, 2].max() - k["C"][1]) / length)
        errors["top_width"] = max(errors["top_width"], abs(near[:, 1].max() - k["M"][0]) / length)
        errors["side_bottom"] = max(errors["side_bottom"], abs(near[:, 2].min() - k["base"]) / length)
    return {f"profile_error_{n}": float(v) for n, v in errors.items()}


def object_mesh(obj):
    """Blender object (world space) back to a generator mesh in car coordinates."""
    data, m = obj.data, Mesh()
    mw = np.array(obj.matrix_world)
    co = np.array([v.co for v in data.vertices]) @ mw[:3, :3].T + mw[:3, 3]
    m.verts = [(-v[1], v[0], v[2]) for v in co]
    m.faces = [tuple(p.vertices) for p in data.polygons]
    m.mats = [data.materials[p.material_index].name for p in data.polygons]
    sharp = data.attributes.get("sharp_edge")
    if sharp:
        m.creases = {frozenset(e.vertices) for e, s in zip(data.edges, sharp.data) if s.value}
    return m


def evaluate(report):
    limits = {
        "non_manifold_edges": 0, "zero_area_faces": 0, "flipped_edges": 0, "paint_ngons": 0,
        "mirror_error_m": MAX_MIRROR_ERROR, "paint_max_angle_deg": MAX_PAINT_ANGLE,
        "curvature_sign_changes": 0, "curvature_spikes": 0,
        "profile_error_side_top": MAX_PROFILE_ERROR, "profile_error_top_width": MAX_PROFILE_ERROR,
        "profile_error_side_bottom": MAX_PROFILE_ERROR, "dimension_error_max": MAX_DIMENSION_ERROR,
        "pivot_error_m": MAX_PIVOT_ERROR,
    }
    failures = [f"{k} = {report[k]:.6g} (limit {v:g})" for k, v in limits.items() if k in report and report[k] > v]
    if report.get("signed_volume_m3", 1) <= 0:
        failures.append("signed volume is not positive: normals point inward")
    for lod, count in enumerate(report.get("lod_triangles", [])):
        if count > TRIANGLE_BUDGET[lod]:
            failures.append(f"LOD{lod} triangles {count} (limit {TRIANGLE_BUDGET[lod]})")
    return failures


def superellipsoid_mesh(dent=0.0):
    """Watertight test body, optionally with a dent on one flank (mirrored to stay symmetric)."""
    stations, ring = 121, 160
    verts = []
    for i in range(stations):
        u = -np.pi / 2 + np.pi * (0.03 + 0.94 * i / (stations - 1))
        for j in range(ring):
            v = -np.pi + 2 * np.pi * j / ring
            c = np.sign(np.cos(v)) * abs(np.cos(v)) ** 0.8
            s = np.sign(np.sin(v)) * abs(np.sin(v)) ** 0.8
            r = np.cos(u) ** 0.5
            p = np.array([2.0 * np.sin(u), 0.9 * r * c, 0.7 + 0.5 * r * s])
            if dent:
                for side in (1, -1):
                    d2 = (p[0] - 0.05) ** 2 + (p[2] - 0.72) ** 2 + (p[1] - side * 0.9) ** 2
                    p[1] -= side * dent * np.exp(-d2 / 0.07 ** 2)
            verts.append(tuple(p))
    faces = grid_faces(stations, ring, wrap_cols=True)
    faces.append(tuple(range(ring))[::-1])
    faces.append(tuple(range((stations - 1) * ring, stations * ring)))
    mesh = Mesh().add(verts, faces, ["Paint"] * (len(faces) - 2) + ["TrimBlack"] * 2)
    # Orient outward.
    v = np.asarray(mesh.verts)
    volume = sum(np.dot(v[f[0]], np.cross(v[f[i]], v[f[i + 1]])) for f in mesh.faces for i in range(1, len(f) - 1))
    if volume < 0:
        mesh.faces = [f[::-1] for f in mesh.faces]
    return mesh


def self_test():
    results, ok = {}, True
    for label, mesh, should_pass in (("clean", superellipsoid_mesh(), True),
                                     ("dented", superellipsoid_mesh(dent=0.025), False)):
        report = {**check_topology(mesh), **check_curvature(mesh)}
        failures = evaluate(report)
        passed = not failures
        results[label] = failures
        print(f"self-test {label}: {'PASS' if passed else 'FAIL'} {failures}", flush=True)
        ok &= passed == should_pass
    broken = superellipsoid_mesh()
    broken.faces[500] = broken.faces[500][::-1]
    del broken.faces[900], broken.mats[900]
    report = check_topology(broken)
    caught = report["flipped_edges"] > 0 and report["non_manifold_edges"] > 0
    print(f"self-test flipped face and hole caught: {caught}", flush=True)
    ok &= caught
    print("SELFTEST", "OK" if ok else "BROKEN", flush=True)
    return ok


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--selftest", action="store_true")
    parser.add_argument("--blend")
    parser.add_argument("--params")
    parser.add_argument("--meta")
    parser.add_argument("--report")
    args = parser.parse_args(sys.argv[sys.argv.index("--") + 1:])
    if args.selftest:
        sys.exit(0 if self_test() else 1)

    params = json.loads(Path(args.params).read_text())
    meta = json.loads(Path(args.meta).read_text())
    bpy.ops.wm.open_mainfile(filepath=str(Path(args.blend).resolve()))
    body = Body(params)
    shell = object_mesh(bpy.data.objects["Body_LOD0"])
    report = {**check_topology(shell), **check_curvature(shell, car_features(body)),
              **check_profiles(shell, body, params), "lod_triangles": meta["lod_triangles"]}

    verts = np.asarray(shell.verts)
    dims = params["dimensions"]
    front = bpy.data.objects["Wheel_FL"].matrix_world.translation
    rear = bpy.data.objects["Wheel_RL"].matrix_world.translation
    measured = {"length": float(np.ptp(verts[:, 0])), "width": float(np.ptp(verts[:, 1])),
                "height": float(verts[:, 2].max()), "wheelbase": float(abs(front.y - rear.y))}
    report["dimensions"] = measured
    report["dimension_error_max"] = max(abs(measured[k] - dims[k]) / dims[k] for k in dims)
    pivot = 0.0
    for corner in ("FL", "FR", "RL", "RR"):
        co = np.array([v.co for v in bpy.data.objects[f"Tire_{corner}_LOD0"].data.vertices])
        radius = np.hypot(co[:, 1], co[:, 2])
        tread = co[radius > radius.max() - 0.002]
        pivot = max(pivot, float(np.abs((tread.max(axis=0) + tread.min(axis=0)) / 2).max()))
    report["pivot_error_m"] = pivot
    report["failures"] = evaluate(report)
    Path(args.report).write_text(json.dumps(report, indent=2) + "\n")
    for line in report["failures"]:
        print("CHECK FAIL:", line)
    print("SURFCHECK", "PASS" if not report["failures"] else f"FAIL ({len(report['failures'])})", flush=True)
    sys.exit(0 if not report["failures"] else 2)


main()
