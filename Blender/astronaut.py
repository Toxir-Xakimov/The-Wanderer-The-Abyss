# Wanderer: realistic EVA suit for the player and the crew (Blender 5.3, run headless):
#   blender -b -P astronaut.py -- [crew_index 0..4] [render]
# Workflow (On Mars 3D): reference (NASA xEMU / Axiom AxEMU style suits) -> context (Unity, real-time, ~25k tris,
# rigged, seen close up in cutscenes) -> primary forms (proportions, silhouette) -> secondary (joints, pack, helmet)
# -> tertiary (bearings, hoses, straps, patches, fabric wrinkles) -> polish / look dev (render check).
import bpy, bmesh, math, os, sys
from mathutils import Vector, Quaternion, Matrix

ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
CREW = int(ARGS[0]) if ARGS else 0
RENDER = "render" in ARGS
HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "out"); os.makedirs(OUT, exist_ok=True)
# player, Voss (pilot), Sato (medic), Okafor (engineer), Brandt (botanist): the stripe colour on arms, legs, helmet
CREW_NAMES = ["Player", "Voss", "Sato", "Okafor", "Brandt"]
CREW_COL = [(0.85, 0.42, 0.08), (0.08, 0.28, 0.8), (0.75, 0.06, 0.08), (0.95, 0.72, 0.05), (0.12, 0.55, 0.18)]
ACC = CREW_COL[CREW]

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
col = scene.collection

# ------------------------------------------------------------------ helpers
def link(ob): col.objects.link(ob); return ob

def mat(name, base, rough=0.5, metal=0.0, sheen=0.0, bump=None, emit=None, coat=0.0, alpha=1.0):
    m = bpy.data.materials.new(name); m.use_nodes = True
    nt = m.node_tree; b = nt.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = (*base, 1)
    b.inputs["Roughness"].default_value = rough
    b.inputs["Metallic"].default_value = metal
    if sheen: b.inputs["Sheen Weight"].default_value = sheen
    if coat: b.inputs["Coat Weight"].default_value = coat
    if emit: b.inputs["Emission Color"].default_value = (*emit, 1); b.inputs["Emission Strength"].default_value = 4.0
    if alpha < 1: b.inputs["Alpha"].default_value = alpha
    if bump:
        # fabric: fine weave + soft folds, and a little grime in the creases (layer, layer, layer)
        tc = nt.nodes.new("ShaderNodeTexCoord")
        n1 = nt.nodes.new("ShaderNodeTexNoise"); n1.inputs["Scale"].default_value = bump[0]; n1.inputs["Detail"].default_value = 8
        n2 = nt.nodes.new("ShaderNodeTexNoise"); n2.inputs["Scale"].default_value = bump[1]; n2.inputs["Detail"].default_value = 4; n2.inputs["Distortion"].default_value = 1.5
        nt.links.new(tc.outputs["Object"], n1.inputs["Vector"]); nt.links.new(tc.outputs["Object"], n2.inputs["Vector"])
        mix = nt.nodes.new("ShaderNodeMath"); mix.operation = "ADD"
        nt.links.new(n1.outputs["Fac"], mix.inputs[0]); nt.links.new(n2.outputs["Fac"], mix.inputs[1])
        bn = nt.nodes.new("ShaderNodeBump"); bn.inputs["Strength"].default_value = bump[2]; bn.inputs["Distance"].default_value = 0.004
        nt.links.new(mix.outputs[0], bn.inputs["Height"]); nt.links.new(bn.outputs["Normal"], b.inputs["Normal"])
        ramp = nt.nodes.new("ShaderNodeValToRGB")
        ramp.color_ramp.elements[0].position = 0.35; ramp.color_ramp.elements[0].color = (base[0] * 0.72, base[1] * 0.7, base[2] * 0.66, 1)
        ramp.color_ramp.elements[1].position = 0.7; ramp.color_ramp.elements[1].color = (*base, 1)
        nt.links.new(n2.outputs["Fac"], ramp.inputs["Fac"]); nt.links.new(ramp.outputs["Color"], b.inputs["Base Color"])
    return m

# 2303 suit (owner's picture 4): grey soft suit, white shell, neon cyan / violet light lines, gold visor, winged jetpack
FABRIC = mat("SuitFabric", (0.58, 0.6, 0.64), 0.8, sheen=0.35, bump=(240, 9, 0.12))
SHELL = mat("SuitShell", (0.9, 0.9, 0.88), 0.32, coat=0.4)
METAL = mat("SuitMetal", (0.5, 0.52, 0.55), 0.38, metal=1.0)
DARK = mat("SuitDark", (0.05, 0.05, 0.055), 0.55)
RUBBER = mat("SuitRubber", (0.09, 0.09, 0.1), 0.7, bump=(60, 14, 0.2))
STRIPE = mat("SuitStripe", ACC, 0.6, sheen=0.3, bump=(240, 9, 0.1))
VISOR = mat("SuitVisor", (1.0, 0.72, 0.32), 0.04, metal=1.0, coat=1.0)
LAMP = mat("SuitLamp", (0.9, 0.95, 1.0), 0.2, emit=(0.85, 0.92, 1.0))
LED = mat("SuitLed", (0.1, 0.9, 0.4), 0.3, emit=(0.1, 1.0, 0.45))
NEON_C = mat("SuitNeonCyan", (0.3, 0.9, 1.0), 0.3, emit=(0.2, 0.85, 1.0))
NEON_V = mat("SuitNeonViolet", (0.6, 0.3, 1.0), 0.3, emit=(0.55, 0.25, 1.0))

def setmat(ob, m):
    ob.data.materials.clear(); ob.data.materials.append(m); return ob

def smooth(ob, angle=40):
    for p in ob.data.polygons: p.use_smooth = True
    try: ob.data.set_sharp_from_angle(angle=math.radians(angle))
    except Exception: pass
    return ob

def apply_mods(ob):
    bpy.ops.object.select_all(action="DESELECT"); ob.select_set(True); bpy.context.view_layer.objects.active = ob
    bpy.ops.object.convert(target="MESH")
    return ob

def capsule_between(name, a, b, r0, r1=None, seg=20, m=None):
    """A tapered tube from a to b (a joint ring, a hose, a strap)."""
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
    bev = ob.modifiers.new("Bev", "BEVEL"); bev.width = min(r0, 0.01) * 0.5; bev.segments = 2
    if m: setmat(ob, m)
    return smooth(ob)

def ring(name, center, axis, R, r, m, seg=36):
    bpy.ops.mesh.primitive_torus_add(major_radius=R, minor_radius=r, major_segments=seg, minor_segments=10)
    ob = bpy.context.active_object; ob.name = name
    ob.rotation_mode = "QUATERNION"; ob.rotation_quaternion = Vector((0, 0, 1)).rotation_difference(Vector(axis).normalized())
    ob.location = center
    return smooth(setmat(ob, m))

def rbox(name, center, size, bevel, m, rot=(0, 0, 0)):
    bpy.ops.mesh.primitive_cube_add(size=1)
    ob = bpy.context.active_object; ob.name = name
    ob.scale = size; ob.location = center; ob.rotation_euler = [math.radians(x) for x in rot]
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    bv = ob.modifiers.new("Bev", "BEVEL"); bv.width = bevel; bv.segments = 4; bv.limit_method = "NONE"
    ob.modifiers.new("WN", "WEIGHTED_NORMAL").keep_sharp = True
    return smooth(setmat(ob, m), 60)

# ------------------------------------------------------------------ the skeleton (A-pose, metres, Z up, facing -Y)
J = {
    "pelvis": (0, 0.0, 0.98), "spine": (0, 0.0, 1.16), "chest": (0, 0.0, 1.36), "neck": (0, 0.0, 1.56), "head": (0, 0.0, 1.72),
}
for s, x in (("L", 1), ("R", -1)):
    J["shoulder" + s] = (0.2 * x, 0.0, 1.47)
    J["elbow" + s] = (0.38 * x, 0.02, 1.2)
    J["wrist" + s] = (0.52 * x, -0.02, 0.97)
    J["hand" + s] = (0.58 * x, -0.04, 0.87)
    J["hip" + s] = (0.11 * x, 0.0, 0.95)
    J["knee" + s] = (0.13 * x, -0.02, 0.53)
    J["ankle" + s] = (0.13 * x, 0.02, 0.11)
    J["toe" + s] = (0.13 * x, -0.13, 0.04)
P = {k: Vector(v) for k, v in J.items()}

# ------------------------------------------------------------------ primary forms: the soft suit (metaballs -> voxel remesh)
mb = bpy.data.metaballs.new("SuitMB"); mb.resolution = 0.02; mb.threshold = 0.6
mbo = link(bpy.data.objects.new("SuitMB", mb))
K = 1.6
def ell(c, sx, sy, sz, stiff=2.0):
    e = mb.elements.new(type="ELLIPSOID"); e.co = c; e.size_x, e.size_y, e.size_z = sx, sy, sz; e.radius = K; e.stiffness = stiff
def cap(a, b, r, stiff=2.0):
    a, b = Vector(a), Vector(b); d = b - a
    e = mb.elements.new(type="CAPSULE"); e.co = (a + b) / 2; e.radius = r * K; e.size_x = d.length / 2; e.stiffness = stiff
    e.rotation = Vector((1, 0, 0)).rotation_difference(d.normalized())

ell((0, 0.0, 1.33), 0.165, 0.115, 0.15)          # upper torso under the hard upper torso shell
ell((0, 0.0, 1.13), 0.145, 0.105, 0.12)          # waist
ell((0, 0.0, 0.97), 0.155, 0.11, 0.09)           # brief / hips
for s, x in (("L", 1), ("R", -1)):
    cap(P["shoulder" + s] + Vector((-0.03 * x, 0, -0.02)), P["elbow" + s], 0.072)          # upper arm, puffy
    cap(P["elbow" + s], P["wrist" + s], 0.06)
    cap(P["hip" + s] + Vector((0, 0, 0.03)), P["knee" + s], 0.09)
    cap(P["knee" + s], P["ankle" + s] + Vector((0, 0, 0.06)), 0.072)
    ell(P["knee" + s] + Vector((0, -0.01, 0)), 0.055, 0.055, 0.05)                     # knee bulk
    ell(P["elbow" + s], 0.045, 0.045, 0.045)
bpy.ops.object.select_all(action="DESELECT"); mbo.select_set(True); bpy.context.view_layer.objects.active = mbo
bpy.ops.object.convert(target="MESH")
body = bpy.context.active_object; body.name = "SuitBody"
rm = body.modifiers.new("R", "REMESH"); rm.mode = "VOXEL"; rm.voxel_size = 0.008; apply_mods(body)
cs = body.modifiers.new("S", "CORRECTIVE_SMOOTH"); cs.iterations = 8; cs.factor = 0.5; apply_mods(body)

# secondary: soft fabric folds - ring-shaped wrinkles at the joints (sculpt-like displacement along the limbs)
bm = bmesh.new(); bm.from_mesh(body.data); bm.normal_update()
def seg_t(p, a, b):
    ab = b - a; t = max(0.0, min(1.0, (p - a).dot(ab) / ab.length_squared)); return t, (a + ab * t - p).length
for v in bm.verts:
    p = v.co; off = 0.0
    for s in ("L", "R"):
        for a, b, n, amp in (("shoulder", "elbow", 5, 0.004), ("elbow", "wrist", 4, 0.0035), ("hip", "knee", 5, 0.0045), ("knee", "ankle", 4, 0.004)):
            t, dist = seg_t(p, P[a + s], P[b + s])
            if dist < 0.12:
                # folds bunch up near the joints, flatter mid-limb
                near = max(math.exp(-((t - 1.0) / 0.16) ** 2), math.exp(-(t / 0.12) ** 2))
                ang = math.atan2(p.y - (P[a + s].y), p.x - (P[a + s].x))
                wob = math.sin(ang * 3 + t * 11) * 0.5 + math.sin(ang * 5 - t * 7) * 0.3      # folds aren't perfect rings
                off += (math.sin(t * n * math.pi * 2 + wob) * (0.15 + near * 1.6) + math.sin(t * 31 + ang * 2) * 0.25) * amp
    if abs(p.z - 1.06) < 0.08 and abs(p.x) < 0.2:      # waist bearing folds
        off += math.sin(p.z * 160) * 0.003
    v.co += v.normal * off
bm.to_mesh(body.data); bm.free()
dec = body.modifiers.new("D", "DECIMATE"); dec.ratio = 0.22; apply_mods(body)
smooth(setmat(body, FABRIC), 180)
BODY_V = [v.co.copy() for v in body.data.vertices]
def fit(c, axis, fallback):
    c = Vector(c); axis = Vector(axis).normalized(); rs = []
    for v in BODY_V:
        d = v - c; h = d.dot(axis)
        if abs(h) < 0.012:
            r = (d - axis * h).length
            if r < 0.16: rs.append(r)
    return min(sorted(rs)[len(rs) * 3 // 4], fallback * 1.08) if len(rs) > 6 else fallback   # never grab the torso

# ------------------------------------------------------------------ hard upper torso, waist bearing, brief
bpy.ops.mesh.primitive_uv_sphere_add(segments=48, ring_count=24, radius=1)
hut = bpy.context.active_object; hut.name = "HardTorso"
hut.scale = (0.235, 0.17, 0.215); hut.location = (0, 0.0, 1.37)
bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
bm = bmesh.new(); bm.from_mesh(hut.data)
for v in list(bm.verts):
    if v.co.z < -0.13: bm.verts.remove(v)            # open at the waist
bm.to_mesh(hut.data); bm.free()
sol = hut.modifiers.new("Sol", "SOLIDIFY"); sol.thickness = 0.012
hut.modifiers.new("Sub", "SUBSURF").levels = 1
setmat(smooth(hut), SHELL)
ring("WaistBearing", (0, 0, 1.24), (0, 0, 1), 0.185, 0.016, METAL, 48)
ring("NeckRing", P["neck"] + Vector((0, 0.005, 0.0)), (0, 0.15, 1), 0.13, 0.022, METAL, 48)
ring("NeckSeal", P["neck"] + Vector((0, 0.005, -0.018)), (0, 0.15, 1), 0.118, 0.014, NEON_C, 48)

# shoulder / arm / wrist / leg bearings (secondary), crew stripes on upper arm and thigh
for s, x in (("L", 1), ("R", -1)):
    d = (P["elbow" + s] - P["shoulder" + s]).normalized()
    c = P["shoulder" + s] + d * 0.24; ring("ShoulderBearing" + s, c, d, fit(c, d, 0.07) + 0.002, 0.011, METAL)
    c = P["shoulder" + s] + d * 0.13; ring("ArmStripe" + s, c, d, fit(c, d, 0.07) - 0.001, 0.008, NEON_C)
    c = P["shoulder" + s] + d * 0.16; ring("ArmStripe2" + s, c, d, fit(c, d, 0.07) - 0.001, 0.006, NEON_V)
    d2 = (P["hand" + s] - P["wrist" + s]).normalized()
    ring("WristRing" + s, P["wrist" + s], d2, fit(P["wrist" + s] - d2 * 0.03, d2, 0.05) + 0.004, 0.014, METAL)
    ring("WristRingC" + s, P["wrist" + s] - d2 * 0.02, d2, fit(P["wrist" + s] - d2 * 0.03, d2, 0.05) + 0.004, 0.007, NEON_C)
    dl = (P["knee" + s] - P["hip" + s]).normalized()
    c = P["hip" + s] + dl * 0.08; ring("ThighBearing" + s, c, dl, fit(c, dl, 0.085) + 0.002, 0.012, METAL)
    c = P["hip" + s] + dl * 0.22; ring("ThighStripe" + s, c, dl, fit(c, dl, 0.085) - 0.001, 0.008, NEON_V)
    dk = (P["ankle" + s] - P["knee" + s]).normalized()
    c = P["ankle" + s] - dk * 0.1; ring("BootCuff" + s, c, dk, fit(c, dk, 0.07) + 0.004, 0.014, METAL)
    # knee pads
    kp = rbox("KneePad" + s, P["knee" + s] + Vector((0, -0.08, 0.01)), (0.095, 0.03, 0.11), 0.012, SHELL, rot=(8, 0, 0))
    # gloves: palm block + fingers + thumb (tertiary)
    hdir = (P["hand" + s] - P["wrist" + s]).normalized()
    side = Vector((x, 0, 0))
    palm = rbox("Palm" + s, P["wrist" + s] + hdir * 0.06, (0.055, 0.1, 0.095), 0.024, RUBBER)
    palm.rotation_mode = "QUATERNION"; palm.rotation_quaternion = Vector((0, 0, -1)).rotation_difference(hdir)
    for f in range(4):
        base = P["wrist" + s] + hdir * 0.1 + Vector((0, -0.036 + f * 0.024, 0))
        L = 0.075 - abs(f - 1.5) * 0.01
        mid = base + hdir * L * 0.55 + Vector((-0.004 * x, -0.01, 0))
        capsule_between("FingerA%d%s" % (f, s), base, mid, 0.013, 0.012, 12, RUBBER)
        capsule_between("FingerB%d%s" % (f, s), mid, mid + hdir * L * 0.45 + Vector((-0.012 * x, -0.006, 0)), 0.012, 0.0105, 12, RUBBER)
    tb = P["wrist" + s] + hdir * 0.05 + Vector((-0.02 * x, -0.05, 0))
    capsule_between("Thumb" + s, tb, tb + Vector((0.005 * x, -0.035, -0.035)), 0.015, 0.012, 12, RUBBER)
    # boots: sole, toe cap, heel, upper (tertiary: tread band)
    a = P["ankle" + s]
    rbox("BootUpper" + s, a + Vector((0, 0.0, 0.0)), (0.135, 0.17, 0.17), 0.045, SHELL)
    rbox("BootToe" + s, a + Vector((0, -0.105, -0.045)), (0.128, 0.17, 0.09), 0.04, SHELL)
    rbox("BootSole" + s, a + Vector((0, -0.05, -0.098)), (0.142, 0.3, 0.032), 0.012, RUBBER)
    rbox("BootStrap" + s, a + Vector((0, -0.04, 0.02)), (0.14, 0.03, 0.05), 0.01, STRIPE)
    rbox("BootGlow" + s, a + Vector((0, -0.05, -0.08)), (0.146, 0.304, 0.006), 0.002, NEON_C)
    # light lines down the outside of each limb segment (sunk a little into the fabric so they never float)
    for a_, b_, fb, mm in (("shoulder", "elbow", 0.07, NEON_C), ("elbow", "wrist", 0.06, NEON_C), ("hip", "knee", 0.085, NEON_V), ("knee", "ankle", 0.072, NEON_C)):
        pa, pb = P[a_ + s], P[b_ + s]; dd = (pb - pa).normalized()
        qa, qb = pa + dd * 0.07, pb - dd * 0.06
        outv = Vector((x, 0, 0)); outv = (outv - dd * outv.dot(dd)).normalized()
        r = min(fit(qa, dd, fb), fit(qb, dd, fb), fit((qa + qb) / 2, dd, fb)) - 0.002
        capsule_between("LightLine%s%s" % (a_, s), qa + outv * r, qb + outv * r, 0.0055, 0.0055, 10, mm)

# ------------------------------------------------------------------ helmet: shell, gold visor, lamps, camera
H = P["head"] + Vector((0, -0.005, -0.025))
bpy.ops.mesh.primitive_uv_sphere_add(segments=64, ring_count=32, radius=0.165, location=H)
helm = bpy.context.active_object; helm.name = "HelmetShell"
helm.scale = (1.0, 1.04, 1.06)
bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
bm = bmesh.new(); bm.from_mesh(helm.data)
for v in list(bm.verts):
    c = v.co
    if c.z < -0.125 or (c.y < -0.04 and -0.085 < c.z < 0.1): bm.verts.remove(v)      # neck opening + face opening
bm.to_mesh(helm.data); bm.free()
helm.modifiers.new("Sol", "SOLIDIFY").thickness = 0.01
helm.modifiers.new("Sub", "SUBSURF").levels = 1
setmat(smooth(helm), SHELL)
bpy.ops.mesh.primitive_uv_sphere_add(segments=64, ring_count=32, radius=0.158, location=H)
vis = bpy.context.active_object; vis.name = "Visor"
vis.scale = (1.0, 1.05, 1.06)
bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
bm = bmesh.new(); bm.from_mesh(vis.data)
for v in list(bm.verts):
    c = v.co
    if not (c.y < -0.03 and -0.095 < c.z < 0.11): bm.verts.remove(v)
bm.to_mesh(vis.data); bm.free()
vis.modifiers.new("Sol", "SOLIDIFY").thickness = 0.004
setmat(smooth(vis), VISOR)
# visor frame + helmet stripe + lamps either side (tertiary)
for x in (1, -1):
    rbox("HelmetLamp%d" % x, H + Vector((0.15 * x, -0.04, 0.06)), (0.035, 0.07, 0.04), 0.01, DARK)
    rbox("HelmetLampLens%d" % x, H + Vector((0.15 * x, -0.077, 0.06)), (0.028, 0.006, 0.03), 0.004, LAMP)
rbox("HelmetCam", H + Vector((0.13, 0.0, 0.11)), (0.03, 0.05, 0.03), 0.008, DARK)
bpy.ops.mesh.primitive_uv_sphere_add(segments=32, ring_count=16, radius=0.166, location=H)
stripe = bpy.context.active_object; stripe.name = "HelmetStripe"
stripe.scale = (1.0, 1.04, 1.06); bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
bm = bmesh.new(); bm.from_mesh(stripe.data)
for v in list(bm.verts):
    c = v.co
    if abs(c.x) > 0.018 or c.z < 0.05 or c.y < -0.12: bm.verts.remove(v)
bm.to_mesh(stripe.data); bm.free()
setmat(smooth(stripe), STRIPE)

# ------------------------------------------------------------------ life support backpack (PLSS) + chest display unit
# the jetpack: a sleek core, two thrusters with glowing nozzles, swept wings and fins with neon edges
rbox("Backpack", (0, 0.235, 1.31), (0.34, 0.16, 0.5), 0.06, SHELL)
rbox("BackpackSpine", (0, 0.318, 1.3), (0.12, 0.02, 0.42), 0.008, DARK)
rbox("PackSpineGlow", (0, 0.329, 1.3), (0.014, 0.004, 0.38), 0.002, NEON_C)
for x in (1, -1):
    bpy.ops.mesh.primitive_cylinder_add(vertices=24, radius=0.056, depth=0.34, location=(0.125 * x, 0.305, 1.16))
    setmat(smooth(bpy.context.active_object), METAL); bpy.context.active_object.name = "PackThruster%d" % x
    bpy.ops.mesh.primitive_cone_add(vertices=24, radius1=0.066, radius2=0.05, depth=0.07, location=(0.125 * x, 0.305, 0.955))
    setmat(smooth(bpy.context.active_object), DARK); bpy.context.active_object.name = "PackNozzle%d" % x
    bpy.ops.mesh.primitive_cylinder_add(vertices=24, radius=0.046, depth=0.006, location=(0.125 * x, 0.305, 0.918))
    setmat(bpy.context.active_object, NEON_C); bpy.context.active_object.name = "PackNozzleGlow%d" % x
    ring("PackThrusterRing%d" % x, (0.125 * x, 0.305, 1.27), (0, 0, 1), 0.058, 0.006, NEON_V, 24)
    for nm, c, size, ang in (("PackWing", (0.33 * x, 0.31, 1.47), (0.4, 0.014, 0.095), -24 * x), ("PackFin", (0.25 * x, 0.31, 1.13), (0.22, 0.012, 0.07), 26 * x)):
        wing = rbox(nm + str(x), c, size, 0.005, SHELL, rot=(0, ang, 0))
        for v in wing.data.vertices:                                   # a swept blade: the lower edge rises towards the tip
            u = max(0.0, v.co.x * x / (size[0] * 0.5))
            if v.co.z < 0: v.co.z *= 1 - 0.8 * u
            v.co.y *= 1 - 0.5 * u
        th = math.radians(ang); off = size[2] * 0.5 + 0.002
        rbox(nm + "Glow" + str(x), (c[0] + off * math.sin(th), c[1], c[2] + off * math.cos(th)), (size[0] * 0.96, 0.016, 0.008), 0.002, NEON_V if nm == "PackWing" else NEON_C, rot=(0, ang, 0))
rbox("PackStripe", (0, 0.316, 1.53), (0.2, 0.006, 0.026), 0.003, STRIPE)
# chest: a V of light on the hard torso, either side of the display unit
for x in (1, -1):
    pts = []
    for i in range(7):
        t = i / 6; px, pz = 0.16 * x + (0.035 * x - 0.16 * x) * t, 1.5 + (1.21 - 1.5) * t
        q = 1 - (px / 0.235) ** 2 - ((pz - 1.37) / 0.215) ** 2
        pts.append(Vector((px, -0.17 * math.sqrt(max(q, 0.0)) - 0.011, pz)))
    cu = bpy.data.curves.new("ChestLight%d" % x, "CURVE"); cu.dimensions = "3D"; cu.bevel_depth = 0.0055; cu.bevel_resolution = 2
    sp = cu.splines.new("NURBS"); sp.points.add(len(pts) - 1); sp.use_endpoint_u = True; sp.order_u = 3
    for i, p in enumerate(pts): sp.points[i].co = (*p, 1)
    co = link(bpy.data.objects.new("ChestLight%d" % x, cu)); cu.materials.append(NEON_C if x > 0 else NEON_V)
    apply_mods(co)
rbox("ChestUnit", (0, -0.2, 1.32), (0.2, 0.07, 0.12), 0.015, SHELL, rot=(-12, 0, 0))
rbox("ChestScreen", (0, -0.237, 1.335), (0.11, 0.006, 0.05), 0.004, mat("Screen", (0.02, 0.05, 0.06), 0.1, emit=(0.15, 0.55, 0.7)), rot=(-12, 0, 0))
for i, x in enumerate((-0.07, -0.045, 0.045, 0.07)):
    bpy.ops.mesh.primitive_cylinder_add(vertices=16, radius=0.009, depth=0.012, location=(x, -0.239, 1.29), rotation=(math.radians(78), 0, 0))
    setmat(smooth(bpy.context.active_object), METAL if i % 2 else DARK)
rbox("ChestLed", (0.08, -0.238, 1.36), (0.008, 0.004, 0.008), 0.002, LED)
# umbilical hoses from the chest unit round to the pack (tertiary)
for x in (1, -1):
    pts = [Vector((0.07 * x, -0.225, 1.27)), Vector((0.19 * x, -0.19, 1.2)), Vector((0.245 * x, -0.02, 1.18)), Vector((0.21 * x, 0.17, 1.22))]
    cu = bpy.data.curves.new("Hose%d" % x, "CURVE"); cu.dimensions = "3D"; cu.bevel_depth = 0.011; cu.bevel_resolution = 3
    sp = cu.splines.new("NURBS"); sp.points.add(len(pts) - 1); sp.use_endpoint_u = True; sp.order_u = 3
    for i, p in enumerate(pts): sp.points[i].co = (*p, 1)
    ho = link(bpy.data.objects.new("Hose%d" % x, cu)); cu.materials.append(DARK)
    apply_mods(ho)
# name patch + flag-style mission patch
rbox("NamePatch", (-0.11, -0.175, 1.44), (0.07, 0.004, 0.028), 0.003, DARK, rot=(-14, 0, 8))
rbox("MissionPatch", (0.235, 0.0, 1.39), (0.004, 0.06, 0.06), 0.003, STRIPE)

# ------------------------------------------------------------------ rig (Mixamo-style bone names, so animations fit)
arm = bpy.data.armatures.new("SuitRig"); rig = link(bpy.data.objects.new("SuitRig", arm))
bpy.context.view_layer.objects.active = rig; bpy.ops.object.mode_set(mode="EDIT")
def bone(name, a, b, parent=None, conn=False):
    e = arm.edit_bones.new(name); e.head = P[a] if isinstance(a, str) else a; e.tail = P[b] if isinstance(b, str) else b
    if parent: e.parent = arm.edit_bones[parent]; e.use_connect = conn
    return e
bone("Hips", "pelvis", "spine")
bone("Spine", "spine", "chest", "Hips", True)
bone("Spine1", "chest", "neck", "Spine", True)
bone("Neck", "neck", "head", "Spine1", True)
bone("Head", "head", P["head"] + Vector((0, 0, 0.16)), "Neck", True)
for s, nm in (("L", "Left"), ("R", "Right")):
    bone(nm + "Shoulder", P["chest"] + Vector((0.05 * (1 if s == "L" else -1), 0, 0.1)), "shoulder" + s, "Spine1")
    bone(nm + "Arm", "shoulder" + s, "elbow" + s, nm + "Shoulder", True)
    bone(nm + "ForeArm", "elbow" + s, "wrist" + s, nm + "Arm", True)
    bone(nm + "Hand", "wrist" + s, "hand" + s, nm + "ForeArm", True)
    bone(nm + "UpLeg", "hip" + s, "knee" + s, "Hips")
    bone(nm + "Leg", "knee" + s, "ankle" + s, nm + "UpLeg", True)
    bone(nm + "Foot", "ankle" + s, "toe" + s, nm + "Leg", True)
bpy.ops.object.mode_set(mode="OBJECT")

# soft body: automatic weights; hard pieces: parented to the bone they ride on
bpy.ops.object.select_all(action="DESELECT"); body.select_set(True); rig.select_set(True); bpy.context.view_layer.objects.active = rig
bpy.ops.object.parent_set(type="ARMATURE_AUTO")
def nearest_bone(ob):
    c = sum((ob.matrix_world @ Vector(b) for b in ob.bound_box), Vector()) / 8
    best, bd = None, 9e9
    for b in arm.bones:
        h, t = rig.matrix_world @ b.head_local, rig.matrix_world @ b.tail_local
        _, dist = seg_t(c, h, t)
        if dist < bd: best, bd = b.name, dist
    n = ob.name
    if n.startswith(("Helmet", "Visor")): return "Head"
    if n.startswith(("Backpack", "Pack", "Chest", "Hose", "Name", "HardTorso", "Neck", "Mission")): return "Spine1"
    if n.startswith("WaistBearing"): return "Spine"
    return best
for ob in list(col.objects):
    if ob.type != "MESH" or ob in (body,): continue
    apply_mods(ob)
    bn = nearest_bone(ob)
    mw = ob.matrix_world.copy()
    ob.parent = rig; ob.parent_type = "BONE"; ob.parent_bone = bn
    ob.matrix_world = mw

# join the rigid parts per bone so the model stays light (a handful of objects instead of a hundred)
groups = {}
for ob in list(col.objects):
    if ob.type == "MESH" and ob.parent_type == "BONE": groups.setdefault(ob.parent_bone, []).append(ob)
for bn, obs in groups.items():
    bpy.ops.object.select_all(action="DESELECT")
    for o in obs: o.select_set(True)
    bpy.context.view_layer.objects.active = obs[0]
    if len(obs) > 1: bpy.ops.object.join()
    bpy.context.active_object.name = "Suit_" + bn

tris = sum(len(o.data.polygons) for o in col.objects if o.type == "MESH")
print("ASTRONAUT %s faces=%d objects=%d" % (CREW_NAMES[CREW], tris, len([o for o in col.objects if o.type == 'MESH'])))

# ------------------------------------------------------------------ save + export for Unity
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(HERE, "Astronaut_%s.blend" % CREW_NAMES[CREW]))
bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, "Astronaut_%s.fbx" % CREW_NAMES[CREW]), use_selection=False,
                         apply_scale_options="FBX_SCALE_UNITS", add_leaf_bones=False, bake_anim=False, mesh_smooth_type="FACE")

# ------------------------------------------------------------------ look dev: a studio render to check shading
if RENDER:
    scene.render.engine = "BLENDER_EEVEE"
    scene.render.resolution_x, scene.render.resolution_y = 1280, 1280
    scene.render.film_transparent = False
    w = bpy.data.worlds.new("W"); scene.world = w; w.use_nodes = True
    sky = w.node_tree.nodes.new("ShaderNodeTexSky")
    try: sky.sky_type = "MULTIPLE_SCATTERING"
    except Exception: pass
    w.node_tree.links.new(sky.outputs["Color"], w.node_tree.nodes["Background"].inputs["Color"])
    w.node_tree.nodes["Background"].inputs["Strength"].default_value = 0.12
    bpy.ops.mesh.primitive_plane_add(size=20, location=(0, 0, 0)); setmat(bpy.context.active_object, mat("Floor", (0.08, 0.075, 0.07), 0.6))
    def light(kind, loc, energy, size, col_=(1, 1, 1)):
        ld = bpy.data.lights.new(kind + str(loc), kind); ld.energy = energy; ld.color = col_
        if kind == "AREA": ld.size = size
        lo = link(bpy.data.objects.new(ld.name, ld)); lo.location = loc
        lo.rotation_euler = (Vector((0, 0, 1.2)) - Vector(loc)).to_track_quat("-Z", "Y").to_euler()
    light("AREA", (-1.6, -2.2, 2.6), 420, 2.5, (1, 0.96, 0.9))     # key
    light("AREA", (2.4, -1.0, 1.6), 90, 3.0, (0.75, 0.85, 1.0))   # fill
    light("AREA", (0.5, 2.5, 2.4), 450, 1.5, (0.9, 0.95, 1.0))     # rim
    cam = link(bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam"))); cam.data.lens = 70
    for name, loc in (("front", (1.5, -3.4, 1.45)), ("back", (-1.9, 3.0, 1.55)), ("helmet", (0.45, -0.9, 1.78))):
        cam.location = loc
        tgt = Vector((0, 0, 1.72 if name == "helmet" else 1.0))
        cam.rotation_euler = (tgt - Vector(loc)).to_track_quat("-Z", "Y").to_euler()
        cam.data.lens = 90 if name == "helmet" else 62
        scene.camera = cam
        scene.render.filepath = os.path.join(OUT, "astronaut_%s_%s.png" % (CREW_NAMES[CREW], name))
        bpy.ops.render.render(write_still=True)
    # rig check: a pose
    rig.data.pose_position = "POSE"
    pb = rig.pose.bones
    for nm, axis, ang in (("LeftArm", "X", -70), ("RightArm", "X", 40), ("LeftForeArm", "X", -50), ("RightUpLeg", "X", -45), ("RightLeg", "X", 60), ("Spine1", "Z", 15)):
        pb[nm].rotation_mode = "XYZ"; setattr(pb[nm].rotation_euler, axis.lower(), math.radians(ang))
    cam.location = (1.5, -3.4, 1.45); cam.data.lens = 62
    cam.rotation_euler = (Vector((0, 0, 1.0)) - cam.location).to_track_quat("-Z", "Y").to_euler()
    scene.render.filepath = os.path.join(OUT, "astronaut_%s_pose.png" % CREW_NAMES[CREW])
    bpy.ops.render.render(write_still=True)
print("DONE")
