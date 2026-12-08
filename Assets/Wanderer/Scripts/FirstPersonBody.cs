using UnityEngine;
using UnityEngine.Rendering;

namespace Wanderer
{
    /// <summary>
    /// The player's own suited body, seen from inside the helmet: legs that walk and plant their boots on the
    /// ground (and on uneven rock), arms that swing, and on a ladder gloves and boots that go rung by rung,
    /// hand over hand. The helmet and pack are hidden (they would fill the view) but still cast their shadow.
    /// Limbs are placed with two-bone IK on top of the model's rest pose, so any rig with Mixamo-style names works.
    /// </summary>
    public class FirstPersonBody : MonoBehaviour
    {
        public AstronautController owner;
        public Transform model;               // the imported suit (child of this)
        public float back = 0.22f;            // the body sits a little behind the eyes, so you look down past the chest
        float ladderK;

        class Limb
        {
            public Transform a, b, c;         // upper, lower, end (hand / foot)
            public Quaternion ra, rb, rc;     // rest local rotations
            public Quaternion cRel;           // end's rest rotation relative to the body
            public float la, lb;
            public Vector3 cur;               // smoothed target
            public bool ok;
        }
        Limb armL, armR, legL, legR;
        Transform hips; Vector3 hipsRest;
        float ankleH = 0.11f, drop;
        Quaternion bodyRot;
        bool ready;
        [System.NonSerialized] public bool assumeGrounded;   // for still pictures made in the editor

        static Transform Find(Transform root, string n)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == n || t.name.EndsWith(":" + n)) return t;
            return null;
        }

        Limb Make(string a, string b, string c)
        {
            var l = new Limb { a = Find(model, a), b = Find(model, b), c = Find(model, c) };
            l.ok = l.a && l.b && l.c;
            if (!l.ok) { Debug.LogWarning("[Wanderer] body: missing bones " + a); return l; }
            l.ra = l.a.localRotation; l.rb = l.b.localRotation; l.rc = l.c.localRotation;
            l.la = Vector3.Distance(l.a.position, l.b.position); l.lb = Vector3.Distance(l.b.position, l.c.position);
            l.cRel = Quaternion.Inverse(transform.rotation) * l.c.rotation;
            l.cur = l.c.position;
            return l;
        }

        void Awake() { Setup(); }

        public void Setup()
        {
            if (ready) return;
            if (owner == null) owner = GetComponentInParent<AstronautController>();
            if (model == null && transform.childCount > 0) model = transform.GetChild(0);
            if (model == null) { enabled = false; return; }
            transform.localRotation = Quaternion.identity; transform.localPosition = Vector3.zero; model.localRotation = Quaternion.identity;
            model.localPosition = new Vector3(0f, 0f, -back);
            armL = Make("LeftArm", "LeftForeArm", "LeftHand"); armR = Make("RightArm", "RightForeArm", "RightHand");
            legL = Make("LeftUpLeg", "LeftLeg", "LeftFoot"); legR = Make("RightUpLeg", "RightLeg", "RightFoot");
            hips = Find(model, "Hips"); if (hips) hipsRest = hips.localPosition;
            if (legL.ok) ankleH = Mathf.Max(0.04f, legL.c.position.y - transform.position.y);
            foreach (var r in model.GetComponentsInChildren<Renderer>(true))
            {
                // the helmet would fill the view: only its shadow stays
                string n = r.name;
                if (n.Contains("Head") || n.Contains("Neck")) r.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
                if (r is SkinnedMeshRenderer smr) smr.updateWhenOffscreen = true;
            }
            bodyRot = transform.rotation;
            ready = armL.ok && armR.ok && legL.ok && legR.ok;
        }

        /// <summary>Bend a limb so its end reaches 'target', the middle joint pointing towards 'pole'.</summary>
        static void Solve(Limb L, Vector3 target, Vector3 pole)
        {
            L.a.localRotation = L.ra; L.b.localRotation = L.rb; L.c.localRotation = L.rc;
            Vector3 pa = L.a.position, to = target - pa;
            float d = Mathf.Clamp(to.magnitude, Mathf.Abs(L.la - L.lb) + 0.02f, L.la + L.lb - 0.002f);
            Vector3 n = to.sqrMagnitude > 1e-6f ? to.normalized : Vector3.down;
            float x = (L.la * L.la - L.lb * L.lb + d * d) / (2f * d);
            float h = Mathf.Sqrt(Mathf.Max(0f, L.la * L.la - x * x));
            Vector3 p = Vector3.ProjectOnPlane(pole - pa, n);
            p = p.sqrMagnitude > 1e-6f ? p.normalized : Vector3.Cross(n, Vector3.right).normalized;
            Vector3 mid = pa + n * x + p * h;
            L.a.rotation = Quaternion.FromToRotation(L.b.position - pa, mid - pa) * L.a.rotation;
            Vector3 pb = L.b.position;
            L.b.rotation = Quaternion.FromToRotation(L.c.position - pb, pa + n * d - pb) * L.b.rotation;
        }

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

        float GroundAt(Vector3 p, float fallback)
        {
            // rays start inside our own capsule (which they then ignore), at knee height
            Vector3 o = new Vector3(p.x, owner.transform.position.y + 0.55f, p.z);
            if (Physics.Raycast(o, Vector3.down, out var hit, 1.0f, ~0, QueryTriggerInteraction.Ignore)) return hit.point.y;
            return fallback;
        }

        void LateUpdate() { Pose(Mathf.Min(Time.deltaTime, 0.05f)); }

        /// <summary>Place the limbs for this frame (dt = 1 snaps them straight to their targets, for still pictures).</summary>
        public void Pose(float dt)
        {
            if (!ready || owner == null) return;
            var lad = owner.ClimbingOn;
            bool mantle = owner.Mantling;
            Vector3 feet = owner.transform.position;

            // the body faces the ladder while on it, otherwise where you walk
            Quaternion want = owner.transform.rotation;
            if (lad != null) want = Quaternion.LookRotation(Flat(-lad.Out).normalized, Vector3.up);
            bodyRot = Quaternion.Slerp(bodyRot, want, 1f - Mathf.Exp(-10f * dt));
            transform.rotation = bodyRot;
            // on a ladder the body hangs lower and further back, so the shoulders and upper arms stay out of the view
            ladderK = Mathf.MoveTowards(ladderK, lad != null ? 1f : 0f, Mathf.Min(1f, dt * 4f));
            model.localPosition = new Vector3(0f, drop - 0.16f * ladderK, -back - 0.24f * ladderK);
            if (hips) hips.localPosition = hipsRest;

            Vector3 fwd = bodyRot * Vector3.forward, right = bodyRot * Vector3.right, up = Vector3.up;
            Vector3 tAL, tAR, tLL, tLR, pAL, pAR, pLL, pLR;
            float lerp = 18f;

            if (lad != null)
            {
                // hand over hand: each glove holds a rung until the body has risen past it, then reaches for the next
                float s = owner.ClimbDistance, floor = lad.FloorY, topY = lad.Top.y + 0.12f;
                Vector3 o = lad.Out;
                Vector3 Grip(float h, float phaseOff, float side, float outOff, float aboveOff)
                {
                    float st = 2f * Ladder.RungStep;
                    float c = (s + h + phaseOff) / st, b = Mathf.Floor(c), f = c - b;
                    float y0 = floor + Ladder.RungStep + b * st - phaseOff;
                    float y = y0, arc = 0f;
                    if (f > 0.72f) { float k = Mathf.SmoothStep(0f, 1f, (f - 0.72f) / 0.28f); y = y0 + st * k; arc = Mathf.Sin(k * Mathf.PI) * 0.09f; }
                    y = Mathf.Min(y, topY);
                    return lad.AtHeight(y) + right * side + o * (outOff + arc) + up * aboveOff;
                }
                tAL = Grip(1.6f, 0f, -0.19f, 0.06f, 0.025f); tAR = Grip(1.6f, Ladder.RungStep, 0.19f, 0.06f, 0.025f);
                tLL = Grip(0.2f, Ladder.RungStep, -0.14f, 0.13f, ankleH); tLR = Grip(0.2f, 0f, 0.14f, 0.13f, ankleH);
                pAL = armL.a.position - right * 0.5f + o * 0.3f - up * 0.4f; pAR = armR.a.position + right * 0.5f + o * 0.3f - up * 0.4f;
                pLL = legL.a.position - o * 1f + up * 0.3f - right * 0.1f; pLR = legR.a.position - o * 1f + up * 0.3f + right * 0.1f;
                lerp = 30f;
                drop = Mathf.MoveTowards(drop, 0f, dt);
            }
            else if (mantle)
            {
                // over the edge: both gloves on the floor ahead, legs tucked up behind
                Vector3 to = owner.MantleTo;
                float k = Mathf.Clamp01(owner.MantleProgress);
                Vector3 floorAhead = new Vector3(to.x, Mathf.Max(to.y, owner.MantleFrom.y), to.z);
                Vector3 hands = Vector3.Lerp(floorAhead + up * 0.05f, feet + up * 0.9f + fwd * 0.35f, Mathf.SmoothStep(0f, 1f, (k - 0.55f) / 0.45f));
                tAL = hands - right * 0.22f; tAR = hands + right * 0.22f;
                Vector3 knee = feet + up * (0.25f + 0.25f * Mathf.Sin(k * Mathf.PI));
                tLL = knee - right * 0.12f - fwd * 0.05f; tLR = knee + right * 0.12f + fwd * 0.05f;
                pAL = armL.a.position - right * 0.6f - up * 0.3f; pAR = armR.a.position + right * 0.6f - up * 0.3f;
                pLL = legL.a.position + fwd; pLR = legR.a.position + fwd;
                drop = Mathf.MoveTowards(drop, 0f, dt);
            }
            else
            {
                // walking: the boots step along the ground (each one finds the ground under it), arms swing opposite
                Vector3 v = Flat(owner.Velocity);
                float speed = v.magnitude, gait = Mathf.Clamp01(speed / 3f);
                Vector3 dir = speed > 0.3f ? v / speed : fwd;
                bool grounded = owner.Grounded || assumeGrounded;
                float ph = owner.StepPhase * Mathf.PI;            // left foot lands at even steps
                float stride = Mathf.Lerp(0.08f, 0.34f, gait) * Mathf.Min(1.35f, owner.stepLength / 0.95f);
                Vector3 Foot(Limb L, float sideSign, float phase)
                {
                    float sw = Mathf.Cos(phase);                  // +1 in front (heel strike) .. -1 behind (toe off)
                    float lift = grounded ? Mathf.Max(0f, -Mathf.Sin(phase)) * 0.13f * gait : 0.07f;   // raised while it swings forward
                    Vector3 hip = L.a.position;
                    Vector3 basePt = new Vector3(hip.x, feet.y, hip.z) + fwd * back + right * sideSign * 0.02f;
                    Vector3 p = basePt + dir * sw * stride * gait;
                    float gy = grounded ? GroundAt(p, feet.y) : feet.y + 0.05f;
                    gy = Mathf.Clamp(gy, feet.y - 0.35f, feet.y + 0.3f);
                    return new Vector3(p.x, gy + ankleH + lift, p.z);
                }
                tLL = Foot(legL, -1f, ph); tLR = Foot(legR, 1f, ph + Mathf.PI);
                // on a slope or rough rock the hips sink to let the lower boot reach the ground
                float low = Mathf.Min(tLL.y, tLR.y) - ankleH - feet.y;
                float wantDrop = grounded ? Mathf.Clamp(low, -0.25f, 0f) : 0f;
                drop = Mathf.Lerp(drop, wantDrop, 1f - Mathf.Exp(-12f * dt));
                float swing = Mathf.Cos(ph) * 0.16f * gait;
                Vector3 shL = armL.a.position, shR = armR.a.position;
                tAL = shL - up * 0.58f + fwd * (0.07f - swing) - right * 0.07f;
                tAR = shR - up * 0.58f + fwd * (0.07f + swing) + right * 0.07f;
                pAL = shL - fwd * 0.6f - right * 0.3f; pAR = shR - fwd * 0.6f + right * 0.3f;
                pLL = legL.a.position + fwd; pLR = legR.a.position + fwd;
                lerp = 40f;
            }

            float a = 1f - Mathf.Exp(-lerp * dt);
            armL.cur = Vector3.Lerp(armL.cur, tAL, a); armR.cur = Vector3.Lerp(armR.cur, tAR, a);
            legL.cur = Vector3.Lerp(legL.cur, tLL, a); legR.cur = Vector3.Lerp(legR.cur, tLR, a);
            Solve(legL, legL.cur, pLL); Solve(legR, legR.cur, pLR);
            Solve(armL, armL.cur, pAL); Solve(armR, armR.cur, pAR);
            // boots stay flat and point where the body faces; gloves follow the forearm
            legL.c.rotation = bodyRot * legL.cRel; legR.c.rotation = bodyRot * legR.cRel;
            if (lad != null)
            {
                // gloves wrap the rung: palms towards the ladder
                foreach (var L in new[] { armL, armR })
                {
                    Vector3 along = (L.c.position - L.b.position).normalized;
                    Vector3 wantDir = Vector3.Slerp(along, -lad.Out - Vector3.up * 0.3f, 0.7f);
                    L.c.rotation = Quaternion.FromToRotation(along, wantDir) * L.c.rotation;
                }
            }
        }
    }
}
