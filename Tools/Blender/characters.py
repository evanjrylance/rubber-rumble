"""The ten characters: outfits, springy parts and faces, written to Assets/_Project/Resources/Models/Characters.

    python3 characters.py export                         # all .bytes files for CharacterModel.cs
    python3 characters.py render out.png [names] [face] [pose] [yaw degrees]
    python3 characters.py sheet out.png                  # the line-up picture

Clothes are cut from the real body mesh (see charkit.py), so rebuild character_body.npz when FighterMeshBuilder changes.
"""
import math
import os
import struct
import sys

import numpy as np

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from charkit import *  # noqa: E402,F403

# name: (hex, kind). Kinds: 0 matte, 1 metal, 2 gloss. The order is the texel order of the shared palette texture.
COLORS = {
    "eye": (0xFFFBF2, 2), "dark": (0x1B1622, 2), "tongue": (0xF2607A, 2), "maw": (0x6E1423, 2), "teeth": (0xFFF6E0, 2), "tear": (0x8FE0FF, 2),
    "white": (0xFFFBF2, 0), "cream": (0xFFE3B8, 0), "black": (0x2B2633, 0),
    "red": (0xE5383B, 0), "red_dark": (0xA81E34, 0), "gold": (0xFFC83D, 1), "yellow": (0xFFCB2E, 0), "teal": (0x16BFAE, 0), "teal_dark": (0x0D8F88, 0),
    "peach": (0xFFC58F, 0), "moustache": (0x5A3220, 0), "silver": (0xE9E6F2, 0), "silver_dark": (0xBDB6D0, 0), "shawl": (0x7B4BD8, 0), "shawl_light": (0xB79CF5, 0),
    "pearl": (0xFFF4F0, 2), "blush": (0xFF5C9A, 0), "navy": (0x2446A8, 0), "blue": (0x2F7BFF, 0), "orange": (0xFF7A1F, 0), "orange_dark": (0xE05A0C, 0),
    "steel": (0xB9C4D2, 1), "steel_dark": (0x66718A, 1), "afro": (0x4A2A1E, 0), "disco_pink": (0xFF5FB0, 0), "purple_dark": (0x5A22C4, 0),
    "coat": (0xF4F8FF, 0), "coat_dark": (0xC9D8EA, 0), "glass": (0xA5ECFF, 2), "leather": (0x7A4A2B, 0),
    "fur": (0x6E3F22, 0), "fur_light": (0xC98D55, 0), "fur_mid": (0x99603A, 0),
    "ninja": (0x23774A, 0), "noodle": (0xFFE08A, 0), "noodle_dark": (0xF2BE55, 0), "wood": (0xC2592E, 0),
    "robo_dark": (0x3A4157, 0), "screen": (0x58F0D8, 2), "bulb": (0xFF3B4E, 2),
    "lid_red": (0xC52A33, 0), "lid_cream": (0xEBC79A, 0), "lid_pink": (0xEE6FA9, 0), "lid_yellow": (0xF2B21A, 0), "lid_blue": (0x2563DB, 0),
    "lid_purple": (0x6E2CE0, 0), "lid_teal": (0x18A596, 0), "lid_brown": (0xA9713F, 0), "lid_green": (0xE8A66E, 0), "lid_robo": (0x8895AB, 0),
    "peach_mask": (0xFFC58F, 0), "checker": (0xFF8A7A, 0),
}
INDEX = {name: i for i, name in enumerate(COLORS)}
FACES = ["Normal", "Blink", "Effort", "Hurt", "Staggered", "KO", "Panic", "Victory", "Sad"]


class Look:
    """One character: skin and accent colour, clothes, springs, face settings."""

    def __init__(self, name, skin, accent, **face):
        self.name, self.skin, self.accent = name, skin, accent
        self.parts, self.springs, self.spring_rest, self._made = [], [], [], None
        self.face = dict(ex=.076, ey=.212, rx=.060, ry=.075, brow="dark", bw=.011, bl=.046, by=.024, mood=(0, -.004), arch=.012,
                         my=.084, ms=1.0, base=0.0, lid="lid_red", ko="x", teeth=True, extra=None, mouth=None, smile=.012, line="dark")
        self.face.update(face)

    def add(self, *meshes):
        self.parts += meshes
        return self

    def spring(self, parent, pos, tip, stiff=120, damp=9, grav=.4, limit=50, behind=False):
        """A bone that swings. pos and tip are in rest pose; returns its index. behind: may not swing forwards."""
        p = bone(parent) if isinstance(parent, str) else parent
        pos, tip = np.asarray(pos, float), np.asarray(tip, float)
        origin = REST[p] if p < 12 else self.spring_rest[p - 12]
        self.springs.append((p, pos - origin, tip - pos, stiff, damp, grav, limit, behind))
        self.spring_rest.append(pos)
        return 11 + len(self.springs)

    def chain(self, parent, points, **k):
        out = []
        for a, b in zip(points[:-1], points[1:]):
            out.append(self.spring(out[-1] if out else parent, a, b, **k))
        return out

    def outfit(self):
        if self._made is None:
            self._made = decimate(join(self.parts), 12500)
        return self._made


def along_chain(m, t, bones, root=None):
    """Weights by position t = 0..1 along a chain. root: bone that keeps the start."""
    chain = ([bone(root)] if root else []) + list(bones)
    m.w[:] = 0
    x = np.clip(np.asarray(t) * len(bones) + (1 if root else 0) - .5, 0, len(chain) - 1)
    lo = np.minimum(x.astype(int), len(chain) - 1)
    hi = np.minimum(lo + 1, len(chain) - 1)
    fr = x - lo
    fr = fr * fr * (3 - 2 * fr)
    np.add.at(m.w, (np.arange(len(x)), np.array(chain)[lo]), 1 - fr)
    np.add.at(m.w, (np.arange(len(x)), np.array(chain)[hi]), fr)
    return m


# ------------------------------------------------------------------ faces

def build_face(name, S):
    F, P = Face(S["base"]), Face(S["base"])
    ex, ey, rx, ry = S["ex"], S["ey"], S["rx"], S["ry"]
    top = ey + ry + S["by"]

    def white(side, sx=1.0, sy=1.0, cut=None, slope=0.0, dy=0.0):
        o = ellipse((ex * side, ey + dy), (rx * sx, ry * sy), 30)
        if S.get("square"):
            o = rounded(np.array([(-1, -1), (1, -1), (1, 1), (-1, 1)]) * (rx * sx * .98, ry * sy * .95) + (ex * side, ey + dy), .2, 32)
        if cut is not None:  # lid line, slope > 0 = lower at the nose
            o = resample(clip(o, (ex * side, ey + cut), (-slope * side, 1)), 30)
        F.sticker(o, "eye", .001, .011)

    def pupil(side, dx=0.0, dy=0.0, r=(.034, .047), cut=None, slope=0.0, shine=1.0):
        c = np.array([ex * side - .010 * side + dx, ey - .004 + dy])
        o = ellipse(c, r, 26)
        if S.get("square"):
            o = rounded(np.array([(-1, -1), (1, -1), (1, 1), (-1, 1)]) * r + c, .22, 26)
        if cut is not None:
            o = resample(clip(o, (ex * side, ey + cut), (-slope * side, 1)), 26)
        P.sticker(o, "dark", .0125, .004)
        if shine:
            P.sticker(ellipse(c + (.006 + r[0] * .15, r[1] * .36), (r[0] * .33 * shine, r[1] * .28 * shine), 14), "eye", .0165, .003)

    def brow(side, inner=0.0, outer=0.0, arch=None, y=0.0, w=1.0, dx=0.0):
        a, l = S["arch"] if arch is None else arch, S["bl"]
        F.stroke([(side * (ex - l + dx), top + inner + y), (side * (ex + dx), top + (inner + outer) / 2 + a + y), (side * (ex + l + dx), top + outer + y)],
                 np.array([.85, 1.1, .7]) * S["bw"] * w, S["brow"], .006 + S.get("blift", 0), S["bw"] * .75, 12)

    def arc(side, bulge, w=.0125, l=.05, dy=0.0):
        F.stroke([(side * ex - l, ey + dy), (side * ex, ey + bulge + dy), (side * ex + l, ey + dy)], w, "dark", .003, .008, 14)

    def cross(side):
        for s in (-1, 1):
            F.stroke([(side * ex - .043, ey - .043 * s), (side * ex + .043, ey + .043 * s)], .0135, "dark", .002, .009, 8)

    def spiral(side):
        F.sticker(ellipse((ex * side, ey), (rx * 1.02, ry * .92), 30), "eye", .001, .008)
        t = np.linspace(.3, 4.6 * math.pi, 46)
        r = .0032 * t
        F.stroke(np.stack([ex * side + side * np.cos(t) * r, ey + np.sin(t) * r * 1.12], 1), .0052, "dark", .009, .004, 60)

    my, ms = S["my"], S["ms"]
    M = lambda *p: np.array(p) * ms + (0, my)

    def open_mouth(outline, tongue=True, teeth=True, tongue_y=.45):
        o = resample(outline, 36)
        lo, hi = o[:, 1].min(), o[:, 1].max()
        c = o.mean(0)
        F.sticker(o, "dark", .001, .004)
        inner = c + (o - c) * .86
        F.sticker(inner, "maw", .0045, .001)
        if tongue:
            y = lo + (hi - lo) * tongue_y
            bump = ellipse((c[0], lo + (hi - lo) * .12), ((o[:, 0].max() - o[:, 0].min()) * .30, (hi - lo) * .34), 24)
            F.sticker(bump_in(bump, inner), "tongue", .0065, .003)
        if teeth and S["teeth"]:
            y = hi - (hi - lo) * .27
            t = clip(inner, (0, y), (0, -1))
            if len(t) > 3:
                F.sticker(resample(t, 26), "teeth", .0065, .002)

    def bump_in(b, outer):
        """Pulls points of b inside the convex-ish outline `outer`."""
        f = poly(b, outer)
        c = b.mean(0)
        for _ in range(12):
            b = np.where((f < .001)[:, None], c + (b - c) * .9, b)
            f = poly(b, outer)
        return b

    def tongue_out(x, w=.017, l=.036):
        F.sticker(rounded(M((x - w, .004), (x + w, .004), (x + w * 1.05, -l), (x - w * 1.05, -l)), .28, 24), "tongue", .006, .008)
        F.stroke(M((x, -.002), (x, -l * .55)), .0022, "maw", .0135, .002, 6)

    grin = lambda w, h: np.vstack([[(math.cos(a) * w, -math.sin(a) * h) for a in np.linspace(0, math.pi, 22)], [(-w * .5, .006), (0, .003), (w * .5, .006)]])
    special = S["mouth"]
    inn, out = S["mood"]
    if S["extra"]:
        S["extra"](F, name)

    if name == "Normal":
        for s in (-1, 1):
            white(s); pupil(s); brow(s, inn, out)
        if not special:
            F.stroke(M((-.034, .001), (.004, -S["smile"]), (.040, .010)), .0078 * ms, S["line"], .001, .006)
    elif name == "Blink":
        for s in (-1, 1):
            F.sticker(ellipse((ex * s, ey), (rx * 1.0, ry * 1.0), 30), S["lid"], .001, .010)
            arc(s, -.020, .0085, .050, -.022); brow(s, inn - .008, out - .008)
        if not special:
            F.stroke(M((-.034, .001), (.004, -S["smile"]), (.040, .010)), .0078 * ms, S["line"], .001, .006)
    elif name == "Effort":
        for s in (-1, 1):
            white(s, .98, .74, .012, .42)
            pupil(s, 0, -.012, (.021, .026), .004, .42)
            F.stroke([(s * (ex - .062), ey - .016), (s * ex, ey + .017), (s * (ex + .056), ey + .034)], np.array([1.25, 1.2, .8]) * max(S["bw"], .0115), S["brow"], .011 + S.get("blift", 0) * .5, .010, 12)
        if not special:
            o = rounded(M((-.052, -.022), (.052, -.022), (.056, .020), (-.056, .020)), .22, 36)
            F.sticker(o, "dark", .001, .004)
            F.sticker(o.mean(0) + (o - o.mean(0)) * (.86, .72), "teeth", .0045, .002)
            F.stroke(M((-.046, -.001), (.046, -.001)), .0024, "dark", .0065, .0015, 8)
            for x in (-.026, 0, .026):
                F.stroke(M((x, -.013), (x, .012)), .0022, "dark", .0062, .0015, 5)
    elif name == "Hurt":
        for s in (-1, 1):
            F.stroke([(s * (ex + .044), ey + .038), (s * (ex + .018), ey + .016), (s * (ex - .036), ey - .002)], .0125, "dark", .002, .009, 8)
            F.stroke([(s * (ex + .044), ey - .042), (s * (ex + .018), ey - .020), (s * (ex - .036), ey - .002)], .0125, "dark", .002, .009, 8)
            brow(s, -.040, -.012, .004)
        if not special:
            open_mouth(rounded(M((-.044, -.022), (-.030, .018), (0, .010), (.030, .018), (.044, -.022), (0, -.014)), .2, 36), False)
    elif name == "Staggered":
        white(-1, 1.12, 1.08); pupil(-1, .018, .018, (.017, .022), shine=0)
        white(1, 1.0, .9, .006, -.12); pupil(1, .014, -.024, (.020, .024), -.002, -.12, 0)
        F.stroke([(ex - .058, ey + .008), (ex, ey + .010), (ex + .058, ey + .002)], .0085, S["lid"], .013, .008, 10)
        brow(-1, .022, -.004, .014); brow(1, -.030, -.034, .004)
        if not special:
            F.stroke(M((-.050, .004), (-.030, -.010), (-.010, .008), (.012, -.008), (.032, .008), (.050, -.004)), .0078 * ms, S["line"], .001, .006, 22)
            tongue_out(.021, .014, .030)
    elif name == "KO":
        for s in (-1, 1):
            spiral(s) if S["ko"] == "spiral" else cross(s)
            brow(s, .010, -.012, .008, .014)
        if not special:
            open_mouth(ellipse(M((0, -.006))[0], (.036 * ms, .024 * ms), 30), False, False)
            tongue_out(-.012, .019, .046)
    elif name == "Panic":
        for s in (-1, 1):
            white(s, 1.14, 1.14); pupil(s, 0, 0, (.013, .017), shine=.0); brow(s, .034, -.012, .008, .006)
        if not special:
            open_mouth(rounded(M((-.040, .022), (.040, .022), (.058, -.044), (0, -.056), (-.058, -.044)), .28, 40))
    elif name == "Victory":
        for s in (-1, 1):
            arc(s, .044, .0135, .052, -.010); brow(s, .008, .004, .018, .004)
        if not special:
            open_mouth(M(*[(x, y + .020) for x, y in grin(.074, .070)]))
    elif name == "Sad":
        for s in (-1, 1):
            white(s, 1.0, .92, .030, -.42); pupil(s, .0, -.020, (.030, .036), .020, -.42)
            F.stroke([(s * (ex - .056), ey + .054), (s * ex, ey + .036), (s * (ex + .058), ey + .004)], .008, S["lid"], .012, .008, 10)
            brow(s, .022, -.026, .004, -.004)
        F.sticker(np.array([(0, .030), (.006, .016), (.013, 0), (.012, -.010), (.005, -.017), (-.005, -.017), (-.012, -.010), (-.013, 0), (-.006, .016)]) * .95 + (ex + .040, ey - .078), "tear", .003, .009)
        if not special:
            F.stroke(M((-.038, -.016), (0, .010), (.038, -.016)), .0085 * ms, S["line"], .001, .006)
    if special:
        special(F, name)
    return F.mesh(), P.mesh()


# ------------------------------------------------------------------ shared pieces of clothing

XY = lambda p: p[:, [0, 1]]
FXY = lambda p: p[:, [0, 1]] - (0, HEAD[1])  # face plane, from the head joint
front = lambda n, k=.1: (n[:, 2] - k) * .08
no_arm = lambda w, k=.5: (k - arm_of(w)) * .12
H = lambda x, y, z: A(x, y, z) + HEAD


def belt(color, y=.515, half=.028, t=.013):
    return shell(lambda p, n, w: both_and(band(p[:, 1], y - half, y + half), no_arm(w)), t, color, .010)


def trunks(color, top=.55, leg=.335, t=.009):
    def f(p, n, w):
        cut = leg + .22 * np.maximum(np.abs(p[:, 0]) - .06, 0)
        return both_and(top - p[:, 1], p[:, 1] - cut, no_arm(w))
    return shell(f, t, color)


# ------------------------------------------------------------------ the characters

def el_luchador():
    L = Look("ElLuchador", 0xE5383B, 0xFFCB2E, base=.0062, lid="lid_red", bw=.0125, mood=(-.010, .010), arch=.006, by=.018, ms=1.05)
    teal, gold = "teal", "yellow"
    # Mask: white wings around the eyes and a ring around the mouth, on the red head.
    wing = np.array([(.012, .150), (.060, .118), (.118, .130), (.160, .190), (.215, .300), (.150, .285), (.120, .315), (.078, .302), (.030, .312), (.010, .262)])
    ring_ = lambda q: oval(q, (0, .078), (.090, .056))
    eyes = lambda p, n, w: both_and(poly(np.abs(FXY(p)) * (1, 1), wing, .003), front(n, -.1), (p[:, 1] - 1.05) * 1)
    L.add(shell(eyes, .006, gold, .007, 2))
    L.add(shell(lambda p, n, w: both_and(ring_(FXY(p)), front(n, 0)), .006, "white", .007, 2))
    # Crest from the forehead over the head, with a star.
    L.add(shell(lambda p, n, w: both_and(.040 + .012 * np.sin((p[:, 1] - 1.1) * 60) * 0 - np.abs(p[:, 0]), np.where(p[:, 2] > 0, p[:, 1] - (HEAD[1] + .315), p[:, 1] - 1.08), w[:, 3] - .5), .010, gold, .010))
    p, n = on_face((0, .338))
    L.add(plate(rounded(star(5, .056, .027), .12, 40), .020, .007, teal).move(p[0] + n[0] * .013, rot(-28)).on("Head"))
    L.add(*[lock(H(0, .372 - i * .018, -.02 - i * .055), H(0, .455 - i * .035, -.055 - i * .070), .034 - .002 * i, gold, (0, .01, .008), 1.0, (1, 0, 0), 10, 8, .35).on("Head") for i in range(3)])
    L.add(trunks(teal, .56), belt("black", .545, .030, .014))
    # Championship-sized buckle.
    big = plate(rounded(np.array([(-.085, -.03), (-.05, -.062), (.05, -.062), (.085, -.03), (.085, .03), (.05, .062), (-.05, .062), (-.085, .03)]), .2, 40), .028, .010, "gold")
    L.add(big.move((0, .550, .196), rot(4)).follow((0, .55, .19)))
    L.add(plate(rounded(star(5, .040, .019), .1, 40), .014, .005, "red").move((0, .551, .213), rot(4)).follow((0, .55, .19)))
    for s in (-1, 1):
        L.add(plate(ellipse((0, 0), (.032, .036), 24), .022, .008, "gold").move((s * .150, .548, .140), rot(0, s * 48)).follow((s * .15, .55, .13)))
    # Cape on a chain of three.
    b = L.chain("Chest", [(0, .93, -.16), (0, .76, -.20), (0, .58, -.225), (0, .40, -.245)], stiff=55, damp=6, grav=.55, limit=70, behind=True)

    def cape(u, v):
        u = u * 2 - 1
        y = .985 - .62 * v - .035 * abs(u) * (1 - v) + .02 * math.cos(u * 9.4) * v
        z = -.098 - .100 * min(1, v / .22) ** .7 - .055 * v + .075 * u * u * (1 - v * .5) + .016 * math.cos(u * 9.4) * v
        return A(u * (.215 + .125 * v), y, z)
    c = sheet(cape, 17, 13, .016, teal)
    v = c.uv[:, 1]
    along_chain(c, np.clip(v - .06, 0, 1) * 1.0, b, "Chest")
    c._split(c.uv_field(), 0) if hasattr(c, "uv_field") else None
    c.paint(lambda p: np.maximum(.415 - p[:, 1], np.abs(p[:, 0]) - (.195 + .125 * (.985 - p[:, 1]) / .62)), gold)
    L.add(c)
    for s in (-1, 1):
        L.add(ball((s * .205, 1.003, .012), (.034, .026, .034), "gold", 14, 9).follow((s * .2, .99, .02)))
    L.add(shell(lambda p, n, w: both_and(band(p[:, 1], .967 + .1 * np.minimum(p[:, 2], .08) * 0, 1.03), .30 - np.abs(p[:, 0]), no_arm(w, .4), (.6 - w[:, 3]) * .1), .012, gold, .010))
    return L


def chef_slam():
    L = Look("ChefSlam", 0xFFE0BC, 0xE5383B, lid="lid_cream", brow="moustache", bw=.0165, bl=.040, mood=(-.004, 0), my=.052, ms=.88, by=.018, arch=.014, ey=.222, ry=.068)
    hat = [lathe([(0, 0), (.165, 0), (.172, .012), (.166, .10), (.150, .125), (0, .125)], "white", 30, 1)]
    puffs = [((math.cos(a) * .115, .185 + .012 * math.sin(a * 2), math.sin(a) * .115),) * 2 + (.098, .098) for a in np.arange(6) / 6 * 2 * math.pi]
    puffs += [((0, .10, 0), (0, .23, 0), .13, .125), ((.03, .27, 0), (.03, .27, 0), .085, .085)]
    hat += [blob(puffs, .035, .024, "white"), lathe([(.150, .006), (.178, .008), (.182, .028), (.180, .048), (.150, .052)], "red", 30, 1)]
    L.add(join(hat).move(H(0, .335, -.012), rot(-7, 0, -7)).on("Head"))
    # Moustache: two fat handlebars.
    m = blob([((.012, .118, .205), (.060, .108, .205), .026, .029), ((.060, .108, .205), (.112, .100, .180), .029, .021),
              ((.112, .100, .180), (.150, .125, .155), .021, .014), ((.150, .125, .155), (.150, .152, .152), .014, .009)], .02, .0105, "moustache")
    L.add(m.move(HEAD).both().on("Head"))
    L.add(ball(H(0, .150, .212), (.030, .027, .026), "peach", 14, 9).on("Head"))
    # Neckerchief with a knot.
    L.add(shell(lambda p, n, w: both_and(band(p[:, 1] + .22 * np.maximum(p[:, 2], 0), .965, 1.035), .235 - np.abs(p[:, 0]), no_arm(w, .35), (.65 - w[:, 3]) * .1), .020, "red", .016))
    knot = [ball((0, .955, .172), (.026, .022, .02), "red", 12, 9)] + [lock((s * .010, .950, .172), (s * .062, .878, .196), .024, "red", (s * .01, .012, .012), .4, (0, 0, 1), 10, 7, .55) for s in (-1, 1)]
    L.add(join(knot).follow((0, .93, .15)))
    # Apron: bib and skirt, straps, pocket with a wooden spoon.
    ap = np.array([(-.115, .925), (.115, .925), (.135, .78), (.215, .70), (.235, .47), (.20, .335), (-.20, .335), (-.235, .47), (-.215, .70), (-.135, .78)])
    bib = shell(lambda p, n, w: both_and(poly(XY(p), ap, -.004), front(n, .02), no_arm(w)), .013, "white", .012)
    bib.paint(lambda p: -poly(XY(p), ap, -.024), "red")
    L.add(bib)
    L.add(shell(lambda p, n, w: both_and(.017 - np.abs(np.abs(p[:, 0]) - .100 + (p[:, 1] - .9) * .12), p[:, 1] - .84, no_arm(w, .45), (.4 - w[:, 3]) * .2, np.where(p[:, 2] > 0, p[:, 1] - .90, 1)), .011, "red", .009))
    L.add(belt("red", .655, .017, .017))
    pk = shell(lambda p, n, w: both_and(poly(XY(p), [(-.085, .615), (.085, .615), (.075, .525), (.045, .50), (-.045, .50), (-.075, .525)]), front(n)), .026, "white", .012, 2)
    pk.paint(lambda p: p[:, 1] - .592, "red")
    L.add(pk)
    spoon = [tube([(0, 0, 0), (0, .12, 0)], .009, "wood", 8, 4), ball((0, .150, .002), (.028, .038, .014), "wood", 14, 9)]
    L.add(join(spoon).move((.045, .565, .243), rot(-6, 0, -16)).follow((.04, .57, .2)))
    return L


def granny_knuckles():
    L = Look("GrannyKnuckles", 0xFF8FC4, 0xFFF1E0, lid="lid_pink", brow="silver", bw=.0125, bl=.036, by=.036, mood=(.004, -.010), ko="spiral", ms=.85, my=.078,
             rx=.050, ry=.060, ex=.080, ey=.205, blift=.004, smile=.016)

    def hair(p, n, w):
        q = p - HEAD
        line = .300 + .06 * np.cos(np.clip(np.abs(q[:, 0]) / .20, 0, 1) * math.pi) * -1 + .0
        side = np.where(q[:, 2] > .02, q[:, 1] - np.where(np.abs(q[:, 0]) < .19, .330 - .012 * np.cos(q[:, 0] * 24), .20), q[:, 1] - .055)
        return both_and(side, w[:, 3] - .5)
    L.add(shell(hair, .022, "silver", .020))
    # Rollers of hair along the forehead and temples.
    for i, x in enumerate((-.135, -.048, .048, .135)):
        q, n = on_head((x, .165 - abs(x) * .16, .16), .006)
        L.add(ball(q[0], (.052, .036, .040), "silver", 14, 9, rot(-35, x * 140, -x * 140)).on("Head"))
    for s in (-1, 1):
        for y, z, r in ((.235, .085, .040), (.170, .060, .036), (.112, .035, .032)):
            q, n = on_head((s * .24, y - .19, z), .004)
            L.add(ball(q[0], (r * .8, r, r), "silver", 12, 9).on("Head"))
        L.add(ball(on_head((s * .24, -.115, .05), .012)[0][0], .017, "gold", 10, 7).on("Head"))
    bun = [ball((0, .075, 0), (.108, .092, .104), "silver", 22, 14), ring((0, .010, 0), .066, .026, "shawl", rot(90), 24, 8)]
    bun += [ring((0, .075, 0), .101, .013, "silver_dark", rot(0, 40 + 90 * i, 22), 28, 6) for i in range(2)]
    for s in (-1, 1):  # knitting needles
        bun += [tube([(-s * .15, .015, .01), (s * .165, .165, -.02)], .0085, "teal", 8, 3), ball((s * .172, .168, -.021), .021, "yellow", 12, 8)]
    L.add(join(bun).move(H(0, .368, -.070), rot(-18)).on("Head"))
    # Big round glasses.
    for s in (-1, 1):
        p, n = on_face((s * .080, .203))
        L.add(ring((s * .080, HEAD[1] + .203, p[0][2] + .020), .070, .0088, "gold", rot(0, s * 9), 30, 8, 1.04).on("Head"))
        L.add(tube([(s * .149, HEAD[1] + .215, p[0][2] + .005), (s * .225, HEAD[1] + .225, .085), (s * .245, HEAD[1] + .215, .0)], .0075, "gold", 8, 8).on("Head"))
    L.add(tube([(-.013, HEAD[1] + .215, .222), (0, HEAD[1] + .224, .228), (.013, HEAD[1] + .215, .222)], .008, "gold", 8, 6).on("Head"))
    for s in (-1, 1):
        pass
    # Shawl: a scalloped triangle over the shoulders, lighter rim, brooch.
    def shawl(p, n, w):
        a = np.arctan2(p[:, 0], p[:, 2])
        low = .80 - .09 * np.cos(a) ** 2 * (p[:, 2] < 0) + .012 * np.cos(a * 16)
        v = np.where(p[:, 2] > 0, .055 - np.abs(p[:, 0]) * .9 + (p[:, 1] - .83) * .75, -1)  # opening below the brooch
        return both_and(p[:, 1] - low + .0, 1.005 - p[:, 1] + .3 * np.maximum(np.abs(p[:, 0]) - .12, 0), (.55 - w[:, 3]) * .1, (.55 - w[:, 5] - w[:, 7]) * .1)
    sh = shell(shawl, .017, "shawl", .014)
    sh.paint(lambda p: (.828 - .09 * np.cos(np.arctan2(p[:, 0], p[:, 2])) ** 2 * (p[:, 2] < 0) + .012 * np.cos(np.arctan2(p[:, 0], p[:, 2]) * 16)) - p[:, 1], "shawl_light")
    L.add(sh)
    for i in range(13):
        a = math.radians(-78 + 13 * i)
        y = .985 - .055 * math.cos(a)
        x, z = math.sin(a) * .175, .02 + math.cos(a) * .150
        L.add(ball((x, y, z + .012), .021, "pearl", 12, 8).follow((x, y, z)))
    # Apron-like skirt band with polka dots of the same shawl colour.
    L.add(shell(lambda p, n, w: both_and(band(p[:, 1], .355 + .012 * np.cos(np.arctan2(p[:, 0], p[:, 2]) * 14), .60), no_arm(w)), .016, "shawl_light", .012))
    L.add(belt("shawl", .597, .018, .022))

    def cheeks(F, name):
        for s in (-1, 1):
            F.sticker(ellipse((s * .150, .118), (.026, .017), 20), "blush", .0005, .0015)
    L.face["extra"] = cheeks
    return L


def captain_quack():
    L = Look("CaptainQuack", 0xFFD02E, 0xFF7A1F, lid="lid_yellow", bw=.0115, ey=.235, ry=.070, by=.018, mood=(.0, -.006), arch=.012, ms=1.0)

    def bill(F, name):
        opening = {"Normal": 3, "Blink": 3, "Effort": 0, "Hurt": 20, "Staggered": 12, "KO": 24, "Panic": 36, "Victory": 30, "Sad": 2}[name]
        up = {"Sad": 5, "Victory": -10, "Panic": -10, "Effort": 4, "Hurt": -5}.get(name, 0)

        def half(ry, rz, w, curl, color):
            m = ball((0, 0, 0), (w, ry, rz), color, 24, 13)
            t = (m.v[:, 2] / rz + 1) / 2
            m.v[:, 0] *= .72 + .42 * t
            m.v[:, 1] += curl * t ** 2 + (.012 * np.abs(m.v[:, 0]) / w) * (1 if name != "Sad" else -1.6)
            m.v[:, 2] += rz
            return m
        root = H(0, .118, .125)
        top = half(.030, .105, .108, .026, "orange")
        F.add(top.move(root + A(0, .012, 0), rot(up)))
        low = half(.018, .092, .094, .012, "orange_dark")
        F.add(low.move(root - A(0, .010, 0), rot(up + opening + 3)))
        if opening > 8:
            F.add(half(.013, .082, .080, .012, "maw").move(root - A(0, -.002, 0), rot(up + opening * .93 + 1)))
            F.add(half(.012, .062, .046, .012, "tongue").move(root + A(0, .010, .006), rot(up + opening * (.80 if name != "KO" else .95))))
        for s in (-1, 1):
            F.add(ball(root + rot(up) @ A(s * .030, .043, .085), (.007, .005, .010), "orange_dark", 8, 6))
    L.face["mouth"] = bill
    cap = [lathe([(0, 0), (.128, 0), (.140, .010), (.140, .055), (.128, .062), (0, .062)], "navy", 30, 1), lathe([(0, .045), (.120, .045), (.186, .092), (.198, .108), (.186, .124), (.10, .140), (0, .146)], "white", 32, 2)]
    cap += [ring((0, .030, 0), .139, .0075, "gold", rot(90), 30, 6)]
    cap.append(ball((0, .150, 0), (.026, .018, .026), "navy", 12, 8))
    anchor = [ring((0, .022, 0), .011, .0055, "gold", None, 14, 6), tube([(0, .014, 0), (0, -.026, 0)], .006, "gold", 7, 4), tube([(-.024, -.010, 0), (-.014, -.026, 0), (0, -.031, 0), (.014, -.026, 0), (.024, -.010, 0)], .006, "gold", 7, 9)]
    cap.append(join(anchor).move((0, .084, .176), rot(-38), 1.15))
    for x in (-.012, .014):  # two ribbons at the back
        pass
    L.add(join(cap).move(H(.035, .352, -.015), rot(-10, 0, -13), 1.06).on("Head"))
    # Head feathers peeking out in front of the cap.
    L.add(*[lock(H(-.115 + i * .022, .352, .085), H(-.185 + i * .040, .425 + .014 * (i == 1), .155), .018, "yellow", (0, .022, .012), .8, (0, 0, 1), 8, 7, .3).on("Head") for i in range(3)])
    # Sailor collar with stripe, and a neckerchief.
    def collar(p, n, w):
        back = both_and(p[:, 1] - .80, .185 - np.abs(p[:, 0]))
        fr = both_and(p[:, 1] - .79 - .0 * p[:, 0], p[:, 1] - (.985 - np.abs(p[:, 0]) * 0) + .20 * 1, .19 - np.abs(p[:, 0]), (np.abs(p[:, 0]) * 1.05 - (.955 - p[:, 1]) * .82) * .8, p[:, 1] - .83)
        return both_and(np.where(p[:, 2] < 0, back, fr), 1.01 - p[:, 1], (.5 - w[:, 3]) * .1, no_arm(w, .62))
    c = shell(collar, .015, "navy", .010)

    def stripe(p):
        x = np.where(p[:, 2] < 0, np.minimum(p[:, 1] - .80, .185 - np.abs(p[:, 0])), np.minimum(np.minimum(p[:, 1] - .83, .19 - np.abs(p[:, 0])), 1))
        return .006 - np.abs(x - .024)
    c.paint(stripe, "white")
    L.add(c)
    k = [ball((0, .842, .196), (.028, .024, .022), "red", 12, 9)] + [lock((s * .010, .832, .196), (s * .044, .735, .222), .026, "red", (s * .012, 0, .014), .42, (0, 0, 1), 10, 7, .5) for s in (-1, 1)]
    L.add(join(k).follow((0, .82, .19)))
    # Tail feathers and stubby wing tips on the forearms.
    L.add(*[lock((x, .545, -.13), (x * 2.6, .675 - abs(x) * .7, -.275), .048, "yellow", (0, -.030, -.015), .75, (0, 0, 1), 10, 8, .3).on("Hips") for x in (-.045, 0, .045)])
    return L


def sir_bonk():
    L = Look("SirBonk", 0x2F7BFF, 0xD5DEEA, lid="lid_blue", ey=.196, ry=.066, by=.014, bw=.0125, mood=(.002, -.006), arch=.008, my=.076, smile=.014)
    # An upturned bucket with a dent, worn as a helmet. The handle is the chin strap.
    b = lathe([(0, .27), (.150, .27), (.166, .258), (.172, .24), (.226, .012), (.240, .006), (.243, -.008), (.232, -.016), (.216, -.010), (.160, .22), (0, .235)], "steel", 36, 1)
    ribs = [lathe([(.188, .148), (.202, .152), (.203, .164), (.188, .170)], "steel_dark", 36, 1), lathe([(.170, .222), (.183, .226), (.183, .236), (.168, .242)], "steel_dark", 36, 1)]
    parts = [b] + ribs
    for s in (-1, 1):
        parts.append(ball((s * .238, .030, 0), (.022, .030, .030), "steel_dark", 14, 9))
    helmet = join(parts)
    R = rot(-13)
    P0 = H(0, .283, -.022)
    helmet.v[:, 2] *= .97
    L.add(helmet.move(P0, R).on("Head"))
    e = [P0 + R @ A(s * .247, .020, 0) for s in (-1, 1)]
    strap = [e[0], H(-.268, .16, .035), H(-.225, .030, .085), H(-.10, -.020, .150), H(0, -.024, .165), H(.10, -.020, .150), H(.225, .030, .085), H(.268, .16, .035), e[1]]
    L.add(tube(strap, .0095, "steel_dark", 8, 30).on("Head"))
    L.add(tube([H(-.045, -.024, .163), H(0, -.027, .168), H(.045, -.024, .163)], .019, "wood", 10, 8).on("Head"))
    # Plume on a spring chain.
    top = P0 + R @ A(0, .262, .02)
    pts = [top, top + A(0, .125, -.020), top + A(0, .190, -.130), top + A(0, .105, -.260)]
    bones = L.chain("Head", pts, stiff=80, damp=6, grav=.35, limit=55)
    L.add(lathe([(0, -.02), (.040, -.02), (.036, .012), (.022, .030), (0, .032)], "gold", 18, 1).move(top, R).on("Head"))
    path = _path(pts, 9)
    for i, (p, t) in enumerate(path[:-1]):
        for s in (-1, 0, 1):
            r = .058 * (.75 + .5 * math.sin(math.pi * min(1, (i + 1) / 8)))
            m = lock(p, p + t * .115 + A(s * .062, .040 if s == 0 else .008, -.012), r, "red" if (i + s) % 2 else "red_dark", (0, .010, 0), .9, (0, 0, 1), 9, 7, .3)
            along_chain(m, np.full(len(m.v), i / 8), bones, "Head")
            L.add(m)
    # Tabard, quartered, with a gold belt; shoulder domes.
    tb = np.array([(-.150, .955), (.150, .955), (.150, .62), (.165, .335), (0, .285), (-.165, .335), (-.150, .62)])
    for k in (1, -1):
        t = shell(lambda p, n, w: both_and(poly(XY(p), tb), k * n[:, 2] * .08 - .008, no_arm(w), (.45 - w[:, 3]) * .1), .012, "white", .010)
        t.paint(lambda p: p[:, 0] * (p[:, 1] - .725) * 8, "red")
        t.paint(lambda p: .013 - np.maximum(poly(XY(p), tb), -1), "yellow")
        L.add(t)
    L.add(belt("leather", .560, .022, .019))
    L.add(plate(rounded(np.array([(-.034, -.03), (.034, -.03), (.034, .03), (-.034, .03)]), .2, 28), .018, .006, "gold").move((0, .560, .222), rot(6)).follow((0, .56, .2)))
    crown = [box((0, -.022, 0), (.056, .016, .010), .008, "gold")] + [lock((x * .8, -.015, 0), (x * 1.15, h, 0), .021, "gold", (0, 0, 0), .5, (0, 0, 1), 10, 5, .3) for x, h in ((-.045, .030), (0, .048), (.045, .030))]
    crown += [ball((x * 1.15, h + .006, 0), .0105, "red_dark", 10, 7) for x, h in ((-.045, .030), (0, .048), (.045, .030))]
    L.add(join(crown).move((0, .795, .190), rot(-6), 1.05).follow((0, .8, .16)))
    for s in (-1, 1):
        dome = lathe([(.098, -.058), (.112, -.052), (.114, -.040), (.098, .010), (.062, .045), (0, .058)], "steel", 22, 1)
        rim = lathe([(.098, -.066), (.117, -.064), (.120, -.050), (.112, -.040)], "gold", 22, 1)
        L.add(join([dome, rim]).move((s * .325, .955, 0), rot(0, 0, -s * 24)).on("UpperArm_R" if s > 0 else "UpperArm_L"))
        L.add(ball((s * .120, .262, .092), (.060, .056, .034), "steel", 14, 9).on("Shin_R" if s > 0 else "Shin_L"))
    return L


def _path(pts, n):
    from charkit import _spline
    p = _spline(np.array(pts), n)
    return list(zip(p, unit(np.gradient(p, axis=0))))


def disco_dan():
    L = Look("DiscoDan", 0x8A3FFC, 0xFFF6E6, lid="lid_purple", brow="afro", bw=.0135, by=.034, bl=.038, mood=(.004, -.004), arch=.014, blift=.026, ms=1.05, my=.070, rx=.051, ry=.056, ex=.083, ey=.205)
    rng = np.random.RandomState(4)
    sh = [((0, .345, -.055), (0, .345, -.055), .205, .205)]
    for i in range(46):  # lumps on a sphere, not over the face
        y = 1 - 2 * (i + .5) / 46
        a = i * 2.39996
        d = A(math.cos(a) * math.sqrt(1 - y * y), y, math.sin(a) * math.sqrt(1 - y * y))
        c = A(0, .365, -.060) + d * A(.262, .225, .225)
        if c[1] < .385 and c[2] > .035 or c[1] < .06:
            continue
        r = .076 + .014 * rng.rand()
        sh.append((c, c, r, r))
    L.add(blob([(a + HEAD, b + HEAD, ra, rb) for a, b, ra, rb in [(np.array(q[0]), np.array(q[1]), q[2], q[3]) for q in sh]], .030, .026, "afro").on("Head"))
    # A comb stuck in the afro.
    comb = [box((0, .06, 0), (.060, .020, .010), .009, "disco_pink")] + [tube([(x, .045, 0), (x, -.03, 0)], .007, "disco_pink", 6, 3) for x in (-.048, -.024, 0, .024, .048)]
    L.add(join(comb).move(H(.215, .560, -.02), rot(0, 20, -38), 1.25).on("Head"))
    # Star shades: open frames, so the eyes stay readable.
    for s in (-1, 1):
        p, n = on_face((s * .083, .205))
        o, i = rounded(star(5, .150, .086), .12, 60), rounded(star(5, .096, .060), .20, 60)
        L.add(frame(o, i, .026, .009, "yellow").move(p[0] + A(s * .016, .000, .022), rot(0, s * 13, -s * 6)).on("Head"))
        L.add(tube([(s * .185, HEAD[1] + .225, .165), (s * .240, HEAD[1] + .235, .08), (s * .25, HEAD[1] + .22, .0)], .009, "gold", 8, 8).on("Head"))
        # Sideburns
        L.add(shell(lambda p, n, w: both_and(poly(np.column_stack([p[:, 2], p[:, 1] - HEAD[1]]), [(-.05, .30), (.055, .30), (.050, .17), (.075, .105), (.02, .10), (-.03, .14)]), p[:, 0] * s - .12, w[:, 3] - .5), .013, "afro", .012))
    # White suit front: huge collar, open shirt with a medallion, bell bottoms.
    L.add(shell(lambda p, n, w: both_and(poly(XY(p) * (1, 1), [(-.075, .99), (.075, .99), (.070, .85), (0, .70), (-.070, .85)]), front(n), (.6 - w[:, 3]) * .1), .006, "peach", .008, 2))
    for s in (-1, 1):
        c = np.array([(.012, .0), (.085, .055), (.180, .030), (.215, -.065), (.130, -.035), (.060, -.150)]) * (s, 1)
        f = lambda p, n, w: both_and(poly(XY(p) - (0, .955), c), front(n, -.15), (.6 - w[:, 3]) * .1)
        L.add(shell(f, .024, "white", .012, 2))
    L.add(shell(lambda p, n, w: both_and(band(p[:, 1], .955, 1.02), .21 - np.abs(p[:, 0]), np.where(p[:, 2] > .02, -.01, 1), no_arm(w, .3), (.6 - w[:, 3]) * .1), .022, "white", .014))
    for x in np.linspace(-1, 1, 11):
        y = .745 + .19 * abs(x) ** 1.5
        z = np.sqrt(max(0, .165 ** 2 - (x * .085) ** 2)) + .012
        L.add(ball((x * .085, y + .015, z + (.004 if y < .85 else -.02 * (y - .85) / .1)), .0105, "gold", 8, 6).follow((x * .08, y, .16)))
    L.add(plate(ellipse((0, 0), (.044, .044), 28), .018, .006, "gold").move((0, .728, .200), rot(4)).follow((0, .74, .19)))
    L.add(plate(rounded(star(5, .026, .012), .1, 30), .010, .003, "disco_pink").move((0, .728, .211), rot(4)).follow((0, .74, .19)))
    L.add(belt("white", .520, .024, .015))
    L.add(plate(rounded(star(5, .062, .034), .12, 50), .020, .007, "gold").move((0, .520, .186), rot(6)).follow((0, .52, .18)))
    for s in (-1, 1):  # bell bottoms
        m = lathe([(.082, .275), (.092, .280), (.100, .262), (.112, .200), (.142, .085), (.146, .066), (.134, .060), (.085, .16)], "purple", 26, 1, .98, 1.34)
        m.c[:] = "purple_dark"
        m.move((s * .124, 0, .036))
        m.paint(lambda p: .092 - p[:, 1], "disco_pink")
        L.add(m.on("Shin_R" if s > 0 else "Shin_L"))
    return L


def frame(outer, inner, depth, bevel, color):
    """Flat ring between two outlines with the same number of points."""
    o, i = np.asarray(outer), np.asarray(inner)
    c = o.mean(0)
    grow = lambda q, d: c + (q - c) * (1 + d / np.linalg.norm(q - c, axis=1, keepdims=True))
    z = depth / 2
    rows = [(grow(o, -bevel), z), (grow(o, -bevel * .3), z * .75), (o, z * .3), (o, -z), (i, -z), (i, z * .3), (grow(i, bevel * .3), z * .75), (grow(i, bevel), z)]
    n, k = len(o), len(rows)
    v = np.concatenate([np.column_stack([q, np.full(n, h)]) for q, h in rows])
    f = []
    for r in range(k):
        for u in range(n):
            a, b = r * n + u, r * n + (u + 1) % n
            a2, b2 = (r + 1) % k * n + u, (r + 1) % k * n + (u + 1) % n
            f += [[a, b, b2], [a, b2, a2]]
    from charkit import _outward
    return _outward(Mesh(v, f, color))


def professor_pow():
    L = Look("ProfessorPow", 0x1FC7B2, 0xFF7A1F, lid="lid_teal", brow="white", bw=.0165, bl=.044, by=.012, mood=(.010, -.012), arch=.020, my=.075, ey=.198, ry=.070, blift=.002)
    rng = np.random.RandomState(3)
    # Two explosions of white hair; the top stays bald.
    for s in (-1, 1):
        L.add(blob([(H(s * .205, .235, -.02), H(s * .225, .235, -.10), .070, .066), (H(s * .19, .12, -.05), H(s * .16, .10, -.13), .058, .055), (H(s * .20, .30, -.06), H(s * .12, .23, -.17), .052, .06)], .04, .024, "white").on("Head"))
        tufts = [((.205, .330, .010), (.300, .505, .015)), ((.225, .290, .035), (.400, .415, .050)), ((.235, .240, .045), (.445, .285, .075)), ((.225, .180, .035), (.410, .150, .070)), ((.200, .110, .010), (.330, .030, .040)),
                 ((.200, .320, -.080), (.300, .470, -.130)), ((.215, .250, -.100), (.400, .330, -.150)), ((.200, .160, -.110), (.360, .130, -.170)), ((.150, .090, -.140), (.230, -.010, -.200)), ((.13, .28, -.17), (.19, .41, -.27)), ((.12, .18, -.18), (.18, .19, -.31))]
        for a, b in tufts:
            a, b = A(*a) * (s, 1, 1), A(*b) * (s, 1, 1)
            L.add(lock(a + HEAD, b + HEAD, .056, "white", (0, .024, 0), .85, (0, 0, 1), 9, 7, .12).on("Head"))
    L.add(lock(H(.02, .365, .03), H(.075, .490, .055), .017, "white", (-.025, .01, 0), 1, (0, 0, 1), 8, 9, .25).on("Head"))
    L.add(lock(H(-.02, .365, .02), H(-.055, .465, .01), .014, "white", (.02, .01, 0), 1, (0, 0, 1), 8, 9, .25).on("Head"))
    # Goggles pushed up on the forehead.
    L.add(shell(lambda p, n, w: both_and(.022 - np.abs(p[:, 1] - HEAD[1] - .318 - .10 * np.minimum(p[:, 2] - .10, 0) * -.35), w[:, 3] - .5), .012, "leather", .009))
    for s in (-1, 1):
        p, n = on_face((s * .068, .327))
        g = [lathe([(.040, -.030), (.062, -.026), (.066, .012), (.060, .026), (.046, .026), (.044, .012)], "steel", 26, 1), lathe([(0, .004), (.048, .004), (.044, .020), (.024, .028), (0, .030)], "glass", 24, 1)]
        g.append(tube([(-.020, .029, .018), (.008, .031, .028)], .0055, "white", 6, 4))
        L.add(join(g).move(p[0] + n[0] * .016, rot(62, 0, 0)).on("Head"))
    L.add(box(H(0, .335, .188), (.016, .010, .014), .006, "steel").on("Head"))
    # Lab coat: open in front, sleeves down to the gloves, tails to the knees.
    def coat(p, n, w):
        gap = np.where(p[:, 2] > 0, np.abs(p[:, 0]) - .028 - .125 * np.clip((p[:, 1] - .62) / .36, 0, 1) - .10 * np.clip((.60 - p[:, 1]) / .3, 0, 1), 1)
        arm = arm_of(w) > .5
        return both_and(np.where(arm, 1, gap), np.where(arm, p[:, 1] - .690, p[:, 1] - .330), 1.005 - p[:, 1], (.5 - w[:, 3]) * .1, np.where(arm, 1, np.where(p[:, 1] < .45, np.abs(p[:, 0]) - .03 + (p[:, 1] - .33) * .5 + (p[:, 2] < 0) * .0, 1)))
    c = shell(coat, .021, "coat", .014)
    L.add(c)
    lap = lambda s: np.array([(.055, .985), (.150, .985), (.170, .87), (.120, .84), (.125, .81), (.040, .665), (.030, .70)]) * (s, 1)
    for s in (-1, 1):
        L.add(shell(lambda p, n, w: both_and(poly(XY(p), lap(s)), front(n), no_arm(w), (.5 - w[:, 3]) * .1), .031, "coat_dark", .010, 2))
    # Shirt, bow tie, pocket with pens.
    L.add(shell(lambda p, n, w: both_and(poly(XY(p), [(-.16, 1.0), (.16, 1.0), (.10, .80), (.03, .60), (-.03, .60), (-.10, .80)]), front(n), (.5 - w[:, 3]) * .1), .006, "yellow", .008))
    tie = []
    for s in (-1, 1):
        o = rounded(np.array([(0, -.018), (.030, -.030), (.082, -.050), (.092, 0), (.082, .050), (.030, .030), (0, .018)]) * (s, 1), .16, 32)
        tie.append(plate(o, .034, .012, "red").move((0, 0, 0), rot(0, s * 14)))
    tie.append(ball((0, 0, .004), (.021, .025, .022), "red_dark", 14, 9))
    L.add(join(tie).move((0, .952, .172), rot(-12)).follow((0, .93, .15)))
    L.add(shell(lambda p, n, w: both_and(poly(XY(p), [(.100, .775), (.180, .775), (.176, .695), (.106, .695)]), front(n), no_arm(w)), .030, "coat_dark", .009, 2))
    for x, col in ((.120, "blue"), (.140, "red"), (.160, "black")):
        L.add(tube([(x, .755, .165 - x * .22), (x, .812, .165 - x * .28)], .0085, col, 8, 4).follow((x, .78, .13)))
    return L


def bigfoot_bob():
    L = Look("BigfootBob", 0x8B5530, 0xE2A869, lid="lid_brown", brow="fur", bw=.0235, bl=.058, by=.004, mood=(-.012, -.002), arch=.010, my=.076, ms=1.15, ey=.196, ry=.058, rx=.050, ex=.070, base=.0075, smile=.004)
    L.add(shell(lambda p, n, w: both_and(either(oval(FXY(p), (.066, .200), (.105, .092)), oval(FXY(p), (-.066, .200), (.105, .092)), oval(FXY(p), (0, .085), (.150, .080))), front(n, -.05)), .0075, "fur_light", .012, 2))
    L.add(ball(H(0, .140, .212), (.038, .026, .024), "black", 16, 10).on("Head"))
    L.add(shell(lambda p, n, w: both_and(oval(XY(p), (0, .675), (.135, .180)), front(n)), .008, "fur_light", .014))
    rng = np.random.RandomState(11)
    cols = ["fur", "fur_mid"]

    def hang(p, n, length, r, b, col, down=.8, out=.55):
        d = unit(n * out + A(0, -down, 0))
        return lock(p - n * r * .35, p + d * length, r, col, n * length * .18, .62, n, 8, 6, .1).on(b)
    # Crown of fur on top, mane around the face.
    for i in range(5):
        x = (i - 2) * .052
        L.add(lock(H(x * .8, .365, .035), H(x * 1.9, .520 - abs(x) * .5, .085 - abs(x) * .3), .046, cols[i % 2], (0, .02, -.02), .75, (0, 0, 1), 9, 7, .12).on("Head"))
    for i in range(5):
        x = (i - 2) * .062
        L.add(lock(H(x, .355, -.075), H(x * 1.7, .475 - abs(x) * .5, -.130), .050, cols[(i + 1) % 2], (0, .02, 0), .75, (0, 0, 1), 9, 7, .12).on("Head"))
    for s in (-1, 1):
        for k, (y, z) in enumerate(((.13, .10), (.055, .10), (-.02, .10), (-.095, .11))):
            p, n = on_head((s * .235, y, z))
            L.add(lock(p[0] - n[0] * .015, p[0] + unit(A(s * 1, -.55 - k * .1, .15)) * .115, .044, cols[k % 2], A(s * .012, .02, 0), .7, (0, 0, 1), 8, 7, .1).on("Head"))
        for k, (y, z) in enumerate(((.10, -.06), (.0, -.05), (-.09, -.04))):
            p, n = on_head((s * .235, y, z))
            L.add(lock(p[0] - n[0] * .015, p[0] + unit(A(s * 1, -.7, -.35)) * .13, .052, cols[(k + 1) % 2], A(s * .012, .02, 0), .7, (0, 0, 1), 8, 7, .1).on("Head"))
    for y, xs in ((.10, (-.14, -.05, .05, .14)), (-.02, (-.10, 0, .10))):
        for i, x in enumerate(xs):
            p, n = on_head((x, y, -.19))
            L.add(hang(p[0], n[0], .12, .052, "Head", cols[i % 2]))
    B = Body.get()

    def tuft(q, length, r, col, down=.8, out=.6):
        i = np.argmin(((B.v - np.asarray(q)) ** 2).sum(1))
        L.add(hang(B.v[i], B.n[i], length, r, "Head", col, down, out).follow(B.v[i]))
    for s in (-1, 1):
        for k, q in enumerate(((.40, .90, .03), (.38, .93, -.06), (.30, .99, .05), (.30, .99, -.04), (.42, .82, 0))):
            tuft((s * q[0], q[1], q[2]), .105, .050, cols[k % 2], .7, .8)
        for k, a in enumerate(np.arange(5) / 5 * 2 * math.pi):
            tuft((s * .35 + math.cos(a) * .08, .70, math.sin(a) * .08), .070, .040, cols[k % 2], .9, .45)
        for k, a in enumerate(np.arange(7) / 7 * 2 * math.pi):
            tuft((s * .12 + math.cos(a) * .09, .262, math.sin(a) * .09), .078, .044, cols[k % 2], .9, .5)
    for k, q in enumerate(((-.10, .93, .15), (0, .90, .17), (.10, .93, .15))):
        tuft(q, .10, .050, cols[k % 2], .9, .4)
    for k, q in enumerate(((-.13, .86, -.16), (0, .86, -.16), (.13, .86, -.16), (-.07, .72, -.16), (.07, .72, -.16), (0, .60, -.16))):
        tuft(q, .12, .056, cols[k % 2], .9, .45)

    def fangs(F, name):
        if name in ("Normal", "Blink", "Staggered", "Sad"):
            for s in (-1, 1):
                F.sticker(rounded(np.array([(-.011, -.004), (.011, -.004), (.004, .024), (-.004, .024)]) + (s * .030 + .002, .076), .2, 18), "teeth", .006, .006)
    L.face["extra"] = fangs
    return L


def ninja_noodle():
    L = Look("NinjaNoodle", 0x45C463, 0xFFF1D6, lid="lid_green", brow="black", bw=.0135, bl=.044, by=.012, mood=(-.012, .008), arch=.004, my=.068, ey=.205, ry=.062, rx=.054, base=.0105, ms=.98, line="cream")
    # Hood with an opening for the eyes, and a wrapped cloth over the mouth.
    face = lambda q: poly(q, rounded(np.array([(-.150, .138), (.150, .138), (.165, .205), (.140, .285), (-.140, .285), (-.165, .205)]), .22, 40))
    L.add(shell(lambda p, n, w: both_and(face(FXY(p)) + .012, front(n, -.2)), .004, "peach", .006))
    L.add(shell(lambda p, n, w: both_and(either(-face(FXY(p)), -front(n, -.1)), (w[:, 3] - .45) * .12, p[:, 1] - 1.035), .010, "ninja", .009, 2))
    for i, (y, tilt) in enumerate(((.128, .10), (.088, -.08), (.046, .06))):
        L.add(shell(lambda p, n, w: both_and(.021 - np.abs(FXY(p)[:, 1] - y - tilt * p[:, 0]), (w[:, 3] - .5) * .1), .0155 if i != 1 else .0125, "ninja", .012))
    # Headband, plate with a fish-cake swirl, knot and two tails.
    L.add(shell(lambda p, n, w: both_and(.027 - np.abs(p[:, 1] - HEAD[1] - .312 - .10 * np.minimum(p[:, 2], .15)), w[:, 3] - .5), .017, "red", .012))
    p, n = on_face((0, .325))
    pl = [plate(rounded(np.array([(-.068, -.027), (.068, -.027), (.068, .027), (-.068, .027)]), .18, 36), .014, .005, "steel")]
    t = np.linspace(0, 3.6 * math.pi, 30)
    pl.append(tube(np.stack([np.cos(t) * t * .0017, np.sin(t) * t * .0017, np.full(30, .010)], 1), .0032, "disco_pink", 6, 40))
    L.add(join(pl).move(p[0] + n[0] * .022, rot(-32)).on("Head"))
    back = H(0, .285, -.215)
    L.add(ball(back, (.040, .034, .028), "red", 14, 9).on("Head"))
    for s in (-1, 1):
        pts = [back + A(s * .012, 0, -.01), back + A(s * .075, .012, -.10), back + A(s * .110, -.030, -.20), back + A(s * .125, -.105, -.285)]
        b = L.chain("Head", pts, stiff=42, damp=3.5, grav=.3, limit=80, behind=True)
        path = _path(pts, 14)

        def ribbon(u, v, s=s, path=path):
            i = min(int(v * 13), 12)
            c = path[i][0] * (1 - (v * 13 - i)) + path[i + 1][0] * (v * 13 - i)
            return c + A(0, 1, 0) * (u - .5) * (.040 + .034 * v) + A(s, 0, 0) * .008 * math.sin(v * 7 + u * 2) + A(0, 0, -.022) * v * abs(u - .5) * 2
        m = sheet(ribbon, 5, 14, .012, "red")
        L.add(along_chain(m, m.uv[:, 1], b, "Head"))
    # Topknot: a nest of noodles with chopsticks and two loose ends.
    nest = [ball((0, .040, 0), (.075, .055, .075), "noodle_dark", 16, 10)]
    for i, (y, r, tx, ty) in enumerate(((.010, .078, 6, 0), (.034, .086, -10, 40), (.058, .078, 9, 80), (.080, .062, -14, 130), (.098, .040, 10, 200))):
        nest.append(ring((0, y, 0), r, .0165, "noodle", rot(90 + tx, ty, 0), 26, 8))
    nest += [tube([(-.082, .03, .03), (-.02, .102, .055), (.055, .09, .045), (.082, .02, .04)], .0155, "noodle", 8, 14), tube([(.06, .03, -.06), (0, .115, -.02), (-.06, .05, -.06)], .0155, "noodle", 8, 14)]
    N0, NR = H(0, .372, -.025), rot(-6)
    for s in (-1, 1):
        nest.append(tube([(-.065 * s, .02, -.02 * s), (.105 * s, .225, .035 * s)], [.0075, .0110], "wood", 8, 4))
    L.add(join(nest).move(N0, NR).on("Head"))
    for s, l in ((-1, .13), (1, .10)):
        q = N0 + A(s * .070, .030, .045)
        pts = [q, q + A(s * .045, .012, .012), q + A(s * .062, -.045, .018), q + A(s * .060, -.045 - l * .5, .020)]
        b = L.chain("Head", pts, stiff=70, damp=4, grav=.6, limit=60)
        m = tube(pts, .0145, "noodle", 8, 12)
        tt = np.repeat(np.linspace(0, 1, (len(m.v) - 2) // 8), 8)
        L.add(along_chain(m, np.concatenate([tt, [0, 1]]), b, "Head"))
    # Crossed jacket, sash, shin wraps.
    L.add(shell(lambda p, n, w: both_and(band(p[:, 1], .335, .985), np.where(p[:, 1] < .45, np.abs(p[:, 0]) - .012, 1), np.where((p[:, 2] > 0), .0 + either(p[:, 1] * 0 - .0 + (.985 - p[:, 1]) * .9 - np.abs(p[:, 0]) * -.0 - .125 + np.abs(p[:, 0]), np.zeros(len(p)) - 1), 1), (.5 - w[:, 3]) * .1, (.6 - arm_of(w)) * .12), .016, "ninja", .012))
    for s in (1, -1):
        L.add(shell(lambda p, n, w: both_and(.020 - np.abs((p[:, 0] * s + .02) - (p[:, 1] - .80) * .78) * .78, front(n, .0), band(p[:, 1], .60, .99), no_arm(w), (.5 - w[:, 3]) * .1), .024 if s > 0 else .021, "cream", .009))
    L.add(belt("red", .575, .038, .026))
    L.add(join([ball((-.09, .575, .205), (.032, .032, .024), "red", 12, 9), lock((-.095, .565, .205), (-.135, .425, .235), .030, "red", (-.015, 0, .012), .4, (0, 0, 1), 9, 7, .6), lock((-.085, .565, .205), (-.070, .445, .240), .028, "red", (0, 0, .012), .4, (0, 0, 1), 9, 7, .6)]).follow((-.09, .57, .19)))
    return L


def robo_ruckus():
    L = Look("RoboRuckus", 0xFF7A1F, 0x4A536B, lid="lid_robo", brow="robo_dark", bw=.0125, bl=.042, by=.020, mood=(-.002, -.002), arch=0, square=True, base=.0125, ko="x", my=.080, ry=.064, rx=.056, ey=.212, ex=.074, ms=1.0)
    plate_ = rounded(np.array([(-.160, .022), (.160, .022), (.185, .10), (.180, .325), (-.180, .325), (-.185, .10)]), .16, 48)
    L.add(shell(lambda p, n, w: both_and(poly(FXY(p), plate_), front(n, -.2)), .012, "steel_face", .010, 2))
    for s in (-1, 1):
        for y in (.052, .298):
            L.add(ball(on_face((s * .148, y))[0][0] + A(0, 0, .010), (.010, .010, .007), "steel_dark", 10, 7).on("Head"))
        e = [box((0, 0, 0), (.030, .066, .066), .018, "steel"), lathe([(0, .02), (.040, .02), (.044, .030), (.038, .046), (0, .048)], "robo_dark", 20, 1).move((0, 0, 0), rot(0, 0, -90)), ball((.050, 0, 0), .017, "bulb", 12, 8)]
        m = join(e)
        L.add((m if s > 0 else m.mirror()).move(H(s * .240, .200, 0)).on("Head"))
    # Bent antenna with a lamp.
    base = H(-.055, .362, 0)
    L.add(lathe([(0, 0), (.044, 0), (.046, .014), (.030, .030), (0, .032)], "steel_dark", 20, 1).move(base, rot(0, 0, 8)).on("Head"))
    pts = [base + A(0, .02, 0), base + A(-.012, .10, 0), base + A(.022, .160, 0), base + A(-.004, .225, 0)]
    b = L.chain("Head", pts, stiff=260, damp=5, grav=0, limit=45)
    zig = tube([pts[0], pts[0] + A(-.012, .06, 0), pts[1] + A(.0, .02, 0), pts[2], pts[3]], .0105, "steel", 9, 14)
    n = (len(zig.v) - 2) // 9
    L.add(along_chain(zig, np.concatenate([np.repeat(np.linspace(0, 1, n), 9), [0, 1]]), b, "Head"))
    L.add(ball(pts[3] + A(0, .024, 0), .040, "bulb", 18, 12).on(b[-1]))
    L.add(shell(lambda p, n, w: both_and(.024 - np.abs(p[:, 0] - .075), p[:, 1] - HEAD[1] - .335, w[:, 3] - .5), .012, "white", .010))
    # Chest panel with gauge, buttons and grille; seams and rivets.
    o = rounded(np.array([(-.150, -.105), (.150, -.105), (.150, .105), (-.150, .105)]), .14, 48)
    c = [plate(o, .030, .011, "steel"), plate(o * (.84, .78), .012, .004, "robo_dark").move((0, 0, .014))]
    c += [lathe([(0, 0), (.044, 0), (.046, .010), (.036, .018), (0, .018)], "white", 24, 1).move((-.062, .018, .018), rot(90)), tube([(-.062, .012, .040), (-.040, .040, .040)], .0048, "red", 6, 3), ball((-.062, .014, .039), .008, "robo_dark", 8, 6)]
    for i, col in enumerate(("bulb", "yellow", "screen")):
        c.append(ball((.030 + i * .036, .040, .022), (.0145, .0145, .010), col, 12, 8))
    c += [box((.066, -.004 - i * .024, .020), (.050, .0065, .006), .005, "steel") for i in range(3)]
    c.append(box((-.062, -.054, .020), (.044, .012, .006), .005, "yellow"))
    L.add(join(c).move((0, .800, .176), rot(-1)).follow((0, .80, .16)))
    L.add(belt("robo_dark", .600, .010, .008), belt("steel", .515, .030, .013))
    for a in np.radians((-60, -30, 0, 30, 60)):
        L.add(ball((math.sin(a) * .235, .515, math.cos(a) * .178), .011, "steel_dark", 8, 6).follow((math.sin(a) * .22, .515, math.cos(a) * .16)))
    # Wind-up key on the back.
    k = [tube([(0, 0, .02), (0, 0, -.095)], .016, "gold", 10, 4), ring((-.050, 0, -.115), .040, .015, "gold", rot(0, 0, 0), 22, 8), ring((.050, 0, -.115), .040, .015, "gold", None, 22, 8), ball((0, 0, -.110), .024, "gold", 12, 8)]
    L.add(join(k).move((0, .800, -.165), rot(0, 0, 24)).on("Chest"))
    for s in (-1, 1):
        for y, r, bn in ((.655, .083, "LowerArm"), (.245, .098, "Shin")):
            x = .35 if bn == "LowerArm" else .120
            L.add(ring((s * x, y, 0), r, .017, "steel", rot(90), 24, 8).on(bn + ("_R" if s > 0 else "_L")))
        L.add(lathe([(.098, -.050), (.106, -.046), (.106, -.034), (.092, .012), (.056, .040), (0, .050)], "steel", 20, 1).move((s * .325, .957, 0), rot(0, 0, -s * 24)).on("UpperArm_R" if s > 0 else "UpperArm_L"))
    return L


COLORS["steel_face"] = (0xC3CCDA, 0)
COLORS["purple"] = (0x8A3FFC, 0)
INDEX = {name: i for i, name in enumerate(COLORS)}
MAKERS = [el_luchador, chef_slam, granny_knuckles, captain_quack, sir_bonk, disco_dan, professor_pow, bigfoot_bob, ninja_noodle, robo_ruckus]
NAMES = ["ElLuchador", "ChefSlam", "GrannyKnuckles", "CaptainQuack", "SirBonk", "DiscoDan", "ProfessorPow", "BigfootBob", "NinjaNoodle", "RoboRuckus"]


if __name__ == "__main__":
    import character_output as out
    command = sys.argv[1] if len(sys.argv) > 1 else "export"
    if command == "export":
        out.export_all([m() for m in MAKERS])
    elif command == "render":
        names = sys.argv[3].split(",") if len(sys.argv) > 3 and sys.argv[3] != "all" else NAMES
        face = sys.argv[4] if len(sys.argv) > 4 else "Normal"
        pose = sys.argv[5] if len(sys.argv) > 5 else "stand"
        yaws = [float(y) for y in sys.argv[6].split(",")] if len(sys.argv) > 6 else [0]
        zoom = sys.argv[7] if len(sys.argv) > 7 else "body"
        looks = {n: MAKERS[NAMES.index(n)]() for n in names}
        out.render(sys.argv[2], [(looks[n], f, pose, y) for n in names for f in face.split(",") for y in yaws], zoom)
    elif command == "sheet":
        out.sheet(sys.argv[2], [m() for m in MAKERS])
