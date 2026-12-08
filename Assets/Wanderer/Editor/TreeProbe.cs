using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Wanderer.EditorTools
{
    /// <summary>Counts Earth's trees per distance band (Logs/tree_probe.txt).</summary>
    public static class TreeProbe
    {
        public static void Run()
        {
            EditorSceneManager.OpenScene("Assets/Wanderer/Scenes/Earth.unity");
            var sb = new System.Text.StringBuilder();
            foreach (var t in Object.FindObjectsByType<Terrain>(FindObjectsSortMode.None))
            {
                var d = t.terrainData;
                sb.AppendLine("terrain " + t.name + " pos " + t.transform.position + " size " + d.size + " trees " + d.treeInstanceCount + " protos " + d.treePrototypes.Length + " treeDist " + t.treeDistance + " drawTrees " + t.drawTreesAndFoliage);
                var bands = new int[12]; var protoCount = new int[d.treePrototypes.Length];
                foreach (var ti in d.treeInstances)
                {
                    Vector3 w = Vector3.Scale(ti.position, d.size) + t.transform.position;
                    float r = new Vector2(w.x, w.z).magnitude;
                    bands[Mathf.Min(11, (int)(r / 250f))]++;
                    if (ti.prototypeIndex < protoCount.Length) protoCount[ti.prototypeIndex]++;
                }
                for (int i = 0; i < 12; i++) sb.AppendLine("  r " + (i * 250) + "-" + (i * 250 + 250) + ": " + bands[i]);
                for (int i = 0; i < protoCount.Length; i++) sb.AppendLine("  proto " + i + " " + (d.treePrototypes[i].prefab ? d.treePrototypes[i].prefab.name : "-") + ": " + protoCount[i]);
            }
            System.IO.File.WriteAllText("Logs/tree_probe.txt", sb.ToString());
        }
    }
}
