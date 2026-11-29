"""Generate a car from a parameter file.

blender -b --factory-startup --gpu-backend opengl --python-exit-code 1 -P generate.py -- \
    --params params/testcar.json --fbx out.fbx --meta out.json --blend out.blend
"""
import argparse
import hashlib
import json
import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
sys.dont_write_bytecode = True

import bpy  # noqa: E402
import numpy as np  # noqa: E402

from cargen import details, exporter, interior, wheel  # noqa: E402
from cargen.body import Body  # noqa: E402
from cargen.mesh import Mesh  # noqa: E402

LOD_DENSITY = (1.0, 0.62, 0.34)
TO_BLENDER = exporter.CAR_TO_BLENDER


def plate_lettering(text, anchor):
    verts, faces = exporter.text_mesh(text, 0.078, "PlateInk")
    # Text lies in its xy plane facing +z; stand it up facing the rear (car -x).
    placed = [(anchor[0], anchor[1] - v[0], anchor[2] + v[1]) for v in verts]
    return Mesh().add(placed, faces, "PlateInk")


def unity(point):
    """Car coordinates to Unity local coordinates (x right, y up, z forward)."""
    return [round(float(-point[1]), 5), round(float(point[2]), 5), round(float(point[0]), 5)]


def cockpit(body, grid, density):
    """Hero interior for one level of detail: (cabin, steering wheel) in car coordinates."""
    shell = interior.inner_shell(body, grid)
    cabin = Mesh().extend(shell).extend(shell.mirrored_y())
    cabin.extend(interior.dashboard(body)).extend(interior.console_and_seats(body))
    cabin.extend(interior.rear_mirror()[0])
    return interior.bake_light(cabin), interior.bake_light(interior.steering_wheel(density))


MIRROR_GLASS = (0.188, 0.096)


def side_mirrors(body):
    """(name, centre, normal) of the glass in each door mirror."""
    center = details.mirror_center(body)
    for name, side, normal in (("Mirror_L", 1, (-1.0, -0.04, 0.0)), ("Mirror_R", -1, (-1.0, 0.05, 0.0))):
        yield name, np.array([center[0] - details.MIRROR_BACK - 0.003, side * center[1], center[2]]), normal


def screens_and_mirrors(body, root):
    """Single-detail objects that receive textures in Unity."""
    objects, anchors = dict(interior.screens()), {}
    objects["Mirror_Rear"] = interior.rear_mirror()[1]
    for name, at, normal in side_mirrors(body):
        objects[name] = interior._quad(at, MIRROR_GLASS, normal, "MirrorGlass")
        anchors[name] = {"position": unity(at), "normal": unity(np.array(normal) / np.linalg.norm(normal))}
    for name, mesh in objects.items():
        exporter.make_object(name, mesh.transformed(TO_BLENDER), root)
    rear = interior.REAR_MIRROR["center"]
    anchors["Mirror_Rear"] = {"position": unity(rear), "normal": unity((interior.EYE - rear) / np.linalg.norm(interior.EYE - rear))}
    return anchors


def build_car(params, root):
    body = Body(params)
    # Only the player's car has a cockpit; traffic cars are exterior only.
    hero = params["interior"]
    name = params["name"]
    w = params["wheel"]
    meta = {"lod_triangles": [], "anchors": {}}
    hasher = hashlib.sha256()
    pivots = {}
    for corner, x, side in (("FL", params["axles"]["front_x"], 1), ("FR", params["axles"]["front_x"], -1),
                            ("RL", params["axles"]["rear_x"], 1), ("RR", params["axles"]["rear_x"], -1)):
        location = TO_BLENDER @ np.array([x, side * w["track"] / 2, w["center_z"]])
        pivots[corner] = (exporter.empty(f"Wheel_{corner}", root, tuple(location)), side)
        meta["anchors"][f"Wheel_{corner}"] = [float(c) for c in location]

    for lod, density in enumerate(LOD_DENSITY):
        shell, grid = body.build(density)
        extra = Mesh()
        half = details.half_details(grid, params["details"])
        half.extend(details.mirror(body))
        extra.extend(half).extend(half.mirrored_y())
        hardware, plate_anchor, tips = details.rear_hardware(body, grid)
        extra.extend(hardware)
        if not hero:
            for _, at, normal in side_mirrors(body):
                extra.extend(interior._quad(at, MIRROR_GLASS, normal, "Glass"))
        if lod < 2:
            extra.extend(plate_lettering(params["plate_text"], plate_anchor))
        tire = wheel.build(params, density)
        inside = cockpit(body, grid, density) if hero and lod < 2 else None

        objects = [exporter.make_object(f"Body_LOD{lod}", shell.transformed(TO_BLENDER), root),
                   exporter.make_object(f"Details_LOD{lod}", extra.transformed(TO_BLENDER), root)]
        if inside:
            cabin, steering = inside
            hub = interior.WHEEL_HUB
            objects.append(exporter.make_object(f"Interior_LOD{lod}", cabin.transformed(TO_BLENDER), root))
            objects.append(exporter.make_object(
                f"SteeringWheel_LOD{lod}", steering.transformed(offset=-hub).transformed(TO_BLENDER), root,
                tuple(float(c) for c in TO_BLENDER @ hub)))
        for corner, (pivot, side) in pivots.items():
            mesh = tire if side > 0 else tire.mirrored_x()
            # Parented to the root, not the pivot: the FBX axis bake only handles one level.
            # Unity's prefab builder moves each tire under its Wheel_ pivot.
            objects.append(exporter.make_object(f"Tire_{corner}_LOD{lod}", mesh, root, tuple(pivot.location)))
        triangles = sum(sum(len(p.vertices) - 2 for p in o.data.polygons) for o in objects)
        meta["lod_triangles"].append(int(triangles))
        for o in objects:
            coords = np.empty(len(o.data.vertices) * 3, dtype=np.float32)
            o.data.vertices.foreach_get("co", coords)
            hasher.update(o.name.encode())
            hasher.update(np.round(coords.astype(np.float64), 5).tobytes())
            hasher.update(np.array([v for p in o.data.polygons for v in p.vertices], np.int32).tobytes())
        if lod == 0:
            meta["anchors"]["Plate"] = [float(c) for c in TO_BLENDER @ np.array(plate_anchor)]
            meta["anchors"]["Exhausts"] = [[float(c) for c in TO_BLENDER @ np.array(t)] for t in tips]
            rear_rings, front_rings = grid.end_rings("rear"), grid.end_rings("front")
            # The left lamp of each pair; the right one is mirrored in x.
            for key, rings in (("tail", rear_rings), ("head", front_rings)):
                spec = params["details"]["anchors"][key]
                ring = min(rings, key=lambda k: abs(grid.info[k]["t"] - spec["t"]))
                meta[f"{key}_lamp"] = unity(grid.sample(ring, grid.row(*spec["row"]), 0.02))
    if hero:
        meta["mirrors"] = screens_and_mirrors(body, root)
        meta["eye"] = unity(interior.EYE)
    for obj in bpy.data.objects:
        if obj.type == "MESH" and obj.name.startswith(("Screen_", "Mirror_")):
            hasher.update(obj.name.encode())
            hasher.update(np.round([c for v in obj.data.vertices for c in v.co], 5).tobytes())
    meta.update(name=name, vertex_hash=hasher.hexdigest(), blender=bpy.app.version_string, interior=hero,
                dimensions_target=params["dimensions"], paint=params["paint"]["color"], **params["unity"])
    return meta


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--params", required=True)
    parser.add_argument("--fbx")
    parser.add_argument("--meta", required=True)
    parser.add_argument("--blend")
    args = parser.parse_args(sys.argv[sys.argv.index("--") + 1:])
    params = json.loads(Path(args.params).read_text())
    bpy.ops.wm.read_factory_settings(use_empty=True)
    root = exporter.empty(params["name"])
    meta = build_car(params, root)
    if args.fbx:
        Path(args.fbx).parent.mkdir(parents=True, exist_ok=True)
        exporter.export_fbx(str(Path(args.fbx).resolve()))
    if args.blend:
        # Previews and checks only need the objects, so show LOD0 alone.
        for obj in bpy.data.objects:
            if obj.type == "MESH" and "_LOD" in obj.name and not obj.name.endswith("LOD0"):
                obj.hide_render = True
        bpy.ops.wm.save_as_mainfile(filepath=str(Path(args.blend).resolve()))
    Path(args.meta).write_text(json.dumps(meta, indent=2) + "\n")
    print("GENERATED", meta["name"], "triangles", meta["lod_triangles"], "hash", meta["vertex_hash"][:12], flush=True)


main()
