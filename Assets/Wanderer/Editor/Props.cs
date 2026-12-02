using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Wanderer.EditorTools
{
    /// <summary>
    /// Real things to pick up instead of floating icons: twisted hull scrap, oxygen canisters in a rack, a fuel
    /// crystal cluster growing out of rock, a ration crate, an old lander wreck with its supply case, the Warp Coil.
    /// Each model sits on the ground at its origin.
    /// </summary>
    public static partial class PlanetBuilder
    {
        static Material pmMetal, pmScorch, pmWhite, pmBlue, pmOrange, pmFuel, pmCrate, pmDark, pmCoil, pmCoilGlow, pmGlowSmall;
        static Mesh pmCrystal, pmTorus, pmCapsule;

        static void PropMaterials()
        {
            var panel = AssetDatabase.LoadAssetAtPath<Texture2D>(Tex + "/int_panel.png");
            pmMetal = Lit("PropMetal", new Color(0.62f, 0.64f, 0.67f), 0.55f, panel, Vector2.one); pmMetal.SetFloat("_Metallic", 0.85f);
            pmScorch = Lit("PropScorch", new Color(0.16f, 0.14f, 0.13f), 0.25f); pmScorch.SetFloat("_Metallic", 0.6f);
            pmWhite = Lit("PropWhite", new Color(0.88f, 0.89f, 0.9f), 0.6f);
            pmBlue = Lit("PropBlue", new Color(0.12f, 0.35f, 0.7f), 0.55f);
            pmOrange = Lit("PropOrange", new Color(0.85f, 0.42f, 0.1f), 0.45f);
            pmFuel = Lit("PropFuelCrystal", new Color(0.45f, 0.85f, 0.25f), 0.92f, null, null, new Color(0.25f, 0.6f, 0.08f));
            pmCrate = Lit("PropCrate", new Color(0.5f, 0.52f, 0.36f), 0.35f, panel, Vector2.one);
            pmDark = Lit("PropDark", new Color(0.08f, 0.085f, 0.09f), 0.5f);
            pmCoil = Lit("PropCoil", new Color(0.55f, 0.5f, 0.6f), 0.8f); pmCoil.SetFloat("_Metallic", 0.95f);
            pmCoilGlow = Lit("PropCoilGlow", Color.black, 0.8f, null, null, new Color(1.8f, 0.5f, 2.4f));
            pmGlowSmall = Lit("PropIndicator", Color.black, 0.5f, null, null, new Color(0.3f, 1.6f, 0.6f));
            pmCrystal = Save(Lathe("PropCrystal", new[] { new Vector2(0f, 0f), new Vector2(0.5f, 0.02f), new Vector2(0.5f, 0.75f), new Vector2(0f, 1f) }, 6), Gen + "/PropCrystal.asset");
            pmTorus = Save(Torus(1f, 0.09f, 48, 10), Gen + "/PropTorus.asset");
            pmCapsule = Save(Lathe("Capsule", new[] { new Vector2(0f, 1.5f), new Vector2(0.55f, 1.35f), new Vector2(0.95f, 0.6f), new Vector2(1.05f, 0f), new Vector2(0f, -0.05f) }, 20), Gen + "/PropCapsule.asset");
        }

        static Mesh Torus(float R, float r, int seg, int side)
        {
            var v = new List<Vector3>(); var t = new List<int>();
            for (int i = 0; i <= seg; i++)
            {
                float a = i / (float)seg * Mathf.PI * 2f; Vector3 c = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                for (int j = 0; j <= side; j++)
                {
                    float b = j / (float)side * Mathf.PI * 2f;
                    v.Add(c * (R + Mathf.Cos(b) * r) + Vector3.up * Mathf.Sin(b) * r);
                }
            }
            int W = side + 1;
            for (int i = 0; i < seg; i++)
                for (int j = 0; j < side; j++)
                {
                    int q = i * W + j;
                    t.AddRange(new[] { q, q + 1, q + W, q + 1, q + W + 1, q + W });
                }
            var m = new Mesh { name = "Torus" };
            m.SetVertices(v); m.SetTriangles(t, 0); m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }

        static GameObject PP(Transform parent, string name, Mesh mesh, Material mat, Vector3 pos, Vector3 rot, Vector3 scale)
        {
            var go = Part(parent, name, mesh, mat, pos, rot, scale);
            go.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.On;
            return go;
        }

        /// <summary>Builds the model for a pickup kind under 'root' (origin on the ground).</summary>
        static void PropModel(string kind, Transform root, System.Random r)
        {
            if (pmMetal == null || !AssetDatabase.GetAssetPath(pmMetal).StartsWith(Gen)) PropMaterials();
            float R() => (float)r.NextDouble();
            var cyl = CylMesh; var cube = Cube; var ball = Ball;
            switch (kind)
            {
                case "scrap":
                    // torn hull plates, a bent strut and a burnt pipe, half buried
                    for (int i = 0; i < 4; i++)
                        PP(root, "Hull plate", cube, i % 2 == 0 ? pmMetal : pmScorch, new Vector3((R() - 0.5f) * 1.2f, 0.12f + i * 0.05f, (R() - 0.5f) * 1.0f),
                           new Vector3(R() * 40f - 20f, R() * 360f, R() * 50f - 25f), new Vector3(0.9f + R() * 0.5f, 0.04f, 0.6f + R() * 0.4f));
                    PP(root, "Strut", cube, pmMetal, new Vector3(0.2f, 0.25f, 0.1f), new Vector3(0f, R() * 360f, 62f), new Vector3(0.08f, 1.1f, 0.12f));
                    PP(root, "Pipe", cyl, pmScorch, new Vector3(-0.35f, 0.12f, 0.3f), new Vector3(90f, R() * 360f, 0f), new Vector3(0.14f, 0.5f, 0.14f));
                    PP(root, "Panel light", cube, pmGlowSmall, new Vector3(0.1f, 0.2f, -0.2f), new Vector3(0f, 30f, 0f), new Vector3(0.06f, 0.03f, 0.03f));
                    break;
                case "o2":
                    // two oxygen canisters strapped in a small frame
                    PP(root, "Frame base", cube, pmDark, new Vector3(0f, 0.05f, 0f), Vector3.zero, new Vector3(0.9f, 0.1f, 0.5f));
                    foreach (float x in new[] { -0.22f, 0.22f })
                    {
                        PP(root, "Canister", cyl, pmWhite, new Vector3(x, 0.55f, 0f), Vector3.zero, new Vector3(0.36f, 0.42f, 0.36f));
                        PP(root, "Canister top", ball, pmWhite, new Vector3(x, 0.97f, 0f), Vector3.zero, new Vector3(0.36f, 0.2f, 0.36f));
                        PP(root, "Canister band", cyl, pmBlue, new Vector3(x, 0.7f, 0f), Vector3.zero, new Vector3(0.37f, 0.07f, 0.37f));
                        PP(root, "Valve", cyl, pmMetal, new Vector3(x, 1.1f, 0f), Vector3.zero, new Vector3(0.08f, 0.06f, 0.08f));
                        PP(root, "Valve wheel", pmTorus, pmMetal, new Vector3(x, 1.16f, 0f), Vector3.zero, Vector3.one * 0.07f);
                    }
                    PP(root, "Strap", cube, pmDark, new Vector3(0f, 0.55f, 0f), Vector3.zero, new Vector3(0.84f, 0.06f, 0.4f));
                    PP(root, "Gauge", cube, pmGlowSmall, new Vector3(0f, 0.75f, 0.19f), Vector3.zero, new Vector3(0.08f, 0.05f, 0.01f));
                    break;
                case "fuel":
                    // a cluster of green crystals growing out of a rock
                    EnsureRocks();
                    var rock = PP(root, "Rock", rockMeshes[r.Next(rockMeshes.Length)], rockMat, new Vector3(0f, 0.1f, 0f), new Vector3(0f, R() * 360f, 0f), new Vector3(1.4f, 0.6f, 1.2f));
                    for (int i = 0; i < 7; i++)
                    {
                        float a = R() * 360f, lean = 10f + R() * 30f, h = 0.5f + R() * 0.9f;
                        PP(root, "Crystal", pmCrystal, pmFuel, new Vector3((R() - 0.5f) * 0.5f, 0.2f, (R() - 0.5f) * 0.5f), new Vector3(lean, a, 0f), new Vector3(0.18f + R() * 0.12f, h, 0.18f + R() * 0.12f));
                    }
                    break;
                case "food":
                    // a ration crate with a stencil band and a lid knocked aside
                    PP(root, "Crate", cube, pmCrate, new Vector3(0f, 0.25f, 0f), new Vector3(0f, R() * 360f, 0f), new Vector3(0.7f, 0.5f, 0.5f));
                    var lid = PP(root, "Lid", cube, pmCrate, new Vector3(0.45f, 0.04f, 0.2f), new Vector3(4f, R() * 360f, 0f), new Vector3(0.72f, 0.05f, 0.52f));
                    foreach (Transform t in root) if (t.name == "Crate") PP(t, "Band", cube, pmOrange, Vector3.zero, Vector3.zero, new Vector3(1.01f, 0.18f, 1.01f));
                    for (int i = 0; i < 3; i++)
                        PP(root, "Ration pack", cube, i == 1 ? pmOrange : pmWhite, new Vector3(-0.15f + i * 0.14f, 0.53f, (R() - 0.5f) * 0.2f), new Vector3(0f, R() * 60f, 0f), new Vector3(0.12f, 0.05f, 0.2f));
                    break;
                case "cache":
                    // an old lander, tipped over on its legs, with its supply case beside it
                    var lander = new GameObject("Old lander").transform;
                    lander.SetParent(root, false);
                    lander.localPosition = new Vector3(0f, 0.6f, 0f); lander.localRotation = Quaternion.Euler(18f, R() * 360f, 8f);
                    PP(lander, "Capsule", pmCapsule, pmScorch, Vector3.zero, Vector3.zero, Vector3.one);
                    PP(lander, "Heat band", cyl, pmMetal, new Vector3(0f, 0.15f, 0f), Vector3.zero, new Vector3(2.12f, 0.08f, 2.12f));
                    for (int i = 0; i < 3; i++)
                    {
                        float a = i * 120f;
                        var leg = PP(lander, "Leg", cyl, pmMetal, Quaternion.Euler(0f, a, 0f) * new Vector3(0.95f, -0.25f, 0f), new Vector3(0f, a, 30f), new Vector3(0.08f, 0.55f, 0.08f));
                        PP(lander, "Pad", cyl, pmMetal, Quaternion.Euler(0f, a, 0f) * new Vector3(1.25f, -0.72f, 0f), Vector3.zero, new Vector3(0.35f, 0.03f, 0.35f));
                    }
                    PP(lander, "Window", ball, pmDark, new Vector3(0f, 0.9f, 0.7f), Vector3.zero, new Vector3(0.35f, 0.3f, 0.12f));
                    PP(root, "Supply case", cube, pmOrange, new Vector3(1.6f, 0.28f, 0.4f), new Vector3(0f, R() * 360f, 0f), new Vector3(0.9f, 0.55f, 0.6f));
                    PP(root, "Case latch", cube, pmMetal, new Vector3(1.6f, 0.57f, 0.4f), Vector3.zero, new Vector3(0.2f, 0.04f, 0.62f));
                    PP(root, "Beacon", cube, pmGlowSmall, new Vector3(0f, 2.15f, 0f), Vector3.zero, Vector3.one * 0.08f);
                    break;
                case "coil":
                    // the Warp Coil: three rings around a glowing core on a pedestal
                    PP(root, "Pedestal", cyl, pmDark, new Vector3(0f, 0.3f, 0f), Vector3.zero, new Vector3(1.2f, 0.3f, 1.2f));
                    PP(root, "Core", ball, pmCoilGlow, new Vector3(0f, 1.6f, 0f), Vector3.zero, Vector3.one * 0.55f);
                    for (int i = 0; i < 3; i++)
                        PP(root, "Ring", pmTorus, pmCoil, new Vector3(0f, 1.6f, 0f), new Vector3(i * 60f, i * 40f, 0f), Vector3.one * (0.75f + i * 0.12f));
                    PP(root, "Spine", cyl, pmCoil, new Vector3(0f, 1.0f, 0f), Vector3.zero, new Vector3(0.12f, 0.45f, 0.12f));
                    break;
            }
        }
    }
}
