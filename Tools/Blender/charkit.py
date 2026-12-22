"""Mesh kit for characters.py: plain numpy, Unity axes (x right, y up, z forward), metres, rest pose of the fighter.

Clothes are "shells": pieces cut out of the real body mesh along the zero line of a field, pushed outwards. They keep
the body's skin weights, so nothing pokes through in any pose. Hard props are simple solids that follow one bone.
"""
import math
import os

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
BONES = ["Hips", "Spine", "Chest", "Head", "UpperArm_L", "LowerArm_L", "UpperArm_R", "LowerArm_R",
         "Thigh_L", "Shin_L", "Thigh_R", "Shin_R"]
PARENT = [-1, 0, 1, 2, 2, 4, 2, 6, 0, 8, 0, 10]
LOCAL = np.array([[0, .5, 0], [0, .1, 0], [0, .14, 0], [0, .28, 0], [-.33, .2, 0], [-.02, -.21, 0], [.33, .2, 0], [.02, -.21, 0],
                  [-.12, -.04, 0], [0, -.21, 0], [.12, -.04, 0], [0, -.21, 0]], float)
REST = LOCAL.copy()
for _i, _p in enumerate(PARENT):
    if _p >= 0:
        REST[_i] = REST[_p] + LOCAL[_i]
HEAD = REST[3]
MAX_BONES = 24
A = lambda *v: np.array(v, float)


def bone(name):
    return BONES.index(name)


def rot(x=0, y=0, z=0):
    """Same as Quaternion.Euler."""
    x, y, z = (math.radians(a) for a in (x, y, z))
    cx, sx, cy, sy, cz, sz = math.cos(x), math.sin(x), math.cos(y), math.sin(y), math.cos(z), math.sin(z)
    rz = np.array([[cz, -sz, 0], [sz, cz, 0], [0, 0, 1]])
    rx = np.array([[1, 0, 0], [0, cx, -sx], [0, sx, cx]])
    ry = np.array([[cy, 0, sy], [0, 1, 0], [-sy, 0, cy]])
    return ry @ rx @ rz


def unit(v):
    v = np.asarray(v, float)
    return v / np.maximum(np.linalg.norm(v, axis=-1, keepdims=True), 1e-9)


class Mesh:
    def __init__(self, v, f, color, w=None):
        self.v = np.asarray(v, float)
        self.f = np.asarray(f, int).reshape(-1, 3)
        self.c = np.array([color] * len(self.f), object) if isinstance(color, str) else np.asarray(color, object)
        self.w = np.zeros((len(self.v), MAX_BONES)) if w is None else w

    def on(self, b):
        self.w = np.zeros((len(self.v), MAX_BONES))
        self.w[:, bone(b) if isinstance(b, str) else b] = 1
        return self

    def follow(self, point=None):
        """The whole piece moves with the patch of skin nearest to its middle, or to the given point."""
        p = self.v.mean(0) if point is None else np.asarray(point, float)
        body = Body.get()
        self.w = np.repeat(body.w[np.argmin(((body.v - p) ** 2).sum(1))][None], len(self.v), 0)
        return self

    def move(self, p=(0, 0, 0), r=None, scale=1.0):
        self.v = self.v * scale
        if r is not None:
            self.v = self.v @ r.T
        self.v = self.v + np.asarray(p, float)
        return self

    def mirror(self):
        m = Mesh(self.v * A(-1, 1, 1), self.f[:, ::-1], self.c.copy(), self.w.copy())
        for l, r in ((4, 6), (5, 7), (8, 10), (9, 11)):
            m.w[:, [l, r]] = m.w[:, [r, l]]
        return m

    def both(self):
        return join([self, self.mirror()])

    def paint(self, field, color):
        """Colours the part where field(points) > 0, with a clean border."""
        val = field(self.v)
        self._split(val, 0.0)
        val = self._values
        face = val[self.f].sum(1) > 0
        self.c[face] = color
        return self

    def _split(self, val, level):
        d = val - level
        d[np.abs(d) < 1e-7] = 0
        f = self.f
        e = np.stack([f, np.roll(f, -1, 1)], 2).reshape(-1, 2)
        e = np.unique(np.sort(e, 1), axis=0)
        cut = e[d[e[:, 0]] * d[e[:, 1]] < 0]
        t = d[cut[:, 0]] / (d[cut[:, 0]] - d[cut[:, 1]])
        self._insert(cut, t, val, level)

    def _insert(self, cut, t, val=None, level=0.0, curved=None):
        """Puts a vertex on every edge in cut (at fraction t) and retriangulates."""
        n0 = len(self.v)
        t = t[:, None]
        lerp = lambda a: a[cut[:, 0]] * (1 - t) + a[cut[:, 1]] * t
        new = lerp(self.v) if curved is None else curved
        self.v = np.vstack([self.v, new])
        self.w = np.vstack([self.w, lerp(self.w)])
        if hasattr(self, "n"):
            self.n = np.vstack([self.n, unit(lerp(self.n))])
        if val is not None:
            self._values = np.concatenate([val, np.full(len(cut), level)])
        lookup = {(int(a), int(b)): n0 + i for i, (a, b) in enumerate(cut)}
        faces, colors = [], []
        for tri, col in zip(self.f.tolist(), self.c):
            m = [lookup.get((min(tri[i], tri[(i + 1) % 3]), max(tri[i], tri[(i + 1) % 3])), -1) for i in range(3)]
            k = sum(x >= 0 for x in m)
            if k == 0:
                out = [tri]
            elif k == 1:
                i = next(i for i in range(3) if m[i] >= 0)
                a, b, c = tri[i], tri[(i + 1) % 3], tri[(i + 2) % 3]
                out = [[a, m[i], c], [m[i], b, c]]
            elif k == 2:
                i = next(i for i in range(3) if m[i] < 0)  # uncut edge a-b
                a, b, c = tri[i], tri[(i + 1) % 3], tri[(i + 2) % 3]
                bc, ca = m[(i + 1) % 3], m[(i + 2) % 3]
                d1 = ((self.v[a] - self.v[bc]) ** 2).sum()
                d2 = ((self.v[b] - self.v[ca]) ** 2).sum()
                out = [[a, b, bc], [a, bc, ca], [ca, bc, c]] if d1 < d2 else [[a, b, ca], [b, bc, ca], [ca, bc, c]]
            else:
                a, b, c = tri
                out = [[a, m[0], m[2]], [m[0], b, m[1]], [m[2], m[1], c], [m[0], m[1], m[2]]]
            faces += out
            colors += [col] * len(out)
        self.f = np.array(faces, int).reshape(-1, 3)
        self.c = np.array(colors, object)


def join(meshes):
    meshes = [m for m in meshes if m is not None and len(m.f)]
    off, v, f, c, w = 0, [], [], [], []
    for m in meshes:
        v.append(m.v); f.append(m.f + off); c.append(m.c); w.append(m.w)
        off += len(m.v)
    return Mesh(np.vstack(v), np.vstack(f), np.concatenate(c), np.vstack(w))


class Body(Mesh):
    """The fighter's body without comb, seams merged. character_body.npz comes from FighterMeshBuilder (see BodyDump)."""
    _cached = None

    @staticmethod
    def get():
        if Body._cached is None:
            d = np.load(os.path.join(HERE, "character_body.npz"))
            _, first, inverse = np.unique(np.round(d["v"], 5), axis=0, return_index=True, return_inverse=True)
            w = np.zeros((len(d["v"]), MAX_BONES))
            for k in range(4):
                np.add.at(w, (np.arange(len(w)), d["bones"][:, k]), d["weights"][:, k])
            b = Body(d["v"][first], inverse.reshape(-1)[d["f"]], "skin", w[first])
            b.n = d["n"][first].astype(float)
            b.accent = d["accent"]
            b.c[b.accent] = "accent"
            Body._cached = b
        return Body._cached


def arm_of(w):
    return w[:, 4:8].sum(1)


def shell(field, thickness, color, edge=0.012, detail=1, sink=0.004):
    """Clothing. field(p, n, w) is a distance in metres to the border, positive inside."""
    b = Body.get()
    f0 = field(b.v, b.n, b.w)
    keep = (f0[b.f].max(1) > -0.012)
    used, inv = np.unique(b.f[keep], return_inverse=True)
    m = Mesh(b.v[used].copy(), inv.reshape(-1, 3), color, b.w[used].copy())
    m.n = b.n[used].copy()
    for _ in range(detail):  # finer triangles only near the border
        val = field(m.v, m.n, m.w)
        e = np.stack([m.f, np.roll(m.f, -1, 1)], 2).reshape(-1, 2)
        e = np.unique(np.sort(e, 1), axis=0)
        lo, hi = np.minimum(val[e[:, 0]], val[e[:, 1]]), np.maximum(val[e[:, 0]], val[e[:, 1]])
        e = e[(lo < edge * 1.3) & (hi > -0.004) & (np.linalg.norm(m.v[e[:, 0]] - m.v[e[:, 1]], axis=1) > .007)]
        p0, p1, n0, n1 = m.v[e[:, 0]], m.v[e[:, 1]], m.n[e[:, 0]], m.n[e[:, 1]]
        d = p1 - p0
        t0, t1 = d - (d * n0).sum(1)[:, None] * n0, d - (d * n1).sum(1)[:, None] * n1
        m._insert(e, np.full(len(e), .5), curved=(p0 + p1) / 2 + (t0 - t1) / 8)
    val = field(m.v, m.n, m.w)
    for level in (0.0, edge * .25, edge):
        m._split(val, level)
        val = m._values
    keep = val[m.f].min(1) >= 0
    keep &= val[m.f].max(1) > 0
    used, inv = np.unique(m.f[keep], return_inverse=True)
    m.f, m.c = inv.reshape(-1, 3), m.c[keep]
    m.v, m.w, m.n, val = m.v[used], m.w[used], m.n[used], val[used]
    s = np.clip(val / edge, 0, 1)
    t = thickness(m.v) if callable(thickness) else thickness
    h = (t + sink) * np.sqrt(np.maximum(0, 1 - (1 - s) ** 2)) - sink
    m.v = m.v + m.n * h[:, None]
    del m.n
    return m


# ------------------------------------------------------------------ 2D fields (positive inside)

def poly(q, pts, grow=0.0):
    """Signed distance to a polygon."""
    pts = np.asarray(pts, float)
    d = np.full(len(q), 1e9)
    inside = np.zeros(len(q), bool)
    for a, b in zip(pts, np.roll(pts, -1, 0)):
        e = b - a
        w = q - a
        t = np.clip((w @ e) / (e @ e), 0, 1)
        d = np.minimum(d, np.linalg.norm(w - t[:, None] * e, axis=1))
        cross = ((a[1] > q[:, 1]) != (b[1] > q[:, 1]))
        with np.errstate(divide="ignore", invalid="ignore"):
            x = (b[0] - a[0]) * (q[:, 1] - a[1]) / (b[1] - a[1]) + a[0]
        inside ^= cross & (q[:, 0] < x)
    return np.where(inside, d, -d) + grow


def oval(q, c, r):
    r = np.asarray(r, float)
    d = (q - np.asarray(c)) / r
    k = np.linalg.norm(d, axis=1)
    g = np.linalg.norm(d / r, axis=1)
    return np.where(k > 1e-6, k * (1 - k) / np.maximum(g, 1e-9), r.min())


def band(x, lo, hi):
    return np.minimum(x - lo, hi - x)


def both_and(*f):
    return np.minimum.reduce(f)


def either(*f):
    return np.maximum.reduce(f)


def star(n, r0, r1, turn=90):
    a = np.radians(np.arange(n * 2) * 180 / n + turn)
    r = np.where(np.arange(n * 2) % 2 == 0, r0, r1)
    return np.stack([np.cos(a) * r, np.sin(a) * r], 1)


# ------------------------------------------------------------------ solids

def _grid(nu, nv, closed=True):
    f = []
    for v in range(nv - 1):
        for u in range(nu if closed else nu - 1):
            a, b = v * nu + u, v * nu + (u + 1) % nu
            f += [[a, b, b + nu], [a, b + nu, a + nu]]
    return f


def _outward(m, center=None):
    """Turns a closed solid so that its faces look outwards (positive volume)."""
    a, b, c = (m.v[m.f[:, i]] for i in range(3))
    if (np.cross(a, b) * c).sum() < 0:
        m.f = m.f[:, ::-1]
    return m


def lathe(profile, color, seg=28, smooth=2, sx=1.0, sz=1.0):
    """profile: (radius, y) from bottom to top. Rounded by corner cutting."""
    p = np.asarray(profile, float)
    for _ in range(smooth):
        q = [p[0]]
        for a, b in zip(p[:-1], p[1:]):
            q += [a * .75 + b * .25, a * .25 + b * .75]
        p = np.array(q + [p[-1]])
    a = np.arange(seg) / seg * 2 * math.pi
    v = np.concatenate([np.stack([np.cos(a) * r * sx, np.full(seg, y), np.sin(a) * r * sz], 1) for r, y in p])
    f = _grid(seg, len(p))
    n = len(v)
    v = np.vstack([v, [0, p[0][1], 0], [0, p[-1][1], 0]])
    for u in range(seg):
        f += [[n, (u + 1) % seg, u], [n + 1, n - seg + u, n - seg + (u + 1) % seg]]
    return _outward(Mesh(*_weld(v, f), color))


def _weld(v, f):
    _, first, inv = np.unique(np.round(v, 6), axis=0, return_index=True, return_inverse=True)
    f = inv.reshape(-1)[np.asarray(f)]
    f = f[(f[:, 0] != f[:, 1]) & (f[:, 1] != f[:, 2]) & (f[:, 2] != f[:, 0])]
    return v[first], f


def ball(center, r, color, seg=16, rows=11, turn=None):
    r = np.broadcast_to(np.asarray(r, float), 3)
    a = np.linspace(-math.pi / 2, math.pi / 2, rows)
    m = lathe(np.stack([np.cos(a), np.sin(a)], 1), color, seg, 0)
    m.v = m.v * r
    return m.move(center, turn)


def box(center, half, rnd, color, turn=None, n=3):
    """Rounded box."""
    half, v, f = np.asarray(half, float), [], []
    g = np.concatenate([-1 - np.linspace(1, 0, n + 1) * 1e-0, 1 + np.linspace(0, 1, n + 1)])  # corner samples
    k = len(g)
    for axis in range(3):
        for side in (-1, 1):
            o = len(v)
            for i in g:
                for j in g:
                    d = np.zeros(3)
                    s = lambda x: (x - math.copysign(1, x))
                    d[axis] = side
                    d[(axis + 1) % 3] = math.tan(s(i) * math.pi / 4)
                    d[(axis + 2) % 3] = math.tan(s(j) * math.pi / 4)
                    c = np.zeros(3)
                    c[axis] = side
                    c[(axis + 1) % 3], c[(axis + 2) % 3] = math.copysign(1, i), math.copysign(1, j)
                    v.append(c * (half - rnd) + unit(d) * rnd)
            for i in range(k - 1):
                for j in range(k - 1):
                    a = o + i * k + j
                    q = [[a, a + k, a + k + 1], [a, a + k + 1, a + 1]]
                    f += q if side > 0 else [t[::-1] for t in q]
    v, f = _weld(np.array(v), f)
    return _outward(Mesh(v, f, color)).move(center, turn)


def _spline(pts, n):
    p = np.asarray(pts, float)
    if len(p) == 2:
        return p[0] + (p[1] - p[0]) * np.linspace(0, 1, n)[:, None]
    q = np.vstack([2 * p[0] - p[1], p, 2 * p[-1] - p[-2]])
    out = []
    for t in np.linspace(0, len(p) - 1, n):
        i = min(int(t), len(p) - 2)
        u = t - i
        a, b, c, d = q[i:i + 4]
        out.append(.5 * (2 * b + (c - a) * u + (2 * a - 5 * b + 4 * c - d) * u * u + (3 * b - a - 3 * c + d) * u ** 3))
    return np.array(out)


def tube(pts, radii, color, seg=10, n=12, flat=1.0, up=(0, 1, 0), closed=False, caps=True):
    """Rounded tube through points. radii: values along it. flat < 1 squeezes it along `up`."""
    if closed:
        path = np.asarray(pts, float)
        n = len(path)
        r = np.full(n, float(np.mean(radii)))
        tan = unit(np.roll(path, -1, 0) - np.roll(path, 1, 0))
    else:
        path = _spline(pts, n)
        r = np.interp(np.linspace(0, 1, n), np.linspace(0, 1, len(np.atleast_1d(radii))), np.atleast_1d(radii)) if np.ndim(radii) else np.full(n, float(radii))
        tan = unit(np.gradient(path, axis=0))
        if caps:  # hemispherical ends
            s = np.radians([0, 35, 65])
            head = [(path[0] - tan[0] * r[0] * math.sin(a), r[0] * math.cos(a), tan[0]) for a in s[:0:-1]]
            tail = [(path[-1] + tan[-1] * r[-1] * math.sin(a), r[-1] * math.cos(a), tan[-1]) for a in s[1:]]
            path = np.vstack([[h[0] for h in head], path, [h[0] for h in tail]])
            r = np.concatenate([[h[1] for h in head], r, [h[1] for h in tail]])
            tan = np.vstack([[h[2] for h in head], tan, [h[2] for h in tail]])
            n = len(path)
    up = np.asarray(up, float)
    side = np.cross(up, tan)
    bad = np.linalg.norm(side, axis=1) < .15
    side[bad] = np.cross(np.array([0.02, 0.1, 1.0]), tan[bad])
    side = unit(side)
    for i in range(1, n):  # no sudden flips
        if side[i] @ side[i - 1] < 0:
            side[i] *= -1
    nor = np.cross(tan, side)
    a = np.arange(seg) / seg * 2 * math.pi
    v = np.concatenate([path[i] + r[i] * (np.outer(np.cos(a), side[i]) + flat * np.outer(np.sin(a), nor[i])) for i in range(n)])
    f = _grid(seg, n)
    if closed:
        for u in range(seg):
            a0, b0 = (n - 1) * seg + u, (n - 1) * seg + (u + 1) % seg
            f += [[a0, b0, (u + 1) % seg], [a0, (u + 1) % seg, u]]
    else:
        k = len(v)
        v = np.vstack([v, path[0] - tan[0] * r[0] * .25, path[-1] + tan[-1] * r[-1] * .25])
        for u in range(seg):
            f += [[k, (u + 1) % seg, u], [k + 1, k - seg + u, k - seg + (u + 1) % seg]]
    m = _outward(Mesh(v, f, color))
    m.along = np.linspace(0, 1, n).repeat(seg)
    return m


def lock(root, tip, r, color, bend=(0, 0, 0), flat=.6, up=(0, 0, 1), seg=8, n=7, end=.12):
    """A fat tuft of fur or hair: thick at the root, bluntly pointed at the tip."""
    root, tip = np.asarray(root, float), np.asarray(tip, float)
    mid = (root + tip) / 2 + np.asarray(bend, float)
    return tube([root, mid, tip], [r * .9, r, r * .72, r * end], color, seg, n, flat, up)


def ring(center, major, minor, color, turn=None, seg=28, tube_seg=9, sy=1.0):
    a = np.arange(seg) / seg * 2 * math.pi
    path = np.stack([np.cos(a) * major, np.sin(a) * major * sy, np.zeros(seg)], 1)
    return tube(path, minor, color, tube_seg, closed=True, up=(0, 0, 1)).move(center, turn)


def plate(outline, depth, bevel, color, center=(0, 0, 0), turn=None, steps=3):
    """Star-shaped outline in XY, extruded along Z with rounded edges."""
    o = np.asarray(outline, float)
    c = o.mean(0)
    size = np.linalg.norm(o - c, axis=1).max()
    rows = []
    for s in np.linspace(0, math.pi / 2, steps + 1):
        rows.append((1 - bevel * (1 - math.sin(s)) / size, -depth / 2 + bevel * (1 - math.cos(s)) ))
    rows = rows + [(k, -z) for k, z in rows[::-1]]
    v = np.concatenate([np.column_stack([c + (o - c) * k, np.full(len(o), z)]) for k, z in rows])
    n = len(o)
    f = _grid(n, len(rows))
    v = np.vstack([v, [*c, rows[0][1]], [*c, rows[-1][1]]])
    for u in range(n):
        f += [[len(v) - 2, (u + 1) % n, u], [len(v) - 1, len(v) - 2 - n + u, len(v) - 2 - n + (u + 1) % n]]
    return _outward(Mesh(v, f, color)).move(center, turn)


def sheet(point, nu, nv, thick, color):
    """Solid cloth. point(u, v) for u, v in 0..1."""
    us, vs = np.linspace(0, 1, nu), np.linspace(0, 1, nv)
    g = np.array([[point(u, v) for u in us] for v in vs])
    n = unit(np.cross(np.gradient(g, axis=1), np.gradient(g, axis=0)))
    # The border row keeps the full size, the faces are inset, so the hem is round.
    top, bottom = g + n * thick / 2, g - n * thick / 2
    v = np.concatenate([top.reshape(-1, 3), bottom.reshape(-1, 3)])
    k = nu * nv
    f = _grid(nu, nv, False)
    f += [[a + k, c + k, b + k] for a, b, c in f[:]]
    rim = [i for i in range(nu)] + [j * nu + nu - 1 for j in range(1, nv)] + [(nv - 1) * nu + i for i in range(nu - 2, -1, -1)] + [j * nu for j in range(nv - 2, 0, -1)]
    mid, out = len(v), []
    flat = g.reshape(-1, 3)
    c = flat.mean(0)
    for i in range(len(rim)):
        a, b = flat[rim[i - 1]], flat[rim[(i + 1) % len(rim)]]
        d = unit(np.cross(b - a, n.reshape(-1, 3)[rim[i]]))
        out.append(flat[rim[i]] + d * thick * .5 * (1 if d @ (flat[rim[i]] - c) > 0 else -1))
    v = np.vstack([v, out])
    for i in range(len(rim)):
        j = (i + 1) % len(rim)
        a, b, ma, mb = rim[i], rim[j], mid + i, mid + j
        f += [[b, a, ma], [b, ma, mb], [a + k, b + k, ma], [b + k, mb, ma]]
    m = _outward(Mesh(v, f, color))
    par = np.array([[u, w] for w in vs for u in us])
    m.uv = np.vstack([par, par, par[rim]])
    return m


def blob(shapes, blend, voxel, color):
    """Smooth union of (a, b, ra, rb) capsules, meshed with surface nets."""
    sh = [(np.asarray(a, float), np.asarray(b, float) + 1e-6, ra, rb) for a, b, ra, rb in shapes]

    def sdf(p):
        d = None
        for a, b, ra, rb in sh:
            e = b - a
            t = np.clip(((p - a) @ e) / (e @ e), 0, 1)
            q = np.linalg.norm(p - a - t[..., None] * e, axis=-1) - (ra + (rb - ra) * t)
            if d is None:
                d = q
            else:
                h = np.maximum(blend - np.abs(d - q), 0)
                d = np.minimum(d, q) - h * h / (4 * blend)
        return d

    lo = np.min([np.minimum(a - ra, b - rb) for a, b, ra, rb in sh], 0) - voxel * 2
    hi = np.max([np.maximum(a + ra, b + rb) for a, b, ra, rb in sh], 0) + voxel * 2
    ax = [np.arange(lo[i], hi[i] + voxel, voxel) for i in range(3)]
    g = np.stack(np.meshgrid(*ax, indexing="ij"), -1)
    d = sdf(g)
    shp = np.array(d.shape) - 1
    corners = [np.array([i, j, k]) for i in (0, 1) for j in (0, 1) for k in (0, 1)]
    val = np.stack([d[c[0]:c[0] + shp[0], c[1]:c[1] + shp[1], c[2]:c[2] + shp[2]] for c in corners], -1)
    mixed = (val < 0).any(-1) & (val >= 0).any(-1)
    cells = np.argwhere(mixed)
    index = -np.ones(shp, int)
    index[mixed] = np.arange(len(cells))
    cv = val[mixed]
    acc, cnt = np.zeros((len(cells), 3)), np.zeros(len(cells))
    for i, a in enumerate(corners):
        for j, b in enumerate(corners):
            if (b - a).sum() != 1 or (b < a).any():
                continue
            x = (cv[:, i] < 0) != (cv[:, j] < 0)
            t = np.where(x, cv[:, i] / np.where(x, cv[:, i] - cv[:, j], 1), 0)
            acc += np.where(x[:, None], a + (b - a) * t[:, None], 0)
            cnt += x
    v = lo + (cells + acc / cnt[:, None]) * voxel

    def grad(p):
        e = 1e-3
        return unit(np.stack([sdf(p + e * A(*o)) - sdf(p - e * A(*o)) for o in ((1, 0, 0), (0, 1, 0), (0, 0, 1))], -1))
    f = []
    for axis in range(3):
        u, w = (axis + 1) % 3, (axis + 2) % 3
        s = [slice(1, None)] * 3
        s[axis] = slice(None)
        o = np.argwhere(np.ones([shp[i] - (i != axis) for i in range(3)]))
        o[:, u] += 1
        o[:, w] += 1
        a = d[tuple(o.T)] < 0
        nxt = o.copy()
        nxt[:, axis] += 1
        b = d[tuple(nxt.T)] < 0
        o, a = o[a != b], a[a != b]
        q = []
        for du, dw in ((0, 0), (1, 0), (1, 1), (0, 1)):
            c = o.copy()
            c[:, u] -= du
            c[:, w] -= dw
            q.append(index[tuple(c.T)])
        q = np.stack(q, 1)
        q[~a] = q[~a][:, ::-1]
        f.append(np.vstack([q[:, [0, 1, 2]], q[:, [0, 2, 3]]]))
    f = np.vstack(f)
    for _ in range(3):  # relax, then back to the surface
        s, k = np.zeros_like(v), np.zeros(len(v))
        for i in range(3):
            np.add.at(s, f[:, i], v[f[:, (i + 1) % 3]])
            np.add.at(k, f[:, i], 1)
        v = v * .5 + s / k[:, None] * .5
        v -= grad(v) * sdf(v)[:, None]
    return _outward(Mesh(v, f, color))


# ------------------------------------------------------------------ the head as a distance field (same numbers as FighterMeshBuilder)

def head_sdf(p):
    def capsule(a, b, r):
        a, b = A(*a) + HEAD, A(*b) + HEAD
        e = b - a
        t = np.clip(((p - a) @ e) / (e @ e), 0, 1)
        return np.linalg.norm(p - a - t[..., None] * e, axis=-1) - r

    def union(a, b, k):
        h = np.maximum(k - np.abs(a - b), 0)
        return np.minimum(a, b) - h * h / (4 * k)
    q = np.abs(p - HEAD - A(0, .195, .005)) - (A(.232, .185, .190) - .155)
    d = np.linalg.norm(np.maximum(q, 0), axis=-1) + np.minimum(q.max(-1), 0) - .155
    return union(d, capsule((-.125, .110, .055), (.125, .110, .055), .120), .05)


def head_normal(p):
    e = 1e-3
    return unit(np.stack([head_sdf(p + e * A(*o)) - head_sdf(p - e * A(*o)) for o in ((1, 0, 0), (0, 1, 0), (0, 0, 1))], -1))


def on_face(q):
    """Face-plane points (x, y from the head joint) -> surface points and normals, from the front."""
    q = np.atleast_2d(q)
    p = np.column_stack([q[:, 0], q[:, 1] + HEAD[1], np.full(len(q), .4)])
    for _ in range(60):
        p[:, 2] -= np.clip(head_sdf(p), -.05, .05)
    return p, head_normal(p)


def on_head(direction, out=0.0, center=(0, .19, 0)):
    """Surface point in a direction from the middle of the head, with its normal."""
    d = unit(np.atleast_2d(np.asarray(direction, float)))
    c = HEAD + A(*center)
    t = np.full(len(d), .5)
    for _ in range(60):
        t -= head_sdf(c + d * t[:, None])
    p = c + d * t[:, None]
    n = head_normal(p)
    return p + n * out, n


# ------------------------------------------------------------------ face stickers

class Face:
    """Collects stickers on the front of the head. Everything sits `base` above the skin."""

    def __init__(self, base=0.0):
        self.base = base
        self.parts = []

    def sticker(self, outline, color, lift=0.001, dome=0.006, center=None):
        o = np.asarray(outline, float)
        c = o.mean(0) if center is None else np.asarray(center, float)
        rows = [(.45, 1), (.8, 1), (1, 1), (1, 0)]
        q, h = [c[None]], [lift + dome]
        for s, on in rows:
            q.append(c + (o - c) * s)
            h += [(lift + dome * math.sqrt(max(0, 1 - s * s))) if on else -.006 - self.base] * len(o)
        p, n = on_face(np.vstack(q))
        k = len(o)
        f = [[0, 1 + i, 1 + (i + 1) % k] for i in range(k)]
        f += [[a + 1, b + 1, c2 + 1] for a, b, c2 in np.array(_grid(k, len(rows))).tolist()]
        v = p + n * (np.array(h) + self.base)[:, None]
        m = Mesh(v, f, color)
        a, b, c3 = (v[m.f[:, i]] for i in range(3))
        if (np.cross(b - a, c3 - a) * n[m.f[:, 0]])[:k].sum() < 0:
            m.f = m.f[:, ::-1]
        self.parts.append(m)
        return self

    def stroke(self, pts, width, color, lift=0.001, height=0.007, n=14, taper=0.0):
        path = _spline(np.asarray(pts, float), n)
        tan = unit(np.gradient(path, axis=0))
        t = np.linspace(0, 1, n)
        w = np.full(n, float(width)) if np.ndim(width) == 0 else np.interp(t, np.linspace(0, 1, len(width)), width)
        w = w * (1 - taper * np.abs(t * 2 - 1) ** 2)
        # round ends
        ends = [(path[0] - tan[0] * w[0] * s, w[0] * math.sqrt(1 - s * s), tan[0]) for s in (.92, .6)]
        tails = [(path[-1] + tan[-1] * w[-1] * s, w[-1] * math.sqrt(1 - s * s), tan[-1]) for s in (.6, .92)]
        path = np.vstack([[e[0] for e in ends], path, [e[0] for e in tails]])
        w = np.concatenate([[e[1] for e in ends], w, [e[1] for e in tails]])
        tan = np.vstack([[e[2] for e in ends], tan, [e[2] for e in tails]])
        nor = np.stack([-tan[:, 1], tan[:, 0]], 1)
        cols = [(-1, None), (-1, .35), (-.55, .85), (0, 1), (.55, .85), (1, .35), (1, None)]
        full = max(w.max(), 1e-6)
        q = np.concatenate([path + nor * (w * s)[:, None] for s, _ in cols])
        h = np.concatenate([np.full(len(path), -.006 - self.base) if k is None else lift + height * k * np.sqrt(np.clip(w / full, 0, 1)) for _, k in cols])
        p, nn = on_face(q)
        v = p + nn * (h + self.base)[:, None]
        m = Mesh(v, _grid(len(path), len(cols), False), color)
        a, b, c = (v[m.f[:, i]] for i in range(3))
        if (np.cross(b - a, c - a) * nn[m.f[:, 0]]).sum() < 0:
            m.f = m.f[:, ::-1]
        self.parts.append(m)
        return self

    def add(self, mesh):
        self.parts.append(mesh)
        return self

    def mesh(self):
        return join(self.parts).on("Head") if self.parts else None


def ellipse(c, r, n=26, turn=0):
    a = np.arange(n) / n * 2 * math.pi
    p = np.stack([np.cos(a) * r[0], np.sin(a) * r[1]], 1)
    t = math.radians(turn)
    return p @ np.array([[math.cos(t), math.sin(t)], [-math.sin(t), math.cos(t)]]) + np.asarray(c)


def clip(outline, point, normal):
    """Cuts away the side of a convex outline that `normal` points to."""
    o, n = np.asarray(outline, float), np.asarray(normal, float)
    d = (o - np.asarray(point)) @ n
    out = []
    for i in range(len(o)):
        j = (i + 1) % len(o)
        if d[i] <= 0:
            out.append(o[i])
        if d[i] * d[j] < 0:
            out.append(o[i] + (o[j] - o[i]) * d[i] / (d[i] - d[j]))
    return np.array(out)


def resample(outline, n=30):
    o = np.asarray(outline, float)
    c = np.vstack([o, o[:1]])
    s = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(c, axis=0), axis=1))])
    t = np.arange(n) / n * s[-1]
    return np.stack([np.interp(t, s, c[:, 0]), np.interp(t, s, c[:, 1])], 1)


def rounded(pts, r=.3, n=30):
    """Polygon with its corners cut round."""
    p = np.asarray(pts, float)
    for _ in range(3):
        q = []
        for a, b in zip(p, np.roll(p, -1, 0)):
            q += [a * (1 - r) + b * r, a * r + b * (1 - r)]
        p = np.array(q)
        r = .25
    return resample(p, n)


# ------------------------------------------------------------------ normals

def corner_normals(m, degrees=50):
    a, b, c = (m.v[m.f[:, i]] for i in range(3))
    fn = np.cross(b - a, c - a)
    area = np.linalg.norm(fn, axis=1)
    un = fn / np.maximum(area, 1e-14)[:, None]
    limit = math.cos(math.radians(degrees))
    by = [[] for _ in range(len(m.v))]
    for i, t in enumerate(m.f.tolist()):
        for k in t:
            by[k].append(i)
    out = np.zeros((len(m.f), 3, 3))
    for i, t in enumerate(m.f.tolist()):
        for k in range(3):
            near = np.array(by[t[k]])
            ok = un[near] @ un[i] > limit
            s = fn[near][ok].sum(0)
            l = math.sqrt(s @ s)
            out[i, k] = s / l if l > 1e-14 else un[i]
    return out


# ------------------------------------------------------------------ fewer triangles

def decimate(m, target):
    """Blender's edge collapse. Colour borders and hems stay; skin weights are taken along."""
    if len(m.f) <= target:
        return m
    import bpy
    m.v, idx = m.v, m.f
    used, inv = np.unique(idx, return_inverse=True)
    m = Mesh(m.v[used], inv.reshape(-1, 3), m.c, m.w[used])
    names = sorted(set(m.c))
    code = np.array([names.index(c) for c in m.c])
    me = bpy.data.meshes.new("d")
    me.from_pydata(m.v.tolist(), [], m.f.tolist())
    for n in names:
        me.materials.append(bpy.data.materials.get(n) or bpy.data.materials.new("d_" + n))
    me.polygons.foreach_set("material_index", code)
    o = bpy.data.objects.new("d", me)
    bpy.context.scene.collection.objects.link(o)
    for k in range(MAX_BONES):
        g = o.vertex_groups.new(name=str(k))
        for i in np.nonzero(m.w[:, k] > 1e-4)[0]:
            g.add([int(i)], float(m.w[i, k]), "REPLACE")
    free = np.ones(len(m.v))
    lo, hi = np.full(len(m.v), 99), np.full(len(m.v), -1)
    for i in range(3):
        np.minimum.at(lo, m.f[:, i], code)
        np.maximum.at(hi, m.f[:, i], code)
    free[lo != hi] = 0
    e = np.sort(np.stack([m.f, np.roll(m.f, -1, 1)], 2).reshape(-1, 2), 1)
    e, n = np.unique(e, axis=0, return_counts=True)
    free[e[n == 1]] = .25
    g = o.vertex_groups.new(name="free")
    for i, w in enumerate(free):
        g.add([i], float(w), "REPLACE")
    d = o.modifiers.new("d", "DECIMATE")
    d.ratio, d.vertex_group, d.vertex_group_factor = target / len(m.f), "free", 1.0
    r = o.evaluated_get(bpy.context.evaluated_depsgraph_get()).to_mesh()
    r.calc_loop_triangles()
    v = np.array([x.co[:] for x in r.vertices])
    w = np.zeros((len(v), MAX_BONES))
    for i, x in enumerate(r.vertices):
        for q in x.groups:
            if q.group < MAX_BONES:
                w[i, q.group] = q.weight
    w /= np.maximum(w.sum(1, keepdims=True), 1e-9)
    f = np.array([t.vertices[:] for t in r.loop_triangles])
    c = np.array([names[t.material_index] for t in r.loop_triangles], object)
    bpy.data.objects.remove(o)
    return Mesh(v, f, c, w)
