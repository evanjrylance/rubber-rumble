"""Builds a starter .blend that already passes export_to_unity.py.

    blender --background --python create_template_scene.py -- --out Fighter_Template.blend [--preview preview.png]
    python3 create_template_scene.py --out Fighter_Template.blend        (pip-installed bpy)

Contents: a skinned 12-bone fighter, the six fighter materials, four arena pieces and one prop.
"""
import argparse
import math
import os
import sys

import bpy  # first: the pip build only finds bmesh after this
import bmesh
from mathutils import Matrix, Quaternion, Vector

# ---------------------------------------------------------------------------------------------
# RIG TABLE. Keep in sync with Assets/_Project/Scripts/Physics/FighterRigDefinition.cs.
# Rest positions in Blender axes: +X is the fighter's own left, -Y is forward, +Z is up.
# (Unity x, y, z) becomes (Blender -x, -z, y). Columns: name, parent, joint, bone tip.
# ---------------------------------------------------------------------------------------------
RIG = [
    ("Hips", None, (0, 0, 0.50), (0, 0, 0.60)),
    ("Spine", "Hips", (0, 0, 0.60), (0, 0, 0.74)),
    ("Chest", "Spine", (0, 0, 0.74), (0, 0, 1.02)),
    ("Head", "Chest", (0, 0, 1.02), (0, 0, 1.40)),
    ("UpperArm_L", "Chest", (0.33, 0, 0.94), (0.35, 0, 0.73)),
    ("LowerArm_L", "UpperArm_L", (0.35, 0, 0.73), (0.35, 0, 0.45)),
    ("UpperArm_R", "Chest", (-0.33, 0, 0.94), (-0.35, 0, 0.73)),
    ("LowerArm_R", "UpperArm_R", (-0.35, 0, 0.73), (-0.35, 0, 0.45)),
    ("Thigh_L", "Hips", (0.12, 0, 0.46), (0.12, 0, 0.25)),
    ("Shin_L", "Thigh_L", (0.12, 0, 0.25), (0.12, 0, 0.03)),
    ("Thigh_R", "Hips", (-0.12, 0, 0.46), (-0.12, 0, 0.25)),
    ("Shin_R", "Thigh_R", (-0.12, 0, 0.25), (-0.12, 0, 0.03)),
]

PALETTE = {
    "CoralRed": "F25C54", "CobaltBlue": "3A86FF", "MarigoldYellow": "FFBE0B",
    "MintTeal": "2EC4B6", "PlumPurple": "8338EC", "Tangerine": "FB5607",
}


def hex_color(value):
    """sRGB hex to the linear RGBA that Blender sockets expect."""
    channels = [int(value[i:i + 2], 16) / 255 for i in (0, 2, 4)]
    return tuple(c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4 for c in channels) + (1.0,)


# ------------------------------------------------------------------ materials
class MaterialBuilder:
    """Small wrapper that keeps the node code below readable."""

    def __init__(self, name, color, roughness, metallic=0.0):
        self.mat = bpy.data.materials.new(name)
        if self.mat.node_tree is None:  # needed before Blender 5
            self.mat.use_nodes = True
        self.tree = self.mat.node_tree
        self.bsdf = next(n for n in self.tree.nodes if n.type == 'BSDF_PRINCIPLED')
        self.bsdf.inputs["Base Color"].default_value = color
        self.bsdf.inputs["Roughness"].default_value = roughness
        self.bsdf.inputs["Metallic"].default_value = metallic
        self.mat.diffuse_color = color
        self.mat.roughness = roughness
        self.mat.metallic = metallic
        coord = self.tree.nodes.new("ShaderNodeTexCoord")
        self.position = coord.outputs["Object"]

    def noise(self, scale, detail=2.0, stretch=(1, 1, 1)):
        mapping = self.tree.nodes.new("ShaderNodeMapping")
        mapping.inputs["Scale"].default_value = stretch
        self.tree.links.new(self.position, mapping.inputs["Vector"])
        node = self.tree.nodes.new("ShaderNodeTexNoise")
        node.inputs["Scale"].default_value = scale
        node.inputs["Detail"].default_value = detail
        self.tree.links.new(mapping.outputs["Vector"], node.inputs["Vector"])
        return node.outputs[0]

    def ramp(self, source, start, end, low, high, target):
        """Maps source between start..end to low..high (colours or numbers) and plugs it into target."""
        node = self.tree.nodes.new("ShaderNodeValToRGB")
        for element, position, value in zip(node.color_ramp.elements, (start, end), (low, high)):
            element.position = position
            element.color = value if isinstance(value, tuple) else (value, value, value, 1)
        self.tree.links.new(source, node.inputs["Fac"])
        self.tree.links.new(node.outputs["Color"], self.bsdf.inputs[target])
        return node

    def bump(self, source, strength, distance):
        node = self.tree.nodes.new("ShaderNodeBump")
        node.inputs["Strength"].default_value = strength
        node.inputs["Distance"].default_value = distance
        self.tree.links.new(source, node.inputs["Height"])
        self.tree.links.new(node.outputs["Normal"], self.bsdf.inputs["Normal"])


def rubber(name, color, low=0.48, high=0.62):
    """Matte vinyl: fine grain and a roughness that drifts a little."""
    b = MaterialBuilder(name, color, (low + high) / 2)
    b.ramp(b.noise(6), 0.35, 0.65, low, high, "Roughness")
    b.bump(b.noise(140, 1), 0.25, 0.002)
    b.mat.use_fake_user = True
    return b.mat


def painted_concrete():
    b = MaterialBuilder("Concrete_WarmGrey", hex_color("8C8279"), 0.8)
    wear = b.noise(3.5, 8)
    b.ramp(wear, 0.42, 0.62, hex_color("6E665F"), hex_color("978C82"), "Base Color")
    b.ramp(wear, 0.35, 0.65, 0.85, 0.68, "Roughness")
    b.bump(b.noise(45, 6), 0.35, 0.006)
    return b.mat


def brushed_metal():
    b = MaterialBuilder("Metal_Brushed", hex_color("9A9793"), 0.33, 1.0)
    streaks = b.noise(12, 4, stretch=(0.4, 14, 14))
    b.ramp(streaks, 0.3, 0.7, 0.25, 0.42, "Roughness")
    b.ramp(streaks, 0.3, 0.7, hex_color("8A8783"), hex_color("ABA8A3"), "Base Color")
    b.bump(streaks, 0.15, 0.002)
    return b.mat


def scuffed_wood():
    b = MaterialBuilder("Wood_Scuffed", hex_color("8A5A36"), 0.65)
    grain = b.noise(5, 6, stretch=(0.7, 9, 9))
    b.ramp(grain, 0.32, 0.68, hex_color("6B4127"), hex_color("A8744A"), "Base Color")
    b.ramp(b.noise(7, 8), 0.4, 0.65, 0.55, 0.75, "Roughness")
    b.bump(grain, 0.4, 0.004)
    return b.mat


def hazard_stripe():
    """Diagonal charcoal and marigold stripes. Only the marigold glows."""
    b = MaterialBuilder("Hazard_Glow", hex_color("FFBE0B"), 0.4)
    nodes, links = b.tree.nodes, b.tree.links
    split = nodes.new("ShaderNodeSeparateXYZ")
    links.new(b.position, split.inputs[0])
    total = nodes.new("ShaderNodeMath")
    total.operation = 'ADD'
    links.new(split.outputs["X"], total.inputs[0])
    links.new(split.outputs["Y"], total.inputs[1])
    wave = nodes.new("ShaderNodeMath")
    wave.operation = 'PINGPONG'
    wave.inputs[1].default_value = 0.125
    links.new(total.outputs[0], wave.inputs[0])
    scaled = nodes.new("ShaderNodeMath")
    scaled.operation = 'MULTIPLY'
    scaled.inputs[1].default_value = 8.0
    links.new(wave.outputs[0], scaled.inputs[0])
    b.ramp(scaled.outputs[0], 0.48, 0.52, hex_color("26221F"), hex_color("FFBE0B"), "Base Color")
    b.ramp(scaled.outputs[0], 0.48, 0.52, 0.7, 0.4, "Roughness")
    b.ramp(scaled.outputs[0], 0.48, 0.52, (0, 0, 0, 1), hex_color("FFBE0B"), "Emission Color")
    b.bsdf.inputs["Emission Strength"].default_value = 1.5
    return b.mat


# ------------------------------------------------------------------ helpers
def new_object(name, mesh, collection, material=None):
    obj = bpy.data.objects.new(name, mesh)
    collection.objects.link(obj)
    if material:
        mesh.materials.append(material)
    return obj


def new_collection(name):
    collection = bpy.data.collections.new(name)
    bpy.context.scene.collection.children.link(collection)
    return collection


def add_ellipsoid(bm, center, radii, rotation=None, segments=32, rings=16):
    matrix = Matrix.Translation(center) @ (rotation or Matrix()) @ Matrix.Diagonal((*radii, 1))
    return bmesh.ops.create_uvsphere(bm, u_segments=segments, v_segments=rings, radius=1, matrix=matrix)["verts"]


def add_capsule(bm, start, end, radius_start, radius_end, steps=8):
    """Overlapping spheres. The voxel remesh later turns them into one smooth surface."""
    start, end = Vector(start), Vector(end)
    for i in range(steps + 1):
        t = i / steps
        r = radius_start + (radius_end - radius_start) * t
        add_ellipsoid(bm, start.lerp(end, t), (r, r, r), segments=24, rings=12)


def shade_smooth(mesh):
    mesh.polygons.foreach_set("use_smooth", [True] * len(mesh.polygons))


# ------------------------------------------------------------------ fighter
def build_body_mesh():
    bm = bmesh.new()
    add_ellipsoid(bm, (0, 0.00, 0.53), (0.205, 0.160, 0.125))      # hips
    add_ellipsoid(bm, (0, -0.012, 0.69), (0.222, 0.175, 0.175))    # belly
    add_ellipsoid(bm, (0, 0.00, 0.85), (0.250, 0.170, 0.155))      # chest
    add_ellipsoid(bm, (0, 0.005, 0.95), (0.215, 0.130, 0.095))     # sloping shoulders
    add_ellipsoid(bm, (0, 0.00, 1.00), (0.125, 0.115, 0.100))      # neck
    add_ellipsoid(bm, (0, -0.005, 1.200), (0.228, 0.210, 0.200))   # head
    for side in (1, -1):
        add_capsule(bm, (0.14 * side, 0, 0.930), (0.305 * side, 0, 0.900), 0.105, 0.102)  # shoulder
        add_capsule(bm, (0.325 * side, 0, 0.89), (0.355 * side, 0, 0.73), 0.092, 0.078)    # upper arm
        add_capsule(bm, (0.355 * side, 0, 0.73), (0.358 * side, -0.01, 0.58), 0.078, 0.084)  # forearm
        add_ellipsoid(bm, (0.360 * side, -0.015, 0.535), (0.096, 0.110, 0.104))           # mitten hand
        add_ellipsoid(bm, (0.300 * side, -0.080, 0.560), (0.038, 0.044, 0.052))           # thumb
        add_capsule(bm, (0.115 * side, 0, 0.46), (0.122 * side, 0, 0.12), 0.106, 0.092)   # leg
        add_ellipsoid(bm, (0.124 * side, -0.040, 0.070), (0.103, 0.145, 0.088))           # rounded foot
    mesh = bpy.data.meshes.new("Fighter_Body")
    bm.to_mesh(mesh)
    bm.free()

    # Fuse everything into one skin, then relax the creases.
    obj = bpy.data.objects.new("_remesh", mesh)
    bpy.context.scene.collection.objects.link(obj)
    remesh = obj.modifiers.new("Remesh", 'REMESH')
    remesh.mode = 'VOXEL'
    remesh.voxel_size = 0.016
    smooth = obj.modifiers.new("Smooth", 'SMOOTH')
    smooth.factor = 0.5
    smooth.iterations = 12
    depsgraph = bpy.context.evaluated_depsgraph_get()
    result = bpy.data.meshes.new_from_object(obj.evaluated_get(depsgraph))
    bpy.data.objects.remove(obj)
    bpy.data.meshes.remove(mesh)
    result.name = "Fighter_Body"

    # Clean cuts for the shorts, and a flat but rounded-edge sole at z = 0.
    bm = bmesh.new()
    bm.from_mesh(result)
    for height in (SHORTS_TOP, SHORTS_TOP - WAISTBAND, SHORTS_BOTTOM):
        geom = bm.verts[:] + bm.edges[:] + bm.faces[:]
        bmesh.ops.bisect_plane(bm, geom=geom, dist=0.0001, plane_co=(0, 0, height), plane_no=(0, 0, 1))
    lowest = min(v.co.z for v in bm.verts)
    for v in bm.verts:
        v.co.z -= lowest * max(0.0, 1 - v.co.z / 0.3)
        if v.co.z < 0.012:
            v.co.z *= 0.25
    for face in bm.faces:
        c = face.calc_center_median()
        if abs(c.x) < 0.245 and SHORTS_BOTTOM < c.z < SHORTS_TOP:
            face.material_index = 2 if c.z > SHORTS_TOP - WAISTBAND else 1
    # Lift the cloth slightly so the shorts read as a separate layer.
    cloth = {v for f in bm.faces if f.material_index for v in f.verts}
    bm.normal_update()
    for v in cloth:
        v.co += Vector((v.normal.x, v.normal.y, 0)) * 0.006  # sideways only, so the hems stay straight
    bm.to_mesh(result)
    bm.free()
    shade_smooth(result)
    return result


SHORTS_TOP, SHORTS_BOTTOM, WAISTBAND = 0.625, 0.30, 0.045

# Approximate flesh radius around each bone, used only to split skin weights.
SKIN_RADIUS = {"Hips": 0.16, "Spine": 0.17, "Chest": 0.17, "Head": 0.17, "UpperArm": 0.08, "LowerArm": 0.08, "Thigh": 0.10, "Shin": 0.10}


def skin_weights(points, edges):
    """Smooth falloff by distance to each bone segment. Returns one {bone: weight} per point."""
    segments = [(name, Vector(a), Vector(b), SKIN_RADIUS[name.split("_")[0]]) for name, _, a, b in RIG]
    weights = []
    for p in points:
        distances = {}
        for name, a, b, radius in segments:
            if name.endswith("_L") and p.x < -0.01 or name.endswith("_R") and p.x > 0.01:
                continue
            axis = b - a
            t = max(0.0, min(1.0, (p - a).dot(axis) / axis.length_squared))
            distances[name] = (p - (a + axis * t)).length - radius
        nearest = min(distances.values())
        weights.append({n: math.exp((nearest - d) / 0.02) for n, d in distances.items()})
    neighbours = [[] for _ in points]
    for a, b in edges:
        neighbours[a].append(b)
        neighbours[b].append(a)
    for _ in range(4):
        blurred = []
        for i, own in enumerate(weights):
            mixed = dict(own)
            for j in neighbours[i]:
                for name, w in weights[j].items():
                    mixed[name] = mixed.get(name, 0) + w
            total = sum(mixed.values())
            blurred.append({n: w / total for n, w in mixed.items()})
        weights = blurred
    result = []
    for own in weights:  # Unity uses at most 4 bones per vertex
        top = sorted(own.items(), key=lambda kv: -kv[1])[:4]
        top = [(n, w) for n, w in top if w > 0.02]
        total = sum(w for _, w in top)
        result.append({n: w / total for n, w in top})
    return result


def assign_weights(obj, weights):
    for name, *_ in RIG:
        obj.vertex_groups.new(name=name)
    for index, own in enumerate(weights):
        for name, w in own.items():
            obj.vertex_groups[name].add([index], w, 'REPLACE')


def face_height(x, z):
    """Front surface (y) of the head ellipsoid used in build_body_mesh."""
    k = 1 - (x / 0.228) ** 2 - ((z - 1.200) / 0.200) ** 2
    return -0.005 - 0.210 * math.sqrt(max(k, 0.0))


def build_eyes(collection, white, black):
    """Whites, pupils and mouth in one mesh. Each pupil is two overlapping ovals that open into an X for KO."""
    bm = bmesh.new()
    parts = []  # (kind, side, BMVerts)

    def add_part(kind, side, radii, segments=20, rings=10):
        verts = add_ellipsoid(bm, (0, 0, 0), radii, segments=segments, rings=rings)
        for face in {f for v in verts for f in v.link_faces}:
            face.material_index = 0 if kind == "white" else 1
        parts.append((kind, side, verts))

    for side in (1, -1):
        add_part("white", side, (1, 1, 1), 28, 14)
        add_part("bar_a", side, (1, 1, 1))
        add_part("bar_b", side, (1, 1, 1))
    add_part("mouth", 0, (1, 1, 1), 24, 8)
    bm.verts.index_update()
    parts = [(kind, side, [v.index for v in verts]) for kind, side, verts in parts]
    unit = [v.co.copy() for v in bm.verts]
    mesh = bpy.data.meshes.new("Fighter_Eyes")
    bm.to_mesh(mesh)
    bm.free()
    shade_smooth(mesh)

    def layout(state):
        """Vertex positions of the whole face for one eye state, from the shared unit spheres."""
        coords = [None] * len(unit)
        for kind, side, indices in parts:
            center = Vector((0.080 * side, 0, 1.225))
            for i in indices:
                u = unit[i]
                if kind == "white":
                    rx, rz = {"open": (0.058, 0.072), "squint": (0.062, 0.024), "ko": (0.064, 0.064)}[state]
                    x, z, depth = u.x * rx, u.z * rz, 0.020
                elif kind == "mouth":
                    center = Vector((0, 0, 1.112))
                    width, thick, curve = {"open": (0.046, 0.008, 0.012), "squint": (0.036, 0.007, -0.010), "ko": (0.024, 0.020, 0.0)}[state]
                    x, z, depth = u.x * width, u.z * thick + curve * (u.x ** 2 - 0.5), 0.008
                elif state == "ko":
                    angle = math.radians(45 if kind == "bar_a" else -45)
                    bx, bz = u.x * 0.046, u.z * 0.0125
                    x = bx * math.cos(angle) - bz * math.sin(angle)
                    z = bx * math.sin(angle) + bz * math.cos(angle)
                    depth = 0.030
                else:
                    shrink = 1.0 if kind == "bar_a" else 0.9
                    rx, rz = {"open": (0.030, 0.042), "squint": (0.031, 0.017)}[state]
                    # Pupils sit a little toward the nose so the stare reads from far away.
                    x, z, depth = u.x * rx * shrink - 0.010 * side, u.z * rz * shrink, 0.030 * shrink
                px, pz = center.x + x, center.z + z
                coords[i] = Vector((px, face_height(px, pz) + 0.004 + u.y * depth, pz))
        return coords

    for vertex, co in zip(mesh.vertices, layout("open")):
        vertex.co = co
    obj = new_object("Fighter_Eyes", mesh, collection, white)
    mesh.materials.append(black)
    obj.shape_key_add(name="Basis", from_mix=False)
    for name, state in (("EyesSquint", "squint"), ("EyesKO", "ko")):
        key = obj.shape_key_add(name=name, from_mix=False)
        key.value = 0.0
        for point, co in zip(key.data, layout(state)):
            point.co = co
    assign_weights(obj, [{"Head": 1.0}] * len(mesh.vertices))
    return obj


def build_fighter(materials):
    collection = new_collection("Fighter_Template")
    armature = bpy.data.armatures.new("Fighter_Template_Rig")
    rig = bpy.data.objects.new("Fighter_Template", armature)
    collection.objects.link(rig)
    bpy.context.view_layer.objects.active = rig
    bpy.ops.object.mode_set(mode='EDIT')
    for name, parent, head, tail in RIG:
        bone = armature.edit_bones.new(name)
        bone.head, bone.tail, bone.roll = head, tail, 0.0
        if parent:
            bone.parent = armature.edit_bones[parent]
    bpy.ops.object.mode_set(mode='OBJECT')
    rig.show_in_front = True

    mesh = build_body_mesh()
    body = new_object("Fighter_Body", mesh, collection)
    for material in (materials["CoralRed"], materials["Shorts"], materials["Waistband"]):
        mesh.materials.append(material)
    edges = [tuple(e.vertices) for e in mesh.edges]
    assign_weights(body, skin_weights([v.co.copy() for v in mesh.vertices], edges))
    eyes = build_eyes(collection, materials["EyeWhite"], materials["EyeBlack"])
    for obj in (body, eyes):
        obj.parent = rig
        obj.modifiers.new("Armature", 'ARMATURE').object = rig
    return collection


# ------------------------------------------------------------------ arena and props
def bevelled_box(name, collection, size, material, location, bevel=0.02, segments=3):
    """Box whose origin is the centre of its bottom face."""
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1, matrix=Matrix.Translation((0, 0, size[2] / 2)) @ Matrix.Diagonal((*size, 1)))
    bmesh.ops.bevel(bm, geom=bm.edges[:], offset=bevel, segments=segments, profile=0.5, affect='EDGES')
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    obj = new_object(name, mesh, collection, material)
    obj.location = location
    finish_hard_surface(obj)
    return obj


def finish_hard_surface(obj):
    """Smooth bevels with flat main faces."""
    shade_smooth(obj.data)
    obj.modifiers.new("WeightedNormal", 'WEIGHTED_NORMAL').keep_sharp = True
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(island_margin=0.02)
    bpy.ops.object.mode_set(mode='OBJECT')


def build_dumbbell(rubber_material, metal, location):
    collection = new_collection("Prop_Dumbbell")
    bm = bmesh.new()
    lay_down = Matrix.Rotation(math.radians(90), 4, 'Y')
    height = 0.12 * math.cos(math.pi / 6)
    for side in (1, -1):
        geom = bmesh.ops.create_cone(bm, cap_ends=True, segments=6, radius1=0.12, radius2=0.12, depth=0.16,
                                     matrix=Matrix.Translation((0.19 * side, 0, height)) @ lay_down)
        edges = list({e for v in geom["verts"] for e in v.link_edges})
        bmesh.ops.bevel(bm, geom=edges, offset=0.022, segments=3, profile=0.5, affect='EDGES')
    bar = bmesh.ops.create_cone(bm, cap_ends=True, segments=20, radius1=0.032, radius2=0.032, depth=0.26,
                                matrix=Matrix.Translation((0, 0, height)) @ lay_down)["verts"]
    for face in {f for v in bar for f in v.link_faces}:
        face.material_index = 1
    lowest = min(v.co.z for v in bm.verts)
    bmesh.ops.translate(bm, verts=bm.verts[:], vec=(0, 0, -lowest))
    mesh = bpy.data.meshes.new("Prop_Dumbbell")
    bm.to_mesh(mesh)
    bm.free()
    obj = new_object("Prop_Dumbbell", mesh, collection, rubber_material)
    mesh.materials.append(metal)
    obj.location = location
    finish_hard_surface(obj)


# ------------------------------------------------------------------ scene
def build_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.unit_settings.system = 'METRIC'
    scene.unit_settings.scale_length = 1.0
    scene.unit_settings.length_unit = 'METERS'
    scene.render.fps = 30

    materials = {name: rubber("Rubber_" + name, hex_color(value)) for name, value in PALETTE.items()}
    materials["Shorts"] = rubber("Cloth_Charcoal", hex_color("2B2A33"), 0.60, 0.65)
    materials["Waistband"] = rubber("Cloth_Cream", hex_color("F4E9D8"), 0.58, 0.64)
    materials["EyeWhite"] = MaterialBuilder("Eye_White", hex_color("FBF7F0"), 0.45).mat
    materials["EyeBlack"] = MaterialBuilder("Eye_Black", hex_color("1B1A20"), 0.45).mat
    metal = brushed_metal()

    build_fighter(materials)
    bevelled_box("Arena_FloorTile", new_collection("Arena_FloorTile"), (2, 2, 0.2), painted_concrete(), (2.5, 0, 0), 0.025)
    bevelled_box("Arena_MetalPanel", new_collection("Arena_MetalPanel"), (2, 1, 0.1), metal, (5, 0, 0), 0.015)
    bevelled_box("Arena_WoodPlatform", new_collection("Arena_WoodPlatform"), (1.5, 1, 0.3), scuffed_wood(), (7.5, 0, 0), 0.02)
    bevelled_box("Arena_HazardStrip", new_collection("Arena_HazardStrip"), (2, 0.25, 0.06), hazard_stripe(), (10, 0, 0), 0.012)
    build_dumbbell(rubber("Rubber_Charcoal", hex_color("33303A")), metal, (-1.5, 0, 0))


def render_preview(path, resolution=(1500, 900)):
    """Fighter from the front, three-quarter and back, plus the KO and squint faces."""
    scene = bpy.context.scene
    fighter = bpy.data.collections["Fighter_Template"]
    stage = bpy.data.collections.new("_Preview")
    scene.collection.children.link(stage)

    def pose(x, angle, key=None, tint=None):
        mapping = {}
        for obj in fighter.objects:
            copy = obj.copy()
            copy.data = obj.data.copy()
            stage.objects.link(copy)
            mapping[obj] = copy
        for obj, copy in mapping.items():
            if copy.parent:
                copy.parent = mapping[obj.parent]
                copy.modifiers["Armature"].object = mapping[obj.parent]
            else:
                copy.location.x = x
                copy.rotation_euler.z = math.radians(angle)
            if key and copy.type == 'MESH' and copy.data.shape_keys:
                copy.data.shape_keys.key_blocks[key].value = 1
            if tint and copy.name.startswith("Fighter_Body"):
                copy.data.materials[0] = bpy.data.materials["Rubber_" + tint]

    pose(-1.8, 0)
    pose(-0.9, 35, None, "CobaltBlue")
    pose(0.0, 0, "EyesKO", "MarigoldYellow")
    pose(0.9, -30, "EyesSquint", "MintTeal")
    pose(1.8, 150, None, "PlumPurple")
    fighter.hide_render = True
    rows = [("Arena_FloorTile", (-4.2, 2.6, 0)), ("Arena_WoodPlatform", (-1.7, 2.5, 0)), ("Arena_MetalPanel", (0.6, 2.5, 0)),
            ("Arena_HazardStrip", (1.4, -1.1, 0)), ("Prop_Dumbbell", (-1.3, -0.9, 0))]
    home = {name: bpy.data.objects[name].location.copy() for name, _ in rows}
    for name, location in rows:
        bpy.data.objects[name].location = location

    floor = bpy.data.meshes.new("_floor")
    floor.from_pydata([(-30, -30, 0), (30, -30, 0), (30, 30, 0), (-30, 30, 0)], [], [(0, 1, 2, 3)])
    new_object("_floor", floor, stage, MaterialBuilder("_floor", hex_color("6B645E"), 0.8).mat)
    for name, energy, size, location, color in (("key", 500, 3, (-4, -5, 6), (1, 0.93, 0.85)), ("rim", 600, 2, (4, 5, 5), (0.75, 0.85, 1))):
        light = bpy.data.lights.new("_" + name, 'AREA')
        light.energy, light.size, light.color = energy, size, color
        obj = bpy.data.objects.new("_" + name, light)
        obj.location = location
        obj.rotation_euler = (Vector((0, 0, 0.6)) - Vector(location)).to_track_quat('-Z', 'Y').to_euler()
        stage.objects.link(obj)
    world = bpy.data.worlds.new("_world")
    if world.node_tree is None:
        world.use_nodes = True
    background = next(n for n in world.node_tree.nodes if n.type == 'BACKGROUND')
    background.inputs[0].default_value = (0.55, 0.6, 0.7, 1)
    background.inputs[1].default_value = 0.45
    scene.world = world
    camera = bpy.data.objects.new("_camera", bpy.data.cameras.new("_camera"))
    camera.data.lens = 50
    camera.location = (0, -6.6, 1.55)
    camera.rotation_euler = (Vector((0, 0, 0.65)) - camera.location).to_track_quat('-Z', 'Y').to_euler()
    stage.objects.link(camera)
    scene.camera = camera
    scene.render.engine = 'CYCLES'
    scene.cycles.samples = 48
    scene.cycles.use_denoising = True
    scene.render.resolution_x, scene.render.resolution_y = resolution
    scene.render.filepath = os.path.abspath(path)
    bpy.ops.render.render(write_still=True)


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else ([] if bpy.app.binary_path else sys.argv[1:])
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--out", required=True, help="where to save the .blend")
    parser.add_argument("--preview", help="also render a preview PNG (nothing from it is saved in the .blend)")
    args = parser.parse_args(argv)
    build_scene()
    out = os.path.abspath(args.out)
    os.makedirs(os.path.dirname(out), exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=out)
    print("Saved", out)
    if args.preview:
        render_preview(args.preview)


if __name__ == "__main__":
    main()
