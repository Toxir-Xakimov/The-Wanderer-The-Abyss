# Wanderer: Earth's last city in 2303 (the opening film), after the owner's notes and concept pictures.
#   blender -b -P city.py -- [render]
# One FBX per piece in out/city/: maglev cars (no wheels - they float on magnets just above the road; mostly big and
# robust, a few other shapes), towers with curved balconies, glass, greenery and neon bands, a glowing sky bridge,
# double street lamps, trees, and the props of the emptied food store (shelving, cans, packets, a broken robot dog,
# the NEO-HARVEST PROVISIONS sign).  Z up, metres, front = -Y.  Materials City_* carry their colours in the FBX.
import bpy, bmesh, math, os, sys, random
from mathutils import Vector

ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
RENDER = "render" in ARGS
HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "out", "city"); os.makedirs(OUT, exist_ok=True)
rnd = random.Random(2303)

def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)

def col(): return bpy.context.scene.collection
def link(ob): col().objects.link(ob); return ob

def mat(name, base, rough=0.5, metal=0.0, emit=None, strength=5.0, alpha=1.0):
    if name in bpy.data.materials: return bpy.data.materials[name]
    m = bpy.data.materials.new(name); m.use_nodes = True
    b = m.node_tree.nodes["Principled BSDF"]
    b.inputs["Base Color"].default_value = (*base, 1); b.inputs["Roughness"].default_value = rough; b.inputs["Metallic"].default_value = metal
    if emit: b.inputs["Emission Color"].default_value = (*emit, 1); b.inputs["Emission Strength"].default_value = strength
    if alpha < 1: b.inputs["Alpha"].default_value = alpha
    m.diffuse_color = (*base, 1)
    return m

def M():
    return dict(
        paintA=mat("City_PaintBlue", (0.03, 0.08, 0.25), 0.2, 0.7), paintB=mat("City_PaintRed", (0.35, 0.03, 0.05), 0.2, 0.7),
        paintC=mat("City_PaintGreen", (0.04, 0.16, 0.06), 0.25, 0.7), paintD=mat("City_PaintSilver", (0.5, 0.52, 0.55), 0.2, 0.9),
        paintE=mat("City_PaintBlack", (0.02, 0.02, 0.025), 0.15, 0.6),
        glass=mat("City_Glass", (0.02, 0.03, 0.05), 0.05, 0.3), trim=mat("City_Trim", (0.06, 0.06, 0.07), 0.35, 0.8),
        head=mat("City_HeadLight", (0.8, 0.95, 1.0), 0.2, emit=(0.75, 0.95, 1.0), strength=8),
        tail=mat("City_TailLight", (1.0, 0.05, 0.08), 0.2, emit=(1.0, 0.05, 0.1), strength=8),
        mag=mat("City_MagGlow", (0.1, 0.6, 1.0), 0.3, emit=(0.15, 0.6, 1.0), strength=10),
        concrete=mat("City_Concrete", (0.42, 0.42, 0.44), 0.8), slab=mat("City_Slab", (0.75, 0.74, 0.72), 0.5),
        towerglass=mat("City_TowerGlass", (0.05, 0.08, 0.1), 0.1, 0.5), neon=mat("City_NeonCyan", (0.1, 0.8, 1.0), 0.3, emit=(0.1, 0.75, 1.0), strength=9),
        neonB=mat("City_NeonBlue", (0.15, 0.35, 1.0), 0.3, emit=(0.15, 0.35, 1.0), strength=9),
        plant=mat("City_Plant", (0.04, 0.16, 0.05), 0.8), bark=mat("City_Bark", (0.12, 0.08, 0.05), 0.9),
        warm=mat("City_WarmWindow", (0.9, 0.65, 0.35), 0.4, emit=(1.0, 0.68, 0.36), strength=3),
        metal=mat("City_Metal", (0.45, 0.46, 0.48), 0.35, 1.0), white=mat("City_White", (0.82, 0.82, 0.8), 0.4),
        tin=mat("City_Tin", (0.6, 0.6, 0.62), 0.3, 1.0), label=mat("City_LabelOrange", (0.7, 0.32, 0.08), 0.5),
        packet=mat("City_Packet", (0.32, 0.38, 0.28), 0.4, 0.3), sign=mat("City_SignBack", (0.18, 0.2, 0.17), 0.5, 0.4),
        signtext=mat("City_SignText", (0.85, 0.85, 0.8), 0.4, emit=(0.6, 0.62, 0.58), strength=1.5),
        rubber=mat("City_Rubber", (0.03, 0.03, 0.035), 0.8),
    )

def setmat(ob, m): ob.data.materials.clear(); ob.data.materials.append(m); return ob
def smooth(ob, a=40):
    for p in ob.data.polygons: p.use_smooth = True
    try: ob.data.set_sharp_from_angle(angle=math.radians(a))
    except Exception: pass
    return ob

def box(name, size, loc, m, rot=(0, 0, 0), bev=0.03, seg=2):
    bpy.ops.mesh.primitive_cube_add(size=1); o = bpy.context.active_object; o.name = name
    o.scale = size; bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    o.location = loc; o.rotation_euler = [math.radians(x) for x in rot]
    if bev: b = o.modifiers.new("Bev", "BEVEL"); b.width = bev; b.segments = seg; b.limit_method = "NONE"
    return smooth(setmat(o, m), 50)

def cyl(name, r, d, loc, m, rot=(0, 0, 0), v=24, r2=None):
    bpy.ops.mesh.primitive_cone_add(vertices=v, radius1=r, radius2=r if r2 is None else r2, depth=d, location=loc, rotation=[math.radians(x) for x in rot])
    o = bpy.context.active_object; o.name = name
    return smooth(setmat(o, m), 40)

def ball(name, size, loc, m, segs=16):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=segs, ring_count=max(8, segs // 2), radius=1, location=loc)
    o = bpy.context.active_object; o.name = name; o.scale = size
    bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
    return smooth(setmat(o, m), 80)

def loft(name, sections, m, closed=True):
    """Body from cross-sections: each (y, half-width, z_bottom, z_top, roundness 0..1); a rounded-rectangle loop per section."""
    bm = bmesh.new(); rings = []; n = 20
    # round the ends: a smaller section just beyond each end before the cap
    y0, hw0, zb0, zt0, rd0 = sections[0]; y1, hw1, zb1, zt1, rd1 = sections[-1]
    sgn = 1 if y1 > y0 else -1
    sections = [(y0 - sgn * 0.08, hw0 * 0.7, zb0 + (zt0 - zb0) * 0.15, zt0 - (zt0 - zb0) * 0.15, rd0)] + list(sections) +                [(y1 + sgn * 0.08, hw1 * 0.7, zb1 + (zt1 - zb1) * 0.15, zt1 - (zt1 - zb1) * 0.15, rd1)]
    for (y, hw, zb, zt, rd) in sections:
        ring = []; zc = (zb + zt) / 2; hh = (zt - zb) / 2
        for k in range(n):
            a = 2 * math.pi * k / n
            cx, cz = math.cos(a), math.sin(a)
            p = 2.0 + 6.0 * (1 - rd)                                 # superellipse: rounder -> boxier
            sx = math.copysign(abs(cx) ** (2 / p), cx); sz = math.copysign(abs(cz) ** (2 / p), cz)
            ring.append(bm.verts.new((hw * sx, y, zc + hh * sz)))
        rings.append(ring)
    for A, B in zip(rings, rings[1:]):
        for k in range(n):
            j = (k + 1) % n; bm.faces.new((A[k], A[j], B[j], B[k]))
    if closed:
        bm.faces.new(list(reversed(rings[0]))); bm.faces.new(rings[-1])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    o = link(bpy.data.objects.new(name, me)); smooth(setmat(o, m), 89)
    o.modifiers.new("Sub", "SUBSURF").levels = 2
    return o

def finish(name, origin_floor=True, uv=None):
    """Join everything in the scene into one object 'name', apply, UV (cube projection), export out/city/<name>.fbx."""
    obs = [o for o in col().objects if o.type in ("MESH", "CURVE", "FONT")]
    bpy.ops.object.select_all(action="DESELECT")
    for o in obs: o.select_set(True)
    bpy.context.view_layer.objects.active = obs[0]
    bpy.ops.object.convert(target="MESH")
    bpy.ops.object.select_all(action="DESELECT")
    for o in col().objects:
        if o.type == "MESH": o.select_set(True)
    bpy.context.view_layer.objects.active = [o for o in col().objects if o.type == "MESH"][0]
    bpy.ops.object.join()
    ob = bpy.context.active_object; ob.name = name; ob.data.name = name
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    if uv:
        bpy.ops.object.mode_set(mode="EDIT"); bpy.ops.mesh.select_all(action="SELECT")
        bpy.ops.uv.cube_project(cube_size=uv, scale_to_bounds=False, correct_aspect=False)
        bpy.ops.object.mode_set(mode="OBJECT")
    print("PIECE %s faces=%d" % (name, len(ob.data.polygons)))
    bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, name + ".fbx"), use_selection=False, apply_scale_options="FBX_SCALE_UNITS",
                             bake_anim=False, mesh_smooth_type="FACE")
    return ob

def ribbon(name, target, centre, R, a0, a1, facing, z, h, m, side=None):
    """A light strip lying on the car's skin: a ribbon around the nose/tail in plan view (arc of radius R about 'centre',
    from angle a0 to a1 around the direction 'facing'), or along one flank (side=(sign, length)); shrink-wrapped onto
    the smoothed body so it hugs the surface."""
    bm = bmesh.new(); rows = []
    N = 28
    for k in range(N + 1):
        t = k / N
        if side:
            sx, ln = side; px, py = sx * 3.0, -ln / 2 + ln * t
        else:
            a = math.radians(facing + a0 + (a1 - a0) * t)
            px, py = centre[0] + R * math.cos(a), centre[1] + R * math.sin(a)
        rows.append((bm.verts.new((px, py, z - h / 2)), bm.verts.new((px, py, z + h / 2))))
    for (a_, b_), (c_, d_) in zip(rows, rows[1:]): bm.faces.new((a_, c_, d_, b_))
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    o = link(bpy.data.objects.new(name, me)); setmat(o, m)
    sw = o.modifiers.new("Wrap", "SHRINKWRAP"); sw.target = target; sw.wrap_method = "NEAREST_SURFACEPOINT"; sw.offset = 0.012
    so = o.modifiers.new("Thick", "SOLIDIFY"); so.thickness = 0.012
    return o

# ================================================================== maglev cars
def car(name, paint, L, W, H, boxy, kind):
    m = M()
    hl = L / 2
    if kind == "suv":       # big, robust, high roof (most common)
        secs = [(-hl, W * 0.42, 0.45, 1.05, 0.25), (-hl + 0.25, W * 0.49, 0.38, 1.18, 0.3), (-hl + 1.1, W * 0.5, 0.35, 1.25, 0.3),
                (hl - 0.9, W * 0.5, 0.35, 1.3, 0.3), (hl - 0.2, W * 0.48, 0.4, 1.25, 0.3), (hl, W * 0.42, 0.5, 1.1, 0.25)]
        cab = [(-hl + 1.3, W * 0.42, 1.15, 1.25, 0.4), (-hl + 1.9, W * 0.45, 1.15, H, 0.45), (hl - 0.9, W * 0.45, 1.15, H, 0.45), (hl - 0.35, W * 0.43, 1.15, H - 0.05, 0.4)]
    elif kind == "sedan":   # long, low, a sweeping glass canopy
        secs = [(-hl, W * 0.4, 0.42, 0.75, 0.5), (-hl + 0.35, W * 0.48, 0.36, 0.85, 0.55), (0, W * 0.5, 0.34, 0.9, 0.55),
                (hl - 0.4, W * 0.48, 0.36, 0.92, 0.5), (hl, W * 0.42, 0.42, 0.85, 0.45)]
        cab = [(-hl + 1.0, W * 0.36, 0.8, 0.85, 0.8), (-hl + 1.8, W * 0.43, 0.8, H, 0.8), (hl - 1.3, W * 0.43, 0.8, H - 0.02, 0.8), (hl - 0.45, W * 0.36, 0.8, 0.95, 0.8)]
    else:                   # sports: wedge, very low
        secs = [(-hl, W * 0.38, 0.32, 0.5, 0.4), (-hl + 0.5, W * 0.48, 0.28, 0.62, 0.45), (0.3, W * 0.5, 0.28, 0.8, 0.5),
                (hl - 0.3, W * 0.5, 0.32, 0.82, 0.4), (hl, W * 0.45, 0.36, 0.76, 0.35)]
        cab = [(-hl + 1.3, W * 0.3, 0.7, 0.75, 0.85), (-0.2, W * 0.4, 0.7, H, 0.85), (hl - 1.1, W * 0.36, 0.72, H - 0.08, 0.85), (hl - 0.6, W * 0.25, 0.75, 0.85, 0.85)]
    loft("Body", secs, paint)
    loft("Cabin", cab, m["glass"])
    # light bars front and back, a body-line neon strip, magnet pads underneath (glow)
    zf = secs[0][2] + (secs[0][3] - secs[0][2]) * 0.6
    body = [o for o in col().objects if o.name.startswith("Body")][0]
    ribbon("Head", body, (0, -hl + 1.4), max(W * 0.5, 1.4) + 0.6, -75, 75, -90, zf, 0.07, m["head"])
    zt = secs[-1][2] + (secs[-1][3] - secs[-1][2]) * 0.62
    ribbon("Tail", body, (0, hl - 1.4), max(W * 0.5, 1.4) + 0.6, -80, 80, 90, zt, 0.08, m["tail"])
    for x in (1, -1):
        ribbon("Strip", body, (0, 0), 0, 0, 0, 0, secs[1][2] + 0.2, 0.03, m["neon"], side=(x, L * 0.66))
        box("Skirt", (0.08, L * 0.8, 0.14), (x * (W * 0.47), 0, secs[1][2] + 0.03), m["trim"], bev=0.03)
        # long magnetic skids instead of wheels, glowing underneath
        box("Skid", (0.32, L * 0.78, 0.2), (x * (W * 0.36), 0, 0.3), m["trim"], bev=0.09, seg=3)
        box("SkidGlow", (0.22, L * 0.74, 0.03), (x * (W * 0.36), 0, 0.19), m["mag"], bev=0.01)
    box("Belly", (W * 0.7, L * 0.7, 0.04), (0, 0, 0.3), m["mag"], bev=0.01)
    finish(name, uv=2.0)

# ================================================================== towers, bridge, lamp, tree
def tower_a(name, floors=28, R=11.0):
    """Curved balconies: oval floor slabs, a glass core, planters with greenery, neon edge bands every few floors."""
    m = M()
    fh = 3.6
    cyl("Core", R * 0.82, floors * fh, (0, 0, floors * fh / 2), m["towerglass"], v=40)
    for f in range(floors + 1):
        z = f * fh
        wob = 1 + 0.08 * math.sin(f * 0.7)
        bpy.ops.mesh.primitive_cylinder_add(vertices=40, radius=1, depth=0.45, location=(0, 0, z + 0.2))
        s = bpy.context.active_object; s.name = "Slab"; s.scale = (R * wob, R * 0.8 * wob, 1)
        bpy.ops.object.transform_apply(location=False, rotation=False, scale=True)
        b = s.modifiers.new("Bev", "BEVEL"); b.width = 0.15; b.segments = 3
        smooth(setmat(s, m["slab"]), 50)
        if f % 4 == 2:
            bpy.ops.mesh.primitive_torus_add(major_radius=1, minor_radius=0.05, major_segments=48, minor_segments=6, location=(0, 0, z + 0.05))
            n_ = bpy.context.active_object; n_.name = "Neon"; n_.scale = (R * wob + 0.02, R * 0.8 * wob + 0.02, 1)
            bpy.ops.object.transform_apply(location=False, rotation=False, scale=True); setmat(n_, m["neon"])
        if f % 2 == 1 and f < floors:
            for k in range(7):                                                 # planters along the balcony edge
                a = rnd.uniform(0, 2 * math.pi)
                ball("Bush", (1.0, 0.8, 0.6), (math.cos(a) * R * wob * 0.92, math.sin(a) * R * 0.8 * wob * 0.92, z + 0.8), m["plant"], 10)
    finish(name, uv=3.6)

def tower_b(name, floors=40, W=16.0, D=14.0):
    """A tall glass block with vertical neon fins and a lit crown."""
    m = M()
    fh = 3.6; Hh = floors * fh
    box("Glass", (W, D, Hh), (0, 0, Hh / 2), m["towerglass"], bev=0.4)
    for f in range(0, floors, 2):
        box("Band", (W + 0.3, D + 0.3, 0.35), (0, 0, f * fh + 0.2), m["slab"], bev=0.08)
    for x in (-1, 1):
        for y in (-1, 1):
            box("Fin", (0.35, 0.35, Hh + 6), (x * W / 2, y * D / 2, (Hh + 6) / 2), m["neonB"] if (x * y) > 0 else m["neon"], bev=0.1)
    box("Crown", (W * 0.7, D * 0.7, 5), (0, 0, Hh + 2.5), m["neon"], bev=0.3)
    cyl("Mast", 0.3, 18, (0, 0, Hh + 14), m["metal"], v=10)
    finish(name, uv=3.6)

def tower_c(name, floors=34, R=9.0):
    """A round tower with a twisting double helix of neon and terraces."""
    m = M()
    fh = 3.6; Hh = floors * fh
    cyl("Glass", R, Hh, (0, 0, Hh / 2), m["towerglass"], v=36)
    for f in range(0, floors + 1, 3):
        cyl("Terrace", R + 1.6, 0.4, (0, 0, f * fh), m["slab"], v=36)
        for k in range(5):
            a = rnd.uniform(0, 2 * math.pi)
            ball("Bush", (0.9, 0.9, 0.6), (math.cos(a) * (R + 1.1), math.sin(a) * (R + 1.1), f * fh + 0.6), m["plant"], 10)
    pts = 120
    for hlx in (0, math.pi):
        cu = bpy.data.curves.new("Helix", "CURVE"); cu.dimensions = "3D"; cu.bevel_depth = 0.12
        sp = cu.splines.new("POLY"); sp.points.add(pts - 1)
        for k in range(pts):
            t = k / (pts - 1); a = hlx + t * 6 * math.pi
            sp.points[k].co = (math.cos(a) * (R + 0.15), math.sin(a) * (R + 0.15), t * Hh, 1)
        o = link(bpy.data.objects.new("Helix", cu)); cu.materials.append(m["neon"] if hlx == 0 else m["neonB"])
    finish(name, uv=3.6)

def sky_bridge(name, span=46.0):
    """A curved bridge between towers, glowing blue underneath (the arches of the concept picture)."""
    m = M()
    n = 24; bm = bmesh.new(); rows = []
    for k in range(n + 1):
        t = k / n; x = -span / 2 + span * t; z = -3.5 * (4 * t * (1 - t)) * -1     # arches up in the middle
        row = [bm.verts.new((x, y, z + dz)) for (y, dz) in ((-3.5, 0), (3.5, 0), (3.5, -1.2), (-3.5, -1.2))]
        rows.append(row)
    for A, B in zip(rows, rows[1:]):
        for i in range(4):
            j = (i + 1) % 4; bm.faces.new((A[i], A[j], B[j], B[i]))
    bm.faces.new(list(reversed(rows[0]))); bm.faces.new(rows[-1])
    me = bpy.data.meshes.new("Deck"); bm.to_mesh(me); bm.free()
    d = link(bpy.data.objects.new("Deck", me)); setmat(d, m["slab"]); d.data.materials.append(m["neon"])
    for p in d.data.polygons:
        if p.normal.z < -0.5: p.material_index = 1
    for y in (-3.4, 3.4):                                                     # glass railings with neon caps
        cu = bpy.data.curves.new("Rail", "CURVE"); cu.dimensions = "3D"; cu.bevel_depth = 0.06
        sp = cu.splines.new("POLY"); sp.points.add(n)
        for k in range(n + 1):
            t = k / n; sp.points[k].co = (-span / 2 + span * t, y, 3.5 * 4 * t * (1 - t) + 1.1, 1)
        link(bpy.data.objects.new("Rail", cu)); cu.materials.append(m["neon"])
    for k in range(1, n, 2):
        t = k / n; x = -span / 2 + span * t
        box("Bush", (1.2, 0.8, 0.6), (x, rnd.choice((-2.8, 2.8)), 3.5 * 4 * t * (1 - t) + 0.3), m["plant"], bev=0.3, seg=3)
    finish(name, uv=3.0)

def street_lamp(name):
    m = M()
    cyl("Pole", 0.14, 9.0, (0, 0, 4.5), m["metal"], v=12, r2=0.1)
    for x in (1, -1):
        cu = bpy.data.curves.new("Arm", "CURVE"); cu.dimensions = "3D"; cu.bevel_depth = 0.06
        sp = cu.splines.new("BEZIER"); sp.bezier_points.add(1)
        sp.bezier_points[0].co = (0, 0, 8.6); sp.bezier_points[0].handle_left = (0, 0, 8.0); sp.bezier_points[0].handle_right = (0, 0, 9.4)
        sp.bezier_points[1].co = (2.2 * x, 0, 9.0); sp.bezier_points[1].handle_left = (1.2 * x, 0, 9.3); sp.bezier_points[1].handle_right = (2.6 * x, 0, 8.9)
        link(bpy.data.objects.new("Arm", cu)); cu.materials.append(m["metal"])
        box("LampHead", (0.9, 0.35, 0.16), (2.3 * x, 0, 8.95), m["trim"], bev=0.05)
        box("LampGlow", (0.8, 0.28, 0.04), (2.3 * x, 0, 8.86), m["neon"], bev=0.02)
    box("Base", (0.5, 0.5, 0.6), (0, 0, 0.3), m["trim"], bev=0.08)
    box("BaseGlow", (0.52, 0.52, 0.04), (0, 0, 0.62), m["neon"], bev=0.01)
    finish(name)

def tree(name):
    m = M()
    cyl("Trunk", 0.22, 3.4, (0, 0, 1.7), m["bark"], v=10, r2=0.12)
    for k in range(9):
        a = rnd.uniform(0, 2 * math.pi); r = rnd.uniform(0.3, 1.2); z = rnd.uniform(3.2, 4.8)
        ball("Leaves", (rnd.uniform(0.9, 1.4),) * 2 + (rnd.uniform(0.7, 1.1),), (math.cos(a) * r, math.sin(a) * r, z), m["plant"], 12)
    finish(name)

# ================================================================== the empty food store
def shelf(name):
    m = M()
    L, D, H = 4.0, 1.0, 2.2
    for x in (-L / 2, L / 2):
        for y in (-D / 2, D / 2): box("Post", (0.06, 0.06, H), (x, y, H / 2), m["metal"], bev=0.01)
    box("Back", (L, 0.04, H - 0.3), (0, 0, H / 2 + 0.1), m["metal"], bev=0.01)
    for z in (0.12, 0.6, 1.08, 1.56, 2.04):
        box("Shelf", (L, D, 0.035), (0, 0, z), m["metal"], bev=0.008)
        box("Lip", (L, 0.02, 0.07), (0, -D / 2, z + 0.03), m["label"] if z < 0.2 else m["white"], bev=0.004)
    finish(name, uv=1.0)

def can(name):
    m = M()
    cyl("Can", 0.05, 0.12, (0, 0, 0.06), m["tin"], v=16)
    cyl("Label", 0.0505, 0.07, (0, 0, 0.06), m["label"], v=16)
    finish(name)

def packet(name):
    m = M()
    bpy.ops.mesh.primitive_cube_add(size=1); o = bpy.context.active_object; o.name = "Packet"
    o.scale = (0.22, 0.06, 0.3); bpy.ops.object.transform_apply(scale=True)
    bm = bmesh.new(); bm.from_mesh(o.data)
    for v in bm.verts:                                                   # crumpled
        v.co += Vector((rnd.uniform(-0.01, 0.01), rnd.uniform(-0.015, 0.015), rnd.uniform(-0.01, 0.01)))
    bm.to_mesh(o.data); bm.free()
    o.modifiers.new("Sub", "SUBSURF").levels = 1
    smooth(setmat(o, m["packet"]), 60)
    box("Crimp", (0.23, 0.02, 0.03), (0, 0, 0.16), m["tin"], bev=0.005)
    finish(name)

def robot_dog(name):
    """A broken security dog lying on its side, as in the concept picture."""
    m = M()
    box("Torso", (0.35, 0.8, 0.3), (0, 0, 0.18), m["white"], rot=(0, 80, 0), bev=0.08, seg=3)
    box("Head", (0.22, 0.3, 0.2), (0.05, -0.55, 0.12), m["white"], rot=(0, 70, 20), bev=0.06, seg=3)
    ball("Eye", (0.04, 0.02, 0.04), (0.12, -0.7, 0.15), m["neonB"], 8)
    for k, (y, a) in enumerate(((-0.3, 20), (-0.3, -30), (0.3, 40), (0.3, -10))):
        x = 0.25 if k % 2 == 0 else 0.1
        cyl("Leg", 0.04, 0.5, (x + 0.2, y, 0.12 + 0.05 * k), m["metal"], rot=(0, 90, a), v=10)
        ball("Joint", (0.06, 0.06, 0.06), (x, y, 0.12 + 0.05 * k), m["trim"], 10)
    cyl("Cable", 0.015, 0.5, (-0.1, 0.2, 0.05), m["rubber"], rot=(0, 90, 60), v=6)
    finish(name)

def store_sign(name):
    m = M()
    box("Board", (6.0, 0.2, 1.6), (0, 0, 0), m["sign"], bev=0.06)
    box("Frame", (6.2, 0.15, 1.8), (0, 0.06, 0), m["metal"], bev=0.04)
    for txt, z, sz in (("NEO-HARVEST", 0.18, 0.62), ("PROVISIONS", -0.48, 0.34)):
        cu = bpy.data.curves.new("Text", "FONT"); cu.body = txt; cu.size = sz; cu.extrude = 0.02; cu.align_x = "CENTER"; cu.align_y = "CENTER"
        o = link(bpy.data.objects.new("Text", cu)); o.location = (0, -0.11, z); o.rotation_euler = (math.radians(90), 0, 0)
        cu.materials.append(m["signtext"])
    finish(name)

# ------------------------------------------------------------------ build everything
pieces = [
    ("Car_Bulwark", lambda n: car(n, M()["paintA"], 5.2, 2.15, 1.85, 0.3, "suv")),
    ("Car_Bulwark_G", lambda n: car(n, M()["paintC"], 5.3, 2.2, 1.9, 0.3, "suv")),
    ("Car_Arc", lambda n: car(n, M()["paintB"], 5.0, 2.0, 1.4, 0.6, "sedan")),
    ("Car_Arc_S", lambda n: car(n, M()["paintD"], 5.0, 2.0, 1.4, 0.6, "sedan")),
    ("Car_Dart", lambda n: car(n, M()["paintE"], 4.6, 2.0, 1.15, 0.7, "sports")),
    ("Tower_A", lambda n: tower_a(n)), ("Tower_B", lambda n: tower_b(n)), ("Tower_C", lambda n: tower_c(n)),
    ("SkyBridge", lambda n: sky_bridge(n)), ("StreetLamp", lambda n: street_lamp(n)), ("Tree", lambda n: tree(n)),
    ("Shelf", lambda n: shelf(n)), ("Can", lambda n: can(n)), ("Packet", lambda n: packet(n)), ("RobotDog", lambda n: robot_dog(n)),
    ("StoreSign", lambda n: store_sign(n)),
]
only = [a for a in ARGS if a != "render"]
for name, fn in pieces:
    if only and name not in only: continue
    reset(); fn(name)
    if RENDER and name.startswith(("Car", "Store", "Robot")):
        sc = bpy.context.scene; sc.render.engine = "BLENDER_EEVEE"; sc.render.resolution_x, sc.render.resolution_y = 900, 560
        w = bpy.data.worlds.new("W"); sc.world = w; w.use_nodes = True
        w.node_tree.nodes["Background"].inputs["Color"].default_value = (0.02, 0.03, 0.06, 1)
        bpy.ops.mesh.primitive_plane_add(size=60); setmat(bpy.context.active_object, mat("Floor", (0.05, 0.05, 0.06), 0.25))
        ld = bpy.data.lights.new("Key", "AREA"); ld.energy = 900; ld.size = 4; ld.color = (0.6, 0.8, 1.0)
        lo = link(bpy.data.objects.new("Key", ld)); lo.location = (-4, -5, 5); lo.rotation_euler = (Vector((0, 0, 0.5)) - lo.location).to_track_quat("-Z", "Y").to_euler()
        cam = link(bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam"))); cam.data.lens = 40
        cam.location = (5.5, -7.5, 2.6); cam.rotation_euler = (Vector((0, 0, 0.8)) - cam.location).to_track_quat("-Z", "Y").to_euler()
        sc.camera = cam; sc.render.filepath = os.path.join(OUT, "prev_" + name + ".png"); bpy.ops.render.render(write_still=True)
print("DONE")
