using UnityEngine;

namespace MageCast
{
    /// <summary>
    /// Drives the character's Animator from the motor and the cast state.
    ///
    /// Kept as its own component rather than wired into GestureCaster so the caster never has to hold
    /// a reference to a model that may not exist -- the whole game worked on a yellow capsule until
    /// recently, and it should keep working if the art is ever swapped or missing.
    ///
    /// Two jobs. Locomotion goes to the base layer as a direction and an effort SEPARATELY, because
    /// this character faces the camera at all times and therefore spends most of a fight strafing or
    /// backing away rather than running forwards -- and because feeding both to one 2D tree put a
    /// quarter of an idle pose into every diagonal. Casting goes to a masked upper-body layer whose
    /// weight is faded here, so the legs keep running underneath while the arms do the spell.
    /// </summary>
    public class PlayerAnimation : MonoBehaviour
    {
        [SerializeField] Animator animator;

        /// <summary>How fast the blend tree catches up to the real velocity. Snapping instantly makes
        /// the legs stutter on every tap of a movement key.
        /// The motor now ramps its own speed, so this only has to hide the last of the step -- 12 keeps
        /// the legs within a few frames of the body instead of trailing it by a third of a second.</summary>
        [SerializeField] float blendSmoothing = 12f;

        [SerializeField] float castLayerFade = 12f;

        /// <summary>How long the upper body stays with the send animation after the shot leaves.</summary>
        [SerializeField] float sendHold = 0.55f;

        static readonly int DrawingHash = Animator.StringToHash("Drawing");
        static readonly int SendHash = Animator.StringToHash("Send");
        static readonly int LeftHandHash = Animator.StringToHash("LeftHand");
        static readonly int DefensiveHash = Animator.StringToHash("Defensive");
        static readonly int SpeedHash = Animator.StringToHash("Speed");
        static readonly int DirXHash = Animator.StringToHash("DirX");
        static readonly int DirZHash = Animator.StringToHash("DirZ");
        static readonly int AirborneHash = Animator.StringToHash("Airborne");
        static readonly int JumpBackHash = Animator.StringToHash("JumpBack");
        static readonly int FellHash = Animator.StringToHash("Fell");
        static readonly int JumpRunHash = Animator.StringToHash("JumpRun");
        static readonly int ClimbHash = Animator.StringToHash("Climb");
        static readonly int ClimbSpeedHash = Animator.StringToHash("ClimbSpeed");
        static readonly int ClimbStateHash = Animator.StringToHash("Climb");
        static readonly int FallSpeedHash = Animator.StringToHash("FallSpeed");
        bool hasClimb, hasFallSpeed, hasFell;

        // --- the climb clip ("Braced Hang To Crouch"), measured with the animator builder's root curve ---
        //
        // Baked into the pose, the clip moves the body from hanging (centre of mass 0.80 m over the clip's
        // own floor) to crouching on a ledge (2.20 m), 0.65 m forward. Crouched on the floor the same body
        // sits 0.50 m up (Crouch To Stand, frame 0), so the ledge in the clip is 1.70 m high.
        const float ClipLedgeHeight = 1.70f;
        /// <summary>How far out from the wall face the clip's origin sits, so the hands land on the edge.</summary>
        const float ClipHangBack = 0.40f;
        /// <summary>Centre-of-mass height through the clip, 17 even samples. For starting part-way in on
        /// a low ledge: hanging would put the feet under the floor.</summary>
        static readonly float[] ClipRise = { 0.80f, 0.84f, 0.98f, 1.18f, 1.38f, 1.54f, 1.68f, 1.80f, 1.90f,
                                             1.98f, 2.05f, 2.11f, 2.16f, 2.19f, 2.20f, 2.19f, 2.16f };
        /// <summary>A hanging body's centre of mass is this far above its feet.</summary>
        const float HangFeetBelow = 1.1f;
        const float ClipLength = 1.13f;
        /// <summary>How high over the feet of the capsule a body in the air has its centre of mass.</summary>
        const float JumpingHips = 0.95f;

        bool shownClimb;
        Vector3 climbBase;
        Quaternion climbFacing;
        float bodyRelease = 1f;          // 0 = pinned to the ledge, 1 = back on the capsule
        Vector3 bodyHome;
        Quaternion bodyHomeRot;
        Vector3 releaseFrom;
        Quaternion releaseFromRot;

        /// <summary>Effort above this at take-off is a sprint, and the running jump plays.</summary>
        const float SprintEffort = 1.2f;

        /// <summary>Moving forward at least this hard at take-off plays the running jump (a jog is 1).</summary>
        const float RunningJumpEffort = 0.5f;


        static readonly int DeadHash = Animator.StringToHash("Dead");
        static readonly int DeathDirHash = Animator.StringToHash("DeathDir");
        Combat.Health health;
        bool shownDead;

        /// <summary>How hard she has to be backing away for the jump to read as a backward leap, in m/s.
        /// Above a drift, below a committed backpedal.</summary>
        [SerializeField] float backwardJumpThreshold = 1f;

        bool wasGrounded = true;

        PlayerMotor motor;
        PlayerNet net;
        int castLayer = -1;

        // Somebody else's player has no motor running, so how it moves is read back off how the
        // network moved it. Smoothed, because positions arrive in steps at the network's tick rate.
        Vector3 lastPosition;
        Vector3 remoteVelocity;
        bool hasLastPosition;
        bool drawing;
        float sendUntil = -99f;
        float shownSpeed, shownSpeedV, castWeightV;
        Vector2 shownDir = Vector2.up;
        bool backing;

        /// <summary>The effort at which the legs are all in the slow jog and none in the idle (the builder's too).</summary>
        public const float Trot = 0.62f;

        /// <summary>
        /// How much of the slow jog there is in the legs below that. Ahead of the speed: half idle and half jog is a
        /// shuffle of half-length steps at half the rate, and the feet slid under every start and stop.
        /// </summary>
        public static float ShareOfTrot(float effort)
        {
            float k = Mathf.Clamp01(effort / Trot);
            return 1f - (1f - k) * (1f - k);
        }

        // ---- for BodyMotion, which stands the figure on the ground after the animator has posed it
        /// <summary>The effort shown (1 = a full jog that way, more = a sprint).</summary>
        public float Effort { get { return shownSpeed; } }
        /// <summary>The way the legs are animated for, in the body's own space.</summary>
        public Vector2 ClipWay { get; private set; }
        /// <summary>How far the legs have to be turned from there to go where the body goes, degrees to the right.</summary>
        public float LegsTurn { get; private set; }
        /// <summary>Goes up whenever the legs change over to another clip at once, for the pose to be carried over it.</summary>
        public int Cuts { get; private set; }
        public bool Airborne { get { return !wasGrounded; } }
        public bool Climbing { get { return shownClimb; } }

        void Awake()
        {
            if (animator == null) animator = GetComponentInChildren<Animator>();
            motor = GetComponent<PlayerMotor>();
            capsule = GetComponent<CharacterController>();
            net = GetComponent<PlayerNet>();
            health = GetComponent<Combat.Health>();
            if (animator != null) castLayer = animator.GetLayerIndex("Cast");
            if (animator != null)
                foreach (AnimatorControllerParameter p in animator.parameters)
                {
                    if (p.nameHash == ClimbHash) hasClimb = animator.HasState(0, ClimbStateHash);
                    if (p.nameHash == FallSpeedHash) hasFallSpeed = true;
                    if (p.nameHash == FellHash) hasFell = true;
                }
            if (animator != null && animator.isHuman && GetComponent<BodyMotion>() == null) gameObject.AddComponent<BodyMotion>();
            if (animator != null && animator.transform != transform)
            {
                bodyHome = animator.transform.localPosition;
                bodyHomeRot = animator.transform.localRotation;
            }
        }

        void Update()
        {
            if (animator == null || motor == null) return;

            bool remote = net != null && net.IsRemote;

            // Dying: the whole body falls, the arms included, and stays down until the respawn.
            bool dead = health != null && health.IsDead;
            if (dead != shownDead)
            {
                shownDead = dead;
                if (dead) animator.SetInteger(DeathDirHash, FallDirection());
                animator.SetBool(DeadHash, dead);
            }
            if (dead)
            {
                if (castLayer >= 0) animator.SetLayerWeight(castLayer, 0f);
                return;
            }
            Vector2 velocity = remote ? RemoteLocalVelocity() : motor.LocalPlanarVelocity;
            float speed = velocity.magnitude;
            standing = speed < StandingSpeed;
            if (remote) SetDrawing(net.Drawing.Value);

            // Effort, not metres per second: 1 means "as fast as she goes in this direction", so a
            // flat-out backpedal reads as hard as a flat-out run even though it is 2.4 m/s against 4.
            float effort = speed / Mathf.Max(0.01f, motor.WalkSpeedTowards(velocity));

            // Below walking pace the direction is noise -- a hair of residual velocity would spin the
            // directional tree while she stands still -- so the last real heading is held instead.
            if (speed > 0.2f)
            {
                // Turned through an ANGLE, not lerped between two vectors. The lerp-and-renormalise this
                // replaces could not reverse at all: forward lerped towards backward is a shorter vector
                // still pointing forward, and renormalising stretched it straight back to "forward". W
                // then S kept the legs running forward while the body went backwards -- the moonwalk --
                // until a stray sideways component let it swing round.
                //
                // A reversal snaps. By then the body has braked almost to a stop, so there is no stride
                // to see jump; turning it through 180 degrees instead would sweep the legs through a
                // sideways strafe on the way, which is a lie about where she is going.
                Vector2 wanted = velocity / speed;
                float angle = Vector2.SignedAngle(shownDir, wanted);
                if (Mathf.Abs(angle) > 135f) { shownDir = wanted; Cuts++; }
                else
                    shownDir = Rotate(shownDir, angle * (1f - Mathf.Exp(-blendSmoothing * Time.deltaTime)));
            }

            // Smoothed, because the input is binary: tapping a key snaps the velocity from 0 to full in
            // one frame and the blend tree would jump between clips mid-stride.
            // On a spring: it starts gently too, where a plain easing makes its biggest change in the first frame. And no
            // more than a sprint, however hard the body was thrown -- there are no faster legs.
            shownSpeed = Mathf.SmoothDamp(shownSpeed, Mathf.Min(effort, 1.5f), ref shownSpeedV, 1f / blendSmoothing);

            animator.SetFloat(SpeedHash, shownSpeed < Trot ? Trot * ShareOfTrot(shownSpeed) : shownSpeed);

            Legs();
            animator.SetFloat(DirXHash, ClipWay.x);
            animator.SetFloat(DirZHash, ClipWay.y);

            // Read from the motor's grounded flag, not from the jump key, so being knocked off your
            // feet or stepping off a ledge looks the same as jumping -- which it should.
            bool airborne = remote ? RemoteAirborne() : !motor.IsGrounded;

            // how hard she is coming down, held through the landing: a drop off a roof rolls
            if (hasFallSpeed && airborne)
            {
                float down = remote ? -remoteUp : -motor.VerticalSpeed;
                animator.SetFloat(FallSpeedHash, Mathf.Max(0f, down));
            }

            // the pull-up has its own clip once one is in the folder (the animator builder adds it)
            if (hasClimb) Climb(remote);

            // Latched at the moment the feet leave the ground and held for the whole flight. Deciding
            // it every frame instead would let a mid-air steer swap the animation halfway through a jump.
            if (airborne && wasGrounded)
            {
                // Going up: a jump or a throw, and the legs push off. Not going up: off an edge, straight into the fall.
                if (hasFell) animator.SetBool(FellHash, (remote ? remoteUp : motor.VerticalSpeed) < 1f);
                animator.SetBool(JumpBackHash, velocity.y < -backwardJumpThreshold);
                // The leaping jump for any run forward, not only the sprint: from a jog the plain
                // jump read as a hop on the spot with the body sailing on underneath it.
                animator.SetBool(JumpRunHash, effort > RunningJumpEffort && velocity.y > Mathf.Abs(velocity.x));
            }
            wasGrounded = !airborne;

            animator.SetBool(AirborneHash, airborne);

            if (castLayer < 0) return;

            bool wantCast = drawing || Time.time < sendUntil;
            float weight = Mathf.SmoothDamp(animator.GetLayerWeight(castLayer), wantCast ? 1f : 0f, ref castWeightV, 1f / castLayerFade);
            animator.SetLayerWeight(castLayer, weight);
        }

        /// <summary>
        /// Which clip carries the legs, and how far the hips turn to have it go the right way.
        ///
        /// Forwards and out to the sides the clips blend: a strafe is a run with the hips turned into it. Back and to
        /// a side they do not -- there one clip runs backwards and the other forwards, and mixed they cancel out into
        /// feet that do nothing (sliding at 152 % of the body's speed). So past the side it is the backward run
        /// alone, with the hips turned away from where she goes, as anybody backs off at an angle.
        /// </summary>
        void Legs()
        {
            float way = Mathf.Atan2(shownDir.x, shownDir.y) * Mathf.Rad2Deg;
            float aside = Mathf.Abs(way), side = way < 0f ? -1f : 1f;
            bool was = backing;
            if (aside > 112f) backing = true; else if (aside < 100f) backing = false;
            if (was != backing) Cuts++;
            float turn = 0f;
            if (backing) { ClipWay = Vector2.down; turn = way - 180f * side; }
            else if (aside > 90f) { ClipWay = new Vector2(side, 0f); turn = way - 90f * side; }
            else ClipWay = shownDir;
            LegsTurn = turn;
        }

        /// <summary>
        /// Which way to fall, from where the nearest opponent stands -- the shot most likely came from
        /// them: hit from the front she falls back, from behind forward, from a side away from it.
        /// 0 backward, 1 forward, 2 to the left, 3 to the right.
        /// </summary>
        int FallDirection()
        {
            PlayerNet nearest = null;
            float best = float.MaxValue;
            foreach (PlayerNet p in PlayerNet.All)
            {
                if (p == null || p.gameObject == gameObject) continue;
                float d = (p.transform.position - transform.position).sqrMagnitude;
                if (d < best) { best = d; nearest = p; }
            }
            if (nearest == null) return 0;
            Vector3 from = transform.InverseTransformPoint(nearest.transform.position);
            if (Mathf.Abs(from.z) >= Mathf.Abs(from.x)) return from.z >= 0f ? 0 : 1;
            return from.x >= 0f ? 2 : 3;
        }

        /// <summary>
        /// Starts and ends the climb clip, and works out where to hang it. The clip is baked whole into
        /// the pose, so where the body is drawn depends only on where the clip is anchored: at the ledge,
        /// the edge 1.7 m above the anchor and the anchor 0.4 m out from the wall. The capsule moves
        /// its own smooth way meanwhile (the camera follows that); LateUpdate pins the drawn body here.
        /// </summary>
        void Climb(bool remote)
        {
            bool climbing = remote ? net.ShownClimbing : motor.IsClimbing;
            if (climbing == shownClimb) return;
            shownClimb = climbing;
            animator.SetBool(ClimbHash, climbing);
            if (!climbing)
            {
                // Up on top: straight back onto the capsule, in the same frame the animator cuts to the
                // stand-up (the two crouches match). Knocked off: eased, since the fall starts elsewhere.
                bool fell = remote ? net.ShownInAir : !motor.IsGrounded;
                bodyRelease = fell ? 0f : 0.999f;
                releaseFrom = animator.transform.position;
                releaseFromRot = animator.transform.rotation;
                return;
            }

            Vector3 edge, into; float floor;
            if (remote)
            {
                Vector4 e = net.ClimbEdge.Value;
                edge = new Vector3(e.x, e.y, e.z); floor = e.w; into = net.ClimbInto.Value;
            }
            else { edge = motor.ClimbEdge; floor = motor.ClimbFloor; into = motor.ClimbInto; }
            into.y = 0f;
            if (into.sqrMagnitude < 0.01f) into = transform.forward;
            into.Normalize();

            climbBase = edge - into * ClipHangBack - Vector3.up * ClipLedgeHeight;
            climbFacing = Quaternion.LookRotation(into);

            // A low ledge: skip the part of the hang that would have the feet below the floor.
            float start = 0f;
            for (int i = 0; i < ClipRise.Length; i++)
            {
                if (climbBase.y + ClipRise[i] - HangFeetBelow >= floor - 0.05f) { start = i / (ClipRise.Length - 1f); break; }
                start = 1f;
            }
            // Caught at the top of a jump the body is already most of the way up: from the hang, it dropped 0.7 m to
            // hang below the edge and came up again (23 Dec 2026). It starts where the clip has it as high as it is.
            Transform hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            float now = (hips != null ? hips.position.y : animator.transform.position.y + JumpingHips) - climbBase.y;
            for (int i = Mathf.RoundToInt(start * (ClipRise.Length - 1f)); i < ClipRise.Length; i++)
            {
                if (ClipRise[i] < now) continue;
                float at = i;
                if (i > 0 && ClipRise[i - 1] < now) at = i - 1 + Mathf.InverseLerp(ClipRise[i - 1], ClipRise[i], now);
                start = Mathf.Max(start, at / (ClipRise.Length - 1f));
                break;
            }
            start = Mathf.Min(start, 0.7f);
            animator.SetFloat(ClimbSpeedHash, ClipLength * (1f - start) / Mathf.Max(0.1f, motor.ClimbSeconds));
            animator.Play(ClimbStateHash, 0, start);
            bodyRelease = 0f;
        }

        void LateUpdate()
        {
            if (animator == null || animator.transform == transform) return;
            Transform body = animator.transform;
            if (shownClimb)
            {
                Lift = 0f;
                body.SetPositionAndRotation(climbBase, climbFacing);
                return;
            }
            // on a stair the figure catches up with the capsule together with the view, or it would hop in it
            float lift = Lift = EdgeLift() - motor.StepBehind;
            if (bodyRelease >= 1f) { body.localPosition = bodyHome + Vector3.up * lift; return; }
            bodyRelease = Mathf.Min(1f, bodyRelease + Time.deltaTime / 0.15f);
            Vector3 home = transform.TransformPoint(bodyHome + Vector3.up * lift);
            Quaternion homeRot = transform.rotation * bodyHomeRot;
            float k = Mathf.SmoothStep(0f, 1f, bodyRelease);
            body.SetPositionAndRotation(Vector3.Lerp(releaseFrom, home, k), Quaternion.Slerp(releaseFromRot, homeRot, k));
            if (bodyRelease >= 1f) { body.localPosition = bodyHome + Vector3.up * lift; body.localRotation = bodyHomeRot; }
        }

        /// <summary>How far over the capsule's own feet the figure is drawn: behind it on a stair, up on an edge.</summary>
        public float Lift { get; private set; }

        // ---- standing on an edge
        // The controller is a capsule with a round bottom of 0.4 m radius. Half over the edge of a wall it
        // rests on the corner with that round bottom, and the whole body sinks below the top it stands on
        // -- up to 0.3 m, the feet in the stone (27 Oct). The body is lifted back to the top it is
        // standing on; the capsule, and so everything about moving and being hit, stays where it is.
        const float EdgeLiftMax = 0.4f;
        const float EdgeLiftSpeed = 2f;       // m/s, so stepping off and on an edge does not snap
        float shownLift;
        bool standing = true;

        /// <summary>
        /// Only standing still. On the move the capsule is never on an edge for long, and lifting there
        /// lifted the body ahead of every stair -- the capsule touches the step's edge before it climbs
        /// it -- and then dropped it once it had, a bob at each step.
        /// </summary>
        const float StandingSpeed = 0.3f;
        CharacterController capsule;
        static readonly RaycastHit[] underfoot = new RaycastHit[16];

        float EdgeLift()
        {
            float want = 0f;
            if (!standing) return shownLift = Mathf.MoveTowards(shownLift, 0f, EdgeLiftSpeed * Time.deltaTime);
            // the capsule's own round bottom, skin included: on the very rim it rests on a corner 0.38 m out
            float r = capsule != null ? capsule.radius + capsule.skinWidth : 0.43f;
            Vector3 from = transform.position + Vector3.up * 0.8f;
            int n = Physics.SphereCastNonAlloc(from, r, Vector3.down, underfoot, 0.8f - r + 0.1f, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                RaycastHit h = underfoot[i];
                // what the feet are on: the map, not this body, nobody else's, nor a spell's wall
                if (h.distance <= 0f || h.collider.transform.IsChildOf(transform)) continue;
                if (h.collider.GetComponentInParent<PlayerMotor>() != null) continue;
                // something under the capsule pushes up; a wall beside it only brushes its side
                if (h.normal.y < 0.15f) continue;
                float top = h.point.y - transform.position.y;
                if (top > want && top < EdgeLiftMax) want = top;
            }
            shownLift = Mathf.MoveTowards(shownLift, want, EdgeLiftSpeed * Time.deltaTime);
            return shownLift;
        }

        static Vector2 Rotate(Vector2 v, float degrees)
        {
            float r = degrees * Mathf.Deg2Rad;
            float c = Mathf.Cos(r), s = Mathf.Sin(r);
            return new Vector2(v.x * c - v.y * s, v.x * s + v.y * c).normalized;
        }

        float remoteUp;                  // m/s up, of somebody else's body
        bool remoteAir, remoteSaid;
        float remoteSaidAt = -99f;

        /// <summary>
        /// Whether somebody else's body is off the ground. The word of it comes with the places and is shown with them;
        /// but which way it left the ground can only be told once it moves, so a moment is left for that.
        /// </summary>
        bool RemoteAirborne()
        {
            bool said = net.ShownInAir;
            if (said != remoteSaid) { remoteSaid = said; remoteSaidAt = Time.time; }
            if (said != remoteAir && (Time.time - remoteSaidAt > 0.05f || (said ? Mathf.Abs(remoteUp) > 1.2f : remoteUp > -1f)))
                remoteAir = said;
            return remoteAir;
        }

        Vector2 RemoteLocalVelocity()
        {
            Vector3 now = transform.position;
            if (!hasLastPosition || Time.deltaTime <= 0f)
            {
                lastPosition = now;
                hasLastPosition = true;
                return Vector2.zero;
            }

            Vector3 raw = (now - lastPosition) / Time.deltaTime;
            if (Mathf.Abs(raw.y) < 30f) remoteUp = Mathf.Lerp(remoteUp, raw.y, 1f - Mathf.Exp(-25f * Time.deltaTime));
            raw.y = 0f;
            lastPosition = now;

            // a respawn is a jump across the map, not a sprint
            if (raw.sqrMagnitude > 20f * 20f) raw = Vector3.zero;

            remoteVelocity = Vector3.Lerp(remoteVelocity, raw, 1f - Mathf.Exp(-10f * Time.deltaTime));
            Vector3 local = transform.InverseTransformDirection(remoteVelocity);
            return new Vector2(local.x, local.z);
        }

        public void SetDrawing(bool value)
        {
            if (animator == null || drawing == value) return;
            drawing = value;
            animator.SetBool(DrawingHash, value);
        }

        /// <summary>
        /// Plays the cast-release animation. Two of them: a barrier is put up, everything else is thrown.
        /// </summary>
        public void PlaySend(bool defensive, bool leftHand = false)
        {
            if (animator == null) return;
            animator.SetBool(LeftHandHash, leftHand);      // mirrored: the left hand throws
            animator.SetBool(DefensiveHash, defensive);   // set BEFORE the trigger, or the transition
            animator.SetTrigger(SendHash);                // is evaluated against last cast's value
            sendUntil = Time.time + sendHold;
        }
    }
}
