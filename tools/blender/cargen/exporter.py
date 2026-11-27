"""Turns generator meshes into Blender objects."""
import bpy
import numpy as np

# Car axes (x forward, y left, z up) to Blender axes (car faces -Y, its left is +X).
CAR_TO_BLENDER = np.array([[0.0, 1.0, 0.0], [-1.0, 0.0, 0.0], [0.0, 0.0, 1.0]])

# name: (base colour, metallic, roughness, emission strength). Unity assigns its own materials
# by name; these only drive the quick Blender previews.
PREVIEW = {
    "Paint": ((0.012, 0.085, 0.230), 0.65, 0.22, 0),
    "Glass": ((0.008, 0.010, 0.013), 0.20, 0.03, 0),
    "TrimBlack": ((0.012, 0.012, 0.013), 0.0, 0.45, 0),
    "WellBlack": ((0.004, 0.004, 0.004), 0.0, 0.95, 0),
    "Chrome": ((0.75, 0.76, 0.78), 1.0, 0.12, 0),
    "LampRed": ((0.12, 0.002, 0.002), 0.0, 0.08, 0.6),
    "LampRedGlow": ((1.0, 0.015, 0.008), 0.0, 0.3, 5),
    "HeadLens": ((0.05, 0.06, 0.07), 0.4, 0.04, 0),
    "LampWhiteGlow": ((0.85, 0.92, 1.0), 0.0, 0.3, 5),
    "LampAmber": ((1.0, 0.35, 0.01), 0.0, 0.2, 0.3),
    "Plate": ((0.75, 0.76, 0.72), 0.0, 0.4, 0.15),
    "PlateInk": ((0.01, 0.015, 0.03), 0.0, 0.5, 0),
    "PanelGap": ((0.003, 0.003, 0.004), 0.0, 0.8, 0),
    "Tire": ((0.008, 0.008, 0.008), 0.0, 0.82, 0),
    "Rim": ((0.22, 0.23, 0.25), 1.0, 0.28, 0),
    "Brake": ((0.30, 0.29, 0.28), 1.0, 0.45, 0),
    "Caliper": ((0.45, 0.012, 0.008), 0.1, 0.3, 0),
    "MirrorGlass": ((0.5, 0.55, 0.6), 1.0, 0.05, 0),
    "DashTop": ((0.030, 0.030, 0.032), 0.0, 0.7, 0),
    "InteriorTrim": ((0.022, 0.022, 0.024), 0.0, 0.5, 0),
    "InteriorGloss": ((0.006, 0.006, 0.007), 0.0, 0.1, 0),
    "DoorTrim": ((0.025, 0.025, 0.027), 0.0, 0.55, 0),
    "Headliner": ((0.040, 0.038, 0.040), 0.0, 0.9, 0),
    "Leather": ((0.018, 0.017, 0.017), 0.0, 0.45, 0),
    "Carpet": ((0.010, 0.010, 0.011), 0.0, 0.95, 0),
    "Satin": ((0.30, 0.30, 0.31), 1.0, 0.35, 0),
    "AccentLED": ((0.55, 0.02, 0.75), 0.0, 0.4, 3),
    "ClusterScreen": ((0.02, 0.05, 0.08), 0.0, 0.2, 1),
    "CenterScreen": ((0.01, 0.02, 0.03), 0.0, 0.1, 0.5),
}


def material(name):
    mat = bpy.data.materials.get(name)
    if mat:
        return mat
    color, metallic, rough, emit = PREVIEW[name]
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    bsdf = next(n for n in mat.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    bsdf.inputs["Base Color"].default_value = (*color, 1)
    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Roughness"].default_value = rough
    if name == "Paint":
        bsdf.inputs["Coat Weight"].default_value = 1.0
        bsdf.inputs["Coat Roughness"].default_value = 0.03
    if emit:
        bsdf.inputs["Emission Color"].default_value = (*color, 1)
        bsdf.inputs["Emission Strength"].default_value = emit
    return mat


def make_object(name, mesh, parent=None, location=(0, 0, 0)):
    data = bpy.data.meshes.new(name)
    data.from_pydata([tuple(v) for v in mesh.verts], [], [tuple(f) for f in mesh.faces])
    names = sorted(set(mesh.mats))
    for mat_name in names:
        data.materials.append(material(mat_name))
    index = {n: i for i, n in enumerate(names)}
    data.polygons.foreach_set("material_index", [index[m] for m in mesh.mats])
    data.polygons.foreach_set("use_smooth", [True] * len(mesh.faces))
    sharp = [frozenset(e.vertices) in mesh.creases for e in data.edges]
    attribute = data.attributes.get("sharp_edge") or data.attributes.new("sharp_edge", "BOOLEAN", "EDGE")
    attribute.data.foreach_set("value", sharp)
    if mesh.uvs:
        layer = data.uv_layers.new(name="UVMap")
        for loop in data.loops:
            layer.data[loop.index].uv = mesh.uvs[loop.vertex_index]
    if mesh.colors:
        colors = data.color_attributes.new("Col", "FLOAT_COLOR", "POINT")
        colors.data.foreach_set("color", [c for rgba in mesh.colors for c in rgba])
    if data.validate(verbose=True):
        raise RuntimeError(f"{name}: Blender had to repair the mesh")
    data.update()
    obj = bpy.data.objects.new(name, data)
    obj.location = location
    obj.parent = parent
    bpy.context.scene.collection.objects.link(obj)
    return obj


def empty(name, parent=None, location=(0, 0, 0)):
    obj = bpy.data.objects.new(name, None)
    obj.location = location
    obj.parent = parent
    bpy.context.scene.collection.objects.link(obj)
    return obj


def text_mesh(text, height, mat_name):
    """Flat text facing +Z in its own xy plane, returned as (verts, faces)."""
    curve = bpy.data.curves.new("plate_text", "FONT")
    curve.body = text
    curve.size = height
    curve.align_x = "CENTER"
    curve.align_y = "CENTER"
    curve.offset = height * 0.025
    curve.resolution_u = 3
    obj = bpy.data.objects.new("plate_text", curve)
    bpy.context.scene.collection.objects.link(obj)
    depsgraph = bpy.context.evaluated_depsgraph_get()
    data = bpy.data.meshes.new_from_object(obj.evaluated_get(depsgraph))
    verts = [tuple(v.co) for v in data.vertices]
    faces = [tuple(p.vertices) for p in data.polygons]
    bpy.data.objects.remove(obj)
    bpy.data.curves.remove(curve)
    bpy.data.meshes.remove(data)
    return verts, faces


def export_fbx(path):
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=False, object_types={"EMPTY", "MESH"},
        axis_forward="-Z", axis_up="Y", apply_unit_scale=True, apply_scale_options="FBX_SCALE_UNITS",
        bake_space_transform=True, mesh_smooth_type="OFF", use_tspace=False, add_leaf_bones=False,
        bake_anim=False, use_custom_props=False, path_mode="STRIP", colors_type="LINEAR")
