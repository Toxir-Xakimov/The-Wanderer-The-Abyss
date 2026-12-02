using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Wanderer.EditorTools
{
    /// <summary>
    /// The ship, modelled here: a 20 m surface-to-orbit shuttle. Lofted fuselage with a white panelled hull and
    /// dark heat-shield belly, a bubble canopy, swept wings with nav lights, twin canted tail fins, two engine
    /// nacelles with bell nozzles, four belly lift jets and three landing legs. Nose along +Z, feet at y = 0.
    /// The exhaust is drawn by ThrusterFX: hot nozzles and a faint short plume, no solid fire cone.
    /// </summary>
    public static partial class PlanetBuilder
    {
        const string ShuttleGen = Root + "/Generated/Shuttle";
        public const float ShuttleLength = 20f;
        public const float ShuttleHeight = 6.6f;     // ground to fin tips
        public const float ShuttleWidth = 15f;       // wing tip to wing tip
        const float BodyY = 3.0f;                    // fuselage axis height above the ground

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
                foreach (var n in new[] { "Fuselage", "Canopy", "Wing", "Fin", "Nozzle", "Disc" }) AssetDatabase.DeleteAsset(ShuttleGen + "/" + n + ".asset");
                shuttleFresh = true;
            }
            var panel = AssetDatabase.LoadAssetAtPath<Texture2D>(Tex + "/int_panel.png");
            sHull = Lit("ShuttleHull", new Color(0.86f, 0.87f, 0.89f), 0.55f, panel, new Vector2(1f, 1f)); sHull.SetFloat("_Metallic", 0.25f);
            sBelly = Lit("ShuttleBelly", new Color(0.13f, 0.135f, 0.14f), 0.35f, panel, new Vector2(2f, 2f));
            sTrim = Lit("ShuttleTrim", new Color(0.24f, 0.25f, 0.27f), 0.6f); sTrim.SetFloat("_Metallic", 0.8f);
            sGlass = Lit("ShuttleGlass", new Color(0.03f, 0.06f, 0.08f), 0.97f); sGlass.SetFloat("_Metallic", 0.6f);
            sNozzle = Lit("ShuttleNozzle", new Color(0.16f, 0.15f, 0.14f), 0.45f); sNozzle.SetFloat("_Metallic", 0.9f);
            sNavR = Lit("ShuttleNavRed", Color.black, 0.5f, null, null, new Color(3f, 0.15f, 0.1f));
            sNavG = Lit("ShuttleNavGreen", Color.black, 0.5f, null, null, new Color(0.15f, 3f, 0.4f));
            sNav = Lit("ShuttleNavWhite", Color.black, 0.5f, null, null, new Color(2.5f, 2.5f, 2.5f));
            sHeat = Lit("ShuttleNozzleHeat", Color.black, 0.6f, null, null, new Color(1.3f, 0.45f, 0.15f));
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

        /// <summary>
        /// Builds the shuttle under 'tr'. 'flame' is the exhaust holder the controllers scale with thrust (its -Y
        /// points backwards); 'fl' the engine light.
        /// </summary>
        static void ShipModel(Transform tr, out Transform flame, out Light fl)
        {
            ShuttleParts();
            var body = new GameObject("Hull").transform;
            body.SetParent(tr, false);

            // ---- fuselage: tail (-z) to nose (+z)
            var secs = new[]
            {
                new Sec(-9.4f, 1.35f, 0.95f, 0.8f, BodyY + 0.1f, 3.2f),
                new Sec(-8.6f, 1.95f, 1.35f, 1.0f, BodyY + 0.05f, 3.4f),
                new Sec(-6.5f, 2.3f, 1.65f, 1.15f, BodyY, 3.4f),
                new Sec(-2.5f, 2.45f, 1.8f, 1.2f, BodyY, 3.3f),
                new Sec(1.5f, 2.4f, 1.8f, 1.15f, BodyY - 0.02f, 3.1f),
                new Sec(4.5f, 2.15f, 1.6f, 1.05f, BodyY - 0.08f, 2.9f),
                new Sec(6.8f, 1.7f, 1.25f, 0.9f, BodyY - 0.18f, 2.6f),
                new Sec(8.5f, 1.15f, 0.85f, 0.7f, BodyY - 0.28f, 2.4f),
                new Sec(9.6f, 0.55f, 0.42f, 0.38f, BodyY - 0.35f, 2.2f),
                new Sec(10.1f, 0.12f, 0.1f, 0.1f, BodyY - 0.38f, 2f),
            };
            var fus = LoadOr("Fuselage", () => Loft("Fuselage", secs, 48, true));
            var fgo = new GameObject("Fuselage"); fgo.transform.SetParent(body, false);
            fgo.AddComponent<MeshFilter>().sharedMesh = fus;
            fgo.AddComponent<MeshRenderer>().sharedMaterials = new[] { sHull, sBelly };

            // ---- canopy: a dark glass bubble over the cockpit
            var can = new[]
            {
                new Sec(3.2f, 0.25f, 0.12f, 0.05f, BodyY + 1.55f, 2.4f),
                new Sec(4.2f, 0.95f, 0.55f, 0.1f, BodyY + 1.42f, 2.6f),
                new Sec(5.6f, 1.05f, 0.6f, 0.1f, BodyY + 1.2f, 2.6f),
                new Sec(6.9f, 0.85f, 0.42f, 0.1f, BodyY + 0.95f, 2.4f),
                new Sec(7.7f, 0.35f, 0.15f, 0.05f, BodyY + 0.7f, 2.2f),
            };
            Part(body, "Canopy", LoadOr("Canopy", () => Loft("Canopy", can, 32, false)), sGlass, Vector3.zero, Vector3.zero, Vector3.one);
            Part(body, "Canopy frame", shuttleCyl, sTrim, new Vector3(0f, BodyY + 1.98f, 5.4f), new Vector3(90f, 0f, 0f), new Vector3(0.08f, 1.4f, 0.08f));

            // ---- wings with a little dihedral, nav lights at the tips
            var wing = LoadOr("Wing", () => Slab("Wing", -6.6f, 1.2f, -7.9f, -4.9f, 5.3f, 0.42f, 0.14f, 0.35f));
            foreach (float sx in new[] { -1f, 1f })
            {
                Part(body, "Wing", wing, sHull, new Vector3(sx * 2.15f, BodyY - 0.55f, 0f), Vector3.zero, new Vector3(sx, 1f, 1f));
                Part(body, "Wing belly", wing, sBelly, new Vector3(sx * 2.15f, BodyY - 0.62f, 0f), Vector3.zero, new Vector3(sx * 0.98f, 0.6f, 0.98f));
                Part(body, "Nav light", Ball, sx < 0 ? sNavR : sNavG, new Vector3(sx * 7.45f, BodyY - 0.2f, -6.4f), Vector3.zero, Vector3.one * 0.16f);
                Part(body, "Wing stripe", Cube, sTrim, new Vector3(sx * 5.2f, BodyY - 0.31f, -4.6f), new Vector3(0f, sx * -26f, 0f), new Vector3(0.18f, 0.02f, 2.4f));
            }

            // ---- twin tail fins, canted outwards
            var fin = LoadOr("Fin", () => Slab("Fin", -9.0f, -5.4f, -9.6f, -8.0f, 2.3f, 0.3f, 0.1f, 0f));
            foreach (float sx in new[] { -1f, 1f })
            {
                float tilt = sx > 0 ? 75f : 105f;
                Part(body, "Tail fin", fin, sHull, new Vector3(sx * 0.95f, BodyY + 1.45f, 0f), new Vector3(0f, 0f, tilt), Vector3.one);
                Part(body, "Fin light", Ball, sNav, new Vector3(sx * 0.95f + 2.25f * Mathf.Cos(tilt * Mathf.Deg2Rad), BodyY + 1.45f + 2.25f * Mathf.Sin(tilt * Mathf.Deg2Rad), -8.8f), Vector3.zero, Vector3.one * 0.12f);
            }

            // ---- engine nacelles with bell nozzles
            Vector3[] nozzles = { new Vector3(-1.55f, BodyY + 0.15f, -10.3f), new Vector3(1.55f, BodyY + 0.15f, -10.3f) };
            foreach (var n in nozzles)
            {
                Part(body, "Nacelle", shuttleCyl, sTrim, new Vector3(n.x, n.y, -7.6f), new Vector3(90f, 0f, 0f), new Vector3(1.3f, 2.6f, 1.3f));
                Part(body, "Nacelle intake", shuttleCyl, sBelly, new Vector3(n.x, n.y, -4.95f), new Vector3(90f, 0f, 0f), new Vector3(1.15f, 0.06f, 1.15f));
                Part(body, "Nacelle band", shuttleCyl, sHull, new Vector3(n.x, n.y, -6.2f), new Vector3(90f, 0f, 0f), new Vector3(1.34f, 0.25f, 1.34f));
                Part(body, "Nozzle", shuttleNozzle, sNozzle, new Vector3(n.x, n.y, -9.25f), new Vector3(-90f, 0f, 0f), Vector3.one * 1.2f);
                Part(body, "Nozzle heat", shuttleDisc, sHeat, new Vector3(n.x, n.y, -9.3f), new Vector3(-90f, 0f, 0f), Vector3.one * 0.8f);
            }

            // ---- landing legs: nose leg and two main legs, pads at y = 0
            void Leg(Vector3 top, Vector3 foot)
            {
                Vector3 mid = (top + foot) * 0.5f, d = top - foot;
                var rot = Quaternion.FromToRotation(Vector3.up, d.normalized);
                var leg = Part(body, "Leg", shuttleCyl, sTrim, mid, Vector3.zero, new Vector3(0.22f, d.magnitude * 0.5f, 0.22f));
                leg.transform.localRotation = rot;
                var piston = Part(body, "Leg piston", shuttleCyl, sNozzle, Vector3.Lerp(foot, top, 0.3f), Vector3.zero, new Vector3(0.3f, 0.35f, 0.3f));
                piston.transform.localRotation = rot;
                Part(body, "Foot pad", shuttleCyl, sTrim, new Vector3(foot.x, 0.06f, foot.z), Vector3.zero, new Vector3(0.75f, 0.06f, 0.75f));
            }
            Leg(new Vector3(0f, BodyY - 0.9f, 6.2f), new Vector3(0f, 0.1f, 6.8f));
            Leg(new Vector3(-1.6f, BodyY - 1.0f, -4.8f), new Vector3(-2.3f, 0.1f, -5.2f));
            Leg(new Vector3(1.6f, BodyY - 1.0f, -4.8f), new Vector3(2.3f, 0.1f, -5.2f));

            // ---- details: hatch, windows, antenna, RCS blocks
            Part(body, "Hatch", Cube, sTrim, new Vector3(-2.36f, BodyY - 0.1f, 0.8f), new Vector3(0f, 0f, 4f), new Vector3(0.04f, 1.7f, 1.0f));
            Part(body, "Hatch light", Cube, sNav, new Vector3(-2.38f, BodyY + 0.85f, 0.8f), Vector3.zero, new Vector3(0.03f, 0.05f, 0.6f));
            for (int i = 0; i < 4; i++)
                foreach (float sx in new[] { -1f, 1f })
                    Part(body, "Window", Cube, sGlass, new Vector3(sx * 2.32f, BodyY + 0.55f, -1.6f + i * 1.0f), new Vector3(0f, 0f, sx * -12f), new Vector3(0.04f, 0.32f, 0.55f));
            Part(body, "Antenna", shuttleCyl, sTrim, new Vector3(0.6f, BodyY + 2.15f, -3.0f), Vector3.zero, new Vector3(0.05f, 0.45f, 0.05f));
            Part(body, "Antenna tip", Ball, sNavR, new Vector3(0.6f, BodyY + 2.62f, -3.0f), Vector3.zero, Vector3.one * 0.09f);
            foreach (float sx in new[] { -1f, 1f })
                Part(body, "RCS block", Cube, sTrim, new Vector3(sx * 1.6f, BodyY + 0.6f, 7.2f), new Vector3(0f, 0f, sx * -30f), new Vector3(0.25f, 0.2f, 0.4f));
            foreach (var r in body.GetComponentsInChildren<MeshRenderer>()) r.shadowCastingMode = ShadowCastingMode.On;

            // beacon on the spine
            var lampGo = new GameObject("Beacon");
            lampGo.transform.SetParent(tr, false);
            lampGo.transform.localPosition = new Vector3(0f, BodyY + 2.0f, -1f);
            var lamp = lampGo.AddComponent<Light>();
            lamp.type = LightType.Point; lamp.color = new Color(1f, 0.45f, 0.2f); lamp.range = 12f; lamp.intensity = 2f;

            // ---- exhaust: the holder the controllers scale with thrust; its -Y points backwards
            var holder = new GameObject("Engine flame");
            holder.transform.SetParent(tr, false);
            holder.transform.localPosition = new Vector3(0f, nozzles[0].y, -10.35f);
            holder.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            var inv = Quaternion.Inverse(holder.transform.localRotation);
            foreach (var n in nozzles)
                Thruster(holder.transform, inv * new Vector3(n.x, 0f, 0f), inv * Quaternion.LookRotation(Vector3.back), 1f);
            // belly lift jets: glow discs on the hull, and a faint downward wash while the engines run
            foreach (var p in new[] { new Vector3(-1.4f, 1.83f, 3.5f), new Vector3(1.4f, 1.83f, 3.5f), new Vector3(-1.4f, 1.83f, -3.8f), new Vector3(1.4f, 1.83f, -3.8f) })
            {
                Part(body, "Lift jet", shuttleDisc, sHeat, p, new Vector3(180f, 0f, 0f), Vector3.one * 0.55f);
                Thruster(holder.transform, inv * (p - holder.transform.localPosition), inv * Quaternion.LookRotation(Vector3.down, Vector3.forward), 0.45f);
            }
            flame = holder.transform;

            // re-entry plasma: a bow shock over the nose (faint)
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
                var pgo = Part(tr, "Re-entry plasma", shock, pm, new Vector3(0f, BodyY - 0.3f, 10.8f), new Vector3(90f, 0f, 0f), new Vector3(1.1f, 21f, 0.8f));
                pgo.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
                pgo.AddComponent<PlasmaShell>();
                pgo.GetComponent<MeshRenderer>().enabled = false;
            }

            var flGo = new GameObject("Engine light");
            flGo.transform.SetParent(tr, false);
            flGo.transform.localPosition = new Vector3(0f, BodyY, -12f);
            fl = flGo.AddComponent<Light>();
            fl.type = LightType.Point; fl.color = new Color(0.7f, 0.8f, 1f); fl.range = 22f; fl.intensity = 0f; fl.enabled = false;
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
