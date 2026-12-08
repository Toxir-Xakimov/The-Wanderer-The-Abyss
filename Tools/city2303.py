# Converts the owner's city (futuristic_city_2303_3m_faces.glb) into Assets/Wanderer/Resources/City2303.bytes
# Run:  blender -b -P Tools/city2303.py
#  - welds and splits the one big mesh into its pieces (towers, plazas, roads, the little people and cars)
#  - clears one city block (tower and plinth) for the landing pad and moves that block to the origin
#  - cuts the city into 16 x 16 tiles; per tile: "B" buildings/structures, "P" people (small figures on the ground)
#    and one "G" chunk for the ground slab and long roads
#  - writes positions, normals (half) and colours (bytes) in Unity's axes, ready to drop into a Mesh
import bpy, numpy as np, struct, time, sys
SRC = r"C:\Users\Lenovo\Downloads\futuristic_city_2303_3m_faces.glb"
OUT = r"D:\Games\WandererUnity\Assets\Wanderer\Resources\City2303.bytes"
t0 = time.time()
def log(*a): print("[city]", "%.0fs" % (time.time() - t0), *a); sys.stdout.flush()

bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.gltf(filepath=SRC)
o = [x for x in bpy.context.scene.objects if x.type == "MESH"][0]
me = o.data
V = len(me.vertices); P = len(me.polygons); L = len(me.loops)
co = np.zeros(V * 3, np.float32); me.vertices.foreach_get("co", co); co = co.reshape(-1, 3)
lv = np.zeros(L, np.int64); me.loops.foreach_get("vertex_index", lv)
ls = np.zeros(P, np.int64); me.polygons.foreach_get("loop_start", ls)
lt = np.zeros(P, np.int64); me.polygons.foreach_get("loop_total", lt)
assert (lt == 3).all()
tri = lv.reshape(-1, 3)
ca = me.color_attributes[0]
lc = np.zeros(L * 4, np.float32); ca.data.foreach_get("color", lc); lc = lc.reshape(-1, 4)   # linear floats
vcol = np.zeros((V, 4), np.float32); vcol[lv] = lc                                         # glTF colours are per vertex
log("loaded", V, P)

# ---- pieces
q = np.round(co * 50).astype(np.int64)
_, wid = np.unique(q, axis=0, return_inverse=True); wid = wid.ravel()
a = wid[tri.ravel()]; b = wid[tri[:, [1, 2, 0]].ravel()]
lab = np.arange(wid.max() + 1)
for it in range(500):
    m = np.minimum(lab[a], lab[b]); old = lab.copy()
    np.minimum.at(lab, a, m); np.minimum.at(lab, b, m)
    lab = lab[lab]; lab = lab[lab]
    if np.array_equal(old, lab): break
_, vcomp = np.unique(lab[wid], return_inverse=True); vcomp = vcomp.ravel()
C = vcomp.max() + 1
fcomp = vcomp[tri[:, 0]]
mn = np.full((C, 3), 1e9, np.float32); mx = np.full((C, 3), -1e9, np.float32)
np.minimum.at(mn, vcomp, co); np.maximum.at(mx, vcomp, co)
sz = mx - mn; foot = np.maximum(sz[:, 0], sz[:, 1]); cen = (mn + mx) / 2
person = (foot < 3) & (sz[:, 2] < 4) & (mn[:, 2] < 2)
ground = foot >= 200
# round 10 (owner: "remove people and cars"): small figures and every car-sized lump (long, low, 2.5-10 m), on the
# ground or floating, are left out of the city
thin = np.minimum(sz[:, 0], sz[:, 1])
vehicle = (foot >= 2.5) & (foot < 10) & (sz[:, 2] < 3.2) & (foot > thin * 1.5) & ~ground
fly = vehicle & (mn[:, 2] > 3)
# the raised walkway tubes between towers ("bridges between buildings"): long, thin, low, up off the ground
# (the 46 sky blocks 30 x 9 m between towers, and the 6 elevated tube lines running right across the city)
bridge = ((foot >= 15) & (thin < 12) & (sz[:, 2] < 10) & (mn[:, 2] > 4)) | ((foot >= 200) & (mn[:, 2] > 10))
ground = ground & ~bridge
# ... and the posts that held the tubes up: thin, standing on a road (roads at 50 mod 100, 24 m wide)
onroad = (np.abs(np.mod(cen[:, 0] - 50, 100) - 50) > 38) | (np.abs(np.mod(cen[:, 1] - 50, 100) - 50) > 38)
bridge |= (foot < 4) & (sz[:, 2] > 4) & (mn[:, 2] < 1) & onroad
# the tall square pillars that carried the tube lines (as tall as the tubes ran: 18, 26, 38, 48 m)
tubeH = np.min(np.abs(sz[:, 2:3] - np.array([[18.0, 26.0, 38.0, 48.0]])), axis=1)
bridge |= (foot < 5) & (np.abs(sz[:, 0] - sz[:, 1]) < 0.3) & (tubeH < 1.0) & (mn[:, 2] < 1.5)
log("pieces", C, "people", person.sum(), "ground", ground.sum(), "cars", (vehicle & ~fly).sum(), "flying", fly.sum(), "bridges", bridge.sum())

# ---- the landing block: nearest block to the middle whose sky is clear once its own tower and plinth are gone
best = None
for bx in range(-300, 301, 100):
    for by in range(-300, 301, 100):
        inblk = (np.abs(cen[:, 0] - bx) < 40) & (np.abs(cen[:, 1] - by) < 40) & ~ground
        keep = ~inblk[fcomp]
        fc = co[tri[:, 0]]
        over = keep & (np.abs(fc[:, 0] - bx) < 40) & (np.abs(fc[:, 1] - by) < 40) & (fc[:, 2] > 1.0) & ~person[fcomp]
        n = int(over.sum()); d = abs(bx) + abs(by)
        if best is None or (n, d) < (best[0], best[1]): best = (n, d, bx, by, inblk)
n, _, BX, BY, clear = best
log("landing block", BX, BY, "faces left over it", n, "pieces removed", clear.sum())
fkeep = ~clear[fcomp] & ~person[fcomp] & ~vehicle[fcomp] & ~bridge[fcomp]

# ---- normals per vertex (area weighted, only along the mesh's own shared vertices)
p0, p1, p2 = co[tri[:, 0]], co[tri[:, 1]], co[tri[:, 2]]
fn = np.cross(p1 - p0, p2 - p0)
vn = np.zeros((V, 3), np.float32)
for k in range(3): np.add.at(vn, tri[:, k], fn)
vn /= np.maximum(np.linalg.norm(vn, axis=1, keepdims=True), 1e-9)

# Unity axes: x = bx, y = bz, z = by (a mirror, so the triangles turn the other way)
U = np.stack([co[:, 0] - BX, co[:, 2], co[:, 1] - BY], 1).astype(np.float32)
UN = np.stack([vn[:, 0], vn[:, 2], vn[:, 1]], 1).astype(np.float16)
UNw = np.concatenate([UN, np.zeros((V, 1), np.float16)], 1)
srgb = np.where(vcol[:, :3] <= 0.0031308, vcol[:, :3] * 12.92, 1.055 * np.power(np.maximum(vcol[:, :3], 0), 1 / 2.4) - 0.055)
UC = np.concatenate([np.clip(srgb * 255 + 0.5, 0, 255), np.full((V, 1), 255)], 1).astype(np.uint8)
vdata = np.zeros(V, dtype=[("p", np.float32, 3), ("n", np.float16, 4), ("c", np.uint8, 4)])
vdata["p"] = U; vdata["n"] = UNw; vdata["c"] = UC

# ---- tiles
N = 16; T = 1300.0 / N
ccx = np.clip(((cen[:, 0] + 650) / T).astype(int), 0, N - 1)
ccz = np.clip(((cen[:, 1] + 650) / T).astype(int), 0, N - 1)
grp = np.where(ground, 2, np.where(person, 1, 0))
fkey = np.where(grp[fcomp] == 2, 2 * N * N, (grp[fcomp] * N * N) + ccz[fcomp] * N + ccx[fcomp])
fkey[~fkeep] = -1
order = np.argsort(fkey, kind="stable"); keys = fkey[order]
uk, starts = np.unique(keys, return_index=True); ends = np.append(starts[1:], len(keys))
chunks = []
for k, s, e in zip(uk, starts, ends):
    if k < 0: continue
    f = order[s:e]
    t = tri[f][:, [0, 2, 1]]                                   # flipped winding for the mirror
    used, inv = np.unique(t.ravel(), return_inverse=True)
    idx = inv.astype(np.uint32)
    g = int(k // (N * N)); r = int(k % (N * N))
    vd = vdata[used]
    chunks.append((r % N, r // N, g, vd, idx))
log("chunks", len(chunks))
with open(OUT, "wb") as fh:
    fh.write(struct.pack("<4sii", b"C230", len(chunks), N))
    for tx, tz, g, vd, idx in chunks:
        big = len(vd) > 65535
        pmin = vd["p"].min(0); pmax = vd["p"].max(0)
        fh.write(struct.pack("<iiiiii6f", tx, tz, g, len(vd), len(idx), 1 if big else 0, *pmin, *pmax))
        fh.write(vd.tobytes())
        ib = idx.astype(np.uint32 if big else np.uint16).tobytes()
        fh.write(ib)
        if len(ib) % 4: fh.write(b"\0" * (4 - len(ib) % 4))
log("wrote", OUT)
# a few numbers for the game code
roads = [(round(float(cen[i, 0] - BX), 1), round(float(cen[i, 1] - BY), 1), round(float(sz[i, 0]), 1), round(float(sz[i, 1]), 1)) for i in np.where(ground)[0]]
log("ROADS", roads)
log("FACES total", int(fkeep.sum()), "people", int((fkeep & person[fcomp]).sum()))
