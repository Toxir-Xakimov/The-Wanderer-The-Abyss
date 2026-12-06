using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Wanderer
{
    /// <summary>
    /// Pebbles, stones and flat slabs strewn over the ground around the player, drawn with GPU instancing.
    /// The ground is split into chunks; each chunk's stones come from its own seed, so they are the same every
    /// time you come back. Thick on gravel and below cliffs, thinner on open sand and grass.
    /// </summary>
    public class PebbleField : MonoBehaviour
    {
        public Mesh[] meshes;                       // pebble, stone, slab
        public Material material;
        public float density = 1f, grassLayerCut = 0f, seaLevel = -9999f, padRadius = 26f;
        public int seed = 1;
        const float Chunk = 24f; const int Reach = 6;

        class Bag { public List<Matrix4x4>[] m; }
        readonly Dictionary<long, Bag> chunks = new Dictionary<long, Bag>();
        readonly List<long> drop = new List<long>();
        readonly Plane[] frustum = new Plane[6];
        Terrain t; RenderParams rp;

        void Start()
        {
            t = Terrain.activeTerrain;
            rp = new RenderParams(material) { shadowCastingMode = ShadowCastingMode.Off, receiveShadows = true };
        }

        static long Key(int x, int z) => ((long)x << 32) ^ (uint)z;

        Bag Make(int cx, int cz)
        {
            var b = new Bag { m = new[] { new List<Matrix4x4>(), new List<Matrix4x4>(), new List<Matrix4x4>() } };
            var td = t.terrainData; Vector3 tp = t.transform.position; Vector3 size = td.size;
            int AR = td.alphamapResolution, L = td.alphamapLayers;
            float x0 = cx * Chunk, z0 = cz * Chunk;
            int ax0 = Mathf.Clamp(Mathf.FloorToInt((x0 - tp.x) / size.x * AR), 0, AR - 1), az0 = Mathf.Clamp(Mathf.FloorToInt((z0 - tp.z) / size.z * AR), 0, AR - 1);
            int ax1 = Mathf.Clamp(Mathf.CeilToInt((x0 + Chunk - tp.x) / size.x * AR), ax0 + 1, AR), az1 = Mathf.Clamp(Mathf.CeilToInt((z0 + Chunk - tp.z) / size.z * AR), az0 + 1, AR);
            float[,,] a = td.GetAlphamaps(ax0, az0, ax1 - ax0, az1 - az0);
            var r = new System.Random(seed * 7919 + cx * 73856093 ^ cz * 19349663);
            float R() => (float)r.NextDouble();
            int n = Mathf.RoundToInt(Chunk * Chunk * 0.55f * density);
            for (int i = 0; i < n; i++)
            {
                float x = x0 + R() * Chunk, z = z0 + R() * Chunk;
                if (x * x + z * z < padRadius * padRadius) continue;
                float u = (x - tp.x) / size.x, v = (z - tp.z) / size.z;
                if (u < 0f || v < 0f || u > 1f || v > 1f) continue;
                int ix = Mathf.Clamp((int)(u * AR) - ax0, 0, a.GetLength(1) - 1), iz = Mathf.Clamp((int)(v * AR) - az0, 0, a.GetLength(0) - 1);
                float ground = a[iz, ix, 0], patch = L > 1 ? a[iz, ix, 1] : 0f, cliff = L > 2 ? a[iz, ix, 2] : 0f, gravel = L > 3 ? a[iz, ix, 3] : 0f;
                float keep = (0.25f + 1.4f * gravel + 0.9f * cliff + 0.4f * patch) * (1f - grassLayerCut * ground * 0.85f);
                // patchy: clumps and bare stretches
                keep *= Mathf.Clamp01(0.3f + Mathf.PerlinNoise(x * 0.035f + 31f, z * 0.035f + 17f) * 1.2f);
                if (R() > keep * 0.6f) continue;
                float y = t.SampleHeight(new Vector3(x, 0f, z)) + tp.y;
                if (y < seaLevel) continue;
                Vector3 nrm = td.GetInterpolatedNormal(u, v);
                float k = R();
                int kind = k < 0.82f ? 0 : k < 0.96f ? 1 : 2;
                Vector3 s = kind == 0 ? Vector3.one * (0.09f + R() * 0.16f) :
                            kind == 1 ? Vector3.one * (0.25f + R() * 0.4f) :
                            new Vector3(0.5f + R() * 0.6f, 0.12f + R() * 0.1f, 0.4f + R() * 0.5f);
                s.y *= 0.7f + R() * 0.4f;
                var rot = Quaternion.FromToRotation(Vector3.up, nrm) * Quaternion.Euler(0f, R() * 360f, 0f);
                b.m[kind].Add(Matrix4x4.TRS(new Vector3(x, y - s.y * 0.25f, z), rot, s));
            }
            return b;
        }

        /// <summary>Whether a chunk's box can be seen. The box is tall and padded so that hills and slabs on the
        /// chunk edge are never cut off wrongly.</summary>
        bool InView(int cx, int cz, float ground)
        {
            var box = new Bounds(new Vector3((cx + 0.5f) * Chunk, ground, (cz + 0.5f) * Chunk),
                                 new Vector3(Chunk + 4f, 400f, Chunk + 4f));
            return GeometryUtility.TestPlanesAABB(frustum, box);
        }

        void Update()
        {
            if (t == null || material == null || meshes == null || meshes.Length < 3) return;
            var cam = Camera.main; if (cam == null) return;
            Vector3 p = cam.transform.position;
            float ground = t.SampleHeight(p) + t.transform.position.y;
            if (p.y - ground > 160f) return;                      // too high to see pebbles
            int pcx = Mathf.FloorToInt(p.x / Chunk), pcz = Mathf.FloorToInt(p.z / Chunk);
            int made = 0;
            // only chunks in front of the camera are drawn (they are still built behind it, so turning round is free)
            GeometryUtility.CalculateFrustumPlanes(cam, frustum);
            for (int dz = -Reach; dz <= Reach; dz++)
                for (int dx = -Reach; dx <= Reach; dx++)
                {
                    if (dx * dx + dz * dz > Reach * Reach) continue;
                    long key = Key(pcx + dx, pcz + dz);
                    if (!chunks.TryGetValue(key, out var b))
                    {
                        if (made >= 6) continue;                   // spread the work over frames
                        b = Make(pcx + dx, pcz + dz); chunks[key] = b; made++;
                    }
                    if (!InView(pcx + dx, pcz + dz, ground)) continue;
                    for (int k = 0; k < 3; k++)
                        if (b.m[k].Count > 0) Graphics.RenderMeshInstanced(rp, meshes[k], 0, b.m[k]);
                }
            if (chunks.Count > 400)
            {
                drop.Clear();
                foreach (var kv in chunks)
                {
                    int cx = (int)(kv.Key >> 32), cz = (int)(uint)kv.Key;
                    if (Mathf.Abs(cx - pcx) > Reach + 3 || Mathf.Abs(cz - pcz) > Reach + 3) drop.Add(kv.Key);
                }
                foreach (var k in drop) chunks.Remove(k);
            }
        }
    }
}
