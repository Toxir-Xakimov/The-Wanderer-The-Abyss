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

def quad(name, c, ax, ay, w, h, m, q):
    """A flat screen: centre c, 'ax' to the right, 'ay' up, UVs on quarter q of the screen atlas."""
    me = bpy.data.meshes.new(name); bm = bmesh.new()
    c, ax, ay = Vector(c), Vector(ax).normalized(), Vector(ay).normalized()
    vs = [bm.verts.new(c + ax * (sx * w / 2) + ay * (sy * h / 2)) for sx, sy in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
    f = bm.faces.new(vs)
    uv = bm.loops.layers.uv.new("UVMap")
    u0, v0 = (q % 2) * 0.5, (q // 2) * 0.5
    for l, (u, v) in zip(f.loops, ((0, 0), (1, 0), (1, 1), (0, 1))): l[uv].uv = (u0 + 0.01 + u * 0.48, v0 + 0.01 + v * 0.48)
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
C(cyl("Floor", ri(Z_F) + 0.04, 0.1, (0, 0, Z_F - 0.05), CF, verts=SEG))
for k in range(-6, 7):                                       # deck plating strips
    C(box("FloorStrip", (0.025, 2 * math.sqrt(max(0.01, ri(Z_F) ** 2 - (k * 0.4) ** 2)) - 0.1, 0.006), (k * 0.4, 0, Z_F + 0.003), CT, bev=0))
C(cyl("HatchRing", 0.56, 0.03, (0, 0.62, Z_F + 0.012), CT, verts=48))
C(cyl("HatchLid", 0.48, 0.04, (0, 0.62, Z_F + 0.02), CF, verts=48))
C(strut("HatchBar", (-0.22, 0.62, Z_F + 0.07), (0.22, 0.62, Z_F + 0.07), 0.02, CT, verts=8))
for k in range(8):
    a = k * math.pi / 4
    C(box("HatchBolt", (0.05, 0.05, 0.02), (0.52 * math.cos(a), 0.62 + 0.52 * math.sin(a), Z_F + 0.04), CA, bev=0.005))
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
