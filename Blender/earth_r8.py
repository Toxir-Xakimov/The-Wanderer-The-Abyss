# Wanderer round 8: the owner's new Earth models -> Unity (Blender 5.3, headless):
#   blender -b -P earth_r8.py -- [render]
# In:  C:/Users/Lenovo/Downloads/realistic-grass-patch.obj  (an 18 m patch: a terrain sheet + ~1500 loose blades)
#      C:/Users/Lenovo/Downloads/building-2303-arcology (1).obj  (a 62 m stepped arcology on a round plaza, no materials)
# Out: Assets/Wanderer/Models/Earth/Grass.fbx (Grass_LOD0..2: clumps built from the owner's blades, vertex coloured)
#      Assets/Wanderer/Models/Earth/Arcology.fbx (Arc_LOD{0,1,2}_{Glass,Concrete,Green,Paving,Metal}: one mesh per surface kind,
#      box-projected UVs, 1 UV unit = 4 m), Arcology_Window.png etc. made here.
import bpy, bmesh, math, os, sys, random
import numpy as np
from mathutils import Vector, Matrix

ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
RENDER = "render" in ARGS
DL = "C:/Users/Lenovo/Downloads/"
HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.normpath(os.path.join(HERE, "..", "Assets", "Wanderer", "Models", "Earth")); os.makedirs(OUT, exist_ok=True)
PREV = os.path.join(HERE, "out"); os.makedirs(PREV, exist_ok=True)


def reset(): bpy.ops.wm.read_factory_settings(use_empty=True)


def meshes(): return [o for o in bpy.context.scene.objects if o.type == "MESH"]


def only(ob):
    bpy.ops.object.select_all(action="DESELECT"); ob.select_set(True); bpy.context.view_layer.objects.active = ob


def export(objs, name):
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs: o.select_set(True)
    bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, name + ".fbx"), use_selection=True, apply_scale_options="FBX_SCALE_UNITS",
                             mesh_smooth_type="FACE", add_leaf_bones=False, bake_anim=False, path_mode="STRIP",
                             colors_type="SRGB", use_mesh_modifiers=True,
                             axis_forward="-Z", axis_up="Y", bake_space_transform=True)   # Y-up meshes: the game uses them without the FBX root
    print("EXPORT", name, [(o.name, len(o.data.polygons)) for o in objs])


def mix(a, b, t): return tuple(x + (y - x) * t for x, y in zip(a, b))


# ================================================================ grass: clumps from the owner's blades
reset()
bpy.ops.wm.obj_import(filepath=DL + "realistic-grass-patch.obj")
blades = []
for o in meshes():
    if not o.name.startswith("Blade"): continue
    vs = [o.matrix_world @ v.co for v in o.data.vertices]
    base = min(vs, key=lambda v: v.z)
    h = max(v.z for v in vs) - base.z
    if h < 0.15: continue
    blades.append(([v - Vector((base.x, base.y, base.z)) for v in vs], [list(p.vertices) for p in o.data.polygons], h))
print("GRASS blades", len(blades), "height", min(b[2] for b in blades), max(b[2] for b in blades))
reset()

BASE, MID, TIP = (0.10, 0.22, 0.05), (0.22, 0.40, 0.09), (0.40, 0.58, 0.17)     # sRGB: an even, lush meadow green


def clump(name, n, radius, seed, widen=1.0):
    r = random.Random(seed)
    bm = bmesh.new(); cl = bm.loops.layers.color.new("Col")
    for k in range(n):
        vs, fs, h = blades[r.randrange(len(blades))]
        s = r.uniform(0.55, 0.8) * (0.62 / max(0.3, h)) ** 0.5           # 0.35 .. 0.7 m, the tall ones cut down a bit
        a = r.uniform(0, 2 * math.pi); ca, sa = math.cos(a), math.sin(a)
        rr = radius * math.sqrt(r.random()); px, py = rr * math.cos(r.uniform(0, 6.283)), rr * math.sin(r.uniform(0, 6.283))
        hue = r.uniform(-1, 1)
        tip = mix(TIP, (0.47, 0.58, 0.20) if hue > 0 else (0.30, 0.52, 0.16), abs(hue) * 0.6)
        made = []
        for v in vs:
            x, y = v.x * widen, v.y * widen
            made.append(bm.verts.new((px + (x * ca - y * sa) * s, py + (x * sa + y * ca) * s, v.z * s)))
        for f in fs:
            try: face = bm.faces.new([made[i] for i in f])
            except ValueError: continue
            for l in face.loops:
                t = l.vert.co.z / max(0.01, h * s)
                c = mix(BASE, MID, min(1, t * 2)) if t < 0.5 else mix(MID, tip, (t - 0.5) * 2)
                l[cl] = (*c, 1.0)
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    ob = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(ob)
    print("LOD", name, len(me.polygons))
    return ob


gl = [clump("Grass_LOD0", 150, 0.34, 1), clump("Grass_LOD1", 60, 0.34, 2, 1.5), clump("Grass_LOD2", 24, 0.34, 3, 2.3)]
export(gl, "Grass")

# ================================================================ the arcology
reset()
bpy.ops.wm.obj_import(filepath=DL + "building-2303-arcology (1).obj")
obs = meshes()
for o in obs:
    bpy.ops.object.select_all(action="DESELECT"); o.select_set(True); bpy.context.view_layer.objects.active = o
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
# the monorail running past (and its pylons) is not part of the building
keep = []
for o in obs:
    vs = np.array([v.co[:] for v in o.data.vertices]); mn, mx = vs.min(0), vs.max(0); c = (mn + mx) / 2
    if (mx[0] - mn[0]) > 64 or math.hypot(c[0], c[1]) > 31.5: bpy.data.objects.remove(o); continue
    keep.append(o)
print("ARC objects kept", len(keep))
# one mesh, every face sorted into a surface kind
KINDS = ["Glass", "Concrete", "Green", "Paving", "Metal", "Bark"]
cls_of = {}
for o in keep:
    vs = np.array([v.co[:] for v in o.data.vertices]); mn, mx = vs.min(0), vs.max(0)
    ext = mx - mn
    thin = ext[2] < 1.3
    small = max(ext) < 3.0
    ball = 0.6 < max(ext) < 2.3 and max(ext) / max(0.01, min(ext)) < 1.3      # tree crowns and shrubs
    trunk = max(ext[0], ext[1]) < 0.5 and 0.8 < ext[2] < 2.0
    panel = len(o.data.polygons) == 48 and 1.6 < ext[2] < 1.9                  # the window panels round each floor
    for p in o.data.polygons:
        n = p.normal; cz = p.center.z
        if ball: k = "Green"
        elif trunk: k = "Bark"
        elif panel: k = "Glass"
        elif small and cz > 1.0: k = "Metal"                                 # lamps, fins, aerials
        elif n.z > 0.6: k = "Paving" if cz < 1.6 else "Green"                 # the plaza / the terraces (roof gardens)
        elif n.z < -0.6: k = "Concrete"                                       # under the slabs
        elif thin: k = "Concrete"                                             # slab edges, rings
        else: k = "Glass"
        p.material_index = KINDS.index(k)
    for k in KINDS: o.data.materials.append(bpy.data.materials.get(k) or bpy.data.materials.new(k))
only(keep[0])
for o in keep: o.select_set(True)
bpy.ops.object.join()
arc = bpy.context.view_layer.objects.active; arc.name = "ArcSrc"
# box-projected UVs (1 unit = 4 m), so the window / paving textures tile at a real size
bpy.ops.object.mode_set(mode="EDIT"); bpy.ops.mesh.select_all(action="SELECT")
bpy.ops.mesh.remove_doubles(threshold=0.001)
bpy.ops.uv.cube_project(cube_size=4.0, correct_aspect=False, scale_to_bounds=False)
bpy.ops.object.mode_set(mode="OBJECT")
print("ARC faces", len(arc.data.polygons))


def split_kinds(src, prefix):
    """One object per surface kind (the game gives each its own material)."""
    out = []
    for i, k in enumerate(KINDS):
        c = src.copy(); c.data = src.data.copy(); c.name = prefix + "_" + k; c.data.name = c.name
        bpy.context.scene.collection.objects.link(c)
        bm = bmesh.new(); bm.from_mesh(c.data)
        bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.material_index != i], context="FACES")
        bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context="VERTS")
        bm.to_mesh(c.data); bm.free()
        c.data.materials.clear()
        if len(c.data.polygons) == 0: bpy.data.objects.remove(c); continue
        out.append(c)
    return out


def lod(ratio, name):
    c = arc.copy(); c.data = arc.data.copy(); c.name = name; bpy.context.scene.collection.objects.link(c)
    if ratio < 0.999:
        m = c.modifiers.new("P", "DECIMATE"); m.decimate_type = "DISSOLVE"; m.angle_limit = math.radians(2.0); m.use_dissolve_boundaries = False
        only(c); bpy.ops.object.modifier_apply(modifier="P")
        m = c.modifiers.new("D", "DECIMATE"); m.ratio = ratio; m.use_collapse_triangulate = True
        only(c); bpy.ops.object.modifier_apply(modifier="D")
    print("LOD", name, len(c.data.polygons))
    parts = split_kinds(c, name); bpy.data.objects.remove(c)
    return parts


allparts = lod(1.0, "Arc_LOD0") + lod(0.3, "Arc_LOD1") + lod(0.08, "Arc_LOD2")
bpy.data.objects.remove(arc)
export(allparts, "Arcology")

# ---------------------------------------------------------------- textures for it (made here, 512 px, tiling 4 m)
def save_png(name, px, srgb=True):
    h, w = px.shape[:2]
    img = bpy.data.images.new(name, w, h, alpha=True, float_buffer=False)
    img.colorspace_settings.name = "sRGB" if srgb else "Non-Color"
    img.pixels = px.astype(np.float32).ravel()
    img.filepath_raw = os.path.join(OUT, name + ".png"); img.file_format = "PNG"; img.save()
    print("TEX", name)


N = 512; yy, xx = np.mgrid[0:N, 0:N] / N
rng = np.random.default_rng(5)
# glass: 4 m tile = 2 floors x 3 bays; mullions light grey metal, panes blue-grey with a few lit / blind panes
col = np.zeros((N, N, 4)); ms = np.zeros((N, N, 4))
bay = (xx * 3) % 1.0; flr = (yy * 2) % 1.0
mull = (bay < 0.04) | (bay > 0.96) | (flr < 0.07) | (flr > 0.97)
cell = (np.floor(xx * 3) + np.floor(yy * 2) * 3).astype(int)
tone = rng.uniform(0.85, 1.15, 6)[cell]
pane = np.stack([0.10 * tone, 0.14 * tone, 0.18 * tone], -1)
col[..., :3] = np.where(mull[..., None], np.array([0.62, 0.64, 0.66]), pane); col[..., 3] = 1
ms[..., 0] = np.where(mull, 0.8, 0.35); ms[..., 1] = 1.0; ms[..., 3] = np.where(mull, 0.55, 0.92)
save_png("Arcology_Glass_Color", col); save_png("Arcology_Glass_MS", ms, False)
# night: most panes lit from inside, warm, unevenly (blinds half down, a few dark)
em = np.zeros((N, N, 4)); em[..., 3] = 1
lit = rng.uniform(0, 1, 6)[cell]; lit = np.where(lit < 0.2, 0.05, lit)
blind = flr > (0.35 + 0.5 * rng.uniform(0, 1, 6)[cell])
k = np.where(mull, 0.0, lit * np.where(blind, 0.35, 1.0))
em[..., 0] = k * 1.0; em[..., 1] = k * 0.82; em[..., 2] = k * 0.6
save_png("Arcology_Glass_Emit", em)
# concrete: light warm grey, soft noise and faint panel joints
def noise(scale, seed):
    r = np.random.default_rng(seed); g = r.random((scale + 1, scale + 1))
    xi = xx * scale; yi = yy * scale; x0 = np.floor(xi).astype(int); y0 = np.floor(yi).astype(int); fx = xi - x0; fy = yi - y0
    fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy)
    g[:, -1] = g[:, 0]; g[-1, :] = g[0, :]
    return (g[y0, x0] * (1 - fx) * (1 - fy) + g[y0, x0 + 1] * fx * (1 - fy) + g[y0 + 1, x0] * (1 - fx) * fy + g[y0 + 1, x0 + 1] * fx * fy)
n = 0.5 * noise(8, 1) + 0.3 * noise(32, 2) + 0.2 * noise(128, 3)
joint = ((xx * 2) % 1.0 < 0.008) | ((yy * 2) % 1.0 < 0.008)
v = 0.70 + 0.12 * (n - 0.5) - joint * 0.12
col = np.zeros((N, N, 4)); col[..., 0] = v; col[..., 1] = v * 0.985; col[..., 2] = v * 0.95; col[..., 3] = 1
save_png("Arcology_Concrete_Color", col)
# roof gardens: grass, shrubs and soil in patches
g = 0.5 * noise(16, 4) + 0.5 * noise(64, 5)
col = np.zeros((N, N, 4))
col[..., 0] = 0.10 + 0.10 * g; col[..., 1] = 0.22 + 0.18 * g; col[..., 2] = 0.06 + 0.05 * g; col[..., 3] = 1
soil = noise(6, 6) > 0.72
col[..., :3] = np.where(soil[..., None], np.array([0.24, 0.19, 0.13]), col[..., :3])
save_png("Arcology_Green_Color", col)
# plaza paving: big light stone slabs (1 m)
p = 0.5 * noise(16, 7) + 0.5 * noise(64, 8)
slab = ((xx * 4) % 1.0 < 0.015) | ((yy * 4) % 1.0 < 0.015)
cellv = rng.uniform(0.92, 1.06, 16)[(np.floor(xx * 4) + np.floor(yy * 4) * 4).astype(int)]
v = (0.62 + 0.08 * (p - 0.5)) * cellv - slab * 0.18
col = np.zeros((N, N, 4)); col[..., 0] = v; col[..., 1] = v * 0.98; col[..., 2] = v * 0.94; col[..., 3] = 1
save_png("Arcology_Paving_Color", col)

if RENDER:
    sc = bpy.context.scene; sc.render.engine = "BLENDER_EEVEE"; sc.render.resolution_x = 1200; sc.render.resolution_y = 900
    w = bpy.data.worlds.new("W"); sc.world = w; w.use_nodes = True; w.node_tree.nodes["Background"].inputs["Strength"].default_value = 0.9
    pal = {"Glass": (0.12, 0.2, 0.3), "Concrete": (0.8, 0.78, 0.74), "Green": (0.2, 0.45, 0.1), "Paving": (0.6, 0.58, 0.55), "Metal": (0.9, 0.5, 0.1), "Bark": (0.3, 0.2, 0.12)}
    for o in allparts:
        if not o.name.startswith("Arc_LOD0"): o.hide_render = True; continue
        k = o.name.split("_")[-1]; m = bpy.data.materials.new("p" + k); m.diffuse_color = (*pal[k], 1)
        m.use_nodes = True; m.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (*pal[k], 1)
        o.data.materials.append(m)

    cam = bpy.data.objects.new("C", bpy.data.cameras.new("C")); sc.collection.objects.link(cam); sc.camera = cam; cam.data.lens = 30
    tgt = Vector((0, 0, 24)); cam.location = Vector((55, -70, 30)); cam.rotation_euler = (tgt - cam.location).to_track_quat("-Z", "Y").to_euler()
    L = bpy.data.objects.new("L", bpy.data.lights.new("L", "SUN")); sc.collection.objects.link(L); L.rotation_euler = (0.9, 0.3, 0.7); L.data.energy = 3.5
    sc.render.filepath = os.path.join(PREV, "arcology_kinds.png"); bpy.ops.render.render(write_still=True)
print("DONE")
