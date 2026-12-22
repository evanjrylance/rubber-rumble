"""Batch export from Blender to the Unity project, with checks and optional texture baking.

Inside Blender (macOS path shown):
    /Applications/Blender.app/Contents/MacOS/Blender --background MyFile.blend \\
        --python Tools/Blender/export_to_unity.py -- --category characters --out Assets/_Project/Art --bake

With a pip-installed bpy, for one file or a folder of .blend files:
    python3 Tools/Blender/export_to_unity.py --blend Art/Source --category props --out Assets/_Project/Art

One export per top-level collection, or per object when it is not in a collection.
Result: <out>/<Characters|Arena|Props>/<Asset>/<Asset>.fbx plus baked PNGs.
The .blend file is never saved. All fixes happen on temporary copies.

Axes. Blender: fighter faces -Y, its own left is +X, up is +Z.
      FBX:     (x, z, -y), so it faces +Z with +Y up and left is still +X.
      Unity:   mirrors X on import, so it faces +Z and its left is -X.
"""
import argparse
import math
import os
import re
import struct
import sys
import traceback
import zlib

import bpy
import numpy as np
from mathutils import Matrix, Vector

CATEGORIES = {  # category: (name prefix, output folder)
    "characters": ("Fighter_", "Characters"),
    "arena": ("Arena_", "Arena"),
    "props": ("Prop_", "Props"),
}
ASSET_NAME = re.compile(r"^(Fighter|Arena|Prop)_[A-Z][A-Za-z0-9]*(_[A-Z0-9][A-Za-z0-9]*)*$")
ANIMATED_SUFFIX = "_Anim"  # arena pieces and props that move, for example Arena_Fan_Anim

BONE_PARENTS = {  # must match Scripts/Core/BoneId.cs
    "Hips": None, "Spine": "Hips", "Chest": "Spine", "Head": "Chest",
    "UpperArm_L": "Chest", "LowerArm_L": "UpperArm_L", "UpperArm_R": "Chest", "LowerArm_R": "UpperArm_R",
    "Thigh_L": "Hips", "Shin_L": "Thigh_L", "Thigh_R": "Hips", "Shin_R": "Thigh_R",
}
EYE_SHAPES = ("EyesSquint", "EyesKO")
GEOMETRY = {'MESH', 'CURVE', 'SURFACE', 'FONT', 'META'}
FLOOR_TOLERANCE = 0.01  # metres
ISLAND_GAP = 0.01  # space between UV islands as a fraction of the texture
BLENDER_TO_FBX = Matrix.Rotation(math.radians(-90), 4, 'X')  # (x, y, z) -> (x, z, -y)


class Report:
    def __init__(self, strict):
        self.strict, self.errors, self.warnings, self.written = strict, [], [], []

    def error(self, asset, text):
        self.errors.append(f"{asset}: {text}")

    def warn(self, asset, text):
        (self.errors if self.strict else self.warnings).append(f"{asset}: {text}")


class Asset:
    """One thing to export: a name and the source objects that make it up."""

    def __init__(self, name, objects, collection=None):
        self.name = name
        self.objects = [o for o in objects if not o.hide_render]
        self.geometry = [o for o in self.objects if o.type in GEOMETRY]
        self.armatures = [o for o in self.objects if o.type == 'ARMATURE']
        self.animated = name.endswith(ANIMATED_SUFFIX)
        roots = [o for o in self.objects if o.parent not in self.objects]
        named = [o for o in roots if o.name == name]
        root = (named or self.armatures or (roots if len(roots) == 1 else [None]))[0]
        self.pivot = root.matrix_world.translation.copy() if root else Vector(collection.instance_offset if collection else (0, 0, 0))


# --------------------------------------------------------------------------- finding and checking
def find_assets(scene, category, report):
    """Top-level collections and loose objects that belong to the category. Badly named ones are errors."""
    candidates = [Asset(c.name, c.all_objects, c) for c in scene.collection.children if not c.name.startswith("_")]
    for obj in scene.collection.objects:
        if obj.parent is None and not obj.name.startswith("_"):
            candidates.append(Asset(obj.name, [obj, *obj.children_recursive]))
    prefix = CATEGORIES[category][0]
    found = []
    for asset in candidates:
        if not asset.geometry and not asset.armatures:
            continue  # cameras, lights, empties
        if not ASSET_NAME.match(asset.name):
            report.error(asset.name, "bad name. Use Fighter_, Arena_ or Prop_ then PascalCase, for example Fighter_Bruiser. "
                                     "Start the name with _ to keep it out of exports.")
        elif asset.name.startswith(prefix):
            found.append(asset)
    return found


def check_scene(scene, report):
    units = scene.unit_settings
    if units.system != 'METRIC':
        report.error("Scene", f"unit system is {units.system}. Set Scene Properties > Units > Unit System to Metric.")
    if abs(units.scale_length - 1) > 1e-5:
        report.error("Scene", f"unit scale is {units.scale_length:g}. Set Scene Properties > Units > Unit Scale to 1.0.")


def check_common(asset, report):
    if not asset.geometry:
        report.error(asset.name, "has no visible mesh")
        return
    for obj in asset.objects:
        _, rotation, scale = obj.matrix_world.decompose()
        turned = rotation.angle > 1e-3 and 2 * math.pi - rotation.angle > 1e-3
        scaled = any(abs(s - 1) > 1e-4 for s in scale)
        if min(abs(s) for s in scale) < 1e-6:
            report.error(asset.name, f"object {obj.name} has a scale of zero")
        elif obj.type in GEOMETRY | {'ARMATURE'} and (turned or scaled):
            what = " and ".join(n for n, on in (("rotation", turned), ("scale", scaled)) if on)
            report.warn(asset.name, f"object {obj.name} has unapplied {what}. Applied on the exported copy; use Ctrl+A > Rotation & Scale to fix the source.")
    for obj in asset.geometry:
        if obj.type != 'MESH':
            continue
        if not obj.data.polygons and not obj.modifiers:
            report.error(asset.name, f"mesh {obj.name} has no faces")
        if obj.data.shape_keys and any(m.type != 'ARMATURE' and m.show_viewport for m in obj.modifiers):
            report.error(asset.name, f"mesh {obj.name} has blendshapes and modifiers. Apply every modifier except Armature first.")
        for slot in obj.material_slots:
            if slot.material and re.search(r"\.\d{3}$", slot.material.name):
                report.warn(asset.name, f"material {slot.material.name} looks like an accidental duplicate")


def check_character(asset, report):
    if len(asset.armatures) != 1:
        report.error(asset.name, f"needs exactly 1 armature, found {len(asset.armatures)}")
        return
    rig = asset.armatures[0]
    bones = {b.name: (b.parent.name if b.parent else None) for b in rig.data.bones}
    missing = [n for n in BONE_PARENTS if n not in bones]
    extra = [n for n in bones if n not in BONE_PARENTS]
    if missing:
        report.error(asset.name, "missing bones: " + ", ".join(missing))
    if extra:
        report.error(asset.name, "extra bones: " + ", ".join(extra) + ". Exactly the 12 contract bones are allowed.")
    for name, parent in BONE_PARENTS.items():
        if name in bones and bones[name] != parent:
            report.error(asset.name, f"bone {name} is parented to {bones[name] or 'nothing'}, expected {parent or 'nothing'}")
    for name in ("UpperArm_L", "Thigh_L"):
        if name in bones and (rig.matrix_world @ rig.data.bones[name].head_local).x <= asset.pivot.x:
            report.error(asset.name, f"{name} is on the -X side. The fighter must face -Y, which puts its own left at +X.")
    shapes = {k.name for o in asset.geometry if o.type == 'MESH' and o.data.shape_keys for k in o.data.shape_keys.key_blocks}
    for name in EYE_SHAPES:
        if name not in shapes:
            report.warn(asset.name, f"blendshape {name} not found, so the eyes will not react")


def check_built(asset, parts, category, baking, report):
    """Checks that need the final geometry (modifiers and transforms applied)."""
    lowest = min((v.co.z for p in parts for v in p.data.vertices), default=None)
    if lowest is None:
        report.error(asset.name, "is empty after applying modifiers")
        return
    if abs(lowest) > FLOOR_TOLERANCE:
        text = f"lowest point is {lowest:+.3f} m from the origin. Put the origin on the floor, under the model."
        (report.error if category == "characters" else report.warn)(asset.name, text)
    if category == "characters":
        for part in parts:
            groups = {g.index for g in part.vertex_groups if g.name in BONE_PARENTS}
            loose = sum(1 for v in part.data.vertices if not any(g.group in groups and g.weight > 0 for g in v.groups))
            if loose:
                report.error(asset.name, f"{loose} vertices of {part.name} are not weighted to any bone")
    for part in parts:
        if not baking and not part.data.uv_layers:
            report.warn(asset.name, f"{part.name.split('.')[0]} has no UV map. Use --bake, which makes one, or unwrap it.")


# --------------------------------------------------------------------------- copies
def rest_pose(asset):
    """Puts the rigs in rest pose so bone-parented parts are read where they belong. Returns an undo function."""
    before = [(a.data, a.data.pose_position) for a in asset.armatures]
    for data, _ in before:
        data.pose_position = 'REST'
    bpy.context.view_layer.update()
    return lambda: [setattr(data, "pose_position", value) for data, value in before]


def build_parts(asset, scene):
    """Copies every visible piece into the scratch scene as a plain mesh, pivot at the world origin."""
    undo = rest_pose(asset)
    placed = [(o, o.matrix_world.copy()) for o in asset.geometry]
    undo()
    bpy.context.view_layer.update()

    bpy.context.window.scene = scene
    to_origin = Matrix.Translation(-asset.pivot)
    parts = []
    for source, matrix in placed:
        part = source.copy()
        part.parent = None
        part.animation_data_clear()
        part.hide_viewport = False
        for modifier in [m for m in part.modifiers if m.type == 'ARMATURE']:
            part.modifiers.remove(modifier)
        scene.collection.objects.link(part)
        part.hide_set(False)
        part.matrix_world = to_origin @ matrix
        if source.type == 'MESH' and source.data.shape_keys:
            part.data = source.data.copy()
            part.data.shape_keys.animation_data_clear()
            part.show_only_shape_key = False
            for key in part.data.shape_keys.key_blocks:
                key.value = 0.0
        else:
            depsgraph = bpy.context.evaluated_depsgraph_get()
            mesh = bpy.data.meshes.new_from_object(part.evaluated_get(depsgraph), preserve_all_data_layers=True, depsgraph=depsgraph)
            if source.type == 'MESH':
                part.modifiers.clear()
                part.data = mesh
            else:  # curves and text become meshes
                bpy.data.objects.remove(part)
                part = bpy.data.objects.new(source.name, mesh)
                scene.collection.objects.link(part)
                part.matrix_world = to_origin @ matrix
        if source.parent_type == 'BONE' and source.parent in asset.armatures:
            part.vertex_groups.clear()
            part.vertex_groups.new(name=source.parent_bone).add(range(len(part.data.vertices)), 1.0, 'REPLACE')
        parts.append(part)
    bpy.context.view_layer.update()
    return parts


def apply_transform(part):
    matrix = part.matrix_world.copy()
    part.data.transform(matrix, shape_keys=True)
    if matrix.determinant() < 0:
        part.data.flip_normals()
    part.matrix_world = Matrix()


def select_only(objects, scene):
    for obj in scene.objects:
        obj.select_set(obj in objects)
    bpy.context.view_layer.objects.active = objects[0]


def join_parts(parts, scene):
    """One mesh per asset means one renderer in Unity."""
    for part in parts:  # differently named UV maps would otherwise stay separate
        if part.data.uv_layers:
            part.data.uv_layers.active.name = "UVMap"
    parts.sort(key=lambda p: p.data.shape_keys is None)  # the mesh with blendshapes leads
    if len(parts) > 1:
        select_only(parts, scene)
        bpy.ops.object.join()
    return parts[0]


def limit_weights(part):
    """Unity uses 4 bones per vertex. Keeps the strongest 4 and makes them add up to 1."""
    bone_groups = {g.index: g for g in part.vertex_groups if g.name in BONE_PARENTS}
    for vertex in part.data.vertices:
        weights = sorted(((g.weight, g.group) for g in vertex.groups if g.group in bone_groups), reverse=True)
        total = sum(w for w, _ in weights[:4])
        for rank, (weight, group) in enumerate(weights):
            if rank < 4 and total > 0:
                bone_groups[group].add([vertex.index], weight / total, 'REPLACE')
            else:
                bone_groups[group].remove([vertex.index])
    for group in [g for g in part.vertex_groups if g.name not in BONE_PARENTS]:
        part.vertex_groups.remove(group)


# --------------------------------------------------------------------------- character rig
def build_export_rig(asset, part, scene, source_scene):
    """Rebuilds the armature so that every node in Unity has zero rotation and scale 1.

    The data is turned into FBX axes and the object carries the opposite rotation, so the exporter
    writes an identity transform. Bones all point up, which gives them identity rest rotation too
    (Docs/CONTRACT.md). The bones in the .blend can point wherever is handy for posing.
    """
    source = asset.armatures[0]
    world = Matrix.Translation(-asset.pivot) @ source.matrix_world
    data = bpy.data.armatures.new(asset.name + "_Rig")
    rig = bpy.data.objects.new(asset.name, data)
    scene.collection.objects.link(rig)
    select_only([rig], scene)
    bpy.ops.object.mode_set(mode='EDIT')
    for name, parent in BONE_PARENTS.items():
        old = source.data.bones[name]
        bone = data.edit_bones.new(name)
        bone.head = BLENDER_TO_FBX @ world @ old.head_local
        bone.tail = bone.head + Vector((0, max(old.length * world.median_scale, 0.02), 0))
        bone.roll = 0.0
        if parent:
            bone.parent = data.edit_bones[parent]
    bpy.ops.object.mode_set(mode='OBJECT')
    rig.matrix_world = BLENDER_TO_FBX.inverted()

    part.data.transform(BLENDER_TO_FBX, shape_keys=True)
    part.parent = rig
    part.matrix_parent_inverse = Matrix()
    part.matrix_basis = Matrix()
    part.modifiers.new("Armature", 'ARMATURE').object = rig

    clips = bake_clips(source, rig, BLENDER_TO_FBX @ world, source_scene)
    return rig, clips


def rig_actions(source):
    """Actions with a slot that animates this rig's bones."""
    found = []
    for action in bpy.data.actions:
        for slot in action.slots:
            if slot.target_id_type not in {'OBJECT', 'UNSPECIFIED'}:
                continue
            curves = [c for layer in action.layers for strip in layer.strips
                      for bag in [strip.channelbag(slot)] if bag for c in bag.fcurves]
            bones = {m.group(1) for c in curves for m in [re.match(r'pose\.bones\["([^"]+)"\]', c.data_path)] if m}
            if bones and bones <= set(source.pose.bones.keys()):
                found.append((action, slot))
                break
    return found


def bake_clips(source, rig, to_fbx, source_scene):
    """Copies each action onto the export rig frame by frame. Returns the number of clips."""
    actions = rig_actions(source)
    if not actions:
        return 0
    animation = source.animation_data_create()
    old_action, old_slot, old_nla = animation.action, animation.action_slot, animation.use_nla
    old_frame, old_position = source_scene.frame_current, source.data.pose_position
    old_pose = {b.name: b.matrix_basis.copy() for b in source.pose.bones}
    window = bpy.context.window
    export_scene = window.scene
    window.scene = source_scene
    source.data.pose_position = 'POSE'
    rest_old = {n: source.data.bones[n].matrix_local for n in BONE_PARENTS}
    rest_new = {n: rig.data.bones[n].matrix_local for n in BONE_PARENTS}
    animation.use_nla = False
    target = rig.animation_data_create()
    try:
        for action, slot in actions:
            for bone in source.pose.bones:  # a clip must not inherit bones left posed by the previous one
                bone.matrix_basis = Matrix()
            animation.action, animation.action_slot = action, slot
            start, end = (int(round(f)) for f in action.frame_range)
            baked = bpy.data.actions.new("_" + action.name)
            target.action = baked
            last = {}
            for frame in range(start, end + 1):
                source_scene.frame_set(frame)
                posed = {n: to_fbx @ source.pose.bones[n].matrix @ rest_old[n].inverted() @ to_fbx.inverted() @ rest_new[n] for n in BONE_PARENTS}
                for name, parent in BONE_PARENTS.items():
                    parent_space = posed[parent] @ rest_new[parent].inverted() if parent else Matrix()
                    location, rotation, _ = ((parent_space @ rest_new[name]).inverted() @ posed[name]).decompose()
                    if name in last and last[name].dot(rotation) < 0:
                        rotation.negate()
                    last[name] = rotation.copy()
                    bone = rig.pose.bones[name]
                    bone.location, bone.rotation_quaternion = location, rotation
                    bone.keyframe_insert("rotation_quaternion", frame=frame)
                    bone.keyframe_insert("location", frame=frame)
            target.action = None
            track = target.nla_tracks.new()
            track.name = action.name
            strip = track.strips.new(action.name, start, baked)
            strip.name = action.name
            track.mute = False
    finally:
        animation.action = old_action
        if old_action:
            animation.action_slot = old_slot
        animation.use_nla = old_nla
        source.data.pose_position = old_position
        source_scene.frame_set(old_frame)
        for bone in source.pose.bones:
            bone.matrix_basis = old_pose[bone.name]
        window.scene = export_scene
    for bone in rig.pose.bones:
        bone.matrix_basis = Matrix()
    return len(actions)


# --------------------------------------------------------------------------- baking
def unwrap(parts, scene, keep_uvs):
    """Adds one non-overlapping UV map shared by all parts. Old UVs stay available while baking."""
    if keep_uvs and all(p.data.uv_layers for p in parts):
        return
    for part in parts:
        layer = part.data.uv_layers.new(name="UVMap_Bake", do_init=False)
        if layer is None:
            raise RuntimeError(f"{part.name} already has 8 UV maps, remove one")
        part.data.uv_layers.active = layer
    select_only(parts, scene)
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.reveal()
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=math.radians(66), margin_method='FRACTION', island_margin=ISLAND_GAP, correct_aspect=False)
    bpy.ops.object.mode_set(mode='OBJECT')


def drop_old_uvs(part):
    layers = part.data.uv_layers
    keep = layers.active.name
    for name in [l.name for l in layers if l.name != keep]:
        layers.remove(layers[name])
    layers.active.name = "UVMap"


class BakeMaterial:
    """A throwaway copy of a material that can send one Principled input to an Emission shader."""

    def __init__(self, material, asset, report):
        if material:
            self.material = material.copy()
        else:
            self.material = bpy.data.materials.new("_default")
        if self.material.node_tree is None:
            self.material.use_nodes = True
        self.tree = self.material.node_tree
        nodes = self.tree.nodes
        self.output = next((n for n in nodes if n.type == 'OUTPUT_MATERIAL' and n.is_active_output), None) or nodes.new("ShaderNodeOutputMaterial")
        links = self.output.inputs["Surface"].links
        self.shader = links[0].from_node if links else None
        if self.shader is None or self.shader.type != 'BSDF_PRINCIPLED':
            report.warn(asset.name, f"material {self.material.name} is not a plain Principled BSDF, baking its viewport colour only")
            self.shader = nodes.new("ShaderNodeBsdfPrincipled")
            self.shader.inputs["Base Color"].default_value = self.material.diffuse_color
            self.shader.inputs["Roughness"].default_value = self.material.roughness
            self.shader.inputs["Metallic"].default_value = self.material.metallic
            self.tree.links.new(self.shader.outputs[0], self.output.inputs["Surface"])
        self.emission = nodes.new("ShaderNodeEmission")
        self.target = nodes.new("ShaderNodeTexImage")

    def glows(self):
        strength, color = self.shader.inputs["Emission Strength"], self.shader.inputs["Emission Color"]
        return (strength.is_linked or strength.default_value > 0) and (color.is_linked or max(color.default_value[:3]) > 0)

    def show(self, socket_name):
        """None restores the real shader."""
        links = self.tree.links
        if socket_name is None:
            links.new(self.shader.outputs[0], self.output.inputs["Surface"])
            return
        source, target = self.shader.inputs[socket_name], self.emission.inputs["Color"]
        for link in list(target.links):
            links.remove(link)
        if source.is_linked:
            links.new(source.links[0].from_socket, target)
        elif source.type == 'RGBA':
            target.default_value = source.default_value
        else:
            target.default_value = (*[source.default_value] * 3, 1)
        if socket_name == "Emission Color" and not self.glows():
            links.remove(target.links[0]) if target.links else None
            target.default_value = (0, 0, 0, 1)
        links.new(self.emission.outputs[0], self.output.inputs["Surface"])

    def aim(self, image):
        self.target.image = image
        for node in self.tree.nodes:
            node.select = node == self.target
        self.tree.nodes.active = self.target


def bake_maps(asset, parts, scene, folder, size, samples, report):
    """Bakes to <Asset>_Albedo, _Normal, _MaskMap and, only when something glows, _Emission."""
    cache = {}
    for part in parts:
        if not part.data.materials:
            part.data.materials.append(None)
        for slot in part.material_slots:
            key = slot.material.name if slot.material else ""
            if key not in cache:
                cache[key] = BakeMaterial(slot.material, asset, report)
            slot.link = 'DATA'
        if part.data.users > 1:
            part.data = part.data.copy()
        for i, material in enumerate(part.data.materials):
            part.data.materials[i] = cache[material.name if material else ""].material
    materials = list(cache.values())

    scene.render.engine = 'CYCLES'
    scene.cycles.device = 'CPU'
    scene.cycles.use_denoising = False
    if scene.world is None:
        scene.world = bpy.data.worlds.new("_bake")
    settings = scene.render.bake
    settings.use_selected_to_active = False
    settings.margin = max(1, int(size * ISLAND_GAP / 2.5))  # wider would paint over neighbouring islands
    settings.target = 'IMAGE_TEXTURES'
    settings.normal_space = 'TANGENT'
    settings.normal_r, settings.normal_g, settings.normal_b = 'POS_X', 'POS_Y', 'POS_Z'  # OpenGL, what Unity expects
    select_only(parts, scene)

    def bake(kind, socket=None, srgb=False, sample_count=1, fill=(0, 0, 0, 0)):
        image = bpy.data.images.new("_bake", size, size, alpha=True, float_buffer=False)
        image.alpha_mode = 'CHANNEL_PACKED'
        image.colorspace_settings.name = 'sRGB' if srgb else 'Non-Color'
        image.generated_color = fill
        for material in materials:
            material.show(socket)
            material.aim(image)
        scene.cycles.samples = sample_count
        bpy.ops.object.bake(type=kind, use_clear=False)
        pixels = np.empty(size * size * 4, dtype=np.float32)
        image.pixels.foreach_get(pixels)
        bpy.data.images.remove(image)
        return pixels.reshape(size, size, 4)

    def fill_gaps(pixels):
        """Average colour between UV islands, so distant mip levels do not pick up dark edges."""
        covered = pixels[..., 3] > 0.5
        if covered.any():
            pixels[~covered] = pixels[covered].mean(axis=0)
        return pixels

    albedo = fill_gaps(bake('EMIT', "Base Color", srgb=True))
    roughness = fill_gaps(bake('EMIT', "Roughness"))
    metallic = fill_gaps(bake('EMIT', "Metallic"))
    normal = bake('NORMAL', sample_count=4, fill=(0.5, 0.5, 1, 1))
    # Eyes that change shape would leave dark patches on whatever they covered, so they sit out the AO bake.
    movable = [p for p in parts if p.data.shape_keys]
    still = [p for p in parts if not p.data.shape_keys]
    if movable and still:
        select_only(still, scene)
        for part in movable:
            part.hide_render = True
    occlusion = bake('AO', sample_count=samples, fill=(1, 1, 1, 1))
    if movable and still:
        for part in movable:
            part.hide_render = False
        select_only(parts, scene)
    mask = np.stack([metallic[..., 0], occlusion[..., 0], np.zeros((size, size)), 1 - roughness[..., 0]], axis=-1)

    maps = {"Albedo": albedo[..., :3], "Normal": normal[..., :3], "MaskMap": mask}
    if any(m.glows() for m in materials):
        maps["Emission"] = bake('EMIT', "Emission Color", srgb=True)[..., :3]
    for suffix, pixels in maps.items():
        path = os.path.join(folder, f"{asset.name}_{suffix}.png")
        write_png(path, pixels)
        report.written.append(path)

    final = bpy.data.materials.new(asset.name)  # Unity finds the maps through this name
    for part in parts:
        part.data.materials.clear()
        part.data.materials.append(final)
        part.data.polygons.foreach_set("material_index", [0] * len(part.data.polygons))
        drop_old_uvs(part)


def write_png(path, pixels):
    """Plain PNG writer. Keeps RGB untouched where alpha is 0, which the mask map depends on."""
    data = np.flipud(np.clip(np.rint(pixels * 255), 0, 255).astype(np.uint8))
    height, width, channels = data.shape
    rows = np.concatenate([np.zeros((height, 1), np.uint8), data.reshape(height, -1)], axis=1).tobytes()

    def chunk(kind, body):
        return struct.pack(">I", len(body)) + kind + body + struct.pack(">I", zlib.crc32(kind + body))
    header = struct.pack(">IIBBBBB", width, height, 8, {3: 2, 4: 6}[channels], 0, 0, 0)
    with open(path, "wb") as file:
        file.write(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", header) + chunk(b"IDAT", zlib.compress(rows, 6)) + chunk(b"IEND", b""))


# --------------------------------------------------------------------------- writing files
def write_fbx(path, objects, scene, apply_transform_option, animation):
    select_only(objects, scene)
    bpy.ops.export_scene.fbx(
        filepath=path, check_existing=False, use_selection=True, object_types={'ARMATURE', 'MESH', 'EMPTY'},
        global_scale=1.0, apply_unit_scale=True, apply_scale_options='FBX_SCALE_ALL',  # 1 unit = 1 m, node scale 1
        axis_forward='-Z', axis_up='Y', use_space_transform=True, bake_space_transform=apply_transform_option,
        mesh_smooth_type='FACE', use_mesh_modifiers=False, use_tspace=False, use_custom_props=False,
        add_leaf_bones=False, primary_bone_axis='Y', secondary_bone_axis='X', armature_nodetype='NULL',
        bake_anim=animation is not None, bake_anim_use_all_actions=False, bake_anim_use_nla_strips=animation == "strips",
        bake_anim_use_all_bones=True, bake_anim_force_startend_keying=True, bake_anim_simplify_factor=0.0,
        path_mode='STRIP', embed_textures=False)


def write_obj(path, part, scene):
    select_only([part], scene)
    bpy.ops.wm.obj_export(filepath=path, check_existing=False, export_selected_objects=True, forward_axis='NEGATIVE_Z', up_axis='Y',
                          apply_modifiers=False, export_materials=True, export_smooth_groups=True, path_mode='STRIP')


def export_asset(asset, category, args, source_scene, report):
    window = bpy.context.window
    scene = bpy.data.scenes.new(asset.name)  # animated pieces get their clip name from this
    scene.render.fps, scene.render.fps_base = source_scene.render.fps, source_scene.render.fps_base
    scene.frame_start, scene.frame_end = source_scene.frame_start, source_scene.frame_end
    renamed = []
    try:
        parts = build_parts(asset, scene)
        errors_before = len(report.errors)
        if any(p.data.shape_keys for p in parts) and category != "characters" and args.format == "obj":
            report.error(asset.name, "OBJ cannot store blendshapes, use FBX")

        measured = [p.copy() for p in parts]  # checks look at world-space geometry, baking needs the original space
        for copy in measured:
            copy.data = copy.data.copy()
            apply_transform(copy)
        check_built(asset, measured, category, args.bake, report)
        for copy in measured:
            bpy.data.meshes.remove(copy.data)
        if len(report.errors) > errors_before or args.dry_run:
            return

        folder = os.path.join(args.out, CATEGORIES[category][1], asset.name)
        os.makedirs(folder, exist_ok=True)
        path = os.path.join(folder, f"{asset.name}.{args.format}")
        if args.bake:
            unwrap(parts, scene, args.keep_uvs)
            bake_maps(asset, parts, scene, folder, args.resolution, args.samples, report)

        def take_name(block, name):
            """The file must contain clean names, so originals step aside until the export is done."""
            holder = type(block).bl_rna and {bpy.types.Object: bpy.data.objects, bpy.types.Mesh: bpy.data.meshes,
                                             bpy.types.Material: bpy.data.materials}[type(block)]
            other = holder.get(name)
            if other and other != block:
                other.name = "_src_" + name
                renamed.append((other, name))
            block.name = name

        if args.bake:
            take_name(parts[0].data.materials[0], asset.name)

        if asset.animated and category != "characters":
            write_animated(path, asset, parts, scene, args, take_name)
        else:
            for part in parts:
                apply_transform(part)
            part = join_parts(parts, scene)
            if category == "characters":
                limit_weights(part)
                rig, clips = build_export_rig(asset, part, scene, source_scene)
                take_name(rig, asset.name)
                take_name(part, asset.name + "_Mesh")
                take_name(part.data, asset.name + "_Mesh")
                # Apply Transform must be off for rigs: it leaves bones and skin in different spaces.
                # build_export_rig already did the same job in a way that is safe for armatures.
                write_fbx(path, [rig, part], scene, False, "strips" if clips else None)
            else:
                take_name(part, asset.name)
                take_name(part.data, asset.name)
                if args.format == "obj":
                    write_obj(path, part, scene)
                else:
                    write_fbx(path, [part], scene, True, None)
        report.written.append(path)
    finally:
        window.scene = source_scene
        for obj in list(scene.objects):
            bpy.data.objects.remove(obj)
        bpy.data.scenes.remove(scene)
        for block, name in reversed(renamed):
            holder = {bpy.types.Object: bpy.data.objects, bpy.types.Mesh: bpy.data.meshes, bpy.types.Material: bpy.data.materials}[type(block)]
            if holder.get(name):
                holder[name].name = "_old"
            block.name = name


def write_animated(path, asset, parts, scene, args, take_name):
    """Moving arena pieces keep their separate objects, hierarchy and keyframes. One clip: the scene frame range."""
    by_source = dict(zip(asset.geometry, parts))
    if not args.bake:  # parts already hold the evaluated mesh; only names and links are left to do
        for part in parts:
            if part.data.uv_layers:
                part.data.uv_layers.active.name = "UVMap"
    everything = {}
    for source in asset.objects:
        if source in by_source:
            everything[source] = by_source[source]
        elif source.type == 'EMPTY':
            everything[source] = source.copy()
            scene.collection.objects.link(everything[source])
    for source, copy in everything.items():
        copy.parent = everything.get(source.parent)
        copy.matrix_parent_inverse = source.matrix_parent_inverse.copy()
        copy.matrix_basis = source.matrix_basis.copy()
        if source.animation_data and source.animation_data.action:
            data = copy.animation_data_create()
            data.action = source.animation_data.action
            data.action_slot = source.animation_data.action_slot
        take_name(copy, source.name)
    write_fbx(path, list(everything.values()), scene, True, "scene")


# --------------------------------------------------------------------------- command line
def process_file(args, report):
    scene = bpy.context.scene
    if bpy.context.object and bpy.context.object.mode != 'OBJECT':
        bpy.ops.object.mode_set(mode='OBJECT')
    label = os.path.basename(bpy.data.filepath) or "unsaved file"
    errors_before = len(report.errors)
    check_scene(scene, report)
    assets = find_assets(scene, args.category, report)
    if not assets and len(report.errors) == errors_before and not args.folder_mode:
        report.error(label, f"nothing to export. Name a top-level collection {CATEGORIES[args.category][0]}Something.")
    if any(e.startswith("Scene:") for e in report.errors[errors_before:]):
        return  # every size would be wrong
    for asset in assets:
        before = len(report.errors)
        check_common(asset, report)
        if args.category == "characters":
            check_character(asset, report)
        elif asset.armatures:
            report.error(asset.name, "armatures are only supported for characters")
        if asset.animated and args.category != "characters" and (asset.pivot.length > 1e-4 or args.format == "obj"):
            report.error(asset.name, "animated pieces must sit at the world origin and be exported as FBX")
        if len(report.errors) == before:
            export_asset(asset, args.category, args, scene, report)
            if len(report.errors) == before:
                print(f"[ok] {label}: {asset.name}" + (" (dry run, nothing written)" if args.dry_run else ""))


def parse_args():
    if "--" in sys.argv:
        argv = sys.argv[sys.argv.index("--") + 1:]
    else:
        argv = [] if bpy.app.binary_path else sys.argv[1:]
    parser = argparse.ArgumentParser(prog="export_to_unity.py", description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--category", required=True, choices=CATEGORIES)
    parser.add_argument("--out", required=True, help="the Unity folder Assets/_Project/Art")
    parser.add_argument("--blend", help=".blend file or a folder of them. Leave out to use the file Blender has open")
    parser.add_argument("--format", choices=("fbx", "obj"), default="fbx", help="obj is for static arena pieces and props only")
    parser.add_argument("--bake", action="store_true", help="bake Albedo, Normal and MaskMap textures with Cycles")
    parser.add_argument("--resolution", type=int, default=2048, help="baked texture size in pixels (default 2048)")
    parser.add_argument("--samples", type=int, default=64, help="ambient occlusion samples (default 64)")
    parser.add_argument("--keep-uvs", action="store_true", help="bake into your own UV map (it must not overlap)")
    parser.add_argument("--strict", action="store_true", help="treat warnings as errors")
    parser.add_argument("--dry-run", action="store_true", help="check only, write nothing")
    args = parser.parse_args(argv)
    if args.category == "characters" and args.format == "obj":
        parser.error("characters need FBX, because OBJ has no bones or blendshapes")
    if args.resolution < 16 or args.samples < 1:
        parser.error("--resolution must be at least 16 and --samples at least 1")
    args.out = os.path.abspath(args.out)
    args.folder_mode = bool(args.blend and os.path.isdir(args.blend))
    return args


def main():
    args = parse_args()
    report = Report(args.strict)
    if args.blend:
        if args.folder_mode:
            files = sorted(os.path.join(args.blend, f) for f in os.listdir(args.blend) if f.endswith(".blend"))
        else:
            files = [args.blend]
        if not files:
            report.error(args.blend, "no .blend files in this folder")
        for file in files:
            if not os.path.isfile(file):
                report.error(file, "file not found")
                continue
            bpy.ops.wm.open_mainfile(filepath=os.path.abspath(file), load_ui=False)
            process_file(args, report)
    else:
        process_file(args, report)

    print("\n==== Export summary ====")
    for path in report.written:
        print("  wrote  ", path)
    for text in report.warnings:
        print("  WARNING", text)
    for text in report.errors:
        print("  ERROR  ", text)
    print(f"{len(report.written)} files written, {len(report.warnings)} warnings, {len(report.errors)} errors")
    return 1 if report.errors else 0


if __name__ == "__main__":
    try:
        code = main()
    except SystemExit:
        raise
    except Exception:  # Blender would otherwise exit with 0
        traceback.print_exc()
        code = 1
    sys.stdout.flush()
    sys.exit(code)
