using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Wanderer.EditorTools
{
    /// <summary>
    /// The ships, modelled here: Explorer-01, the 25.6 m hexagonal lander you travel in (stands on its tail,
    /// nose up), and the Vanguard, the small delta-wing shuttle carried in its bay for flying around a planet.
    /// The exhaust is drawn by ThrusterFX: hot nozzles and a faint short plume, no solid fire cone.
    /// </summary>
    public static partial class PlanetBuilder
    {
        const string ShuttleGen = Root + "/Generated/Shuttle";

        static void EnsureFolderPath(string p)
        {
            if (AssetDatabase.IsValidFolder(p)) return;
            var parent = Path.GetDirectoryName(p).Replace('\\', '/');
            EnsureFolderPath(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(p));
        }

        static T ShuttleAsset<T>(T obj, string name) where T : Object => Save(obj, ShuttleGen + "/" + name);

        // a cross-section of the fuselage: z, half-width, height above / below the centre line, centre height, squareness
        struct Sec { public float z, w, ht, hb, yc, e; public Sec(float z, float w, float ht, float hb, float yc, float e) { this.z = z; this.w = w; this.ht = ht; this.hb = hb; this.yc = yc; this.e = e; } }

        static Vector3 SecPoint(Sec s, float a)
        {
            float c = Mathf.Cos(a), sn = Mathf.Sin(a);
            float px = Mathf.Sign(c) * Mathf.Pow(Mathf.Abs(c), 2f / s.e);
            float py = Mathf.Sign(sn) * Mathf.Pow(Mathf.Abs(sn), 2f / s.e);
            return new Vector3(px * s.w, s.yc + py * (py > 0 ? s.ht : s.hb), s.z);
        }

        /// <summary>A lofted body through the sections, closed at both ends. Downward faces go to submesh 1 (belly).</summary>
        static Mesh Loft(string name, Sec[] secs, int around, bool split)
        {
            var v = new List<Vector3>(); var uv = new List<Vector2>();
            for (int i = 0; i < secs.Length; i++)
                for (int j = 0; j <= around; j++)
                {
                    float a = j / (float)around * Mathf.PI * 2f;
                    v.Add(SecPoint(secs[i], a));
                    uv.Add(new Vector2(j / (float)around * 4f, secs[i].z / 3f));
                }
            int W = around + 1;
            var top = new List<int>(); var bot = new List<int>();
            for (int i = 0; i + 1 < secs.Length; i++)
                for (int j = 0; j < around; j++)
                {
                    int q = i * W + j;
                    var tri = new[] { q, q + 1, q + W, q + 1, q + W + 1, q + W };
                    float ny = (v[q].y + v[q + 1].y) * 0.5f - secs[i].yc;
                    (split && ny < -secs[i].hb * 0.55f ? bot : top).AddRange(tri);
                }
            int tailC = v.Count; v.Add(new Vector3(0f, secs[0].yc, secs[0].z)); uv.Add(Vector2.zero);
            var last = secs[secs.Length - 1];
            int noseC = v.Count; v.Add(new Vector3(0f, last.yc, last.z + 0.05f)); uv.Add(Vector2.zero);
            int L = (secs.Length - 1) * W;
            for (int j = 0; j < around; j++)
            {
                top.AddRange(new[] { tailC, j + 1, j });
                top.AddRange(new[] { noseC, L + j, L + j + 1 });
            }
            var m = new Mesh { name = name };
            m.SetVertices(v); m.SetUVs(0, uv);
            m.subMeshCount = split ? 2 : 1;
            m.SetTriangles(top, 0);
            if (split) m.SetTriangles(bot, 1);
            FaceOutwards(m);
            return m;
        }

        /// <summary>Flips any triangle facing towards the mesh's centre line (z axis through its centre).</summary>
        static void FaceOutwards(Mesh m)
        {
            var verts = m.vertices;
            var b = new Bounds(verts[0], Vector3.zero); foreach (var p in verts) b.Encapsulate(p);
            for (int s = 0; s < m.subMeshCount; s++)
            {
                var tris = m.GetTriangles(s);
                for (int i = 0; i < tris.Length; i += 3)
                {
                    Vector3 a = verts[tris[i]], bb = verts[tris[i + 1]], c = verts[tris[i + 2]];
                    Vector3 mid = (a + bb + c) / 3f;
                    Vector3 axis = new Vector3(b.center.x, b.center.y, Mathf.Clamp(mid.z, b.min.z + 0.3f, b.max.z - 0.3f));
                    if (Vector3.Dot(Vector3.Cross(bb - a, c - a), mid - axis) < 0f) { int k = tris[i + 1]; tris[i + 1] = tris[i + 2]; tris[i + 2] = k; }
                }
                m.SetTriangles(tris, s);
            }
            m.RecalculateNormals(); m.RecalculateTangents(); m.RecalculateBounds();
        }

        /// <summary>A tapered slab (wing, fin): root edge z0..z1 at x=0, tip edge tz0..tz1 at x=span, raised by 'rise'.</summary>
        static Mesh Slab(string name, float z0, float z1, float tz0, float tz1, float span, float rootT, float tipT, float rise)
        {
            Vector3[] p =
            {
                new Vector3(0f, -rootT * 0.5f, z0), new Vector3(0f, -rootT * 0.5f, z1), new Vector3(span, rise - tipT * 0.5f, tz1), new Vector3(span, rise - tipT * 0.5f, tz0),
                new Vector3(0f, rootT * 0.5f, z0), new Vector3(0f, rootT * 0.5f, z1), new Vector3(span, rise + tipT * 0.5f, tz1), new Vector3(span, rise + tipT * 0.5f, tz0),
            };
            int[][] faces = { new[] { 4, 5, 6, 7 }, new[] { 0, 3, 2, 1 }, new[] { 1, 2, 6, 5 }, new[] { 0, 4, 7, 3 }, new[] { 3, 7, 6, 2 }, new[] { 0, 1, 5, 4 } };
            var v = new List<Vector3>(); var t = new List<int>(); var uv = new List<Vector2>();
            Vector3 centre = Vector3.zero; foreach (var q in p) centre += q; centre /= p.Length;
            foreach (var f in faces)
            {
                int s = v.Count;
                foreach (int i in f) { v.Add(p[i]); uv.Add(new Vector2(p[i].x / 3f, p[i].z / 3f)); }
                Vector3 a = p[f[0]], b = p[f[1]], c = p[f[2]];
                bool flip = Vector3.Dot(Vector3.Cross(b - a, c - a), (a + c) * 0.5f - centre) < 0f;
                if (!flip) t.AddRange(new[] { s, s + 1, s + 2, s, s + 2, s + 3 });
                else t.AddRange(new[] { s, s + 2, s + 1, s, s + 3, s + 2 });
            }
            var m = new Mesh { name = name };
            m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(t, 0);
            m.RecalculateNormals(); m.RecalculateTangents(); m.RecalculateBounds();
            return m;
        }

        static Mesh shuttleCyl, shuttleNozzle, shuttleDisc;
        static Material sHull, sBelly, sTrim, sGlass, sNozzle, sNav, sNavR, sNavG, sHeat;

        static bool shuttleFresh;

        static void ShuttleParts()
        {
            EnsureFolderPath(ShuttleGen);
            if (!shuttleFresh)
            {
                // the first build after a recompile makes the meshes again (so changes to the model show up)
                foreach (var n in new[] { "Fuselage", "Canopy", "Wing", "Fin", "Nozzle", "Disc", "ExplorerHull", "ExplorerBase", "ExplorerBand", "HexPlate", "VanguardBody", "VanguardCanopy", "VanguardWing", "VanguardFin" }) AssetDatabase.DeleteAsset(ShuttleGen + "/" + n + ".asset");
                shuttleFresh = true;
            }
            var panel = AssetDatabase.LoadAssetAtPath<Texture2D>(Tex + "/int_panel.png");
            bool have = sHull != null && AssetDatabase.GetAssetPath(sHull).StartsWith(Gen);   // made once per world: remaking would orphan earlier parts
            if (!have) {
            sHull = Lit("ShuttleHull", new Color(0.86f, 0.87f, 0.89f), 0.55f, panel, new Vector2(1f, 1f)); sHull.SetFloat("_Metallic", 0.25f);
            sBelly = Lit("ShuttleBelly", new Color(0.13f, 0.135f, 0.14f), 0.35f, panel, new Vector2(2f, 2f));
            sTrim = Lit("ShuttleTrim", new Color(0.24f, 0.25f, 0.27f), 0.6f); sTrim.SetFloat("_Metallic", 0.8f);
            sGlass = Lit("ShuttleGlass", new Color(0.03f, 0.06f, 0.08f), 0.97f); sGlass.SetFloat("_Metallic", 0.6f);
            sNozzle = Lit("ShuttleNozzle", new Color(0.16f, 0.15f, 0.14f), 0.45f); sNozzle.SetFloat("_Metallic", 0.9f);
            sNavR = Lit("ShuttleNavRed", Color.black, 0.5f, null, null, new Color(3f, 0.15f, 0.1f));
            sNavG = Lit("ShuttleNavGreen", Color.black, 0.5f, null, null, new Color(0.15f, 3f, 0.4f));
            sNav = Lit("ShuttleNavWhite", Color.black, 0.5f, null, null, new Color(2.5f, 2.5f, 2.5f));
            sHeat = Lit("ShuttleNozzleHeat", Color.black, 0.6f, null, null, new Color(1.3f, 0.45f, 0.15f));
            sAccent = Lit("ShuttleAccent", new Color(0.92f, 0.45f, 0.12f), 0.45f);
            }
            shuttleCyl = Resources.GetBuiltinResource<Mesh>("Cylinder.fbx");
            shuttleNozzle = AssetDatabase.LoadAssetAtPath<Mesh>(ShuttleGen + "/Nozzle.asset");
            if (shuttleNozzle == null)
                shuttleNozzle = ShuttleAsset(Lathe("Nozzle", new[] {
                    new Vector2(0.42f, 0f), new Vector2(0.46f, -0.15f), new Vector2(0.56f, -0.45f), new Vector2(0.66f, -0.8f), new Vector2(0.7f, -0.95f),
                    new Vector2(0.64f, -0.95f), new Vector2(0.58f, -0.78f), new Vector2(0.48f, -0.42f), new Vector2(0.38f, -0.12f), new Vector2(0.34f, 0f) }, 28), "Nozzle.asset");
            shuttleDisc = AssetDatabase.LoadAssetAtPath<Mesh>(ShuttleGen + "/Disc.asset");
            if (shuttleDisc == null) shuttleDisc = ShuttleAsset(DiscMesh(24), "Disc.asset");
        }

        /// <summary>A flat disc of radius 0.5 facing +Y.</summary>
        static Mesh DiscMesh(int seg)
        {
            var v = new List<Vector3> { Vector3.zero }; var t = new List<int>();
            for (int i = 0; i <= seg; i++) { float a = i / (float)seg * Mathf.PI * 2f; v.Add(new Vector3(Mathf.Cos(a) * 0.5f, 0f, Mathf.Sin(a) * 0.5f)); }
            for (int i = 1; i <= seg; i++) t.AddRange(new[] { 0, i + 1, i });
            var m = new Mesh { name = "Disc" };
            m.SetVertices(v); m.SetTriangles(t, 0); m.RecalculateNormals(); m.RecalculateBounds();
            if (m.normals[0].y < 0f) { t.Reverse(); m.SetTriangles(t, 0); m.RecalculateNormals(); }
            return m;
        }

        static Mesh LoadOr(string name, System.Func<Mesh> make)
        {
            var m = AssetDatabase.LoadAssetAtPath<Mesh>(ShuttleGen + "/" + name + ".asset");
            return m != null ? m : ShuttleAsset(make(), name + ".asset");
        }

        public const float ExplorerHeight = 25.6f;     // pads to nose tip
        public const float ExplorerRadius = 3.3f;      // hexagonal hull, centre to corner
        public const float ExplorerReach = 9.5f;       // centre to the outside of a landing pad

        // the hull's outline: (corner radius, height), pads at y = 0
        static readonly Vector2[] ExplorerProfile =
        {
            new Vector2(0f, 1.55f), new Vector2(2.5f, 1.55f), new Vector2(3.0f, 2.3f), new Vector2(3.3f, 3.2f), new Vector2(3.3f, 15.6f),
            new Vector2(3.1f, 17.3f), new Vector2(2.75f, 19.3f), new Vector2(2.2f, 21.2f), new Vector2(1.5f, 22.9f), new Vector2(0.8f, 24.3f),
            new Vector2(0.3f, 25.2f), new Vector2(0f, 25.6f),
        };

        static float HullR(float y)
        {
            var p = ExplorerProfile;
            for (int i = 0; i + 1 < p.Length; i++)
                if (y >= p[i].y && y <= p[i + 1].y) return Mathf.Lerp(p[i].x, p[i + 1].x, Mathf.InverseLerp(p[i].y, p[i + 1].y, y));
            return 0f;
        }

        /// <summary>A lathe with flat facets (seg = 6 makes a hexagonal prism), corners starting at angle a0.</summary>
        static Mesh FacetLathe(string name, Vector2[] prof, int seg, float a0Deg, float yc = float.NaN)
        {
            if (float.IsNaN(yc)) { yc = 0f; foreach (var q in prof) yc += q.y / prof.Length; }
            var v = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            for (int i = 0; i + 1 < prof.Length; i++)
                for (int j = 0; j < seg; j++)
                {
                    float a = a0Deg * Mathf.Deg2Rad + j / (float)seg * Mathf.PI * 2f, b = a + Mathf.PI * 2f / seg;
                    Vector3 p00 = new Vector3(Mathf.Cos(a) * prof[i].x, prof[i].y, Mathf.Sin(a) * prof[i].x);
                    Vector3 p01 = new Vector3(Mathf.Cos(b) * prof[i].x, prof[i].y, Mathf.Sin(b) * prof[i].x);
                    Vector3 p10 = new Vector3(Mathf.Cos(a) * prof[i + 1].x, prof[i + 1].y, Mathf.Sin(a) * prof[i + 1].x);
                    Vector3 p11 = new Vector3(Mathf.Cos(b) * prof[i + 1].x, prof[i + 1].y, Mathf.Sin(b) * prof[i + 1].x);
                    int s = v.Count;
                    v.Add(p00); v.Add(p01); v.Add(p11); v.Add(p10);
                    float w = Mathf.Max(prof[i].x, prof[i + 1].x);
                    uv.Add(new Vector2(0f, prof[i].y / 3f)); uv.Add(new Vector2(w / 3f, prof[i].y / 3f)); uv.Add(new Vector2(w / 3f, prof[i + 1].y / 3f)); uv.Add(new Vector2(0f, prof[i + 1].y / 3f));
                    Vector3 mid = (p00 + p01 + p10 + p11) * 0.25f, outw = mid - Vector3.up * yc;    // away from a point on the axis
                    Vector3 n = Vector3.Cross(p01 - p00, p11 - p00) + Vector3.Cross(p11 - p00, p10 - p00);   // normal of (s, s+1, s+2, s+3)
                    if (Vector3.Dot(n, outw) > 0f) t.AddRange(new[] { s, s + 1, s + 2, s, s + 2, s + 3 });
                    else t.AddRange(new[] { s, s + 2, s + 1, s, s + 3, s + 2 });
                }
            var m = new Mesh { name = name };
            m.SetVertices(v); m.SetUVs(0, uv); m.SetTriangles(t, 0);
            m.RecalculateNormals(); m.RecalculateTangents(); m.RecalculateBounds();
            return m;
        }

        static Mesh hexPlate;
        static Material sDark0() => sBelly;
        static Material sAccent;

        /// <summary>A point on hull face k (0..5, face k faces angle 30 + 60k) at height y, 'side' metres across it, 'out' off it.</summary>
        static Vector3 OnFace(int k, float y, float side, float outOff, out Quaternion facing)
        {
            float ak = (30f + 60f * k) * Mathf.Deg2Rad;
            Vector3 n = new Vector3(Mathf.Cos(ak), 0f, Mathf.Sin(ak)), tng = new Vector3(-Mathf.Sin(ak), 0f, Mathf.Cos(ak));
            float ap = HullR(y) * 0.8660254f;
            float lean = (HullR(y + 0.3f) - HullR(y - 0.3f)) / 0.6f * 0.8660254f;          // the face leans in as the nose narrows
            Vector3 nt = (n - Vector3.up * lean).normalized;
            facing = Quaternion.LookRotation(nt, Vector3.up);
            return n * ap + tng * side + Vector3.up * y + nt * outOff;
        }

        static GameObject Strut(Transform parent, string name, Mesh mesh, Material mat, Vector3 a, Vector3 b, float thick)
        {
            Vector3 d = b - a;
            var go = Part(parent, name, mesh, mat, (a + b) * 0.5f, Vector3.zero, new Vector3(thick, d.magnitude * (mesh == Cube ? 1f : 0.5f), thick));
            go.transform.localRotation = Quaternion.FromToRotation(Vector3.up, d.normalized);
            return go;
        }

        /// <summary>
        /// Builds the Wanderer (2303) under 'tr' from the Blender model (Models/Ship/WandererShip.fbx, Blender/ship2303.py):
        /// a 25.6 m silver lander with a cockpit near the nose, a ladder up the front to the hatch and four hydraulic
        /// landing legs that fold up in flight. Nose along +Y, feet at y = 0, front (ladder) = +Z.
        /// 'flame' is the exhaust holder the controllers scale with thrust; 'fl' the engine light.
        /// </summary>
        static void ShipModel(Transform tr, out Transform flame, out Light fl)
        {
            ShuttleParts();
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "/Models/Ship/WandererShip.fbx");
            var g = (GameObject)PrefabUtility.InstantiatePrefab(model);
            PrefabUtility.UnpackPrefabInstance(g, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);   // so legs, doors and engines can hang from their own hinges
            g.name = "Wanderer (model)";
            g.transform.position = Vector3.zero; g.transform.rotation = Quaternion.identity; g.transform.localScale = Vector3.one;
            foreach (var r in g.GetComponentsInChildren<Renderer>())
            {
                var ms = r.sharedMaterials;
                for (int k = 0; k < ms.Length; k++) ms[k] = ShipMat(ms[k] != null ? ms[k].name : "");
                r.sharedMaterials = ms;
                r.shadowCastingMode = ShadowCastingMode.On;
            }
            foreach (var r in g.GetComponentsInChildren<Renderer>())
                if (r.name.StartsWith("Cabin")) { r.shadowCastingMode = ShadowCastingMode.Off; r.enabled = false; }
            // collision shapes from the model (outer hull with the hatch opening, the decks, walls and furniture): invisible
            foreach (var mf in g.GetComponentsInChildren<MeshFilter>(true))
                if (mf.name.StartsWith("Col"))
                {
                    var mc = mf.gameObject.AddComponent<MeshCollider>(); mc.sharedMesh = mf.sharedMesh;
                    var mr = mf.GetComponent<MeshRenderer>(); if (mr != null) Object.DestroyImmediate(mr);
                }
            // turn the model so its front (the ladder, marked by the "Front" empty) faces +Z, then stand it on y = 0
            var front = FindDeepT(g.transform, "Front");
            if (front != null)
            {
                Vector3 f = front.position; f.y = 0f;
                if (f.sqrMagnitude > 0.01f) g.transform.rotation = Quaternion.FromToRotation(f.normalized, Vector3.forward) * g.transform.rotation;
            }
            Bounds b = default; bool first = true;
            foreach (var r in g.GetComponentsInChildren<Renderer>()) { if (first) { b = r.bounds; first = false; } else b.Encapsulate(r.bounds); }
            g.transform.position = new Vector3(-b.center.x, -b.min.y, -b.center.z);
            Debug.Log("[Wanderer] ship model size " + b.size);

            // the legs hang from pivots at their hips (so the rig can swing them up against the hull)
            var legPivots = new List<Transform>(); var legFolded = new List<Quaternion>();
            for (int i = 0; i < 4; i++)
            {
                var leg = FindDeepT(g.transform, "Leg" + i);
                if (leg == null) continue;
                var pivot = new GameObject("Leg pivot " + i).transform;
                pivot.position = leg.position; pivot.rotation = Quaternion.identity;
                Bounds lb = default; bool lf = true;
                foreach (var r in leg.GetComponentsInChildren<Renderer>()) { if (lf) { lb = r.bounds; lf = false; } else lb.Encapsulate(r.bounds); }
                pivot.SetParent(g.transform, true);
                leg.SetParent(pivot, true);
                Vector3 d = pivot.position; d.y = 0f; d.Normalize();                       // outward from the hull
                Vector3 foot = FootPoint(leg) - pivot.position;
                legPivots.Add(pivot); legFolded.Add(Quaternion.FromToRotation(foot, Vector3.down));    // swung in to hang straight down
            }
            // the two doors over each leg's slot in the hull swing outwards on their outer edges
            var legDoorPivots = new List<Transform>(); var legDoorOpen = new List<Quaternion>();
            for (int i = 0; i < 4; i++)
                foreach (string ab in new[] { "a", "b" })
                {
                    var door = FindDeepT(g.transform, "LegDoor" + i + ab);
                    if (door == null) continue;
                    var pivot = new GameObject("Leg door pivot " + i + ab).transform;
                    pivot.position = door.position; pivot.rotation = Quaternion.identity;
                    pivot.SetParent(g.transform, true); door.SetParent(pivot, true);
                    var db = door.GetComponent<Renderer>().bounds;
                    Vector3 c = db.center - pivot.position; c.y = 0f;
                    Vector3 outw = pivot.position; outw.y = 0f; outw.Normalize();
                    Quaternion qa = Quaternion.AngleAxis(100f, Vector3.up), qb = Quaternion.AngleAxis(-100f, Vector3.up);
                    legDoorPivots.Add(pivot); legDoorOpen.Add(Vector3.Dot(qa * c, outw) > Vector3.Dot(qb * c, outw) ? qa : qb);
                }
            // the bay doors swing open on their outer edge (down and out); closed as built
            var doorPivots = new List<Transform>(); var doorOpen = new List<Quaternion>();
            for (int i = 0; i < 4; i++)
            {
                var door = FindDeepT(g.transform, "Door" + i);
                if (door == null) continue;
                var pivot = new GameObject("Door pivot " + i).transform;
                pivot.position = door.position; pivot.rotation = Quaternion.identity;
                pivot.SetParent(g.transform, true); door.SetParent(pivot, true);
                Vector3 d = pivot.position; d.y = 0f; d.Normalize();
                Vector3 axis = new Vector3(-d.z, 0f, d.x);
                Quaternion qa = Quaternion.AngleAxis(110f, axis), qb = Quaternion.AngleAxis(-110f, axis);
                doorPivots.Add(pivot); doorOpen.Add((qa * -d).y < (qb * -d).y ? qa : qb);   // the door's inner tip swings down
            }
            g.transform.SetParent(tr, false);
            // the engines ride on a slide: up into the bay when landed
            var engPivot = new GameObject("Engine slide").transform; engPivot.SetParent(tr, false);
            var engines = FindDeepT(g.transform, "Engines");
            if (engines != null) engines.SetParent(engPivot, true);

            var rig = tr.gameObject.AddComponent<LegRig>();
            rig.legs = legPivots.ToArray(); rig.folded = legFolded.ToArray();
            rig.legRest = legPivots.ConvertAll(p => p.localPosition).ToArray(); rig.legSlide = new Vector3(0f, 4f, 0f);
            rig.legDoors = legDoorPivots.ToArray(); rig.legDoorOpen = legDoorOpen.ToArray();
            rig.bayDoors = doorPivots.ToArray(); rig.bayOpen = doorOpen.ToArray();
            rig.engines = engPivot; rig.engineTravel = 2.2f;
            // the hatch: the door hangs from a hinge on its edge and swings out
            HatchDoor hatch = null;
            var doorT = FindDeepT(g.transform, "HatchDoor");
            if (doorT != null)
            {
                var hp = new GameObject("Hatch hinge").transform;
                hp.position = doorT.position; hp.rotation = tr.rotation;
                hp.SetParent(g.transform, true); doorT.SetParent(hp, true);
                doorT.gameObject.AddComponent<BoxCollider>();
                hatch = tr.gameObject.AddComponent<HatchDoor>();
                hatch.hinge = hp;
                var db = doorT.GetComponent<Renderer>().bounds;
                Vector3 c = tr.InverseTransformVector(db.center - hp.position); c.y = 0f;
                Vector3 outw = tr.InverseTransformPoint(hp.position); outw.y = 0f; outw.Normalize();
                Quaternion qa = Quaternion.AngleAxis(100f, Vector3.up), qb = Quaternion.AngleAxis(-100f, Vector3.up);
                hatch.openRot = Vector3.Dot(qa * c, outw) > Vector3.Dot(qb * c, outw) ? qa : qb;
                // round 9: a sealed plug door - the hinge arms push it straight out first, then it swings; two locking wheels
                Vector3 wOut = hp.position - tr.position; wOut -= tr.up * Vector3.Dot(wOut, tr.up); wOut.Normalize();
                hatch.pushOut = g.transform.InverseTransformVector(wOut * 0.45f);
                hatch.wheelAxis = doorT.InverseTransformDirection(wOut).normalized;
                var wheelList = new List<Transform>();
                foreach (var wn in new[] { "HatchWheel", "HatchWheelIn" })
                {
                    var wt = FindDeepT(g.transform, wn);
                    if (wt != null) { wt.SetParent(doorT, true); wheelList.Add(wt); }
                }
                hatch.wheels = wheelList.ToArray();
                var use = FindDeepT(g.transform, "HatchUse");
                hatch.use = use != null ? tr.InverseTransformPoint(use.position) : new Vector3(0f, 17.7f, 2.9f);
            }
            // ladders: up the hull to the hatch, and inside from deck to deck (marked by empties in the model)
            foreach (var tag in new[] { "LadOut", "LadA", "LadB" })
            {
                Transform B = FindDeepT(g.transform, tag + "_B"), T = FindDeepT(g.transform, tag + "_T"), O = FindDeepT(g.transform, tag + "_O"), X = FindDeepT(g.transform, tag + "_X");
                if (B == null || T == null || O == null || X == null) { Debug.LogWarning("[Wanderer] ladder marks missing: " + tag); continue; }
                var lg = new GameObject("Ladder " + tag); lg.transform.SetParent(tr, false);
                var lad = lg.AddComponent<Ladder>();
                lad.bottom = tr.InverseTransformPoint(B.position); lad.top = tr.InverseTransformPoint(T.position);
                lad.outward = tr.InverseTransformDirection(O.position - B.position).normalized;
                lad.exit = tr.InverseTransformPoint(X.position); lad.hasExit = true;
                if (tag == "LadOut") lad.door = hatch;
            }
            // the deck lamps (on only while you are aboard) and the turning hologram in the science bay
            for (int k = 0; k < 4; k++)
            {
                var lt = FindDeepT(g.transform, "CabinLamp" + k);
                if (lt == null) continue;
                var l = lt.gameObject.AddComponent<Light>();
                l.type = LightType.Point; l.color = new Color(1f, 0.88f, 0.72f); l.range = 4.8f; l.intensity = 1.5f; l.shadows = LightShadows.None; l.enabled = false;
            }
            var holoT = FindDeepT(g.transform, "CabinHolo");
            if (holoT != null) holoT.gameObject.AddComponent<Spin>().degreesPerSecond = new Vector3(0f, 0f, 18f);

            // the cabin lamps (on only in the cockpit view)
            var cabLamp = FindDeepT(g.transform, "CabinLamp");
            if (cabLamp != null)
            {
                var l1 = cabLamp.gameObject.AddComponent<Light>();
                l1.type = LightType.Point; l1.color = new Color(0.85f, 0.92f, 1f); l1.range = 5.5f; l1.intensity = 1.4f; l1.shadows = LightShadows.None; l1.enabled = false;
                var l2 = new GameObject("CabinLamp console").AddComponent<Light>();
                l2.transform.SetParent(cabLamp, false); l2.transform.localPosition = Vector3.zero;
                l2.transform.position = cabLamp.position + tr.forward * 1.3f - tr.up * 1.3f;
                l2.type = LightType.Point; l2.color = new Color(0.35f, 0.75f, 1f); l2.range = 2.6f; l2.intensity = 0.9f; l2.shadows = LightShadows.None; l2.enabled = false;
            }
            var lampGo = new GameObject("Beacon");
            lampGo.transform.SetParent(tr, false);
            lampGo.transform.localPosition = new Vector3(0f, 26.4f, 0f);
            var lamp = lampGo.AddComponent<Light>();
            lamp.type = LightType.Point; lamp.color = new Color(1f, 0.45f, 0.2f); lamp.range = 14f; lamp.intensity = 2f;

            // ---- exhaust: the holder the controllers scale with thrust (y only); plumes point down from the five bells
            Vector3[] bells = { Vector3.zero, new Vector3(1.35f, 0f, 1.35f), new Vector3(-1.35f, 0f, 1.35f), new Vector3(1.35f, 0f, -1.35f), new Vector3(-1.35f, 0f, -1.35f) };
            var holder = new GameObject("Engine flame");
            holder.transform.SetParent(engPivot, false);
            holder.transform.localPosition = new Vector3(0f, 0.7f, 0f);
            for (int i = 0; i < bells.Length; i++)
                Thruster(holder.transform, bells[i], Quaternion.LookRotation(Vector3.down, Vector3.forward), i == 0 ? 1.6f : 1.1f);
            flame = holder.transform;
            holder.SetActive(false);                       // the controllers switch it on with thrust

            // re-entry plasma: a bow shock over the nose (faint), trailing down the hull
            var flameShader = Shader.Find("Wanderer/Flame");
            if (flameShader != null)
            {
                var shock = LoadOr("PlasmaMesh", () => Lathe("Plasma", new[] { new Vector2(0f, 0f), new Vector2(1.2f, -0.12f), new Vector2(2.3f, -0.45f), new Vector2(2.9f, -0.9f), new Vector2(3.1f, -1f) }, 32));
                var pm = AssetDatabase.LoadAssetAtPath<Material>(ShuttleGen + "/Plasma.mat");
                if (pm == null)
                {
                    pm = new Material(flameShader);
                    pm.SetColor("_Core", new Color(1.2f, 0.9f, 0.65f)); pm.SetColor("_Outer", new Color(1.2f, 0.35f, 0.1f)); pm.SetColor("_Edge", new Color(1f, 0.5f, 0.2f));
                    ShuttleAsset(pm, "Plasma.mat");
                }
                var pgo = Part(tr, "Re-entry plasma", shock, pm, new Vector3(0f, 26.1f, 0f), Vector3.zero, new Vector3(1.3f, 25f, 1.3f));
                pgo.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
                pgo.AddComponent<PlasmaShell>();
                pgo.GetComponent<MeshRenderer>().enabled = false;
            }

            var flGo = new GameObject("Engine light");
            flGo.transform.SetParent(engPivot, false);
            flGo.transform.localPosition = new Vector3(0f, 0.4f, 0f);
            fl = flGo.AddComponent<Light>();
            fl.type = LightType.Point; fl.color = new Color(0.7f, 0.8f, 1f); fl.range = 26f; fl.intensity = 0f; fl.enabled = false;
        }

        /// <summary>The cabin's materials (Blender names Cab_*): soft panels, dark trim, lit screens, light strips, glass.</summary>
        static Material CabinMat(string n)
        {
            if (!AssetDatabase.IsValidFolder(ShipMatDir)) AssetDatabase.CreateFolder(Root + "/Generated", "Ship");
            string key = n.Split('.')[0];
            string path = ShipMatDir + "/" + key + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            bool fresh = m == null;
            if (fresh) m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = key };
            Color c = new Color(0.6f, 0.6f, 0.6f); float sm = 0.4f, me = 0f; Color? emit = null; Texture2D tex = null;
            switch (key)
            {
                case "Cab_Panel": c = new Color(0.62f, 0.63f, 0.62f); sm = 0.35f; break;
                case "Cab_Trim": c = new Color(0.07f, 0.075f, 0.085f); sm = 0.55f; me = 0.6f; break;
                case "Cab_Floor": c = new Color(0.11f, 0.115f, 0.12f); sm = 0.3f; me = 0.4f; break;
                case "Cab_Seat": c = new Color(0.05f, 0.05f, 0.058f); sm = 0.3f; break;
                case "Cab_Screen": c = Color.white; sm = 0.3f; tex = ScreenAtlas(); emit = new Color(1.6f, 1.6f, 1.6f); break;
                case "Cab_Light": c = new Color(0.6f, 0.9f, 1f); sm = 0.5f; emit = new Color(0.5f, 1.3f, 1.8f); break;
                case "Cab_Amber": c = new Color(1f, 0.55f, 0.15f); sm = 0.5f; emit = new Color(1.3f, 0.5f, 0.08f); break;
                case "Cab_Glass": c = new Color(0.7f, 0.82f, 0.9f, 0.08f); sm = 0.97f; break;
                case "Cab_Yellow": c = new Color(0.8f, 0.6f, 0.06f); sm = 0.4f; break;
                case "Cab_White": c = new Color(0.8f, 0.81f, 0.8f); sm = 0.45f; break;
                case "Cab_Holo": c = new Color(0.3f, 0.8f, 1f, 0.07f); sm = 0.5f; emit = new Color(0.12f, 0.45f, 0.75f); break;
                case "Cab_Fabric": c = new Color(0.07f, 0.075f, 0.08f); sm = 0.1f; break;
                case "Cab_Plant": c = new Color(0.12f, 0.36f, 0.08f); sm = 0.3f; break;
                case "Cab_Warm": c = new Color(1f, 0.85f, 0.6f); sm = 0.5f; emit = new Color(2.2f, 1.75f, 1.1f); break;
            }
            Texture2D nrm = null;
            if (key == "Cab_Panel")                       // worn metal panels with rivets (the hull's texture, darker)
            {
                c = new Color(0.62f, 0.63f, 0.62f); me = 0.35f; sm = 0.4f;
                tex = AssetDatabase.LoadAssetAtPath<Texture2D>(Root + "/Models/Ship/ship_metal_albedo.png");
                nrm = AssetDatabase.LoadAssetAtPath<Texture2D>(Root + "/Models/Ship/ship_metal_normal.png");
            }
            if (key == "Cab_Floor") { tex = GrateTex(); c = Color.white; }
            m.SetColor("_BaseColor", c); m.SetFloat("_Smoothness", sm); m.SetFloat("_Metallic", me);
            m.SetTexture("_BaseMap", tex);
            if (nrm != null) { m.SetTexture("_BumpMap", nrm); m.SetFloat("_BumpScale", 1f); m.EnableKeyword("_NORMALMAP"); }
            // indoors: no sky reflections (the probe outside would wash the screens out in sunlight)
            m.SetFloat("_EnvironmentReflections", 0f); m.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
            if (key == "Cab_Screen" || key == "Cab_Light" || key == "Cab_Amber") { m.SetFloat("_SpecularHighlights", 0f); m.EnableKeyword("_SPECULARHIGHLIGHTS_OFF"); }
            if (emit.HasValue)
            {
                m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", emit.Value);
                m.SetTexture("_EmissionMap", key == "Cab_Screen" ? tex : null);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            if (key == "Cab_Glass" || key == "Cab_Holo")
            {
                m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 0f);
                m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha); m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                m.SetFloat("_ZWrite", 0f); m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.renderQueue = 3000;
                m.SetOverrideTag("RenderType", "Transparent"); m.SetShaderPassEnabled("ShadowCaster", false);
            }
            if (fresh) AssetDatabase.CreateAsset(m, path); else EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>Floor grating: a 4 m tile of 10 cm cells, dark holes between worn bars.</summary>
        static Texture2D GrateTex()
        {
            string path = ShipMatDir + "/CabinGrate.png";
            var have = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (have != null) return have;
            const int N = 1024; var px = new Color32[N * N]; var rnd = new System.Random(7);
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    int cx = x % 26, cy = y % 26;                                 // ~10 cm cells
                    bool bar = cx < 6 || cy < 6;
                    bool plate = ((x / 256) + (y / 256)) % 2 == 0 && ((x % 256) < 4 || (y % 256) < 4);   // plate seams every metre
                    float n = (float)rnd.NextDouble() * 0.08f + Mathf.PerlinNoise(x * 0.01f, y * 0.01f) * 0.12f;
                    float v = plate ? 0.08f : bar ? 0.34f + n : 0.05f + n * 0.3f;
                    byte b = (byte)(Mathf.Clamp01(v) * 255);
                    px[y * N + x] = new Color32(b, b, (byte)Mathf.Min(255, b + 4), 255);
                }
            var tex = new Texture2D(N, N, TextureFormat.RGBA32, true); tex.SetPixels32(px); tex.Apply();
            System.IO.File.WriteAllBytes(path, tex.EncodeToPNG()); AssetDatabase.ImportAsset(path);
            var ti = AssetImporter.GetAtPath(path) as TextureImporter; if (ti != null) { ti.anisoLevel = 8; ti.SaveAndReimport(); }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        /// <summary>Four cockpit displays in one 1024 texture: a terrain map, a radar, flight graphs and system bars.</summary>
        static Texture2D ScreenAtlas()
        {
            string path = ShipMatDir + "/CabinScreens.png";
            var have = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (have != null) return have;
            const int N = 1024, H = 512;
            var px = new Color32[N * N];
            var rnd = new System.Random(2303);
            Color32 bg = new Color32(4, 12, 22, 255), grid = new Color32(14, 40, 62, 255), cy = new Color32(70, 200, 255, 255),
                    am = new Color32(255, 170, 60, 255), gr = new Color32(90, 255, 170, 255), dim = new Color32(30, 90, 130, 255);
            void Set(int x, int y, Color32 c) { if (x >= 0 && y >= 0 && x < N && y < N) px[y * N + x] = c; }
            void Rect(int x0, int y0, int w, int h, Color32 c) { for (int y = y0; y < y0 + h; y++) for (int x = x0; x < x0 + w; x++) Set(x, y, c); }
            for (int q = 0; q < 4; q++)
            {
                int ox = (q % 2) * H, oy = (q / 2) * H;
                Rect(ox, oy, H, H, bg);
                for (int k = 0; k < H; k += 32) { Rect(ox + k, oy, 1, H, grid); Rect(ox, oy + k, H, 1, grid); }
                Rect(ox + 6, oy + 6, H - 12, 2, dim); Rect(ox + 6, oy + H - 8, H - 12, 2, dim); Rect(ox + 6, oy + 6, 2, H - 12, dim); Rect(ox + H - 8, oy + 6, 2, H - 12, dim);
                // a header line of "text"
                for (int x = 20; x < H - 20; x += rnd.Next(10, 26)) Rect(ox + x, oy + H - 34, rnd.Next(5, 14), 9, q == 3 ? am : cy);
                if (q == 0)          // terrain contour map with a route
                {
                    for (int y = 30; y < H - 50; y++) for (int x = 20; x < H - 20; x++)
                    {
                        float h = Mathf.PerlinNoise(x * 0.012f + 3f, y * 0.012f + 7f) * 10f;
                        if (Mathf.Abs(h - Mathf.Round(h)) < 0.05f) Set(ox + x, oy + y, Mathf.Round(h) % 3 == 0 ? cy : dim);
                    }
                    int px0 = 60, py0 = 60;
                    for (int t = 0; t < 400; t++) { int x = px0 + t, y = py0 + (int)(Mathf.Sin(t * 0.02f) * 60 + t * 0.6f); Rect(ox + x, oy + y, 3, 3, am); }
                    Rect(ox + 300, oy + 290, 14, 14, gr);
                }
                else if (q == 1)     // radar sweep
                {
                    int cx = ox + H / 2, cyy = oy + H / 2 - 16;
                    for (int y = -220; y <= 220; y++) for (int x = -220; x <= 220; x++)
                    {
                        float r = Mathf.Sqrt(x * x + y * y), a = Mathf.Atan2(y, x);
                        if (r > 210) continue;
                        if (Mathf.Abs(r % 52f) < 1.2f || Mathf.Abs(x) < 1 || Mathf.Abs(y) < 1) Set(cx + x, cyy + y, dim);
                        float sweep = Mathf.Repeat(a - 0.6f, Mathf.PI * 2f);
                        if (sweep < 0.9f) { byte g = (byte)(140 * (1f - sweep / 0.9f)); Set(cx + x, cyy + y, new Color32(10, g, (byte)(g * 0.7f), 255)); }
                    }
                    for (int k = 0; k < 9; k++) { float a = (float)rnd.NextDouble() * 6.28f, r = 40 + (float)rnd.NextDouble() * 160; Rect(cx + (int)(Mathf.Cos(a) * r) - 4, cyy + (int)(Mathf.Sin(a) * r) - 4, 8, 8, k % 3 == 0 ? am : gr); }
                }
                else if (q == 2)     // flight graphs
                {
                    for (int line = 0; line < 3; line++)
                    {
                        Color32 c = line == 0 ? cy : line == 1 ? gr : am; float ph = (float)rnd.NextDouble() * 6f;
                        for (int x = 24; x < H - 24; x++)
                        {
                            int y = 90 + line * 120 + (int)(Mathf.Sin(x * 0.03f + ph) * 30 + Mathf.Sin(x * 0.11f + ph) * 10);
                            Rect(ox + x, oy + y, 2, 3, c);
                        }
                    }
                }
                else                 // system bars + status lights
                {
                    for (int b = 0; b < 8; b++)
                    {
                        int y = oy + 50 + b * 52, len = 120 + rnd.Next(0, 300);
                        Rect(ox + 30, y, 440, 26, grid);
                        Rect(ox + 30, y, len, 26, b == 5 ? am : b % 2 == 0 ? cy : gr);
                    }
                }
            }
            var tex = new Texture2D(N, N, TextureFormat.RGBA32, true);
            tex.SetPixels32(px); tex.Apply();
            System.IO.File.WriteAllBytes(path, tex.EncodeToPNG());
            AssetDatabase.ImportAsset(path);
            var ti = AssetImporter.GetAtPath(path) as TextureImporter;
            if (ti != null) { ti.anisoLevel = 8; ti.SaveAndReimport(); }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        /// <summary>The middle of a landing leg's foot pad (its lowest vertices), in world space.</summary>
        public static Vector3 FootPoint(Transform leg)
        {
            float minY = float.MaxValue; var pts = new List<Vector3>();
            foreach (var mf in leg.GetComponentsInChildren<MeshFilter>())
                foreach (var v in mf.sharedMesh.vertices) { var w = mf.transform.TransformPoint(v); pts.Add(w); if (w.y < minY) minY = w.y; }
            Vector3 sum = Vector3.zero; int n = 0;
            foreach (var w in pts) if (w.y < minY + 0.35f) { sum += w; n++; }
            return n > 0 ? sum / n : leg.position + Vector3.down;
        }

        static Transform FindDeepT(Transform t, string name)
        {
            if (t.name == name) return t;
            foreach (Transform c in t) { var f = FindDeepT(c, name); if (f != null) return f; }
            return null;
        }

        const string ShipMatDir = Root + "/Generated/Ship";

        /// <summary>The Blender ship's materials (shared by the game and the films). Updated in place, never deleted,
        /// so scenes built earlier keep their links.</summary>
        public static Material ShipMat(string n)
        {
            string name; Color c; float smooth, metal = 0f; Color? emit = null; string tex = null;
            if (n.StartsWith("Cab_")) return CabinMat(n);
            if (n.Contains("Hull")) { name = "Ship_Hull"; c = new Color(0.95f, 0.95f, 0.97f); smooth = 0.55f; metal = 0.75f; tex = "ship_metal"; }
            else if (n.Contains("Chrome")) { name = "Ship_Chrome"; c = new Color(0.92f, 0.92f, 0.94f); smooth = 0.92f; metal = 1f; }
            else if (n.Contains("Rubber")) { name = "Ship_Rubber"; c = new Color(0.035f, 0.035f, 0.04f); smooth = 0.2f; }
            else if (n.Contains("Blue")) { name = "Ship_Blue"; c = new Color(0.05f, 0.16f, 0.5f); smooth = 0.5f; }
            else if (n.Contains("White")) { name = "Ship_White"; c = new Color(0.85f, 0.85f, 0.85f); smooth = 0.4f; }
            else if (n.Contains("Steel")) { name = "Ship_Steel"; c = new Color(0.5f, 0.5f, 0.52f); smooth = 0.6f; metal = 1f; }
            else if (n.Contains("Tile")) { name = "Ship_Tile"; c = new Color(0.035f, 0.035f, 0.04f); smooth = 0.32f; }
            else if (n.Contains("Nozzle")) { name = "Ship_Nozzle"; c = new Color(0.3f, 0.27f, 0.25f); smooth = 0.6f; metal = 1f; }
            else if (n.Contains("Glow")) { name = "Ship_Glow"; c = new Color(0.3f, 0.15f, 0.08f); smooth = 0.5f; emit = new Color(0.6f, 0.25f, 0.08f); }
            else if (n.Contains("Window")) { name = "Ship_Window"; c = new Color(0.015f, 0.02f, 0.025f); smooth = 0.96f; emit = new Color(0.55f, 0.36f, 0.18f); }
            else if (n.Contains("Stripe")) { name = "Ship_Stripe"; c = new Color(0.75f, 0.32f, 0.08f); smooth = 0.45f; }
            else if (n.Contains("NavRed")) { name = "Ship_NavRed"; c = Color.red; smooth = 0.5f; emit = new Color(6f, 0.3f, 0.2f); }
            else if (n.Contains("NavGreen")) { name = "Ship_NavGreen"; c = Color.green; smooth = 0.5f; emit = new Color(0.3f, 6f, 1f); }
            else { name = "Ship_DarkMetal"; c = new Color(0.16f, 0.16f, 0.17f); smooth = 0.55f; metal = 0.9f; }
            if (!AssetDatabase.IsValidFolder(ShipMatDir)) AssetDatabase.CreateFolder(Root + "/Generated", "Ship");
            string path = ShipMatDir + "/" + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            bool fresh = m == null;
            if (fresh) m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
            m.SetColor("_BaseColor", c); m.SetFloat("_Smoothness", smooth); m.SetFloat("_Metallic", metal);
            if (tex != null)
            {
                string ap = Root + "/Models/Ship/" + tex + "_albedo.png", np = Root + "/Models/Ship/" + tex + "_normal.png";
                var ni = AssetImporter.GetAtPath(np) as TextureImporter;
                if (ni != null && ni.textureType != TextureImporterType.NormalMap) { ni.textureType = TextureImporterType.NormalMap; ni.SaveAndReimport(); }
                foreach (var p in new[] { ap, np })
                {
                    var ti = AssetImporter.GetAtPath(p) as TextureImporter;
                    if (ti != null && ti.anisoLevel != 8) { ti.anisoLevel = 8; ti.SaveAndReimport(); }
                }
                m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(ap));
                var nt = AssetDatabase.LoadAssetAtPath<Texture2D>(np);
                if (nt != null) { m.SetTexture("_BumpMap", nt); m.SetFloat("_BumpScale", 1f); m.EnableKeyword("_NORMALMAP"); }
            }
            if (emit.HasValue)
            {
                m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", emit.Value);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            if (fresh) AssetDatabase.CreateAsset(m, path); else EditorUtility.SetDirty(m);
            return m;
        }
        /// <summary>
        /// The Vanguard: a 7.6 m one-seat delta-wing mini-shuttle with three rear thrusters, a single tall fin and
        /// skid landing gear. Nose along +Z, skids at y = 0. 'exhaust' is scaled with thrust (y only), 'el' is its light.
        /// </summary>
        static void VanguardModel(Transform tr, out Transform exhaust, out Light el)
        {
            ShuttleParts();
            var body = new GameObject("Hull").transform;
            body.SetParent(tr, false);
            var secs = new[]
            {
                new Sec(-3.6f, 0.55f, 0.45f, 0.35f, 1.25f, 3f),
                new Sec(-3.2f, 0.78f, 0.6f, 0.42f, 1.2f, 3.2f),
                new Sec(-1.5f, 0.88f, 0.7f, 0.44f, 1.15f, 3.2f),
                new Sec(0.5f, 0.84f, 0.66f, 0.42f, 1.12f, 3f),
                new Sec(2.0f, 0.66f, 0.5f, 0.36f, 1.08f, 2.6f),
                new Sec(3.0f, 0.42f, 0.3f, 0.28f, 1.0f, 2.3f),
                new Sec(3.7f, 0.15f, 0.1f, 0.1f, 0.95f, 2.1f),
                new Sec(3.95f, 0.03f, 0.03f, 0.03f, 0.94f, 2f),
            };
            var fgo = new GameObject("Fuselage"); fgo.transform.SetParent(body, false);
            fgo.AddComponent<MeshFilter>().sharedMesh = LoadOr("VanguardBody", () => Loft("VanguardBody", secs, 40, true));
            fgo.AddComponent<MeshRenderer>().sharedMaterials = new[] { sHull, sBelly };
            var can = new[]
            {
                new Sec(0.5f, 0.12f, 0.06f, 0.03f, 1.76f, 2.4f),
                new Sec(1.0f, 0.5f, 0.32f, 0.05f, 1.7f, 2.6f),
                new Sec(1.8f, 0.52f, 0.28f, 0.05f, 1.58f, 2.6f),
                new Sec(2.45f, 0.24f, 0.1f, 0.03f, 1.42f, 2.2f),
            };
            Part(body, "Canopy", LoadOr("VanguardCanopy", () => Loft("VanguardCanopy", can, 28, false)), sGlass, Vector3.zero, Vector3.zero, Vector3.one);
            var wing = LoadOr("VanguardWing", () => Slab("VanguardWing", -3.3f, 0.6f, -3.5f, -2.6f, 2.6f, 0.22f, 0.06f, 0.1f));
            foreach (float sx in new[] { -1f, 1f })
            {
                Part(body, "Wing", wing, sHull, new Vector3(sx * 0.72f, 0.88f, 0f), Vector3.zero, new Vector3(sx, 1f, 1f));
                Part(body, "Wing belly", wing, sBelly, new Vector3(sx * 0.72f, 0.84f, 0f), Vector3.zero, new Vector3(sx * 0.98f, 0.6f, 0.98f));
                Part(body, "Wing stripe", Cube, sAccent, new Vector3(sx * 2.1f, 1.0f, -2.4f), new Vector3(0f, sx * -16f, 0f), new Vector3(0.12f, 0.02f, 1.3f));
                Part(body, "Nav light", Ball, sx < 0 ? sNavR : sNavG, new Vector3(sx * 3.32f, 0.98f, -3.05f), Vector3.zero, Vector3.one * 0.1f);
                Part(body, "Side stripe", Cube, sAccent, new Vector3(sx * 0.86f, 1.2f, -0.6f), new Vector3(0f, 0f, sx * -6f), new Vector3(0.02f, 0.08f, 3.2f));
            }
            var fin = LoadOr("VanguardFin", () => Slab("VanguardFin", -3.4f, -1.5f, -3.75f, -3.0f, 1.6f, 0.18f, 0.06f, 0f));
            Part(body, "Tail fin", fin, sHull, new Vector3(0f, 1.72f, 0f), new Vector3(0f, 0f, 90f), Vector3.one);
            Part(body, "Fin light", Ball, sNav, new Vector3(0f, 3.34f, -3.45f), Vector3.zero, Vector3.one * 0.08f);
            // three thrusters in the tail
            Vector3[] noz = { new Vector3(-0.36f, 1.38f, -3.62f), new Vector3(0.36f, 1.38f, -3.62f), new Vector3(0f, 0.98f, -3.62f) };
            foreach (var n in noz)
            {
                Part(body, "Nozzle", shuttleNozzle, sNozzle, n, new Vector3(-90f, 0f, 0f), Vector3.one * 0.5f);
                Part(body, "Nozzle heat", shuttleDisc, sHeat, n + Vector3.back * 0.47f, new Vector3(-90f, 0f, 0f), Vector3.one * 0.5f);
            }
            // skid landing gear
            void Skid(Vector3 top, Vector3 foot, float len)
            {
                Strut(body, "Gear strut", shuttleCyl, sTrim, top, foot + Vector3.up * 0.06f, 0.1f);
                Part(body, "Skid", Cube, sTrim, new Vector3(foot.x, 0.04f, foot.z), Vector3.zero, new Vector3(0.12f, 0.07f, len));
            }
            Skid(new Vector3(0f, 0.75f, 2.1f), new Vector3(0f, 0f, 2.3f), 0.7f);
            Skid(new Vector3(-0.5f, 0.75f, -1.4f), new Vector3(-0.95f, 0f, -1.6f), 1.5f);
            Skid(new Vector3(0.5f, 0.75f, -1.4f), new Vector3(0.95f, 0f, -1.6f), 1.5f);
            Part(body, "Hatch seam", Cube, sTrim, new Vector3(0f, 1.82f, -0.5f), Vector3.zero, new Vector3(0.7f, 0.02f, 0.9f));
            foreach (var r in body.GetComponentsInChildren<MeshRenderer>()) r.shadowCastingMode = ShadowCastingMode.On;

            var holder = new GameObject("Exhaust");
            holder.transform.SetParent(tr, false);
            holder.transform.localPosition = new Vector3(0f, 1.2f, -4.1f);
            holder.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            var inv = Quaternion.Inverse(holder.transform.localRotation);
            foreach (var n in noz)
                Thruster(holder.transform, inv * new Vector3(n.x, n.y - 1.2f, 0f), inv * Quaternion.LookRotation(Vector3.back), 0.45f);
            exhaust = holder.transform;
            holder.SetActive(false);
            var lg = new GameObject("Exhaust light"); lg.transform.SetParent(tr, false); lg.transform.localPosition = new Vector3(0f, 1.2f, -5f);
            el = lg.AddComponent<Light>(); el.type = LightType.Point; el.color = new Color(0.7f, 0.8f, 1f); el.range = 10f; el.intensity = 0f;
        }

        static Material plumeMat;

        /// <summary>One exhaust: a faint short plume of hot gas (particles), driven by ThrusterFX.</summary>
        static void Thruster(Transform holder, Vector3 localPos, Quaternion localRot, float size)
        {
            plumeMat = AssetDatabase.LoadAssetAtPath<Material>(ShuttleGen + "/Plume.mat");
            if (plumeMat == null)
            {
                var baseMat = AssetDatabase.LoadAssetAtPath<Material>("Packages/com.unity.render-pipelines.universal/Runtime/Materials/ParticlesUnlit.mat");
                plumeMat = new Material(baseMat);
                plumeMat.SetFloat("_Surface", 1f); plumeMat.SetFloat("_Blend", 2f);
                plumeMat.SetFloat("_SrcBlend", 1f); plumeMat.SetFloat("_DstBlend", 1f); plumeMat.SetFloat("_ZWrite", 0f);
                plumeMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); plumeMat.EnableKeyword("_BLENDMODE_ADD");
                plumeMat.SetColor("_BaseColor", Color.white);
                plumeMat.renderQueue = 3000;
                ShuttleAsset(plumeMat, "Plume.mat");
            }
            var go = new GameObject("Exhaust");
            go.transform.SetParent(holder, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true; main.playOnAwake = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.14f, 0.24f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(18f * size, 26f * size);
            main.startSize = new ParticleSystem.MinMaxCurve(0.55f * size, 0.9f * size);
            main.startColor = new Color(0.55f, 0.7f, 1f, 0.2f);
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.scalingMode = ParticleSystemScalingMode.Local;          // the holder's thrust scaling does not stretch it
            main.maxParticles = 400;
            var em = ps.emission; em.rateOverTime = 0f;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 3.5f; sh.radius = 0.28f * size;
            var sz = ps.sizeOverLifetime; sz.enabled = true; sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.7f, 1f, 1.9f));
            var col = ps.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(new Color(0.75f, 0.85f, 1f), 0f), new GradientColorKey(new Color(1f, 0.62f, 0.35f), 0.45f), new GradientColorKey(new Color(0.6f, 0.45f, 0.4f), 1f) },
                      new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0.4f, 0.4f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = plumeMat;
            r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            var fx = go.AddComponent<ThrusterFX>();
            fx.rate = 240f * size;
            ps.Play();
            // the flame itself (owner, round 9: "there is no fire"): a hot blue-white core going orange, a clear shape
            // that the holder's thrust scaling stretches from a short idle flame to a long full-power one
            var flameShader = Shader.Find("Wanderer/Flame");
            if (flameShader != null)
            {
                var fm = AssetDatabase.LoadAssetAtPath<Material>(ShuttleGen + "/EngineFlame.mat");
                if (fm == null)
                {
                    fm = new Material(flameShader);
                    fm.SetColor("_Core", new Color(1.35f, 1.45f, 1.9f)); fm.SetColor("_Outer", new Color(1.4f, 0.55f, 0.16f)); fm.SetColor("_Edge", new Color(1.1f, 0.7f, 0.35f));
                    fm.SetFloat("_Intensity", 0.95f); fm.SetFloat("_EdgeWidth", 0.16f);
                    ShuttleAsset(fm, "EngineFlame.mat");
                }
                var cone = LoadOr("EngineFlameMesh", () => Lathe("EngineFlame", new[] { new Vector2(0.9f, 0f), new Vector2(1f, -0.08f), new Vector2(0.92f, -0.3f), new Vector2(0.62f, -0.62f), new Vector2(0.3f, -0.88f), new Vector2(0f, -1f) }, 24));
                var fgo = Part(holder, "Flame", cone, fm, localPos, Vector3.zero, new Vector3(0.36f * size, 1.6f * size, 0.36f * size));
                var mr = fgo.GetComponent<MeshRenderer>(); mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false;
                foreach (var c in fgo.GetComponents<Collider>()) Object.DestroyImmediate(c);
            }
        }
    }
}
