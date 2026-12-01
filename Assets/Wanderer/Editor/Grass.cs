using UnityEditor;
using UnityEngine;

namespace Wanderer.EditorTools
{
    /// <summary>Tall waving grass over the green ground of Earth and Verdis (terrain detail layers).</summary>
    public static partial class PlanetBuilder
    {
        static bool HasGrass => P.id == "Earth" || P.id == "Verdis";

        static void PlantGrass(Terrain t)
        {
            if (!HasGrass) return;
            var td = t.terrainData;
            var tall = AssetDatabase.LoadAssetAtPath<Texture2D>(Tex + "/grass_tall.png");
            var shortG = AssetDatabase.LoadAssetAtPath<Texture2D>(Tex + "/grass_short.png");
            Color healthy = P.earth ? new Color(0.42f, 0.62f, 0.26f) : new Color(0.38f, 0.66f, 0.32f);
            Color dry = P.earth ? new Color(0.68f, 0.66f, 0.36f) : new Color(0.52f, 0.66f, 0.3f);
            td.detailPrototypes = new[]
            {
                new DetailPrototype
                {
                    prototypeTexture = tall, renderMode = DetailRenderMode.Grass,
                    minWidth = 1.6f, maxWidth = 2.6f, minHeight = 1.1f, maxHeight = 1.9f,       // waist-high grass
                    noiseSpread = 0.35f, healthyColor = healthy, dryColor = dry, useInstancing = false,
                },
                new DetailPrototype
                {
                    prototypeTexture = shortG, renderMode = DetailRenderMode.Grass,
                    minWidth = 1.4f, maxWidth = 2.2f, minHeight = 0.6f, maxHeight = 1.1f,
                    noiseSpread = 0.5f, healthyColor = healthy * 1.08f, dryColor = dry, useInstancing = false,
                },
            };
            td.wavingGrassTint = Color.white;
            td.wavingGrassStrength = 0.35f;
            td.wavingGrassSpeed = 0.45f;
            td.wavingGrassAmount = 0.4f;

            const int DR = 4096;
            td.SetDetailResolution(DR, 32);
            td.SetDetailScatterMode(DetailScatterMode.InstanceCountMode);

            // where it grows: the green ground layer, flat enough, dry land, thinner under the forest canopy
            int AR = td.alphamapResolution;
            var a = td.GetAlphamaps(0, 0, AR, AR);
            var layerTall = new int[DR, DR];
            var layerShort = new int[DR, DR];
            float S = Size;
            float cellM = S / DR;
            float perCell = Mathf.Clamp(cellM * cellM * 4.5f, 8f, 36f);                  // about 4.5 tufts per m²
            for (int iz = 0; iz < DR; iz++)
            {
                if (iz % 256 == 0) EditorUtility.DisplayProgressBar("Wanderer", "Grass", 0.77f + 0.02f * iz / DR);
                float v = (iz + 0.5f) / DR;
                int az = Mathf.Min(AR - 1, (int)(v * AR));
                float z = (v - 0.5f) * S;
                for (int ix = 0; ix < DR; ix++)
                {
                    float u = (ix + 0.5f) / DR;
                    int ax = Mathf.Min(AR - 1, (int)(u * AR));
                    float green = a[az, ax, 0];
                    if (green < 0.35f) continue;
                    float x = (u - 0.5f) * S;
                    if (x * x + z * z < 26f * 26f) continue;                                  // the landing pad stays clear
                    float meadow = 0.55f + 0.45f * Fbm(x * 0.004f + 13f, z * 0.004f, 3);     // tall meadows and shorter patches
                    float k = Smooth(0.35f, 0.75f, green) * (1f - ForestK(x, z) * 0.7f);
                    float n = perCell * k * Mathf.Lerp(0.55f, 1f, Mathf.Clamp01(meadow * 1.4f));
                    int count = Mathf.FloorToInt(n + (float)rng.NextDouble());
                    if (count <= 0) continue;
                    float tallShare = Smooth(0.35f, 0.8f, meadow);
                    int c1 = Mathf.RoundToInt(count * tallShare);
                    layerTall[iz, ix] = c1;
                    layerShort[iz, ix] = count - c1;
                }
            }
            td.SetDetailLayer(0, 0, 0, layerTall);
            td.SetDetailLayer(0, 0, 1, layerShort);
            t.detailObjectDistance = 160f;
            t.detailObjectDensity = 1f;
            t.drawTreesAndFoliage = true;
            EditorUtility.SetDirty(td);
            Mark("grass planted");
        }
    }
}
