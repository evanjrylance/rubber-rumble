"""Models the grab items and their pieces and writes them to Resources/Models/Items.

    python3 Tools/Blender/items.py                              # exports everything
    python3 Tools/Blender/items.py --preview /tmp/items.jpg     # also renders the 12 items
    python3 Tools/Blender/items.py --pieces /tmp/pieces.jpg     # also renders the pieces
    ... TrashCan Toolbox                                        # only these models

All numbers are Unity metres (X right, Y up, Z forward), origin in the middle of the item. The outer sizes match
the colliders in ItemDataSO.cs.
"""
import math
import os
import random
import sys

import bpy
import bmesh  # only exists after bpy
from mathutils import Matrix, Quaternion, Vector

sys.path.append(os.path.dirname(os.path.abspath(__file__)))
import toymesh  # noqa: E402

TAU = math.tau
parts = []  # objects of the model that is being built


# ---------------------------------------------------------------------------- building blocks

def U(x, y, z):
    return Vector((x, z, y))


def turn(pitch=0, yaw=0, roll=0):
    """Unity Euler angles as a Blender matrix."""
    def axis(a, v):
        return Quaternion(v, -math.radians(a)).to_matrix().to_4x4()
    return axis(yaw, (0, 0, 1)) @ axis(pitch, (1, 0, 0)) @ axis(roll, (0, 1, 0))


def add(verts, faces, mat, at=(0, 0, 0), rot=(0, 0, 0), bevel=0.0, seg=2, angle=40):
    """One part from Unity points. Faces may wind either way, closed shapes get outward normals."""
    mesh = bpy.data.meshes.new("part")
    bm = bmesh.new()
    made = [bm.verts.new(U(*v)) for v in verts]
    for f in faces:
        bm.faces.new([made[i] for i in f])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(mesh)
    bm.free()
    mesh.materials.append(toymesh.material(mat))
    mesh.shade_smooth()
    mesh.set_sharp_from_angle(angle=math.radians(angle))
    obj = bpy.data.objects.new("part", mesh)
    bpy.context.collection.objects.link(obj)
    obj.matrix_world = Matrix.Translation(U(*at)) @ turn(*rot)
    if bevel > 0:
        m = obj.modifiers.new("Bevel", "BEVEL")
        m.width, m.segments, m.limit_method, m.angle_limit = bevel, seg, "ANGLE", math.radians(35)
        m.harden_normals = True
    parts.append(obj)
    return obj


def box(at, size, mat, bevel=0.012, rot=(0, 0, 0), seg=2, top=1.0):
    """top < 1 narrows the upper face."""
    x, y, z = (s / 2 for s in size)
    v = [(sx * x * t, sy * y, sz * z * t) for sy, t in ((-1, 1), (1, top)) for sx, sz in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
    return add(v, [(0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)], mat, at, rot, bevel, seg)


def lathe(profile, mat, at=(0, 0, 0), rot=(0, 0, 0), n=20, wave=None, angle=40):
    """Turns (radius, height) points around the Y axis. Radius 0 closes an end. wave(a, r) changes the radius."""
    verts, rings = [], []
    for r, y in profile:
        if r <= 0:
            rings.append([len(verts)])
            verts.append((0, y, 0))
            continue
        rings.append(list(range(len(verts), len(verts) + n)))
        for i in range(n):
            a = TAU * i / n
            q = wave(i, r) if wave else r
            verts.append((q * math.sin(a), y, q * math.cos(a)))
    faces = []
    for a, b in zip(rings, rings[1:]):
        for i in range(n):
            j = (i + 1) % n
            if len(a) == 1:
                faces.append((a[0], b[i], b[j]))
            elif len(b) == 1:
                faces.append((a[i], a[j], b[0]))
            else:
                faces.append((a[i], a[j], b[j], b[i]))
    return add(verts, faces, mat, at, rot, angle=angle)


def rod(at, radius, length, mat, rot=(0, 0, 0), n=14, round_=0.3):
    """Cylinder along Y with rounded rims."""
    h, b = length / 2, radius * round_
    return lathe([(0, -h), (radius - b, -h), (radius - b * 0.3, -h + b * 0.3), (radius, -h + b), (radius, h - b), (radius - b * 0.3, h - b * 0.3), (radius - b, h), (0, h)],
                 mat, at, rot, n, angle=50)


def ring(at, radius, thick, mat, rot=(0, 0, 0), n=20, k=6):
    """Torus around Y."""
    verts = [((radius + thick * math.cos(TAU * j / k)) * math.sin(TAU * i / n), thick * math.sin(TAU * j / k),
              (radius + thick * math.cos(TAU * j / k)) * math.cos(TAU * i / n)) for i in range(n) for j in range(k)]
    faces = [(i * k + j, ((i + 1) % n) * k + j, ((i + 1) % n) * k + (j + 1) % k, i * k + (j + 1) % k) for i in range(n) for j in range(k)]
    return add(verts, faces, mat, at, rot, angle=80)


def tube(points, radius, mat, corner=0.0, k=8, closed=False):
    """A bent pipe through Unity points. corner rounds the bends."""
    pts = [Vector(p) for p in points]
    path = []
    for i, p in enumerate(pts):
        inner = closed or 0 < i < len(pts) - 1
        if corner <= 0 or not inner:
            path.append(p)
            continue
        a, b = pts[i - 1] - p, pts[(i + 1) % len(pts)] - p
        a, b = a.normalized() * min(corner, a.length * 0.48), b.normalized() * min(corner, b.length * 0.48)
        for s in range(5):
            t = s / 4
            path.append(p + a * (1 - t) ** 2 + b * t ** 2)
    verts, count = [], len(path)
    normal = None
    for i, p in enumerate(path):
        before = path[i - 1] if i > 0 or closed else p
        after = path[(i + 1) % count] if i < count - 1 or closed else p
        d = (after - before).normalized()
        if normal is None:
            normal = d.orthogonal().normalized()
        normal = (normal - d * normal.dot(d)).normalized()
        side = d.cross(normal)
        for j in range(k):
            a = TAU * j / k
            verts.append(tuple(p + (normal * math.cos(a) + side * math.sin(a)) * radius))
    faces = [(i * k + j, ((i + 1) % count) * k + j, ((i + 1) % count) * k + (j + 1) % k, i * k + (j + 1) % k)
             for i in range(count if closed else count - 1) for j in range(k)]
    if not closed:
        faces += [tuple(range(k)), tuple(range((count - 1) * k, count * k))]
    return add(verts, faces, mat, angle=60)


def plate(outline, depth, mat, at=(0, 0, 0), rot=(0, 0, 0), bevel=0.008, seg=2):
    """An outline in the XY plane, extruded along Z."""
    n = len(outline)
    v = [(x, y, s * depth / 2) for s in (-1, 1) for x, y in outline]
    f = [tuple(range(n)), tuple(range(n, 2 * n))] + [(i, (i + 1) % n, (i + 1) % n + n, i + n) for i in range(n)]
    return add(v, f, mat, at, rot, bevel, seg)


def ball(at, radius, mat, n=12, squash=1.0):
    p = [(radius * math.sin(math.pi * i / 6), -radius * squash * math.cos(math.pi * i / 6)) for i in range(7)]
    p[0], p[-1] = (0, p[0][1]), (0, p[-1][1])
    return lathe(p, mat, at, n=n, angle=80)


def circle(r, n, squash=1.0, phase=0.0):
    return [(r * math.cos(TAU * (i + phase) / n), r * squash * math.sin(TAU * (i + phase) / n)) for i in range(n)]


def star(r, inner=0.45):
    return [((r if i % 2 == 0 else r * inner) * math.sin(TAU * i / 10), (r if i % 2 == 0 else r * inner) * math.cos(TAU * i / 10)) for i in range(10)]


def bolt(at, mat="steel", r=0.012, rot=(90, 0, 0)):
    lathe([(0, r * 0.9), (r * 0.7, r * 0.65), (r, 0), (r, -r * 0.6), (0, -r * 0.6)], mat, at, rot, 8, angle=70)


# ---------------------------------------------------------------------------- the twelve items

def TrashCan():
    ribs = lambda i, r: r * (1.0 if i % 4 < 2 else 0.925)
    lathe([(0, -0.205), (0.136, -0.205), (0.139, -0.19), (0.158, 0.185), (0.146, 0.185), (0.13, 0.05), (0, 0.05)], "steel", n=48, wave=ribs, angle=30)
    ring((0, -0.2, 0), 0.138, 0.015, "steel_dark", n=22)
    ring((0, 0.19, 0), 0.156, 0.014, "steel", n=22)
    ring((0, -0.02, 0), 0.149, 0.009, "steel", n=22, k=5)
    for s in (-1, 1):
        tube([(s * 0.145, 0.08, -0.055), (s * 0.19, 0.045, -0.055), (s * 0.19, 0.045, 0.055), (s * 0.145, 0.08, 0.055)], 0.013, "steel_dark", 0.03)
        for z in (-0.055, 0.055):
            box((s * 0.15, 0.08, z), (0.02, 0.045, 0.04), "steel_dark", 0.006)
    # What was thrown away, seen when the lid has come off.
    random.seed(4)
    for x, z, r, m in ((0.05, 0.04, 0.06, "cream"), (-0.06, 0.03, 0.055, "white"), (0.0, -0.06, 0.06, "green"), (0.07, -0.05, 0.045, "orange")):
        ball((x, 0.1, z), r, m, 7, 0.8)
    lathe([(0, 0.02), (0.13, 0.02), (0.13, 0.1), (0, 0.1)], "black", n=12)


def TrashLid():
    lathe([(0, 0.022), (0.07, 0.016), (0.15, -0.002), (0.17, -0.012), (0.178, -0.03), (0.164, -0.03), (0.15, -0.012), (0, 0.008)], "steel", n=24, angle=60)
    ring((0, -0.024, 0), 0.172, 0.011, "steel_dark", n=24)
    ring((0, 0.012, 0), 0.105, 0.007, "steel", n=20, k=5)
    tube([(-0.055, 0.012, 0), (-0.045, 0.055, 0), (0.045, 0.055, 0), (0.055, 0.012, 0)], 0.012, "steel_dark", 0.025)


def SteelPipe():
    rod((0, -0.02, 0), 0.034, 0.8, "steel", n=16, round_=0.2)
    rod((0, -0.41, 0), 0.043, 0.05, "steel_dark", n=8, round_=0.25)
    # Elbow fitting at the top, its mouth looks forward.
    rod((0, 0.32, 0), 0.051, 0.05, "rust", n=12, round_=0.25)
    tube([(0, 0.31, 0), (0, 0.385, 0), (0, 0.385, 0.09)], 0.043, "rust", 0.05, 12)
    rod((0, 0.385, 0.1), 0.054, 0.05, "rust", (90, 0, 0), 12, 0.25)
    rod((0, 0.385, 0.127), 0.034, 0.006, "black", (90, 0, 0), 12)
    # Grip tape.
    for y in (-0.36, -0.3, -0.24, -0.18, -0.12):
        rod((0, y, 0), 0.039, 0.062, "red" if y != -0.24 else "white", n=14, round_=0.15)


def LawnChair():
    r = 0.0145
    x = 0.185
    tube([(-x, -0.05, 0.155), (-x, -0.05, -0.14), (-x, 0.295, -0.16), (x, 0.295, -0.16), (x, -0.05, -0.14), (x, -0.05, 0.155)], r, "white", 0.05)
    tube([(-x, -0.05, 0.155), (x, -0.05, 0.155)], r, "white")
    for s in (-1, 1):
        tube([(s * x, -0.05, 0.1), (s * x, -0.255, 0.14)], r, "white")
        tube([(s * x, -0.05, -0.08), (s * x, -0.255, -0.14)], r, "white")
        ball((s * x, -0.258, 0.14), 0.02, "rubber_dark", 8, 0.8)
        ball((s * x, -0.258, -0.14), 0.02, "rubber_dark", 8, 0.8)
        # Arm rest.
        tube([(s * x, -0.05, 0.12), (s * x, 0.085, 0.12)], r * 0.9, "white")
        box((s * x, 0.095, -0.01), (0.05, 0.022, 0.29), "yellow", 0.009)
    tube([(-x, -0.2, 0.13), (x, -0.2, 0.13)], r * 0.8, "white")
    tube([(-x, -0.2, -0.123), (x, -0.2, -0.123)], r * 0.8, "white")
    # Woven bands: long ones and cross ones.
    colors = ("teal", "yellow", "teal", "orange", "teal")
    for i, m in enumerate(colors):
        px = -0.13 + 0.065 * i
        box((px, -0.044, 0.005), (0.05, 0.013, 0.3), m, 0.004, seg=1)
        box((px, 0.13, -0.146), (0.05, 0.32, 0.013), m, 0.004, (-3, 0, 0), 1)
    for i in range(4):
        box((0, -0.036, -0.09 + 0.066 * i), (0.36, 0.013, 0.042), "white" if i % 2 else "teal", 0.004, seg=1)
        box((0, 0.045 + 0.063 * i, -0.137 - 0.0035 * i), (0.36, 0.042, 0.013), "teal" if i % 2 else "white", 0.004, seg=1)


def brick(at, yaw=0.0, mat="brick"):
    x, y, z = at
    box(at, (0.15, 0.078, 0.22), mat, 0.012, (0, yaw, 0))
    m = turn(0, yaw, 0)
    for dz in (-0.062, 0, 0.062):
        p = m @ U(0, 0.0385, dz)
        rod((x + p.x, y + p.z, z + p.y), 0.022, 0.004, "wood_dark", n=10, round_=0.2)


def BrickStack():
    for at, yaw, m in (((-0.08, -0.09, 0), 2, "brick"), ((0.08, -0.09, 0.002), -3, "brick"), ((-0.079, -0.01, 0.002), -2, "girder"),
                       ((0.08, -0.01, -0.002), 3, "brick"), ((0.004, 0.07, 0), 12, "brick")):
        brick(at, yaw, m)
    # Cement squeezing out of the joints.
    random.seed(2)
    for y in (-0.05, 0.03):
        box((0, y, 0), (0.29 if y < 0 else 0.2, 0.012, 0.2), "concrete", 0.004, (0, 3, 0), 1)
    box((0, -0.05, 0), (0.02, 0.14, 0.2), "concrete", 0.004, seg=1)
    box((0.06, 0.036, 0.085), (0.06, 0.02, 0.05), "concrete", 0.008, (0, 20, 0), 1)


def Brick():
    brick((0, 0, 0))


def FoldingChair():
    r = 0.016
    # Back frame with front legs, and the rear legs folded behind it.
    tube([(-0.182, -0.31, 0.012), (-0.182, 0.312, 0.012), (0.182, 0.312, 0.012), (0.182, -0.31, 0.012)], r, "steel", 0.07)
    tube([(-0.15, -0.31, -0.024), (-0.15, 0.09, -0.024), (0.15, 0.09, -0.024), (0.15, -0.31, -0.024)], r * 0.9, "steel_dark", 0.05)
    tube([(-0.182, -0.25, 0.012), (0.182, -0.25, 0.012)], r * 0.75, "steel")
    tube([(-0.15, -0.22, -0.024), (0.15, -0.22, -0.024)], r * 0.75, "steel_dark")
    for s in (-1, 1):
        rod((s * 0.182, -0.312, 0.012), 0.023, 0.034, "rubber_dark", n=10)
        rod((s * 0.15, -0.312, -0.024), 0.021, 0.034, "rubber_dark", n=10)
        bolt((s * 0.182, 0.0, 0.03), "brass", 0.015)
    # Back rest and the folded seat, dished and padded.
    box((0, 0.225, 0.014), (0.335, 0.13, 0.034), "teal", 0.014, seg=3)
    box((0, -0.045, 0.006), (0.3, 0.29, 0.032), "steel_dark", 0.012)
    box((0, -0.045, 0.026), (0.27, 0.26, 0.03), "teal", 0.014, seg=3)
    plate(star(0.05), 0.008, "white", (0, 0.225, 0.033), bevel=0.002, seg=1)


def RingBell():
    box((0, -0.12, 0), (0.32, 0.07, 0.28), "wood", 0.016, seg=3)
    box((0, -0.082, 0), (0.27, 0.014, 0.23), "red", 0.005)
    rod((0, -0.05, 0), 0.03, 0.07, "steel_dark", n=12)
    # The dome is hollow, with a thick lip.
    lathe([(0, 0.112), (0.04, 0.108), (0.078, 0.092), (0.106, 0.062), (0.12, 0.022), (0.126, -0.02), (0.135, -0.034), (0.134, -0.046), (0.116, -0.046), (0.104, 0.0), (0, 0.06)],
          "brass", n=28, angle=75)
    ring((0, 0.028, 0), 0.119, 0.005, "gold", n=28, k=5)
    rod((0, 0.115, 0), 0.026, 0.02, "steel_dark", n=6, round_=0.2)
    ball((0, 0.131, 0), 0.016, "gold", 10, 0.8)
    # Striker: a lever with a round hammer in front.
    box((0.08, -0.055, 0.122), (0.03, 0.05, 0.026), "steel_dark", 0.006)
    tube([(0.08, -0.04, 0.122), (0.08, 0.0, 0.127), (0.02, 0.012, 0.127)], 0.008, "steel", 0.02, 6)
    ball((0.015, 0.012, 0.125), 0.019, "red", 10)
    for x in (-0.13, 0.13):
        for z in (-0.11, 0.11):
            bolt((x, -0.084, z), "steel", 0.014, (0, 0, 0))
    for s in (-1, 1):
        box((s * 0.161, -0.12, 0), (0.014, 0.03, 0.12), "steel_dark", 0.006)


def SpitBucket():
    lathe([(0, -0.168), (0.1, -0.168), (0.106, -0.158), (0.127, 0.095), (0.127, 0.105), (0.117, 0.105), (0.096, -0.145), (0, -0.145)], "blue", n=24, angle=45)
    ring((0, 0.1, 0), 0.126, 0.011, "blue", n=24)
    ring((0, -0.158, 0), 0.103, 0.011, "blue", n=24)
    lathe([(0.1135, -0.07), (0.1185, -0.07), (0.1215, -0.025), (0.1165, -0.025), (0.1135, -0.07)], "yellow", n=24, angle=45)
    for s in (-1, 1):
        rod((s * 0.126, 0.075, 0), 0.022, 0.018, "white", (0, 0, 90), 10)
    arc = [(-0.128, 0.075, 0)] + [(-0.128 * math.cos(math.pi * i / 10), 0.075 + 0.125 * math.sin(math.pi * i / 10) ** 0.75, 0) for i in range(1, 10)] + [(0.128, 0.075, 0)]
    tube(arc, 0.007, "steel", k=6)
    rod((0, 0.199, 0), 0.0165, 0.1, "red", (0, 0, 90), 12)
    # The towel of the corner man over the rim.
    box((0.035, 0.112, 0.118), (0.1, 0.016, 0.05), "white", 0.006, (0, 16, 0))
    box((0.04, 0.05, 0.139), (0.1, 0.13, 0.013), "white", 0.005, (-5, 16, 0))
    box((0.04, 0.012, 0.1385), (0.102, 0.016, 0.014), "red", 0.003, (-5, 16, 0), 1)


def BucketWater():
    lathe([(0, 0.03), (0.1, 0.03), (0.112, 0.062), (0, 0.066)], "teal", n=24)
    for x, z, r in ((0.04, 0.02, 0.018), (-0.03, 0.05, 0.013), (-0.045, -0.03, 0.02), (0.02, -0.055, 0.012)):
        ball((x, 0.066, z), r, "white", 8, 0.5)


def Puddle():
    random.seed(7)
    def blob(r, n, y, mat, at=(0, 0, 0), k=0.09):
        a, b = random.random() * TAU, random.random() * TAU
        f = [r * (1 - k + k * (0.6 * math.sin(3 * TAU * i / n + a) + 0.4 * math.sin(5 * TAU * i / n + b))) for i in range(n)]
        lathe([(0, y), (r * 0.9, y), (r * 0.97, y * 0.7), (r, 0.0)], mat, at, n=n, wave=lambda i, q: q / r * f[i], angle=80)
    blob(0.85, 40, 0.012, "teal")
    blob(0.5, 28, 0.004, "glow_blue", (-0.12, 0.0112, 0.1), 0.16)
    for x, z, r in ((0.45, 0.35, 0.05), (0.55, 0.2, 0.03), (-0.5, -0.3, 0.045), (-0.35, -0.48, 0.03), (0.2, -0.5, 0.055), (0.1, 0.62, 0.035)):
        ball((x, 0.01, z), r, "white", 10, 0.35)


def ChampionshipBelt():
    w = 0.062
    strap = [(-w, -0.44), (-w * 0.7, -0.48), (-w * 0.3, -0.5), (w * 0.3, -0.5), (w * 0.7, -0.48), (w, -0.44), (w, 0.5), (-w, 0.5)]
    plate(strap, 0.026, "purple", bevel=0.007)
    plate([(x * 0.86, y * 0.975) for x, y in strap], 0.032, "leather", bevel=0.004, seg=1)
    # Main plate: a wide gold oval with a raised rim, a red field and a star.
    plate(circle(0.128, 24, 0.94), 0.022, "gold", (0, 0.12, 0.022), bevel=0.007)
    plate(circle(0.1, 24, 0.94), 0.008, "red", (0, 0.12, 0.034), bevel=0.003, seg=1)
    plate(circle(0.084, 24, 0.94), 0.008, "gold", (0, 0.12, 0.038), bevel=0.003, seg=1)
    plate(star(0.07), 0.014, "white", (0, 0.12, 0.045), bevel=0.004, seg=1)
    for i in range(10):
        a = TAU * (i + 0.5) / 10
        ball((0.114 * math.cos(a), 0.12 + 0.107 * math.sin(a), 0.033), 0.009, "teal" if i % 2 else "white", 6)
    for y, r in ((0.335, 0.056), (-0.095, 0.056)):
        plate(circle(r, 8, 1.0, 0.5), 0.018, "gold", (0, y, 0.021), bevel=0.005, seg=1)
        plate(star(0.034), 0.008, "red", (0, y, 0.032), bevel=0.002, seg=1)
    box((0, 0.485, 0), (0.135, 0.03, 0.045), "gold", 0.008)
    for i in range(4):
        for s in (-1, 1):
            bolt((s * 0.03, -0.25 - 0.06 * i, 0.017), "gold", 0.009)


def Sledgehammer():
    rod((0, -0.06, 0), 0.029, 0.76, "wood", n=14, round_=0.4)
    rod((0, -0.42, 0), 0.037, 0.05, "wood_dark", n=14, round_=0.4)
    for y in (-0.36, -0.31, -0.26, -0.21, -0.16):
        rod((0, y, 0), 0.036, 0.052, "rubber_dark", n=11)
    sledge_head(0.3)
    rod((0, 0.416, 0), 0.03, 0.016, "wood_dark", n=10)


def sledge_head(y):
    lathe([(0, -0.2), (0.07, -0.2), (0.095, -0.19), (0.107, -0.165), (0.109, -0.13), (0.1, -0.105), (0.1, 0.105), (0.109, 0.13), (0.107, 0.165), (0.095, 0.19), (0.07, 0.2), (0, 0.2)],
          "red", (0, y, 0), (90, 0, 0), 20, angle=60)
    for s in (-1, 1):
        ring((0, y, s * 0.112), 0.1, 0.0085, "white", (90, 0, 0), 20, 5)
    lathe([(0.099, -0.05), (0.104, -0.044), (0.104, 0.044), (0.099, 0.05), (0.099, -0.05)], "rubber_dark", (0, y, 0), (90, 0, 0), 20)
    rod((0, y, 0), 0.044, 0.222, "rubber_dark", n=14, round_=0.2)
    for s in (-1, 1):  # smiling stamp on both faces: this one bounces
        for x in (-0.03, 0.03):
            rod((x, y + 0.025, s * 0.2), 0.011, 0.008, "white", (90, 0, 0), 8)
        tube([(0.045 * math.cos(a), y - 0.012 - 0.03 * math.sin(a), s * 0.2) for a in [math.pi * i / 8 for i in range(9)]], 0.005, "white", k=4)


def TrafficCone():
    box((0, -0.212, 0), (0.34, 0.044, 0.34), "rubber_dark", 0.018, seg=3)
    lathe([(0.105, -0.195), (0.132, -0.192), (0.122, -0.178), (0.115, -0.17)], "orange", n=24)
    radius = lambda y: 0.112 + (0.034 - 0.112) * (y + 0.17) / 0.4
    bands = [(-0.17, "orange"), (-0.085, "white"), (0.0, "orange"), (0.06, "white"), (0.125, "orange"), (0.23, None)]
    for (a, m), (b, _) in zip(bands, bands[1:]):
        extra = 0.0025 if m == "white" else 0.0
        lathe([(0, a), (radius(a) + extra, a), (radius(b) + extra, b), (0, b)], m, n=24)
    lathe([(0.034, 0.22), (0.037, 0.234), (0.031, 0.243), (0.02, 0.24), (0.016, 0.19), (0, 0.19)], "orange", n=16, angle=70)
    for x in (-0.135, 0.135):
        for z in (-0.135, 0.135):
            rod((x, -0.19, z), 0.014, 0.012, "orange", n=8)


def grain(y0, y1, marks):
    for x, y, l, s in marks:
        if y0 <= y - l / 2 and y + l / 2 <= y1:
            box((x, y, s * 0.0262), (0.007, l, 0.004), "wood_dark", 0.0015, (0, 0, 2 * s), 1)


def WoodPlank():
    outline = [(-0.083, -0.478), (0.08, -0.47), (0.084, -0.1), (0.08, 0.2), (0.084, 0.478), (0.02, 0.47), (-0.03, 0.48), (-0.084, 0.472), (-0.08, 0.05)]
    plate(outline, 0.052, "wood", bevel=0.01)
    grain(-0.5, 0.5, [(-0.045, -0.2, 0.42, 1), (0.02, -0.32, 0.24, 1), (0.05, 0.08, 0.5, 1), (-0.03, 0.3, 0.24, 1), (0.005, 0.12, 0.2, 1),
                      (0.04, -0.2, 0.4, -1), (-0.04, 0.1, 0.5, -1), (0.02, 0.32, 0.2, -1), (-0.01, -0.3, 0.2, -1)])
    for s in (-1, 1):
        ring((-0.03 * s, 0.02, 0.0255 * s), 0.018, 0.004, "wood_dark", (90, 0, 0), 12, 5)
        rod((-0.03 * s, 0.02, 0.0258 * s), 0.009, 0.004, "wood_dark", (90, 0, 0), 8)
    # Three bent nails that nobody took out.
    for x, y, a in ((-0.045, 0.42, 14), (0.045, 0.38, -18), (0.0, 0.33, 8)):
        rod((x, y, 0.036), 0.006, 0.04, "steel_dark", (90, a, 0), 6)
        rod((x + 0.02 * math.sin(math.radians(a)), y, 0.056), 0.014, 0.008, "steel", (90, a, 0), 8)


def Toolbox():
    box((0, -0.072, 0), (0.44, 0.176, 0.22), "red", 0.016, seg=3)
    box((0, 0.031, 0), (0.44, 0.05, 0.22), "red", 0.016, seg=3, top=0.93)
    box((0, 0.012, 0), (0.425, 0.012, 0.208), "black", 0.002, seg=1)
    box((0, -0.152, 0), (0.446, 0.024, 0.226), "steel_dark", 0.007)
    for x in (-0.13, 0.13):
        box((x, 0.004, 0.113), (0.05, 0.07, 0.014), "steel", 0.005)
        box((x, 0.012, 0.121), (0.03, 0.028, 0.012), "yellow", 0.004)
    box((0, -0.075, 0.111), (0.15, 0.06, 0.008), "white", 0.004)
    plate(star(0.024), 0.006, "blue", (0, -0.075, 0.117), bevel=0.002, seg=1)
    for sx in (-1, 1):
        for sz in (-1, 1):
            box((sx * 0.206, -0.1, sz * 0.098), (0.036, 0.09, 0.032), "steel_dark", 0.008)
        box((sx * 0.105, 0.075, 0), (0.026, 0.06, 0.05), "steel_dark", 0.007)
    tube([(-0.105, 0.07, 0), (-0.105, 0.132, 0), (0.105, 0.132, 0), (0.105, 0.07, 0)], 0.0095, "steel", 0.025)
    rod((0, 0.132, 0), 0.0185, 0.13, "black", (0, 0, 90), 12)


# ---------------------------------------------------------------------------- pieces

def SteelChunk():
    plate([(-0.08, -0.04), (-0.02, -0.06), (0.06, -0.045), (0.08, 0.01), (0.03, 0.02), (0.045, 0.06), (-0.03, 0.045), (-0.07, 0.055)], 0.03, "steel", (0, 0, 0.02), (0, 14, 0), 0.007)
    plate([(-0.06, -0.05), (0.03, -0.055), (0.07, 0.0), (0.0, 0.05), (-0.05, 0.02)], 0.028, "steel_dark", (0, 0, -0.025), (0, -16, 0), 0.007)


def ChairSeat():
    box((0, 0, 0), (0.36, 0.034, 0.3), "teal", 0.014, seg=3)
    tube([(-0.17, -0.008, -0.14), (0.17, -0.008, -0.14), (0.17, -0.008, 0.14), (-0.17, -0.008, 0.14)], 0.014, "white", 0.04, closed=True)


def ChairLeg():
    tube([(0, -0.13, 0), (0, 0.04, 0), (0.012, 0.145, 0.008)], 0.016, "white", 0.05)
    rod((0, -0.133, 0), 0.024, 0.034, "rubber_dark", n=10)


def BellDome():
    lathe([(0, 0.09), (0.04, 0.086), (0.078, 0.066), (0.106, 0.03), (0.12, -0.02), (0.125, -0.06), (0.13, -0.078), (0.128, -0.088), (0.112, -0.088), (0.1, -0.03), (0, 0.04)], "brass", n=28, angle=75)
    ring((0, -0.01, 0), 0.119, 0.005, "gold", n=28, k=5)


def WoodChunk():
    plate([(-0.1, -0.035), (0.07, -0.035), (0.1, -0.012), (0.06, 0.0), (0.09, 0.02), (0.05, 0.035), (-0.08, 0.035), (-0.06, 0.01)], 0.085, "wood", bevel=0.007)
    box((-0.01, 0.034, 0.015), (0.11, 0.004, 0.007), "wood_dark", 0.001, seg=1)


def BucketChunk():
    n = 6
    top = [(-0.07 + 0.14 * i / n, 0.1 - 0.012 * (i % 2)) for i in range(n + 1)]
    outline = [(-0.055, -0.07), (-0.01, -0.1), (0.05, -0.05)] + top[::-1]
    plate(outline, 0.02, "blue", bevel=0.006)
    tube([(-0.068, 0.088, 0.004), (0.068, 0.088, 0.004)], 0.012, "blue", k=6)
    box((0, 0.0, 0.004), (0.11, 0.04, 0.016), "yellow", 0.004, seg=1)


def BeltPlate():
    plate(circle(0.12, 24), 0.026, "gold", bevel=0.007)
    plate(circle(0.095, 24), 0.008, "red", (0, 0, 0.014), bevel=0.003, seg=1)
    plate(star(0.075), 0.014, "white", (0, 0, 0.02), bevel=0.004, seg=1)


def LeatherChunk():
    plate([(-0.058, -0.12), (0.0, -0.1), (0.058, -0.115), (0.058, 0.09), (0.02, 0.12), (-0.02, 0.09), (-0.058, 0.115)], 0.028, "leather", bevel=0.007)
    for y in (-0.05, 0.02):
        for s in (-1, 1):
            bolt((s * 0.028, y, 0.016), "gold", 0.009)


def SledgeHead():
    sledge_head(0.0)


def ConeChunk():
    lathe([(0, -0.08), (0.058, -0.08), (0.052, -0.025), (0, -0.025)], "orange", n=14)
    lathe([(0, -0.026), (0.053, -0.026), (0.045, 0.03), (0, 0.03)], "white", n=14)
    lathe([(0, 0.029), (0.0445, 0.029), (0.038, 0.066), (0.03, 0.05), (0, 0.045)], "orange", n=14, wave=lambda i, r: r * (1 if i % 2 else 0.86))


def PlankHalf():
    jag = [(0.084, 0.17), (0.05, 0.225), (0.03, 0.165), (0.0, 0.23), (-0.03, 0.17), (-0.055, 0.21), (-0.084, 0.16)]
    plate(jag + [(x * -1, -y) for x, y in jag], 0.052, "wood", bevel=0.007)
    grain(-0.2, 0.2, [(-0.045, 0, 0.26, 1), (0.02, -0.02, 0.2, 1), (0.055, 0.03, 0.2, 1), (0.04, 0, 0.26, -1), (-0.03, 0.02, 0.22, -1)])


def Wrench():
    box((0, -0.01, 0), (0.034, 0.2, 0.024), "steel", 0.008)
    jaw = [(-0.05, 0.0), (-0.03, -0.035), (0.03, -0.035), (0.05, 0.0), (0.042, 0.045), (0.018, 0.045), (0.018, 0.008), (-0.018, 0.008), (-0.018, 0.045), (-0.042, 0.045)]
    plate(jaw, 0.034, "steel", (0, 0.105, 0), (0, 0, -12), 0.007)
    plate(jaw, 0.034, "steel", (0, -0.115, 0), (0, 0, 168), 0.007)
    box((0, -0.01, 0), (0.018, 0.13, 0.03), "steel_dark", 0.004)


def Hammer():
    rod((0, -0.04, 0), 0.016, 0.22, "yellow", n=12)
    rod((0, -0.095, 0), 0.02, 0.1, "black", n=12)
    box((0.005, 0.11, 0), (0.09, 0.044, 0.042), "steel", 0.009)
    rod((0.06, 0.11, 0), 0.028, 0.034, "steel", (0, 0, 90), 12)
    plate([(-0.03, 0.02), (-0.03, -0.018), (-0.06, -0.022), (-0.085, -0.045), (-0.075, -0.005), (-0.055, 0.016)], 0.036, "steel", (0.005, 0.11, 0), bevel=0.005)


def Screwdriver():
    lathe([(0, -0.14), (0.02, -0.138), (0.029, -0.12), (0.027, -0.05), (0.019, -0.03), (0.024, -0.02), (0.018, -0.008), (0, -0.008)], "orange", n=12, wave=lambda i, r: r * (1 if i % 2 else 0.88), angle=50)
    rod((0, 0.055, 0), 0.0085, 0.14, "steel", n=8)
    box((0, 0.126, 0), (0.022, 0.03, 0.008), "steel", 0.002, seg=1, top=0.8)


def ToolboxLid():
    box((0, -0.012, 0), (0.42, 0.045, 0.2), "red", 0.014, seg=3, top=0.94)
    for sx in (-1, 1):
        box((sx * 0.09, 0.015, 0), (0.024, 0.03, 0.045), "steel_dark", 0.006)
    tube([(-0.09, 0.015, 0), (-0.09, 0.032, 0), (0.09, 0.032, 0), (0.09, 0.015, 0)], 0.009, "black", 0.012)


ITEMS = [TrashCan, SteelPipe, LawnChair, BrickStack, FoldingChair, RingBell, SpitBucket, ChampionshipBelt, Sledgehammer, TrafficCone, WoodPlank, Toolbox]
PIECES = [TrashLid, BucketWater, Puddle, SteelChunk, ChairSeat, ChairLeg, Brick, BellDome, WoodChunk, BucketChunk, BeltPlate, LeatherChunk, SledgeHead, ConeChunk, PlankHalf,
          Wrench, Hammer, Screwdriver, ToolboxLid]


def build(model):
    parts.clear()
    model()
    bpy.context.view_layer.update()
    return list(parts)


# ---------------------------------------------------------------------------- preview

def preview(models, path, columns, cell, samples=32):
    """A sheet of all models, each turned three quarters and standing on its own spot."""
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    rows = math.ceil(len(models) / columns)
    for i, model in enumerate(models):
        column, row = i % columns, i // columns
        objects = build(model)
        if model is TrashCan:
            lid = build(TrashLid)
            for o in lid:
                o.matrix_world = Matrix.Translation(U(0, 0.2, 0)) @ o.matrix_world
            objects += lid
        if model is SpitBucket:
            objects += build(BucketWater)
        long_ = model in (SteelPipe, ChampionshipBelt, Sledgehammer, WoodPlank)
        pose = turn(0, 205 if not long_ else 200, 0) if model is not Puddle else Matrix.Scale(0.3, 4) @ turn(-20)
        if long_:
            pose = turn(0, 0, 32) @ pose
        place = Matrix.Translation(((column - (columns - 1) / 2) * cell, 0, ((rows - 1) / 2 - row) * cell)) @ pose
        for o in objects:
            o.matrix_world = place @ o.matrix_world
    wide, high = columns * cell, rows * cell
    camera = bpy.data.objects.new("C", bpy.data.cameras.new("C"))
    scene.collection.objects.link(camera)
    scene.camera = camera
    camera.data.type, camera.data.ortho_scale = "ORTHO", max(wide, high)
    d = Vector((0, -math.cos(math.radians(22)), math.sin(math.radians(22)))) * 8
    camera.location, camera.rotation_euler = d, (-d).to_track_quat("-Z", "Y").to_euler()

    def light(energy, color, rotation, angle):
        data = bpy.data.lights.new("L", "SUN")
        data.energy, data.color, data.angle = energy, color, angle
        o = bpy.data.objects.new("L", data)
        scene.collection.objects.link(o)
        o.rotation_euler = rotation
    light(3.2, (1, 0.93, 0.82), (math.radians(48), 0, math.radians(-38)), 0.15)
    light(1.6, (0.75, 0.82, 1), (math.radians(70), 0, math.radians(140)), 0.4)
    world = bpy.data.worlds.new("W")
    scene.world = world
    world.use_nodes = True
    nodes = world.node_tree.nodes
    nodes["Background"].inputs[0].default_value = (0.5, 0.56, 0.7, 1)
    nodes["Background"].inputs[1].default_value = 0.9
    scene.render.engine = "CYCLES"
    scene.cycles.samples, scene.cycles.use_denoising, scene.cycles.max_bounces = samples, True, 4
    scene.view_settings.view_transform = "Standard"
    scene.render.resolution_x, scene.render.resolution_y = 1600, round(1600 * high / wide)
    scene.render.image_settings.file_format = "JPEG" if path.endswith("jpg") else "PNG"
    scene.render.image_settings.quality = 90
    scene.render.threads_mode, scene.render.threads = "FIXED", 3
    scene.render.filepath = path
    bpy.ops.render.render(write_still=True)


def main(args):
    names = [m.__name__ for m in ITEMS + PIECES]
    unknown = [a for i, a in enumerate(args) if a not in names and a[:2] != "--" and (i == 0 or args[i - 1][:2] != "--")]
    if unknown:
        raise SystemExit("Unknown model: " + ", ".join(unknown))
    chosen = [m for m in ITEMS + PIECES if m.__name__ in args] or ITEMS + PIECES
    bpy.ops.wm.read_factory_settings(use_empty=True)
    for model in chosen:
        objects = build(model)
        vertices, triangles = toymesh.export(objects, "Items/" + model.__name__)
        points = [o.matrix_world @ Vector(c) for o in objects for c in o.bound_box]
        low, high = ([f(p[a] for p in points) for a in (0, 2, 1)] for f in (min, max))
        print("%-17s %5d vertices %5d triangles  %s .. %s" % (model.__name__, vertices, triangles, " ".join("%.3f" % v for v in low), " ".join("%.3f" % v for v in high)))
    if "--preview" in args:
        preview([m for m in ITEMS if m in chosen], args[args.index("--preview") + 1], min(4, len(chosen)), 0.95)
    if "--pieces" in args:
        preview([m for m in PIECES if m in chosen], args[args.index("--pieces") + 1], 7, 0.5)


if __name__ == "__main__":
    main(sys.argv[1:])
