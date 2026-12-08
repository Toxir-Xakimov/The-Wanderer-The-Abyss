using System.Collections.Generic;
using UnityEngine;

namespace Wanderer
{
    /// <summary>
    /// One crew member's body (owner's round-8 notes: the crew can do what the player does). They walk and run in the suit
    /// gait, climb the ship's ladders deck to deck and down the hull, open the hatch, follow you outside, fetch supplies,
    /// come running when you are in trouble and light their lamps in the dark. Everything they do is a short queue of
    /// moves (walk, climb, step over a ladder top, wait, do something); Crew.cs gives the orders and does the talking.
    /// </summary>
    public class CrewMember : MonoBehaviour
    {
        public int id;
        public enum Order { Station, Follow, Stay, Gather }
        public Order order = Order.Station;

        public SuitWalker walker;
        public Light lamp;

        public bool Aboard => zone != 0;
        public bool Busy => hasCur || moves.Count > 0;
        public string FirstName => Story.Names[id].Split(' ')[0];
        public string LastName => Story.Names[id].Split(' ')[1];

        ShipController ship;
        Ladder hull, ladA, ladB;            // hull: outside <-> crew deck; A: science bay <-> crew deck; B: crew deck <-> cockpit
        float floorSci, floorCrew, floorCock;   // ship-local floor heights
        Vector3 stationLocal;
        int stationZone;
        int zone = 2;                       // 0 outside, 1 science bay, 2 crew deck, 3 cockpit

        enum Kind { Walk, Climb, Mantle, Wait, Do }
        struct Move { public Kind kind; public Vector3 to; public float t; public bool run; public Ladder ladder; public System.Action act; public int zoneAfter; }
        readonly Queue<Move> moves = new Queue<Move>();
        Move cur; bool hasCur; float curT; Vector3 curFrom;
        float speedNow, yaw, replan, stuckT, idleLook;
        Vector3 lastPos;
        Pickup target;
        System.Action onArrive;

        public static readonly List<CrewMember> All = new List<CrewMember>();
        void OnEnable() { All.Add(this); }
        void OnDisable() { All.Remove(this); }

        // ------------------------------------------------------------------ setting up aboard
        public void Init(ShipController s, int who)
        {
            ship = s; id = who;
            foreach (var l in s.GetComponentsInChildren<Ladder>(true))
            {
                if (l.door != null) hull = l;
                else if (l.name.Contains("LadA")) ladA = l;
                else if (l.name.Contains("LadB")) ladB = l;
            }
            floorCrew = ladA != null ? Local(ladA.Exit).y : 16.6f;
            floorCock = ladB != null ? Local(ladB.Exit).y : 20f;
            floorSci = ladA != null ? Local(ladA.Bottom).y - 0.9f : 13f;
            stationZone = id == 0 ? 3 : id == 1 ? 2 : 1;                   // Holfield in the cockpit, Nalton on the crew deck, Winston in the science bay
            stationLocal = FindPost(stationZone, id);
            SnapToStation();
            yaw = transform.eulerAngles.y;
        }

        Vector3 Local(Vector3 w) => ship.transform.InverseTransformPoint(w);
        Vector3 World(Vector3 l) => ship.transform.TransformPoint(l);
        float FloorOf(int z) => z == 1 ? floorSci : z == 2 ? floorCrew : floorCock;

        /// <summary>A free spot on a deck, away from the ladder holes and the hatch.</summary>
        Vector3 FindPost(int z, int seed)
        {
            float y = FloorOf(z);
            var avoid = new List<Vector3>();
            foreach (var l in new[] { hull, ladA, ladB }) if (l != null) { avoid.Add(Local(l.Bottom)); avoid.Add(Local(l.Top)); avoid.Add(Local(l.Exit)); }
            float[] radii = { 1.5f, 1.2f, 1.8f, 0.9f };
            foreach (float r in radii)
                for (int k = 0; k < 18; k++)
                {
                    float a = (k * 20f + seed * 120f) * Mathf.Deg2Rad;
                    var lp = new Vector3(Mathf.Cos(a) * r, y + 0.02f, Mathf.Sin(a) * r);
                    bool near = false;
                    foreach (var v in avoid) if (new Vector2(v.x - lp.x, v.z - lp.z).magnitude < 1.15f && Mathf.Abs(v.y - y) < 3.2f) { near = true; break; }
                    if (near) continue;
                    var wp = World(lp);
                    if (!Physics.Raycast(wp + Vector3.up * 0.6f, Vector3.down, out var hit, 1.2f, ~0, QueryTriggerInteraction.Ignore)) continue;
                    if (Mathf.Abs(hit.point.y - wp.y) > 0.35f) continue;
                    if (!Ladder.BodyFits(hit.point + Vector3.up * 0.03f)) continue;
                    return Local(hit.point) + Vector3.up * 0.02f;
                }
            return new Vector3(0f, y + 0.02f, 0f);
        }

        public void SnapToStation()
        {
            moves.Clear(); hasCur = false; target = null;
            transform.SetParent(ship.transform, true);
            transform.position = World(stationLocal);
            zone = stationZone;
            walker.climb = 0f; walker.stoop = 0f; speedNow = 0f;
            Vector3 toCentre = ship.transform.position - transform.position; toCentre.y = 0f;
            if (toCentre.sqrMagnitude > 0.01f) yaw = Quaternion.LookRotation(toCentre).eulerAngles.y;
        }

        // ------------------------------------------------------------------ orders
        public void Give(Order o)
        {
            order = o; target = null; onArrive = null;
            ClearAfterCurrent();
            replan = 0f;
        }

        /// <summary>Run to someone and do something there (the manager uses it to patch the player up).</summary>
        public void RunTo(System.Func<Vector3> where, System.Action whenThere)
        {
            ClearAfterCurrent();
            PlanZone(0, true);
            moves.Enqueue(new Move { kind = Kind.Walk, to = where(), run = true, zoneAfter = 0 });
            onArrive = whenThere; helpWhere = where;
        }
        System.Func<Vector3> helpWhere;

        void ClearAfterCurrent()
        {
            moves.Clear();
            // never stop half way up a ladder or over its top: let that one move finish
            if (hasCur && cur.kind == Kind.Walk) hasCur = false;
            if (hasCur && cur.kind == Kind.Wait) hasCur = false;
        }

        // ------------------------------------------------------------------ the controls (round 10)
        bool atHelm;
        public bool AtHelm => atHelm;
        /// <summary>Nobody is flying: run up to the cockpit and take the pilot seat.</summary>
        public void TakeHelm(System.Func<Vector3> seat, System.Action seated)
        {
            atHelm = true; order = Order.Station; target = null; helpWhere = null; onArrive = null;
            ClearAfterCurrent();
            PlanZone(3, true);
            moves.Enqueue(new Move { kind = Kind.Walk, to = seat(), run = true, zoneAfter = 3 });
            moves.Enqueue(new Move { kind = Kind.Do, t = 0.7f, act = () => { walker.stoop = 0.35f; seated?.Invoke(); }, zoneAfter = 3 });
        }
        /// <summary>Out of the seat again (you took over, or she's down): back to their post.</summary>
        public void ReleaseHelm() { atHelm = false; walker.stoop = 0f; replan = 0.6f; }

        // ------------------------------------------------------------------ route planning
        /// <summary>Queue the ladder trips from the current deck to another (0 outside).</summary>
        void PlanZone(int to, bool run)
        {
            int z = PlannedZone();
            int guard = 0;
            while (z != to && guard++ < 6)
            {
                int next;
                if (z == 0 || z == 1 || z == 3) next = 2;                  // everything joins at the crew deck
                else next = to;                                            // from the crew deck straight there
                Trip(z, next, run);
                z = next;
            }
        }

        int PlannedZone()
        {
            int z = zone;
            if (hasCur) z = cur.zoneAfter >= 0 ? cur.zoneAfter : z;
            foreach (var m in moves) if (m.zoneAfter >= 0) z = m.zoneAfter;
            return z;
        }

        void Trip(int from, int to, bool run)
        {
            Ladder L; bool up;
            if ((from == 0 && to == 2) || (from == 2 && to == 0)) { L = hull; up = from == 0; }
            else if ((from == 1 && to == 2) || (from == 2 && to == 1)) { L = ladA; up = from == 1; }
            else { L = ladB; up = from == 2; }
            if (L == null) return;
            Vector3 hangBot = L.Bottom + L.Out * Ladder.HangOut - Vector3.up * 0.9f;
            Vector3 hangTop = L.TopHang;
            Vector3 footBot = L.Bottom - Vector3.up * 0.9f + L.Out * (Ladder.HangOut + (L == hull ? 0.9f : 0.55f));
            if (up)
            {
                moves.Enqueue(new Move { kind = Kind.Walk, to = footBot, run = run, zoneAfter = from });
                moves.Enqueue(new Move { kind = Kind.Mantle, to = hangBot, ladder = L, zoneAfter = -1 });
                moves.Enqueue(new Move { kind = Kind.Climb, to = hangTop, ladder = L, zoneAfter = -1 });
                if (L.door != null) { moves.Enqueue(new Move { kind = Kind.Do, t = 0.9f, act = () => { if (!L.door.Open) L.door.Set(true); }, zoneAfter = -1 }); moves.Enqueue(new Move { kind = Kind.Wait, t = 15f, ladder = L, zoneAfter = -1 }); }
                moves.Enqueue(new Move { kind = Kind.Mantle, to = L.SafeExit(), ladder = L, zoneAfter = to });
            }
            else
            {
                moves.Enqueue(new Move { kind = Kind.Walk, to = L.SafeExit(), run = run, zoneAfter = from });
                if (L.door != null) { moves.Enqueue(new Move { kind = Kind.Do, t = 0.9f, act = () => { if (!L.door.Open) L.door.Set(true); }, zoneAfter = -1 }); moves.Enqueue(new Move { kind = Kind.Wait, t = 15f, ladder = L, zoneAfter = -1 }); }
                moves.Enqueue(new Move { kind = Kind.Mantle, to = hangTop, ladder = L, zoneAfter = -1 });
                moves.Enqueue(new Move { kind = Kind.Climb, to = hangBot, ladder = L, zoneAfter = -1 });
                moves.Enqueue(new Move { kind = Kind.Mantle, to = footBot, ladder = L, zoneAfter = to });
            }
        }

        void GoToStation(bool run)
        {
            PlanZone(stationZone, run);
            moves.Enqueue(new Move { kind = Kind.Walk, to = World(stationLocal), run = run, zoneAfter = stationZone });
        }

        // ------------------------------------------------------------------ every frame
        void Update()
        {
            if (ship == null) return;
            float dt = Time.deltaTime;
            if (ship.Flying)
            {
                // at the controls: everyone is strapped in at their post
                if (zone != stationZone || hasCur || moves.Count > 0 || (transform.position - World(stationLocal)).sqrMagnitude > 0.04f)
                {
                    bool wasOut = zone == 0;
                    SnapToStation();
                    if (wasOut) Crew.Say(id, "MadeIt");
                }
                Animate(0f, dt);
                return;
            }
            Brain(dt);
            Step(dt);
            Lamp();
        }

        void Brain(float dt)
        {
            replan -= dt;
            if (replan > 0f) return;
            replan = 0.4f;
            if (atHelm) return;                                                  // flying the ship
            if (ship.InAir && order != Order.Station) order = Order.Station;   // nobody goes outside in flight
            var player = AstronautController.Current;
            bool playerOut = player != null && player.isActiveAndEnabled && !AstronautController.indoors && !ship.Flying;
            if (onArrive != null)
            {
                // running to help: keep the target fresh
                if (helpWhere != null && !hasCur && moves.Count == 0)
                {
                    Vector3 p = helpWhere();
                    if (Flat(p - transform.position).magnitude < 1.8f) { var a = onArrive; onArrive = null; helpWhere = null; a(); }
                    else moves.Enqueue(new Move { kind = Kind.Walk, to = p, run = true, zoneAfter = 0 });
                }
                else if (helpWhere != null && hasCur && cur.kind == Kind.Walk && zone == 0) cur.to = helpWhere();
                return;
            }
            switch (order)
            {
                case Order.Station:
                case Order.Stay:
                    if (order == Order.Stay && zone == 0) break;                    // waiting where they stand outside
                    if (!Busy && (zone != stationZone || Flat(transform.position - World(stationLocal)).magnitude > 0.4f)) GoToStation(false);
                    break;
                case Order.Follow:
                    if (!playerOut)
                    {
                        if (!Busy && (zone != stationZone || Flat(transform.position - World(stationLocal)).magnitude > 0.4f)) GoToStation(false);
                        break;
                    }
                    if (zone != 0) { if (!Busy) PlanZone(0, false); break; }
                    {
                        // walk after you like a person would: close the gap when you move off, stop ~3 m away, keep out of your way
                        Transform pt = player.transform;
                        Vector3 away = Flat(transform.position - pt.position);
                        float toPlayer = away.magnitude;
                        Vector3 dirAway = toPlayer > 0.01f ? away / toPlayer : -pt.forward;
                        Vector3 sideStep = Vector3.Cross(Vector3.up, dirAway) * ((id - 1) * 1.3f);
                        Vector3 slot = pt.position + dirAway * (2.6f + id * 0.5f) + sideStep;
                        if (toPlayer > 160f) { Teleport(pt.position - pt.forward * 4f); break; }   // fell far behind (jetpack): catch up
                        bool walking = hasCur && cur.kind == Kind.Walk;
                        if (toPlayer > 5f || toPlayer < 1.3f || (walking && Flat(cur.to - slot).magnitude > 1.5f))
                        {
                            moves.Clear(); if (walking) hasCur = false;
                            moves.Enqueue(new Move { kind = Kind.Walk, to = slot, run = toPlayer > 11f, zoneAfter = 0 });
                        }
                    }
                    break;
                case Order.Gather:
                    if (Busy) break;
                    if (target != null && target.isActiveAndEnabled && Flat(target.transform.position - transform.position).magnitude < 2f)
                    {
                        var t = target; target = null;
                        moves.Enqueue(new Move { kind = Kind.Do, t = 2.2f, act = () =>
                        {
                            if (t != null && t.isActiveAndEnabled) { string kind = t.kind; t.Collect(); Crew.Fetched(id, kind); }
                            Give(Order.Follow);
                        }, zoneAfter = 0 });
                        break;
                    }
                    target = Crew.ClaimPickup(this, transform.position, 180f);
                    if (target == null) { Crew.Say(id, "NothingFound"); Give(Order.Follow); break; }
                    if (zone != 0) PlanZone(0, true);
                    moves.Enqueue(new Move { kind = Kind.Walk, to = target.transform.position, run = true, zoneAfter = 0 });
                    break;
            }
        }

        public Pickup Target => target;
        public string DebugLine() => name + " zone " + zone + " order " + order + " pos " + transform.position.ToString("F2") + " cur " + (hasCur ? cur.kind + "->" + cur.to.ToString("F1") : "-") + " queued " + moves.Count + " help " + (onArrive != null);

        void Teleport(Vector3 p)
        {
            moves.Clear(); hasCur = false;
            transform.SetParent(null, true);
            transform.position = Ground(p, 0);
            zone = 0;
        }

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

        /// <summary>The ground (or deck) under a point: outside the terrain and anything solid, aboard the ship's floors.</summary>
        Vector3 Ground(Vector3 p, int z)
        {
            var hits = Physics.RaycastAll(p + Vector3.up * (z == 0 ? 2.5f : 0.7f), Vector3.down, z == 0 ? 12f : 1.6f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.NegativeInfinity;
            foreach (var h in hits)
            {
                if (h.collider.GetComponentInParent<AstronautController>() != null) continue;
                if (h.point.y > best) best = h.point.y;
            }
            if (best > float.NegativeInfinity) { p.y = best; return p; }
            if (z == 0) { var t = Terrain.activeTerrain; if (t != null) p.y = t.SampleHeight(p) + t.transform.position.y; }
            return p;
        }

        void Step(float dt)
        {
            if (!hasCur)
            {
                if (moves.Count == 0) { Animate(0f, dt); if (atHelm) { walker.stoop = 0.35f; yaw = Mathf.MoveTowardsAngle(yaw, ship.transform.eulerAngles.y, dt * 90f); } else Idle(dt); return; }
                cur = moves.Dequeue(); hasCur = true; curT = 0f; curFrom = transform.position;
                if (cur.kind == Kind.Mantle || cur.kind == Kind.Climb)
                {
                    transform.SetParent(ship.transform, true);                       // on the hull: ride with the ship
                    if (cur.kind == Kind.Climb) { Vector3 o = -cur.ladder.Out; yaw = Mathf.Atan2(o.x, o.z) * Mathf.Rad2Deg; }
                }
                stuckT = 0f; lastPos = transform.position;
            }
            switch (cur.kind)
            {
                case Kind.Walk:
                {
                    Vector3 d = Flat(cur.to - transform.position);
                    float dist = d.magnitude;
                    float want = cur.run ? 4.6f : 1.7f;
                    if (dist < 3f && !cur.run) want = Mathf.Lerp(0.9f, want, dist / 3f);
                    speedNow = Mathf.MoveTowards(speedNow, dist < 0.15f ? 0f : want, dt * 6f);
                    if (dist < 0.15f) { Done(); break; }
                    Vector3 dir = d / dist;
                    float wantYaw = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
                    yaw = Mathf.MoveTowardsAngle(yaw, wantYaw, dt * 300f);
                    float step = Mathf.Min(dist, speedNow * dt);
                    Vector3 np = transform.position + dir * step;
                    np = Ground(np, zone);
                    transform.position = np;
                    Animate(speedNow, dt);
                    // stuck on something (a rock, a bunk): give up on this leg after a while
                    stuckT += dt;
                    if (stuckT > 1.2f)
                    {
                        if ((transform.position - lastPos).magnitude < 0.25f) { transform.position = Ground(transform.position + dir * 0.6f + Vector3.up * 0.4f, zone); }
                        lastPos = transform.position; stuckT = 0f;
                    }
                    if (zone == 0 && transform.parent != null) transform.SetParent(null, true);
                    break;
                }
                case Kind.Mantle:
                {
                    curT = Mathf.Min(1f, curT + dt / 0.6f);
                    float k = Mathf.SmoothStep(0f, 1f, curT);
                    bool up = cur.to.y >= curFrom.y;
                    float ky = up ? Mathf.Clamp01(k * 1.6f) : Mathf.Clamp01(k * 1.6f - 0.6f);
                    float kh = up ? Mathf.Clamp01(k * 1.6f - 0.6f) : Mathf.Clamp01(k * 1.6f);
                    transform.position = new Vector3(Mathf.Lerp(curFrom.x, cur.to.x, kh), Mathf.Lerp(curFrom.y, cur.to.y, ky), Mathf.Lerp(curFrom.z, cur.to.z, kh));
                    walker.climb = Mathf.MoveTowards(walker.climb, cur.to.y > curFrom.y + 0.4f || cur.to.y < curFrom.y - 0.4f ? 0.7f : 0f, dt * 3f);
                    Animate(0f, dt);
                    if (curT >= 1f) Done();
                    break;
                }
                case Kind.Climb:
                {
                    float len = Mathf.Max(0.05f, (cur.to - curFrom).magnitude);
                    curT = Mathf.Min(1f, curT + dt * 2.1f / len);
                    Vector3 before = transform.position;
                    transform.position = Vector3.Lerp(curFrom, cur.to, curT);
                    walker.climb = Mathf.MoveTowards(walker.climb, 1f, dt * 4f);
                    walker.climbPhase += (transform.position - before).magnitude / (2f * Ladder.RungStep) * Mathf.PI;
                    Animate(0f, dt);
                    if (curT >= 1f) Done();
                    break;
                }
                case Kind.Wait:
                    curT += dt; Animate(0f, dt);
                    if (cur.ladder != null && cur.ladder.door != null) { if (cur.ladder.door.Open || curT >= cur.t) Done(); }   // the heavy hatch takes its time
                    else if (curT >= cur.t) Done();
                    break;
                case Kind.Do:
                    curT += dt;
                    walker.stoop = Mathf.MoveTowards(walker.stoop, zone == 0 && cur.t > 1.5f ? 1f : 0f, dt * 3f);
                    Animate(0f, dt);
                    if (curT >= cur.t) { walker.stoop = 0f; var a = cur.act; Done(); a?.Invoke(); }
                    break;
            }
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        }

        void Done()
        {
            if (cur.zoneAfter >= 0) zone = cur.zoneAfter;
            if (cur.kind == Kind.Mantle && zone == 0 && cur.ladder != null) transform.SetParent(null, true);
            if (cur.kind != Kind.Climb && cur.kind != Kind.Mantle) walker.climb = 0f;
            else if (cur.kind == Kind.Mantle && cur.zoneAfter >= 0) walker.climb = 0f;
            hasCur = false;
            if (zone != 0 && transform.parent != ship.transform) transform.SetParent(ship.transform, true);
        }

        void Animate(float speed, float dt)
        {
            walker.speed = speed;
            if (!hasCur || (cur.kind != Kind.Climb && cur.kind != Kind.Mantle)) walker.climb = Mathf.MoveTowards(walker.climb, 0f, dt * 4f);
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        }

        void Idle(float dt)
        {
            // standing about: now and then look round at the player or the view
            idleLook -= dt;
            var player = AstronautController.Current;
            if (player != null && player.isActiveAndEnabled && (player.transform.position - transform.position).sqrMagnitude < 36f)
            {
                Vector3 to = Flat(player.transform.position - transform.position);
                if (to.sqrMagnitude > 0.05f) yaw = Mathf.MoveTowardsAngle(yaw, Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg, dt * 120f);
            }
            else if (idleLook <= 0f) { idleLook = Random.Range(4f, 9f); walker.lookYaw = Random.Range(-35f, 35f); }
        }

        void Lamp()
        {
            if (lamp == null) return;
            var sun = RenderSettings.sun;
            bool dark = sun == null || sun.transform.forward.y > -0.08f || sun.intensity < 0.15f;
            var player = AstronautController.Current;
            bool playerLamp = player != null && player.flashlightOn;
            lamp.enabled = zone == 0 && (dark || playerLamp);
        }
    }
}
