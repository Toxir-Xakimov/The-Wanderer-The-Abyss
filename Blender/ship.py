# Wanderer: the crew's fast ship "Wanderer" - a tall stainless-steel launch vehicle (Blender 5.3, headless):
#   blender -b -P ship.py -- [render]
# Reference: modern reusable steel ships (welded steel rings, black heat-shield tiles on the windward side,
# four flaps, a cluster of engine bells, landing legs).  ~36 m tall, Z up, base at z = 0, windward side = -Y.
# Exported to out/WandererShip.fbx with material names Ship_* that Unity maps to URP Lit materials.
import bpy, bmesh, math, os, sys
from mathutils import Vector

ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
RENDER = "render" in ARGS
HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "out"); os.makedirs(OUT, exist_ok=True)

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
col = scene.collection

def link(ob): col.objects.link(ob); return ob

def mat(name, base, rough=0.5, metal=0.0, emit=None, aniso=False):
    m = bpy.data.materials.new(name); m.use_nodes = True
    nt = m.node_tree; b = nt.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = (*base, 1)
    b.inputs["Roughness"].default_value = rough
    b.inputs["Metallic"].default_value = metal
    if emit: b.inputs["Emission Color"].default_value = (*emit, 1); b.inputs["Emission Strength"].default_value = 5.0
    if aniso:
        # brushed / welded steel: streaks along the length and a little blotchiness
        tc = nt.nodes.new("ShaderNodeTexCoord")
        mp = nt.nodes.new("ShaderNodeMapping"); mp.inputs["Scale"].default_value = (40, 40, 0.6)
        n = nt.nodes.new("ShaderNodeTexNoise"); n.inputs["Scale"].default_value = 6; n.inputs["Detail"].default_value = 10
        nt.links.new(tc.outputs["Object"], mp.inputs["Vector"]); nt.links.new(mp.outputs["Vector"], n.inputs["Vector"])
        r = nt.nodes.new("ShaderNodeMapRange"); r.inputs["To Min"].default_value = rough * 0.6; r.inputs["To Max"].default_value = rough * 1.5
        nt.links.new(n.outputs["Fac"], r.inputs["Value"]); nt.links.new(r.outputs["Result"], b.inputs["Roughness"])
    return m

STEEL = mat("Ship_Steel", (0.78, 0.78, 0.8), 0.24, 1.0, aniso=True)
TILE = mat("Ship_Tile", (0.012, 0.012, 0.014), 0.6)
DARK = mat("Ship_DarkMetal", (0.12, 0.12, 0.13), 0.45, 1.0)
NOZZLE = mat("Ship_Nozzle", (0.22, 0.2, 0.19), 0.38, 1.0)
GLOW = mat("Ship_Glow", (1.0, 0.55, 0.2), 0.5, emit=(1.0, 0.45, 0.15))
WINDOW = mat("Ship_Window", (0.02, 0.03, 0.04), 0.05, emit=(1.0, 0.82, 0.55))
STRIPE = mat("Ship_Stripe", (0.85, 0.36, 0.06), 0.45)
LIGHTR = mat("Ship_NavRed", (1, 0.05, 0.03), 0.4, emit=(1, 0.05, 0.03))
LIGHTG = mat("Ship_NavGreen", (0.05, 1, 0.2), 0.4, emit=(0.05, 1, 0.2))

def setmat(ob, m): ob.data.materials.clear(); ob.data.materials.append(m); return ob
def smooth(ob, angle=35):
    for p in ob.data.polygons: p.use_smooth = True
    try: ob.data.set_sharp_from_angle(angle=math.radians(angle))
    except Exception: pass
    return ob

R = 3.0           # hull radius
H_BODY = 27.0     # cylinder top
H_TOP = 36.0      # nose tip
SEG = 96

def radius_at(z):
    if z <= H_BODY: return R
    t = (z - H_BODY) / (H_TOP - H_BODY)                      # tangent ogive
    return max(0.0, R * math.sqrt(max(0.0, 1 - t ** 1.9)) * (1 - 0.08 * t))

# ------------------------------------------------------------------ hull: lathe with steel weld rings
def lathe(name, prof, seg, m):
    me = bpy.data.meshes.new(name); bm = bmesh.new()
    rings = []
    for (r, z) in prof:
        ring = [bm.verts.new((r * math.cos(2 * math.pi * i / seg), r * math.sin(2 * math.pi * i / seg), z)) for i in range(seg)]
        rings.append(ring)
    for a, b in zip(rings, rings[1:]):
        for i in range(seg):
            j = (i + 1) % seg
            bm.faces.new((a[i], a[j], b[j], b[i]))
    bm.to_mesh(me); bm.free()
    ob = link(bpy.data.objects.new(name, me))
    return smooth(setmat(ob, m), 30)

prof = [(R * 0.94, 0.0), (R, 0.35)]
z = 0.35
while z < H_BODY - 0.01:                                  # every 1.8 m a welded seam: a tiny groove
    z2 = min(H_BODY, z + 1.8)
    prof += [(R, z2 - 0.03), (R - 0.012, z2 - 0.015), (R, z2)]
    z = z2
for k in range(1, 40):
    zz = H_BODY + (H_TOP - H_BODY) * k / 40
    prof.append((max(0.02, radius_at(zz)), zz))
hull = lathe("Hull", prof, SEG, STEEL)
hull.data.materials.append(TILE)
# black heat-shield tiles on the windward (-Y) half, with a ragged edge like the real thing
for p in hull.data.polygons:
    c = p.center; ang = math.degrees(math.atan2(c.x, -c.y))  # 0 = straight windward
    edge = 68 + 6 * math.sin(c.z * 2.3) + 4 * math.sin(c.z * 5.1)
    if abs(ang) < edge and c.z > 0.4 and c.z < H_TOP - 1.2: p.material_index = 1

# tile pattern: a shell of hexagon tiles just above the steel (inset faces give the gaps)
tiles = hull.copy(); tiles.data = hull.data.copy(); tiles.name = "HeatTiles"; link(tiles)
bm = bmesh.new(); bm.from_mesh(tiles.data)
bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.material_index != 1], context="FACES")
bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context="VERTS")
for v in bm.verts:
    n = Vector((v.co.x, v.co.y, 0)).normalized() if v.co.z < H_BODY else v.normal
    v.co += n * 0.025
vert_edges = [e for e in bm.edges if abs((e.verts[0].co - e.verts[1].co).normalized().z) > 0.7 and (e.verts[0].co - e.verts[1].co).length > 0.5]
bmesh.ops.subdivide_edges(bm, edges=vert_edges, cuts=7, use_grid_fill=True)
res = bmesh.ops.inset_individual(bm, faces=list(bm.faces), thickness=0.022, depth=0.012)
bm.to_mesh(tiles.data); bm.free()
setmat(tiles, TILE)
for p in hull.data.polygons: p.material_index = 0 if p.material_index == 1 and False else p.material_index

# ------------------------------------------------------------------ flaps (aft big pair, forward small pair)
def flap(name, z0, z1, span, side, thick, root_w, tip_w, m=TILE):
    """A flat swept flap on the hull's side (side = +1 right / -1 left), hinge along z, leaning to windward."""
    me = bpy.data.meshes.new(name); bm = bmesh.new()
    x0 = side * (radius_at((z0 + z1) / 2) - 0.15)
    pts = [(0, z0), (0, z1), (span, z1 - (z1 - z0) * (1 - tip_w / root_w) * 0.9), (span, z0 + 0.4)]
    top, bot = [], []
    for (s, zz) in pts:
        top.append(bm.verts.new((x0 + side * s, -0.6 + thick / 2, zz)))
        bot.append(bm.verts.new((x0 + side * s, -0.6 - thick / 2, zz)))
    bm.faces.new(top); bm.faces.new(list(reversed(bot)))
    for i in range(4):
        j = (i + 1) % 4; bm.faces.new((top[i], bot[i], bot[j], top[j]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(me); bm.free()
    ob = link(bpy.data.objects.new(name, me))
    bv = ob.modifiers.new("Bev", "BEVEL"); bv.width = thick * 0.45; bv.segments = 3; bv.limit_method = "NONE"
    ob.modifiers.new("WN", "WEIGHTED_NORMAL").keep_sharp = True
    setmat(ob, m); ob.data.materials.append(STEEL)
    return smooth(ob, 50)

for s in (1, -1):
    flap("AftFlap" + ("R" if s > 0 else "L"), 1.6, 9.4, 3.3, s, 0.32, 7.8, 3.6)
    flap("FwdFlap" + ("R" if s > 0 else "L"), 27.6, 31.6, 1.7, s, 0.22, 4.0, 1.6)
    # hinge fairing: steel ridge along the flap root
    for (z0, z1) in ((1.4, 9.6), (27.4, 31.8)):
        bpy.ops.mesh.primitive_cylinder_add(vertices=16, radius=0.28, depth=z1 - z0, location=(s * (radius_at((z0 + z1) / 2) - 0.05), -0.6, (z0 + z1) / 2))
        smooth(setmat(bpy.context.active_object, STEEL)); bpy.context.active_object.name = "Hinge"

# ------------------------------------------------------------------ cable raceway along the leeward (+Y) side
bpy.ops.mesh.primitive_cube_add(size=1, location=(0.9, R + 0.05, 14.0)); rw = bpy.context.active_object; rw.name = "Raceway"
rw.scale = (0.55, 0.22, 25.0); bpy.ops.object.transform_apply(scale=True)
b = rw.modifiers.new("Bev", "BEVEL"); b.width = 0.08; b.segments = 3
smooth(setmat(rw, STEEL), 60)

# ------------------------------------------------------------------ crew deck windows (leeward, near the nose) + hatch
def window(name, z, ang_deg, w=0.55, h=0.42):
    a = math.radians(ang_deg)
    r = radius_at(z)
    n = Vector((math.sin(a), math.cos(a), 0))
    bpy.ops.mesh.primitive_cube_add(size=1)
    fr = bpy.context.active_object; fr.name = name + "Frame"
    fr.scale = (w + 0.14, 0.12, h + 0.14); bpy.ops.object.transform_apply(scale=True)
    fr.rotation_euler = (0, 0, -a); fr.location = n * (r + 0.01) + Vector((0, 0, z))
    bv = fr.modifiers.new("Bev", "BEVEL"); bv.width = 0.06; bv.segments = 3
    smooth(setmat(fr, DARK), 60)
    bpy.ops.mesh.primitive_cube_add(size=1)
    gl = bpy.context.active_object; gl.name = name
    gl.scale = (w, 0.06, h); bpy.ops.object.transform_apply(scale=True)
    gl.rotation_euler = (0, 0, -a); gl.location = n * (r + 0.05) + Vector((0, 0, z))
    bv = gl.modifiers.new("Bev", "BEVEL"); bv.width = 0.04; bv.segments = 3
    smooth(setmat(gl, WINDOW), 60)

for i, ang in enumerate(range(-50, 51, 20)):
    window("Window%d" % i, 25.2, ang)
for i, ang in enumerate(range(-40, 41, 20)):
    window("WindowUp%d" % i, 22.6, ang, 0.45, 0.34)
# big forward bridge window
window("Bridge", 29.6, 0, 1.1, 0.55)
# hatch with frame (leeward, crew boards here)
hz, ha = 23.6, 62
a = math.radians(ha); n = Vector((math.sin(a), math.cos(a), 0))
bpy.ops.mesh.primitive_cube_add(size=1); hf = bpy.context.active_object; hf.name = "Hatch"
hf.scale = (1.2, 0.08, 1.9); bpy.ops.object.transform_apply(scale=True)
hf.rotation_euler = (0, 0, -a); hf.location = n * (R + 0.02) + Vector((0, 0, hz))
bv = hf.modifiers.new("Bev", "BEVEL"); bv.width = 0.25; bv.segments = 6
smooth(setmat(hf, STEEL), 60); hf.data.materials.append(DARK)

# orange mission stripe + name band
for zz in (19.0, 19.5):
    bpy.ops.mesh.primitive_cylinder_add(vertices=SEG, radius=R + 0.006, depth=0.16, location=(0, 0, zz))
    st = bpy.context.active_object; st.name = "Stripe"
    bm = bmesh.new(); bm.from_mesh(st.data)
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if abs(f.normal.z) > 0.5], context="FACES_ONLY")
    bm.to_mesh(st.data); bm.free()
    smooth(setmat(st, STRIPE))

# ------------------------------------------------------------------ engine section: skirt, 3 inner + 3 outer bells, legs
bpy.ops.mesh.primitive_cylinder_add(vertices=SEG, radius=R * 0.92, depth=0.3, location=(0, 0, 0.12))
smooth(setmat(bpy.context.active_object, DARK)); bpy.context.active_object.name = "ThrustPlate"

def bell(name, x, y, r_exit, length, tilt=0.0):
    prof = []
    for k in range(13):
        t = k / 12
        r = 0.32 * r_exit + (r_exit - 0.32 * r_exit) * (t ** 1.6)
        prof.append((r, -t * length))
    me = bpy.data.meshes.new(name); bm = bmesh.new(); seg = 40
    rings = [[bm.verts.new((r * math.cos(2 * math.pi * i / seg), r * math.sin(2 * math.pi * i / seg), z)) for i in range(seg)] for r, z in prof]
    inner = [[bm.verts.new((v.co.x * 0.94, v.co.y * 0.94, v.co.z)) for v in ring] for ring in rings]
    for A in (rings, inner):
        for a_, b_ in zip(A, A[1:]):
            for i in range(seg):
                j = (i + 1) % seg
                f = bm.faces.new((a_[i], a_[j], b_[j], b_[i]) if A is rings else (b_[i], b_[j], a_[j], a_[i]))
                f.material_index = 0 if A is rings else 1
    for i in range(seg):                                   # lip
        j = (i + 1) % seg
        bm.faces.new((rings[-1][i], rings[-1][j], inner[-1][j], inner[-1][i]))
    bm.to_mesh(me); bm.free()
    ob = link(bpy.data.objects.new(name, me)); setmat(ob, NOZZLE); ob.data.materials.append(GLOW)
    ob.location = (x, y, 0.0); ob.rotation_euler = (tilt, 0, 0)
    # powerhead above the bell
    bpy.ops.mesh.primitive_cylinder_add(vertices=24, radius=r_exit * 0.42, depth=0.6, location=(x, y, 0.2))
    smooth(setmat(bpy.context.active_object, DARK)); bpy.context.active_object.name = name + "Head"
    return smooth(ob, 60)

for i in range(3):
    a = 2 * math.pi * i / 3
    bell("SeaLevel%d" % i, 0.75 * math.cos(a), 0.75 * math.sin(a), 0.62, 1.6)
for i in range(3):
    a = 2 * math.pi * i / 3 + math.pi / 3
    bell("Vacuum%d" % i, 1.95 * math.cos(a), 1.95 * math.sin(a), 0.95, 2.4)

# skirt (aero shell around the engines)
prof = [(R, 0.4), (R * 0.985, -0.6), (R * 0.95, -1.4)]
skirt = lathe("Skirt", prof, SEG, STEEL)
sk = skirt.modifiers.new("Solid", "SOLIDIFY"); sk.thickness = 0.06

# six landing legs folded against the skirt, with foot pads
for i in range(6):
    a = 2 * math.pi * i / 6 + math.pi / 6
    d = Vector((math.cos(a), math.sin(a), 0))
    top = d * (R + 0.08) + Vector((0, 0, 2.6)); foot = d * (R + 0.9) + Vector((0, 0, -2.45))
    v = foot - top
    bpy.ops.mesh.primitive_cube_add(size=1); lg = bpy.context.active_object; lg.name = "Leg%d" % i
    lg.scale = (0.32, 0.22, v.length); bpy.ops.object.transform_apply(scale=True)
    lg.rotation_mode = "QUATERNION"; lg.rotation_quaternion = Vector((0, 0, 1)).rotation_difference(v.normalized())
    lg.location = (top + foot) / 2
    bv = lg.modifiers.new("Bev", "BEVEL"); bv.width = 0.06; bv.segments = 2
    smooth(setmat(lg, DARK), 60)
    bpy.ops.mesh.primitive_cylinder_add(vertices=20, radius=0.45, depth=0.14, location=foot)
    smooth(setmat(bpy.context.active_object, DARK)); bpy.context.active_object.name = "Foot%d" % i

# RCS thruster pods near the nose and navigation lights
for s, m in ((1, LIGHTG), (-1, LIGHTR)):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=12, ring_count=8, radius=0.1, location=(s * (R + 0.08), 0.6, 26.3))
    setmat(bpy.context.active_object, m).name = "NavLight"
for i in range(4):
    a = math.pi / 4 + i * math.pi / 2; d = Vector((math.cos(a), math.sin(a), 0))
    bpy.ops.mesh.primitive_cube_add(size=1); p = bpy.context.active_object; p.name = "RCS%d" % i
    p.scale = (0.5, 0.3, 0.7); bpy.ops.object.transform_apply(scale=True)
    p.rotation_euler = (0, 0, a + math.pi / 2); p.location = d * (radius_at(32.5) + 0.05) + Vector((0, 0, 32.5))
    bv = p.modifiers.new("Bev", "BEVEL"); bv.width = 0.08; bv.segments = 2
    smooth(setmat(p, DARK), 60)

# lift the whole ship so the feet stand on z = 0
for ob in col.objects:
    if ob.type == "MESH": ob.location.z += 2.27

bpy.ops.object.select_all(action="SELECT")
bpy.context.view_layer.objects.active = hull
for ob in list(col.objects):
    if ob.type == "MESH" and ob.modifiers:
        bpy.context.view_layer.objects.active = ob; ob.select_set(True)
bpy.ops.object.convert(target="MESH")
bpy.ops.object.select_all(action="SELECT"); bpy.context.view_layer.objects.active = hull
bpy.ops.object.join(); hull.name = "WandererShip"
bpy.ops.object.transform_apply(location=False, rotation=True, scale=True)
faces = len(hull.data.polygons)
print("SHIP faces=%d" % faces)

bpy.ops.wm.save_as_mainfile(filepath=os.path.join(HERE, "WandererShip.blend"))
bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, "WandererShip.fbx"), use_selection=False,
                         apply_scale_options="FBX_SCALE_UNITS", bake_anim=False, mesh_smooth_type="FACE")

if RENDER:
    scene.render.engine = "BLENDER_EEVEE"
    scene.render.resolution_x, scene.render.resolution_y = 1080, 1440
    w = bpy.data.worlds.new("W"); scene.world = w; w.use_nodes = True
    sky = w.node_tree.nodes.new("ShaderNodeTexSky")
    try: sky.sky_type = "MULTIPLE_SCATTERING"
    except Exception: pass
    try: sky.sun_elevation = math.radians(8); sky.sun_rotation = math.radians(220)
    except Exception: pass
    w.node_tree.links.new(sky.outputs["Color"], w.node_tree.nodes["Background"].inputs["Color"])
    w.node_tree.nodes["Background"].inputs["Strength"].default_value = 0.35
    bpy.ops.mesh.primitive_plane_add(size=400); setmat(bpy.context.active_object, mat("Floor", (0.25, 0.22, 0.19), 0.85))
    sd = bpy.data.lights.new("Sun", "SUN"); sd.energy = 4.5; sd.color = (1, 0.72, 0.5); sd.angle = math.radians(1.5)
    so = link(bpy.data.objects.new("Sun", sd)); so.rotation_euler = (math.radians(78), 0, math.radians(220))
    cam = link(bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam")))
    for name, loc, tgt, lens in (("ship_full", (34, 44, 9), (0, 0, 18.5), 42), ("ship_engines", (9, 8, 1.2), (0, 0, 3.0), 30),
                                 ("ship_nose", (9, 13, 27), (0, 0, 28), 40), ("ship_windward", (30, -42, 12), (0, 0, 18.5), 42)):
        cam.location = loc; cam.data.lens = lens
        cam.rotation_euler = (Vector(tgt) - Vector(loc)).to_track_quat("-Z", "Y").to_euler()
        scene.camera = cam
        scene.render.filepath = os.path.join(OUT, name + ".png")
        bpy.ops.render.render(write_still=True)
print("DONE")
