"""Tiny vertex-colour mesh builder: lofts, tubes, ellipsoids, boxes. All lighting is baked."""
import math
from ursina import Mesh, color

_L = (.4, .8, .35)
_n = math.sqrt(_L[0] ** 2 + _L[1] ** 2 + _L[2] ** 2)
LIGHT = (_L[0] / _n, _L[1] / _n, _L[2] / _n)


def hsvc(h, s, v, a=1):
    return color.hsv(h % 360, max(0.0, min(1.0, s)), max(0.0, min(1.0, v)), a)

def sub(a, b): return (a[0] - b[0], a[1] - b[1], a[2] - b[2])
def cross(a, b): return (a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0])
def vlen(a): return math.sqrt(a[0] * a[0] + a[1] * a[1] + a[2] * a[2])

def norm(a):
    l = vlen(a) or 1.0
    return (a[0] / l, a[1] / l, a[2] / l)

def basis(d):
    d = norm(d)
    h = (0.0, 1.0, 0.0) if abs(d[1]) < .9 else (1.0, 0.0, 0.0)
    u = norm(cross(d, h))
    w = cross(d, u)
    return d, u, w

def ring_pts(c, u, v, ru, rv, n):
    out = []
    for k in range(n):
        a = 2 * math.pi * k / n
        ca, sa = math.cos(a) * ru, math.sin(a) * rv
        out.append((c[0] + u[0] * ca + v[0] * sa, c[1] + u[1] * ca + v[1] * sa, c[2] + u[2] * ca + v[2] * sa))
    return out

def avg(pts):
    n = float(len(pts))
    return (sum(p[0] for p in pts) / n, sum(p[1] for p in pts) / n, sum(p[2] for p in pts) / n)


class MB:
    """colour tuples: (h, s, v)  = shaded,  (h, s, v, 1) = emissive (unshaded)"""
    def __init__(self):
        self.v = []
        self.c = []

    def _emit(self, a, b, c, col, n):
        if len(col) > 3 and col[3]:
            h, s, v = col[0], col[1], col[2]
        else:
            sh = .55 + .45 * max(0.0, n[0] * LIGHT[0] + n[1] * LIGHT[1] + n[2] * LIGHT[2])
            h, s, v = col[0], col[1], col[2] * sh
        k = hsvc(h, s, v)
        self.v.extend((a, b, c))
        self.c.extend((k, k, k))

    def tri(self, a, b, c, col, center=None):
        n = cross(sub(b, a), sub(c, a))
        l = vlen(n)
        if l < 1e-9:
            return
        n = (n[0] / l, n[1] / l, n[2] / l)
        if center is not None:
            f = ((a[0] + b[0] + c[0]) / 3 - center[0], (a[1] + b[1] + c[1]) / 3 - center[1], (a[2] + b[2] + c[2]) / 3 - center[2])
            if n[0] * f[0] + n[1] * f[1] + n[2] * f[2] < 0:
                n = (-n[0], -n[1], -n[2])
        elif n[1] < 0:
            n = (-n[0], -n[1], -n[2])
        self._emit(a, b, c, col, n)

    def quad(self, a, b, c, d, col, center=None):
        self.tri(a, b, c, col, center)
        self.tri(a, c, d, col, center)

    def qf(self, a, b, c, d, col, n):          # quad with a forced normal
        self._emit(a, b, c, col, n)
        self._emit(a, c, d, col, n)

    def skin(self, rings, colfn, center=None):
        n = len(rings[0])
        cents = [avg(r) for r in rings]
        for i in range(len(rings) - 1):
            cc = center if center is not None else avg([cents[i], cents[i + 1]])
            for k in range(n):
                k2 = (k + 1) % n
                self.quad(rings[i][k], rings[i][k2], rings[i + 1][k2], rings[i + 1][k], colfn(i, k), cc)

    def cap(self, rg, col, center):
        c0 = avg(rg)
        n = len(rg)
        for k in range(n):
            self.tri(c0, rg[k], rg[(k + 1) % n], col, center)

    def tube(self, p0, p1, r0, r1, col, sides=6, colfn=None):
        d, u, w = basis(sub(p1, p0))
        rings = [ring_pts(p0, u, w, r0, r0, sides), ring_pts(p1, u, w, r1, r1, sides)]
        self.skin(rings, colfn or (lambda i, k: col))

    def ell(self, c, rx, ry, rz, col, rings=5, sides=8, colfn=None):
        rs = []
        for i in range(rings + 1):
            lat = -math.pi / 2 + math.pi * i / rings
            f = math.cos(lat)
            rs.append(ring_pts((c[0], c[1] + ry * math.sin(lat), c[2]), (1, 0, 0), (0, 0, 1), rx * f, rz * f, sides))
        self.skin(rs, colfn or (lambda i, k: col), center=c)

    def box(self, c, sx, sy, sz, col, yaw=0.0):
        hx, hy, hz = sx / 2, sy / 2, sz / 2
        ca, sa = math.cos(math.radians(yaw)), math.sin(math.radians(yaw))
        pts = []
        for x in (-hx, hx):
            for y in (-hy, hy):
                for z in (-hz, hz):
                    pts.append((c[0] + x * ca + z * sa, c[1] + y, c[2] - x * sa + z * ca))
        for f in ((0, 1, 3, 2), (4, 5, 7, 6), (0, 1, 5, 4), (2, 3, 7, 6), (0, 2, 6, 4), (1, 3, 7, 5)):
            self.quad(pts[f[0]], pts[f[1]], pts[f[2]], pts[f[3]], col, c)

    def extrude(self, poly, axis, a0, a1, col):
        def P(p, a):
            if axis == 'y':
                return (p[0], a, p[1])
            if axis == 'x':
                return (a, p[0], p[1])
            return (p[0], p[1], a)
        n = len(poly)
        cx = sum(p[0] for p in poly) / n
        cy = sum(p[1] for p in poly) / n
        cen = P((cx, cy), (a0 + a1) / 2)
        for i in range(1, n - 1):
            self.tri(P(poly[0], a1), P(poly[i], a1), P(poly[i + 1], a1), col, cen)
            self.tri(P(poly[0], a0), P(poly[i], a0), P(poly[i + 1], a0), col, cen)
        for i in range(n):
            j = (i + 1) % n
            self.quad(P(poly[i], a0), P(poly[j], a0), P(poly[j], a1), P(poly[i], a1), col, cen)

    def mesh(self):
        return Mesh(vertices=self.v, colors=self.c)
