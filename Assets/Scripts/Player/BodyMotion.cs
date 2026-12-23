using MageCast.Combat;
using UnityEngine;

namespace MageCast
{
    /// <summary>
    /// What a clip cannot know: where the ground is, how fast this body really goes, which way it was just
    /// pushed. Runs after the animator has posed the figure, on every machine and for every body, and only
    /// changes how the figure is drawn -- where the body is, how fast it moves and what it can do are the
    /// motor's. (Spells hit the drawn body, Hurtbox, so what is seen is still what is hit.)
    ///
    /// In this order:
    ///   Smooth  -- a pose that jumps from one frame to the next is carried over instead (inertialization);
    ///   Twist   -- the hips follow the feet, the chest stays on the aim;
    ///   Lean    -- into a start and a turn, back out of a stop, away from a blow or a wall run into;
    ///   Feet    -- standing they stay where they are and step after the body; moving, the stride is as long as
    ///              the speed needs; either way on whatever is under them, stairs and slopes included;
    ///   Hands   -- not through walls.
    /// Tools > Arena > Audit Motion measures all of it.
    /// </summary>
    [DefaultExecutionOrder(40)]          // after PlayerAnimation has put the figure in its place
    public class BodyMotion : MonoBehaviour
    {
        /// <summary>For comparing: the figure as the animator leaves it.</summary>
        public static bool Off;

        class Bone
        {
            public Transform T;
            public Quaternion Was, Shown;     // the animator's last pose, and what was shown for it
            public Vector3 Rate;              // how it was turning, rotation vector per frame
            public Vector3 ShownRate;
            public Vector3 X, V;              // the carried-over part, a rotation vector, and its speed
            public Vector3 Kick;              // how it was turning when the pose was cut
            public int Fresh;                 // 1 = the frame after a cut; more = nothing known yet
            public bool Upper;                // the spell layer's as well
        }

        class Leg
        {
            public Transform Upper, Lower, Foot, Toe;
            public float Length;
            public Vector3 At;                // the animated foot this frame, turned and stretched, before the ground
            public Quaternion Rot;
            public float High;                // how high the animated ankle is over its place on a flat floor
            public float Way;                 // where the animated foot points, degrees
            public Vector3 LastAt; public float LastHigh, LastWay;       // the same three as they were drawn last
            public Vector3 Plant; public float PlantWay;
            public float Step = -1f, StepTime; public Vector3 StepFrom; public float StepFromWay;
            public Vector3 Away, AwayV;       // drawn minus animated: over the ground, and up in y
            public float AwayTurn, AwayTurnV;
            public Vector3 Normal = Vector3.up; public bool Footing;
            public Vector3 Off;               // out of a wall
            public float Ground;              // what it is over, from the body's own feet up
            public float Spot; public Vector3 SpotAt, SpotSlope;         // the same in the world, last frame
            public Vector3 AtWas, Goes;       // over the ground, m/s, on the move
            public float Swing;               // 0 = it stays where it is and carries the body, 1 = on its way forward
            public float Edge, EdgeV;         // what is left of the last edge it went over
            public float Over;                // lifted over an edge on its way
            public float WayWas, Late, LateV; // the height of the way under it, and what of a jump in that is not gone over yet
            public bool Moving;               // it was on the move in the last frame
            public Vector3 Rel, RelRate;      // where it was drawn against the body, level, and how far that moved in the last frame
            public float Drawn;               // how high over the body's own feet
        }

        class Arm
        {
            public Transform Upper, Lower, Hand;
            public Vector3 Away;
        }

        Animator animator;
        Transform body, hips, chestTop, head;
        readonly Transform[] back = new Transform[3];       // spine, chest, upper chest (as many as there are)
        int backs;
        Bone[] bones;
        readonly Leg[] legs = { new Leg(), new Leg() };
        readonly Arm[] arms = { new Arm(), new Arm() };
        PlayerAnimation anim;
        PlayerMotor motor;
        PlayerNet net;
        Health health;
        bool ready;
        float ankle = 0.08f;                                // over the figure's own floor, standing
        float boot;                                         // and how far the soles are under that

        float paceIdleT, paceTrotT;
        readonly float[] pace = new float[9];               // Trot, Jog, Run x forward, back, side
        static readonly string[] PaceNames = { "PaceTrotF", "PaceTrotB", "PaceTrotS", "PaceJogF", "PaceJogB", "PaceJogS", "PaceRunF", "PaceRunB", "PaceRunS" };

        // ---- how the body moves, read off where it is
        Vector3 lastAt, going, push;
        bool started;
        float falling;
        bool wasAir;
        float lastHealth = -1f;

        // ---- springs
        Vector3 lean, leanV;                // degrees, towards the vector
        Vector3 blow, blowV, struck;
        float blowTwist, blowTwistV;
        float dip, dipV;                    // the hips down, metres
        float twist, twistV;                // the hips to the right of the aim, degrees
        float hipsDrop;
        float onFeet = 1f;                  // 1 = the feet belong to the ground

        static readonly int RollState = Animator.StringToHash("LandRoll");

        void Start()
        {
            animator = GetComponentInChildren<Animator>();
            anim = GetComponent<PlayerAnimation>();
            motor = GetComponent<PlayerMotor>();
            net = GetComponent<PlayerNet>();
            health = GetComponent<Health>();
            if (animator == null || !animator.isHuman || anim == null || motor == null) { enabled = false; return; }
            body = animator.transform;
            hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            head = animator.GetBoneTransform(HumanBodyBones.Head);
            foreach (HumanBodyBones b in new[] { HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.UpperChest })
            {
                Transform t = animator.GetBoneTransform(b);
                if (t != null) { back[backs++] = t; chestTop = t; }
            }
            for (int i = 0; i < 2; i++)
            {
                bool left = i == 0;
                Leg l = legs[i];
                l.Upper = animator.GetBoneTransform(left ? HumanBodyBones.LeftUpperLeg : HumanBodyBones.RightUpperLeg);
                l.Lower = animator.GetBoneTransform(left ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg);
                l.Foot = animator.GetBoneTransform(left ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot);
                l.Toe = animator.GetBoneTransform(left ? HumanBodyBones.LeftToes : HumanBodyBones.RightToes);
                Arm a = arms[i];
                a.Upper = animator.GetBoneTransform(left ? HumanBodyBones.LeftUpperArm : HumanBodyBones.RightUpperArm);
                a.Lower = animator.GetBoneTransform(left ? HumanBodyBones.LeftLowerArm : HumanBodyBones.RightLowerArm);
                a.Hand = animator.GetBoneTransform(left ? HumanBodyBones.LeftHand : HumanBodyBones.RightHand);
            }
            if (hips == null || head == null || backs == 0 || legs[0].Foot == null || legs[1].Foot == null
                || legs[0].Toe == null || legs[1].Toe == null || arms[0].Hand == null || arms[1].Hand == null) { enabled = false; return; }

            var list = new System.Collections.Generic.List<Bone>();
            foreach (HumanBodyBones b in new[]
            {
                HumanBodyBones.Hips, HumanBodyBones.Spine, HumanBodyBones.Chest, HumanBodyBones.UpperChest, HumanBodyBones.Neck, HumanBodyBones.Head,
                HumanBodyBones.LeftShoulder, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand,
                HumanBodyBones.RightShoulder, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand,
                HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot,
                HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot
            })
            {
                Transform t = animator.GetBoneTransform(b);
                if (t != null) list.Add(new Bone { T = t, Fresh = 3, Upper = b != HumanBodyBones.Hips && !b.ToString().Contains("Leg") && !b.ToString().Contains("Foot") });
            }
            bones = list.ToArray();
            foreach (AnimatorControllerParameter p in animator.parameters)
            {
                for (int i = 0; i < pace.Length; i++) if (p.name == PaceNames[i]) pace[i] = p.defaultFloat;
                if (p.name == "PaceIdleT") paceIdleT = p.defaultFloat;
                if (p.name == "PaceTrotT") paceTrotT = p.defaultFloat;
                if (p.name == "PaceBoot") boot = p.defaultFloat;
            }
            if (health != null) { health.Changed += OnHealth; lastHealth = health.Current; }
            ready = true;
        }

        void OnDestroy() { if (health != null) health.Changed -= OnHealth; }

        // ---------------------------------------------------------------- what happens to the body

        /// <summary>
        /// A blow: the upper body goes the way it was struck, the harder the further, and comes back. Read off the
        /// health, which every machine is told; who struck is not, so it comes from whoever aims straightest at
        /// this body. The ticks of a patch under the feet are too small to stagger anybody.
        /// </summary>
        void OnHealth(float value, float max)
        {
            float lost = lastHealth - value;
            bool first = lastHealth < 0f;
            lastHealth = value;
            if (first || lost < BlowFrom || value <= 0f || !ready) return;
            Vector3 way = -transform.forward;
            float best = -2f;
            foreach (PlayerNet p in PlayerNet.All)
            {
                if (p == null || p.gameObject == gameObject) continue;
                Vector3 to = transform.position - p.transform.position;
                to.y = 0f;
                if (to.sqrMagnitude < 0.01f) continue;
                float aims = Vector3.Dot(p.transform.forward, to.normalized) - to.magnitude * 0.01f;
                if (aims > best) { best = aims; way = to.normalized; }
            }
            float hard = Mathf.Clamp01(lost / 28f);
            struck += way * Mathf.Lerp(150f, 420f, hard);
            blowTwistV += (Vector3.Dot(way, transform.right) >= 0f ? 1f : -1f) * Mathf.Lerp(60f, 220f, hard);
            dipV += Mathf.Lerp(0.15f, 0.7f, hard);
        }

        /// <summary>Less than this at once is a tick of something, not a blow.</summary>
        const float BlowFrom = 5f;

        void Follow(float dt)
        {
            Vector3 at = transform.position;
            Vector3 moved = at - lastAt;
            lastAt = at;
            int put = net != null ? net.TimesPut : 0;
            if (!started || put != lastPut || moved.sqrMagnitude > 2.25f)      // the first frame, a respawn, a teleport
            {
                started = true;
                lastPut = put;
                going = push = Vector3.zero;
                foreach (Leg l in legs)
                {
                    l.Step = -1f; l.Footing = false; l.Edge = l.EdgeV = 0f; l.AwayTurn = l.AwayTurnV = 0f; l.Away = l.AwayV = Vector3.zero;
                    l.LastAt = l.Foot.position; l.LastHigh = 0f; l.LastWay = Points(l);
                    l.Rel = Flat(l.LastAt - at); l.RelRate = Vector3.zero;
                }
                lastYaw = transform.eulerAngles.y;
                planted = hipsHeld = false; standing = true;
                return;
            }
            if (dt <= 0f) return;
            float yaw = transform.eulerAngles.y;
            turning = Mathf.Lerp(turning, Mathf.Abs(Mathf.DeltaAngle(lastYaw, yaw)) / dt, 1f - Mathf.Exp(-15f * dt));
            lastYaw = yaw;
            Vector3 now = moved / dt;
            float up = now.y;
            now.y = 0f;
            bool remote = net != null && net.IsRemote;
            Vector3 before = going;
            going = Vector3.Lerp(going, now, 1f - Mathf.Exp(-(remote ? 12f : 30f) * dt));
            Vector3 change = (going - before) / dt;

            bool air = anim.Airborne;
            if (air) falling = Mathf.Lerp(falling, -up, 1f - Mathf.Exp(-30f * dt));
            else if (wasAir)
            {
                // Down on the run: there is no landing clip for it, so the knees take it here.
                if (going.sqrMagnitude > 1f) dipV += Mathf.Clamp(falling, 0f, 11f) * 0.42f;
                falling = 0f;
            }
            wasAir = air;

            // Stopped faster than legs can stop anybody: run into something, or something ran into this.
            Vector3 jerk = now - lastGoing;
            lastGoing = now;
            if (!remote && !air && jerk.magnitude > 2.2f && jerk.magnitude < 25f)
                struck += jerk.normalized * Mathf.Min(jerk.magnitude, 8f) * 28f;
            // a blow is short, but it is not an instant
            Vector3 given = struck * (1f - Mathf.Exp(-30f * dt));
            struck -= given;
            blowV += given;

            Vector3 want = Vector3.ClampMagnitude(change * LeanPerPush, LeanMost) * (air ? 0.3f : 1f);
            Spring(ref lean, ref leanV, want, 11f, 1f, dt);
            Spring(ref blow, ref blowV, Vector3.zero, 15f, 0.55f, dt);
            blow = Vector3.ClampMagnitude(blow, 26f);
            Spring(ref blowTwist, ref blowTwistV, 0f, 15f, 0.55f, dt);
            Spring(ref dip, ref dipV, 0f, 13f, 0.85f, dt);
            dip = Mathf.Clamp(dip, -0.02f, 0.24f);
        }
        Vector3 lastGoing;
        int lastPut;
        float lastDt, between;              // the frame before this one, and from the middle of that to the middle of this
        float turning, lastYaw;             // degrees a second the aim is swung round at
        bool standing = true;

        /// <summary>Degrees of lean for each m/s^2 of speeding up, braking or turning.</summary>
        const float LeanPerPush = 0.5f;
        const float LeanMost = 8f;

        // ---------------------------------------------------------------- after the animator

        void LateUpdate()
        {
            if (!ready || Off) { if (ready) foreach (Bone b in bones) b.Fresh = 3; started = false; return; }
            float dt = Time.deltaTime;
            bool dead = health != null && health.IsDead;
            // How far things moved in the last frame is what they are expected to go on by, and this one may be longer
            // or shorter: after one of 45 ms among those of 3 the foot was thrown out to the side at 35 m/s.
            if (dt > 0f)
            {
                float k = lastDt > 0f ? dt / lastDt : 1f;
                foreach (Bone b in bones) { b.Rate *= k; b.ShownRate *= k; b.Kick *= k; }
                foreach (Leg l in legs) l.RelRate *= k;
                hipsRate *= k; hipsShownRate *= k; hipsKick *= k;
                between = lastDt > 0f ? (dt + lastDt) * 0.5f : dt;
                lastDt = dt;
            }
            Follow(dt);
            Smooth(dt);

            int state = animator.GetCurrentAnimatorStateInfo(0).shortNameHash;
            bool ownFeet = dead || anim.Climbing || state == RollState;
            onFeet = Mathf.MoveTowards(onFeet, ownFeet || anim.Airborne ? 0f : 1f, dt / (ownFeet ? 0.12f : 0.08f));
            Vector3 root = body.position;
            if (ownFeet)
            {
                planted = inAir = false;
                if (onFeet <= 0f)
                {
                    // the clip has them; where they are when it lets go of them is where they go on from
                    foreach (Leg l in legs)
                    {
                        // off the wall it was held at in the jump the foot goes on to where the climb has it, not at once
                        l.Off *= Mathf.Exp(-14f * dt);
                        if (l.Off.sqrMagnitude > 1e-6f) { Quaternion sole = l.Foot.rotation; Bend(l.Upper, l.Lower, l.Foot, l.Foot.position + l.Off); l.Foot.rotation = sole; }
                        l.LastAt = l.Foot.position; l.LastWay = Points(l); l.Rel = Flat(l.LastAt - transform.position); l.RelRate = Vector3.zero; l.Footing = false; l.Edge = l.EdgeV = 0f; }
                    twist = twistV = hipsDrop = hipsEdge = hipsEdgeV = 0f;
                    hipsHeld = false;
                    handBack = true;
                    return;
                }
            }
            // over the figure as it hangs now: for a climb it hangs a body's height elsewhere, and is put back at the end
            else if (handBack) foreach (Leg l in legs) l.LastHigh = l.LastAt.y - root.y - ankle;
            loose = anim.Airborne || (net != null && net.IsRemote ? net.ShownLoose : Loose(dt));
            Quaternion headWas = head.rotation;
            float speed = going.magnitude;
            standing = !anim.Airborne && !ownFeet && speed < (standing ? 0.55f : 0.3f);
            bool still = standing;

            // the feet as animated, before anything below moves the legs under them
            if (!still) Spring(ref twist, ref twistV, anim.Airborne ? 0f : anim.LegsTurn, 16f, 1f, dt);
            stretch = Mathf.Lerp(stretch, Stretch(still), 1f - Mathf.Exp(-12f * dt));
            Vector3 way = speed > 0.2f ? going / speed : Vector3.zero;
            Vector3 middle = new Vector3(hips.position.x, 0f, hips.position.z);
            Quaternion turned = Quaternion.AngleAxis(twist, Vector3.up);
            foreach (Leg l in legs)
            {
                Vector3 p = l.Foot.position;
                l.High = p.y - root.y - ankle;
                l.Rot = l.Foot.rotation;
                l.Way = Points(l);
                if (!still)
                {
                    p = root + turned * (p - root);
                    l.Rot = turned * l.Rot;
                    l.Way += twist;
                    p += way * (Vector3.Dot(new Vector3(p.x, 0f, p.z) - middle, way) * (stretch - 1f));
                }
                l.At = p;
            }

            if (still) Stand(dt); else Walk(dt);
            ReachDown(dt, root);
            Ground(dt, root);

            // the hips: turned after the feet, down with the lower foot, over with the lean
            Quaternion tip = Tip(lean * 0.45f + blow * 0.25f);
            Vector3 up = hips.position - root;
            up = tip * (Quaternion.AngleAxis(twist, Vector3.up) * up);
            hips.position = root + up + Vector3.up * (hipsDrop * (ownFeet ? onFeet : 1f) - dip * onFeet) + sway;
            hips.rotation = tip * Quaternion.AngleAxis(twist, Vector3.up) * hips.rotation;

            // the back undoes the turn on the way up, so the chest stays on the aim; and takes the rest of the lean
            Quaternion undo = Quaternion.AngleAxis((blowTwist - twist) / backs, Vector3.up);
            Quaternion bend = Tip((lean * 0.55f + blow * 0.75f) / backs);
            for (int i = 0; i < backs; i++) back[i].rotation = bend * undo * back[i].rotation;
            // the eyes stay on it whatever the body does under them, but for a blow
            head.rotation = Quaternion.Slerp(head.rotation, Tip(blow * 0.6f) * headWas, 0.85f);

            foreach (Leg l in legs) Draw(l, root);
            Hands(dt, dead);
        }

        /// <summary>A lean of |v| degrees towards v.</summary>
        static Quaternion Tip(Vector3 v)
        {
            float a = v.magnitude;
            return a < 0.01f ? Quaternion.identity : Quaternion.AngleAxis(a, Vector3.Cross(Vector3.up, v / a));
        }

        // ---------------------------------------------------------------- no snaps

        /// <summary>How fast a carried-over pose is let go of, per second: about a fifth of a second to be rid of it.</summary>
        const float CarryRate = 15f;

        Vector3 hipsWas, hipsRate, hipsShown, hipsShownRate, hipsX, hipsV, hipsKick;
        int hipsFresh = 3;

        int lastState, lastNext, lastCast, lastCastNext, lastCuts;

        /// <summary>
        /// Whenever the animator changes over to another clip -- and whenever its pose jumps for any other reason --
        /// the figure goes on from the pose it was in, at the speed it was moving, and the difference dies away.
        /// </summary>
        void Smooth(float dt)
        {
            int state = animator.GetCurrentAnimatorStateInfo(0).fullPathHash, next = animator.IsInTransition(0) ? animator.GetNextAnimatorStateInfo(0).fullPathHash : 0;
            bool cut = state != lastState || (next != lastNext && next != 0) || anim.Cuts != lastCuts, cutHands = false;
            lastState = state; lastNext = next; lastCuts = anim.Cuts;
            if (animator.layerCount > 1)
            {
                state = animator.GetCurrentAnimatorStateInfo(1).fullPathHash; next = animator.IsInTransition(1) ? animator.GetNextAnimatorStateInfo(1).fullPathHash : 0;
                cutHands = state != lastCast || (next != lastCastNext && next != 0);
                lastCast = state; lastCastNext = next;
            }

            // A change of speed no muscle makes is a jump in the pose, so ordinary movement is never touched.
            float allowed = 12f + 40000f * dt * between;                      // degrees a frame
            for (int i = 0; i < bones.Length; i++)
            {
                Bone b = bones[i];
                // the hips against the body and not the figure's own root: the figure is hung elsewhere for a climb
                Quaternion now = i == 0 ? Quaternion.Inverse(transform.rotation) * b.T.rotation : b.T.localRotation;
                if (b.Fresh > 1) { b.Fresh--; b.Was = b.Shown = now; b.Rate = b.ShownRate = b.X = b.V = Vector3.zero; continue; }
                Vector3 rate = Turn(b.Was, now);
                // the frame after a cut there is no telling its speed, only whether it jumped again
                if (cut || (cutHands && b.Upper) || (b.Fresh == 0 ? (rate - b.Rate).magnitude > allowed : rate.magnitude > allowed + b.ShownRate.magnitude * 1.5f))
                {
                    b.X = Turn(now, b.Shown * FromTurn(b.ShownRate));
                    b.V = Vector3.zero;
                    b.Kick = b.ShownRate;
                    b.Fresh = 1;
                    rate = Vector3.zero;
                }
                else
                {
                    // now the new clip's own speed is known: what is carried over is the difference
                    if (b.Fresh == 1 && dt > 0f) b.V = Vector3.ClampMagnitude((b.Kick - rate) * (0.7f / dt), 700f);
                    b.Fresh = 0;
                    Decay(ref b.X, ref b.V, CarryRate, dt);
                    if (b.X.sqrMagnitude < 0.0004f && b.V.sqrMagnitude < 1f) b.X = b.V = Vector3.zero;
                }
                b.Was = now;
                b.Rate = rate;
                Quaternion show = b.X == Vector3.zero ? now : now * FromTurn(b.X);
                b.ShownRate = Turn(b.Shown, show);
                b.Shown = show;
                if (b.X == Vector3.zero) continue;
                if (i == 0) b.T.rotation = transform.rotation * show; else b.T.localRotation = show;
            }

            // not counting where the figure is drawn over the capsule: on stairs that changes all the time, smoothly, and
            // taken for a jump of the pose it held the whole body up a hand's breadth over every stair
            Vector3 at = transform.InverseTransformPoint(hips.position) - Vector3.up * anim.Lift;
            if (hipsFresh > 1) { hipsFresh--; hipsWas = hipsShown = at; hipsRate = hipsShownRate = hipsX = hipsV = Vector3.zero; return; }
            Vector3 went = at - hipsWas;
            float most = 0.012f + 40f * dt * between;
            if (cut || (hipsFresh == 0 ? (went - hipsRate).magnitude > most : went.magnitude > most + hipsShownRate.magnitude * 1.5f))
            {
                hipsX = hipsShown + hipsShownRate - at;
                hipsV = Vector3.zero;
                hipsKick = hipsShownRate;
                hipsFresh = 1;
                went = Vector3.zero;
            }
            else
            {
                if (hipsFresh == 1 && dt > 0f) hipsV = Vector3.ClampMagnitude((hipsKick - went) * (0.7f / dt), 3f);
                hipsFresh = 0;
                Decay(ref hipsX, ref hipsV, CarryRate, dt);
            }
            hipsWas = at;
            hipsRate = went;
            Vector3 shown = at + hipsX;
            hipsShownRate = shown - hipsShown;
            hipsShown = shown;
            if (hipsX.sqrMagnitude > 1e-7f) hips.position = transform.TransformPoint(shown + Vector3.up * anim.Lift);
        }

        /// <summary>From one rotation to another, as axis times degrees.</summary>
        static Vector3 Turn(Quaternion from, Quaternion to)
        {
            Quaternion d = Quaternion.Inverse(from) * to;
            if (d.w < 0f) d = new Quaternion(-d.x, -d.y, -d.z, -d.w);
            var v = new Vector3(d.x, d.y, d.z);
            float s = v.magnitude;
            return s < 1e-6f ? Vector3.zero : v / s * (2f * Mathf.Atan2(s, d.w) * Mathf.Rad2Deg);
        }

        static Quaternion FromTurn(Vector3 v)
        {
            float a = v.magnitude;
            return a < 1e-4f ? Quaternion.identity : Quaternion.AngleAxis(a, v / a);
        }

        /// <summary>Critically damped, exact for any frame length.</summary>
        static void Decay(ref Vector3 x, ref Vector3 v, float rate, float dt)
        {
            Vector3 j = v + x * rate;
            float e = Mathf.Exp(-rate * dt);
            x = e * (x + j * dt);
            v = e * (v - j * (rate * dt));
        }

        static void Spring(ref Vector3 x, ref Vector3 v, Vector3 to, float rate, float damping, float dt)
        {
            for (float left = Mathf.Min(dt, 0.1f); left > 0f; left -= 0.008f)
            {
                float h = Mathf.Min(left, 0.008f);
                v += ((to - x) * (rate * rate) - v * (2f * damping * rate)) * h;
                x += v * h;
            }
        }

        static void Spring(ref float x, ref float v, float to, float rate, float damping, float dt)
        {
            for (float left = Mathf.Min(dt, 0.1f); left > 0f; left -= 0.008f)
            {
                float h = Mathf.Min(left, 0.008f);
                v += ((to - x) * (rate * rate) - v * (2f * damping * rate)) * h;
                x += v * h;
            }
        }

        // ---------------------------------------------------------------- the stride

        const float StretchMost = 1.45f, StretchLeast = 0.6f;
        float stretch = 1f;

        /// <summary>How much longer than animated the stride has to be for the feet to keep up with the body.</summary>
        float Stretch(bool still)
        {
            if (still || anim.Airborne) return 1f;
            float effort = anim.Effort;
            Vector2 w = anim.ClipWay;
            float f = w.y > 0f ? w.y * w.y : 0f, b = w.y < 0f ? w.y * w.y : 0f, s = w.x * w.x;
            float trot = pace[0] * f + pace[1] * b + pace[2] * s, jog = pace[3] * f + pace[4] * b + pace[5] * s,
                  run = pace[6] * f + pace[7] * b + pace[8] * s;
            if (jog < 0.1f || trot < 0.1f) return 1f;
            float legsGo;
            if (effort < PlayerAnimation.Trot)
            {
                // mixed with the idle: shorter steps, and slower ones, since the mix goes round at a rate between the two
                float k = PlayerAnimation.ShareOfTrot(effort);
                legsGo = trot * k * (paceTrotT > 0f ? paceTrotT / Mathf.Lerp(Mathf.Max(paceIdleT, paceTrotT), paceTrotT, k) : 1f);
            }
            else legsGo = effort <= 1f ? Mathf.Lerp(trot, jog, (effort - PlayerAnimation.Trot) / (1f - PlayerAnimation.Trot))
                                       : Mathf.Lerp(jog, run, (effort - 1f) / 0.45f);
            return Mathf.Clamp(going.magnitude / Mathf.Max(0.3f, legsGo), StretchLeast, StretchMost);
        }

        // ---------------------------------------------------------------- standing

        bool planted, inAir, handBack;
        float restless;                    // how long the feet have been a little out of place with nothing moving
        Vector3 sway;

        /// <summary>
        /// Standing, a foot stays on its spot in the world, whichever way the body is turned over it. When it is too
        /// far from where it belongs it steps there -- one foot at a time, the other when the first is all but down.
        /// The hips hang between the feet and the aim. So a turn on the spot is a look, a twist and two steps, and a
        /// small movement of the mouse moves no foot at all.
        /// </summary>
        void Stand(float dt)
        {
            inAir = handBack = false;
            if (!planted)
            {
                planted = true;
                restless = 0f;
                foreach (Leg l in legs)
                {
                    l.Goes = Vector3.zero;
                    l.Plant = l.LastAt; l.PlantWay = l.LastWay;
                    l.AwayV = Vector3.zero; l.Away.y = 0f;
                    // a foot in the air when the body stopped is brought down where it belongs
                    if (l.LastHigh > 0.05f) Begin(l, 0.24f); else { l.Step = -1f; l.Away.y = l.LastHigh; }
                }
            }

            float worst = Mathf.Max(legs[0].Step < 0f ? Need(legs[0]) : 0f, legs[1].Step < 0f ? Need(legs[1]) : 0f);
            restless = worst > 0.3f && turning < 12f ? restless + dt : 0f;
            for (int i = 0; i < 2; i++)
            {
                Leg l = legs[i], other = legs[1 - i];
                if (l.Step >= 0f || (other.Step >= 0f && other.Step < 0.6f)) continue;
                float need = Need(l), others = other.Step < 0f ? Need(other) : 0f;
                if (need < others || need < 0.3f) continue;
                if (need > 1f || restless > SettleAfter) Begin(l, Mathf.Lerp(0.3f, 0.16f, Mathf.InverseLerp(1f, 2.6f, need)));
            }

            float lag = 0f;
            Vector3 aside = Vector3.zero;
            foreach (Leg l in legs)
            {
                Vector3 at; float points;
                float down = Mathf.Min(l.High, 0.02f);
                Decay(ref l.Away, ref l.AwayV, 16f, dt);
                if (l.Step >= 0f)
                {
                    l.Step += dt / Mathf.Max(0.05f, l.StepTime);
                    float k = Mathf.Clamp01(l.Step), e = k * k * k * (k * (6f * k - 15f) + 10f);
                    at = Vector3.Lerp(l.StepFrom, l.At, e);
                    points = l.StepFromWay + Mathf.DeltaAngle(l.StepFromWay, l.Way) * e;
                    float lift = Mathf.Lerp(0.06f, 0.13f, Flat(l.At - l.StepFrom).magnitude / 0.5f), s = Mathf.Sin(k * Mathf.PI);
                    // up from wherever it was, and down
                    l.High = Mathf.Lerp(l.StepFrom.y, down, e) + lift * s * s * (1f - Mathf.Clamp01(l.StepFrom.y / 0.2f));
                    if (k >= 1f) { l.Step = -1f; l.Plant = l.At; l.PlantWay = l.Way; }
                }
                else
                {
                    // further than a leg goes, it is dragged after all
                    Vector3 pull = Flat(l.At - l.Plant);
                    if (pull.magnitude > 0.5f) l.Plant += pull.normalized * (pull.magnitude - 0.5f);
                    float d = Mathf.DeltaAngle(l.PlantWay, l.Way);
                    if (Mathf.Abs(d) > 80f) l.PlantWay += d - 80f * Mathf.Sign(d);
                    at = l.Plant;
                    points = l.PlantWay;
                    l.High = down + l.Away.y;
                }
                l.AwayTurn = Mathf.DeltaAngle(l.Way, points);
                l.AwayTurnV = 0f;
                lag += l.AwayTurn * 0.5f;
                aside += Flat(at - l.At) * 0.5f;
                l.At = at;
            }
            Spring(ref twist, ref twistV, Mathf.Clamp(lag * 0.62f, -48f, 48f), 14f, 1f, dt);
            sway = Vector3.Lerp(sway, Vector3.ClampMagnitude(aside * 0.45f, 0.12f), 1f - Mathf.Exp(-12f * dt));
        }

        /// <summary>A foot this far from its place, or turned this far from it, has to step.</summary>
        const float StepOff = 0.2f, StepTurn = 42f;
        /// <summary>Less than that, it is put right once nothing has moved for this long.</summary>
        const float SettleAfter = 0.3f;

        float Need(Leg l)
        {
            return Flat(l.At - l.Plant).magnitude / StepOff + Mathf.Abs(Mathf.DeltaAngle(l.PlantWay, l.Way)) / StepTurn;
        }

        static void Begin(Leg l, float time)
        {
            l.Step = 0f; l.StepTime = time;
            l.StepFrom = new Vector3(l.Plant.x, Mathf.Max(0f, l.LastHigh), l.Plant.z);      // y: how high it was
            l.StepFromWay = l.PlantWay;
        }

        /// <summary>On the move the feet are the clip's; what they were off by when it started is let go of.</summary>
        void Walk(float dt)
        {
            bool landed = (inAir && !anim.Airborne) || handBack;
            handBack = false;
            inAir = anim.Airborne;
            if (planted || landed)
            {
                planted = false;
                foreach (Leg l in legs)
                {
                    l.Step = -1f;
                    l.Away = Flat(l.LastAt - l.At); l.Away.y = l.LastHigh - l.High; l.AwayV = Vector3.zero;
                    l.AwayTurn = Mathf.DeltaAngle(l.Way, l.LastWay); l.AwayTurnV = 0f;
                }
            }
            sway *= Mathf.Exp(-12f * dt);
            foreach (Leg l in legs)
            {
                Decay(ref l.Away, ref l.AwayV, 18f, dt);
                Spring(ref l.AwayTurn, ref l.AwayTurnV, 0f, 18f, 1f, dt);
                l.At += Flat(l.Away);
                l.High += l.Away.y;
                // Thrown by a spell the body is at full speed in one frame and the legs' clip with it: 40 cm at once.
                Vector3 jump = Flat(l.At - transform.position) - l.Rel - l.RelRate;
                float over = jump.magnitude - FootMost * dt * between;
                if (over > 0f && !landed)
                {
                    Vector3 late = jump.normalized * -Mathf.Min(over, 0.6f);
                    l.Away += late; l.At += late;
                }
                if (loose || !l.Footing || dt <= 0f) { l.Swing = 1f; l.Goes = Vector3.zero; continue; }
                l.Goes = Vector3.Lerp(l.Goes, Flat(l.At - l.AtWas) / dt, 1f - Mathf.Exp(-60f * dt));
                float swings = Mathf.InverseLerp(0.4f, 1.6f, l.Goes.magnitude / Mathf.Max(0.5f, going.magnitude));
                l.Swing = swings;
                // The clips carry the body with the boot some 3 cm up; heel or toes, whichever is lower, is on the ground.
                float gap = Mathf.Min(l.High, l.Toe.position.y - body.position.y - ball);
                if (gap > 0f) l.High -= gap * (1f - l.Swing) * Mathf.InverseLerp(0.1f, 0.05f, gap);
            }
        }

        /// <summary>No foot changes its way over the ground faster than this, m/s^2; a sprint asks for about 300.</summary>
        const float FootMost = 400f;

        static Vector3 Flat(Vector3 v) { return new Vector3(v.x, 0f, v.z); }

        static float Points(Leg l)
        {
            Vector3 v = l.Toe.position - l.Foot.position;
            return Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg;
        }

        // ---------------------------------------------------------------- the ground

        static readonly RaycastHit[] under = new RaycastHit[12];
        const float Reach = 0.45f;                       // up or down from the body's own feet: a stair and a bit

        void Ground(float dt, Vector3 root)
        {
            bool move = !standing && !loose;
            if (move) Line(root);
            float lowest = float.MaxValue;
            foreach (Leg l in legs)
            {
                float g, rise = 0f, mean = 0f; Vector3 n;
                if (move)
                {
                    float way = Mean(Vector3.Dot(l.At - root, lineWay), out rise);
                    mean = way - root.y;
                    // Getting up on a plinth the body is over the floor until that is too far down to be found, and the
                    // way is up on the plinth at once: 40 cm in a frame, and a foot on its way with it. As with the hips.
                    float jump = l.Moving ? way - (l.WayWas + rise * Vector3.Dot(l.At - l.AtWas, lineWay)) : 0f;
                    if (Mathf.Abs(jump) > 0.015f) l.Late -= jump;
                    l.WayWas = way;
                }
                else l.Late = l.LateV = 0f;
                Spring(ref l.Late, ref l.LateV, 0f, 25f, 1f, dt);
                // what it is on, or on its way the stair it is going to land on: where it will be in a moment
                Vector3 goes = l.Goes * (0.1f * Mathf.Clamp01(l.Swing * 3f)), spotAt = l.At + goes;
                // a foot that stands stays on the stair it is on, though its toes may reach over the next
                float stays = move && l.Footing && l.Swing < 0.5f ? l.Spot - boot + Vector3.Dot(l.SpotSlope, spotAt - l.SpotAt) - root.y - mean : float.NaN;
                bool any = Footing(l, spotAt, root.y + mean, stays, out g, out n);
                g = any ? g + mean : mean;
                if (!any) n = Vector3.up;
                any |= move;
                g += boot;
                Vector3 slope = new Vector3(-n.x, 0f, -n.z) / Mathf.Max(0.5f, n.y);
                // Along a slope the foot goes with the ground, and at once: smoothed, it was 7 cm in it all the way
                // down. Only an edge -- where the ground is not where the last of it was leading -- is gone over in time.
                float spot = root.y + g;
                if (any && l.Footing)
                {
                    float jump = spot - (l.Spot + Vector3.Dot((l.SpotSlope + slope) * 0.5f, spotAt - l.SpotAt));
                    if (Mathf.Abs(jump) > 0.015f) l.Edge -= jump;
                    // stopping, it goes on from the height it had: swung over a step it was on the slope and not on that
                    if (!move && l.Moving) { l.Edge = l.Ground - g; l.EdgeV = 0f; }
                }
                else if (any)
                {
                    // a ledge comes within reach of a foot in the air: it is lifted over it from where it is
                    l.Edge = loose ? Mathf.Min(0f, l.High + ankle * 0.1f - g) : 0f;
                    l.EdgeV = 0f;
                }
                else if (l.Footing)                                    // nothing under it any more: let down slowly
                {
                    l.Edge = l.Ground - g;
                    // falling past a ledge it was kept up on that, and in the air only this brings it down again
                    float up = loose ? l.Drawn - ankle - l.High - l.Ground * onFeet : 0f;
                    if (up > 0f) { l.Away.y += up; l.AwayV.y = 0f; l.High += up; }
                }
                l.Moving = move;
                l.Footing = any; l.Spot = spot; l.SpotAt = spotAt; l.SpotSlope = slope; l.AtWas = l.At;
                Spring(ref l.Edge, ref l.EdgeV, 0f, 30f, 1f, dt);
                l.Ground = g + l.Edge - Vector3.Dot(slope, goes);
                if (move)
                {
                    // On its way forward a foot does not go up and down with every stair it passes: it goes along the
                    // stairs as if they were a slope, and is on the stair itself by the time it stops on it.
                    l.Ground = Mathf.Lerp(l.Ground, mean + boot + l.Late, l.Swing);
                    // and over the edges in between, from a little before each of them
                    float here, over = 0f; Vector3 up;
                    if (l.Swing > 0f && Footing(l, l.At + l.Goes * 0.04f, root.y + mean, float.NaN, out here, out up))
                        over = Mathf.Max(0f, here + mean + boot - Mathf.Max(0f, l.High) - l.Ground) * Mathf.Clamp01(l.Swing * 3f);
                    l.Over = Mathf.Lerp(l.Over, over, 1f - Mathf.Exp(-35f * dt));
                    l.Ground += l.Over;
                }
                else l.Over = 0f;
                l.Normal = Vector3.Slerp(l.Normal, n, 1f - Mathf.Exp(-20f * dt)).normalized;
                lowest = Mathf.Min(lowest, g);
            }

            // Standing, down with the lower foot -- the other knee bends -- and up only with both. On the move the hips go
            // up stairs as up a slope, whatever the capsule does: it hops from one to the next, 13 cm in a frame, and stops.
            float want = 0f, leads = 0f;
            if (loose) want = 0f;
            else if (standing) want = Mathf.Clamp(lowest, -0.34f, 0.2f);
            else if (move) want = Mathf.Clamp(Mean(0f, out leads) - root.y + boot, -0.8f, 0.5f);
            // and a little further when a foot would not reach
            foreach (Leg l in legs)
            {
                if (l.High > 0.05f || l.Swing > 0.5f) continue;
                Vector3 hip = l.Upper.position + Vector3.up * want, foot = new Vector3(l.At.x, root.y + ankle + l.High + l.Ground, l.At.z);
                float across = Flat(hip - foot).magnitude, leg = LegLength(l) * 0.985f;
                if (across < leg) want -= Mathf.Clamp(hip.y - foot.y - Mathf.Sqrt(leg * leg - across * across), 0f, 0.07f);
            }
            // what of it was not to be expected from where they were going is gone over in time, like the edges above
            float at = root.y + want, fell = transform.position.y - capsuleWas;
            bool anew = !hipsHeld || Mathf.Abs(fell) > 0.45f;
            if (anew) { hipsEdge = hipsHeld ? 0f : hipsDrop - want; hipsRises = 0f; }      // just come, or put elsewhere
            else if (loose && !hipsAir && fell < 0f && hipsRises * dt > fell)
            {
                // off an edge: the capsule falls at full speed from the first frame, the hips go on as they went and catch up
                hipsEdge = hipsWere + fell - at;
                hipsEdgeV = hipsRises - (dt > 0f ? fell / dt : 0f);
            }
            else if (loose && !hipsAir) { hipsEdge = hipsDrop - want; hipsEdgeV = 0f; }      // a jump takes them along at once
            else hipsEdge -= at - hipsAt - (loose || hipsAir ? fell : move ? leads * Vector3.Dot(root - rootWas, lineWay) : 0f);
            hipsHeld = true; hipsAt = at; rootWas = root; hipsAir = loose; capsuleWas = transform.position.y;
            hipsEdge = Mathf.Clamp(hipsEdge, -0.8f, 0.8f);
            Spring(ref hipsEdge, ref hipsEdgeV, 0f, loose ? 6f : 13f, 1f, dt);
            hipsDrop = want + hipsEdge;
            // (from where it was put to where it was is not a speed: falling right after, the hips went off with it)
            if (dt > 0f) hipsRises = anew ? 0f : (root.y + hipsDrop - hipsWere) / dt;
            hipsWere = root.y + hipsDrop;
        }
        bool hipsHeld, hipsAir, loose;
        /// <summary>Nothing touches the body: a few frames before it counts as off the ground.</summary>
        public bool IsLoose { get { return loose; } }
        float looseY;

        /// <summary>
        /// Off the ground already, though nobody says so yet: a jump is a few frames old before it counts as one, and the
        /// hips stayed down on the floor for as long. Nothing touches the capsule, and it is going up or over nothing.
        /// Only for a body moved here: somebody else's goes evenly up through the corners of the stairs, which looked
        /// like that for a frame now and then, so the machine it is moved on says it of them.
        /// </summary>
        bool Loose(float dt)
        {
            Vector3 at = transform.position;
            bool up = at.y > looseY + 0.5f * dt;
            looseY = at.y;
            int n = Physics.SphereCastNonAlloc(at + Vector3.up * 0.7f, 0.38f, Vector3.down, under, 0.7f - 0.38f + 0.09f, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                RaycastHit h = under[i];
                if (h.distance <= 0f || h.collider.transform.IsChildOf(transform) || h.collider.GetComponentInParent<PlayerMotor>() != null) continue;
                return false;
            }
            float over; Vector3 normal;
            return up || !Floor(at, at.y, out over, out normal);
        }
        float hipsAt, hipsEdge, hipsEdgeV, hipsRises, hipsWere, capsuleWas;
        Vector3 rootWas;

        // The ground along the way the body is going, from behind it to ahead of it: heights at points a quarter of a
        // metre apart that stay where they are in the world, so what is read off them does not jump as the body goes.
        const float LineGap = 0.25f, LineFar = 1.25f;
        const float StepMost = 0.39f;                    // the body itself takes 0.4 m from the floor, and stands 0.03 m over it
        readonly float[] line = new float[11];
        Vector3 lineWay = Vector3.forward;
        float lineFrom;

        void Line(Vector3 root)
        {
            lineWay = going.sqrMagnitude > 0.25f ? going.normalized : Flat(transform.forward).normalized;
            float along = Vector3.Dot(root, lineWay);
            // a little beside the round numbers the maps are built on: a ray down the very edge of a stair may miss both
            lineFrom = Mathf.Ceil((along - LineFar - 0.083f) / LineGap) * LineGap + 0.083f - along;
            int middle = Mathf.Clamp(Mathf.RoundToInt(-lineFrom / LineGap), 1, line.Length - 2);
            // from the capsule's own height: the figure lags behind it, and down stairs that was too far to find them
            line[middle] = Near(root + lineWay * (lineFrom + middle * LineGap), transform.position.y);
            // outwards from the body, each from the one before: a wall or a drop is not a stair, and the ground goes on level
            for (int i = middle + 1; i < line.Length; i++) line[i] = Near(root + lineWay * (lineFrom + i * LineGap), line[i - 1]);
            for (int i = middle - 1; i >= 0; i--) line[i] = Near(root + lineWay * (lineFrom + i * LineGap), line[i + 1]);
        }

        /// <summary>
        /// The highest ground there within a step of a height, or that height when there is none. Not the nearest: from a
        /// stair the next one up is as far as the floor the stairs stand on, and the line fell through to that.
        /// </summary>
        float Near(Vector3 at, float level)
        {
            int n = Physics.RaycastNonAlloc(new Vector3(at.x, level + 0.6f, at.z), Vector3.down, under, 0.6f + StepMost, ~0, QueryTriggerInteraction.Ignore);
            float best = -StepMost, found = level;
            for (int i = 0; i < n; i++)
            {
                RaycastHit h = under[i];
                float d = h.point.y - level;
                if (h.normal.y < 0.55f || d <= best || d > StepMost) continue;
                if (h.collider.transform.IsChildOf(transform) || h.collider.GetComponentInParent<PlayerMotor>() != null) continue;
                best = d; found = h.point.y;
            }
            return found;
        }

        float LineAt(float s)
        {
            float k = Mathf.Clamp((s - lineFrom) / LineGap, 0f, line.Length - 1.001f);
            int i = (int)k;
            return Mathf.Lerp(line[i], line[i + 1], k - i);
        }

        /// <summary>The mean height of the ground half a metre to either side of that place on the line, and how it rises.</summary>
        float Mean(float s, out float rise)
        {
            s = Mathf.Clamp(s, -0.6f, 0.6f);
            float from = s - 0.5f, to = s + 0.5f, sum = 0f, x = from, h = LineAt(from);
            rise = LineAt(to) - h;
            while (x < to - 1e-4f)
            {
                float next = Mathf.Min(to, lineFrom + (Mathf.Floor((x - lineFrom) / LineGap + 1e-3f) + 1f) * LineGap), at = LineAt(next);
                sum += (h + at) * 0.5f * (next - x);
                x = next; h = at;
            }
            return sum;
        }

        /// <summary>
        /// Coming down, the legs reach for the ground before they are on it. The clips of a fall keep them drawn up,
        /// for as long as it takes, and they used to be straightened after the body had already landed.
        /// </summary>
        void ReachDown(float dt, Vector3 root)
        {
            float want = 0f;
            if (anim.Airborne && !anim.Climbing && falling > 1f)
            {
                float over; Vector3 n;
                float far = falling * ReachTime + 0.1f;
                if (Below(root, far, out over, out n)) want = Mathf.Clamp01(1.15f - over / Mathf.Max(0.05f, falling * ReachTime));
            }
            bool begins = reaching <= 0f;
            reaching = want > reaching ? Mathf.MoveTowards(reaching, want, dt / 0.1f) : Mathf.MoveTowards(reaching, want, dt / 0.15f);
            if (reaching <= 0f) return;
            float k = Mathf.SmoothStep(0f, 1f, reaching);
            // On the run it is the leading foot that takes the ground, and the other follows. Which one that is stays as
            // it was when they began to reach: turning about in the air, they changed places in one frame.
            if (begins) lead = going.magnitude < 1.5f ? -1 : Vector3.Dot(legs[0].At - legs[1].At, going) >= 0f ? 0 : 1;
            for (int i = 0; i < 2; i++)
            {
                Leg l = legs[i];
                float share = lead >= 0 && i != lead ? 0.35f * k : k;
                l.High = Mathf.Lerp(l.High, Mathf.Min(l.High, 0f), share);
            }
        }
        const float ReachTime = 0.2f;
        float reaching;
        int lead = -1;                                   // the foot that takes the ground first, -1 is both

        bool Below(Vector3 from, float far, out float over, out Vector3 normal)
        {
            over = far; normal = Vector3.up;
            int n = Physics.RaycastNonAlloc(from + Vector3.up * 0.2f, Vector3.down, under, far + 0.2f, ~0, QueryTriggerInteraction.Ignore);
            bool any = false;
            for (int i = 0; i < n; i++)
            {
                RaycastHit h = under[i];
                if (h.normal.y < 0.55f || h.distance - 0.2f >= over) continue;
                if (h.collider.transform.IsChildOf(transform) || h.collider.GetComponentInParent<PlayerMotor>() != null) continue;
                over = h.distance - 0.2f; normal = h.normal; any = true;
            }
            return any;
        }

        /// <summary>
        /// What a foot is on. Under the ankle; and where its toes are on something a step higher, on that: the ball of
        /// the foot goes on the stair and the heel hangs, rather than the toes going into it. What it stands on already
        /// (<paramref name="stays"/>, if anything) comes before either.
        /// </summary>
        bool Footing(Leg l, Vector3 at, float level, float stays, out float over, out Vector3 normal)
        {
            bool any = Floor(at, level, out over, out normal, Highest(at));
            float a = (l.Way + l.AwayTurn) * Mathf.Deg2Rad;
            Vector3 toes = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * 0.15f;      // the ball, not the tip: nobody stands on that
            float g; Vector3 n;
            if (any && Mathf.Abs(over - stays) < 0.06f) return true;
            if (!Floor(at + toes, level, out g, out n, Highest(at + toes))) return any;
            if (Mathf.Abs(g - stays) < 0.06f) { over = g; normal = n; return true; }
            float plane = any ? over - (normal.x * toes.x + normal.z * toes.z) / normal.y : -Reach;      // the same slope carried on
            if (g - plane > 0.05f) { over = any ? Mathf.Max(over, g) : g; normal = n; }
            return any || g - plane > 0.05f;
        }

        /// <summary>
        /// On its feet it does not step up on what the body itself cannot: a foot was put up on a 0.45 m plinth the body
        /// stood beside. Measured from the way it is going, which on stairs rises with them.
        /// </summary>
        float Highest(Vector3 at)
        {
            if (loose) return float.MaxValue;
            return StepMost + (standing ? body.position.y : LineAt(Vector3.Dot(at - body.position, lineWay)));
        }

        static float LegLength(Leg l)
        {
            if (l.Length <= 0f) l.Length = Vector3.Distance(l.Upper.position, l.Lower.position) + Vector3.Distance(l.Lower.position, l.Foot.position);
            return l.Length;
        }

        /// <summary>What a foot would stand on there: the highest thing within a step of the body's own feet.</summary>
        bool Floor(Vector3 at, float level, out float over, out Vector3 normal, float highest = float.MaxValue)
        {
            over = 0f; normal = Vector3.up;
            int n = Physics.RaycastNonAlloc(new Vector3(at.x, level + Reach + 0.1f, at.z), Vector3.down, under, 2f * Reach + 0.1f, ~0,
                                            QueryTriggerInteraction.Ignore);
            bool any = false;
            for (int i = 0; i < n; i++)
            {
                RaycastHit h = under[i];
                if (h.normal.y < 0.55f || h.point.y > highest || (any && h.point.y - level <= over)) continue;
                if (h.collider.transform.IsChildOf(transform) || h.collider.GetComponentInParent<PlayerMotor>() != null) continue;
                over = h.point.y - level; normal = h.normal; any = true;
            }
            return any;
        }

        /// <summary>The leg bent so that the foot is where it was decided to be, flat on what is under it.</summary>
        void Draw(Leg l, Vector3 root)
        {
            float down = onFeet * Mathf.Clamp01(1f - (l.High - 0.02f) / 0.14f);          // how much it is standing
            Vector3 to = new Vector3(l.At.x, root.y + ankle + l.High + l.Ground * onFeet, l.At.z);
            // In the air there is no ground to follow, but there is still ground not to go through; and just landed the
            // pose still has the drawn-up legs' feet under it, 8 cm after a jump sideways.
            if (l.Footing) to.y = Mathf.Max(to.y, root.y + l.Ground + ankle * 0.9f);
            // the ankle turns with the slope, and stands off it the way it stands off a floor
            Quaternion tilt = Quaternion.Slerp(Quaternion.identity, Quaternion.FromToRotation(Vector3.up, l.Normal), down);
            Vector3 off = OutOfWalls(l, root, to);
            l.Off = Vector3.Lerp(l.Off, off, 1f - Mathf.Exp(-(off.sqrMagnitude > l.Off.sqrMagnitude ? 45f : 14f) * Time.deltaTime));
            to += l.Off;
            float thick = ankle + boot;
            if (down > 0f && l.Normal.y < 0.999f) to.y += (thick / Mathf.Max(0.6f, l.Normal.y) - thick) * down;
            Bend(l.Upper, l.Lower, l.Foot, to);
            l.Foot.rotation = tilt * Quaternion.AngleAxis(l.AwayTurn, Vector3.up) * l.Rot;
            float lift = l.Footing || onFeet > 0f ? ToesUp(l, root) : 0f;
            l.LastAt = l.At; l.LastHigh = l.High + lift; l.LastWay = l.Way + l.AwayTurn; l.Drawn = to.y + lift - root.y;
            Vector3 rel = Flat(l.At - transform.position);
            l.RelRate = rel - l.Rel; l.Rel = rel;
        }

        /// <summary>
        /// The toes no lower than what they are over: the foot comes down flat from a jump, where the clip still has it
        /// pointing down, and its tip does not go into the stair it leaves. As far as an ankle bends; kneeling on it
        /// after a climb the boot was folded forward under the shin. The rest the whole foot is lifted by, which is
        /// what comes back.
        /// </summary>
        float ToesUp(Leg l, Vector3 root)
        {
            Vector3 v = l.Toe.position - l.Foot.position;
            float level = root.y + l.Ground + ball - (l.Normal.x * v.x + l.Normal.z * v.z) / Mathf.Max(0.5f, l.Normal.y);
            if (l.Toe.position.y >= level) return 0f;
            float length = v.magnitude;
            float now = Mathf.Asin(Mathf.Clamp(v.y / length, -1f, 1f)), want = Mathf.Asin(Mathf.Clamp((level - l.Foot.position.y) / length, -1f, 0.5f));
            Vector3 axis = Vector3.Cross(new Vector3(v.x, 0f, v.z), Vector3.up);
            if (axis.sqrMagnitude < 1e-6f || want <= now) return 0f;
            float turn = (want - now) * Mathf.Rad2Deg;
            Vector3 shin = l.Lower.position - l.Foot.position;
            float least = Mathf.Min(AnkleLeast, Vector3.Angle(v, shin));
            if (Vector3.Angle(Quaternion.AngleAxis(turn, axis) * v, shin) < least) turn = Mathf.Min(turn, Vector3.Angle(v, shin) - least);
            Quaternion sole = Quaternion.AngleAxis(turn, axis) * l.Foot.rotation;
            l.Foot.rotation = sole;
            float lift = 0f;
            for (int i = 0; i < 4; i++)
            {
                float more = level - l.Toe.position.y;
                if (more < 0.002f) break;
                lift += more;
                Bend(l.Upper, l.Lower, l.Foot, l.Foot.position + Vector3.up * more);
                // the shin lies down as the foot comes up, and that bends the ankle as well
                float bent = least - Vector3.Angle(sole * Quaternion.Inverse(l.Foot.rotation) * (l.Toe.position - l.Foot.position), l.Lower.position - l.Foot.position);
                if (bent > 0f) sole = Quaternion.AngleAxis(-bent, axis) * sole;
                l.Foot.rotation = sole;
            }
            return lift;
        }
        /// <summary>Degrees between the shin and the foot, bent up as far as an ankle goes.</summary>
        const float AnkleLeast = 68f;
        const float ball = -0.01f;                          // the toes over the figure's own floor, standing

        /// <summary>A foot does not go through a wall either: it stops with its toes at it.</summary>
        Vector3 OutOfWalls(Leg l, Vector3 root, Vector3 to)
        {
            float a = (l.Way + l.AwayTurn) * Mathf.Deg2Rad;
            Vector3 toes = to + new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * 0.2f + Vector3.up * 0.08f;
            Vector3 from = new Vector3(root.x, toes.y, root.z), along = toes - from;
            float far = along.magnitude;
            if (far < 0.2f) return Vector3.zero;
            int n = Physics.RaycastNonAlloc(from, along / far, under, far + 0.03f, ~0, QueryTriggerInteraction.Ignore);
            float near = float.MaxValue; Vector3 off = Vector3.zero;
            for (int i = 0; i < n; i++)
            {
                RaycastHit h = under[i];
                if (Mathf.Abs(h.normal.y) > 0.4f || h.distance >= near) continue;
                if (h.collider.transform.IsChildOf(transform) || h.collider.GetComponentInParent<PlayerMotor>() != null) continue;
                near = h.distance;
                Vector3 side = new Vector3(h.normal.x, 0f, h.normal.z).normalized;
                off = side * Mathf.Max(0f, 0.03f - Vector3.Dot(toes - h.point, side));
            }
            if (off != Vector3.zero || standing) return off;
            // nor its heel into the stair it has just come down from
            Vector3 heel = to - new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * 0.05f + Vector3.up * (0.08f - ankle);
            toes.y = heel.y;
            along = heel - toes; far = along.magnitude;
            n = Physics.RaycastNonAlloc(toes, along / far, under, far, ~0, QueryTriggerInteraction.Ignore);
            near = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                RaycastHit h = under[i];
                if (Mathf.Abs(h.normal.y) > 0.4f || h.distance >= near) continue;
                if (h.collider.transform.IsChildOf(transform) || h.collider.GetComponentInParent<PlayerMotor>() != null) continue;
                near = h.distance;
                Vector3 side = new Vector3(h.normal.x, 0f, h.normal.z).normalized;
                off = side * Mathf.Clamp(Vector3.Dot(h.point - heel, side), 0f, 0.15f);
            }
            return off;
        }

        /// <summary>Two bones so that the third is at <paramref name="to"/>, bending the way they are bent already.</summary>
        static void Bend(Transform a, Transform b, Transform c, Vector3 to)
        {
            Vector3 pa = a.position, pb = b.position, pc = c.position;
            float ab = Vector3.Distance(pa, pb), bc = Vector3.Distance(pb, pc);
            float at = Mathf.Clamp(Vector3.Distance(pa, to), Mathf.Abs(ab - bc) + 0.02f, (ab + bc) * 0.998f);
            Vector3 toC = (pc - pa).normalized, toB = (pb - pa).normalized, toT = (to - pa).normalized;
            Vector3 axis = Vector3.Cross(toC, toB);
            if (axis.sqrMagnitude < 1e-7f) return;
            axis.Normalize();
            float a0 = Mathf.Acos(Mathf.Clamp(Vector3.Dot(toC, toB), -1f, 1f));
            float b0 = Mathf.Acos(Mathf.Clamp(Vector3.Dot((pa - pb).normalized, (pc - pb).normalized), -1f, 1f));
            float a1 = Mathf.Acos(Mathf.Clamp((ab * ab + at * at - bc * bc) / (2f * ab * at), -1f, 1f));
            float b1 = Mathf.Acos(Mathf.Clamp((ab * ab + bc * bc - at * at) / (2f * ab * bc), -1f, 1f));
            a.rotation = Quaternion.AngleAxis((a1 - a0) * Mathf.Rad2Deg, axis) * a.rotation;
            b.rotation = Quaternion.AngleAxis((b1 - b0) * Mathf.Rad2Deg, axis) * b.rotation;
            a.rotation = Quaternion.FromToRotation(c.position - a.position, toT) * a.rotation;
        }

        // ---------------------------------------------------------------- the hands

        /// <summary>
        /// A hand the clip would put through a wall stays on this side of it: the arm folds. From the shoulder out,
        /// since the shoulder is inside the body's own capsule and so never in the wall itself.
        /// </summary>
        void Hands(float dt, bool dead)
        {
            foreach (Arm a in arms)
            {
                Vector3 from = a.Upper.position, hand = a.Hand.position, along = hand - from;
                float far = along.magnitude;
                Vector3 want = Vector3.zero;
                if (!dead && far > 0.05f)
                {
                    along /= far;
                    int n = Physics.SphereCastNonAlloc(from, 0.05f, along, under, far + 0.1f, ~0, QueryTriggerInteraction.Ignore);
                    float near = float.MaxValue;
                    for (int i = 0; i < n; i++)
                    {
                        RaycastHit h = under[i];
                        if (h.distance <= 0f || h.distance >= near) continue;
                        if (h.collider.transform.IsChildOf(transform) || h.collider.GetComponentInParent<PlayerMotor>() != null) continue;
                        near = h.distance;
                        want = h.point + h.normal * 0.1f - hand;
                    }
                }
                a.Away = Vector3.Lerp(a.Away, want, 1f - Mathf.Exp(-(want.sqrMagnitude > a.Away.sqrMagnitude ? 30f : 10f) * dt));
                if (a.Away.sqrMagnitude < 0.0001f) continue;
                Quaternion palm = a.Hand.rotation;
                Bend(a.Upper, a.Lower, a.Hand, hand + a.Away);
                a.Hand.rotation = palm;
            }
        }
    }
}
