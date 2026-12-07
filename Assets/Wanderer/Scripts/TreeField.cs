using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Wanderer
{
    /// <summary>
    /// Draws the terrain's trees with GPU instancing instead of letting the terrain handle them one by one.
    /// With tens of thousands of trees the terrain spends about half of every frame on the CPU deciding, per tree,
    /// whether and at which level of detail to draw it. Here the trees are sorted into large chunks once: a chunk
    /// out of view or out of range is skipped whole, and a chunk wholly inside one level-of-detail band is handed to
    /// the GPU in one go. Only the few chunks that straddle a band are sorted tree by tree.
    ///
    /// The look is unchanged: the same meshes, materials, shadow settings and LOD switch points as the tree
    /// prefabs' LODGroups. The trees stay in the terrain data, so their colliders keep working. The terrain's own
    /// tree distance (set by the quality settings) is taken over as this component's draw distance, and the
    /// terrain itself is then told to draw no trees.
    /// </summary>
    [RequireComponent(typeof(Terrain))]
    public class TreeField : MonoBehaviour
    {
        const float ChunkSize = 128f;
        const int MaxPerCall = 1023;                 // instances per draw call that every graphics API accepts

        /// <summary>One level of detail of one tree kind, and what is queued to draw with it this frame.</summary>
        class Level
        {
            public Mesh mesh;
            public RenderParams[] passes;            // one per submesh (bark, leaves)
            public float screenHeight;               // the LODGroup threshold this level is shown down to
            public float end;                        // ...turned into a camera distance each frame
            public readonly List<Matrix4x4> queue = new List<Matrix4x4>(1024);
        }

        class Kind { public Level[] levels; public float size; }

        class Chunk
        {
            public Bounds bounds;
            public float radius;                     // half the diagonal: how far any tree is from the centre
            public Matrix4x4[][] trees;              // per kind
            public Vector3[][] spots;                // per kind, tree positions for the per-tree LOD choice
        }

        Terrain terrain;
        Kind[] kinds;
        Chunk[] chunks;
        float distance = 1800f;
        readonly Plane[] frustum = new Plane[6];

        void OnEnable()
        {
            terrain = GetComponent<Terrain>();
            if (kinds == null) Build();
            TakeOverDistance();
        }

        void OnDisable()
        {
            // hand the trees back to the terrain
            if (terrain != null && terrain.treeDistance <= 0f) terrain.treeDistance = distance;
        }

        /// <summary>The quality settings write the tree distance to the terrain; take it and keep the terrain's at 0.</summary>
        void TakeOverDistance()
        {
            if (terrain == null || terrain.treeDistance <= 0f) return;
            distance = terrain.treeDistance;
            terrain.treeDistance = 0f;
        }

        void Build()
        {
            var td = terrain.terrainData;
            var protos = td.treePrototypes;
            kinds = new Kind[protos.Length];
            for (int i = 0; i < protos.Length; i++) kinds[i] = MakeKind(protos[i].prefab);

            // sort the trees into chunks
            Vector3 size = td.size, origin = terrain.transform.position;
            int cols = Mathf.Max(1, Mathf.CeilToInt(size.x / ChunkSize)), rows = Mathf.Max(1, Mathf.CeilToInt(size.z / ChunkSize));
            var lists = new Dictionary<int, (List<Matrix4x4>[] m, List<Vector3>[] p, Bounds b)>();
            foreach (var ti in td.treeInstances)
            {
                if (ti.prototypeIndex < 0 || ti.prototypeIndex >= kinds.Length || kinds[ti.prototypeIndex] == null) continue;
                Vector3 pos = Vector3.Scale(ti.position, size) + origin;
                int cx = Mathf.Clamp((int)(ti.position.x * cols), 0, cols - 1), cz = Mathf.Clamp((int)(ti.position.z * rows), 0, rows - 1);
                int key = cz * cols + cx;
                if (!lists.TryGetValue(key, out var c))
                {
                    c = (NewLists<Matrix4x4>(kinds.Length), NewLists<Vector3>(kinds.Length), new Bounds(pos, Vector3.zero));
                }
                var scale = new Vector3(ti.widthScale, ti.heightScale, ti.widthScale);
                c.m[ti.prototypeIndex].Add(Matrix4x4.TRS(pos, Quaternion.Euler(0f, ti.rotation * Mathf.Rad2Deg, 0f), scale));
                c.p[ti.prototypeIndex].Add(pos);
                float reach = kinds[ti.prototypeIndex].size * Mathf.Max(ti.widthScale, ti.heightScale);
                c.b.Encapsulate(new Bounds(pos + Vector3.up * reach * 0.5f, new Vector3(reach * 0.5f, reach, reach * 0.5f)));
                lists[key] = c;
            }

            chunks = new Chunk[lists.Count];
            int n = 0;
            foreach (var c in lists.Values)
            {
                var chunk = new Chunk { bounds = c.b, radius = c.b.extents.magnitude, trees = new Matrix4x4[kinds.Length][], spots = new Vector3[kinds.Length][] };
                for (int k = 0; k < kinds.Length; k++) { chunk.trees[k] = c.m[k].ToArray(); chunk.spots[k] = c.p[k].ToArray(); }
                chunks[n++] = chunk;
            }
        }

        static List<T>[] NewLists<T>(int n)
        {
            var a = new List<T>[n];
            for (int i = 0; i < n; i++) a[i] = new List<T>();
            return a;
        }

        Kind MakeKind(GameObject prefab)
        {
            if (prefab == null) return null;
            int layer = prefab.layer;
            var group = prefab.GetComponent<LODGroup>();
            if (group == null)
            {
                // a tree without levels of detail: one level, shown as far as the draw distance
                var single = MakeLevel(prefab.GetComponentInChildren<MeshRenderer>(), 0f, layer);
                return single == null ? null : new Kind { levels = new[] { single }, size = single.mesh.bounds.size.magnitude };
            }
            var lods = group.GetLODs();
            var levels = new List<Level>();
            foreach (var lod in lods)
            {
                var level = lod.renderers.Length > 0 ? MakeLevel(lod.renderers[0] as MeshRenderer, lod.screenRelativeTransitionHeight, layer) : null;
                if (level != null) levels.Add(level);
            }
            return levels.Count == 0 ? null : new Kind { levels = levels.ToArray(), size = group.size };
        }

        static Level MakeLevel(MeshRenderer r, float screenHeight, int layer)
        {
            if (r == null) return null;
            var mf = r.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) return null;
            var mats = r.sharedMaterials;
            int subs = Mathf.Min(mats.Length, mf.sharedMesh.subMeshCount);
            var passes = new RenderParams[subs];
            for (int s = 0; s < subs; s++)
                passes[s] = new RenderParams(mats[s])
                {
                    shadowCastingMode = r.shadowCastingMode,
                    receiveShadows = r.receiveShadows,
                    layer = layer,
                };
            return new Level { mesh = mf.sharedMesh, passes = passes, screenHeight = screenHeight };
        }

        void LateUpdate()
        {
            TakeOverDistance();
            var cam = Camera.main;
            if (cam == null || chunks == null || distance <= 0f) return;

            // the distance at which each level hands over, as the LODGroup would work it out for this camera
            float perHeight = 0.5f / Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * QualitySettings.lodBias;
            foreach (var kind in kinds)
            {
                if (kind == null) continue;
                for (int l = 0; l < kind.levels.Length; l++)
                {
                    var level = kind.levels[l];
                    level.end = level.screenHeight > 0f ? kind.size * perHeight / level.screenHeight : float.MaxValue;
                    level.queue.Clear();
                }
            }

            Vector3 eye = cam.transform.position;
            GeometryUtility.CalculateFrustumPlanes(cam, frustum);
            foreach (var chunk in chunks)
            {
                float centre = Vector3.Distance(eye, chunk.bounds.center);
                float near = centre - chunk.radius, far = centre + chunk.radius;
                if (near > distance || !GeometryUtility.TestPlanesAABB(frustum, chunk.bounds)) continue;
                for (int k = 0; k < kinds.Length; k++)
                {
                    var kind = kinds[k];
                    var trees = chunk.trees[k];
                    if (kind == null || trees.Length == 0) continue;
                    int a = LevelAt(kind, Mathf.Max(0f, near)), b = LevelAt(kind, far);
                    if (a == b && a >= 0 && far <= distance) { kind.levels[a].queue.AddRange(trees); continue; }
                    // this chunk straddles a switch point (or the draw distance): choose tree by tree
                    var spots = chunk.spots[k];
                    for (int i = 0; i < trees.Length; i++)
                    {
                        float d = Vector3.Distance(eye, spots[i]);
                        if (d > distance) continue;
                        int l = LevelAt(kind, d);
                        if (l >= 0) kind.levels[l].queue.Add(trees[i]);
                    }
                }
            }

            foreach (var kind in kinds)
            {
                if (kind == null) continue;
                foreach (var level in kind.levels)
                {
                    int count = level.queue.Count;
                    if (count == 0) continue;
                    for (int s = 0; s < level.passes.Length; s++)
                        for (int start = 0; start < count; start += MaxPerCall)
                            Graphics.RenderMeshInstanced(level.passes[s], level.mesh, s, level.queue, Mathf.Min(MaxPerCall, count - start), start);
                }
            }
        }

        /// <summary>Which level shows at this distance, or -1 when the tree is too small to draw at all.</summary>
        static int LevelAt(Kind kind, float d)
        {
            for (int l = 0; l < kind.levels.Length; l++)
                if (d <= kind.levels[l].end) return l;
            return -1;
        }
    }
}
