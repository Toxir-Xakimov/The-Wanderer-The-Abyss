using UnityEngine;

namespace Wanderer
{
    /// <summary>
    /// What the ground under a point is made of (for footstep sounds and how rough it feels to walk on):
    /// the ship's steel decks, the launch pad's concrete, or the terrain's painted layers (grass, soil, gravel, snow...).
    /// </summary>
    public static class Surface
    {
        public const string Metal = "metal", Rung = "rung", Rock = "rock", Concrete = "concrete", Gravel = "gravel", Grass = "grass",
                            Soil = "soil", Snow = "snow", Ice = "ice", Ash = "ash", Sand = "sand";

        /// <summary>How much a step on it jolts the view (0 smooth .. 1 rough, loose stones).</summary>
        public static float Roughness(string kind)
        {
            switch (kind)
            {
                case Rock: return 1f;
                case Gravel: return 0.9f;
                case Snow: return 0.55f;
                case Soil: return 0.45f;
                case Ash: return 0.45f;
                case Sand: return 0.4f;
                case Grass: return 0.35f;
                case Ice: return 0.25f;
                case Concrete: return 0.2f;
                default: return 0.15f;      // metal decks
            }
        }

        /// <summary>The kind of ground under 'feet' (the ray starts a little above it). 'normal' is the ground's slope.</summary>
        public static string Under(Vector3 feet, out Vector3 normal)
        {
            normal = Vector3.up;
            if (!Physics.Raycast(feet + Vector3.up * 0.4f, Vector3.down, out var hit, 1.2f, ~0, QueryTriggerInteraction.Ignore)) return Sand;
            normal = hit.normal;
            var col = hit.collider;
            if (col is TerrainCollider) return FromTerrain(col.GetComponent<Terrain>(), hit.point);
            if (col.GetComponentInParent<ShipController>() != null) return Metal;
            string n = col.name.ToLowerInvariant();
            if (n.Contains("pad") || n.Contains("concrete") || n.Contains("slab")) return Concrete;
            if (n.Contains("tree") || n.Contains("log") || n.Contains("trunk")) return Soil;
            if (n.Contains("ice")) return Ice;
            if (n.Contains("rover") || n.Contains("metal") || n.Contains("crate")) return Metal;
            return Rock;                        // boulders, cliffs, cave walls
        }

        static string FromTerrain(Terrain t, Vector3 p)
        {
            if (t == null || t.terrainData == null) return Sand;
            var td = t.terrainData; var layers = td.terrainLayers;
            if (layers == null || layers.Length == 0) return Sand;
            Vector3 local = p - t.GetPosition();
            int x = Mathf.Clamp(Mathf.RoundToInt(local.x / td.size.x * (td.alphamapWidth - 1)), 0, td.alphamapWidth - 1);
            int z = Mathf.Clamp(Mathf.RoundToInt(local.z / td.size.z * (td.alphamapHeight - 1)), 0, td.alphamapHeight - 1);
            var a = td.GetAlphamaps(x, z, 1, 1);
            int best = 0; float bw = -1f;
            for (int i = 0; i < layers.Length && i < a.GetLength(2); i++) if (a[0, 0, i] > bw) { bw = a[0, 0, i]; best = i; }
            var tex = layers[best] != null ? layers[best].diffuseTexture : null;
            return FromTexture(tex != null ? tex.name : "");
        }

        /// <summary>The ground kind from a terrain texture's file name.</summary>
        public static string FromTexture(string name)
        {
            name = name.ToLowerInvariant();
            if (name.Contains("grass")) return Grass;
            if (name.Contains("soil") || name.Contains("dirt") || name.Contains("mud")) return Soil;
            if (name.Contains("gravel") || name.Contains("volcanic")) return Gravel;
            if (name.Contains("snow")) return Snow;
            if (name.Contains("ice")) return Ice;
            if (name.Contains("ash") || name.Contains("dust")) return Ash;
            if (name.Contains("sand")) return Sand;
            if (name.Contains("stone") || name.Contains("rock") || name.Contains("cliff") || name.Contains("basalt") || name.Contains("strata") || name.Contains("lava")) return Rock;
            return Sand;
        }
    }
}
