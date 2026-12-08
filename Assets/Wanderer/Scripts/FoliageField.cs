using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Wanderer
{
    /// <summary>
    /// Thick 3D grass and wild plants (ferns, flowers, clover, bushes, seed grass) around the player, GPU instanced.
    /// The ground is split into chunks; each chunk's plants come from its own seed (the same every time you return).
    /// Grass grows where the terrain is painted with its grass layer; plants gather in patches. Close by the full
    /// clumps are drawn, further out lighter versions, thinning out towards the edge so there is no hard line.
    /// </summary>
    public class FoliageField : MonoBehaviour
    {
        [System.Serializable]
        public class Kind
        {
            public string name;
            public Mesh near, far, farthest;    // far / farthest may be null (then the next closer one is used, thinned)
            public Material material;
            public float perM2 = 0.1f;          // instances per square metre where it grows fully
            public Vector2 scale = new Vector2(0.8f, 1.2f);
            public float patchy = 0f;           // 0 even cover .. 1 only in scattered patches
            public float patchScale = 0.05f;    // size of the patches (noise frequency)
            public float maxDist = 45f;
        }

        public Kind[] kinds;
        public int layer = 0;                   // the terrain layer the foliage grows on
        public float minLayer = 0.3f;
        public float seaLevel = -9999f, padRadius = 0f, maxSteep = 40f, nearDist = 16f, midDist = 22f;
        public int seed = 1;
        public float cityHalf = 0f;
        public float cityCx = 0f;               // the city square's centre along x
        public float wildCityHalf = 0f;         // the ruined city: grass takes the pavement back, whatever the ground was painted             // a paved square round the origin (Earth's living city) where nothing grows

        /// <summary>Forget the plants made so far (the rules changed, e.g. the city came or went).</summary>
        public void Refresh() { chunks.Clear(); }
        const float Chunk = 6f;

        class Bag { public List<Matrix4x4>[] m; public Bounds b; }
        readonly Dictionary<long, Bag> chunks = new Dictionary<long, Bag>();
        readonly List<long> drop = new List<long>();
        Terrain t; RenderParams[] rps; int reach; float maxAll;
        readonly Plane[] planes = new Plane[6];
        static readonly int PushId = Shader.PropertyToID("_FoliagePush");

        void Start()
        {
            t = Terrain.activeTerrain;
            if (kinds == null) kinds = new Kind[0];
            rps = new RenderParams[kinds.Length];
            for (int i = 0; i < kinds.Length; i++)
                rps[i] = new RenderParams(kinds[i].material) { shadowCastingMode = ShadowCastingMode.Off, receiveShadows = true, layer = gameObject.layer };
            foreach (var k in kinds) maxAll = Mathf.Max(maxAll, k.maxDist);
            reach = Mathf.CeilToInt(maxAll / Chunk) + 1;
        }

        static long Key(int x, int z) => ((long)x << 32) ^ (uint)z;

        Bag Make(int cx, int cz)
        {
            var b = new Bag { m = new List<Matrix4x4>[kinds.Length] };
            for (int i = 0; i < kinds.Length; i++) b.m[i] = new List<Matrix4x4>();
            var td = t.terrainData; Vector3 tp = t.transform.position, size = td.size;
            int AR = td.alphamapResolution;
            float x0 = cx * Chunk, z0 = cz * Chunk;
            int ax0 = Mathf.Clamp(Mathf.FloorToInt((x0 - tp.x) / size.x * AR), 0, AR - 1), az0 = Mathf.Clamp(Mathf.FloorToInt((z0 - tp.z) / size.z * AR), 0, AR - 1);
            int ax1 = Mathf.Clamp(Mathf.CeilToInt((x0 + Chunk - tp.x) / size.x * AR), ax0 + 1, AR), az1 = Mathf.Clamp(Mathf.CeilToInt((z0 + Chunk - tp.z) / size.z * AR), az0 + 1, AR);
            float[,,] a = td.GetAlphamaps(ax0, az0, ax1 - ax0, az1 - az0);
            float ymin = float.MaxValue, ymax = float.MinValue;
            for (int k = 0; k < kinds.Length; k++)
            {
                var kd = kinds[k];
                var r = new System.Random(seed * 7919 + k * 104729 + cx * 73856093 ^ cz * 19349663);
                float R() => (float)r.NextDouble();
                int n = Mathf.RoundToInt(Chunk * Chunk * kd.perM2);
                for (int i = 0; i < n; i++)
                {
                    float x = x0 + R() * Chunk, z = z0 + R() * Chunk;
                    if (x * x + z * z < padRadius * padRadius) continue;
                    if (Mathf.Abs(x - cityCx) < cityHalf && Mathf.Abs(z) < cityHalf) continue;
                    float u = (x - tp.x) / size.x, v = (z - tp.z) / size.z;
                    if (u < 0f || v < 0f || u > 1f || v > 1f) continue;
                    int ix = Mathf.Clamp((int)(u * AR) - ax0, 0, a.GetLength(1) - 1), iz = Mathf.Clamp((int)(v * AR) - az0, 0, a.GetLength(0) - 1);
                    float w = a[iz, ix, Mathf.Min(layer, a.GetLength(2) - 1)];
                    if (Mathf.Abs(x - cityCx) < wildCityHalf && Mathf.Abs(z) < wildCityHalf)                 // patches of bare cracked pavement between
                        w = Mathf.PerlinNoise(x * 0.035f + 3.1f, z * 0.035f + 7.7f) > 0.32f ? 1f : 0f;
                    if (w < minLayer) continue;
                    if (kd.patchy > 0f)
                    {
                        float pn = Mathf.PerlinNoise(x * kd.patchScale + k * 31.7f, z * kd.patchScale + k * 17.3f);
                        if (R() > Mathf.Clamp01((pn - kd.patchy * 0.75f) * 3f)) continue;
                    }
                    if (R() > Mathf.Clamp01((w - minLayer) / 0.3f)) continue;          // thinning at the edge of the grassland
                    if (td.GetSteepness(u, v) > maxSteep) continue;
                    float y = t.SampleHeight(new Vector3(x, 0f, z)) + tp.y;
                    if (y < seaLevel) continue;
                    Vector3 nrm = td.GetInterpolatedNormal(u, v);
                    var rot = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(Vector3.up, nrm), 0.6f) * Quaternion.Euler(0f, R() * 360f, 0f);
                    float s = Mathf.Lerp(kd.scale.x, kd.scale.y, R());
                    b.m[k].Add(Matrix4x4.TRS(new Vector3(x, y - 0.02f, z), rot, new Vector3(s, s * Mathf.Lerp(0.85f, 1.15f, R()), s)));
                    ymin = Mathf.Min(ymin, y); ymax = Mathf.Max(ymax, y);
                }
            }
            if (ymin > ymax) { ymin = ymax = t.SampleHeight(new Vector3(x0 + Chunk * 0.5f, 0f, z0 + Chunk * 0.5f)) + tp.y; }
            b.b = new Bounds(new Vector3(x0 + Chunk * 0.5f, (ymin + ymax) * 0.5f + 0.6f, z0 + Chunk * 0.5f), new Vector3(Chunk + 3f, ymax - ymin + 3f, Chunk + 3f));
            return b;
        }

        void Update()
        {
            if (t == null || kinds == null || kinds.Length == 0) return;
            var cam = Camera.main; if (cam == null) return;
            Vector3 p = cam.transform.position;
            // the walker's feet push the grass aside
            var walker = AstronautController.Current;
            if (walker != null && walker.isActiveAndEnabled) Shader.SetGlobalVector(PushId, new Vector4(walker.transform.position.x, walker.transform.position.y, walker.transform.position.z, 0.9f));
            else Shader.SetGlobalVector(PushId, new Vector4(0f, -99999f, 0f, 0.01f));
            float ground = t.SampleHeight(p) + t.transform.position.y;
            if (p.y - ground > 120f) return;                       // flying high: too small to see
            GeometryUtility.CalculateFrustumPlanes(cam, planes);
            int pcx = Mathf.FloorToInt(p.x / Chunk), pcz = Mathf.FloorToInt(p.z / Chunk);
            int made = 0;
            for (int dz = -reach; dz <= reach; dz++)
                for (int dx = -reach; dx <= reach; dx++)
                {
                    float cxm = (pcx + dx + 0.5f) * Chunk, czm = (pcz + dz + 0.5f) * Chunk;
                    float d = Mathf.Sqrt((cxm - p.x) * (cxm - p.x) + (czm - p.z) * (czm - p.z));
                    if (d > maxAll + Chunk * 0.7f) continue;
                    long key = Key(pcx + dx, pcz + dz);
                    if (!chunks.TryGetValue(key, out var b))
                    {
                        if (made >= 10) continue;                    // spread the work over frames
                        b = Make(pcx + dx, pcz + dz); chunks[key] = b; made++;
                    }
                    if (!GeometryUtility.TestPlanesAABB(planes, b.b)) continue;
                    for (int k = 0; k < kinds.Length; k++)
                    {
                        var kd = kinds[k]; var list = b.m[k];
                        if (list.Count == 0 || d > kd.maxDist + Chunk * 0.7f) continue;
                        Mesh mesh = kd.near; bool near = true;
                        if (d >= nearDist && kd.far != null) { mesh = kd.far; near = false; }
                        if (d >= midDist && kd.farthest != null) mesh = kd.farthest;
                        // thin out over the last stretch (the list is in random order, so a prefix is a random subset)
                        float keep = Mathf.Clamp01((kd.maxDist + Chunk * 0.7f - d) / (kd.maxDist * 0.35f));
                        if (!near) keep *= 0.75f;
                        int count = Mathf.RoundToInt(list.Count * keep);
                        if (count <= 0) continue;
                        Graphics.RenderMeshInstanced(rps[k], mesh, 0, list, count);
                    }
                }
            if (chunks.Count > 1500)
            {
                drop.Clear();
                foreach (var kv in chunks)
                {
                    int cx = (int)(kv.Key >> 32), cz = (int)(uint)kv.Key;
                    if (Mathf.Abs(cx - pcx) > reach + 3 || Mathf.Abs(cz - pcz) > reach + 3) drop.Add(kv.Key);
                }
                foreach (var k in drop) chunks.Remove(k);
            }
        }
    }
}
