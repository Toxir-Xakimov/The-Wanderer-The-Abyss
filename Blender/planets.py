# Wanderer: realistic planet maps, painted procedurally in Blender (5.3, headless, numpy):
#   blender -b -P planets.py -- [planet ids...] [size=4096] [preview]
# For each planet: <id>_albedo.png (RGB colour, A = water mask for sun glint), <id>_normal.png (relief, tangent space),
# <id>_night.png (city lights / lava glow, RGB) and, for worlds with weather, <id>_clouds.png (white, A = cover).
# Mapping matches the Unity globe mesh (SpaceBuilder.UVSphere): u -> phi = (1-u)*2pi, v -> theta = (1-v)*pi,
# direction = (sin th cos ph, cos th, sin th sin ph), Y = the poles.  Noise is sampled in 3D, so there are no seams.
import bpy, math, os, sys, time
import numpy as np

ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "..", "Assets", "Wanderer", "Textures", "Planets"); os.makedirs(OUT, exist_ok=True)
PREV = os.path.join(HERE, "out"); os.makedirs(PREV, exist_ok=True)
SIZE = 4096
for a in ARGS:
    if a.startswith("size="): SIZE = int(a[5:])
PREVIEW = "preview" in ARGS
IDS = [a for a in ARGS if not a.startswith("size=") and a != "preview"] or ["earth", "kepler", "verdis", "cinder", "glacia", "umbra"]
F = np.float32

# ------------------------------------------------------------------ noise (improved Perlin, vectorised)
G3 = np.array([[1, 1, 0], [-1, 1, 0], [1, -1, 0], [-1, -1, 0], [1, 0, 1], [-1, 0, 1], [1, 0, -1], [-1, 0, -1],
               [0, 1, 1], [0, -1, 1], [0, 1, -1], [0, -1, -1], [1, 1, 0], [0, -1, 1], [-1, 1, 0], [0, -1, -1]], dtype=F)

class Noise:
    def __init__(self, seed):
        r = np.random.RandomState(seed)
        p = r.permutation(256).astype(np.int32)
        self.p = np.concatenate([p, p])

    def __call__(self, x, y, z):
        p = self.p
        xi = np.floor(x); yi = np.floor(y); zi = np.floor(z)
        xf = (x - xi).astype(F); yf = (y - yi).astype(F); zf = (z - zi).astype(F)
        xi = xi.astype(np.int32) & 255; yi = yi.astype(np.int32) & 255; zi = zi.astype(np.int32) & 255
        u = xf * xf * xf * (xf * (xf * 6 - 15) + 10); v = yf * yf * yf * (yf * (yf * 6 - 15) + 10); w = zf * zf * zf * (zf * (zf * 6 - 15) + 10)
        a = p[xi] + yi; b = p[xi + 1] + yi
        aa = p[a] + zi; ab = p[a + 1] + zi; ba = p[b] + zi; bb = p[b + 1] + zi
        def g(h, dx, dy, dz):
            G = G3[p[h] & 15]
            return G[..., 0] * dx + G[..., 1] * dy + G[..., 2] * dz
        x1 = g(aa, xf, yf, zf) + u * (g(ba, xf - 1, yf, zf) - g(aa, xf, yf, zf))
        x2 = g(ab, xf, yf - 1, zf) + u * (g(bb, xf - 1, yf - 1, zf) - g(ab, xf, yf - 1, zf))
        x3 = g(aa + 1, xf, yf, zf - 1) + u * (g(ba + 1, xf - 1, yf, zf - 1) - g(aa + 1, xf, yf, zf - 1))
        x4 = g(ab + 1, xf, yf - 1, zf - 1) + u * (g(bb + 1, xf - 1, yf - 1, zf - 1) - g(ab + 1, xf, yf - 1, zf - 1))
        y1 = x1 + v * (x2 - x1); y2 = x3 + v * (x4 - x3)
        return (y1 + w * (y2 - y1)).astype(F)

def fbm(n, P, freq, oct, gain=0.5, lac=2.03, ridged=False):
    x, y, z = P
    s = np.zeros_like(x); a = F(1); f = F(freq); norm = 0
    for o in range(oct):
        v = n(x * f + o * 17.3, y * f - o * 9.1, z * f + o * 5.7)
        if ridged: v = (1 - np.abs(v) * 1.6); v = v * v
        s += v * a; norm += a; a *= gain; f *= lac
    return s / norm

def smooth(e0, e1, x):
    t = np.clip((x - e0) / (e1 - e0), 0, 1); return t * t * (3 - 2 * t)

def mix(a, b, t):
    t = np.asarray(t, dtype=F)
    if t.ndim == 2: t = t[..., None]
    return a + (b - a) * t

def col(*c): return np.array(c, dtype=F)

# ------------------------------------------------------------------ sphere directions for the whole map
def directions(W, H):
    u = (np.arange(W, dtype=F) + 0.5) / W
    v = (np.arange(H, dtype=F) + 0.5) / H                       # row 0 = bottom of the image = v near 0 = south
    ph = (1 - u) * 2 * np.pi; th = (1 - v) * np.pi
    sth = np.sin(th)[:, None]
    X = (sth * np.cos(ph)[None, :]).astype(F)
    Y = np.repeat(np.cos(th)[:, None], W, 1).astype(F)
    Z = (sth * np.sin(ph)[None, :]).astype(F)
    lat = np.repeat((np.pi / 2 - th)[:, None], W, 1).astype(F)
    return X, Y, Z, lat

def warp(n1, n2, n3, P, amt, freq, oct=4):
    x, y, z = P
    return (x + amt * fbm(n1, P, freq, oct), y + amt * fbm(n2, P, freq, oct), z + amt * fbm(n3, P, freq, oct))

def craters(P, lat, count, seed, rmin, rmax):
    """Bowl + raised rim + bright ejecta, summed; returns height and brightness offsets."""
    x, y, z = P
    r = np.random.RandomState(seed)
    h = np.zeros_like(x); b = np.zeros_like(x)
    for i in range(count):
        c = r.normal(size=3); c /= np.linalg.norm(c)
        rad = rmin * (rmax / rmin) ** (r.rand() ** 2.2)          # many small, few big
        d = np.arccos(np.clip(x * c[0] + y * c[1] + z * c[2], -1, 1)) / rad
        m = d < 3.2
        if not m.any(): continue
        dd = d[m]
        bowl = np.where(dd < 1, (dd * dd - 1) * 0.9, 0) + np.exp(-((dd - 1) / 0.18) ** 2) * 0.45 + np.where(dd > 1, np.exp(-(dd - 1) * 2.2) * 0.12, 0)
        h[m] += bowl * rad * 2.5
        b[m] += np.where(dd < 1.05, -0.05, np.exp(-(dd - 1) * 1.6) * 0.09 * (r.rand() * 0.7 + 0.3))
    return h, b

# ------------------------------------------------------------------ the planets
def earth(P, lat, era="2303"):
    """Earth. era "2303": the same blue oceans, but the land has dried out and gone grey - dust plains, a little green left
    in belts, huge cities glowing pale blue at night.  era "green": the same planet as it was, green and lived-in."""
    old = era == "2303"
    n = [Noise(s) for s in (11, 12, 13, 14, 15, 16, 17)]
    Q = warp(n[0], n[1], n[2], P, 0.45, 1.4)
    cont = fbm(n[3], Q, 1.25, 8) + 0.06 * fbm(n[4], P, 6.0, 5)
    sea = np.quantile(cont[::8, ::8], 0.66)
    h = cont - sea
    land = smooth(-0.004, 0.006, h)
    mount = fbm(n[5], Q, 3.2, 7, ridged=True) * smooth(0.0, 0.12, h)
    elev = np.where(h > 0, h * 1.6 + mount * 0.55, 0.0)                # the sea surface is flat
    alat = np.abs(lat) * 57.2958
    moist = fbm(n[6], warp(n[1], n[2], n[0], P, 0.3, 3.0, 3), 2.6, 6) * 1.3
    moist += 0.55 * np.exp(-(alat / 11) ** 2) + 0.35 * np.exp(-((alat - 52) / 13) ** 2) - 0.45 * np.exp(-((alat - 24) / 9) ** 2)
    moist -= 0.2 if old else -0.38                                        # the dry centuries (green: lush)
    moist -= elev * (0.6 if old else 0.12)
    temp = np.cos(lat) * 1.1 - np.maximum(elev, 0) * 0.55 + 0.08 * fbm(n[4], P, 4, 3)
    grain = 1 + 0.16 * fbm(n[4], P, 40.0, 4) + 0.1 * fbm(n[5], P, 140.0, 3)
    # land colours from real satellite tones, browned
    if old: sand = col(0.5, 0.48, 0.45); dune = col(0.58, 0.56, 0.52); steppe = col(0.42, 0.42, 0.38)     # grey dust
    else: sand = col(0.62, 0.52, 0.34); dune = col(0.7, 0.58, 0.38); steppe = col(0.26, 0.36, 0.12)
    dryforest = col(0.24, 0.27, 0.14); forest = col(0.12, 0.19, 0.08); jungle = col(0.07, 0.15, 0.06)
    tundra = col(0.4, 0.38, 0.32); rock = col(0.33, 0.29, 0.26); snow = col(0.9, 0.92, 0.95)
    c = mix(sand, dune, smooth(-0.1, 0.25, fbm(n[0], P, 9, 4)))
    c = mix(c, steppe, smooth(-0.15, 0.05, moist))
    c = mix(c, dryforest, smooth(0.02, 0.2, moist))
    c = mix(c, forest, smooth(0.2, 0.38, moist) * smooth(0.3, 0.6, temp))
    c = mix(c, jungle, smooth(0.32, 0.55, moist) * smooth(0.75, 0.95, temp))
    c = mix(c, tundra, smooth(0.45, 0.25, temp))
    c = mix(c, rock, smooth(0.25, 0.6, mount) * (0.85 if old else 0.3))
    c = mix(c, snow, smooth(0.12, 0.02, temp))
    c *= grain[..., None] * 0.5                                         # linear albedo: deserts ~0.3, forests ~0.06
    # oceans: deep navy, turquoise shelves near the coast
    depth = np.clip(-h * 9, 0, 1)
    ocean = mix(col(0.04, 0.2, 0.26), col(0.012, 0.045, 0.11), smooth(0.0, 0.35, depth))
    ocean = mix(ocean, col(0.006, 0.025, 0.07), smooth(0.35, 1.0, depth))
    ocean *= (1 + 0.06 * fbm(n[6], P, 20, 3))[..., None]
    # sea ice and caps
    ice = smooth(73, 77, alat + 6 * fbm(n[2], P, 5, 4))
    albedo = mix(ocean, c, land)
    albedo = mix(albedo, snow * (0.92 + 0.08 * grain[..., None]), ice)
    water = (1 - land) * (1 - ice)
    # night: the last cities, mostly on coasts and rivers, dim
    coast = np.exp(-np.maximum(h, 0) * 40) * land
    town = smooth(0.18, 0.42, fbm(n[5], P, 28, 4)) * smooth(-0.1, 0.25, moist + 0.2) * (1 - ice)
    city = (coast * 0.7 + 0.3 * land) * town * smooth(0.55, 0.85, np.cos(lat))
    spark = smooth(0.25, 0.55, fbm(n[3], P, 160, 2))
    if old:   # 2303: like a real satellite night photo - fine sparkling dots, bright megacity cores, threads of roads, coasts lit
        U = fbm(n[5], P, 7, 5)
        lit = land * (1 - ice) * smooth(0.15, 0.6, np.cos(lat))
        urban = smooth(0.0, 0.38, U) * lit
        urban = np.maximum(urban, coast * lit * smooth(-0.15, 0.2, fbm(n[2], P, 12, 3)) * 0.9)        # lit coastlines
        core = smooth(0.42, 0.72, U) * lit                                                            # megacity cores
        dots = smooth(0.12, 0.42, fbm(n[3], P, 320, 2))                                              # single towns and districts
        fine = smooth(0.2, 0.55, fbm(n[4], P, 900, 1))                                                # street-level sparkle
        roads = smooth(0.8, 0.96, fbm(n[0], Q, 24, 3, ridged=True)) * smooth(-0.05, 0.25, U) * lit   # highways between cities
        night = urban * dots * (0.55 + fine) * 1.25 + core * (0.45 + dots * 0.9) * 2.6 + roads * (0.25 + 0.5 * fine) * 0.8
        warm = np.clip(core * 1.4, 0, 1)
        nightc = night[..., None] * mix(col(0.62, 0.8, 1.0), col(1.0, 0.82, 0.55), warm)
        nightc += (land * (1 - ice) * 0.004)[..., None] * col(0.55, 0.62, 0.75)
    else:
        night = city * (0.4 + spark) * 1.2
        nightc = night[..., None] * col(1.0, 0.72, 0.38)
    # clouds: swirled fBm, storm belts, clear deserts
    C = warp(n[2], n[0], n[1], P, 0.6, 2.2, 5)
    cl = fbm(n[6], C, 3.0, 8) + 0.25 * np.exp(-((alat - 55) / 14) ** 2) + 0.15 * np.exp(-(alat / 8) ** 2) - 0.25 * np.exp(-((alat - 24) / 9) ** 2)
    cover = smooth(0.02, 0.38, cl) * (0.75 + 0.25 * smooth(-0.2, 0.3, fbm(n[4], C, 18, 4)))
    return albedo, elev, water, nightc, cover

def kepler(P, lat):
    """Kepler-Ash: a dead ash desert - grey-brown dust seas, dark old lava plains, wind streaks, craters, a thin haze."""
    n = [Noise(s) for s in (21, 22, 23, 24, 25, 26)]
    Q = warp(n[0], n[1], n[2], P, 0.35, 1.6)
    base = fbm(n[3], Q, 1.8, 7)
    mare = smooth(0.05, 0.2, fbm(n[4], Q, 1.2, 5))                       # dark basalt basins
    ridges = fbm(n[5], Q, 4.0, 6, ridged=True)
    ch, cb = craters(P, lat, 260, 7, 0.006, 0.11)
    elev = base * 0.5 + ridges * 0.25 * (1 - mare) - mare * 0.12 + ch
    streak = fbm(n[1], (P[0] * 1.0, P[1] * 6.0, P[2] * 1.0), 3, 5)       # wind streaks along latitude
    ash = col(0.27, 0.22, 0.18); dark = col(0.075, 0.065, 0.06); rust = col(0.3, 0.16, 0.09); pale = col(0.36, 0.31, 0.26)
    c = mix(ash, rust, smooth(-0.1, 0.3, fbm(n[2], P, 5, 5)) * 0.55)
    c = mix(c, pale, smooth(0.1, 0.4, streak) * 0.45)
    c = mix(c, dark, mare * 0.85)
    c = c * (1 + cb * 2.2)[..., None] * (1 + 0.14 * fbm(n[0], P, 60, 4))[..., None]
    c = mix(c, col(0.55, 0.53, 0.5), smooth(80, 86, np.abs(lat) * 57.3) * 0.6)     # frost at the poles
    z = np.zeros_like(elev)
    return c, elev, z, np.zeros(c.shape, F), None

def verdis(P, lat):
    """Verdis: a living ocean world - teal seas, jungle continents, white beaches, heavy weather."""
    n = [Noise(s) for s in (31, 32, 33, 34, 35, 36)]
    Q = warp(n[0], n[1], n[2], P, 0.55, 1.5)
    cont = fbm(n[3], Q, 1.6, 8)
    sea = np.quantile(cont[::8, ::8], 0.58)
    h = cont - sea
    land = smooth(-0.003, 0.005, h)
    mount = fbm(n[4], Q, 3.6, 7, ridged=True) * smooth(0.02, 0.15, h)
    elev = np.where(h > 0, h * 1.5 + mount * 0.6, 0.0)
    alat = np.abs(lat) * 57.3
    moist = fbm(n[5], P, 2.5, 6) + 0.3
    c = mix(col(0.06, 0.2, 0.06), col(0.03, 0.13, 0.05), smooth(0.0, 0.4, moist))
    c = mix(c, col(0.22, 0.3, 0.1), smooth(0.1, -0.2, moist))
    c = mix(c, col(0.7, 0.66, 0.5), smooth(0.012, 0.0, h) * land)        # beaches
    c = mix(c, col(0.3, 0.3, 0.27), smooth(0.3, 0.6, mount))
    c = mix(c, col(0.92, 0.95, 0.97), smooth(0.65, 0.85, mount + (alat - 60) / 60))
    c *= (1 + 0.15 * fbm(n[0], P, 50, 4))[..., None] * 0.6
    depth = np.clip(-h * 8, 0, 1)
    ocean = mix(col(0.05, 0.3, 0.3), col(0.01, 0.08, 0.13), smooth(0.0, 0.5, depth))
    albedo = mix(ocean, c, land)
    ice = smooth(78, 82, alat + 5 * fbm(n[2], P, 6, 3))
    albedo = mix(albedo, col(0.9, 0.93, 0.96), ice)
    C = warp(n[2], n[0], n[1], P, 0.7, 2.4, 5)
    cl = fbm(n[5], C, 3.2, 8) + 0.12
    cover = smooth(0.0, 0.32, cl)
    return albedo, elev, (1 - land) * (1 - ice), np.zeros(albedo.shape, F), cover

def cinder(P, lat):
    """Cinder: black basalt crust broken by glowing lava rivers and lakes, sulphur stains, ash plumes."""
    n = [Noise(s) for s in (41, 42, 43, 44, 45, 46)]
    Q = warp(n[0], n[1], n[2], P, 0.5, 1.8)
    base = fbm(n[3], Q, 2.0, 7)
    cracks = fbm(n[4], warp(n[1], n[2], n[0], P, 0.2, 5, 3), 3.0, 6, ridged=True)
    qc = np.quantile(cracks[::8, ::8], [0.86, 0.95]); qb = np.quantile(base[::8, ::8], [0.5, 0.95, 0.985])
    lava = smooth(qc[0], qc[1], cracks) * smooth(qb[0], qb[1], base) + smooth(qb[1], qb[2], base)    # rivers in the low cracks + lakes
    lava = np.clip(lava, 0, 1)
    ch, cb = craters(P, lat, 40, 9, 0.01, 0.06)
    elev = base * 0.6 + cracks * 0.15 - lava * 0.2 - ch * 0.5
    c = mix(col(0.025, 0.022, 0.022), col(0.06, 0.045, 0.04), smooth(-0.2, 0.3, fbm(n[5], P, 6, 5)))
    c = mix(c, col(0.22, 0.18, 0.05), smooth(0.35, 0.6, fbm(n[2], P, 4, 5)) * 0.5)          # sulphur
    c = mix(c, col(0.25, 0.08, 0.03), lava)
    c *= (1 + 0.2 * fbm(n[0], P, 70, 4))[..., None]
    glow = lava * (0.7 + 0.6 * fbm(n[1], P, 30, 3))
    nightc = glow[..., None] * col(1.0, 0.2, 0.025) * 1.3
    nightc += (smooth(qc[1], qc[1] + 0.05, cracks) * 0.35)[..., None] * col(1.0, 0.25, 0.04)
    return c, elev, np.zeros_like(elev), nightc, None

def glacia(P, lat):
    """Glacia: an ice world - white plains, blue crevasse fields, dark nunataks poking through, frozen seas."""
    n = [Noise(s) for s in (51, 52, 53, 54, 55, 56)]
    Q = warp(n[0], n[1], n[2], P, 0.4, 1.7)
    base = fbm(n[3], Q, 1.7, 7)
    crev = fbm(n[4], warp(n[2], n[0], n[1], P, 0.15, 6, 3), 5.0, 6, ridged=True)
    rock = smooth(0.3, 0.42, base)
    sea = smooth(-0.22, -0.3, base)                                       # smooth frozen seas, glassy blue
    elev = base * 0.5 + crev * 0.12 * (1 - sea) + rock * 0.2
    c = mix(col(0.88, 0.91, 0.95), col(0.75, 0.84, 0.92), smooth(-0.1, 0.3, fbm(n[5], P, 5, 5)))
    qv = np.quantile(crev[::8, ::8], [0.85, 0.97])
    c = mix(c, col(0.25, 0.48, 0.7), smooth(qv[0], qv[1], crev) * 0.8)
    c = mix(c, col(0.5, 0.7, 0.85), sea * 0.8)
    c = mix(c, col(0.2, 0.2, 0.22), rock * 0.9)
    c *= (1 + 0.08 * fbm(n[0], P, 60, 4))[..., None]
    cover = smooth(0.15, 0.45, fbm(n[1], warp(n[0], n[2], n[1], P, 0.5, 2, 4), 3, 7)) * 0.6
    return c, elev, sea * 0.6, np.zeros(c.shape, F), cover

def umbra(P, lat):
    """Umbra: a dim world far from the sun - purple-black rock, violet dust basins, faint glowing fungal fields."""
    n = [Noise(s) for s in (61, 62, 63, 64, 65, 66)]
    Q = warp(n[0], n[1], n[2], P, 0.45, 1.6)
    base = fbm(n[3], Q, 1.9, 7)
    basin = smooth(0.05, 0.22, fbm(n[4], Q, 1.3, 5))
    ridges = fbm(n[5], Q, 4.5, 6, ridged=True)
    ch, cb = craters(P, lat, 140, 13, 0.006, 0.08)
    elev = base * 0.5 + ridges * 0.2 - basin * 0.1 + ch
    c = mix(col(0.045, 0.038, 0.055), col(0.08, 0.06, 0.1), smooth(-0.2, 0.3, fbm(n[2], P, 5, 5)))
    c = mix(c, col(0.13, 0.08, 0.17), basin * 0.7)
    c = c * (1 + cb * 2)[..., None] * (1 + 0.15 * fbm(n[0], P, 60, 4))[..., None]
    fungus = smooth(0.25, 0.45, fbm(n[1], P, 14, 4)) * basin
    nightc = fungus[..., None] * col(0.35, 0.2, 0.9) * 0.9
    return c, elev, np.zeros_like(elev), nightc, None

PLANETS = {"earth": earth, "earthgreen": lambda P, lat: earth(P, lat, "green"), "kepler": kepler, "verdis": verdis, "cinder": cinder, "glacia": glacia, "umbra": umbra}
RELIEF = {"earth": 9.0, "earthgreen": 9.0, "kepler": 14.0, "verdis": 9.0, "cinder": 12.0, "glacia": 8.0, "umbra": 12.0}

# ------------------------------------------------------------------ writing images
def save_png(name, rgba):
    H, W = rgba.shape[:2]
    img = bpy.data.images.new(name, W, H, alpha=True)
    img.colorspace_settings.name = "Non-Color"                         # write the numbers as they are (already sRGB)
    img.pixels.foreach_set(np.ascontiguousarray(np.clip(rgba, 0, 1), dtype=F).ravel())
    img.filepath_raw = os.path.join(OUT, name + ".png"); img.file_format = "PNG"
    img.save()
    bpy.data.images.remove(img)

def to_srgb(c):
    c = np.clip(c, 0, 1); return np.where(c <= 0.0031308, c * 12.92, 1.055 * np.power(c, 1 / 2.4) - 0.055).astype(F)

def normal_map(elev, lat, strength):
    H, W = elev.shape
    e = elev.astype(F)
    du = (np.roll(e, -1, 1) - np.roll(e, 1, 1)) * 0.5                 # wraps around in longitude
    dv = np.zeros_like(e); dv[1:-1] = (e[2:] - e[:-2]) * 0.5
    cl = np.maximum(np.cos(lat), 0.08)
    sx = strength * W / (2 * np.pi) / cl; sy = strength * H / np.pi
    nx = -du * sx; ny = -dv * sy; nz = np.ones_like(e)
    l = np.sqrt(nx * nx + ny * ny + nz * nz)
    return np.stack([nx / l * 0.5 + 0.5, ny / l * 0.5 + 0.5, nz / l * 0.5 + 0.5, np.ones_like(e)], -1)

def build(pid):
    t0 = time.time()
    W, H = SIZE, SIZE // 2
    X, Y, Z, lat = directions(W, H)
    albedo, elev, water, night, cover = PLANETS[pid]((X, Y, Z), lat)
    elev = elev * 0.01                                                  # unit sphere: relief is a tiny fraction of the radius
    save_png(pid + "_albedo", np.concatenate([to_srgb(albedo), water[..., None].astype(F)], -1))
    save_png(pid + "_normal", normal_map(elev, lat, RELIEF[pid]))
    if night.max() > 0:
        save_png(pid + "_night", np.concatenate([to_srgb(np.clip(night, 0, 1)), np.ones(night.shape[:2] + (1,), F)], -1))
    if cover is not None:
        save_png(pid + "_clouds", np.stack([np.ones_like(cover), np.ones_like(cover), np.ones_like(cover), cover], -1))
    print("PLANET %s %dx%d %.1fs" % (pid, W, H, time.time() - t0))

for pid in IDS: build(pid)

# ------------------------------------------------------------------ preview: each globe lit from the side, rendered in EEVEE
if PREVIEW:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene; scene.render.engine = "BLENDER_EEVEE"
    scene.render.resolution_x = scene.render.resolution_y = 900
    w = bpy.data.worlds.new("W"); scene.world = w; w.use_nodes = True
    w.node_tree.nodes["Background"].inputs["Color"].default_value = (0, 0, 0, 1)
    sd = bpy.data.lights.new("Sun", "SUN"); sd.energy = 5
    so = bpy.data.objects.new("Sun", sd); scene.collection.objects.link(so); so.rotation_euler = (math.radians(60), 0, math.radians(-50))
    cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam")); scene.collection.objects.link(cam)
    cam.location = (0, -4.2, 0.6); cam.rotation_euler = (math.radians(82), 0, 0); scene.camera = cam
    for pid in IDS:
        bpy.ops.mesh.primitive_uv_sphere_add(segments=128, ring_count=64, radius=1)
        sp = bpy.context.active_object; bpy.ops.object.shade_smooth()
        m = bpy.data.materials.new(pid); m.use_nodes = True; nt = m.node_tree; b = nt.nodes["Principled BSDF"]
        ti = nt.nodes.new("ShaderNodeTexImage"); ti.image = bpy.data.images.load(os.path.join(OUT, pid + "_albedo.png")); ti.image.alpha_mode = "CHANNEL_PACKED"
        nt.links.new(ti.outputs["Color"], b.inputs["Base Color"]); b.inputs["Roughness"].default_value = 0.8
        tn = nt.nodes.new("ShaderNodeTexImage"); tn.image = bpy.data.images.load(os.path.join(OUT, pid + "_normal.png")); tn.image.colorspace_settings.name = "Non-Color"
        nm = nt.nodes.new("ShaderNodeNormalMap"); nt.links.new(tn.outputs["Color"], nm.inputs["Color"]); nt.links.new(nm.outputs["Normal"], b.inputs["Normal"])
        sp.data.materials.append(m)
        scene.render.filepath = os.path.join(PREV, "planet_%s.png" % pid)
        bpy.ops.render.render(write_still=True)
        bpy.data.objects.remove(sp)
print("DONE")
