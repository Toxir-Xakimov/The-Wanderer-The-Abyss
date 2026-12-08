using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Wanderer.EditorTools
{
    /// <summary>
    /// Earth's city round the landing site (owner, round 9): the owner's own 2303 city model
    /// (futuristic_city_2303_3m_faces.glb, 1.3 km square, converted by Tools/city2303.py) - towers, plazas, avenues,
    /// elevated ways and its crowds. One block is cleared for the landing pad; that block sits at the origin, so the
    /// city runs from x = -550 to 750 and z = -650 to 650. While less than a century has passed on Earth it is the
    /// living city; a hundred years on the same city is a ruin - grimy, mossy, dark glass, the people gone, oaks
    /// growing out of the avenues and grass over everything. EarthEra shows one or the other.
    /// </summary>
    public static partial class CutsceneBuilder
    {
        public const float EarthCityHalf = 660f;      // half the city square (m)
        public const float EarthCityCx = 100f;        // its centre along x (the landing block is at the origin)

        static Material CityMat(string name, float ruin)
        {
            string path = Gen + "/" + name + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(Shader.Find("Wanderer/CityVertex")); AssetDatabase.CreateAsset(m, path); }
            m.shader = Shader.Find("Wanderer/CityVertex");
            m.SetFloat("_Ruin", ruin); m.SetFloat("_NightBoost", 1.3f);
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>A City2303 component on a new child of 'parent'.</summary>
        public static City2303 OwnerCity(Transform parent, string name, Vector3 localPos, bool ruin, bool colliders, bool people)
        {
            var g = new GameObject(name); g.transform.SetParent(parent, false); g.transform.localPosition = localPos;
            var c = g.AddComponent<City2303>();
            c.material = CityMat(ruin ? "City2303Ruin" : "City2303", ruin ? 1f : 0f);
            c.ruin = ruin; c.colliders = colliders; c.people = people && !ruin;
            return c;
        }

        public static void BuildEarthCity(Terrain t, FoliageField grass)
        {
            kitMats ??= new Dictionary<string, Material>();
            float y0 = t.SampleHeight(Vector3.zero) + t.transform.position.y;
            var root = new GameObject("City").transform; root.position = new Vector3(0f, y0 + 0.04f, 0f);   // just above the flat ground
            var intact = new GameObject("Living city").transform; intact.SetParent(root, false);
            var ruin = new GameObject("Ruined city").transform; ruin.SetParent(root, false);
            var era = root.gameObject.AddComponent<EarthEra>();
            era.intact = intact.gameObject; era.ruined = ruin.gameObject; era.grass = grass; era.cityHalf = EarthCityHalf; era.cityCx = EarthCityCx;
            var rr = new System.Random(2303);
            float R01() => (float)rr.NextDouble();
            Vector3 W(float x, float y, float z) => root.position + new Vector3(x, y, z);

            // ================================================================ the living city
            OwnerCity(intact, "City 2303", Vector3.zero, false, true, true);
            // the landing pad on the cleared block: a ring of lights round a marked circle
            var padMat = Lit("EarthPadConcrete", new Color(0.55f, 0.56f, 0.58f), 0.25f, AssetDatabase.LoadAssetAtPath<Texture2D>(Tex + "/ground_stone.jpg"), 30f);
            var padLine = Glow("EarthPadLine", new Color(0.2f, 0.65f, 1f), 2.4f);
            Disc(intact, "Landing pad", W(0f, 0.02f, 0f), 30f, 0.04f, padMat);
            Disc(intact, "Pad ring", W(0f, 0.045f, 0f), 30.6f, 0.01f, padLine);
            Disc(intact, "Pad inside", W(0f, 0.05f, 0f), 29.6f, 0.012f, padMat);
            for (int i = 0; i < 12; i++)
            {
                float a = i * Mathf.PI / 6f;
                var g = Disc(intact, "Pad light", W(Mathf.Cos(a) * 31.5f, 0.06f, Mathf.Sin(a) * 31.5f), 0.7f, 0.08f, padLine);
                if (i % 3 == 0)
                {
                    var lg = new GameObject("Pad lamp"); lg.transform.SetParent(g.transform, true); lg.transform.position = W(Mathf.Cos(a) * 31.5f, 1.2f, Mathf.Sin(a) * 31.5f);
                    var li = lg.AddComponent<Light>(); li.type = LightType.Point; li.range = 16f; li.intensity = 6f; li.color = new Color(0.55f, 0.8f, 1f); li.shadows = LightShadows.None;
                }
            }

            // round 10 (owner: "just blocks, no atmosphere"): the streets near the landing pad get pavements' worth of
            // street life - lamps every 35 m (alternate sides) and street trees between them, static-batched for speed
            var streets = new GameObject("Street lamps and trees").transform; streets.SetParent(intact, false);
            int lamps = 0, trees = 0;
            for (int road = -350; road <= 350; road += 100)
                for (int dirn = 0; dirn < 2; dirn++)
                    for (float a = -345f; a <= 345f; a += 17.5f)
                    {
                        float m = Mathf.Repeat(a - 50f, 100f);
                        if (m < 16f || m > 84f) continue;                                         // keep the crossings clear
                        int k = Mathf.RoundToInt((a + 345f) / 17.5f);
                        float side = (k / 2) % 2 == 0 ? 1f : -1f;
                        bool lamp = k % 2 == 0;
                        float off = side * (lamp ? 11.2f : 10.6f);
                        float x = dirn == 0 ? road + off : a, z = dirn == 0 ? a : road + off;          // roads run at 50 mod 100
                        if (x * x + z * z < 50f * 50f) continue;                                   // not on the pad
                        var g = lamp ? Kit(CityKit + "/StreetLamp.fbx", streets, W(x, 0f, z), Quaternion.LookRotation(dirn == 0 ? Vector3.right * -side : Vector3.forward * -side))
                                     : Kit(CityKit + "/Tree.fbx", streets, W(x, 0f, z), Quaternion.Euler(0f, R01() * 360f, 0f), Vector3.one * Mathf.Lerp(0.85f, 1.2f, R01()));
                        foreach (var tr in g.GetComponentsInChildren<Transform>()) GameObjectUtility.SetStaticEditorFlags(tr.gameObject, StaticEditorFlags.BatchingStatic);
                        if (lamp) lamps++; else trees++;
                    }
            Debug.Log("[Wanderer] Earth city streets: " + lamps + " lamps, " + trees + " trees");

            // ================================================================ a hundred years later
            OwnerCity(ruin, "City 2303 (ruin)", Vector3.zero, true, true, false);
            Disc(ruin, "Old landing pad", W(0f, 0.02f, 0f), 30f, 0.04f, Lit("EarthRuinPad", new Color(0.36f, 0.37f, 0.33f), 0.05f));
            // the trees took the avenues back: oaks along the roads (the roads run every 100 m, x and z = 50 mod 100)
            var oak = EarthAssets.Oak();
            int n = 0;
            for (int i = 0; i < 3000 && n < 260; i++)
            {
                bool alongZ = R01() < 0.5f;
                float lane = 50f + 100f * Mathf.Floor(R01() * 13f) - (alongZ ? 600f : 700f);       // a road line
                float along = Mathf.Lerp(-640f, 640f, R01());
                float off = (R01() - 0.5f) * 18f;
                float x = alongZ ? lane + off + EarthCityCx : along + EarthCityCx, z = alongZ ? along : lane + 100f + off;
                if (x < -545f || x > 745f || Mathf.Abs(z) > 645f) continue;
                if (x * x + z * z < 48f * 48f) continue;                                              // not on the ship
                var g = (GameObject)PrefabUtility.InstantiatePrefab(oak); g.transform.SetParent(ruin, false);
                g.transform.position = W(x, -0.2f, z); g.transform.rotation = Quaternion.Euler(0f, R01() * 360f, 0f);
                g.transform.localScale = Vector3.one * Mathf.Lerp(0.6f, 1.3f, R01());
                n++;
            }
            ruin.gameObject.SetActive(false);                                        // EarthEra switches to it a century on
            Debug.Log("[Wanderer] Earth city: the owner's 2303 city, " + n + " oaks in the ruin");
        }

        static GameObject Disc(Transform parent, string name, Vector3 pos, float radius, float thick, Material m)
        {
            var d = GameObject.CreatePrimitive(PrimitiveType.Cylinder); d.name = name; Object.DestroyImmediate(d.GetComponent<Collider>());
            d.transform.SetParent(parent, true); d.transform.position = pos + Vector3.up * thick * 0.5f; d.transform.localScale = new Vector3(radius * 2f, thick * 0.5f, radius * 2f);
            var r = d.GetComponent<MeshRenderer>(); r.sharedMaterial = m; r.shadowCastingMode = ShadowCastingMode.Off;
            return d;
        }
    }
}
