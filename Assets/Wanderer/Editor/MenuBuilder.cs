using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Wanderer.EditorTools
{
    /// <summary>Wanderer > Build Main Menu: the title screen's backdrop, like the original (Earth, its clouds, the Moon and your ship).</summary>
    public static partial class PlanetBuilder
    {
        static readonly PlanetDef MenuDef = new PlanetDef { id = "Menu", scene = "Menu" };

        [MenuItem("Wanderer/Build Main Menu")]
        public static void BuildMenu()
        {
            P = MenuDef;
            EnsureFolders();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.skybox = null;
            RenderSettings.fog = false;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.025f, 0.03f, 0.045f);

            var sunGo = new GameObject("Sunlight");
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional; sun.color = new Color(1f, 0.96f, 0.88f); sun.intensity = 2.3f; sun.shadows = LightShadows.Soft;
            // sunlight from the right and a little behind Earth: a lit crescent side, a soft terminator, city lights on the dark side
            sunGo.transform.rotation = Quaternion.LookRotation(new Vector3(-0.8f, -0.12f, 0.6f));
            RenderSettings.sun = sun;

            // Earth (the Blender-painted 2303 maps), low on the left of the screen
            var earth = new GameObject("Earth");
            earth.transform.position = new Vector3(-260f, -250f, 620f);
            earth.transform.rotation = Quaternion.Euler(18f, 0f, -12f);
            var sphere = PlanetSphere();
            DressPlanet(earth.transform, "earth", 420f, sphere);
            var spin = earth.AddComponent<Spin>(); spin.degreesPerSecond = new Vector3(0f, 0.8f, 0f);

            // the Moon, small and far
            var moon = new GameObject("Moon");
            moon.transform.position = new Vector3(380f, 170f, 1500f);
            DressPlanet(moon.transform, "kepler", 60f, sphere);       // shares Kepler-Ash's materials, so no tint here

            // your ship, drifting in front of Earth
            var ship = new GameObject("Ship");
            ship.transform.position = new Vector3(-14f, 6f, 125f);
            ship.transform.rotation = Quaternion.Euler(-20f, -128f, 62f);      // Explorer-01 drifting, tipped over
            var shipModel = new GameObject("Model").transform;
            shipModel.SetParent(ship.transform, false);
            shipModel.localPosition = new Vector3(0f, -ExplorerHeight * 0.5f, 0f);    // turn about its middle
            Transform flame; Light fl;
            ShipModel(shipModel, out flame, out fl);
            shipModel.GetComponent<LegRig>().startFolded = true;                    // legs stowed away from the ground
            if (flame != null) flame.gameObject.SetActive(false);
            var drift = ship.AddComponent<Spin>(); drift.degreesPerSecond = new Vector3(0f, 2.5f, 0f); drift.bob = 0.6f;

            // stars
            var starShader = Shader.Find("Wanderer/Stars");
            if (starShader != null)
            {
                var starMat = Save(new Material(starShader), Gen + "/Stars.mat");
                starMat.SetFloat("_Fade", 1f); starMat.SetFloat("_Brightness", 4f);
                var sg = new GameObject("Star dome");
                sg.transform.localScale = Vector3.one * 5000f;
                sg.AddComponent<MeshFilter>().sharedMesh = Save(StarMesh(), Gen + "/StarMesh.asset");
                var smr = sg.AddComponent<MeshRenderer>(); smr.sharedMaterial = starMat; smr.shadowCastingMode = ShadowCastingMode.Off;
            }

            var camGo = new GameObject("Menu camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.black;
            cam.nearClipPlane = 0.3f; cam.farClipPlane = 8000f; cam.fieldOfView = 55f;
            camGo.AddComponent<AudioListener>();
            var cd = cam.GetUniversalAdditionalCameraData();
            cd.renderPostProcessing = true; cd.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            camGo.AddComponent<Spin>().sway = 1.2f;

            BuildVolume();
            string path = Root + "/Scenes/Menu.unity";
            EditorSceneManager.SaveScene(scene, path);
            var list = new System.Collections.Generic.List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            list.RemoveAll(s => s.path == path);
            list.Insert(0, new EditorBuildSettingsScene(path, true));       // the game starts on the title screen
            EditorBuildSettings.scenes = list.ToArray();
            Debug.Log("[Wanderer] Menu built: " + path);
        }
    }
}
