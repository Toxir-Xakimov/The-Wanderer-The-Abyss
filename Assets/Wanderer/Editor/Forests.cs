using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Wanderer.EditorTools
{
    /// <summary>
    /// Earth's deep forests (the original forest.py): tall pines and broadleaf trees in three levels of detail,
    /// planted in big forests with ragged, thinning edges, drawn by the terrain's own tree system.
    /// </summary>
    public static partial class PlanetBuilder
    {
        static List<Vector4> forestPlan;     // x, z, radius, kind (0 broadleaf, 1 pine)

        // ------------------------------------------------------------------ tree meshes
        class MeshParts
        {
            public List<Vector3> v = new List<Vector3>();
            public List<Vector3> n = new List<Vector3>();
            public List<int>[] tris = { new List<int>(), new List<int>() };    // 0 bark, 1 leaves
        }

        static void Cyl(MeshParts m, float y0, float y1, float r0, float r1, int sides, Vector2 lean = default)
        {
            int start = m.v.Count;
            for (int i = 0; i <= sides; i++)
            {
                float a = i / (float)sides * Mathf.PI * 2f;
                var d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                m.v.Add(d * r0 + Vector3.up * y0); m.n.Add(d);
                m.v.Add(d * r1 + Vector3.up * y1 + new Vector3(lean.x, 0f, lean.y)); m.n.Add(d);
            }
            for (int i = 0; i < sides; i++)
            {
                int q = start + i * 2;
                m.tris[0].AddRange(new[] { q, q + 1, q + 2, q + 2, q + 1, q + 3 });
            }
        }

        static void Cone(MeshParts m, float y0, float y1, float r, int sides, System.Random rng, float droop, float rot, bool under = true)
        {
            int start = m.v.Count;
            m.v.Add(Vector3.up * y1); m.n.Add(Vector3.up);
            for (int i = 0; i <= sides; i++)
            {
                float a = i / (float)sides * Mathf.PI * 2f + rot;
                float rr = r * (0.82f + 0.3f * (float)rng.NextDouble());
                var d = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                m.v.Add(d * rr + Vector3.up * (y0 - droop * (float)rng.NextDouble()));
                m.n.Add((d + Vector3.up * 0.6f).normalized);
            }
            for (int i = 0; i < sides; i++) m.tris[1].AddRange(new[] { start, start + 2 + i, start + 1 + i });
            if (!under) return;
            int c = m.v.Count;
            m.v.Add(Vector3.up * (y0 + (y1 - y0) * 0.25f)); m.n.Add(Vector3.down);
            for (int i = 0; i < sides; i++) m.tris[1].AddRange(new[] { c, start + 1 + i, start + 2 + i });
        }

        static void Blob(MeshParts m, Vector3 c, Vector3 rad, System.Random rng, int seg, int rings)
        {
            int start = m.v.Count;
            for (int j = 0; j <= rings; j++)
            {
                float th = Mathf.PI * j / rings;
                for (int i = 0; i <= seg; i++)
                {
                    float ph = Mathf.PI * 2f * i / seg;
                    var d = new Vector3(Mathf.Sin(th) * Mathf.Cos(ph), Mathf.Cos(th), Mathf.Sin(th) * Mathf.Sin(ph));
                    float k = (j == 0 || j == rings || i == seg) ? 1f : 0.82f + 0.36f * (float)rng.NextDouble();
                    m.v.Add(c + Vector3.Scale(d, rad) * k);
                    m.n.Add(d);
                }
            }
            int W = seg + 1;
            for (int j = 0; j < rings; j++)
                for (int i = 0; i < seg; i++)
                {
                    int q = start + j * W + i;
                    m.tris[1].AddRange(new[] { q, q + 1, q + W, q + 1, q + W + 1, q + W });
                }
        }

        static Mesh ToMesh(MeshParts p, string name)
        {
            var m = new Mesh { name = name, subMeshCount = 2 };
            m.SetVertices(p.v); m.SetNormals(p.n);
            m.SetTriangles(p.tris[0], 0); m.SetTriangles(p.tris[1], 1);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }

        static Mesh Pine(int seed, int lod, out float H)
        {
            var rng = new System.Random(seed);
            H = Mathf.Lerp(20f, 30f, (float)rng.NextDouble());
            var p = new MeshParts();
            if (lod == 0)
            {
                Cyl(p, -0.5f, H * 0.55f, 0.55f, 0.25f, 6);
                const int n = 8;
                for (int i = 0; i < n; i++)
                {
                    float t = i / (n - 1f), y0 = H * (0.14f + 0.78f * t), r = (1f - t) * 3.7f + 0.7f;     // a slim spruce
                    Cone(p, y0, y0 + r * 1.35f + 1.2f, r, 9, rng, 0.6f, (float)rng.NextDouble() * 3f);
                }
            }
            else if (lod == 1)
            {
                Cyl(p, -0.5f, H * 0.3f, 0.5f, 0.3f, 4);
                Cone(p, H * 0.16f, H * 0.62f, 3.9f, 6, rng, 0.4f, 0f, false);
                Cone(p, H * 0.55f, H, 2.5f, 6, rng, 0.3f, 0.5f, false);
            }
            else Cone(p, H * 0.1f, H, 3.5f, 4, rng, 0f, 0f, false);
            return ToMesh(p, "Pine" + seed + "_" + lod);
        }

        static Mesh Broadleaf(int seed, int lod, out float H)
        {
            var rng = new System.Random(seed);
            H = Mathf.Lerp(19f, 27f, (float)rng.NextDouble());
            var p = new MeshParts();
            if (lod == 0)
            {
                Cyl(p, -0.5f, H * 0.6f, 0.7f, 0.38f, 6);
                for (int k = 0; k < 3; k++)
                {
                    float a = (float)rng.NextDouble() * Mathf.PI * 2f;
                    var lean = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 3.5f;
                    Cyl(p, H * 0.45f, H * 0.72f, 0.3f, 0.15f, 4, lean);
                }
                Blob(p, new Vector3(0f, H * 0.78f, 0f), new Vector3(6.5f, 4.6f, 6.5f), rng, 7, 5);
                for (int k = 0; k < 5; k++)
                {
                    float a = (float)rng.NextDouble() * Mathf.PI * 2f, d = Mathf.Lerp(3f, 5.5f, (float)rng.NextDouble()), s = Mathf.Lerp(2.8f, 4.2f, (float)rng.NextDouble());
                    Blob(p, new Vector3(Mathf.Cos(a) * d, H * Mathf.Lerp(0.62f, 0.9f, (float)rng.NextDouble()), Mathf.Sin(a) * d), new Vector3(s, s * 0.8f, s), rng, 6, 4);
                }
            }
            else if (lod == 1)
            {
                Cyl(p, -0.5f, H * 0.6f, 0.6f, 0.35f, 4);
                Blob(p, new Vector3(0f, H * 0.76f, 0f), new Vector3(7.5f, 5.5f, 7.5f), rng, 6, 4);
            }
            else Blob(p, new Vector3(0f, H * 0.72f, 0f), new Vector3(7.5f, 6.5f, 7.5f), rng, 4, 2);
            return ToMesh(p, "Broadleaf" + seed + "_" + lod);
        }

        static Material TreeMat(string name, Color c, float smooth)
        {
            // update an existing material in place: deleting and re-creating it would leave the already-loaded tree
            // prefabs pointing at a dead material, and the terrain then refuses to draw those trees
            var old = AssetDatabase.LoadAssetAtPath<Material>(Gen + "/" + name + ".mat");
            if (old != null)
            {
                old.SetColor("_BaseColor", c); old.SetFloat("_Smoothness", smooth); old.enableInstancing = true;
                EditorUtility.SetDirty(old);
                return old;
            }
            var m = Lit(name, c, smooth);
            m.enableInstancing = true;
            return m;
        }

        /// <summary>5 pines + 5 broadleaf trees, each a prefab with 3 levels of detail and a trunk collider.</summary>
        static GameObject[] TreePrefabs()
        {
            string dir = Gen + "/Trees";
            if (!AssetDatabase.IsValidFolder(dir)) AssetDatabase.CreateFolder(Gen, "Trees");
            var bark = new[] { TreeMat("BarkPine", new Color(0.22f, 0.15f, 0.1f), 0.05f), TreeMat("BarkBroad", new Color(0.26f, 0.22f, 0.17f), 0.05f) };
            var list = new List<GameObject>();
            for (int kind = 0; kind < 2; kind++)
                for (int v = 0; v < 5; v++)
                {
                    float g = 0.78f + 0.09f * v;
                    var leaf = kind == 1
                        ? TreeMat("LeavesPine" + v, new Color(0.07f * g, 0.2f * g, 0.1f * g), 0.08f)
                        : TreeMat("LeavesBroad" + v, new Color(0.14f * g + 0.01f * (v - 2), 0.3f * g, 0.09f * g), 0.1f);
                    var root = new GameObject(kind == 1 ? "Pine" + v : "Broadleaf" + v);
                    var lods = new LOD[3];
                    float H = 20f;
                    for (int lod = 0; lod < 3; lod++)
                    {
                        float h;
                        var mesh = kind == 1 ? Pine(1100 + v * 7, lod, out h) : Broadleaf(2200 + v * 7, lod, out h);
                        H = h;
                        string mp = dir + "/" + mesh.name + ".asset";
                        var oldMesh = AssetDatabase.LoadAssetAtPath<Mesh>(mp);
                        if (oldMesh != null) { EditorUtility.CopySerialized(mesh, oldMesh); EditorUtility.SetDirty(oldMesh); mesh = oldMesh; }
                        else mesh = Save(mesh, mp);
                        var child = new GameObject("LOD" + lod);
                        child.transform.SetParent(root.transform, false);
                        child.AddComponent<MeshFilter>().sharedMesh = mesh;
                        var mr = child.AddComponent<MeshRenderer>();
                        mr.sharedMaterials = new[] { bark[kind], leaf };
                        mr.shadowCastingMode = lod == 2 ? ShadowCastingMode.Off : ShadowCastingMode.On;
                        lods[lod] = new LOD(lod == 0 ? 0.12f : lod == 1 ? 0.035f : 0.004f, new Renderer[] { mr });
                    }
                    var lg = root.AddComponent<LODGroup>();
                    lg.SetLODs(lods);
                    lg.RecalculateBounds();
                    var col = root.AddComponent<CapsuleCollider>();
                    col.radius = 0.6f; col.height = H * 0.6f; col.center = new Vector3(0f, H * 0.3f, 0f);
                    string path = dir + "/" + root.name + ".prefab";
                    var prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
                    Object.DestroyImmediate(root);
                    list.Add(prefab);
                }
            return list.ToArray();
        }

        // ------------------------------------------------------------------ where the forests grow
        /// <summary>Earth: 5 broadleaf + 15 pine forests, 320-650 m across, up onto the lower mountain slopes.</summary>
        static void PlanForests()
        {
            forestPlan = new List<Vector4>();
            if (!P.earth) return;
            float HALF = P.half;
            for (int f = 0; f < 20; f++)
            {
                bool pine = f >= 5;                                                          // mostly dark pine forest, alpine style
                float fr = Mathf.Lerp(320f, 650f, (float)rng.NextDouble());
                float fx = 0f, fz = 0f;
                for (int t = 0; t < 80; t++)
                {
                    float a = (float)rng.NextDouble() * Mathf.PI * 2f, r = Mathf.Lerp(110f, HALF - 130f, (float)rng.NextDouble());
                    fx = Mathf.Cos(a) * r; fz = Mathf.Sin(a) * r;
                    if (Mathf.Sqrt(fx * fx + fz * fz) < fr + (P.id == "Earth" ? 560f : 260f)) continue;   // Earth: the city                   // a clearing around the landing site
                    if (ShoreDist(fx, fz) > -fr * 0.3f) continue;                               // not out in the ocean
                    bool clear = true;
                    foreach (var o in forestPlan)
                        if (Vector2.Distance(new Vector2(fx, fz), new Vector2(o.x, o.y)) < (fr + o.z) * 0.85f) { clear = false; break; }
                    if (clear) break;
                }
                forestPlan.Add(new Vector4(fx, fz, fr, pine ? 1 : 0));
            }
        }

        /// <summary>0..1: how deep inside a forest this point is (used to darken the forest floor).</summary>
        static float ForestK(float x, float z) => P.earth ? EarthForest(x, z, Height(x, z)) : ForestK0(x, z);
        static float ForestK(float x, float z, float hgt) => P.earth ? EarthForest(x, z, hgt) : ForestK0(x, z);

        /// <summary>
        /// Earth (owner's photo, round 8): the hills carpeted in spruce forest, meadows in the valley bottoms and in
        /// clearings, the city's plain kept open. 0..1.
        /// </summary>
        static float EarthForest(float x, float z, float hgt)
        {
            float r = Mathf.Max(Mathf.Abs(x - CutsceneBuilder.EarthCityCx), Mathf.Abs(z));   // the city is a square (EarthCity)
            if (r < CutsceneBuilder.EarthCityHalf + 20f || hgt < P.seaLevel + 1.5f || hgt > P.snowH - 15f) return 0f;
            float n = FbmM(x * 0.0017f + 31.7f, z * 0.0017f - 12.9f, 4) + 0.12f * FbmN(x * 0.009f, z * 0.009f, 2);
            float up = Mathf.Clamp01((hgt - 4f) / 25f) * 0.35f;                       // more forest up the hillsides
            float k = Smooth(-0.3f, -0.08f, n + up);
            return k * Smooth(CutsceneBuilder.EarthCityHalf + 20f, CutsceneBuilder.EarthCityHalf + 90f, r);
        }

        static float ForestK0(float x, float z)
        {
            if (forestPlan == null) return 0f;
            float best = 0f;
            foreach (var f in forestPlan)
            {
                float dx = x - f.x, dz = z - f.y;
                if (Mathf.Abs(dx) > f.z || Mathf.Abs(dz) > f.z) continue;
                float d = Mathf.Sqrt(dx * dx + dz * dz);
                float edge = f.z * (0.78f + 0.22f * Mathf.Sin(Mathf.Atan2(dz, dx) * 5f + f.x * 0.01f));
                best = Mathf.Max(best, Mathf.Clamp01(1.1f - d / edge));
            }
            return best;
        }

        static void PlantForests(Terrain t)
        {
            if (forestPlan == null || forestPlan.Count == 0) return;
            var td = t.terrainData;
            var prefabs = TreePrefabs();
            // the broadleaf trees are the owner's oak now (slot 0); the pines stay (slots 1..5)
            var oak = EarthAssets.Oak();
            var protos = new TreePrototype[6];
            protos[0] = new TreePrototype { prefab = oak };
            for (int i = 0; i < 5; i++) protos[1 + i] = new TreePrototype { prefab = prefabs[5 + i] };
            td.treePrototypes = protos;
            td.RefreshPrototypes();

            var trees = new List<TreeInstance>();
            const float spacing = 8.5f;
            float S = Size;
            if (P.earth)
            {
                // the forest carpet over the hills round the city (owner's photo); beyond ~2.6 km the dark forest floor
                // on the terrain stands in for the far trees
                const float sp = 7f, Far = 2600f;
                for (float x0 = -Far; x0 < Far; x0 += sp)
                    for (float z0 = -Far; z0 < Far; z0 += sp)
                    {
                        float x = x0 + Mathf.Lerp(0.1f, 0.9f, (float)rng.NextDouble()) * sp, z = z0 + Mathf.Lerp(0.1f, 0.9f, (float)rng.NextDouble()) * sp;
                        if (x * x + z * z > Far * Far || Mathf.Abs(x) > P.half - 160f || Mathf.Abs(z) > P.half - 160f) continue;
                        float u = x / S + 0.5f, v = z / S + 0.5f;
                        float gy = td.GetInterpolatedHeight(u, v) - BaseOff;
                        float k = EarthForest(x, z, gy);
                        if (k <= 0.01f || rng.NextDouble() > k * 1.05f) continue;
                        if (Polar(x, z) || td.GetSteepness(u, v) > 50f) continue;
                        bool pine = rng.NextDouble() < (k > 0.6f ? 0.93 : 0.7);         // broadleaf trees mostly at the forest edge
                        float sc = pine ? Mathf.Lerp(0.8f, 1.25f, (float)rng.NextDouble()) : Mathf.Lerp(0.85f, 1.35f, (float)rng.NextDouble());
                        trees.Add(new TreeInstance
                        {
                            position = new Vector3(u, 0f, v), prototypeIndex = pine ? 1 + rng.Next(5) : 0,
                            widthScale = sc, heightScale = sc * Mathf.Lerp(0.92f, 1.1f, (float)rng.NextDouble()),
                            rotation = (float)rng.NextDouble() * Mathf.PI * 2f, color = Color.white, lightmapColor = Color.white,
                        });
                    }
            }
            else foreach (var f in forestPlan)
            {
                int n = Mathf.CeilToInt(2f * f.z / spacing);
                for (int i = 0; i < n; i++)
                    for (int k = 0; k < n; k++)
                    {
                        float x = f.x - f.z + (i + Mathf.Lerp(0.15f, 0.85f, (float)rng.NextDouble())) * spacing;
                        float z = f.y - f.z + (k + Mathf.Lerp(0.15f, 0.85f, (float)rng.NextDouble())) * spacing;
                        float dx = x - f.x, dz = z - f.y, d = Mathf.Sqrt(dx * dx + dz * dz);
                        float edge = f.z * (0.78f + 0.22f * Mathf.Sin(Mathf.Atan2(dz, dx) * 5f + f.x * 0.01f));
                        if (d > edge || Mathf.Abs(x) > P.half - 160f || Mathf.Abs(z) > P.half - 160f) continue;
                        if (rng.NextDouble() > Mathf.Clamp01(1.15f - Mathf.Pow(d / edge, 3f))) continue;   // thinner at the edge
                        float u = x / S + 0.5f, v = z / S + 0.5f;
                        float gy = td.GetInterpolatedHeight(u, v) - BaseOff;
                        if (gy < P.seaLevel + 1.5f || Polar(x, z) || td.GetSteepness(u, v) > 32f) continue;
                        if (x * x + z * z < (P.id == "Earth" ? 540f * 540f : 160f * 160f) || NearCaveMouth(x, z, 40f)) continue;
                        bool pine = f.w > 0.5f;
                        if (rng.NextDouble() < 0.14) pine = !pine;
                        float sc = pine ? Mathf.Lerp(0.8f, 1.3f, (float)rng.NextDouble()) : Mathf.Lerp(0.85f, 1.45f, (float)rng.NextDouble());
                        trees.Add(new TreeInstance
                        {
                            position = new Vector3(u, 0f, v),
                            prototypeIndex = pine ? 1 + rng.Next(5) : 0,
                            widthScale = sc,
                            heightScale = sc * Mathf.Lerp(0.92f, 1.08f, (float)rng.NextDouble()),
                            rotation = (float)rng.NextDouble() * Mathf.PI * 2f,
                            color = Color.white,
                            lightmapColor = Color.white,
                        });
                    }
            }
            td.SetTreeInstances(trees.ToArray(), true);
            // tens of thousands of trees: drawn in chunks with GPU instancing (the terrain would weigh up each tree on its own)
            if (t.GetComponent<TreeField>() == null) t.gameObject.AddComponent<TreeField>();
            t.treeDistance = 1500f;
            t.treeBillboardDistance = 1500f;
            t.treeMaximumFullLODCount = 100000;
            t.drawTreesAndFoliage = true;
            EditorUtility.SetDirty(td);
            Mark("planted " + trees.Count + " trees in " + forestPlan.Count + " forests");
        }
    }
}
