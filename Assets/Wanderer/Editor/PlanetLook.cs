using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Wanderer.EditorTools
{
    /// <summary>
    /// The planets as seen from space: surface (Wanderer/Planet), cloud layer (Wanderer/PlanetClouds) and air shell
    /// (Wanderer/PlanetAir), using the maps painted in Blender by Blender/planets.py (Textures/Planets/&lt;id&gt;_*.png).
    /// Shared by the Space scene and the intro film.
    /// </summary>
    public static partial class PlanetBuilder
    {
        public const string PlanetTex = "Assets/Wanderer/Textures/Planets";
        const string LookGen = "Assets/Wanderer/Generated/Planets";

        struct Look
        {
            public Color air, sunset, night; public float nightOnlyDark, spec, airRim, airGlow, shell, clouds, exposure;
        }

        static Look LookOf(string id)
        {
            switch (id)
            {
                case "earthgreen":
                case "earth": return new Look { air = new Color(0.3f, 0.55f, 1f), sunset = new Color(1f, 0.42f, 0.18f), night = new Color(2.4f, 2.6f, 3f), nightOnlyDark = 1, spec = 1.3f, airRim = 0.75f, airGlow = 0.77f, shell = 1.045f, clouds = 0.95f , exposure = 0.60f };
                case "verdis": return new Look { air = new Color(0.32f, 0.62f, 1f), sunset = new Color(1f, 0.5f, 0.25f), spec = 1.2f, airRim = 0.75f, airGlow = 0.77f, shell = 1.05f, clouds = 0.7f , exposure = 0.58f };
                case "cinder": return new Look { air = new Color(1f, 0.42f, 0.18f), sunset = new Color(1f, 0.25f, 0.08f), night = new Color(5f, 5f, 5f), nightOnlyDark = 0, airRim = 0.45f, airGlow = 0.54f, shell = 1.04f , exposure = 1.00f };
                case "glacia": return new Look { air = new Color(0.55f, 0.8f, 1f), sunset = new Color(1f, 0.6f, 0.4f), spec = 0.5f, airRim = 0.6f, airGlow = 0.59f, shell = 1.04f, clouds = 0.55f , exposure = 0.50f };
                case "umbra": return new Look { air = new Color(0.5f, 0.3f, 0.9f), sunset = new Color(0.9f, 0.3f, 0.6f), night = new Color(3f, 3f, 3f), nightOnlyDark = 0, airRim = 0.5f, airGlow = 0.45f, shell = 1.035f , exposure = 1.00f };
                default: return new Look { air = new Color(0.95f, 0.7f, 0.45f), sunset = new Color(1f, 0.5f, 0.25f), airRim = 0.35f, airGlow = 0.36f, shell = 1.03f , exposure = 0.55f };   // kepler
            }
        }

        /// <summary>"KeplerAsh" -> "kepler", "Earth" -> "earth".</summary>
        public static string PlanetMapId(string worldId) => worldId == "KeplerAsh" ? "kepler" : worldId.ToLowerInvariant();

        static Texture2D PlanetMap(string id, string kind, bool normal = false, bool srgb = true)
        {
            string path = PlanetTex + "/" + id + "_" + kind + ".png";
            var imp = AssetImporter.GetAtPath(path) as TextureImporter;
            if (imp == null) return null;
            bool dirty = false;
            if (normal && imp.textureType != TextureImporterType.NormalMap) { imp.textureType = TextureImporterType.NormalMap; dirty = true; }
            if (!normal && imp.sRGBTexture != srgb) { imp.sRGBTexture = srgb; dirty = true; }
            if (imp.alphaIsTransparency) { imp.alphaIsTransparency = false; dirty = true; }
            if (imp.maxTextureSize != 4096) { imp.maxTextureSize = 4096; dirty = true; }
            if (imp.anisoLevel != 8) { imp.anisoLevel = 8; dirty = true; }
            if (imp.wrapModeU != TextureWrapMode.Repeat || imp.wrapModeV != TextureWrapMode.Clamp) { imp.wrapModeU = TextureWrapMode.Repeat; imp.wrapModeV = TextureWrapMode.Clamp; dirty = true; }
            if (imp.textureCompression != TextureImporterCompression.CompressedHQ) { imp.textureCompression = TextureImporterCompression.CompressedHQ; dirty = true; }
            if (dirty) imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static T SaveLook<T>(T o, string name) where T : Object
        {
            if (!AssetDatabase.IsValidFolder(LookGen)) AssetDatabase.CreateFolder("Assets/Wanderer/Generated", "Planets");
            string path = LookGen + "/" + name;
            // update an existing material in place: the Space scene, the menu and the films share these, and deleting
            // one would break the scenes built earlier (pink planets)
            if (o is Material nm && AssetDatabase.LoadAssetAtPath<Material>(path) is Material old)
            {
                old.shader = nm.shader; old.CopyPropertiesFromMaterial(nm); old.shaderKeywords = nm.shaderKeywords;
                EditorUtility.SetDirty(old); Object.DestroyImmediate(nm);
                return old as T;
            }
            if (AssetDatabase.LoadAssetAtPath<Object>(path) != null) AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(o, path); return o;
        }

        static void Child(Transform parent, string name, Mesh mesh, Material m, float scale)
        {
            var g = new GameObject(name); g.transform.SetParent(parent, false); g.transform.localScale = Vector3.one * scale;
            g.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = m; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
        }

        /// <summary>Adds Surface, Clouds and Atmosphere children (unit sphere mesh scaled by radius) to 'root'.</summary>
        public static void DressPlanet(Transform root, string id, float radius, Mesh sphere, Color? tint = null)
        {
            var look = LookOf(id);
            var albedo = PlanetMap(id, "albedo"); var nrm = PlanetMap(id, "normal", normal: true);
            var night = PlanetMap(id, "night"); var clouds = PlanetMap(id, "clouds");
            var sm = new Material(Shader.Find("Wanderer/Planet")) { name = "Planet_" + id };
            sm.SetTexture("_BaseMap", albedo); sm.SetTexture("_NormalMap", nrm);
            sm.SetColor("_Tint", (tint ?? Color.white) * look.exposure);
            if (night != null) { sm.SetTexture("_NightMap", night); sm.SetColor("_NightColor", look.night); sm.SetFloat("_NightOnlyDark", look.nightOnlyDark); }
            else sm.SetColor("_NightColor", Color.black);
            if (clouds != null) sm.SetTexture("_CloudMap", clouds); else sm.SetFloat("_CloudShadow", 0f);
            sm.SetFloat("_Spec", look.spec * 0.45f); sm.SetFloat("_SpecPower", 420f); sm.SetColor("_AirColor", look.air); sm.SetFloat("_AirRim", look.airRim);
            sm = SaveLook(sm, "Planet_" + id + ".mat");
            Child(root, "Surface", sphere, sm, radius);
            if (clouds != null)
            {
                var cm = new Material(Shader.Find("Wanderer/PlanetClouds")) { name = "Clouds_" + id };
                cm.SetTexture("_CloudMap", clouds); cm.SetFloat("_Opacity", look.clouds); cm.SetColor("_Sunset", look.sunset);
                cm = SaveLook(cm, "Clouds_" + id + ".mat");
                Child(root, "Clouds", sphere, cm, radius * 1.006f);
            }
            var am = new Material(Shader.Find("Wanderer/PlanetAir")) { name = "Air_" + id };
            am.SetColor("_Color", look.air); am.SetColor("_Sunset", look.sunset); am.SetFloat("_Intensity", look.airGlow);
            am.SetFloat("_Inner", 1f / look.shell);
            am = SaveLook(am, "Air_" + id + ".mat");
            Child(root, "Atmosphere", sphere, am, radius * look.shell);
        }

        /// <summary>A smooth unit globe with tangents (for the relief maps).</summary>
        public static Mesh PlanetSphere()
        {
            string path = LookGen + "/PlanetSphere.asset";
            var m = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (m != null) return m;
            return SaveLook(UVSphere(256, 128), "PlanetSphere.asset");
        }
    }
}
