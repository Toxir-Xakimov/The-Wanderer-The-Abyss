using System.Collections.Generic;
using UnityEngine;

namespace Wanderer
{
    /// <summary>
    /// Moves an astronaut model (Blender rig: Hips, Spine, UpLeg/Leg/Foot, Arm/ForeArm) with a procedural gait:
    /// a heavy suited walk - long knee bend, arms swinging stiffly, a slight bob and sway. Speed 0 = idle breathing.
    /// Bones are swung around the character's own right axis on top of their rest pose, parents first.
    /// </summary>
    public class SuitWalker : MonoBehaviour
    {
        public float speed;                 // metres per second along transform.forward
        public float phase;
        public bool moveRoot = true;
        public float lookYaw;               // head turn, degrees
        public float armDrop = 14f;         // how far the arms hang down from the rest pose (T-posed rigs need ~72)
        public float climb;                 // 0..1: on a ladder (arms up, hand over hand, knees high)
        public float climbPhase;            // advances with the metres climbed
        public float stoop;                 // 0..1: bent down working at something on the ground

        Transform hips, spine, neck, head, lUp, lLeg, lFoot, rUp, rLeg, rFoot, lArm, lFore, rArm, rFore;
        readonly Dictionary<Transform, Quaternion> rest = new Dictionary<Transform, Quaternion>();
        Vector3 hipsRest;
        float t, gait;

        Transform Find(string n)
        {
            foreach (var tr in GetComponentsInChildren<Transform>(true)) if (tr.name == n || tr.name.EndsWith(":" + n)) return tr;
            return null;
        }

        void Awake()
        {
            hips = Find("Hips"); spine = Find("Spine"); neck = Find("Neck"); head = Find("Head");
            lUp = Find("LeftUpLeg"); lLeg = Find("LeftLeg"); lFoot = Find("LeftFoot");
            rUp = Find("RightUpLeg"); rLeg = Find("RightLeg"); rFoot = Find("RightFoot");
            lArm = Find("LeftArm"); lFore = Find("LeftForeArm"); rArm = Find("RightArm"); rFore = Find("RightForeArm");
            foreach (var b in new[] { hips, spine, neck, head, lUp, lLeg, lFoot, rUp, rLeg, rFoot, lArm, lFore, rArm, rFore })
                if (b != null) rest[b] = b.localRotation;
            if (hips != null) hipsRest = hips.localPosition;
        }

        void Swing(Transform b, float deg, Vector3 axis)
        {
            if (b == null || Mathf.Abs(deg) < 0.01f) return;
            b.rotation = Quaternion.AngleAxis(deg, axis) * b.rotation;
        }

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            gait = Mathf.MoveTowards(gait, speed > 0.05f ? 1f : 0f, dt * 2.5f);
            float cadence = Mathf.Clamp(speed / 1.4f, 0.75f, 1.35f);          // strides per second: about 1.4 m per stride, like a person
            t += dt * cadence * Mathf.PI * 2f * Mathf.Max(gait, 0.15f);
            float ph = t + phase;
            if (moveRoot && speed > 0f) transform.position += transform.forward * speed * dt;

            foreach (var kv in rest) kv.Key.localRotation = kv.Value;
            if (hips != null) hips.localPosition = hipsRest;

            Vector3 right = transform.right, fwd = transform.forward, up = transform.up;
            float s = Mathf.Sin(ph), c = Mathf.Cos(ph);
            float breathe = Mathf.Sin(Time.time * 1.6f + phase) * (1f - gait);

            // body: bob (twice a stride), sway side to side, lean into the walk
            if (hips != null)
            {
                hips.position += up * (Mathf.Abs(Mathf.Sin(ph)) * 0.035f - 0.02f) * gait + right * (s * 0.025f * gait);
                Swing(hips, s * 4f * gait, up);
            }
            Swing(spine, 6f * gait + breathe * 1.2f, right);
            Swing(spine, -s * 5f * gait, up);
            Swing(head, lookYaw, up);
            Swing(head, breathe * 1.5f, right);

            // legs: thigh swings, knee bends on the forward swing, foot stays level-ish
            float lt = s * 24f * gait, rt = -s * 24f * gait;
            Swing(lUp, -lt, right); Swing(rUp, -rt, right);
            // the knee bends while that leg swings forward (thigh moving forward) and is nearly straight while it carries the weight
            float lk = Mathf.Pow(Mathf.Max(0f, c), 1.5f) * 48f * gait + 4f * gait, rk = Mathf.Pow(Mathf.Max(0f, -c), 1.5f) * 48f * gait + 4f * gait;
            Swing(lLeg, lk, right); Swing(rLeg, rk, right);
            Swing(lFoot, lt * 0.4f - lk * 0.5f, right); Swing(rFoot, rt * 0.4f - rk * 0.5f, right);

            // arms swing opposite the legs, elbows a little bent; idle: arms hang closer
            // arms: first let them hang, then swing each one with the opposite leg (left arm forward with the right leg)
            Swing(lArm, armDrop + 4f * breathe, fwd); Swing(rArm, -armDrop - 4f * breathe, fwd);
            Swing(lArm, lt * 0.65f, right); Swing(rArm, rt * 0.65f, right);
            Swing(lFore, -(12f + Mathf.Max(0f, -s) * 16f * gait), right); Swing(rFore, -(12f + Mathf.Max(0f, s) * 16f * gait), right);

            if (stoop > 0.01f)
            {
                Swing(spine, 38f * stoop, right); Swing(head, 12f * stoop, right);
                Swing(lUp, -30f * stoop, right); Swing(rUp, -34f * stoop, right);
                Swing(lLeg, 52f * stoop, right); Swing(rLeg, 58f * stoop, right);
                Swing(lArm, -45f * stoop, right); Swing(rArm, -50f * stoop, right);
                if (hips != null) hips.position -= up * 0.28f * stoop;
            }
            if (climb > 0.01f)
            {
                float a = Mathf.Sin(climbPhase), b = Mathf.Cos(climbPhase);
                // hands over the head on the rungs, one reaching while the other pulls
                Swing(lArm, -(armDrop + 4f), fwd); Swing(rArm, armDrop + 4f, fwd);
                Swing(lArm, (-125f + 28f * a) * climb, right); Swing(rArm, (-125f - 28f * a) * climb, right);
                Swing(lFore, -(35f + 25f * Mathf.Max(0f, -a)) * climb, right); Swing(rFore, -(35f + 25f * Mathf.Max(0f, a)) * climb, right);
                // knees up, stepping on the rungs (opposite hand and foot)
                Swing(lUp, (-38f - 26f * a) * climb, right); Swing(rUp, (-38f + 26f * a) * climb, right);
                Swing(lLeg, (62f + 30f * Mathf.Max(0f, a)) * climb, right); Swing(rLeg, (62f + 30f * Mathf.Max(0f, -a)) * climb, right);
                Swing(spine, -4f * climb, right);
                Swing(head, -18f * climb + b * 2f, right);
            }
        }
    }
}
