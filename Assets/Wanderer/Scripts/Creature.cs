using UnityEngine;

namespace Wanderer
{
    /// <summary>
    /// An animal. Peaceful ones wander and graze, and bolt when you come close. Dangerous ones hunt you when you
    /// get near: they chase, bite or claw when in reach, and give up if you outrun them for long enough or get
    /// into a ship. Legs, head and tail are animated from the movement (no baked animation): walking, trotting,
    /// galloping, hopping and drifting gaits.
    /// </summary>
    public class Creature : MonoBehaviour
    {
        public enum Gait { Quad, Hexa, Biped, Hop, Drift }
        public enum Mood { Peaceful, Hunter }

        [Header("Kind")]
        public string species;
        public Gait gait;
        public Mood mood;
        public string warn;                       // shown when it starts hunting you
        [Header("Movement")]
        public float walk = 1.6f, run = 7f, alarm = 16f, aggro = 24f, lose = 55f, giveUp = 16f, hover;
        [Header("Attack")]
        public float damage = 6f, cooldown = 1f, reach = 2f;
        [Header("Rig")]
        public Transform model, body, neck, head, tail;
        public Transform[] hips, knees, extras;
        public float[] legPhase;
        public float stride = 1.2f, legSwing = 32f, bodyHeight;

        enum State { Idle, Wander, Flee, Hunt, Return }
        State state = State.Idle;
        Vector3 home, target;
        float timer, speed, wantSpeed, heading, phase, attackT, chaseT, warnT, hopY, hopV, grazeT, lookT;
        Terrain terrain;
        bool visible = true;
        int slot;

        void Start()
        {
            terrain = Terrain.activeTerrain;
            home = transform.position;
            heading = transform.eulerAngles.y;
            timer = Random.Range(1f, 6f);
            phase = Random.value * 10f;
            slot = Random.Range(0, 8);
        }

        float Ground(Vector3 p) => terrain == null ? 0f : terrain.SampleHeight(p) + terrain.transform.position.y;

        bool Wet(Vector3 p)
        {
            var w = WorldInfo.I;
            return w != null && w.HasSea && Ground(p) < w.seaLevel + 0.3f;
        }

        Transform Player()
        {
            var a = AstronautController.Current;
            if (a == null || !a.isActiveAndEnabled || InteriorController.Inside) return null;
            return a.transform;
        }

        void Update()
        {
            if (GameMenu.Blocked) return;
            float dt = Time.deltaTime;
            var cam = Camera.main;
            float camDist = cam != null ? Vector3.Distance(cam.transform.position, transform.position) : 0f;
            bool show = camDist < 420f;
            if (show != visible) { visible = show; if (model) model.gameObject.SetActive(show); }
            // far away: think only now and then
            if (camDist > 260f && ((Time.frameCount + slot) & 7) != 0) return;
            if (camDist > 260f) dt *= 8f;

            var player = Player();
            Vector3 pos = transform.position;
            float pd = player != null ? Vector3.Distance(Flat(player.position), Flat(pos)) : 9999f;

            // ---- decide
            switch (state)
            {
                case State.Idle:
                case State.Wander:
                    if (mood == Mood.Peaceful && pd < alarm) { state = State.Flee; timer = Random.Range(6f, 10f); break; }
                    if (mood == Mood.Hunter && pd < aggro && player != null)
                    {
                        state = State.Hunt; chaseT = 0f;
                        if (!string.IsNullOrEmpty(warn) && Time.time > warnT) { Hud.Flash(warn, 3f); warnT = Time.time + 25f; }
                        break;
                    }
                    timer -= dt;
                    if (timer <= 0f)
                    {
                        if (state == State.Idle || Random.value < 0.35f)
                        {
                            Vector2 r = Random.insideUnitCircle * 35f;
                            target = home + new Vector3(r.x, 0f, r.y);
                            state = State.Wander; timer = Random.Range(8f, 16f);
                        }
                        else { state = State.Idle; timer = Random.Range(3f, 9f); grazeT = Random.Range(2f, 5f); }
                    }
                    wantSpeed = state == State.Wander && Vector3.Distance(Flat(target), Flat(pos)) > 1.5f ? walk : 0f;
                    if (state == State.Wander && wantSpeed == 0f) { state = State.Idle; timer = Random.Range(3f, 8f); }
                    break;
                case State.Flee:
                    timer -= dt;
                    if (player != null) target = pos + (Flat(pos) - Flat(player.position)).normalized * 30f;
                    wantSpeed = run;
                    if (timer <= 0f && pd > alarm * 1.4f) { home = pos; state = State.Idle; timer = 3f; }
                    break;
                case State.Hunt:
                    chaseT += dt;
                    if (player == null || pd > lose || chaseT > giveUp) { state = State.Return; target = home; break; }
                    target = player.position;
                    wantSpeed = pd > reach * 0.9f ? run : 0f;
                    attackT -= dt;
                    if (pd < reach && attackT <= 0f && Mathf.Abs(player.position.y - pos.y) < 3f)
                    {
                        attackT = cooldown;
                        Survival.Damage(damage, "Killed by a " + species + ".");
                        EntryFX.ExtraShake = 0.5f;
                        lookT = 0.35f;                                 // a lunge
                    }
                    break;
                case State.Return:
                    target = home; wantSpeed = walk * 1.6f;
                    if (Vector3.Distance(Flat(home), Flat(pos)) < 3f) { state = State.Idle; timer = 4f; }
                    if (mood == Mood.Hunter && pd < aggro * 0.5f && player != null) { state = State.Hunt; chaseT = 0f; }
                    break;
            }

            // ---- move
            speed = Mathf.MoveTowards(speed, wantSpeed, (wantSpeed > speed ? 6f : 9f) * dt);
            Vector3 to = Flat(target) - Flat(pos);
            if (to.sqrMagnitude > 0.05f && speed > 0.05f)
            {
                float want = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
                heading = Mathf.MoveTowardsAngle(heading, want, (state == State.Hunt || state == State.Flee ? 260f : 110f) * dt);
            }
            Vector3 fwd = Quaternion.Euler(0f, heading, 0f) * Vector3.forward;
            Vector3 next = pos + fwd * speed * dt;
            if (Wet(next + fwd * 2f)) { heading += 120f; speed *= 0.3f; next = pos; target = home; }
            if (terrain != null)
            {
                float half = terrain.terrainData.size.x * 0.5f - 80f;
                next.x = Mathf.Clamp(next.x, -half, half); next.z = Mathf.Clamp(next.z, -half, half);
            }
            float g = Ground(next);
            if (gait == Gait.Hop)
            {
                // bounds: a hop every stride while moving
                if (hopY <= 0f && speed > 0.5f) hopV = Mathf.Lerp(3f, 6f, speed / run);
                hopV -= 18f * dt; hopY = Mathf.Max(0f, hopY + hopV * dt);
                if (hopY <= 0f) hopV = 0f;
            }
            next.y = g + hover + hopY + (gait == Gait.Drift ? Mathf.Sin(Time.time * 0.7f + phase) * 0.6f : 0f);
            transform.position = next;

            // lean with the slope
            float ahead = Ground(next + fwd * stride), behind = Ground(next - fwd * stride);
            float pitch = gait == Gait.Drift ? 0f : -Mathf.Atan2(ahead - behind, stride * 2f) * Mathf.Rad2Deg * 0.8f;
            transform.rotation = Quaternion.Euler(pitch, heading, 0f);

            Animate(dt);
        }

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

        void Animate(float dt)
        {
            if (!visible) return;
            float k = Mathf.Clamp01(speed / Mathf.Max(0.1f, run));
            float freq = (gait == Gait.Biped ? 1.6f : 1.1f) * (speed / Mathf.Max(0.3f, stride)) + 0.01f;
            phase += freq * dt * Mathf.PI;
            float swing = legSwing * Mathf.Clamp01(speed / Mathf.Max(0.1f, walk)) * Mathf.Lerp(0.8f, 1.25f, k);
            if (hips != null)
                for (int i = 0; i < hips.Length; i++)
                {
                    float p = phase + (legPhase != null && i < legPhase.Length ? legPhase[i] : 0f);
                    float s = Mathf.Sin(p);
                    if (gait == Gait.Hop) s = hopY > 0.05f ? -0.6f : 0.4f;                 // legs tuck in the air
                    if (gait == Gait.Drift) s = Mathf.Sin(Time.time * 1.6f + i * 0.9f) * 0.5f;
                    if (hips[i]) hips[i].localRotation = Quaternion.Euler(s * swing, 0f, 0f);
                    if (knees != null && i < knees.Length && knees[i])
                    {
                        float bend = gait == Gait.Drift ? 15f + 12f * Mathf.Sin(Time.time * 1.6f + i * 0.9f + 1f) : Mathf.Max(0f, Mathf.Cos(p)) * swing * 1.2f + 4f;
                        knees[i].localRotation = Quaternion.Euler(-bend * (gait == Gait.Biped || gait == Gait.Hop ? -1f : 1f), 0f, 0f);
                    }
                }
            if (body)
            {
                float bob = gait == Gait.Drift ? 0f : Mathf.Abs(Mathf.Sin(phase)) * 0.05f * k * bodyHeight;
                body.localPosition = new Vector3(0f, bodyHeight + bob, 0f);
                body.localRotation = Quaternion.Euler(Mathf.Sin(phase * 2f) * 2f * k + (lookT > 0f ? -8f : 0f), 0f, Mathf.Sin(phase) * 2.5f * k);
            }
            // head: grazes when idle, looks up when alert, lunges when attacking
            grazeT -= dt; lookT -= dt;
            if (head)
            {
                float down = state == State.Idle && grazeT > 0f ? 38f : 0f;
                if (state == State.Flee || state == State.Hunt) down = -8f;
                if (lookT > 0f) down = 14f;
                head.localRotation = Quaternion.Slerp(head.localRotation, Quaternion.Euler(down * (neck ? 0.4f : 1f), Mathf.Sin(Time.time * 0.4f + phase) * 12f * (1f - k), 0f), 1f - Mathf.Exp(-dt * 4f));
            }
            if (neck)
            {
                float down = state == State.Idle && grazeT > 0f ? 45f : (state == State.Flee || state == State.Hunt ? -6f : 0f);
                neck.localRotation = Quaternion.Slerp(neck.localRotation, Quaternion.Euler(down, 0f, 0f), 1f - Mathf.Exp(-dt * 3f));
            }
            if (tail) tail.localRotation = Quaternion.Euler(10f * k + Mathf.Sin(phase * 0.5f) * 6f, Mathf.Sin(Time.time * 2.2f + phase) * (12f + 18f * k), 0f);
            if (extras != null)
                for (int i = 0; i < extras.Length; i++)
                    if (extras[i]) extras[i].localRotation = Quaternion.Euler(Mathf.Sin(Time.time * 1.3f + i * 0.7f) * 14f, 0f, Mathf.Cos(Time.time * 1.1f + i) * 14f);
        }
    }
}
