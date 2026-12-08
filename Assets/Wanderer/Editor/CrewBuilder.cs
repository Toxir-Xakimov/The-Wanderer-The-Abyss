using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Wanderer.EditorTools
{
    /// <summary>
    /// The three crew bodies for the game (Resources/Crew/Crew0..2): the film's Blender astronauts with each one's
    /// stripe colour - Holfield blue, Nalton red, Winston yellow - the suit walk, a CrewMember brain and a helmet lamp.
    /// </summary>
    public static partial class CutsceneBuilder
    {
        [MenuItem("Wanderer/Build Crew")]
        public static void BuildCrew()
        {
            const string outDir = Root + "/Resources/Crew";
            System.IO.Directory.CreateDirectory(outDir);
            System.IO.Directory.CreateDirectory(Root + "/Generated/Crew");
            AssetDatabase.Refresh();
            string keep = Gen; Gen = Root + "/Generated/Crew"; savedThisRun.Clear();
            suitMats = new Dictionary<string, Material>();
            try
            {
                string[] models = { "Voss", "Sato", "Okafor" };
                Color[] stripes = { new Color(0.08f, 0.28f, 0.8f), new Color(0.75f, 0.06f, 0.08f), new Color(0.95f, 0.72f, 0.05f) };
                for (int i = 0; i < 3; i++)
                {
                    var model = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "/Models/Crew/Astronaut_" + models[i] + ".fbx");
                    if (model == null) { Debug.LogError("[Wanderer] missing crew model " + models[i]); continue; }
                    var g = Object.Instantiate(model);
                    g.name = "Crew" + i;
                    foreach (var c in g.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
                    foreach (var r in g.GetComponentsInChildren<Renderer>(true))
                    {
                        var ms = r.sharedMaterials;
                        for (int k = 0; k < ms.Length; k++) ms[k] = SuitMat(ms[k] != null ? ms[k].name : "", stripes[i], i);
                        r.sharedMaterials = ms;
                        if (r is SkinnedMeshRenderer smr) smr.updateWhenOffscreen = true;
                    }
                    var w = g.AddComponent<SuitWalker>(); w.moveRoot = false; w.phase = i * 1.37f;
                    var m = g.AddComponent<CrewMember>(); m.id = i; m.walker = w;
                    // the helmet lamp
                    var lg = new GameObject("Helmet lamp"); lg.transform.SetParent(g.transform, false);
                    lg.transform.localPosition = new Vector3(0f, 1.62f, 0.28f);
                    lg.transform.localRotation = Quaternion.Euler(14f, 0f, 0f);
                    var l = lg.AddComponent<Light>(); l.type = LightType.Spot; l.range = 32f; l.spotAngle = 62f; l.innerSpotAngle = 30f;
                    l.intensity = 7f; l.color = new Color(1f, 0.96f, 0.88f); l.shadows = LightShadows.None; l.renderMode = LightRenderMode.ForcePixel;
                    l.enabled = false;
                    m.lamp = l;
                    string path = outDir + "/Crew" + i + ".prefab";
                    PrefabUtility.SaveAsPrefabAsset(g, path);
                    Object.DestroyImmediate(g);
                    Debug.Log("[Wanderer] crew prefab " + path);
                }
            }
            finally { Gen = keep; }
            AssetDatabase.SaveAssets();
        }
    }
}
