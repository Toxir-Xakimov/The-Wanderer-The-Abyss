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
            sunGo.transform.rotation = Quaternion.Euler(12f, -30f, 0f);
            RenderSettings.sun = sun;

            // Earth, low on the left of the screen, with clouds and a blue rim
            var earth = new GameObject("Earth");
            earth.transform.position = new Vector3(-260f, -250f, 620f);
            earth.transform.rotation = Quaternion.Euler(18f, 0f, -12f);
            var surface = Lit("MenuEarth", Color.white, 0.35f, AssetDatabase.LoadAssetAtPath<Texture2D>(Tex + "/earth.png"), Vector2.one);
            Part(earth.transform, "Surface", globeMesh(), surface, Vector3.zero, Vector3.zero, Vector3.one * 420f).GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            var cm = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            cm.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Tex + "/earth_clouds.png"));
            cm.SetFloat("_Surface", 1f); cm.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha); cm.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            cm.SetFloat("_ZWrite", 0f); cm.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); cm.SetOverrideTag("RenderType", "Transparent");
            cm.renderQueue = (int)RenderQueue.Transparent - 10;
            Save(cm, Gen + "/MenuClouds.mat");
            var clouds = Part(earth.transform, "Clouds", globeMesh(), cm, Vector3.zero, Vector3.zero, Vector3.one * 425f);
            clouds.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            var airShader = Shader.Find("Wanderer/Atmosphere");
            if (airShader != null)
            {
                var am = new Material(airShader); am.SetColor("_Color", new Color(0.4f, 0.65f, 1f));
                Save(am, Gen + "/MenuAir.mat");
                Part(earth.transform, "Atmosphere", globeMesh(), am, Vector3.zero, Vector3.zero, Vector3.one * 438f).GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            }
            var spin = earth.AddComponent<Spin>(); spin.degreesPerSecond = new Vector3(0f, 1.2f, 0f);
            clouds.AddComponent<Spin>().degreesPerSecond = new Vector3(0f, 0.5f, 0f);

            // the Moon, small and far
            var moonMat = Lit("MenuMoon", new Color(0.7f, 0.68f, 0.66f), 0.1f, AssetDatabase.LoadAssetAtPath<Texture2D>(Tex + "/planet2_ash_1_28_14.png"), Vector2.one);
            moonMat.SetColor("_BaseColor", new Color(0.62f, 0.62f, 0.64f));
            Part(null, "Moon", globeMesh(), moonMat, new Vector3(380f, 170f, 1500f), Vector3.zero, Vector3.one * 60f).GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;

            // your ship, drifting in front of Earth
            var ship = new GameObject("Ship");
            ship.transform.position = new Vector3(-9f, 1.5f, 60f);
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
