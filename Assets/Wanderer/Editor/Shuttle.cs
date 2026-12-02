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
        /// Builds Explorer-01 under 'tr': a 25.6 m hexagonal-prism lander with a pointed nose, standing on four
        /// multi-jointed landing legs. Cockpit windows near the top, a climbing ladder up the front face to the hatch,
        /// thruster bays round the base and five engine bells underneath. Nose along +Y, pads at y = 0, front = +Z.
        /// 'flame' is the exhaust holder the controllers scale with thrust; 'fl' the engine light.
        /// </summary>
        static void ShipModel(Transform tr, out Transform flame, out Light fl)
        {
            ShuttleParts();
            hexPlate = LoadOr("HexPlate", () => FacetLathe("HexPlate", new[] { new Vector2(0f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, -0.5f), new Vector2(0f, -0.5f) }, 6, 0f, 0f));
            var body = new GameObject("Hull").transform;
            body.SetParent(tr, false);

            // ---- hull: hexagonal prism, flared skirt, faceted nose
            Part(body, "Hull", LoadOr("ExplorerHull", () => FacetLathe("ExplorerHull", ExplorerProfile, 6, 0f)), sHull, Vector3.zero, Vector3.zero, Vector3.one);
            Part(body, "Base plate", LoadOr("ExplorerBase", () => FacetLathe("ExplorerBase", new[] { new Vector2(2.5f, 1.56f), new Vector2(0f, 1.56f) }, 6, 0f, 6f)), sBelly, Vector3.zero, Vector3.zero, Vector3.one);
            var band = LoadOr("ExplorerBand", () => FacetLathe("ExplorerBand", new[] { new Vector2(1f, -0.5f), new Vector2(1f, 0.5f) }, 6, 0f));
            foreach (var b in new[] { new Vector3(3.2f, 0.16f, 3.36f), new Vector3(8.8f, 0.14f, 3.36f), new Vector3(15.5f, 0.18f, 3.36f) })
                Part(body, "Panel band", band, sTrim, new Vector3(0f, b.x, 0f), Vector3.zero, new Vector3(b.z, b.y, b.z));
            Part(body, "Accent band", band, sAccent, new Vector3(0f, 12.4f, 0f), Vector3.zero, new Vector3(3.345f, 0.45f, 3.345f));
            Part(body, "Nose band", band, sTrim, new Vector3(0f, 21.2f, 0f), Vector3.zero, new Vector3(2.27f, 0.12f, 2.27f));
            // vertical seams down the corners
            for (int j = 0; j < 6; j++)
            {
                float a = j * 60f * Mathf.Deg2Rad;
                Part(body, "Corner seam", Cube, sTrim, new Vector3(Mathf.Cos(a) * 3.31f, 9.4f, Mathf.Sin(a) * 3.31f), new Vector3(0f, -j * 60f, 0f), new Vector3(0.09f, 12.4f, 0.09f));
            }

            // ---- cockpit windows: hexagonal frames, two forward and one each side, plus a small top light
            void Window(int k, float y, float side, float w, float h)
            {
                Quaternion q;
                Vector3 p = OnFace(k, y, side, 0.03f, out q);
                var fr = Part(body, "Window frame", hexPlate, sTrim, p, Vector3.zero, new Vector3(w + 0.22f, 0.08f, h + 0.22f));
                fr.transform.localRotation = q * Quaternion.Euler(90f, 0f, 0f);
                var gl = Part(body, "Window", hexPlate, sGlass, OnFace(k, y, side, 0.08f, out q), Vector3.zero, new Vector3(w, 0.06f, h));
                gl.transform.localRotation = q * Quaternion.Euler(90f, 0f, 0f);
            }
            Window(1, 18.3f, -0.72f, 1.05f, 0.9f); Window(1, 18.3f, 0.72f, 1.05f, 0.9f);
            Window(1, 19.55f, 0f, 0.6f, 0.5f);
            Window(0, 18.2f, 0f, 1.0f, 0.85f); Window(2, 18.2f, 0f, 1.0f, 0.85f);
            foreach (int k in new[] { 0, 2, 3, 5 }) Window(k, 10.6f, 0f, 0.55f, 0.55f);       // habitation deck portholes

            // ---- hatch on the front face and the climbing ladder up to it
            {
                Quaternion q;
                var h = Part(body, "Hatch frame", Cube, sTrim, OnFace(1, 14.6f, 0f, 0.03f, out q), Vector3.zero, new Vector3(1.5f, 2.2f, 0.08f)); h.transform.localRotation = q;
                h = Part(body, "Hatch", Cube, sHull, OnFace(1, 14.6f, 0f, 0.07f, out q), Vector3.zero, new Vector3(1.25f, 1.95f, 0.05f)); h.transform.localRotation = q;
                h = Part(body, "Hatch light", Cube, sNav, OnFace(1, 15.8f, 0f, 0.06f, out q), Vector3.zero, new Vector3(0.9f, 0.06f, 0.05f)); h.transform.localRotation = q;
                h = Part(body, "Hatch handle", Cube, sAccent, OnFace(1, 14.5f, 0.45f, 0.12f, out q), Vector3.zero, new Vector3(0.08f, 0.4f, 0.08f)); h.transform.localRotation = q;
                foreach (float sx in new[] { -0.36f, 0.36f })
                {
                    Strut(body, "Ladder rail", shuttleCyl, sTrim, OnFace(1, 3.4f, sx, 0.24f, out q), OnFace(1, 13.4f, sx, 0.24f, out q), 0.07f);
                    Strut(body, "Ladder rail", shuttleCyl, sTrim, OnFace(1, 3.4f, sx, 0.24f, out q), new Vector3(-sx, 0.9f, 3.15f), 0.07f);
                }
                for (float y = 1.2f; y < 13.4f; y += 0.4f)
                {
                    Vector3 c = y > 3.4f ? OnFace(1, y, 0f, 0.24f, out q) : Vector3.Lerp(new Vector3(0f, 0.9f, 3.15f), OnFace(1, 3.4f, 0f, 0.24f, out q), (y - 0.9f) / 2.5f);
                    Part(body, "Ladder rung", shuttleCyl, sTrim, c, new Vector3(0f, 0f, 90f), new Vector3(0.05f, 0.36f, 0.05f));
                }
            }

            // ---- four multi-jointed landing legs on hip pivots (they fold up against the hull in flight)
            var legPivots = new List<Transform>(); var legFolded = new List<Quaternion>();
            for (int i = 0; i < 4; i++)
            {
                float phi = (45f + 90f * i) * Mathf.Deg2Rad;
                Vector3 d = new Vector3(Mathf.Cos(phi), 0f, Mathf.Sin(phi));
                Vector3 hip = d * 3.05f + Vector3.up * 7.2f;
                var fair = Part(body, "Leg fairing", Cube, sBelly, d * 3.12f + Vector3.up * 5.4f, Vector3.zero, new Vector3(1.3f, 5.0f, 0.14f));
                fair.transform.localRotation = Quaternion.LookRotation(d);
                var leg = new GameObject("Landing leg " + i).transform;
                leg.SetParent(body, false); leg.localPosition = hip;
                Vector3 knee = d * 3.25f - Vector3.up * 1.2f, foot = d * 5.55f - Vector3.up * 6.65f;      // relative to the hip
                Strut(leg, "Upper strut", Cube, sTrim, Vector3.zero, knee, 0.5f);
                Strut(leg, "Lower strut", shuttleCyl, sHull, knee, foot, 0.42f);
                Strut(leg, "Lower sleeve", shuttleCyl, sTrim, knee, Vector3.Lerp(knee, foot, 0.45f), 0.5f);
                Vector3 jack0 = d * 0.1f - Vector3.up * 4.2f, jack1 = Vector3.Lerp(knee, foot, 0.4f);
                Strut(leg, "Hydraulic ram", shuttleCyl, sNozzle, jack0, Vector3.Lerp(jack0, jack1, 0.55f), 0.3f);
                Strut(leg, "Hydraulic rod", shuttleCyl, sHull, Vector3.Lerp(jack0, jack1, 0.5f), jack1, 0.16f);
                Part(leg, "Hip joint", Ball, sTrim, Vector3.zero, Vector3.zero, Vector3.one * 0.7f);
                Part(leg, "Knee joint", Ball, sTrim, knee, Vector3.zero, Vector3.one * 0.62f);
                Part(leg, "Ankle", Ball, sTrim, foot, Vector3.zero, Vector3.one * 0.5f);
                Part(leg, "Foot pad", shuttleCyl, sTrim, new Vector3(foot.x, 0.14f - 7.2f, foot.z) + d * 0.15f, Vector3.zero, new Vector3(1.8f, 0.14f, 1.8f));
                Part(leg, "Pad rim", shuttleCyl, sBelly, new Vector3(foot.x, 0.04f - 7.2f, foot.z) + d * 0.15f, Vector3.zero, new Vector3(2.0f, 0.04f, 2.0f));
                Part(leg, "Knee light", Ball, i % 2 == 0 ? sNavR : sNavG, knee + Vector3.up * 0.4f, Vector3.zero, Vector3.one * 0.16f);
                // stowed: swung up about the hip until the leg lies along the hull, foot up
                Vector3 axis = new Vector3(-d.z, 0f, d.x);
                Quaternion qa = Quaternion.AngleAxis(138f, axis), qb = Quaternion.AngleAxis(-138f, axis);
                legPivots.Add(leg); legFolded.Add((qa * foot).y > (qb * foot).y ? qa : qb);
            }

            // ---- thruster bays round the base: hinged doors that swing open while the engines run
            var doorPivots = new List<Transform>(); var doorOpen = new List<Quaternion>();
            foreach (int k in new[] { 0, 2, 3, 5 })
            {
                Quaternion q;
                var bay = Part(body, "Thruster bay", Cube, sDark0(), OnFace(k, 2.75f, 0f, 0.02f, out q), Vector3.zero, new Vector3(1.4f, 0.55f, 0.04f)); bay.transform.localRotation = q;
                foreach (float sd in new[] { -0.4f, 0.4f })
                {
                    var noz = Part(body, "Bay nozzle", shuttleNozzle, sNozzle, OnFace(k, 2.75f, sd, 0.03f, out q), Vector3.zero, Vector3.one * 0.25f);
                    noz.transform.localRotation = q * Quaternion.Euler(-90f, 0f, 0f);
                }
                var mount = new GameObject("Bay door mount").transform; mount.SetParent(body, false);
                mount.localPosition = OnFace(k, 3.03f, 0f, 0.09f, out q); mount.localRotation = q;
                var hinge = new GameObject("Bay door").transform; hinge.SetParent(mount, false);
                Part(hinge, "Door panel", Cube, sHull, new Vector3(0f, -0.28f, 0f), Vector3.zero, new Vector3(1.45f, 0.56f, 0.05f));
                Part(hinge, "Door seam", Cube, sTrim, new Vector3(0f, -0.28f, 0.03f), Vector3.zero, new Vector3(0.05f, 0.56f, 0.02f));
                doorPivots.Add(hinge); doorOpen.Add(Quaternion.Euler(-75f, 0f, 0f));
            }
            for (int i = 0; i < 4; i++)
            {
                float a = (45f + 90f * i) * Mathf.Deg2Rad;
                Vector3 d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                var rcs = Part(body, "RCS quad", Cube, sTrim, d * (HullR(20.6f) * 0.9f + 0.12f) + Vector3.up * 20.6f, Vector3.zero, new Vector3(0.35f, 0.35f, 0.35f));
                rcs.transform.localRotation = Quaternion.LookRotation(d);
            }

            // ---- five engine bells under the base
            Vector3[] bells = { new Vector3(0f, 1.55f, 0f), new Vector3(1.35f, 1.55f, 1.35f), new Vector3(-1.35f, 1.55f, 1.35f), new Vector3(1.35f, 1.55f, -1.35f), new Vector3(-1.35f, 1.55f, -1.35f) };
            for (int i = 0; i < bells.Length; i++)
            {
                float s = i == 0 ? 1.45f : 1.15f;
                Part(body, "Engine bell", shuttleNozzle, sNozzle, bells[i], Vector3.zero, Vector3.one * s);
                Part(body, "Bell heat", shuttleDisc, sHeat, bells[i] + Vector3.down * 0.9f * s, new Vector3(180f, 0f, 0f), Vector3.one * 1.25f * s);
            }

            // ---- antenna on the nose tip
            Part(body, "Antenna", shuttleCyl, sTrim, new Vector3(0f, 26.2f, 0f), Vector3.zero, new Vector3(0.07f, 0.65f, 0.07f));
            Part(body, "Antenna tip", Ball, sNavR, new Vector3(0f, 26.9f, 0f), Vector3.zero, Vector3.one * 0.14f);
            foreach (var r in body.GetComponentsInChildren<MeshRenderer>()) r.shadowCastingMode = ShadowCastingMode.On;

            var rig = tr.gameObject.AddComponent<LegRig>();
            rig.legs = legPivots.ToArray(); rig.folded = legFolded.ToArray();
            rig.bayDoors = doorPivots.ToArray(); rig.bayOpen = doorOpen.ToArray();
            var lad = tr.gameObject.AddComponent<Ladder>();
            lad.bottom = new Vector3(0f, 0.9f, 3.2f); lad.top = new Vector3(0f, 13.4f, 3.12f); lad.outward = Vector3.forward;

            var lampGo = new GameObject("Beacon");
            lampGo.transform.SetParent(tr, false);
            lampGo.transform.localPosition = new Vector3(0f, 26.4f, 0f);
            var lamp = lampGo.AddComponent<Light>();
            lamp.type = LightType.Point; lamp.color = new Color(1f, 0.45f, 0.2f); lamp.range = 14f; lamp.intensity = 2f;

            // ---- exhaust: the holder the controllers scale with thrust (y only); plumes point down
            var holder = new GameObject("Engine flame");
            holder.transform.SetParent(tr, false);
            holder.transform.localPosition = new Vector3(0f, 0.35f, 0f);
            for (int i = 0; i < bells.Length; i++)
                Thruster(holder.transform, new Vector3(bells[i].x, 0f, bells[i].z), Quaternion.LookRotation(Vector3.down, Vector3.forward), i == 0 ? 1.5f : 1.2f);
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
            flGo.transform.SetParent(tr, false);
            flGo.transform.localPosition = new Vector3(0f, 0.4f, 0f);
            fl = flGo.AddComponent<Light>();
            fl.type = LightType.Point; fl.color = new Color(0.7f, 0.8f, 1f); fl.range = 26f; fl.intensity = 0f; fl.enabled = false;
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
        }
    }
}
