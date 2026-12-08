# Wanderer (2303): the crew's ship, after the owner's concept picture - a tall silver bullet-shaped lander with a
# cockpit near the nose, a side ladder up to the hatch and four massive hydraulic landing legs.  Blender 5.3, headless:
#   blender -b -P ship2303.py -- [render]
# Units: metres, Z up, feet on z = 0, total height 25.6 m (same as the old Explorer-01 so the game's colliders fit).
# Front (ladder, hatch, cockpit) = -Y in Blender = +Z in Unity.
# Export: out/WandererShip.fbx with objects "Hull" and "Leg0".."Leg3" (each leg's origin at its hip, so the game can
# fold it), materials Ship_*; textures ../Assets/Wanderer/Models/Ship/ship_metal_{albedo,normal}.png (4 m tile).
import bpy, bmesh, math, os, sys
import numpy as np
from mathutils import Vector, Matrix, Quaternion

ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
RENDER = "render" in ARGS
HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "out"); os.makedirs(OUT, exist_ok=True)
TEXDIR = os.path.normpath(os.path.join(HERE, "..", "Assets", "Wanderer", "Models", "Ship")); os.makedirs(TEXDIR, exist_ok=True)

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
col = scene.collection
rng = np.random.default_rng(2303)

# ------------------------------------------------------------------ the metal panel texture (numpy, 4 m x 4 m tile)
N = 2048
PX = N / 4.0                                   # pixels per metre

def blur(a, r):
    k = np.ones(2 * r + 1) / (2 * r + 1)
    for ax in (0, 1):
        a = np.apply_along_axis(lambda m: np.convolve(np.concatenate([m[-r:], m, m[:r]]), k, "valid"), ax, a)
    return a

def value_noise(cells, seed):
    g = np.random.default_rng(seed).random((cells, cells))
    x = np.linspace(0, cells, N, endpoint=False)
    i = x.astype(int); f = x - i; f = f * f * (3 - 2 * f)
    i1 = (i + 1) % cells
    a = g[np.ix_(i, i)]; b = g[np.ix_(i, i1)]; c = g[np.ix_(i1, i)]; d = g[np.ix_(i1, i1)]
    fx = f[None, :]; fy = f[:, None]
    return (a * (1 - fx) + b * fx) * (1 - fy) + (c * (1 - fx) + d * fx) * fy

def fbm(seed, base=4, octaves=6):
    s = np.zeros((N, N)); amp = 1.0; tot = 0
    for o in range(octaves):
        s += value_noise(base * 2 ** o, seed + o) * amp; tot += amp; amp *= 0.5
    return s / tot

yy, xx = np.mgrid[0:N, 0:N] / PX              # metres
height = np.zeros((N, N))
# panels: 1.0 m wide, 2.0 m tall, staggered every other column; seams are 1 cm grooves
col_i = np.floor(xx / 1.0)
yoff = (col_i % 2) * 1.0
px_ = xx % 1.0; py_ = (yy + yoff) % 2.0
seam = np.minimum(np.minimum(px_, 1.0 - px_), np.minimum(py_, 2.0 - py_))
groove = np.clip(1.0 - seam / 0.012, 0, 1)
height -= groove * 1.0
# rivet rows 4 cm inside every seam, every 10 cm
def rivets(d_edge, along, spacing=0.10, rad=0.0085):
    a = (along % spacing) - spacing / 2
    r = np.sqrt(a * a + (d_edge - 0.04) ** 2)
    return np.clip(1.0 - r / rad, 0, 1) ** 0.6
height += 0.55 * np.maximum.reduce([rivets(px_, py_), rivets(1.0 - px_, py_), rivets(py_, px_), rivets(2.0 - py_, px_)])
# some panels sit a little proud, some have an access hatch outline
rid = (col_i * 7 + np.floor((yy + yoff) / 2.0) * 13) % 5
height += np.where(rid == 1, 0.25, 0.0) * (seam > 0.012)
hatch = (rid == 3) & (np.abs(px_ - 0.5) < 0.28) & (np.abs(py_ - 1.0) < 0.45)
hatch_edge = (rid == 3) & (np.abs(np.maximum(np.abs(px_ - 0.5) / 0.28, np.abs(py_ - 1.0) / 0.45) - 1.0) < 0.02)
height -= hatch_edge * 0.6

grime = fbm(11, 3)
blot = fbm(23, 6)
streak = blur(np.random.default_rng(5).random((N, N)) * (value_noise(64, 7) > 0.6), 1)
streak = np.clip(np.apply_along_axis(lambda m: np.convolve(m, np.ones(180) / 180, "same"), 0, streak) * 6, 0, 1)   # rain streaks run down
base = 0.58 + 0.035 * (blot - 0.5) + 0.05 * (rid == 2) - 0.03 * (rid == 4)
alb = base - 0.10 * np.clip(grime - 0.55, 0, 1) * 3 - 0.05 * streak - 0.25 * groove - 0.06 * hatch_edge
alb = np.clip(alb, 0.05, 1.0)
rgb = np.stack([alb * 0.985, alb * 0.99, alb * 1.0], -1)
# a faint warm tint in the grime, cool in the clean metal
rgb[..., 0] += 0.02 * grime; rgb[..., 2] -= 0.015 * grime

def save_png(path, arr, srgb):
    h, w = arr.shape[:2]
    img = bpy.data.images.new(os.path.basename(path), w, h, alpha=True)
    img.colorspace_settings.name = "sRGB" if srgb else "Non-Color"
    a = np.concatenate([arr, np.ones((h, w, 1))], -1) if arr.shape[2] == 3 else arr
    img.pixels.foreach_set(np.ascontiguousarray(a[::-1].astype(np.float32)).ravel())
    img.filepath_raw = path; img.file_format = "PNG"; img.save()
    return img

h2 = blur(height, 1)
gy, gx = np.gradient(h2)
k = 2.2
nrm = np.stack([-gx * k, gy * k, np.ones_like(gx)], -1)
nrm /= np.linalg.norm(nrm, axis=-1, keepdims=True)
ALB_PATH = os.path.join(TEXDIR, "ship_metal_albedo.png"); NRM_PATH = os.path.join(TEXDIR, "ship_metal_normal.png")
img_alb = save_png(ALB_PATH, np.clip(rgb, 0, 1), True)
img_nrm = save_png(NRM_PATH, nrm * 0.5 + 0.5, False)
print("TEXTURES saved")

# ------------------------------------------------------------------ materials
def mat(name, base, rough=0.5, metal=0.0, emit=None, textured=False):
    m = bpy.data.materials.new(name); m.use_nodes = True
    nt = m.node_tree; b = nt.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = (*base, 1)
    b.inputs["Roughness"].default_value = rough
    b.inputs["Metallic"].default_value = metal
    if emit: b.inputs["Emission Color"].default_value = (*emit, 1); b.inputs["Emission Strength"].default_value = 4.0
    if textured:
        t = nt.nodes.new("ShaderNodeTexImage"); t.image = img_alb
        nt.links.new(t.outputs["Color"], b.inputs["Base Color"])
        tn = nt.nodes.new("ShaderNodeTexImage"); tn.image = img_nrm
        nm = nt.nodes.new("ShaderNodeNormalMap"); nm.inputs["Strength"].default_value = 1.0
        nt.links.new(tn.outputs["Color"], nm.inputs["Color"]); nt.links.new(nm.outputs["Normal"], b.inputs["Normal"])
    return m

HULL = mat("Ship_Hull", (0.6, 0.6, 0.62), 0.42, 0.85, textured=True)     # weathered aluminium panels
DARK = mat("Ship_DarkMetal", (0.16, 0.16, 0.17), 0.5, 0.9)
GREY = mat("Ship_Steel", (0.42, 0.42, 0.44), 0.38, 1.0)                  # leg castings, frames
CHROME = mat("Ship_Chrome", (0.9, 0.9, 0.92), 0.08, 1.0)                 # hydraulic rods
RUBBER = mat("Ship_Rubber", (0.04, 0.04, 0.045), 0.8)
NOZZLE = mat("Ship_Nozzle", (0.22, 0.2, 0.19), 0.38, 1.0)
GLOW = mat("Ship_Glow", (1.0, 0.55, 0.2), 0.5, emit=(1.0, 0.45, 0.15))
WINDOW = mat("Ship_Window", (0.02, 0.03, 0.04), 0.05, emit=(0.25, 0.16, 0.08))
BLUE = mat("Ship_Blue", (0.05, 0.16, 0.5), 0.4)
WHITE = mat("Ship_White", (0.85, 0.85, 0.85), 0.5)
STRIPE = mat("Ship_Stripe", (0.75, 0.32, 0.08), 0.5)
LIGHTR = mat("Ship_NavRed", (1, 0.05, 0.03), 0.4, emit=(1, 0.05, 0.03))
LIGHTG = mat("Ship_NavGreen", (0.05, 1, 0.2), 0.4, emit=(0.05, 1, 0.2))

def link(ob): col.objects.link(ob); return ob
def setmat(ob, m): ob.data.materials.clear(); ob.data.materials.append(m); return ob
def smooth(ob, angle=35):
    for p in ob.data.polygons: p.use_smooth = True
    try: ob.data.set_sharp_from_angle(angle=math.radians(angle))
    except Exception: pass
    return ob
def bevel(ob, w, seg=2):
    b = ob.modifiers.new("Bev", "BEVEL"); b.width = w; b.segments = seg; b.limit_method = "ANGLE"
    return ob

def box(name, size, loc, m, rot=None, bev=0.04, quat=None):
    bpy.ops.mesh.primitive_cube_add(size=1, location=loc); o = bpy.context.active_object; o.name = name
    o.scale = size; bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    if quat is not None: o.rotation_mode = "QUATERNION"; o.rotation_quaternion = quat
    elif rot is not None: o.rotation_euler = rot
    if bev: bevel(o, bev)
    return smooth(setmat(o, m), 50)

def cyl(name, r, depth, loc, m, quat=None, verts=32, bev=0.0):
    bpy.ops.mesh.primitive_cylinder_add(vertices=verts, radius=r, depth=depth, location=loc); o = bpy.context.active_object; o.name = name
    if quat is not None: o.rotation_mode = "QUATERNION"; o.rotation_quaternion = quat
    if bev: bevel(o, bev)
    return smooth(setmat(o, m), 40)

def strut(name, a, b, r, m, verts=20, square=False, w=None):
    a, b = Vector(a), Vector(b); v = b - a
    q = Vector((0, 0, 1)).rotation_difference(v.normalized())
    if square: return box(name, (w or r * 2, r * 2, v.length), (a + b) / 2, m, quat=q, bev=min(r, w or r) * 0.25)
    return cyl(name, r, v.length, (a + b) / 2, m, quat=q, verts=verts)

def sphere(name, r, loc, m):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=24, ring_count=12, radius=r, location=loc); o = bpy.context.active_object; o.name = name
    return smooth(setmat(o, m), 80)

# ------------------------------------------------------------------ hull: lathe profile
SEG = 96
R = 2.95                    # body radius
Z_BODY0, Z_BODY1, Z_TIP = 6.6, 18.6, 25.6

def radius_at(z):
    if z < 1.9: return 0.0
    if z < 2.4: return 2.75 + (z - 1.9) / 0.5 * 0.3
    if z < 6.2: return 3.05
    if z < 6.6: return 3.17
    if z <= Z_BODY1: return R
    t = (z - Z_BODY1) / (Z_TIP - Z_BODY1)
    return R * math.sqrt(max(0.0, 1 - t ** 2.1))

def lathe(name, prof, seg, m):
    me = bpy.data.meshes.new(name); bm = bmesh.new()
    rings = []
    for (r, z) in prof:
        rings.append([bm.verts.new((r * math.cos(2 * math.pi * i / seg), r * math.sin(2 * math.pi * i / seg), z)) for i in range(seg)])
    for a, b in zip(rings, rings[1:]):
        for i in range(seg):
            j = (i + 1) % seg
            bm.faces.new((a[i], a[j], b[j], b[i]))
    bm.to_mesh(me); bm.free()
    ob = link(bpy.data.objects.new(name, me))
    return smooth(setmat(ob, m), 30)

prof = [(1.94, 1.9), (2.75, 1.9), (3.05, 2.4)]        # open in the middle: the engine bay (doors close it)
z = 2.4
while z < 6.2 - 1e-3:                          # engine bay rings
    z2 = min(6.2, z + 1.25); prof += [(3.05, z2 - 0.05), (3.0, z2 - 0.025), (3.05, z2)]; z = z2
prof += [(3.17, 6.2), (3.17, 6.6), (R, 6.6)]
z = 6.6
while z < Z_BODY1 - 1e-3:                      # 2 m hull barrels with a weld collar between them
    z2 = min(Z_BODY1, z + 2.0); prof += [(R, z2 - 0.07), (R + 0.03, z2 - 0.05), (R + 0.03, z2 - 0.02), (R, z2)]; z = z2
for k in range(1, 48):
    zz = Z_BODY1 + (Z_TIP - Z_BODY1) * k / 48
    prof.append((max(0.02, radius_at(zz)), zz))
hull = lathe("HullShell", prof, SEG, HULL)
lathe("BayLiner", [(2.72, 4.45), (2.72, 1.9)], SEG, DARK)             # the inside of the engine bay, facing in
lathe("BayCeiling", [(0.01, 4.45), (2.72, 4.45)], SEG, DARK)

def hull_frame(ang, z, out=0.0):
    """Position and rotation on the hull at angle 'ang' (radians, 0 = -Y front) and height z, 'out' metres off it."""
    d = Vector((math.sin(ang), -math.cos(ang), 0))
    dz = 0.02; slope = (radius_at(z + dz) - radius_at(z - dz)) / (2 * dz)
    n = (d - Vector((0, 0, slope))).normalized()
    p = d * radius_at(z) + Vector((0, 0, z)) + n * out
    # local frame: +Y = outward normal, +Z = up along the surface, +X = across
    up = Vector((0, 0, 1)) - n * n.z; up.normalize(); x = n.cross(up)
    m = Matrix((x, n, up)).transposed()
    return p, m.to_quaternion()

def on_hull(name, ang, z, size, m, out=0.0, bev=0.03):
    p, q = hull_frame(ang, z, out + size[1] / 2)
    return box(name, size, p, m, quat=q, bev=bev)

# raised panels and access plates round the body
for k in range(22):
    a = rng.uniform(0, 2 * math.pi); zz = rng.uniform(7.2, 18.0)
    if abs(math.atan2(math.sin(a), math.cos(a))) < 0.5 and zz > 15: continue        # keep the hatch area clear
    if zz < 13.2 and min(abs(math.atan2(math.sin(a - q), math.cos(a - q))) for q in (math.pi / 4, 3 * math.pi / 4, 5 * math.pi / 4, 7 * math.pi / 4)) < 0.3: continue   # leg doors
    on_hull("Plate", a, zz, (rng.uniform(0.5, 1.3), 0.035, rng.uniform(0.4, 1.4)), HULL, bev=0.012)
for k in range(8):                                                                     # vertical stringer strips
    a = math.pi / 8 + k * math.pi / 4
    p, q = hull_frame(a, 12.6, 0.02)
    box("Stringer", (0.12, 0.04, 11.6), p, GREY, quat=q, bev=0.015)

# ------------------------------------------------------------------ cockpit: two big windows, two small ones, a frame
WIN_BIG = (0.40, 21.5, 1.4, 1.15)          # angle, height, width, height of the two big cockpit windows
WIN_SIDE = (1.30, 21.25, 0.42, 0.55)
for s in (-1, 1):
    a, zw, ww, hw = WIN_BIG
    on_hull("CockpitFrame", s * a, zw, (ww + 0.2, 0.12, hw + 0.2), DARK, bev=0.09)
    on_hull("Cockpit", s * a, zw, (ww, 0.08, hw), WINDOW, out=0.07, bev=0.07)
    on_hull("LowerFrame", s * 0.30, 20.15, (0.6, 0.1, 0.45), DARK, bev=0.05)
    on_hull("LowerWindow", s * 0.30, 20.15, (0.46, 0.07, 0.32), WINDOW, out=0.06, bev=0.04)
    a, zw, ww, hw = WIN_SIDE
    on_hull("SidePort", s * a, zw, (ww + 0.14, 0.1, hw + 0.14), DARK, bev=0.05)
    on_hull("SidePortGlass", s * a, zw, (ww, 0.07, hw), WINDOW, out=0.05, bev=0.04)
on_hull("CheekL", -0.76, 21.3, (0.12, 0.12, 1.7), GREY, bev=0.03)
on_hull("CheekR", 0.76, 21.3, (0.12, 0.12, 1.7), GREY, bev=0.03)
on_hull("SensorBay", 0.0, 23.6, (0.7, 0.08, 0.5), DARK, bev=0.05)
cyl("Antenna", 0.05, 0.8, (0, 0, Z_TIP + 0.35), GREY, verts=10)
sphere("AntennaTip", 0.09, (0, 0, Z_TIP + 0.78), LIGHTR)

# ------------------------------------------------------------------ hatch + side ladder (front)
HATCH_Z, HATCH_W, HATCH_H = 17.68, 1.22, 2.08          # the door: 16.64 .. 18.72, the crew deck floor is at 16.6
hframe = on_hull("HatchFrame", 0.0, HATCH_Z, (HATCH_W + 0.26, 0.12, HATCH_H + 0.24), GREY, bev=0.1)
# a real airtight hatch (owner, round 9): the outer skin is bigger than the opening and closes onto a rubber seal
# on the frame; a thick plug fills the hole (no light round it); latch dogs on the inside; a locking wheel inside
# and out (separate objects: the game turns them). The game pushes it out on its arms, then swings it open.
hatch_parts = [on_hull("HatchDoor", 0.0, HATCH_Z, (HATCH_W + 0.2, 0.1, HATCH_H + 0.2), HULL, out=0.12, bev=0.06),
               on_hull("HatchSeal", 0.0, HATCH_Z, (HATCH_W + 0.07, 0.03, HATCH_H + 0.07), RUBBER, out=0.1, bev=0.015),
               on_hull("HatchPlug", 0.0, HATCH_Z, (HATCH_W - 0.03, 0.34, HATCH_H - 0.03), GREY, out=-0.22, bev=0.03),
               on_hull("HatchInner", 0.0, HATCH_Z, (HATCH_W - 0.18, 0.03, HATCH_H - 0.18), DARK, out=-0.25, bev=0.015),
               on_hull("HatchRibV", 0.0, HATCH_Z, (0.08, 0.04, HATCH_H - 0.3), GREY, out=-0.29, bev=0.01),
               on_hull("HatchRibH", 0.0, HATCH_Z - 0.45, (HATCH_W - 0.3, 0.04, 0.08), GREY, out=-0.29, bev=0.01),
               on_hull("HatchRibH", 0.0, HATCH_Z + 0.45, (HATCH_W - 0.3, 0.04, 0.08), GREY, out=-0.29, bev=0.01),
               on_hull("HatchPortRim", 0.0, HATCH_Z + 0.62, (0.34, 0.06, 0.34), DARK, out=0.2, bev=0.08),
               on_hull("HatchPort", 0.0, HATCH_Z + 0.62, (0.24, 0.05, 0.24), WINDOW, out=0.22, bev=0.06)]
for (lx, lz) in ((-(HATCH_W / 2 - 0.06), 0.0), ((HATCH_W / 2 - 0.06), 0.0), (0.0, HATCH_H / 2 - 0.06), (0.0, -(HATCH_H / 2 - 0.06)), (-(HATCH_W / 2 - 0.06), 0.7), ((HATCH_W / 2 - 0.06), -0.7)):
    p_, q_ = hull_frame(0.0, HATCH_Z + lz, -0.27); x_ = q_.to_matrix() @ Vector((1, 0, 0))
    hatch_parts.append(box("HatchDog", (0.22 if lz == 0 or abs(lx) > 0.1 else 0.08, 0.05, 0.08 if lz == 0 or abs(lx) > 0.1 else 0.22), p_ + x_ * lx, CHROME, quat=q_, bev=0.01))
for zz in (HATCH_Z - 0.7, HATCH_Z + 0.7):                                  # heavy hinge arms on the left edge
    p_, q_ = hull_frame(0.0, zz, 0.12); x_ = q_.to_matrix() @ Vector((1, 0, 0))
    hatch_parts.append(box("HatchHinge", (0.16, 0.14, 0.26), p_ - x_ * (HATCH_W / 2 + 0.06), DARK, quat=q_, bev=0.02))
def hatch_wheel(out, r):
    p0, q0 = hull_frame(0.0, HATCH_Z - 0.05, out); mq = q0.to_matrix(); xa = mq @ Vector((1, 0, 0)); za = mq @ Vector((0, 0, 1))
    parts = []
    pts = [p0 + xa * math.cos(k * math.pi / 8) * r + za * math.sin(k * math.pi / 8) * r for k in range(17)]
    for k in range(16): parts.append(strut("HatchWheelRim", tuple(pts[k]), tuple(pts[k + 1]), 0.022, DARK, verts=8))
    for k in range(3):
        a_ = k * math.pi / 3; v_ = xa * math.cos(a_) * r + za * math.sin(a_) * r
        parts.append(strut("HatchWheelSpoke", tuple(p0 - v_), tuple(p0 + v_), 0.016, CHROME, verts=8))
    parts.append(cyl("HatchWheelHub", 0.05, 0.08, tuple(p0), CHROME, quat=Vector((0, 0, 1)).rotation_difference(mq @ Vector((0, 1, 0))), verts=16))
    return parts, p0.copy()
wheel_out_parts, wheel_out_c = hatch_wheel(0.29, 0.2)
wheel_in_parts, wheel_in_c = hatch_wheel(-0.38, 0.22)
on_hull("HatchLamp", 0.0, 19.0, (0.8, 0.06, 0.08), WINDOW, out=0.03, bev=0.02)
p_, q_ = hull_frame(0.0, HATCH_Z, 0.0)
hatch_cut = box("HatchCut", (HATCH_W, 1.4, HATCH_H), p_, DARK, quat=q_, bev=0.06)
for ob_ in (hull, hframe):
    bo = ob_.modifiers.new("Door", "BOOLEAN"); bo.operation = "DIFFERENCE"; bo.object = hatch_cut
    try: bo.solver = "EXACT"; bo.use_hole_tolerant = True
    except Exception: pass
LAD_Y = -(R + 0.42)
for sx in (-0.33, 0.33):
    strut("LadderRail", (sx, LAD_Y, 0.55), (sx, LAD_Y, 16.55), 0.045, GREY, verts=10)
    for zz in np.arange(2.6, 16.6, 1.6):                                # brackets to the hull
        strut("LadderBracket", (sx, LAD_Y, zz), (sx, -radius_at(zz) * 0.99, zz), 0.03, GREY, verts=8)
zz = 0.9
while zz < 16.5:
    strut("Rung", (-0.33, LAD_Y, zz), (0.33, LAD_Y, zz), 0.03, GREY, verts=8); zz += 0.38
box("LadderFoot", (0.9, 0.35, 0.1), (0, LAD_Y, 0.55), DARK)

# emblem (own design: a blue disc with a white ring and a small star) and a hull stripe
p, q = hull_frame(-0.55, 13.0, 0.02)
zy = q @ Vector((0, 0, 1)).rotation_difference(Vector((0, 1, 0)))      # disc axis along the hull normal
cyl("EmblemRing", 0.48, 0.03, p, WHITE, quat=zy, verts=40)
p2, _ = hull_frame(-0.55, 13.0, 0.04)
cyl("Emblem", 0.42, 0.03, p2, BLUE, quat=zy, verts=40)
p3, _ = hull_frame(-0.55, 13.0, 0.06)
cyl("EmblemStar", 0.12, 0.02, p3, WHITE, quat=zy, verts=5)
for zz in (8.0, 8.35):
    cyl("Stripe", R + 0.008, 0.12, (0, 0, zz), STRIPE, verts=SEG)

# ------------------------------------------------------------------ engine section: base plate, 5 bells, service boxes
engine_before = set(col.objects)
cyl("EnginePlate", 2.55, 0.16, (0, 0, 2.0), DARK, verts=SEG)          # the engines ride on this plate up into the bay
cyl("EngineColumn", 2.45, 2.4, (0, 0, 3.25), DARK, verts=48)
for k in range(8):
    a = k * math.pi / 4
    strut("EngineRib", (2.42 * math.cos(a), 2.42 * math.sin(a), 2.1), (2.42 * math.cos(a), 2.42 * math.sin(a), 4.3), 0.06, GREY, verts=8)

def bell(name, x, y, r_exit, length, z_top):
    prof = []
    for k in range(13):
        t = k / 12
        prof.append((0.34 * r_exit + 0.66 * r_exit * t ** 1.6, z_top - t * length))
    me = bpy.data.meshes.new(name); bm = bmesh.new(); seg = 40
    rings = [[bm.verts.new((r * math.cos(2 * math.pi * i / seg), r * math.sin(2 * math.pi * i / seg), z)) for i in range(seg)] for r, z in prof]
    inner = [[bm.verts.new((v.co.x * 0.94, v.co.y * 0.94, v.co.z)) for v in ring] for ring in rings]
    for A in (rings, inner):
        for a_, b_ in zip(A, A[1:]):
            for i in range(seg):
                j = (i + 1) % seg
                f = bm.faces.new((a_[i], a_[j], b_[j], b_[i]) if A is rings else (b_[i], b_[j], a_[j], a_[i]))
                f.material_index = 0 if A is rings else 1
    for i in range(seg):
        j = (i + 1) % seg; bm.faces.new((rings[-1][i], rings[-1][j], inner[-1][j], inner[-1][i]))
    bm.to_mesh(me); bm.free()
    ob = link(bpy.data.objects.new(name, me)); setmat(ob, NOZZLE); ob.data.materials.append(GLOW)
    ob.location = (x, y, 0)
    cyl(name + "Head", r_exit * 0.45, 0.4, (x, y, z_top + 0.15), DARK, verts=24)
    return smooth(ob, 60)

bell("MainBell", 0, 0, 0.95, 1.15, 1.8)
for sx in (-1, 1):
    for sy in (-1, 1):
        bell("Bell", sx * 1.35, sy * 1.35, 0.6, 0.85, 1.8)
engine_parts = [o for o in col.objects if o not in engine_before and o.type == "MESH"]
# four bay doors (triangles to the sides of the square in the bay rim), hinged on the outer edge
door_parts = []
c = 1.944
corners = [(c, c), (-c, c), (-c, -c), (c, -c)]
for k in range(4):
    a_, b_ = corners[k], corners[(k + 1) % 4]
    pts = [(0.0, 0.0), a_, b_]
    cen = (sum(p[0] for p in pts) / 3, sum(p[1] for p in pts) / 3)
    pts = [(cen[0] + (p[0] - cen[0]) * 0.985, cen[1] + (p[1] - cen[1]) * 0.985) for p in pts]
    me = bpy.data.meshes.new("Door%d" % k); bm = bmesh.new()
    lo = [bm.verts.new((x, y, 1.80)) for x, y in pts]; hi = [bm.verts.new((x, y, 1.885)) for x, y in pts]
    bm.faces.new(lo[::-1]); bm.faces.new(hi)
    for i in range(3):
        j = (i + 1) % 3; bm.faces.new((lo[i], lo[j], hi[j], hi[i]))
    bm.to_mesh(me); bm.free()
    d = link(bpy.data.objects.new("Door%d" % k, me)); setmat(d, HULL)
    door_parts.append((d, Vector(((a_[0] + b_[0]) / 2, (a_[1] + b_[1]) / 2, 1.84))))
for k in range(4):                                                     # service boxes between the leg roots
    a = k * math.pi / 2
    on_hull("ServiceBox", a, 4.0, (1.2, 0.35, 1.6), GREY, bev=0.06)
    on_hull("Vent", a, 4.0, (0.8, 0.08, 0.9), DARK, out=0.35, bev=0.03)
    on_hull("PipeL", a - 0.28, 4.3, (0.1, 0.12, 3.0), DARK, bev=0.03)
for s, m in ((1, LIGHTG), (-1, LIGHTR)):
    sphere("NavLight", 0.1, (s * (R + 0.06), 0, 15.0), m)

hull_parts = [o for o in col.objects if o.type == "MESH" and o not in engine_parts and o not in [d for d, _ in door_parts] and o not in hatch_parts and o not in wheel_out_parts and o not in wheel_in_parts and o is not hatch_cut]

# ------------------------------------------------------------------ four telescopic landing legs (separate objects)
# Each leg is one long, heavy strut hinged at a hip inside the hull. To stow it the game swings it in until it hangs
# straight down, then slides it up into the hull; two curved doors on the hull (LegDoor<i>a / b) open for it.
LEG_HIP_R, LEG_HIP_Z, LEG_FOOT_R = 2.2, 10.0, 7.4
DOOR_Z0, DOOR_Z1, DOOR_HALF = 3.0, 12.6, 0.2            # the slot in the hull: heights and half its width (radians)
legs = []; leg_doors = []
for i in range(4):
    a = math.pi / 4 + i * math.pi / 2
    d = Vector((math.cos(a), math.sin(a), 0)); t = Vector((-d.y, d.x, 0))
    hip = d * LEG_HIP_R + Vector((0, 0, LEG_HIP_Z))
    foot = d * LEG_FOOT_R
    ankle = foot + Vector((0, 0, 0.75))
    axis = (ankle - hip).normalized()
    before = set(col.objects)
    cyl("HipHinge", 0.5, 1.2, hip, GREY, quat=Vector((0, 0, 1)).rotation_difference(t), verts=28)
    upper_end = hip + axis * ((ankle - hip).length * 0.56)
    strut("MainCylinder", hip, upper_end, 0.38, GREY, verts=28)                         # the outer cylinder
    for k2 in range(3):                                                                  # reinforcing bands
        pb = hip.lerp(upper_end, 0.35 + k2 * 0.25)
        strut("Band", pb, pb + axis * 0.16, 0.43, DARK, verts=28)
    for s_ in (-1, 1):                                                                   # twin side rails
        off = t * s_ * 0.36
        strut("Rail", hip + off + axis * 0.6, upper_end + off - axis * 0.2, 0.07, DARK, verts=10)
    strut("Gland", upper_end - axis * 0.12, upper_end + axis * 0.1, 0.44, DARK, verts=28)
    strut("Piston", upper_end, ankle, 0.26, CHROME, verts=24)                           # the chrome inner leg
    for k2 in range(6):
        p0 = upper_end.lerp(ankle, 0.05 + k2 * 0.05)
        strut("Boot", p0, p0 + axis * 0.06, 0.3, RUBBER, verts=24)
    sphere("Ankle", 0.36, ankle, GREY)
    cyl("FootPad", 0.7, 0.24, foot + Vector((0, 0, 0.12)), GREY, verts=40, bev=0.04)
    cyl("FootRubber", 0.74, 0.05, foot + Vector((0, 0, 0.025)), RUBBER, verts=40)
    me = bpy.data.meshes.new("FootCone"); bm = bmesh.new(); seg = 32
    r0 = [bm.verts.new((foot.x + 0.55 * math.cos(2 * math.pi * k / seg), foot.y + 0.55 * math.sin(2 * math.pi * k / seg), 0.24)) for k in range(seg)]
    r1 = [bm.verts.new((foot.x + 0.28 * math.cos(2 * math.pi * k / seg), foot.y + 0.28 * math.sin(2 * math.pi * k / seg), 0.6)) for k in range(seg)]
    for k in range(seg):
        j = (k + 1) % seg; bm.faces.new((r0[k], r0[j], r1[j], r1[k]))
    bm.to_mesh(me); bm.free(); fc = link(bpy.data.objects.new("FootCone", me)); smooth(setmat(fc, DARK), 50)
    for k2 in range(6):
        aa = 2 * math.pi * k2 / 6; dd = Vector((math.cos(aa), math.sin(aa), 0))
        box("PadRib", (0.05, 0.3, 0.22), foot + dd * 0.45 + Vector((0, 0, 0.33)), GREY, rot=(0, 0, aa + math.pi / 2), bev=0.01)
    legs.append(([o for o in col.objects if o not in before], hip))
    # the slot: a dark recess on the hull, and two curved doors over it that follow the hull's profile
    zs = [DOOR_Z0 + (DOOR_Z1 - DOOR_Z0) * k / 24 for k in range(25)]
    def panel(name, a0, a1, off, m):
        me = bpy.data.meshes.new(name); bm = bmesh.new(); rows = []
        for zz in zs:
            rr_ = radius_at(zz) + off
            row = []
            for k in range(7):
                aa = a0 + (a1 - a0) * k / 6
                row.append(bm.verts.new((rr_ * math.cos(aa), rr_ * math.sin(aa), zz)))
            rows.append(row)
        for A, B in zip(rows, rows[1:]):
            for k in range(6): bm.faces.new((A[k], A[k + 1], B[k + 1], B[k]))
        bm.to_mesh(me); bm.free(); ob = link(bpy.data.objects.new(name, me)); smooth(setmat(ob, m), 30)
        so = ob.modifiers.new("Thick", "SOLIDIFY"); so.thickness = 0.04; so.offset = 1.0
        return ob
    slot = panel("LegSlot", a - DOOR_HALF, a + DOOR_HALF, 0.004, DARK)
    da = panel("LegDoorA", a - DOOR_HALF, a - 0.004, 0.02, HULL)
    db = panel("LegDoorB", a + 0.004, a + DOOR_HALF, 0.02, HULL)
    for dob, ea in ((da, a - DOOR_HALF), (db, a + DOOR_HALF)):                           # hinge on the outer edge
        hz = (DOOR_Z0 + DOOR_Z1) / 2
        leg_doors.append((dob, "LegDoor%d%s" % (i, "a" if dob is da else "b"), Vector(((R + 0.04) * math.cos(ea), (R + 0.04) * math.sin(ea), hz))))

# ------------------------------------------------------------------ the cabin: the crew deck inside the nose, seen in first person
# Five seats (pilot + co-pilot at the front windows, three crew at the back), a curved flight console with screens,
# an overhead switch panel, lockers, a floor hatch down to the airlock, light strips.  The inner wall has real
# openings at the windows (the game hides the outer hull in the cockpit view, so you look out through them).
Z_F, Z_C = 20.0, 22.95
def ri(z): return radius_at(z) - 0.17
def dirv(a): return Vector((math.sin(a), -math.cos(a), 0.0))

CP = mat("Cab_Panel", (0.70, 0.71, 0.70), 0.55)
CT = mat("Cab_Trim", (0.10, 0.105, 0.115), 0.45, 0.6)
CF = mat("Cab_Floor", (0.15, 0.155, 0.16), 0.7, 0.3)
CS = mat("Cab_Seat", (0.07, 0.07, 0.078), 0.6)
CSC = mat("Cab_Screen", (0.02, 0.05, 0.08), 0.2, emit=(0.2, 0.6, 1.0))
CL = mat("Cab_Light", (0.6, 0.9, 1.0), 0.3, emit=(0.6, 0.9, 1.0))
CA = mat("Cab_Amber", (1.0, 0.55, 0.15), 0.3, emit=(1.0, 0.55, 0.15))
CG = mat("Cab_Glass", (0.6, 0.7, 0.75), 0.02)
CY = mat("Cab_Yellow", (0.85, 0.65, 0.08), 0.5)
CW = mat("Cab_White", (0.86, 0.87, 0.86), 0.35)
CH = mat("Cab_Holo", (0.3, 0.8, 1.0), 0.2, emit=(0.3, 0.8, 1.0))
CFB = mat("Cab_Fabric", (0.09, 0.095, 0.1), 0.9)
CPL = mat("Cab_Plant", (0.15, 0.45, 0.12), 0.6)
CWM = mat("Cab_Warm", (1.0, 0.85, 0.6), 0.3, emit=(1.0, 0.85, 0.6))
colparts = []
def col_box(size, loc, quat=None):
    o = box("ColPart", size, loc, CT, quat=quat, bev=0); colparts.append(o); return o
cab, scr, glass, cutters = [], [], [], []
def C(o): cab.append(o); return o

def sector(name, prof, a0, a1, m, steps=24):
    """Sweeps the closed (r, z) outline 'prof' round the ship's axis from angle a0 to a1 (0 = front)."""
    me = bpy.data.meshes.new(name); bm = bmesh.new(); rings = []
    for k in range(steps + 1):
        a = a0 + (a1 - a0) * k / steps; d = dirv(a)
        rings.append([bm.verts.new((r * d.x, r * d.y, z)) for (r, z) in prof])
    n = len(prof)
    for A, B in zip(rings, rings[1:]):
        for i in range(n):
            j = (i + 1) % n
            bm.faces.new((A[i], A[j], B[j], B[i]))
    bm.faces.new(rings[0][::-1]); bm.faces.new(rings[-1])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(me); bm.free(); ob = link(bpy.data.objects.new(name, me))
    return smooth(setmat(ob, m), 30)

def quad(name, c, ax, ay, w, h, m, q, flip=False):
    """A flat screen: centre c, 'ax' to the right, 'ay' up, UVs on quarter q of the screen atlas."""
    me = bpy.data.meshes.new(name); bm = bmesh.new()
    c, ax, ay = Vector(c), Vector(ax).normalized(), Vector(ay).normalized()
    vs = [bm.verts.new(c + ax * (sx * w / 2) + ay * (sy * h / 2)) for sx, sy in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
    f = bm.faces.new(vs)
    uv = bm.loops.layers.uv.new("UVMap")
    u0, v0 = (q % 2) * 0.5, (q // 2) * 0.5
    for l, (u, v) in zip(f.loops, ((0, 0), (1, 0), (1, 1), (0, 1))): l[uv].uv = (u0 + 0.01 + ((1 - u) if flip else u) * 0.48, v0 + 0.01 + v * 0.48)
    bm.to_mesh(me); bm.free(); ob = link(bpy.data.objects.new(name, me))
    scr.append(ob); return setmat(ob, m)

# the brow over the windows outside (part of the hull)
brow = sector("VisorBrow", [(radius_at(22.32) - 0.03, 22.24), (radius_at(22.32) + 0.12, 22.26), (radius_at(22.32) + 0.12, 22.38), (radius_at(22.32) - 0.03, 22.42)], -0.78, 0.78, GREY, 32)
hull_parts.append(brow)

# wall: an inward-facing shell with the window openings cut out
wall = lathe("CabWall", [(ri(z), z) for z in np.linspace(Z_F - 0.02, Z_C + 0.02, 26)], SEG, CP)
try: wall.data.flip_normals()
except Exception:
    bpy.context.view_layer.objects.active = wall; bpy.ops.object.mode_set(mode="EDIT"); bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.mesh.flip_normals(); bpy.ops.object.mode_set(mode="OBJECT")
so = wall.modifiers.new("Thick", "SOLIDIFY"); so.thickness = 0.06; so.offset = -1.0
wins = [(s * WIN_BIG[0], WIN_BIG[1], WIN_BIG[2], WIN_BIG[3]) for s in (-1, 1)] + [(s * WIN_SIDE[0], WIN_SIDE[1], WIN_SIDE[2], WIN_SIDE[3]) for s in (-1, 1)]
for (a, zw, ww, hw) in wins:
    p, q = hull_frame(a, zw, -0.14)
    cut = box("Cutter", (ww - 0.04, 1.0, hw - 0.04), p, CT, quat=q, bev=0.07); cutters.append(cut)
    bo = wall.modifiers.new("Hole", "BOOLEAN"); bo.operation = "DIFFERENCE"; bo.object = cut
    try: bo.solver = "EXACT"
    except Exception: pass
    # a dark frame round the opening, and a faint pane of glass in it
    for (fw, fh, fx, fz) in ((ww + 0.12, 0.07, 0, (hw + 0.05) / 2), (ww + 0.12, 0.07, 0, -(hw + 0.05) / 2), (0.07, hw, (ww + 0.05) / 2, 0), (0.07, hw, -(ww + 0.05) / 2, 0)):
        pp, qq = hull_frame(a, zw + fz, -0.205)
        x = (qq.to_matrix() @ Vector((1, 0, 0)))
        C(box("WinFrame", (fw, 0.06, fh), pp + x * fx, CT, quat=qq, bev=0.015))
    pg, qg = hull_frame(a, zw, -0.13)
    glass.append(box("Glass", (ww, 0.01, hw), pg, CG, quat=qg, bev=0))
C(wall)

# floor, hatch down to the airlock deck, ceiling, light rings
HOLE_C = (0.0, 0.6, 1.1, 1.3)                               # cockpit floor opening: centre x, y, size x, y (ladder on its back edge)
def hole_cut(cx, cy, sx, sy, z):
    c_ = box("HoleCut", (sx, sy, 1.0), (cx, cy, z), CT, bev=0.0); cutters.append(c_); return c_
def cut_with(ob, cutter):
    bo = ob.modifiers.new("Hole", "BOOLEAN"); bo.operation = "DIFFERENCE"; bo.object = cutter
    try: bo.solver = "EXACT"
    except Exception: pass
    return ob
hc_cock = hole_cut(HOLE_C[0], HOLE_C[1], HOLE_C[2], HOLE_C[3], Z_F)
C(cut_with(cyl("Floor", ri(Z_F) + 0.04, 0.1, (0, 0, Z_F - 0.05), CF, verts=SEG), hc_cock))
for k in range(-6, 7):                                       # deck plating strips
    C(cut_with(box("FloorStrip", (0.025, 2 * math.sqrt(max(0.01, ri(Z_F) ** 2 - (k * 0.4) ** 2)) - 0.1, 0.006), (k * 0.4, 0, Z_F + 0.003), CT, bev=0), hc_cock))
# yellow edge round the opening, rails on its two sides
for sx in (-1, 1):
    C(box("HoleEdge", (0.05, HOLE_C[3] + 0.1, 0.012), (HOLE_C[0] + sx * (HOLE_C[2] / 2 + 0.025), HOLE_C[1], Z_F + 0.006), CY, bev=0))
    for yy in (HOLE_C[1] - HOLE_C[3] / 2 + 0.05, HOLE_C[1] + HOLE_C[3] / 2 - 0.05):
        C(strut("RailPost", (sx * 0.62, yy, Z_F), (sx * 0.62, yy, Z_F + 1.0), 0.022, CHROME, verts=10))
    C(strut("Rail", (sx * 0.62, HOLE_C[1] - HOLE_C[3] / 2 + 0.05, Z_F + 1.0), (sx * 0.62, HOLE_C[1] + HOLE_C[3] / 2 - 0.05, Z_F + 1.0), 0.025, CHROME, verts=10))
C(box("HoleEdge", (HOLE_C[2] + 0.1, 0.05, 0.012), (HOLE_C[0], HOLE_C[1] - HOLE_C[3] / 2 - 0.025, Z_F + 0.006), CY, bev=0))
C(cyl("Ceiling", ri(Z_C) + 0.05, 0.08, (0, 0, Z_C + 0.04), CP, verts=SEG))
def ring(name, R_, r_, z, m):
    bpy.ops.mesh.primitive_torus_add(major_radius=R_, minor_radius=r_, major_segments=96, minor_segments=8, location=(0, 0, z))
    o = bpy.context.active_object; o.name = name; return C(smooth(setmat(o, m), 60))
ring("CeilingLight", 0.85, 0.03, Z_C - 0.03, CL)
C(cyl("CeilingDome", 0.55, 0.06, (0, 0, Z_C - 0.03), CT, verts=48))
ring("FloorGlow", ri(Z_F) - 0.05, 0.012, Z_F + 0.04, CL)
ring("UpperGlow", ri(22.6) - 0.03, 0.01, 22.6, CL)

# ribs between the openings
def near_window(a, pad):
    for (wa, zw, ww, hw) in wins:
        if abs(math.atan2(math.sin(a - wa), math.cos(a - wa))) < (ww / 2) / 2.7 + pad: return True
    return False
for k in range(16):
    a = math.pi / 16 + k * math.pi / 8
    if near_window(a, 0.08): continue
    C(strut("Rib", dirv(a) * (ri(Z_F) - 0.03) + Vector((0, 0, Z_F)), dirv(a) * (ri(Z_C) - 0.03) + Vector((0, 0, Z_C)), 0.035, CT, square=True, w=0.09))

# the flight console: a curved desk across the front with a lit edge and six screens
CON_A = 1.05
C(sector("Console", [(1.72, Z_F), (1.72, 20.6), (1.66, 20.66), (1.70, 20.74), (2.25, 20.97), (ri(21.0) + 0.02, 21.0), (ri(21.0) + 0.02, Z_F)], -CON_A, CON_A, CT, 40))
C(sector("ConsoleEdge", [(1.655, 20.655), (1.675, 20.655), (1.675, 20.672), (1.655, 20.672)], -CON_A, CON_A, CL, 40))
C(sector("Kickplate", [(1.70, Z_F + 0.12), (1.735, Z_F + 0.12), (1.735, Z_F + 0.16), (1.70, Z_F + 0.16)], -CON_A, CON_A, CA, 40))
slope = Vector((0.53, 0.24)).normalized()
for i, a in enumerate((-0.78, -0.46, -0.15, 0.15, 0.46, 0.78)):
    d = dirv(a); t = Vector((math.cos(a), math.sin(a), 0))
    ay = (d * slope.x + Vector((0, 0, 1)) * slope.y).normalized()
    nrm = (Vector((0, 0, 1)) * 0.53 - d * 0.24).normalized()
    c = d * 2.0 + Vector((0, 0, 20.872)) + nrm * 0.016
    C(box("ScreenBezel", (0.46, 0.012, 0.33), c - nrm * 0.008, CT, quat=Matrix((t, nrm, ay)).transposed().to_quaternion(), bev=0.006))
    quad("Screen", c, -t, ay, 0.40, 0.27, CSC, i % 4)
    # a row of keys between the screens and the edge
    for kx in (-0.12, -0.04, 0.04, 0.12):
        kp = d * 1.80 + Vector((0, 0, 20.79)) + (-t) * kx
        C(box("Key", (0.05, 0.035, 0.02), kp, CA if (i + int(kx * 100)) % 3 == 0 else CT, bev=0.004))
# the pilot's flight stick and throttle grow out of the console's front edge
for s in (-1, 1):
    a0 = s * 0.40
    C(sector("SideDesk", [(2.05, Z_F), (2.05, 20.72), (ri(20.8) + 0.02, 20.82), (ri(20.8) + 0.02, Z_F)], s * 1.12, s * 1.55, CT, 10))
    a = s * 1.33; d = dirv(a); t = Vector((math.cos(a), math.sin(a), 0))
    quad("Screen", d * 2.3 + Vector((0, 0, 20.79)), -t, (d * 0.25 + Vector((0, 0, 1))).normalized(), 0.32, 0.12, CSC, 3)

# centre pillar between the big windows: an upright display and a clock strip
d = dirv(0.0); t = Vector((1, 0, 0))
C(box("Pillar", (0.56, 0.18, 1.05), d * (ri(21.5) - 0.06) + Vector((0, 0, 21.5)), CT, bev=0.03))
quad("Screen", d * (ri(21.5) - 0.16) + Vector((0, 0, 21.48)), -t, Vector((0, -0.22, 1)).normalized(), 0.38, 0.52, CSC, 2)

# overhead switch panel, sloping down from the ceiling over the front seats
C(sector("Overhead", [(1.42, 22.6), (1.42, 22.68), (ri(22.92), 22.96), (ri(22.92), 22.86)], -0.85, 0.85, CT, 30))
for a in np.linspace(-0.7, 0.7, 9):
    for rr in (1.6, 1.8, 2.0):
        zz = 22.6 + (rr - 1.42) / (ri(22.92) - 1.42) * 0.26 - 0.015
        p = dirv(a) * rr + Vector((0, 0, zz))
        lit = int(a * 10 + rr * 10) % 4 == 0
        C(cyl("Switch", 0.018, 0.04, p, CA if lit else CL if int(a * 10) % 5 == 0 else CS, verts=8))

# seats: two at the windows, three for the crew at the back
def seat(ox, oy, yaw, stick=False):
    Rz = Matrix.Rotation(yaw, 3, "Z"); qz = Rz.to_quaternion(); o = Vector((ox, oy, 0))
    def P(x, y, z): return o + Rz @ Vector((x, y, z))
    def B(nm, size, loc, m, bev=0.03, tilt=0.0):
        return C(box(nm, size, P(*loc), m, quat=qz @ Quaternion((1, 0, 0), tilt), bev=bev))
    C(cyl("SeatPost", 0.11, 0.34, P(0, 0.08, Z_F + 0.17), CT, verts=16))
    B("SeatBase", (0.5, 0.5, 0.07), (0, 0.04, Z_F + 0.36), CT, 0.02)
    B("SeatPan", (0.56, 0.56, 0.13), (0, 0.0, Z_F + 0.46), CS, 0.05)
    B("SeatBack", (0.56, 0.13, 0.8), (0, 0.33, Z_F + 0.93), CS, 0.05, math.radians(-12))
    B("Headrest", (0.34, 0.12, 0.24), (0, 0.42, Z_F + 1.45), CS, 0.04, math.radians(-12))
    for sx in (-1, 1):
        B("Bolster", (0.08, 0.16, 0.62), (sx * 0.29, 0.28, Z_F + 0.9), CS, 0.03, math.radians(-12))
        B("Armrest", (0.09, 0.44, 0.06), (sx * 0.33, 0.04, Z_F + 0.68), CT, 0.02)
        B("ArmPost", (0.05, 0.05, 0.2), (sx * 0.33, 0.2, Z_F + 0.56), CT, 0.01)
        B("Strap", (0.05, 0.02, 0.6), (sx * 0.14, 0.255, Z_F + 0.92), STRIPE, 0.005, math.radians(-12))
    if stick:
        C(cyl("Stick", 0.02, 0.17, P(0.33, -0.12, Z_F + 0.79), CT, verts=10))
        C(sphere("StickGrip", 0.04, P(0.33, -0.12, Z_F + 0.89), CS))
        B("Throttle", (0.05, 0.09, 0.07), (-0.33, -0.1, Z_F + 0.74), CA, 0.015)
PILOT = (-1.0, -0.95)
seat(PILOT[0], PILOT[1], 0.0, True)
seat(-PILOT[0], PILOT[1], 0.0, True)
for a in (math.pi - 0.8, math.pi, math.pi + 0.8):
    d = dirv(a) * 1.95; seat(d.x, d.y, a + math.pi)

# lockers along the sides, grab handles by the windows
for s in (-1, 1):
    a = s * 1.95; d = dirv(a); q = Matrix.Rotation(a, 3, "Z").to_quaternion()
    C(box("Locker", (0.7, 0.34, 1.9), d * (ri(21.0) - 0.2) + Vector((0, 0, Z_F + 0.95)), CP, quat=q, bev=0.03))
    for kx in (-0.17, 0.17):
        x = Matrix.Rotation(a, 3, "Z") @ Vector((kx, 0, 0))
        C(box("LockerSeam", (0.008, 0.36, 1.8), d * (ri(21.0) - 0.2) + Vector((0, 0, Z_F + 0.95)) + x, CT, quat=q, bev=0))
        C(box("LockerLatch", (0.03, 0.37, 0.12), d * (ri(21.0) - 0.2) + x * 0.6 + Vector((0, 0, Z_F + 1.1)), CA, quat=q, bev=0.005))
    for zz in (21.0, 22.05):
        p = dirv(s * 0.82) * (ri(zz) - 0.07) + Vector((0, 0, zz))
        C(strut("Grab", p - Vector((0, 0, 0.18)), p + Vector((0, 0, 0.18)), 0.016, CT, verts=8))

# where the player's eyes sit in the pilot seat, and a mark for the cabin lamp
eye = link(bpy.data.objects.new("PilotEye", None)); eye.location = (PILOT[0], PILOT[1] + 0.12, Z_F + 1.36)
lampm = link(bpy.data.objects.new("CabinLamp", None)); lampm.location = (0, -0.2, 22.55)

# ------------------------------------------------------------------ cockpit extras (after the owner's cockpit picture)
def keypad(c, ax, ay, n, m, pitch=0.045, size=0.032, seed=0):
    """A grid of small keys on a panel: centre c, rows along ay, columns along ax."""
    ax, ay = Vector(ax).normalized(), Vector(ay).normalized(); nrm = ax.cross(ay)
    q = Matrix((ax, nrm, ay)).transposed().to_quaternion() if Matrix((ax, nrm, ay)).transposed().determinant() > 0 else Matrix((-ax, nrm, ay)).transposed().to_quaternion()
    r_ = np.random.default_rng(seed)
    for i in range(n):
        for j in range(m):
            p = Vector(c) + ax * ((i - (n - 1) / 2) * pitch) + ay * ((j - (m - 1) / 2) * pitch) + nrm * 0.008
            k = r_.random()
            C(box("Key", (size, 0.016, size), p, CA if k < 0.12 else CL if k < 0.22 else CS, quat=q, bev=0))

# the centre pedestal between the two front seats, with a sloped keypad top and a screen
C(box("Pedestal", (0.44, 0.7, 0.82), (0, -1.38, Z_F + 0.41), CT, bev=0.03))
C(box("PedestalTop", (0.46, 0.72, 0.05), (0, -1.38, Z_F + 0.84), CS, bev=0.01, rot=(math.radians(-14), 0, 0)))
quad("Screen", (0, -1.52, Z_F + 0.885), (-1, 0, 0), (0, -0.97, 0.24), 0.3, 0.2, CSC, 1)
keypad((0, -1.2, Z_F + 0.86), (-1, 0, 0), (0, -0.97, 0.24), 6, 3, seed=1)
col_box((0.44, 0.7, 0.86), (0, -1.38, Z_F + 0.43))
# keypads along the console's front face, under the lit edge
for i, a in enumerate((-0.62, -0.31, 0.31, 0.62)):
    d = dirv(a); t = Vector((math.cos(a), math.sin(a), 0))
    keypad(d * 1.705 + Vector((0, 0, 20.38)), -t, Vector((0, 0, 1)), 5, 3, seed=10 + i)
# screens on the overhead panel, facing down at the seats
for i, a in enumerate((-0.42, 0.0, 0.42)):
    d = dirv(a); t = Vector((math.cos(a), math.sin(a), 0))
    u = (d * 0.75 + Vector((0, 0, 0.26))).normalized()
    zz = 22.6 + (1.78 - 1.42) / (ri(22.92) - 1.42) * 0.26 - 0.012
    quad("Screen", d * 1.78 + Vector((0, 0, zz)), t, u, 0.36, 0.2, CSC, (i + 1) % 4, flip=True)
# the cockpit's own colliders: console, side desks, seats' bases, lockers
colparts.append(sector("ColPart", [(1.66, Z_F), (1.66, 21.0), (ri(21.0) + 0.05, 21.0), (ri(21.0) + 0.05, Z_F)], -CON_A, CON_A, CT, 10))
for s_ in (-1, 1):
    colparts.append(sector("ColPart", [(2.05, Z_F), (2.05, 20.85), (ri(20.8) + 0.05, 20.85), (ri(20.8) + 0.05, Z_F)], s_ * 1.12, s_ * 1.55, CT, 4))
    a = s_ * 1.95; d = dirv(a)
    col_box((0.7, 0.34, 1.9), d * (ri(21.0) - 0.2) + Vector((0, 0, Z_F + 0.95)), quat=Matrix.Rotation(a, 3, "Z").to_quaternion())
for a in (math.pi - 0.8, math.pi, math.pi + 0.8):                              # the three crew seats at the back
    d = dirv(a) * 1.95; col_box((0.56, 0.6, 1.0), (d.x, d.y, Z_F + 0.5), quat=Matrix.Rotation(a + math.pi, 3, "Z").to_quaternion())

# ------------------------------------------------------------------ the decks below: the crew deck (hatch level) and the science bay
ZC0, ZC1 = 16.6, Z_F - 0.1           # crew deck floor .. ceiling (the cockpit floor's underside)
ZL0, ZL1 = 13.0, ZC0 - 0.1           # science bay
HOLE_L = (0.0, 1.85, 1.1, 1.2)       # opening in the crew deck floor for the ladder down to the science bay
cutters.append(hatch_cut)

def deck_wall(name, z0, z1, cut_door=False):
    w = lathe(name, [(ri(z), z) for z in np.linspace(z0, z1, 10)], SEG, CP)
    try: w.data.flip_normals()
    except Exception: pass
    so = w.modifiers.new("Thick", "SOLIDIFY"); so.thickness = 0.06; so.offset = -1.0
    if cut_door: cut_with(w, hatch_cut)
    return C(w)
def col_wall(z0, z1, cut_door=False):
    w = lathe("ColPart", [(ri(z) + 0.02, z) for z in np.linspace(z0, z1, 6)], 40, CT)
    if cut_door: cut_with(w, hatch_cut)
    colparts.append(w); return w
def ladder(x, y, z0, z1, out_y=-1):
    """Two chrome rails and rungs; the climber hangs on the -Y side."""
    for sx in (-0.25, 0.25):
        C(strut("LadderRail", (x + sx, y, z0), (x + sx, y, z1 + 1.0), 0.028, CHROME, verts=10))
        C(strut("LadderFoot", (x + sx, y, z0), (x + sx, y + 0.25, z0), 0.03, CHROME, verts=8))
    zz = z0 + 0.3
    while zz < z1 - 0.05:
        C(strut("LadderRung", (x - 0.25, y, zz), (x + 0.25, y, zz), 0.018, CHROME, verts=8)); zz += 0.3
def mark(name, loc):
    e = link(bpy.data.objects.new(name, None)); e.location = loc; return e
def ladder_marks(tag, x, y, z_low, z_high, exit_xy):
    mark(tag + "_B", (x, y, z_low + 0.9)); mark(tag + "_T", (x, y, z_high + 0.88))
    mark(tag + "_O", (x, y - 1.0, z_low + 0.9)); mark(tag + "_X", (exit_xy[0], exit_xy[1], z_high + 0.02))

# ---- crew deck
deck_wall("CrewWall", ZC0 - 0.1, ZC1 + 0.02, True)
hc_crew = hole_cut(HOLE_L[0], HOLE_L[1], HOLE_L[2], HOLE_L[3], ZC0)
C(cut_with(cyl("CrewFloor", ri(ZC0) + 0.04, 0.1, (0, 0, ZC0 - 0.05), CF, verts=SEG), hc_crew))
C(box("HoleEdge", (HOLE_L[2] + 0.1, 0.05, 0.012), (HOLE_L[0], HOLE_L[1] - HOLE_L[3] / 2 - 0.025, ZC0 + 0.006), CY, bev=0))
for sx in (-1, 1):
    C(box("HoleEdge", (0.05, HOLE_L[3] + 0.1, 0.012), (HOLE_L[0] + sx * (HOLE_L[2] / 2 + 0.025), HOLE_L[1], ZC0 + 0.006), CY, bev=0))
# door frame inside the hatch, a yellow sill, a lamp over it
for (fw, fh, fx, fz) in ((HATCH_W + 0.2, 0.1, 0, HATCH_H / 2 + 0.05), (0.1, HATCH_H, HATCH_W / 2 + 0.05, 0), (0.1, HATCH_H, -(HATCH_W / 2 + 0.05), 0)):
    pp, qq = hull_frame(0.0, HATCH_Z + fz, -0.22); x_ = qq.to_matrix() @ Vector((1, 0, 0))
    C(box("DoorFrame", (fw, 0.12, fh), pp + x_ * fx, CT, quat=qq, bev=0.02))
pp, qq = hull_frame(0.0, ZC0 + 0.01, -0.3); C(box("DoorSill", (HATCH_W, 0.5, 0.02), pp, CY, quat=qq, bev=0))
pp, qq = hull_frame(0.0, HATCH_Z + HATCH_H / 2 + 0.25, -0.24); C(box("DoorLamp", (0.5, 0.05, 0.07), pp, CWM, quat=qq, bev=0.01))
# bunks: two stacked on each side, in pods built into the wall
for sx in (-1, 1):
    X = sx * 2.225
    def B(nm, size, loc, m, bev=0.02): return C(box(nm, size, loc, m, bev=bev))
    B("BunkPlinth", (0.75, 1.9, 0.4), (X, 0, ZC0 + 0.2), CT)
    for k in (0, 1):
        zb = ZC0 + 0.4 + k * 1.0
        if k: B("BunkShelf", (0.75, 1.9, 0.1), (X, 0, zb - 0.05), CT)
        B("Mattress", (0.68, 1.84, 0.16), (X + sx * 0.02, 0, zb + 0.08), CFB, 0.04)
        B("Pillow", (0.5, 0.3, 0.1), (X + sx * 0.04, -0.72, zb + 0.21), CW, 0.04)
        B("Blanket", (0.7, 1.15, 0.05), (X, 0.33, zb + 0.18), CS, 0.02)
        B("BunkLip", (0.05, 1.86, 0.1), (sx * 1.88, 0, zb + 0.2), CT, 0.01)
        B("BunkLight", (0.04, 1.4, 0.02), (sx * 2.45, 0, zb + 0.9), CWM, 0)
        for yy in (-0.6, 0.6):
            B("Drawer" if k == 0 else "Vent", (0.02, 0.7, 0.22 if k == 0 else 0.06), (sx * 1.85, yy, ZC0 + 0.2 if k == 0 else zb + 0.78), CP, 0.005)
    B("BunkTop", (0.75, 1.9, 0.1), (X, 0, ZC0 + 2.45), CT)
    B("BunkStore", (0.7, 1.9, ZC1 - ZC0 - 2.5), (X + sx * 0.03, 0, (ZC0 + 2.5 + ZC1) / 2), CP)
    B("BunkBack", (0.04, 1.9, 2.4), (sx * 2.62, 0, ZC0 + 1.2), CP, 0)
    for yy in (-0.97, 0.97):
        B("BunkEnd", (0.75, 0.06, 2.5), (X, yy, ZC0 + 1.25), CP)
        C(strut("BunkGrab", (sx * 1.9, yy * 0.95, ZC0 + 0.7), (sx * 1.9, yy * 0.95, ZC0 + 1.9), 0.016, CHROME, verts=8))
    col_box((0.75, 1.96, ZC1 - ZC0), (X, 0, (ZC0 + ZC1) / 2))
# lockers in the back corners
for sx in (-1, 1):
    a = math.pi - sx * 0.62; d = dirv(a) * 2.35; q = Matrix.Rotation(a, 3, "Z").to_quaternion(); Rm = Matrix.Rotation(a, 3, "Z")
    C(box("CrewLocker", (0.78, 0.5, 2.3), (d.x, d.y, ZC0 + 1.15), CP, quat=q, bev=0.02))
    for kx in (-0.195, 0.195):
        x_ = Rm @ Vector((kx, 0, 0))
        for zz in (ZC0 + 0.62, ZC0 + 1.72):
            C(box("LockerDoor", (0.36, 0.52, 1.0), Vector((d.x, d.y, zz)) + x_ - Rm @ Vector((0, 0.005, 0)), CP, quat=q, bev=0.01))
            C(box("LockerVent", (0.22, 0.53, 0.012), Vector((d.x, d.y, zz + 0.36)) + x_, CT, quat=q, bev=0))
            C(box("LockerVent", (0.22, 0.53, 0.012), Vector((d.x, d.y, zz + 0.33)) + x_, CT, quat=q, bev=0))
            C(box("LockerHandle", (0.03, 0.54, 0.12), Vector((d.x, d.y, zz)) + Rm @ Vector((-kx * 0.12, 0, 0)) + x_ * 0.2, CHROME, quat=q, bev=0.005))
    col_box((0.78, 0.5, 2.3), (d.x, d.y, ZC0 + 1.15), quat=q)
# galley counter (left of the door) and a work counter (right) with wall cabinets
for sx in (-1, 1):
    a0, a1 = sx * 0.42, sx * 0.98
    lo, hi = min(a0, a1), max(a0, a1)
    C(sector("Counter", [(2.18, ZC0), (2.18, ZC0 + 0.9), (ri(ZC0) + 0.03, ZC0 + 0.9), (ri(ZC0) + 0.03, ZC0)], lo, hi, CP, 10))
    C(sector("CounterTop", [(2.14, ZC0 + 0.9), (2.14, ZC0 + 0.95), (ri(ZC0) + 0.03, ZC0 + 0.95), (ri(ZC0) + 0.03, ZC0 + 0.9)], lo, hi, CW, 10))
    C(sector("WallCab", [(2.4, ZC0 + 1.55), (2.4, ZC0 + 2.3), (ri(ZC0) + 0.03, ZC0 + 2.3), (ri(ZC0) + 0.03, ZC0 + 1.55)], lo, hi, CP, 10))
    C(sector("CabLightStrip", [(2.38, ZC0 + 1.53), (2.38, ZC0 + 1.55), (2.5, ZC0 + 1.55), (2.5, ZC0 + 1.53)], lo, hi, CWM, 10))
    colparts.append(sector("ColPart", [(2.15, ZC0), (2.15, ZC0 + 0.95), (ri(ZC0) + 0.05, ZC0 + 0.95), (ri(ZC0) + 0.05, ZC0)], lo, hi, CT, 4))
    am = (a0 + a1) / 2; d = dirv(am); t = Vector((math.cos(am), math.sin(am), 0))
    if sx < 0:                                     # food: cans and ration packs
        for k, (off, h, m) in enumerate(((-0.25, 0.14, CY), (-0.12, 0.11, CPL), (0.02, 0.16, STRIPE), (0.3, 0.12, CW))):
            C(cyl("Can", 0.045, h, d * 2.42 + t * off + Vector((0, 0, ZC0 + 0.95 + h / 2)), m, verts=14))
        C(box("RationPack", (0.24, 0.16, 0.05), d * 2.4 + t * 0.15 + Vector((0, 0, ZC0 + 0.975)), CPL, quat=Matrix.Rotation(am + 0.3, 3, "Z").to_quaternion(), bev=0.02))
    else:                                          # a wall screen, a first-aid case
        quad("Screen", d * (ri(ZC0 + 1.2) - 0.02) + Vector((0, 0, ZC0 + 1.22)), -t, Vector((0, 0, 1)), 0.46, 0.3, CSC, 3)
        C(box("AidCase", (0.32, 0.2, 0.22), d * 2.4 + t * -0.2 + Vector((0, 0, ZC0 + 1.06)), CW, quat=Matrix.Rotation(am, 3, "Z").to_quaternion(), bev=0.02))
    C(cyl("Extinguisher", 0.07, 0.42, dirv(sx * 1.08) * 2.62 + Vector((0, 0, ZC0 + 0.35)), STRIPE, verts=16))
# ceiling lights, pipes round the top of the wall
for (x, y) in ((-1.0, -1.1), (1.0, -1.1), (-1.0, 0.4), (1.0, 0.4)):
    C(box("CeilLight", (0.6, 0.14, 0.03), (x, y, ZC1 - 0.015), CWM, bev=0.005))
ring("Pipe", ri(ZC1) - 0.07, 0.045, ZC1 - 0.2, GREY); ring("Pipe", ri(ZC1) - 0.07, 0.035, ZC1 - 0.34, GREY)
ring("FloorGlow", ri(ZC0) - 0.05, 0.012, ZC0 + 0.04, CL)
deck_cols = [col_wall(ZC0, ZC1, True)]
c_ = cyl("ColPart", ri(ZC0) + 0.05, 0.1, (0, 0, ZC0 - 0.05), CT, verts=40); colparts.append(cut_with(c_, hc_crew))
c_ = cyl("ColPart", ri(Z_F) + 0.05, 0.1, (0, 0, Z_F - 0.05), CT, verts=40); colparts.append(cut_with(c_, hc_cock))
colparts.append(cyl("ColPart", ri(Z_C) + 0.1, 0.1, (0, 0, Z_C + 0.05), CT, verts=40))
col_wall(Z_F, Z_C)

# ladder: crew deck -> cockpit (rails on the back edge of the cockpit opening)
ladder(0.0, HOLE_C[1] + HOLE_C[3] / 2 - 0.05, ZC0, Z_F)
ladder_marks("LadB", 0.0, HOLE_C[1] + HOLE_C[3] / 2 - 0.05, ZC0, Z_F, (0.0, -0.5))

# ---- science bay
deck_wall("LabWall", ZL0 - 0.1, ZL1 + 0.02)
C(cyl("LabFloor", ri(ZL0) + 0.04, 0.1, (0, 0, ZL0 - 0.05), CF, verts=SEG))
colparts.append(cyl("ColPart", ri(ZL0) + 0.05, 0.1, (0, 0, ZL0 - 0.05), CT, verts=40))
col_wall(ZL0, ZL1)
# the hologram console in the middle
C(cyl("LabConsole", 0.78, 0.86, (0, 0, ZL0 + 0.43), CW, verts=48))
C(cyl("LabConsoleBase", 0.62, 0.1, (0, 0, ZL0 + 0.05), CT, verts=48))
C(cyl("LabConsoleTop", 0.84, 0.07, (0, 0, ZL0 + 0.895), CT, verts=48))
for k in range(4):
    a = k * math.pi / 2 + math.pi / 4; d = dirv(a); t = Vector((math.cos(a), math.sin(a), 0))
    quad("Screen", d * 0.58 + Vector((0, 0, ZL0 + 0.935)), t, -d, 0.34, 0.22, CSC, k)
    C(box("ConsolePanel", (0.36, 0.03, 0.4), d * 0.79 + Vector((0, 0, ZL0 + 0.45)), CT, quat=Matrix.Rotation(a, 3, "Z").to_quaternion(), bev=0.01))
    keypad(d * 0.805 + Vector((0, 0, ZL0 + 0.5)), t, Vector((0, 0, 1)), 4, 3, seed=40 + k)
C(cyl("HoloEmitter", 0.42, 0.12, (0, 0, ZL0 + 0.99), CT, verts=40))
bpy.ops.mesh.primitive_torus_add(major_radius=0.4, minor_radius=0.02, major_segments=48, minor_segments=8, location=(0, 0, ZL0 + 1.06))
o = bpy.context.active_object; o.name = "HoloRing"; C(setmat(o, CH))
holo = []
bpy.ops.mesh.primitive_cylinder_add(vertices=48, radius=0.52, depth=0.95, location=(0, 0, ZL0 + 1.58), end_fill_type="NOTHING")
o = bpy.context.active_object; o.name = "HoloShell"; holo.append(setmat(o, CH))
holo.append(sphere("HoloPlanet", 0.26, (0, 0, ZL0 + 1.58), CH))
bpy.ops.mesh.primitive_torus_add(major_radius=0.38, minor_radius=0.008, major_segments=64, minor_segments=6, location=(0, 0, ZL0 + 1.58), rotation=(math.radians(70), 0, 0))
o = bpy.context.active_object; o.name = "HoloOrbit"; holo.append(setmat(o, CH))
for k in range(5):
    a = k * 1.3; holo.append(sphere("HoloMoon", 0.03, (0.38 * math.cos(a), 0.38 * math.sin(a) * 0.34, ZL0 + 1.58 + 0.38 * math.sin(a) * 0.94), CH))
colparts.append(cyl("ColPart", 0.85, 0.95, (0, 0, ZL0 + 0.47), CT, verts=16))
# yellow ring on the floor round the console, a closed floor hatch in front of it
bpy.ops.mesh.primitive_torus_add(major_radius=1.05, minor_radius=0.025, major_segments=64, minor_segments=4, location=(0, 0, ZL0 + 0.004))
o = bpy.context.active_object; o.name = "FloorRing"; o.scale = (1, 1, 0.2); C(setmat(o, CY))
C(box("FloorHatch", (0.9, 0.9, 0.03), (0, -1.55, ZL0 + 0.015), CT, bev=0.01))
C(box("FloorHatchLid", (0.8, 0.8, 0.04), (0, -1.55, ZL0 + 0.02), CF, bev=0.02))
for yy in (-1.75, -1.35): C(box("HatchBand", (0.82, 0.05, 0.045), (0, yy, ZL0 + 0.025), CY, bev=0.005))
C(strut("HatchHandle", (-0.15, -1.55, ZL0 + 0.06), (0.15, -1.55, ZL0 + 0.06), 0.015, CHROME, verts=8))
# cold cabinets in the four diagonals (the stowed landing legs sit behind them)
for k in range(4):
    a = math.pi / 4 + k * math.pi / 2; d = dirv(a); Rm = Matrix.Rotation(a, 3, "Z"); q = Rm.to_quaternion()
    cpos = Vector((d.x * 2.3, d.y * 2.3, ZL0))
    def P(x, y, z): return cpos + Rm @ Vector((x, y, z))
    C(box("CabBack", (0.84, 0.06, 1.95), P(0, -0.42, 0.975), CW, quat=q, bev=0.01))
    for sx in (-1, 1): C(box("CabSide", (0.05, 0.9, 1.95), P(sx * 0.4, -0.02, 0.975), CW, quat=q, bev=0.01))
    for zz in (0.04, 0.5, 0.95, 1.4, 1.93): C(box("CabShelf", (0.78, 0.82, 0.04 if 0 < zz < 1.9 else 0.08), P(0, -0.02, zz), CW, quat=q, bev=0.005))
    C(box("CabGlass", (0.76, 0.02, 1.84), P(0, 0.42, 0.975), CG, quat=q, bev=0))
    C(box("CabFrame", (0.8, 0.04, 0.05), P(0, 0.43, 1.88), CT, quat=q, bev=0.005))
    C(box("CabLight", (0.7, 0.03, 0.02), P(0, 0.3, 1.86), CWM, quat=q, bev=0))
    for zz in (0.52, 0.97, 1.42):                           # samples: plants in trays, jars
        for j in range(3):
            if (k + j) % 2 == 0:
                C(box("Tray", (0.2, 0.25, 0.05), P(-0.24 + j * 0.24, 0.0, zz + 0.045), CT, quat=q, bev=0.005))
                o = sphere("Leaf", 0.09, P(-0.24 + j * 0.24, 0.0, zz + 0.12), CPL); o.scale = (1.0, 1.1, 0.55); C(o)
            else:
                C(cyl("Jar", 0.06, 0.18, P(-0.24 + j * 0.24, 0.0, zz + 0.11), CG, verts=12))
                C(cyl("JarLid", 0.062, 0.025, P(-0.24 + j * 0.24, 0.0, zz + 0.21), CY if j % 2 else CT, verts=12))
    col_box((0.86, 0.95, 1.97), P(0, 0, 0.985), quat=q)
# lab benches between the cabinets (front and both sides), with microscopes, screens and sample racks
def microscope(p, yaw):
    Rm = Matrix.Rotation(yaw, 3, "Z"); q = Rm.to_quaternion()
    def P(x, y, z): return p + Rm @ Vector((x, y, z))
    C(box("ScopeBase", (0.2, 0.26, 0.04), P(0, 0, 0.02), CW, quat=q, bev=0.01))
    C(box("ScopeArm", (0.06, 0.07, 0.34), P(0, 0.09, 0.2), CW, quat=q, bev=0.015))
    C(box("ScopeStage", (0.16, 0.14, 0.02), P(0, -0.02, 0.14), CT, quat=q, bev=0.004))
    C(strut("ScopeTube", P(0, 0.06, 0.36), P(0, -0.04, 0.24), 0.03, CW, verts=12))
    C(strut("ScopeEye", P(0, 0.06, 0.36), P(0, 0.16, 0.44), 0.018, CT, verts=10))
    C(strut("ScopeLens", P(0, -0.04, 0.24), P(0, -0.04, 0.17), 0.012, CHROME, verts=8))
for lo, hi in ((-0.47, 0.47), (1.1, 2.04), (-2.04, -1.1)):
    C(sector("Bench", [(2.05, ZL0 + 0.1), (2.05, ZL0 + 0.86), (ri(ZL0) + 0.03, ZL0 + 0.86), (ri(ZL0) + 0.03, ZL0 + 0.1)], lo, hi, CP, 12))
    C(sector("BenchTop", [(1.98, ZL0 + 0.86), (1.98, ZL0 + 0.92), (ri(ZL0) + 0.03, ZL0 + 0.92), (ri(ZL0) + 0.03, ZL0 + 0.86)], lo, hi, CW, 12))
    C(sector("BenchKick", [(2.08, ZL0), (2.08, ZL0 + 0.1), (ri(ZL0) + 0.03, ZL0 + 0.1), (ri(ZL0) + 0.03, ZL0)], lo, hi, CT, 12))
    colparts.append(sector("ColPart", [(1.96, ZL0), (1.96, ZL0 + 0.95), (ri(ZL0) + 0.05, ZL0 + 0.95), (ri(ZL0) + 0.05, ZL0)], lo, hi, CT, 4))
    am = (lo + hi) / 2; d = dirv(am); t = Vector((math.cos(am), math.sin(am), 0))
    for off in (-0.45, 0.45):                                   # drawer fronts
        for zz in (ZL0 + 0.3, ZL0 + 0.62):
            C(box("Drawer", (0.42, 0.02, 0.26), d * 2.045 + t * off + Vector((0, 0, zz)), CW, quat=Matrix.Rotation(am, 3, "Z").to_quaternion(), bev=0.005))
            C(box("DrawerPull", (0.14, 0.03, 0.02), d * 2.03 + t * off + Vector((0, 0, zz + 0.08)), CHROME, quat=Matrix.Rotation(am, 3, "Z").to_quaternion(), bev=0.003))
    # screens on the wall above the bench
    for off, q_ in ((-0.38, 2), (0.38, 3)):
        p = d * (ri(ZL0 + 1.55) - 0.03) + t * off + Vector((0, 0, ZL0 + 1.55))
        C(box("MonFrame", (0.62, 0.04, 0.42), p + d * 0.02, CT, quat=Matrix.Rotation(am, 3, "Z").to_quaternion(), bev=0.01))
        quad("Screen", p - d * 0.005, -t, Vector((0, 0, 1)), 0.56, 0.36, CSC, q_)
    top = ZL0 + 0.92
    if lo > 1 or hi < -1:
        microscope(d * 2.28 + t * -0.35 + Vector((0, 0, top)), am + math.pi)
        microscope(d * 2.28 + t * 0.4 + Vector((0, 0, top)), am + math.pi)
        for j in range(6):                                       # a rack of sample tubes
            C(cyl("Tube", 0.012, 0.12, d * 2.4 + t * (0.02 + j * 0.035) + Vector((0, 0, top + 0.08)), CG if j % 2 else CY, verts=8))
        C(box("TubeRack", (0.24, 0.06, 0.04), d * 2.4 + t * 0.105 + Vector((0, 0, top + 0.05)), CT, quat=Matrix.Rotation(am, 3, "Z").to_quaternion(), bev=0.005))
    else:                                                        # the front bench: a laptop, and specimen boxes on the wall
        C(box("Laptop", (0.34, 0.24, 0.02), d * 2.25 + Vector((0, 0, top + 0.01)), CT, quat=Matrix.Rotation(am, 3, "Z").to_quaternion(), bev=0.004))
        quad("Screen", d * 2.4 + Vector((0, 0, top + 0.13)), -t, (Vector((0, 0, 1)) + d * 0.3).normalized(), 0.32, 0.2, CSC, 0)
        for zz in (ZL0 + 1.15, ZL0 + 2.05):
            for off in (-0.5, 0.5):
                p = d * (ri(zz) - 0.22) + t * off + Vector((0, 0, zz))
                C(box("SpecimenBox", (0.55, 0.38, 0.3), p, CG, quat=Matrix.Rotation(am, 3, "Z").to_quaternion(), bev=0.01))
                C(box("SpecimenBase", (0.57, 0.4, 0.03), p - Vector((0, 0, 0.165)), CT, quat=Matrix.Rotation(am, 3, "Z").to_quaternion(), bev=0.005))
                o = sphere("Specimen", 0.1, p - Vector((0, 0, 0.06)), CPL if off < 0 else STRIPE); o.scale = (1.4, 0.9, 0.6); C(o)
# stools, shelves either side of the ladder at the back, lights and pipes
for sx in (-1, 1):
    d = dirv(sx * 1.57) * 1.55
    C(cyl("StoolPost", 0.03, 0.6, (d.x, d.y, ZL0 + 0.3), CHROME, verts=10))
    C(cyl("StoolSeat", 0.18, 0.06, (d.x, d.y, ZL0 + 0.62), CS, verts=20))
    C(cyl("StoolFoot", 0.2, 0.03, (d.x, d.y, ZL0 + 0.015), CT, verts=20))
    for zz in (ZL0 + 0.9, ZL0 + 1.4, ZL0 + 1.9, ZL0 + 2.4):
        C(sector("Shelf", [(2.45, zz), (2.45, zz + 0.03), (ri(zz) + 0.03, zz + 0.03), (ri(zz) + 0.03, zz)], sx * 2.72 if sx > 0 else -3.0, 3.0 if sx > 0 else -2.72, CT, 6))
        for j in range(3):
            a = sx * (2.78 + j * 0.07); p = dirv(a) * 2.6
            C(cyl("Bottle", 0.04, 0.16 + 0.04 * j, (p.x, p.y, zz + 0.11 + 0.02 * j), CW if j != 1 else CG, verts=10))
ring("CeilLightRing", 1.7, 0.03, ZL1 - 0.02, CWM)
ring("Pipe", ri(ZL1) - 0.07, 0.05, ZL1 - 0.25, GREY); ring("Pipe", ri(ZL1) - 0.07, 0.035, ZL1 - 0.4, GREY)
ring("FloorGlow", ri(ZL0) - 0.05, 0.012, ZL0 + 0.04, CL)
# ladder: science bay -> crew deck (against the back wall)
ladder(0.0, HOLE_L[1] + HOLE_L[3] / 2 - 0.05, ZL0, ZC0)
ladder_marks("LadA", 0.0, HOLE_L[1] + HOLE_L[3] / 2 - 0.05, ZL0, ZC0, (0.0, 0.75))
# the ladder outside the hull up to the hatch; standing spot beside the pilot seat; lamps for the game
ladder_marks("LadOut", 0.0, LAD_Y, 0.0, ZC0, (0.0, -2.0))
mark("SeatStand", (-0.3, -0.55, Z_F + 0.02)); mark("SeatUse", (PILOT[0], PILOT[1], Z_F + 0.6))
mark("HatchUse", (0.0, -(R - 0.1), HATCH_Z))
for k, p in enumerate(((0, -1.2, ZC1 - 0.3), (0, 1.0, ZC1 - 0.3), (0, -1.4, ZL1 - 0.35), (0, 1.2, ZL1 - 0.35))):
    mark("CabinLamp%d" % k, p)

# outer hull collider: a light copy of the hull shape with the hatch opening
colhull = lathe("ColHull", [(max(0.05, radius_at(z) + 0.02), z) for z in list(np.linspace(1.95, Z_TIP - 0.1, 30))], 40, CT)
cut_with(colhull, hatch_cut)

# ------------------------------------------------------------------ join: Hull + Leg0..3, UVs (cube projection, 4 m tile)
def join(objs, name, origin=None):
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.object.convert(target="MESH")
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.object.join()
    ob = bpy.context.active_object; ob.name = name; ob.data.name = name
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    if origin is not None:
        scene.cursor.location = origin
        bpy.ops.object.origin_set(type="ORIGIN_CURSOR")
    bpy.ops.object.mode_set(mode="EDIT"); bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.cube_project(cube_size=4.0, scale_to_bounds=False, correct_aspect=False)
    bpy.ops.object.mode_set(mode="OBJECT")
    return ob

hull_parts += [o for o in col.objects if o.name.startswith("LegSlot")]
hull_ob = join(hull_parts, "Hull")
leg_obs = [join(parts, "Leg%d" % i, hip) for i, (parts, hip) in enumerate(legs)]
eng_ob = join(engine_parts, "Engines", Vector((0, 0, 2.0)))
door_obs = [join([d], "Door%d" % k, hinge) for k, (d, hinge) in enumerate(door_parts)]
leg_door_obs = [join([dob], nm, hinge) for (dob, nm, hinge) in leg_doors]
def join_keep(objs, name):
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs: o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.object.convert(target="MESH"); bpy.ops.object.join()
    ob = bpy.context.active_object; ob.name = name; ob.data.name = name
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True); return ob
cabin_ob = join(cab, "Cabin")
cabin_scr = join_keep(scr, "CabinScreens")
cabin_glass = join_keep(glass, "CabinGlass")
holo_ob = join_keep(holo, "CabinHolo")
scene.cursor.location = (0, 0, ZL0 + 1.58); bpy.ops.object.origin_set(type="ORIGIN_CURSOR")
p_, q_ = hull_frame(0.0, HATCH_Z, 0.05); x_ = q_.to_matrix() @ Vector((1, 0, 0))
hatch_ob = join(hatch_parts, "HatchDoor", p_ - x_ * (HATCH_W / 2 + 0.06))
wheel_out_ob = join(wheel_out_parts, "HatchWheel", wheel_out_c)
wheel_in_ob = join(wheel_in_parts, "HatchWheelIn", wheel_in_c)
col_int = join_keep(colparts, "ColInterior")
col_hull = join_keep([colhull], "ColHull")
col_int.hide_render = col_hull.hide_render = True
for c_ in cutters: bpy.data.objects.remove(c_, do_unlink=True)
print("CABIN faces=%d" % (len(cabin_ob.data.polygons) + len(cabin_scr.data.polygons)))
faces = len(hull_ob.data.polygons) + sum(len(l.data.polygons) for l in leg_obs) + len(eng_ob.data.polygons)
print("SHIP faces=%d" % faces)

fr = link(bpy.data.objects.new("Front", None)); fr.location = (0, -6.0, 12.0)     # tells the game which way is front
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(HERE, "WandererShip2303.blend"))
bpy.ops.object.select_all(action="SELECT")
bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, "WandererShip.fbx"), use_selection=False,
                         apply_scale_options="FBX_SCALE_UNITS", bake_anim=False, mesh_smooth_type="FACE", path_mode="STRIP")

if RENDER:
    scene.cursor.location = (0, 0, 0)
    scene.render.engine = "BLENDER_EEVEE"
    scene.render.resolution_x, scene.render.resolution_y = 1376, 768
    w = bpy.data.worlds.new("W"); scene.world = w; w.use_nodes = True
    sky = w.node_tree.nodes.new("ShaderNodeTexSky")
    try: sky.sky_type = "MULTIPLE_SCATTERING"
    except Exception: pass
    try: sky.sun_elevation = math.radians(35); sky.sun_rotation = math.radians(200)
    except Exception: pass
    w.node_tree.links.new(sky.outputs["Color"], w.node_tree.nodes["Background"].inputs["Color"])
    w.node_tree.nodes["Background"].inputs["Strength"].default_value = 0.3
    bpy.ops.mesh.primitive_plane_add(size=400); setmat(bpy.context.active_object, mat("Floor", (0.4, 0.4, 0.38), 0.85))
    sd = bpy.data.lights.new("Sun", "SUN"); sd.energy = 4.0; sd.color = (1, 0.95, 0.88); sd.angle = math.radians(1.5)
    so = link(bpy.data.objects.new("Sun", sd)); so.rotation_euler = (math.radians(50), 0, math.radians(200))
    cam = link(bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam")))
    for name, loc, tgt, lens in (("ship2303_front", (6, -40, 9), (0, 0, 11.5), 35), ("ship2303_leg", (14, -12, 3.5), (6, -5, 3.5), 30),
                                 ("ship2303_nose", (5, -13, 21), (0, 0, 20.5), 40), ("ship2303_side", (36, 10, 8), (0, 0, 11), 35), ("ship2303_bay", (5, -7, 0.6), (0, 0, 2.2), 24)):
        cam.location = loc; cam.data.lens = lens
        cam.rotation_euler = (Vector(tgt) - Vector(loc)).to_track_quat("-Z", "Y").to_euler()
        scene.camera = cam
        scene.render.filepath = os.path.join(OUT, name + ".png")
        bpy.ops.render.render(write_still=True)
    # inside: hide the outer hull (as the game does in the cockpit view) and look from the pilot's seat
    for o in [hull_ob] + leg_obs + leg_door_obs: o.hide_render = True
    for k_, zz in enumerate((ZC1 - 0.4, ZL1 - 0.4)):
        l_ = bpy.data.lights.new("DeckLamp%d" % k_, "POINT"); l_.energy = 80; l_.color = (1, 0.9, 0.78)
        link(bpy.data.objects.new("DeckLamp%d" % k_, l_)).location = (0, 0, zz)
    pl = bpy.data.lights.new("CabLamp", "POINT"); pl.energy = 60; pl.color = (0.85, 0.92, 1.0)
    link(bpy.data.objects.new("CabLamp", pl)).location = (0, -0.2, 22.5)
    e = bpy.data.objects["PilotEye"].location
    for name, loc, tgt, lens in (("cabin_pilot", e, e + Vector((0, -1, -0.02)), 16), ("cabin_left", e, e + Vector((-1, -0.3, -0.25)), 16),
                                 ("cabin_back", (0.6, -1.6, 21.6), (0, 1.5, 20.6), 14), ("cabin_console", (0, 0.2, 21.9), (0, -2, 20.6), 16),
                                 ("crew_back", (0.3, -2.0, ZC0 + 1.65), (0, 1.5, ZC0 + 1.2), 14), ("crew_left", (1.2, 0.2, ZC0 + 1.65), (-2, 0, ZC0 + 1.0), 14),
                                 ("crew_door", (0.0, 1.0, ZC0 + 1.65), (0, -2.8, ZC0 + 1.2), 14),
                                 ("lab_front", (0.0, 1.6, ZL0 + 1.7), (0, -2, ZL0 + 0.9), 14), ("lab_side", (-1.5, 0.6, ZL0 + 1.65), (2, -0.2, ZL0 + 1.0), 14)):
        cam.location = loc; cam.data.lens = lens
        cam.rotation_euler = (Vector(tgt) - Vector(loc)).to_track_quat("-Z", "Y").to_euler()
        scene.render.filepath = os.path.join(OUT, name + ".png")
        bpy.ops.render.render(write_still=True)
print("DONE")
