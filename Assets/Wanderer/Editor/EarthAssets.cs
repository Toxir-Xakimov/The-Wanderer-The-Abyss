using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Wanderer.EditorTools
{
    /// <summary>
    /// The owner's Earth models (prepared by Blender/earth_models.py into Models/Earth): the oak tree, the 2303 tower,
    /// the grass clump, plus the wild plants. Sets their import options, makes their materials and LOD prefabs,
    /// and the FoliageField kinds (grass + plants) for a world.
    /// </summary>
    public static class EarthAssets
    {
        const string Dir = "Assets/Wanderer/Models/Earth";
        const string Gen = "Assets/Wanderer/Generated/EarthAssets";

        static T SaveAsset<T>(T obj, string path) where T : Object
        {
            var old = AssetDatabase.LoadAssetAtPath<T>(path);
            if (old != null && old is Material om && obj is Material nm) { om.shader = nm.shader; om.CopyPropertiesFromMaterial(nm); om.shaderKeywords = nm.shaderKeywords; om.enableInstancing = nm.enableInstancing; EditorUtility.SetDirty(om); return old; }
            if (old != null) AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(obj, path); return obj;
        }

        static void Folder()
        {
            if (!AssetDatabase.IsValidFolder("Assets/Wanderer/Generated")) AssetDatabase.CreateFolder("Assets/Wanderer", "Generated");
            if (!AssetDatabase.IsValidFolder(Gen)) AssetDatabase.CreateFolder("Assets/Wanderer/Generated", "EarthAssets");
        }

        /// <summary>Import options: normal maps as normal maps, the metal/occlusion/smoothness maps linear, no imported materials.</summary>
        public static void Imports()
        {
            foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { Dir }))
            {
                string p = AssetDatabase.GUIDToAssetPath(guid);
                var ti = AssetImporter.GetAtPath(p) as TextureImporter; if (ti == null) continue;
                bool changed = false;
                if (p.EndsWith("_Normal.png") && ti.textureType != TextureImporterType.NormalMap) { ti.textureType = TextureImporterType.NormalMap; changed = true; }
                if (p.EndsWith("_MS.png") && ti.sRGBTexture) { ti.sRGBTexture = false; changed = true; }
                if (ti.maxTextureSize != 2048) { ti.maxTextureSize = 2048; changed = true; }
                if (changed) ti.SaveAndReimport();
            }
            foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { Dir }))
            {
                string p = AssetDatabase.GUIDToAssetPath(guid);
                var mi = AssetImporter.GetAtPath(p) as ModelImporter; if (mi == null) continue;
                bool changed = false;
                if (mi.materialImportMode != ModelImporterMaterialImportMode.None) { mi.materialImportMode = ModelImporterMaterialImportMode.None; changed = true; }
                if (mi.importAnimation) { mi.importAnimation = false; changed = true; }
                if (mi.animationType != ModelImporterAnimationType.None) { mi.animationType = ModelImporterAnimationType.None; changed = true; }
                if (mi.meshCompression != ModelImporterMeshCompression.Off) { mi.meshCompression = ModelImporterMeshCompression.Off; changed = true; }
                if (mi.bakeAxisConversion) { mi.bakeAxisConversion = false; changed = true; }          // the meshes are exported Y-up already
                if (changed) mi.SaveAndReimport();
            }
        }

        public static Mesh MeshOf(string fbx, string name)
        {
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(Dir + "/" + fbx + ".fbx"))
                if (o is Mesh m && m.name == name) return m;
            Debug.LogWarning("[Wanderer] missing mesh " + name + " in " + fbx);
            return null;
        }

        static Material Pbr(string name, string tex, bool twoSided, Color? emit = null, bool matte = false)
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name, enableInstancing = true };
            m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Dir + "/" + tex + "_Color.png"));
            m.SetColor("_BaseColor", Color.white);
            var nrm = AssetDatabase.LoadAssetAtPath<Texture2D>(Dir + "/" + tex + "_Normal.png");
            if (nrm != null) { m.SetTexture("_BumpMap", nrm); m.EnableKeyword("_NORMALMAP"); }
            var ms = AssetDatabase.LoadAssetAtPath<Texture2D>(Dir + "/" + tex + "_MS.png");
            if (ms != null && matte)
            {
                // leaves and bark: no metal, low gloss; keep only the occlusion from the map
                m.SetFloat("_Metallic", 0f); m.SetFloat("_Smoothness", 0.12f);
                m.SetColor("_BaseColor", new Color(1.3f, 1.35f, 1.2f));                // the supplied texture is quite dark
                m.SetTexture("_OcclusionMap", ms); m.EnableKeyword("_OCCLUSIONMAP"); m.SetFloat("_OcclusionStrength", 0.8f);
            }
            else if (ms != null)
            {
                m.SetTexture("_MetallicGlossMap", ms); m.EnableKeyword("_METALLICSPECGLOSSMAP");
                m.SetFloat("_Smoothness", 1f); m.SetFloat("_SmoothnessTextureChannel", 0f);
                m.SetTexture("_OcclusionMap", ms); m.EnableKeyword("_OCCLUSIONMAP"); m.SetFloat("_OcclusionStrength", 1f);
            }
            if (twoSided) { m.SetFloat("_Cull", 0f); m.doubleSidedGI = true; }
            if (emit.HasValue)
            {
                m.EnableKeyword("_EMISSION"); m.SetTexture("_EmissionMap", m.GetTexture("_BaseMap")); m.SetColor("_EmissionColor", emit.Value);
                m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            return SaveAsset(m, Gen + "/" + name + ".mat");
        }

        static GameObject LodPrefab(string name, string fbx, string[] meshes, float[] screen, Material mat, ShadowCastingMode[] shadows, System.Action<GameObject> extra)
        {
            var root = new GameObject(name);
            var lods = new LOD[meshes.Length];
            for (int i = 0; i < meshes.Length; i++)
            {
                var c = new GameObject("LOD" + i); c.transform.SetParent(root.transform, false);
                c.AddComponent<MeshFilter>().sharedMesh = MeshOf(fbx, meshes[i]);
                var mr = c.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat; mr.shadowCastingMode = shadows[i];
                lods[i] = new LOD(screen[i], new Renderer[] { mr });
            }
            var lg = root.AddComponent<LODGroup>(); lg.SetLODs(lods); lg.RecalculateBounds();
            extra?.Invoke(root);
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, Gen + "/" + name + ".prefab");
            Object.DestroyImmediate(root);
            return prefab;
        }

        /// <summary>The oak (13 m, three levels of detail, trunk collider), for the terrain's tree system.</summary>
        public static GameObject Oak()
        {
            Folder(); Imports();
            var mat = Pbr("Oak", "Oak", true, null, true);
            return LodPrefab("Oak", "Oak", new[] { "Oak_LOD0", "Oak_LOD1", "Oak_LOD2" }, new[] { 0.22f, 0.06f, 0.006f }, mat,
                new[] { ShadowCastingMode.On, ShadowCastingMode.On, ShadowCastingMode.Off },
                g => { var col = g.AddComponent<CapsuleCollider>(); col.radius = 0.55f; col.height = 7f; col.center = new Vector3(0f, 3.5f, 0f); });
        }

        /// <summary>The 2303 tower (150 m, three levels of detail), lit windows glowing faintly at dusk.</summary>
        public static GameObject Tower()
        {
            Folder(); Imports();
            var mat = Pbr("Tower2303", "Tower", false, new Color(0.1f, 0.11f, 0.13f));
            return LodPrefab("Tower2303", "Tower2303", new[] { "Tower_LOD0", "Tower_LOD1", "Tower_LOD2" }, new[] { 0.35f, 0.1f, 0.004f }, mat,
                new[] { ShadowCastingMode.Off, ShadowCastingMode.Off, ShadowCastingMode.Off }, null);
        }

        /// <summary>The tower's ordinary look (Earth's living city).</summary>
        public static Material TowerDay() { Folder(); Imports(); return Pbr("Tower2303", "Tower", false, new Color(0.1f, 0.11f, 0.13f)); }

        /// <summary>The tower's look at night (the film): the same textures, the facade lit from inside.</summary>
        public static Material TowerNight() { Folder(); Imports(); return Pbr("Tower2303Night", "Tower", false, new Color(0.75f, 0.8f, 0.95f)); }

        /// <summary>The tower after a century of nobody: grimy, unlit, streaked with moss.</summary>
        public static Material TowerRuin()
        {
            Folder(); Imports();
            var m = Pbr("Tower2303Ruin", "Tower", false, null, true);
            m.SetColor("_BaseColor", new Color(0.42f, 0.44f, 0.36f)); m.SetFloat("_Smoothness", 0.05f);
            EditorUtility.SetDirty(m);
            return m;
        }

        // ------------------------------------------------------------------ the arcology (owner's round-8 building)
        static readonly string[] ArcKinds = { "Glass", "Concrete", "Green", "Paving", "Metal", "Bark" };

        static Material ArcMat(string era, string kind)
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "Arc" + era + kind, enableInstancing = true };
            Texture2D T(string n) => AssetDatabase.LoadAssetAtPath<Texture2D>(Dir + "/Arcology_" + n + ".png");
            bool ruin = era == "Ruin", night = era == "Night";
            Color tint = Color.white; float smooth = 0.25f, metal = 0f;
            switch (kind)
            {
                case "Glass":
                    m.SetTexture("_BaseMap", T("Glass_Color"));
                    var ms = T("Glass_MS");
                    if (ms != null && !ruin) { m.SetTexture("_MetallicGlossMap", ms); m.EnableKeyword("_METALLICSPECGLOSSMAP"); m.SetFloat("_SmoothnessTextureChannel", 0f); }
                    smooth = 1f; metal = 1f;
                    if (ruin) { tint = new Color(0.35f, 0.37f, 0.33f); smooth = 0.25f; metal = 0.2f; }
                    if (night)
                    {
                        m.EnableKeyword("_EMISSION"); m.SetTexture("_EmissionMap", T("Glass_Emit"));
                        m.SetColor("_EmissionColor", new Color(1.6f, 1.35f, 1.0f));
                        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                    }
                    break;
                case "Concrete": m.SetTexture("_BaseMap", T("Concrete_Color")); smooth = 0.22f; if (ruin) { tint = new Color(0.55f, 0.57f, 0.49f); smooth = 0.06f; } break;
                case "Green": m.SetTexture("_BaseMap", T("Green_Color")); smooth = 0.08f; tint = ruin ? new Color(0.85f, 0.95f, 0.75f) : new Color(1.05f, 1.1f, 1f); break;
                case "Paving": m.SetTexture("_BaseMap", T("Paving_Color")); smooth = 0.3f; if (ruin) { tint = new Color(0.55f, 0.56f, 0.5f); smooth = 0.05f; } break;
                case "Metal": tint = ruin ? new Color(0.24f, 0.14f, 0.09f) : new Color(0.2f, 0.21f, 0.23f); metal = ruin ? 0.2f : 0.85f; smooth = ruin ? 0.15f : 0.6f; break;
                case "Bark": tint = new Color(0.24f, 0.16f, 0.1f); smooth = 0.1f; break;
            }
            m.SetColor("_BaseColor", tint); m.SetFloat("_Smoothness", smooth); m.SetFloat("_Metallic", metal);
            return SaveAsset(m, Gen + "/" + m.name + ".mat");
        }

        /// <summary>
        /// The arcology (62 m on a 57 m round plaza): three levels of detail, each a renderer per surface kind.
        /// era: "Day" (Earth's living city), "Night" (the film: lit windows), "Ruin" (a century later: grimy, unlit).
        /// The lowest detail level also carries the walls / plaza as a collider.
        /// </summary>
        public static GameObject Arcology(string era)
        {
            Folder(); Imports();
            string path = Gen + "/Arcology" + era + ".prefab";
            var root = new GameObject("Arcology" + era);
            var lods = new LOD[3]; float[] screen = { 0.3f, 0.08f, 0.004f };
            var mats = new Dictionary<string, Material>();
            foreach (var k in ArcKinds) mats[k] = ArcMat(era, k);
            var all = AssetDatabase.LoadAllAssetsAtPath(Dir + "/Arcology.fbx");
            for (int i = 0; i < 3; i++)
            {
                var lod = new GameObject("LOD" + i); lod.transform.SetParent(root.transform, false);
                var rs = new List<Renderer>();
                foreach (var k in ArcKinds)
                {
                    Mesh mesh = null;
                    foreach (var o in all) if (o is Mesh mm && mm.name == "Arc_LOD" + i + "_" + k) mesh = mm;
                    if (mesh == null) continue;
                    var c = new GameObject(k); c.transform.SetParent(lod.transform, false);
                    c.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var mr = c.AddComponent<MeshRenderer>(); mr.sharedMaterial = mats[k];
                    mr.shadowCastingMode = i < 2 && k != "Metal" ? ShadowCastingMode.On : ShadowCastingMode.Off;
                    rs.Add(mr);
                    if (i == 2 && (k == "Concrete" || k == "Paving" || k == "Glass")) c.AddComponent<MeshCollider>().sharedMesh = mesh;
                }
                lods[i] = new LOD(screen[i], rs.ToArray());
            }
            var lg = root.AddComponent<LODGroup>(); lg.SetLODs(lods); lg.RecalculateBounds();
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            return prefab;
        }

        static Material Foliage(string name, Color tint, float height, float wind)
        {
            var m = new Material(Shader.Find("Wanderer/Foliage")) { name = name, enableInstancing = true };
            m.SetColor("_Tint", tint); m.SetFloat("_Height", height); m.SetFloat("_Wind", wind);
            return SaveAsset(m, Gen + "/" + name + ".mat");
        }

        /// <summary>Thick grass everywhere on the grass layer, and wild plants in patches.</summary>
        public static FoliageField.Kind[] FoliageKinds()
        {
            Folder(); Imports();
            var list = new List<FoliageField.Kind>
            {
                new FoliageField.Kind { name = "Grass", near = MeshOf("Grass", "Grass_LOD0"), far = MeshOf("Grass", "Grass_LOD1"), farthest = MeshOf("Grass", "Grass_LOD2"),
                    material = Foliage("FoliageGrass", new Color(1f, 1f, 1f), 0.6f, 0.1f), perM2 = 3.2f, scale = new Vector2(0.85f, 1.2f), maxDist = 48f },
            };
            void Plant(string mesh, float perM2, float patchy, float patchScale, Vector2 scale, float h, float wind, float maxDist)
            {
                var m = MeshOf("Plants", mesh);
                list.Add(new FoliageField.Kind { name = mesh, near = m, far = null, material = Foliage("Foliage" + mesh, Color.white, h, wind),
                    perM2 = perM2, patchy = patchy, patchScale = patchScale, scale = scale, maxDist = maxDist });
            }
            Plant("Plant_FlowerYellow", 0.06f, 0.55f, 0.06f, new Vector2(0.8f, 1.2f), 0.45f, 0.08f, 40f);
            Plant("Plant_FlowerWhite", 0.05f, 0.6f, 0.07f, new Vector2(0.8f, 1.2f), 0.35f, 0.08f, 40f);
            Plant("Plant_FlowerPurple", 0.04f, 0.6f, 0.05f, new Vector2(0.8f, 1.3f), 0.5f, 0.08f, 40f);
            Plant("Plant_Poppy", 0.03f, 0.7f, 0.08f, new Vector2(0.8f, 1.2f), 0.55f, 0.1f, 40f);
            Plant("Plant_Clover", 0.08f, 0.5f, 0.09f, new Vector2(0.9f, 1.4f), 0.12f, 0.02f, 30f);
            Plant("Plant_Fern", 0.035f, 0.65f, 0.04f, new Vector2(0.9f, 1.6f), 0.6f, 0.05f, 45f);
            Plant("Plant_Bush", 0.012f, 0.7f, 0.03f, new Vector2(0.9f, 1.8f), 1.1f, 0.04f, 60f);
            Plant("Plant_SeedGrass", 0.05f, 0.55f, 0.05f, new Vector2(0.85f, 1.3f), 1.0f, 0.14f, 45f);
            return list.ToArray();
        }
    }
}
