using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Wanderer.EditorTools
{
    /// <summary>
    /// Things to collect (main.py SURF counts): scrap near the crash site on Kepler-Ash, fuel crystals on mountain
    /// summits, oxygen crystals and fruit scattered over the land, the Warp Coil on Umbra.
    /// </summary>
    public static partial class PlanetBuilder
    {
        // scrap, fuel, oxygen, food (the original's counts; oxygen and food x3)
        static int[] PickupCounts()
        {
            switch (P.id)
            {
                case "KeplerAsh": return new[] { 8, 1, 9, 9 };
                case "Verdis": return new[] { 2, 2, 0, 24 };
                case "Cinder": return new[] { 1, 3, 6, 3 };
                case "Glacia": return new[] { 1, 3, 12, 6 };
                case "Umbra": return new[] { 3, 2, 6, 3 };
                default: return new[] { 0, 4, 0, 24 };          // Earth
            }
        }

        static Material BeamMat(string name, Color c)
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
            m.SetFloat("_Surface", 1f); m.SetFloat("_Blend", 2f);
            m.SetFloat("_SrcBlend", (float)BlendMode.One); m.SetFloat("_DstBlend", (float)BlendMode.One);
            m.SetFloat("_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.EnableKeyword("_BLENDMODE_ADD");
            m.SetColor("_BaseColor", c);
            m.renderQueue = (int)RenderQueue.Transparent;
            return Save(m, Gen + "/" + name + ".mat");
        }

        static void PlacePickups(Terrain t)
        {
            var counts = PickupCounts();
            var parent = new GameObject("Pickups").transform;
            float HALF = P.half, KS = HALF / 240f;
            var crystal = Save(Lathe("PickCrystal", new[] { new Vector2(0f, -0.6f), new Vector2(0.4f, -0.1f), new Vector2(0.4f, 0.4f), new Vector2(0f, 1f) }, 6), Gen + "/PickCrystal.asset");
            var cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            var ball = Resources.GetBuiltinResource<Mesh>("Sphere.fbx");

            var look = new Dictionary<string, (Mesh mesh, Material mat, Vector3 scale, Color glow, bool beam)>
            {
                { "scrap", (cube, Lit("PickScrap", new Color(0.6f, 0.63f, 0.68f), 0.7f, null, null, new Color(0.15f, 0.18f, 0.22f)), new Vector3(0.8f, 0.45f, 0.6f), new Color(0.75f, 0.85f, 1f), true) },
                { "fuel",  (crystal, Lit("PickFuel", new Color(0.7f, 1f, 0.3f), 0.9f, null, null, new Color(1.2f, 1.6f, 0.25f)), new Vector3(0.7f, 1.1f, 0.7f), new Color(0.8f, 1f, 0.3f), true) },
                { "o2",    (crystal, Lit("PickO2", new Color(0.4f, 0.85f, 1f), 0.9f, null, null, new Color(0.3f, 1.1f, 1.8f)), new Vector3(0.55f, 0.8f, 0.55f), new Color(0.4f, 0.85f, 1f), false) },
                { "food",  (ball, Lit("PickFood", new Color(1f, 0.55f, 0.2f), 0.6f, null, null, new Color(1.1f, 0.4f, 0.1f)), new Vector3(0.6f, 0.6f, 0.6f), new Color(1f, 0.6f, 0.3f), false) },
                { "cache", (cube, Lit("PickCache", new Color(0.55f, 0.42f, 0.2f), 0.4f, null, null, new Color(0.5f, 0.3f, 0.05f)), new Vector3(1.1f, 0.7f, 0.8f), new Color(1f, 0.7f, 0.3f), true) },
                { "coil",  (crystal, Lit("PickCoil", new Color(0.9f, 0.3f, 1f), 0.9f, null, null, new Color(2f, 0.5f, 2.4f)), new Vector3(1.2f, 2.4f, 1.2f), new Color(0.9f, 0.4f, 1f), true) },
            };
            var beams = new Dictionary<string, Material>();

            System.Func<float, float, Vector3> Spot = (r0, r1) =>
            {
                for (int tries = 0; tries < 60; tries++)
                {
                    float a = (float)rng.NextDouble() * Mathf.PI * 2f, r = Mathf.Lerp(r0, r1, (float)rng.NextDouble());
                    float x = Mathf.Cos(a) * r, z = Mathf.Sin(a) * r;
                    if (Mathf.Abs(x) > HALF - 300f || Mathf.Abs(z) > HALF - 300f) continue;
                    float y = GroundY(t, x, z);
                    if (P.ocean && y < P.seaLevel + 1f) continue;
                    var u = new Vector2(x / Size + 0.5f, z / Size + 0.5f);
                    if (t.terrainData.GetSteepness(u.x, u.y) > 35f) continue;
                    return new Vector3(x, y, z);
                }
                return new Vector3(r0, GroundY(t, r0, 0f), 0f);
            };

            System.Action<string, Vector3, string> Make = (kind, at, id) =>
            {
                var L = look[kind];
                var go = new GameObject("Pickup " + kind);
                go.transform.SetParent(parent);
                go.transform.position = at + Vector3.up * (kind == "coil" ? 1.6f : 1f);
                var core = Part(go.transform, "Core", L.mesh, L.mat, Vector3.zero, Vector3.zero, L.scale);
                core.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
                var lg = new GameObject("Glow"); lg.transform.SetParent(go.transform, false);
                var l = lg.AddComponent<Light>(); l.type = LightType.Point; l.color = L.glow; l.range = 7f; l.intensity = 2.5f; l.shadows = LightShadows.None;
                if (L.beam)
                {
                    if (!beams.ContainsKey(kind)) beams[kind] = BeamMat("Beam_" + kind, L.glow * 0.35f);
                    var b = Part(go.transform, "Beam", Resources.GetBuiltinResource<Mesh>("Cylinder.fbx"), beams[kind], new Vector3(0f, 40f, 0f), Vector3.zero, new Vector3(0.35f, 40f, 0.35f));
                    b.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
                }
                var pk = go.AddComponent<Pickup>();
                pk.kind = kind; pk.id = P.id + ":" + id; pk.core = core.transform;
            };

            for (int i = 0; i < counts[0]; i++) Make("scrap", Spot(P.id == "KeplerAsh" ? 20f : 300f, P.id == "KeplerAsh" ? 90f : 150f * KS), "scrap:" + i);
            for (int i = 0; i < counts[1]; i++)
            {
                Vector3 at;
                if (i < peaks.Count && peaks[i].x * peaks[i].x + peaks[i].y * peaks[i].y < (HALF - 400f) * (HALF - 400f))
                {
                    // on a summit: the highest ground near the peak's centre
                    float bx = peaks[i].x, bz = peaks[i].y, by = GroundY(t, bx, bz);
                    for (int k = 0; k < 40; k++)
                    {
                        float x = peaks[i].x + ((float)rng.NextDouble() - 0.5f) * peaks[i].w, z = peaks[i].y + ((float)rng.NextDouble() - 0.5f) * peaks[i].w;
                        float y = GroundY(t, x, z);
                        if (y > by) { bx = x; bz = z; by = y; }
                    }
                    at = new Vector3(bx, by, bz);
                }
                else at = Spot(40f, 170f * KS);
                Make("fuel", at, "fuel:" + i);
            }
            for (int i = 0; i < counts[2]; i++) Make("o2", Spot(60f, 170f * KS), "o2:" + i);
            for (int i = 0; i < counts[3]; i++) Make("food", Spot(60f, 170f * KS), "food:" + i);
            // supply caches from old landers: salvage for the upgrades (the original's supply crates)
            int caches = P.id == "KeplerAsh" ? 4 : 6;
            for (int i = 0; i < caches; i++) Make("cache", Spot(120f, 200f * KS), "cache:" + i);
            if (P.id == "Umbra") Make("coil", new Vector3(76f, GroundY(t, 76f, 54f), 54f), "coil:0");
            Mark("pickups placed");
        }

        static ParticleSystem WreckSmoke(Transform ship)
        {
            var baseMat = AssetDatabase.LoadAssetAtPath<Material>("Packages/com.unity.render-pipelines.universal/Runtime/Materials/ParticlesUnlit.mat");
            if (baseMat == null) return null;
            var m = new Material(baseMat);
            m.SetColor("_BaseColor", new Color(0.2f, 0.19f, 0.18f, 0.5f));
            Save(m, Gen + "/Smoke.mat");
            var go = new GameObject("Wreck smoke");
            go.transform.SetParent(ship, false);
            go.transform.localPosition = new Vector3(0f, 6f, 0f);
            var ps = go.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(4f, 7f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 1.6f);
            main.startSize = new ParticleSystem.MinMaxCurve(1.5f, 3f);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = -0.04f;
            main.playOnAwake = false;
            var em = ps.emission; em.rateOverTime = 9f;
            var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = 1.5f;
            var sz = ps.sizeOverLifetime; sz.enabled = true; sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 3f));
            var cl = ps.colorOverLifetime; cl.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.8f, 0.15f), new GradientAlphaKey(0f, 1f) });
            cl.color = g;
            var vel = ps.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(0.6f, 1.2f); vel.y = new ParticleSystem.MinMaxCurve(0.6f, 1.2f); vel.z = new ParticleSystem.MinMaxCurve(0.2f, 0.5f);
            go.GetComponent<ParticleSystemRenderer>().sharedMaterial = m;
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            return ps;
        }
    }
}
