using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Wanderer.EditorTools
{
    /// <summary>
    /// The ground's small detail (terrain detail layers): tall waving grass on Earth and Verdis, and on every world
    /// pebbles, stones and flat slabs - thick on gravel and scree below cliffs, thinner on open ground.
    /// </summary>
    public static partial class PlanetBuilder
    {
        static bool HasGrass => P.id == "Earth" || P.id == "Verdis";

        /// <summary>A small rock as a detail prefab (low-poly mesh, instanced material).</summary>
        static GameObject PebblePrefab(int i, Material mat)
        {
            EnsureRocks();
            var go = new GameObject("Pebble" + i);
            go.AddComponent<MeshFilter>().sharedMesh = rockHulls[i % rockHulls.Length];
            var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, Gen + "/Pebble" + i + ".prefab");
            Object.DestroyImmediate(go);
            return prefab;
        }

        static void PlantGrass(Terrain t)
        {
            var td = t.terrainData;
            var protos = new List<DetailPrototype>();
            bool earth3D = P.id == "Earth";             // Earth: real 3D grass clumps and wild plants instead of flat cards
            if (HasGrass && !earth3D)
            {
                var tall = AssetDatabase.LoadAssetAtPath<Texture2D>(Tex + "/grass_tall.png");
                var shortG = AssetDatabase.LoadAssetAtPath<Texture2D>(Tex + "/grass_short.png");
                Color healthy = P.id == "Earth" ? new Color(0.42f, 0.62f, 0.26f) : new Color(0.38f, 0.66f, 0.32f);
                Color dry = P.id == "Earth" ? new Color(0.68f, 0.66f, 0.36f) : new Color(0.52f, 0.66f, 0.3f);
                protos.Add(new DetailPrototype
                {
                    prototypeTexture = tall, renderMode = DetailRenderMode.Grass,
                    minWidth = 1.6f, maxWidth = 2.6f, minHeight = 1.1f, maxHeight = 1.9f,
                    noiseSpread = 0.35f, healthyColor = healthy, dryColor = dry, useInstancing = false,
                });
                protos.Add(new DetailPrototype
                {
                    prototypeTexture = shortG, renderMode = DetailRenderMode.Grass,
                    minWidth = 1.4f, maxWidth = 2.2f, minHeight = 0.6f, maxHeight = 1.1f,
                    noiseSpread = 0.5f, healthyColor = healthy * 1.08f, dryColor = dry, useInstancing = false,
                });
            }
            // pebbles and stones are drawn at runtime around the player (PebbleField, GPU instanced)
            EnsureRocks();
            var pm = new Material(rockMat) { name = "Pebbles", enableInstancing = true };
            pm.SetColor("_BaseColor", Color.Lerp(P.rockColor * 0.7f, new Color(0.36f, 0.35f, 0.34f), 0.35f));
            pm.SetTextureScale("_BaseMap", Vector2.one);
            pm = Save(pm, Gen + "/Pebbles.mat");
            var pf = new GameObject("Pebbles").AddComponent<PebbleField>();
            // pebbles are thumb-sized and there are thousands of them: the low-poly versions of the rock shapes look
            // the same at that size (hull 108 triangles for pebbles, LOD 192 for stones and slabs, instead of 1200)
            pf.meshes = new[] { rockHulls[0], rockLods[1], rockLods[2] };
            pf.material = pm; pf.seed = P.seed;
            pf.density = P.id == "Earth" || P.id == "Verdis" ? 0.6f : 1f;
            pf.grassLayerCut = HasGrass ? 1f : 0f;
            pf.seaLevel = P.ocean ? P.seaLevel + 0.2f : -9999f;
            if (earth3D)
            {
                var ff = new GameObject("Grass and plants").AddComponent<FoliageField>();
                ff.kinds = EarthAssets.FoliageKinds(); ff.layer = 0; ff.minLayer = 0.3f; ff.nearDist = 7f; ff.midDist = 18f; ff.seed = P.seed;
                ff.seaLevel = P.ocean ? P.seaLevel + 0.4f : -9999f; ff.padRadius = 0f; ff.maxSteep = 42f;
                pf.density = 0.35f; pf.padRadius = 430f;          // no pebbles on the city pavement
            }
            td.detailPrototypes = protos.ToArray();
            td.wavingGrassTint = Color.white;
            td.wavingGrassStrength = 0.6f;
            td.wavingGrassSpeed = 0.7f;
            td.wavingGrassAmount = 0.65f;

            int DR = HasGrass && !earth3D ? 4096 : 64;
            td.SetDetailResolution(DR, 32);
            td.SetDetailScatterMode(DetailScatterMode.InstanceCountMode);

            int AR = td.alphamapResolution;
            var a = td.GetAlphamaps(0, 0, AR, AR);
            var layers = new int[protos.Count][,];
            for (int i = 0; i < layers.Length; i++) layers[i] = new int[DR, DR];
            float S = Size;
            float cellM = S / DR, area = cellM * cellM;
            // the grass cards are ~2 m wide, so at 4.5 per m² every pixel of a meadow was drawn ~9 times over; 3.8 per m²
            // still covers the ground completely and saves a sixth of that work (the random sequence is unchanged,
            // so the meadows keep their shapes)
            float grassPerCell = Mathf.Clamp(area * 3.8f, 8f, 36f);
            float sea = P.ocean ? P.seaLevel + 0.3f : -9999f;
            for (int iz = 0; iz < DR; iz++)
            {
                if (iz % 256 == 0) EditorUtility.DisplayProgressBar("Wanderer", "Grass and pebbles", 0.77f + 0.02f * iz / DR);
                float v = (iz + 0.5f) / DR;
                int az = Mathf.Min(AR - 1, (int)(v * AR));
                float z = (v - 0.5f) * S;
                for (int ix = 0; ix < DR; ix++)
                {
                    float u = (ix + 0.5f) / DR;
                    int ax = Mathf.Min(AR - 1, (int)(u * AR));
                    float x = (u - 0.5f) * S;
                    if (x * x + z * z < 26f * 26f) continue;                                  // the landing pad stays clear
                    float ground = a[az, ax, 0], patch = a[az, ax, 1], cliff = a[az, ax, 2], gravel = a[az, ax, 3];
                    if (sea > -9000f && td.GetInterpolatedHeight(u, v) + t.transform.position.y < sea) continue;

                    float grassK = 0f;
                    if (HasGrass && !earth3D && ground >= 0.35f)
                    {
                        float meadow = 0.55f + 0.45f * Fbm(x * 0.004f + 13f, z * 0.004f, 3);
                        grassK = Smooth(0.35f, 0.75f, ground) * (1f - ForestK(x, z) * 0.7f);
                        float n = grassPerCell * grassK * Mathf.Lerp(0.55f, 1f, Mathf.Clamp01(meadow * 1.4f));
                        int count = Mathf.FloorToInt(n + (float)rng.NextDouble());
                        if (count > 0)
                        {
                            float tallShare = Smooth(0.35f, 0.8f, meadow);
                            int c1 = Mathf.RoundToInt(count * tallShare);
                            layers[0][iz, ix] = c1; layers[1][iz, ix] = count - c1;
                        }
                    }
                }
            }
            for (int i = 0; i < layers.Length; i++) td.SetDetailLayer(0, 0, i, layers[i]);
            t.detailObjectDistance = HasGrass ? 160f : 140f;
            t.detailObjectDensity = 1f;
            t.drawTreesAndFoliage = true;
            EditorUtility.SetDirty(td);
            Mark("grass and pebbles planted");
        }
    }
}
