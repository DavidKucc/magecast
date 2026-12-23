using UnityEngine;

namespace MageCast
{
    /// <summary>
    /// WASD + jump on a CharacterController. Strafe-style: the body always faces where the camera
    /// looks, so the direction a spell would lock to is the direction you are already facing.
    ///
    /// SpeedMultiplier / SprintLocked / JumpLocked exist for the cast mechanic to drive later
    /// (design calls for ~60% speed, no sprint and no jump while a glyph is being drawn). Nothing
    /// touches them yet.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class PlayerMotor : MonoBehaviour
    {
        [Header("Speed (m/s)")]
        // Lowered from 6/9, and the reason is worth keeping: at 6 m/s the run animation had to play 58%
        // fast to keep the feet from skating, which reads as a cartoon. Measured, the clips are authored
        // for 3.8 and 6.0 m/s, so these numbers let them play at their natural rate.
        //
        // The old 6 came from a map rule that no longer bites: cover used to be up to 8 m away, and the
        // thinned arena now averages 2.7 m -- 0.68 s at this speed. The worst corner is 7.3 m, 1.83 s.
        // Raise it if the game feels sluggish, but expect the legs to start looking hurried again above 5.
        //
        // Then moved down a gear: plain WASD is now a jog and Shift is the old 4 m/s run. The jog speed
        // is not a guess -- the downloaded "Run" clip measures 2.4 m/s, so 2.6 plays it at 1.08x, and
        // the run on Shift plays "Fast Run" (3.9 m/s) at 1.03x. Both near their natural rate.
        // The animator builder mirrors these two numbers; change them together.
        //
        // The clip then changed to "Jog Forward": "Run" held the pelvis 10 degrees to the right for its
        // whole cycle, which is what "he walks as if sideways" was, and "Jog Forward" swings evenly
        // about straight ahead. It was briefly slowed to 2.2 on a wrong reading of that clip's pace --
        // it travels 2.53 m/s by its own root motion -- and 2.2 was too slow to play. Back to 2.6, which
        // plays the new clip at 1.03x: its natural rate.
        //
        // And then up, for the game rather than the legs: at 2.6 nothing could be dodged. Fire crosses a
        // 12 m fight in 0.46 s, and after a quarter second of reaction a jogger had moved a hand's width.
        // W is now the old run on the straight "Fast Run" clip (3.6 m/s, played at 1.06x) and Shift is a
        // sprint on the same clip, until a real sprint clip is in the folder.
        // Then 4.3 / 6.2 after playing it: still too slow to get out of the way. Backing off and strafing
        // keep their multipliers, so they rise in step.
        // Then slowed by 15%, everything on the ground together, asked for after playing the Temple:
        // 4.3 / 6.2 felt hurried on a map with climbing and drops. The animator builder mirrors the two
        // numbers, so the legs slow by the same 15% and the feet slide no more than before.
        // And another 10% two days later (3.65 / 5.3 before), with sprinting now on a stamina bar.
        [SerializeField] float jogSpeed = 3.3f;
        [SerializeField] float runSpeed = 4.8f;

        [Header("Stamina")]
        /// <summary>A full bar is this many seconds of sprinting.</summary>
        [SerializeField] float sprintSeconds = 4f;
        /// <summary>Empty to full, in seconds, once you stop sprinting.</summary>
        [SerializeField] float staminaRefill = 3.5f;
        /// <summary>How long after the last sprint the bar starts filling again.</summary>
        [SerializeField] float refillDelay = 0.8f;
        /// <summary>Run dry, and the bar has to come back this far before Shift works again -- otherwise
        /// holding Shift would stutter between a sprint and a jog every few frames.</summary>
        [SerializeField, Range(0f, 1f)] float sprintAgainAt = 0.3f;

        /// <summary>0..1, for the HUD.</summary>
        public float Stamina { get; private set; }
        /// <summary>Ran the bar dry and waiting for it to come back to sprintAgainAt.</summary>
        public bool Winded { get; private set; }
        /// <summary>Where on the bar sprinting comes back after running it dry, 0..1 -- marked on the HUD.</summary>
        public float SprintAgainAt { get { return sprintAgainAt; } }
        float lastSprintTime = -99f;

        /// <summary>
        /// The body moves this much faster than the legs are animated for. On purpose, as a test: the
        /// two speeds above are what the animations are matched to (the animator builder reads them),
        /// and this multiplies only the actual movement -- so the game gets faster without the run
        /// cycles being wound up into a cartoon. The price is visible: at 1.5 the feet slide, since
        /// they cover two thirds of the ground the body does. Set to 1 to match them again.
        /// Backing off, strafing, acceleration and braking all scale with it.
        /// </summary>
        [SerializeField] float paceOverAnimation = 1.5f;

        /// <summary>
        /// How fast ground speed builds up and dies away, in m/s per second.
        ///
        /// Velocity used to be SET to the input every frame -- 0 to full in one frame and back. The
        /// animation cannot do that: the legs blend up over a few tenths of a second, so every start and
        /// every stop showed the body moving while the feet had not started yet, or the feet still running
        /// after the body had stopped. That is the "sliding on ice" look. With a ramp the body and the
        /// legs speed up together. 20 reaches a jog in 0.13 s, which still reads as instant on a key.
        /// </summary>
        // Raised with the speeds, so a dodge still takes the same eighth of a second to reach full pace.
        //
        // Then lowered three-fold on purpose (11 Oct), for the aim rather than the legs. Measured with
        // Tools > Arena > Audit Movement, the body went from standing to a full jog in 0.10 s and turned
        // a sideways dodge round in 0.18 s with 16 cm of carry -- faster than any spell flies, so nobody
        // could be led and nothing hit. Now (times the 1.5 pace factor): 14 m/s^2 speeding up, 20 braking
        // a jog in ~0.35 s, a stop in ~0.25 s, a dodge turned round in ~0.5 s with ~0.45 m of carry.
        // Still quick enough to dodge what you see coming; too slow to dodge on a coin flip.
        [SerializeField] float groundAcceleration = 9.5f;
        [SerializeField] float groundDeceleration = 13.5f;

        /// <summary>
        /// Backing away and strafing are slower than running forward. Standard in shooters, and here it
        /// also fixes something visible: measured, the backward run animation is authored for 3 m/s, so
        /// moving at the full 6 forced it to play at double rate and looked like fast-forward. Scaling
        /// the movement is the honest fix; speeding the clip up further was papering over it.
        /// </summary>
        [SerializeField, Range(0.3f, 1f)] float backwardMultiplier = 0.6f;
        [SerializeField, Range(0.3f, 1f)] float strafeMultiplier = 0.85f;

        [Header("Jump")]
        // 1.35 rather than the 1.2 in the scale contract, on purpose. An apex of exactly 1.2 m only
        // just grazes a 1.2 m platform, and CharacterController integrates in discrete steps, so the
        // landing becomes frame-perfect and feels broken. 15 cm of headroom makes it land every time.
        [SerializeField] float jumpHeight = 1.35f;
        [SerializeField] float gravity = -22f;           // heavier than real gravity; 9.81 feels floaty

        /// <summary>The fall rate as a positive number, for working out throws (see Toss).</summary>
        public const float Gravity = 22f;
        [SerializeField] float coyoteTime = 0.12f;       // still jumpable just after walking off an edge
        [SerializeField] float jumpBuffer = 0.12f;       // pressing just before landing still counts
        /// <summary>
        /// Steering in the air. Was 12, which let a standing jump pick up a full sideways run in a
        /// quarter of a second -- the body glided sideways in a held jump pose with nothing moving it.
        /// At 4 a jump keeps most of the momentum it left the ground with, and steering is a nudge.
        /// </summary>
        // And 4 -> 2 (11 Oct): at 4 a jogging jump could be pulled back to a standstill before landing,
        // so a jump hid where you would come down. Now a jump is a commitment that can only be nudged.
        [SerializeField] float airAcceleration = 2f;

        /// <summary>
        /// How fast the body turns to face where the camera looks, in degrees per second.
        ///
        /// 720 means a 90-degree flick lands in an eighth of a second: fast enough that aiming never
        /// feels like it is fighting you, slow enough that the turn is something you watch happen.
        /// Raise it towards a snap if it ever feels loose; lower it for a heavier character.
        /// </summary>
        [SerializeField] float bodyTurnSpeed = 720f;

        [Header("Climb")]
        /// <summary>
        /// How far above the feet the hands reach to pull up onto a ledge. With the 1.35 m jump that is
        /// any ledge up to about 2.65 m: the 2.4 m ledges the maps are built with, but not a 2.8 m wall
        /// that is there to block sight, and not a 4 m storey.
        /// </summary>
        [SerializeField] float climbReach = 1.3f;
        /// <summary>Pulling up, start to crouching on top. Long enough to be shot during, on purpose.</summary>
        [SerializeField] float climbSeconds = 0.7f;

        /// <summary>Pulling up onto a ledge: no casting, and a direct hit drops you (CancelClimb).</summary>
        public bool IsClimbing { get; private set; }
        public float ClimbSeconds { get { return climbSeconds; } }

        /// <summary>The climb being made: the edge (on the wall face, at the height of the top), the
        /// direction into the wall, and the floor it started over. The animation hangs the hands on it.</summary>
        public Vector3 ClimbEdge { get; private set; }
        public Vector3 ClimbInto { get; private set; }
        public float ClimbFloor { get; private set; }

        Vector3 climbFrom, climbUp, climbTo;
        float climbStarted;

        [Header("Refs")]
        [SerializeField] ThirdPersonCamera cam;

        /// <summary>Scales ground speed. The cast mechanic will hold this at ~0.6 while drawing.</summary>
        public float SpeedMultiplier { get; set; }
        public bool SprintLocked { get; set; }
        public bool JumpLocked { get; set; }
        public bool IsGrounded { get; private set; }

        /// <summary>
        /// Stand-ins for the keyboard, for Tools > Arena > Audit Movement: it drives the body through
        /// starts, stops, turns and jumps and times them. Unset, the keyboard is read as always.
        /// </summary>
        public Vector2? ScriptedMove { get; set; }

        /// <summary>The way a bot faces, standing in for the camera's yaw.</summary>
        public float? ScriptedYaw { get; set; }

        /// <summary>Driven by a BotBrain: the keyboard and the camera of this machine are not its own.</summary>
        public bool IsBot { get; private set; }

        public void MakeBot()
        {
            IsBot = true;
            cam = null;
            ScriptedMove = Vector2.zero;
        }
        public bool ScriptedSprint { get; set; }
        public bool ScriptedJump { get; set; }

        /// <summary>Up is positive, in m/s -- for the animator to tell a hop from a drop off a roof.</summary>
        public float VerticalSpeed { get { return velocity.y; } }

        /// <summary>
        /// Where the keys (or the bot) are asking to go, in the world, at the pace they would get: zero when
        /// nothing is held. What a leap takes its direction from -- the run itself lags the keys by a
        /// third of a second, and a leap has to go where it was meant.
        /// </summary>
        public Vector3 Wish { get; private set; }

        /// <summary>The run itself over the ground, in the world, without what is shoving the body from outside.</summary>
        public Vector3 Run { get { return new Vector3(velocity.x, 0f, velocity.z); } }

        /// <summary>Feet on something, or only just off it (the jump's own grace): there is a floor to push off.</summary>
        public bool HasFooting { get { return IsGrounded || Time.time - lastGroundedTime <= coyoteTime; } }

        /// <summary>Ground speed in metres per second, for the animator's blend tree to read.</summary>
        public float PlanarSpeed
        {
            get { return new Vector2(velocity.x + external.x, velocity.z + external.z).magnitude; }
        }

        /// <summary>
        /// The same movement expressed in the character's OWN space: +Z is forward, +X is right, in
        /// metres per second. The animator needs direction rather than speed, because this character
        /// faces the camera at all times and therefore spends most of a fight strafing or backing off
        /// rather than running forwards.
        /// </summary>
        public Vector2 LocalPlanarVelocity
        {
            get
            {
                // Less what a wall, or somebody in the way, takes of it: the motor goes on wanting to go through,
                // and the legs used to run at full tilt against the stone (23 Dec 2026).
                Vector3 asked = new Vector3(velocity.x + external.x, 0f, velocity.z + external.z);
                Vector3 world = asked;
                float lost = held.magnitude;
                if (lost > 0f)
                {
                    Vector3 into = held / lost;
                    float gone = Vector3.Dot(asked, into);
                    world = asked - into * Mathf.Clamp(lost, 0f, Mathf.Max(0f, gone));      // stopped, never turned back
                }
                Vector3 local = transform.InverseTransformDirection(world);
                return new Vector2(local.x, local.z);
            }
        }

        /// <summary>
        /// Top ground speed in a given direction of the character's own space, walking.
        ///
        /// The animator needs this to say how hard she is moving as a FRACTION rather than in m/s:
        /// backing away flat out is 2.4 m/s and strafing is 3.4, and if the animator compared either
        /// against the 4 m/s of a forward run it would conclude she was half standing still.
        /// </summary>
        public float WalkSpeedTowards(Vector2 localDirection)
        {
            Vector2 d = localDirection.sqrMagnitude < 0.000001f ? new Vector2(0f, 1f) : localDirection.normalized;
            float x = d.x * strafeMultiplier;
            float z = d.y < 0f ? d.y * backwardMultiplier : d.y;
            return new Vector2(x, z).magnitude * jogSpeed * paceOverAnimation;
        }

        CharacterController cc;
        Vector3 velocity;
        Vector3 external;                  // knockback and other outside shoves
        float lastGroundedTime = -999f;
        float lastJumpPressedTime = -999f;

        /// <summary>
        /// How fast an outside shove bleeds off. Higher is snappier; around 3.5 a hit carries you for
        /// roughly a second, which is long enough to be dragged out of cover and short enough that you
        /// never feel like you have lost the controls.
        /// </summary>
        [SerializeField] float externalDamping = 3.5f;

        /// <summary>
        /// Push from something other than the player's own input -- the air spell, for now.
        ///
        /// Kept in its own vector rather than added to velocity, because the grounded branch below
        /// overwrites velocity.x and velocity.z from the movement input every single frame. An impulse
        /// added to velocity would be erased before it ever moved anybody.
        /// </summary>
        public void AddImpulse(Vector3 impulse, ulong slammedBy = Combat.Health.NoAttacker)
        {
            // An air shove: whoever sent it gets the credit if it ends in a wall (the server keeps score).
            if (slammedBy != Combat.Health.NoAttacker && net != null && net.IsServer) net.MarkShoved(slammedBy);
            // Somebody else's character is moved by its owner, so a shove is passed on to them.
            if (!IsLocallyControlled) { if (net != null) net.SendImpulse(impulse, slammedBy != Combat.Health.NoAttacker); return; }
            external += impulse;
            if (slammedBy != Combat.Health.NoAttacker)
            {
                slamArmedUntil = Time.time + Gestures.SpellTiers.SlamWindow;
                offlineSlammer = slammedBy;
            }
        }

        float slamArmedUntil = -99f;
        ulong offlineSlammer = Combat.Health.NoAttacker;

        /// <summary>
        /// After a move: still being carried by an air shove, and stopped by something at the side.
        /// The wall hurts and the body stops dead for a moment -- air's damage comes from the map.
        /// </summary>
        void CheckSlam(CollisionFlags flags)
        {
            if ((flags & CollisionFlags.Sides) == 0 || Time.time > slamArmedUntil) return;
            float speed = new Vector2(external.x, external.z).magnitude;
            if (speed < Gestures.SpellTiers.SlamSpeed) return;

            slamArmedUntil = -99f;
            external = Vector3.zero;
            velocity.x = 0f; velocity.z = 0f;
            ApplySlow(0f, Gestures.SpellTiers.SlamStagger);
            WorldPopups.Word(transform, "SLAM", new Color(0.85f, 0.95f, 0.9f));
            if (net != null && net.IsSpawned) net.ReportSlam();
            else
            {
                Combat.Health hp = GetComponent<Combat.Health>();
                if (hp != null) hp.TakeDamage(Gestures.SpellTiers.SlamDamage, offlineSlammer, Combat.DamageCause.Slam);
            }
        }

        /// <summary>
        /// A push along the ground that friction has to stop -- unlike AddImpulse, which fades by itself
        /// whatever you stand on. On dry floor it is gone in a fifth of a second; on ice, with the grip
        /// gone, it carries you the length of the patch. That is air blowing across ice.
        /// </summary>
        public void Slide(Vector3 push)
        {
            if (!IsLocallyControlled) { if (net != null) net.SendSlide(push); return; }
            velocity.x += push.x;
            velocity.z += push.z;
        }

        PlayerNet net;

        /// <summary>
        /// True where this machine moves this body: always offline, and only for your own player in a
        /// networked game. Everyone else's body is a puppet driven by their machine.
        /// </summary>
        public bool IsLocallyControlled { get { return net == null || !net.IsSpawned || net.IsOwner; } }

        float slowMultiplier = 1f;
        float slowUntil = -99f;

        /// <summary>
        /// Slows the character from outside -- an ice patch, an ice bolt.
        ///
        /// Kept apart from SpeedMultiplier on purpose. That one belongs to the caster, which sets it to
        /// 0.6 while drawing and back to 1 the moment the draw ends; sharing it would mean finishing a
        /// glyph cancelled the ice you were standing in. The two multiply instead, which is also the
        /// design: drawing inside an ice patch leaves you at 30%.
        ///
        /// Slows do not stack. The strongest one active wins, and an equal one only extends it.
        /// </summary>
        public void ApplySlow(float multiplier, float duration)
        {
            if (!IsLocallyControlled) { if (net != null) net.SendSlow(multiplier, duration); return; }

            float until = Time.time + duration;
            bool active = Time.time < slowUntil;

            if (!active || multiplier < slowMultiplier)
            {
                slowMultiplier = multiplier;
                slowUntil = until;
            }
            else if (Mathf.Approximately(multiplier, slowMultiplier))
            {
                slowUntil = Mathf.Max(slowUntil, until);
            }
        }

        public float CurrentSlow { get { return Time.time < slowUntil ? slowMultiplier : 1f; } }

        float grip = 1f;
        float gripUntil = -99f;

        /// <summary>
        /// Takes the grip away -- an ice patch. Top speed is untouched; what goes is the ability to CHANGE
        /// it: speeding up, braking and turning all run at this share of normal. You keep sliding the
        /// way you were going, which is exactly what a player needs in order to be hit.
        /// The least grip active wins.
        /// </summary>
        public void ApplySlippery(float gripMultiplier, float duration)
        {
            if (!IsLocallyControlled) return;     // a patch applies itself on the body's own machine
            bool active = Time.time < gripUntil;
            if (!active || gripMultiplier < grip) grip = gripMultiplier;
            gripUntil = Mathf.Max(active ? gripUntil : 0f, Time.time + duration);
        }

        public float CurrentGrip { get { return Time.time < gripUntil ? grip : 1f; } }

        /// <summary>
        /// Throws the character straight up, as a proper jump would -- not through the external impulse,
        /// which bleeds off exponentially and would make a launch float instead of arc.
        /// </summary>
        public void Launch(float upSpeed)
        {
            if (!IsLocallyControlled) { if (net != null) net.SendLaunch(upSpeed); return; }

            if (velocity.y < upSpeed) velocity.y = upSpeed;
            lastGroundedTime = -999f;     // no coyote-time jump stacked on top of the launch
        }

        /// <summary>
        /// Throws the body in an arc: up at <paramref name="upSpeed"/> and along at
        /// <paramref name="along"/>, replacing its own run -- the air bomb pulling people into a patch.
        /// In the air there is little control, so it lands where it was thrown.
        /// </summary>
        public void Toss(Vector3 along, float upSpeed)
        {
            if (!IsLocallyControlled) { if (net != null) net.SendToss(along, upSpeed); return; }
            velocity.x = along.x;
            velocity.z = along.z;
            if (velocity.y < upSpeed) velocity.y = upSpeed;
            external = Vector3.zero;
            lastGroundedTime = -999f;
            tossed = true;
        }

        /// <summary>In a throw from Toss: no steering until the feet are back on the ground.</summary>
        bool tossed;

        /// <summary>
        /// Thrown by your own air (the leap): up at <paramref name="upSpeed"/>, and over the ground at
        /// <paramref name="along"/> in place of the run -- zero: straight up, the run kept. A jump's arc and
        /// not a throw's: it can be steered the little any jump can, and a ledge at the top of it can be
        /// grabbed. Only on the machine that moves this body.
        /// </summary>
        public void Leap(Vector3 along, float upSpeed)
        {
            if (!IsLocallyControlled || IsClimbing) return;
            if (along.sqrMagnitude > 0.01f)
            {
                velocity.x = along.x;
                velocity.z = along.z;
            }
            if (velocity.y < upSpeed) velocity.y = upSpeed;
            lastGroundedTime = -999f;       // no jump stacked on top of it
            lastJumpPressedTime = -999f;
            Leaps++;
        }

        /// <summary>For measuring: leaps taken on this machine.</summary>
        public static int Leaps;

        /// <summary>
        /// Puts the body somewhere else outright -- a respawn. The controller has to be off while the
        /// transform moves, or it snaps straight back to where it was on its next Move.
        /// </summary>
        /// <summary>
        /// Moved by <paramref name="offset"/> at once, as by a step -- out of the way of something about to
        /// stand where the body is (a stone fence coming up). Only on the machine that moves this body.
        /// </summary>
        public void Nudge(Vector3 offset)
        {
            if (cc != null && cc.enabled && IsLocallyControlled) cc.Move(offset);
        }

        public void TeleportTo(Vector3 position, float yaw)
        {
            bool was = cc.enabled;
            cc.enabled = false;
            transform.SetPositionAndRotation(position + Vector3.up * 0.1f, Quaternion.Euler(0f, yaw, 0f));
            cc.enabled = was;

            velocity = Vector3.zero;
            external = Vector3.zero;
            tossed = false;
            walking = false;
            StepBehind = 0f;
            held = Vector3.zero;
            IsClimbing = false;
            Stamina = 1f;
            Winded = false;
            slowUntil = -99f;
            gripUntil = -99f;
        }

        void Awake()
        {
            net = GetComponent<PlayerNet>();
            cc = GetComponent<CharacterController>();
            // where spells hit the body: its bones, not this controller (see Hurtbox)
            if (GetComponent<Combat.Hurtbox>() == null) gameObject.AddComponent<Combat.Hurtbox>();
            SpeedMultiplier = 1f;
            Stamina = 1f;
            if (cam == null) cam = FindObjectOfType<ThirdPersonCamera>();
        }

        /// <summary>
        /// How far the body is above what is shown of it, metres: a stair lifts the capsule its whole height in one
        /// frame, and the view with it -- 0.3-0.4 m, a jolt at every step (measured, 23 Dec). The camera and the
        /// figure stay behind by this much and catch up in about a fifth of a second. Only steps, and only for the
        /// one looking: jumps, throws, climbs and teleports go as they are, and a server or anybody else's screen
        /// knows nothing of it.
        /// </summary>
        public float StepBehind { get; private set; }

        const float StepCatchUp = 15f;       // per second, exponential
        const float StepBehindMax = 0.5f;

        /// <summary>
        /// Whatever a walking body went up or down beyond what the ground under it slopes is a step. The capsule's
        /// round bottom takes a stair in two or three frames, so there is no one jump to look for; and on a ramp the
        /// ground says as much as the body does, and nothing is held back.
        /// </summary>
        void EaseStep(Vector3 from, Vector3 moved)
        {
            if (IsBot || !IsLocallyControlled || Mathf.Abs(moved.y) < 0.001f) return;
            Vector3 up = Vector3.up;
            float nearest = float.MaxValue;
            foreach (RaycastHit h in Physics.RaycastAll(from + Vector3.up * 0.6f, Vector3.down, 0.8f + cc.stepOffset, ~0,
                                                        QueryTriggerInteraction.Ignore))
                if (h.distance < nearest && Solid(h.collider)) { nearest = h.distance; up = h.normal; }
            float slope = up.y > 0.6f ? -(up.x * moved.x + up.z * moved.z) / up.y : 0f;
            StepBehind = Mathf.Clamp(StepBehind + moved.y - slope, -StepBehindMax, StepBehindMax);
        }

        void Update()
        {
            StepBehind *= Mathf.Exp(-StepCatchUp * Time.deltaTime);
            if (Mathf.Abs(StepBehind) < 0.001f) StepBehind = 0f;

            // switched off while dead, and a disabled controller must not be asked to move
            if (!cc.enabled) return;

            bool feetDown = cc.isGrounded;
            if (!feetDown && walking && velocity.y <= 0f && external.y < 1f) feetDown = FloorNear();
            IsGrounded = feetDown;
            walking = feetDown;
            if (IsGrounded) lastGroundedTime = Time.time;
            bool hands = IsBot || !GameInput.Blocked;
            if (!IsBot && hands && Input.GetButtonDown("Jump")) lastJumpPressedTime = Time.time;
            if (ScriptedJump) { ScriptedJump = false; lastJumpPressedTime = Time.time; }

            float yaw = ScriptedYaw.HasValue ? ScriptedYaw.Value : cam != null ? cam.Yaw : transform.eulerAngles.y;
            Quaternion basis = Quaternion.Euler(0f, yaw, 0f);

            // The body FOLLOWS the camera instead of being set to it.
            //
            // This line used to read `transform.rotation = basis`, which snapped the whole character to
            // the mouse every frame. Nothing animates a snap, so any flick of the mouse spun her on the
            // spot like a model on a turntable -- a large part of "the movement is weird" that no
            // animation clip could have fixed, because no clip was playing during it.
            //
            // Aim is untouched: spells still go where the camera points, so the lag never costs a shot.
            // What it buys is that turning now shows up as movement -- the blend tree sees the velocity
            // swing sideways relative to the body and leans into the turn.
            transform.rotation = Quaternion.RotateTowards(transform.rotation, basis,
                                                          bodyTurnSpeed * Time.deltaTime);

            if (IsClimbing) { ClimbStep(); return; }

            // With a menu open the keys belong to the menu; the body still falls and still slides to a stop.
            Vector3 input = ScriptedMove.HasValue ? new Vector3(ScriptedMove.Value.x, 0f, ScriptedMove.Value.y)
                          : hands ? new Vector3(Input.GetAxisRaw("Horizontal"), 0f, Input.GetAxisRaw("Vertical"))
                                  : Vector3.zero;
            if (input.sqrMagnitude > 1f) input.Normalize();

            // Shift runs in every direction, not only forward: it is the old default speed, and this
            // character spends most of a fight strafing, so a forward-only run would rarely apply.
            bool sprinting = hands && !SprintLocked && !Winded && Stamina > 0f
                             && (ScriptedSprint || (!IsBot && Input.GetKey(KeyCode.LeftShift))) && input.sqrMagnitude > 0.01f;
            Breathe(sprinting);

            // shaped before the basis rotation, so the limits apply to the character's own axes
            Vector3 shaped = input;
            if (shaped.z < 0f) shaped.z *= backwardMultiplier;
            shaped.x *= strafeMultiplier;

            Vector3 wanted = basis * shaped * ((sprinting ? runSpeed : jogSpeed) * paceOverAnimation
                                               * SpeedMultiplier * CurrentSlow);
            Wish = wanted;

            // a throw ends when it comes down, not in the frame it leaves the ground
            if (tossed && IsGrounded && velocity.y <= 0f) tossed = false;

            if (tossed)
            {
                // thrown: the arc is the throw's, not the player's
            }
            else if (IsGrounded)
            {
                Vector3 flat = Steer(new Vector3(velocity.x, 0f, velocity.z), wanted);
                velocity.x = flat.x;
                velocity.z = flat.z;
                // Keep it pinned down so isGrounded stays honest -- and going down a slope or a stair, down as
                // fast as the ground falls away (up to the 50 degrees it can walk), or it runs off into the air.
                if (velocity.y < 0f) velocity.y = cc.isGrounded ? -2f : -Mathf.Max(2f, flat.magnitude * 1.2f);
            }
            else
            {
                // partial air control: you can adjust a jump, you cannot turn it into a new one
                Vector3 air = Vector3.MoveTowards(new Vector3(velocity.x, 0f, velocity.z), wanted,
                                                  airAcceleration * Time.deltaTime);
                velocity.x = air.x;
                velocity.z = air.z;
            }

            // Jumped at a ledge too high to land on: grab it and pull up. Only while pushing towards it,
            // and only from the top of the jump down -- on the way up a jump may still clear it by itself.
            if (!IsGrounded && !tossed && !JumpLocked && CurrentSlow > 0f && velocity.y < 2.5f
                && wanted.sqrMagnitude > 0.01f && TryClimb(wanted))
                return;

            // frozen solid (an ice III): no running and no jumping out of it either
            bool jumpReady = !JumpLocked && CurrentSlow > 0f
                             && Time.time - lastGroundedTime <= coyoteTime
                             && Time.time - lastJumpPressedTime <= jumpBuffer;
            if (jumpReady)
            {
                velocity.y = Mathf.Sqrt(2f * -gravity * jumpHeight);
                lastGroundedTime = -999f;
                lastJumpPressedTime = -999f;
            }

            // Moved by the middle of this frame's fall, not by its end: moved by the end, a jump came out lower
            // the longer the frame -- 1.29 m of the 1.35 at 60 a second, 1.16 at 20, too low for a 1.2 m block.
            float before = velocity.y;
            velocity.y += gravity * Time.deltaTime;
            Vector3 step = velocity + external;
            step.y = (before + velocity.y) * 0.5f + external.y;
            Vector3 stood = transform.position;
            CollisionFlags touched = cc.Move(step * Time.deltaTime);
            NoteHeld(step, transform.position - stood);
            if (walking && !jumpReady && !tossed) EaseStep(stood, transform.position - stood);
            // Head against something: the way up ends there. Left alone, the body hung under a ceiling until
            // gravity had used up the rest of the throw -- over half a second after a leap.
            if ((touched & CollisionFlags.Above) != 0)
            {
                if (velocity.y > 0f) velocity.y = 0f;
                if (external.y > 0f) external.y = 0f;
            }
            CheckSlam(touched);

            StayInside();

            // exponential bleed-off, framerate independent
            external *= Mathf.Exp(-externalDamping * Time.deltaTime);
            if (external.sqrMagnitude < 0.01f) external = Vector3.zero;
        }

        /// <summary>The part of the ground speed asked for that something in the way did not let through, m/s, evened out.</summary>
        Vector3 held;

        void NoteHeld(Vector3 asked, Vector3 moved)
        {
            if (Time.deltaTime <= 0f) return;
            Vector3 lost = asked - moved / Time.deltaTime;
            lost.y = 0f;
            held = Vector3.Lerp(held, lost, 1f - Mathf.Exp(-18f * Time.deltaTime));
            if (held.sqrMagnitude < 0.0025f) held = Vector3.zero;
        }

        /// <summary>Was on its feet last frame -- walked off whatever it stood on, as opposed to jumped or thrown.</summary>
        bool walking;

        /// <summary>
        /// The floor within a step's height under a body that has just walked off it: the next stair, or the rest
        /// of a ramp falling away faster than the feet were pushed down. Without this, running down any slope
        /// was a string of little falls: in the air 66 % of the way down 20 degrees and 91 % down 30, and in
        /// the air there is no turning and no stopping (measured, 23 Dec).
        /// </summary>
        bool FloorNear()
        {
            float r = cc.radius * 0.9f;
            foreach (RaycastHit h in Physics.SphereCastAll(transform.position + Vector3.up * (r + 0.1f), r, Vector3.down,
                                                           0.1f + cc.stepOffset + cc.skinWidth, ~0, QueryTriggerInteraction.Ignore))
                if (h.distance > 0f && h.normal.y > 0.6f && Solid(h.collider)) return true;
            return false;
        }

        /// <summary>
        /// One frame of ground movement towards <paramref name="wanted"/>, split along the way the body
        /// is already going and across it. Along it, slowing down (or turning back) brakes and speeding
        /// up accelerates; across it, the new direction builds up at the acceleration. So a change of
        /// direction is an arc that reads before it happens, and a reversal is a stop and a start rather
        /// than a snap -- something to lead a shot against.
        /// </summary>
        Vector3 Steer(Vector3 flat, Vector3 wanted)
        {
            float accel = groundAcceleration * paceOverAnimation * CurrentGrip * Time.deltaTime;
            float brake = groundDeceleration * paceOverAnimation * CurrentGrip * Time.deltaTime;
            if (flat.sqrMagnitude < 0.0004f)
                return Vector3.MoveTowards(flat, wanted, accel);

            Vector3 dir = flat.normalized;
            float along = Vector3.Dot(flat, dir), wantAlong = Vector3.Dot(wanted, dir);
            Vector3 across = flat - dir * along, wantAcross = wanted - dir * wantAlong;

            along = Mathf.MoveTowards(along, wantAlong, wantAlong > along ? accel : brake);
            across = Vector3.MoveTowards(across, wantAcross, wantAcross.sqrMagnitude > across.sqrMagnitude ? accel : brake);
            return dir * along + across;
        }

        /// <summary>Sprinting drains the bar; anything else refills it after a short pause.</summary>
        void Breathe(bool sprinting)
        {
            if (sprinting)
            {
                lastSprintTime = Time.time;
                Stamina = Mathf.Max(0f, Stamina - Time.deltaTime / sprintSeconds);
                if (Stamina <= 0f) Winded = true;
                return;
            }
            if (Time.time - lastSprintTime < refillDelay) return;
            Stamina = Mathf.Min(1f, Stamina + Time.deltaTime / staminaRefill);
            if (Winded && Stamina >= sprintAgainAt) Winded = false;
        }

        // ---------------------------------------------------------------- climbing

        /// <summary>
        /// Looks for a ledge in the direction of <paramref name="wish"/>: a wall right in front, a flat top
        /// within reach of the hands, room to stand up there and room to rise to it. Starts the pull-up
        /// when all four are there.
        /// </summary>
        bool TryClimb(Vector3 wish)
        {
            Vector3 dir = new Vector3(wish.x, 0f, wish.z).normalized;
            Vector3 feet = transform.position;
            float r = cc.radius;

            RaycastHit wall = default;
            bool found = false;
            foreach (float h in new[] { 0.5f, 1.1f })
            {
                if (!Cast(feet + Vector3.up * h, dir, r + 0.4f, out wall)) continue;
                if (Mathf.Abs(wall.normal.y) > 0.3f) continue;
                found = true;
                break;
            }
            if (!found) return false;

            Vector3 into = new Vector3(-wall.normal.x, 0f, -wall.normal.z).normalized;
            if (Vector3.Dot(into, dir) < 0.5f) return false;       // brushing along a wall is not climbing it

            Vector3 probe = wall.point + into * 0.3f;
            probe.y = feet.y + climbReach + 0.3f;
            RaycastHit top;
            if (!Cast(probe, Vector3.down, climbReach + 0.3f, out top) || top.normal.y < 0.7f) return false;
            float rise = top.point.y - feet.y;
            if (rise < 0.15f || rise > climbReach) return false;

            Vector3 up = new Vector3(feet.x, top.point.y + 0.05f, feet.z);
            Vector3 land = new Vector3(wall.point.x, top.point.y + 0.05f, wall.point.z) + into * (r + 0.15f);
            if (Blocked(up) || Blocked(land)) return false;
            if (World.MapEdge.Beyond(land, 0f)) return false;      // the top of an outer wall leads nowhere

            RaycastHit floor;
            ClimbFloor = Cast(feet + Vector3.up * 0.1f, Vector3.down, 4f, out floor) ? floor.point.y : feet.y - 1f;
            ClimbEdge = new Vector3(wall.point.x, top.point.y, wall.point.z);
            ClimbInto = into;
            IsClimbing = true;
            climbStarted = Time.time;
            climbFrom = feet;
            climbUp = up;
            climbTo = land;
            held = Vector3.zero;
            velocity = Vector3.zero;
            external = Vector3.zero;
            return true;
        }

        /// <summary>Over an outer wall there is nothing: held at its inner face, however high the leap (World.MapEdge).</summary>
        void StayInside()
        {
            Vector3 held = transform.position;
            if (!World.MapEdge.Hold(ref held, cc.radius)) return;
            Vector3 back = held - transform.position;
            cc.Move(back);
            if (back.x * velocity.x < 0f) velocity.x = 0f;
            if (back.z * velocity.z < 0f) velocity.z = 0f;
        }

        /// <summary>Straight up the face first, then over the edge -- the capsule never cuts the corner.</summary>
        void ClimbStep()
        {
            float k = Mathf.Clamp01((Time.time - climbStarted) / climbSeconds);
            Vector3 target = k < 0.6f
                ? Vector3.Lerp(climbFrom, climbUp, Mathf.SmoothStep(0f, 1f, k / 0.6f))
                : Vector3.Lerp(climbUp, climbTo, Mathf.SmoothStep(0f, 1f, (k - 0.6f) / 0.4f));
            cc.Move(target - transform.position);
            if (k < 1f) return;
            IsClimbing = false;
            velocity = new Vector3(0f, -2f, 0f);
            cc.Move(Vector3.down * 0.1f);       // feet onto the top now, so the animator sees a landing, not a fall
            IsGrounded = cc.isGrounded;
            lastGroundedTime = Time.time;
        }

        /// <summary>Knocked off the ledge: let go where you are and fall.</summary>
        public void CancelClimb()
        {
            if (!IsClimbing) return;
            IsClimbing = false;
            velocity = Vector3.zero;
            lastGroundedTime = -999f;
        }

        /// <summary>Level geometry only: not yourself, not other people, not a barrier, not a dummy.</summary>
        bool Solid(Collider c)
        {
            return c != null && !c.isTrigger && !c.transform.IsChildOf(transform)
                   && c.GetComponentInParent<PlayerMotor>() == null
                   && c.GetComponentInParent<Gestures.CastShield>() == null
                   && c.GetComponentInParent<Combat.TrainingDummy>() == null;
        }

        bool Cast(Vector3 from, Vector3 dir, float distance, out RaycastHit nearest)
        {
            nearest = default;
            bool any = false;
            foreach (RaycastHit h in Physics.RaycastAll(from, dir, distance, ~0, QueryTriggerInteraction.Ignore))
            {
                if (!Solid(h.collider) || (any && h.distance >= nearest.distance)) continue;
                nearest = h;
                any = true;
            }
            return any;
        }

        /// <summary>Whether a standing body with its feet at <paramref name="feet"/> would be inside something.</summary>
        bool Blocked(Vector3 feet)
        {
            float r = cc.radius;
            foreach (Collider c in Physics.OverlapCapsule(feet + Vector3.up * (r + 0.05f), feet + Vector3.up * (cc.height - r),
                                                          r * 0.95f, ~0, QueryTriggerInteraction.Ignore))
                if (Solid(c)) return true;
            return false;
        }
    }
}
