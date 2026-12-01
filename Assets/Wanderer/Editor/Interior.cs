using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Wanderer.EditorTools
{
    /// <summary>
    /// The ship's cabin (the original's layout, 23 m long) and the rover.
    /// The cabin is its own space: you step into it through the airlock, and the cockpit screen shows the live
    /// view from the ship's nose.
    /// </summary>
    public static partial class PlanetBuilder
    {
        static readonly Vector3 CabinAt = new Vector3(0f, -6000f, 0f);
        const float CabW = 2.3f, CabH = 2.8f, CabZ0 = -11.5f, CabZ1 = 11.5f;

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

        /// <summary>Bulkhead across the cabin at z with a doorway in the middle.</summary>
        static void Bulkhead(Transform c, float z)
        {
            float door = 0.62f, doorH = 2.15f;
            Box(c, "Bulkhead", new Vector3(-(CabW + door) * 0.5f, CabH * 0.5f, z), new Vector3(CabW - door, CabH, 0.2f), mPanel);
            Box(c, "Bulkhead", new Vector3((CabW + door) * 0.5f, CabH * 0.5f, z), new Vector3(CabW - door, CabH, 0.2f), mPanel);
            Box(c, "Bulkhead top", new Vector3(0f, (doorH + CabH) * 0.5f, z), new Vector3(door * 2f, CabH - doorH, 0.2f), mPanel);
            Box(c, "Door frame", new Vector3(-door - 0.04f, doorH * 0.5f, z), new Vector3(0.1f, doorH, 0.3f), mTrim, false);
            Box(c, "Door frame", new Vector3(door + 0.04f, doorH * 0.5f, z), new Vector3(0.1f, doorH, 0.3f), mTrim, false);
            Box(c, "Door frame", new Vector3(0f, doorH + 0.04f, z), new Vector3(door * 2f + 0.18f, 0.1f, 0.3f), mTrim, false);
        }

        static InteriorController BuildInterior(ShipController ship, AstronautController pilot)
        {
            if (!AssetDatabase.IsValidFolder(Gen + "/Cabin")) AssetDatabase.CreateFolder(Gen, "Cabin");
            boxCount = 0;
            CabinMaterials();
            var root = new GameObject("Ship cabin");
            root.transform.position = CabinAt;
            var c = root.transform;

            // shell
            float L = CabZ1 - CabZ0, mid = (CabZ0 + CabZ1) * 0.5f;
            Box(c, "Floor", new Vector3(0f, -0.1f, mid), new Vector3(CabW * 2f + 0.4f, 0.2f, L + 0.4f), mFloor, true, 1f);
            Box(c, "Ceiling", new Vector3(0f, CabH + 0.1f, mid), new Vector3(CabW * 2f + 0.4f, 0.2f, L + 0.4f), mPanel);
            Box(c, "Wall L", new Vector3(-CabW - 0.1f, CabH * 0.5f, mid), new Vector3(0.2f, CabH, L), mPanel);
            Box(c, "Wall R", new Vector3(CabW + 0.1f, CabH * 0.5f, mid), new Vector3(0.2f, CabH, L), mPanel);
            Box(c, "Rear ramp", new Vector3(0f, CabH * 0.5f, CabZ0 - 0.1f), new Vector3(CabW * 2f, CabH, 0.2f), mHazard, true, 1f);
            Box(c, "Nose wall", new Vector3(0f, CabH * 0.5f, CabZ1 + 0.1f), new Vector3(CabW * 2f, CabH, 0.2f), mDark);
            Box(c, "Trim L", new Vector3(-CabW + 0.02f, 1.0f, mid), new Vector3(0.05f, 0.08f, L), mTrim, false);
            Box(c, "Trim R", new Vector3(CabW - 0.02f, 1.0f, mid), new Vector3(0.05f, 0.08f, L), mTrim, false);
            Box(c, "Ceiling light strip", new Vector3(0f, CabH - 0.02f, mid), new Vector3(0.25f, 0.04f, L - 1f), Lit("CabinStrip", Color.black, 0.5f, null, null, new Color(1.6f, 1.6f, 1.5f)), false);

            // rooms: garage | engine room | crew deck | cockpit
            Bulkhead(c, -6.2f);
            Bulkhead(c, -1.6f);
            Bulkhead(c, 7.0f);

            // ---- cockpit
            var screenRT = new RenderTexture(1280, 576, 24) { name = "NoseView" };
            Save(screenRT, Gen + "/Cabin/NoseView.renderTexture");
            mScreen = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            mScreen.SetTexture("_BaseMap", screenRT);
            mScreen.SetColor("_BaseColor", new Color(1.05f, 1.05f, 1.05f));
            Save(mScreen, Gen + "/Cabin/NoseScreen.mat");
            Box(c, "Console", new Vector3(0f, 0.5f, 10.9f), new Vector3(CabW * 2f, 1.0f, 1.0f), mDark);
            Prop(c, "View screen", Resources.GetBuiltinResource<Mesh>("Quad.fbx"), mScreen, new Vector3(0f, 1.78f, 11.36f), Vector3.zero, new Vector3(4.2f, 1.9f, 1f))
                .GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            Box(c, "Screen frame", new Vector3(0f, 0.8f, 11.38f), new Vector3(4.4f, 0.08f, 0.06f), mTrim, false);
            Box(c, "Screen frame", new Vector3(0f, 2.76f, 11.38f), new Vector3(4.4f, 0.08f, 0.06f), mTrim, false);
            for (int i = 0; i < 14; i++)                                  // console buttons
                Prop(c, "Button", Cube, i % 3 == 0 ? mLampOn : i % 3 == 1 ? mGlowBlue : mGlowOrange,
                     new Vector3(-1.9f + i * 0.29f, 1.02f, 10.55f + (i % 2) * 0.18f), Vector3.zero, new Vector3(0.12f, 0.03f, 0.08f));
            foreach (float x in new[] { -0.85f, 0.85f })
            {
                Box(c, "Seat", new Vector3(x, 0.45f, 9.4f), new Vector3(0.8f, 0.18f, 0.8f), mSeat);
                Box(c, "Seat back", new Vector3(x, 1.0f, 9.02f), new Vector3(0.8f, 1.0f, 0.14f), mSeat, false);
                Box(c, "Seat post", new Vector3(x, 0.2f, 9.4f), new Vector3(0.18f, 0.4f, 0.18f), mDark, false);
            }
            Use(c, "seat", "Take the controls", new Vector3(0f, 1.2f, 9.4f), 1.9f);
            var seatSpawn = new GameObject("Seat spawn").transform;
            seatSpawn.SetParent(c, false); seatSpawn.localPosition = new Vector3(0f, 0.1f, 8.3f); seatSpawn.localRotation = Quaternion.identity;
            Lamp(c, new Vector3(0f, CabH - 0.08f, 9f), new Color(0.75f, 0.88f, 1f), 7f, 2.2f);

            // ---- crew deck: airlock (left), lockers (left), bunks (right), table with the planet hologram
            Box(c, "Airlock door", new Vector3(-CabW + 0.06f, 1.05f, 0.4f), new Vector3(0.1f, 2.1f, 1.3f), mDark, false);
            Box(c, "Airlock frame", new Vector3(-CabW + 0.08f, 1.05f, 0.4f), new Vector3(0.08f, 2.3f, 1.5f), mHazard, false, 0.5f);
            Prop(c, "Airlock light", Cube, mLampOn, new Vector3(-CabW + 0.12f, 2.3f, 0.4f), Vector3.zero, new Vector3(0.05f, 0.1f, 0.4f));
            Use(c, "airlock", "Go outside (airlock)", new Vector3(-CabW + 0.3f, 1.2f, 0.4f), 1.6f);
            var airSpawn = new GameObject("Airlock spawn").transform;
            airSpawn.SetParent(c, false); airSpawn.localPosition = new Vector3(-1.2f, 0.1f, 0.4f); airSpawn.localRotation = Quaternion.Euler(0f, 90f, 0f);

            var doors = new List<Transform>();
            for (int k = 0; k < 3; k++)
            {
                float z = 3.6f + k * 0.85f;
                Box(c, "Locker", new Vector3(-CabW + 0.3f, 1.05f, z), new Vector3(0.6f, 2.1f, 0.8f), mDark);
                var hinge = new GameObject("Locker door hinge").transform;
                hinge.SetParent(c, false); hinge.localPosition = new Vector3(-CabW + 0.62f, 1.05f, z - 0.4f);
                var door = Box(hinge, "Locker door", new Vector3(0f, 0f, 0.4f), new Vector3(0.04f, 2.0f, 0.78f), mPanel, false);
                Prop(door.transform, "Handle", Cube, mTrim, new Vector3(0.04f, 0.1f, 0.3f), Vector3.zero, new Vector3(0.04f, 0.3f, 0.04f));
                doors.Add(hinge);
                for (int s = 0; s < 3; s++)                                   // supplies on the shelves
                    Prop(c, "Supplies", Cube, s == 0 ? mTrim : s == 1 ? mBed : mGlowBlue,
                         new Vector3(-CabW + 0.3f, 0.45f + s * 0.6f, z), new Vector3(0f, k * 20f, 0f), new Vector3(0.35f, 0.25f, 0.4f));
            }
            Use(c, "locker", "Open the luggage", new Vector3(-CabW + 0.8f, 1.2f, 4.45f), 1.8f);

            foreach (float y in new[] { 0.45f, 1.55f })
            {
                Box(c, "Bunk", new Vector3(CabW - 0.45f, y, 4.7f), new Vector3(0.9f, 0.25f, 2.1f), mDark);
                Box(c, "Mattress", new Vector3(CabW - 0.45f, y + 0.18f, 4.7f), new Vector3(0.8f, 0.12f, 1.95f), mBed, false);
                Box(c, "Pillow", new Vector3(CabW - 0.45f, y + 0.29f, 5.45f), new Vector3(0.6f, 0.1f, 0.35f), Lit("Pillow" + y, new Color(0.85f, 0.87f, 0.9f), 0.05f), false);
            }
            Use(c, "bunk", "Sleep until morning", new Vector3(CabW - 0.9f, 1.0f, 4.7f), 1.7f);

            Prop(c, "Table", CylMesh, mDark, new Vector3(1.0f, 0.4f, 1.6f), Vector3.zero, new Vector3(0.9f, 0.4f, 0.9f), true);
            Prop(c, "Holo emitter", CylMesh, mGlowBlue, new Vector3(1.0f, 0.81f, 1.6f), Vector3.zero, new Vector3(0.6f, 0.01f, 0.6f));
            var holo = Prop(c, "Planet hologram", Save(UVSphere(48, 24), Gen + "/Cabin/HoloGlobe.asset"), mHolo, new Vector3(1.0f, 1.35f, 1.6f), new Vector3(0f, 0f, 0f), Vector3.one * 0.32f);
            holo.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            var holoLight = new GameObject("Holo light"); holoLight.transform.SetParent(c, false); holoLight.transform.localPosition = new Vector3(1.0f, 1.3f, 1.6f);
            var hl = holoLight.AddComponent<Light>(); hl.type = LightType.Point; hl.color = new Color(0.3f, 0.8f, 1f); hl.range = 3f; hl.intensity = 0.8f;
            Lamp(c, new Vector3(0f, CabH - 0.08f, 3.2f), new Color(1f, 0.93f, 0.82f), 9f, 2.4f, true);

            // ---- engine room: reactor cores (left), the two thruster switches (right)
            foreach (float z in new[] { -2.8f, -4.9f })
            {
                Prop(c, "Reactor", CylMesh, mDark, new Vector3(-1.55f, 1.2f, z), Vector3.zero, new Vector3(1.0f, 1.2f, 1.0f), true);
                Prop(c, "Reactor glow", CylMesh, mGlowOrange, new Vector3(-1.55f, 1.2f, z), Vector3.zero, new Vector3(1.04f, 0.12f, 1.04f));
                Prop(c, "Reactor glow", CylMesh, mGlowOrange, new Vector3(-1.55f, 1.8f, z), Vector3.zero, new Vector3(1.04f, 0.05f, 1.04f));
            }
            Prop(c, "Pipe", CylMesh, mTrim, new Vector3(-1.55f, 2.6f, -3.85f), new Vector3(90f, 0f, 0f), new Vector3(0.18f, 1.6f, 0.18f));
            var levers = new Transform[2]; var lamps = new Renderer[2];
            string[] lbl = { "Main thrusters", "Power thrusters" }; string[] kinds = { "main", "power" };
            for (int i = 0; i < 2; i++)
            {
                float z = -2.6f - i * 2.0f;
                Box(c, "Switch plate", new Vector3(CabW - 0.05f, 1.2f, z), new Vector3(0.06f, 0.7f, 0.5f), mDark, false);
                var pivot = new GameObject("Lever").transform;
                pivot.SetParent(c, false); pivot.localPosition = new Vector3(CabW - 0.1f, 1.15f, z);
                Prop(pivot, "Lever arm", Cube, mPanel, new Vector3(-0.2f, 0f, 0f), Vector3.zero, new Vector3(0.4f, 0.05f, 0.05f));
                Prop(pivot, "Lever knob", Ball, mTrim, new Vector3(-0.42f, 0f, 0f), Vector3.zero, Vector3.one * 0.11f);
                levers[i] = pivot;
                lamps[i] = Prop(c, "Switch lamp", Ball, mLampOn, new Vector3(CabW - 0.08f, 1.72f, z), Vector3.zero, Vector3.one * 0.13f).GetComponent<Renderer>();
                Use(c, kinds[i], lbl[i], new Vector3(CabW - 0.5f, 1.2f, z), 1.5f);
            }
            Lamp(c, new Vector3(0f, CabH - 0.08f, -3.9f), new Color(1f, 0.72f, 0.45f), 7f, 2f);
            var coreLight = new GameObject("Reactor light"); coreLight.transform.SetParent(c, false); coreLight.transform.localPosition = new Vector3(-1.2f, 1.3f, -3.85f);
            var cl = coreLight.AddComponent<Light>(); cl.type = LightType.Point; cl.color = new Color(1f, 0.55f, 0.2f); cl.range = 4f; cl.intensity = 1.6f;

            // ---- garage: the parked rover, the rear ramp
            var garageRover = new GameObject("Parked rover");
            garageRover.transform.SetParent(c, false);
            garageRover.transform.localPosition = new Vector3(0f, 0f, -8.9f);
            RoverModel(garageRover.transform, false);
            foreach (var r in garageRover.GetComponentsInChildren<MeshRenderer>()) r.shadowCastingMode = ShadowCastingMode.On;
            Box(garageRover.transform, "Rover blocker", new Vector3(0f, 1f, 0f), new Vector3(2.4f, 2f, 4.2f), mPanel, true).GetComponent<MeshRenderer>().enabled = false;
            Use(c, "rover", "Drive the rover out (rear ramp)", new Vector3(0f, 1.2f, -6.7f), 1.8f);
            var garageSpawn = new GameObject("Garage spawn").transform;
            garageSpawn.SetParent(c, false); garageSpawn.localPosition = new Vector3(0f, 0.1f, -5.6f); garageSpawn.localRotation = Quaternion.identity;
            Lamp(c, new Vector3(0f, CabH - 0.08f, -8.8f), new Color(1f, 0.95f, 0.85f), 8f, 2f);

            // the cockpit screen: a camera in the ship's nose, rendering only while you are inside
            var nose = new GameObject("Nose camera");
            nose.transform.SetParent(ship.transform, false);
            nose.transform.localPosition = new Vector3(0f, 15.2f, 1.6f);
            nose.transform.localRotation = Quaternion.Euler(4f, 0f, 0f);
            var ncam = nose.AddComponent<Camera>();
            ncam.targetTexture = screenRT;
            ncam.fieldOfView = 62f; ncam.nearClipPlane = 0.3f; ncam.farClipPlane = 6000f;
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
            ic.garageRover = garageRover;
            ic.noseCam = ncam;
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

        static RoverController BuildRover(ShipController ship, AstronautController pilot)
        {
            var go = new GameObject("Rover");
            go.transform.position = ship.transform.position + new Vector3(10f, 0f, 0f);
            var wheels = RoverModel(go.transform, true);
            foreach (float x in new[] { -0.6f, 0.6f })
            {
                var hl = new GameObject("Headlight beam");
                hl.transform.SetParent(go.transform, false);
                hl.transform.localPosition = new Vector3(x, 1.0f, 2.1f);
                hl.transform.localRotation = Quaternion.Euler(8f, 0f, 0f);
                var l = hl.AddComponent<Light>();
                l.type = LightType.Spot; l.range = 45f; l.spotAngle = 60f; l.innerSpotAngle = 30f; l.intensity = 25f; l.color = new Color(1f, 0.96f, 0.88f);
                l.shadows = LightShadows.None;
            }
            var camGo = new GameObject("Rover camera");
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
            rc.pilot = pilot; rc.ship = ship; rc.cam = cam; rc.wheels = wheels; rc.motor = motor;
            return rc;
        }
    }
}
