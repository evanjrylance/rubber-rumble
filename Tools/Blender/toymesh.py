"""Writes Blender objects as .bytes meshes for ModelLibrary (Assets/_Project/Resources/Models).

Model in metres, Z up, with the FRONT of the object looking along +Y. One Blender unit is one Unity metre.
Blender X/Y/Z become Unity X/Z/Y, so +Y is Unity's forward. Material names must exist in ToyMaterials.cs.

    import sys; sys.path.append("Tools/Blender")
    import toymesh
    toymesh.export([obj, ...], "Items/TrashCan")        # joins the objects, applies modifiers and transforms
    toymesh.material("steel")                           # gets or creates a preview material with the game colour
"""
import os
import re
import struct

import bpy

ROOT = os.path.normpath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "../../Assets/_Project"))
_palette = None


def palette():
    """name -> (hex, smoothness, metallic, glow), read from ToyMaterials.cs so that there is one source."""
    global _palette
    if _palette is None:
        text = open(os.path.join(ROOT, "Scripts/Core/ToyMaterials.cs")).read()
        _palette = {}
        for name, args in re.findall(r'\["(\w+)"\]\s*=\s*new Spec\(([^)]*)\)', text):
            v = [a.strip().rstrip("f") for a in args.split(",")]
            _palette[name] = (int(v[0], 16),) + tuple(float(x) for x in (v[1:] + ["0.35", "0", "0"][len(v) - 1:]))
    return _palette


def material(name):
    found = bpy.data.materials.get(name)
    if found:
        return found
    hexa, smooth, metal, glow = palette()[name]
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    b = m.node_tree.nodes["Principled BSDF"]
    lin = [((hexa >> s & 255) / 255) ** 2.2 for s in (16, 8, 0)] + [1]
    b.inputs["Base Color"].default_value = lin
    b.inputs["Roughness"].default_value = 1 - smooth
    b.inputs["Metallic"].default_value = metal
    if glow > 0:
        b.inputs["Emission Color"].default_value = lin
        b.inputs["Emission Strength"].default_value = glow
    return m


def export(objects, path):
    """Returns (vertices, triangles). Raises when a material is unknown or the mesh is too big for 16-bit indices."""
    depsgraph = bpy.context.evaluated_depsgraph_get()
    vertices, lookup, parts = [], {}, {}
    for obj in objects:
        ev = obj.evaluated_get(depsgraph)
        mesh = ev.to_mesh()
        mesh.calc_loop_triangles()
        world = obj.matrix_world
        normal_matrix = world.to_3x3().inverted_safe().transposed()
        mirrored = world.determinant() < 0
        uv = mesh.uv_layers.active
        for tri in mesh.loop_triangles:
            slot = obj.material_slots[tri.material_index].material if obj.material_slots else None
            name = slot.name.split(".")[0] if slot else "white"
            if name not in palette():
                raise ValueError(f"{obj.name}: material '{name}' is not in ToyMaterials.cs")
            corners = []
            for loop in tri.loops:
                p = world @ mesh.vertices[mesh.loops[loop].vertex_index].co
                n = (normal_matrix @ mesh.corner_normals[loop].vector).normalized()
                t = uv.data[loop].uv if uv else (0.0, 0.0)
                key = tuple(round(x, 5) for x in (p.x, p.z, p.y, n.x, n.z, n.y, t[0], t[1]))
                if key not in lookup:
                    lookup[key] = len(vertices)
                    vertices.append(key)
                corners.append(lookup[key])
            # Unity's front faces run clockwise.
            parts.setdefault(name, []).extend(corners if mirrored else corners[::-1])
        ev.to_mesh_clear()
    if len(vertices) > 65535:
        raise ValueError(f"{path}: {len(vertices)} vertices, the limit is 65535")

    out = os.path.join(ROOT, "Resources/Models", path + ".bytes")
    os.makedirs(os.path.dirname(out), exist_ok=True)
    with open(out, "wb") as f:
        f.write(b"TOY1" + struct.pack("<ii", len(vertices), len(parts)))
        for a, b in ((0, 3), (3, 6), (6, 8)):
            for v in vertices:
                f.write(struct.pack("<%df" % (b - a), *v[a:b]))
        for name, indices in parts.items():
            f.write(bytes([len(name)]) + name.encode() + struct.pack("<i", len(indices)))
            f.write(struct.pack("<%dH" % len(indices), *indices))
    return len(vertices), sum(len(i) for i in parts.values()) // 3
