# Wanderer: the people of Earth's last city (2303) and its robot police, after the owner's notes and concept picture.
#   blender -b -P people.py -- citizen <0..5> [render]
#   blender -b -P people.py -- robocop <0..1> [render]
# Citizens: everyone has their own style (long coats, cropped jackets, drapes, hoods), neon piping, glowing soles, and
# a wrist device that carries their whole identity.  Robocops: huge, gorilla-built, human-like (two arms, two legs),
# one large scanning eye, neon red and blue, armed with shock batons and metal bats.
# Same skeleton and bone names as astronaut.py (Mixamo-style), so the game's SuitWalker walks them.
# Export: out/<Name>.fbx, Z up, facing -Y.  Materials carry their colours (base + emission) in the FBX.
import bpy, bmesh, math, os, sys, random
from mathutils import Vector, Quaternion, Matrix

ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
KIND = ARGS[0] if ARGS else "citizen"
IDX = int(ARGS[1]) if len(ARGS) > 1 else 0
RENDER = "render" in ARGS
HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "out"); os.makedirs(OUT, exist_ok=True)
rnd = random.Random(IDX * 31 + (7 if KIND == "robocop" else 0))

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
col = scene.collection

def link(ob): col.objects.link(ob); return ob

def mat(name, base, rough=0.5, metal=0.0, emit=None, strength=4.0, sheen=0.0, coat=0.0):
    if name in bpy.data.materials: return bpy.data.materials[name]
    m = bpy.data.materials.new(name); m.use_nodes = True
    b = m.node_tree.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = (*base, 1)
    b.inputs["Roughness"].default_value = rough
    b.inputs["Metallic"].default_value = metal
    if sheen: b.inputs["Sheen Weight"].default_value = sheen
    if coat: b.inputs["Coat Weight"].default_value = coat
    if emit: b.inputs["Emission Color"].default_value = (*emit, 1); b.inputs["Emission Strength"].default_value = strength
    m.diffuse_color = (*base, 1)
    return m

def setmat(ob, m): ob.data.materials.clear(); ob.data.materials.append(m); return ob
def smooth(ob, angle=40):
    for p in ob.data.polygons: p.use_smooth = True
    try: ob.data.set_sharp_from_angle(angle=math.radians(angle))
    except Exception: pass
    return ob
def apply_mods(ob):
    bpy.ops.object.select_all(action="DESELECT"); ob.select_set(True); bpy.context.view_layer.objects.active = ob
    bpy.ops.object.convert(target="MESH"); return ob

def tube(name, a, b, r0, r1=None, seg=16, m=None):
    a, b = Vector(a), Vector(b); d = b - a
    bpy.ops.mesh.primitive_cylinder_add(vertices=seg, radius=1, depth=1)
    ob = bpy.context.active_object; ob.name = name
    bm = bmesh.new(); bm.from_mesh(ob.data)
    for v in bm.verts:
        t = v.co.z + 0.5; r = r0 + ((r1 if r1 is not None else r0) - r0) * t
        v.co.x *= r; v.co.y *= r; v.co.z = t * d.length
    bm.to_mesh(ob.data); bm.free()
    ob.rotation_mode = "QUATERNION"; ob.rotation_quaternion = Vector((0, 0, 1)).rotation_difference(d.normalized())
    ob.location = a
    if m: setmat(ob, m)
    return smooth(ob)

def rbox(name, center, size, bevel, m, rot=(0, 0, 0)):
    bpy.ops.mesh.primitive_cube_add(size=1)
    ob = bpy.context.active_object; ob.name = name
    ob.scale = size; bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    ob.location = center; ob.rotation_euler = [math.radians(x) for x in rot]
    bv = ob.modifiers.new("Bev", "BEVEL"); bv.width = bevel; bv.segments = 3; bv.limit_method = "NONE"
    return smooth(setmat(ob, m), 60)

def ball(name, center, size, m, segs=20):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=segs, ring_count=max(8, segs // 2), radius=1)
    ob = bpy.context.active_object; ob.name = name
    ob.scale = size; bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    ob.location = center
    return smooth(setmat(ob, m), 80)

def ring(name, center, axis, R, r, m, seg=28):
    bpy.ops.mesh.primitive_torus_add(major_radius=R, minor_radius=r, major_segments=seg, minor_segments=8)
    ob = bpy.context.active_object; ob.name = name
    ob.rotation_mode = "QUATERNION"; ob.rotation_quaternion = Vector((0, 0, 1)).rotation_difference(Vector(axis).normalized())
    ob.location = center
    return smooth(setmat(ob, m))

def metabody(name, ells, caps, res=0.02, voxel=0.012, decimate=0.3, K=1.6):
    mb = bpy.data.metaballs.new(name); mb.resolution = res; mb.threshold = 0.6
    mo = link(bpy.data.objects.new(name, mb))
    for c, sx, sy, sz in ells:
        e = mb.elements.new(type="ELLIPSOID"); e.co = c; e.size_x, e.size_y, e.size_z = sx, sy, sz; e.radius = K; e.stiffness = 2.0
    for a, b, r in caps:
        a, b = Vector(a), Vector(b); d = b - a
        e = mb.elements.new(type="CAPSULE"); e.co = (a + b) / 2; e.radius = r * K; e.size_x = max(d.length / 2, 1e-3); e.stiffness = 2.0
        e.rotation = Vector((1, 0, 0)).rotation_difference(d.normalized())
    bpy.ops.object.select_all(action="DESELECT"); mo.select_set(True); bpy.context.view_layer.objects.active = mo
    bpy.ops.object.convert(target="MESH")
    ob = bpy.context.active_object; ob.name = name
    rm = ob.modifiers.new("R", "REMESH"); rm.mode = "VOXEL"; rm.voxel_size = voxel; apply_mods(ob)
    cs = ob.modifiers.new("S", "CORRECTIVE_SMOOTH"); cs.iterations = 6; cs.factor = 0.5; apply_mods(ob)
    if decimate < 1: dec = ob.modifiers.new("D", "DECIMATE"); dec.ratio = decimate; apply_mods(ob)
    return smooth(ob, 180)

def seg_t(p, a, b):
    ab = b - a; t = max(0.0, min(1.0, (p - a).dot(ab) / ab.length_squared)); return t, (a + ab * t - p).length

# ------------------------------------------------------------------ skeleton
def skeleton(h=1.0, shoulder=0.2, hip=0.11, hunch=0.0, arm_len=1.0, leg_len=1.0):
    """Joint positions (A-pose, metres, Z up, facing -Y), scaled to height factor h."""
    L = leg_len
    J = {"pelvis": (0, 0.0, 0.98 * L), "spine": (0, -0.01 * hunch, 0.98 * L + 0.18), "chest": (0, -0.06 * hunch, 0.98 * L + 0.38),
         "neck": (0, -0.14 * hunch, 0.98 * L + 0.58), "head": (0, -0.2 * hunch, 0.98 * L + 0.74 - 0.05 * hunch)}
    for s, x in (("L", 1), ("R", -1)):
        sh = (shoulder * x, -0.07 * hunch, 0.98 * L + 0.49 - 0.02 * hunch)
        J["shoulder" + s] = sh
        J["elbow" + s] = (sh[0] + 0.18 * x * arm_len, sh[1] + 0.02, sh[2] - 0.27 * arm_len)
        J["wrist" + s] = (sh[0] + 0.32 * x * arm_len, sh[1] - 0.02, sh[2] - 0.5 * arm_len)
        J["hand" + s] = (sh[0] + 0.38 * x * arm_len, sh[1] - 0.04, sh[2] - 0.6 * arm_len)
        J["hip" + s] = (hip * x, 0.0, 0.95 * L)
        J["knee" + s] = (hip * x * 1.15, -0.02, 0.53 * L)
        J["ankle" + s] = (hip * x * 1.15, 0.02, 0.11 * L)
        J["toe" + s] = (hip * x * 1.15, -0.13, 0.04)
    J["headtop"] = (J["head"][0], J["head"][1], J["head"][2] + 0.14)
    return {k: Vector(v) * h for k, v in J.items()}

def rig_figure(P, soft_bodies, name):
    arm = bpy.data.armatures.new(name + "Rig"); rig = link(bpy.data.objects.new(name + "Rig", arm))
    bpy.ops.object.select_all(action="DESELECT")
    bpy.context.view_layer.objects.active = rig; bpy.ops.object.mode_set(mode="EDIT")
    def bone(n, a, b, parent=None, conn=False):
        e = arm.edit_bones.new(n); e.head = P[a] if isinstance(a, str) else a; e.tail = P[b] if isinstance(b, str) else b
        if parent: e.parent = arm.edit_bones[parent]; e.use_connect = conn
    bone("Hips", "pelvis", "spine"); bone("Spine", "spine", "chest", "Hips", True); bone("Spine1", "chest", "neck", "Spine", True)
    bone("Neck", "neck", "head", "Spine1", True); bone("Head", "head", P["head"] + Vector((0, 0, 0.16)), "Neck", True)
    for s, nm in (("L", "Left"), ("R", "Right")):
        bone(nm + "Shoulder", P["chest"] + Vector((0.05 * (1 if s == "L" else -1), 0, 0.1)), "shoulder" + s, "Spine1")
        bone(nm + "Arm", "shoulder" + s, "elbow" + s, nm + "Shoulder", True)
        bone(nm + "ForeArm", "elbow" + s, "wrist" + s, nm + "Arm", True)
        bone(nm + "Hand", "wrist" + s, "hand" + s, nm + "ForeArm", True)
        bone(nm + "UpLeg", "hip" + s, "knee" + s, "Hips")
        bone(nm + "Leg", "knee" + s, "ankle" + s, nm + "UpLeg", True)
        bone(nm + "Foot", "ankle" + s, "toe" + s, nm + "Leg", True)
    bpy.ops.object.mode_set(mode="OBJECT")
    for body in soft_bodies:
        bpy.ops.object.select_all(action="DESELECT"); body.select_set(True); rig.select_set(True); bpy.context.view_layer.objects.active = rig
        bpy.ops.object.parent_set(type="ARMATURE_AUTO")
    def nearest_bone(ob):
        c = sum((ob.matrix_world @ Vector(b) for b in ob.bound_box), Vector()) / 8
        if ob.name.startswith(("Hair", "Eye", "Brow", "Nose", "Lip", "Ear", "Helm", "Lens", "Iris", "Visor")): return "Head"
        best, bd = None, 9e9
        for b in arm.bones:
            _, dist = seg_t(c, rig.matrix_world @ b.head_local, rig.matrix_world @ b.tail_local)
            if dist < bd: best, bd = b.name, dist
        return best
    for ob in list(col.objects):
        if ob.type != "MESH" or ob in soft_bodies or ob.parent is not None: continue
        apply_mods(ob)
        bn = ob.get("bone") or nearest_bone(ob)
        mw = ob.matrix_world.copy()
        ob.parent = rig; ob.parent_type = "BONE"; ob.parent_bone = bn
        ob.matrix_world = mw
    groups = {}
    for ob in list(col.objects):
        if ob.type == "MESH" and ob.parent_type == "BONE": groups.setdefault(ob.parent_bone, []).append(ob)
    for bn, obs in groups.items():
        bpy.ops.object.select_all(action="DESELECT")
        for o in obs: o.select_set(True)
        bpy.context.view_layer.objects.active = obs[0]
        if len(obs) > 1: bpy.ops.object.join()
        bpy.context.active_object.name = name + "_" + bn
    return rig

def regions(body, P, pick):
    """Give each face of a soft body a material slot by which part of the body it covers: pick(part, point) -> slot."""
    for poly in body.data.polygons:
        c = Vector(poly.center)
        best, bd = "torso", 9e9
        parts = {"head": ("neck", "headtop"), "torso": ("pelvis", "neck")}
        for s in ("L", "R"):
            parts["uparm" + s] = ("shoulder" + s, "elbow" + s); parts["forearm" + s] = ("elbow" + s, "wrist" + s)
            parts["hand" + s] = ("wrist" + s, "hand" + s); parts["thigh" + s] = ("hip" + s, "knee" + s)
            parts["shin" + s] = ("knee" + s, "ankle" + s); parts["foot" + s] = ("ankle" + s, "toe" + s)
        for k, (a, b) in parts.items():
            _, d = seg_t(c, P[a], P[b])
            if k == "torso": d *= 0.9
            if k == "head" and c.z > P["neck"].z + 0.02: d *= 0.3
            if d < bd: best, bd = k, d
        poly.material_index = pick(best.rstrip("LR"), c)

# ================================================================== CITIZENS
SKIN = [(0.62, 0.43, 0.33), (0.36, 0.22, 0.15), (0.78, 0.6, 0.48), (0.5, 0.33, 0.22), (0.7, 0.52, 0.4), (0.25, 0.15, 0.1)]
NEON = [(0.1, 0.85, 1.0), (0.2, 1.0, 0.7), (0.9, 0.3, 1.0), (0.1, 0.6, 1.0), (1.0, 0.5, 0.15), (0.3, 1.0, 1.0)]
# style: (name, female?, top colour, top kind, pants colour, coat/drape, hair kind, hair colour)
STYLES = [
    ("Citizen_Drape",  True,  (0.55, 0.55, 0.5),  "drape",  (0.03, 0.03, 0.035), True,  "bun",   (0.02, 0.015, 0.01)),
    ("Citizen_Leather", False, (0.03, 0.03, 0.035), "jacket", (0.04, 0.04, 0.045), False, "short", (0.06, 0.04, 0.025)),
    ("Citizen_Coat",   False, (0.18, 0.2, 0.24),  "coat",   (0.06, 0.06, 0.07),  True,  "buzz",  (0.02, 0.015, 0.01)),
    ("Citizen_Sleek",  True,  (0.04, 0.12, 0.1),  "suit",   (0.04, 0.1, 0.08),   True,  "long",  (0.85, 0.8, 0.7)),
    ("Citizen_Hood",   False, (0.35, 0.12, 0.08), "hood",   (0.1, 0.1, 0.11),    False, "short", (0.03, 0.02, 0.015)),
    ("Citizen_Runner", True,  (0.8, 0.8, 0.82),   "jacket", (0.08, 0.08, 0.09),  False, "pony",  (0.25, 0.1, 0.05)),
]

def citizen(i):
    name, fem, topc, kind, pantc, longcoat, hairk, hairc = STYLES[i % len(STYLES)]
    h = rnd.uniform(0.95, 1.0) if fem else rnd.uniform(1.0, 1.06)
    P = skeleton(h, shoulder=0.18 if fem else 0.205, hip=0.115 if fem else 0.105)
    skin = mat("Skin%d" % i, SKIN[i % len(SKIN)], 0.55, sheen=0.3)
    neon = mat("Neon%d" % i, NEON[i % len(NEON)], 0.4, emit=NEON[i % len(NEON)], strength=6)
    top = mat("Top%d" % i, topc, 0.35 if kind in ("jacket", "suit") else 0.75, sheen=0.4 if kind not in ("jacket",) else 0.0, coat=0.25 if kind == "jacket" else 0.0)
    pants = mat("Pants%d" % i, pantc, 0.6, sheen=0.3)
    shoe = mat("Shoe%d" % i, (0.03, 0.03, 0.035), 0.4)
    sole = mat("Sole%d" % i, NEON[(i + 2) % len(NEON)], 0.4, emit=NEON[(i + 2) % len(NEON)], strength=5)
    hair = mat("Hair%d" % i, hairc, 0.45, sheen=0.5)
    dark = mat("Dark", (0.02, 0.02, 0.025), 0.3)
    eye = mat("EyeWhite", (0.8, 0.78, 0.75), 0.2); iris = mat("Iris", (0.05, 0.03, 0.02), 0.1)
    screen = mat("WristScreen", (0.05, 0.3, 0.5), 0.1, emit=(0.2, 0.75, 1.0), strength=6)

    w = 0.9 if fem else 1.0
    ells = [(P["chest"] + Vector((0, 0, 0.02)), 0.17 * w + 0.02, 0.115, 0.15), (P["spine"], 0.14 * w, 0.1, 0.12),
            (P["pelvis"] + Vector((0, 0, 0.02)), (0.15 if fem else 0.135), 0.1, 0.1),
            (P["head"] + Vector((0, 0.0, 0.02)), 0.09, 0.105, 0.115), (P["head"] + Vector((0, -0.04, -0.05)), 0.065, 0.065, 0.055)]
    if fem: ells += [(P["chest"] + Vector((x * 0.07, -0.07, -0.02)), 0.05, 0.04, 0.045) for x in (1, -1)]
    caps = [(P["neck"] - Vector((0, 0, 0.04)), P["head"] - Vector((0, 0, 0.05)), 0.055)]
    for s in ("L", "R"):
        caps += [(P["shoulder" + s], P["elbow" + s], 0.055 * w + 0.005), (P["elbow" + s], P["wrist" + s], 0.044 * w + 0.004),
                 (P["wrist" + s], P["hand" + s], 0.032), (P["hip" + s] + Vector((0, 0, 0.03)), P["knee" + s], 0.085 * w + 0.006),
                 (P["knee" + s], P["ankle" + s], 0.058 * w + 0.004), (P["shoulder" + s] + Vector((0, 0, -0.02)), P["chest"] + Vector((0, 0, 0.06)), 0.06)]
    body = metabody("Body", ells, caps, voxel=0.011, decimate=0.28)
    for m in (skin, top, pants, shoe): body.data.materials.append(m)
    hem = P["pelvis"].z - 0.08 if kind in ("coat", "drape") else P["pelvis"].z + 0.02
    def pick(part, c):
        if part in ("head", "hand"): return 0
        if part == "foot": return 3
        if part in ("thigh", "shin"): return 2
        if part == "torso": return 1 if c.z > hem - 0.05 else 2
        if part == "forearm" and kind == "suit": return 1
        return 1
    regions(body, P, pick)
    soft = [body]
    if kind in ("jacket", "hood", "coat", "drape"):
        jz = hem
        jells = [(P["chest"] + Vector((0, 0, 0.03)), 0.19 * w + 0.03, 0.15, 0.16), (P["spine"] + Vector((0, 0, -0.02)), 0.165 * w, 0.125, 0.14),
                 (Vector((0, 0, jz + 0.06)), 0.16 * w, 0.12, 0.08)]
        jcaps = []
        for s in ("L", "R"):
            wr = P["wrist" + s] + (P["elbow" + s] - P["wrist" + s]).normalized() * 0.03
            jcaps += [(P["shoulder" + s] + Vector((0, 0, -0.01)), P["elbow" + s], 0.07 * w + 0.01), (P["elbow" + s], wr, 0.058 * w + 0.008),
                      (P["shoulder" + s] + Vector((0, 0, -0.02)), P["chest"] + Vector((0, 0, 0.06)), 0.075)]
        jk = metabody("Jacket", jells, jcaps, voxel=0.012, decimate=0.3)
        bm = bmesh.new(); bm.from_mesh(jk.data)                      # cut it off at the hem and below the collar
        bmesh.ops.delete(bm, geom=[v for v in bm.verts if v.co.z < jz or v.co.z > P["neck"].z + 0.01], context="VERTS")
        bm.to_mesh(jk.data); bm.free()
        setmat(jk, top); soft.append(jk)
    # face: eyes, brows, nose, lips, ears
    hc = P["head"]
    for x in (1, -1):
        ball("Eye%d" % x, hc + Vector((0.032 * x, -0.088, 0.012)), (0.013, 0.008, 0.01), eye, 12)
        ball("Iris%d" % x, hc + Vector((0.032 * x, -0.095, 0.012)), (0.007, 0.003, 0.007), iris, 10)
        rbox("Brow%d" % x, hc + Vector((0.033 * x, -0.093, 0.032)), (0.03, 0.006, 0.006), 0.002, hair, rot=(0, 8 * x, 0))
        ball("Ear%d" % x, hc + Vector((0.085 * x, -0.005, 0.0)), (0.012, 0.022, 0.03), skin, 10)
    ball("Nose", hc + Vector((0, -0.1, -0.012)), (0.014, 0.02, 0.028), skin, 12)
    rbox("Lips", hc + Vector((0, -0.092, -0.048)), (0.032, 0.01, 0.009), 0.004, mat("Lips%d" % i, tuple(v * 0.75 for v in SKIN[i % len(SKIN)]), 0.4))
    # hair styles
    if hairk != "bald":
        top_ = hc + Vector((0, 0.01, 0.035))
        if hairk == "buzz": ball("Hair", top_, (0.092, 0.105, 0.085), hair, 20)
        else:
            ball("Hair", top_ + Vector((0, 0.005, 0.01)), (0.097, 0.11, 0.095), hair, 20)
        if hairk == "long":
            rbox("HairBack", hc + Vector((0, 0.06, -0.12)), (0.17, 0.05, 0.26), 0.04, hair)
        if hairk == "bun": ball("HairBun", hc + Vector((0, 0.08, 0.08)), (0.05, 0.05, 0.045), hair, 16)
        if hairk == "pony": tube("HairPony", hc + Vector((0, 0.09, 0.03)), hc + Vector((0, 0.13, -0.2)), 0.035, 0.012, 12, hair)
        if hairk == "short": rbox("HairFringe", hc + Vector((0, -0.07, 0.085)), (0.15, 0.05, 0.04), 0.02, hair, rot=(-20, 0, 0))
    # clothing shells and details
    neck_top = P["neck"]
    if kind in ("jacket", "hood", "coat", "suit"):
        rbox("Collar", neck_top + Vector((0, 0.01, -0.03)), (0.17, 0.15, 0.06), 0.025, top)
        tube("Zip", P["chest"] + Vector((0, -0.11, 0.12)), P["pelvis"] + Vector((0, -0.12, 0.0)), 0.005, None, 8, neon)
        for s, x in (("L", 1), ("R", -1)):
            tube("Piping" + s, P["shoulder" + s] + Vector((0, -0.045, 0.02)), P["wrist" + s] + Vector((0, -0.03, 0.02)), 0.004, None, 6, neon)
            tube("Cuff" + s, P["wrist" + s] + (P["elbow" + s] - P["wrist" + s]).normalized() * 0.03, P["wrist" + s], 0.045, 0.045, 14, top)
    if kind == "hood":
        ball("Hood", neck_top + Vector((0, 0.07, 0.03)), (0.13, 0.08, 0.09), top, 16)
    if longcoat:
        # a coat skirt / drape from the waist to the knees (lathe, open at the front for coats)
        seg = 24; bm = bmesh.new(); rings = []
        z0, z1 = P["spine"].z, P["knee" + "L"].z - (0.05 if kind != "drape" else -0.1)
        for k in range(6):
            t = k / 5; z = z0 + (z1 - z0) * t; r = 0.15 + 0.08 * t
            pts = []
            for j in range(seg + 1):
                a = math.radians(-150 + 300 * j / seg) if kind == "coat" else 2 * math.pi * j / seg
                pts.append(bm.verts.new((r * math.sin(a), r * math.cos(a) * 0.8, z)))
            rings.append(pts)
        for A, B in zip(rings, rings[1:]):
            for j in range(seg):
                bm.faces.new((A[j], A[j + 1], B[j + 1], B[j]))
        me = bpy.data.meshes.new("Skirt"); bm.to_mesh(me); bm.free()
        sk = link(bpy.data.objects.new("Coat", me)); sk["bone"] = "Hips"
        sk.modifiers.new("Sol", "SOLIDIFY").thickness = 0.012
        smooth(setmat(sk, top))
        if kind == "drape":       # a poncho-like asymmetric drape over the shoulders
            rbox("DrapeTop", P["chest"] + Vector((0.04, -0.02, 0.05)), (0.42, 0.24, 0.2), 0.08, top, rot=(0, -12, 0))
            tube("DrapeEdge", P["shoulderR"] + Vector((-0.02, -0.12, 0.0)), P["pelvis"] + Vector((0.18, -0.15, -0.05)), 0.005, None, 6, neon)
    # shoes with glowing soles
    for s in ("L", "R"):
        a = P["ankle" + s]
        rbox("Shoe" + s, a + Vector((0, -0.04, -0.05)), (0.1, 0.26, 0.09), 0.035, shoe)
        rbox("Sole" + s, a + Vector((0, -0.04, -0.1)), (0.105, 0.265, 0.018), 0.006, sole)
    # the wrist device on the left wrist: a band and a curved screen
    wl, el = P["wristL"], P["elbowL"]; d = (wl - el).normalized()
    ring("WristBand", wl - d * 0.03, d, 0.04, 0.012, dark)
    sc = rbox("WristScreen", wl - d * 0.03 + Vector((0.0, -0.03, 0.03)), (0.035, 0.012, 0.045), 0.004, screen)
    sc["bone"] = "LeftForeArm"
    return name, P, soft

# ================================================================== ROBOCOP
def robocop(i):
    name = "Robocop" if i == 0 else "Robocop_B"
    H = 1.42
    P = skeleton(H, shoulder=0.3, hip=0.13, hunch=1.0, arm_len=1.25, leg_len=0.88)
    under = mat("RoboUnder", (0.05, 0.05, 0.06), 0.45, 0.6)
    armor = mat("RoboArmor", (0.06, 0.08, 0.18) if i == 0 else (0.14, 0.05, 0.07), 0.28, 0.85, coat=0.5)
    armor2 = mat("RoboArmor2", (0.22, 0.04, 0.06) if i == 0 else (0.05, 0.07, 0.2), 0.3, 0.8, coat=0.5)
    steel = mat("RoboSteel", (0.55, 0.56, 0.6), 0.25, 1.0)
    red = mat("NeonRed", (1.0, 0.08, 0.12), 0.3, emit=(1.0, 0.06, 0.12), strength=8)
    blue = mat("NeonBlue", (0.1, 0.4, 1.0), 0.3, emit=(0.15, 0.45, 1.0), strength=8)
    eye = mat("RoboEye", (1.0, 0.1, 0.2), 0.05, emit=(1.0, 0.12, 0.3), strength=12)
    lens = mat("RoboLens", (0.02, 0.02, 0.03), 0.02, 1.0)
    caps = [(P["pelvis"], P["chest"], 0.16), (P["chest"], P["neck"], 0.18), (P["neck"], P["head"], 0.09)]
    for s in ("L", "R"):
        caps += [(P["shoulder" + s], P["elbow" + s], 0.11), (P["elbow" + s], P["wrist" + s], 0.1), (P["hip" + s], P["knee" + s], 0.12), (P["knee" + s], P["ankle" + s], 0.1)]
    body = metabody("Body", [(P["chest"], 0.3, 0.2, 0.22)], caps, res=0.03, voxel=0.02, decimate=0.35)
    setmat(body, under)
    hc = P["head"]
    # chest, abdomen, back generator
    rbox("Chest", P["chest"] + Vector((0, -0.06, 0.06)), (0.68, 0.42, 0.42), 0.09, armor, rot=(-14, 0, 0))
    rbox("ChestPlate", P["chest"] + Vector((0, -0.28, 0.08)), (0.44, 0.06, 0.3), 0.04, armor2, rot=(-14, 0, 0))
    tube("ChestNeonR", P["chest"] + Vector((-0.2, -0.32, 0.22)), P["chest"] + Vector((-0.05, -0.32, -0.08)), 0.012, None, 8, red)
    tube("ChestNeonB", P["chest"] + Vector((0.2, -0.32, 0.22)), P["chest"] + Vector((0.05, -0.32, -0.08)), 0.012, None, 8, blue)
    for k in range(3):
        rbox("Abs%d" % k, P["spine"] + Vector((0, -0.17, 0.08 - k * 0.11)), (0.36 - k * 0.03, 0.1, 0.09), 0.03, armor)
    rbox("Back", P["chest"] + Vector((0, 0.26, 0.02)), (0.5, 0.2, 0.46), 0.07, armor2)
    for x in (1, -1):
        tube("BackVent%d" % x, P["chest"] + Vector((0.14 * x, 0.37, 0.18)), P["chest"] + Vector((0.14 * x, 0.37, -0.14)), 0.03, None, 10, red if x > 0 else blue)
    rbox("Belt", P["pelvis"] + Vector((0, -0.02, 0.06)), (0.5, 0.36, 0.1), 0.03, under)
    rbox("Groin", P["pelvis"] + Vector((0, -0.16, -0.04)), (0.2, 0.08, 0.16), 0.03, armor)
    # head: small, low between the shoulders, one big eye
    helm = ball("Helm", hc + Vector((0, 0.0, 0.02)), (0.15, 0.17, 0.15), armor, 28)
    rbox("Jaw", hc + Vector((0, -0.08, -0.08)), (0.2, 0.14, 0.1), 0.04, armor2)
    ring("EyeRing", hc + Vector((0, -0.155, 0.03)), (0, -1, 0), 0.075, 0.018, steel, 32)
    ball("Lens", hc + Vector((0, -0.148, 0.03)), (0.07, 0.03, 0.07), lens, 24)
    ball("Iris", hc + Vector((0, -0.17, 0.03)), (0.04, 0.012, 0.04), eye, 20)
    ring("IrisRing", hc + Vector((0, -0.172, 0.03)), (0, -1, 0), 0.055, 0.006, eye, 32)
    tube("HelmNeon", hc + Vector((-0.12, -0.08, 0.12)), hc + Vector((0.12, -0.08, 0.12)), 0.01, None, 8, blue)
    for x in (1, -1): rbox("Ear%d" % x, hc + Vector((0.15 * x, 0.0, 0.02)), (0.05, 0.1, 0.12), 0.02, steel)
    # shoulders: huge pauldrons with neon edges
    for s, x in (("L", 1), ("R", -1)):
        sh = P["shoulder" + s]
        ball("Pauldron" + s, sh + Vector((0.06 * x, 0.0, 0.08)), (0.24, 0.24, 0.2), armor, 24)
        tube("PauldronNeon" + s, sh + Vector((0.02 * x, -0.2, 0.02)), sh + Vector((0.27 * x, -0.06, 0.0)), 0.014, None, 8, red if x > 0 else blue)
        e, w_ = P["elbow" + s], P["wrist" + s]
        tube("UpperArm" + s, sh + (e - sh) * 0.2, e, 0.13, 0.12, 16, armor2)
        ball("Elbow" + s, e, (0.12, 0.12, 0.12), steel, 16)
        tube("Gauntlet" + s, e + (w_ - e) * 0.1, w_, 0.15, 0.17, 18, armor)
        tube("GauntletNeon" + s, e + (w_ - e) * 0.2 + Vector((0, -0.15, 0)), w_ + Vector((0, -0.17, 0)), 0.012, None, 8, blue if x > 0 else red)
        hd = P["hand" + s]
        fist = rbox("Fist" + s, (w_ + hd) / 2, (0.18, 0.2, 0.2), 0.05, under)
        for f in range(4): rbox("Knuckle%d%s" % (f, s), hd + Vector((0.02 * x, -0.07 + f * 0.045, -0.02)), (0.05, 0.04, 0.06), 0.015, steel)
        hp, kn, an = P["hip" + s], P["knee" + s], P["ankle" + s]
        tube("Thigh" + s, hp, kn, 0.16, 0.13, 18, armor)
        ball("Knee" + s, kn + Vector((0, -0.06, 0)), (0.12, 0.1, 0.12), armor2, 16)
        tube("Shin" + s, kn, an + Vector((0, 0, 0.06)), 0.13, 0.12, 18, armor)
        tube("ShinNeon" + s, kn + Vector((0, -0.14, -0.06)), an + Vector((0, -0.13, 0.12)), 0.011, None, 8, red if x > 0 else blue)
        rbox("Boot" + s, an + Vector((0, -0.07, -0.08)), (0.22, 0.38, 0.16), 0.05, under)
        for t in (-1, 0, 1): rbox("Claw%d%s" % (t, s), an + Vector((t * 0.06, -0.27, -0.12)), (0.05, 0.1, 0.06), 0.02, steel)
    # weapons: a shock baton in the right hand, a metal bat in the left
    hr, hl = P["handR"], P["handL"]
    A, B = hr + Vector((0, 0.05, 0.08)), hr + Vector((-0.05, -0.1, -0.85))
    bt = tube("Baton", A, B, 0.03, 0.03, 12, steel); bt["bone"] = "RightHand"
    for k in range(3):
        r_ = ring("BatonCoil%d" % k, A + (B - A) * (0.75 + k * 0.08), B - A, 0.035, 0.008, blue, 16)
        r_["bone"] = "RightHand"
    tip = ball("BatonTip", B, (0.035, 0.035, 0.035), blue, 12); tip["bone"] = "RightHand"
    bat = tube("Bat", hl + Vector((0, 0.04, 0.06)), hl + Vector((0.08, -0.15, -0.95)), 0.022, 0.05, 14, steel); bat["bone"] = "LeftHand"
    return name, P, [body]

# ================================================================== build, export
if KIND == "robocop": name, P, soft = robocop(IDX)
else: name, P, soft = citizen(IDX)
rig = rig_figure(P, soft, name)
faces = sum(len(o.data.polygons) for o in col.objects if o.type == "MESH")
print("FIGURE %s faces=%d" % (name, faces))
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(HERE, "people_%s.blend" % name))
bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, name + ".fbx"), use_selection=False, apply_scale_options="FBX_SCALE_UNITS",
                         add_leaf_bones=False, bake_anim=False, mesh_smooth_type="FACE")

if RENDER:
    scene.render.engine = "BLENDER_EEVEE"
    scene.render.resolution_x, scene.render.resolution_y = 900, 1200
    w = bpy.data.worlds.new("W"); scene.world = w; w.use_nodes = True
    w.node_tree.nodes["Background"].inputs["Color"].default_value = (0.01, 0.015, 0.03, 1)
    w.node_tree.nodes["Background"].inputs["Strength"].default_value = 1.0
    bpy.ops.mesh.primitive_plane_add(size=40, location=(0, 0, 0)); setmat(bpy.context.active_object, mat("Floor", (0.05, 0.05, 0.06), 0.3))
    for nm, loc, en, c in (("Key", (-2.5, -3, 3), 400, (0.6, 0.8, 1.0)), ("Rim", (2.5, 2, 3), 500, (0.3, 0.6, 1.0)), ("Fill", (2, -3, 1.5), 150, (1, 0.7, 0.5))):
        ld = bpy.data.lights.new(nm, "AREA"); ld.energy = en; ld.color = c; ld.size = 2
        lo = link(bpy.data.objects.new(nm, ld)); lo.location = loc
        lo.rotation_euler = (Vector((0, 0, 1.0)) - Vector(loc)).to_track_quat("-Z", "Y").to_euler()
    hgt = P["head"].z + 0.2
    cam = link(bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam"))); cam.data.lens = 50
    cam.location = (1.4 * hgt / 1.9, -4.2 * hgt / 1.9, hgt * 0.6)
    cam.rotation_euler = (Vector((0, 0, hgt * 0.5)) - cam.location).to_track_quat("-Z", "Y").to_euler()
    scene.camera = cam
    scene.render.filepath = os.path.join(OUT, "fig_" + name + ".png")
    bpy.ops.render.render(write_still=True)
print("DONE")
