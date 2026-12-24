using System.Collections.Generic;
using UnityEngine;

namespace MageCast.Gestures
{
    /// <summary>
    /// How well the shape was drawn. Precision is the payoff curve of the whole game: a hopeless
    /// stroke costs you the cast entirely, a perfect one crits.
    /// </summary>
    public enum CastQuality { Fizzle, Misfire, Weak, Clean, Perfect }

    public enum SpellKind
    {
        Projectile,   // flies straight until it hits something
        Ballistic,    // arcs under its own gravity and leaves an area where it lands
        Barrier       // placed rather than aimed
    }

    /// <summary>What a spell leaves on the floor when it lands there instead of in somebody.</summary>
    public enum GroundEffect
    {
        None,
        Burn,      // damage per second to anyone standing in it
        Ice,       // takes your grip away: you slide, and changing direction takes most of a second
        Updraft,   // throws whoever walks in upwards, once

        // Appended, never inserted: Unity stores these as numbers in every serialized spell, and a new
        // value slipped in ahead of Updraft turned every air spell into water.
        Water,     // fire and ice together: harmless to walk in, but it carries lightning like ice does
        Shock,     // lightning's: stings, and nobody standing in it can draw -- the glyph falls apart
        Rubble,    // earth's: broken ground, slow going -- you walk at a share of your speed
        Mud,       // earth into water: slower still
        Magma      // earth into fire: burns harder and longer than the fire did
    }

    [System.Serializable]
    public class Spell
    {
        public string gesture;

        /// <summary>What the HUD calls it. ASCII on purpose -- Unity's built-in OnGUI font renders
        /// Czech diacritics as empty boxes, so "OHEN" would look like a bug rather than a word.</summary>
        public string displayName = "SPELL";

        public SpellKind kind = SpellKind.Projectile;
        public Color colour = Color.white;

        /// <summary>
        /// Damage before the precision multiplier. Placeholder values -- how often a spell lands at all
        /// is still being measured, and until that settles these numbers cannot be balanced against
        /// anything. They exist so a hit is visible, not because they are right.
        /// </summary>
        public float damage = 20f;

        [Header("Projectile / Ballistic")]
        public float speed = 20f;
        /// <summary>Flight speed at tier I; 0 = the same as <see cref="speed"/>.</summary>
        public float speedTierI = 0f;
        public float radius = 0.3f;
        public float lifetime = 4f;
        public float gravity = 0f;          // Ballistic only; per-spell, not the world's
        public float areaRadius = 0f;       // Ballistic only; the area it leaves
        public float areaLifetime = 0f;
        public float knockback = 0f;        // metres per second shoved into whatever it hits

        [Header("Surfaces -- what it does when it misses a person")]
        // One gesture, several effects, decided by what the spell actually lands on. The point is that
        // there is nothing new to learn: fire burns what it touches, ice slows, lightning grounds out,
        // air lifts. Deliberately not every spell does something on every surface -- twelve effects
        // would be a soup, and a spell with nothing to do on a miss is paying for being hard to miss.

        /// <summary>Walls it bounces off before it stops. Each bounce keeps this share of the damage,
        /// so a direct shot always stays better than a clever one.</summary>
        public int wallBounces = 0;
        public float bounceDamageKeep = 0.8f;

        /// <summary>Anyone within this radius of a wall impact is blown away from the wall. 0 = off.</summary>
        public float wallBurstRadius = 0f;

        public GroundEffect groundEffect = GroundEffect.None;
        public float zoneRadius = 0f;
        public float zoneLifetime = 0f;

        /// <summary>Burn: damage per second. Slow: speed multiplier, 0.5 = half. Updraft: launch speed.</summary>
        public float zoneStrength = 0f;

        [Header("On a direct hit")]
        public float hitSlow = 1f;              // speed multiplier; 1 = none
        public float hitSlowDuration = 0f;

        /// <summary>Knocks a glyph out of the target's hand if they are drawing one.</summary>
        public bool interruptsDrawing = false;

        [Header("Combinations")]
        /// <summary>Lightning into ice: damage to everyone touching the patch, before the power multiplier. 0 = none.</summary>
        public float chargeDamage = 0f;

        [Header("Against a barrier")]
        /// <summary>A hit takes damage x this off a barrier -- fire is hard on barriers, lightning is not.</summary>
        public float barrierWear = 1f;

        /// <summary>...and never less than this, so a spell without damage still counts for something.</summary>
        public float barrierWearFlat = 0f;

        [Header("Barrier")]
        public float barrierWidth = 2.8f;
        public float barrierHeight = 2.2f;
        public float barrierDistance = 2.4f;
    }

    /// <summary>
    /// The core mechanic, all on the left mouse button.
    ///
    /// 1. DRAW -- hold LMB. The camera freezes and the mouse draws instead of looking. WASD still
    ///    works at reduced speed with sprint and jump locked; that is what makes a long gesture a real
    ///    risk rather than a free action. RMB throws the glyph away mid-draw.
    /// 2. HOLD -- let go and the spell is in your hand, for as long as you like. The camera comes back.
    /// 3. SEND OR DROP -- click LMB and it flies where you aim (on the press). Click RMB instead and the
    ///    spell is dropped and your hand is empty again. (Until 14 Oct a long hold of LMB dropped it,
    ///    which made every send wait for the button to come back up.)
    ///
    /// The split exists because the old design -- lock the direction at the moment you START drawing --
    /// made moving targets unhittable. A target running at 6 m/s moves about 8 m during a one-second
    /// draw plus flight, which at 10 m range is roughly 40 degrees of lead, chosen before you began.
    /// Worse, it was self-defeating: the forming glyph is supposed to warn the opponent, and a warned
    /// opponent changes direction, so the better the telegraph the more certainly the prediction was
    /// wrong. Aiming after the draw leaves the vulnerable window intact and cuts the lead to flight
    /// time alone.
    ///
    /// A held spell has no time limit (it used to lapse after 0.9 s). Holding one keeps sprint locked,
    /// so walking around loaded costs something: you can have a spell ready or be fast, not both.
    ///
    /// Networked through PlayerNet: the forming glyph is streamed to everyone else as it is drawn, and a
    /// finished cast goes out as a CastData that every machine turns into the same spell. Only the
    /// server's copy of a spell hits anybody. Offline -- no PlayerNet, or not spawned -- it all happens
    /// here exactly as it always did.
    /// </summary>
    [RequireComponent(typeof(PlayerMotor))]
    public class GestureCaster : MonoBehaviour
    {
        [Header("Input")]
        [SerializeField] int castButton = 0;                 // LMB: draw, then send
        [SerializeField] int cancelButton = 1;               // RMB: throw away a glyph mid-draw, or drop the spell in hand
        [SerializeField] float drawSensitivity = 14f;        // pixels per unit of mouse delta -- NOT aim sensitivity
        [SerializeField] float minPointSpacing = 4f;         // pixels; stops a stationary mouse flooding the stroke
        [SerializeField] float minStrokeLength = 60f;        // pixels; below this it was a twitch, not a gesture

        [Header("While drawing")]
        [SerializeField, Range(0.1f, 1f)] float castMoveSpeed = 0.6f;

        [Header("Recognition")]
        // Runes by their lines and angles (RuneSegments) rather than as a $P point cloud. F7 in
        // training switches between the two, so they can be compared on the same hand.
        [SerializeField] bool segmentRecognition = true;
        [SerializeField] float minMargin = 0.001f;
        [SerializeField] float tiltTolerance = 25f;

        [Header("Quality tiers (excess, in units of the shape's own spread)")]
        // Dimensionless: 1.0 means "as sloppy as the calibration stroke" for EVERY shape, so these four
        // numbers cannot silently favour whichever shape they were tuned on. With the current two
        // shapes that works out to almost the same raw distances as before -- see GestureTemplate.Spread
        // for why the mechanism is kept anyway.
        //
        // Loosened when the vocabulary became runes. Spread is calibrated so that a stroke drawn with
        // 0.10 of hand shake scores an excess of about 1.0 -- so the old misfire gate at 1.15 meant
        // literally "shake more than a tenth and you fire blind", which for a rune drawn with a mouse
        // during a fight is not a skill test, it is a tax.
        //
        // What makes moving them safe is measured separately: every shape in the set sits at least 2.1
        // excess units away from its nearest rival, so a stroke can be badly drawn and still be
        // unmistakably the rune it was meant to be. The margin test in Grade is what stops a scribble
        // casting, not this gate -- and that has not been touched.
        [SerializeField] float perfectDistance = 0.45f;     // roughly a steady hand
        [SerializeField] float cleanDistance = 1.00f;
        [SerializeField] float weakDistance = 2.20f;        // still casts, just badly
        [SerializeField] float misfireDistance = 3.20f;     // past this it is not the shape at all

        // What the gesture decides: which spell it is, and which tier. Nothing else (David, 23 Dec 2026). Until
        // then the size it was drawn at scaled the spell 0.7-1.4x, and how neat it was within its tier moved
        // the damage 0.8-1.2x and the shove 0.7-1.3x. Now a tier is a tier: SpellTiers.Power and Push.
        [Header("Precision axes -> tier (the $P recogniser, F7)")]
        [SerializeField, Range(0f, 1f)] float damageFromSteadiness = 0.5f;

        [Header("Spells -- circle")]
        // The only closed shape, and the only defensive one. Easy to remember for that reason alone.
        [SerializeField] Spell barrier = new Spell {
            gesture = GestureTemplates.Uruz, displayName = "BARRIER", kind = SpellKind.Barrier,
            colour = new Color(1f, 0.85f, 0.4f), lifetime = 6f, damage = 0f };

        [Header("Spells -- the four runes")]
        // Every area effect below obeys one rule: standing in it for its whole life costs LESS than a
        // direct hit. Fire's patch does 3/s for 5 s = 15 against a direct 16, at every quality. Aiming
        // at the person has to pay better than aiming next to them, or nobody would aim.
        //
        // Damage cut on 5 Oct (fire 22 -> 16, ice 30 -> 22) for 100 health: four or five hits a kill
        // with fire II or ice, time enough for combinations to happen. speedTierI is the sloppy cast's
        // one advantage: it leaves nothing behind, but it flies faster.
        //
        // Patches last 5-6 s and each player may have two down; the third takes the oldest away.

        // Kenaz. Bounces once off a wall -- the answer to "how do I hit someone behind cover", round a
        // corner rather than over it. On the floor it leaves a burning patch.
        [SerializeField] Spell fire = new Spell {
            gesture = GestureTemplates.Kenaz, displayName = "FIRE", kind = SpellKind.Projectile,
            colour = new Color(1f, 0.45f, 0.15f), speed = 26f, speedTierI = 34f, radius = 0.38f, lifetime = 4f,
            damage = 16f,
            wallBounces = 1, bounceDamageKeep = 0.8f,
            barrierWear = 1.5f,
            groundEffect = GroundEffect.Burn, zoneRadius = 2.5f, zoneLifetime = 5f, zoneStrength = 3f };

        // Laguz. Slower and fatter than fire, so it hits harder but is far easier to sidestep at range.
        // Its patch is slippery rather than slow: you keep your speed and lose your grip -- 12% of the
        // usual -- so whoever is on it slides on in whatever direction they were going and cannot
        // sidestep. In a game about dodging, that is control. It is also what lightning is waiting for.
        [SerializeField] Spell ice = new Spell {
            gesture = GestureTemplates.Laguz, displayName = "ICE", kind = SpellKind.Projectile,
            colour = new Color(0.55f, 0.85f, 1f), speed = 17f, speedTierI = 24f, radius = 0.55f, lifetime = 4f,
            damage = 22f,
            hitSlow = 0.5f, hitSlowDuration = 1.2f,
            barrierWear = 1f,
            groundEffect = GroundEffect.Ice, zoneRadius = 3f, zoneLifetime = 6f, zoneStrength = 0.12f };

        // Sowulo. Nearly hitscan at arena ranges: 44 m/s crosses a 12 m fight in a quarter second, which
        // is inside human reaction time. On bare floor or a wall it grounds out and does nothing -- being
        // almost impossible to dodge is its strength, and the price is that it has to hit a person.
        //
        // Except on ice. Into an ice patch, or into somebody standing on one, it charges the whole patch
        // and hits everyone touching it for 40 x power -- 52 for a clean cast. The strongest combination
        // in the game, because it costs two casts and the target had seconds to step off the ice.
        [SerializeField] Spell lightning = new Spell {
            gesture = GestureTemplates.Sowulo, displayName = "LIGHTNING", kind = SpellKind.Projectile,
            colour = new Color(0.75f, 0.7f, 1f), speed = 44f, speedTierI = 52f, radius = 0.18f, lifetime = 2.5f,
            damage = 12f,
            chargeDamage = 40f,
            barrierWear = 0.5f };

        // Ehwaz. The answer to a dug-in opponent. Into a wall it bursts and blows whoever is leaning on
        // it out into the open; on the floor it leaves an updraft that throws the next person up about
        // 2 m -- onto a predictable arc, which is where a lightning bolt finds them.
        //
        // It does NO damage, ever. If it did, it would be the spell for everything and get spammed; as it
        // is, it never wins a fight on its own and is in every good moment of one -- it is how you
        // deliver somebody into your fire. It still knocks a glyph out of the hand of anyone drawing.
        [SerializeField] Spell air = new Spell {
            gesture = GestureTemplates.Ehwaz, displayName = "AIR", kind = SpellKind.Projectile,
            colour = new Color(0.8f, 0.95f, 0.9f), speed = 30f, speedTierI = 38f, radius = 0.7f, lifetime = 3f,
            knockback = 12f, damage = 0f,
            interruptsDrawing = true,
            wallBurstRadius = 3f,
            barrierWear = 0f, barrierWearFlat = 3f,
            // 9.4 m/s against the -22 gravity the motor uses peaks at 2.0 m
            groundEffect = GroundEffect.Updraft, zoneRadius = 2f, zoneLifetime = 5f, zoneStrength = 9.4f };

        // Thurisaz. Up and over: a boulder thrown in a high arc (SpellTiers.LobRise above the line to
        // where you aim) that comes down where the crosshair is, cover or not -- the answer to somebody
        // dug in behind a wall, which nothing else had. Slow to arrive (about a second at 10 m) and
        // everybody sees where it will fall: a ring on the floor from the moment it is thrown. It lands
        // with a blast round it (SpellTiers.Quake*); from tier II a ring of stone spikes comes up round it
        // (Rubble, StoneFence: nobody walks through, low shots stop), at III the blast knocks the people in
        // it off their feet. Into fire it makes magma, into water mud, into ice it breaks the ice up.
        [SerializeField] Spell earth = new Spell {
            gesture = GestureTemplates.Thurisaz, displayName = "EARTH", kind = SpellKind.Projectile,
            colour = new Color(0.78f, 0.56f, 0.32f), speed = 16f, radius = 0.45f, lifetime = 5f,
            gravity = -SpellTiers.LobGravity,
            damage = 20f,
            barrierWear = 1.3f,
            groundEffect = GroundEffect.Rubble, zoneRadius = SpellTiers.QuakeRadius, zoneLifetime = 6f, zoneStrength = 0f };

        [Header("Misfire (retired)")]
        // Kept only as the fallback for an unknown spell id on the wire. A botched gesture used to fire
        // this off in a random direction; it now simply fizzles -- see EndDraw.
        [SerializeField] Spell misfire = new Spell {
            gesture = "misfire", displayName = "MISFIRE", colour = new Color(0.55f, 0.55f, 0.6f),
            speed = 11f, radius = 0.3f, lifetime = 2.5f, damage = 5f };

        [Header("Calibration")]
        [SerializeField] bool logCasts = true;

        ThirdPersonCamera cam;
        PlayerMotor motor;
        GestureTrail trail;
        Crosshair crosshair;
        PlayerAnimation anim;      // optional: the game ran on a capsule long before there was a model
        PlayerNet net;             // optional: null or unspawned means offline

        readonly List<Vector2> stroke = new List<Vector2>();
        Vector2 cursor;
        float strokeLength;

        bool drawing;
        float castStartedAt;
        bool movedWhileCasting;
        string practiceTarget = "?";

        // held between the draw and the send
        bool holding;
        Spell heldSpell;
        CastQuality heldQuality;

        /// <summary>The last stroke's lines, errors and precision, for the diagnostics line.</summary>
        string lastSegments = "";

        /// <summary>When a held tier III falls to tier II. See SpellTiers.TopTierHold.</summary>
        float heldTopTierUntil;

        string lastResult = "";
        float lastResultTime = -99f;

        string headline = "";
        Color headlineColour = Color.white;
        float headlineUntil = -99f;

        void Awake()
        {
            motor = GetComponent<PlayerMotor>();
            cam = FindObjectOfType<ThirdPersonCamera>();
            crosshair = FindObjectOfType<Crosshair>();
            anim = GetComponent<PlayerAnimation>();
            net = GetComponent<PlayerNet>();
        }

        // In Start rather than Awake: somebody else's copy of a player is switched off as it spawns,
        // before Start ever runs, and must not put a full-screen drawing canvas on this machine.
        void Start()
        {
            if (!IsBot) trail = GestureTrail.Create(null);
        }

        void OnDestroy()
        {
            if (trail != null) Destroy(trail.canvas.gameObject);
        }

        bool Networked { get { return net != null && net.IsSpawned; } }

        void Update()
        {
            if (IsBot) { BotTick(); return; }
            LookForRune();

            // A menu or death takes the hands off the glyph -- carrying on would draw with a mouse that
            // is busy clicking buttons.
            if (GameInput.Blocked)
            {
                if (drawing) Interrupt();
                return;
            }

            // Hands on a ledge: nothing drawn and nothing sent until you are up. A spell in hand stays.
            if (motor != null && motor.IsClimbing)
            {
                if (drawing) Interrupt();
                return;
            }

            ReadPracticeTarget();

            // A spell in hand: LMB sends it, the moment it goes down; RMB drops it.
            if (holding)
            {
                if (heldQuality == CastQuality.Perfect && Time.time >= heldTopTierUntil) FallToTierTwo();
                if (Input.GetMouseButtonDown(cancelButton)) { Drop(); return; }
                // clicked a moment early: it goes as the cooldown ends
                if (sendQueued && CooldownLeft(heldSpell) <= 0f) { Send(); return; }
                if (Input.GetMouseButtonDown(castButton)) Send();
                return;
            }

            // Changed your mind mid-glyph: the other button throws it away. Nothing is cast and nothing
            // is spent; LMB has to be pressed again to start over.
            if (drawing && Input.GetMouseButtonDown(cancelButton))
            {
                CancelDraw();
                return;
            }

            if (!drawing && Input.GetMouseButtonDown(castButton) && Time.time >= fizzleUntil) BeginDraw(HangingRune.Pointed);
            else if (drawing && Input.GetMouseButton(castButton)) ContinueDraw();
            else if (drawing && !Input.GetMouseButton(castButton)) EndDraw();
        }

        // On the function row: a calibration aid must never sit on top of something you press mid-fight.
        void ReadPracticeTarget()
        {
            if (Input.GetKeyDown(KeyCode.F1)) practiceTarget = GestureTemplates.Uruz;
            if (Input.GetKeyDown(KeyCode.F7) && !drawing)
            {
                segmentRecognition = !segmentRecognition;
                Headline("RECOGNIZER: " + (segmentRecognition ? "LINES + ANGLES" : "$P SHAPE"), Color.white, 1.5f);
            }
            RuneSegments.Enabled = segmentRecognition;
            if (Input.GetKeyDown(KeyCode.F2)) practiceTarget = GestureTemplates.Kenaz;
            if (Input.GetKeyDown(KeyCode.F3)) practiceTarget = GestureTemplates.Laguz;
            if (Input.GetKeyDown(KeyCode.F4)) practiceTarget = GestureTemplates.Sowulo;
            if (Input.GetKeyDown(KeyCode.F5)) practiceTarget = GestureTemplates.Ehwaz;
            if (Input.GetKeyDown(KeyCode.F8)) practiceTarget = GestureTemplates.Thurisaz;
        }

        // ---------------------------------------------------------------- drawing

        /// <summary><paramref name="found"/>: a rune hanging in the air to go on with, or null for a new one.</summary>
        void BeginDraw(HangingRune found = null)
        {
            if (cam == null) return;
            if (found != null && !TakeUp(found)) found = null;

            drawing = true;
            stroke.Clear();
            strokeLength = 0f;
            previewId = null;
            BeginSteady();

            cam.LookEnabled = false;
            motor.SpeedMultiplier = castMoveSpeed;
            motor.SprintLocked = true;
            motor.JumpLocked = true;

            castStartedAt = Time.time;
            movedWhileCasting = false;

            if (anim != null) anim.SetDrawing(true);

            cursor = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            // the pen starts in the middle of the screen, at the loose end of whatever was there
            if (found != null) Seed(found, cursor, SeedPixels);
            else stroke.Add(cursor);
            trail.Begin(steadyDraw ? SteadyHands.Gold : (Color?)null);
            foreach (Vector2 p in stroke) trail.Push(p);

            if (Networked)
            {
                net.OwnerStrokeBegin();
                foreach (Vector2 p in stroke) net.OwnerStrokePoint(Shared(p));
            }
        }

        /// <summary>
        /// A stroke point as others see it: from the screen centre, in screen heights. The cursor
        /// always starts in the centre, so this is the same glyph on any screen.
        /// </summary>
        static Vector2 Shared(Vector2 screenPoint)
        {
            float h = Mathf.Max(1f, Screen.height);
            return new Vector2((screenPoint.x - Screen.width * 0.5f) / h, (screenPoint.y - Screen.height * 0.5f) / h);
        }

        void ContinueDraw()
        {
            // drawing while running is the realistic case, and the one the thresholds have to survive
            if (Mathf.Abs(Input.GetAxisRaw("Horizontal")) > 0.1f || Mathf.Abs(Input.GetAxisRaw("Vertical")) > 0.1f)
                movedWhileCasting = true;

            // The hardware cursor is locked for mouselook, so there is no mouse position to read -- the
            // drawing cursor is integrated from raw deltas instead. That also gives drawing its own
            // sensitivity, which a value tuned for flicking the camera would ruin.
            Vector2 delta = new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y")) * drawSensitivity;
            // The rune is read as the hand drew it, past the edge of the screen too; only its line stops there.
            // Stopping the cursor itself squashed a big rune against the edge and took its tier (23 Dec 2026).
            cursor += delta;

            if (stroke.Count == 0 || Vector2.Distance(stroke[stroke.Count - 1], cursor) >= minPointSpacing)
            {
                if (stroke.Count > 0) strokeLength += Vector2.Distance(stroke[stroke.Count - 1], cursor);
                stroke.Add(cursor);
                Vector2 seen = new Vector2(Mathf.Clamp(cursor.x, 8f, Screen.width - 8f), Mathf.Clamp(cursor.y, 8f, Screen.height - 8f));
                trail.Push(seen);
                if (Networked) net.OwnerStrokePoint(Shared(seen));
                UpdatePreview();
            }
        }

        void UpdatePreview()
        {
            previewId = null;
            if (stroke.Count < 8 || !Real) { trail.SetPreview(null); return; }

            if (segmentRecognition)
            {
                RuneSegments.Match m = RuneSegments.Recognise(stroke);
                previewId = m.Name;
                // red: finished now, this rune would make nothing (its element's cooldown or a lock)
                trail.SetPreview(m.Name == null ? (Color?)null
                                 : WouldFail(SpellFor(m.Name)) ? CoolingColour
                                 : PreviewColour(m.Name, PrecisionTier(m.Precision)));
                return;
            }

            RecognitionResult r = Recognise();
            CastQuality q = Grade(r);
            string id = ResolveGestureId(r);
            previewId = q == CastQuality.Fizzle ? null : id;

            trail.SetPreview(q == CastQuality.Fizzle || id == null
                             ? (Color?)null
                             : PreviewColour(id, q));
        }

        void EndDraw()
        {
            drawing = false;
            if (cam != null) cam.LookEnabled = true;
            motor.SpeedMultiplier = 1f;
            motor.JumpLocked = false;
            trail.Clear();
            if (anim != null) anim.SetDrawing(false);

            bool flick = !Real;
            EndSteady(!flick);

            if (flick)
            {
                motor.SprintLocked = false;
                Headline("CANCELLED", FailColour, 1f);    // a flick is a cancel, not a failed cast
                Announce("too short - cancelled");
                if (Networked) net.OwnerStrokeEnd(StrokeOutcome.Cancelled, 0);
                if (taken) PutBack();                     // nothing was added to it: it hangs where it hung
                return;
            }

            RecognitionResult r;
            CastQuality quality;
            StrokeMetrics metrics;
            float precision;
            string id;

            if (segmentRecognition)
            {
                // Lines and angles: the rune is whichever one the lines follow, and how closely they
                // follow it is the precision. See RuneSegments.
                RuneSegments.Match m = RuneSegments.Recognise(stroke);
                id = m.Name;
                metrics = StrokeMetrics.Compute(stroke, TemplateFor(id));
                precision = m.Precision;
                quality = id == null ? CastQuality.Fizzle : PrecisionTier(precision);
                // in the log's terms: "excess" is the mean angle error, "margin" the gap to the next rune
                r = new RecognitionResult { Name = id, Excess = m.MeanError, Distance = m.MeanError,
                                            Runner = m.RunnerUp != null ? m.RunnerUpError : 999f, Accepted = id != null };
                LogCast(r, quality, metrics);
                lastSegments = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "{0} lines, angle err {1:F0} (worst {2:F0}), straight {3:F2}, lengths {4:F2}, precision {5:F2}{6}",
                    m.Lines, m.MeanError > 900f ? 0f : m.MeanError, m.WorstError > 900f ? 0f : m.WorstError,
                    m.Straightness, m.LengthError, m.Precision,
                    m.RunnerUp != null ? "   next: " + m.RunnerUp + " " + m.RunnerUpError.ToString("F0") : "");
            }
            else
            {
                r = Recognise();
                quality = Grade(r);
                metrics = StrokeMetrics.Compute(stroke, TemplateFor(r.Name));
                precision = Precision(metrics);
                id = ResolveGestureId(r);

                // A line drawn on the diagonal is not "probably up". It is a stroke whose author did not
                // commit, and guessing would occasionally cast fire when they wanted air.
                if (id == null && quality != CastQuality.Fizzle) quality = CastQuality.Misfire;

                if (quality != CastQuality.Fizzle && quality != CastQuality.Misfire)
                    quality = PrecisionTier(precision);

                // logged as graded, so the calibration still sees which strokes were nearly something
                LogCast(r, quality, metrics);
                lastSegments = "";
            }

            // No more misfire. A stroke that is not clearly one of the shapes simply does not cast: the
            // tiers of the ones that do are the whole of the reward, and a wild shot flying off in a
            // random direction was noise on top of it.
            if (quality == CastQuality.Misfire) quality = CastQuality.Fizzle;

            if (quality == CastQuality.Fizzle)
            {
                // a moment before the next rune can start: scribbling fast and hoping stops paying
                fizzleUntil = Time.time + FizzleRecovery;
                motor.SprintLocked = false;
                Headline("FIZZLE", FailColour);
                WorldPopups.Word(transform, "FIZZLE", FailColour);
                if (Networked) net.OwnerStrokeEnd(StrokeOutcome.Fizzle, 0);
                Announce(segmentRecognition
                         ? "nothing cast - " + lastSegments
                         : string.Format(System.Globalization.CultureInfo.InvariantCulture,
                                         "nothing cast (best {0}, excess {1:F2})", r.Name ?? "-", r.Excess));
                ForgetTaken();
                return;
            }

            Spell cast = SpellFor(id);
            if (NotReady(cast)) { ForgetTaken(); return; }

            heldSpell = cast;
            heldQuality = quality;
            holding = true;
            FromTaken();
            motor.SprintLocked = true;    // loaded or fast, not both -- see the class comment
            motor.SpeedMultiplier = HoldSpeed;

            if (crosshair != null) crosshair.SetTint(heldSpell.colour);
            int tier = SpellTiers.Of(quality);
            heldTopTierUntil = Time.time + SpellTiers.TopTierHold;
            AnnounceCreated(IndexOf(heldSpell), tier);
            if (Networked) net.OwnerStrokeEnd(StrokeOutcome.Held, IndexOf(heldSpell), (byte)tier);

            if (segmentRecognition)
                Announce(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                                       "{0}  {1}   dmg {2:F0}   {3}", quality, id,
                                       heldSpell.damage * SpellTiers.Power[tier], lastSegments));
            else Announce(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                                   "{0}  {1}   excess {2:F2}   power {3:F2}   dmg {4:F0}{5}   " +
                                   "steady {6:F2} def {7:F2}{8}",
                                   quality, id, r.Excess,
                                   SpellTiers.Power[tier],
                                   heldSpell.damage * SpellTiers.Power[tier],
                                   quality == CastQuality.Perfect ? "  CRIT" : "",
                                   metrics.Steadiness, metrics.Definition,
                                   metrics.Weakest == "-" ? "" : "   weakest: " + metrics.Weakest));
        }

        /// <summary>
        /// A rune finished for an element that is still on its own cooldown, or locked: nothing is made.
        /// The time spent drawing it is the price of not watching the bar. The global cooldown does not
        /// count -- the next rune is meant to be drawn during it -- and a rune finished within the queue
        /// window of the end still makes its spell, which then goes as soon as it can.
        /// </summary>
        bool NotReady(Spell spell)
        {
            float wait = BlockLeft(spell);
            if (wait <= SpellTiers.QueueWindow) return false;

            bool locked = LockLeft(spell) >= wait;
            string why = locked ? "LOCKED" : "NOT READY";
            motor.SprintLocked = false;
            motor.SpeedMultiplier = 1f;
            Headline(spell.displayName + "  " + why + "  " + wait.ToString("0.0") + " s", FailColour, 1.3f);
            if (!IsBot) WorldPopups.Word(transform, why, FailColour);    // a bot's is shown by the network
            // tier 1 on a fizzle: it was drawn well enough, its element was not ready (or locked: 2)
            if (Networked) net.OwnerStrokeEnd(StrokeOutcome.Fizzle, IndexOf(spell), (byte)(locked ? 2 : 1));
            Announce(spell.displayName + " drawn " + wait.ToString("0.0") + " s too soon - nothing made");
            return true;
        }

        /// <summary>
        /// Seconds the element is held back by its own cooldown or a lock -- what stops a rune of it from
        /// being made at all. The global cooldown only holds back the send.
        /// </summary>
        public float BlockLeft(Spell spell)
        {
            if (spell == null) return 0f;
            return BlockLeft(spell, Borrowed(spell));
        }

        /// <summary>The same for a rune somebody else began (<paramref name="borrowed"/>): one's own cooldown does not hold it back, a lock does.</summary>
        public float BlockLeft(Spell spell, bool borrowed)
        {
            float t, left = 0f;
            if (!borrowed && readyAt.TryGetValue(IndexOf(spell), out t)) left = Left(t);
            return Mathf.Max(left, LockLeft(spell));
        }

        /// <summary>Whether a rune of this element, finished now, would make nothing.</summary>
        public bool WouldFail(Spell spell) { return BlockLeft(spell) > SpellTiers.QueueWindow; }

        // ---------------------------------------------------------------- sending

        void Send()
        {
            Spell spell = heldSpell;
            float wait = CooldownLeft(spell);
            if (wait > 0f)
            {
                // Not yet: nothing is spent, the spell stays in the hand. A click just before the end
                // is kept, and the spell goes by itself the moment it can.
                sendQueued = wait <= SpellTiers.QueueWindow;
                Headline(spell.displayName + (LockLeft(spell) > 0f ? "  LOCKED " : "  ") + wait.ToString("0.0") + " s",
                         FailColour, 0.8f);
                Announce(spell.displayName + (LockLeft(spell) > 0f ? " is locked" : " is cooling down"));
                return;
            }
            Spend(spell);
            ClearHeld();
            if (Networked) net.OwnerStrokeEnd(StrokeOutcome.Sent, IndexOf(spell));
            Vector3 from;
            Vector3 aim = ResolveAim(out from);
            Vector3 spot;
            bool leap;
            // ice aimed at the floor close in front of you comes up as a wall instead of flying; fire lays a line
            if (Placed(spell) && WallSpot(aimPoint, aimNormal, aimCollider, out spot))
                CastWall(spell, spot, heldQuality);
            // air there stands as a vortex, and under your own feet it throws you
            else if (spell == air && AirSpot(aimPoint, aimNormal, aimCollider, out spot, out leap))
            {
                if (leap) CastLeap(spell, heldQuality);
                else CastWall(spell, spot, heldQuality, CastData.Vortex);
            }
            else if (spell == earth)
            {
                // thrown up and over, to come down on what the crosshair is on
                Vector3 throwDir;
                float throwSpeed;
                Lob(from, aimCollider != null ? aimPoint : from + aim * SpellTiers.LobReach, out throwDir, out throwSpeed);
                Cast(spell, throwDir, heldQuality, from, throwSpeed);
            }
            else
                Cast(spell, aim, heldQuality, from);
            Headline(spell.displayName + "  SENT", spell.colour, 1.2f);
        }

        /// <summary>
        /// A tier III kept in the hand too long settles to tier II -- the best spells belong to the moment
        /// they were drawn in. Everyone is told, the same way they were told what it was.
        /// </summary>
        void FallToTierTwo()
        {
            heldQuality = CastQuality.Clean;
            byte index = IndexOf(heldSpell);
            if (!IsBot) AnnounceCreated(index, 2);
            if (Networked) net.OwnerStrokeEnd(StrokeOutcome.Held, index, 2);
            Announce(heldSpell.displayName + " fell to tier II");
        }

        /// <summary>
        /// Hit squarely while holding a spell: it drops a tier, and a tier I is knocked out of the hand
        /// altogether. Holding a spell is not safe -- getting hit costs you what you drew. Only direct
        /// hits count; standing in a patch or burning does not.
        /// </summary>
        public void Staggered()
        {
            if (Networked && !net.IsOwner) { net.SendStagger(); return; }
            if (motor != null) motor.CancelClimb();     // hit while pulling up: you let go
            if (!holding || heldSpell == null) return;

            int tier = SpellTiers.Of(heldQuality);
            byte index = IndexOf(heldSpell);
            if (tier <= 1)
            {
                ClearHeld();
                Headline("LOST", FailColour, 1.2f);
                if (!IsBot) WorldPopups.Word(transform, "LOST", FailColour);
                if (Networked) net.OwnerStrokeEnd(StrokeOutcome.Interrupted, index);
                return;
            }

            heldQuality = tier >= 3 ? CastQuality.Clean : CastQuality.Weak;
            if (!IsBot) AnnounceCreated(index, tier - 1);
            if (Networked) net.OwnerStrokeEnd(StrokeOutcome.Held, index, (byte)(tier - 1));
            Announce(heldSpell.displayName + " knocked down to tier " + SpellTiers.Roman(tier - 1));
        }

        // ---------------------------------------------------------------- the same element in the hand
        //
        // A shot that strikes somebody holding a spell of its own element does nothing to them: the two put each
        // other out, whatever their tiers, and the hand is empty. So what you hold is a shield as well -- against
        // that one element, once, and everybody can see which (the rune over your head). The answer to it is to
        // throw something else. Only a shot that hits the body: what is on the ground, a blast next to you or
        // the earth shaking are nothing the hands could catch.

        /// <summary>For measuring: shots swallowed, on the deciding machine.</summary>
        public static int SoakedShots;

        /// <summary>No spell at all, where a spell's index is asked for.</summary>
        public const byte NoSpell = 255;

        /// <summary>The spell in this body's hand, as far as this machine knows: its index, or NoSpell.</summary>
        public byte HeldIndex
        {
            get
            {
                if (Networked && !net.IsOwner) return net.HeldElement;
                return holding && heldSpell != null ? IndexOf(heldSpell) : NoSpell;
            }
        }

        /// <summary>Whether what is in the hand would swallow a shot of this spell -- somebody else's copy of it, so by its rune.</summary>
        public bool Soaks(Spell incoming)
        {
            byte held = HeldIndex;
            return incoming != null && held != NoSpell && SpellByIndex(held).gesture == incoming.gesture;
        }

        /// <summary>Swallows it. Asked of the deciding machine only (the server, or offline).</summary>
        public void Soak()
        {
            byte element = HeldIndex;
            if (element == NoSpell) return;
            SoakedShots++;
            if (!Networked || net.IsOwner) LoseToSoak(element);
            if (Networked) net.ServerSoaked(element);
            else ShowSoaked(element);
        }

        /// <summary>On the owner's machine: the spell is gone from the hand.</summary>
        public void LoseToSoak(byte element)
        {
            if (!holding || heldSpell == null || IndexOf(heldSpell) != element) return;     // sent or dropped meanwhile
            ClearHeld();
            Headline("ABSORBED  " + SpellByIndex(element).displayName, SpellByIndex(element).colour, 1.4f);
        }

        /// <summary>What everybody sees of it.</summary>
        public void ShowSoaked(byte element)
        {
            Color c = SpellColour(element);
            Vector3 at = transform.position + Vector3.up * 1.15f;
            WorldPopups.Word(transform, "ABSORBED", c, true);
            Projectile.FlashAt(at, c, 1.5f, 1.8f);
            SpellFx.Entry ward = SpellFx.ByName("BARRIER");
            if (ward != null) SpellFx.OneShot(ward.struck, at, 0.6f);
        }

        /// <summary>
        /// Standing in a shock patch: the charge runs out of the spell in hand, a tier at a time (SpellZone).
        /// Not a hit -- no stagger, no letting go of a ledge.
        /// </summary>
        public void Drained()
        {
            if (Networked && !net.IsOwner) return;      // only ever asked of a body moved here
            if (!holding || heldSpell == null) return;
            int tier = SpellTiers.Of(heldQuality);
            byte index = IndexOf(heldSpell);
            if (tier <= 1)
            {
                ClearHeld();
                Headline("DRAINED", FailColour, 1.2f);
                if (!IsBot) WorldPopups.Word(transform, "DRAINED", FailColour);
                if (Networked) net.OwnerStrokeEnd(StrokeOutcome.Interrupted, index);
                return;
            }
            heldQuality = tier >= 3 ? CastQuality.Clean : CastQuality.Weak;
            if (!IsBot) AnnounceCreated(index, tier - 1);
            if (Networked) net.OwnerStrokeEnd(StrokeOutcome.Held, index, (byte)(tier - 1));
            Announce(heldSpell.displayName + " drained to tier " + SpellTiers.Roman(tier - 1));
        }

        /// <summary>
        /// Let go of the spell in hand without casting it -- a long hold on LMB. The hand is empty and
        /// the next press draws again.
        /// </summary>
        void Drop()
        {
            Spell dropped = heldSpell;
            ClearHeld();
            Headline("DROPPED", FailColour, 1.2f);
            Announce("dropped " + (dropped != null ? dropped.displayName : "-"));
            if (Networked) net.OwnerStrokeEnd(StrokeOutcome.Lost, dropped != null ? IndexOf(dropped) : (byte)0);
        }

        /// <summary>
        /// With a spell in hand she walks: this share of the jog, and no sprint. Must match HoldPace in
        /// CharacterAnimatorBuilder, which plays the walk at this speed.
        /// </summary>
        // 0.52 until 5 Oct: with a spell in hand you were the slowest thing on the map -- 2.6 m/s
        // against a 7.2 m/s sprint -- and could never close on anybody. Not higher than 0.7, because
        // a spell can be held for ever: near full speed, an empty hand would stop being worth having.
        public const float HoldSpeed = 0.7f;

        // ---------------------------------------------------------------- a bot's hands

        /// <summary>Driven by a BotBrain, not by this machine's mouse: no camera, no crosshair, no screen.</summary>
        public bool IsBot { get; private set; }

        public void MakeBot()
        {
            IsBot = true;
            cam = null;
            crosshair = null;
        }

        /// <summary>Drawing or holding: the hands are full.</summary>
        public bool BotBusy { get { return drawing || holding; } }
        public bool BotDrawing { get { return drawing; } }
        public bool BotCanStart { get { return !drawing && !holding && Time.time >= fizzleUntil; } }

        /// <summary>The bot throws away the rune it is drawing, as a person does with the right button.</summary>
        public void BotCancelDraw() { if (drawing) CancelDraw(); }

        void BotTick()
        {
            if (holding && heldQuality == CastQuality.Perfect && Time.time >= heldTopTierUntil) FallToTierTwo();
        }

        /// <summary>
        /// The bot starts a rune. Everything a person pays for drawing it pays as well: slowed, no sprint,
        /// no jump, the rune forming over its head for everybody to read, and an air hit knocks it away.
        /// </summary>
        public void BotBeginDraw(HangingRune found = null)
        {
            if (!BotCanStart) return;
            if (found != null && !TakeUp(found)) return;
            drawing = true;
            stroke.Clear();
            strokeLength = 0f;
            BeginSteady();
            motor.SpeedMultiplier = castMoveSpeed;
            motor.SprintLocked = true;
            motor.JumpLocked = true;
            if (anim != null) anim.SetDrawing(true);
            if (found != null) Seed(found, Vector2.zero, BotSeed);
            if (Networked)
            {
                net.OwnerStrokeBegin();
                foreach (Vector2 p in stroke) net.OwnerStrokePoint(p);
            }
        }

        /// <summary>The longest line of a rune a bot takes up, in screen heights -- as large as a person's (SeedPixels).</summary>
        public const float BotSeed = SeedPixels / BotScreen;

        /// <summary>One more point of the rune over the bot's head (screen-height units, like a person's).</summary>
        public void BotStrokePoint(Vector2 point)
        {
            if (!drawing) return;
            if (stroke.Count > 0) strokeLength += Vector2.Distance(stroke[stroke.Count - 1], point) * BotScreen;
            stroke.Add(point);                 // kept, so an interrupt can read it like a person's
            if (Networked) net.OwnerStrokePoint(point);
        }

        /// <summary>A bot draws in screen heights; its strokes are as long as on a screen this high, in pixels.</summary>
        const float BotScreen = 900f;

        /// <summary>The rune is finished: a fizzle, or the spell is in the hand at the given quality.</summary>
        public void BotFinishDraw(Spell spell, CastQuality quality)
        {
            if (!drawing) return;              // knocked out of the hand meanwhile
            EndSteady(true);
            drawing = false;
            motor.JumpLocked = false;
            if (anim != null) anim.SetDrawing(false);

            if (quality == CastQuality.Fizzle || spell == null)
            {
                fizzleUntil = Time.time + FizzleRecovery;
                motor.SpeedMultiplier = 1f;
                motor.SprintLocked = false;
                if (Networked) net.OwnerStrokeEnd(StrokeOutcome.Fizzle, 0);
                ForgetTaken();
                return;
            }

            // a bot pays for drawing an element too soon exactly as a person does
            if (NotReady(spell)) { ForgetTaken(); return; }

            heldSpell = spell;
            heldQuality = quality;
            holding = true;
            FromTaken();
            motor.SprintLocked = true;
            motor.SpeedMultiplier = HoldSpeed;
            heldTopTierUntil = Time.time + SpellTiers.TopTierHold;
            if (Networked) net.OwnerStrokeEnd(StrokeOutcome.Held, IndexOf(spell), (byte)SpellTiers.Of(quality));
        }

        /// <summary>The tier of the spell in hand, or 0.</summary>
        public int HeldTier { get { return holding ? SpellTiers.Of(heldQuality) : 0; } }
        public int BotHeldTier { get { return HeldTier; } }

        /// <summary>
        /// Sends the spell in hand at a point. False if there is none, or its element is cooling down.
        /// <paramref name="place"/>: ice or fire at the floor close in front is meant as a wall or a line --
        /// the same rule as a player's, but a bot means it: without it, its shot at the feet of somebody
        /// close flies as the shot it chose, the way a person sees WALL / LINE come up and lifts the aim.
        /// </summary>
        public bool BotSend(Vector3 aimPoint, bool place = false)
        {
            if (!holding || heldSpell == null || CooldownLeft(heldSpell) > 0f) return false;
            Spell spell = heldSpell;
            Spend(spell);
            ClearHeld();
            if (Networked) net.OwnerStrokeEnd(StrokeOutcome.Sent, IndexOf(spell));
            Vector3 ground, normal, spot;
            Collider surface;
            if (place && Placed(spell) && GroundBelow(aimPoint + Vector3.up * 0.4f, 1.2f, out ground, out normal, out surface)
                && WallSpot(ground, normal, surface, out spot))
            {
                CastWall(spell, spot, heldQuality);
                return true;
            }
            Vector3 from = Muzzle();
            if (spell == earth)
            {
                Vector3 throwDir;
                float throwSpeed;
                Lob(from, aimPoint, out throwDir, out throwSpeed);
                Cast(spell, throwDir, heldQuality, from, throwSpeed);
                return true;
            }
            Vector3 dir = aimPoint - from;
            Cast(spell, dir.sqrMagnitude < 0.01f ? transform.forward : dir.normalized, heldQuality, from);
            return true;
        }

        /// <summary>Lets go of the spell in hand without sending it.</summary>
        public void BotDrop()
        {
            if (!holding) return;
            byte index = IndexOf(heldSpell);
            ClearHeld();
            if (Networked) net.OwnerStrokeEnd(StrokeOutcome.Lost, index);
        }

        /// <summary>After a fizzle, how long before a new rune can be started.</summary>
        public const float FizzleRecovery = 0.5f;
        float fizzleUntil = -99f;

        void ClearHeld()
        {
            holding = false;
            heldSpell = null;
            heldBorrowed = false;
            heldFrom = 0;
            sendQueued = false;
            motor.SprintLocked = false;
            motor.SpeedMultiplier = 1f;
            if (crosshair != null) crosshair.SetTint(null);
        }

        /// <summary>A spell drawn and waiting to be sent, or null. Read by the aim marker.</summary>
        public Spell HeldSpell { get { return holding ? heldSpell : null; } }

        /// <summary>Where a cast leaves from. Public so the aim marker traces the same line.</summary>
        public Vector3 MuzzlePoint { get { return Muzzle(); } }

        // ---------------------------------------------------------------- a rune hanging in the air
        //
        // See HangingRune. A rune thrown away or knocked out by somebody's shot stays hanging where it was being
        // drawn; pressing LMB with one under the crosshair goes on with it instead of starting a new one. From
        // there on it is a rune like any other -- the whole stroke is read, old lines and new.

        /// <summary>For measuring: spells made from a rune taken out of the air, on this machine.</summary>
        public static int MadeFromHanging;

        /// <summary>How long the longest line of a rune taken up is on the screen, pixels: as people draw them (median 80-95 a line, CastLog).</summary>
        const float SeedPixels = 90f;

        bool taken;                         // the rune being drawn came out of the air...
        ushort takenId;
        int takenLines;                     // ...with this many lines
        bool borrowing;                     // ...and was begun by somebody else
        bool heldBorrowed;                  // so was the one the spell in the hand was made from
        ushort heldFrom;                    // which one that was, 0 for none
        HangingRune.Memory takenOffline;    // what was taken, to be put back (the server keeps its own: PlayerNet)

        ulong Me { get { return Networked ? net.AttackerId : Combat.Health.NoAttacker; } }

        /// <summary>A spell somebody else began does not wait for this element's own cooldown: their rune, not yours.</summary>
        bool Borrowed(Spell spell) { return borrowing || (heldBorrowed && holding && spell == heldSpell); }

        /// <summary>
        /// Something was drawn, not a twitch of the hand. Going on with a rune out of the air, that is one more line
        /// at least; it may be a short one -- the last line of ice or earth is half the length of the others.
        /// </summary>
        bool Real
        {
            get
            {
                if (!taken) return strokeLength >= minStrokeLength;
                return strokeLength >= minStrokeLength * 0.5f && RuneSegments.Lines(stroke) > takenLines;
            }
        }

        /// <summary>The one under the crosshair, near enough: it lights up, and the hint says what it could become.</summary>
        void LookForRune()
        {
            HangingRune.Pointed = null;
            if (HangingRune.All.Count == 0 || drawing || holding || cam == null || GameInput.Blocked) return;
            if (motor != null && motor.IsClimbing) return;
            HangingRune.Pointed = HangingRune.Under(cam.AimOrigin, cam.AimDirection, transform);
        }

        /// <summary>
        /// Takes it out of the air. At once on this machine; the server has the last word, because two may
        /// reach for it in the same moment (<see cref="RuneRefused"/>).
        /// </summary>
        bool TakeUp(HangingRune r)
        {
            if (!r.Hangs) return false;
            bool foreign = r.Author != Me;
            if (Networked) { if (!net.OwnerTake(r)) return false; }
            else { takenOffline = r.Remember(); r.Taken(); }
            taken = true;
            takenId = r.Id;
            borrowing = foreign;
            return true;
        }

        /// <summary>Its lines as the beginning of this stroke, the loose end at <paramref name="end"/>.</summary>
        void Seed(HangingRune r, Vector2 end, float size)
        {
            Vector2[] c = r.Corners;
            Vector2 last = c[c.Length - 1];
            const int Points = 8;           // a line
            for (int i = 0; i < c.Length - 1; i++)
                for (int k = 0; k < Points; k++)
                    stroke.Add(end + (Vector2.Lerp(c[i], c[i + 1], k / (float)Points) - last) * size);
            stroke.Add(end);
            takenLines = RuneSegments.Lines(stroke);
        }

        void ForgetTaken()
        {
            taken = borrowing = false;
            takenId = 0;
        }

        /// <summary>A spell has been made of it.</summary>
        void FromTaken()
        {
            if (taken) MadeFromHanging++;
            heldBorrowed = borrowing;
            heldFrom = taken ? takenId : (ushort)0;
            ForgetTaken();
        }

        /// <summary>Let go of with nothing added: back where it hung, for the time it had left.</summary>
        void PutBack()
        {
            ForgetTaken();
            if (Networked) { net.OwnerPutBack(); return; }
            float left = takenOffline.Until - Time.time;
            if (left > 0.1f && !HangingRune.HasOne(takenOffline.Author))
                HangingRune.Spawn(HangingRune.NextId(), takenOffline.Corners, takenOffline.At, left, takenOffline.Author);
        }

        /// <summary>What was drawn stays hanging where it was drawn.</summary>
        void LeaveHanging(Vector2[] lines)
        {
            Vector2[] corners = HangingRune.Sized(lines);
            Vector3 at = HangingRune.PlaceOver(transform.position);
            if (Networked) net.OwnerHang(corners, at);
            else HangingRune.Spawn(HangingRune.NextId(), corners, at, SpellTiers.HangSeconds, Me);
        }

        /// <summary>From the server: somebody else was there first, or it had just been broken.</summary>
        public void RuneRefused(ushort id)
        {
            if (drawing && taken && takenId == id)
            {
                ForgetTaken();
                AbortDraw("TOO LATE", StrokeOutcome.Cancelled);
            }
            else if (holding && heldFrom == id && id != 0)
            {
                byte index = IndexOf(heldSpell);
                ClearHeld();
                Headline("TOO LATE", FailColour, 1f);
                if (Networked) net.OwnerStrokeEnd(StrokeOutcome.Lost, index);
            }
        }

        // ---------------------------------------------------------------- steady hands
        //
        // Thrown away a rune, and an enemy's interrupt came for it all the same (SpellTiers.BaitWindow): the next
        // rune cannot be knocked out of the hand. Judged on the owner's machine, which knows when the button went
        // down. Gold sparks round the hands (SteadyHands) tell everybody, while it is there to be used.

        /// <summary>For measuring: interrupts wasted on a rune already thrown away, and runes that held on this machine.</summary>
        public static int Baits, Unbrokens;

        float cancelledAt = -99f;       // when a rune worth interrupting was thrown away
        float steadyUntil = -99f;
        bool steadyDraw;                // the rune being drawn now cannot be knocked out of the hand
        bool heldOn;                    // ...and has already withstood something

        /// <summary>The rune being drawn, or the next one, cannot be interrupted by a spell.</summary>
        public bool Steady { get { return steadyDraw || Time.time < steadyUntil; } }
        /// <summary>Seconds left to begin that rune; 0 once it is being drawn.</summary>
        public float SteadyLeft { get { return steadyDraw ? 0f : Mathf.Max(0f, steadyUntil - Time.time); } }

        void BeginSteady()
        {
            steadyDraw = Time.time < steadyUntil;
            heldOn = false;
        }

        /// <summary>The draw is over. A flick, or a menu in the way, was no rune: it is still there for the next one.</summary>
        void EndSteady(bool used)
        {
            if (steadyDraw && used) steadyUntil = -99f;
            steadyDraw = false;
        }

        /// <summary>Gone with the life it belonged to.</summary>
        public void LoseSteady()
        {
            steadyDraw = false;
            steadyUntil = cancelledAt = -99f;
        }

        /// <summary>An interrupt landed where a rune had just been thrown away.</summary>
        void Baited()
        {
            cancelledAt = -99f;                 // one for one
            Combat.Health life = GetComponent<Combat.Health>();
            if (life != null && life.IsDead) return;
            steadyUntil = Time.time + SpellTiers.SteadySeconds;
            Baits++;
            Headline("STEADY HANDS", SteadyHands.Gold, 1.6f);
            if (Networked) net.OwnerSays(PlayerNet.Said.Baited);
            else ShowBaited();
        }

        /// <summary>The rune withstood an interrupt. Said once a rune: a shock patch tries four times a second.</summary>
        void HoldOn()
        {
            if (heldOn) return;
            heldOn = true;
            Unbrokens++;
            if (Networked) net.OwnerSays(PlayerNet.Said.Unbroken);
            else WorldPopups.Word(transform, "UNBROKEN", SteadyHands.Gold);
        }

        /// <summary>What everybody sees and hears of a baited interrupt; the sparks go with PlayerNet.Steady.</summary>
        public void ShowBaited()
        {
            WorldPopups.Word(transform, "BAITED", SteadyHands.Gold, true);
            SpellFx.Entry ward = SpellFx.ByName("BARRIER");
            if (ward != null) SpellFx.OneShot(ward.raise, transform.position + Vector3.up * 1.1f, 0.3f, 0.9f);
        }

        /// <summary>
        /// Knocks a glyph out of the hand mid-draw: nothing is cast, nothing is spent.
        ///
        /// Only a draw in progress is affected. A spell already drawn and held is left alone -- the risk
        /// in this game is in the drawing, and punishing the hold as well would charge twice for the
        /// same thing while rewarding an opponent for simply waiting.
        /// </summary>
        /// <summary>
        /// <paramref name="locksSchool"/>: knocked out by somebody's spell (air, a shock patch), not by a
        /// menu or a ledge. Then the element that could already be read from the rune so far is locked
        /// for <see cref="SpellTiers.SchoolLock"/> -- interrupt late, when the rune is plain to see, and it
        /// costs more than the time spent drawing. <paramref name="byFoe"/>: the spell was somebody else's shot, not
        /// the ground nor one's own -- the kind that can be baited (<see cref="Baited"/>).
        /// </summary>
        public void Interrupt(bool locksSchool = false, bool byFoe = false)
        {
            // somebody else's player: their own machine has to let go of the glyph
            if (Networked && !net.IsOwner) { net.SendInterrupt(locksSchool, byFoe); return; }
            if (!drawing)
            {
                if (byFoe && Time.time - cancelledAt <= SpellTiers.BaitWindow) Baited();
                return;
            }
            if (locksSchool && steadyDraw) { HoldOn(); return; }

            Spell read = null;
            if (locksSchool)
            {
                string id = RuneSegments.Reading(stroke);
                if (id != null) read = SpellFor(id);
            }
            // Knocked out by somebody's shot, it stays hanging there; a menu or a ledge in the way undoes the
            // draw; and the ground (a shock patch, one's own earth) shakes it to nothing.
            After after = byFoe ? After.Hangs : locksSchool ? After.Nothing : After.Undone;
            if (read == null) { AbortDraw("INTERRUPTED", StrokeOutcome.Interrupted, 0, 0, after); return; }

            byte index = IndexOf(read);
            lockedUntil[index] = Time.time + SpellTiers.SchoolLock;
            AbortDraw("INTERRUPTED - " + read.displayName + " LOCKED", StrokeOutcome.Interrupted, index, 1, after);
        }

        /// <summary>What becomes of a rune let go of: gone, hanging in the air, or -- one taken out of the air -- back where it was.</summary>
        enum After { Nothing, Hangs, Undone }

        /// <summary>Changed your mind: the rune is thrown away. If there was something to see of it, it can be a bait.</summary>
        void CancelDraw()
        {
            if (Real) cancelledAt = Time.time;
            AbortDraw("CANCELLED", StrokeOutcome.Cancelled, 0, 0, After.Hangs);
        }

        /// <summary>
        /// Drops a glyph in progress with nothing cast. The right button has to be let go and pressed
        /// again to draw -- until then the mouse is back to aiming, even with the button still held.
        /// <paramref name="locked"/> = 1 tells everyone the element <paramref name="spell"/> was locked.
        /// </summary>
        void AbortDraw(string reason, StrokeOutcome outcome, byte spell = 0, byte locked = 0, After after = After.Nothing)
        {
            if (!drawing) return;
            bool real = Real;
            Vector2[] left = after == After.Hangs && real ? RuneSegments.Unfinished(stroke) : null;
            bool back = taken && (after == After.Undone || (after == After.Hangs && !real));

            // the undo of BeginDraw, minus any grading: there is no stroke left to grade
            EndSteady(outcome == StrokeOutcome.Cancelled && real);
            drawing = false;
            stroke.Clear();
            strokeLength = 0f;

            if (cam != null) cam.LookEnabled = true;
            motor.SpeedMultiplier = 1f;
            motor.SprintLocked = false;
            motor.JumpLocked = false;
            if (trail != null) trail.Clear();
            if (anim != null) anim.SetDrawing(false);

            Headline(reason, FailColour, locked > 0 ? 1.6f : 1f);
            if (!IsBot) WorldPopups.Word(transform, reason, FailColour);   // a bot's is shown by the network
            if (Networked) net.OwnerStrokeEnd(outcome, spell, locked);

            if (back) PutBack();
            else ForgetTaken();
            if (left != null) LeaveHanging(left);
        }

        // ---------------------------------------------------------------- recognition

        RecognitionResult Recognise()
        {
            return PDollarRecognizer.Recognise(stroke, GestureTemplates.All,
                                               misfireDistance, minMargin, tiltTolerance);
        }

        /// <summary>
        /// Turns "circle" or "line" into the gesture that actually names a spell. A line only becomes
        /// one once the direction it travelled is known, and $P cannot supply that -- see
        /// StrokeDirections. Returns null when the direction is too diagonal to call.
        /// </summary>
        string ResolveGestureId(RecognitionResult r)
        {
            // Every shape in the vocabulary now names its own spell. The lines needed a second step
            // because $P cannot tell left-to-right from right-to-left, so four spells shared one
            // template; runes are told apart by shape, so there is nothing left to resolve.
            if (GestureTemplates.IsRune(r.Name)) return r.Name;
            return null;
        }

        CastQuality Grade(RecognitionResult r)
        {
            return Grade(r, perfectDistance, cleanDistance, weakDistance, misfireDistance, minMargin);
        }

        /// <summary>Static so the editor tests grade with exactly this logic instead of a copy that drifts.</summary>
        // Defaults kept equal to the serialized fields above. The editor tests call this without
        // arguments precisely so they grade the way the game does -- which only holds while these match.
        public static CastQuality Grade(RecognitionResult r, float perfect = 0.45f, float clean = 1.00f,
                                        float weak = 2.20f, float misfire = 3.20f, float minMargin = 0.001f)
        {
            // Grades EXCESS over each shape's own floor, not raw distance. Raw distance is not
            // comparable between shapes, so grading it would make one shape crit almost always and
            // another almost never, regardless of how well the player drew either.
            if (r.Name == null || r.Excess > misfire) return CastQuality.Fizzle;
            if (r.Margin < minMargin) return CastQuality.Misfire;   // two shapes fit equally well
            if (r.Excess > weak) return CastQuality.Misfire;
            if (r.Excess > clean) return CastQuality.Weak;
            if (r.Excess > perfect) return CastQuality.Clean;
            return CastQuality.Perfect;
        }

        /// <summary>How well drawn, as one number, from the axes that measure craft rather than shape.</summary>
        float Precision(StrokeMetrics m)
        {
            float shape = m.Steadiness * damageFromSteadiness +
                          m.Definition * (1f - damageFromSteadiness);

            // Closure counts only where it means something. The recognizer now joins a nearly-closed
            // loop for you, so a sloppy circle still casts the spell you intended -- this is where the
            // sloppiness gets paid for instead. Open strokes skip it: their closure is a constant 1,
            // and scoring it would hand every line a free axis the circle has to work for.
            if (!m.ClosureApplies) return Mathf.Clamp01(shape);
            return Mathf.Clamp01(shape * 0.75f + m.Closure * 0.25f);
        }

        static CastQuality PrecisionTier(float precision)
        {
            if (precision >= 0.85f) return CastQuality.Perfect;
            if (precision >= 0.65f) return CastQuality.Clean;
            return CastQuality.Weak;
        }

        /// <summary>The line while drawing a rune that, finished now, would make nothing.</summary>
        static readonly Color CoolingColour = new Color(0.85f, 0.25f, 0.2f, 0.9f);

        Color PreviewColour(string gestureId, CastQuality q)
        {
            Color baseColour = q == CastQuality.Misfire ? misfire.colour : SpellFor(gestureId).colour;
            switch (q)
            {
                case CastQuality.Perfect: return Color.Lerp(baseColour, Color.white, 0.55f);
                case CastQuality.Clean: return baseColour;
                case CastQuality.Weak: return baseColour * 0.65f;
                default: return new Color(0.5f, 0.5f, 0.52f, 0.7f);
            }
        }

        Spell SpellFor(string gestureId)
        {
            if (gestureId == GestureTemplates.Uruz) return barrier;
            if (gestureId == GestureTemplates.Kenaz) return fire;
            if (gestureId == GestureTemplates.Laguz) return ice;
            if (gestureId == GestureTemplates.Sowulo) return lightning;
            if (gestureId == GestureTemplates.Ehwaz) return air;
            if (gestureId == GestureTemplates.Thurisaz) return earth;
            return misfire;
        }

        /// <summary>
        /// The castable vocabulary and the state of each spell, for the spell bar. Read from the same
        /// mapping the caster uses, so the bar cannot drift from what actually fires.
        /// </summary>
        public struct VocabularyEntry
        {
            public string Id;
            public string SpellName;
            public Color Colour;
            public SpellRole Role;
            public float Cooldown;      // seconds until it can be sent again
            public float Duration;      // how long the timer holding it back runs in all, for the sweep
            public bool Locked;         // ...held back by an interrupt's lock
            public bool GlobalOnly;     // ...held back only by the global cooldown
            public bool Held;           // this is the spell in the hand
            public int HeldTier;
            public bool Queued;         // ...and a send is waiting for the cooldown
            public bool Drawing;        // the rune being drawn reads as this one right now
            public bool WouldFail;      // finished now, a rune of it would make nothing
        }

        public List<VocabularyEntry> Vocabulary()
        {
            var list = new List<VocabularyEntry>();
            string[] ids = { GestureTemplates.Kenaz, GestureTemplates.Laguz, GestureTemplates.Sowulo,
                             GestureTemplates.Ehwaz, GestureTemplates.Thurisaz, GestureTemplates.Uruz };
            foreach (string id in ids)
            {
                Spell s = SpellFor(id);
                byte index = IndexOf(s);
                float t, element = 0f, global = 0f, lockLeft = LockLeft(s);
                if (!Borrowed(s) && readyAt.TryGetValue(index, out t)) element = Left(t);
                if (globalReadyAt.TryGetValue(SpellTiers.RoleOf(index), out t)) global = Left(t);

                // the sweep follows whichever timer ends last, over that timer's own length
                float left = Mathf.Max(lockLeft, Mathf.Max(element, global));
                float duration = left <= 0f ? 1f
                               : lockLeft >= left ? SpellTiers.SchoolLock
                               : element >= left ? SpellTiers.ElementCooldown
                               : SpellTiers.GlobalCooldown;
                bool held = holding && heldSpell == s;
                list.Add(new VocabularyEntry {
                    Id = id, SpellName = s.displayName, Colour = s.colour, Role = SpellTiers.RoleOf(index),
                    Cooldown = left, Duration = duration, Locked = lockLeft > 0f && lockLeft >= left,
                    GlobalOnly = left > 0f && global >= left && element < left && lockLeft < left,
                    Held = held, HeldTier = held ? SpellTiers.Of(heldQuality) : 0, Queued = held && sendQueued,
                    Drawing = drawing && previewId == id, WouldFail = WouldFail(s) });
            }
            return list;
        }

        /// <summary>The rune the stroke being drawn reads as at the moment (the trail's colour), or null.</summary>
        string previewId;

        GestureTemplate TemplateFor(string shapeName)
        {
            if (shapeName == null) return null;
            var all = GestureTemplates.All;
            for (int i = 0; i < all.Count; i++) if (all[i].Name == shapeName) return all[i];
            return null;
        }

        // ---------------------------------------------------------------- effects

        // ---------------------------------------------------------------- spell ids, for the wire

        public const byte BarrierId = 0, FireId = 1, IceId = 2, LightningId = 3, AirId = 4, MisfireId = 5, EarthId = 6;

        public Spell SpellByIndex(byte index)
        {
            switch (index)
            {
                case BarrierId: return barrier;
                case FireId: return fire;
                case IceId: return ice;
                case LightningId: return lightning;
                case AirId: return air;
                case EarthId: return earth;
                default: return misfire;
            }
        }

        /// <summary>When each element may next be sent, by spell index.</summary>
        readonly Dictionary<byte, float> readyAt = new Dictionary<byte, float>();

        /// <summary>When each kind of spell (attack, defence, special) comes off the global cooldown.</summary>
        readonly Dictionary<SpellRole, float> globalReadyAt = new Dictionary<SpellRole, float>();

        /// <summary>Elements locked by an interrupt, until when, by spell index.</summary>
        readonly Dictionary<byte, float> lockedUntil = new Dictionary<byte, float>();

        /// <summary>A send clicked inside the queue window, waiting for the cooldown to end.</summary>
        bool sendQueued;

        static float Left(float until) { return Mathf.Max(0f, until - Time.time); }

        /// <summary>
        /// Seconds until a spell of this element can be sent; 0 when it can. Whichever is longest of its
        /// element's own cooldown, its kind's global cooldown and a lock from an interrupt.
        /// </summary>
        public float CooldownLeft(Spell spell)
        {
            if (spell == null) return 0f;
            byte index = IndexOf(spell);
            float t, left = 0f;
            if (!Borrowed(spell) && readyAt.TryGetValue(index, out t)) left = Left(t);
            if (globalReadyAt.TryGetValue(SpellTiers.RoleOf(index), out t)) left = Mathf.Max(left, Left(t));
            return Mathf.Max(left, LockLeft(spell));
        }

        /// <summary>Seconds this element stays locked by an interrupt; 0 when it is not.</summary>
        public float LockLeft(Spell spell)
        {
            float t;
            return spell != null && lockedUntil.TryGetValue(IndexOf(spell), out t) ? Left(t) : 0f;
        }

        /// <summary>A spell has just been sent: its element's cooldown and its kind's global cooldown start.</summary>
        void Spend(Spell spell)
        {
            byte index = IndexOf(spell);
            readyAt[index] = Time.time + SpellTiers.ElementCooldown;
            globalReadyAt[SpellTiers.RoleOf(index)] = Time.time + SpellTiers.GlobalCooldown;
        }

        public float CooldownLeft(string gestureId)
        {
            return gestureId == null ? 0f : CooldownLeft(SpellFor(gestureId));
        }

        public byte IndexOf(Spell spell)
        {
            if (spell == barrier) return BarrierId;
            if (spell == fire) return FireId;
            if (spell == ice) return IceId;
            if (spell == lightning) return LightningId;
            if (spell == air) return AirId;
            if (spell == earth) return EarthId;
            return MisfireId;
        }

        public Color SpellColour(byte index)
        {
            return SpellByIndex(index).colour;
        }

        /// <summary>
        /// The spell's name over the caster's head, at the moment it is MADE -- the glyph has just
        /// become a fire in the hand -- not when it is sent. That is the moment the opponent needs to
        /// know about: from here there are 0.9 s to get behind something. Shown on every machine, the
        /// caster's own included; a crit gets an exclamation mark.
        /// </summary>
        /// <summary>The spell's name and tier over the caster, for everyone: "FIRE III".</summary>
        public void AnnounceCreated(byte index, int tier)
        {
            Spell spell = SpellByIndex(index);
            bool top = tier >= 3;
            WorldPopups.Spell(transform, spell.displayName + " " + SpellTiers.Roman(tier),
                              top ? Color.Lerp(spell.colour, Color.white, 0.35f) : spell.colour, top);
        }

        /// <summary>
        /// The owner's side of a cast: everything a spell needs is decided here, where the aim is, and
        /// packed up so every machine can produce the same one.
        /// </summary>
        void Cast(Spell spell, Vector3 direction, CastQuality quality, Vector3? from = null, float speed = 0f)
        {
            CastData data = new CastData
            {
                Speed = speed,
                Spell = IndexOf(spell),
                Quality = (byte)quality,
                Muzzle = from ?? Muzzle(),
                Direction = direction,
                Feet = transform.position,
                SentAt = Networked ? Unity.Netcode.NetworkManager.Singleton.ServerTime.Time : 0.0,
                LeftHand = LeftHanded
            };

            if (Networked) net.RequestCast(data);
            else SpawnCast(data, true);
        }

        /// <summary>
        /// Makes the spell described by <paramref name="data"/> happen on this machine. Runs on every
        /// machine for every cast, including on somebody else's copy of a player.
        ///
        /// Only an <paramref name="authoritative"/> copy -- the server's, or offline -- deals damage,
        /// shoves, slows or leaves patches. Everyone else's copy is there to be seen: it flies, bounces
        /// and flashes the same, and does nothing to anybody.
        ///
        /// The tier is all there is of how it was drawn: the same spell at the same tier is the same for everyone.
        /// </summary>
        public void SpawnCast(CastData data, bool authoritative)
        {
            Spell spell = SpellByIndex(data.Spell);
            CastQuality quality = (CastQuality)data.Quality;
            int tier = SpellTiers.Of(quality);
            Vector3 direction = data.Direction;

            if (data.Form == CastData.Vortex)
            {
                // hands up, as for a wall, and the wind stands where it was put -- for as long as the server's
                // clock says, so a copy that arrives late is that far through its time already
                if (anim != null) anim.PlaySend(true, data.LeftHand);
                float late = Networked && data.SentAt > 0.0
                           ? Mathf.Clamp((float)(Unity.Netcode.NetworkManager.Singleton.ServerTime.Time - data.SentAt), 0f, 1f) : 0f;
                Vortex.Spawn(data.Target, SpellTiers.Of(quality), spell.colour,
                             Networked ? net.AttackerId : Combat.Health.NoAttacker, transform, late);
                return;
            }

            if (data.Form == CastData.Leap)
            {
                // The body is thrown by its own machine (CastLeap); what everyone gets is the gust at the feet.
                if (anim != null) anim.PlaySend(false, data.LeftHand);
                SpellFx.Entry gust = SpellFx.For(spell);
                Vector3 feet = data.Target + Vector3.up * 0.15f;
                if (gust != null && gust.impact != null)
                    SpellFx.Play(gust.impact, feet, Quaternion.LookRotation(Vector3.up), gust.impactScale * 1.2f);
                else Projectile.FlashAt(feet, spell.colour, 1.6f, 1.8f);
                return;
            }

            if (data.Form == CastData.Wall)
            {
                ulong by = Networked ? net.AttackerId : Combat.Health.NoAttacker;
                if (spell == fire)
                {
                    // thrown at the floor, and the floor catches along a line
                    if (anim != null) anim.PlaySend(false, data.LeftHand);
                    FireLine.Spawn(data.Target, direction, SpellTiers.Of(quality), by, authoritative);
                    return;
                }
                // the barrier's gesture -- hands up, and up comes a wall -- and the wall where it was put
                if (anim != null) anim.PlaySend(true, data.LeftHand);
                IceWall.Spawn(data.Target, direction, SpellTiers.Of(quality), by, authoritative);
                return;
            }

            if (anim != null) anim.PlaySend(spell.kind == SpellKind.Barrier, data.LeftHand);
            bool crit = quality == CastQuality.Perfect;

            float power = SpellTiers.Power[tier];
            float dealt = spell.damage * power;

            Color colour = crit ? Color.Lerp(spell.colour, Color.white, 0.4f) : spell.colour;
            ulong attacker = Networked ? net.AttackerId : Combat.Health.NoAttacker;

            if (spell.kind == SpellKind.Barrier)
            {
                Vector3 flat = new Vector3(direction.x, 0f, direction.z).normalized;
                if (flat.sqrMagnitude < 0.01f) flat = transform.forward;

                // Planted on the ground rather than floating at chest height, so it is cover you can
                // crouch behind and not a hovering pane with a gap underneath.
                // On the floor you stand on: looked for from under whatever is overhead (from 3 m up, a
                // barrier cast under a bridge stood on the bridge) and through people (it stood on the head of
                // somebody who was where it went, 1.9 m up, and both were hit under it).
                Vector3 at = data.Feet + flat * spell.barrierDistance;
                float overhead = Overhead(at + Vector3.up, 2f);
                Vector3 ground, up;
                Collider under;
                if (GroundBelow(at + Vector3.up * (1f + overhead), 8f, out ground, out up, out under)) at = ground;

                // Every machine plants its own, and every one is solid: the server's stops the real
                // shots, the rest stop the copies, so what you see blocked is what was blocked.
                if (tier >= 3)
                {
                    // tier III: a dome around the caster, going where they go; their own spells pass
                    CastShield.SpawnDome(transform, SpellTiers.DomeRadius, SpellTiers.DomeSeconds, colour,
                                         CastShield.BaseDurability * SpellTiers.DomeDurability,
                                         attacker, Networked ? net : null, authoritative);
                    return;
                }
                bool second = tier == 2;
                CastShield.Spawn(at, flat,
                                 spell.barrierWidth * (second ? SpellTiers.WallWidthII : 1f),
                                 spell.barrierHeight * (second ? SpellTiers.WallHeightII : 1f),
                                 SpellTiers.WallSeconds,
                                 colour,
                                 CastShield.BaseDurability * (second ? SpellTiers.WallDurabilityII : SpellTiers.WallDurabilityI),
                                 attacker, Networked ? net : null, authoritative);
                return;
            }

            // the flash in the hands as it leaves, with its sound, for everyone watching
            SpellFx.Entry fx = SpellFx.For(spell);
            if (fx != null && fx.cast != null)
                SpellFx.Play(fx.cast, data.Muzzle, Quaternion.LookRotation(direction) * Quaternion.Euler(fx.castTurn), fx.castScale,
                             null, false);

            bool ballistic = spell.kind == SpellKind.Ballistic;
            Projectile shot = Projectile.Spawn(data.Muzzle, direction,
                             data.Speed > 0f ? data.Speed : tier <= 1 && spell.speedTierI > 0f ? spell.speedTierI : spell.speed,
                             spell.radius,
                             spell.lifetime, colour, transform, power,
                             spell.gravity,
                             ballistic ? spell.areaRadius : 0f,
                             ballistic ? spell.areaLifetime : 0f,
                             spell.knockback * SpellTiers.Push[tier],
                             dealt,
                             spell, authoritative, attacker);
            if (shot != null) shot.SetTier(tier);
            // your own shots, on your own machine, feed the accuracy numbers in the pause menu
            if (shot != null && (!Networked || net.IsOwner))
                shot.CountForStats(IsBot ? spell.displayName + " (bots)" : spell.displayName);

            // A cast that arrived over the network is as old as its trip here: the copy is moved on by
            // that much, so it flies -- and lands, and hits -- where the caster's own shot is, instead of
            // leaving the hand a ping late. The server's copy too, which is the one that decides hits.
            if (shot != null && Networked && data.SentAt > 0.0)
            {
                float late = (float)(Unity.Netcode.NetworkManager.Singleton.ServerTime.Time - data.SentAt);
                if (late > 0.005f) shot.CatchUp(late);
            }
            // a lob shows everyone where it will come down
            if (shot != null) shot.MarkLanding();
        }

        /// <summary>
        /// The throw that brings a lobbed spell down on <paramref name="target"/>: launched SpellTiers.LobRise
        /// above the straight line to it, at whatever speed carries it there under SpellTiers.LobGravity.
        /// Too far for the fastest throw, it goes as far as that throw can.
        /// </summary>
        public static void Lob(Vector3 from, Vector3 target, out Vector3 direction, out float speed)
        {
            Vector3 d = target - from;
            Vector3 flat = new Vector3(d.x, 0f, d.z);
            float x = Mathf.Max(0.5f, flat.magnitude);
            float y = d.y;
            Vector3 along = flat.sqrMagnitude > 1e-4f ? flat / flat.magnitude : Vector3.forward;
            float angle = Mathf.Clamp(Mathf.Atan2(y, x) * Mathf.Rad2Deg + SpellTiers.LobRise, 25f, 80f) * Mathf.Deg2Rad;
            float g = SpellTiers.LobGravity;
            float cos = Mathf.Cos(angle), denom = 2f * cos * cos * (x * Mathf.Tan(angle) - y);
            speed = denom > 1e-3f ? Mathf.Sqrt(g * x * x / denom) : SpellTiers.LobMaxSpeed;
            if (speed > SpellTiers.LobMaxSpeed)
            {
                speed = SpellTiers.LobMaxSpeed;
                angle = 45f * Mathf.Deg2Rad;
            }
            speed = Mathf.Max(speed, 1.5f);
            direction = (along * Mathf.Cos(angle) + Vector3.up * Mathf.Sin(angle)).normalized;
        }

        /// <summary>What the last aim ray met: the point, the surface's normal and its collider (null: nothing).</summary>
        Vector3 aimPoint, aimNormal;
        Collider aimCollider;

        /// <summary>
        /// Where an ice wall would stand for an aim that met <paramref name="point"/>: the floor (not a
        /// person, a wall or a ledge), no further than SpellTiers.IceWallReach from your feet and roughly at
        /// their height -- and never closer than IceWallMinDistance, or it would come up through you.
        /// </summary>
        bool WallSpot(Vector3 point, Vector3 normal, Collider surface, out Vector3 spot)
        {
            spot = point;
            if (surface == null || normal.y <= Projectile.FloorNormal) return false;
            if (surface.GetComponentInParent<Combat.Health>() != null || surface.GetComponentInParent<PlayerMotor>() != null
                || surface.GetComponentInParent<CastShield>() != null || surface.GetComponentInParent<IceWall>() != null)
                return false;

            Vector3 feet = transform.position;
            Vector3 flat = point - feet;
            flat.y = 0f;
            float d = flat.magnitude;
            // Reach is across the floor; the floor may be well below you -- off a wall top or a ledge
            // onto the ground under it (19 Oct) -- but not more than a little above.
            float drop = feet.y - point.y;
            if (d > SpellTiers.IceWallReach || drop < -1.5f || drop > SpellTiers.IceWallDrop) return false;
            // so far below that it cannot come up through you: right where you aimed
            if (d >= SpellTiers.IceWallMinDistance || drop > 2f) return true;

            Vector3 dir = d > 0.01f ? flat / d : new Vector3(transform.forward.x, 0f, transform.forward.z).normalized;
            Vector3 ground, n;
            Collider under;
            if (!GroundBelow(feet + dir * SpellTiers.IceWallMinDistance + Vector3.up * 1.5f, 3.5f, out ground, out n, out under)
                || n.y <= Projectile.FloorNormal || Mathf.Abs(ground.y - feet.y) > 1.5f) return false;
            spot = ground;
            return true;
        }

        /// <summary>How far up it is clear from <paramref name="from"/>, at most <paramref name="most"/>, looking through people and spells.</summary>
        static float Overhead(Vector3 from, float most)
        {
            float clear = most;
            foreach (RaycastHit h in Physics.RaycastAll(from, Vector3.up, most, ~0, QueryTriggerInteraction.Ignore))
            {
                Collider c = h.collider;
                if (c.GetComponentInParent<Combat.Health>() != null || c.GetComponentInParent<PlayerMotor>() != null
                    || c.GetComponentInParent<CastShield>() != null || c.GetComponentInParent<IceWall>() != null) continue;
                clear = Mathf.Min(clear, h.distance - 0.05f);
            }
            return Mathf.Max(0f, clear);
        }

        /// <summary>The map straight down from <paramref name="from"/>, looking through people and spells.</summary>
        static bool GroundBelow(Vector3 from, float depth, out Vector3 point, out Vector3 normal, out Collider surface)
        {
            point = from;
            normal = Vector3.up;
            surface = null;
            float nearest = float.MaxValue;
            foreach (RaycastHit h in Physics.RaycastAll(from, Vector3.down, depth, ~0, QueryTriggerInteraction.Ignore))
            {
                Collider c = h.collider;
                if (c.GetComponentInParent<Combat.Health>() != null || c.GetComponentInParent<PlayerMotor>() != null
                    || c.GetComponentInParent<CastShield>() != null || c.GetComponentInParent<IceWall>() != null) continue;
                if (h.distance < nearest) { nearest = h.distance; point = h.point; normal = h.normal; surface = c; }
            }
            return surface != null;
        }

        /// <summary>The spells that take a shape on the floor at your feet: ice a wall, fire a line.</summary>
        bool Placed(Spell spell) { return spell == ice || spell == fire; }

        /// <summary>
        /// What air aimed at <paramref name="point"/> does instead of flying. On the floor under your own
        /// feet -- closer than SpellTiers.LeapReach, about level with them, and with something to push off
        /// -- it is a leap. On the floor further out, as far as an ice wall reaches (the same rule,
        /// WallSpot), a vortex standing at <paramref name="spot"/>. False: it flies, as air always did.
        /// </summary>
        bool AirSpot(Vector3 point, Vector3 normal, Collider surface, out Vector3 spot, out bool leap)
        {
            leap = false;
            spot = point;
            if (surface == null || normal.y <= Projectile.FloorNormal) return false;

            Vector3 feet = transform.position;
            Vector3 flat = point - feet;
            flat.y = 0f;
            if (flat.magnitude < SpellTiers.LeapReach && Mathf.Abs(point.y - feet.y) <= 1f)
            {
                if (surface.GetComponentInParent<Combat.Health>() != null || surface.GetComponentInParent<PlayerMotor>() != null
                    || surface.GetComponentInParent<CastShield>() != null || surface.GetComponentInParent<IceWall>() != null)
                    return false;
                // in the air there is nothing to push off: the air goes down as a shot
                if (motor == null || !motor.HasFooting || motor.IsClimbing) return false;
                leap = true;
                spot = feet;
                return true;
            }
            return WallSpot(point, normal, surface, out spot);
        }

        /// <summary>
        /// While holding air: what it would do if sent now -- CastData.Vortex (and where it would stand),
        /// CastData.Leap, or CastData.Thrown. For the word on the card and the ring on the floor.
        /// </summary>
        public byte AirPreview(out Vector3 spot)
        {
            spot = Vector3.zero;
            if (!holding || heldSpell != air || cam == null) return CastData.Thrown;
            RaycastHit hit;
            if (!CastShield.AimRay(cam.AimOrigin, cam.AimDirection, 200f, transform, out hit)) return CastData.Thrown;
            bool leap;
            if (!AirSpot(hit.point, hit.normal, hit.collider, out spot, out leap)) return CastData.Thrown;
            return leap ? CastData.Leap : CastData.Vortex;
        }

        /// <summary>
        /// The owner's side of a leap. The body is this machine's to move, so it is thrown here and now:
        /// the way the keys are asking to go, lower and further -- or, with none held, straight up. Everyone
        /// else is sent the cast for the gust at the feet.
        /// </summary>
        void CastLeap(Spell spell, CastQuality quality)
        {
            int tier = SpellTiers.Of(quality);
            Vector3 feet = transform.position;
            Vector3 way = motor.Wish;
            if (way.sqrMagnitude < 0.04f && motor.Run.magnitude >= SpellTiers.LeapMoving) way = motor.Run;
            way.y = 0f;
            bool moving = way.sqrMagnitude >= 0.04f;
            Vector3 along = moving ? way.normalized * SpellTiers.LeapAlong[tier] : Vector3.zero;
            motor.Leap(along, moving ? SpellTiers.LeapRunUp[tier] : SpellTiers.LeapUp[tier]);

            CastData data = new CastData
            {
                Spell = IndexOf(spell),
                Quality = (byte)quality,
                Muzzle = Muzzle(),
                Direction = moving ? way.normalized : transform.forward,
                Feet = feet,
                SentAt = Networked ? Unity.Netcode.NetworkManager.Singleton.ServerTime.Time : 0.0,
                LeftHand = LeftHanded,
                Form = CastData.Leap,
                Target = feet
            };
            if (Networked) net.RequestCast(data);
            else SpawnCast(data, true);
        }

        /// <summary>
        /// While holding ice or fire: where it would take shape on the floor if sent now -- a wall of ice, a
        /// line of fire -- with the size of what it covers on the ground, for the outline the marker draws
        /// and the word by its name, so it is never a surprise. False if it would fly.
        /// <paramref name="length"/> runs across the aim, <paramref name="depth"/> along it.
        /// </summary>
        public bool PlacePreview(out Vector3 spot, out Vector3 facing, out float length, out float depth)
        {
            spot = Vector3.zero;
            facing = transform.forward;
            length = depth = 0f;
            if (!holding || !Placed(heldSpell) || cam == null) return false;
            RaycastHit hit;
            if (!CastShield.AimRay(cam.AimOrigin, cam.AimDirection, 200f, transform, out hit)) return false;
            if (!WallSpot(hit.point, hit.normal, hit.collider, out spot)) return false;
            facing = spot - transform.position;
            facing.y = 0f;
            if (facing.sqrMagnitude < 0.0001f) facing = transform.forward;
            int tier = SpellTiers.Of(heldQuality);
            if (heldSpell == fire)
            {
                length = SpellTiers.FireLineLength[tier];
                depth = SpellTiers.FireLineWidth;
            }
            else
            {
                length = SpellTiers.IceWallWidth[tier];
                depth = SpellTiers.IceWallThickness;
            }
            // fitted to the floor exactly as the wall or line itself will be (Placement)
            Placement.Fit(spot, facing, length, out spot, out length);
            return true;
        }

        /// <summary>
        /// The owner's side of a spell that stands on the floor instead of flying -- an ice wall, a fire
        /// line, a vortex (<paramref name="form"/>): where it stands, packed up like any other cast.
        /// </summary>
        void CastWall(Spell spell, Vector3 spot, CastQuality quality, byte form = CastData.Wall)
        {
            Vector3 flat = spot - transform.position;
            flat.y = 0f;
            CastData data = new CastData
            {
                Spell = IndexOf(spell),
                Quality = (byte)quality,
                Muzzle = Muzzle(),
                Direction = flat.sqrMagnitude > 0.0001f ? flat.normalized : transform.forward,
                Feet = transform.position,
                SentAt = Networked ? Unity.Netcode.NetworkManager.Singleton.ServerTime.Time : 0.0,
                LeftHand = LeftHanded,
                Form = form,
                Target = spot
            };
            if (Networked) net.RequestCast(data);
            else SpawnCast(data, true);
        }

        /// <summary>The camera sits over the left shoulder, so spells go from the left hand.</summary>
        bool LeftHanded { get { return cam != null && cam.LeftShoulder; } }

        /// <summary>
        /// Where a spell leaves from: the throwing hand, on the side the camera looks past -- the right
        /// by default, the left after a click of the mouse wheel. Not the middle of the chest: the
        /// crosshair sits off to that side, and a shot starting from the chest crosses the line of sight.
        /// </summary>
        Vector3 Muzzle()
        {
            float hand = LeftHanded ? -1f : 1f;
            return transform.position + Vector3.up * 1.35f + transform.forward * 0.5f + transform.right * (HandOffset * hand);
        }

        /// <summary>How far out to the side the throwing hand is, in metres.</summary>
        const float HandOffset = 0.35f;

        /// <summary>
        /// Aim from the muzzle at whatever the camera centre is looking at, not straight down camera
        /// forward. The camera sits half a metre off the shoulder, so those are different lines, and
        /// firing along the second one makes close-range casts visibly miss the crosshair.
        /// </summary>
        Vector3 ResolveAim(out Vector3 from)
        {
            Vector3 origin = cam.AimOrigin;
            Vector3 forward = cam.AimDirection;

            RaycastHit hit;
            bool met = CastShield.AimRay(origin, forward, 200f, transform, out hit);
            Vector3 target = met ? hit.point : origin + forward * 200f;
            aimPoint = target;
            aimNormal = met ? hit.normal : Vector3.zero;
            aimCollider = met ? hit.collider : null;

            // The hand is not where the eye is. Aimed past the edge of a pillar, the camera sees round
            // it while the line from the hand still runs into it -- the shot stopped on the pillar with
            // the crosshair plainly beside it. When the hand's line is blocked well short of what the
            // crosshair is on, the spell leaves from the camera's line instead, level with the hand:
            // a few tens of centimetres off, and it goes exactly where the crosshair says.
            from = Muzzle();
            if (BlockedShort(from, target))
            {
                Vector3 onSight = origin + forward * Mathf.Max(0f, Vector3.Dot(from - origin, forward));
                if (!BlockedShort(onSight, target)) from = onSight;
            }

            Vector3 dir = target - from;
            return dir.sqrMagnitude < 0.01f ? forward : dir.normalized;
        }

        /// <summary>Whether a spell's core from <paramref name="a"/> would hit the map more than a metre
        /// short of <paramref name="b"/>. People and barriers do not count: hitting those is the point.</summary>
        bool BlockedShort(Vector3 a, Vector3 b)
        {
            Vector3 d = b - a;
            float length = d.magnitude;
            if (length < 1.5f) return false;
            foreach (RaycastHit h in Physics.SphereCastAll(a, 0.12f, d / length, length - 1f, ~0, QueryTriggerInteraction.Ignore))
            {
                Collider c = h.collider;
                if (c.transform.IsChildOf(transform)) continue;
                if (c.GetComponentInParent<Combat.Health>() != null || c.GetComponentInParent<PlayerMotor>() != null
                    || c.GetComponentInParent<CastShield>() != null) continue;
                return true;
            }
            return false;
        }

        // ---------------------------------------------------------------- reporting

        void Announce(string text)
        {
            lastResult = text;
            lastResultTime = Time.time;
        }

        /// <summary>
        /// The one line the player actually reads. Everything else on screen is diagnostics for us.
        ///
        /// It answers "what did I just make", which is the question the whole draw phase leaves open --
        /// you watched a shape form, and until this appears you do not know whether the game agreed
        /// with you about what it was.
        /// </summary>
        void Headline(string text, Color colour, float seconds = 2f)
        {
            headline = text;
            headlineColour = colour;
            headlineUntil = Time.time + seconds;
            headlineSeconds = seconds;
        }

        float headlineSeconds = 2f;

        public static readonly Color FailColour = new Color(0.72f, 0.72f, 0.76f);

        void LogCast(RecognitionResult r, CastQuality quality, StrokeMetrics metrics)
        {
            if (!logCasts) return;
            CastLog.Record(practiceTarget, ResolveGestureId(r) ?? r.Name, r.Excess, r.Margin, quality,
                           Time.time - castStartedAt, strokeLength, stroke.Count, movedWhileCasting, metrics);
        }

        GUIStyle cardName, cardTier, cardState, cardSmall, keyCap, bannerStyle;
        float cooldownSeen;          // the longest wait seen on the spell in hand, for the sweep over its rune
        Spell cooldownOf;

        /// <summary>Training (or offline): the calibration aids are shown; in a game with others they are not.</summary>
        static bool Training
        {
            get
            {
                NetSession session = NetSession.Instance;
                return session == null || session.Current == NetSession.Mode.Training || session.Current == NetSession.Mode.None;
            }
        }

        void ReadoutStyles()
        {
            if (cardName != null) return;
            cardName = new GUIStyle(GUI.skin.label) { fontSize = 26, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
            cardTier = new GUIStyle(GUI.skin.label) { fontSize = 34, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            cardState = new GUIStyle(GUI.skin.label) { fontSize = 13, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            cardSmall = new GUIStyle(GUI.skin.label) { fontSize = 12, alignment = TextAnchor.MiddleLeft };
            keyCap = new GUIStyle(GUI.skin.label) { fontSize = 11, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            bannerStyle = new GUIStyle(GUI.skin.label) { fontSize = 24, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
        }

        /// <summary>
        /// Top left: the spell in hand as a card -- its rune glowing in its colour (darkened and swept while
        /// it cools down), its name, its tier on a badge with pips, and what it is doing: READY, the
        /// seconds left, LOCKED, QUEUED, and LINE / WALL when it is going on the floor. A tier III drains
        /// along the bottom of the card. With nothing in hand, what just happened (SENT, FIZZLE, NOT
        /// READY) slides in as a banner and fades. In training, the last reading of a rune under it.
        /// </summary>
        void OnGUI()
        {
            if (IsBot) return;      // a bot has no screen
            if (Event.current.type != EventType.Repaint) return;
            ReadoutStyles();

            float s = Mathf.Clamp(Screen.height / 1000f, 0.85f, 1.3f);
            Matrix4x4 keep = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));

            const float X = 14f, Y = 12f;
            if (holding && heldSpell != null) HeldCard(X, Y);
            else if (Time.time < headlineUntil) Banner(X, Y);
            if (HangingRune.Pointed != null) RuneHint(HangingRune.Pointed, Screen.width * 0.5f / s, Screen.height * 0.5f / s + 44f);

            if (Training && logCasts) Diagnostics(X, Y + 128f);

            GUI.matrix = keep;
        }

        /// <summary>The colour a tier is shown in: I a dull grey, II silver-blue, III gold.</summary>
        static Color TierColour(int tier)
        {
            return tier >= 3 ? MenuArt.Gold : tier == 2 ? new Color(0.72f, 0.84f, 1f) : new Color(0.62f, 0.62f, 0.66f);
        }

        void HeldCard(float x, float y)
        {
            const float W = 360f, H = 84f;
            int tier = SpellTiers.Of(heldQuality);
            float wait = CooldownLeft(heldSpell);
            float locked = LockLeft(heldSpell);
            Color c = heldSpell.colour;
            float now = Time.time;
            bool ready = wait <= 0f;

            if (cooldownOf != heldSpell || wait <= 0f) { cooldownOf = heldSpell; cooldownSeen = 0f; }
            cooldownSeen = Mathf.Max(cooldownSeen, wait);

            Vector3 placeAt, placeFacing;
            float placeLength, placeDepth;
            bool placed = PlacePreview(out placeAt, out placeFacing, out placeLength, out placeDepth);

            // the card
            Rect card = new Rect(x, y, W, H);
            float breathe = ready ? 0.5f + 0.5f * Mathf.Sin(now * 3f) : 0f;
            MenuArt.Glow(new Vector2(x + 42f, y + H * 0.5f), 150f, new Color(c.r, c.g, c.b, (ready ? 0.12f + 0.06f * breathe : 0.05f)));
            MenuArt.RoundRect(new Rect(x, y + 4f, W, H), new Color(0f, 0f, 0f, 0.35f), 14f);
            MenuArt.RoundRect(card, new Color(0.045f, 0.05f, 0.072f, 0.86f), 14f);
            Color edge = ready ? new Color(c.r, c.g, c.b, 0.45f + 0.3f * breathe) : new Color(0.6f, 0.6f, 0.65f, 0.35f);
            if (tier >= 3)
            {
                // a perfect rune owns the card: gold round it, glowing
                float shine = 0.5f + 0.5f * Mathf.Sin(now * 5f);
                MenuArt.Glow(card.center, W * 1.15f, new Color(MenuArt.Gold.r, MenuArt.Gold.g, MenuArt.Gold.b, 0.1f + 0.06f * shine));
                edge = Color.Lerp(edge, MenuArt.Gold, 0.65f);
                MenuArt.RoundRect(MenuArt.Grow(card, 3f), new Color(MenuArt.Gold.r, MenuArt.Gold.g, MenuArt.Gold.b, 0.25f + 0.25f * shine), 17f, 1.2f);
            }
            MenuArt.RoundRect(card, edge, 14f, tier >= 3 ? 2f : 1.4f);

            // the rune, dimmed and swept from the top while it cools down
            Rect plate = new Rect(x + 12f, y + 12f, 60f, 60f);
            MenuArt.RoundRect(plate, new Color(0.025f, 0.03f, 0.045f, 0.95f), 10f);
            MenuArt.RoundRect(plate, new Color(c.r, c.g, c.b, ready ? 0.7f : 0.3f), 10f, 1.3f);
            Texture2D rune = RuneIcons.Get(heldSpell.gesture, c, 64);
            if (rune != null)
            {
                GUI.color = new Color(1f, 1f, 1f, ready ? 1f : 0.4f);
                GUI.DrawTexture(MenuArt.Grow(plate, -6f), rune);
                GUI.color = Color.white;
            }
            if (!ready && cooldownSeen > 0f)
            {
                float share = Mathf.Clamp01(wait / cooldownSeen);
                MenuArt.RoundRect(new Rect(plate.x + 2f, plate.y + 2f, plate.width - 4f, (plate.height - 4f) * share),
                                  new Color(0f, 0f, 0f, 0.55f), 8f);
            }

            // the name and the tier
            float nx = plate.xMax + 14f;
            MenuArt.GlowText(new Rect(nx, y + 8f, 180f, 34f), heldSpell.displayName, cardName,
                             ready ? c : Color.Lerp(c, Color.grey, 0.55f), ready ? 0.7f : 0f);
            float nameW = cardName.CalcSize(new GUIContent(heldSpell.displayName)).x;

            // how well it was drawn, in words, after the name
            Color tc = TierColour(tier);
            string quality = tier >= 3 ? "PERFECT" : tier == 2 ? "CLEAN" : "WEAK";
            cardSmall.normal.textColor = tc;
            GUI.Label(new Rect(nx + nameW + 10f, y + 16f, 90f, 20f), quality, cardSmall);

            // the tier, big, on its own plate at the right: grey I, silver II, gold III glowing
            Rect tb = new Rect(x + W - 74f, y + 10f, 62f, 64f);
            if (tier >= 3) MenuArt.Glow(tb.center, 150f, new Color(tc.r, tc.g, tc.b, 0.22f + 0.12f * Mathf.Sin(now * 6f)));
            MenuArt.RoundRect(tb, new Color(tc.r * 0.16f, tc.g * 0.16f, tc.b * 0.16f, 0.96f), 10f);
            MenuArt.RoundRect(tb, new Color(tc.r, tc.g, tc.b, tier >= 3 ? 1f : tier == 2 ? 0.7f : 0.45f), 10f, tier >= 3 ? 2f : 1.3f);
            keyCap.normal.textColor = new Color(tc.r, tc.g, tc.b, 0.75f);
            GUI.Label(new Rect(tb.x, tb.y + 3f, tb.width, 14f), "TIER", keyCap);
            MenuArt.GlowText(new Rect(tb.x, tb.y + 14f, tb.width, 46f), SpellTiers.Roman(tier), cardTier, tc, tier >= 3 ? 1.2f : 0f);
            // pips: one per tier, filled up to this one
            for (int i = 0; i < 3; i++)
            {
                Rect pip = new Rect(tb.center.x - 12.5f + i * 9f, tb.yMax - 9f, 6f, 4f);
                MenuArt.RoundRect(pip, i < tier ? tc : new Color(1f, 1f, 1f, 0.15f), 2f);
            }

            // what it is doing
            float sx = nx, sy = y + 48f;
            if (ready) sx = Chip(sx, sy, "READY", new Color(0.55f, 1f, 0.6f));
            else if (locked > 0f) sx = Chip(sx, sy, "LOCKED  " + wait.ToString("0.0") + " s", new Color(1f, 0.4f, 0.35f));
            else sx = Chip(sx, sy, wait.ToString("0.0") + " s", new Color(0.75f, 0.78f, 0.85f));
            if (!ready && sendQueued) sx = Chip(sx, sy, "QUEUED", MenuArt.Gold);
            if (placed) sx = Chip(sx, sy, heldSpell == fire ? "LINE" : "WALL", MenuArt.Gold);
            else if (heldSpell == air)
            {
                Vector3 airAt;
                byte airForm = AirPreview(out airAt);
                if (airForm == CastData.Vortex) sx = Chip(sx, sy, "VORTEX", MenuArt.Gold);
                else if (airForm == CastData.Leap) sx = Chip(sx, sy, "LEAP", MenuArt.Gold);
            }

            // a tier III runs down to II, along the bottom of the card
            if (tier >= 3)
            {
                float left = Mathf.Clamp01((heldTopTierUntil - now) / SpellTiers.TopTierHold);
                Rect track = new Rect(x + 12f, y + H - 7f, W - 96f, 3f);
                MenuArt.RoundRect(track, new Color(0f, 0f, 0f, 0.5f), 1.5f);
                MenuArt.RoundRect(new Rect(track.x, track.y, Mathf.Max(3f, track.width * left), track.height),
                                  Color.Lerp(c, Color.white, 0.4f), 1.5f);
            }

            // how to let it go
            float kx = x + 4f, ky = y + H + 8f;
            kx = Key(kx, ky, "LMB") + 4f;
            cardSmall.normal.textColor = new Color(1f, 1f, 1f, 0.7f);
            GUI.Label(new Rect(kx, ky, 40f, 18f), "send", cardSmall);
            kx += 44f;
            kx = Key(kx, ky, "RMB") + 4f;
            GUI.Label(new Rect(kx, ky, 40f, 18f), "drop", cardSmall);
        }

        readonly List<string> hintRunes = new List<string>();
        HangingRune hintFor;

        /// <summary>
        /// Under the crosshair while it is on a rune hanging in the air: the button that goes on with it, and what
        /// it could become -- grey for one that could not be made now (its cooldown, if the rune is one's own, or a lock).
        /// </summary>
        void RuneHint(HangingRune r, float centre, float y)
        {
            if (hintFor != r) { hintFor = r; RuneSegments.CouldBecome(r.Corners, hintRunes); }
            const string Text = "finish the rune";
            bool foreign = r.Author != Me;
            float textW = cardSmall.CalcSize(new GUIContent(Text)).x;
            float keyW = Mathf.Max(22f, keyCap.CalcSize(new GUIContent("LMB")).x + 10f);
            float x = centre - (keyW + 6f + textW) * 0.5f;
            MenuArt.RoundRect(new Rect(x - 8f, y - 4f, keyW + 6f + textW + 18f, 26f), new Color(0.045f, 0.05f, 0.072f, 0.82f), 13f);
            x = Key(x, y, "LMB", true) + 6f;
            cardSmall.normal.textColor = new Color(1f, 1f, 1f, 0.9f);
            GUI.Label(new Rect(x, y, textW + 4f, 18f), Text, cardSmall);

            int n = Mathf.Min(hintRunes.Count, 4);
            float w = 0f;
            for (int i = 0; i < n; i++) w += cardState.CalcSize(new GUIContent(SpellFor(hintRunes[i]).displayName)).x + 24f;
            x = centre - (w - 6f) * 0.5f;
            for (int i = 0; i < n; i++)
            {
                Spell spell = SpellFor(hintRunes[i]);
                bool able = BlockLeft(spell, foreign) <= SpellTiers.QueueWindow;
                x = Chip(x, y + 28f, spell.displayName, able ? spell.colour : new Color(0.5f, 0.5f, 0.54f));
            }
        }

        /// <summary>A small pill with a word on it, in a colour; returns where the next one goes.</summary>
        float Chip(float x, float y, string text, Color c)
        {
            float w = cardState.CalcSize(new GUIContent(text)).x + 18f;
            Rect r = new Rect(x, y, w, 22f);
            MenuArt.RoundRect(r, new Color(c.r * 0.2f, c.g * 0.2f, c.b * 0.2f, 0.9f), 11f);
            MenuArt.RoundRect(r, new Color(c.r, c.g, c.b, 0.75f), 11f, 1.2f);
            cardState.normal.textColor = c;
            GUI.Label(r, text, cardState);
            return x + w + 6f;
        }

        /// <summary>A key cap -- a mouse button, an F key.</summary>
        float Key(float x, float y, string key, bool lit = false)
        {
            float w = Mathf.Max(22f, keyCap.CalcSize(new GUIContent(key)).x + 10f);
            Rect r = new Rect(x, y, w, 18f);
            MenuArt.RoundRect(new Rect(r.x, r.y + 2f, r.width, r.height), new Color(0f, 0f, 0f, 0.5f), 4f);
            MenuArt.RoundRect(r, lit ? new Color(0.32f, 0.25f, 0.1f, 0.95f) : new Color(0.16f, 0.17f, 0.21f, 0.95f), 4f);
            MenuArt.RoundRect(r, lit ? MenuArt.Gold : new Color(1f, 1f, 1f, 0.25f), 4f, 1f);
            keyCap.normal.textColor = lit ? MenuArt.Gold : new Color(1f, 1f, 1f, 0.85f);
            GUI.Label(r, key, keyCap);
            return x + w;
        }

        /// <summary>What just happened, sliding in from the left and fading out.</summary>
        void Banner(float x, float y)
        {
            float age = Time.time - (headlineUntil - headlineSeconds);
            float left = headlineUntil - Time.time;
            float a = Mathf.Clamp01(age / 0.12f) * Mathf.Clamp01(left / 0.35f);
            float slide = (1f - Mathf.Clamp01(age / 0.18f)) * -24f;
            float w = bannerStyle.CalcSize(new GUIContent(headline)).x + 44f;
            Rect r = new Rect(x + slide, y, w, 50f);
            Color c = headlineColour;
            MenuArt.RoundRect(new Rect(r.x, r.y + 4f, r.width, r.height), new Color(0f, 0f, 0f, 0.35f * a), 12f);
            MenuArt.RoundRect(r, new Color(0.045f, 0.05f, 0.072f, 0.86f * a), 12f);
            MenuArt.RoundRect(r, new Color(c.r, c.g, c.b, 0.4f * a), 12f, 1.2f);
            MenuArt.RoundRect(new Rect(r.x + 10f, r.y + 12f, 4f, r.height - 24f), new Color(c.r, c.g, c.b, a), 2f);
            MenuArt.GlowText(new Rect(r.x + 24f, r.y, w, r.height), headline, bannerStyle, new Color(c.r, c.g, c.b, a), 0.5f * a);
        }

        /// <summary>
        /// Training only: the last reading of a rune. (The practice keys -- F1-F5, F8 to name the rune being
        /// practised for the cast log, F7 to swap the reader -- still work, but are no longer spelled out
        /// on the screen: 22 Oct, not wanted there.)
        /// </summary>
        void Diagnostics(float x, float y)
        {
            if (Time.time - lastResultTime > 2.5f || lastResult.Length == 0) return;
            float w = cardSmall.CalcSize(new GUIContent(lastResult)).x + 20f;
            Rect r = new Rect(x, y, w, 22f);
            MenuArt.RoundRect(r, new Color(0f, 0f, 0f, 0.45f), 11f);
            cardSmall.normal.textColor = new Color(1f, 1f, 1f, 0.75f);
            GUI.Label(new Rect(r.x + 10f, r.y, w, r.height), lastResult, cardSmall);
        }
    }
}
