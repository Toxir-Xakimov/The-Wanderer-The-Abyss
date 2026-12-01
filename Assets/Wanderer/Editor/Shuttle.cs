using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Wanderer.EditorTools
{
    /// <summary>
    /// The ship: "Space shuttle of the future" (Devekros, Unity Asset Store), laid flat with its nose along +Z,
    /// 20 m long, standing on its landing gear at y = 0. The skinned mesh is baked to a static mesh and its
    /// materials converted to URP Lit; the asset's flickering particle fire is replaced by a steady flame.
    /// </summary>
    public static partial class PlanetBuilder
    {
        const string ShuttlePrefab = "Assets/SpaceShuttle/Assets/Prefabs/SpaceShuttle v1.prefab";
        const string ShuttleGen = Root + "/Generated/Shuttle";
        public const float ShuttleLength = 20f;
        // measured from the baked mesh (nose along +X)
        static Bounds sb; static bool sbSet;
        static Bounds SB { get { if (!sbSet) ShuttleMesh(); return sb; } }
        static float SK => ShuttleLength / SB.size.x;
        public static float ShuttleHeight => SB.size.y * SK;
        public static float ShuttleWidth => SB.size.z * SK;

        static void EnsureFolderPath(string p)
        {
            if (AssetDatabase.IsValidFolder(p)) return;
            var parent = Path.GetDirectoryName(p).Replace('\\', '/');
            EnsureFolderPath(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(p));
        }

        /// <summary>A URP Lit copy of one of the asset's Standard materials (same textures).</summary>
        static Material UrpCopy(Material src)
        {
            string path = ShuttleGen + "/" + src.name + "_URP.mat";
            var have = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (have != null) return have;
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = src.name + "_URP" };
            m.SetTexture("_BaseMap", src.GetTexture("_MainTex"));
            m.SetColor("_BaseColor", src.HasProperty("_Color") ? src.GetColor("_Color") : Color.white);
            var n = src.GetTexture("_BumpMap");
            if (n != null) { m.SetTexture("_BumpMap", n); m.EnableKeyword("_NORMALMAP"); }
            var mg = src.GetTexture("_MetallicGlossMap");
            if (mg != null) { m.SetTexture("_MetallicGlossMap", mg); m.EnableKeyword("_METALLICSPECGLOSSMAP"); m.SetFloat("_Smoothness", 0.75f); }
            else { m.SetFloat("_Metallic", 0.6f); m.SetFloat("_Smoothness", 0.5f); }
            var ao = src.GetTexture("_OcclusionMap");
            if (ao != null) { m.SetTexture("_OcclusionMap", ao); m.EnableKeyword("_OCCLUSIONMAP"); m.SetFloat("_OcclusionStrength", 1f); }
            var em = src.GetTexture("_EmissionMap");
            if (em != null)
            {
                m.SetTexture("_EmissionMap", em);
                m.SetColor("_EmissionColor", new Color(1.4f, 1.4f, 1.4f));
                m.EnableKeyword("_EMISSION");
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            m.enableInstancing = true;
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        /// <summary>The baked shuttle mesh and its URP materials (made once, shared by every scene).</summary>
        static (Mesh mesh, Material[] mats) ShuttleMesh()
        {
            EnsureFolderPath(ShuttleGen);
            string meshPath = ShuttleGen + "/ShuttleBaked.asset";
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ShuttlePrefab);
            if (prefab == null) { Debug.LogError("Shuttle prefab missing: " + ShuttlePrefab); return (null, null); }
            var smr = prefab.GetComponentInChildren<SkinnedMeshRenderer>(true);
            var mats = new Material[smr.sharedMaterials.Length];
            for (int i = 0; i < mats.Length; i++) mats[i] = UrpCopy(smr.sharedMaterials[i]);
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            if (mesh == null || mesh.vertexCount == 0)
            {
                var go = (GameObject)Object.Instantiate(prefab);
                go.transform.position = Vector3.zero; go.transform.rotation = Quaternion.identity;
                var anim = go.GetComponent<Animator>();
                if (anim != null) { anim.Rebind(); anim.Update(0f); }             // the default pose: landing gear as authored
                var s = go.GetComponentInChildren<SkinnedMeshRenderer>(true);
                mesh = new Mesh { name = "ShuttleBaked" };
                s.BakeMesh(mesh, true);
                // BakeMesh gives the mesh in the renderer's space; the renderer sits at the root with no rotation
                mesh.RecalculateBounds();
                Object.DestroyImmediate(go);
                AssetDatabase.CreateAsset(mesh, meshPath);
            }
            sb = mesh.bounds; sbSet = true;
            return (mesh, mats);
        }

        /// <summary>
        /// Builds the shuttle under 'tr' (nose along +Z, up +Y, wheels at y = 0) with a steady engine flame at the
        /// rear ring, the engine light and the re-entry plasma shell. Same outputs as the old lander model.
        /// </summary>
        static void ShipModel(Transform tr, out Transform flame, out Light fl)
        {
            var (mesh, mats) = ShuttleMesh();
            float k = SK;
            var body = new GameObject("Hull");
            body.transform.SetParent(tr, false);
            body.transform.localRotation = Quaternion.Euler(0f, -90f, 0f);            // prefab +X (nose) -> +Z
            body.transform.localScale = Vector3.one * k;
            // centre it along its length and stand it on its lowest point
            var b = SB;
            float bottom = b.min.y;
            body.transform.localPosition = new Vector3(0f, -bottom * k, -b.center.x * k);
            if (mesh != null)
            {
                body.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = body.AddComponent<MeshRenderer>();
                mr.sharedMaterials = mats;
            }

            // beacon on the spine
            var lampGo = new GameObject("Beacon");
            lampGo.transform.SetParent(tr, false);
            lampGo.transform.localPosition = new Vector3(0f, ShuttleHeight + 0.4f, -2f);
            var lamp = lampGo.AddComponent<Light>();
            lamp.type = LightType.Point; lamp.color = new Color(1f, 0.45f, 0.2f); lamp.range = 12f; lamp.intensity = 3f;

            // where the asset's engine fire was: the ring at the back (prefab (-1.01, 0.33, 0))
            Vector3 engine = new Vector3(0f, (0.33f - bottom) * k, (-1.01f - b.center.x) * k);

            var flameShader = Shader.Find("Wanderer/Flame");
            flame = null;
            if (flameShader != null)
            {
                EnsureFolderPath(ShuttleGen);
                var flameMesh = AssetDatabase.LoadAssetAtPath<Mesh>(ShuttleGen + "/FlameMesh.asset");
                if (flameMesh == null)
                    flameMesh = Save(Lathe("Flame", new[] { new Vector2(0.62f, 0f), new Vector2(0.66f, -0.1f), new Vector2(0.6f, -0.3f), new Vector2(0.45f, -0.6f), new Vector2(0.22f, -0.85f), new Vector2(0f, -1f) }, 32), ShuttleGen + "/FlameMesh.asset");
                var fm = AssetDatabase.LoadAssetAtPath<Material>(ShuttleGen + "/Flame.mat");
                if (fm == null) fm = Save(new Material(flameShader), ShuttleGen + "/Flame.mat");

                // the controllers scale this transform's Y by thrust; it is turned so its -Y points backwards
                var holder = new GameObject("Engine flame");
                holder.transform.SetParent(tr, false);
                holder.transform.localPosition = engine;
                holder.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                var fgo = Part(holder.transform, "Flame", flameMesh, fm, Vector3.zero, Vector3.zero, new Vector3(1.9f, 1f, 1.9f));
                fgo.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
                flame = holder.transform;

                // re-entry plasma: a bow shock over the nose, trailing back along the hull
                var shock = AssetDatabase.LoadAssetAtPath<Mesh>(ShuttleGen + "/PlasmaMesh.asset");
                if (shock == null)
                    shock = Save(Lathe("Plasma", new[] { new Vector2(0f, 0f), new Vector2(1.2f, -0.12f), new Vector2(2.3f, -0.45f), new Vector2(2.9f, -0.9f), new Vector2(3.1f, -1f) }, 32), ShuttleGen + "/PlasmaMesh.asset");
                var pm = AssetDatabase.LoadAssetAtPath<Material>(ShuttleGen + "/Plasma.mat");
                if (pm == null)
                {
                    pm = new Material(flameShader);
                    pm.SetColor("_Core", new Color(1.4f, 1.0f, 0.7f));
                    pm.SetColor("_Outer", new Color(1.5f, 0.4f, 0.1f));
                    Save(pm, ShuttleGen + "/Plasma.mat");
                }
                var pgo = Part(tr, "Re-entry plasma", shock, pm, new Vector3(0f, ShuttleHeight * 0.45f, ShuttleLength * 0.5f + 1f),
                               new Vector3(90f, 0f, 0f), new Vector3(ShuttleWidth / 5.6f, ShuttleLength * 1.05f, ShuttleHeight / 5.2f));
                pgo.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
                pgo.AddComponent<PlasmaShell>();
                pgo.GetComponent<MeshRenderer>().enabled = false;
            }
            var flGo = new GameObject("Engine light");
            flGo.transform.SetParent(tr, false);
            flGo.transform.localPosition = engine + new Vector3(0f, 0f, -3f);
            fl = flGo.AddComponent<Light>();
            fl.type = LightType.Point; fl.color = new Color(0.55f, 0.75f, 1f); fl.range = 28f; fl.intensity = 0f; fl.enabled = false;
        }
    }
}
