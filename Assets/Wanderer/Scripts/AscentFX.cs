using UnityEngine;
using UnityEngine.Rendering;

namespace Wanderer
{
    /// <summary>
    /// What a take-off looks like from the outside: a thick exhaust trail that stays hanging in the air behind the ship
    /// (billowing, slowly spreading, thinning as the air thins), and a white vapour cone round the hull while it punches
    /// through the lower atmosphere at speed (only where the air is humid enough: Earth, Verdis).
    /// The sky itself darkens with height (DayNightCycle); at the top the view dims into the dark of space.
    /// </summary>
    public class AscentFX : MonoBehaviour
    {
        ShipController ship;
        ParticleSystem trail, vapour;
        float spaceAlt = 1760f;
        bool humid;

        public void Init(ShipController s, Material soft, float spaceAltitude)
        {
            ship = s; spaceAlt = spaceAltitude;
            humid = WorldInfo.I != null && WorldInfo.I.breathable;
            if (soft == null) { enabled = false; return; }
            soft = new Material(soft) { name = "Exhaust" };                      // the engine-dust material, but white: the colour comes from the particles
            soft.SetColor("_BaseColor", Color.white);

            // the exhaust trail: world space, so it stays where it was made
            trail = Make("Exhaust trail", soft, 2600);
            var m = trail.main;
            m.startLifetime = new ParticleSystem.MinMaxCurve(9f, 15f);
            m.startSpeed = new ParticleSystem.MinMaxCurve(3f, 7f);
            m.startSize = new ParticleSystem.MinMaxCurve(2.5f, 5f);
            m.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            m.startColor = new ParticleSystem.MinMaxGradient(new Color(0.8f, 0.78f, 0.76f, 0.75f), new Color(0.95f, 0.93f, 0.9f, 0.9f));
            m.gravityModifier = -0.01f;
            var sh = trail.shape; sh.shapeType = ParticleSystemShapeType.Cone; sh.angle = 18f; sh.radius = 2f;
            sh.rotation = new Vector3(90f, 0f, 0f);                 // pointing down, out of the engines
            var sz = trail.sizeOverLifetime; sz.enabled = true;
            sz.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.6f), new Keyframe(0.15f, 1.4f), new Keyframe(1f, 6f)));
            var lim = trail.limitVelocityOverLifetime; lim.enabled = true; lim.limit = 1.5f; lim.dampen = 0.12f;
            var nz = trail.noise; nz.enabled = true; nz.strength = 1.2f; nz.frequency = 0.08f; nz.scrollSpeed = 0.1f;
            var col = trail.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.85f, 0.65f), 0f), new GradientColorKey(Color.white, 0.12f), new GradientColorKey(new Color(0.85f, 0.85f, 0.88f), 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.85f, 0.06f), new GradientAlphaKey(0.55f, 0.4f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var rot = trail.rotationOverLifetime; rot.enabled = true; rot.z = new ParticleSystem.MinMaxCurve(-0.25f, 0.25f);

            // the vapour cone: a ring of condensation round the hull, swept back past it
            vapour = Make("Vapour cone", soft, 900);
            var vm = vapour.main;
            vm.startLifetime = new ParticleSystem.MinMaxCurve(0.18f, 0.35f);
            vm.startSpeed = 0f;
            vm.startSize = new ParticleSystem.MinMaxCurve(1.2f, 2.6f);
            vm.startColor = new Color(1f, 1f, 1f, 0.35f);
            var vs = vapour.shape; vs.shapeType = ParticleSystemShapeType.Circle; vs.radius = 3.4f; vs.radiusThickness = 0.15f;
            vs.rotation = new Vector3(90f, 0f, 0f);                // the ring lies round the hull
            var vc = vapour.colorOverLifetime; vc.enabled = true;
            var vg = new Gradient();
            vg.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                       new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.6f, 0.2f), new GradientAlphaKey(0f, 1f) });
            vc.color = vg;
            var vsz = vapour.sizeOverLifetime; vsz.enabled = true; vsz.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.7f, 1f, 1.8f));
        }

        ParticleSystem Make(string name, Material mat, int max)
        {
            var go = new GameObject(name); go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var m = ps.main; m.loop = true; m.playOnAwake = false; m.simulationSpace = ParticleSystemSimulationSpace.World; m.maxParticles = max;
            var em = ps.emission; em.rateOverTime = 0f;
            var r = go.GetComponent<ParticleSystemRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = ShadowCastingMode.Off;
            r.sortMode = ParticleSystemSortMode.Distance;
            ps.Play();
            return ps;
        }

        void LateUpdate()
        {
            if (ship == null) return;
            float thrust = ship.Flying || ship.Adrift ? ship.Thrust : 0f;
            float alt = ship.Altitude, y = ship.transform.position.y;
            Vector3 v = ship.Velocity; float speed = v.magnitude;
            float air = 1f - Mathf.Clamp01(y / (spaceAlt * 0.75f));                      // the air thins with height

            // the trail comes out of the engine bay at the ship's tail
            trail.transform.position = ship.transform.position + ship.transform.up * 0.8f;
            trail.transform.rotation = ship.transform.rotation;
            var em = trail.emission;
            em.rateOverTime = thrust > 0.05f && alt > 1.5f ? Mathf.Lerp(20f, 110f, thrust) * Mathf.Lerp(0.2f, 1f, air) : 0f;
            var m = trail.main;
            float k = Mathf.Lerp(2.6f, 1f, air);                                             // high up the gas spreads wider
            m.startSize = new ParticleSystem.MinMaxCurve(5f * k, 9f * k);                    // (a multiplier would flatten the range)

            // vapour cone: transonic punch through humid low air (60..160 m/s, below ~900 m)
            float vk = humid ? Mathf.Clamp01((speed - 55f) / 25f) * Mathf.Clamp01((175f - speed) / 30f) * Mathf.Clamp01((900f - y) / 300f) * Mathf.Clamp01((alt - 40f) / 40f) : 0f;
            vapour.transform.position = ship.transform.position + ship.transform.up * 15f;
            vapour.transform.rotation = ship.transform.rotation;
            var ve = vapour.emission; ve.rateOverTime = vk * 900f;
            var vm = vapour.main; vm.startSpeedMultiplier = 0f;
            var vel = vapour.velocityOverLifetime; vel.enabled = true; vel.space = ParticleSystemSimulationSpace.World;
            Vector3 back = speed > 1f ? -v / speed * Mathf.Min(speed * 0.35f, 40f) : Vector3.zero;
            vel.x = back.x; vel.y = back.y; vel.z = back.z;
        }
    }
}
