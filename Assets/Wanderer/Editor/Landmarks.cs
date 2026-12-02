using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Wanderer.EditorTools
{
    /// <summary>
    /// Things worth walking to: natural arches, giant crystal fields, a meteorite still glowing in its crater,
    /// geyser fields, rocks floating over Umbra, standing stones, crashed probes - and scratched stones with
    /// something silly written on them, hidden in caves, on summits and at the far corners of each map.
    /// </summary>
    public static partial class PlanetBuilder
    {
        static readonly string[] Quotes =
        {
            "You found a rock. It is, admittedly, a very good rock.",
            "Houston, we have a... wait, wrong planet.",
            "May the fuel be with you.",
            "Don't panic. And always pack a towel.",
            "This is not the rock you're looking for.",
            "Day 438: still no Wi-Fi.",
            "I'll be back.  - the last astronaut (he was not back)",
            "Live long and pack snacks.",
            "The cake was never real. The rocks are.",
            "Plot twist: you were the alien all along.",
            "One small step for man. One giant detour for you.",
            "To infinity and... actually, this is far enough.",
            "If you can read this, you climbed too far. Respect.",
            "Space is big. Really big. You won't believe how big.",
            "Here lies the last guy who ignored his oxygen gauge.",
            "E.T. phoned home. Nobody answered.",
            "I came, I saw, I ran out of fuel.",
            "Achievement unlocked: Professional Rock Enjoyer.",
            "Gravity: still undefeated.",
            "In space no one can hear you hum. Hum anyway.",
            "Keep calm and recalibrate the thrusters.",
            "We were promised flying cars. I got a flying rock.",
            "Warning: planet may contain planet.",
            "Turn back now. Just kidding. Keep going.",
            "The real treasure was the craters we fell into along the way.",
            "Mom, if you're reading this, I'm fine. Mostly.",
            "Hello from the other side (of the planet).",
            "Nobody expects a message here. That's the point.",
        };

        static Material lmGlyph, lmCrystal, lmMeteor, lmStone, lmGeyser;
        static List<Vector3> lmTaken = new List<Vector3>();
        static Transform lmRoot;

        static float RU(float a, float b) => Mathf.Lerp(a, b, (float)rng.NextDouble());

        /// <summary>A free, fairly flat dry spot between r0 and r1 from the pad, away from other landmarks.</summary>
        static bool LmSpot(Terrain t, float r0, float r1, float maxSteep, out Vector3 at)
        {
            float HALF = P.half;
            for (int k = 0; k < 120; k++)
            {
                float a = RU(0f, Mathf.PI * 2f), r = RU(r0, r1);
                float x = Mathf.Cos(a) * r, z = Mathf.Sin(a) * r;
                if (Mathf.Abs(x) > HALF - 120f || Mathf.Abs(z) > HALF - 120f) continue;
                float y = GroundY(t, x, z);
                if (P.ocean && y < P.seaLevel + 1.5f) continue;
                if (t.terrainData.GetSteepness(x / Size + 0.5f, z / Size + 0.5f) > maxSteep) continue;
                var p = new Vector3(x, y, z);
                bool clash = false;
                foreach (var q in lmTaken) if ((q - p).sqrMagnitude < 90f * 90f) { clash = true; break; }
                if (clash) continue;
                lmTaken.Add(p); at = p; return true;
            }
            at = Vector3.zero; return false;
        }

        static GameObject Rock(Transform parent, Vector3 pos, Vector3 rot, Vector3 scale, bool collide = true)
        {
            int i = rng.Next(rockMeshes.Length);
            var go = Part(parent, "Rock", rockMeshes[i], rockMat, pos, rot, scale);
            go.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.On;
            if (collide) { var mc = go.AddComponent<MeshCollider>(); mc.sharedMesh = rockHulls[i]; mc.convex = true; }
            go.isStatic = true;
            return go;
        }

        static Transform Group(string name, Vector3 at)
        {
            var g = new GameObject(name).transform; g.SetParent(lmRoot, false); g.position = at;
            g.rotation = Quaternion.Euler(0f, RU(0f, 360f), 0f);
            return g;
        }

        static void LmLight(Transform parent, Vector3 local, Color c, float range, float intensity)
        {
            var lg = new GameObject("Glow"); lg.transform.SetParent(parent, false); lg.transform.localPosition = local;
            var l = lg.AddComponent<Light>(); l.type = LightType.Point; l.color = c; l.range = range; l.intensity = intensity; l.shadows = LightShadows.None;
        }

        // ------------------------------------------------------------------ the scratched stones
        static int quoteNext;
        static Transform lastNote;
        static readonly HashSet<string> lmSites = new HashSet<string>();

        /// <summary>Marks the first landmark of a kind as a place a mission can send you.</summary>
        static void Site(Transform at, string id, float radius)
        {
            if (at == null || !lmSites.Add(id)) return;
            var s = at.gameObject.AddComponent<MissionSite>(); s.id = id; s.radius = radius;
        }

        static void Note(Vector3 at, float yaw, Transform parent = null)
        {
            var go = new GameObject("Scratched stone");
            go.transform.SetParent(parent != null ? parent : lmRoot, true);
            go.transform.position = at; go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            var slab = Part(go.transform, "Slab", Cube, lmStone, new Vector3(0f, 0.55f, 0f), new Vector3(-6f, 0f, 3f), new Vector3(0.75f, 1.1f, 0.2f));
            slab.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.On;
            slab.AddComponent<BoxCollider>();
            Part(go.transform, "Glyph", Cube, lmGlyph, new Vector3(0f, 0.72f, 0.09f), new Vector3(-6f, 0f, 3f), new Vector3(0.42f, 0.42f, 0.03f));
            lastNote = go.transform;
            var n = go.AddComponent<SecretNote>();
            n.text = Quotes[quoteNext++ % Quotes.Length];
        }

        static void Landmarks(Terrain t)
        {
            EnsureRocks(); if (pmMetal == null || !AssetDatabase.GetAssetPath(pmMetal).StartsWith(Gen)) PropMaterials();
            lmTaken.Clear(); lmTaken.Add(Vector3.zero); lmSites.Clear();
            lmRoot = new GameObject("Landmarks").transform;
            var panel = AssetDatabase.LoadAssetAtPath<Texture2D>(Tex + "/" + P.rockTex);
            lmStone = Lit("NoteStone", P.rockColor * 0.85f, 0.15f, panel, Vector2.one * 0.5f);
            lmGlyph = Lit("NoteGlyph", Color.black, 0.3f, null, null, new Color(0.2f, 0.6f, 0.9f));
            // the quotes come in a different order on every world
            quoteNext = P.seed % Quotes.Length;
            float HALF = P.half;
            string id = P.id;

            // natural arches
            int arches = id == "Earth" || id == "Glacia" ? 2 : 3;
            for (int i = 0; i < arches; i++)
            {
                if (!LmSpot(t, 300f, HALF - 400f, 18f, out var at)) continue;
                var g = Group("Natural arch", at + Vector3.down * 1.5f);
                float R = RU(9f, 16f), thick = RU(3.2f, 4.5f);
                int n = 13;
                for (int k = 0; k <= n; k++)
                {
                    float a = Mathf.PI * k / n;
                    var p = new Vector3(Mathf.Cos(a) * R, Mathf.Sin(a) * R * RU(1.05f, 1.25f), 0f);
                    Rock(g, p, new Vector3(RU(0f, 360f), RU(0f, 360f), RU(0f, 360f)), new Vector3(thick * RU(0.9f, 1.3f), thick * RU(0.8f, 1.1f), thick * RU(1f, 1.4f)));
                }
                for (int k = 0; k < 6; k++) Rock(g, new Vector3(RU(-R - 3f, R + 3f), 0f, RU(-5f, 5f)), new Vector3(0f, RU(0f, 360f), 0f), Vector3.one * RU(0.6f, 1.8f));
                if (i == 0) Note(g.position + g.rotation * new Vector3(0f, 0f, 3f), g.eulerAngles.y + 180f);
                if (i == 0) Site(g, "arch", 20f);
            }

            // giant crystal fields
            Color crys = id == "Glacia" ? new Color(0.35f, 0.75f, 1f) : id == "Umbra" ? new Color(0.75f, 0.35f, 1f) :
                         id == "Cinder" ? new Color(1f, 0.45f, 0.15f) : id == "Verdis" ? new Color(0.3f, 1f, 0.7f) :
                         id == "Earth" ? new Color(0.8f, 0.85f, 1f) : new Color(0.25f, 0.9f, 0.85f);
            lmCrystal = Lit("GiantCrystal", crys * 0.5f, 0.95f, null, null, crys * 0.9f);
            int fields = id == "Earth" ? 1 : 3;
            for (int i = 0; i < fields; i++)
            {
                if (!LmSpot(t, 400f, HALF - 300f, 25f, out var at)) continue;
                var g = Group("Crystal field", at + Vector3.down * 0.6f);
                int n = 14 + rng.Next(10);
                for (int k = 0; k < n; k++)
                {
                    float a = RU(0f, 360f), r = RU(0f, 9f), h = Mathf.Lerp(9f, 2f, r / 9f) * RU(0.6f, 1.3f);
                    var p = Quaternion.Euler(0f, a, 0f) * new Vector3(r, 0f, 0f);
                    p.y = GroundY(t, g.position.x + p.x, g.position.z + p.z) - g.position.y - 0.4f;
                    var c = Part(g, "Crystal", pmCrystal, lmCrystal, p, new Vector3(RU(5f, 35f), a, 0f), new Vector3(h * 0.22f, h, h * 0.22f));
                    c.AddComponent<CapsuleCollider>();
                    c.isStatic = true;
                }
                LmLight(g, Vector3.up * 4f, crys, 28f, 3.5f);
                if (i == 0) Note(g.position + g.rotation * new Vector3(0f, 0.6f, 10.5f), g.eulerAngles.y);
                if (i == 0) Site(g, "crystals", 16f);
            }

            // a meteorite, still glowing, in the biggest crater
            if (craters != null && craters.Count > 0 && id != "Earth")
            {
                Vector4 best = craters[0];
                foreach (var c in craters) if (c.z > best.z && Mathf.Abs(c.x) < HALF - 400f && Mathf.Abs(c.y) < HALF - 400f && c.x * c.x + c.y * c.y > 300f * 300f) best = c;
                var at = new Vector3(best.x, GroundY(t, best.x, best.y), best.y);
                lmTaken.Add(at);
                lmMeteor = Lit("MeteorCracks", new Color(0.1f, 0.08f, 0.07f), 0.3f, null, null, new Color(2.4f, 0.7f, 0.15f));
                var g = Group("Meteorite", at);
                Rock(g, new Vector3(0f, 1.2f, 0f), new Vector3(20f, 0f, 30f), new Vector3(5f, 3.6f, 4.4f));
                for (int k = 0; k < 5; k++)
                    Part(g, "Glowing crack", rockMeshes[k % rockMeshes.Length], lmMeteor, new Vector3(RU(-1.6f, 1.6f), RU(0.6f, 2.4f), RU(-1.4f, 1.4f)), new Vector3(RU(0f, 360f), RU(0f, 360f), 0f), new Vector3(1.6f, 0.35f, 1.2f));
                for (int k = 0; k < 10; k++) Rock(g, Quaternion.Euler(0f, k * 36f + RU(0f, 20f), 0f) * new Vector3(RU(5f, 9f), 0f, 0f), new Vector3(0f, RU(0f, 360f), 0f), Vector3.one * RU(0.4f, 1.2f));
                LmLight(g, Vector3.up * 3f, new Color(1f, 0.5f, 0.15f), 22f, 4f);
                Note(at + g.rotation * new Vector3(0f, 0f, 6.5f), g.eulerAngles.y);
                Site(g, "meteor", 16f);
            }

            // geyser fields
            if (id == "Glacia" || id == "Cinder" || id == "Umbra" || id == "KeplerAsh")
            {
                var baseMat = AssetDatabase.LoadAssetAtPath<Material>("Packages/com.unity.render-pipelines.universal/Runtime/Materials/ParticlesUnlit.mat");
                Color steam = id == "Cinder" ? new Color(0.3f, 0.27f, 0.25f, 0.6f) : id == "Umbra" ? new Color(0.7f, 0.6f, 0.9f, 0.5f) : new Color(0.95f, 0.97f, 1f, 0.5f);
                lmGeyser = new Material(baseMat); lmGeyser.SetColor("_BaseColor", steam); lmGeyser = Save(lmGeyser, Gen + "/GeyserSteam.mat");
                var hiss = AssetDatabase.LoadAssetAtPath<AudioClip>(Root + "/Audio/wind.wav");
                int fieldsG = id == "KeplerAsh" ? 1 : 2;
                for (int f = 0; f < fieldsG; f++)
                {
                    if (!LmSpot(t, 350f, HALF - 300f, 14f, out var at)) continue;
                    var field = Group("Geyser field", at);
                    int n = 3 + rng.Next(3);
                    for (int k = 0; k < n; k++)
                    {
                        var p = field.position + Quaternion.Euler(0f, k * (360f / n) + RU(0f, 30f), 0f) * new Vector3(RU(6f, 18f), 0f, 0f);
                        p.y = GroundY(t, p.x, p.z);
                        var g = new GameObject("Geyser").transform; g.SetParent(field, true); g.position = p;
                        // a crusted vent: ring of low rocks round a dark hole
                        for (int j = 0; j < 7; j++) Rock(g, Quaternion.Euler(0f, j * 51f, 0f) * new Vector3(1.6f, -0.2f, 0f), new Vector3(0f, RU(0f, 360f), 0f), new Vector3(1.1f, 0.5f, 0.9f), false);
                        Part(g, "Vent", Cube, pmDark, new Vector3(0f, 0.02f, 0f), new Vector3(0f, 45f, 0f), new Vector3(1.3f, 0.05f, 1.3f));
                        var pg = new GameObject("Plume"); pg.transform.SetParent(g, false); pg.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);
                        var ps = pg.AddComponent<ParticleSystem>();
                        var main = ps.main;
                        main.startLifetime = new ParticleSystem.MinMaxCurve(2.2f, 3.4f);
                        main.startSpeed = new ParticleSystem.MinMaxCurve(14f, 24f);
                        main.startSize = new ParticleSystem.MinMaxCurve(1.2f, 2.6f);
                        main.gravityModifier = 0.35f;
                        main.simulationSpace = ParticleSystemSimulationSpace.World;
                        main.playOnAwake = false; main.maxParticles = 400;
                        var em = ps.emission; em.rateOverTime = 70f;
                        var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 6f; sh.radius = 0.4f;
                        var sz = ps.sizeOverLifetime; sz.enabled = true; sz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.5f, 1f, 4f));
                        var cl = ps.colorOverLifetime; cl.enabled = true;
                        var gr = new Gradient();
                        gr.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                                   new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.9f, 0.1f), new GradientAlphaKey(0f, 1f) });
                        cl.color = gr;
                        var no = ps.noise; no.enabled = true; no.strength = 1.2f; no.frequency = 0.3f;
                        pg.GetComponent<ParticleSystemRenderer>().sharedMaterial = lmGeyser;
                        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                        var au = g.gameObject.AddComponent<AudioSource>();
                        au.clip = hiss; au.loop = true; au.playOnAwake = false; au.spatialBlend = 1f; au.pitch = 1.8f; au.volume = 0f;
                        au.minDistance = 6f; au.maxDistance = 120f; au.rolloffMode = AudioRolloffMode.Linear;
                        g.gameObject.AddComponent<Geyser>();
                    }
                    if (f == 0) Note(field.position + Vector3.up * 0f, RU(0f, 360f));
                    if (f == 0) Site(field, "geyser", 30f);
                }
            }

            // Umbra: a cluster of rocks hanging in the air (one carries a note, for anyone with a jetpack)
            if (id == "Umbra")
            {
                if (LmSpot(t, 300f, HALF - 400f, 30f, out var at))
                {
                    var g = Group("Floating rocks", at);
                    for (int k = 0; k < 22; k++)
                    {
                        var p = Quaternion.Euler(0f, RU(0f, 360f), 0f) * new Vector3(RU(0f, 28f), 0f, 0f) + Vector3.up * RU(6f, 34f);
                        var r = Rock(g, p, new Vector3(RU(0f, 360f), RU(0f, 360f), RU(0f, 360f)), Vector3.one * RU(1.2f, 5f), k == 0);
                        r.isStatic = false;
                        var fl = r.AddComponent<Floater>(); fl.amp = RU(0.4f, 1.4f); fl.speed = RU(0.2f, 0.5f); fl.spin = RU(-6f, 6f);
                        if (k == 0) { r.transform.localPosition = new Vector3(0f, 18f, 0f); r.transform.localScale = new Vector3(7f, 2.4f, 7f); r.transform.localRotation = Quaternion.identity; Object.DestroyImmediate(fl); r.isStatic = true; }
                    }
                    var top = g.GetChild(0);
                    Note(top.position + Vector3.up * 1.0f, 0f);
                    Site(g, "floating", 40f);
                }
            }

            // standing stones on the gentler worlds
            if (id == "Earth" || id == "Verdis" || id == "KeplerAsh")
            {
                if (LmSpot(t, 300f, HALF - 400f, 10f, out var at))
                {
                    var g = Group("Standing stones", at + Vector3.down * 0.8f);
                    int n = 9;
                    for (int k = 0; k < n; k++)
                    {
                        if (k == 4) continue;          // one has fallen
                        var p = Quaternion.Euler(0f, k * 360f / n, 0f) * new Vector3(9f, 0f, 0f);
                        p.y = GroundY(t, g.position.x + p.x, g.position.z + p.z) - g.position.y;
                        Rock(g, p + Vector3.up * 2f, new Vector3(RU(-5f, 5f), k * 40f, RU(-5f, 5f)), new Vector3(1.6f, 5.5f, 1.1f));
                    }
                    Rock(g, Quaternion.Euler(0f, 160f, 0f) * new Vector3(11f, 0.7f, 0f), new Vector3(0f, 70f, 88f), new Vector3(1.6f, 5.5f, 1.1f));
                    Note(g.position + Vector3.up * 0.8f, RU(0f, 360f));
                    Site(g, "stones", 16f);
                }
            }

            // crashed probes: someone was here before
            var probeBody = Lathe("ProbeDish", new[] { new Vector2(0f, 0.35f), new Vector2(1.2f, 0.05f), new Vector2(1.25f, 0f), new Vector2(0f, 0.25f) }, 24);
            probeBody = Save(probeBody, Gen + "/ProbeDish.asset");
            for (int i = 0; i < 3; i++)
            {
                if (!LmSpot(t, 500f, HALF - 300f, 22f, out var at)) continue;
                var g = Group("Crashed probe", at);
                var body = PP(g, "Body", CylMesh, pmScorch, new Vector3(0f, 0.6f, 0f), new Vector3(70f, 0f, 12f), new Vector3(1.3f, 1.1f, 1.3f));
                body.AddComponent<BoxCollider>();
                PP(g, "Dish", probeBody, pmWhite, new Vector3(1.6f, 0.7f, 0.4f), new Vector3(60f, 20f, 0f), Vector3.one);
                PP(g, "Solar wing", Cube, pmBlue, new Vector3(-1.9f, 0.25f, 0.3f), new Vector3(8f, 25f, -14f), new Vector3(2.6f, 0.04f, 1.1f));
                PP(g, "Solar wing", Cube, pmBlue, new Vector3(2.6f, 0.15f, -1.6f), new Vector3(-4f, 70f, 9f), new Vector3(2.4f, 0.04f, 1.1f));
                PP(g, "Antenna", CylMesh, pmMetal, new Vector3(0.3f, 1.5f, 0.2f), new Vector3(20f, 0f, 30f), new Vector3(0.04f, 0.9f, 0.04f));
                PP(g, "Status light", Ball, pmGlowSmall, new Vector3(0f, 1.25f, 0.55f), Vector3.zero, Vector3.one * 0.1f);
                for (int k = 0; k < 5; k++) Rock(g, new Vector3(RU(-4f, 4f), -0.2f, RU(-4f, 4f)), new Vector3(0f, RU(0f, 360f), 0f), Vector3.one * RU(0.3f, 0.8f), false);
                Note(g.position + g.rotation * new Vector3(0f, 0f, -3f), g.eulerAngles.y + 180f);
                if (i == 0) Site(g, "probe", 13f);
            }

            // notes on summits
            int sum = 0;
            if (peaks != null)
            {
                var order = new List<Vector4>(peaks);
                order.Sort((a, b) => b.z.CompareTo(a.z));
                foreach (var pk in order)
                {
                    if (sum >= 3) break;
                    if (Mathf.Abs(pk.x) > HALF - 200f || Mathf.Abs(pk.y) > HALF - 200f) continue;
                    // the highest point near the peak's centre
                    Vector3 best = new Vector3(pk.x, GroundY(t, pk.x, pk.y), pk.y);
                    for (int k = 0; k < 40; k++)
                    {
                        float x = pk.x + RU(-25f, 25f), z = pk.y + RU(-25f, 25f), y = GroundY(t, x, z);
                        if (y > best.y) best = new Vector3(x, y, z);
                    }
                    Note(best + Vector3.down * 0.2f, RU(0f, 360f)); sum++;
                    if (sum == 1) Site(lastNote, "summit", 10f);
                }
            }

            // notes deep in the caves
            int cv = 0;
            foreach (var c in caves)
            {
                if (cv >= 2 || c.path.Count < 10) break;
                int k = Mathf.Min(c.path.Count - 8, 76);
                Vector3 p = c.path[k];
                float floor = p.y - c.radius[k] * 0.85f;
                Physics.SyncTransforms();
                if (Physics.Raycast(p, Vector3.down, out var hit, c.radius[k] * 1.5f)) floor = hit.point.y;
                Note(new Vector3(p.x, floor, p.z), RU(0f, 360f)); cv++;
                if (cv == 1) Site(lastNote, "cave", 9f);
            }

            // and the far corners, for the stubborn
            for (int i = 0; i < 4; i++)
            {
                float sx = i % 2 == 0 ? 1f : -1f, sz = i < 2 ? 1f : -1f;
                float x = sx * (HALF - RU(160f, 260f)), z = sz * (HALF - RU(160f, 260f));
                float y = GroundY(t, x, z);
                if (P.ocean && y < P.seaLevel + 1f) continue;
                var g = Group("Cairn", new Vector3(x, y, z));
                for (int k = 0; k < 5; k++) Rock(g, new Vector3(RU(-0.3f, 0.3f), 0.35f + k * 0.55f, RU(-0.3f, 0.3f)), new Vector3(RU(-10f, 10f), RU(0f, 360f), RU(-10f, 10f)), new Vector3(1.4f - k * 0.2f, 0.55f, 1.2f - k * 0.18f));
                Note(g.position + g.rotation * new Vector3(0f, 0f, 1.8f), g.eulerAngles.y);
            }
            Mark("landmarks placed");
        }
    }
}
