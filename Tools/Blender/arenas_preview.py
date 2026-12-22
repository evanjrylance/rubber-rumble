"""Cycles previews of the arenas, dressed and lit like ArenaBuilder and ArenaLook do it. Used by arenas.py --preview."""
import math
import os
import re

import bpy
from mathutils import Matrix, Vector

import toymesh

FIGHTERS = {
    "rooftop": ((-2.6, 0, 0.7, 120), (-1.5, 0, 0.2, -60), (1.0, 0, -2.6, 20), (3.8, 0, -0.6, -100), (0.1, 0, -0.7, 180)),
    "ring": ((-1.6, 0, 0.6, 110), (-0.5, 0, 0.3, -70), (1.9, 0, -1.6, 190), (2.4, 0, 1.6, -130), (-2.4, 0, -2.2, 60)),
    "crane": ((-0.6, 0, -1.4, 90), (0.6, 0, -1.3, -90), (-5.0, 0.6, 0.6, 110), (4.8, 0.9, 1.2, -120), (-0.7, 0.72, 3.05, 170)),
}
COLORS = (0xFB5607, 0x3A86FF, 0xFFBE0B, 0x2EC4B6, 0x8338EC)
VIEWS = {
    "rooftop": (((0.5, 5.6, -10.8), (0, -0.2, 0.6), 50), ((-7.6, 3.2, -7.2), (0.6, 0.4, 0.8), 55), ((6.8, 9.5, -7.4), (0, -0.5, 0.2), 50)),
    "ring": (((0, 5.4, -9.8), (0, 0.2, 0.8), 52), ((6.0, 2.4, -7.0), (-0.6, 0.8, 0.6), 55), ((-4.5, 9.0, -8.0), (0, -0.4, 0.3), 50)),
    "crane": (((0, 5.8, -11.0), (0, 0.5, 0.6), 54), ((-8.8, 3.6, -7.0), (0.6, 0.5, 0.6), 55), ((7.5, 8.5, -8.5), (0, -0.6, 0.4), 52)),
}


def lin(h):
    return [((int(h) >> s & 255) / 255) ** 2.2 for s in (16, 8, 0)] + [1]


def run(a, args):
    arena = next(n for n in VIEWS if n in args)
    out = args[args.index("--preview") + 1]
    view = int(args[args.index("--view") + 1]) if "--view" in args else 0
    width = int(args[args.index("--width") + 1]) if "--width" in args else 960
    samples = int(args[args.index("--samples") + 1]) if "--samples" in args else 24
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene

    def put(model, at=(0, 0, 0), rot=None):
        place = Matrix.Translation(a.U(*at)) @ (rot or Matrix())
        for o in a.build(model):
            o.matrix_world = place @ o.matrix_world

    def rails(name):
        for _, (x, y, z, yaw, _, _) in a.table(name, "Fence"):
            put("Rail", (x, y, z), a.turn(yaw=yaw))

    if arena == "rooftop":
        put("RooftopBase"); put("RooftopBackdrop"); put("Skyline", (0, -16, 0))
        for i, (_, v) in enumerate(a.table("RooftopSkylights", "Slab")):
            put("SkylightCracked" if i else "SkylightClear", v[:3])
        rails("RooftopRails")
        for _, (x, y, z, sx, sy, sz) in a.table("RooftopUnits", "Slab"):
            for i in range(2 if sx > 1.8 else 1):
                put("Fan", (x + ((i - 0.5) * 0.9 if sx > 1.8 else 0), y + sy / 2 - 0.05, z))
        at, rot = Vector((-5.3, 2.35, 4.3)), a.turn(yaw=80, pitch=12)
        m = Matrix.Translation(a.U(*at)) @ rot @ Matrix.Translation((0, 0.08, 0))
        for i in range(4):
            for o in a.build("Windsock%d" % (i + 1)):
                o.matrix_world = m @ o.matrix_world
            m = m @ Matrix.Translation((0, 0.26, 0)) @ a.turn(pitch=7)
    elif arena == "ring":
        put("RingBase"); put("Stadium")
        for i in range(4):
            put("Crowd%d" % (i + 1), (0, 0.05 * i, 0))
        half = a.ROPE * a.HALF_SIDE
        for i in range(8):
            r = a.turn(yaw=45 * i)
            for k in range(3):
                h = 0.95 * (0.38 + 0.29 * k)
                p = [r @ Vector((s * half, a.ROPE, 0)) for s in (-1, 1)]
                a.tube((p[0].x, h, p[0].y), (p[1].x, h, p[1].y), 0.035, "red" if k == 2 else "white")
    else:
        put("CraneBase"); put("CraneBackdrop"); put("Skyline", (0, -34, 0))
        rails("CraneRails")
        for name, row in a.table("CranePlanks", "Board"):
            mid, rot, length, _, w = a.board(row)
            if name.endswith("Back 4"):
                continue
            put("PlankWide" if w > 1 else "PlankNarrow", tuple(mid), rot)
        ang = math.radians(-24)
        lane = 0.5
        put("Cables", (0, 9, lane), Matrix.Rotation(-ang, 4, "Y"))
        put("Beam", (math.sin(ang) * 8, 9 - math.cos(ang) * 8, lane))

    # Fighters for scale.
    with bpy.data.libraries.load(os.path.join(toymesh.ROOT, "../../ArtSource/Fighter_Template.blend")) as (src, dst):
        dst.objects = ["Fighter_Body", "Fighter_Eyes"]
    body, eyes = dst.objects
    for (x, y, z, yaw), color in zip(FIGHTERS[arena], COLORS):
        for part in (body, eyes):
            o = part.copy()
            o.data = part.data.copy()
            o.modifiers.clear()
            o.parent = None
            scene.collection.objects.link(o)
            o.matrix_world = Matrix.Translation(a.U(x, y, z)) @ a.turn(yaw=yaw) @ Matrix.Rotation(math.pi, 4, "Z")
            if part is body:
                m = o.data.materials[0].copy()
                m.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = lin(color)
                m.diffuse_color = lin(color)
                for link in list(m.node_tree.nodes["Principled BSDF"].inputs["Base Color"].links):
                    m.node_tree.links.remove(link)
                o.data.materials[0] = m

    # Mood from ArenaPlan.
    rows = re.findall(r"new Mood\((.*?)\),\n", a.PLAN)
    index = ("rooftop", "ring", "crane").index(arena)
    top, horizon, bottom, sun, strength, pitch, yaw, amb_top, amb_side, amb_bottom, fog, fog_start, fog_end = a.numbers(rows[index])

    def light(kind, color, energy, matrix, **kw):
        data = bpy.data.lights.new("L", kind)
        data.color = lin(color)[:3]
        data.energy = energy
        for k, v in kw.items():
            setattr(data, k, v)
        o = bpy.data.objects.new("L", data)
        scene.collection.objects.link(o)
        o.matrix_world = matrix
        return o

    def direction(pitch, yaw):
        # Blender lights shine along local -Z.
        return a.turn(yaw=yaw, pitch=pitch) @ Matrix.Rotation(math.radians(90), 4, "X")

    light("SUN", sun, strength * math.pi, direction(pitch, yaw), angle=0.03)
    # Unity point light intensity i gives i/d^2; Blender watts give P/(4 pi^2 d^2) times pi for the albedo-only look.
    watts = 4 * math.pi * math.pi
    if arena == "rooftop":
        light("SUN", 0x7FA0FF, 0.55 * math.pi, direction(28, 160)).data.use_shadow = False
        light("POINT", 0xFF6FA8, 14 * watts, Matrix.Translation(a.U(6.5, 4.5, 7.5)), shadow_soft_size=0.5)
        light("POINT", 0xFFB65C, 2 * watts, Matrix.Translation(a.U(-2.2, 0.7, -1.5)), shadow_soft_size=0.4)
    elif arena == "ring":
        light("SUN", 0x86A6FF, 0.5 * math.pi, direction(30, 165)).data.use_shadow = False
        for x, c in ((-7.5, 0xFF5FA2), (7.5, 0x47D7E8)):
            p = a.U(x, 7.5, 4)
            light("SPOT", c, 170 * watts, Matrix.Translation(p) @ (a.U(-x * 0.1, 0, 0) - p).to_track_quat("-Z", "Y").to_matrix().to_4x4(), spot_size=math.radians(46), spot_blend=0.5)
    else:
        light("SUN", 0xFFD9A6, 0.35 * math.pi, direction(25, 150)).data.use_shadow = False
        light("POINT", 0xFFC46B, 7 * watts, Matrix.Translation(a.U(5.4, 3, 3)), shadow_soft_size=0.3)

    world = bpy.data.worlds.new("W")
    scene.world = world
    world.use_nodes = True
    n, l = world.node_tree.nodes, world.node_tree.links
    n.clear()
    geo, sep = n.new("ShaderNodeTexCoord"), n.new("ShaderNodeSeparateXYZ")
    l.new(geo.outputs["Generated"], sep.inputs[0])

    def ramp(stops):
        mapr, r = n.new("ShaderNodeMapRange"), n.new("ShaderNodeValToRGB")
        mapr.inputs[1].default_value = -1
        l.new(sep.outputs["Z"], mapr.inputs[0]); l.new(mapr.outputs[0], r.inputs[0])
        while len(r.color_ramp.elements) < len(stops):
            r.color_ramp.elements.new(0.5)
        for e, (p, c) in zip(r.color_ramp.elements, stops):
            e.position, e.color = p, lin(c)
        bg = n.new("ShaderNodeBackground")
        l.new(r.outputs[0], bg.inputs[0])
        return bg

    sky = ramp([(0.33, bottom), (0.5, horizon), (0.66, top), (0.9, top)])
    amb = ramp([(0.1, amb_bottom), (0.5, amb_side), (0.9, amb_top)])
    path, mix, wout = n.new("ShaderNodeLightPath"), n.new("ShaderNodeMixShader"), n.new("ShaderNodeOutputWorld")
    l.new(path.outputs["Is Camera Ray"], mix.inputs[0]); l.new(amb.outputs[0], mix.inputs[1]); l.new(sky.outputs[0], mix.inputs[2]); l.new(mix.outputs[0], wout.inputs[0])

    # Fog: every arena material fades to the fog colour with distance, like Unity's linear fog.
    for m in bpy.data.materials:
        if not m.node_tree or "Principled BSDF" not in m.node_tree.nodes:
            continue
        mn, ml = m.node_tree.nodes, m.node_tree.links
        o = next((x for x in mn if x.type == "OUTPUT_MATERIAL"), None)
        if o is None:
            continue
        cam, rng, em, mx, lp, mul = (mn.new("ShaderNode" + k) for k in ("CameraData", "MapRange", "Emission", "MixShader", "LightPath", "Math"))
        mul.operation = "MULTIPLY"
        rng.inputs[1].default_value, rng.inputs[2].default_value = fog_start, fog_end
        em.inputs[0].default_value = lin(fog)
        ml.new(cam.outputs["View Distance"], rng.inputs[0]); ml.new(rng.outputs[0], mul.inputs[0]); ml.new(lp.outputs["Is Camera Ray"], mul.inputs[1])
        if "--backfaces" in args:  # shows in green what Unity would not draw
            gm, wrong, pick = mn.new("ShaderNodeNewGeometry"), mn.new("ShaderNodeEmission"), mn.new("ShaderNodeMixShader")
            wrong.inputs[0].default_value = (0, 1, 0, 1)
            ml.new(gm.outputs["Backfacing"], pick.inputs[0]); ml.new(mx.outputs[0], pick.inputs[1]); ml.new(wrong.outputs[0], pick.inputs[2])
            last = pick
        else:
            last = mx
        ml.new(mul.outputs[0], mx.inputs[0]); ml.new(mn["Principled BSDF"].outputs[0], mx.inputs[1]); ml.new(em.outputs[0], mx.inputs[2]); ml.new(last.outputs[0], o.inputs[0])

    (cx, cy, cz), target, fov = VIEWS[arena][view]
    data = bpy.data.cameras.new("C")
    data.sensor_fit, data.angle = "VERTICAL", math.radians(fov)
    cam = bpy.data.objects.new("C", data)
    scene.collection.objects.link(cam)
    p = a.U(cx, cy, cz)
    cam.matrix_world = Matrix.Translation(p) @ (a.U(*target) - p).to_track_quat("-Z", "Y").to_matrix().to_4x4()
    data.clip_end = 400
    scene.camera = cam
    r = scene.render
    r.engine = "CYCLES"
    r.resolution_x, r.resolution_y = width, width * 9 // 16
    r.threads_mode, r.threads = "FIXED", 3
    scene.cycles.samples = samples
    scene.cycles.use_denoising = True
    scene.cycles.max_bounces = 3
    scene.view_settings.view_transform = "Standard"
    scene.view_settings.exposure = 0.0
    r.image_settings.file_format = "PNG"
    r.filepath = out
    bpy.ops.render.render(write_still=True)
