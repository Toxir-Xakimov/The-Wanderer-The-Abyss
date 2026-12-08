using System.Collections.Generic;
using UnityEngine;

namespace Wanderer.EditorTools
{
    /// <summary>
    /// The six worlds of the original game (main.py SURF/PLANETS + terrain.py Field/MATS), ported to Unity.
    /// Each world's landforms follow the original formulas: its own base relief, placed peaks of its own kind,
    /// impact craters, sinkholes, oceans, great mountain chains and the ring wall at the edge of the map.
    /// </summary>
    public static partial class PlanetBuilder
    {
        class PlanetDef
        {
            public string id, scene, name;
            public int seed;
            public float noise;                                   // offsets the noise field per world
            public float half = 3600f;                            // half the map width (7.2 km across; Earth 10.8 km)

            // landforms (terrain.py)
            public string style;                                  // craters, rolling, ridged, plains, canyons
            public string peakKind;                               // mesa, alpine, volcano, ice, butte
            public int peakInner, peakRing; public float hmin, hmax;
            public int craterN, pitN;
            public float craterK = 1f;                            // how strongly craters are cut in (per style)
            public float chainK;                                  // height of the great mountain chains
            public bool ocean, polar;
            public float seaLevel = -16f;

            // look
            public Color skyTint, skyGround, sunColor, fogColor;
            public float sunIntensity = 2.1f, skyThickness = 1.25f, fogDensity = 0.00085f;
            public string[] layerTex; public float[] layerTile; public Color[] layerTint; public float[] layerSmooth;
            public string extraMode = "floor";                    // what layer 3 is used for: floor, snow, lava
            public float snowH = 9999f, altK = 0.5f;
            public string cliffTex, rockTex, caveTex, farTex;
            public Color rockColor, caveColor, crystalColor, crystalGlow, farColor;
            public Color skyDay, horizonDay, groundDay, fogDay, fogSunset, sunNoon, sunLow, haze;
            public Color waterColor = new Color(0.08f, 0.22f, 0.3f, 0.82f);
            public bool nightWorld;                               // Umbra: no sun, stars always out
            public bool ice;
            public Color skyZenith, skyHorizon, skyBelow;          // the original's sky colours (SURF zen / sky / grd)

            // weather particles: ash, pollen, ember, snow, spore
            public string weather = "dust";
            public Color dustColor = new Color(0.95f, 0.8f, 0.65f, 0.55f);

            // walking
            public float gravity = 13f, grip = 1f;

            // in space (main.py PLANETS)
            public string globeTex;
            public float orbitR, orbitPh, orbitInc, rOrig;
            public int moons;
            public Vector3[] rings;                               // (inner, outer, -) radius multiples; colours in ringColors
            public Color[] ringColors;
            public Vector2 ringTilt;
            public Color airColor;
            public bool earth;
            public bool pad;                                      // the playable launch pad of 2303 (flat, no wildlife)
            public PlanetDef Copy() => (PlanetDef)MemberwiseClone();
        }

        static PlanetDef P;
        static Color Hsv(float h, float s, float v, float a = 1f) { var c = Color.HSVToRGB(Mathf.Repeat(h, 360f) / 360f, s, v); c.a = a; return c; }

        static readonly PlanetDef KeplerAsh = new PlanetDef
        {
            skyHorizon = Hsv(24, 0.4f, 0.58f), skyZenith = Hsv(18, 0.5f, 0.41f), skyBelow = Hsv(22, 0.3f, 0.3f),
            id = "KeplerAsh", scene = "KeplerAsh", name = "Kepler-Ash", seed = 1977, noise = 0f,
            style = "craters", peakKind = "mesa", peakInner = 2, peakRing = 5, hmin = 14, hmax = 24, craterN = 600, pitN = 120, craterK = 1f, chainK = 55f,
            skyTint = new Color(0.55f, 0.47f, 0.46f), skyGround = new Color(0.7f, 0.56f, 0.44f),
            sunColor = new Color(1f, 0.86f, 0.7f), fogColor = new Color(0.78f, 0.64f, 0.52f),
            layerTex = new[] { "tex_sand.png", "ground_stone.jpg", "tex_strata_ash.png", "ground_gravel.jpg" },
            layerTile = new[] { 7f, 10f, 18f, 6f },
            layerTint = new[] { new Color(1.04f, 0.97f, 0.9f), new Color(1.12f, 0.92f, 0.74f), Color.white, new Color(0.9f, 0.7f, 0.55f) },
            layerSmooth = new[] { 0.08f, 0.05f, 0.12f, 0.05f }, altK = 0.55f,
            cliffTex = "tex_strata_ash.png", rockTex = "tex_cliff.png", caveTex = "tex_cliff.png", farTex = "tex_sand.png",
            rockColor = new Color(1.25f, 0.95f, 0.78f), caveColor = new Color(1.15f, 0.9f, 0.75f),
            crystalColor = new Color(0.3f, 0.68f, 0.78f), crystalGlow = new Color(0.12f, 0.5f, 0.62f),
            farColor = new Color(0.95f, 0.72f, 0.52f), weather = "ash", dustColor = new Color(0.95f, 0.82f, 0.7f, 0.55f),
            skyDay = new Color(0.52f, 0.56f, 0.66f), horizonDay = new Color(0.66f, 0.54f, 0.44f), groundDay = new Color(0.36f, 0.26f, 0.18f),
            fogDay = new Color(0.78f, 0.64f, 0.52f), fogSunset = new Color(0.85f, 0.45f, 0.28f),
            sunNoon = new Color(1f, 0.87f, 0.72f), sunLow = new Color(1f, 0.46f, 0.2f), haze = new Color(0.86f, 0.72f, 0.58f),
            gravity = 13.2f, grip = 1f,
            globeTex = "planet2_ash_1_28_14.png", orbitR = 2600, orbitPh = 0.3f, orbitInc = 2, rOrig = 380, airColor = new Color(0.95f, 0.7f, 0.45f),
        };

        static readonly PlanetDef Verdis = new PlanetDef
        {
            skyHorizon = Hsv(170, 0.3f, 0.85f), skyZenith = Hsv(205, 0.7f, 0.875f), skyBelow = Hsv(130, 0.3f, 0.4f),
            id = "Verdis", scene = "Verdis", name = "Verdis", seed = 2, noise = 211.7f,
            style = "rolling", peakKind = "alpine", peakInner = 3, peakRing = 8, hmin = 22, hmax = 38, craterN = 150, pitN = 100, craterK = 0.5f, chainK = 150f,
            ocean = true,
            skyTint = new Color(0.42f, 0.58f, 0.75f), skyGround = new Color(0.55f, 0.66f, 0.6f),
            sunColor = new Color(1f, 0.95f, 0.82f), fogColor = new Color(0.66f, 0.8f, 0.82f), fogDensity = 0.00075f,
            layerTex = new[] { "grass.jpg", "soil.jpg", "tex_cliff.png", "tex_snow.png" },
            layerTile = new[] { 5f, 7f, 12f, 9f },
            layerTint = new[] { new Color(0.74f, 0.9f, 0.74f), new Color(0.85f, 0.85f, 0.8f), new Color(0.82f, 0.88f, 0.8f), Color.white },
            layerSmooth = new[] { 0.12f, 0.08f, 0.15f, 0.25f }, extraMode = "snow", snowH = 70f, altK = 0.18f,
            cliffTex = "tex_cliff.png", rockTex = "tex_cliff.png", caveTex = "tex_cliff.png", farTex = "grass.jpg",
            rockColor = new Color(0.8f, 0.85f, 0.78f), caveColor = new Color(0.85f, 0.9f, 0.82f),
            crystalColor = new Color(0.5f, 0.95f, 0.6f), crystalGlow = new Color(0.2f, 0.7f, 0.3f),
            farColor = new Color(0.45f, 0.62f, 0.38f), weather = "pollen", dustColor = new Color(0.95f, 1f, 0.6f, 0.6f),
            skyDay = new Color(0.5f, 0.66f, 0.8f), horizonDay = new Color(0.62f, 0.75f, 0.74f), groundDay = new Color(0.25f, 0.35f, 0.2f),
            fogDay = new Color(0.66f, 0.8f, 0.82f), fogSunset = new Color(0.9f, 0.6f, 0.45f),
            sunNoon = new Color(1f, 0.96f, 0.86f), sunLow = new Color(1f, 0.6f, 0.32f), haze = new Color(0.72f, 0.86f, 0.9f),
            gravity = 12f, grip = 1f,
            globeTex = "planet2_verdis_2_118_170.png", orbitR = 4000, orbitPh = 2.2f, orbitInc = -3, rOrig = 520, moons = 2, airColor = new Color(0.35f, 0.65f, 1f),
        };

        static readonly PlanetDef Cinder = new PlanetDef
        {
            skyHorizon = Hsv(14, 0.6f, 0.52f), skyZenith = Hsv(5, 0.8f, 0.32f), skyBelow = Hsv(8, 0.6f, 0.2f),
            id = "Cinder", scene = "Cinder", name = "Cinder", seed = 3, noise = 347.1f,
            style = "ridged", peakKind = "volcano", peakInner = 2, peakRing = 6, hmin = 20, hmax = 34, craterN = 300, pitN = 140, craterK = 0.7f, chainK = 115f,
            skyTint = new Color(0.75f, 0.35f, 0.25f), skyGround = new Color(0.25f, 0.1f, 0.07f),
            sunColor = new Color(1f, 0.62f, 0.4f), fogColor = new Color(0.32f, 0.14f, 0.1f), sunIntensity = 1.6f, skyThickness = 2.2f, fogDensity = 0.0012f,
            layerTex = new[] { "ground_volcanic.jpg", "tex_ash_dark.png", "tex_basalt.png", "tex_lava_molten.png" },
            layerTile = new[] { 7f, 8f, 10f, 24f },
            layerTint = new[] { new Color(0.82f, 0.8f, 0.82f), new Color(0.8f, 0.78f, 0.8f), new Color(0.85f, 0.82f, 0.85f), Color.white },
            layerSmooth = new[] { 0.06f, 0.04f, 0.2f, 0.5f }, extraMode = "lava", altK = 0.5f,
            cliffTex = "tex_basalt.png", rockTex = "tex_basalt.png", caveTex = "tex_basalt.png", farTex = "ground_volcanic.jpg",
            rockColor = new Color(0.55f, 0.5f, 0.5f), caveColor = new Color(0.7f, 0.62f, 0.6f),
            crystalColor = new Color(1f, 0.5f, 0.2f), crystalGlow = new Color(1.2f, 0.4f, 0.08f),
            farColor = new Color(0.2f, 0.15f, 0.14f), weather = "ember", dustColor = new Color(1f, 0.55f, 0.2f, 0.9f),
            skyDay = new Color(0.45f, 0.25f, 0.2f), horizonDay = new Color(0.5f, 0.25f, 0.15f), groundDay = new Color(0.2f, 0.08f, 0.05f),
            fogDay = new Color(0.32f, 0.14f, 0.1f), fogSunset = new Color(0.45f, 0.15f, 0.08f),
            sunNoon = new Color(1f, 0.7f, 0.5f), sunLow = new Color(1f, 0.4f, 0.2f), haze = new Color(0.6f, 0.28f, 0.18f),
            gravity = 12f, grip = 1f,
            globeTex = "planet2_cinder_3_6_25.png", orbitR = 5300, orbitPh = 4.0f, orbitInc = 4, rOrig = 450, airColor = new Color(1f, 0.45f, 0.2f),
        };

        static readonly PlanetDef Glacia = new PlanetDef
        {
            skyHorizon = Hsv(200, 0.2f, 0.95f), skyZenith = Hsv(215, 0.55f, 1f), skyBelow = Hsv(200, 0.2f, 0.8f),
            id = "Glacia", scene = "Glacia", name = "Glacia", seed = 4, noise = 517.3f, ice = true,
            style = "plains", peakKind = "ice", peakInner = 3, peakRing = 7, hmin = 22, hmax = 40, craterN = 200, pitN = 80, craterK = 0.6f, chainK = 165f,
            ocean = true,
            skyTint = new Color(0.5f, 0.52f, 0.58f), skyGround = new Color(0.8f, 0.86f, 0.93f),
            sunColor = new Color(0.95f, 0.97f, 1f), fogColor = new Color(0.8f, 0.86f, 0.93f), sunIntensity = 1.8f, skyThickness = 1.0f, fogDensity = 0.0011f,
            layerTex = new[] { "tex_snow.png", "tex_ice.png", "tex_cliff_ice.png", "tex_ice.png" },
            layerTile = new[] { 8f, 14f, 12f, 22f },
            layerTint = new[] { new Color(0.88f, 0.95f, 1.06f), new Color(0.9f, 0.96f, 1.05f), Color.white, new Color(0.9f, 0.95f, 1f) },
            layerSmooth = new[] { 0.18f, 0.75f, 0.3f, 0.85f }, altK = 0.45f,
            cliffTex = "tex_cliff_ice.png", rockTex = "tex_cliff.png", caveTex = "tex_ice.png", farTex = "tex_snow.png",
            rockColor = new Color(0.72f, 0.8f, 0.9f), caveColor = new Color(0.85f, 0.95f, 1.1f),
            crystalColor = new Color(0.55f, 0.85f, 1f), crystalGlow = new Color(0.25f, 0.55f, 0.9f),
            farColor = new Color(0.9f, 0.94f, 1f), weather = "snow", dustColor = new Color(1f, 1f, 1f, 0.85f),
            skyDay = new Color(0.55f, 0.62f, 0.76f), horizonDay = new Color(0.7f, 0.76f, 0.86f), groundDay = new Color(0.52f, 0.57f, 0.64f),
            fogDay = new Color(0.8f, 0.86f, 0.93f), fogSunset = new Color(0.86f, 0.6f, 0.55f),
            sunNoon = new Color(0.96f, 0.98f, 1f), sunLow = new Color(1f, 0.66f, 0.45f), haze = new Color(0.86f, 0.9f, 0.96f),
            waterColor = new Color(0.12f, 0.25f, 0.33f, 0.88f),
            gravity = 7.2f, grip = 0.3f,
            globeTex = "planet2_glacia_4_195_215.png", orbitR = 6700, orbitPh = 1.1f, orbitInc = -2, rOrig = 560, moons = 1, airColor = new Color(0.55f, 0.8f, 1f),
            rings = new[] { new Vector3(1.35f, 1.5f), new Vector3(1.55f, 1.85f), new Vector3(1.9f, 2.05f) },
            ringColors = new[] { Hsv(40, .12f, .95f), Hsv(200, .18f, .9f), Hsv(215, .3f, .7f) }, ringTilt = new Vector2(22, 8),
        };

        static readonly PlanetDef Umbra = new PlanetDef
        {
            skyHorizon = Hsv(265, 0.5f, 0.26f), skyZenith = Hsv(255, 0.7f, 0.125f), skyBelow = Hsv(265, 0.5f, 0.08f),
            id = "Umbra", scene = "Umbra", name = "Umbra", seed = 5, noise = 733.9f, nightWorld = true,
            style = "canyons", peakKind = "butte", peakInner = 2, peakRing = 5, hmin = 20, hmax = 36, craterN = 250, pitN = 160, craterK = 0.6f, chainK = 70f,
            skyTint = new Color(0.35f, 0.2f, 0.55f), skyGround = new Color(0.08f, 0.05f, 0.12f),
            sunColor = new Color(0.55f, 0.5f, 0.9f), fogColor = new Color(0.1f, 0.06f, 0.16f), sunIntensity = 0.35f, skyThickness = 0.6f, fogDensity = 0.0016f,
            layerTex = new[] { "ground_gravel.jpg", "tex_dust_umbra.png", "tex_strata_umbra.png", "tex_dust_umbra.png" },
            layerTile = new[] { 5f, 9f, 12f, 6f },
            layerTint = new[] { new Color(0.6f, 0.55f, 0.7f), new Color(0.95f, 0.9f, 1f), new Color(0.95f, 0.9f, 1f), new Color(0.6f, 0.55f, 0.65f) },
            layerSmooth = new[] { 0.06f, 0.05f, 0.12f, 0.05f }, altK = 0.45f,
            cliffTex = "tex_strata_umbra.png", rockTex = "tex_strata_umbra.png", caveTex = "tex_strata_umbra.png", farTex = "tex_dust_umbra.png",
            rockColor = new Color(0.6f, 0.52f, 0.7f), caveColor = new Color(0.75f, 0.68f, 0.85f),
            crystalColor = new Color(0.3f, 1f, 0.85f), crystalGlow = new Color(0.1f, 0.9f, 0.7f),
            farColor = new Color(0.18f, 0.12f, 0.24f), weather = "spore", dustColor = new Color(0.3f, 1f, 0.8f, 0.9f),
            skyDay = new Color(0.12f, 0.08f, 0.2f), horizonDay = new Color(0.16f, 0.1f, 0.24f), groundDay = new Color(0.06f, 0.04f, 0.08f),
            fogDay = new Color(0.1f, 0.06f, 0.16f), fogSunset = new Color(0.14f, 0.07f, 0.2f),
            sunNoon = new Color(0.55f, 0.5f, 0.9f), sunLow = new Color(0.5f, 0.35f, 0.8f), haze = new Color(0.22f, 0.14f, 0.32f),
            gravity = 10.8f, grip = 1f,
            globeTex = "planet2_umbra_5_275_250.png", orbitR = 8300, orbitPh = 5.2f, orbitInc = 5, rOrig = 420, airColor = new Color(0.5f, 0.3f, 0.9f),
            rings = new[] { new Vector3(1.5f, 1.62f), new Vector3(1.7f, 1.76f) },
            ringColors = new[] { Hsv(280, .3f, .35f), Hsv(300, .4f, .5f) }, ringTilt = new Vector2(65, 20),
        };

        static readonly PlanetDef Earth = new PlanetDef
        {
            skyHorizon = Hsv(205, 0.42f, 0.92f), skyZenith = Hsv(214, 0.65f, 0.98f), skyBelow = Hsv(120, 0.2f, 0.55f),
            id = "Earth", scene = "Earth", name = "Earth", seed = 9, noise = 911.3f, half = 5400f, earth = true,
            style = "rolling", peakKind = "alpine", peakInner = 2, peakRing = 5, hmin = 30, hmax = 75, craterN = 0, pitN = 0, craterK = 0f, chainK = 260f,
            ocean = true, polar = true,
            skyTint = new Color(0.4f, 0.56f, 0.8f), skyGround = new Color(0.5f, 0.6f, 0.55f),
            sunColor = new Color(1f, 0.96f, 0.88f), fogColor = new Color(0.7f, 0.8f, 0.9f), sunIntensity = 2.0f, fogDensity = 0.0006f,
            layerTex = new[] { "grass.jpg", "soil.jpg", "tex_cliff.png", "tex_snow.png" },
            layerTile = new[] { 5f, 7f, 12f, 9f },
            layerTint = new[] { new Color(0.45f, 0.63f, 0.3f), new Color(0.2f, 0.27f, 0.15f), new Color(0.85f, 0.85f, 0.82f), Color.white },
            layerSmooth = new[] { 0.12f, 0.08f, 0.15f, 0.25f }, extraMode = "snow", snowH = 150f, altK = 0.18f,
            cliffTex = "tex_cliff.png", rockTex = "tex_cliff.png", caveTex = "tex_cliff.png", farTex = "grass.jpg",
            rockColor = new Color(0.95f, 0.93f, 0.9f), caveColor = new Color(0.85f, 0.85f, 0.82f),
            crystalColor = new Color(0.7f, 0.9f, 1f), crystalGlow = new Color(0.3f, 0.5f, 0.7f),
            farColor = new Color(0.2f, 0.3f, 0.17f), weather = "pollen", dustColor = new Color(1f, 1f, 0.85f, 0.45f),
            skyDay = new Color(0.5f, 0.65f, 0.85f), horizonDay = new Color(0.68f, 0.76f, 0.82f), groundDay = new Color(0.25f, 0.32f, 0.2f),
            fogDay = new Color(0.7f, 0.8f, 0.9f), fogSunset = new Color(0.95f, 0.62f, 0.45f),
            sunNoon = new Color(1f, 0.97f, 0.9f), sunLow = new Color(1f, 0.6f, 0.3f), haze = new Color(0.75f, 0.85f, 0.95f),
            gravity = 12f, grip = 1f,
            globeTex = "earth.png", rOrig = 700, airColor = new Color(0.4f, 0.65f, 1f),
        };

        /// <summary>The game's first scene: Earth in 2303, dusk, the ship on its launch pad (the film ends as the crew boards).</summary>
        static readonly PlanetDef LaunchPad = MakeLaunchPad();
        static PlanetDef MakeLaunchPad()
        {
            var d = Earth.Copy();
            d.id = "LaunchPad"; d.scene = "LaunchPad"; d.name = "Earth"; d.pad = true; d.half = 2000f;
            d.ocean = false; d.polar = false; d.pitN = 0; d.chainK = 0f; d.peakInner = 0; d.peakRing = 0;
            d.layerTex = new[] { "ground_gravel.jpg", "soil.jpg", "tex_cliff.png", "ground_stone.jpg" };
            d.layerTile = new[] { 6f, 8f, 12f, 7f };
            d.layerTint = new[] { new Color(0.78f, 0.7f, 0.6f), new Color(0.72f, 0.64f, 0.54f), new Color(0.8f, 0.76f, 0.7f), new Color(0.8f, 0.8f, 0.8f) };
            d.extraMode = "floor"; d.snowH = 9999f; d.farTex = "soil.jpg"; d.farColor = new Color(0.5f, 0.42f, 0.33f);
            d.skyHorizon = new Color(0.9f, 0.62f, 0.45f); d.skyZenith = new Color(0.32f, 0.36f, 0.55f); d.skyBelow = new Color(0.3f, 0.24f, 0.2f);
            d.fogDay = new Color(0.62f, 0.5f, 0.42f); d.fogDensity = 0.0011f; d.weather = "dust"; d.dustColor = new Color(0.9f, 0.75f, 0.6f, 0.4f);
            return d;
        }

        static readonly PlanetDef[] AllWorlds = { KeplerAsh, Verdis, Cinder, Glacia, Umbra, Earth };

        // ------------------------------------------------------------------ landforms
        static List<Vector4> craters, pits, peaks;       // craters/pits: x, z, R, depth   peaks: x, z, H, R
        static Vector3 oceanDir;                         // x, z direction and the shore distance
        static float[] ph;
        const float BK = 64f;
        static Dictionary<long, List<int>>[] buckets;    // 0 craters, 1 pits, 2 peaks
        static readonly List<int> NoItems = new List<int>();

        static float Nn(float x, float z) => N(x, z);                                   // the 'n' noise of terrain.py
        static float Mm(float x, float z) => N(x + 5311.7f, z - 2297.3f);              // the 'm' noise
        static float FbmN(float x, float z, int o) => Fbm(x, z, o);
        static float FbmM(float x, float z, int o) => Fbm(x + 5311.7f, z - 2297.3f, o);
        static float RidgedN(float x, float z, int o, float s) => Ridged(x, z, o, s);

        static long Key(int a, int b) => ((long)a << 32) ^ (uint)b;

        static void BucketAdd(int kind, int idx, float cx, float cz, float rad)
        {
            for (int i = Mathf.FloorToInt((cx - rad) / BK); i <= Mathf.FloorToInt((cx + rad) / BK); i++)
                for (int k = Mathf.FloorToInt((cz - rad) / BK); k <= Mathf.FloorToInt((cz + rad) / BK); k++)
                {
                    List<int> l;
                    if (!buckets[kind].TryGetValue(Key(i, k), out l)) buckets[kind][Key(i, k)] = l = new List<int>();
                    l.Add(idx);
                }
        }

        static List<int> Near(int kind, float x, float z)
        {
            List<int> l;
            return buckets[kind].TryGetValue(Key(Mathf.FloorToInt(x / BK), Mathf.FloorToInt(z / BK)), out l) ? l : NoItems;
        }

        /// <summary>Places the peaks, craters, sinkholes and ocean exactly the way main.py build_surface does.</summary>
        static void PlanLandforms()
        {
            float HALF = P.half, KS = HALF / 240f;
            System.Func<float, float, float> U = (a, b) => a + (float)rng.NextDouble() * (b - a);
            System.Func<float, float, Vector2> RPos = (r0, r1) =>
            {
                float a = U(0f, Mathf.PI * 2f), r = U(r0, r1);
                return new Vector2(Mathf.Cos(a) * r, Mathf.Sin(a) * r);
            };
            ph = new float[4];
            for (int i = 0; i < 4; i++) ph[i] = U(0f, 6.3f);

            peaks = new List<Vector4>();
            int inner = Mathf.RoundToInt(P.peakInner * KS * 2.5f);
            for (int i = 0; i < inner; i++)
            {
                var p = RPos(160f, HALF - 120f);
                float H = U(P.hmin * 1.4f, P.hmax * 1.8f);
                peaks.Add(new Vector4(p.x, p.y, H, H * U(1.2f, 2f)));
            }
            for (int i = 0; i < P.peakRing; i++)
            {
                float a = Mathf.PI * 2f * i / P.peakRing + U(-0.3f, 0.3f);
                float H = U(P.hmin * 1.4f, P.hmax * 1.8f) * 1.25f;
                peaks.Add(new Vector4(Mathf.Cos(a) * (HALF - 25f), Mathf.Sin(a) * (HALF - 25f), H, H * U(1.2f, 1.8f)));
            }
            craters = new List<Vector4>();
            for (int i = 0; i < P.craterN; i++)
            {
                var p = RPos(120f, HALF - 80f);
                float R = rng.NextDouble() < 0.7 ? U(15f, 45f) : U(50f, 90f);
                craters.Add(new Vector4(p.x, p.y, R, R * U(0.25f, 0.45f)));
            }
            pits = new List<Vector4>();
            for (int i = 0; i < P.pitN; i++)
            {
                var p = RPos(140f, HALF - 90f);
                pits.Add(new Vector4(p.x, p.y, U(10f, 20f), U(14f, 28f)));
            }
            if (P.earth) oceanDir = new Vector3(1f, 0f, HALF * 0.28f);                     // a wide ocean to the east
            else if (P.ocean) { float oa = U(0f, Mathf.PI * 2f); oceanDir = new Vector3(Mathf.Cos(oa), Mathf.Sin(oa), HALF * 0.36f); }

            buckets = new[] { new Dictionary<long, List<int>>(), new Dictionary<long, List<int>>(), new Dictionary<long, List<int>>() };
            for (int i = 0; i < craters.Count; i++) BucketAdd(0, i, craters[i].x, craters[i].y, craters[i].z * 2.2f);
            for (int i = 0; i < pits.Count; i++) BucketAdd(1, i, pits[i].x, pits[i].y, pits[i].z * 1.6f);
            for (int i = 0; i < peaks.Count; i++) BucketAdd(2, i, peaks[i].x, peaks[i].y, peaks[i].w * 3f);
        }

        static float CraterField(float x, float z)
        {
            float v = 0f;
            foreach (int i in Near(0, x, z))
            {
                var c = craters[i];
                float dx = x - c.x, dz = z - c.y;
                if (Mathf.Abs(dx) > c.z * 2.2f || Mathf.Abs(dz) > c.z * 2.2f) continue;
                float d = Mathf.Sqrt(dx * dx + dz * dz);
                float rim = Mathf.Exp(-Mathf.Pow((d - c.z * 1.2f) / (c.z * 0.26f), 2f));
                float rag = 0.75f + 0.25f * Nn(x * 0.09f, z * 0.09f);
                v += -c.w * Mathf.Exp(-Mathf.Pow(d / c.z, 2.6f)) + c.w * 0.5f * rim * rag;
            }
            foreach (int i in Near(1, x, z))
            {
                var c = pits[i];
                float dx = x - c.x, dz = z - c.y;
                if (Mathf.Abs(dx) > c.z * 1.6f || Mathf.Abs(dz) > c.z * 1.6f) continue;
                float d = Mathf.Sqrt(dx * dx + dz * dz);
                v -= c.w * Mathf.Pow(Mathf.Clamp01(1f - Mathf.Clamp01((d - c.z * 0.55f) / (c.z * 0.45f))), 1.6f);
            }
            return v;
        }

        static float PeakField(float x, float z)
        {
            float best = 0f;
            foreach (int i in Near(2, x, z))
            {
                var pk = peaks[i];
                float px = pk.x, pz = pk.y, Hh = pk.z, R = pk.w;
                float dx = x - px, dz = z - pz;
                if (Mathf.Abs(dx) > R * 3f || Mathf.Abs(dz) > R * 3f) continue;
                float wx = dx + R * 0.45f * Nn(x * 0.011f + 3f, z * 0.011f);
                float wz = dz + R * 0.45f * Nn(x * 0.011f, z * 0.011f + 7f);
                float d = Mathf.Sqrt(wx * wx + wz * wz) / R;
                float h;
                switch (P.peakKind)
                {
                    case "alpine":
                        h = Hh * Mathf.Pow(Mathf.Exp(-d * d * 1.1f), 1.15f) * (0.45f + 0.75f * RidgedN(x * 0.018f, z * 0.018f, 5, 2.2f));
                        break;
                    case "mesa":
                    {
                        float edge = 0.55f + 0.12f * Nn(x * 0.03f, z * 0.03f);
                        float top = Smooth(edge + 0.18f, edge - 0.05f, d);
                        float foot = Mathf.Exp(-d * d * 0.9f) * 0.25f;
                        h = Hh * 0.55f * Terrace(Mathf.Max(top, foot) * 6f, 1f, 0.55f) / 6f;
                        break;
                    }
                    case "volcano":
                    {
                        float cone = Mathf.Pow(Mathf.Clamp01(1f - d / 1.9f), 1.7f);
                        float gul = 1f - 0.18f * Mathf.Pow(1f - Mathf.Abs(Nn(Mathf.Atan2(wz, wx) * 3.5f, d * 3f)), 4f);
                        float cal = Smooth(0.32f, 0.18f, d);
                        h = Hh * 1.15f * (cone * gul - cal * 0.38f);
                        break;
                    }
                    case "ice":
                        h = Hh * 1.1f * Mathf.Pow(Mathf.Exp(-d * d * 1.3f), 1.4f) * (0.55f + 0.7f * RidgedN(x * 0.025f, z * 0.025f, 4, 3f));
                        break;
                    default:   // butte: terraced hoodoo cluster
                    {
                        float top = Smooth(0.6f, 0.35f, d + 0.15f * Nn(x * 0.05f, z * 0.05f));
                        h = Hh * 0.7f * Terrace(top * 5f, 1f, 0.5f) / 5f;
                        break;
                    }
                }
                best = Mathf.Max(best, h);
            }
            return best;
        }

        /// <summary>World height (m) at x, z: the original terrain.py Field.heights, per world style.</summary>
        static float Height(float x, float z)
        {
            if (P.pad)                                     // the launch site: flat apron round the pad, low dusty hills further out
            {
                float r = Mathf.Sqrt(x * x + z * z);
                return Smooth(260f, 1500f, r) * (14f + 12f * FbmN(x * 0.003f, z * 0.003f, 4)) + Smooth(90f, 320f, r) * 0.6f * FbmN(x * 0.03f, z * 0.03f, 2);
            }
            float calm = Smooth(-0.15f, 0.35f, FbmM(x * 0.0022f, z * 0.0022f, 3));
            float v;
            switch (P.style)
            {
                case "craters":            // Kepler-Ash: dunes, mesas, craters
                {
                    float hp = 3f * FbmN(x * 0.004f, z * 0.004f, 4);
                    float warp = 35f * FbmN(x * 0.006f + 4f, z * 0.006f, 3);
                    float w = (x * 0.82f + z * 0.57f + warp) / 34f;
                    float s = w - Mathf.Floor(w);
                    float dune = s < 0.72f ? s / 0.72f : (1f - s) / 0.28f;
                    dune = dune * dune * (3f - 2f * dune);
                    float field = Smooth(0f, 0.45f, FbmN(x * 0.0035f + 9f, z * 0.0035f, 3));
                    v = hp + dune * 3.2f * field * (0.6f + 0.4f * calm);
                    v += 1.2f * FbmN(x * 0.03f, z * 0.03f, 3);
                    break;
                }
                case "rolling":            // Verdis / Earth: meadows, ridges, rivers
                {
                    v = 9f * FbmN(x * 0.0035f, z * 0.0035f, 4);
                    float mt = Smooth(0.05f, 0.45f, FbmM(x * 0.0028f + 5f, z * 0.0028f, 3));
                    v += mt * 30f * RidgedN(x * 0.006f, z * 0.006f, 5, 2f) * (0.4f + 0.6f * calm);
                    float riv = Mathf.Abs(FbmM(x * 0.0024f, z * 0.0024f + 1.7f, 4) + 0.25f * Nn(x * 0.01f, z * 0.01f));
                    v -= 7.5f * (1f - Smooth(0f, 0.07f, riv)) * (1f - mt * 0.6f);
                    v += 1.1f * FbmN(x * 0.025f, z * 0.025f, 3);
                    break;
                }
                case "ridged":             // Cinder: basalt ridges, volcanoes, lava channels
                {
                    float r = RidgedN(x * 0.0075f, z * 0.0075f, 5, 2.4f);
                    v = 16f * r * (0.35f + 0.65f * calm) + 5f * FbmN(x * 0.004f, z * 0.004f, 3);
                    v -= 4f * (1f - Smooth(0f, 0.05f, LavaChannel(x, z)));
                    v += 1.6f * Mathf.Abs(FbmN(x * 0.04f, z * 0.04f, 3));
                    break;
                }
                case "plains":             // Glacia: snowfields, pressure ridges, crevasses, ice horns
                {
                    v = 4.5f * FbmN(x * 0.003f, z * 0.003f, 4);
                    float dirw = x * 0.45f - z * 0.89f + 60f * FbmM(x * 0.002f, z * 0.002f, 2);
                    float pr = Mathf.Pow(1f - Mathf.Abs(Mathf.Sin(dirw * 0.028f)), 6f);
                    v += 7f * pr * Smooth(-0.1f, 0.4f, FbmN(x * 0.004f + 3f, z * 0.004f, 3)) * (0.5f + 0.5f * calm);
                    float cv = Mathf.Abs(FbmN(x * 0.006f - 7f, z * 0.006f + 2f, 3));
                    v -= 6f * (1f - Smooth(0f, 0.035f, cv)) * Smooth(0f, 0.4f, FbmM(x * 0.003f, z * 0.003f + 8f, 2));
                    v += 0.6f * FbmN(x * 0.03f, z * 0.03f, 3);
                    break;
                }
                default:                   // canyons: Umbra's stepped plateau, deep canyons, hoodoos
                {
                    float plat = 8f * FbmN(x * 0.0035f, z * 0.0035f, 4) * (0.5f + 0.5f * calm);
                    v = Terrace(plat + 20f, 3.2f, 0.7f) - 20f;
                    float wx = x + 70f * FbmN(x * 0.003f, z * 0.003f, 3);
                    float wz = z + 70f * FbmN(x * 0.003f + 5f, z * 0.003f, 3);
                    float c = Mathf.Abs(FbmM(wx * 0.0026f, wz * 0.0026f, 4));
                    float cut = 1f - Smooth(0f, 0.11f, c);
                    v -= Terrace(cut * 30f, 4f, 0.6f);
                    v += 0.9f * FbmN(x * 0.03f, z * 0.03f, 3);
                    break;
                }
            }
            v += Roughness(x, z);
            v += PeakField(x, z);
            v += CraterField(x, z) * P.craterK;

            // great mountain ranges: long ridged chains kilometres across
            float chain = Smooth(0.12f, 0.42f, FbmM(x * 0.00045f + 11.3f, z * 0.00045f - 4.1f, 3));
            if (chain > 0f)
            {
                float wxm = x + 260f * FbmN(x * 0.0011f + 2f, z * 0.0011f, 2);
                float wzm = z + 260f * FbmN(x * 0.0011f, z * 0.0011f + 9f, 2);
                float rr = RidgedN(wxm * 0.0016f, wzm * 0.0016f, 6, 2.3f);
                float mass = chain * Mathf.Pow(rr, 1.6f) * P.chainK;
                if (P.style == "craters" || P.style == "canyons") mass = Terrace(mass, P.style == "craters" ? 7f : 9f, 0.65f);
                v += mass;
            }
            if (P.id == "Earth")                                          // an alpine valley: meadows in the middle, a ring of snowy peaks
            {
                float r = Mathf.Sqrt(x * x + z * z);
                float ring = Smooth(1300f, 3600f, r);
                float wxa = x + 300f * FbmN(x * 0.0009f + 7f, z * 0.0009f, 2), wza = z + 300f * FbmN(x * 0.0009f, z * 0.0009f - 3f, 2);
                float jag = RidgedN(wxa * 0.0019f + 1.3f, wza * 0.0019f, 6, 2.2f);
                v += ring * (120f + 330f * Mathf.Pow(jag, 1.5f));
            }
            v += 0.35f * Nn(x * 0.21f, z * 0.21f);                     // fine bumps
            v += Ocean(x, z);

            float flat = P.id == "Earth" ? Smooth(1010f, 1260f, Mathf.Sqrt((x - 100f) * (x - 100f) + z * z))   // Earth: room for the 1.3 km city round the landing site
                                         : Smooth(45f, 110f, Mathf.Sqrt(x * x + z * z)); // the landing site stays flat
            return v * flat + EdgeWall(x, z);
        }

        /// <summary>
        /// Broken, rocky ground: ridges, knolls and lumps tens of metres across. Calm flat stretches are left here
        /// and there (about a third of the land) so there are places to land and walk easily.
        /// </summary>
        static float Roughness(float x, float z)
        {
            float k = P.id == "KeplerAsh" ? 1.0f : P.id == "Cinder" ? 1.25f : P.id == "Umbra" ? 1.1f : P.id == "Glacia" ? 0.7f : P.id == "Verdis" ? 0.75f : 0.6f;
            float flatZone = Smooth(0f, 0.3f, FbmM(x * 0.0014f + 21f, z * 0.0014f - 13f, 3));
            float rough = 1f - flatZone * 0.92f;
            float rr = RidgedN(x * 0.011f + 3f, z * 0.011f - 5f, 4, 1.8f);
            float bumps = FbmN(x * 0.04f + 7f, z * 0.04f, 3);
            float knobs = Mathf.Max(0f, FbmN(x * 0.022f - 3f, z * 0.022f + 8f, 3) - 0.15f) * 14f;
            return k * rough * (10f * (rr - 0.45f) + 2.6f * bumps + knobs);
        }

        static float LavaChannel(float x, float z) => Mathf.Abs(FbmM(x * 0.004f + 2f, z * 0.004f - 3f, 3));

        static float ShoreDist(float x, float z)
        {
            return x * oceanDir.x + z * oceanDir.y - oceanDir.z + 22f * Mathf.Sin(x * 0.013f + ph[2]) + 14f * Mathf.Cos(z * 0.021f + ph[3])
                   + 18f * FbmM(x * 0.006f, z * 0.006f, 3);
        }

        static float Ocean(float x, float z)
        {
            if (!P.ocean) return 0f;
            float t = Mathf.Clamp01((ShoreDist(x, z) + 60f) / 120f);
            return -44f * t * t * (3f - 2f * t);
        }

        static bool Polar(float x, float z)
        {
            if (!P.polar) return false;
            float zp = -P.half * 0.42f;
            return z < zp + 30f * Mathf.Sin(x * 0.013f) + 14f * Mathf.Sin(x * 0.031f + 1f);
        }

        static float EdgeWall(float x, float z)
        {
            float H = P.half;
            float e = Mathf.Pow(Mathf.Pow(Mathf.Abs(x), 6f) + Mathf.Pow(Mathf.Abs(z), 6f), 1f / 6f) - (H - 120f);
            if (e <= 0f) return 0f;
            float r = Mathf.Min(120f, 40f * Mathf.Pow(e / 80f, 1.2f)) * (0.75f + 0.25f * Mathf.Sin(x * 0.021f + z * 0.017f + ph[2]));
            float jag = 0.6f + 0.5f * RidgedN(x * 0.012f, z * 0.012f, 4, 2f);
            return r * jag * 2f;                                       // a little taller than the original: nothing to see beyond it
        }

        /// <summary>Layer weights (ground, patches, cliffs, extra) for one point.</summary>
        static Vector4 Paint(float x, float z, float hgt, float steep)
        {
            float patch = Fbm(x * 0.012f + 3f, z * 0.012f, 3);
            float rock = Smooth(26f, 38f, steep + patch * 6f);
            float alt = Smooth(0.5f - P.altK, 1.1f - P.altK, patch * 0.5f + 0.5f + 0.25f * Fbm(x * 0.05f, z * 0.05f, 2)) * (1f - rock);
            float extra = 0f;
            switch (P.extraMode)
            {
                case "snow":
                {
                    float line = P.snowH + 18f * Fbm(x * 0.01f, z * 0.01f, 3);
                    extra = Smooth(line - 6f, line + 6f, hgt) * (1f - Smooth(40f, 55f, steep) * 0.6f);
                    if (Polar(x, z)) extra = Mathf.Max(extra, 0.95f);
                    break;
                }
                case "lava":
                {
                    float ch = 1f - Smooth(0.012f, 0.04f, LavaChannel(x, z));
                    float low = Smooth(-3f, -9f, hgt);
                    extra = Mathf.Max(ch * Smooth(-0.5f, -2.5f, hgt), low * 0.9f) * (1f - rock);
                    break;
                }
                default:
                    extra = Smooth(-2f, -8f, hgt) * (1f - rock);           // crater floors and sinkholes
                    break;
            }
            if (P.ocean && hgt < P.seaLevel + 3f && P.extraMode != "lava") alt = Mathf.Max(alt, Smooth(P.seaLevel + 3f, P.seaLevel - 2f, hgt));  // muddy shores
            float forest = ForestK(x, z, hgt);                                        // dark, leafy forest floor
            if (forest > 0f) alt = Mathf.Max(alt, forest * 0.75f * (1f - rock));
            if (P.id == "Earth")
            {
                // Earth is green everywhere: grass up the slopes, bare rock only on real cliffs, earth only at the shore
                rock = Smooth(50f, 64f, steep + patch * 4f);
                alt = P.ocean && hgt < P.seaLevel + 3f ? Smooth(P.seaLevel + 3f, P.seaLevel - 2f, hgt) : 0f;
                alt = Mathf.Max(alt, forest * 0.85f) * (1f - rock);        // under the spruce: a dark needle floor (from afar: dark forest)
            }
            alt *= 1f - extra;
            float ground = Mathf.Max(0f, 1f - rock - alt - extra);
            float sum = ground + alt + rock + extra + 1e-5f;
            return new Vector4(ground, alt, rock, extra) / sum;
        }
    }
}
