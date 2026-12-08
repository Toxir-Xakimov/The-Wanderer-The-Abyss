using System.Collections.Generic;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace Wanderer
{
    /// <summary>
    /// The owner's 2303 city (futuristic_city_2303_3m_faces.glb, converted by Tools/city2303.py into
    /// Resources/City2303.bytes): 1.3 km of towers, plazas, roads, elevated ways and ~200 000 little people and cars.
    /// The meshes are made once from the bytes when the city first appears and shared by every copy (living city,
    /// ruin, film). Buildings get colliders; the people are drawn only near the camera and are gone in the ruin.
    /// </summary>
    public class City2303 : MonoBehaviour
    {
        public Material material;
        public bool ruin;                  // no people, colliders on, the ruin material
        public bool colliders = true;
        public bool people = true;
        public float peopleDist = 260f;
        public float forceNight = -1f;     // >= 0: fixed night amount (the film)

        struct Chunk { public int tx, tz, group; public Mesh mesh; public Bounds b; }
        static List<Chunk> chunks;
        static bool baked;
        readonly List<(MeshRenderer r, Vector3 c)> crowd = new List<(MeshRenderer, Vector3)>();
        bool built;
        Light sun;
        static readonly int NightId = Shader.PropertyToID("_CityNight");

        static int forcedOn;               // a city with a fixed night is showing: the others leave _CityNight alone
        void Awake() { Build(); }
        void OnEnable() { if (forceNight >= 0f) forcedOn++; }
        void OnDisable() { if (forceNight >= 0f) forcedOn--; }

        public void Build()
        {
            if (built) return;
            built = true;
            Load();
            if (chunks == null) return;
            if (colliders && !baked) BakeAll();
            foreach (var c in chunks)
            {
                if (c.group == 1 && (ruin || !people)) continue;
                var g = new GameObject(c.group == 0 ? "Buildings " + c.tx + "," + c.tz : c.group == 1 ? "People " + c.tx + "," + c.tz : "Ground and roads");
                g.transform.SetParent(transform, false);
                g.isStatic = true;
                g.AddComponent<MeshFilter>().sharedMesh = c.mesh;
                var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = material;
                r.shadowCastingMode = c.group == 1 ? ShadowCastingMode.Off : ShadowCastingMode.On;
                r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.BlendProbes;
                if (c.group == 1) { crowd.Add((r, c.b.center)); r.enabled = !Application.isPlaying; }
                if (colliders && c.group != 1) g.AddComponent<MeshCollider>().sharedMesh = c.mesh;
            }
        }

        static void Load()
        {
            if (chunks != null) return;
            var ta = Resources.Load<TextAsset>("City2303");
            if (ta == null) { Debug.LogWarning("[Wanderer] City2303.bytes missing"); return; }
            var t0 = Time.realtimeSinceStartup;
            var data = ta.GetData<byte>();
            int p = 0;
            int I() { int v = data[p] | data[p + 1] << 8 | data[p + 2] << 16 | data[p + 3] << 24; p += 4; return v; }
            float F() { int v = I(); return System.BitConverter.Int32BitsToSingle(v); }
            p = 4; int count = I(); I();
            chunks = new List<Chunk>(count);
            var layout = new[] {
                new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
                new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.Float16, 4),
                new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4) };
            for (int k = 0; k < count; k++)
            {
                int tx = I(), tz = I(), grp = I(), vc = I(), ic = I(), big = I();
                var mn = new Vector3(F(), F(), F()); var mx = new Vector3(F(), F(), F());
                var m = new Mesh { name = "City2303 " + tx + "," + tz + " " + grp };
                m.SetVertexBufferParams(vc, layout);
                m.SetVertexBufferData(data.GetSubArray(p, vc * 24), 0, 0, vc * 24, 0, MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontRecalculateBounds);
                p += vc * 24;
                int ib = ic * (big == 1 ? 4 : 2);
                m.SetIndexBufferParams(ic, big == 1 ? IndexFormat.UInt32 : IndexFormat.UInt16);
                m.SetIndexBufferData(data.GetSubArray(p, ib), 0, 0, ib, MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontRecalculateBounds);
                p += (ib + 3) & ~3;
                var b = new Bounds(); b.SetMinMax(mn, mx);
                m.SetSubMesh(0, new SubMeshDescriptor(0, ic) { bounds = b, vertexCount = vc }, MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices);
                m.bounds = b;
                m.UploadMeshData(false);                      // keep a CPU copy: the colliders need it
                chunks.Add(new Chunk { tx = tx, tz = tz, group = grp, mesh = m, b = b });
            }
            Resources.UnloadAsset(ta);
            Debug.Log("[Wanderer] City2303 loaded: " + count + " pieces in " + (Time.realtimeSinceStartup - t0).ToString("0.00") + " s");
        }

        /// <summary>Cooks the collision meshes for the buildings and roads on all cores at once.</summary>
        static void BakeAll()
        {
            baked = true;
            var ids = new List<EntityId>();
            foreach (var c in chunks) if (c.group != 1) ids.Add(c.mesh.GetEntityId());
            var t0 = Time.realtimeSinceStartup;
            System.Threading.Tasks.Parallel.For(0, ids.Count, i => Physics.BakeMesh(ids[i], false));
            Debug.Log("[Wanderer] City2303 colliders cooked in " + (Time.realtimeSinceStartup - t0).ToString("0.00") + " s");
        }

        void Update()
        {
            var cam = Camera.main;
            if (cam != null && crowd.Count > 0 && Time.frameCount % 8 == 0)
            {
                Vector3 cp = cam.transform.position;
                float d2 = peopleDist * peopleDist;
                foreach (var (r, c) in crowd)
                {
                    Vector3 w = transform.TransformPoint(c);
                    float dx = w.x - cp.x, dz = w.z - cp.z, dy = w.y - cp.y;
                    r.enabled = dx * dx + dz * dz + dy * dy * 0.25f < d2;
                }
            }
            float night;
            if (forceNight < 0f && forcedOn > 0) return;
            if (forceNight >= 0f) night = forceNight;
            else
            {
                if (sun == null || !sun.isActiveAndEnabled) sun = RenderSettings.sun;
                float elev = sun != null ? -sun.transform.forward.y : 1f;
                night = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.06f, 0.14f, elev));
            }
            Shader.SetGlobalFloat(NightId, night);
        }
    }
}
