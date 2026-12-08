# Wanderer: prepares the owner's Earth models for Unity and builds the extra plants (Blender 5.3, headless):
#   blender -b -P earth_models.py -- [render]
# In:  C:/Users/Lenovo/Downloads/realistic_oak_65k_faces.glb, futuristic_building_2303.glb, grass_model (1).obj
# Out: Assets/Wanderer/Models/Earth/  Oak.fbx (Oak_LOD0..2), Tower2303.fbx (Tower_LOD0..2), Grass.fbx (Grass_LOD0..1),
#      Plants.fbx (Plant_* with LOD0/LOD1), textures *_Color.png, *_MS.png (R metal, G occlusion, A smoothness), *_Normal.png
import bpy, bmesh, math, os, sys, random
import numpy as np
from mathutils import Vector, Matrix

ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
RENDER = "render" in ARGS
DL = "C:/Users/Lenovo/Downloads/"
HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.normpath(os.path.join(HERE, "..", "Assets", "Wanderer", "Models", "Earth")); os.makedirs(OUT, exist_ok=True)
PREV = os.path.join(HERE, "out"); os.makedirs(PREV, exist_ok=True)


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def meshes(): return [o for o in bpy.context.scene.objects if o.type == "MESH"]


def only(ob):
    bpy.ops.object.select_all(action="DESELECT"); ob.select_set(True); bpy.context.view_layer.objects.active = ob


def apply_all(ob):
    only(ob); bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)


def to_base(ob, height=None):
    """Origin at the bottom centre, optionally scaled to a height (m)."""
    apply_all(ob)
    vs = np.array([v.co[:] for v in ob.data.vertices])
    mn, mx = vs.min(0), vs.max(0)
    s = 1.0 if height is None else height / (mx[2] - mn[2])
    off = Vector((-(mn[0] + mx[0]) / 2, -(mn[1] + mx[1]) / 2, -mn[2]))
    ob.data.transform(Matrix.Scale(s, 4) @ Matrix.Translation(off))
    return s


def decimated(src, name, ratio):
    c = src.copy(); c.data = src.data.copy(); c.name = name; c.data.name = name
    bpy.context.scene.collection.objects.link(c)
    if ratio < 0.999:
        m = c.modifiers.new("D", "DECIMATE"); m.ratio = ratio; m.use_collapse_triangulate = True
        only(c); bpy.ops.object.modifier_apply(modifier="D")
    print("LOD", name, len(c.data.polygons))
    return c


def save_textures(prefix):
    """Base colour, normal (OpenGL = Unity) and ORM -> MS (R metal, G occlusion, A smoothness) as PNGs."""
    for img in bpy.data.images:
        n = img.name
        if img.size[0] == 0: continue
        if n.startswith("Color"): kind = "Color"
        elif n.startswith("Normal"): kind = "Normal"
        elif n.startswith("ORM"): kind = "ORM"
        else: continue
        w, h = img.size
        px = np.array(img.pixels[:], dtype=np.float32).reshape(h, w, 4)
        if kind == "ORM":
            ms = np.zeros_like(px)
            ms[..., 0] = px[..., 2]; ms[..., 1] = px[..., 0]; ms[..., 2] = 0.0; ms[..., 3] = 1.0 - px[..., 1]
            px = ms; kind = "MS"
        out = bpy.data.images.new(prefix + "_" + kind, w, h, alpha=True, float_buffer=False)
        out.colorspace_settings.name = "sRGB" if kind == "Color" else "Non-Color"
        out.pixels = px.ravel()
        out.filepath_raw = os.path.join(OUT, prefix + "_" + kind + ".png"); out.file_format = "PNG"; out.save()
        print("TEX", prefix, kind, w, h)


def export(objs, name):
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs: o.select_set(True)
    bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, name + ".fbx"), use_selection=True, apply_scale_options="FBX_SCALE_UNITS",
                             mesh_smooth_type="FACE", add_leaf_bones=False, bake_anim=False, path_mode="STRIP",
                             colors_type="SRGB", use_mesh_modifiers=True,
                             axis_forward="-Z", axis_up="Y", bake_space_transform=True)   # Y-up meshes: the game uses them without the FBX root
    print("EXPORT", name, [o.name for o in objs])


def preview(objs, path, spread=1.2):
    if not RENDER: return
    sc = bpy.context.scene; sc.render.engine = "BLENDER_EEVEE"; sc.render.resolution_x = 1400; sc.render.resolution_y = 700
    w = bpy.data.worlds.new("W"); sc.world = w; w.use_nodes = True; w.node_tree.nodes["Background"].inputs["Strength"].default_value = 0.8
    xs = 0.0; size = 0.0
    for o in objs:
        d = max(o.dimensions); size = max(size, d)
    for o in objs:
        o.location.x = xs; xs += max(o.dimensions.x, o.dimensions.y) * spread
    cx = (xs - max(objs[-1].dimensions.x, objs[-1].dimensions.y) * spread) / 2
    cam = bpy.data.objects.new("C", bpy.data.cameras.new("C")); sc.collection.objects.link(cam); sc.camera = cam
    cam.data.lens = 40
    tgt = Vector((cx, 0, size * 0.45))
    cam.location = tgt + Vector((0, -max(xs, size) * 1.25, size * 0.35)); cam.rotation_euler = (tgt - cam.location).to_track_quat("-Z", "Y").to_euler()
    L = bpy.data.objects.new("L", bpy.data.lights.new("L", "SUN")); sc.collection.objects.link(L); L.rotation_euler = (0.9, 0.3, 0.7); L.data.energy = 3.5
    sc.render.filepath = path; bpy.ops.render.render(write_still=True)


# ---------------------------------------------------------------- the oak: 13 m, three levels of detail
reset()
bpy.ops.import_scene.gltf(filepath=DL + "realistic_oak_65k_faces.glb")
src = meshes()[0]; to_base(src, 13.0)
save_textures("Oak")
for m in src.data.materials: m.name = "Oak"


def islands(bm):
    bm.faces.ensure_lookup_table(); seen = set(); out = []
    for f in bm.faces:
        if f.index in seen: continue
        stack = [f]; comp = []; seen.add(f.index)
        while stack:
            q = stack.pop(); comp.append(q)
            for e in q.edges:
                for nf in e.link_faces:
                    if nf.index not in seen: seen.add(nf.index); stack.append(nf)
        out.append(comp)
    return out


def leafy_lod(src, name, keep, grow, wood_ratio, seed):
    """Far versions of a tree: fewer leaves, each one bigger, so the crown stays full; the wood is decimated."""
    c = src.copy(); c.data = src.data.copy(); c.name = name; c.data.name = name; bpy.context.scene.collection.objects.link(c)
    bm = bmesh.new(); bm.from_mesh(c.data)
    # which faces are leaves: green in the base colour texture
    img = next(i for i in bpy.data.images if i.name.startswith("Color"))
    W, H = img.size; px = np.array(img.pixels[:], dtype=np.float32).reshape(H, W, 4)
    uvl = bm.loops.layers.uv.active
    leaf = set()
    for f in bm.faces:
        u = sum(l[uvl].uv.x for l in f.loops) / len(f.loops); v = sum(l[uvl].uv.y for l in f.loops) / len(f.loops)
        cr = px[min(H - 1, max(0, int(v % 1.0 * H))), min(W - 1, max(0, int(u % 1.0 * W)))]
        if cr[1] > cr[0] * 1.08 and cr[1] > cr[2] * 1.1: leaf.add(f.index)
    # leaf clusters: faces joined through other leaf faces
    bm.faces.ensure_lookup_table(); seen = set(); parts = []
    for f in bm.faces:
        if f.index not in leaf or f.index in seen: continue
        stack = [f]; comp = []; seen.add(f.index)
        while stack:
            q = stack.pop(); comp.append(q)
            for e in q.edges:
                for nf in e.link_faces:
                    if nf.index in leaf and nf.index not in seen: seen.add(nf.index); stack.append(nf)
        parts.append(comp)
    r = random.Random(seed); big = None
    kill = []; nleaf = 0
    for comp in parts:
        vs = {v for f in comp for v in f.verts}
        nleaf += 1
        if r.random() > keep: kill += comp; continue
        ctr = sum((v.co for v in vs), Vector()) / len(vs)
        for v in vs: v.co = ctr + (v.co - ctr) * grow
    bmesh.ops.delete(bm, geom=kill, context="FACES")
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context="VERTS")
    # decimate only the wood: the biggest piece (trunk and branches)
    bm.to_mesh(c.data); bm.free()
    print("TREE leaf faces", len(leaf), "clusters", nleaf)
    if wood_ratio < 0.999:
        m = c.modifiers.new("D", "DECIMATE"); m.ratio = wood_ratio; only(c); bpy.ops.object.modifier_apply(modifier="D")
    print("LOD", name, len(c.data.polygons))
    return c


lods = [decimated(src, "Oak_LOD0", 0.5), leafy_lod(src, "Oak_LOD1", 0.4, 1.45, 0.45, 3), leafy_lod(src, "Oak_LOD2", 0.13, 2.4, 0.3, 4)]
bpy.data.objects.remove(src)
export(lods, "Oak"); preview(lods, os.path.join(PREV, "earth_oak_lods.png"))

# ---------------------------------------------------------------- the 2303 tower: 1.17 M faces -> 90k / 24k / 6k
reset()
bpy.ops.import_scene.gltf(filepath=DL + "futuristic_building_2303.glb")
src = meshes()[0]; to_base(src, None)
save_textures("Tower")
for m in src.data.materials: m.name = "Tower"
lods = [decimated(src, "Tower_LOD0", 0.078), decimated(src, "Tower_LOD1", 0.032), decimated(src, "Tower_LOD2", 0.013)]
bpy.data.objects.remove(src)
export(lods, "Tower2303"); preview(lods, os.path.join(PREV, "earth_tower_lods.png"), 1.1)

# ---------------------------------------------------------------- the grass clump: now built by earth_r8.py from the owner's
# realistic-grass-patch.obj (round 8); the old grass_model (1).obj clump is no longer used

# ---------------------------------------------------------------- extra plants (vertex coloured, like the grass)
reset()
COL = "Col"


class Builder:
    def __init__(self, name):
        self.bm = bmesh.new(); self.name = name
        self.cl = self.bm.loops.layers.color.new(COL)

    def tri(self, a, b, c, ca, cb=None, cc=None):
        vs = [self.bm.verts.new(p) for p in (a, b, c)]
        f = self.bm.faces.new(vs)
        for l, col in zip(f.loops, (ca, cb or ca, cc or cb or ca)): l[self.cl] = (*col, 1.0)
        return f

    def quad(self, a, b, c, d, ca, cb=None):
        self.tri(a, b, c, ca, ca, cb or ca); self.tri(a, c, d, ca, cb or ca, cb or ca)

    def done(self):
        me = bpy.data.meshes.new(self.name); self.bm.to_mesh(me); self.bm.free()
        ob = bpy.data.objects.new(self.name, me); bpy.context.scene.collection.objects.link(ob)
        for p in me.polygons: p.use_smooth = True
        return ob


def mix(a, b, t): return tuple(x + (y - x) * t for x, y in zip(a, b))


def blade(B, base, dirv, length, width, bend, c0, c1, segs=4, twist=0.0):
    """A tapered, bending leaf / stem ribbon from base along dirv (bends down by 'bend')."""
    side = Vector((-dirv.y, dirv.x, 0)).normalized() if abs(dirv.z) < 0.99 else Vector((1, 0, 0))
    prev = None
    for i in range(segs + 1):
        t = i / segs
        p = base + dirv * length * t + Vector((0, 0, -bend * t * t * length))
        w = width * (1 - t) ** 0.8 * (0.6 + 0.4 * math.sin(math.pi * min(1, t + 0.2)))
        s = side * (w / 2)
        cur = (p - s, p + s, mix(c0, c1, t))
        if prev:
            B.quad(prev[0], prev[1], cur[1], cur[0], prev[2], cur[2])
        prev = cur
    return base + dirv * length + Vector((0, 0, -bend * length))


def disc(B, c, r, n, col, colc, up=Vector((0, 0, 1)), cup=0.0):
    """A flower head: petals in a ring around a centre."""
    ax = up.orthogonal().normalized(); ay = up.cross(ax).normalized()
    for k in range(n):
        a0 = 2 * math.pi * k / n; a1 = 2 * math.pi * (k + 0.5) / n; a2 = 2 * math.pi * (k + 1) / n
        p0 = c + (ax * math.cos(a0) + ay * math.sin(a0)) * r * 0.35
        p1 = c + (ax * math.cos(a1) + ay * math.sin(a1)) * r + up * r * cup
        p2 = c + (ax * math.cos(a2) + ay * math.sin(a2)) * r * 0.35
        B.tri(c, p0, p1, colc, col, col); B.tri(c, p1, p2, colc, col, col)


G_DARK, G_MID, G_LIGHT = (0.05, 0.12, 0.03), (0.13, 0.3, 0.07), (0.3, 0.5, 0.14)
plants = []
rnd = random.Random(7)


def fern(name, n=11, size=0.75):
    B = Builder(name)
    for k in range(n):
        a = 2 * math.pi * k / n + rnd.uniform(-0.2, 0.2)
        d = Vector((math.cos(a) * 0.75, math.sin(a) * 0.75, 0.62)).normalized()
        L = size * rnd.uniform(0.75, 1.1)
        # stem with leaflets on both sides
        segs = 7; prev = Vector((0, 0, 0))
        for i in range(1, segs + 1):
            t = i / segs
            p = d * L * t + Vector((0, 0, -0.55 * L * t * t))
            side = Vector((-d.y, d.x, 0)).normalized()
            for s in (-1, 1):
                lw = 0.13 * L * (1 - t * 0.85)
                tip = p + side * s * lw + Vector((0, 0, -0.02))
                B.tri(prev, p, tip, G_DARK, mix(G_MID, G_LIGHT, t), mix(G_MID, G_LIGHT, t))
            prev = p
    return B.done()


def flower(name, petal, centre, n=5, stems=7, h=0.45, r=0.045):
    B = Builder(name)
    for k in range(stems):
        a = rnd.uniform(0, 2 * math.pi); rr = rnd.uniform(0, 0.12)
        b = Vector((math.cos(a) * rr, math.sin(a) * rr, 0))
        d = Vector((rnd.uniform(-0.15, 0.15), rnd.uniform(-0.15, 0.15), 1)).normalized()
        top = blade(B, b, d, h * rnd.uniform(0.7, 1.15), 0.012, 0.05, G_DARK, G_MID, 3)
        disc(B, top, r * rnd.uniform(0.85, 1.2), n, petal, centre, Vector((d.x * 0.5, d.y * 0.5, 1)).normalized(), 0.25)
        for s in range(3):   # a few leaves at the foot
            la = rnd.uniform(0, 2 * math.pi)
            blade(B, b, Vector((math.cos(la), math.sin(la), 0.5)).normalized(), 0.14, 0.035, 0.4, G_DARK, G_MID, 3)
    return B.done()


def clover(name, n=18):
    B = Builder(name)
    for k in range(n):
        a = rnd.uniform(0, 2 * math.pi); rr = rnd.uniform(0, 0.22)
        b = Vector((math.cos(a) * rr, math.sin(a) * rr, 0))
        top = blade(B, b, Vector((rnd.uniform(-.2, .2), rnd.uniform(-.2, .2), 1)).normalized(), rnd.uniform(0.06, 0.12), 0.006, 0.0, G_DARK, G_MID, 2)
        for j in range(3):   # three round leaflets
            la = 2 * math.pi * j / 3 + a
            c = top + Vector((math.cos(la), math.sin(la), 0.1)) * 0.028
            disc(B, c, 0.026, 6, mix(G_MID, G_LIGHT, 0.4), G_MID, Vector((0, 0, 1)), 0.0)
    return B.done()


def bush(name, size=0.9):
    B = Builder(name)
    for k in range(70):
        u = rnd.uniform(0, 2 * math.pi); v = rnd.uniform(0.15, 1.0)
        c = Vector((math.cos(u) * size * 0.55 * math.sqrt(v), math.sin(u) * size * 0.55 * math.sqrt(v), size * (0.2 + 0.75 * (1 - v ** 2) ** 0.5)))
        d = Vector((rnd.uniform(-1, 1), rnd.uniform(-1, 1), rnd.uniform(-0.2, 1))).normalized()
        col = mix(G_MID, (0.18, 0.36, 0.08), rnd.random())
        blade(B, c, d, 0.16, 0.09, 0.2, mix(G_DARK, col, 0.5), col, 2)
    for k in range(6):   # woody stems
        a = rnd.uniform(0, 2 * math.pi)
        blade(B, Vector((0, 0, 0)), Vector((math.cos(a) * 0.5, math.sin(a) * 0.5, 1)).normalized(), size * 0.8, 0.03, 0.0, (0.12, 0.08, 0.05), (0.18, 0.13, 0.08), 3)
    return B.done()


def seedgrass(name, n=14, h=0.95):
    B = Builder(name)
    straw, straw2 = (0.42, 0.38, 0.18), (0.62, 0.55, 0.3)
    for k in range(n):
        a = rnd.uniform(0, 2 * math.pi); rr = rnd.uniform(0, 0.1)
        b = Vector((math.cos(a) * rr, math.sin(a) * rr, 0))
        d = Vector((rnd.uniform(-.25, .25), rnd.uniform(-.25, .25), 1)).normalized()
        top = blade(B, b, d, h * rnd.uniform(0.75, 1.1), 0.01, 0.08, G_MID, straw, 4)
        blade(B, top - d * 0.16, d, 0.17, 0.035, 0.05, straw, straw2, 3)   # the seed head
        blade(B, b, Vector((math.cos(a), math.sin(a), 1.4)).normalized(), h * 0.5, 0.025, 0.35, G_DARK, G_MID, 3)
    return B.done()


specs = [("Plant_Fern", lambda n: fern(n)), ("Plant_FlowerYellow", lambda n: flower(n, (0.95, 0.75, 0.08), (0.6, 0.35, 0.02))),
         ("Plant_FlowerWhite", lambda n: flower(n, (0.92, 0.92, 0.88), (0.9, 0.7, 0.1), 8, 6, 0.35, 0.035)),
         ("Plant_FlowerPurple", lambda n: flower(n, (0.45, 0.22, 0.7), (0.9, 0.85, 0.3), 6, 8, 0.5, 0.04)),
         ("Plant_Poppy", lambda n: flower(n, (0.85, 0.08, 0.04), (0.05, 0.04, 0.03), 4, 5, 0.55, 0.055)),
         ("Plant_Clover", lambda n: clover(n)), ("Plant_Bush", lambda n: bush(n)), ("Plant_SeedGrass", lambda n: seedgrass(n))]
for nm, fn in specs:
    o = fn(nm)
    print("PLANT", nm, len(o.data.polygons))
    plants.append(o)
export(plants, "Plants"); preview(plants, os.path.join(PREV, "earth_plants.png"), 1.4)
print("DONE")
