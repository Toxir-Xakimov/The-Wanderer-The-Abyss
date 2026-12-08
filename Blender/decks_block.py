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
quad("Screen", (0, -1.52, Z_F + 0.885), (1, 0, 0), (0, -0.97, 0.24), 0.3, 0.2, CSC, 1)
keypad((0, -1.2, Z_F + 0.86), (1, 0, 0), (0, -0.97, 0.24), 6, 3, seed=1)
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
    keypad(d * 0.805 + Vector((0, 0, ZL0 + 0.5)), -t, Vector((0, 0, 1)), 4, 3, seed=40 + k)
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
