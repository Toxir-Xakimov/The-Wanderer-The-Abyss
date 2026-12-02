using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Wanderer.EditorTools
{
    /// <summary>Wanderer > Debug > Probe Shuttle: writes the imported shuttle prefab's structure to Logs/probe.txt.</summary>
    public static class AssetProbe
    {
        [MenuItem("Wanderer/Debug/Probe Shuttle")]
        public static void Probe()
        {
            var sb = new StringBuilder();
            foreach (var path in new[] { "Assets/SpaceShuttle/Assets/Prefabs/SpaceShuttle v1.prefab", "Assets/SpaceShuttle/Assets/Prefabs/BlueFire.prefab" })
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                sb.AppendLine("== " + path + " " + (prefab != null));
                if (prefab == null) continue;
                var go = (GameObject)Object.Instantiate(prefab);
                go.transform.position = Vector3.zero; go.transform.rotation = Quaternion.identity;
                var b = new Bounds(Vector3.zero, Vector3.zero); bool first = true;
                foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                {
                    if (r is ParticleSystemRenderer) continue;
                    if (first) { b = r.bounds; first = false; } else b.Encapsulate(r.bounds);
                }
                sb.AppendLine("bounds centre=" + b.center.ToString("F2") + " size=" + b.size.ToString("F2"));
                foreach (var t in go.GetComponentsInChildren<Transform>(true))
                {
                    string comps = "";
                    foreach (var c in t.GetComponents<Component>()) if (!(c is Transform)) comps += c.GetType().Name + " ";
                    string mats = "";
                    var rr = t.GetComponent<Renderer>();
                    if (rr != null) foreach (var m in rr.sharedMaterials) mats += (m != null ? m.name + "(" + m.shader.name + ")" : "null") + " ";
                    int depth = 0; for (var p = t; p != go.transform; p = p.parent) depth++;
                    sb.AppendLine(new string(' ', depth * 2) + t.name + "  pos=" + t.position.ToString("F2") + " rot=" + t.eulerAngles.ToString("F0") + " scale=" + t.lossyScale.ToString("F2") + "  [" + comps + "] " + mats);
                }
                Object.DestroyImmediate(go);
            }
            foreach (var m in AssetDatabase.FindAssets("t:Material", new[] { "Assets/SpaceShuttle" }))
            {
                var mat = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(m));
                sb.Append("MAT " + mat.name + " shader=" + mat.shader.name + " :");
                foreach (var p in mat.GetTexturePropertyNames()) { var tx = mat.GetTexture(p); if (tx != null) sb.Append(" " + p + "=" + tx.name); }
                if (mat.HasProperty("_Color")) sb.Append(" _Color=" + mat.GetColor("_Color"));
                if (mat.HasProperty("_EmissionColor")) sb.Append(" _Emission=" + mat.GetColor("_EmissionColor"));
                if (mat.HasProperty("_Glossiness")) sb.Append(" gloss=" + mat.GetFloat("_Glossiness"));
                if (mat.HasProperty("_GlossMapScale")) sb.Append(" glossScale=" + mat.GetFloat("_GlossMapScale"));
                sb.AppendLine();
            }
            Directory.CreateDirectory("Logs");
            File.WriteAllText("Logs/probe.txt", sb.ToString());
            Debug.Log("Probe written: Logs/probe.txt");
        }

        /// <summary>Wanderer > Debug > Cabin Shots: renders views inside the cabin and of the ship to Logs/shot_*.png.</summary>
        [MenuItem("Wanderer/Debug/Cabin Shots")]
        public static void CabinShots()
        {
            var cabin = GameObject.Find("Ship cabin");
            var ship = GameObject.Find("Ship (landed)");
            var go = new GameObject("Shot camera");
            var cam = go.AddComponent<Camera>();
            cam.fieldOfView = 72f; cam.nearClipPlane = 0.05f; cam.farClipPlane = 3000f;
            var data = UnityEngine.Rendering.Universal.CameraExtensions.GetUniversalAdditionalCameraData(cam);
            data.renderPostProcessing = true;
            var rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt;
            var shots = new System.Collections.Generic.List<(string, Vector3, Vector3)>();
            if (cabin != null)
            {
                Vector3 c = cabin.transform.position;
                shots.Add(("cockpit", c + new Vector3(0f, 1.6f, 5.6f), new Vector3(12f, 0f, 0f)));
                shots.Add(("crew", c + new Vector3(0.3f, 1.65f, 4.95f), new Vector3(10f, 180f, 0f)));
                shots.Add(("crew2", c + new Vector3(-0.4f, 1.6f, 0.2f), new Vector3(8f, 35f, 0f)));
                shots.Add(("engine", c + new Vector3(0.3f, 1.6f, -0.6f), new Vector3(10f, 200f, 0f)));
                shots.Add(("cargo", c + new Vector3(0.9f, 1.9f, -4.6f), new Vector3(22f, 195f, 0f)));
            }
            if (ship != null)
            {
                Vector3 s0 = ship.transform.position;
                shots.Add(("ship", s0 + ship.transform.rotation * new Vector3(-26f, 9f, 34f), Vector3.zero));
                shots.Add(("ship_low", s0 + ship.transform.rotation * new Vector3(4f, 1.7f, 13f), Vector3.zero));
            }
            var animals = GameObject.Find("Animals");
            var seen = new System.Collections.Generic.HashSet<string>();
            var animalAt = new System.Collections.Generic.Dictionary<string, Transform>();
            if (animals != null)
                foreach (Transform an in animals.transform)
                    if (seen.Add(an.name) && seen.Count <= 4)
                    {
                        float size = an.name == "Swarmer" ? 1.6f : an.name.Contains("Bear") || an.name == "Brute" || an.name == "Grazer" || an.name == "Floater" ? 5.5f : 3.6f;
                        Vector3 eye = an.position + an.rotation * new Vector3(size * 0.8f, size * 0.32f, size * 0.75f);
                        animalAt["animal_" + an.name] = an;
                        shots.Add(("animal_" + an.name, eye, Vector3.zero));
                    }
            var van = GameObject.Find("Vanguard");
            if (van != null) shots.Add(("vanguard", van.transform.position + new Vector3(-7.5f, 3.2f, 8f), Vector3.zero));
            foreach (var (name, pos, rot) in shots)
            {
                cam.transform.position = pos;
                cam.transform.rotation = name == "ship" ? Quaternion.LookRotation(ship.transform.position + Vector3.up * 12f - pos)
                                     : name == "ship_low" ? Quaternion.LookRotation(ship.transform.position + Vector3.up * 9f - pos)
                                     : name == "vanguard" ? Quaternion.LookRotation(van.transform.position + Vector3.up * 1f - pos)
                                     : animalAt.ContainsKey(name) ? Quaternion.LookRotation(animalAt[name].position + Vector3.up * (animalAt[name].name == "Floater" ? 3.6f : animalAt[name].name == "Swarmer" ? 0.3f : 0.9f) - pos) : Quaternion.Euler(rot);
                cam.Render();
                RenderTexture.active = rt;
                var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); tex.Apply();
                RenderTexture.active = null;
                File.WriteAllBytes("Logs/shot_" + name + ".png", tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
            }
            cam.targetTexture = null; Object.DestroyImmediate(rt); Object.DestroyImmediate(go);
            Debug.Log("Cabin shots written to Logs/");
        }
    }
}
