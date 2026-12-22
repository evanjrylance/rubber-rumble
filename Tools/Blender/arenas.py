"""Models the three arenas from the numbers in ArenaPlan.cs and writes them to Resources/Models/Arenas.

    python3 Tools/Blender/arenas.py                     # exports everything
    python3 Tools/Blender/arenas.py rooftop --preview /tmp/roof.png [--view 0|1|2] [--no-export]

All helpers take Unity coordinates (X right, Y up, Z forward, yaw clockwise from above) and convert them.
"""
import math
import os
import random
import re
import sys

import bpy
from mathutils import Matrix, Quaternion, Vector

sys.path.append(os.path.dirname(os.path.abspath(__file__)))
import toymesh  # noqa: E402

# ---------------------------------------------------------------------------- numbers from the game

PLAN = open(os.path.join(toymesh.ROOT, "Scripts/Arenas/ArenaPlan.cs")).read()


def numbers(text):
    return [float(int(x, 16)) if x.startswith("0x") else float(x.rstrip("f")) for x in re.findall(r"0x[0-9A-Fa-f]+|-?\d+\.?\d*f?", text)]


def table(name, kind):
    body = re.search(name + r" =\s*\{(.*?)\n        \};", PLAN, re.S).group(1) + "\n"
    rows = []
    for line in re.findall(r"new " + kind + r"\((.*?)\),?\n", body):
        label = re.match(r'"([^"]+)", ', line)
        rows.append((label.group(1) if label else "", numbers(line[label.end():] if label else line)))
    return rows


def const(name):
    return float(re.search(r"\b" + name + r" = (-?[\d.]+)f", PLAN).group(1))


APRON, ROPE = const("ApronApothem"), const("RopeApothem")
POST_R, POST_H = const("PostRadius"), const("PostHeight")
HALF_SIDE = math.tan(math.radians(22.5))

# ---------------------------------------------------------------------------- building blocks

parts = []  # objects of the model that is being built


def U(x, y, z):
    return Vector((x, z, y))


def turn(yaw=0, pitch=0, roll=0):
    """Unity Euler angles as a Blender matrix."""
    def axis(a, v):
        return Quaternion(v, -math.radians(a)).to_matrix().to_4x4()
    return axis(yaw, (0, 0, 1)) @ axis(pitch, (1, 0, 0)) @ axis(roll, (0, 1, 0))


def look(direction):
    """Local +Y (Unity forward) points along a Unity direction."""
    return U(*direction).to_track_quat("Y", "Z").to_matrix().to_4x4()


def add(verts, faces, mat, at=(0, 0, 0), rot=None, smooth=True, bevel=0.0, seg=2):
    mesh = bpy.data.meshes.new("part")
    mesh.from_pydata([tuple(v) for v in verts], [], faces)
    mesh.materials.append(toymesh.material(mat))
    if smooth:
        mesh.shade_smooth()
    obj = bpy.data.objects.new("part", mesh)
    bpy.context.collection.objects.link(obj)
    obj.matrix_world = Matrix.Translation(U(*at)) @ (rot or Matrix())
    if bevel > 0:
        m = obj.modifiers.new("Bevel", "BEVEL")
        m.width, m.segments, m.limit_method, m.angle_limit = bevel, seg, "ANGLE", math.radians(40)
        m.harden_normals = True
    parts.append(obj)
    return obj


CUBE = [(-1, -1, -1), (1, -1, -1), (1, 1, -1), (-1, 1, -1), (-1, -1, 1), (1, -1, 1), (1, 1, 1), (-1, 1, 1)]
CUBE_FACES = [(3, 2, 1, 0), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)]


def box(at, size, mat, bevel=0.03, seg=2, rot=None, **kw):
    sx, sy, sz = size
    bevel = min(bevel, min(size) * 0.45)
    return add([(x * sx / 2, y * sz / 2, z * sy / 2) for x, y, z in CUBE], CUBE_FACES, mat, at, rot, bevel > 0, bevel, seg, **kw)


def plate(at, size, mat, rot=None):
    """Flat box without bevels, for lines and paint."""
    return box(at, size, mat, 0, rot=rot)


def lathe(profile, mat, at=(0, 0, 0), rot=None, n=16, smooth=True, bevel=0.0, start=0.0):
    """Profile = (radius, height) from bottom to top, around the vertical axis."""
    verts, faces = [], []
    for r, h in profile:
        for i in range(n):
            a = start + 2 * math.pi * i / n
            verts.append((r * math.cos(a), r * math.sin(a), h))
    for k in range(len(profile) - 1):
        for i in range(n):
            j = (i + 1) % n
            faces.append((k * n + i, k * n + j, (k + 1) * n + j, (k + 1) * n + i))
    if profile[0][0] > 1e-4:
        faces.append(tuple(range(n))[::-1])
    if profile[-1][0] > 1e-4:
        faces.append(tuple((len(profile) - 1) * n + i for i in range(n)))
    return add(verts, faces, mat, at, rot, smooth, bevel)


def cyl(at, r, h, mat, rot=None, n=14, bevel=0.02, r2=None, seg=2):
    """Cylinder standing on its centre."""
    o = lathe([(r, -h / 2), (r2 if r2 is not None else r, h / 2)], mat, at, rot, n, True, min(bevel, r * 0.5))
    if o.modifiers:
        o.modifiers[0].segments = seg
    return o


def tube(a, b, r, mat, n=8, caps=True):
    a, b = Vector(a), Vector(b)
    d = b - a
    rot = U(*d).to_track_quat("Z", "Y").to_matrix().to_4x4()
    h = d.length
    p = [(r, -h / 2), (r, h / 2)]
    if caps:
        p = [(r * 0.6, -h / 2 - r * 0.5)] + p + [(r * 0.6, h / 2 + r * 0.5)]
    return lathe(p, mat, (a + b) / 2, rot, n)


def ball(at, r, mat, n=12, squash=(1, 1, 1), rot=None):
    k = max(4, n // 2)
    p = [(math.sin(math.pi * i / k) * r if 0 < i < k else 0.0001, -math.cos(math.pi * i / k) * r) for i in range(k + 1)]
    o = lathe(p, mat, at, (rot or Matrix()) @ Matrix.Diagonal((squash[0], squash[2], squash[1], 1)), n)
    return o


def torus(at, R, r, mat, n=24, k=8, rot=None):
    verts, faces = [], []
    for i in range(n):
        a = 2 * math.pi * i / n
        for j in range(k):
            b = 2 * math.pi * j / k
            verts.append(((R + r * math.cos(b)) * math.cos(a), (R + r * math.cos(b)) * math.sin(a), r * math.sin(b)))
            faces.append((i * k + j, (i + 1) % n * k + j, (i + 1) % n * k + (j + 1) % k, i * k + (j + 1) % k))
    return add(verts, faces, mat, at, rot)


def polygon(points, mat, at=(0, 0, 0), rot=None, height=0.0, bevel=0.0):
    """Flat shape from (x, z) points, counterclockwise seen from above, optionally thick (downward)."""
    n = len(points)
    if height <= 0:
        return add([(x, z, 0) for x, z in points], [tuple(range(n))], mat, at, rot, False)
    verts = [(x, z, 0) for x, z in points] + [(x, z, -height) for x, z in points]
    faces = [tuple(range(n)), tuple(range(2 * n - 1, n - 1, -1))] + [(i, n + i, n + (i + 1) % n, (i + 1) % n) for i in range(n)]
    return add(verts, faces, mat, at, rot, bevel > 0, bevel)


def ring_flat(at, r0, r1, mat, n=48, start=0.0, sweep=2 * math.pi):
    verts, faces = [], []
    closed = sweep > 6.28
    m = n if closed else n + 1
    for i in range(m):
        a = start + sweep * i / n
        verts += [(r0 * math.cos(a), r0 * math.sin(a), 0), (r1 * math.cos(a), r1 * math.sin(a), 0)]
    for i in range(n):
        j = (i + 1) % m
        faces.append((2 * i, 2 * i + 1, 2 * j + 1, 2 * j))
    return add(verts, faces, mat, at, None, False)


def disc(at, r, mat, rot, n=7):
    """Upright flat disc that looks along Unity's forward of rot."""
    return add([(r * math.cos(2 * math.pi * i / n), 0, r * 1.25 * math.sin(2 * math.pi * i / n)) for i in range(n)], [tuple(range(n))[::-1]], mat, at, rot, False)


def octagon(apothem):
    r = apothem / math.cos(math.radians(22.5))
    return [(r * math.cos(math.radians(22.5 + 45 * i)), r * math.sin(math.radians(22.5 + 45 * i))) for i in range(8)]


def windows(cx, cz, w, d, y0, y1, rng, lit=0.35, inset=0.02, sides="NSEW", cell=(1.5, 2.0), size=(0.7, 1.0), mat="window_lit", dark=None):
    """Lit windows on the walls of a block, all in one mesh."""
    groups = {mat: ([], []), dark: ([], [])}
    for side in sides:
        length = w if side in "NS" else d
        cols, rows = int((length - 0.6) / cell[0]), int((y1 - y0 - 0.8) / cell[1])
        if cols < 1 or rows < 1:
            continue
        for c in range(cols):
            for r in range(rows):
                on = rng.random() < lit
                if not on and dark is None:
                    continue
                verts, faces = groups[mat if on else dark]
                u, y = (c - (cols - 1) / 2) * cell[0], y1 - 0.9 - r * cell[1]
                q = []
                for du, dy in ((-1, -1), (1, -1), (1, 1), (-1, 1)):
                    a, h = u + du * size[0] / 2, y + dy * size[1] / 2
                    q.append({"S": (cx + a, cz - d / 2 - inset, h), "N": (cx - a, cz + d / 2 + inset, h),
                              "E": (cx + w / 2 + inset, cz + a, h), "W": (cx - w / 2 - inset, cz - a, h)}[side])
                k = len(verts)
                verts += q
                faces.append((k, k + 1, k + 2, k + 3))
    for m, (verts, faces) in groups.items():
        if m and faces:
            add(verts, faces, m, smooth=False)


def board(row):
    ax, ay, az, bx, by, bz, width, thick = row
    a, b = Vector((ax, ay, az)), Vector((bx, by, bz))
    d = b - a
    yaw = math.degrees(math.atan2(d.z, d.x)) * -1
    rise = math.degrees(math.asin(d.y / d.length))
    rot = turn(yaw=yaw) @ Quaternion((0, 1, 0), -math.radians(rise)).to_matrix().to_4x4()
    up = rot.to_3x3() @ Vector((0, 0, 1))
    mid = (a + b) / 2 - Vector((up.x, up.z, up.y)) * thick / 2
    return mid, rot, d.length, thick, width


# ---------------------------------------------------------------------------- rooftop

def string_lights(a, b, sag, count):
    a, b = Vector(a), Vector(b)
    def at(t):
        p = a.lerp(b, t)
        p.y -= sag * 4 * t * (1 - t)
        return p
    pts = [at(i / 14) for i in range(15)]
    for p, q in zip(pts, pts[1:]):
        tube(p, q, 0.014, "black", 4, False)
    for i in range(count):
        p = at((i + 0.5) / count)
        cyl((p.x, p.y - 0.05, p.z), 0.03, 0.06, "black", n=6, bevel=0)
        ball((p.x, p.y - 0.13, p.z), 0.065, "glow_warm", 8)


def rooftop_base():
    for _, (x, y, z, sx, sy, sz) in table("RooftopFloor", "Slab"):
        box((x, y, z), (sx, sy, sz), "roof", 0)
    # Big soft tiles: thin raised lines that nobody feels.
    holes = [(v[0], v[2], v[3], v[5]) for _, v in table("RooftopSkylights", "Slab")]
    def free(x, z):
        return all(abs(x - hx) > w / 2 or abs(z - hz) > d / 2 for hx, hz, w, d in holes)
    for i in range(-3, 4):
        runs, start = [], -4.5
        for hx, hz, w, d in sorted(holes, key=lambda h: h[1]):
            if abs(i * 1.55 - hx) < w / 2:
                runs.append((start, hz - d / 2))
                start = hz + d / 2
        for a, b in runs + [(start, 4.5)]:
            plate((i * 1.55, 0.002, (a + b) / 2), (0.045, 0.006, b - a), "roof_line")
    for i in range(-2, 3):
        runs, start = [], -5.5
        for hx, hz, w, d in sorted(holes):
            if abs(i * 1.55 - hz) < d / 2:
                runs.append((start, hx - w / 2))
                start = hx + w / 2
        for a, b in runs + [(start, 5.5)]:
            plate(((a + b) / 2, 0.002, i * 1.55), (b - a, 0.006, 0.045), "roof_line")
    # A painted face instead of a landing pad.
    c = (0.15, 0.009, -1.05)
    ring_flat(c, 1.12, 1.3, "roof_paint")
    for s in (-1, 1):
        polygon([(c[0] + s * 0.38 + 0.13 * math.cos(a), c[2] + 0.3 + 0.21 * math.sin(a)) for a in [k * math.pi / 8 for k in range(16)]], "roof_paint", (0, c[1], 0))
    ring_flat((c[0], c[1], c[2] - 0.02), 0.62, 0.78, "roof_paint", 24, math.pi * 1.08, math.pi * 0.84)

    for name, (x, y, z, sx, sy, sz) in table("RooftopParapets", "Slab"):
        box((x, y - 0.03, z), (sx - 0.02, sy - 0.05, sz - 0.05), "parapet", 0.03)
        box((x, y + sy / 2 - 0.05, z), (sx, 0.1, sz), "roof_paint", 0.045)
    # Cornice and facade with windows. The street is far below.
    for s in (-1, 1):
        box((0, -0.32, s * 4.55), (11.3, 0.26, 0.3), "parapet", 0.08)
        box((s * 5.55, -0.32, 0), (0.3, 0.26, 9.3), "parapet", 0.08)
        plate((0, -8.4, s * 4.4), (10.8, 14.8, 0.1), "brick")
        plate((s * 5.35, -8.4, 0), (0.1, 14.8, 8.8), "brick")
    rng = random.Random(4)
    windows(0, 0, 10.85, 8.95, -15, -1.0, rng, 0.5, 0.06, "NSEW", (1.7, 2.3), (0.95, 1.3), dark="building_near")
    # Rooms under the skylights.
    for hx, hz, w, d in holes:
        for s in (-1, 1):
            plate((hx + s * (w / 2 + 0.03), -2.9, hz), (0.06, 3.4, d + 0.1), "wood")
            plate((hx, -2.9, hz + s * (d / 2 + 0.03)), (w + 0.1, 3.4, 0.06), "wood")
            box((hx + s * (w / 2 + 0.02), -0.05, hz), (0.13, 0.13, d + 0.3), "steel_dark", 0.03)
            box((hx, -0.05, hz + s * (d / 2 + 0.02)), (w + 0.3, 0.13, 0.13), "steel_dark", 0.03)
        plate((hx, -4.6, hz), (w, 0.1, d), "red")
        box((hx, -4.35, hz), (1.0, 0.35, 1.45), "white", 0.12)
        box((hx, -4.15, hz + 0.45), (0.8, 0.18, 0.4), "cream", 0.08)
        box((hx, -4.17, hz - 0.3), (1.04, 0.12, 0.85), "teal", 0.05)
        ball((hx + 0.6, -3.5, hz + 0.6), 0.12, "glow_warm", 8)

    for name, (x, y, z, sx, sy, sz) in table("RooftopUnits", "Slab"):
        box((x, y - 0.03, z), (sx, sy - 0.06, sz), "hvac", 0.09, 3)
        box((x, 0.06, z), (sx + 0.04, 0.12, sz + 0.04), "steel_dark", 0.03)
        for k in range(5):
            box((x, 0.24 + k * 0.12, z - sz / 2 - 0.005), (sx - 0.35, 0.055, 0.05), "steel_dark", 0.02, 1)
        box((x + sx / 2 - 0.16, y + 0.2, z - sz / 2), (0.12, 0.12, 0.04), "glow_red" if "Middle" in name else "green", 0.02, 1)
        two = sx > 1.8
        for i in range(2 if two else 1):
            fx = x + ((i - 0.5) * 0.9 if two else 0)
            torus((fx, y + sy / 2 - 0.045, z), 0.41, 0.045, "steel_dark", 24, 6)
            cyl((fx, y + sy / 2 - 0.12, z), 0.4, 0.06, "black", n=20, bevel=0)
    # Pipes and a mushroom vent hug the corner unit.
    tube((-3.1, 0.12, 4.02), (-2.75, 0.12, 4.02), 0.07, "brass")
    # Windsock pole, light poles, bulbs along the back.
    wx, wy, wz = [float(v) for v in re.search(r"WindsockFoot = new Vector3\((-?[\d.]+)f, (-?[\d.]+)f, (-?[\d.]+)f", PLAN).groups()]
    cyl((wx, wy + 0.95, wz), 0.045, 1.95, "white", n=10)
    ball((wx, wy + 1.98, wz), 0.075, "red", 10)
    cyl((wx, wy + 0.03, wz), 0.13, 0.08, "steel_dark")
    cyl((5.3, 1.5, 4.3), 0.045, 2.1, "white", n=10)
    ball((5.3, 2.58, 4.3), 0.075, "red", 10)
    string_lights((wx, wy + 1.7, wz), (5.3, 2.45, 4.3), 0.55, 15)
    string_lights((5.3, 2.45, 4.3), (5.33, 0.5, -0.95), 0.25, 8)
    # Plants on the parapet corners.
    for x, z in ((4.7, 4.33), (-5.33, 1.3), (5.33, -3.95)):
        lathe([(0.1, 0.45), (0.15, 0.68), (0.165, 0.68), (0.165, 0.74), (0.13, 0.74)], "brick", (x, 0, z), n=12)
        for k in range(5):
            a = k * 1.256
            ball((x + 0.09 * math.cos(a), 0.83 + 0.05 * (k % 2), z + 0.09 * math.sin(a)), 0.1, "green", 8, (1, 1.2, 1))


def rooftop_backdrop():
    rng = random.Random(11)
    def block(x, z, w, d, top, mat="building_near", sides="S", lit=0.4):
        box((x, (top - 16) / 2, z), (w, top + 16, d), mat, 0.12, 1)
        box((x, top + 0.12, z), (w + 0.3, 0.35, d + 0.3), "building_mid", 0.08, 1)
        windows(x, z, w, d, max(-15, top - 13), top - 0.4, rng, lit, 0.03, sides, (1.35, 1.9), (0.75, 1.05), dark=None)
    block(-12.5, 12.5, 7, 6, 1.4, sides="SE")
    block(-4, 15.5, 7, 6, -1.6, "building_mid")
    block(4.6, 14, 7.5, 6, 0.2, sides="SW")
    block(13.5, 12, 7, 7, 3.6, "building_mid", "SW")
    block(-15.5, 2.5, 7, 7.5, -0.4, "building_mid", "E")
    block(15.8, 1.5, 7, 7.5, -1.2, sides="W")
    block(-16, -8, 7, 7, -4.5, sides="E")
    block(16, -9, 7, 7, -5, "building_mid", "W")
    block(0, -17, 14, 6, -8, sides="N")
    # Water tower.
    x, z, y = -11.8, 11.6, 1.6
    for sx in (-1, 1):
        for sz in (-1, 1):
            tube((x + sx * 1.0, y, z + sz * 1.0), (x + sx * 0.75, y + 2.2, z + sz * 0.75), 0.09, "wood_dark", 6)
    tube((x - 1, y + 0.3, z - 1), (x + 0.8, y + 2.0, z - 0.8), 0.05, "wood_dark", 6)
    tube((x + 1, y + 0.3, z - 1), (x - 0.8, y + 2.0, z - 0.8), 0.05, "wood_dark", 6)
    lathe([(1.3, 2.2), (1.4, 2.3), (1.32, 4.4), (1.5, 4.4), (1.42, 4.6), (0.12, 5.6), (0.0001, 5.75)], "wood", (x, y, z), n=20)
    for h in (2.75, 3.4, 4.05):
        torus((x, y + h, z), 1.375, 0.05, "steel_dark", 24, 5)
    # The neon doughnut on the roof next door.
    x, y, z = 5.2, 4.3, 12.2
    face = turn(pitch=-90)
    for s in (-1, 1):
        tube((x + s * 1.2, 0.3, z + 0.35), (x + s * 1.0, 3.2, z + 0.25), 0.1, "steel_dark", 6)
        tube((x + s * 1.2, 0.3, z + 1.6), (x + s * 0.9, 4.0, z + 0.35), 0.07, "steel_dark", 6)
    torus((x, y, z), 1.35, 0.62, "wood", 28, 10, face)
    torus((x, y, z - 0.13), 1.35, 0.57, "neon_pink", 28, 10, face)
    for k in range(18):
        a = k * 2.399
        r = 1.35 + 0.28 * math.sin(k * 1.7)
        box((x + r * math.cos(a), y + r * math.sin(a), z - 0.68 + abs(r - 1.35) * 0.28), (0.28, 0.1, 0.08), ("glow_white", "yellow", "teal", "glow_blue")[k % 4], 0.03, 1, turn(roll=k * 47))
    # Billboard with a big boxing glove.
    x, y, z = 13, 6.0, 9.2
    rot = turn(yaw=28)
    def on(px, py, pz=0.0):
        v = rot @ Vector((px, pz, 0))
        return (x + v.x, y + py, z + v.y)
    box(on(0, 0), (5, 2.8, 0.2), "purple", 0.08, 2, rot)
    box(on(0, 0, -0.06), (4.7, 2.5, 0.15), "cream", 0.06, 2, rot)
    ball(on(-0.55, 0.05, -0.12), 0.85, "red", 16, (1.1, 0.95, 0.25), rot)
    ball(on(0.0, 0.52, -0.16), 0.36, "red", 12, (1.3, 0.8, 0.4), rot)
    box(on(0.85, -0.08, -0.14), (0.62, 1.1, 0.16), "white", 0.07, 2, rot)
    for k in range(7):
        a = math.radians(105 + k * 25)
        box(on(-0.55 + 1.35 * math.cos(a), 0.05 + 1.15 * math.sin(a), -0.13), (0.42, 0.11, 0.05), "orange", 0.03, 1, rot @ turn(roll=-math.degrees(a)))
    for s in (-1.6, 1.6):
        tube(on(s, -1.4, 0.1), on(s, -2.6, 0.1), 0.1, "steel_dark", 6)
        ball(on(s, -1.55, -0.6), 0.1, "glow_warm", 8)
    # Antennas, chimneys and a line of washing.
    for ax, ay, az, h in ((-3.2, -1.4, 13.4, 2.6), (15, 3.8, 13, 2.2), (-14.8, -0.2, 3, 1.8)):
        tube((ax, ay, az), (ax, ay + h, az), 0.05, "steel_dark", 6)
        for k in range(3):
            tube((ax - 0.5 + k * 0.1, ay + h - 0.3 * k - 0.1, az), (ax + 0.5 - k * 0.1, ay + h - 0.3 * k - 0.1, az), 0.03, "steel_dark", 5)
    tube((-6.6, 1.2, 13.2), (-1.4, 1.0, 13.2), 0.025, "black", 5)
    for px in (-6.6, -1.4):
        tube((px, -1.5, 13.2), (px, 1.25, 13.2), 0.05, "wood_dark", 6)
    for k, m in enumerate(("teal", "cream", "orange", "pink", "yellow")):
        box((-5.8 + k * 0.92, 0.72, 13.2), (0.66, 0.72 + 0.2 * (k % 2), 0.06), m, 0.03, 1)
    # Streets.
    plate((0, -16, 0), (60, 0.1, 60), "building_near")
    for s in (-1, 1):
        plate((s * 8.6, -15.9, 0), (3.6, 0.1, 60), "asphalt")
        plate((0, -15.9, s * 9.5), (60, 0.1, 5), "asphalt")
        for k in range(-6, 7):
            box((s * 9.2, -15.6, k * 4.2), (0.9, 0.5, 1.7), ("red", "yellow", "teal", "cream")[k % 4], 0.15, 1)
            ball((s * 9.0, -15.6, k * 4.2 - 0.9), 0.12, "glow_warm", 6)


def skyline():
    rng = random.Random(7)
    for ring, (radius, count, low, high, mat, lit) in enumerate(((40, 24, 9, 22, "building_mid", 0.3), (62, 28, 14, 32, "building_far", 0.16))):
        for i in range(count):
            a = 2 * math.pi * (i + rng.uniform(-0.25, 0.25)) / count
            r = radius + rng.uniform(-5, 5)
            w, d = rng.uniform(5.5, 9.5), rng.uniform(5, 8)
            h = rng.uniform(low, high)
            before = len(parts)
            box((0, h / 2, 0), (w, h, d), mat, 0)
            style = rng.randrange(4)
            top = h
            if style == 0:
                box((0, h + 1.2, 0), (w * 0.62, 2.4, d * 0.62), mat, 0)
                top += 2.4
                box((0, h + 3, 0), (w * 0.3, 1.4, d * 0.3), mat, 0)
            elif style == 1:
                lathe([(w * 0.42, h), (w * 0.38, h + 1.5), (w * 0.2, h + 2.8), (0.001, h + 3.4)], mat, n=10)
            elif style == 2:
                lathe([(w * 0.6, h), (0.05, h + w * 0.6), (0.05, h + w * 0.6 + 3)], mat, n=4, start=math.pi / 4, smooth=False)
            windows(0, 0, w, d, max(2, h - 22), h - 0.3, rng, lit, 0.05, "S", (1.5, 2.1), (0.8, 1.1))
            place = Matrix.Translation(U(math.sin(a) * r, 0, math.cos(a) * r)) @ turn(yaw=math.degrees(a))
            for o in parts[before:]:
                o.matrix_world = place @ o.matrix_world


def skylight(cracked):
    box((0, 0, 0), (1.6, 0.12, 1.6), "glass_clear", 0.02, 1)
    for s in (-1, 1):
        plate((s * 0.27, 0.061, 0), (0.05, 0.006, 1.6), "steel_dark")
        plate((0, 0.061, s * 0.27), (1.6, 0.006, 0.05), "steel_dark")
    if not cracked:
        for k in range(2):
            plate((-0.52 + k * 0.17, 0.063, 0.5), (0.05, 0.004, 0.32), "white", turn(yaw=35))
        return
    rng = random.Random(2)
    for k in range(9):
        a = 2 * math.pi * k / 9 + rng.uniform(-0.2, 0.2)
        p, length = Vector((0.05, 0.05)), 0
        for _ in range(4):
            step = rng.uniform(0.17, 0.27)
            q = p + Vector((math.cos(a), math.sin(a))) * step
            if max(abs(q.x), abs(q.y)) > 0.76:
                break
            plate(((p.x + q.x) / 2, 0.066, (p.y + q.y) / 2), (step + 0.02, 0.006, 0.03 - 0.004 * _), "glass_crack", turn(yaw=-math.degrees(a)))
            p, a = q, a + rng.uniform(-0.6, 0.6)


def rail():
    for x in (-0.93, 0, 0.93):
        cyl((x, 0.44, 0), 0.05, 0.86, "yellow", n=10)
        cyl((x, 0.03, 0), 0.09, 0.06, "steel_dark", n=10, bevel=0.015)
    tube((-0.97, 0.85, 0), (0.97, 0.85, 0), 0.05, "yellow", 10)
    box((0, 0.5, 0), (1.94, 0.3, 0.07), "white", 0.03)
    for k in range(5):
        o = add([(x, -0.037, z) for x, z in ((-0.13, -0.148), (0.05, -0.148), (0.17, 0.148), (-0.01, 0.148))], [(0, 1, 2, 3)], "orange", (-0.78 + k * 0.38, 0.5, 0), smooth=False)
        o2 = add([(x, 0.037, z) for x, z in ((-0.13, -0.148), (0.05, -0.148), (0.17, 0.148), (-0.01, 0.148))], [(3, 2, 1, 0)], "orange", (-0.78 + k * 0.38, 0.5, 0), smooth=False)


def fan():
    cyl((0, 0, 0), 0.09, 0.07, "steel_dark", n=12)
    for k in range(5):
        a = k * 72
        r = turn(yaw=a)
        v = r @ Vector((0, 0.21, 0))
        box((v.x, 0, v.y), (0.17, 0.025, 0.28), "steel", 0.012, 1, r @ turn(roll=18))


def windsock(i):
    r0, r1 = 0.17 - 0.025 * i, 0.145 - 0.025 * i
    lathe([(r0 * 0.9, 0), (r0, 0.0), (r1, 0.275), (r1 * 0.9, 0.275)], "orange" if i % 2 == 0 else "white", rot=Matrix.Rotation(math.radians(-90), 4, "X"), n=14)
    if i == 0:
        torus((0, 0, 0), r0, 0.02, "steel_dark", 16, 6, turn(pitch=90))


# ---------------------------------------------------------------------------- ring

def ring_base():
    polygon(octagon(APRON), "ring_apron", height=1.2, bevel=0.05)
    polygon(octagon(ROPE + 0.1), "white", (0, 0.004, 0))
    polygon(octagon(ROPE + 0.02), "ring_canvas", (0, 0.007, 0))
    # Print on the canvas: a star in a circle.
    ring_flat((0, 0.010, 0), 1.75, 1.95, "roof_paint", 48)
    ring_flat((0, 0.010, 0), 2.03, 2.09, "roof_paint", 48)
    star = [((1.55 if i % 2 == 0 else 0.68) * math.sin(-i * math.pi / 5), (1.55 if i % 2 == 0 else 0.68) * math.cos(-i * math.pi / 5)) for i in range(10)]
    polygon(star, "roof_paint", (0, 0.010, 0))
    small = [(x * 0.62, z * 0.62) for x, z in star]
    polygon(small, "ring_canvas", (0, 0.013, 0))
    # Skirt: panels in two colours, a gold lip and light bulbs.
    side = 2 * APRON * HALF_SIDE
    for i in range(8):
        r = turn(yaw=45 * i)
        def on(px, py, pz):
            v = r @ Vector((px, pz, 0))
            return (v.x, py, v.y)
        box(on(0, -0.12, APRON + 0.01), (side + 0.04, 0.1, 0.1), "gold", 0.04, 2, r)
        for k in range(3):
            box(on((k - 1) * side / 3, -0.68, APRON + 0.01), (side / 3 - 0.06, 0.92, 0.08), "red" if (i + k) % 2 else "purple", 0.05, 2, r)
        for k in range(6):
            ball(on((k - 2.5) * side / 6, -0.12, APRON + 0.07), 0.05, "glow_warm", 6)
        box(on(0, -1.28, APRON - 0.05), (side, 0.16, 0.12), "gold", 0.04, 1, r)
    # Tower below.
    lathe([(3.2, -9), (3.2, -3.2), (4.9, -1.25)], "stand", n=8, start=math.radians(22.5), smooth=False)
    for h in (-2.6, -4.4, -6.2):
        torus((0, h, 0), 3.55 if h < -3 else 4.05, 0.07, "neon_pink" if h == -4.4 else "glow_blue", 32, 6)
    # Posts with pads.
    corner = ROPE / math.cos(math.radians(22.5))
    for i in range(8):
        a = 45 * i + 22.5
        r = turn(yaw=a)
        x, z = math.sin(math.radians(a)) * corner, math.cos(math.radians(a)) * corner
        cyl((x, POST_H / 2 - 0.05, z), POST_R - 0.03, POST_H - 0.1, "steel", n=14)
        cyl((x, 0.05, z), POST_R + 0.04, 0.1, "steel_dark", n=14)
        ball((x, POST_H - 0.08, z), 0.115, "gold", 10)
        color = ("red", "blue")[i % 2]
        ix, iz = x - math.sin(math.radians(a)) * 0.1, z - math.cos(math.radians(a)) * 0.1
        box((ix, 0.64, iz), (0.26, 0.86, 0.16), color, 0.07, 2, r)
        for h in (0.36, 0.64, 0.92):
            box((ix - math.sin(math.radians(a)) * 0.075, h, iz - math.cos(math.radians(a)) * 0.075), (0.2, 0.04, 0.03), "white", 0.012, 1, r)
    # Lamp truss, high enough to stay out of the picture.
    R, y = 5.6, 8.4
    pts = [(R * math.cos(math.radians(22.5 + 45 * i)), R * math.sin(math.radians(22.5 + 45 * i))) for i in range(8)]
    for i in range(8):
        (x0, z0), (x1, z1) = pts[i], pts[(i + 1) % 8]
        tube((x0, y, z0), (x1, y, z1), 0.07, "steel_dark", 6)
        tube((x0, y + 0.5, z0), (x1, y + 0.5, z1), 0.07, "steel_dark", 6)
        for k in range(4):
            t0, t1 = k / 4, (k + 1) / 4
            tube((x0 + (x1 - x0) * t0, y + 0.5 * (k % 2), z0 + (z1 - z0) * t0), (x0 + (x1 - x0) * t1, y + 0.5 * (1 - k % 2), z0 + (z1 - z0) * t1), 0.04, "steel_dark", 4, False)
        mx, mz = (x0 + x1) / 2, (z0 + z1) / 2
        d = Vector((-mx, -y, -mz)).normalized()
        r = look(d)
        cyl((mx, y - 0.25, mz), 0.24, 0.45, "steel_dark", r @ Matrix.Rotation(math.radians(-90), 4, "X"), 10)
        cyl(tuple(Vector((mx, y - 0.25, mz)) + d * 0.22), 0.2, 0.03, "glow_white", r @ Matrix.Rotation(math.radians(-90), 4, "X"), 10, 0)


def tier(i):
    """Radius and height of a row of the stands."""
    return 9.4 + 1.35 * i, -3.6 + 0.8 * i


def stadium():
    for i in range(6):
        r, y = tier(i)
        verts, faces, n = [], [], 40
        for k in range(n):
            a = 2 * math.pi * k / n
            c, s = math.cos(a), math.sin(a)
            verts += [((r - 0.6) * c, (r - 0.6) * s, y - 0.9), ((r - 0.6) * c, (r - 0.6) * s, y), ((r + 0.8) * c, (r + 0.8) * s, y)]
            j = (k + 1) % n
            faces += [(k * 3, j * 3, j * 3 + 1, k * 3 + 1)[::-1], (k * 3 + 1, k * 3 + 2, j * 3 + 2, j * 3 + 1)]
        add(verts, faces, "stand", smooth=False)
        torus((0, y + 0.01, 0), r - 0.58, 0.06, "stand_edge" if i % 2 else "purple", 40, 5)
    # Barrier around the pit, floor of the pit.
    torus((0, -3.3, 0), 8.55, 0.16, "neon_pink", 40, 6)
    n = 40
    rim = [(8.6 * math.cos(2 * math.pi * k / n), 8.6 * math.sin(2 * math.pi * k / n)) for k in range(n)]
    add([(x, z, -3.35) for x, z in rim] + [(x, z, -9) for x, z in rim], [(k, (k + 1) % n, n + (k + 1) % n, n + k) for k in range(n)], "stand_edge", smooth=True)
    for h in (-4.6, -6.0):
        torus((0, h, 0), 8.5, 0.05, "purple", 40, 5)
    lathe([(8.7, -9.05), (8.7, -9.0)], "ring_apron", n=24)
    # Outer wall with banners and lamps.
    verts, faces, n = [], [], 32
    for k in range(n):
        a = 2 * math.pi * k / n
        verts += [(18 * math.cos(a), 18 * math.sin(a), -1), (18 * math.cos(a), 18 * math.sin(a), 11)]
        j = (k + 1) % n
        faces.append((k * 2, k * 2 + 1, j * 2 + 1, j * 2))
    add(verts, faces, "stand", smooth=True)
    torus((0, 3.2, 0), 17.7, 0.09, "glow_blue", 48, 5)
    for k in range(16):
        a = 360 * k / 16 + 11.25
        if abs((a + 180) % 360 - 180) < 34:
            continue
        r = turn(yaw=a)
        x, z = math.sin(math.radians(a)) * 17.6, math.cos(math.radians(a)) * 17.6
        color = ("crowd_c", "crowd_b", "crowd_a", "crowd_d")[k % 4]
        polygon([(-0.8, 1.9), (-0.8, -1.4), (0, -2.1), (0.8, -1.4), (0.8, 1.9)][::1], color, (x, 6.3, z), r @ Matrix.Rotation(math.radians(90), 4, "X"), 0.06)
        ball((x * 0.99, 6.7, z * 0.99), 0.4, "roof_paint", 10, (1, 1, 0.25), r)
    # Jumbotron with a very happy face.
    x, y, z = 0, 7.2, 16.4
    box((x, y, z), (8.2, 4.6, 0.7), "black", 0.2)
    box((x, y, z - 0.33), (7.5, 3.9, 0.15), "glass_clear", 0.1)
    for s in (-1, 1):
        ball((x + s * 1.35, y + 0.55, z - 0.42), 0.72, "white", 16, (0.85, 1.1, 0.12))
        ball((x + s * 1.2, y + 0.5, z - 0.5), 0.36, "black", 14, (0.85, 1.15, 0.12))
        ball((x + s * 1.2 + 0.12, y + 0.72, z - 0.55), 0.11, "white", 8, (1, 1, 0.2))
        box((x + s * 1.45, y + 1.62, z - 0.42), (1.2, 0.2, 0.08), "black", 0.06, 1, turn(roll=s * 14))
        for h in (-1, 1):
            tube((x + s * 3.2, y + 2.2, z + 0.1), (x + s * 3.2, y + 4.5, z + 0.1), 0.08, "steel_dark", 6)
        ball((x + s * 4.35, y + 1.6, z - 0.2), 0.26, "neon_pink", 10)
        ball((x + s * 4.35, y - 1.6, z - 0.2), 0.26, "glow_blue", 10)
    o = ring_flat((0, 0, 0), 0.75, 1.0, "red", 20, math.pi * 1.05, math.pi * 0.9)
    o.matrix_world = Matrix.Translation(U(x, y - 0.35, z - 0.45)) @ Matrix.Rotation(math.radians(90), 4, "X")


def crowd(group):
    index = 0
    for i in range(6):
        r, y = tier(i)
        count = int(2 * math.pi * r / 1.18)
        for k in range(count):
            index += 1
            a = 2 * math.pi * (k + 0.5 * (i % 2)) / count
            if (k * 7 + i * 3) % 4 != group:
                continue
            spot = random.Random(index)
            if spot.random() < 0.1:
                continue
            face = math.degrees(math.pi / 2 - a) + 180 + spot.uniform(-12, 12)
            rot = turn(yaw=face)
            x, z = math.cos(a) * r, math.sin(a) * r
            s = spot.uniform(0.9, 1.15)
            body = ("crowd_a", "crowd_b", "crowd_c")[spot.randrange(3)]
            ball((x, y + 0.28 * s, z), 0.34 * s, body, 6, (1, 1.15, 0.8), rot)
            hy = y + 0.86 * s
            ball((x, hy, z), 0.31 * s, ("crowd_d", "crowd_e", "crowd_d")[spot.randrange(3)], 8, rot=rot)
            f = rot @ Vector((0, 1, 0))
            side = rot @ Vector((1, 0, 0))
            for q in (-1, 1):
                ex, ez = x + f.x * 0.3 * s + side.x * q * 0.11 * s, z + f.y * 0.3 * s + side.y * q * 0.11 * s
                disc((ex, hy + 0.05 * s, ez), 0.085 * s, "white", rot)
                disc((ex + f.x * 0.012, hy + 0.04 * s, ez + f.y * 0.012), 0.045 * s, "black", rot)
            mood = spot.random()
            if mood < 0.45:  # arms up
                for q in (-1, 1):
                    p0 = (x + side.x * q * 0.3 * s, y + 0.42 * s, z + side.y * q * 0.3 * s)
                    p1 = (x + side.x * q * 0.5 * s, y + 0.95 * s, z + side.y * q * 0.5 * s)
                    tube(p0, p1, 0.075 * s, body, 4)
            elif mood < 0.52:  # foam hand
                box((x + side.x * 0.45, y + 1.15 * s, z + side.y * 0.45), (0.3, 0.42, 0.12), "crowd_f", 0.05, 1, rot)
                box((x + side.x * 0.45, y + 1.5 * s, z + side.y * 0.45), (0.12, 0.35, 0.1), "crowd_f", 0.04, 1, rot)
            if spot.random() < 0.3:  # cap or bobble hat
                lathe([(0.3 * s, 0), (0.29 * s, 0.1 * s), (0.17 * s, 0.24 * s), (0.02, 0.29 * s)], ("crowd_g", "crowd_f")[spot.randrange(2)], (x, hy + 0.1 * s, z), n=6)


# ---------------------------------------------------------------------------- crane

def girder(a, b, mat="girder", h=0.3, w=0.2):
    """I-beam between two Unity points."""
    a, b = Vector(a), Vector(b)
    d = b - a
    rot = look(d)
    mid = (a + b) / 2
    up = rot.to_3x3() @ Vector((0, 0, 1))
    up = Vector((up.x, up.z, up.y))
    for s in (-1, 1):
        box(tuple(mid + up * s * (h / 2 - 0.03)), (w, 0.06, d.length), mat, 0.015, 1, rot)
    box(tuple(mid), (0.06, h - 0.06, d.length), mat, 0, rot=rot)


def planks(x, y, z, sx, sz, mats, along="z", board_w=0.3, thick=0.07):
    """A deck of loose looking boards whose tops are level at y."""
    rng = random.Random(int(x * 10 + z * 100))
    n = max(1, round((sx if along == "z" else sz) / board_w))
    w = (sx if along == "z" else sz) / n
    for i in range(n):
        o = (i - (n - 1) / 2) * w
        size = (w - 0.02, thick, sz - rng.uniform(0, 0.03)) if along == "z" else (sx - rng.uniform(0, 0.03), thick, w - 0.02)
        at = (x + o, y - thick / 2, z) if along == "z" else (x, y - thick / 2, z + o)
        box(at, size, mats[rng.randrange(len(mats))], 0.018, 1)


def crane_base():
    decks = {n: v for n, v in table("CraneDecks", "Slab")}
    x, y, z, sx, sy, sz = decks["Main Deck"]
    box((x, y - 0.01, z), (sx, sy - 0.02, sz), "deck", 0.05)
    top = y + sy / 2
    # Steel plates with dots, hazard border.
    for i in range(3):
        for k in range(3):
            box((x + (i - 1) * (sx - 0.5) / 3, top - 0.012, z + (k - 1) * (sz - 0.5) / 3), ((sx - 0.5) / 3 - 0.04, 0.03, (sz - 0.5) / 3 - 0.04), "deck", 0.012, 1)
    for s in (-1, 1):
        n = 12
        for i in range(n):
            plate((x + (i - (n - 1) / 2) * (sx / n), top + 0.002, z + s * (sz / 2 - 0.1)), (sx / n + 0.001, 0.008, 0.17), "yellow" if i % 2 else "black")
        for i in range(n - 1):
            plate((x + s * (sx / 2 - 0.1), top + 0.002, z + (i - (n - 2) / 2) * ((sz - 0.36) / (n - 1))), (0.17, 0.008, (sz - 0.36) / (n - 1) + 0.001), "black" if i % 2 else "yellow")
    for s in (-1, 1):
        girder((x - sx / 2 - 0.05, y - 0.02, z + s * (sz / 2 + 0.02)), (x + sx / 2 + 0.05, y - 0.02, z + s * (sz / 2 + 0.02)), h=0.34, w=0.14)
        girder((x + s * (sx / 2 + 0.02), y - 0.02, z - sz / 2), (x + s * (sx / 2 + 0.02), y - 0.02, z + sz / 2), h=0.34, w=0.14)

    for name, mats in (("Scaffold Low", ("wood", "wood", "wood_dark")), ("Scaffold High", ("wood", "wood_dark", "wood"))):
        x, y, z, sx, sy, sz = decks[name]
        top = y + sy / 2
        planks(x, top, z, sx, sz, mats, "x", 0.32)
        box((x, top - 0.23, z), (sx - 0.1, 0.32, sz - 0.1), "rust", 0.03, 1)
        for s in (-1, 1):
            tube((x + s * sx / 2, top - 0.16, z - sz / 2 - 0.12), (x + s * sx / 2, top - 0.16, z + sz / 2 + 0.12), 0.06, "teal", 8)
            tube((x - sx / 2 - 0.12, top - 0.28, z + s * sz / 2), (x + sx / 2 + 0.12, top - 0.28, z + s * sz / 2), 0.06, "teal", 8)
        # Scaffold legs with braces, going far down.
        zs = [z - sz / 2, z, z + sz / 2]
        for s in (-1, 1):
            px = x + s * sx / 2
            for pz in zs:
                tube((px, top - 0.05, pz), (px, -12, pz), 0.06, "teal", 8)
            for lv in range(4):
                h0, h1 = top - 0.4 - lv * 2.6, top - 3.0 - lv * 2.6
                tube((px, h1, zs[0]), (px, h1, zs[2]), 0.045, "teal", 6, False)
                tube((px, h0, zs[lv % 2]), (px, h1, zs[lv % 2 + 1]), 0.04, "yellow", 6, False)
        for lv in range(4):
            h1 = top - 3.0 - lv * 2.6
            for pz in zs[::2]:
                tube((x - sx / 2, h1, pz), (x + sx / 2, h1, pz), 0.045, "teal", 6, False)
            planks(x, h1 + 0.12, z, sx - 0.2, sz - 0.2, ("wood_dark",), "x", 1.2)

    # Unfinished tower under the main deck: columns, girders and concrete floors.
    x, y, z, sx, sy, sz = decks["Main Deck"]
    for i in (-1, 1):
        for k in (-1, 1):
            girder((x + i * 2.2, -0.4, z + k * 2.2), (x + i * 2.2, -30, z + k * 2.2), "girder", 0.34, 0.3)
    for lv in range(5):
        h = -3.6 - lv * 3.4
        for s in (-1, 1):
            girder((x - 2.2, h, z + s * 2.2), (x + 2.2, h, z + s * 2.2))
            girder((x + s * 2.2, h, z - 2.2), (x + s * 2.2, h, z + 2.2))
            tube((x - 2.1 * s, h, z - 2.25), (x + 2.1 * s, h + 3.2, z - 2.25), 0.05, "girder", 6, False) if lv % 2 == 0 else None
        if lv > 0:
            box((x, h + 0.2, z), (5.4, 0.22, 5.4), "concrete", 0.04, 1)

    for _, row in table("CraneRamps", "Board"):
        mid, rot, length, thick, width = board(row)
        box(tuple(mid), (length, thick, width), "wood", 0.02, 1, rot)
        up = rot.to_3x3() @ Vector((0, 0, 1))
        for i in range(6):
            p = rot @ Vector(((i - 2.5) * length / 6.3, 0, thick / 2))
            box((mid.x + p.x, mid.y + p.z, mid.z + p.y), (0.05, 0.03, width - 0.14), "wood_dark", 0.01, 1, rot)
        for s in (-1, 1):
            p = rot @ Vector((0, s * (width / 2 - 0.02), 0))
            box((mid.x + p.x, mid.y + p.z, mid.z + p.y), (length, thick + 0.03, 0.06), "yellow", 0.02, 1, rot)

    for _, (x, y, z, sx, sy, sz) in table("CraneCover", "Slab"):
        h = sy / 3
        for lv in range(3):
            for i in range(2):
                a = (sx / 2, sz) if lv % 2 == 0 else (sx, sz / 2)
                at = (x + (i - 0.5) * sx / 2, h * (lv + 0.5), z) if lv % 2 == 0 else (x, h * (lv + 0.5), z + (i - 0.5) * sz / 2)
                box(at, (a[0] - 0.015, h - 0.005, a[1] - 0.015), "cream" if (i + lv) % 2 else "canvas", 0.08, 3)
                box((at[0], at[1], at[2] - a[1] / 2 + 0.005), (a[0] * 0.45, h * 0.5, 0.01), "red" if lv != 1 else "blue", 0.004, 1)

    # Tower crane: mast behind the deck, arm over it. The trolley with the swinging beam runs under the arm.
    mx, mz, m = 0.0, 9.2, 0.75
    for i in (-1, 1):
        for k in (-1, 1):
            tube((mx + i * m, -30, mz + k * m), (mx + i * m, 11, mz + k * m), 0.12, "yellow", 6)
    for lv in range(16):
        h = -28 + lv * 2.4
        for s in (-1, 1):
            tube((mx - m * s, h, mz - m), (mx + m * s, h + 2.4, mz - m), 0.06, "yellow", 5, False)
            tube((mx + s * m, h, mz - m), (mx + s * m, h + 2.4, mz + m), 0.06, "yellow", 5, False)
    top = 9.75
    for s in (-1, 1):
        tube((s * 0.55, top, 13.5), (s * 0.55, top, -5.2), 0.1, "yellow", 6)
        for k in range(11):
            z0 = -5 + k * 1.7
            tube((s * 0.55, top, z0), (0, top + 1.0, z0 + 0.85), 0.05, "yellow", 5, False)
            tube((0, top + 1.0, z0 + 0.85), (s * 0.55, top, z0 + 1.7), 0.05, "yellow", 5, False)
    tube((0, top + 1.0, 13.2), (0, top + 1.0, -4.6), 0.09, "yellow", 6)
    lathe([(0.9, 11), (0.12, 14), (0.12, 14.2)], "yellow", (mx, 0, mz), n=4, start=math.pi / 4, smooth=False)
    tube((mx, 14.1, mz), (0, top + 1.0, -3.8), 0.04, "steel_dark", 5, False)
    tube((mx, 14.1, mz), (0, top + 1.0, 13), 0.04, "steel_dark", 5, False)
    box((0, top - 0.6, 13.0), (1.6, 1.5, 1.4), "concrete_dark", 0.12)
    box((-1.35, 9.6, mz - 0.6), (1.2, 1.5, 1.4), "yellow", 0.16, 3)
    box((-1.35, 9.75, mz - 1.28), (0.95, 0.85, 0.1), "teal", 0.06)
    ball((0, 14.35, mz), 0.16, "glow_red", 10)
    # Work lamps on the scaffolds.
    for px, py, pz, aim in ((6.1, 0.9, 3.6, -60), (-6.2, 0.6, 3.6, 60)):
        tube((px, py - 0.4, pz), (px, py + 2.0, pz), 0.05, "teal", 8)
        r = turn(yaw=180 + aim * 0.6, pitch=20)
        box((px, py + 2.1, pz), (0.6, 0.38, 0.22), "steel_dark", 0.06, 2, r)
        v = r @ Vector((0, 0.115, 0))
        box((px + v.x, py + 2.1 + v.z, pz + v.y), (0.5, 0.28, 0.03), "glow_warm", 0.012, 1, r)


def plank(length, width):
    n = round(width / 0.37)
    w = width / n
    for i in range(n):
        z = (i - (n - 1) / 2) * w
        box((0, 0.01, z), (length - 0.02 - 0.03 * (i % 2), 0.08, w - 0.025), "wood" if i % 2 else "cream", 0.02, 2)
        for s in (-1, 1):
            cyl((s * (length / 2 - 0.12), 0.051, z), 0.022, 0.012, "steel_dark", n=8, bevel=0)
    for s in (-1, 1):
        box((s * (length / 2 - 0.16), -0.035, 0), (0.12, 0.03, width - 0.05), "wood_dark", 0.01, 1)
    # Warning tape: this board will not last.
    for s in (-1, 1):
        plate((0, 0.053, 0), (0.09, 0.006, min(width, length) * 1.1), "red", turn(yaw=45 * s))


def beam():
    L, h, w = const("BeamLength"), const("BeamHeight"), const("BeamWidth")
    for s in (-1, 1):
        box((0, s * (h / 2 - 0.045), 0), (w, 0.09, L), "girder", 0.025)
    box((0, 0, 0), (0.1, h - 0.1, L), "girder", 0)
    for k in range(6):
        z = (k - 2.5) * L / 6
        for s in (-1, 1):
            box((s * 0.12, 0, z), (0.14, h - 0.18, 0.05), "girder", 0.01, 1)
    for s in (-1, 1):
        for k in range(3):
            z = s * (L / 2 - 0.1 - k * 0.16)
            box((0, 0, z), (w + 0.015, h + 0.015, 0.165), "yellow" if k % 2 == 0 else "black", 0.03, 2)
        torus((0, h / 2 + 0.05, s * 1.0), 0.09, 0.03, "steel", 14, 6, turn(roll=90))


def cables():
    L, h = const("BeamCable"), const("BeamHeight")
    box((0, 0.35, 0), (1.35, 0.3, 2.3), "steel_dark", 0.06)
    for s in (-1, 1):
        for q in (-1, 1):
            cyl((s * 0.55, 0.58, q * 0.8), 0.14, 0.12, "black", Matrix.Rotation(math.radians(90), 4, "Y"), 12)
        cyl((0, 0.1, s * 1.0), 0.16, 0.16, "steel", Matrix.Rotation(math.radians(90), 4, "Y"), 14)
        tube((0, 0.1, s * 1.0), (0, -L + h / 2 + 0.1, s * 1.0), 0.035, "black", 6)


def crane_backdrop():
    rng = random.Random(21)
    plate((0, -34.1, 0), (150, 0.1, 150), "city_ground")
    for k in range(-3, 4):
        plate((k * 15, -34, 0), (4, 0.06, 150), "asphalt")
        plate((0, -33.97, k * 15 + 7), (150, 0.06, 4), "asphalt")
    mats = ("building_far", "building_mid", "canvas", "brick", "concrete", "teal")
    for i in range(-3, 3):
        for k in range(-3, 3):
            cx, cz = i * 15 + 7.5, k * 15 + 14.5
            if abs(cx) < 9 and -8 < cz < 8:
                continue
            for q in range(3):
                w, d = rng.uniform(3.5, 5), rng.uniform(3.5, 5)
                x, z = cx + (q - 1) * 3.4 + rng.uniform(-0.4, 0.4), cz + rng.uniform(-2.5, 2.5)
                h = rng.uniform(5, 17)
                m = mats[rng.randrange(len(mats))]
                box((x, -34 + h / 2, z), (w, h, d), m, 0)
                box((x, -34 + h + 0.15, z), (w + 0.3, 0.3, d + 0.3), "roof_paint", 0)
                if rng.random() < 0.3:
                    box((x, -33.9 + h + 0.8, z), (1.2, 1.2, 1.2), "hvac", 0)
                elif rng.random() < 0.4:
                    ball((x, -33.7 + h, z), 1.1, "city_green", 6, (1.2, 0.7, 1.2))
    # Cloud toys.
    for i in range(15):
        a = 2 * math.pi * i / 15 + rng.uniform(-0.15, 0.15)
        r = rng.uniform(17, 34)
        if math.cos(a) < -0.2:
            y = rng.uniform(-17, -9)
        else:
            y = rng.uniform(-9, 7)
        x, z = math.sin(a) * r, math.cos(a) * r
        s = rng.uniform(0.8, 1.5)
        for k in range(5):
            o = (k - 2) * 1.15 * s
            rr = (1.05 - 0.25 * abs(k - 2)) * s * rng.uniform(1.0, 1.25)
            ball((x + o * math.cos(a), y + rr * 0.35, z - o * math.sin(a)), rr, "cloud", 10, (1.1, 0.85, 0.9))
    # A second crane far away.
    x, z = -26, 34
    for i in (-1, 1):
        tube((x + i * 0.9, -34, z), (x + i * 0.9, 10, z), 0.25, "girder", 5, False)
    for k in range(12):
        tube((x - 0.9, -30 + k * 3.3, z), (x + 0.9, -26.7 + k * 3.3, z), 0.12, "girder", 4, False)
    tube((x - 8, 10, z), (x + 20, 10, z), 0.35, "girder", 5, False)
    tube((x, 14, z), (x + 17, 10.2, z), 0.08, "steel_dark", 4, False)
    tube((x, 14, z), (x - 7, 10.2, z), 0.08, "steel_dark", 4, False)
    tube((x, 10, z), (x, 14, z), 0.25, "girder", 5, False)
    tube((x + 15, 10, z), (x + 15, 1, z), 0.07, "steel_dark", 4, False)
    box((x + 15, 0.5, z), (3, 1, 1), "red", 0)


# ---------------------------------------------------------------------------- files

MODELS = {
    "RooftopBase": rooftop_base, "RooftopBackdrop": rooftop_backdrop, "Skyline": skyline,
    "SkylightClear": lambda: skylight(False), "SkylightCracked": lambda: skylight(True), "Rail": rail, "Fan": fan,
    "Windsock1": lambda: windsock(0), "Windsock2": lambda: windsock(1), "Windsock3": lambda: windsock(2), "Windsock4": lambda: windsock(3),
    "DebrisGlass": lambda: box((0, 0, 0), (0.24, 0.04, 0.2), "glass_crack", 0.012, 1),
    "DebrisPipe": lambda: tube((-0.22, 0, 0), (0.22, 0, 0), 0.05, "yellow", 8),
    "RingBase": ring_base, "Stadium": stadium,
    "Crowd1": lambda: crowd(0), "Crowd2": lambda: crowd(1), "Crowd3": lambda: crowd(2), "Crowd4": lambda: crowd(3),
    "CraneBase": crane_base, "CraneBackdrop": crane_backdrop, "Beam": beam, "Cables": cables,
    "PlankWide": lambda: plank(1.25, 1.1), "PlankNarrow": lambda: plank(1.342, 0.78),
}


def build(name):
    """Returns the objects of one model, joined under an empty handle."""
    global parts
    parts = []
    MODELS[name]()
    bpy.context.view_layer.update()
    return parts


if __name__ == "__main__":
    args = sys.argv[1:]
    if "--preview" in args:
        import arenas_preview
        arenas_preview.run(sys.modules["__main__"], args)
        sys.exit()
    bpy.ops.wm.read_factory_settings(use_empty=True)
    wanted = [a for a in args if a in MODELS] or list(MODELS)
    for name in wanted:
        objects = build(name)
        v, t = toymesh.export(objects, "Arenas/" + name)
        print(f"{name:16} {len(objects):5} parts {v:6} vertices {t:6} triangles, {len({m.name for o in objects for m in o.data.materials}):2} materials", flush=True)
        for o in objects:
            bpy.data.objects.remove(o)
