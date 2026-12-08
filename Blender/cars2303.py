# Wanderer round 10: realistic road cars for 2303 (owner: "cars look really bad - put the same effort as the people").
#   blender -b -P cars2303.py -- [render] [Car_Name ...]
# Real cars on four wheels (no floating maglev any more): one smooth body built from cross-sections along the car
# (bonnet, windscreen, roof, rear glass, boot), subdivided; wheel arches cut out; tyres with tread, multi-spoke rims,
# brake discs and callipers; full-width LED light bars front and back, headlamp units, black lower grille, sills,
# door shut-lines, flush handles, mirrors, chrome window line. Wheels stay separate objects (Wheel_FL ...) so the
# game can spin them. Z up, metres, front = -Y, origin on the ground under the middle. -> out/city/<name>.fbx
import bpy, bmesh, math, os, sys
from mathutils import Vector
from mathutils.bvhtree import BVHTree

ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
RENDER = "render" in ARGS
HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "out", "city"); os.makedirs(OUT, exist_ok=True)

def col(): return bpy.context.scene.collection
def link(ob): col().objects.link(ob); return ob

def mat(name, base, rough=0.5, metal=0.0, emit=None, strength=5.0):
    if name in bpy.data.materials: return bpy.data.materials[name]
    m = bpy.data.materials.new(name); m.use_nodes = True
    b = m.node_tree.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = (*base, 1); b.inputs["Roughness"].default_value = rough; b.inputs["Metallic"].default_value = metal
    if "Coat Weight" in b.inputs and "Paint" in name: b.inputs["Coat Weight"].default_value = 1.0
    if emit: b.inputs["Emission Color"].default_value = (*emit, 1); b.inputs["Emission Strength"].default_value = strength
    m.diffuse_color = (*base, 1)
    return m

def mats(paint):
    return dict(
        paint=mat("Car_Paint" + paint[0], paint[1], 0.18, 0.6),
        glass=mat("Car_Glass", (0.015, 0.02, 0.025), 0.03, 0.2),
        black=mat("Car_BlackTrim", (0.018, 0.018, 0.02), 0.45, 0.0),
        chrome=mat("Car_Chrome", (0.8, 0.8, 0.82), 0.08, 1.0),
        tyre=mat("Car_TyreRubber", (0.03, 0.03, 0.032), 0.85),
        rim=mat("Car_RimAlloy", (0.62, 0.63, 0.65), 0.3, 0.75),
        disc=mat("Car_DiscSteel", (0.35, 0.34, 0.33), 0.45, 1.0),
        caliper=mat("Car_CaliperRed", (0.45, 0.04, 0.03), 0.35, 0.2),
        head=mat("Car_HeadLight", (0.85, 0.92, 1.0), 0.15, emit=(0.8, 0.9, 1.0), strength=6),
        lens=mat("Car_LensChrome", (0.7, 0.72, 0.75), 0.05, 1.0),
        tail=mat("Car_TailLight", (0.9, 0.02, 0.03), 0.2, emit=(1.0, 0.03, 0.05), strength=5),
        under=mat("Car_Underbody", (0.02, 0.02, 0.02), 0.9),
        plate=mat("Car_PlateBlank", (0.7, 0.7, 0.68), 0.5),
    )

def keys(k, t):
    """Piecewise-linear value at t from [(t, v), ...] (the subdivision smooths the corners into curves)."""
    if t <= k[0][0]: return k[0][1]
    for (a, va), (b, vb) in zip(k, k[1:]):
        if t <= b: return va + (vb - va) * (t - a) / (b - a)
    return k[-1][1]

def smoothstep(a, b, x):
    x = max(0.0, min(1.0, (x - a) / (b - a))); return x * x * (3 - 2 * x)

# ------------------------------------------------------------------ the body
def half_section(hw, zb, belt, zt, g, N=12):
    """Half a cross-section, bottom middle -> side -> roof middle, always 2N+1 points (same topology everywhere).
    hw half width at the shoulder, zb bottom, belt the waist line, zt the top, g 0..1 how much glasshouse there is."""
    pts = []
    r = min(0.14, (belt - zb) * 0.35)
    # lower body: bottom flat, rounded lower edge, the door skin bulging a little, the shoulder
    for i in range(N + 1):
        u = i / N
        if u < 0.25:                                   # underneath -> lower corner
            a = u / 0.25
            x = hw * (0.55 + 0.4 * a) if a < 0.8 else hw - r + r * math.sin((a - 0.8) / 0.2 * math.pi / 2)
            z = zb if a < 0.8 else zb + r - r * math.cos((a - 0.8) / 0.2 * math.pi / 2)
            if a >= 0.8: x = hw - r + r * math.sin((a - 0.8) / 0.2 * math.pi / 2)
        else:                                          # the side up to the shoulder, a soft outward bow in the middle
            a = (u - 0.25) / 0.75
            z = zb + r + (belt - zb - r) * a
            x = hw + 0.025 * math.sin(a * math.pi) - 0.02 * a * a
        pts.append((x, z))
    # upper: glasshouse sides lean in (tumblehome), round over into the roof; on the bonnet/boot just a rounded top
    top_w = hw * (0.9 - 0.2 * g)
    rr = max(0.04, min(0.22, (zt - belt) * 0.6))
    for i in range(1, N + 1):
        u = i / N
        if u < 0.55:
            a = u / 0.55
            x = hw - 0.02 + (top_w - (hw - 0.02)) * a
            z = belt + (zt - rr - belt) * a
        elif u < 0.8:
            a = (u - 0.55) / 0.25
            x = top_w - rr * (1 - math.cos(a * math.pi / 2)) * 1.2
            z = zt - rr + rr * math.sin(a * math.pi / 2)
        else:
            a = (u - 0.8) / 0.2
            x0 = top_w - rr * 1.2
            x = x0 * (1 - a)
            z = zt + 0.012 * math.sin(a * math.pi / 2)    # a slight crown
        pts.append((max(0.0, x), z))
    return pts

def body(spec, m):
    L, W = spec["L"], spec["W"]
    S = 34
    sec = []
    for i in range(S + 1):
        t = i / S
        y = -L / 2 + t * L
        hw = keys(spec["hw"], t) * W / 2
        zb = keys(spec["zb"], t)
        zt = keys(spec["zt"], t)
        belt = min(keys(spec["belt"], t), zt - 0.02)
        g = smoothstep(0.12, 0.35, zt - belt)
        sec.append((y, half_section(hw, zb, belt, zt, g)))
    bm = bmesh.new()
    rings = []
    def ring(y, half, k=1.0, cz=None):
        full = [(-x, z) for (x, z) in reversed(half[1:])] + list(half)      # left side, bottom middle, right side
        if cz is not None: full = [(x * k, cz + (z - cz) * k) for (x, z) in full]
        return [bm.verts.new((x, y, z)) for (x, z) in full]
    # rounded nose and tail: two smaller rings just beyond each end
    y0, h0 = sec[0]; yN, hN = sec[-1]
    c0 = sum(z for _, z in h0) / len(h0); cN = sum(z for _, z in hN) / len(hN)
    rings.append(ring(y0 - 0.07, h0, 0.55, c0)); rings.append(ring(y0 - 0.035, h0, 0.86, c0))
    for y, half in sec: rings.append(ring(y, half))
    rings.append(ring(yN + 0.035, hN, 0.86, cN)); rings.append(ring(yN + 0.07, hN, 0.55, cN))
    n = len(rings[0]); N = (n - 1) // 4                                  # n = 4N+1 points; half index N is the waist
    gy0, gy1 = spec["glass"]; r0, r1 = spec["roof"]; pillars = spec["pillars"]
    def half_ix(j): return 2 * N - j if j < 2 * N else j - 2 * N
    def mat_of(k, j):
        """Material per cage face (k = ring, j = point): the subdivision keeps these borders as clean curves."""
        hf = (half_ix(j) + half_ix(j + 1)) / 2
        si = k - 2; t = (si + 0.5) / S
        if hf < 3.6: return 2                                              # underneath, sills, lower corners: black
        if k <= 1 and hf < 6.5: return 2                                  # the front intake under the bumper
        if k >= len(rings) - 3 and hf < 6.5: return 2                     # the rear diffuser
        if not (0 <= si < S) or not (gy0 < t < gy1): return 0
        zt = keys(spec["zt"], t); belt = min(keys(spec["belt"], t), zt - 0.02)
        if zt - belt < 0.18: return 0
        if N < hf < N + 6:                                                 # side windows (minus the pillars)
            return 0 if any(abs(t - pt) < pw for pt, pw in pillars) else 1
        if hf > N + 8.4 and (t < r0 or t > r1): return 1                   # windscreen / rear glass (the corners stay paint = A/C pillars)
        return 0
    for k, (a, b) in enumerate(zip(rings, rings[1:])):
        for j in range(n - 1):
            f = bm.faces.new((a[j], a[j + 1], b[j + 1], b[j])); f.material_index = mat_of(k, j)
    bm.faces.new(list(reversed(rings[0][:-1]))); bm.faces.new(rings[-1][:-1])
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)              # the loop starts and ends on the roof's middle line: weld it
    for f in bm.faces: f.smooth = True
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    me = bpy.data.meshes.new("Body"); bm.to_mesh(me); bm.free()
    me.materials.append(m["paint"]); me.materials.append(m["glass"]); me.materials.append(m["black"])
    ob = link(bpy.data.objects.new("Body", me))
    sub = ob.modifiers.new("Sub", "SUBSURF"); sub.levels = 2; sub.render_levels = 2
    apply_mods(ob)
    # wheel arches (the cut faces take the black wheel-well liner)
    for (wy, wr) in spec["wheels"]:
        for sx in (-1, 1):
            bpy.ops.mesh.primitive_cylinder_add(vertices=48, radius=wr + 0.07, depth=0.9, location=(sx * (W / 2), wy, wr), rotation=(0, math.pi / 2, 0))
            cut = bpy.context.active_object; cut.data.materials.append(m["black"])
            bo = ob.modifiers.new("Arch", "BOOLEAN"); bo.operation = "DIFFERENCE"; bo.object = cut; bo.solver = "EXACT"; bo.material_mode = "TRANSFER"
            apply_mods(ob); bpy.data.objects.remove(cut)
    return ob

def apply_mods(ob):
    bpy.ops.object.select_all(action="DESELECT"); ob.select_set(True); bpy.context.view_layer.objects.active = ob
    for md in list(ob.modifiers): bpy.ops.object.modifier_apply(modifier=md.name)

# ------------------------------------------------------------------ things that lie on the skin
class Skin:
    def __init__(self, ob):
        dg = bpy.context.evaluated_depsgraph_get()
        self.t = BVHTree.FromObject(ob, dg)
    def hit(self, origin, d):
        loc, nrm, _, _ = self.t.ray_cast(Vector(origin), Vector(d).normalized(), 10.0)
        return (loc, nrm) if loc is not None else (None, None)

def strip(name, skin, pts_from, d, h, m, out=0.006, depth=0.012):
    """A thin band lying on the skin: rays cast from points along a line in direction d; height h across the line."""
    bm = bmesh.new(); prev = None
    hits = []
    for p in pts_from:
        loc, nrm = skin.hit(p, d)
        if loc is not None: hits.append((loc, nrm))
    if len(hits) < 2: return None
    for i, (loc, nrm) in enumerate(hits):
        nxt = hits[min(i + 1, len(hits) - 1)][0] - hits[max(i - 1, 0)][0]
        upv = nrm.cross(nxt).normalized()
        if upv.z < 0: upv = -upv
        a = loc + nrm * out + upv * h / 2; b = loc + nrm * out - upv * h / 2
        a2 = a + nrm * depth; b2 = b + nrm * depth
        vs = [bm.verts.new(a), bm.verts.new(b), bm.verts.new(b2), bm.verts.new(a2)]
        if prev:
            for j in range(4): bm.faces.new((prev[j], prev[(j + 1) % 4], vs[(j + 1) % 4], vs[j]))
        prev = vs
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    o = link(bpy.data.objects.new(name, me)); o.data.materials.append(m)
    for p in o.data.polygons: p.use_smooth = True
    return o

def box(name, size, loc, m, rot=(0, 0, 0), bev=0.01):
    bpy.ops.mesh.primitive_cube_add(size=1, location=loc, rotation=rot)
    o = bpy.context.active_object; o.name = name; o.scale = size
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    if bev > 0:
        b = o.modifiers.new("Bev", "BEVEL"); b.width = bev; b.segments = 2; apply_mods(o)
    o.data.materials.append(m)
    return o

def lathe(name, prof, segs, m, loc, axis_x=True, wobble=None):
    """Revolve a (radius, offset) profile round the X axis (a wheel)."""
    bm = bmesh.new(); rings = []
    for k in range(segs):
        a = 2 * math.pi * k / segs
        ring = []
        for (r, x) in prof:
            rr = r * (1 + (wobble(a, r) if wobble else 0))
            ring.append(bm.verts.new((x, rr * math.cos(a), rr * math.sin(a))))
        rings.append(ring)
    for k in range(segs):
        a, b = rings[k], rings[(k + 1) % segs]
        for j in range(len(prof) - 1):
            bm.faces.new((a[j], a[j + 1], b[j + 1], b[j]))
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    o = link(bpy.data.objects.new(name, me)); o.location = loc; o.data.materials.append(m)
    for p in o.data.polygons: p.use_smooth = True
    return o

def wheel(name, R, width, m, loc, sx, spokes=10):
    """Tyre (rounded shoulders, tread blocks), rim with spokes, brake disc and calliper. One object, spins about X."""
    parts = []
    sw = width / 2
    rim_r = R * 0.68
    tread = lambda a, r: (0.012 if (math.sin(a * 36) > 0.3 and r > R * 0.97) else 0.0)
    tyre_prof = [(rim_r, -sw * 0.85), (R * 0.9, -sw), (R * 0.985, -sw * 0.92), (R, -sw * 0.6), (R, 0), (R, sw * 0.6), (R * 0.985, sw * 0.92), (R * 0.9, sw), (rim_r, sw * 0.85)]
    parts.append(lathe("Tyre", tyre_prof, 72, m["tyre"], (0, 0, 0), wobble=tread))
    face = sx * sw * 0.7                                                  # the rim's face is on the outside
    rim_prof = [(rim_r * 1.02, -sw * 0.8), (rim_r * 1.04, face - sx * 0.02), (rim_r * 0.96, face), (rim_r * 0.9, face - sx * 0.03)]
    if sx < 0: rim_prof = [(r, -x) for (r, x) in rim_prof]; rim_prof = [(rim_r * 1.02, sw * 0.8), (rim_r * 1.04, face + 0.02), (rim_r * 0.96, face), (rim_r * 0.9, face + 0.03)]
    parts.append(lathe("RimLip", rim_prof, 48, m["rim"], (0, 0, 0)))
    parts.append(lathe("Barrel", [(rim_r * 0.92, -sw * 0.8), (rim_r * 0.92, sw * 0.8)], 32, m["disc"], (0, 0, 0)))
    hub_x = face - sx * 0.04
    bpy.ops.mesh.primitive_cylinder_add(vertices=24, radius=rim_r * 0.2, depth=0.08, location=(hub_x, 0, 0), rotation=(0, math.pi / 2, 0))
    hub = bpy.context.active_object; hub.data.materials.append(m["rim"]); parts.append(hub)
    for k in range(spokes):
        a = 2 * math.pi * k / spokes
        r0, r1 = rim_r * 0.2, rim_r * 0.92
        rm = (r0 + r1) / 2
        o = box("Spoke", (0.07 if k % 2 == 0 else 0.05, r1 - r0, 0.05), (hub_x - sx * (0.015 + 0.02 * (rm / rim_r)), rm * math.cos(a), rm * math.sin(a)), m["rim"], rot=(a, 0, 0), bev=0.008)
        parts.append(o)
    bpy.ops.mesh.primitive_cylinder_add(vertices=40, radius=rim_r * 0.78, depth=0.03, location=(-sx * 0.02, 0, 0), rotation=(0, math.pi / 2, 0))
    disc = bpy.context.active_object; disc.data.materials.append(m["disc"]); parts.append(disc)
    cal = box("Caliper", (0.05, 0.09, 0.15), (-sx * 0.045, rim_r * 0.55 * math.cos(2.2), rim_r * 0.55 * math.sin(2.2)), m["caliper"], rot=(2.2, 0, 0), bev=0.02)
    parts.append(cal)
    bpy.ops.object.select_all(action="DESELECT")
    for p in parts: p.select_set(True)
    bpy.context.view_layer.objects.active = parts[0]
    bpy.ops.object.join()
    w = bpy.context.active_object; w.name = name; w.data.name = name
    w.location = loc
    return w

# ------------------------------------------------------------------ one car
def car(name, spec, paint):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    m = mats(paint)
    L, W = spec["L"], spec["W"]
    ob = body(spec, m)
    skin = Skin(ob)
    zt = lambda t: keys(spec["zt"], t)
    belt = lambda t: min(keys(spec["belt"], t), zt(t) - 0.02)
    hw = lambda t: keys(spec["hw"], t) * W / 2
    parts = [ob]
    # front: a full-width LED line just under the bonnet's leading edge, two headlamp units, black lower grille
    zf = keys(spec["zt"], 0.0) - 0.07
    xs = [(-hw(0.03) * 0.92 + i * (hw(0.03) * 1.84) / 40) for i in range(41)]
    parts.append(strip("HeadBar", skin, [(x, -L / 2 - 1, zf) for x in xs], (0, 1, 0), 0.035, m["head"]))
    for sx in (-1, 1):
        lamp = [(sx * hw(0.03) * (0.55 + 0.4 * i / 12), -L / 2 - 1, zf - 0.06) for i in range(13)]
        parts.append(strip("HeadLamp", skin, lamp, (0, 1, 0), 0.075, m["lens"], out=0.004, depth=0.006))
    zg = keys(spec["zb"], 0.0) + 0.16
    # back: full-width tail light bar, plate, a black diffuser
    zr = keys(spec["zt"], 1.0) - 0.08
    parts.append(strip("TailBar", skin, [(-hw(0.97) * 0.94 + i * hw(0.97) * 1.88 / 40, L / 2 + 1, zr) for i in range(41)], (0, -1, 0), 0.06, m["tail"]))
    parts.append(strip("PlateR", skin, [(-0.26 + i * 0.52 / 8, L / 2 + 1, zr - 0.25) for i in range(9)], (0, -1, 0), 0.11, m["plate"], out=0.004, depth=0.005))
    # sides: chrome window line, door shut-lines, flush handles, mirrors
    for sx in (-1, 1):
        g0, g1 = spec["glass"]
        ts = [g0 + 0.02 + (g1 - g0 - 0.04) * i / 30 for i in range(31)]
        parts.append(strip("WindowLine", skin, [(sx * 2, -L / 2 + t * L, belt(t) + 0.004) for t in ts], (-sx, 0, 0), 0.02, m["chrome"], out=0.003, depth=0.006))
        for dt in spec["doors"]:
            y = -L / 2 + dt * L
            zs = [keys(spec["zb"], dt) + 0.14 + (belt(dt) - keys(spec["zb"], dt) - 0.12) * i / 14 for i in range(15)]
            o = strip("ShutLine", skin, [(sx * 2, y, z) for z in zs], (-sx, 0, 0), 0.008, m["black"], out=0.001, depth=0.002)
            if o: parts.append(o)
        for ht in spec["handles"]:
            y = -L / 2 + ht * L; z = belt(ht) - 0.12
            loc, nrm = skin.hit((sx * 2, y, z), (-sx, 0, 0))
            if loc is not None: parts.append(box("Handle", (0.02, 0.2, 0.035), tuple(loc + nrm * 0.006), m["chrome"], bev=0.008))
        tm = g0 + 0.03
        loc, nrm = skin.hit((sx * 2, -L / 2 + tm * L, belt(tm) + 0.06), (-sx, 0, 0))
        if loc is not None:
            parts.append(box("MirrorArm", (0.12, 0.05, 0.03), tuple(loc + Vector((sx * 0.05, 0, 0))), m["black"], bev=0.01))
            parts.append(box("Mirror", (0.07, 0.15, 0.1), tuple(loc + Vector((sx * 0.14, 0.02, 0.02))), m["paint"], bev=0.03))
            parts.append(box("MirrorGlass", (0.005, 0.12, 0.075), tuple(loc + Vector((sx * 0.14, 0.096, 0.02))), m["glass"], bev=0))
    # under the car
    parts.append(box("Floor", (W * 0.86, L * 0.84, 0.03), (0, 0, keys(spec["zb"], 0.5) + 0.02), m["under"], bev=0))
    # join the body parts; wheels stay separate (they turn)
    bpy.ops.object.select_all(action="DESELECT")
    for p in parts:
        if p is not None: p.select_set(True)
    bpy.context.view_layer.objects.active = ob
    bpy.ops.object.join()
    ob = bpy.context.active_object; ob.name = name + "_Body"; ob.data.name = name + "_Body"
    wheels = []
    for i, (wy, wr) in enumerate(spec["wheels"]):
        for sx in (-1, 1):
            nm = "Wheel_" + ("F" if i == 0 else "R") + ("L" if sx < 0 else "R")
            wheels.append(wheel(nm, wr, spec["tyre"], m, (sx * (W / 2 - spec["tyre"] / 2 - 0.02), wy, wr), sx))
    root = link(bpy.data.objects.new(name, None))
    for o in [ob] + wheels: o.parent = root
    print("CAR %s body faces=%d" % (name, len(ob.data.polygons)))
    bpy.ops.object.select_all(action="SELECT")
    bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, name + ".fbx"), use_selection=False, apply_scale_options="FBX_SCALE_UNITS",
                             bake_anim=False, mesh_smooth_type="FACE", object_types={"EMPTY", "MESH"})
    return root

# ------------------------------------------------------------------ the models (t = 0 front .. 1 back)
SEDAN = dict(L=4.92, W=1.9, tyre=0.245,
    hw=[(0, 0.8), (0.05, 0.95), (0.16, 1.0), (0.84, 1.0), (0.95, 0.95), (1, 0.82)],
    zb=[(0, 0.42), (0.1, 0.3), (0.9, 0.3), (1, 0.44)],
    zt=[(0, 0.66), (0.05, 0.8), (0.27, 0.92), (0.33, 0.97), (0.47, 1.42), (0.66, 1.43), (0.84, 1.03), (0.97, 0.99), (1, 0.84)],
    belt=[(0, 0.66), (0.3, 0.95), (0.7, 1.0), (1, 0.84)],
    glass=(0.32, 0.86), roof=(0.47, 0.66), pillars=[(0.58, 0.018)], doors=[(0.34), (0.58), (0.79)], handles=[0.5, 0.73],
    wheels=[(-1.48, 0.355), (1.47, 0.355)])
SUV = dict(L=4.85, W=1.96, tyre=0.265,
    hw=[(0, 0.82), (0.05, 0.96), (0.15, 1.0), (0.88, 1.0), (0.96, 0.96), (1, 0.86)],
    zb=[(0, 0.5), (0.1, 0.38), (0.9, 0.38), (1, 0.52)],
    zt=[(0, 0.86), (0.05, 1.0), (0.25, 1.08), (0.31, 1.12), (0.44, 1.66), (0.86, 1.68), (0.95, 1.5), (1, 1.0)],
    belt=[(0, 0.86), (0.3, 1.1), (0.9, 1.16), (1, 1.0)],
    glass=(0.3, 0.95), roof=(0.44, 0.88), pillars=[(0.56, 0.02), (0.8, 0.025)], doors=[(0.33), (0.56), (0.79)], handles=[0.49, 0.72],
    wheels=[(-1.45, 0.38), (1.45, 0.38)], roofpaint=True)
COUPE = dict(L=4.6, W=1.94, tyre=0.275,
    hw=[(0, 0.78), (0.06, 0.95), (0.2, 1.0), (0.75, 1.02), (0.93, 0.96), (1, 0.82)],
    zb=[(0, 0.34), (0.1, 0.26), (0.9, 0.26), (1, 0.38)],
    zt=[(0, 0.6), (0.05, 0.74), (0.3, 0.86), (0.36, 0.89), (0.52, 1.24), (0.62, 1.25), (0.9, 0.92), (1, 0.78)],
    belt=[(0, 0.6), (0.36, 0.89), (0.7, 0.92), (1, 0.78)],
    glass=(0.35, 0.86), roof=(0.52, 0.62), pillars=[], doors=[(0.37), (0.66)], handles=[0.6],
    wheels=[(-1.36, 0.345), (1.32, 0.355)])
HATCH = dict(L=4.25, W=1.82, tyre=0.225,
    hw=[(0, 0.8), (0.06, 0.95), (0.18, 1.0), (0.86, 1.0), (0.96, 0.95), (1, 0.86)],
    zb=[(0, 0.42), (0.1, 0.32), (0.9, 0.32), (1, 0.44)],
    zt=[(0, 0.7), (0.06, 0.84), (0.26, 0.94), (0.32, 0.98), (0.48, 1.46), (0.86, 1.45), (0.97, 1.2), (1, 0.9)],
    belt=[(0, 0.7), (0.3, 0.97), (0.9, 1.03), (1, 0.9)],
    glass=(0.31, 0.96), roof=(0.48, 0.87), pillars=[(0.62, 0.02), (0.86, 0.03)], doors=[(0.33), (0.62), (0.86)], handles=[0.54, 0.79],
    wheels=[(-1.3, 0.33), (1.3, 0.33)])

CARS = [
    ("Car_Bulwark", SUV, ("Navy", (0.02, 0.05, 0.14))),
    ("Car_Bulwark_G", SUV, ("Graphite", (0.06, 0.065, 0.07))),
    ("Car_Arc", SEDAN, ("Pearl", (0.72, 0.72, 0.7))),
    ("Car_Arc_S", SEDAN, ("Silver", (0.42, 0.43, 0.45))),
    ("Car_Dart", COUPE, ("Crimson", (0.32, 0.015, 0.02))),
    ("Car_Hatch", HATCH, ("Teal", (0.02, 0.16, 0.17))),
]
only = [a for a in ARGS if a != "render"]
for name, spec, paint in CARS:
    if only and name not in only: continue
    car(name, spec, paint)
    if RENDER:
        sc = bpy.context.scene; sc.render.engine = "BLENDER_EEVEE"; sc.render.resolution_x, sc.render.resolution_y = 1100, 640
        w = bpy.data.worlds.new("W"); sc.world = w; w.use_nodes = True
        w.node_tree.nodes["Background"].inputs["Color"].default_value = (0.5, 0.55, 0.6, 1); w.node_tree.nodes["Background"].inputs["Strength"].default_value = 0.7
        bpy.ops.mesh.primitive_plane_add(size=60); fl = bpy.context.active_object; fl.data.materials.append(mat("Floor", (0.12, 0.12, 0.13), 0.6))
        sd = bpy.data.lights.new("Sun", "SUN"); sd.energy = 4; so = link(bpy.data.objects.new("Sun", sd)); so.rotation_euler = (math.radians(50), math.radians(10), math.radians(-40))
        cam = link(bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam"))); cam.data.lens = 45
        for tag, loc in (("a", (-5.2, -6.2, 1.9)), ("b", (5.5, 4.5, 1.6))):
            cam.location = loc; cam.rotation_euler = (Vector((0, 0, 0.7)) - cam.location).to_track_quat("-Z", "Y").to_euler()
            sc.camera = cam; sc.render.filepath = os.path.join(OUT, "prev_" + name + "_" + tag + ".png"); bpy.ops.render.render(write_still=True)
print("DONE")
