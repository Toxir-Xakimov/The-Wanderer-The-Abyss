using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Wanderer.EditorTools
{
    /// <summary>
    /// The animals. Smooth lofted bodies and heads, jointed legs (hip and knee pivots the Creature script swings),
    /// necks, tails, ears, eyes and antlers. Earth: deer, wolves, brown bears and polar bears. Elsewhere: Lumina
    /// grazers (six-legged, glowing), swarmers (small biting insects), floaters (drifting jellyfish), hoppers
    /// (two-legged bounders), Xenoclaws (raptor hunters) and brutes (armoured heavyweights).
    /// </summary>
    public static partial class PlanetBuilder
    {
        class Q
        {
            public float bulk = 0.22f, L = 1.6f, H = 1.3f, W = 0.3f, neck = 0.5f, neckUp = 35f, headL = 0.4f, headW = 0.13f, snout = 0.2f, ear = 0.1f, tail = 0.2f, leg = 0.06f, splay;
            public int legs = 4;
            public Color fur, belly, dark = new Color(0.06f, 0.05f, 0.05f), glow;
            public bool antlers, hooves, plates, glowSpots, mandibles, hump;
        }

        static Texture2D furTex;
        static readonly Dictionary<string, Mesh> faunaMeshes = new Dictionary<string, Mesh>();
        static readonly Dictionary<string, Material> faunaMats = new Dictionary<string, Material>();

        static Texture2D FurTexture()
        {
            if (furTex != null && AssetDatabase.GetAssetPath(furTex).StartsWith(Gen)) return furTex;
            var t = new Texture2D(256, 256, TextureFormat.RGBA32, true) { name = "Fur", wrapMode = TextureWrapMode.Repeat };
            var px = new Color[256 * 256];
            for (int y = 0; y < 256; y++)
                for (int x = 0; x < 256; x++)
                {
                    float u = x / 256f, v = y / 256f;
                    float streak = Mathf.PerlinNoise(u * 40f, v * 6f) * 0.55f + Mathf.PerlinNoise(u * 90f, v * 14f) * 0.3f + Mathf.PerlinNoise(u * 6f, v * 6f) * 0.25f;
                    float c = Mathf.Lerp(0.72f, 1.08f, streak);
                    px[y * 256 + x] = new Color(c, c, c, 1f);
                }
            t.SetPixels(px); t.Apply(true);
            furTex = Save(t, Gen + "/FurTex.asset");
            return furTex;
        }

        static Material FMat(string name, Color c, float smooth, bool fur = true, Color? glow = null)
        {
            string key = name;
            if (faunaMats.TryGetValue(key, out var m) && m != null && AssetDatabase.GetAssetPath(m).StartsWith(Gen)) return m;
            m = Lit("Fauna_" + name, c, smooth, fur ? FurTexture() : null, fur ? new Vector2(2f, 2f) : (Vector2?)null, glow);
            faunaMats[key] = m;
            return m;
        }

        static Mesh FMesh(string name, System.Func<Mesh> make)
        {
            if (faunaMeshes.TryGetValue(name, out var m) && m != null && AssetDatabase.GetAssetPath(m).StartsWith(Gen)) return m;
            m = Save(make(), Gen + "/Fauna_" + name + ".asset");
            faunaMeshes[name] = m;
            return m;
        }

        /// <summary>A lathe whose triangles all face away from its axis (y).</summary>
        static Mesh LatheOut(string name, Vector2[] prof, int seg)
        {
            var m = Lathe(name, prof, seg);
            var v = m.vertices; var t = m.triangles;
            float cy = 0f; foreach (var p in prof) cy += p.y / prof.Length;
            for (int i = 0; i < t.Length; i += 3)
            {
                Vector3 a = v[t[i]], b = v[t[i + 1]], c = v[t[i + 2]];
                Vector3 mid = (a + b + c) / 3f;
                Vector3 outw = new Vector3(mid.x, 0f, mid.z);
                if (outw.sqrMagnitude < 1e-5f) outw = Vector3.up * (mid.y - cy);
                else outw += Vector3.up * (mid.y - cy) * 0.15f;
                if (Vector3.Dot(Vector3.Cross(b - a, c - a), outw) < 0f) { int k = t[i + 1]; t[i + 1] = t[i + 2]; t[i + 2] = k; }
            }
            m.triangles = t; m.RecalculateNormals(); m.RecalculateBounds();
            return m;
        }

        /// <summary>A tapered limb hanging down from its pivot: radius r0 at the top, r1 at length 'len', rounded ends.</summary>
        static Mesh Limb(float len, float r0, float r1)
        {
            string key = "Limb_" + Mathf.RoundToInt(len * 100) + "_" + Mathf.RoundToInt(r0 * 1000) + "_" + Mathf.RoundToInt(r1 * 1000);
            return FMesh(key, () => LatheOut(key, new[] {
                new Vector2(0f, r0 * 0.7f), new Vector2(r0 * 0.75f, r0 * 0.45f), new Vector2(r0, 0f), new Vector2(Mathf.Lerp(r0, r1, 0.45f) * 1.04f, -len * 0.45f),
                new Vector2(r1, -len), new Vector2(r1 * 0.7f, -len - r1 * 0.55f), new Vector2(0f, -len - r1 * 0.75f) }, 12));
        }

        static Mesh EarMesh() => FMesh("Ear", () => LatheOut("Ear", new[] { new Vector2(0f, 0f), new Vector2(0.5f, 0.05f), new Vector2(0.38f, 0.5f), new Vector2(0f, 1f) }, 10));

        /// <summary>A thin tapered piece from a to b (antler tines); 'thick' is its diameter at the base.</summary>
        static void Bone(Transform parent, Material mat, Vector3 a, Vector3 b, float thick)
        {
            Vector3 d = b - a;
            var go = Skin(parent, "Antler", Limb(1f, 0.5f, 0.3f), a, Vector3.zero, new Vector3(thick, d.magnitude, thick), mat);
            go.transform.localRotation = Quaternion.FromToRotation(Vector3.down, d.normalized);
        }

        static Transform Pivot(Transform parent, string name, Vector3 pos, Vector3 rot)
        {
            var t = new GameObject(name).transform; t.SetParent(parent, false);
            t.localPosition = pos; t.localEulerAngles = rot;
            return t;
        }

        static GameObject Skin(Transform parent, string name, Mesh mesh, Vector3 pos, Vector3 rot, Vector3 scale, params Material[] mats)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos; go.transform.localEulerAngles = rot; go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterials = mats; r.shadowCastingMode = ShadowCastingMode.On;
            return go;
        }

        /// <summary>A leg: a hip pivot (swung), thigh, a knee pivot (bent), shin and a hoof or paw at the ground.</summary>
        static void Leg(Transform parent, Vector3 at, float upper, float lower, float r, Material fur, Material foot, bool hoof, float splay,
                        List<Transform> hips, List<Transform> knees)
        {
            var mount = Pivot(parent, "Leg mount", at, new Vector3(0f, 0f, splay));
            var hip = Pivot(mount, "Hip", Vector3.zero, Vector3.zero);
            Skin(hip, "Thigh", Limb(upper, r * 1.55f, r), Vector3.zero, Vector3.zero, Vector3.one, fur);
            var knee = Pivot(hip, "Knee", new Vector3(0f, -upper, 0f), Vector3.zero);
            Skin(knee, "Shin", Limb(lower, r, r * 0.72f), Vector3.zero, Vector3.zero, Vector3.one, fur);
            if (hoof) Skin(knee, "Hoof", Limb(r * 1.2f, r * 0.8f, r * 0.95f), new Vector3(0f, -lower + r * 0.6f, r * 0.15f), Vector3.zero, Vector3.one, foot);
            else Skin(knee, "Paw", Ball, new Vector3(0f, -lower + r * 0.15f, r * 0.35f), Vector3.zero, new Vector3(r * 1.7f, r * 0.9f, r * 2.1f), foot);
            hips.Add(hip); knees.Add(knee);
        }

        /// <summary>Four- or six-legged animals: deer, wolf, bears, grazers, brutes, swarmers.</summary>
        static GameObject Quad(string name, Q q)
        {
            var root = new GameObject(name);
            var model = Pivot(root.transform, "Model", Vector3.zero, Vector3.zero);
            float T = q.H * q.bulk, L = q.L, W = q.W;
            float legLen = q.H - T * 1.1f;
            var body = Pivot(model, "Body", new Vector3(0f, legLen + T * 0.4f, 0f), Vector3.zero);
            Material fur = FMat(name + "Fur", q.fur, 0.12f), belly = FMat(name + "Belly", q.belly, 0.1f), dark = FMat(name + "Dark", q.dark, 0.35f, false);
            Material eye = FMat(name + "Eye", new Color(0.02f, 0.02f, 0.02f), 0.95f, false, q.glow.maxColorComponent > 0f && q.mandibles ? q.glow * 2f : (Color?)null);

            var secs = new[]
            {
                new Sec(-0.5f * L, 0.3f * W, 0.4f * T, 0.3f * T, 0.1f * T, 2.2f),
                new Sec(-0.44f * L, 0.82f * W, 0.85f * T, 0.75f * T, 0.05f * T, 2.3f),
                new Sec(-0.25f * L, W, T, T, 0f, 2.4f),
                new Sec(0.05f * L, 0.9f * W, 0.95f * T, 1.02f * T, -0.05f * T, 2.4f),
                new Sec(0.3f * L, 1.02f * W, 1.1f * T, 0.95f * T, 0.06f * T, 2.4f),
                new Sec(0.45f * L, 0.75f * W, 0.92f * T, 0.65f * T, 0.14f * T, 2.3f),
                new Sec(0.52f * L, 0.3f * W, 0.45f * T, 0.3f * T, 0.22f * T, 2.1f),
            };
            Skin(body, "Torso", FMesh(name + "Torso", () => Loft(name + "Torso", secs, 28, true)), Vector3.zero, Vector3.zero, Vector3.one, fur, belly);
            if (q.hump) Skin(body, "Shoulder hump", Ball, new Vector3(0f, T * 0.75f, 0.22f * L), Vector3.zero, new Vector3(W * 1.55f, T * 0.9f, L * 0.32f), fur);
            if (q.plates)
                for (int i = 0; i < 4; i++)
                    Skin(body, "Armour plate", Ball, new Vector3(0f, T * 0.85f, (0.3f - i * 0.22f) * L), new Vector3(-8f + i * 5f, 0f, 0f), new Vector3(W * 1.7f, T * 0.45f, L * 0.24f), dark);
            if (q.glowSpots)
            {
                var gm = FMat(name + "Glow", Color.black, 0.5f, false, q.glow * 2.2f);
                for (int i = 0; i < 7; i++)
                    foreach (float sx in new[] { -1f, 1f })
                        Skin(body, "Glow spot", Ball, new Vector3(sx * W * 0.72f, T * 0.45f, (0.38f - i * 0.12f) * L), Vector3.zero, Vector3.one * W * 0.22f, gm);
            }

            // neck and head (static pivots carry the rest pose; the Joint children are what the script turns)
            var neckBase = Pivot(body, "Neck base", new Vector3(0f, T * 0.55f, 0.43f * L), new Vector3(-q.neckUp, 0f, 0f));
            var neck = Pivot(neckBase, "Neck joint", Vector3.zero, Vector3.zero);
            float nw = Mathf.Max(W * 0.42f, q.headW * 0.8f);
            if (q.neck > 0.05f)
            {
                var ns = new[] { new Sec(-0.15f, nw * 1.25f, nw * 1.25f, nw * 1.2f, 0f, 2.2f), new Sec(q.neck * 0.5f, nw * 0.9f, nw * 0.9f, nw * 0.85f, 0f, 2.2f), new Sec(q.neck + 0.05f, nw * 0.72f, nw * 0.75f, nw * 0.7f, 0f, 2.2f) };
                Skin(neck, "Neck", FMesh(name + "Neck", () => Loft(name + "Neck", ns, 20, false)), Vector3.zero, Vector3.zero, Vector3.one, fur);
            }
            var headBase = Pivot(neck, "Head base", new Vector3(0f, 0f, q.neck), new Vector3(q.neckUp * 0.9f, 0f, 0f));
            var head = Pivot(headBase, "Head joint", Vector3.zero, Vector3.zero);
            float hw = q.headW, hl = q.headL, sn = q.snout;
            var hs = new[]
            {
                new Sec(-0.35f * hl, 0.55f * hw, 0.6f * hw, 0.5f * hw, 0f, 2.2f),
                new Sec(-0.1f * hl, hw, hw, 0.85f * hw, 0f, 2.3f),
                new Sec(0.22f * hl, 0.95f * hw, 0.88f * hw, 0.8f * hw, -0.05f * hw, 2.3f),
                new Sec(0.5f * hl, 0.68f * hw, 0.58f * hw, 0.6f * hw, -0.18f * hw, 2.2f),
                new Sec(0.5f * hl + sn * 0.6f, 0.46f * hw, 0.4f * hw, 0.42f * hw, -0.28f * hw, 2.2f),
                new Sec(0.5f * hl + sn, 0.32f * hw, 0.28f * hw, 0.3f * hw, -0.32f * hw, 2.1f),
                new Sec(0.55f * hl + sn, 0.06f * hw, 0.06f * hw, 0.06f * hw, -0.34f * hw, 2f),
            };
            Skin(head, "Head", FMesh(name + "Head", () => Loft(name + "Head", hs, 24, true)), Vector3.zero, Vector3.zero, Vector3.one, fur, belly);
            Skin(head, "Nose", Ball, new Vector3(0f, -0.28f * hw, 0.5f * hl + sn), Vector3.zero, new Vector3(0.36f * hw, 0.26f * hw, 0.22f * hw), dark);
            foreach (float sx in new[] { -1f, 1f })
            {
                Skin(head, "Eye", Ball, new Vector3(sx * 0.78f * hw, 0.3f * hw, 0.18f * hl), Vector3.zero, Vector3.one * 0.26f * hw, eye);
                Skin(head, "Ear", EarMesh(), new Vector3(sx * 0.55f * hw, 0.78f * hw, -0.12f * hl), new Vector3(-20f, sx * 25f, sx * -28f), new Vector3(q.ear * 0.75f, q.ear * 1.6f, q.ear * 0.35f), fur);
                if (q.antlers)
                {
                    Material bone = FMat("Antler", new Color(0.55f, 0.45f, 0.33f), 0.25f, false);
                    Vector3 b0 = new Vector3(sx * 0.35f * hw, 0.85f * hw, -0.05f * hl), b1 = b0 + new Vector3(sx * 0.18f, 0.32f, -0.05f), b2 = b1 + new Vector3(sx * 0.08f, 0.3f, -0.12f);
                    Bone(head, bone, b0, b1, 0.05f);
                    Bone(head, bone, b1, b2, 0.04f);
                    Bone(head, bone, b1, b1 + new Vector3(sx * 0.02f, 0.18f, 0.16f), 0.032f);
                    Bone(head, bone, Vector3.Lerp(b1, b2, 0.5f), Vector3.Lerp(b1, b2, 0.5f) + new Vector3(sx * 0.12f, 0.12f, 0.1f), 0.028f);
                }
                if (q.mandibles)
                    Skin(head, "Mandible", Limb(0.14f * hl * 3f, hw * 0.16f, hw * 0.05f), new Vector3(sx * 0.3f * hw, -0.35f * hw, 0.5f * hl + sn), new Vector3(-70f, sx * -25f, 0f), Vector3.one, dark);
            }

            // tail
            var tailBase = Pivot(body, "Tail base", new Vector3(0f, T * 0.35f, -0.49f * L), new Vector3(60f, 0f, 0f));
            var tail = Pivot(tailBase, "Tail joint", Vector3.zero, Vector3.zero);
            if (q.tail > 0.02f) Skin(tail, "Tail", Limb(q.tail, W * 0.2f, W * 0.08f), Vector3.zero, Vector3.zero, Vector3.one, fur);

            // legs
            var hips = new List<Transform>(); var knees = new List<Transform>();
            Material foot = q.hooves ? dark : FMat(name + "Paw", q.fur * 0.7f, 0.15f);
            float[] zs = q.legs == 6 ? new[] { 0.34f, 0f, -0.34f } : new[] { 0.32f, -0.34f };
            float hipY = -T * 0.45f;
            float hipH = legLen + T * 0.4f + hipY;
            foreach (float z in zs)
                foreach (float sx in new[] { -1f, 1f })
                    Leg(body, new Vector3(sx * W * 0.6f, hipY, z * L), hipH * 0.5f, hipH * 0.5f - q.leg * 0.5f, q.leg, fur, foot, q.hooves, sx * q.splay, hips, knees);

            var c = root.AddComponent<Creature>();
            c.model = model; c.body = body; c.neck = neck; c.head = head; c.tail = tail;
            c.hips = hips.ToArray(); c.knees = knees.ToArray();
            c.legPhase = q.legs == 6 ? new[] { 0f, Mathf.PI, Mathf.PI, 0f, 0f, Mathf.PI } : new[] { 0f, Mathf.PI, Mathf.PI, 0f };
            c.gait = q.legs == 6 ? Creature.Gait.Hexa : Creature.Gait.Quad;
            c.stride = L * 0.6f; c.bodyHeight = body.localPosition.y;
            return root;
        }

        /// <summary>Two-legged animals: the Xenoclaw (a raptor) and the hopper (a bounding long-eared alien).</summary>
        static GameObject Biped(string name, bool raptor, Color skin, Color under, Color glow)
        {
            var root = new GameObject(name);
            var model = Pivot(root.transform, "Model", Vector3.zero, Vector3.zero);
            Material fur = FMat(name + "Skin", skin, raptor ? 0.4f : 0.15f, !raptor), belly = FMat(name + "Under", under, 0.2f, !raptor);
            Material dark = FMat(name + "Dark", new Color(0.05f, 0.05f, 0.06f), 0.5f, false), gm = FMat(name + "Glow", Color.black, 0.5f, false, glow * 2.4f);
            float hipH = raptor ? 1.25f : 0.95f;
            var body = Pivot(model, "Body", new Vector3(0f, hipH, 0f), Vector3.zero);
            Sec[] secs = raptor
                ? new[] { new Sec(-0.45f, 0.12f, 0.14f, 0.12f, 0.05f, 2.2f), new Sec(-0.3f, 0.26f, 0.3f, 0.26f, 0.05f, 2.3f), new Sec(0.1f, 0.3f, 0.34f, 0.32f, 0.08f, 2.3f), new Sec(0.45f, 0.24f, 0.28f, 0.24f, 0.16f, 2.2f), new Sec(0.6f, 0.15f, 0.18f, 0.15f, 0.22f, 2.1f) }
                : new[] { new Sec(-0.35f, 0.16f, 0.2f, 0.18f, 0f, 2.2f), new Sec(-0.15f, 0.34f, 0.38f, 0.36f, 0.02f, 2.3f), new Sec(0.12f, 0.3f, 0.34f, 0.34f, 0.12f, 2.3f), new Sec(0.3f, 0.18f, 0.2f, 0.2f, 0.22f, 2.2f) };
            var torso = Skin(body, "Torso", FMesh(name + "Torso", () => Loft(name + "Torso", secs, 24, true)), Vector3.zero, raptor ? Vector3.zero : new Vector3(-35f, 0f, 0f), Vector3.one, fur, belly);
            if (raptor)
                for (int i = 0; i < 6; i++) Skin(body, "Glow seam", Ball, new Vector3(0f, 0.34f, 0.35f - i * 0.14f), Vector3.zero, new Vector3(0.05f, 0.05f, 0.1f), gm);

            // neck and head
            var neckBase = Pivot(body, "Neck base", raptor ? new Vector3(0f, 0.2f, 0.55f) : new Vector3(0f, 0.38f, 0.22f), new Vector3(raptor ? -30f : -70f, 0f, 0f));
            var neck = Pivot(neckBase, "Neck joint", Vector3.zero, Vector3.zero);
            float nl = raptor ? 0.55f : 0.25f;
            Skin(neck, "Neck", FMesh(name + "Neck", () => Loft(name + "Neck", new[] { new Sec(-0.1f, 0.16f, 0.17f, 0.16f, 0f, 2.2f), new Sec(nl, 0.1f, 0.11f, 0.1f, 0f, 2.2f) }, 16, false)), Vector3.zero, Vector3.zero, Vector3.one, fur);
            var headBase = Pivot(neck, "Head base", new Vector3(0f, 0f, nl), new Vector3(raptor ? 30f : 70f, 0f, 0f));
            var head = Pivot(headBase, "Head joint", Vector3.zero, Vector3.zero);
            if (raptor)
            {
                var hs = new[] { new Sec(-0.12f, 0.1f, 0.12f, 0.1f, 0f, 2.2f), new Sec(0.05f, 0.14f, 0.14f, 0.11f, 0f, 2.3f), new Sec(0.3f, 0.09f, 0.08f, 0.06f, -0.02f, 2.2f), new Sec(0.48f, 0.04f, 0.03f, 0.03f, -0.03f, 2f) };
                Skin(head, "Head", FMesh(name + "Head", () => Loft(name + "Head", hs, 18, true)), Vector3.zero, Vector3.zero, Vector3.one, fur, belly);
                Skin(head, "Jaw", FMesh(name + "Jaw", () => Loft(name + "Jaw", new[] { new Sec(-0.05f, 0.08f, 0.03f, 0.04f, 0f, 2.2f), new Sec(0.4f, 0.03f, 0.015f, 0.02f, 0f, 2f) }, 12, false)), new Vector3(0f, -0.08f, 0f), new Vector3(10f, 0f, 0f), Vector3.one, belly);
                foreach (float sx in new[] { -1f, 1f }) Skin(head, "Eye", Ball, new Vector3(sx * 0.11f, 0.05f, 0.08f), Vector3.zero, Vector3.one * 0.045f, gm);
                foreach (float sx in new[] { -1f, 1f }) Skin(head, "Crest", EarMesh(), new Vector3(sx * 0.05f, 0.1f, -0.08f), new Vector3(-65f, 0f, sx * -12f), new Vector3(0.05f, 0.25f, 0.03f), dark);
            }
            else
            {
                Skin(head, "Head", Ball, new Vector3(0f, 0.05f, 0.05f), Vector3.zero, new Vector3(0.3f, 0.28f, 0.34f), fur);
                Skin(head, "Muzzle", Ball, new Vector3(0f, -0.02f, 0.2f), Vector3.zero, new Vector3(0.16f, 0.13f, 0.16f), belly);
                foreach (float sx in new[] { -1f, 1f })
                {
                    Skin(head, "Eye", Ball, new Vector3(sx * 0.1f, 0.1f, 0.15f), Vector3.zero, Vector3.one * 0.09f, gm);
                    Skin(head, "Ear", EarMesh(), new Vector3(sx * 0.08f, 0.17f, -0.02f), new Vector3(-15f, 0f, sx * -14f), new Vector3(0.09f, 0.42f, 0.04f), fur);
                }
            }

            // tail: long and balancing
            var tailBase = Pivot(body, "Tail base", new Vector3(0f, raptor ? 0.05f : -0.12f, raptor ? -0.42f : -0.3f), new Vector3(raptor ? 95f : 115f, 0f, 0f));
            var tail = Pivot(tailBase, "Tail joint", Vector3.zero, Vector3.zero);
            Skin(tail, "Tail", Limb(raptor ? 1.3f : 0.8f, raptor ? 0.12f : 0.1f, 0.03f), Vector3.zero, Vector3.zero, Vector3.one, fur);

            // arms
            var extras = new List<Transform>();
            foreach (float sx in new[] { -1f, 1f })
            {
                var arm = Pivot(body, "Arm", raptor ? new Vector3(sx * 0.2f, 0.0f, 0.42f) : new Vector3(sx * 0.18f, 0.12f, 0.2f), new Vector3(-30f, 0f, 0f));
                Skin(arm, "Arm", Limb(raptor ? 0.35f : 0.22f, 0.05f, 0.03f), Vector3.zero, Vector3.zero, Vector3.one, fur);
                if (raptor) for (int k = -1; k <= 1; k++) Skin(arm, "Claw", Limb(0.14f, 0.015f, 0.004f), new Vector3(k * 0.02f, -0.36f, 0.02f), new Vector3(-40f, 0f, 0f), Vector3.one, dark);
                extras.Add(arm);
            }

            // two strong legs
            var hips = new List<Transform>(); var knees = new List<Transform>();
            foreach (float sx in new[] { -1f, 1f })
            {
                var mount = Pivot(body, "Leg mount", new Vector3(sx * (raptor ? 0.2f : 0.22f), -0.05f, raptor ? -0.05f : -0.05f), Vector3.zero);
                var hip = Pivot(mount, "Hip", Vector3.zero, Vector3.zero);
                float up = hipH * 0.48f, lo = hipH * 0.55f;
                Skin(hip, "Thigh", Limb(up, raptor ? 0.15f : 0.17f, 0.08f), Vector3.zero, new Vector3(-25f, 0f, 0f), Vector3.one, fur);
                var knee = Pivot(hip, "Knee", new Vector3(0f, -up * 0.9f, up * 0.42f), Vector3.zero);
                Skin(knee, "Shin", Limb(lo, 0.07f, 0.045f), Vector3.zero, new Vector3(22f, 0f, 0f), Vector3.one, fur);
                Skin(knee, "Foot", Ball, new Vector3(0f, -lo * 0.93f, -lo * 0.2f + 0.1f), Vector3.zero, new Vector3(0.12f, 0.07f, raptor ? 0.3f : 0.38f), raptor ? dark : belly);
                if (raptor) Skin(knee, "Sickle claw", Limb(0.18f, 0.025f, 0.004f), new Vector3(0f, -lo * 0.86f, -lo * 0.2f + 0.08f), new Vector3(-120f, 0f, 0f), Vector3.one, dark);
                hips.Add(hip); knees.Add(knee);
            }

            var c = root.AddComponent<Creature>();
            c.model = model; c.body = body; c.neck = neck; c.head = head; c.tail = tail;
            c.hips = hips.ToArray(); c.knees = knees.ToArray(); c.extras = extras.ToArray();
            c.legPhase = new[] { 0f, Mathf.PI };
            c.gait = raptor ? Creature.Gait.Biped : Creature.Gait.Hop;
            c.stride = raptor ? 1.1f : 0.9f; c.bodyHeight = hipH; c.legSwing = raptor ? 36f : 30f;
            return root;
        }

        /// <summary>The floater: a glowing jellyfish bell drifting a few metres up, trailing swaying tentacles.</summary>
        static GameObject Floater(string name, Color skin, Color glow)
        {
            var root = new GameObject(name);
            var model = Pivot(root.transform, "Model", Vector3.zero, Vector3.zero);
            var body = Pivot(model, "Body", Vector3.zero, Vector3.zero);
            Material bell = FMat(name + "Bell", skin, 0.85f, false, glow * 0.8f), core = FMat(name + "Core", Color.black, 0.5f, false, glow * 2.5f);
            Skin(body, "Bell", FMesh("FloaterBell", () => LatheOut("FloaterBell", new[] { new Vector2(0f, 1.05f), new Vector2(0.45f, 0.98f), new Vector2(0.8f, 0.72f), new Vector2(0.98f, 0.35f), new Vector2(1.02f, 0.05f), new Vector2(0.86f, 0.12f), new Vector2(0.5f, 0.3f), new Vector2(0f, 0.36f) }, 28)),
                 Vector3.zero, Vector3.zero, Vector3.one, bell);
            Skin(body, "Core", Ball, new Vector3(0f, 0.55f, 0f), Vector3.zero, new Vector3(0.7f, 0.45f, 0.7f), core);
            for (int i = 0; i < 10; i++)
            {
                float a = i * 36f * Mathf.Deg2Rad;
                Skin(body, "Rim light", Ball, new Vector3(Mathf.Cos(a) * 0.95f, 0.1f, Mathf.Sin(a) * 0.95f), Vector3.zero, Vector3.one * 0.09f, core);
            }
            var extras = new List<Transform>();
            for (int i = 0; i < 8; i++)
            {
                float a = (i * 45f + 22f) * Mathf.Deg2Rad;
                Transform seg = Pivot(body, "Tentacle", new Vector3(Mathf.Cos(a) * 0.6f, 0.15f, Mathf.Sin(a) * 0.6f), Vector3.zero);
                extras.Add(seg);
                for (int k = 0; k < 4; k++)
                {
                    Skin(seg, "Tentacle part", Limb(0.55f, 0.07f - k * 0.012f, 0.055f - k * 0.012f), Vector3.zero, Vector3.zero, Vector3.one, bell);
                    seg = Pivot(seg, "Tentacle joint", new Vector3(0f, -0.55f, 0f), Vector3.zero);
                    extras.Add(seg);
                }
            }
            var lg = new GameObject("Glow"); lg.transform.SetParent(body, false); lg.transform.localPosition = new Vector3(0f, 0.4f, 0f);
            var l = lg.AddComponent<Light>(); l.type = LightType.Point; l.color = glow; l.range = 7f; l.intensity = 1.2f; l.shadows = LightShadows.None;
            var c = root.AddComponent<Creature>();
            c.model = model; c.body = body; c.extras = extras.ToArray(); c.hips = new Transform[0]; c.knees = new Transform[0];
            c.gait = Creature.Gait.Drift; c.bodyHeight = 0f; c.stride = 2f;
            return root;
        }

        /// <summary>
        /// An animal modelled in Blender (Models/Animals/&lt;file&gt;.fbx): one smooth skinned mesh on a skeleton with bones
        /// Body, Neck, Head, Tail, Hip_FL/FR/RL/RR and Knee_FL/FR/RL/RR. Each bone gets a model-aligned "base" with a
        /// "joint" under it, so the Creature script can swing the joints exactly as it swings the coded animals' pivots.
        /// Returns null if the model file isn't there.
        /// </summary>
        static GameObject ModelAnimal(string name, string file, Color fur, Color belly, float length, float scale = 1f)
        {
            var src = AssetDatabase.LoadAssetAtPath<GameObject>(Root + "/Models/Animals/" + file + ".fbx");
            if (src == null) return null;
            var root = new GameObject(name);
            var model = Pivot(root.transform, "Model", Vector3.zero, Vector3.zero);
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(src);
            PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            inst.name = "Mesh";
            inst.transform.SetParent(model, false);
            var all = inst.GetComponentsInChildren<Transform>(true);
            Transform F(string n) { foreach (var t in all) if (t.name == n) return t; return null; }
            Transform bHead = F("Head"), bTail = F("Tail");
            if (bHead == null || bTail == null) { Object.DestroyImmediate(root); return null; }

            // face +Z, feet on the ground
            Vector3 dir = bHead.position - bTail.position; dir.y = 0f;
            inst.transform.rotation = Quaternion.FromToRotation(dir.normalized, Vector3.forward) * inst.transform.rotation;
            var smr = inst.GetComponentInChildren<SkinnedMeshRenderer>();
            smr.sharedMesh.RecalculateBounds();
            var b = smr.bounds;
            inst.transform.position += new Vector3(-b.center.x, -b.min.y, -b.center.z);

            // materials by name
            var mats = smr.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                string n = mats[i] != null ? mats[i].name : "";
                mats[i] = n.StartsWith("Belly") ? FMat(name + "Belly", belly, 0.1f)
                        : n.StartsWith("Dark") ? FMat(name + "Dark", new Color(0.05f, 0.04f, 0.035f), 0.4f, false)
                        : n.StartsWith("Eye") ? FMat(name + "Eye", new Color(0.02f, 0.02f, 0.02f), 0.95f, false)
                        : n.StartsWith("Antler") ? FMat("Antler", new Color(0.55f, 0.45f, 0.33f), 0.25f, false)
                        : FMat(name + "Fur", fur, 0.12f);
            }
            smr.sharedMaterials = mats;
            smr.shadowCastingMode = ShadowCastingMode.On;
            smr.quality = SkinQuality.Bone4;

            Transform Wrap(string n)
            {
                var bone = F(n); if (bone == null) return null;
                var bas = new GameObject(n + " base").transform; bas.SetParent(bone.parent, false);
                bas.position = bone.position; bas.rotation = model.rotation;
                var joint = new GameObject(n + " joint").transform; joint.SetParent(bas, false);
                bone.SetParent(joint, true);
                return joint;
            }
            var body = Wrap("Body");
            model.localScale = Vector3.one * scale;
            var c = root.AddComponent<Creature>();
            c.model = model; c.body = body; c.neck = Wrap("Neck"); c.head = Wrap("Head"); c.tail = Wrap("Tail");
            c.hips = new[] { Wrap("Hip_FL"), Wrap("Hip_FR"), Wrap("Hip_RL"), Wrap("Hip_RR") };
            c.knees = new[] { Wrap("Knee_FL"), Wrap("Knee_FR"), Wrap("Knee_RL"), Wrap("Knee_RR") };
            c.legPhase = new[] { 0f, Mathf.PI, Mathf.PI, 0f };
            c.gait = Creature.Gait.Quad;
            c.stride = length * 0.6f; c.bodyHeight = body.localPosition.y;
            return root;
        }

        static void Stats(Creature c, string species, Creature.Mood mood, float walk, float run, float sense, float lose = 50f, float giveUp = 14f,
                          float dmg = 0f, float cd = 1f, float reach = 2f, string warn = null, float hover = 0f)
        {
            c.species = species; c.mood = mood; c.walk = walk; c.run = run; c.hover = hover;
            if (mood == Creature.Mood.Peaceful) c.alarm = sense; else c.aggro = sense;
            c.lose = lose; c.giveUp = giveUp; c.damage = dmg; c.cooldown = cd; c.reach = reach; c.warn = warn;
        }

        static GameObject MakeSpecies(string sp)
        {
            Color hue = P.crystalColor;
            Creature c; GameObject g;
            switch (sp)
            {
                case "deer":
                    g = ModelAnimal("Deer", "Deer", new Color(0.4f, 0.27f, 0.17f), new Color(0.8f, 0.74f, 0.63f), 1.5f) ?? Quad("Deer", new Q { L = 1.5f, H = 1.25f, W = 0.24f, neck = 0.62f, neckUp = 48f, headL = 0.34f, headW = 0.11f, snout = 0.14f, ear = 0.1f, tail = 0.14f, leg = 0.045f,
                        fur = new Color(0.52f, 0.33f, 0.19f), belly = new Color(0.86f, 0.78f, 0.64f), antlers = true, hooves = true });
                    Stats(g.GetComponent<Creature>(), "deer", Creature.Mood.Peaceful, 1.6f, 10f, 20f); return g;
                case "wolf":
                    g = ModelAnimal("Wolf", "Wolf", new Color(0.42f, 0.42f, 0.44f), new Color(0.78f, 0.76f, 0.72f), 1.35f) ?? Quad("Wolf", new Q { bulk = 0.25f, L = 1.35f, H = 0.82f, W = 0.22f, neck = 0.22f, neckUp = 20f, headL = 0.3f, headW = 0.12f, snout = 0.2f, ear = 0.1f, tail = 0.45f, leg = 0.05f,
                        fur = new Color(0.42f, 0.42f, 0.44f), belly = new Color(0.78f, 0.76f, 0.72f) });
                    Stats(g.GetComponent<Creature>(), "wolf", Creature.Mood.Hunter, 1.8f, 8.0f, 26f, 60f, 14f, 7f, 0.9f, 1.9f, "Wolves!"); return g;
                case "bear":
                    g = ModelAnimal("Bear", "Bear", new Color(0.3f, 0.2f, 0.12f), new Color(0.48f, 0.36f, 0.24f), 2f) ?? Quad("Bear", new Q { bulk = 0.36f, hump = true, L = 2.0f, H = 1.25f, W = 0.5f, neck = 0.2f, neckUp = 8f, headL = 0.42f, headW = 0.22f, snout = 0.18f, ear = 0.1f, tail = 0.06f, leg = 0.15f,
                        fur = new Color(0.3f, 0.2f, 0.12f), belly = new Color(0.36f, 0.25f, 0.16f) });
                    Stats(g.GetComponent<Creature>(), "bear", Creature.Mood.Hunter, 1.3f, 7.2f, 18f, 45f, 12f, 16f, 1.4f, 2.6f, "A bear is charging!"); return g;
                case "polarbear":
                    g = ModelAnimal("PolarBear", "Bear", new Color(0.93f, 0.91f, 0.86f), new Color(0.88f, 0.86f, 0.8f), 2.3f, 1.12f) ?? Quad("PolarBear", new Q { bulk = 0.34f, L = 2.3f, H = 1.35f, W = 0.52f, neck = 0.38f, neckUp = 10f, headL = 0.44f, headW = 0.2f, snout = 0.22f, ear = 0.08f, tail = 0.05f, leg = 0.15f,
                        fur = new Color(0.93f, 0.91f, 0.86f), belly = new Color(0.86f, 0.84f, 0.78f) });
                    Stats(g.GetComponent<Creature>(), "polar bear", Creature.Mood.Hunter, 1.2f, 7.0f, 22f, 50f, 12f, 20f, 1.5f, 2.8f, "A polar bear has seen you!"); return g;
                case "grazer":
                    g = Quad("Grazer", new Q { L = 3.0f, H = 1.9f, W = 0.55f, neck = 1.3f, neckUp = 38f, headL = 0.5f, headW = 0.18f, snout = 0.25f, ear = 0.12f, tail = 0.9f, leg = 0.09f, legs = 6,
                        fur = Color.Lerp(hue, new Color(0.45f, 0.4f, 0.35f), 0.6f), belly = Color.Lerp(hue, Color.white, 0.5f) * 0.8f, glow = hue, glowSpots = true, hooves = true });
                    Stats(g.GetComponent<Creature>(), "grazer", Creature.Mood.Peaceful, 1.4f, 6.5f, 13f); return g;
                case "brute":
                    g = Quad("Brute", new Q { bulk = 0.36f, hump = true, L = 2.6f, H = 2.1f, W = 0.75f, neck = 0.15f, neckUp = -5f, headL = 0.5f, headW = 0.28f, snout = 0.12f, ear = 0.05f, tail = 0.3f, leg = 0.21f,
                        fur = new Color(0.25f, 0.24f, 0.27f), belly = new Color(0.4f, 0.36f, 0.33f), dark = new Color(0.12f, 0.12f, 0.14f), plates = true, glow = hue, mandibles = true });
                    Stats(g.GetComponent<Creature>(), "brute", Creature.Mood.Hunter, 1.2f, 5.5f, 18f, 40f, 12f, 20f, 1.5f, 3.2f, "A brute has spotted you - back away!"); return g;
                case "swarmer":
                    g = Quad("Swarmer", new Q { L = 0.9f, H = 0.55f, W = 0.25f, neck = 0f, neckUp = 0f, headL = 0.22f, headW = 0.12f, snout = 0.05f, ear = 0.02f, tail = 0f, leg = 0.025f, legs = 6, splay = 32f,
                        fur = new Color(0.12f, 0.1f, 0.1f), belly = new Color(0.3f, 0.12f, 0.1f), glow = new Color(1f, 0.2f, 0.1f), mandibles = true, hooves = true });
                    c = g.GetComponent<Creature>();
                    Stats(c, "swarmer", Creature.Mood.Hunter, 1.8f, 7.8f, 22f, 45f, 12f, 3f, 0.8f, 1.6f, "Swarmers!"); c.legSwing = 40f; return g;
                case "hopper":
                    g = Biped("Hopper", false, Color.Lerp(hue, new Color(0.6f, 0.55f, 0.5f), 0.55f), new Color(0.9f, 0.88f, 0.82f), hue);
                    Stats(g.GetComponent<Creature>(), "hopper", Creature.Mood.Peaceful, 2.4f, 9f, 15f); return g;
                case "stalker":
                    g = Biped("Xenoclaw", true, new Color(0.14f, 0.15f, 0.17f), new Color(0.32f, 0.3f, 0.28f), new Color(1f, 0.35f, 0.15f));
                    Stats(g.GetComponent<Creature>(), "Xenoclaw", Creature.Mood.Hunter, 1.5f, 8.2f, 30f, 55f, 16f, 11f, 1.0f, 2.4f, "A Xenoclaw is hunting you!"); return g;
                default:
                    g = Floater("Floater", Color.Lerp(hue, Color.white, 0.3f) * 0.6f, hue);
                    Stats(g.GetComponent<Creature>(), "floater", Creature.Mood.Peaceful, 1.1f, 2.6f, 7f, hover: 3.2f); return g;
            }
        }

        static (string sp, int n, int group)[] FaunaFor(string id)
        {
            switch (id)
            {
                case "Earth": return new[] { ("deer", 16, 4), ("wolf", 9, 3), ("bear", 4, 1), ("polarbear", 4, 1) };
                case "KeplerAsh": return new[] { ("grazer", 14, 3), ("swarmer", 9, 3) };
                case "Verdis": return new[] { ("floater", 16, 3), ("hopper", 14, 3), ("brute", 4, 1) };
                case "Cinder": return new[] { ("grazer", 10, 2), ("stalker", 7, 2) };
                case "Glacia": return new[] { ("hopper", 14, 3), ("floater", 10, 2), ("brute", 6, 1) };
                default: return new[] { ("floater", 10, 2), ("stalker", 7, 2), ("swarmer", 10, 3) };   // Umbra
            }
        }

        static void PlaceFauna(Terrain t)
        {
            faunaMeshes.Clear(); faunaMats.Clear();
            var parent = new GameObject("Animals").transform;
            float HALF = P.half;
            foreach (var (sp, n, group) in FaunaFor(P.id))
            {
                var template = MakeSpecies(sp);
                var proto = template.GetComponent<Creature>();
                bool hunter = proto.mood == Creature.Mood.Hunter;
                int placed = 0;
                for (int tries = 0; tries < 400 && placed < n; tries++)
                {
                    float a = (float)rng.NextDouble() * Mathf.PI * 2f, r = Mathf.Lerp(hunter ? 450f : 130f, HALF - 250f, (float)rng.NextDouble());
                    float cx = Mathf.Cos(a) * r, cz = Mathf.Sin(a) * r;
                    bool polar = P.polar && Polar(cx, cz);
                    if (sp == "polarbear" ? !polar : polar) continue;                    // only polar bears live on the ice
                    if (P.ocean && GroundY(t, cx, cz) < P.seaLevel + 1f) continue;
                    if (t.terrainData.GetSteepness(cx / Size + 0.5f, cz / Size + 0.5f) > 28f) continue;
                    for (int k = 0; k < group && placed < n; k++)
                    {
                        float x = cx + ((float)rng.NextDouble() - 0.5f) * 14f, z = cz + ((float)rng.NextDouble() - 0.5f) * 14f;
                        var go = Object.Instantiate(template, parent);
                        go.name = template.name;
                        go.transform.position = new Vector3(x, GroundY(t, x, z), z);
                        go.transform.rotation = Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f);
                        go.transform.localScale = Vector3.one * Mathf.Lerp(0.9f, 1.15f, (float)rng.NextDouble());
                        placed++;
                    }
                }
                Object.DestroyImmediate(template);
            }
            Mark("animals placed: " + parent.childCount);
        }
    }
}
