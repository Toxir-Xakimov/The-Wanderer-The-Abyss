using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Wanderer.EditorTools
{
    /// <summary>
    /// The ship's interior, modelled in Blender (Blender/ShipInterior.blend, exported to Models/ShipInterior.fbx):
    /// three decks in the hexagonal hull joined by a spiral staircase. Deck 1: hangar with the sub ship on its pad,
    /// airlock, power cores, thruster switches. Deck 2: bunks, lockers, galley, med pod, lounge with the planet
    /// hologram. Deck 3: the cockpit - three big windows, a curved dashboard, two seats.
    /// The model carries named markers (SPAWN_, USE_, ANCHOR_, LAMP_); the moving parts are built here at them.
    /// </summary>
    public static partial class PlanetBuilder
    {
        const string InteriorFbx = Root + "/Models/ShipInterior.fbx";

        static Transform FindDeep(Transform t, string name)
        {
            if (t.name == name || t.name.StartsWith(name + ".")) return t;
            foreach (Transform ch in t) { var r = FindDeep(ch, name); if (r != null) return r; }
            return null;
        }

        static Texture2D HazardTexture()
        {
            var t = new Texture2D(64, 64, TextureFormat.RGBA32, true) { name = "Hazard", wrapMode = TextureWrapMode.Repeat };
            var px = new Color[64 * 64];
            for (int y = 0; y < 64; y++)
                for (int x = 0; x < 64; x++)
                    px[y * 64 + x] = ((x + y) / 16) % 2 == 0 ? new Color(0.95f, 0.72f, 0.08f) : new Color(0.06f, 0.06f, 0.06f);
            t.SetPixels(px); t.Apply(true);
            return Save(t, Gen + "/Cabin/HazardTex.asset");
        }

        static InteriorController BuildInterior(ShipController ship, AstronautController pilot)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(InteriorFbx);
            if (prefab == null) { Mark("interior model missing - old cabin"); return BuildInteriorOld(ship, pilot); }
            if (!AssetDatabase.IsValidFolder(Gen + "/Cabin")) AssetDatabase.CreateFolder(Gen, "Cabin");
            boxCount = 0;
            CabinMaterials();
            mPanel.SetColor("_BaseColor", new Color(0.93f, 0.94f, 0.95f)); mPanel.SetFloat("_Smoothness", 0.72f);
            mRib = Lit("CabinRib", new Color(0.16f, 0.17f, 0.18f), 0.65f); mRib.SetFloat("_Metallic", 0.6f);
            mRubber = Lit("CabinRubber", new Color(0.09f, 0.095f, 0.1f), 0.18f);
            mStripGlow = Lit("CabinStripGlow", Color.black, 0.5f, null, null, new Color(1.35f, 1.5f, 1.65f));
            mFloor = Lit("CabinFloorModern", new Color(0.1f, 0.105f, 0.11f), 0.7f); mFloor.SetFloat("_Metallic", 0.3f);
            mSeat = Lit("CabinSeatModern", new Color(0.11f, 0.115f, 0.12f), 0.35f);
            mTrim = Lit("CabinTrimModern", new Color(0.7f, 0.72f, 0.74f), 0.8f); mTrim.SetFloat("_Metallic", 0.9f);
            mBed = Lit("CabinBedModern", new Color(0.55f, 0.58f, 0.62f), 0.2f);
            mReactor = Lit("CabinCoreGlow", new Color(0.02f, 0.08f, 0.1f), 0.8f, null, null, new Color(0.35f, 1.4f, 1.8f));
            mGlass = Lit("CabinGlass", new Color(0.6f, 0.75f, 0.8f), 0.95f);
            mGlass.SetFloat("_Surface", 1f); mGlass.SetFloat("_Blend", 0f);
            mGlass.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); mGlass.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha); mGlass.SetFloat("_ZWrite", 0f);
            mGlass.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); mGlass.renderQueue = 3000;
            mGlass.SetColor("_BaseColor", new Color(0.6f, 0.8f, 0.85f, 0.18f));
            var grate = Lit("CabinGrate", new Color(0.24f, 0.25f, 0.26f), 0.5f); grate.SetFloat("_Metallic", 0.8f);
            var grey = Lit("CabinPanelGrey", new Color(0.52f, 0.54f, 0.57f), 0.45f);
            var accent = Lit("CabinAccent", new Color(0.9f, 0.43f, 0.11f), 0.45f);
            var pipe = Lit("CabinPipe", new Color(0.62f, 0.44f, 0.3f), 0.6f); pipe.SetFloat("_Metallic", 0.9f);
            var hazard = Lit("CabinHazard", Color.white, 0.4f, HazardTexture(), new Vector2(1f, 1f));
            var amber = Lit("CabinGlowAmber", Color.black, 0.5f, null, null, new Color(1.8f, 0.9f, 0.25f));
            var red = Lit("CabinGlowRed", Color.black, 0.5f, null, null, new Color(2f, 0.2f, 0.12f));
            var darkGlass = Lit("CabinDarkGlass", new Color(0.02f, 0.03f, 0.05f), 0.97f);
            var displays = new[]
            {
                ScreenMat("IntDisplay0", 11, new Color(0.35f, 0.85f, 1f)), ScreenMat("IntDisplay1", 12, new Color(1f, 0.75f, 0.35f)),
                ScreenMat("IntDisplay2", 13, new Color(0.4f, 1f, 0.55f)), ScreenMat("IntDisplay3", 14, new Color(0.35f, 0.85f, 1f)),
            };

            // the outside view on the windows: a camera at the ship's nose renders into this while you're inside
            var screenRT = new RenderTexture(1280, 576, 24) { name = "NoseView" };
            Save(screenRT, Gen + "/Cabin/NoseView.renderTexture");
            mScreen = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            mScreen.SetTexture("_BaseMap", screenRT);
            mScreen.SetColor("_BaseColor", new Color(1.05f, 1.05f, 1.05f));
            Save(mScreen, Gen + "/Cabin/NoseScreen.mat");

            var root = new GameObject("Ship cabin");
            root.transform.position = CabinAt;
            var c = root.transform;
            var holder = new GameObject("Interior model").transform;
            holder.SetParent(c, false);
            var model = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            PrefabUtility.UnpackPrefabInstance(model, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            model.transform.SetParent(holder, false);
            model.transform.localPosition = Vector3.zero;

            // line it up: the AXIS_Front marker must end up ahead (+Z), AXIS_Right to the right (+X)
            var front = FindDeep(model.transform, "AXIS_Front"); var right = FindDeep(model.transform, "AXIS_Right");
            if (front != null && right != null)
            {
                Vector3 f = c.InverseTransformPoint(front.position); f.y = 0f;
                holder.localRotation = Quaternion.AngleAxis(Vector3.SignedAngle(f, Vector3.forward, Vector3.up), Vector3.up);
                if (c.InverseTransformPoint(right.position).x < 0f) holder.localScale = new Vector3(-1f, 1f, 1f);
                Mark("interior axes: front " + c.InverseTransformPoint(front.position) + " right " + c.InverseTransformPoint(right.position));
            }

            // materials by name, colliders on the structure
            var byName = new Dictionary<string, Material>
            {
                { "INT_PanelGrey", grey }, { "INT_Panel", mPanel }, { "INT_Rib", mRib }, { "INT_Floor", mFloor }, { "INT_Grate", grate },
                { "INT_Trim", mTrim }, { "INT_Rubber", mRubber }, { "INT_Seat", mSeat }, { "INT_Fabric", mBed }, { "INT_Accent", accent },
                { "INT_Hazard", hazard }, { "INT_Pipe", pipe }, { "INT_Glass", mGlass }, { "INT_GlowWhite", mStripGlow }, { "INT_GlowCyan", mGlowBlue },
                { "INT_GlowAmber", amber }, { "INT_GlowRed", red }, { "INT_Core", mReactor }, { "INT_Window", mScreen },
            };
            int disp = 0;
            foreach (var r in model.GetComponentsInChildren<MeshRenderer>(true))
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    string n = mats[i] != null ? mats[i].name : "";
                    if (n.StartsWith("INT_Display")) { mats[i] = displays[disp++ % displays.Length]; continue; }
                    if (n.StartsWith("INT_Window") && !(r.name.StartsWith("Detail_Window") || r.name.StartsWith("Detail_Porthole"))) { mats[i] = darkGlass; continue; }
                    foreach (var kv in byName) if (n.StartsWith(kv.Key)) { mats[i] = kv.Value; break; }
                }
                r.sharedMaterials = mats;
                bool glow = r.name.Contains("Light") || r.name.Contains("LED") || r.name.Contains("Glow");
                r.shadowCastingMode = glow || r.name.StartsWith("Detail_Window") ? ShadowCastingMode.Off : ShadowCastingMode.On;
                if (r.name.StartsWith("Struct_")) { var mc = r.gameObject.AddComponent<MeshCollider>(); mc.sharedMesh = r.GetComponent<MeshFilter>().sharedMesh; }
                r.gameObject.isStatic = true;
            }

            Vector3 At(string name, Vector3 fallback)
            {
                var t = FindDeep(model.transform, name);
                if (t == null) { Mark("interior marker missing: " + name); return fallback; }
                return c.InverseTransformPoint(t.position);
            }
            Transform Frame(string name, Vector3 at)
            {
                Vector3 inward = new Vector3(-at.x, 0f, -at.z).normalized;
                var fr = new GameObject(name).transform; fr.SetParent(c, false);
                fr.localPosition = at; fr.localRotation = Quaternion.LookRotation(inward, Vector3.up);
                return fr;
            }
            Transform Spawn(string name, Vector3 at, Vector3 look)
            {
                var s = new GameObject(name).transform; s.SetParent(c, false);
                s.localPosition = at;
                Vector3 d = look - at; d.y = 0f;
                s.localRotation = Quaternion.LookRotation(d.sqrMagnitude > 0.01f ? d : Vector3.forward, Vector3.up);
                return s;
            }

            // ---- deck 1: airlock, the sub ship, thruster switches
            Vector3 airAt = At("SPAWN_Airlock", new Vector3(-2.6f, 0.1f, -1.5f));
            var airSpawn = Spawn("Airlock spawn", airAt, new Vector3(0f, airAt.y, 0f));
            Use(c, "airlock", "Go outside (airlock)", At("USE_airlock", airAt + Vector3.up), 1.7f);

            Vector3 subAt = At("ANCHOR_SubShip", new Vector3(0f, 0.08f, 1.1f));
            var parked = new GameObject("Sub ship (parked)");
            parked.transform.SetParent(c, false);
            parked.transform.localPosition = subAt;
            parked.transform.localRotation = Quaternion.identity;                   // nose to the hangar door
            parked.transform.localScale = Vector3.one * 0.55f;
            Transform pEx; Light pLight;
            VanguardModel(parked.transform, out pEx, out pLight);
            pEx.gameObject.SetActive(false); pLight.enabled = false;
            var pc = parked.AddComponent<BoxCollider>(); pc.center = new Vector3(0f, 1.1f, 0f); pc.size = new Vector3(1.9f, 1.3f, 7.4f);
            Use(c, "rover", "Launch the sub ship", At("USE_rover", subAt + new Vector3(0f, 1.2f, -2.4f)), 1.9f);
            var garageSpawn = Spawn("Garage spawn", At("SPAWN_Garage", new Vector3(1.8f, 0.1f, -1.2f)), subAt);

            var sw = Frame("Thruster switches", At("ANCHOR_Switches", new Vector3(3.75f, 0f, -2.17f)));
            var levers = new Transform[2]; var lamps = new Renderer[2];
            string[] lbl = { "Main thrusters", "Power thrusters" }; string[] kinds = { "main", "power" };
            for (int i = 0; i < 2; i++)
            {
                float x = i == 0 ? -0.75f : 0.75f;
                Box(sw, "Switch cabinet", new Vector3(x, 1.1f, 0.22f), new Vector3(1.1f, 2.2f, 0.36f), mRib);
                Box(sw, "Switch plate", new Vector3(x, 1.2f, 0.41f), new Vector3(0.6f, 0.7f, 0.04f), mDark, false);
                Box(sw, "Gauge", new Vector3(x, 1.8f, 0.41f), new Vector3(0.6f, 0.35f, 0.03f), ScreenMat("Gauge" + i, 41 + i, new Color(1f, 0.7f, 0.3f)), false);
                var mount = new GameObject("Lever mount").transform; mount.SetParent(sw, false);
                mount.localPosition = new Vector3(x, 1.15f, 0.44f); mount.localRotation = Quaternion.Euler(0f, 90f, 0f);
                var pivot = new GameObject("Lever").transform; pivot.SetParent(mount, false);
                Prop(pivot, "Lever arm", Cube, mPanel, new Vector3(-0.2f, 0f, 0f), Vector3.zero, new Vector3(0.4f, 0.05f, 0.05f));
                Prop(pivot, "Lever knob", Ball, mTrim, new Vector3(-0.42f, 0f, 0f), Vector3.zero, Vector3.one * 0.11f);
                levers[i] = pivot;
                lamps[i] = Prop(sw, "Switch lamp", Ball, mLampOn, new Vector3(x + 0.22f, 1.5f, 0.42f), Vector3.zero, Vector3.one * 0.09f).GetComponent<Renderer>();
                var u = Use(sw, kinds[i], lbl[i], new Vector3(x, 1.2f, 0.85f), 1.5f);
            }

            // ---- deck 2: lockers (their doors swing open), bunks, the hologram table
            var lk = Frame("Lockers", At("ANCHOR_Lockers", new Vector3(-3.75f, 3.6f, -2.17f)));
            var doors = new List<Transform>();
            for (int k = 0; k < 3; k++)
            {
                float x = (k - 1) * 0.82f;
                Box(lk, "Locker", new Vector3(x, 1.05f, 0.32f), new Vector3(0.78f, 2.1f, 0.6f), mRib);
                Box(lk, "Locker light", new Vector3(x, 2.08f, 0.63f), new Vector3(0.7f, 0.02f, 0.02f), mStripGlow, false);
                var hinge = new GameObject("Locker door hinge").transform;
                hinge.SetParent(lk, false); hinge.localPosition = new Vector3(x - 0.39f, 1.05f, 0.64f);
                var door = Box(hinge, "Locker door", new Vector3(0.39f, 0f, 0f), new Vector3(0.76f, 2.0f, 0.04f), mPanel, false);
                Prop(door.transform, "Handle", Cube, mGlowBlue, new Vector3(0.32f, 0.1f, 0.03f), Vector3.zero, new Vector3(0.02f, 0.5f, 0.02f));
                doors.Add(hinge);
                for (int s = 0; s < 3; s++)
                    Prop(lk, "Supplies", Cube, s == 0 ? mTrim : s == 1 ? mBed : mGlowBlue, new Vector3(x, 0.45f + s * 0.6f, 0.32f), new Vector3(0f, k * 20f, 0f), new Vector3(0.4f, 0.25f, 0.35f));
            }
            Use(lk, "locker", "Open the luggage", new Vector3(0f, 1.2f, 0.95f), 1.8f);
            Use(c, "bunk", "Sleep until morning", At("USE_bunk", new Vector3(-2.6f, 4.6f, 1.5f)), 1.8f);

            Vector3 ho = At("ANCHOR_Holo", new Vector3(0.6f, 3.6f, 0.9f));
            Prop(c, "Table", CylMesh, mRib, ho + new Vector3(0f, 0.37f, 0f), Vector3.zero, new Vector3(0.14f, 0.37f, 0.14f), true);
            Prop(c, "Table top", CylMesh, mDark, ho + new Vector3(0f, 0.76f, 0f), Vector3.zero, new Vector3(1.1f, 0.03f, 1.1f), true);
            Prop(c, "Holo emitter", CylMesh, mGlowBlue, ho + new Vector3(0f, 0.8f, 0f), Vector3.zero, new Vector3(0.5f, 0.01f, 0.5f));
            var holo = Prop(c, "Planet hologram", Save(UVSphere(48, 24), Gen + "/Cabin/HoloGlobe.asset"), mHolo, ho + new Vector3(0f, 1.32f, 0f), Vector3.zero, Vector3.one * 0.34f);
            holo.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            var holoLight = new GameObject("Holo light"); holoLight.transform.SetParent(c, false); holoLight.transform.localPosition = ho + new Vector3(0f, 1.3f, 0f);
            var hl = holoLight.AddComponent<Light>(); hl.type = LightType.Point; hl.color = new Color(0.3f, 0.8f, 1f); hl.range = 3f; hl.intensity = 0.8f;

            // ---- deck 3: the pilot seats and a throttle on the centre console
            Vector3 seatAt = At("SPAWN_Seat", new Vector3(0f, 7.3f, 0.4f));
            var seatSpawn = Spawn("Seat spawn", seatAt, seatAt + Vector3.forward);
            Use(c, "seat", "Take the controls", At("USE_seat", new Vector3(0f, 8.4f, 1.0f)), 1.9f);
            Vector3 th = At("ANCHOR_Throttle", new Vector3(0f, 8.04f, 1.25f));
            Prop(c, "Throttle", Cube, mRib, th + new Vector3(0f, 0.1f, 0f), new Vector3(-20f, 0f, 0f), new Vector3(0.06f, 0.2f, 0.06f));
            Prop(c, "Throttle grip", Ball, mTrim, th + new Vector3(0f, 0.2f, -0.03f), Vector3.zero, new Vector3(0.1f, 0.07f, 0.12f));

            // ---- lights at the model's lamp markers
            for (int i = 1; i <= 8; i++)
            {
                var t = FindDeep(model.transform, "LAMP_" + i);
                if (t == null) continue;
                Vector3 p = c.InverseTransformPoint(t.position);
                var lg = new GameObject("Lamp " + i); lg.transform.SetParent(c, false); lg.transform.localPosition = p;
                var l = lg.AddComponent<Light>(); l.type = LightType.Point; l.range = 9f; l.intensity = 1.7f;
                l.color = i % 2 == 1 ? new Color(1f, 0.95f, 0.88f) : new Color(0.85f, 0.93f, 1f);
                l.shadows = i % 2 == 1 ? LightShadows.Soft : LightShadows.None;
            }
            // hide the markers' clutter (empties stay as transforms)
            var probeGo = new GameObject("Cabin reflections"); probeGo.transform.SetParent(c, false); probeGo.transform.localPosition = new Vector3(0f, 5f, 0f);
            var probe = probeGo.AddComponent<ReflectionProbe>();
            probe.mode = ReflectionProbeMode.Realtime; probe.refreshMode = ReflectionProbeRefreshMode.OnAwake;
            probe.timeSlicingMode = ReflectionProbeTimeSlicingMode.AllFacesAtOnce;
            probe.size = new Vector3(10.5f, 13f, 10.5f); probe.resolution = 128; probe.boxProjection = true;

            // the window view: a camera at the ship's cockpit windows, rendering only while you are inside
            var nose = new GameObject("Nose camera");
            nose.transform.SetParent(ship.transform, false);
            nose.transform.localPosition = new Vector3(0f, 18.4f, 2.75f);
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
    }
}
