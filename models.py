"""Procedural models for Wanderer: planets (with patterns, water, rings), sky, ship, cockpit, aliens, trees."""
import math
from ursina import Mesh
from meshkit import MB, hsvc, ring_pts

SHIP_H = 4.1      # distance from ship centre to the bottom of the landing gear


def fbm(x, y, z, s):
    return (math.sin(x * 1.7 + s) * math.sin(y * 1.3 + s * .7) * .45
            + math.sin(x * 3.1 + y * 2.3 + z * 2.9 + s * 1.3) * .30
            + math.sin(z * 5.3 + x * 4.1 - y * 3.3 + s * .4) * .25
            + math.sin(y * 7.7 + z * 6.1 + x * 5.3 + s * 2.1) * .12)

def _lerp3(a, b, t):
    return (a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t, a[2] + (b[2] - a[2]) * t)

# ----------------------------------------------------------------------------- planets
def _surf(style, x, y, z, seed, base, alt):
    n = fbm(x * 2.2, y * 2.2, z * 2.2, seed)
    t = max(0.0, min(1.0, .5 + n * .5))
    h = base[0] + (alt[0] - base[0]) * t
    s = base[1] + (alt[1] - base[1]) * t
    v = base[2] + (alt[2] - base[2]) * t
    if style == 'ash':                                   # dusty, cratered, streaked
        if fbm(x * 6, y * 6, z * 6, seed + 3) > .38:
            v *= .55
            s *= 1.1
        v *= 1 + .1 * math.sin(y * 28 + n * 4)
        return h, s, v, 0
    if style in ('verdis', 'earth'):                     # oceans, continents, ice caps, clouds
        thr = .12 if style == 'earth' else .0
        w = fbm(x * 2.0, y * 2.0, z * 2.0, seed + 1)
        night = 0
        if w > thr:
            q = fbm(x * 5, y * 5, z * 5, seed + 5) * .5 + .5
            if style == 'earth' and q > .62:
                h, s, v = 38, .5, .72
            else:
                h, s, v = 90 + 45 * q, .6, .4 + .25 * q
            if w - thr > .28:
                v += .12
                s -= .1
            if style == 'earth' and fbm(x * 22, y * 22, z * 22, seed + 7) > .55:
                night = -1
        else:
            h, s, v = (188, .5, .8) if thr - w < .06 else (208, .78, .5 + .12 * n)
        if abs(y) > (.86 if style == 'earth' else .92):
            h, s, v, night = 200, .05, 1, 0
        k = max(0.0, min(.85, (fbm(x * 3.5, y * 7, z * 3.5, seed + 9) - .15) * 2.4))
        s *= (1 - k)
        v = v * (1 - k) + k
        if k > .3:
            night = 0
        return h, s, v, night
    if style == 'cinder':                                # black crust with glowing lava cracks
        q = abs(math.sin(n * 10 + y * 4 + x * 2))
        if q < .09:
            return 18 + q * 80, .95, 1, 1
        if q < .2:
            return 14, .8, .35 + .5 * (.2 - q) / .11, .5
        return 8 + 10 * t, .5, .1 + .1 * t, 0
    if style == 'glacia':                                # banded giant with a storm
        b = .5 + .5 * math.sin(y * 11 + n * 2.6)
        h, s, v = 195 + b * 20, .15 + .25 * b, .95 - .25 * (1 - b)
        d = math.sqrt((x - .6) ** 2 + (y + .25) ** 2 + (z - .76) ** 2)
        if d < .26:
            ring = abs(d - .16)
            if ring < .04:
                h, s, v = 205, .55, .55
            elif d < .12:
                h, s, v = 40, .25, .95
        return h, s, v, 0
    if style == 'umbra':                                 # dark violet with glowing veins
        q = abs(math.sin(n * 9 + z * 3))
        if q < .07:
            return 180, .8, 1, 1
        if fbm(x * 8, y * 8, z * 8, seed + 2) > .45:
            return 290, .5, .35, 0
        return h, s, v, 0
    if style == 'moon':
        v = .55 + .2 * t
        if fbm(x * 7, y * 7, z * 7, seed) > .35:
            v *= .6
        return 30, .05, v, 0
    return h, s, v, 0


def planet_mesh(style, base, alt, seed, sun, res=40):
    verts, cols, tris = [], [], []
    W = res * 2 + 1
    for i in range(res + 1):
        lat = math.pi * i / res - math.pi / 2
        cs, y = math.cos(lat), math.sin(lat)
        for j in range(W):
            lon = 2 * math.pi * j / (W - 1)
            x, z = cs * math.cos(lon), cs * math.sin(lon)
            h, s, v, em = _surf(style, x, y, z, seed, base, alt)
            lit = max(0.0, min(1.0, x * sun[0] + y * sun[1] + z * sun[2]))
            sh = .07 + .93 * (lit ** .7)
            if em == -1:
                if lit < .12:
                    h, s, v, em = 50, .5, 1, 1
                else:
                    em = 0
            v = v * (sh * (1 - em) + em)
            verts.append((x * .5, y * .5, z * .5))
            cols.append(hsvc(h, s, v))
    for i in range(res):
        for j in range(W - 1):
            a = i * W + j
            b, c = a + 1, a + W
            tris.append((a, c, b))
            tris.append((b, c, c + 1))
    return Mesh(vertices=verts, triangles=tris, colors=cols)


def ring_mesh(bands, seg=72):
    verts, cols, tris = [], [], []
    for r0, r1, (h, s, v) in bands:
        for k in range(seg):
            a0, a1 = 2 * math.pi * k / seg, 2 * math.pi * (k + 1) / seg
            base = len(verts)
            verts += [(r0 * math.cos(a0), 0, r0 * math.sin(a0)), (r1 * math.cos(a0), 0, r1 * math.sin(a0)),
                      (r1 * math.cos(a1), 0, r1 * math.sin(a1)), (r0 * math.cos(a1), 0, r0 * math.sin(a1))]
            c = hsvc(h, s, v * (.88 + .12 * (((k * 7) % 5) / 4.0)))
            cols += [c, c, c, c]
            tris += [(base, base + 1, base + 2), (base, base + 2, base + 3)]
    return Mesh(vertices=verts, triangles=tris, colors=cols)


def dome_mesh(hor, zen, grd, res=28, nebula=None):
    verts, cols, tris = [], [], []
    W = res * 2 + 1
    for i in range(res + 1):
        lat = math.pi * i / res - math.pi / 2
        cs, y = math.cos(lat), math.sin(lat)
        if y >= 0:
            c = _lerp3(hor, zen, y ** .55)
        else:
            c = _lerp3(hor, grd, min(1.0, -y * 2))
        for j in range(W):
            lon = 2 * math.pi * j / (W - 1)
            vx, vz = cs * math.cos(lon), cs * math.sin(lon)
            verts.append((vx * .5, y * .5, vz * .5))
            cc = c
            if nebula and y > .05:                                    # milky band / nebula clouds across the sky
                band = math.exp(-((vx * .6 + y * .8 - .35) / .28) ** 2)
                n = .5 + .5 * fbm(vx * 3, y * 3, vz * 3, 7)
                k = band * n * nebula[2]
                cc = _lerp3(c, (nebula[0] + 40 * n, nebula[1], min(1.0, c[2] + .35)), min(.85, k))
            cols.append(hsvc(cc[0], cc[1], cc[2]))
    for i in range(res):
        for j in range(W - 1):
            a = i * W + j
            tris.append((a, a + W, a + 1))
            tris.append((a + 1, a + W, a + W + 1))
    return Mesh(vertices=verts, triangles=tris, colors=cols)

# ----------------------------------------------------------------------------- ship
def ship_mesh(wrecked=False):
    mb = MB()
    dk = .42 if wrecked else 1.0
    n = 10
    secs = [(-13, 1.9, 1.7, 0.0), (-11, 3.0, 2.6, 0.0), (-6, 3.6, 3.1, .1), (2, 3.8, 3.3, .2),
            (8, 3.2, 2.7, 0.0), (12, 2.0, 1.6, -.4), (14.5, .9, .8, -.7)]
    rings = [ring_pts((0, cy, z), (1, 0, 0), (0, 1, 0), rx, ry, n) for z, rx, ry, cy in secs]

    def hull(i, k):
        s_ = math.sin(2 * math.pi * k / n)
        if i == 2 and s_ > .1:
            return (12, 0.0 if wrecked else .85, .72 * dk)
        if s_ < -.25:
            return (212, .1, .55 * dk)
        return (210, .06, .84 * dk * (.94 if i % 2 else 1))
    mb.skin(rings, hull)
    mb.cap(rings[0], (215, .1, .3 * dk), (0, 0, 0))
    mb.cap(rings[-1], (215, .1, .5 * dk), (0, 0, 0))
    # cockpit canopy
    cs = [(5.5, 1.7, 1.0, 2.3), (8, 1.9, 1.3, 2.2), (10.5, 1.5, 1.0, 1.6), (12.2, .7, .5, 1.0)]
    crs = [ring_pts((0, cy, z), (1, 0, 0), (0, 1, 0), rx, ry, n) for z, rx, ry, cy in cs]
    mb.skin(crs, lambda i, k: (200, .4, .55) if math.sin(2 * math.pi * k / n) > .5 else (205, .75, .2 * dk + .05))
    # hatch, antenna, dish
    mb.box((0, 3.42, -3.5), 4.2, .1, 5.5, (215, .15, .3 * dk))
    mb.tube((0, 3.3, -8), (0, 6.6, -8.6), .09, .05, (215, .1, .5), 4)
    mb.ell((0, 6.6, -8.6), .7, .12, .7, (215, .1, .7), 3, 8)
    # windows
    if not wrecked:
        for sx in (-1, 1):
            for z in (-3, -1, 1, 3, 5):
                mb.box((sx * 3.8, 1.0, z), .15, .55, .8, (48, .5, 1, 1))
    # wings
    for sx in (-1, 1):
        if wrecked and sx == 1:
            continue
        w = [(sx * 3.4, 3.5), (sx * 15.5, -5.5), (sx * 15.5, -9.0), (sx * 3.4, -8.5)]
        if sx < 0:
            w.reverse()
        mb.extrude(w, 'y', -.9, -.35, (215, .12, .5 * dk))
        tip = [(sx * 13.5, -3.7), (sx * 15.5, -5.5), (sx * 15.5, -9), (sx * 13.8, -8.9)]
        if sx < 0:
            tip.reverse()
        mb.extrude(tip, 'y', -.95, -.3, (12, .0 if wrecked else .85, .7 * dk))
        mb.box((sx * 15.7, -.6, -7.5), .3, .3, .3, (120 if sx > 0 else 0, .9, 1, 1))
        # engine nacelle
        if not (wrecked and sx == 1):
            ec = [(-14, 1.5), (-12, 1.9), (-7, 1.8), (-5, 1.4)]
            er = [ring_pts((sx * 6.4, -.2, z), (1, 0, 0), (0, 1, 0), r, r, n) for z, r in ec]
            mb.skin(er, lambda i, k: (215, .1, .38 * dk) if i != 1 else (12, .4, .4 * dk))
            mb.cap(er[0], (200, .7, 1, 1), (sx * 6.4, -.2, -9))
            mb.extrude([(sx * 3.6, -5), (sx * 5, -5), (sx * 5, -9), (sx * 3.6, -9)][::sx], 'y', -.5, -.1, (215, .12, .5 * dk))
    # tail fins
    mb.extrude([(3.2, -5), (8.2, -11.5), (8.2, -13.2), (3.2, -11)], 'x', -.2, .2, (215, .12, .6 * dk))
    for sx in (-1, 1):
        st = [(sx * 2, -9.5), (sx * 7, -12.5), (sx * 7, -13.5), (sx * 2, -12.5)]
        if sx < 0:
            st.reverse()
        mb.extrude(st, 'y', -.1, .2, (215, .12, .55 * dk))
    # main nozzle
    mb.tube((0, 0, -13), (0, 0, -14.6), 1.3, 1.5, (215, .1, .25))
    mb.cap(ring_pts((0, 0, -14.6), (1, 0, 0), (0, 1, 0), 1.5, 1.5, n), (200, .6, 1, 1), (0, 0, -10))
    # landing gear
    for (x, z, ln) in ((0, 9.5, 0), (-3.4, -5, 0), (3.4, -5, 0)):
        mb.tube((x * .9, -2.6, z), (x, -3.95, z), .28, .22, (215, .1, .3))
        mb.ell((x, -4.0, z), .7, .12, 1.0, (215, .1, .25), 3, 8)
    return mb.mesh()


# ----------------------------------------------------------------------------- cockpit (camera space)
def _dash_y(z):
    return -.30 - .14 * (z - .45)


def _holo(mb, x0, x1, y0, y1, z0, z1, hue, seed=0):
    """floating holographic screen: glowing frame, tinted pane, data lines and a little bar graph"""
    def p(u, v, dz=0.0):
        return (x0 + (x1 - x0) * u, y0 + (y1 - y0) * v, z0 + (z1 - z0) * u - dz)
    fwd = (0, 0, -1)
    mb.qf(p(0, 0), p(1, 0), p(1, 1), p(0, 1), (hue, .8, .30, 1), fwd)
    bu, bv = .012 / abs(x1 - x0), .012 / abs(y1 - y0)
    edge = (hue, .45, 1, 1)
    mb.qf(p(0, 0, .002), p(1, 0, .002), p(1, bv, .002), p(0, bv, .002), edge, fwd)
    mb.qf(p(0, 1 - bv, .002), p(1, 1 - bv, .002), p(1, 1, .002), p(0, 1, .002), edge, fwd)
    mb.qf(p(0, 0, .002), p(bu, 0, .002), p(bu, 1, .002), p(0, 1, .002), edge, fwd)
    mb.qf(p(1 - bu, 0, .002), p(1, 0, .002), p(1, 1, .002), p(1 - bu, 1, .002), edge, fwd)
    line = (hue, .5, .95, 1)
    for i in range(4):
        v = .62 + i * .085
        w = .2 + .25 * (1 + math.sin(i * 1.9 + seed))
        mb.qf(p(.07, v, .003), p(.07 + w, v, .003), p(.07 + w, v + .035, .003), p(.07, v + .035, .003), line, fwd)
    for i in range(7):
        h = .12 + .3 * abs(math.sin(i * 1.3 + seed))
        u = .08 + i * .055
        mb.qf(p(u, .1, .003), p(u + .035, .1, .003), p(u + .035, .1 + h, .003), p(u, .1 + h, .003), (hue + 20, .6, 1, 1), fwd)
    # little radar ring on the right half
    cx, cv, r = .74, .3, .17
    for k in range(16):
        a0, a1 = math.tau * k / 16, math.tau * (k + 1) / 16
        pts = []
        for rr, a in ((r, a0), (r * 1.25, a0), (r * 1.25, a1), (r, a1)):
            pts.append(p(cx + math.cos(a) * rr * abs(y1 - y0) / abs(x1 - x0), cv + math.sin(a) * rr, .003))
        mb.qf(pts[0], pts[1], pts[2], pts[3], line, fwd)
    return p


def cockpit_mesh():
    mb = MB()
    D = _dash_y
    gd, gm, gl = (215, .10, .14), (215, .08, .27), (215, .06, .42)
    up = (0, 1, 0)
    # --- dashboard shell
    mb.qf((-1.6, D(.45), .45), (1.6, D(.45), .45), (1.6, D(1.45), 1.45), (-1.6, D(1.45), 1.45), gm, up)
    mb.qf((-1.6, -1.0, .45), (1.6, -1.0, .45), (1.6, D(.45), .45), (-1.6, D(.45), .45), gd, (0, 0, -1))
    seam = (215, .1, .07)
    for x in (-1.15, -.55, .55, 1.15):
        mb.qf((x - .006, D(.5) + .003, .5), (x + .006, D(.5) + .003, .5), (x + .006, D(1.42) + .003, 1.42), (x - .006, D(1.42) + .003, 1.42), seam, up)
    for i in range(7):                                    # vent grille under the windscreen
        z = 1.29 + i * .018
        mb.qf((-1.1, D(z) + .004, z), (1.1, D(z) + .004, z), (1.1, D(z + .008) + .004, z + .008), (-1.1, D(z + .008) + .004, z + .008), seam, up)
    # --- centre console pod with holo emitter + touch screen
    yt = D(.95) + .09
    mb.box((0, D(.95) + .03, .95), .78, .12, .5, gl)
    mb.box((0, yt + .01, .95), .66, .02, .42, gd)
    mb.qf((-.32, yt + .022, 1.1), (.32, yt + .022, 1.1), (.32, yt + .022, 1.15), (-.32, yt + .022, 1.15), (185, .7, 1, 1), up)
    mb.qf((-.26, yt + .022, .76), (.26, yt + .022, .76), (.26, yt + .022, 1.02), (-.26, yt + .022, 1.02), (200, .7, .28, 1), up)
    for i in range(4):
        z = .8 + i * .055
        mb.qf((-.26, yt + .024, z), (-.26 + .12 + .08 * i, yt + .024, z), (-.26 + .12 + .08 * i, yt + .024, z + .015), (-.26, yt + .024, z + .015), (190, .5, 1, 1), up)
    for i in range(5):                                    # toggle switches on the pod's front edge
        x = -.24 + i * .12
        mb.tube((x, yt - .02, .71), (x, yt + .025, .69), .01, .008, gl, 4)
        mb.box((x, yt + .03, .69), .02, .015, .02, ((0, .9, 1, 1), (120, .9, 1, 1), (45, .9, 1, 1))[i % 3])
    # --- floating holographic screens (centre cyan, left cyan, right orange)
    pc = _holo(mb, -.34, .34, -.16, .06, 1.18, 1.18, 190, 0)
    pl = _holo(mb, -.94, -.44, -.21, -.03, 1.02, 1.17, 195, 2)
    pr = _holo(mb, .44, .94, -.21, -.03, 1.17, 1.02, 32, 4)
    beam = (190, .5, .55, 1)
    for u in (0, 1):
        mb.tube((-.3 + .6 * u, yt + .025, 1.12), pc(u, 0), .004, .004, beam, 3)
    for sx, pf in ((-1, pl), (1, pr)):
        ex = (sx * .69, D(1.12) + .03, 1.12)
        mb.box(ex, .12, .04, .08, gd)
        mb.box((ex[0], ex[1] + .025, ex[2]), .08, .01, .04, ((32 if sx > 0 else 190), .7, 1, 1))
        for u in (0, 1):
            mb.tube((ex[0], ex[1] + .03, ex[2]), pf(u, 0), .004, .004, ((30, .6, .6, 1) if sx > 0 else beam), 3)
    # --- button banks on the dash top
    cols = ((0, .9, 1, 1), (120, .9, 1, 1), (45, .9, 1, 1), (190, .8, 1, 1), (215, .1, .5))
    for r in range(3):
        z = 1.16 + .09 * r
        for c in range(6):
            col = cols[(r * 2 + c) % 5]
            mb.box((-1.1 + .085 * c, D(z) + .012, z), .055, .022, .055, col)
            mb.box((.675 + .085 * c, D(z) + .012, z), .055, .022, .055, cols[(r + c * 3) % 5])
    # --- pilot flight stick (right hand) + twin throttle levers (left hand)
    sb = (.58, D(.75), .75)
    mb.box((sb[0], sb[1] + .02, sb[2]), .12, .04, .12, gd)
    mb.tube(sb, (.57, -.28, .73), .022, .02, (215, .1, .2), 6)
    mb.tube((.57, -.28, .73), (.565, -.215, .72), .034, .03, (215, .08, .12), 6)
    mb.box((.565, -.205, .72), .018, .014, .018, (0, 1, 1, 1))
    mb.box((.548, -.23, .705), .012, .012, .012, (45, 1, 1, 1))
    mb.box((-.6, D(.75) + .02, .75), .18, .04, .14, gd)
    for x, kc in ((-.64, (25, .9, 1, 1)), (-.56, (215, .1, .2))):
        mb.tube((x, D(.75), .75), (x, -.29, .73), .012, .011, gl, 5)
        mb.ell((x, -.285, .73), .024, .02, .028, kc, 3, 6)
    # --- heavy octagonal canopy frame
    P = [(-1.38, -.48, 1.42), (-1.22, .3, 1.36), (-.78, .66, 1.3), (.78, .66, 1.3), (1.22, .3, 1.36), (1.38, -.48, 1.42)]
    for a, b in zip(P, P[1:]):
        mb.tube(a, b, .075, .075, gm, 4)
        ia = (a[0] * .97, a[1] * .97, a[2] - .07)
        ib = (b[0] * .97, b[1] * .97, b[2] - .07)
        mb.tube(ia, ib, .025, .025, gd, 4)
    for sx in (-1, 1):
        i0, i1, i2 = (0, 1, 2) if sx < 0 else (5, 4, 3)
        mb.tube(P[i2], (sx * .95, .75, .3), .07, .06, gm, 4)          # overhead ribs
        mb.tube((sx * .95, .75, .3), (sx * .95, .75, -1.0), .06, .06, gm, 4)
        mb.tube(P[i1], (sx * 1.55, .32, .4), .065, .06, gm, 4)        # side window rails
        mb.tube((sx * 1.55, .32, .4), (sx * 1.5, .38, -1.0), .06, .06, gm, 4)
        mb.tube(P[i0], (sx * 1.6, -.4, .4), .07, .07, gd, 4)          # lower sill
        mb.tube((sx * 1.6, -.4, .4), (sx * 1.6, -.4, -1.0), .07, .07, gd, 4)
        for z in (.4, -.3):                                           # side canopy ribs
            mb.tube((sx * .95, .75, z), (sx * 1.53, .35, z), .05, .05, gm, 4)
            mb.tube((sx * 1.53, .35, z), (sx * 1.6, -.4, z), .05, .05, gm, 4)
        mb.box(P[i1], .17, .17, .14, gd)
        mb.box(P[i2], .17, .17, .14, gd)
        mb.box((P[i1][0] * .93, P[i1][1] - .06, P[i1][2] - .1), .03, .03, .02, (40, .9, 1, 1))
    mb.box(((P[2][0] + P[3][0]) / 2, P[2][1], P[2][2]), .3, .12, .14, gd)
    # --- overhead panel + switch row
    mb.qf((-.9, .55, 1.15), (.9, .55, 1.15), (1.1, .66, .3), (-1.1, .66, .3), (215, .1, .2), (0, -1, 0))
    for i in range(14):
        col = ((120, .9, 1, 1), (45, .9, 1, 1), (0, .9, 1, 1), (190, .8, 1, 1))[i % 4]
        mb.box((-.65 + .1 * i, .545, 1.1), .04, .012, .035, col)
    # --- side consoles (peripheral)
    mb.qf((-1.55, -.6, .3), (-1.55, -.6, 1.3), (-1.55, .2, 1.3), (-1.55, .2, .3), (215, .12, .2), (1, 0, 0))
    mb.qf((1.55, -.6, .3), (1.55, -.6, 1.3), (1.55, .2, 1.3), (1.55, .2, .3), (215, .12, .2), (-1, 0, 0))
    for sx in (-1, 1):
        for i in range(6):
            mb.box((sx * 1.53, -.4 + i * .09, .8 + .1 * (i % 3)), .03, .05, .12, ((120, .9, 1, 1), (45, .9, 1, 1))[i % 2])
    # --- cabin shell: floor, lower side walls, ceiling, rear bulkhead (seen when you look around)
    mb.qf((-1.6, -1.0, -1.0), (1.6, -1.0, -1.0), (1.6, -1.0, .45), (-1.6, -1.0, .45), (215, .08, .12), up)
    for i in range(12):
        z = -.95 + i * .12
        mb.qf((-.5, -.995, z), (.5, -.995, z), (.5, -.995, z + .05), (-.5, -.995, z + .05), (215, .06, .22), up)
    for sx in (-1, 1):
        mb.qf((sx * 1.6, -1.0, -1.0), (sx * 1.6, -1.0, 1.4), (sx * 1.6, -.4, 1.4), (sx * 1.6, -.4, -1.0), gd, (-sx, 0, 0))
        for z in (-.7, -.2):
            mb.box((sx * 1.57, -.7, z), .04, .35, .4, gm)
            mb.box((sx * 1.55, -.55, z), .02, .03, .2, ((120, .9, 1, 1) if z < -.5 else (45, .9, 1, 1)))
    mb.qf((-.95, .75, -1.0), (.95, .75, -1.0), (.95, .75, .3), (-.95, .75, .3), (215, .1, .18), (0, -1, 0))
    for z in (-.8, -.4, 0.0):
        mb.box((0, .73, z), 1.6, .03, .06, gm)
        mb.box((0, .715, z), .5, .01, .03, (190, .3, .9, 1))                # ceiling light strips
    back = (0, 0, 1)
    mb.qf((-1.6, -1.0, -1.0), (1.6, -1.0, -1.0), (1.6, .76, -1.0), (-1.6, .76, -1.0), gm, back)
    for x in (-.45, .45):                                                  # rear hatch frame
        mb.box((x, -.3, -.97), .08, 1.4, .06, gd)
    mb.box((0, .42, -.97), .98, .08, .06, gd)
    mb.qf((-.41, -1.0, -.98), (.41, -1.0, -.98), (.41, .38, -.98), (-.41, .38, -.98), gl, back)
    mb.box((0, -.3, -.965), .7, .03, .02, gd)
    mb.box((0, .52, -.97), .2, .05, .03, (40, .9, 1, 1))
    for sx in (-1, 1):                                                     # environmental systems lockers
        mb.box((sx * 1.05, -.45, -.9), .7, 1.1, .2, gd)
        for i in range(5):
            mb.box((sx * 1.05, -.2 - i * .08, -.795), .5, .025, .01, seam)
        mb.box((sx * 1.05, .2, -.79), .3, .06, .01, (120 if sx < 0 else 190, .8, .9, 1))
        mb.box((sx * 1.05, .45, -.95), .6, .2, .1, gm)
    # --- pilot seat behind/below the camera
    pseat, pseat2 = (215, .12, .13), (215, .1, .2)
    mb.box((0, -.72, -.08), .56, .14, .56, pseat)
    mb.box((0, -.3, -.42), .6, .85, .12, pseat2)
    mb.box((0, .24, -.44), .34, .22, .12, pseat2)
    for sx in (-1, 1):
        mb.box((sx * .32, -.32, -.38), .08, .75, .2, pseat)
        mb.box((sx * .38, -.55, -.05), .09, .06, .45, pseat)
    # --- co-pilot seat (right) with bolsters + harness
    seat, seat2 = (20, .15, .2), (20, .15, .27)
    mb.box((1.05, -.52, .78), .52, .22, .5, seat)
    mb.box((1.05, -.12, .55), .46, .75, .12, seat2)
    for sx in (-1, 1):
        mb.box((1.05 + sx * .26, -.15, .58), .08, .7, .2, seat)
    mb.box((1.05, .36, .55), .3, .2, .14, seat2)
    mb.box((.9, -.1, .49), .05, .7, .02, (0, .0, .55))
    mb.box((1.2, -.1, .49), .05, .7, .02, (0, .0, .55))
    mb.box((1.05, -.38, .49), .1, .08, .03, (0, .0, .8))
    return mb.mesh()


# ----------------------------------------------------------------------------- aliens
def _leg(hue, side, a, b, c, d, r, fwd=0.0):
    mb = MB()
    col = (hue, .55, .3)
    p1 = (side * a, b, 0.0)
    p2 = (side * (a + c), b + d, fwd)
    mb.tube((0, 0, 0), p1, r, r * .7, col, 5)
    mb.tube(p1, p2, r * .7, r * .22, (hue + 12, .5, .2), 5)
    return mb.mesh()

def _spots(i, k, n, hue, rows, ks):
    return i in rows and k in ks


def spec_floater(hue):
    """peaceful luminous jelly-manta that drifts above the ground"""
    mb = MB()

    def cf(i, k):
        if i <= 1:
            return (hue + 60, .8, 1, 1) if k % 3 == 0 else (hue, .6, .4)
        return (hue + i * 10, .55, .72 + (.2 if k % 2 == 0 else 0) + .03 * i)
    mb.ell((0, 0, 0), 1.7, .8, 1.5, None, 6, 12, colfn=cf)
    mb.ell((0, .55, .3), .5, .25, .5, (hue + 90, .7, 1, 1), 3, 8)
    legs = []
    for i in range(10):
        a = i * math.tau / 10
        m = MB()
        m.tube((0, 0, 0), (0, -1.1, .15), .09, .06, (hue + 40, .7, .95), 5)
        m.tube((0, -1.1, .15), (.1, -2.3, .1), .06, .015, (hue + 60, .8, 1), 5)
        legs.append((m.mesh(), (math.cos(a) * .95, -.5, math.sin(a) * .85)))
    for sx in (-1, 1):
        m = MB()
        m.tube((0, 0, 0), (sx * .3, -1.8, .3), .1, .06, (hue + 20, .6, .9), 5)
        m.tube((sx * .3, -1.8, .3), (sx * .6, -3.8, .1), .06, .012, (hue + 70, .9, 1), 5)
        legs.append((m.mesh(), (sx * .35, -.5, .2)))
    return dict(body=mb.mesh(), legs=legs, aim=.2, hover=2.6, hop=0, ribbon=True)


def spec_hopper(hue):
    """peaceful long-legged spring-walker with a crest and one big compound eye per side"""
    mb = MB()
    n = 8
    secs = [(-1.3, .3, .4, 1.5), (-.7, .5, .65, 1.55), (0, .45, .55, 1.45), (.6, .35, .42, 1.5), (1.1, .28, .3, 1.75),
            (1.5, .2, .22, 2.1), (1.8, .18, .2, 2.35), (2.2, .25, .22, 2.45), (2.6, .1, .1, 2.4)]
    rings = [ring_pts((0, cy, z), (1, 0, 0), (0, 1, 0), rx, ry, n) for z, rx, ry, cy in secs]

    def cf(i, k):
        s = math.sin(2 * math.pi * k / n)
        if s < -.2:
            return (hue + 10, .2, .88)
        return (hue, .45, .82 if i % 2 else .3)
    mb.skin(rings, cf)
    mb.cap(rings[0], (hue, .4, .3), (0, 1.5, 0))
    mb.cap(rings[-1], (hue, .4, .3), (0, 2.4, 1.5))
    mb.extrude([(1.9, -1.1), (2.5, -.7), (2.4, -.1), (1.95, .3)], 'x', -.03, .03, (hue + 50, .8, .8))
    mb.tube((0, 1.4, -1.3), (0, .9, -2.5), .25, .1, (hue, .4, .35), 6)
    mb.tube((0, .9, -2.5), (0, .4, -3.3), .1, .05, (hue, .4, .35), 6)
    mb.ell((0, .35, -3.4), .12, .12, .22, (hue + 150, .9, 1, 1), 3, 6)
    for sx in (-1, 1):
        mb.ell((sx * .2, 2.5, 2.35), .14, .14, .14, (hue + 180, .9, 1, 1), 3, 8)
    mb.tube((0, 2.4, 2.55), (0, 2.3, 3.1), .1, 0.0, (hue + 30, .5, .3), 5)
    legs = []
    for side in (-1, 1):
        hm = MB()
        hm.tube((0, 0, 0), (side * .15, -.7, .55), .22, .13, (hue, .5, .3), 6)
        hm.tube((side * .15, -.7, .55), (side * .05, -1.45, -.1), .13, .07, (hue + 12, .5, .22), 6)
        hm.tube((side * .05, -1.45, -.1), (side * .05, -1.5, .45), .07, .05, (hue + 12, .5, .2), 5)
        legs.append((hm.mesh(), (side * .45, 1.3, -.7)))
        fm = MB()
        fm.tube((0, 0, 0), (side * .1, -.5, .15), .08, .05, (hue, .5, .3), 5)
        fm.tube((side * .1, -.5, .15), (side * .08, -1.0, .35), .05, .02, (hue + 12, .5, .2), 5)
        legs.append((fm.mesh(), (side * .3, 1.25, .9)))
    return dict(body=mb.mesh(), legs=legs, aim=1.6, hover=0, hop=1.4, ribbon=False)


def spec_swarmer(hue):
    mb = MB()
    mb.ell((0, .45, 0), .28, .22, .5, (355, .8, .45), 4, 8)
    mb.ell((0, .5, .55), .17, .15, .2, (355, .7, .35), 3, 8)
    for sx in (-1, 1):
        mb.ell((sx * .09, .55, .7), .05, .05, .05, (55, 1, 1, 1), 3, 6)
        mb.tube((sx * .06, .45, .7), (sx * .12, .33, .98), .04, .01, (0, .5, .2), 4)
        w = [(0, .1), (sx * .9, -.2), (sx * .8, -.8), (0, -.4)]
        if sx < 0:
            w.reverse()
        mb.extrude(w, 'y', .64, .66, (300, .3, .9))
    for i in range(3):
        mb.tube((0, .66, -.3 + i * .25), (0, .85, -.35 + i * .25), .04, 0.0, (0, .7, .3), 4)
    legs = []
    for side in (-1, 1):
        lm = _leg(355, side, .15, -.18, .12, -.25, .03)
        for z in (-.25, .15):
            legs.append((lm, (side * .2, .4, z)))
    return dict(body=mb.mesh(), legs=legs, aim=.5, hover=0, hop=0, ribbon=False)


def spec_spitter(hue):
    mb = MB()
    mb.ell((0, 1.6, 0), .75, .95, .75, None, 5, 9,
           colfn=lambda i, k: (110, .9, 1, 1) if (i == 2 and k % 3 == 0) else (100, .6, .3 + .05 * ((i + k) % 3)))
    mb.tube((0, 2.3, .1), (0, 3.0, .6), .26, .17, (100, .5, .3), 6)
    mb.tube((0, 3.0, .6), (0, 3.35, 1.0), .17, .12, (100, .5, .3), 6)
    mb.tube((0, 3.35, 1.0), (0, 3.45, 1.55), .45, .0, (60, .6, .35), 8)
    mb.ell((0, 3.38, 1.2), .2, .2, .2, (110, 1, 1, 1), 3, 6)
    for sx in (-1, 1):
        mb.ell((sx * .15, 3.5, .7), .07, .07, .07, (55, 1, 1, 1), 3, 6)
    legs = []
    for side in (-1, 1):
        lm = _leg(100, side, .3, -.7, .15, -.8, .12)
        legs.append((lm, (side * .4, 1.0, 0)))
    return dict(body=mb.mesh(), legs=legs, aim=1.7, hover=0, hop=0, ribbon=False)


def spec_grazer(hue):
    """LUMINA GRAZER - peaceful long-legged herbivore with glowing back plumes and head feelers"""
    mb = MB()
    bh = 238 + ((hue % 60) - 30) * .4                    # blue-violet, nudged a little per planet
    glow = (48, .55, 1, 1)
    leaf = (bh - 60, .35, .78)

    def bf(i, k):
        s = math.sin(2 * math.pi * k / 10)
        if s < -.3:
            return (bh + 10, .25, .88)                      # pale belly
        if s > .6 and (i + k) % 3 == 0:
            return (bh - 15, .4, .62)                       # darker mottling on the back
        return (bh, .4, .76 + (.04 if i % 2 else 0))
    mb.ell((0, 1.95, -.05), .72, .68, 1.35, None, 5, 10, colfn=bf)
    # neck + head lowered for grazing
    mb.tube((0, 2.15, 1.0), (0, 1.75, 1.85), .42, .3, (bh, .4, .78), 8)
    mb.ell((0, 1.62, 2.12), .4, .38, .46, None, 4, 9, colfn=lambda i, k: (bh, .38, .74 + .05 * (i % 2)))
    mb.ell((0, 1.45, 2.45), .26, .22, .26, (bh + 8, .3, .82), 3, 8)
    for sx in (-1, 1):
        mb.ell((sx * .28, 1.72, 2.3), .11, .12, .1, (bh, .4, .1), 3, 6)          # big dark eyes
        mb.ell((sx * .31, 1.76, 2.37), .03, .03, .03, (0, 0, 1, 1), 2, 4)     # eye glint
        for (a, b) in ((.25, .55), (.38, .35)):                               # glowing head feelers
            base = (sx * .18, 1.85, 2.15)
            tip = (sx * (.25 + a), 1.85 + b, 2.05 - a * .3)
            mb.tube(base, tip, .04, .015, (bh + 10, .4, .85), 4)
            mb.ell(tip, .06, .06, .06, glow, 2, 5)
    mb.tube((0, 1.3, 2.5), (0, 1.0, 2.55), .07, .02, (bh + 40, .5, .75), 4)      # chin tuft
    # bioluminescent plumes along the back
    for j, z in enumerate((-.75, -.3, .15, .6)):
        top = (math.sin(j * 2.1) * .2, 3.15 + .25 * (j % 2), z - .15)
        mb.tube((0, 2.55, z), top, .07, .03, (bh + 25, .35, .9), 4)
        mb.ell(top, .11, .2, .11, glow, 2, 6)
        for sx in (-1, 1):
            mid = (top[0] * .5, 2.85 + .08 * j % 3, z - .05)
            br = (mid[0] + sx * .35, mid[1] + .35, z - .1)
            mb.tube(mid, br, .035, .015, (bh + 25, .35, .9), 3)
            mb.ell(br, .07, .13, .07, glow, 2, 5)
    # leaf-like scales on the flanks and spine
    for j in range(7):
        z = -1.0 + j * .32
        for sx in (-1, 1):
            mb.ell((sx * .62, 2.15 + .08 * math.sin(j), z), .04, .13, .2, leaf, 2, 4)
    # tail
    mb.tube((0, 2.0, -1.25), (0, 1.75, -1.95), .26, .14, (bh, .4, .74), 6)
    mb.tube((0, 1.75, -1.95), (0, 1.35, -2.4), .14, .03, (bh, .4, .7), 6)
    for z in (-1.6, -2.1):
        mb.ell((0, 1.95 - (z + 1.6) * .7, z), .03, .1, .15, leaf, 2, 4)
    legs = []
    for side in (-1, 1):
        for z in (.85, -.8):
            lm = MB()
            lm.tube((0, 0, 0), (side * .05, -.8, .12), .26, .17, (bh, .38, .72), 6)
            lm.tube((side * .05, -.8, .12), (side * .05, -1.55, -.05), .16, .11, (bh + 5, .32, .66), 6)
            lm.ell((side * .05, -1.6, 0), .14, .08, .17, (bh - 20, .3, .35), 2, 6)
            legs.append((lm.mesh(), (side * .42, 1.65, z)))
    return dict(body=mb.mesh(), legs=legs, aim=1.6, hover=0, hop=0, ribbon=False)


def spec_xenoclaw(hue):
    """XENOCLAW ALPHA - armoured hunched predator: red eye cluster, mandibles, purple glow, scorpion stinger"""
    mb = MB()
    hide, hide2 = (18, .38, .3), (18, .3, .22)
    plate = (85, .12, .36)
    bone = (35, .2, .72)
    purple = (285, .8, 1, 1)
    n = 9
    secs = [(-1.3, .35, .36, 1.45), (-.7, .55, .55, 1.55), (0, .66, .7, 1.75), (.7, .72, .76, 1.95), (1.25, .55, .55, 1.95), (1.65, .32, .32, 1.8)]
    rings = [ring_pts((0, cy, z), (1, 0, 0), (0, 1, 0), rx, ry, n) for z, rx, ry, cy in secs]

    def cf(i, k):
        s = math.sin(2 * math.pi * k / n)
        if s < -.3:
            return (22, .25, .42)
        if (i + k) % 4 == 0:
            return (350, .35, .26)                               # scars
        return hide if i % 2 else hide2
    mb.skin(rings, cf)
    mb.cap(rings[0], hide2, (0, 1.6, 0))
    # back armour plates with spikes and purple glow slits
    for j, z in enumerate((-1.0, -.4, .2, .8)):
        y = 2.15 + .12 * j
        mb.ell((0, y, z), .62, .22, .4, plate, 3, 8)
        mb.tube((0, y + .15, z), (0, y + .6, z - .3), .1, 0.0, bone, 4)
        for sx in (-1, 1):
            mb.tube((sx * .35, y + .1, z), (sx * .5, y + .4, z - .25), .06, 0.0, bone, 4)
            mb.box((sx * .5, y - .05, z), .05, .07, .26, purple)
    for sx in (-1, 1):                                            # big shoulder plates
        mb.ell((sx * .6, 2.3, .95), .35, .25, .45, plate, 3, 8)
        mb.box((sx * .82, 2.2, .95), .04, .06, .3, purple)
    # head: low and forward, plated brow, red eye cluster, mandibles
    mb.ell((0, 1.6, 2.0), .45, .38, .5, hide, 4, 8)
    mb.ell((0, 1.85, 1.9), .52, .17, .55, plate, 3, 8)
    for sx in (-1, 1):
        mb.tube((sx * .3, 1.95, 1.7), (sx * .55, 2.3, 1.35), .09, 0.0, plate, 4)
        for (ex, ey, ez) in ((.11, 1.72, 2.42), (.24, 1.66, 2.33), (.16, 1.56, 2.44)):
            mb.ell((sx * ex, ey, ez), .055, .055, .055, (0, .95, 1, 1), 2, 6)
        m0 = (sx * .2, 1.38, 2.3)
        m1 = (sx * .32, 1.05, 2.7)
        m2 = (sx * .1, .85, 2.85)
        mb.tube(m0, m1, .08, .05, bone, 5)
        mb.tube(m1, m2, .05, .0, bone, 5)
        mb.tube((sx * .12, 1.3, 2.4), (sx * .14, 1.05, 2.55), .04, 0.0, bone, 4)
    # segmented scorpion tail curling up and forward, with hooked venom stinger
    tp = [(0, 1.5, -1.3), (0, 1.65, -2.1), (0, 2.15, -2.8), (0, 2.9, -3.2), (0, 3.7, -3.05), (0, 4.2, -2.5), (0, 4.2, -1.95)]
    tr = [.32, .27, .23, .19, .15, .12, .09]
    for i in range(len(tp) - 1):
        mb.tube(tp[i], tp[i + 1], tr[i], tr[i + 1], hide if i % 2 else plate, 6)
        mb.ell(tp[i + 1], tr[i + 1] * 1.15, tr[i + 1] * 1.15, tr[i + 1] * 1.15, hide2, 2, 6)
        if i % 2 == 0:
            mid = ((tp[i][0] + tp[i + 1][0]) / 2, (tp[i][1] + tp[i + 1][1]) / 2, (tp[i][2] + tp[i + 1][2]) / 2)
            mb.box(mid, .06, .06, .06, purple)
    mb.ell((0, 4.12, -1.8), .14, .13, .2, (300, .5, .3), 3, 6)       # venom bulb
    mb.tube((0, 4.1, -1.65), (0, 3.75, -1.45), .09, .03, bone, 5)
    mb.tube((0, 3.75, -1.45), (0, 3.55, -1.6), .03, 0.0, bone, 4)
    legs = []
    for side in (-1, 1):
        fm = MB()                                                      # clawed fore-limbs
        fm.tube((0, 0, 0), (side * .45, -.85, .35), .26, .2, hide, 6)
        fm.tube((side * .45, -.85, .35), (side * .4, -1.75, .6), .2, .13, hide2, 6)
        fm.ell((side * .4, -1.8, .65), .17, .1, .2, hide2, 2, 6)
        for c in (-1, 0, 1):
            fm.tube((side * (.4 + c * .09), -1.8, .75), (side * (.4 + c * .13), -1.9, 1.05), .045, 0.0, bone, 4)
        legs.append((fm.mesh(), (side * .6, 1.9, 1.0)))
        hm = MB()                                                      # digitigrade hind legs
        hm.tube((0, 0, 0), (side * .25, -.55, .35), .28, .2, hide, 6)
        hm.tube((side * .25, -.55, .35), (side * .25, -1.0, -.25), .2, .13, hide2, 6)
        hm.tube((side * .25, -1.0, -.25), (side * .25, -1.38, -.05), .13, .1, hide2, 5)
        for c in (-1, 1):
            hm.tube((side * (.25 + c * .07), -1.38, -.05), (side * (.25 + c * .1), -1.42, .25), .04, 0.0, bone, 4)
        legs.append((hm.mesh(), (side * .5, 1.4, -1.0)))
    return dict(body=mb.mesh(), legs=legs, aim=1.6, hover=0, hop=0, ribbon=False)


def spec_vanguard(hue, pid):
    """ZYLOSIAN VANGUARD - armoured reptilian alien soldier with a backpack, antennae and cyan suit lights"""
    mb = MB()
    skin, skin2 = (105, .45, .36), (110, .5, .26)
    face = (18, .35, .55)
    arm, arm2 = (212, .3, .3), (212, .3, .2)
    cyan = (185, .8, 1, 1)
    leather = (24, .55, .38)

    def sc(i, k):
        return skin if (i + k) % 2 else skin2
    # pelvis, belt and pouches
    mb.box((0, 1.75, 0), .72, .34, .44, arm2)
    mb.box((0, 1.93, 0), .84, .1, .5, (24, .45, .22))
    mb.box((0, 1.93, .26), .14, .08, .02, cyan)
    for sx in (-1, 1):
        mb.box((sx * .3, 1.83, .28), .2, .22, .12, leather)
        mb.box((sx * .27, 1.84, -.28), .2, .2, .12, leather)
        mb.box((sx * .43, 1.8, 0), .1, .24, .2, leather)
    # torso: scaly body under armoured chest + abdomen plates
    mb.ell((0, 2.4, 0), .5, .55, .32, None, 4, 8, colfn=sc)
    mb.box((0, 2.52, .07), .82, .58, .46, arm)
    mb.box((0, 2.12, .1), .5, .28, .32, arm2)
    for y in (2.05, 2.2):
        mb.box((0, y, .265), .42, .02, .02, arm)
    for sx in (-1, 1):
        mb.box((sx * .2, 2.64, .305), .12, .13, .02, cyan)
        mb.box((sx * .34, 2.4, .305), .04, .14, .02, cyan)
        mb.tube((sx * .25, 2.3, .3), (sx * .38, 2.05, .2), .04, .04, (212, .2, .14), 4)   # chest hoses
        mb.ell((sx * .56, 2.8, 0), .3, .19, .32, arm, 3, 8)                             # shoulder pads
        mb.box((sx * .62, 2.78, .2), .1, .03, .04, cyan)
    mb.box((0, 2.36, .305), .16, .05, .02, cyan)
    mb.ell((0, 2.86, .02), .32, .12, .27, arm2, 3, 8)                                   # collar
    # neck + reptilian head
    mb.tube((0, 2.85, 0), (0, 3.05, .05), .17, .15, skin, 6)
    mb.ell((0, 3.22, .06), .28, .26, .28, None, 4, 8, colfn=sc)
    mb.ell((0, 3.12, .29), .2, .15, .17, face, 3, 8)                                    # snout
    mb.ell((0, 3.32, .24), .27, .07, .12, skin2, 2, 8)                                  # brow ridge
    mb.ell((0, 3.4, -.02), .2, .09, .26, skin2, 2, 8)                                   # head crest
    for sx in (-1, 1):
        mb.ell((sx * .12, 3.24, .32), .045, .035, .03, (40, 1, 1, 1), 2, 5)            # glowing eyes
        mb.tube((sx * .1, 3.02, .4), (sx * .15, 2.88, .44), .035, 0.0, (40, .2, .85), 4)  # tusks
        mb.ell((sx * .27, 3.18, .02), .05, .09, .07, skin2, 2, 5)                      # earholes / cheek plates
        mb.tube((sx * .08, 3.42, .04), (sx * .17, 3.78, -.02), .025, .015, skin2, 4)   # antennae
        mb.ell((sx * .17, 3.79, -.02), .035, .035, .035, (212, .3, .15), 2, 5)
    # backpack with canisters, hoses and status light
    mb.box((0, 2.55, -.42), .64, .74, .3, arm2)
    mb.box((0, 2.6, -.58), .44, .5, .06, arm)
    mb.box((0, 2.75, -.615), .14, .06, .02, cyan)
    for sx in (-1, 1):
        mb.tube((sx * .4, 2.2, -.44), (sx * .4, 2.95, -.44), .11, .11, (212, .2, .22), 6)
        mb.box((sx * .17, 3.0, -.4), .16, .14, .16, arm)
        mb.tube((sx * .3, 2.25, -.3), (sx * .45, 2.0, .05), .035, .035, (212, .15, .12), 4)
    legs = []
    for side in (-1, 1):
        am = MB()                                                       # armoured arms with claws
        am.tube((0, 0, 0), (side * .3, -.68, 0), .16, .13, skin, 6)
        am.tube((side * .3, -.68, 0), (side * .52, -1.28, .15), .15, .12, arm, 6)
        am.box((side * .44, -1.05, .17), .03, .2, .02, cyan)
        am.ell((side * .56, -1.4, .17), .1, .12, .09, skin, 2, 6)
        for c in (-1, 0, 1):
            am.tube((side * (.56 + c * .05), -1.48, .18 + c * .04), (side * (.6 + c * .07), -1.65, .24 + c * .05), .03, 0.0, (40, .2, .8), 4)
        legs.append((am.mesh(), (side * .62, 2.7, 0)))
        lg = MB()                                                       # armoured legs with clawed feet
        lg.tube((0, 0, 0), (side * .05, -.72, .12), .2, .17, arm, 6)
        lg.ell((side * .05, -.74, .2), .15, .15, .12, arm2, 2, 6)
        lg.box((side * .05, -.74, .33), .08, .03, .02, cyan)
        lg.tube((side * .05, -.72, .12), (side * .05, -1.5, -.08), .14, .11, arm, 6)
        lg.box((side * .05, -1.25, .05), .03, .03, .02, cyan)
        lg.ell((side * .05, -1.58, .12), .14, .08, .25, skin2, 2, 6)
        for c in (-1, 0, 1):
            lg.tube((side * (.05 + c * .07), -1.6, .3), (side * (.05 + c * .1), -1.65, .48), .035, 0.0, (40, .2, .8), 4)
        legs.append((lg.mesh(), (side * .25, 1.65, 0)))
    return dict(body=mb.mesh(), legs=legs, aim=2.6, hover=0, hop=0, ribbon=False)


def creature_spec(sp, hue, pid):
    if sp == 'crawler':
        return spec_grazer(hue)          # Lumina Grazer
    if sp == 'floater':
        return spec_floater(hue)
    if sp == 'hopper':
        return spec_hopper(hue)
    if sp == 'swarmer':
        return spec_swarmer(hue)
    if sp == 'stalker':
        return spec_xenoclaw(hue)        # Xenoclaw Alpha
    if sp == 'spitter':
        return spec_spitter(hue)
    return spec_vanguard(hue, pid)        # Zylosian Vanguard

# ----------------------------------------------------------------------------- forest trees (baked into one mesh per forest)
def tree_bone(mb, x, y, z, rng):
    h = rng.uniform(6, 11)
    lx, lz = rng.uniform(-1, 1), rng.uniform(-1, 1)
    mb.tube((x, y - .4, z), (x + lx, y + h, z + lz), .42, .12, (45, .1, .82), 6)
    for _ in range(4):
        t = rng.uniform(.35, .9)
        bp = (x + lx * t, y + h * t, z + lz * t)
        a, L = rng.uniform(0, math.tau), rng.uniform(1.8, 3.2)
        mb.tube(bp, (bp[0] + math.cos(a) * L, bp[1] + rng.uniform(.8, 1.8), bp[2] + math.sin(a) * L), .13, .03, (40, .1, .78), 5)
    return .5

def tree_jungle(mb, x, y, z, rng):
    h = rng.uniform(10, 16)
    mb.tube((x, y - .5, z), (x, y + h, z), 1.0, .6, (28, .5, .32), 7)
    for _ in range(3):
        ox, oz = rng.uniform(-2.5, 2.5), rng.uniform(-2.5, 2.5)
        hue = rng.uniform(95, 135)
        mb.ell((x + ox, y + h + rng.uniform(-1.5, .8), z + oz), rng.uniform(4, 5.5), rng.uniform(1.3, 1.9), rng.uniform(4, 5.5),
               None, 4, 8, colfn=lambda i, k, hue=hue: (hue, .7, .35 + .08 * i + (.06 if k % 2 else 0)))
    for _ in range(5):
        a, r = rng.uniform(0, math.tau), rng.uniform(2, 4)
        vx, vz = x + math.cos(a) * r, z + math.sin(a) * r
        mb.tube((vx, y + h - 1, vz), (vx, y + h - 1 - rng.uniform(3, 6), vz), .06, .02, (110, .6, .3), 4)
    for _ in range(3):
        mb.ell((x + rng.uniform(-3, 3), y + h - 1.2, z + rng.uniform(-3, 3)), .25, .3, .25, (330, .8, 1, 1), 3, 5)
    return 1.0

def tree_charred(mb, x, y, z, rng):
    h = rng.uniform(5, 9)
    rs = [ring_pts((x + math.sin(i * 1.3) * .2, y + h * i / 4.0, z), (1, 0, 0), (0, 0, 1), .65 - .12 * i, .65 - .12 * i, 7) for i in range(5)]
    mb.skin(rs, lambda i, k: (18, 1, 1, 1) if (i + k) % 5 == 0 else (10, .3, .08 + .04 * ((i + k) % 3)))
    for _ in range(3):
        t = rng.uniform(.4, .85)
        a, L = rng.uniform(0, math.tau), rng.uniform(1.5, 2.5)
        bp = (x, y + h * t, z)
        mb.tube(bp, (bp[0] + math.cos(a) * L, bp[1] + rng.uniform(.3, 1.0), bp[2] + math.sin(a) * L), .16, .04, (10, .3, .08), 5)
    return .7

def tree_icepine(mb, x, y, z, rng):
    h = rng.uniform(9, 15)
    mb.tube((x, y - .3, z), (x, y + h, z), .4, .15, (25, .3, .3), 5)
    for t in range(4):
        base = y + h * (.18 + .2 * t)
        r = 3.4 - .7 * t
        hh = h * .34
        mb.tube((x, base, z), (x, base + hh, z), r, 0.0, (195 + rng.uniform(-8, 8), .3, .82 - .06 * t), 7)
        mb.tube((x, base + hh * .58, z), (x, base + hh, z), r * .44, 0.0, (200, .05, 1), 7)
    return .5

def tree_glow(mb, x, y, z, rng):
    h = rng.uniform(7, 13)
    top = (x + rng.uniform(-.8, .8), y + h, z + rng.uniform(-.8, .8))
    mb.tube((x, y - .3, z), top, .4, .25, (272, .3, .26), 6)
    hue = rng.choice([175, 300, 265])

    def cf(i, k):
        if i <= 1:
            return (hue, .8, 1, 1) if k % 2 == 0 else (hue + 20, .7, .7, 1)
        return ((hue + 90) if hue < 200 else (hue - 20), .55, .3 + .07 * i)
    mb.ell(top, 3.2, 1.1, 3.2, None, 5, 10, colfn=cf)
    for _ in range(6):
        a, r = rng.uniform(0, math.tau), rng.uniform(.8, 2.8)
        sx, sz = top[0] + math.cos(a) * r, top[2] + math.sin(a) * r
        mb.tube((sx, top[1] - .9, sz), (sx, top[1] - .9 - rng.uniform(2, 4), sz), .06, .015, (hue, .8, 1, 1), 4)
    return .6

TREES = dict(bone=tree_bone, jungle=tree_jungle, charred=tree_charred, icepine=tree_icepine, glow=tree_glow)


# ----------------------------------------------------------------------------- first-person hands + pulse rifle (camera space)
VM_G = (.25, -.19, .6)                # rifle reference point, camera space
VM_MUZZLE = (VM_G[0], VM_G[1] + .01, VM_G[2] + .6)   # muzzle tip


def viewmodel_mesh():
    """chunky sci-fi pulse rifle with glowing coils, armoured gauntlet on the left forearm, gloved hands"""
    mb = MB()
    gx, gy, gz = VM_G
    P = lambda x, y, z: (gx + x, gy + y, gz + z)
    gun, gun2, gun3 = (220, .18, .22), (220, .14, .34), (220, .2, .12)
    cyan, cyan2 = (188, .75, 1, 1), (195, .9, .6, 1)
    orange = (30, .8, .85)
    suit, plate = (35, .25, .42), (215, .12, .3)
    glove, glove2 = (28, .35, .3), (215, .1, .2)
    # main body: angular receiver (extruded side profile) + upper shroud
    prof = [(-.26, -.05), (.2, -.05), (.26, -.02), (.26, .05), (-.05, .07), (-.2, .05), (-.26, .02)]
    mb.extrude([(gy + y, gz + z) for z, y in prof], 'x', gx - .05, gx + .05, gun)
    mb.box(P(0, .07, .08), .075, .04, .34, gun2)
    # glowing coil housing on top
    for i in range(7):
        mb.box(P(0, .1, -.02 + i * .042), .068, .022, .022, cyan)
        mb.box(P(0, .1, -.001 + i * .042), .07, .026, .02, gun3)
    mb.box(P(0, .1, .14), .02, .03, .32, gun3)
    # iron sight: rear ring + front post
    mb.box(P(0, .145, -.06), .05, .045, .015, gun3)
    mb.box(P(0, .165, -.06), .012, .02, .016, cyan2)
    mb.box(P(0, .14, .24), .012, .05, .012, gun3)
    # barrel, muzzle brake and front armour plate (orange)
    mb.tube(P(0, .01, .26), P(0, .01, .56), .034, .03, gun2, 8)
    mb.box(P(0, .01, .58), .07, .06, .06, gun3)
    for sx in (-1, 1):
        mb.box(P(sx * .036, .01, .58), .004, .03, .045, cyan)
    mb.box(P(.052, 0, .17), .012, .085, .17, orange)
    mb.box(P(.059, 0, .17), .004, .05, .1, gun3)
    for i in range(4):
        mb.box(P(.051, -.035 + i * .022, .07), .01, .008, .06, gun3)
    # side energy window + battery
    mb.box(P(-.051, .01, .0), .006, .03, .16, cyan2)
    mb.box(P(0, -.1, .05), .06, .09, .08, gun3)
    mb.box(P(0, -.1, .05), .064, .014, .084, orange)
    # trigger guard, grip, stock
    mb.box(P(0, -.08, -.08), .02, .035, .08, gun3)
    mb.tube(P(0, -.06, -.14), P(0, -.19, -.18), .03, .028, gun, 6)
    mb.box(P(0, -.01, -.3), .07, .085, .13, gun)
    mb.box(P(0, -.01, -.37), .075, .1, .02, gun3)
    # RIGHT hand on the grip (glove with knuckle plates) + sleeve
    mb.ell(P(.005, -.15, -.16), .05, .06, .055, glove, 3, 7)
    for i in range(3):
        mb.box(P(-.03, -.11 - i * .028, -.13), .032, .02, .038, glove)
        mb.box(P(-.045, -.11 - i * .028, -.12), .006, .014, .025, glove2)
    mb.box(P(-.035, -.07, -.09), .016, .016, .045, glove)
    mb.tube(P(.035, -.19, -.22), P(.26, -.46, -.46), .055, .08, suit, 8)
    mb.tube(P(.035, -.19, -.22), P(.055, -.22, -.25), .058, .058, plate, 8)
    # LEFT hand on the side of the foregrip + armoured gauntlet with a wrist device
    mb.ell(P(-.06, -.07, .3), .042, .052, .065, glove, 3, 7)
    for i in range(4):
        mb.box(P(-.025, -.035, .26 + i * .026), .032, .024, .02, glove)
    mb.box(P(-.055, -.02, .33), .02, .02, .055, glove)
    lw, le = P(-.09, -.14, .24), P(-.42, -.47, -.05)
    mb.tube(lw, le, .055, .08, suit, 8)
    for k in range(4):                                          # gauntlet plates along the forearm
        t = .08 + k * .2
        c = (lw[0] + (le[0] - lw[0]) * t, lw[1] + (le[1] - lw[1]) * t, lw[2] + (le[2] - lw[2]) * t)
        mb.tube(c, (c[0] - .03, c[1] - .03, c[2] - .03), .066 + k * .006, .066 + k * .006, plate, 8)
    wd = P(-.15, -.2, .19)
    mb.ell(wd, .035, .035, .02, glove2, 3, 8)
    mb.ell((wd[0], wd[1] + .005, wd[2] - .012), .022, .022, .01, (165, .7, .9, 1), 2, 8)
    return mb.mesh()


# ----------------------------------------------------------------------------- terrain props: rocks, alien plants, crates, debris
def rock(mb, x, y, z, size, col, rng, tall=1.0):
    """faceted rock / outcrop: a lofted, jittered column with a jagged top"""
    n = rng.choice((6, 7, 8))
    rings = []
    levels = 4 if tall > 1.6 else 3
    for i in range(levels + 1):
        t = i / levels
        rad = size * (1.0 - .55 * t ** 1.3) * rng.uniform(.85, 1.1)
        h = y - size * .3 + size * tall * t
        ox, oz = rng.uniform(-.15, .15) * size * t, rng.uniform(-.15, .15) * size * t
        pts = []
        for k in range(n):
            a = 2 * math.pi * k / n + rng.uniform(-.25, .25)
            r = rad * rng.uniform(.7, 1.15)
            pts.append((x + ox + math.cos(a) * r, h + rng.uniform(-.12, .12) * size, z + oz + math.sin(a) * r * rng.uniform(.75, 1.1)))
        rings.append(pts)
    h0, s0, v0 = col
    shade = [[(h0 + rng.uniform(-6, 6), s0 * rng.uniform(.8, 1.1), v0 * rng.uniform(.75, 1.15) * (1.08 if i == levels - 1 else 1))
              for k in range(n)] for i in range(levels)]
    mb.skin(rings, lambda i, k: shade[i][k])
    mb.cap(rings[-1], (h0, s0, v0 * 1.12), (x, y, z))


def alien_plant(mb, x, y, z, rng, hue):
    """broad glossy leaves fanning out of the ground"""
    for _ in range(rng.randint(4, 7)):
        a = rng.uniform(0, 2 * math.pi)
        L = rng.uniform(.9, 1.8)
        up = rng.uniform(.35, .9)
        w = L * rng.uniform(.28, .4)
        base = (x, y + .05, z)
        tip = (x + math.cos(a) * L, y + up * L, z + math.sin(a) * L)
        mid = (x + math.cos(a) * L * .5, y + up * L * .62 + .15, z + math.sin(a) * L * .5)
        px, pz = -math.sin(a) * w, math.cos(a) * w
        l1 = (mid[0] + px, mid[1], mid[2] + pz)
        l2 = (mid[0] - px, mid[1], mid[2] - pz)
        h = hue + rng.uniform(-20, 20)
        mb.tri(base, l1, mid, (h, .65, .55))
        mb.tri(base, mid, l2, (h + 15, .7, .4))
        mb.tri(l1, tip, mid, (h, .55, .75))
        mb.tri(mid, tip, l2, (h + 15, .7, .5))


def glow_shroom(mb, x, y, z, rng, hue=30):
    h = rng.uniform(.2, .5)
    mb.tube((x, y - .05, z), (x, y + h, z), .04, .03, (40, .2, .8), 4)
    mb.ell((x, y + h, z), rng.uniform(.12, .22), .07, rng.uniform(.12, .22), (hue + rng.uniform(-8, 8), .85, 1, 1), 2, 6)


def crate(mb, x, y, z, s, yaw, rng):
    metal = rng.random() < .5
    col = (210, .12, .38) if metal else (32, .45, .42)
    mb.box((x, y + s * .5, z), s * 1.3, s, s, col, yaw)
    strap = (215, .1, .18) if not metal else (30, .8, .7)
    mb.box((x, y + s * .5, z), s * 1.32, s * 1.02, s * .14, strap, yaw)
    mb.box((x, y + s * 1.01, z), s * .4, s * .02, s * .3, (190, .6, .9, 1) if metal else (215, .1, .2), yaw)


def debris(mb, x, y, z, rng):
    """twisted hull plates and a broken pipe from a crashed ship"""
    for _ in range(rng.randint(2, 4)):
        L, W = rng.uniform(1.2, 3.5), rng.uniform(.6, 1.6)
        a = rng.uniform(0, 2 * math.pi)
        tilt = rng.uniform(.1, .7)
        cx, cz = x + rng.uniform(-1.5, 1.5), z + rng.uniform(-1.5, 1.5)
        ca, sa = math.cos(a), math.sin(a)
        p = [(cx - ca * L / 2 - sa * W / 2, y + .05, cz - sa * L / 2 + ca * W / 2),
             (cx + ca * L / 2 - sa * W / 2, y + L * tilt, cz + sa * L / 2 + ca * W / 2),
             (cx + ca * L / 2 + sa * W / 2, y + L * tilt * .8, cz + sa * L / 2 - ca * W / 2),
             (cx - ca * L / 2 + sa * W / 2, y + .05, cz - sa * L / 2 - ca * W / 2)]
        mb.quad(p[0], p[1], p[2], p[3], rng.choice(((210, .06, .7), (12, .7, .55), (215, .1, .35))))
    a = rng.uniform(0, 2 * math.pi)
    mb.tube((x, y + .2, z), (x + math.cos(a) * 2.2, y + .6, z + math.sin(a) * 2.2), .18, .16, (215, .1, .3), 6)


def ring_disk(r0, r1, hue_in, hue_out, seg=96, rings=6):
    """flat glowing disk (black-hole accretion disk / lensing halo) in the xz plane"""
    verts, cols, tris = [], [], []
    for j in range(rings):
        a0r = r0 + (r1 - r0) * j / rings
        a1r = r0 + (r1 - r0) * (j + 1) / rings
        t = j / max(1, rings - 1)
        for k in range(seg):
            a0, a1 = 2 * math.pi * k / seg, 2 * math.pi * (k + 1) / seg
            base = len(verts)
            verts += [(a0r * math.cos(a0), 0, a0r * math.sin(a0)), (a1r * math.cos(a0), 0, a1r * math.sin(a0)),
                      (a1r * math.cos(a1), 0, a1r * math.sin(a1)), (a0r * math.cos(a1), 0, a0r * math.sin(a1))]
            swirl = .75 + .25 * math.sin(k * .45 + j * 1.7)
            h = hue_in + (hue_out - hue_in) * t
            c = hsvc(h, .75 - .3 * (1 - t), (1 - .55 * t) * swirl, 1 - .75 * t)
            cols += [c, c, c, c]
            tris += [(base, base + 1, base + 2), (base, base + 2, base + 3)]
    return Mesh(vertices=verts, triangles=tris, colors=cols)


def orbit_line(R, incl, seg=160):
    pts = []
    for k in range(seg + 1):
        a = 2 * math.pi * k / seg
        pts.append((R * math.cos(a), R * math.sin(a) * math.sin(incl), R * math.sin(a) * math.cos(incl)))
    return Mesh(vertices=pts, mode='line', thickness=1.5)


def flame_meshes():
    """engine flame cone pointing along +z, length 1: (outer glow, hot core)"""
    o, i = MB(), MB()
    o.tube((0, 0, 0), (0, 0, .35), 1.0, .8, (22, .9, 1, 1), 10)
    o.tube((0, 0, .35), (0, 0, 1.0), .8, 0.0, (12, .95, .9, 1), 10)
    i.tube((0, 0, 0), (0, 0, .25), .6, .5, (55, .25, 1, 1), 10)
    i.tube((0, 0, .25), (0, 0, .6), .5, 0.0, (45, .6, 1, 1), 10)
    return o.mesh(), i.mesh()
