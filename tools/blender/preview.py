"""Quick geometry preview renders in Blender (not used for sign-off).

blender -b car.blend --factory-startup --gpu-backend opengl -P preview.py -- --out DIR
"""
import argparse
import math
import sys
from pathlib import Path

import bpy
from mathutils import Vector

parser = argparse.ArgumentParser()
parser.add_argument("--out", required=True)
args = parser.parse_args(sys.argv[sys.argv.index("--") + 1:])
out = Path(args.out).resolve()
out.mkdir(parents=True, exist_ok=True)

scene = bpy.context.scene
scene.render.engine = "BLENDER_EEVEE"
scene.render.resolution_x, scene.render.resolution_y = 1280, 720
world = bpy.data.worlds.new("studio")
world.use_nodes = True
background = next(n for n in world.node_tree.nodes if n.type == "BACKGROUND")
background.inputs["Color"].default_value = (0.20, 0.22, 0.25, 1)
scene.world = world
for name, loc, size, power in (("key", (4, -3, 4), 3, 220), ("rim", (-5, 3, 2.5), 4, 180), ("top", (0, 0, 4.5), 5, 160)):
    light = bpy.data.lights.new(name, "AREA")
    light.size, light.energy = size, power
    obj = bpy.data.objects.new(name, light)
    obj.location = loc
    obj.rotation_euler = (Vector((0, 0, 0.6)) - Vector(loc)).to_track_quat("-Z", "Y").to_euler()
    scene.collection.objects.link(obj)
bpy.ops.mesh.primitive_plane_add(size=40)
floor = bpy.data.materials.new("floor")
floor.use_nodes = True
bsdf = next(n for n in floor.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
bsdf.inputs["Base Color"].default_value = (0.09, 0.09, 0.1, 1)
bsdf.inputs["Roughness"].default_value = 0.5
bpy.context.object.data.materials.append(floor)

camera = bpy.data.cameras.new("cam")
cam = bpy.data.objects.new("cam", camera)
scene.collection.objects.link(cam)
scene.camera = cam
# Blender axes: the car faces -Y.
views = {"side": ((13, 0, 0.75), 85), "rear34": ((5.8, 7.6, 2.3), 70), "front34": ((5.8, -7.6, 2.0), 70),
         "rear": ((0, 9.5, 1.1), 85), "top": ((0.01, 0.4, 20), 80), "front": ((0, -9.5, 1.1), 85)}
for name, (loc, lens) in views.items():
    cam.location = loc
    camera.lens = lens
    cam.rotation_euler = (Vector((0, 0, 0.6)) - Vector(loc)).to_track_quat("-Z", "Y").to_euler()
    scene.render.filepath = str(out / f"{name}.png")
    bpy.ops.render.render(write_still=True)
print("PREVIEW done", out)

# Driver's eye view: back faces culled so the exterior shell vanishes from inside, as in Unity.
for mat in bpy.data.materials:
    mat.use_backface_culling = True
pitch, yaw = math.radians(-9), math.radians(8)
# Car forward is -Y, car right is -X.
direction = Vector((-math.sin(yaw) * math.cos(pitch), -math.cos(yaw) * math.cos(pitch), math.sin(pitch)))
cam.location = (0.37, 0.20, 1.17)
cam.rotation_euler = direction.to_track_quat("-Z", "Y").to_euler()
camera.sensor_fit = "VERTICAL"
camera.angle_y = math.radians(72)
camera.clip_start = 0.05
bpy.data.lights.new("cabin", "POINT").energy = 8
lamp = bpy.data.objects.new("cabin", bpy.data.lights["cabin"])
lamp.location = (0.0, 0.2, 1.22)
scene.collection.objects.link(lamp)
scene.render.filepath = str(out / "cockpit.png")
bpy.ops.render.render(write_still=True)
print("PREVIEW cockpit done")
