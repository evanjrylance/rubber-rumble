"""Export and Blender previews for characters.py."""
import math
import os
import struct

import numpy as np

import charkit as K

ROOT = os.path.normpath(os.path.join(K.HERE, "../../Assets/_Project/Resources/Models/Characters"))
UNIT = 6e-5  # metres per step of a 16-bit coordinate


def _table():
    import __main__ as c
    return c


# ------------------------------------------------------------------ export (format read by Characters/CharacterModel.cs)

def _mesh_bytes(name, m, origin, skinned):
    """Vertices are split by normal, colour and weights. Submeshes: one per material kind that is used."""
    colors = _table().COLORS
    index = {n: i for i, n in enumerate(colors)}
    normals = K.corner_normals(m)
    pos = np.round((m.v - origin) / UNIT).astype(int)
    if np.abs(pos).max() > 32767:
        raise ValueError(name + " is too big")
    nor = np.round(normals * 127).astype(int)
    order = np.argsort(-m.w, axis=1)[:, :4]
    wt = np.take_along_axis(m.w, order, 1)
    wt = np.round(wt / wt.sum(1, keepdims=True) * 255).astype(int)
    wt[:, 0] += 255 - wt.sum(1)
    order[wt == 0] = 0
    lookup, verts, parts = {}, [], {}
    for t, tri in enumerate(m.f.tolist()):
        if len({tuple(pos[i]) for i in tri}) < 3:
            continue
        c = index[m.c[t]]
        out = parts.setdefault(colors[m.c[t]][1] if skinned else 2, [])  # a face is one gloss material
        for k, i in enumerate(tri):
            key = (*pos[i], *nor[t, k], c, *order[i], *wt[i])
            j = lookup.get(key)
            if j is None:
                j = lookup[key] = len(verts)
                verts.append(key)
            out.append(j)
    v = np.array(verts)
    if len(v) > 65535:
        raise ValueError(name + " has too many vertices")
    b = bytes([len(name)]) + name.encode() + struct.pack("<iBB", len(v), 1 if skinned else 0, len(parts))
    b += v[:, :3].astype("<i2").tobytes() + v[:, 3:6].astype("i1").tobytes() + v[:, 6].astype("u1").tobytes()
    if skinned:
        b += v[:, 7:11].astype("u1").tobytes() + v[:, 11:15].astype("u1").tobytes()
    for kind, idx in sorted(parts.items()):
        b += struct.pack("<Bi", kind, len(idx)) + np.array(idx, "<u2").tobytes()
    return b, len(v), sum(len(i) for i in parts.values()) // 3, len(parts)


def export_all(looks):
    c = _table()
    os.makedirs(ROOT, exist_ok=True)
    table = open(os.path.join(K.HERE, "../../Assets/_Project/Scripts/Characters/CharacterTable.cs")).read()
    for L in looks:
        if f"0x{L.skin:06X}, 0x{L.accent:06X}" not in table:
            raise ValueError(f"{L.name}: body colours differ from CharacterTable.cs")
    with open(os.path.join(ROOT, "Palette.bytes"), "wb") as f:
        f.write(bytes([len(c.COLORS)]) + b"".join(struct.pack(">I", h)[1:] for h, _ in c.COLORS.values()))
    for L in looks:
        outfit = L.outfit()
        blocks = [_mesh_bytes("Outfit", outfit, np.zeros(3), True)]
        info = blocks[0][1:]
        faces = 0
        for n in c.FACES:
            for prefix, m in zip(("Face", "Pupils"), c.build_face(n, L.face)):
                if m is not None:
                    blocks.append(_mesh_bytes(prefix + n, m, K.HEAD, False))
                    faces += blocks[-1][2] if n == "Normal" else 0
        data = b"CHR1" + bytes([len(L.springs)])
        for p, pos, tip, stiff, damp, grav, limit, behind in L.springs:
            data += struct.pack("<B10fB", p, *pos, *tip, stiff, damp, grav, limit, int(behind))
        data += bytes([len(blocks)]) + b"".join(b[0] for b in blocks)
        with open(os.path.join(ROOT, L.name + ".bytes"), "wb") as f:
            f.write(data)
        print(f"{L.name}: outfit {info[0]} vertices, {info[1]} triangles, {info[2]} materials, {len(L.springs)} springs, face {faces} triangles, {len(data) // 1024} KB")


# ------------------------------------------------------------------ poses (Euler degrees like Unity, per bone)

POSES = {
    "stand": {"UpperArm_L": (-4, 0, -12), "UpperArm_R": (-4, 0, 12), "LowerArm_L": (-16, 0, 0), "LowerArm_R": (-16, 0, 0)},
    "guard": {"UpperArm_L": (-50, 0, -22), "UpperArm_R": (-42, 0, 24), "LowerArm_L": (-100, 0, 0), "LowerArm_R": (-108, 0, 0), "Chest": (6, 14, 0), "Head": (0, -12, 0),
              "Thigh_L": (-24, 0, -8), "Shin_L": (24, 0, 0), "Thigh_R": (14, 0, 10), "Shin_R": (14, 0, 0)},
    "punch": {"UpperArm_L": (-20, 0, -125), "UpperArm_R": (-85, 0, 10), "LowerArm_R": (-10, 0, 0), "LowerArm_L": (-35, 0, 0), "Thigh_R": (-60, 0, 10), "Shin_R": (80, 0, 0),
              "Thigh_L": (15, 0, -8), "Shin_L": (25, 0, 0), "Chest": (12, -20, 6), "Spine": (14, -10, 0), "Head": (-12, 20, -10)},
    "victory": {"UpperArm_L": (-10, 0, -150), "UpperArm_R": (-10, 0, 150), "LowerArm_L": (-20, 0, 0), "LowerArm_R": (-20, 0, 0), "Head": (-8, 0, 6), "Thigh_L": (0, 0, -12), "Thigh_R": (0, 0, 12), "Chest": (-6, 0, 0)},
    "bend": {"Spine": (38, 0, 0), "Chest": (30, 20, 10), "Head": (-30, 20, 0), "Thigh_L": (-80, 0, -15), "Shin_L": (100, 0, 0), "Thigh_R": (30, 0, 20), "Shin_R": (60, 0, 0),
             "UpperArm_L": (-90, 0, -80), "UpperArm_R": (50, 0, 60), "LowerArm_L": (-60, 0, 0), "LowerArm_R": (-60, 0, 0)},
}


def matrices(L, pose):
    a = POSES[pose]
    R, T, rest = [], [], []
    for i in range(12 + len(L.springs)):
        if i < 12:
            parent, local, r = K.PARENT[i], K.LOCAL[i], K.rot(*a.get(K.BONES[i], (0, 0, 0)))
        else:
            parent, local, r = L.springs[i - 12][0], L.springs[i - 12][1], np.eye(3)
        if parent < 0:
            R.append(r); T.append(local); rest.append(local)
        else:
            R.append(R[parent] @ r); T.append(T[parent] + R[parent] @ local); rest.append(rest[parent] + local)
    return np.array(R), np.array(T), np.array(rest)


def skin(m, M, normals=None):
    R, T, rest = M
    k = len(R)
    w = m.w[:, :k]
    v = sum(w[:, i:i + 1] * ((m.v - rest[i]) @ R[i].T + T[i]) for i in range(k))
    return v


# ------------------------------------------------------------------ rendering

def _material(name, hexa, kind):
    import bpy
    found = bpy.data.materials.get(name)
    if found:
        return found
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    b = m.node_tree.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = [((hexa >> s & 255) / 255) ** 2.2 for s in (16, 8, 0)] + [1]
    b.inputs["Roughness"].default_value = (.58, .34, .3)[kind]
    b.inputs["Metallic"].default_value = (0, .75, 0)[kind]
    return m


def _object(m, M, at, yaw, colors, smooth_normals=None):
    import bpy
    v = skin(m, M)
    posed = K.Mesh(v, m.f, m.c, m.w)
    n = K.corner_normals(posed)
    c, s = math.cos(yaw), math.sin(yaw)
    Y = np.array([[c, 0, s], [0, 1, 0], [-s, 0, c]])
    v = v @ Y.T + (at[0], at[1], at[2])
    n = n @ Y.T
    me = bpy.data.meshes.new("m")
    me.from_pydata(v[:, [0, 2, 1]].tolist(), [], m.f[:, ::-1].tolist())
    names = sorted(set(m.c))
    for x in names:
        me.materials.append(_material(x if x not in ("skin", "accent") else x + str(colors[x][0]), *colors[x]))
    me.polygons.foreach_set("material_index", [names.index(x) for x in m.c])
    me.shade_smooth()
    me.normals_split_custom_set([tuple(q) for q in n[:, ::-1][:, :, [0, 2, 1]].reshape(-1, 3)])
    o = bpy.data.objects.new("o", me)
    bpy.context.scene.collection.objects.link(o)


def fighter(L, face, pose, yaw, at):
    c = _table()
    colors = dict(c.COLORS, skin=(L.skin, 0), accent=(L.accent, 0))
    M = matrices(L, pose)
    low = min(skin(K.Body.get(), M)[:, 1])
    at = (at[0], at[1] - low, at[2])
    F, P = c.build_face(face, L.face)
    for m in (K.Body.get(), L.outfit(), F, P):
        if m is not None:
            _object(m, M, at, math.radians(yaw), colors)


def scene(width, height, centre, distance, lens=60, samples=24, floor=0x7C7068, elevation=9):
    import bpy
    from mathutils import Vector
    S = bpy.context.scene
    bpy.ops.mesh.primitive_plane_add(size=400)
    bpy.context.object.data.materials.append(_material("floor", floor, 0))

    def sun(e, col, r, ang):
        l = bpy.data.lights.new("l", "SUN")
        l.energy, l.color, l.angle = e, col, ang
        o = bpy.data.objects.new("l", l)
        o.rotation_euler = [math.radians(x) for x in r]
        S.collection.objects.link(o)
    sun(3.1, (1, .91, .78), (48, 0, 145), .15)
    sun(2.2, (.55, .75, 1), (-62, 0, 155), .06)
    w = bpy.data.worlds.new("w")
    S.world = w
    w.use_nodes = True
    w.node_tree.nodes["Background"].inputs[0].default_value = (.36, .38, .46, 1)
    w.node_tree.nodes["Background"].inputs[1].default_value = .8
    cam = bpy.data.cameras.new("c")
    o = bpy.data.objects.new("c", cam)
    S.collection.objects.link(o)
    S.camera = o
    cam.lens = lens
    e = math.radians(elevation)
    c = Vector(centre)
    o.location = c + Vector((0, math.cos(e) * distance, math.sin(e) * distance))
    o.rotation_euler = (c - o.location).to_track_quat("-Z", "Y").to_euler()
    S.render.engine = "CYCLES"
    S.cycles.device = "CPU"
    S.cycles.samples = samples
    S.cycles.use_denoising = True
    S.render.resolution_x, S.render.resolution_y = width, height
    S.view_settings.view_transform = "Standard"


def _finish(path):
    import bpy
    S = bpy.context.scene
    S.render.filepath = os.path.abspath(path)
    if path.endswith("jpg"):
        S.render.image_settings.file_format = "JPEG"
        S.render.image_settings.quality = 92
    bpy.ops.render.render(write_still=True)


def render(path, entries, zoom="body"):
    """entries: (look, face, pose, yaw). A row of five, more rows behind it going up."""
    import bpy
    bpy.ops.wm.read_factory_settings(use_empty=True)
    n = len(entries)
    cols = min(n, 5)
    rows = (n + cols - 1) // cols
    head = zoom == "head"
    dx, dy = (.95, 1.0) if head else (1.12, 2.05)
    # The camera looks along -Y (towards the faces), so x grows to its left: the first entry is on the left.
    for i, (L, face, pose, yaw) in enumerate(entries):
        x = ((cols - 1) / 2 - i % cols) * dx
        up = (rows - 1 - i // cols) * dy
        fighter(L, face, pose, yaw, (x, up, 0))
    w = 340 * cols
    h = int((340 / dx * dy + (0 if head else 20)) * rows)
    span = cols * dx
    dist = span * 60 / 36 * 1.02 if w >= h else span * 60 / 36 * 1.02 * h / w
    mid = (rows - 1) * dy / 2 + (1.24 if head else .86)
    scene(w, h, (0, 0, mid), dist, elevation=5)
    if rows > 1 or head:
        for o in list(bpy.data.objects):
            if o.name.startswith("Plane"):
                bpy.data.objects.remove(o)
    _finish(path)


def sheet(path, looks):
    """The line-up: two staggered rows, everyone with a face and pose of their own."""
    import bpy
    bpy.ops.wm.read_factory_settings(use_empty=True)
    cast = {"ElLuchador": ("Victory", "victory", -12), "ChefSlam": ("Normal", "stand", -14), "GrannyKnuckles": ("Effort", "guard", 10), "CaptainQuack": ("Victory", "stand", -16), "SirBonk": ("Normal", "guard", 0),
            "DiscoDan": ("Victory", "victory", -6), "ProfessorPow": ("Panic", "stand", 12), "BigfootBob": ("Normal", "stand", 0), "NinjaNoodle": ("Effort", "guard", -28), "RoboRuckus": ("Normal", "stand", 14)}
    for i, L in enumerate(looks):
        back = i % 2
        x = (4.5 - i) * .84
        fighter(L, *cast[L.name], (x, .0, -1.15 if back else 0))
    scene(1800, 660, (0, -.3, .86), 14.6, 56, 48, elevation=12)
    _finish(path)
