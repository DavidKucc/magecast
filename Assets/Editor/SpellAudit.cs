using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using MageCast.Combat;
using MageCast.Gestures;
using UnityEditor;
using UnityEngine;

namespace MageCast.EditorTools
{
    /// <summary>
    /// Every spell at every tier against everything it can meet -- a person, a wall, the floor, a barrier, a
    /// dome, an ice wall, a vortex, every kind of patch -- measured and held against what MECHANIKA.md says.
    /// Run it in play mode in training (any map): Tools > Arena > Audit Spells. The report goes to the console
    /// and to Library/SpellAudit.txt.
    ///
    /// It builds its own bare stage far off the map, so the map cannot get in the way, puts the player and two
    /// bots (their brains off) on it, and steps the game frame by frame at a fixed rate: the same run gives
    /// the same numbers. Health is a thousand for its duration, so a big hit is measured and nobody dies.
    ///
    /// "ok" / "FAIL" is against the document; "info" is a number the document does not promise.
    /// </summary>
    public static partial class SpellAudit
    {
        public const string ReportPath = "Library/SpellAudit.txt";

        static readonly Vector3 Stage = new Vector3(420f, 0f, 0f);
        const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

        static float dt = 1f / 60f;
        static PlayerNet me, foe, third;
        static readonly List<GameObject> props = new List<GameObject>();
        static readonly StringBuilder report = new StringBuilder();
        static int passed, failed;

        const byte Fire = GestureCaster.FireId, Ice = GestureCaster.IceId, Bolt = GestureCaster.LightningId,
                   Air = GestureCaster.AirId, Earth = GestureCaster.EarthId, Ward = GestureCaster.BarrierId;

        static readonly Dictionary<byte, string> Names = new Dictionary<byte, string>
        { { Fire, "fire" }, { Ice, "ice" }, { Bolt, "lightning" }, { Air, "air" }, { Earth, "earth" }, { Ward, "barrier" } };

        [MenuItem("Tools/Arena/Audit Spells")]
        public static void Run() { Start(null); }

        // ---------------------------------------------------------------- running it
        //
        // In slices, one per editor update, never in one go: everything the stepped frames let go of is only
        // freed once the editor's own loop comes round, and the whole audit in a single call took 18 GB.

        static readonly List<KeyValuePair<string, Action>> queue = new List<KeyValuePair<string, Action>>();
        static string reportFile;
        static long startedAt;

        public static bool Running { get { return queue.Count > 0; } }

        /// <summary>Starts it and returns at once; the report is in <see cref="ReportPath"/> when it ends with "done".</summary>
        public static void Start(string group)
        {
            if (!EditorApplication.isPlaying || PlayerNet.Local == null) { Debug.LogWarning("[Spells] enter play mode with a player in an arena first"); return; }
            if (Running) { Debug.LogWarning("[Spells] already running"); return; }
            report.Length = 0;
            passed = failed = 0;
            startedAt = System.Diagnostics.Stopwatch.GetTimestamp();
            reportFile = group == null ? ReportPath : ReportPath.Replace(".txt", "_" + group + ".txt");
            File.WriteAllText(reportFile, "running\n");
            string[] want = group == null ? null : group.Split(',');
            Action<string, Action> add = (name, run) =>
            {
                if (want == null || Array.Exists(want, w => name.StartsWith(w))) queue.Add(new KeyValuePair<string, Action>(name, run));
            };
            foreach (byte spell in new[] { Fire, Ice, Bolt, Air, Earth }) { byte k = spell; add("direct " + Names[k], () => DirectHits(k)); }
            add("interrupt", Interrupts);
            foreach (byte spell in Attacks) { byte k = spell; add("same " + Names[k], () => SameElement(k)); }
            add("same other", OtherElement);
            add("same cases", SameElementCases);
            add("bait", BaitedInterrupts);
            foreach (byte spell in new[] { Fire, Ice, Bolt, Air, Earth, Ward }) { byte k = spell; add("hanging " + Names[k], () => WhatHangs(k)); }
            add("hanging when", HangingWhen);
            add("hanging taken", HangingTaken);
            add("hanging let go", HangingLetGo);
            add("hanging cooldowns", HangingCooldowns);
            add("hanging broken", HangingBroken);
            add("bots sharp", () => BotsAtIt(1f));
            add("bots dull", () => BotsAtIt(0f));
            add("speed", Speeds);
            for (int t = 1; t <= 3; t++) { int k = t; add("wall " + SpellTiers.Roman(k), () => Walls(k)); }
            foreach (string cover in new[] { "open", "a 1 m stone wall", "a barrier", "an ice wall" }) { string k = cover; add("cover " + k, () => BehindCover(k)); }
            add("floor", Floors);
            foreach (GroundEffect kind in new[] { GroundEffect.Burn, GroundEffect.Magma, GroundEffect.Shock, GroundEffect.Ice, GroundEffect.Water, GroundEffect.Mud, GroundEffect.Rubble, GroundEffect.Updraft })
            { GroundEffect k = kind; add("patch " + k, () => Standing(k)); }
            add("patch rest", Patches);
            foreach (GroundEffect kind in new[] { GroundEffect.Burn, GroundEffect.Ice, GroundEffect.Water, GroundEffect.Updraft, GroundEffect.Shock, GroundEffect.Rubble, GroundEffect.Mud, GroundEffect.Magma })
            { GroundEffect k = kind; add("combo " + k, () => Combinations(k)); }
            add("combo people", OnIce);
            foreach (byte spell in new[] { Fire, Ice, Bolt, Air, Earth }) { byte k = spell; add("barrier " + Names[k], () => Barriers(k)); }
            add("barrier stands", BarrierLife);
            add("icewall", IceWalls);
            add("icewall stands", IceWallLife);
            add("line", FireLines);
            add("vortex", Vortexes);
            add("placing", Placing);
            add("motor", Motor);
            add("gesture", Gestures);
            add("stairs", Stairs);
            add("world", OutOfTheWorld);
            foreach (int fps in new[] { 20, 30, 60, 144 }) { int k = fps; add("rate " + k, () => FrameRates(k)); }
            EditorApplication.update += Slice;
        }

        static void Slice()
        {
            if (!EditorApplication.isPlaying || queue.Count == 0) { Finish(EditorApplication.isPlaying ? "done" : "left play mode"); return; }
            if (UnityEngine.Profiling.Profiler.GetTotalReservedMemoryLong() > 6L << 30) { Finish("STOPPED: the editor is at 6 GB"); return; }
            KeyValuePair<string, Action> next = queue[0];
            queue.RemoveAt(0);

            bool wasPaused = EditorApplication.isPaused;
            float capture = Time.captureDeltaTime, fixedDt = Time.fixedDeltaTime;
            Vector3 home = PlayerNet.Local.transform.position;
            float homeYaw = PlayerNet.Local.transform.eulerAngles.y;
            EditorApplication.isPaused = true;
            Rate(60);
            List<Camera> dark = WalkAudit.Blind();
            World.MapEdge.Off = true;
            try
            {
                SetUp();
                if (Mathf.Abs(Time.deltaTime - dt) > 1e-4f) throw new Exception("a step is " + Time.deltaTime + " s, not " + dt);
                report.AppendLine("== " + next.Key);
                next.Value();
            }
            catch (Exception e)
            {
                report.AppendLine("  STOPPED: " + e);
                failed++;
            }
            finally
            {
                TearDown(home, homeYaw);
                foreach (Camera c in dark) if (c != null) c.enabled = true;
                World.MapEdge.Off = false;
                Time.captureDeltaTime = capture;
                Time.fixedDeltaTime = fixedDt;
                EditorApplication.isPaused = wasPaused;
            }
            File.WriteAllText(reportFile, "running, " + queue.Count + " parts to go\n" + report);
        }

        static void Finish(string how)
        {
            EditorApplication.update -= Slice;
            queue.Clear();
            double seconds = (System.Diagnostics.Stopwatch.GetTimestamp() - startedAt) / (double)System.Diagnostics.Stopwatch.Frequency;
            string all = "[Spells] " + how + ": " + passed + " ok, " + failed + " FAIL, in " + seconds.ToString("0") + " s\n" + report;
            File.WriteAllText(reportFile, all);
            Debug.Log(all);
        }

        // ---------------------------------------------------------------- the stage

        static void Rate(int fps)
        {
            // Stepped while paused, a frame is one fixed step long, whatever captureDeltaTime says.
            dt = 1f / fps;
            Time.fixedDeltaTime = dt;
            Time.captureDeltaTime = dt;
        }


        static void SetUp()
        {
            me = PlayerNet.Local;
            MatchDirector.RemoveBots();
            Step(2);
            MatchDirector.SpawnBot();
            MatchDirector.SpawnBot();
            foreach (PlayerNet p in PlayerNet.All)
            {
                if (!p.IsBot) continue;
                BotBrain brain = p.GetComponent<BotBrain>();
                if (brain != null) brain.enabled = false;
                if (foe == null || !foe.IsSpawned || !foe.IsBot) foe = p; else third = p;
            }
            foreach (PlayerNet p in new[] { me, foe, third }) MaxHealth(p, 1000f);

            GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "SpellAuditFloor";
            floor.transform.position = Stage + Vector3.down * 0.5f;
            floor.transform.localScale = new Vector3(120f, 1f, 120f);
            stageFloor = floor;
            Physics.SyncTransforms();
            Step(2);
        }

        static GameObject stageFloor;

        static void TearDown(Vector3 home, float homeYaw)
        {
            Rate(60);
            Clear();
            if (me != null)
            {
                MaxHealth(me, 100f);
                PlayerMotor m = me.GetComponent<PlayerMotor>();
                m.ScriptedMove = null;
                m.ScriptedYaw = null;
                m.ScriptedSprint = false;
                m.TeleportTo(home, homeYaw);
            }
            MatchDirector.RemoveBots();
            foe = third = null;
            if (stageFloor != null) UnityEngine.Object.DestroyImmediate(stageFloor);
            Step(2);
        }

        static void MaxHealth(PlayerNet p, float max)
        {
            Health h = p.GetComponent<Health>();
            typeof(Health).GetField("maxHealth", Hidden).SetValue(h, max);
            h.ResetToFull();
        }

        static void Step(int frames) { for (int i = 0; i < frames; i++) EditorApplication.Step(); }
        static void Seconds(float s) { Step(Mathf.Max(1, Mathf.RoundToInt(s / dt))); }

        /// <summary>Nothing left of the last trial: spells, patches, walls, states, and everybody back in place.</summary>
        static void Clear()
        {
            foreach (GameObject g in props) if (g != null) UnityEngine.Object.DestroyImmediate(g);
            props.Clear();
            Wipe<Projectile>(); Wipe<SpellZone>(); Wipe<IceWall>(); Wipe<CastShield>(); Wipe<FireLine>();
            Wipe<FireWave>(); Wipe<Vortex>(); Wipe<LandingMark>();
            foreach (PlayerNet p in new[] { me, foe, third })
            {
                if (p == null) continue;
                foreach (Component c in new Component[] { p.GetComponent<Burning>(), p.GetComponent<Wet>(), p.GetComponent<Frozen>() })
                    if (c != null) UnityEngine.Object.DestroyImmediate(c);
                GestureCaster hands = p.GetComponent<GestureCaster>();
                foreach (string f in new[] { "readyAt", "globalReadyAt", "lockedUntil" })
                    ((System.Collections.IDictionary)typeof(GestureCaster).GetField(f, Hidden).GetValue(hands)).Clear();
                if (hands.HeldTier > 0) typeof(GestureCaster).GetMethod("ClearHeld", Hidden).Invoke(hands, null);
                if (hands.BotDrawing) hands.Interrupt();
                hands.LoseSteady();
                PlayerMotor m = p.GetComponent<PlayerMotor>();
                m.ScriptedMove = Vector2.zero;
                m.ScriptedSprint = false;
                m.ScriptedYaw = 0f;
                typeof(PlayerMotor).GetField("slamArmedUntil", Hidden).SetValue(m, -99f);
                p.GetComponent<Health>().ResetToFull();
            }
            Wipe<HangingRune>();                    // last: a hand let go of puts one back
            Put(me, 0f, 0f, 0f);
            Put(foe, 0f, 6f, 180f);
            Put(third, 40f, 40f, 0f);
            Physics.SyncTransforms();
            Step(12);
            foreach (PlayerNet p in new[] { me, foe, third }) p.GetComponent<Health>().ResetToFull();
        }

        static void Wipe<T>() where T : Component
        {
            foreach (T t in UnityEngine.Object.FindObjectsOfType<T>()) UnityEngine.Object.DestroyImmediate(t.gameObject);
        }

        static void Put(PlayerNet p, float x, float z, float yaw, float y = 0f)
        {
            PlayerMotor m = p.GetComponent<PlayerMotor>();
            m.TeleportTo(Stage + new Vector3(x, y, z), yaw);
            m.ScriptedYaw = yaw;
        }

        static GameObject Box(float x, float y, float z, float sx, float sy, float sz, float pitch = 0f)
        {
            GameObject g = GameObject.CreatePrimitive(PrimitiveType.Cube);
            g.name = "SpellAuditBox";
            g.transform.position = Stage + new Vector3(x, y, z);
            g.transform.localScale = new Vector3(sx, sy, sz);
            g.transform.rotation = Quaternion.Euler(pitch, 0f, 0f);
            props.Add(g);
            Physics.SyncTransforms();
            return g;
        }

        // ---------------------------------------------------------------- casting and reading

        static readonly CastQuality[] Quality = { CastQuality.Fizzle, CastQuality.Weak, CastQuality.Clean, CastQuality.Perfect };

        static float Power(int tier) { return SpellTiers.Power[tier]; }

        static Vector3 At(float x, float y, float z) { return Stage + new Vector3(x, y, z); }

        /// <summary>Throws a spell from one point of the stage at another; earth by its own lob.</summary>
        static Projectile Throw(PlayerNet by, byte spell, int tier, Vector3 from, Vector3 to)
        {
            Vector3 dir = (to - from).normalized;
            float speed = 0f;
            if (spell == Earth) GestureCaster.Lob(from, to, out dir, out speed);
            int before = Projectile.Live.Count;
            by.GetComponent<GestureCaster>().SpawnCast(new CastData
            {
                Spell = spell, Quality = (byte)Quality[tier],
                Muzzle = from, Direction = dir, Feet = by.transform.position, Speed = speed
            }, true);
            return Projectile.Live.Count > before ? Projectile.Live[Projectile.Live.Count - 1] : null;
        }

        static void Stand(PlayerNet by, byte spell, int tier, Vector3 at, Vector3 facing, byte form)
        {
            by.GetComponent<GestureCaster>().SpawnCast(new CastData
            {
                Spell = spell, Quality = (byte)Quality[tier],
                Muzzle = by.transform.position + Vector3.up * 1.35f, Direction = facing.normalized,
                Feet = by.transform.position, Form = form, Target = at
            }, true);
        }

        static readonly Vector3 Hand = new Vector3(0f, 1.35f, 0.5f);
        static Vector3 Chest(PlayerNet p) { return p.GetComponent<Hurtbox>().Centre; }
        static float Hp(PlayerNet p) { return p.GetComponent<Health>().Current; }
        static PlayerMotor Body(PlayerNet p) { return p.GetComponent<PlayerMotor>(); }
        static Vector3 Local(PlayerNet p) { return p.transform.position - Stage; }

        static List<SpellZone> Zones()
        {
            var list = new List<SpellZone>();
            foreach (SpellZone z in (List<SpellZone>)typeof(SpellZone).GetField("all", Hidden).GetValue(null)) if (z != null) list.Add(z);
            return list;
        }

        static string ZoneList()
        {
            var parts = new List<string>();
            foreach (SpellZone z in Zones()) parts.Add(z.Effect + " r" + N(z.Radius) + " " + N(z.Remaining) + "s");
            return parts.Count == 0 ? "nothing" : string.Join(" + ", parts.ToArray());
        }

        static SpellZone Patch(GroundEffect kind, float x, float z, float radius = 2.5f, float life = 20f, PlayerNet by = null)
        {
            by = by ?? third;
            float strength = kind == GroundEffect.Burn ? 3f : kind == GroundEffect.Magma ? 4.8f : kind == GroundEffect.Ice ? 0.12f
                           : kind == GroundEffect.Updraft ? 9.4f : kind == GroundEffect.Mud ? SpellTiers.MudSlow : 0f;
            return SpellZone.Spawn(At(x, 0f, z), kind, radius, life, strength, Color.white, true, by.AttackerId, by.AttackerId);
        }

        static string N(float v) { return v.ToString(Mathf.Abs(v) >= 100f ? "0" : Mathf.Abs(v) >= 10f ? "0.0" : "0.00", CultureInfo.InvariantCulture); }

        static void Check(string name, string expected, string got, bool ok)
        {
            if (ok) passed++; else failed++;
            report.AppendLine((ok ? "  ok    " : "  FAIL  ") + name + ": " + got + (expected.Length > 0 ? "   (document: " + expected + ")" : ""));
        }

        static void Near(string name, float expected, float got, float tolerance, string unit = "")
        {
            Check(name, N(expected) + unit, N(got) + unit, Mathf.Abs(expected - got) <= tolerance);
        }

        static void Info(string name, string got) { report.AppendLine("  info  " + name + ": " + got); }

        // ---------------------------------------------------------------- a person

        static void DirectHits(byte spell)
        {
                for (int tier = 1; tier <= 3; tier++)
                {
                    Clear();
                    float from = Hp(foe);
                    GestureCaster hands = foe.GetComponent<GestureCaster>();
                    Spell theirs = hands.SpellByIndex(spell == Fire ? Ice : Fire);      // the same element would swallow it ("same")
                    hands.BotBeginDraw();
                    hands.BotFinishDraw(theirs, CastQuality.Perfect);
                    int held = hands.HeldTier;
                    Vector3 stood = Local(foe);
                    Put(third, 0f, 10f, 0f);                       // within the chain's 6 m, out of every blast
                    float third0 = Hp(third);
                    Step(2);

                    Throw(me, spell, tier, At(Hand.x, Hand.y, Hand.z), Chest(foe));
                    float slowest = 1f, slowFor = 0f, struckAt = -1f, hit = 0f;
                    int heldAfter = held;
                    for (float t = 0f; t < 4.5f; t += dt)
                    {
                        Step(1);
                        if (struckAt < 0f && (Hp(foe) < from || (Local(foe) - stood).magnitude > 0.02f))
                        {
                            struckAt = t;
                            hit = from - Hp(foe);
                            heldAfter = hands.HeldTier;
                        }
                        float s = Body(foe).CurrentSlow;
                        if (s < 1f) slowFor += dt;
                        slowest = Mathf.Min(slowest, s);
                    }
                    string who = Names[spell] + " " + SpellTiers.Roman(tier);
                    float baseDamage = foe.GetComponent<GestureCaster>().SpellByIndex(spell).damage;
                    Near(who + " hit", baseDamage * Power(tier) * Health.DamageScale, hit, 0.6f);
                    float burn = from - Hp(foe) - hit;
                    if (spell == Fire && tier >= 2)
                        Near(who + " burn after it", SpellTiers.BurnPerSecond * SpellTiers.BurnSeconds * Power(tier) * Health.DamageScale, burn, 0.3f);
                    else if (Mathf.Abs(burn) > 0.05f) Info(who + " damage after the hit", N(burn));
                    Check(who + " knocks the spell in hand down a tier", "III -> II", SpellTiers.Roman(held) + " -> " + (heldAfter == 0 ? "-" : SpellTiers.Roman(heldAfter)),
                          heldAfter == held - 1);

                    if (spell == Ice)
                    {
                        Near(who + " slows to", tier >= 3 ? 0f : 0.5f, slowest, 0.01f);
                        Near(who + " for", tier >= 3 ? 0.6f : 1.2f, slowFor, 0.04f, " s");
                    }
                    else if (spell == Earth && tier >= 3) Near(who + " knocks down for", SpellTiers.QuakeStagger, slowFor, 0.04f, " s");
                    else if (slowFor > 0f) Info(who + " slow", N(slowest) + " for " + N(slowFor) + " s");

                    float moved = (Local(foe) - stood).magnitude;
                    if (spell == Air) Info(who + " carries", N(moved) + " m");
                    else if (moved > 0.05f) Info(who + " moves them", N(moved) + " m");

                    float chained = third0 - Hp(third);
                    if (spell == Bolt)
                        Near(who + " jumps to the next", tier >= 2 ? baseDamage * 0.5f * Power(tier) * Health.DamageScale : 0f, chained, 0.4f);
                    else if (chained > 0.05f) Info(who + " also hurts somebody 4 m behind", N(chained));
                    string left = ZoneList();
                    if (left != "nothing") Info(who + " leaves", left);
                }

        }

        /// <summary>Air knocks a rune out of the hand and locks its element.</summary>
        static void Interrupts()
        {
            for (int tier = 1; tier <= 3; tier++)
            {
                Clear();
                GestureCaster hands = foe.GetComponent<GestureCaster>();
                hands.BotBeginDraw();
                Vector2[] rune = GestureTemplates.Corners(GestureTemplates.Kenaz);
                for (int i = 0; i <= 20; i++)
                {
                    float along = i / 20f * (rune.Length - 1);
                    int k = Mathf.Min(Mathf.FloorToInt(along), rune.Length - 2);
                    hands.BotStrokePoint(Vector2.Lerp(rune[k], rune[k + 1], along - k) * 0.16f);
                }
                Throw(me, Air, tier, At(Hand.x, Hand.y, Hand.z), Chest(foe));
                Seconds(0.6f);
                Check("air " + SpellTiers.Roman(tier) + " knocks out a drawn fire rune and locks fire", "locked 3.5 s",
                      (hands.BotDrawing ? "still drawing" : "out of the hand") + ", fire locked " + N(hands.LockLeft(hands.SpellByIndex(Fire))) + " s more",
                      !hands.BotDrawing && hands.LockLeft(hands.SpellByIndex(Fire)) > 2.5f);
            }
        }

        static void Speeds()
        {
            float[,] expected = { { 34f, 26f }, { 24f, 17f }, { 52f, 44f }, { 38f, 30f } };
            byte[] spells = { Fire, Ice, Bolt, Air };
            for (int s = 0; s < spells.Length; s++)
                for (int tier = 1; tier <= 3; tier++)
                {
                    Clear();
                    Projectile p = Throw(me, spells[s], tier, At(0f, 1.35f, 0.5f), At(-30f, 1.35f, 0.5f));
                    Near(Names[spells[s]] + " " + SpellTiers.Roman(tier) + " speed", expected[s, tier == 1 ? 0 : 1], p != null ? p.Velocity.magnitude : 0f, 0.1f, " m/s");
                }
            foreach (float d in new[] { 4f, 8f, 12f, 18f })
            {
                Clear();
                Put(foe, 30f, 30f, 0f);
                Projectile p = Throw(me, Earth, 1, At(Hand.x, Hand.y, Hand.z), At(0f, 0f, d));
                float t = 0f;
                Vector3 last = p.transform.position;
                while (p != null && !p.Finished && t < 4f) { last = p.transform.position; Step(1); t += dt; }
                Info("earth to " + N(d) + " m", "flies " + N(t) + " s, lands " + N(last.z - Stage.z - d) + " m off (last seen a frame before)");
            }
        }

        // ---------------------------------------------------------------- walls

        static void Walls(int tier)
        {
            {
                string t = SpellTiers.Roman(tier);
                // straight at a wall, somebody standing a metre to the side of where it lands and a metre out
                foreach (byte spell in new[] { Fire, Ice, Bolt, Air, Earth })
                {
                    Clear();
                    Box(0f, 2f, 8.5f, 10f, 4f, 1f);
                    Put(foe, 1f, 7.2f, 180f);
                    Step(2);
                    Vector3 stood = Local(foe);
                    float hp = Hp(foe);
                    Throw(me, spell, tier, At(0f, 1.35f, 0.5f), At(0f, 1.2f, 8f));
                    Seconds(2.5f);
                    Vector3 moved = Local(foe) - stood;
                    Info(Names[spell] + " " + t + " into a wall 1 m beside somebody", "damage " + N(hp - Hp(foe)) + ", moved " + N(moved.x) + "/" + N(moved.z)
                         + " (z- is away from the wall), left " + ZoneList());
                }

                // the bounce: 45 degrees into the wall, somebody on the way out
                Clear();
                Box(0f, 2f, 8.5f, 12f, 4f, 1f);
                Put(foe, 4f, 4f, 0f);
                Step(2);
                float before = Hp(foe);
                Throw(me, Fire, tier, At(-4f, 1.2f, 4f), At(0f, 1.2f, 8f));
                Seconds(0.8f);
                float burnt = before - Hp(foe);
                Seconds(2.2f);
                if (tier == 1) Near("fire I off a wall at 45 degrees", 0f, burnt, 0.1f);
                else
                {
                    float total = before - Hp(foe);
                    float hit = 16f * 0.8f * Power(tier) * 1.5f, burn = 6f * Power(tier) * 1.5f;
                    Near("fire " + t + " after a bounce: hit and burn", hit + burn, total, 1f);
                }
            }
        }

        /// <summary>The same blast in the open and with a metre of stone, a barrier or an ice wall in between.</summary>
        static void BehindCover(string cover)
        {
            {
                foreach (int k in new[] { 0, 1, 2, 3, 4 })
                {
                    Clear();
                    Put(foe, 0f, 8f, 180f);                        // the cover's middle at z 7
                    if (cover == "a 1 m stone wall") Box(0f, 1.5f, 7f, 8f, 3f, 1f);
                    if (cover == "a barrier") { Put(me, 0f, 4.6f, 0f); Step(1); Stand(me, Ward, 2, Vector3.zero, Vector3.forward, CastData.Thrown); Put(me, 0f, 0f, 0f); }
                    if (cover == "an ice wall") IceWall.Spawn(At(0f, 0f, 7f), Vector3.forward, 3, third.AttackerId, true);
                    Seconds(0.5f);
                    float hp = Hp(foe);
                    Vector3 stood = Local(foe);
                    string what;
                    // it comes down just this side of the cover: 0.35 m short of a metre-thick wall's face
                    Vector3 mark = At(0f, 0.02f, 6.15f), high = At(0f, 5f, 4.5f);
                    if (k == 0) { what = "fire I splash"; Throw(me, Fire, 1, high, mark); Seconds(1f); }
                    else if (k == 1) { what = "fire III explosion"; Throw(me, Fire, 3, high, mark); Seconds(0.45f); }
                    else if (k == 2) { what = "earth II quake"; Throw(me, Earth, 2, At(0f, 1.35f, 0.5f), mark); Seconds(1.6f); }
                    else if (k == 3) { what = "fire II patch, 5 s"; Throw(me, Fire, 2, high, mark); Seconds(6f); }
                    else { what = "air II into the cover's face"; Throw(me, Air, 2, At(0f, 1.35f, 0.5f), At(0f, 1.2f, 7f)); Seconds(1.5f); }
                    Vector3 moved = Local(foe) - stood;
                    string got = "damage " + N(hp - Hp(foe)) + ", moved " + N(moved.z) + " m (+ is away from the blast)";
                    if (cover == "open" || k == 4) Info(what + ", 1.9 m from somebody behind " + cover, got);
                    else Check(what + ", somebody behind " + cover, "cover stops it", got, hp - Hp(foe) < (k == 1 && cover == "a barrier" ? 2f : 0.05f));
                }
            }
        }

        // ---------------------------------------------------------------- the floor

        static void Floors()
        {
            for (int tier = 1; tier <= 3; tier++)
                foreach (byte spell in new[] { Fire, Ice, Bolt, Air, Earth })
                {
                    Clear();
                    Put(foe, 30f, 30f, 0f);
                    Put(me, 0f, 0f, 0f);
                    Step(1);
                    Throw(me, spell, tier, At(0f, 4f, 2f), At(0f, 0f, 8f));
                    float t = 0f;
                    while (Projectile.Live.Count > 0 && t < 3f) { Step(1); t += dt; }
                    Step(2);
                    string who = Names[spell] + " " + SpellTiers.Roman(tier) + " on the floor leaves";
                    List<SpellZone> zones = Zones();
                    if (tier == 1) { Check(who, "nothing", ZoneList(), zones.Count == 0); continue; }
                    GroundEffect kind = spell == Fire ? GroundEffect.Burn : spell == Ice ? GroundEffect.Ice : spell == Bolt ? GroundEffect.Shock
                                      : spell == Air ? GroundEffect.Updraft : GroundEffect.Rubble;
                    float radius = spell == Fire ? 2.5f : spell == Ice ? 3f : spell == Bolt ? 2.2f : spell == Air ? 2f : tier >= 3 ? 2.8f : 2f;
                    float life = spell == Fire ? 5f : spell == Ice ? 6f : spell == Bolt ? 4f : spell == Air ? 5f : 6f;
                    Check(who, kind + " r" + N(radius) + " " + N(life) + "s", ZoneList(),
                          zones.Count == 1 && zones[0].Effect == kind && Mathf.Abs(zones[0].Radius - radius) < 0.02f && Mathf.Abs(zones[0].Remaining - life) < 0.15f);
                }

            // no more than two each
            Clear();
            Put(foe, 30f, 30f, 0f);
            for (int i = 0; i < 4; i++) { Throw(me, i % 2 == 0 ? Fire : Ice, 2, At(-9f + i * 6f, 3f, 4f), At(-9f + i * 6f, 0f, 6f)); Seconds(0.5f); }
            Check("four patches from one player", "2", Zones().Count.ToString(), Zones().Count == 2);
        }

        /// <summary>Standing in it for as long as it lasts.</summary>
        static void Standing(GroundEffect kind)
        {
            {
                Clear();
                float life = kind == GroundEffect.Burn ? 5f : kind == GroundEffect.Magma ? SpellTiers.MagmaSeconds : kind == GroundEffect.Shock ? 4f : kind == GroundEffect.Mud ? 8f : 6f;
                float hp = Hp(foe);
                Patch(kind, 0f, 6f, 2.5f, life);
                float slowest = 1f, grip = 1f, top = 0f;
                for (float t = 0f; t < life + 0.3f; t += dt)
                {
                    Step(1);
                    slowest = Mathf.Min(slowest, Body(foe).CurrentSlow);
                    grip = Mathf.Min(grip, Body(foe).CurrentGrip);
                    top = Mathf.Max(top, Local(foe).y);
                }
                float lost = hp - Hp(foe);
                if (kind == GroundEffect.Burn) Near("fire patch, its whole 5 s", 15f * 1.5f, lost, 0.7f);
                else if (kind == GroundEffect.Magma) Near("magma, its whole 7 s", 4.8f * 7f * 1.5f, lost, 1.5f);
                else Near(kind + " patch takes no life", 0f, lost, 0.01f);
                if (kind == GroundEffect.Ice) Near("ice grip", 0.12f, grip, 0.001f);
                if (kind == GroundEffect.Mud) Near("mud pace", 0.45f, slowest, 0.001f);
                if (kind == GroundEffect.Updraft) Near("somebody else's updraft throws up", 2f, top, 0.12f, " m");
            }

        }

        static void Patches()
        {
            Clear();
            Patch(GroundEffect.Updraft, 0f, 6f, 2f, 5f, foe);
            float high = 0f;
            for (float t = 0f; t < 5f; t += dt) { Step(1); high = Mathf.Max(high, Local(foe).y); }
            Near("your own updraft throws up", 4f, high, 0.12f, " m");

            // the shock patch and a spell in hand
            Clear();
            GestureCaster hands = foe.GetComponent<GestureCaster>();
            hands.BotBeginDraw();
            hands.BotFinishDraw(hands.SpellByIndex(Fire), CastQuality.Clean);
            Patch(GroundEffect.Shock, 0f, 6f, 2.2f, 4f);
            float first = -1f, second = -1f;
            for (float t = 0f; t < 3f; t += dt)
            {
                Step(1);
                if (first < 0f && hands.HeldTier < 2) first = t;
                if (second < 0f && hands.HeldTier < 1) second = t;
            }
            Check("a tier II in hand in a shock patch", "a tier a second", "I after " + N(first) + " s, gone after " + N(second) + " s",
                  first > 0.7f && first < 1.4f && second - first > 0.7f && second - first < 1.4f);
            bool couldDraw = false;
            hands.BotBeginDraw();
            for (float t = 0f; t < 0.6f; t += dt) { Step(1); }
            couldDraw = hands.BotDrawing;
            Check("drawing in a shock patch", "falls apart", couldDraw ? "still drawing after 0.6 s" : "falls apart", !couldDraw);
        }

        // ---------------------------------------------------------------- combinations

        static void Combinations(GroundEffect kind)
        {
            var expected = new Dictionary<string, string>
            {
                { "Burn+ice", "Water" }, { "Burn+air2", "gone" }, { "Burn+earth", "Magma" },
                { "Ice+fire", "Water" }, { "Ice+earth", "Rubble" }, { "Ice+air2", "Ice" },
                { "Water+fire", "Water" }, { "Water+ice", "Ice" }, { "Water+earth", "Mud" },
                { "Shock+earth", "Rubble" },
            };
                foreach (byte spell in new[] { Fire, Ice, Bolt, Air, Earth })
                    for (int tier = 1; tier <= 3; tier++)
                    {
                        Clear();
                        // somebody on the patch, a metre and a half to the side of where the spell comes down
                        Put(foe, 1.6f, 8f, 180f);
                        Put(third, 40f, 40f, 0f);
                        Patch(kind, 0f, 8f);
                        Seconds(0.3f);
                        // whoever an updraft has thrown is let down first
                        float wait = 0f;
                        while (!Body(foe).IsGrounded && wait < 2f) { Step(1); wait += dt; }
                        float settled = Hp(foe);
                        Vector3 stood = Local(foe);
                        Throw(me, spell, tier, At(-1f, 5f, 4f), At(-1f, 0f, 8f));
                        float t = 0f;
                        while (Projectile.Live.Count > 0 && t < 3f) { Step(1); t += dt; }
                        Seconds(0.9f);
                        float lost = settled - Hp(foe);
                        float burning = kind == GroundEffect.Burn ? 4.5f * (t + 0.9f) : kind == GroundEffect.Magma ? 7.2f * (t + 0.9f) : 0f;
                        Vector3 moved = Local(foe) - stood;
                        string kinds = "";
                        foreach (SpellZone z in Zones()) kinds += (kinds.Length > 0 ? "+" : "") + z.Effect;
                        if (kinds.Length == 0) kinds = "gone";

                        string key = kind + "+" + Names[spell];
                        // the document's table: from tier II, and air's only at II (III is the bomb); tier I changes nothing
                        string want = null;
                        if (tier == 1) want = spell == Bolt ? null : kind.ToString();
                        else if (!expected.TryGetValue(key, out want) && tier == 2) expected.TryGetValue(key + "2", out want);
                        string got = kinds + "; somebody on it lost " + N(lost) + (burning > 0f ? " (the patch alone ~" + N(burning) + ")" : "")
                                     + ", moved " + N(moved.magnitude) + " m";
                        string name = kind + " <- " + Names[spell] + " " + SpellTiers.Roman(tier);
                        if (want != null) Check(name, want, got, kinds == want);
                        else Info(name, got);
                        if (spell == Bolt && (kind == GroundEffect.Ice || kind == GroundEffect.Water))
                            Near(name + " charge", 40f * Power(tier) * 1.5f, lost, 1f);
                    }

        }

        /// <summary>Lightning at somebody on the ice: the hit and the charge both.</summary>
        static void OnIce()
        {
            Clear();
            Patch(GroundEffect.Ice, 0f, 6f);
            Seconds(0.3f);
            float hp = Hp(foe);
            Throw(me, Bolt, 2, At(Hand.x, Hand.y, Hand.z), Chest(foe));
            Seconds(0.5f);
            Info("lightning II at somebody on ice, hit and charge", N(hp - Hp(foe)) + " of 100");
            Clear();
            Patch(GroundEffect.Ice, 0f, 6f);
            Wet.Apply(foe.GetComponent<Health>(), 4f);
            Step(2);
            Info("wet on ice", "slowed to " + N(Body(foe).CurrentSlow));
        }

        // ---------------------------------------------------------------- barriers

        static void Barriers(byte thrown)
        {
            float[] wear = { 1.5f, 1f, 0.5f, 0f, 1.3f };
            byte[] spells = { Fire, Ice, Bolt, Air, Earth };
            float[] strength = { 0f, 72f, 126f, 144f };
            int s = Array.IndexOf(spells, thrown);
                for (int tier = 1; tier <= 3; tier++)
                {
                    Clear();
                    Put(foe, 0f, 6f, 180f);
                    Step(1);
                    Stand(foe, Ward, 2, Vector3.zero, Vector3.back, CastData.Thrown);
                    Seconds(0.5f);
                    CastShield shield = CastShield.Of(foe.AttackerId);
                    float hp = Hp(foe);
                    Throw(me, spells[s], tier, At(Hand.x, Hand.y, Hand.z), At(0f, 1.1f, 6f));
                    Seconds(1.6f);
                    float damage = foe.GetComponent<GestureCaster>().SpellByIndex(spells[s]).damage;
                    float expected = Mathf.Max(damage * Power(tier) * wear[s], spells[s] == Air ? 3f : 0f) * (spells[s] == Fire && tier == 3 ? 1.5f : 1f);
                    float took = shield != null ? (1f - shield.DurabilityFraction) * strength[2] : strength[2];
                    string who = Names[spells[s]] + " " + SpellTiers.Roman(tier) + " on a barrier";
                    Near(who + " wears off", expected, took, 0.6f);
                    Check(who + ", its owner 2.4 m behind it", "untouched", "lost " + N(hp - Hp(foe)), hp - Hp(foe) < 0.05f);
                }

            // the dome: what comes in, what goes out
                for (int tier = 1; tier <= 3; tier += 1)
                {
                    byte spell = thrown;
                    Clear();
                    Stand(foe, Ward, 3, Vector3.zero, Vector3.back, CastData.Thrown);
                    Seconds(0.5f);
                    float hp = Hp(foe);
                    Vector3 stood = Local(foe);
                    Throw(me, spell, tier, At(Hand.x, Hand.y, Hand.z), Chest(foe));
                    Seconds(1.4f);
                    Check(Names[spell] + " " + SpellTiers.Roman(tier) + " at somebody in a dome", "the dome stops it",
                          "lost " + N(hp - Hp(foe)) + ", moved " + N((Local(foe) - stood).magnitude) + " m", hp - Hp(foe) < 0.05f);
                }
        }

        static void BarrierLife()
        {
            // fire that burns on the floor already: none of it under a dome, whichever fire it is
            foreach (string what in new[] { "a burning patch", "magma", "a fire line" })
                for (int covered = 0; covered < 2; covered++)
                {
                    Clear();
                    if (what == "a fire line") FireLine.Spawn(At(0f, 0f, 6f), Vector3.forward, 3, me.AttackerId, true);
                    else Patch(what == "magma" ? GroundEffect.Magma : GroundEffect.Burn, 0f, 6.5f);
                    Seconds(1f);
                    if (covered == 1) Stand(foe, Ward, 3, Vector3.zero, Vector3.back, CastData.Thrown);
                    foreach (Burning b in foe.GetComponents<Burning>()) UnityEngine.Object.DestroyImmediate(b);
                    Step(1);
                    float had = Hp(foe);
                    Seconds(2f);
                    if (covered == 0) Info("standing in " + what + " for 2 s", "lost " + N(had - Hp(foe)));
                    else Near("standing in " + what + " for 2 s, in a dome put up in it", 0f, had - Hp(foe), 0.05f);
                }
            // and on the fire's own side of a wall it burns as before
            Clear();
            Put(foe, 0f, 8f, 180f);
            Patch(GroundEffect.Burn, 0f, 7f);
            Stand(foe, Ward, 2, Vector3.zero, Vector3.back, CastData.Thrown);
            Step(1);
            float hadHp = Hp(foe);
            Seconds(2f);
            Near("a burning patch on your own side of your barrier, 2 s", 9f, hadHp - Hp(foe), 1.6f);

            Clear();
            Stand(me, Ward, 3, Vector3.zero, Vector3.forward, CastData.Thrown);
            Seconds(0.5f);
            float mark = Hp(foe);
            Throw(me, Fire, 1, At(Hand.x, Hand.y, Hand.z), Chest(foe));
            Seconds(0.6f);
            Check("your own fire out of your dome", "goes out", "hits for " + N(mark - Hp(foe)), mark - Hp(foe) > 10f);

            // how long they stand
            foreach (int tier in new[] { 1, 2, 3 })
            {
                Clear();
                Stand(foe, Ward, tier, Vector3.zero, Vector3.back, CastData.Thrown);
                float t = 0f;
                while (CastShield.Of(foe.AttackerId) != null && t < 12f) { Step(1); t += dt; }
                Near("barrier " + SpellTiers.Roman(tier) + " stands", tier == 3 ? 6f : 8f, t, 0.1f, " s");
            }
        }

        // ---------------------------------------------------------------- ice walls

        static void IceWalls()
        {
            foreach (byte spell in new[] { Fire, Ice, Bolt, Air, Earth })
                for (int tier = 1; tier <= 3; tier++)
                {
                    Clear();
                    Put(foe, 0f, 8f, 180f);
                    IceWall w = IceWall.Spawn(At(0f, 0f, 6f), Vector3.back, 2, foe.AttackerId, true);
                    Seconds(0.5f);
                    float hp = Hp(foe);
                    Throw(me, spell, tier, At(Hand.x, Hand.y, Hand.z), At(0f, 1.1f, 6f));
                    Seconds(1.5f);
                    Info(Names[spell] + " " + SpellTiers.Roman(tier) + " into an ice wall, somebody 2 m behind",
                         (w == null ? "wall gone" : "wall stands") + ", lost " + N(hp - Hp(foe)) + ", left " + ZoneList());
                }
        }

        static void IceWallLife()
        {
            foreach (int tier in new[] { 1, 2, 3 })
            {
                Clear();
                Put(foe, 30f, 30f, 0f);
                IceWall w = IceWall.Spawn(At(0f, 0f, 6f), Vector3.back, tier, me.AttackerId, true);
                float t = 0f;
                float width = w.Width, height = w.Height;
                while (w != null && t < 10f) { Step(1); t += dt; }
                float[] ws = { 0f, 2f, 2.8f, 3.4f }, hs = { 0f, 1.7f, 2.3f, 2.6f };
                Check("ice wall " + SpellTiers.Roman(tier), N(ws[tier]) + " x " + N(hs[tier]) + " m, 6 s", N(width) + " x " + N(height) + " m, " + N(t) + " s",
                      Mathf.Abs(width - ws[tier]) < 0.02f && Mathf.Abs(height - hs[tier]) < 0.02f && Mathf.Abs(t - 6f) < 0.1f);
            }
            foreach (float d in new[] { 1.5f, 3f, 4f, 6f })
            {
                Clear();
                Put(foe, 0f, 3f + d, 180f);
                IceWall.Spawn(At(0f, 0f, 3f), Vector3.forward, 2, me.AttackerId, true);
                Seconds(0.5f);
                float hp = Hp(foe);
                Throw(me, Air, 3, At(Hand.x, Hand.y, Hand.z), At(0f, 1.1f, 3f));
                Seconds(2f);
                Info("ram III, somebody " + N(d) + " m behind the wall", "lost " + N(hp - Hp(foe)));
            }
        }

        static void FireLines()
        {
            // walking across it, and standing in it
            Clear();
            Put(foe, 0f, 9f, 180f);
            FireLine.Spawn(At(0f, 0f, 6f), Vector3.forward, 2, me.AttackerId, true);
            Seconds(0.3f);
            float hp = Hp(foe);
            Body(foe).ScriptedMove = new Vector2(0f, 1f);
            Seconds(1.6f);
            Body(foe).ScriptedMove = Vector2.zero;
            Seconds(3f);
            Info("jogging through a fire line", "lost " + N(hp - Hp(foe)));
            Clear();
            FireLine.Spawn(At(0f, 0f, 6f), Vector3.forward, 2, me.AttackerId, true);
            hp = Hp(foe);
            Seconds(7f);
            Info("standing in a fire line for its 4 s", "lost " + N(hp - Hp(foe)));

            // ice through it: water
            for (int tier = 1; tier <= 3; tier++)
            {
                Clear();
                FireLine.Spawn(At(0f, 0f, 3f), Vector3.forward, 3, me.AttackerId, true);
                Seconds(0.3f);
                hp = Hp(foe);
                Throw(me, Ice, tier, At(Hand.x, Hand.y, Hand.z), Chest(foe));
                Seconds(0.6f);
                float hit = hp - Hp(foe);
                bool wet = Wet.Is(foe.GetComponent<Health>());
                Check("ice " + SpellTiers.Roman(tier) + " through a fire line", "ice's hit, no slow, wet", "lost " + N(hit) + ", pace " + N(Body(foe).CurrentSlow) + (wet ? ", wet" : ", dry"),
                      wet && Body(foe).CurrentSlow > 0.99f && Mathf.Abs(hit - 22f * Power(tier) * 1.5f) < 0.6f);
                hp = Hp(foe);
                Throw(me, Bolt, 2, At(Hand.x, Hand.y, Hand.z), Chest(foe));
                Seconds(0.4f);
                Near("lightning II at somebody wet", 2f * 12f * Power(2) * 1.5f, hp - Hp(foe), 0.6f);
            }
            Clear();
            Wet.Apply(foe.GetComponent<Health>(), 4f);
            hp = Hp(foe);
            Throw(me, Fire, 2, At(Hand.x, Hand.y, Hand.z), Chest(foe));
            Seconds(3f);
            Near("fire II at somebody wet: the hit, no burn", 16f * Power(2) * 1.5f, hp - Hp(foe), 0.6f);
        }

        static void Vortexes()
        {
            foreach (byte spell in new[] { Fire, Ice, Air, Bolt, Earth })
                for (int tier = 1; tier <= 3; tier++)
                {
                    Clear();
                    Put(foe, 0f, 30f, 180f);
                    Put(me, 6f, 0f, 0f);
                    Stand(foe, Air, tier, At(0f, 0f, 8f), Vector3.back, CastData.Vortex);
                    Step(3);
                    Projectile p = Throw(me, spell, 2, At(0f, 1.3f, 1f), spell == Earth ? At(0f, 0f, 14f) : At(0f, 1.3f, 14f));
                    Vector3 v0 = p.Velocity, v = v0;
                    float t = 0f;
                    while (p != null && !p.Finished && t < 0.9f) { Step(1); t += dt; if (p != null && !p.Finished) v = p.Velocity; }
                    float turn = Vector3.SignedAngle(new Vector3(v0.x, 0f, v0.z), new Vector3(v.x, 0f, v.z), Vector3.up);
                    float want = spell == Bolt || spell == Earth ? 0f : SpellTiers.VortexTurn[tier];
                    Near(Names[spell] + " II through a vortex " + SpellTiers.Roman(tier) + " turns", want, Mathf.Abs(turn), tier == 3 ? 20f : 1f, " deg");
                }
        }

        // ---------------------------------------------------------------- where things go up

        static void Placing()
        {
            // a barrier with an enemy standing right where it goes up
            Clear();
            Put(foe, 0f, 2.4f, 180f);
            Step(2);
            Stand(me, Ward, 2, Vector3.zero, Vector3.forward, CastData.Thrown);
            Step(2);
            CastShield shield = CastShield.Of(me.AttackerId);
            float foot = shield.GetComponent<Collider>().bounds.min.y - Stage.y;
            Check("barrier with somebody standing where it goes", "its foot on the floor", "foot " + N(foot) + " m up", Mathf.Abs(foot) < 0.15f);

            // under a bridge
            Clear();
            Box(0f, 2.6f, 2.4f, 6f, 0.4f, 6f);
            Stand(me, Ward, 2, Vector3.zero, Vector3.forward, CastData.Thrown);
            Step(2);
            shield = CastShield.Of(me.AttackerId);
            foot = shield.GetComponent<Collider>().bounds.min.y - Stage.y;
            Check("barrier under a deck 2.4 m up", "its foot on the floor you stand on", "foot " + N(foot) + " m up", Mathf.Abs(foot) < 0.15f);

            // up against a wall closer than the barrier's distance
            Clear();
            Box(0f, 2f, 1.6f, 6f, 4f, 1f);
            Stand(me, Ward, 2, Vector3.zero, Vector3.forward, CastData.Thrown);
            Step(2);
            shield = CastShield.Of(me.AttackerId);
            Info("barrier with a wall 1.1 m in front", "stands at z " + N(shield.transform.position.z - Stage.z) + ", foot "
                 + N(shield.GetComponent<Collider>().bounds.min.y - Stage.y) + " m up");

            // an ice wall, a barrier and a fence coming up where somebody stands: can they walk out?
            foreach (string what in new[] { "ice wall", "barrier", "stone fence" })
                foreach (float z in new[] { 3f, 3.25f })
                {
                    Clear();
                    Put(foe, 0f, z, 180f);
                    Step(2);
                    if (what == "ice wall") IceWall.Spawn(At(0f, 0f, 3f), Vector3.forward, 2, me.AttackerId, true);
                    else if (what == "barrier") CastShield.Spawn(At(0f, 0f, 3f), Vector3.forward, 3.8f, 2.5f, 8f, Color.yellow, 126f, me.AttackerId, me, true);
                    else Patch(GroundEffect.Rubble, 0f, 1f, 2f, 6f);
                    Vector3 stood = Local(foe);
                    Seconds(0.3f);
                    Vector3 settled = Local(foe);
                    Body(foe).ScriptedMove = new Vector2(1f, 0f);
                    Seconds(0.8f);
                    float along = Mathf.Abs(Local(foe).x - settled.x);
                    Body(foe).ScriptedMove = Vector2.zero;
                    Info(what + " coming up " + N(z - 3f) + " m from the middle of somebody", "they were moved " + N(settled.z - stood.z) + " m, "
                         + N(settled.y) + " m up; then walk " + N(along) + " m sideways in 0.8 s");
                }

            // somebody else met by a dome: walked over, are they stuck in it?
            Clear();
            Put(foe, 0f, 1f, 180f);
            Step(2);
            Stand(me, Ward, 3, Vector3.zero, Vector3.forward, CastData.Thrown);
            Seconds(0.3f);
            Vector3 inside = Local(foe);
            Body(foe).ScriptedMove = new Vector2(1f, 0f);
            Seconds(1f);
            Info("a dome raised over somebody a metre away", "they are at " + N(inside.x) + "/" + N(inside.y) + "/" + N(inside.z) + ", after a second of walking at "
                 + N(Local(foe).x) + "/" + N(Local(foe).y) + "/" + N(Local(foe).z));
        }

        // ---------------------------------------------------------------- the body

        static float Apex(PlayerNet p, float seconds, Action start)
        {
            float ground = Local(p).y, top = ground;
            start();
            for (float t = 0f; t < seconds; t += dt) { Step(1); top = Mathf.Max(top, Local(p).y); }
            return top - ground;
        }

        static void Motor()
        {
            Clear();
            Near("jump", 1.35f, Apex(me, 1f, () => Body(me).ScriptedJump = true), 0.03f, " m");
            for (int tier = 1; tier <= 3; tier++)
            {
                Clear();
                int k = tier;
                Near("leap " + SpellTiers.Roman(tier) + ", standing", k == 1 ? 2.6f : 4f, Apex(me, 1.6f, () => Body(me).Leap(Vector3.zero, SpellTiers.LeapUp[k])), 0.06f, " m");
            }

            // a ceiling: how long the head sticks to it
            foreach (float gap in new[] { 0.3f, 1f, 2f })
            {
                Clear();
                Box(0f, 2f + gap + 0.5f, 0f, 6f, 1f, 6f);
                Step(2);
                Body(me).Leap(Vector3.zero, SpellTiers.LeapUp[2]);
                float touching = 0f;
                for (float t = 0f; t < 1.6f; t += dt) { Step(1); if (Local(me).y > gap - 0.12f) touching += dt; }
                float free = 2f * 0.12f / 9f;
                Check("leap II under a ceiling " + N(gap) + " m overhead: held against it", "falls at once", N(touching) + " s", touching < 0.12f + free);
            }

            // ramps: does the body leave the ground on the way down?
            foreach (float pitch in new[] { 20f, 30f, 38f })
            {
                Clear();
                float len = 10f, rad = pitch * Mathf.Deg2Rad;
                Box(0f, Mathf.Sin(rad) * len * 0.5f - 0.5f * Mathf.Cos(rad), 20f, 4f, 1f, len, -pitch);
                float topY = Mathf.Sin(rad) * len, topZ = 20f + Mathf.Cos(rad) * len * 0.5f;
                Box(0f, topY - 0.5f, topZ + 2.4f, 4f, 1f, 5f);
                Put(me, 0f, topZ + 2f, 180f, topY + 0.05f);
                Seconds(0.4f);
                Body(me).ScriptedMove = new Vector2(0f, 1f);
                Body(me).ScriptedSprint = true;
                int off = 0, all = 0, breaks = 0;
                bool was = true;
                for (float t = 0f; t < 2.5f; t += dt)
                {
                    Step(1);
                    float y = Local(me).y;
                    if (y > topY - 0.3f || y < 0.3f) continue;
                    all++;
                    bool g = Body(me).IsGrounded;
                    if (!g) off++;
                    if (was && !g) breaks++;
                    was = g;
                }
                Check("sprinting down a " + N(pitch) + " degree ramp", "stays on it", N(100f * off / Mathf.Max(1, all)) + " % of frames off the ground, " + breaks + " times", off <= all / 20);
            }
        }

        /// <summary>Somebody past the edge of everything: do they come back?</summary>
        static void OutOfTheWorld()
        {
            Clear();
            Put(foe, 80f, 0f, 0f, 3f);                     // the stage ends at 60
            int deaths = foe.Deaths.Value;
            float t = 0f;
            while (foe.Deaths.Value == deaths && t < 6f) { Step(1); t += dt; }
            float fell = t;
            while (Local(foe).y < -5f && t < 12f) { Step(1); t += dt; }
            Check("off the edge of the world", "down after a moment, and back at a spawn", foe.Deaths.Value > deaths
                  ? "down after " + N(fell) + " s, back after " + N(t) + " s" : "still falling after " + N(t) + " s, at " + N(Local(foe).y) + " m",
                  foe.Deaths.Value > deaths && Local(foe).y > -5f);
        }

        // ---------------------------------------------------------------- what a gesture decides

        /// <summary>A rune drawn <paramref name="across"/> pixels big, as shaky and as tilted as it takes to come out nearest to a precision.</summary>
        static List<Vector2> Drawn(string rune, float across, float precision, out float got)
        {
            Vector2[] c = GestureTemplates.Corners(rune);
            List<Vector2> best = null;
            got = 0f;
            float off = 99f;
            foreach (float tilt in new[] { 0f, 12f, 24f })
            for (float shake = 0f; shake < 0.05f; shake += 0.001f)
            {
                Quaternion turn = Quaternion.Euler(0f, 0f, tilt);
                var pts = new List<Vector2>();
                float walked = 0f;
                for (int i = 1; i < c.Length; i++)
                {
                    Vector2 a = turn * c[i - 1] * across * 0.5f, b = turn * c[i] * across * 0.5f, along = (b - a).normalized;
                    int n = Mathf.Max(2, (int)((b - a).magnitude / 3f));
                    for (int k = 0; k < n; k++)
                    {
                        walked += (b - a).magnitude / n;
                        pts.Add(Vector2.Lerp(a, b, k / (float)n) + new Vector2(-along.y, along.x) * Mathf.Sin(walked / across * 14f) * shake * across);
                    }
                }
                pts.Add(turn * c[c.Length - 1] * across * 0.5f);
                RuneSegments.Match m = RuneSegments.Recognise(pts);
                if (m.Name != rune || Mathf.Abs(m.Precision - precision) >= off) continue;
                off = Mathf.Abs(m.Precision - precision);
                got = m.Precision;
                best = pts;
            }
            return best;
        }

        /// <summary>The stroke put into the player's hand through the game's own begin and end of a drawing.</summary>
        static int Draw(GestureCaster hands, List<Vector2> stroke)
        {
            Type t = typeof(GestureCaster);
            FieldInfo log = t.GetField("logCasts", Hidden);
            bool logged = (bool)log.GetValue(hands);
            log.SetValue(hands, false);                    // these are not anybody's strokes to calibrate from
            t.GetMethod("BeginDraw", Hidden).Invoke(hands, new object[] { null });
            var pts = (List<Vector2>)t.GetField("stroke", Hidden).GetValue(hands);
            pts.Clear();
            pts.AddRange(stroke);
            float length = 0f;
            for (int i = 1; i < stroke.Count; i++) length += Vector2.Distance(stroke[i - 1], stroke[i]);
            t.GetField("strokeLength", Hidden).SetValue(hands, length);
            t.GetMethod("EndDraw", Hidden).Invoke(hands, null);
            log.SetValue(hands, logged);
            return hands.HeldTier;
        }

        /// <summary>
        /// The gesture says which spell and which tier, and nothing else (David, 23 Dec 2026): the same rune drawn
        /// small, middling and large, neatly and only just well enough for its tier, has to give the same spell.
        /// </summary>
        static void Gestures()
        {
            float[,] within = { { 0f, 0f }, { 0.50f, 0.64f }, { 0.67f, 0.83f }, { 0.86f, 0.99f } };
            GestureCaster hands = me.GetComponent<GestureCaster>();
            Type t = typeof(Projectile);
            foreach (byte spell in new[] { Fire, Air, Ward })
                for (int tier = 1; tier <= (spell == Ward ? 2 : 3); tier++)
                {
                    var seen = new List<string>();
                    int cast = 0;
                    float least = 9999f, most = 0f, leastHit = 9999f, mostHit = 0f, leastPush = 9999f, mostPush = 0f;
                    foreach (float across in new[] { 105f, 250f, 400f })
                        for (int neat = 0; neat < 2; neat++)
                        {
                            Clear();
                            Put(foe, 30f, 30f, 0f);
                            Step(1);
                            float precision;
                            List<Vector2> stroke = Drawn(hands.SpellByIndex(spell).gesture, across, within[tier, neat], out precision);
                            if (stroke == null) { seen.Add(N(across) + " px: not drawable"); continue; }
                            int held = Draw(hands, stroke);
                            if (held != tier) { seen.Add(N(across) + " px, precision " + N(precision) + ": came out tier " + held); continue; }
                            cast++;
                            hands.BotSend(At(0f, 0f, 9f));
                            if (Projectile.Live.Count == 0) Step(1);
                            float size, hit = 0f, push = 0f;
                            if (spell == Ward)
                            {
                                CastShield wall = UnityEngine.Object.FindObjectOfType<CastShield>();
                                size = wall != null ? wall.transform.localScale.x : 0f;
                            }
                            else
                            {
                                Projectile p = Projectile.Live[Projectile.Live.Count - 1];
                                size = (float)t.GetField("radius", Hidden).GetValue(p);
                                hit = (float)t.GetField("damage", Hidden).GetValue(p) * Health.DamageScale;
                                push = (float)t.GetField("knockback", Hidden).GetValue(p);
                                for (float s = 0f; s < 2f && Projectile.Live.Count > 0; s += dt) Step(1);
                                Step(1);
                                List<SpellZone> z = Zones();
                                if (tier >= 2) size = z.Count > 0 ? z[0].Radius : 0f;
                            }
                            least = Mathf.Min(least, size); most = Mathf.Max(most, size);
                            leastHit = Mathf.Min(leastHit, hit); mostHit = Mathf.Max(mostHit, hit);
                            leastPush = Mathf.Min(leastPush, push); mostPush = Mathf.Max(mostPush, push);
                            seen.Add(N(across) + " px/" + N(precision) + " -> " + N(size) + " m" + (spell == Ward ? "" : ", " + N(hit) + ", push " + N(push)));
                        }
                    string who = Names[spell] + " " + SpellTiers.Roman(tier) + " drawn six ways";
                    Check(who, "one spell", (spell == Ward ? "width " : tier >= 2 ? "patch " : "ball ") + N(least) + " to " + N(most) + " m"
                          + (spell == Ward ? "" : ", damage " + N(leastHit) + " to " + N(mostHit) + ", push " + N(leastPush) + " to " + N(mostPush)),
                          cast == 6 && most - least < 0.001f && mostHit - leastHit < 0.001f && mostPush - leastPush < 0.001f);
                    Info(who, string.Join("; ", seen.ToArray()));
                }
        }

        // ---------------------------------------------------------------- the view on stairs

        /// <summary>How far the view jumps in one frame while the body climbs steps, and whether it still goes with a jump and a teleport.</summary>
        static void Stairs()
        {
            ThirdPersonCamera view = UnityEngine.Object.FindObjectOfType<ThirdPersonCamera>();
            Animator figure = me.GetComponentInChildren<Animator>();
            for (int way = 0; way < 5; way++)
                {
                    bool sprint = way >= 2, up = way % 2 == 0, hops = way == 4;
                    Clear();
                    Put(foe, 30f, 30f, 0f);                        // or he stands in the stairs, and gets walked over
                    const int Steps = 8;
                    const float Rise = 0.3f, Tread = 0.5f;             // the maps' own stairs (Crossing, Ruins)
                    for (int i = 0; i < Steps; i++) Box(0f, Rise * (i + 1) * 0.5f, 4f + Tread * (i + 0.5f), 4f, Rise * (i + 1), Tread);
                    float top = Rise * Steps, end = 4f + Tread * Steps;
                    Box(0f, top * 0.5f, end + 8f, 4f, top, 16f);
                    if (up) Put(me, 0f, 1f, 0f); else Put(me, 0f, end + 3f, 180f, top + 0.05f);
                    Seconds(0.5f);
                    Body(me).ScriptedMove = new Vector2(0f, 1f);
                    Body(me).ScriptedSprint = sprint;
                    float viewWas = view.transform.position.y, onScreenWas = figure.transform.position.y - viewWas, bodyWas = me.transform.position.y;
                    float viewJump = 0f, bodyJump = 0f, onScreen = 0f, behind = 0f, rest = viewWas - bodyWas;
                    for (float t = 0f; t < 2.6f; t += dt)
                    {
                        if (hops && Body(me).IsGrounded && t > 0.5f && t < 1.6f) Body(me).ScriptedJump = true;
                        Step(1);
                        float v = view.transform.position.y, b = me.transform.position.y, s = figure.transform.position.y - v;
                        viewJump = Mathf.Max(viewJump, Mathf.Abs(v - viewWas));
                        bodyJump = Mathf.Max(bodyJump, Mathf.Abs(b - bodyWas));
                        onScreen = Mathf.Max(onScreen, Mathf.Abs(s - onScreenWas));
                        behind = Mathf.Max(behind, Mathf.Abs(v - b - rest));
                        viewWas = v; bodyWas = b; onScreenWas = s;
                    }
                    if (hops) { Info("sprinting and hopping up them", "the view " + N(viewJump) + " m in one frame at most, the body " + N(bodyJump) + " m"); continue; }
                    Check((sprint ? "sprinting" : "jogging") + (up ? " up" : " down") + " stairs of 0.30 m: the view moves in one frame at most",
                          "under 0.10 m", N(viewJump) + " m (the body " + N(bodyJump) + " m, the figure on the screen " + N(onScreen) + " m, the view behind by up to " + N(behind) + " m)",
                          viewJump < 0.1f && onScreen < 0.1f);
                }

            Clear();
            float gap = view.transform.position.y - me.transform.position.y, off = 0f, high = 0f;
            Body(me).ScriptedJump = true;
            for (float t = 0f; t < 1.2f; t += dt)
            {
                Step(1);
                off = Mathf.Max(off, Mathf.Abs(view.transform.position.y - me.transform.position.y - gap));
                high = Mathf.Max(high, Local(me).y);
            }
            Check("a jump of " + N(high) + " m: the view goes with the body", "0 m off", N(off) + " m off", off < 0.02f);
            Put(me, 0f, 0f, 0f, 6f);
            Step(1);
            off = Mathf.Abs(view.transform.position.y - me.transform.position.y - gap);
            Check("moved 6 m up at once: the view is there in the next frame", "0 m off", N(off) + " m off", off < 0.02f);
        }

        // ---------------------------------------------------------------- the same at any frame rate

        static void FrameRates(int fps)
        {
            {
                Clear();
                Rate(fps);
                string at = fps + " fps: ";
                Near(at + "jump", 1.35f, Apex(me, 1f, () => Body(me).ScriptedJump = true), 0.03f, " m");
                Step(5);
                Near(at + "leap II", 4f, Apex(me, 1.6f, () => Body(me).Leap(Vector3.zero, SpellTiers.LeapUp[2])), 0.06f, " m");

                Rate(60); Clear(); Rate(fps);
                float hp = Hp(foe);
                Patch(GroundEffect.Burn, 0f, 6f, 2.5f, 5f);
                Seconds(5.5f);
                Near(at + "fire patch, 5 s", 22.5f, hp - Hp(foe), 0.7f);

                Rate(60); Clear(); Rate(fps);
                hp = Hp(foe);
                Burning.Apply(foe.GetComponent<Health>(), 3f, 2f, me.AttackerId, true, null);
                Seconds(3f);
                Near(at + "burning, 2 s", 9f, hp - Hp(foe), 0.3f);

                Rate(60); Clear(); Put(foe, 30f, 30f, 0f); Step(2); Rate(fps);
                Throw(me, Earth, 2, At(0f, 1.35f, 0.5f), At(0f, 0f, 16f));
                float t = 0f;
                while (Projectile.Live.Count > 0 && t < 4f) { Step(1); t += dt; }
                Step(1);
                List<SpellZone> z = Zones();
                Near(at + "earth thrown 16 m lands", 16f, z.Count > 0 ? z[0].transform.position.z - Stage.z : 0f, 0.12f, " m");

                Rate(60); Clear(); Rate(fps);
                Vector3 stood = Local(foe);
                Body(foe).AddImpulse(Vector3.forward * 12f);
                Seconds(2.5f);
                Info(at + "a 12 m/s shove carries", N((Local(foe) - stood).magnitude) + " m");
                Rate(60);
            }
        }
    }
}
