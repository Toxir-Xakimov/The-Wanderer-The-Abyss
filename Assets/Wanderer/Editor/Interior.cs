using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Wanderer.EditorTools
{
    /// <summary>
    /// The ship's cabin (19 m: cockpit, crew deck with the airlock, engineering, cargo bay) and the rover.
    /// The cabin is its own space: you step into it through the airlock, and the cockpit screen shows the live
    /// view from the ship's nose.
    /// </summary>
    public static partial class PlanetBuilder
    {
        static readonly Vector3 CabinAt = new Vector3(0f, -6000f, 0f);
        const float CabW = 2.4f, CabH = 2.9f, CabZ0 = -9.5f, CabZ1 = 9.5f;

        static Material mPanel, mFloor, mHazard, mDark, mTrim, mSeat, mBed, mScreen, mGlowBlue, mGlowOrange, mLampOn, mLampOff, mHolo;

        static void CabinMaterials()
        {
            mPanel = Lit("CabinPanel", Color.white, 0.35f, AssetDatabase.LoadAssetAtPath<Texture2D>(Tex + "/int_panel.png"), new Vector2(1f, 1f));
            mFloor = Lit("CabinFloor", Color.white, 0.4f, AssetDatabase.LoadAssetAtPath<Texture2D>(Tex + "/int_floor.png"), new Vector2(1f, 1f));
            mHazard = Lit("CabinHazard", Color.white, 0.3f, AssetDatabase.LoadAssetAtPath<Texture2D>(Tex + "/int_hazard.png"), new Vector2(1f, 1f));
            mDark = Lit("CabinDark", new Color(0.16f, 0.17f, 0.19f), 0.45f);
            mTrim = Lit("CabinTrim", new Color(0.95f, 0.42f, 0.12f), 0.4f);
            mSeat = Lit("CabinSeat", new Color(0.22f, 0.24f, 0.28f), 0.2f);
            mBed = Lit("CabinBed", new Color(0.45f, 0.52f, 0.62f), 0.05f);
            mGlowBlue = Lit("CabinGlowBlue", Color.black, 0.6f, null, null, new Color(0.3f, 0.9f, 1.4f));
            mGlowOrange = Lit("CabinGlowOrange", Color.black, 0.6f, null, null, new Color(2.2f, 0.9f, 0.25f));
            mLampOn = Lit("LampOn", Color.black, 0.6f, null, null, new Color(0.3f, 2.2f, 0.4f));
            mLampOff = Lit("LampOff", Color.black, 0.6f, null, null, new Color(2.2f, 0.25f, 0.2f));
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(Tex + "/" + P.globeTex);
            mHolo = Lit("Hologram", new Color(0.3f, 0.6f, 0.7f), 0.8f, tex, Vector2.one, new Color(0.25f, 0.8f, 1f));
        }

        static int boxCount;
        static Mesh Cube => Resources.GetBuiltinResource<Mesh>("Cube.fbx");
        static Mesh CylMesh => Resources.GetBuiltinResource<Mesh>("Cylinder.fbx");
        static Mesh Ball => Resources.GetBuiltinResource<Mesh>("Sphere.fbx");

        /// <summary>A box with world-scaled UVs (so the panel texture does not stretch) and an optional collider.</summary>
        static GameObject Box(Transform parent, string name, Vector3 centre, Vector3 size, Material mat, bool collide = true, float uvScale = 2f)
        {
            var m = new Mesh { name = name };
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            Vector3 h = size * 0.5f;
            Vector3[] dirs = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
            foreach (var d in dirs)
            {
                Vector3 a = Mathf.Abs(d.y) > 0.5f ? Vector3.right : Vector3.up;
                Vector3 b = Vector3.Cross(d, a);
                if (Mathf.Abs(d.y) <= 0.5f) { a = Vector3.Cross(Vector3.up, d); b = Vector3.up; }
                int s = v.Count;
                for (int k = 0; k < 4; k++)
                {
                    float sa = (k == 1 || k == 2) ? 1f : -1f, sb = k >= 2 ? 1f : -1f;
                    Vector3 p = Vector3.Scale(d + a * sa + b * sb, h);
                    v.Add(p); n.Add(d);
                    float ua = Vector3.Dot(p, a), ub = Vector3.Dot(p, b);
                    uv.Add(new Vector2(ua, ub) / uvScale);
                }
                t.AddRange(new[] { s, s + 2, s + 1, s, s + 3, s + 2 });
            }
            m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(t, 0);
            // make every face point outward
            var tri = m.triangles;
            for (int i = 0; i < tri.Length; i += 3)
            {
                Vector3 c = Vector3.Cross(v[tri[i + 1]] - v[tri[i]], v[tri[i + 2]] - v[tri[i]]);
                if (Vector3.Dot(c, n[tri[i]]) < 0f) { int tmp = tri[i + 1]; tri[i + 1] = tri[i + 2]; tri[i + 2] = tmp; }
            }
            m.triangles = tri;
            m.RecalculateBounds(); m.RecalculateTangents();
            m = Save(m, Gen + "/Cabin/Box" + (boxCount++) + ".asset");
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = centre;
            go.AddComponent<MeshFilter>().sharedMesh = m;
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            if (collide) go.AddComponent<BoxCollider>().size = size;
            go.isStatic = true;
            return go;
        }

        static GameObject Prop(Transform parent, string name, Mesh mesh, Material mat, Vector3 pos, Vector3 rot, Vector3 scale, bool collide = false)
        {
            var go = Part(parent, name, mesh, mat, pos, rot, scale);
            if (collide) go.AddComponent<BoxCollider>();
            return go;
        }

        static Interactable Use(Transform parent, string kind, string label, Vector3 pos, float reach = 1.7f)
        {
            var go = new GameObject("Use: " + kind);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            var it = go.AddComponent<Interactable>();
            it.kind = kind; it.label = label; it.reach = reach;
            return it;
        }

        static void Lamp(Transform parent, Vector3 pos, Color c, float range, float intensity, bool shadows = false)
        {
            var go = new GameObject("Lamp");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point; l.color = c; l.range = range; l.intensity = intensity;
            l.shadows = shadows ? LightShadows.Soft : LightShadows.None;
            Prop(parent, "Lamp fitting", CylMesh, Lit("CabinLampGlass" + (boxCount++), Color.black, 0.5f, null, null, c * 1.6f),
                 pos + Vector3.up * 0.04f, Vector3.zero, new Vector3(0.5f, 0.02f, 0.5f));
        }

        // ------------------------------------------------------------------ cabin geometry helpers
        // the hull's inner cross-section (looking forward): a flat floor, upright walls, chamfered upper corners
        static readonly Vector2[] Profile =
        {
            new Vector2(-2.0f, 0f), new Vector2(-2.4f, 0.45f), new Vector2(-2.4f, 2.1f), new Vector2(-1.6f, 2.9f),
            new Vector2(1.6f, 2.9f), new Vector2(2.4f, 2.1f), new Vector2(2.4f, 0.45f), new Vector2(2.0f, 0f)
        };

        class MeshB
        {
            public readonly List<Vector3> v = new List<Vector3>(); public readonly List<Vector3> n = new List<Vector3>();
            public readonly List<Vector2> uv = new List<Vector2>(); public readonly List<int> t = new List<int>();
            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 nrm, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud)
            {
                int s = v.Count;
                v.Add(a); v.Add(b); v.Add(c); v.Add(d);
                for (int i = 0; i < 4; i++) n.Add(nrm);
                uv.Add(ua); uv.Add(ub); uv.Add(uc); uv.Add(ud);
                bool flip = Vector3.Dot(Vector3.Cross(b - a, c - a), nrm) < 0f;
                if (!flip) t.AddRange(new[] { s, s + 1, s + 2, s, s + 2, s + 3 });
                else t.AddRange(new[] { s, s + 2, s + 1, s, s + 3, s + 2 });
            }
            public Mesh Build(string name)
            {
                var m = new Mesh { name = name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(t, 0);
                m.RecalculateBounds(); m.RecalculateTangents();
                return m;
            }
        }

        static Vector3 Inward(Vector2 a, Vector2 b) { var d = (b - a).normalized; return new Vector3(d.y, -d.x, 0f); }

        static GameObject MeshObj(Transform parent, string name, Mesh mesh, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = Save(mesh, Gen + "/Cabin/" + name.Replace(' ', '_') + (boxCount++) + ".asset");
            go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            go.isStatic = true;
            return go;
        }

        /// <summary>The hull's inner skin from z0 to z1 (walls and ceiling; seen from inside), UVs in metres / 2.</summary>
        static Mesh ShellMesh(float z0, float z1)
        {
            var mb = new MeshB(); float u = 0f;
            for (int i = 0; i + 1 < Profile.Length; i++)
            {
                Vector2 a = Profile[i], b = Profile[i + 1];
                float len = Vector2.Distance(a, b);
                Vector3 nrm = Inward(a, b);
                mb.Quad(new Vector3(a.x, a.y, z0), new Vector3(b.x, b.y, z0), new Vector3(b.x, b.y, z1), new Vector3(a.x, a.y, z1), nrm,
                        new Vector2(u, z0) * 0.5f, new Vector2(u + len, z0) * 0.5f, new Vector2(u + len, z1) * 0.5f, new Vector2(u, z1) * 0.5f);
                u += len;
            }
            return mb.Build("Shell");
        }

        /// <summary>Structural ribs: frames following the hull section, 'depth' deep and 'thick' along z, at each z.</summary>
        static Mesh RibMesh(float[] zs, float depth, float thick)
        {
            var mb = new MeshB();
            foreach (float z in zs)
                for (int i = 0; i + 1 < Profile.Length; i++)
                {
                    Vector2 a = Profile[i], b = Profile[i + 1];
                    Vector3 nrm = Inward(a, b);
                    Vector3 A = new Vector3(a.x, a.y, 0f), B = new Vector3(b.x, b.y, 0f);
                    Vector3 Ai = A + nrm * depth, Bi = B + nrm * depth;
                    float z0 = z - thick * 0.5f, z1 = z + thick * 0.5f;
                    Vector3 dz0 = new Vector3(0, 0, z0), dz1 = new Vector3(0, 0, z1);
                    Vector2 q = Vector2.zero;
                    mb.Quad(Ai + dz0, Bi + dz0, Bi + dz1, Ai + dz1, nrm, q, Vector2.right, Vector2.one, Vector2.up);          // inner face
                    mb.Quad(A + dz0, B + dz0, Bi + dz0, Ai + dz0, Vector3.back, q, Vector2.right, Vector2.one, Vector2.up);    // aft face
                    mb.Quad(A + dz1, B + dz1, Bi + dz1, Ai + dz1, Vector3.forward, q, Vector2.right, Vector2.one, Vector2.up); // fore face
                }
            return mb.Build("Ribs");
        }

        /// <summary>A bulkhead across the cabin at z: a wall following the hull section, with a doorway in the middle.</summary>
        static void Bulkhead(Transform c, float z, bool door = true)
        {
            var mb = new MeshB();
            float dw = 0.7f, dh = 2.15f, th = 0.18f;
            // fill the section with horizontal bands, leaving the door gap
            int bands = 24;
            for (int k = 0; k < bands; k++)
            {
                float y0 = 2.9f * k / bands, y1 = 2.9f * (k + 1) / bands, ym = (y0 + y1) * 0.5f;
                float half = HalfWidthAt(ym);
                bool gap = door && ym < dh;
                foreach (var side in gap ? new[] { (-half, -dw), (dw, half) } : new[] { (-half, half) })
                    foreach (float zz in new[] { z - th * 0.5f, z + th * 0.5f })
                    {
                        Vector3 nrm = zz < z ? Vector3.back : Vector3.forward;
                        mb.Quad(new Vector3(side.Item1, y0, zz), new Vector3(side.Item2, y0, zz), new Vector3(side.Item2, y1, zz), new Vector3(side.Item1, y1, zz), nrm,
                                new Vector2(side.Item1, y0) * 0.5f, new Vector2(side.Item2, y0) * 0.5f, new Vector2(side.Item2, y1) * 0.5f, new Vector2(side.Item1, y1) * 0.5f);
                    }
            }
            MeshObj(c, "Bulkhead", mb.Build("Bulkhead"), mPanel);
            // colliders
            if (door)
            {
                foreach (float sx in new[] { -1f, 1f })
                {
                    var col = new GameObject("Bulkhead collider"); col.transform.SetParent(c, false);
                    var bc = col.AddComponent<BoxCollider>(); bc.center = new Vector3(sx * (dw + 1.2f), 1.45f, z); bc.size = new Vector3(2.4f, 2.9f, th);
                }
                var top = new GameObject("Bulkhead collider"); top.transform.SetParent(c, false);
                var tc = top.AddComponent<BoxCollider>(); tc.center = new Vector3(0f, (dh + 2.9f) * 0.5f, z); tc.size = new Vector3(dw * 2f, 2.9f - dh, th);
                // a hazard-striped frame around the door
                Box(c, "Door frame", new Vector3(-dw - 0.06f, dh * 0.5f, z), new Vector3(0.12f, dh, th + 0.1f), mHazard, false, 0.5f);
                Box(c, "Door frame", new Vector3(dw + 0.06f, dh * 0.5f, z), new Vector3(0.12f, dh, th + 0.1f), mHazard, false, 0.5f);
                Box(c, "Door frame", new Vector3(0f, dh + 0.06f, z), new Vector3(dw * 2f + 0.24f, 0.12f, th + 0.1f), mHazard, false, 0.5f);
                Prop(c, "Door light", Cube, mGlowBlue, new Vector3(0f, dh + 0.2f, z + 0.12f), Vector3.zero, new Vector3(0.5f, 0.05f, 0.02f));
                Prop(c, "Door light", Cube, mGlowBlue, new Vector3(0f, dh + 0.2f, z - 0.12f), Vector3.zero, new Vector3(0.5f, 0.05f, 0.02f));
            }
            else
            {
                var col = new GameObject("Bulkhead collider"); col.transform.SetParent(c, false);
                var bc = col.AddComponent<BoxCollider>(); bc.center = new Vector3(0f, 1.45f, z); bc.size = new Vector3(4.8f, 2.9f, th);
            }
        }

        static float HalfWidthAt(float y)
        {
            if (y < 0.45f) return Mathf.Lerp(2.0f, 2.4f, y / 0.45f);
            if (y < 2.1f) return 2.4f;
            return Mathf.Lerp(2.4f, 1.6f, (y - 2.1f) / 0.8f);
        }

        /// <summary>A little display texture: dark glass with coloured readouts (lines, bars, a graph).</summary>
        static Texture2D ReadoutTexture(int seed, Color tint)
        {
            const int W = 256, H = 160;
            var tex = new Texture2D(W, H, TextureFormat.RGBA32, true);
            var r = new System.Random(seed);
            var px = new Color[W * H];
            Color bg = new Color(0.02f, 0.05f, 0.07f, 1f);
            for (int i = 0; i < px.Length; i++) px[i] = bg;
            void Rect(int x0, int y0, int w, int h, Color c) { for (int y = y0; y < y0 + h && y < H; y++) for (int x = x0; x < x0 + w && x < W; x++) if (x >= 0 && y >= 0) px[y * W + x] = c; }
            // header and frame
            Rect(0, H - 14, W, 14, tint * 0.35f); Rect(0, 0, W, 2, tint * 0.6f); Rect(0, H - 2, W, 2, tint * 0.6f);
            // text-like rows
            for (int row = 0; row < 6; row++) { int y = H - 30 - row * 14; int x = 8; while (x < 120) { int w = 4 + r.Next(14); Rect(x, y, w, 5, tint * (0.5f + 0.5f * (float)r.NextDouble())); x += w + 4; } }
            // bars
            for (int b = 0; b < 8; b++) { int h = 10 + r.Next(60); Rect(140 + b * 13, 12, 9, h, Color.Lerp(tint, new Color(1f, 0.6f, 0.2f), b / 8f) * 0.9f); }
            // a graph line
            float yy = 40;
            for (int x = 8; x < 130; x++) { yy = Mathf.Clamp(yy + (float)(r.NextDouble() * 6 - 3), 14, 60); Rect(x, (int)yy, 1, 2, new Color(0.4f, 1f, 0.6f)); }
            tex.SetPixels(px); tex.Apply();
            return tex;
        }

        static Material ScreenMat(string name, int seed, Color tint)
        {
            var tex = Save(ReadoutTexture(seed, tint), Gen + "/Cabin/" + name + "Tex.asset");
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            m.SetColor("_BaseColor", Color.black); m.SetFloat("_Smoothness", 0.9f);
            m.SetTexture("_EmissionMap", tex); m.SetColor("_EmissionColor", Color.white * 1.3f); m.EnableKeyword("_EMISSION");
            return Save(m, Gen + "/Cabin/" + name + ".mat");
        }

        /// <summary>A proper pilot seat: base, reclined back, headrest, armrests, on a pedestal.</summary>
        static void PilotSeat(Transform c, Vector3 at)
        {
            // a bucket seat: white shell, dark cushions, on a single post
            Prop(c, "Seat post", CylMesh, mRib, at + new Vector3(0f, 0.2f, 0f), Vector3.zero, new Vector3(0.16f, 0.2f, 0.16f));
            Prop(c, "Seat shell", Cube, mPanel, at + new Vector3(0f, 0.46f, 0f), Vector3.zero, new Vector3(0.64f, 0.1f, 0.62f), true);
            Prop(c, "Seat cushion", Cube, mSeat, at + new Vector3(0f, 0.53f, 0.02f), Vector3.zero, new Vector3(0.54f, 0.06f, 0.54f));
            Prop(c, "Back shell", Cube, mPanel, at + new Vector3(0f, 1.0f, -0.33f), new Vector3(-14f, 0f, 0f), new Vector3(0.62f, 0.95f, 0.08f));
            Prop(c, "Back cushion", Cube, mSeat, at + new Vector3(0f, 1.0f, -0.28f), new Vector3(-14f, 0f, 0f), new Vector3(0.5f, 0.82f, 0.05f));
            foreach (float sx in new[] { -1f, 1f })
                Prop(c, "Side bolster", Cube, mSeat, at + new Vector3(sx * 0.27f, 0.95f, -0.25f), new Vector3(-14f, sx * 18f, 0f), new Vector3(0.08f, 0.6f, 0.1f));
            Prop(c, "Headrest", Cube, mSeat, at + new Vector3(0f, 1.58f, -0.46f), new Vector3(-14f, 0f, 0f), new Vector3(0.3f, 0.2f, 0.08f));
            Prop(c, "Seat light", Cube, mGlowBlue, at + new Vector3(0f, 0.41f, 0.31f), Vector3.zero, new Vector3(0.5f, 0.01f, 0.01f));
        }

        /// <summary>A curved slab: an arc of radius r around 'centre' (a0..a1 degrees), 'depth' deep, top at 'top'.</summary>
        static Mesh DashMesh(Vector3 centre, float r, float depth, float a0, float a1, float top, float thick = 0f)
        {
            var mb = new MeshB();
            int seg = 28;
            float bottom = thick > 0f ? top - thick : 0f;
            for (int i = 0; i < seg; i++)
            {
                float u0 = Mathf.Lerp(a0, a1, i / (float)seg) * Mathf.Deg2Rad, u1 = Mathf.Lerp(a0, a1, (i + 1) / (float)seg) * Mathf.Deg2Rad;
                Vector3 d0 = new Vector3(Mathf.Sin(u0), 0f, Mathf.Cos(u0)), d1 = new Vector3(Mathf.Sin(u1), 0f, Mathf.Cos(u1));
                Vector3 i0 = centre + d0 * (r - depth), i1 = centre + d1 * (r - depth), o0 = centre + d0 * r, o1 = centre + d1 * r;
                Vector3 up = Vector3.up;
                Vector2 q = Vector2.zero;
                mb.Quad(i0 + up * (top - 0.04f), i1 + up * (top - 0.04f), o1 + up * top, o0 + up * top, Vector3.up, q, Vector2.right, Vector2.one, Vector2.up);
                mb.Quad(i0 + up * bottom, i1 + up * bottom, i1 + up * (top - 0.04f), i0 + up * (top - 0.04f), -(d0 + d1).normalized, q, Vector2.right, Vector2.one, Vector2.up);
                mb.Quad(o0 + up * bottom, o1 + up * bottom, o1 + up * top, o0 + up * top, (d0 + d1).normalized, q, Vector2.right, Vector2.one, Vector2.up);
                if (thick > 0f) mb.Quad(i0 + up * bottom, i1 + up * bottom, o1 + up * bottom, o0 + up * bottom, Vector3.down, q, Vector2.right, Vector2.one, Vector2.up);
            }
            return mb.Build("Dash");
        }

        static Material mRib, mRubber, mStripGlow, mReactor, mGlass;

        static InteriorController BuildInteriorOld(ShipController ship, AstronautController pilot)
        {
            if (!AssetDatabase.IsValidFolder(Gen + "/Cabin")) AssetDatabase.CreateFolder(Gen, "Cabin");
            boxCount = 0;
            CabinMaterials();
            // a modern palette: white gloss panels, graphite trim, a polished dark floor, cool white light lines
            mPanel.SetColor("_BaseColor", new Color(0.93f, 0.94f, 0.95f)); mPanel.SetFloat("_Smoothness", 0.72f);
            mRib = Lit("CabinRib", new Color(0.16f, 0.17f, 0.18f), 0.65f); mRib.SetFloat("_Metallic", 0.6f);
            mRubber = Lit("CabinRubber", new Color(0.09f, 0.095f, 0.1f), 0.18f);
            mStripGlow = Lit("CabinStripGlow", Color.black, 0.5f, null, null, new Color(1.35f, 1.5f, 1.65f));
            mFloor = Lit("CabinFloorModern", new Color(0.1f, 0.105f, 0.11f), 0.7f); mFloor.SetFloat("_Metallic", 0.3f);
            mHazard = Lit("CabinFrame", new Color(0.14f, 0.15f, 0.16f), 0.7f); mHazard.SetFloat("_Metallic", 0.5f);
            mSeat = Lit("CabinSeatModern", new Color(0.11f, 0.115f, 0.12f), 0.35f);
            mTrim = Lit("CabinTrimModern", new Color(0.7f, 0.72f, 0.74f), 0.8f); mTrim.SetFloat("_Metallic", 0.9f);
            mBed = Lit("CabinBedModern", new Color(0.55f, 0.58f, 0.62f), 0.2f);
            mDark.SetFloat("_Metallic", 0.4f);
            mReactor = Lit("CabinCoreGlow", new Color(0.02f, 0.08f, 0.1f), 0.8f, null, null, new Color(0.35f, 1.4f, 1.8f));
            mGlass = Lit("CabinGlass", new Color(0.6f, 0.75f, 0.8f), 0.95f);
            mGlass.SetFloat("_Surface", 1f); mGlass.SetFloat("_Blend", 0f);
            mGlass.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); mGlass.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha); mGlass.SetFloat("_ZWrite", 0f);
            mGlass.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); mGlass.renderQueue = 3000;
            mGlass.SetColor("_BaseColor", new Color(0.6f, 0.8f, 0.85f, 0.18f));
            var root = new GameObject("Ship cabin");
            root.transform.position = CabinAt;
            var c = root.transform;
            float L = CabZ1 - CabZ0, mid = (CabZ0 + CabZ1) * 0.5f;

            // ---- the hull: skin, ribs every 1.6 m, floor grating with a rubber walkway, ceiling conduits and light panels
            MeshObj(c, "Hull skin", ShellMesh(CabZ0, CabZ1), mPanel);
            var ribZ = new List<float>();
            for (float z = CabZ0 + 0.8f; z < CabZ1 - 0.4f; z += 1.6f) ribZ.Add(z);
            MeshObj(c, "Ribs", RibMesh(ribZ.ToArray(), 0.12f, 0.16f), mRib);
            Box(c, "Floor", new Vector3(0f, -0.1f, mid), new Vector3(CabW * 2f, 0.2f, L), mFloor, true, 1f);
            foreach (float sx in new[] { -0.62f, 0.62f })
                Box(c, "Floor inlay", new Vector3(sx, 0.006f, mid), new Vector3(0.025f, 0.01f, L - 0.4f), mGlowBlue, false);
            foreach (float sx in new[] { -1f, 1f })
            {
                Box(c, "Floor light strip", new Vector3(sx * 1.92f, 0.02f, mid), new Vector3(0.04f, 0.02f, L - 0.4f), mStripGlow, false);
                Prop(c, "Handrail", CylMesh, mRib, new Vector3(sx * 2.28f, 1.05f, mid), new Vector3(90f, 0f, 0f), new Vector3(0.05f, L * 0.5f - 0.3f, 0.05f));
                Prop(c, "Light cove", Cube, mStripGlow, new Vector3(sx * 1.98f, 2.5f, mid), new Vector3(0f, 0f, sx * 45f), new Vector3(0.03f, 0.05f, L - 0.3f));
                Prop(c, "Cove lip", Cube, mPanel, new Vector3(sx * 1.9f, 2.44f, mid), new Vector3(0f, 0f, sx * 45f), new Vector3(0.18f, 0.02f, L - 0.3f));
            }
            for (int i = 0; i + 1 < ribZ.Count; i++)
                Box(c, "Light panel", new Vector3(0f, 2.885f, (ribZ[i] + ribZ[i + 1]) * 0.5f), new Vector3(2.2f, 0.02f, 0.12f), mStripGlow, false);
            // walls you can't walk through (the visible skin has no colliders)
            Box(c, "Wall L", new Vector3(-CabW - 0.1f, CabH * 0.5f, mid), new Vector3(0.2f, CabH, L), mPanel).GetComponent<MeshRenderer>().enabled = false;
            Box(c, "Wall R", new Vector3(CabW + 0.1f, CabH * 0.5f, mid), new Vector3(0.2f, CabH, L), mPanel).GetComponent<MeshRenderer>().enabled = false;
            Box(c, "Ceiling", new Vector3(0f, CabH + 0.1f, mid), new Vector3(CabW * 2f, 0.2f, L), mPanel).GetComponent<MeshRenderer>().enabled = false;

            // ---- end walls: the cockpit canopy frame in the nose, the cargo ramp at the back
            Bulkhead(c, CabZ1 + 0.09f, false);
            Bulkhead(c, CabZ0 - 0.09f, false);
            Box(c, "Ramp", new Vector3(0f, 1.25f, CabZ0 + 0.02f), new Vector3(3.2f, 2.5f, 0.06f), mHazard, false, 0.5f);
            Box(c, "Ramp seam", new Vector3(0f, 2.55f, CabZ0 + 0.05f), new Vector3(3.4f, 0.1f, 0.08f), mRib, false);

            // ---- rooms, nose to tail: cockpit | crew deck (airlock) | engineering | cargo bay
            Bulkhead(c, 5.3f);
            Bulkhead(c, -0.2f);
            Bulkhead(c, -4.4f);

            // ---- cockpit
            var screenRT = new RenderTexture(1280, 576, 24) { name = "NoseView" };
            Save(screenRT, Gen + "/Cabin/NoseView.renderTexture");
            mScreen = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            mScreen.SetTexture("_BaseMap", screenRT);
            mScreen.SetColor("_BaseColor", new Color(1.05f, 1.05f, 1.05f));
            Save(mScreen, Gen + "/Cabin/NoseScreen.mat");
            // the main view screen fills the nose like a canopy, framed by struts
            Prop(c, "View screen", Resources.GetBuiltinResource<Mesh>("Quad.fbx"), mScreen, new Vector3(0f, 1.85f, CabZ1 - 0.02f), new Vector3(-6f, 0f, 0f), new Vector3(4.3f, 1.75f, 1f))
                .GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            Box(c, "Canopy strut", new Vector3(0f, 2.78f, CabZ1 - 0.08f), new Vector3(4.6f, 0.12f, 0.12f), mRib, false);
            Box(c, "Canopy strut", new Vector3(0f, 0.95f, CabZ1 - 0.08f), new Vector3(4.6f, 0.1f, 0.12f), mRib, false);
            foreach (float sx in new[] { -2.2f, -0.72f, 0.72f, 2.2f })
                Box(c, "Canopy strut", new Vector3(sx, 1.86f, CabZ1 - 0.1f), new Vector3(0.08f, 1.8f, 0.1f), mRib, false);
            // a curved dashboard sweeping round the front, with glass displays set into it
            MeshObj(c, "Dashboard", DashMesh(new Vector3(0f, 0f, 6.55f), 2.05f, 0.55f, -68f, 68f, 0.98f), mPanel);
            MeshObj(c, "Dash top", DashMesh(new Vector3(0f, 0f, 6.55f), 2.05f, 0.62f, -68f, 68f, 1.0f, 0.035f), mRib);
            for (int i = 0; i < 5; i++)
            {
                float ang = -48f + i * 24f;
                Vector3 dir = Quaternion.Euler(0f, ang, 0f) * Vector3.forward;
                Vector3 at = new Vector3(0f, 1.06f, 6.55f) + dir * 2.12f;
                Prop(c, "Display", Cube, ScreenMat("Display" + i, 11 + i, i == 2 ? new Color(1f, 0.75f, 0.35f) : new Color(0.35f, 0.85f, 1f)),
                     at, new Vector3(-28f, ang, 0f), new Vector3(0.62f, 0.36f, 0.015f));
            }
            Box(c, "Dash light", new Vector3(0f, 0.99f, 8.62f), new Vector3(3.2f, 0.01f, 0.02f), mGlowBlue, false);
            Prop(c, "Centre console", Cube, mPanel, new Vector3(0f, 0.38f, 6.85f), Vector3.zero, new Vector3(0.42f, 0.76f, 1.3f), true);
            Prop(c, "Console glass", Cube, ScreenMat("TouchPad", 51, new Color(0.35f, 0.85f, 1f)), new Vector3(0f, 0.77f, 7.05f), new Vector3(-8f, 0f, 0f), new Vector3(0.32f, 0.01f, 0.45f));
            Prop(c, "Throttle", Cube, mRib, new Vector3(0f, 0.86f, 6.6f), new Vector3(-20f, 0f, 0f), new Vector3(0.06f, 0.2f, 0.06f));
            Prop(c, "Throttle grip", Ball, mTrim, new Vector3(0f, 0.96f, 6.56f), Vector3.zero, new Vector3(0.1f, 0.07f, 0.12f));
            Prop(c, "Overhead panel", Cube, mPanel, new Vector3(0f, 2.78f, 7.4f), new Vector3(12f, 0f, 0f), new Vector3(1.4f, 0.08f, 1.0f));
            for (int i = 0; i < 12; i++)
                Prop(c, "Overhead key", Cube, i % 3 == 0 ? mGlowBlue : mRib, new Vector3(-0.55f + (i % 6) * 0.22f, 2.73f, 7.2f + (i / 6) * 0.35f), new Vector3(12f, 0f, 0f), new Vector3(0.12f, 0.02f, 0.08f));
            PilotSeat(c, new Vector3(-0.85f, 0f, 6.9f));
            PilotSeat(c, new Vector3(0.85f, 0f, 6.9f));
            Use(c, "seat", "Take the controls", new Vector3(0f, 1.2f, 7.2f), 1.9f);
            var seatSpawn = new GameObject("Seat spawn").transform;
            seatSpawn.SetParent(c, false); seatSpawn.localPosition = new Vector3(0f, 0.1f, 6.1f); seatSpawn.localRotation = Quaternion.identity;
            Lamp(c, new Vector3(0f, CabH - 0.12f, 7.2f), new Color(0.75f, 0.88f, 1f), 6f, 1.6f, true);

            // ---- crew deck: airlock (left wall), lockers (left), bunk alcove (right), table with the planet hologram
            float az = 1.0f;
            Box(c, "Airlock recess", new Vector3(-CabW + 0.04f, 1.1f, az), new Vector3(0.08f, 2.2f, 1.5f), mRib, false);
            Box(c, "Airlock door", new Vector3(-CabW + 0.1f, 1.05f, az), new Vector3(0.06f, 2.0f, 1.2f), mDark, false);
            Box(c, "Airlock window", new Vector3(-CabW + 0.14f, 1.55f, az), new Vector3(0.02f, 0.35f, 0.35f), mGlowBlue, false);
            Box(c, "Airlock frame", new Vector3(-CabW + 0.12f, 2.18f, az), new Vector3(0.08f, 0.12f, 1.5f), mHazard, false, 0.5f);
            Box(c, "Airlock frame", new Vector3(-CabW + 0.12f, 1.1f, az - 0.72f), new Vector3(0.08f, 2.2f, 0.1f), mHazard, false, 0.5f);
            Box(c, "Airlock frame", new Vector3(-CabW + 0.12f, 1.1f, az + 0.72f), new Vector3(0.08f, 2.2f, 0.1f), mHazard, false, 0.5f);
            Prop(c, "Airlock light", Cube, mLampOn, new Vector3(-CabW + 0.16f, 2.32f, az), Vector3.zero, new Vector3(0.05f, 0.08f, 0.4f));
            Box(c, "Airlock panel", new Vector3(-CabW + 0.14f, 1.2f, az + 0.95f), new Vector3(0.04f, 0.3f, 0.2f), ScreenMat("AirlockPanel", 21, new Color(0.4f, 1f, 0.5f)), false);
            Use(c, "airlock", "Go outside (airlock)", new Vector3(-CabW + 0.4f, 1.2f, az), 1.6f);
            var airSpawn = new GameObject("Airlock spawn").transform;
            airSpawn.SetParent(c, false); airSpawn.localPosition = new Vector3(-1.2f, 0.1f, az); airSpawn.localRotation = Quaternion.Euler(0f, 90f, 0f);

            var doors = new List<Transform>();
            for (int k = 0; k < 3; k++)
            {
                float z = 2.5f + k * 0.82f;
                Box(c, "Locker", new Vector3(-CabW + 0.32f, 1.05f, z), new Vector3(0.6f, 2.1f, 0.78f), mRib);
                Box(c, "Locker light", new Vector3(-CabW + 0.63f, 2.08f, z), new Vector3(0.02f, 0.02f, 0.7f), mStripGlow, false);
                var hinge = new GameObject("Locker door hinge").transform;
                hinge.SetParent(c, false); hinge.localPosition = new Vector3(-CabW + 0.64f, 1.05f, z - 0.39f);
                var door = Box(hinge, "Locker door", new Vector3(0f, 0f, 0.39f), new Vector3(0.04f, 2.0f, 0.76f), mPanel, false);
                Prop(door.transform, "Handle", Cube, mGlowBlue, new Vector3(0.03f, 0.1f, 0.32f), Vector3.zero, new Vector3(0.02f, 0.5f, 0.02f));
                doors.Add(hinge);
                for (int s = 0; s < 3; s++)
                    Prop(c, "Supplies", Cube, s == 0 ? mTrim : s == 1 ? mBed : mGlowBlue,
                         new Vector3(-CabW + 0.32f, 0.45f + s * 0.6f, z), new Vector3(0f, k * 20f, 0f), new Vector3(0.35f, 0.25f, 0.4f));
            }
            Use(c, "locker", "Open the luggage", new Vector3(-CabW + 0.9f, 1.2f, 3.3f), 1.8f);

            // bunk alcove: two berths built into the wall, with a frame and reading lights
            Box(c, "Bunk alcove", new Vector3(CabW - 0.48f, 1.25f, 3.6f), new Vector3(0.04f, 2.5f, 2.3f), mRib, false);
            foreach (float y in new[] { 0.45f, 1.5f })
            {
                Box(c, "Berth", new Vector3(CabW - 0.48f, y, 3.6f), new Vector3(0.96f, 0.16f, 2.2f), mRib);
                Box(c, "Mattress", new Vector3(CabW - 0.48f, y + 0.14f, 3.6f), new Vector3(0.86f, 0.12f, 2.05f), mBed, false);
                Box(c, "Pillow", new Vector3(CabW - 0.48f, y + 0.25f, 4.4f), new Vector3(0.6f, 0.1f, 0.35f), Lit("Pillow" + y, new Color(0.85f, 0.87f, 0.9f), 0.05f), false);
                Box(c, "Reading light", new Vector3(CabW - 0.08f, y + 0.75f, 4.5f), new Vector3(0.04f, 0.04f, 0.25f), mStripGlow, false);
            }
            Box(c, "Berth post", new Vector3(CabW - 0.94f, 1.25f, 2.5f), new Vector3(0.06f, 2.5f, 0.06f), mRib, false);
            Box(c, "Berth post", new Vector3(CabW - 0.94f, 1.25f, 4.7f), new Vector3(0.06f, 2.5f, 0.06f), mRib, false);
            Use(c, "bunk", "Sleep until morning", new Vector3(CabW - 1.0f, 1.0f, 3.6f), 1.7f);

            Prop(c, "Table", CylMesh, mRib, new Vector3(0.9f, 0.37f, 1.1f), Vector3.zero, new Vector3(0.12f, 0.37f, 0.12f), true);
            Prop(c, "Table top", CylMesh, mDark, new Vector3(0.9f, 0.76f, 1.1f), Vector3.zero, new Vector3(1.0f, 0.03f, 1.0f));
            Prop(c, "Holo emitter", CylMesh, mGlowBlue, new Vector3(0.9f, 0.8f, 1.1f), Vector3.zero, new Vector3(0.5f, 0.01f, 0.5f));
            var holo = Prop(c, "Planet hologram", Save(UVSphere(48, 24), Gen + "/Cabin/HoloGlobe.asset"), mHolo, new Vector3(0.9f, 1.3f, 1.1f), Vector3.zero, Vector3.one * 0.32f);
            holo.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            var holoLight = new GameObject("Holo light"); holoLight.transform.SetParent(c, false); holoLight.transform.localPosition = new Vector3(0.9f, 1.3f, 1.1f);
            var hl = holoLight.AddComponent<Light>(); hl.type = LightType.Point; hl.color = new Color(0.3f, 0.8f, 1f); hl.range = 3f; hl.intensity = 0.8f;
            Box(c, "Wall screen", new Vector3(CabW - 0.05f, 1.55f, 1.0f), new Vector3(0.03f, 0.7f, 1.1f), ScreenMat("WallScreen", 31, new Color(0.35f, 0.85f, 1f)), false);
            Lamp(c, new Vector3(0f, CabH - 0.12f, 2.6f), new Color(1f, 0.93f, 0.84f), 7f, 2.0f, true);

            // ---- engineering: two reactor cores (left), pipework, the thruster switches (right)
            foreach (float z in new[] { -1.3f, -3.3f })
            {
                // a power core: a glass tube around a glowing column, in a graphite housing
                Prop(c, "Core base", CylMesh, mRib, new Vector3(-1.6f, 0.15f, z), Vector3.zero, new Vector3(1.1f, 0.15f, 1.1f));
                Prop(c, "Core cap", CylMesh, mRib, new Vector3(-1.6f, 2.55f, z), Vector3.zero, new Vector3(1.1f, 0.15f, 1.1f));
                Prop(c, "Core glow", CylMesh, mReactor, new Vector3(-1.6f, 1.35f, z), Vector3.zero, new Vector3(0.28f, 1.05f, 0.28f));
                Prop(c, "Core glass", CylMesh, mGlass, new Vector3(-1.6f, 1.35f, z), Vector3.zero, new Vector3(0.8f, 1.05f, 0.8f), true);
                foreach (float a in new[] { 0f, 120f, 240f })
                    Prop(c, "Core strut", Cube, mPanel, new Vector3(-1.6f, 1.35f, z) + Quaternion.Euler(0f, a, 0f) * new Vector3(0.48f, 0f, 0f), new Vector3(0f, a, 0f), new Vector3(0.08f, 2.2f, 0.12f));
            }
            Prop(c, "Core link", CylMesh, mRib, new Vector3(-1.6f, 2.68f, -2.3f), new Vector3(90f, 0f, 0f), new Vector3(0.12f, 1.0f, 0.12f));
            var levers = new Transform[2]; var lamps = new Renderer[2];
            string[] lbl = { "Main thrusters", "Power thrusters" }; string[] kinds = { "main", "power" };
            for (int i = 0; i < 2; i++)
            {
                float z = -1.4f - i * 1.8f;
                Box(c, "Switch cabinet", new Vector3(CabW - 0.2f, 1.1f, z), new Vector3(0.36f, 2.2f, 1.1f), mRib);
                Box(c, "Switch plate", new Vector3(CabW - 0.39f, 1.2f, z), new Vector3(0.04f, 0.7f, 0.6f), mDark, false);
                Box(c, "Gauge", new Vector3(CabW - 0.39f, 1.8f, z), new Vector3(0.03f, 0.35f, 0.6f), ScreenMat("Gauge" + i, 41 + i, new Color(1f, 0.7f, 0.3f)), false);
                var pivot = new GameObject("Lever").transform;
                pivot.SetParent(c, false); pivot.localPosition = new Vector3(CabW - 0.42f, 1.15f, z);
                Prop(pivot, "Lever arm", Cube, mPanel, new Vector3(-0.2f, 0f, 0f), Vector3.zero, new Vector3(0.4f, 0.05f, 0.05f));
                Prop(pivot, "Lever knob", Ball, mTrim, new Vector3(-0.42f, 0f, 0f), Vector3.zero, Vector3.one * 0.11f);
                levers[i] = pivot;
                lamps[i] = Prop(c, "Switch lamp", Ball, mLampOn, new Vector3(CabW - 0.4f, 1.5f, z + 0.22f), Vector3.zero, Vector3.one * 0.09f).GetComponent<Renderer>();
                Use(c, kinds[i], lbl[i], new Vector3(CabW - 0.8f, 1.2f, z), 1.5f);
            }
            Lamp(c, new Vector3(0f, CabH - 0.12f, -2.3f), new Color(0.92f, 0.96f, 1f), 6f, 1.5f);
            var coreLight = new GameObject("Reactor light"); coreLight.transform.SetParent(c, false); coreLight.transform.localPosition = new Vector3(-1.0f, 1.3f, -2.3f);
            var cl = coreLight.AddComponent<Light>(); cl.type = LightType.Point; cl.color = new Color(0.4f, 0.85f, 1f); cl.range = 4.5f; cl.intensity = 1.2f;

            // ---- hangar: the Vanguard parked on its launch pad (nose to the rear ramp), suit alcoves by the door
            foreach (float sx in new[] { -1f, 1f })
            {
                float z = -4.92f;
                Box(c, "Suit alcove", new Vector3(sx * (CabW - 0.3f), 1.15f, z), new Vector3(0.6f, 2.3f, 0.85f), mPanel);
                Box(c, "Alcove back", new Vector3(sx * (CabW - 0.59f), 1.25f, z), new Vector3(0.02f, 1.9f, 0.72f), mRib, false);
                Box(c, "Alcove light", new Vector3(sx * (CabW - 0.59f), 2.22f, z), new Vector3(0.03f, 0.03f, 0.65f), mStripGlow, false);
                float x = sx * (CabW - 0.72f);
                Prop(c, "Suit torso", Cube, mBed, new Vector3(x, 1.45f, z), Vector3.zero, new Vector3(0.26f, 0.6f, 0.42f));
                Prop(c, "Suit helmet", Ball, mPanel, new Vector3(x, 1.95f, z), Vector3.zero, Vector3.one * 0.3f);
                Prop(c, "Suit visor", Ball, mDark, new Vector3(x - sx * 0.07f, 1.95f, z), Vector3.zero, new Vector3(0.22f, 0.2f, 0.24f));
                foreach (float side in new[] { -1f, 1f })
                {
                    Prop(c, "Suit arm", CylMesh, mBed, new Vector3(x, 1.38f, z + side * 0.28f), Vector3.zero, new Vector3(0.11f, 0.27f, 0.11f));
                    Prop(c, "Suit leg", CylMesh, mBed, new Vector3(x, 0.78f, z + side * 0.1f), Vector3.zero, new Vector3(0.14f, 0.35f, 0.14f));
                }
            }
            var parked = new GameObject("Vanguard (parked)");
            parked.transform.SetParent(c, false);
            parked.transform.localPosition = new Vector3(0f, 0.02f, -7.35f);
            parked.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            parked.transform.localScale = Vector3.one * 0.55f;
            Transform pEx; Light pLight;
            VanguardModel(parked.transform, out pEx, out pLight);
            pEx.gameObject.SetActive(false); pLight.enabled = false;
            var pc = parked.AddComponent<BoxCollider>(); pc.center = new Vector3(0f, 1.1f, 0f); pc.size = new Vector3(1.9f, 1.3f, 7.4f);
            Box(c, "Pad line L", new Vector3(-1.1f, 0.012f, -7.35f), new Vector3(0.04f, 0.01f, 4.0f), mStripGlow, false);
            Box(c, "Pad line R", new Vector3(1.1f, 0.012f, -7.35f), new Vector3(0.04f, 0.01f, 4.0f), mStripGlow, false);
            Prop(c, "Launch screen", Cube, ScreenMat("LaunchScreen", 61, new Color(0.35f, 0.85f, 1f)), new Vector3(-CabW + 0.04f, 1.55f, -6.6f), new Vector3(0f, 90f, 0f), new Vector3(0.9f, 0.5f, 0.02f));
            Use(c, "rover", "Launch the sub ship", new Vector3(0f, 1.2f, -5.25f), 1.9f);
            var garageSpawn = new GameObject("Garage spawn").transform;
            garageSpawn.SetParent(c, false); garageSpawn.localPosition = new Vector3(0f, 0.1f, -3.8f); garageSpawn.localRotation = Quaternion.identity;
            Lamp(c, new Vector3(0f, CabH - 0.12f, -7.0f), new Color(1f, 0.96f, 0.88f), 7f, 1.8f, true);

            // reflections for the metal and glass
            var probeGo = new GameObject("Cabin reflections"); probeGo.transform.SetParent(c, false); probeGo.transform.localPosition = new Vector3(0f, 1.5f, mid);
            var probe = probeGo.AddComponent<ReflectionProbe>();
            probe.mode = ReflectionProbeMode.Realtime; probe.refreshMode = ReflectionProbeRefreshMode.OnAwake;
            probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.AllFacesAtOnce;
            probe.size = new Vector3(5f, 3.2f, L + 0.5f); probe.resolution = 128; probe.boxProjection = true;

            // the cockpit screen: a camera above the shuttle's canopy, rendering only while you are inside
            var nose = new GameObject("Nose camera");
            nose.transform.SetParent(ship.transform, false);
            nose.transform.localPosition = new Vector3(0f, 18.4f, 2.75f);              // the forward cockpit windows
            nose.transform.localRotation = Quaternion.Euler(10f, 0f, 0f);
            var ncam = nose.AddComponent<Camera>();
            ncam.targetTexture = screenRT;
            ncam.fieldOfView = 62f; ncam.nearClipPlane = 0.5f; ncam.farClipPlane = 6000f;
            ncam.GetUniversalAdditionalCameraData().renderPostProcessing = true;
            ncam.enabled = false;

            var ic = root.AddComponent<InteriorController>();
            ic.ship = ship; ic.pilot = pilot;
            ic.airlockSpawn = airSpawn; ic.seatSpawn = seatSpawn; ic.garageSpawn = garageSpawn;
            ic.lockerDoors = doors.ToArray();
            ic.mainLever = levers[0]; ic.powerLever = levers[1];
            ic.mainLamp = lamps[0]; ic.powerLamp = lamps[1];
            ic.lampOn = mLampOn; ic.lampOff = mLampOff;
            ic.holo = holo.transform;
            ic.noseCam = ncam;
            ic.garageRover = parked;
            return ic;
        }

        // ------------------------------------------------------------------ the rover
        /// <summary>Six-wheeled rover: white body, orange stripe, glass cab, roof lights, antenna. Wheels returned for spinning.</summary>
        static Transform[] RoverModel(Transform root, bool collide)
        {
            if (roverMats == null || roverMats[0] == null || !AssetDatabase.GetAssetPath(roverMats[0]).StartsWith(Gen))
                roverMats = new[]
                {
                    Lit("RoverBody", new Color(0.9f, 0.9f, 0.88f), 0.5f),
                    Lit("RoverDark", new Color(0.1f, 0.1f, 0.11f), 0.3f),
                    Lit("RoverTyre", new Color(0.07f, 0.07f, 0.075f), 0.15f),
                    Lit("RoverGlass", new Color(0.1f, 0.2f, 0.26f), 0.95f, null, null, new Color(0.04f, 0.12f, 0.16f)),
                    Lit("RoverStripe", new Color(0.95f, 0.42f, 0.12f), 0.4f),
                    Lit("RoverLamp", Color.black, 0.6f, null, null, new Color(2f, 1.9f, 1.6f)),
                };
            Material white = roverMats[0], dark = roverMats[1], tyre = roverMats[2], glass = roverMats[3], orange = roverMats[4], lamp = roverMats[5];

            Prop(root, "Chassis", Cube, dark, new Vector3(0f, 0.75f, 0f), Vector3.zero, new Vector3(2.2f, 0.35f, 4.0f), collide);
            Prop(root, "Body", Cube, white, new Vector3(0f, 1.15f, -0.4f), Vector3.zero, new Vector3(2.1f, 0.5f, 3.2f), collide);
            Prop(root, "Stripe", Cube, orange, new Vector3(0f, 1.15f, -0.4f), Vector3.zero, new Vector3(2.14f, 0.1f, 3.24f));
            Prop(root, "Cab", Cube, white, new Vector3(0f, 1.75f, 0.75f), Vector3.zero, new Vector3(1.9f, 0.75f, 1.5f), collide);
            Prop(root, "Windscreen", Cube, glass, new Vector3(0f, 1.8f, 1.52f), new Vector3(-18f, 0f, 0f), new Vector3(1.75f, 0.6f, 0.06f));
            Prop(root, "Side window", Cube, glass, new Vector3(-0.96f, 1.8f, 0.75f), Vector3.zero, new Vector3(0.04f, 0.45f, 1.2f));
            Prop(root, "Side window", Cube, glass, new Vector3(0.96f, 1.8f, 0.75f), Vector3.zero, new Vector3(0.04f, 0.45f, 1.2f));
            Prop(root, "Cargo rack", Cube, dark, new Vector3(0f, 1.48f, -1.3f), Vector3.zero, new Vector3(1.9f, 0.08f, 1.4f));
            Prop(root, "Roof light bar", Cube, dark, new Vector3(0f, 2.17f, 1.0f), Vector3.zero, new Vector3(1.4f, 0.1f, 0.18f));
            for (int i = 0; i < 4; i++) Prop(root, "Roof lamp", Cube, lamp, new Vector3(-0.54f + i * 0.36f, 2.17f, 1.1f), Vector3.zero, new Vector3(0.22f, 0.08f, 0.04f));
            Prop(root, "Antenna", CylMesh, dark, new Vector3(-0.8f, 2.6f, 0.2f), Vector3.zero, new Vector3(0.03f, 0.5f, 0.03f));
            Prop(root, "Antenna tip", Ball, orange, new Vector3(-0.8f, 3.1f, 0.2f), Vector3.zero, Vector3.one * 0.08f);
            Prop(root, "Headlight", Cube, lamp, new Vector3(-0.7f, 0.95f, 2.0f), Vector3.zero, new Vector3(0.35f, 0.15f, 0.04f));
            Prop(root, "Headlight", Cube, lamp, new Vector3(0.7f, 0.95f, 2.0f), Vector3.zero, new Vector3(0.35f, 0.15f, 0.04f));
            var wheels = new List<Transform>();
            foreach (float z in new[] { 1.45f, 0f, -1.45f })
                foreach (float x in new[] { -1.15f, 1.15f })
                {
                    var hub = new GameObject("Wheel").transform;
                    hub.SetParent(root, false);
                    hub.localPosition = new Vector3(x, 0.55f, z);
                    Prop(hub, "Tyre", CylMesh, tyre, Vector3.zero, new Vector3(0f, 0f, 90f), new Vector3(1.1f, 0.2f, 1.1f));
                    Prop(hub, "Hub", CylMesh, white, new Vector3(Mathf.Sign(x) * 0.21f, 0f, 0f), new Vector3(0f, 0f, 90f), new Vector3(0.5f, 0.02f, 0.5f));
                    Prop(hub, "Spoke", Cube, dark, new Vector3(Mathf.Sign(x) * 0.22f, 0f, 0f), Vector3.zero, new Vector3(0.02f, 0.9f, 0.12f));
                    wheels.Add(hub);
                }
            return wheels.ToArray();
        }

        static Material[] roverMats;

        /// <summary>The Vanguard you fly: launched from the hangar, it starts parked (inactive) until you launch it.</summary>
        static RoverController BuildRover(ShipController ship, AstronautController pilot)
        {
            var go = new GameObject("Vanguard");
            go.transform.position = ship.transform.position + new Vector3(18f, 0f, 0f);
            Transform ex; Light el;
            VanguardModel(go.transform, out ex, out el);
            var col = go.AddComponent<BoxCollider>(); col.center = new Vector3(0f, 1.1f, 0f); col.size = new Vector3(2.0f, 1.3f, 7.4f);
            var hl = new GameObject("Landing light");
            hl.transform.SetParent(go.transform, false);
            hl.transform.localPosition = new Vector3(0f, 0.7f, 3.2f);
            hl.transform.localRotation = Quaternion.Euler(14f, 0f, 0f);
            var l = hl.AddComponent<Light>();
            l.type = LightType.Spot; l.range = 70f; l.spotAngle = 55f; l.innerSpotAngle = 25f; l.intensity = 40f; l.color = new Color(1f, 0.96f, 0.9f);
            l.shadows = LightShadows.None;

            var camGo = new GameObject("Vanguard camera");
            var cam = camGo.AddComponent<Camera>();
            camGo.tag = "MainCamera";
            cam.nearClipPlane = 0.2f; cam.farClipPlane = 12000f; cam.fieldOfView = 68f;
            camGo.AddComponent<AudioListener>();
            var cd = cam.GetUniversalAdditionalCameraData();
            cd.renderPostProcessing = true; cd.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            camGo.SetActive(false);

            var motor = go.AddComponent<AudioSource>();
            motor.clip = AssetDatabase.LoadAssetAtPath<AudioClip>(Root + "/Audio/engine.wav");
            motor.loop = true; motor.playOnAwake = false; motor.volume = 0f; motor.spatialBlend = 0.6f; motor.minDistance = 8f;

            var rc = go.AddComponent<RoverController>();
            rc.pilot = pilot; rc.ship = ship; rc.cam = cam; rc.motor = motor; rc.exhaust = ex; rc.exhaustLight = el;
            rc.headlights = new[] { l };
            return rc;
        }
    }
}
