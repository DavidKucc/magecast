using System;
using System.Collections.Generic;
using MageCast.Combat;
using MageCast.Gestures;
using UnityEditor;
using UnityEngine;

namespace MageCast.EditorTools
{
    /// <summary>
    /// The part of Audit Spells about what is in the hands: a spell that swallows a shot of its own element, an
    /// interrupt somebody was baited into. Groups "same", "bait", "bots".
    /// </summary>
    public static partial class SpellAudit
    {
        static readonly byte[] Attacks = { Fire, Ice, Bolt, Air, Earth };

        static GestureCaster Hands(PlayerNet p) { return p.GetComponent<GestureCaster>(); }

        /// <summary>Puts a spell in a bot's hand at a tier, the way it gets there: a rune begun and finished.</summary>
        static void Hold(PlayerNet p, byte spell, int tier)
        {
            GestureCaster hands = Hands(p);
            if (hands.HeldTier > 0) typeof(GestureCaster).GetMethod("ClearHeld", Hidden).Invoke(hands, null);
            hands.BotBeginDraw();
            hands.BotFinishDraw(hands.SpellByIndex(spell), Quality[tier]);
        }

        static string InHand(PlayerNet p)
        {
            GestureCaster h = Hands(p);
            return h.HeldTier == 0 ? "nothing" : Names[h.IndexOf(h.HeldSpell)] + " " + SpellTiers.Roman(h.HeldTier);
        }

        /// <summary>Everything a hit can leave on somebody, as a list; empty when it left nothing.</summary>
        static string Marks(PlayerNet p, float hpBefore, Vector3 stood)
        {
            var marks = new List<string>();
            if (hpBefore - Hp(p) > 0.05f) marks.Add("damage " + N(hpBefore - Hp(p)));
            if ((Local(p) - stood).magnitude > 0.05f) marks.Add("moved " + N((Local(p) - stood).magnitude) + " m");
            if (p.GetComponent<Burning>() != null) marks.Add("burning");
            if (p.GetComponent<Wet>() != null) marks.Add("wet");
            if (p.GetComponent<Frozen>() != null) marks.Add("frozen");
            return string.Join(", ", marks.ToArray());
        }

        // ---------------------------------------------------------------- the same element in the hand

        /// <summary>Every element, thrown at every tier, at somebody holding the same one at every tier.</summary>
        static void SameElement(byte spell)
        {
            for (int tier = 1; tier <= 3; tier++)
                for (int held = 1; held <= 3; held++)
                {
                    Clear();
                    Put(third, 0f, 10f, 0f);
                    Step(12);                                      // both standing where they were put
                    Hold(foe, spell, held);
                    float hp = Hp(foe), hp3 = Hp(third);
                    Vector3 stood = Local(foe), stood3 = Local(third);
                    int soaked = GestureCaster.SoakedShots;
                    Step(2);
                    Throw(me, spell, tier, At(Hand.x, Hand.y, Hand.z), Chest(foe));
                    float slowest = 1f;
                    string worst = "";
                    float lostAt = -1f;
                    for (float t = 0f; t < 2.5f; t += dt)
                    {
                        Step(1);
                        slowest = Mathf.Min(slowest, Body(foe).CurrentSlow);
                        string now = Marks(foe, hp, stood);
                        if (now.Length > worst.Length) worst = now;
                        if (lostAt < 0f && Hands(foe).HeldTier == 0) lostAt = t;
                    }
                    string by = Marks(third, hp3, stood3), left = ZoneList();
                    bool ok = worst == "" && slowest >= 1f && lostAt >= 0f && by == "" && left == "nothing"
                              && GestureCaster.SoakedShots == soaked + 1 && !Hands(foe).BotBusy && Body(foe).SpeedMultiplier == 1f;
                    Check(Names[spell] + " " + SpellTiers.Roman(tier) + " at somebody holding " + Names[spell] + " " + SpellTiers.Roman(held),
                          "nothing but the spell in the hand gone",
                          (worst == "" ? "nothing on them" : worst) + (slowest < 1f ? ", slowed to " + N(slowest) : "") + ", in the hand " + InHand(foe)
                          + ", somebody 4 m behind " + (by == "" ? "untouched" : by) + ", left on the floor " + left, ok);
                }
        }

        /// <summary>...and holding any other: a hit like any, and the spell in the hand a tier down.</summary>
        static void OtherElement()
        {
            foreach (byte thrown in Attacks)
                foreach (byte held in new[] { Fire, Ice, Bolt, Air, Earth, Ward })
                {
                    if (thrown == held) continue;
                    Clear();
                    Hold(foe, held, 2);
                    float hp = Hp(foe);
                    Step(2);
                    Throw(me, thrown, 2, At(Hand.x, Hand.y, Hand.z), Chest(foe));
                    Seconds(1f);
                    float want = Hands(foe).SpellByIndex(thrown).damage * Power(2) * Health.DamageScale;
                    Check(Names[thrown] + " II at somebody holding " + Names[held] + " II", "a hit of " + N(want) + ", in the hand " + Names[held] + " I",
                          "damage " + N(hp - Hp(foe)) + ", in the hand " + InHand(foe), hp - Hp(foe) >= want - 0.6f && Hands(foe).HeldTier == 1);
                }
        }

        /// <summary>The awkward cases.</summary>
        static void SameElementCases()
        {
            // an empty hand, and a rune still being drawn, swallow nothing
            foreach (bool drawing in new[] { false, true })
            {
                Clear();
                if (drawing) Draw3(foe, GestureTemplates.Kenaz, 1f);
                float hp = Hp(foe);
                Throw(me, Fire, 2, At(Hand.x, Hand.y, Hand.z), Chest(foe));
                Seconds(0.6f);
                Check(drawing ? "fire at somebody still drawing a fire" : "fire at an empty hand", "a hit", "damage " + N(hp - Hp(foe)), hp - Hp(foe) > 20f);
            }

            // two at once: one is swallowed, the other hits
            {
                Clear();
                Hold(foe, Fire, 3);
                float hp = Hp(foe);
                Throw(me, Fire, 1, At(-0.05f, 1.35f, 0.5f), Chest(foe));
                Throw(third, Fire, 1, At(0.05f, 1.35f, 0.5f), Chest(foe));
                Seconds(0.8f);
                Near("two fire I in the same moment at a fire III in the hand: one gets through", 24f, hp - Hp(foe), 0.6f);
            }

            // ice through a fire line is water, and water is still ice's
            {
                Clear();
                FireLine.Spawn(At(0f, 0f, 3f), Vector3.forward, 2, third.AttackerId, true);
                Seconds(0.2f);
                Hold(foe, Ice, 2);
                float hp = Hp(foe);
                Vector3 stood = Local(foe);
                Throw(me, Ice, 2, At(Hand.x, Hand.y, Hand.z), Chest(foe));
                Seconds(1f);
                string marks = Marks(foe, hp, stood);
                Check("water (ice through a fire line) at somebody holding ice", "swallowed, and not wet", (marks == "" ? "nothing on them" : marks) + ", in the hand " + InHand(foe),
                      marks == "" && Hands(foe).HeldTier == 0);

                Clear();
                FireLine.Spawn(At(0f, 0f, 3f), Vector3.forward, 2, third.AttackerId, true);
                Seconds(0.2f);
                Hold(foe, Fire, 2);
                hp = Hp(foe);
                Throw(me, Ice, 2, At(Hand.x, Hand.y, Hand.z), Chest(foe));
                Seconds(1f);
                Check("water at somebody holding fire", "a hit, and wet", "damage " + N(hp - Hp(foe)) + (foe.GetComponent<Wet>() != null ? ", wet" : ", dry"),
                      hp - Hp(foe) > 30f && foe.GetComponent<Wet>() != null);
            }

            // turned round by a vortex at whoever threw it: they hold a fire by then
            {
                Clear();
                Stand(third, Air, 3, At(0f, 0f, 3f), Vector3.forward, CastData.Vortex);
                Seconds(0.2f);
                Hold(foe, Fire, 2);
                float hp = Hp(foe);
                Vector3 stood = Local(foe);
                Put(me, 8f, 0f, 0f);
                Throw(foe, Fire, 2, At(0f, 1.35f, 5.4f), At(0f, 1.2f, 3f));
                Seconds(1.2f);
                string marks = Marks(foe, hp, stood);
                Check("their own fire, sent back at them by a vortex III while they hold another fire", "swallowed", (marks == "" ? "nothing on them" : marks) + ", in the hand " + InHand(foe),
                      marks == "" && Hands(foe).HeldTier == 0);
            }

            // lightning at somebody on ice, holding lightning: the ice is not charged either
            {
                Clear();
                Put(third, 1.5f, 6f, 0f);
                Patch(GroundEffect.Ice, 0f, 6f, 3f);
                Hold(foe, Bolt, 1);
                Step(4);
                float hp = Hp(foe), hp3 = Hp(third);
                Throw(me, Bolt, 3, At(Hand.x, Hand.y, Hand.z), Chest(foe));
                Seconds(0.8f);
                Check("lightning III at somebody holding lightning on an ice patch, somebody else on it too", "nobody charged, no shock patch",
                      "damage " + N(hp - Hp(foe)) + " and " + N(hp3 - Hp(third)) + ", on the floor " + ZoneList(),
                      hp - Hp(foe) < 0.05f && hp3 - Hp(third) < 0.05f && Zones().Count == 1);
            }

            // wet, holding lightning, struck by lightning: swallowed, and still wet
            {
                Clear();
                Wet.Apply(foe.GetComponent<Health>(), 4f);
                Hold(foe, Bolt, 2);
                float hp = Hp(foe);
                Throw(me, Bolt, 2, At(Hand.x, Hand.y, Hand.z), Chest(foe));
                Seconds(0.5f);
                Check("lightning at somebody wet holding lightning", "swallowed, and still wet", "damage " + N(hp - Hp(foe)) + (Wet.Is(foe) ? ", wet" : ", dry"),
                      hp - Hp(foe) < 0.05f && Wet.Is(foe));
            }

            // only what strikes the body: the blast next to them, the shaking ground and the patch do their work
            {
                Clear();
                Put(third, 1.4f, 6f, 180f);
                Hold(foe, Fire, 2);
                Step(2);
                float hp = Hp(foe);
                Throw(me, Fire, 3, At(1.4f, 1.35f, 0.5f), Chest(third));
                Seconds(0.6f);
                Check("fire III into somebody next to them", "the blast gets through, the fire stays in the hand", "damage " + N(hp - Hp(foe)) + ", in the hand " + InHand(foe),
                      hp - Hp(foe) > 3f && Hands(foe).HeldTier == 2);

                Clear();
                Hold(foe, Earth, 2);
                hp = Hp(foe);
                Throw(me, Earth, 2, At(Hand.x, Hand.y, Hand.z), At(1.2f, 0f, 6f));
                Seconds(2f);
                Check("earth II landing beside somebody holding earth", "the shaking gets through, the earth stays in the hand", "damage " + N(hp - Hp(foe)) + ", in the hand " + InHand(foe),
                      hp - Hp(foe) > 3f && Hands(foe).HeldTier == 2);

                Clear();
                Hold(foe, Fire, 2);
                hp = Hp(foe);
                Patch(GroundEffect.Burn, 0f, 6f);
                Seconds(1f);
                Check("standing in a fire patch holding fire", "burns, the fire stays in the hand", "damage " + N(hp - Hp(foe)) + ", in the hand " + InHand(foe),
                      hp - Hp(foe) > 2f && Hands(foe).HeldTier == 2);
            }

            // what a hit does otherwise, the swallowed one does not: a rune can be begun at once, no cooldown is spent
            {
                Clear();
                Hold(foe, Fire, 2);
                Throw(me, Fire, 2, At(Hand.x, Hand.y, Hand.z), Chest(foe));
                Seconds(0.4f);
                GestureCaster h = Hands(foe);
                Check("after swallowing one", "empty hand, free to draw, fire not on cooldown", (h.BotCanStart ? "can draw" : "cannot draw") + ", fire waits " + N(h.CooldownLeft(h.SpellByIndex(Fire))) + " s",
                      h.BotCanStart && h.CooldownLeft(h.SpellByIndex(Fire)) <= 0f);
            }

            // a player's own hands, not only a bot's
            {
                Clear();
                float precision;
                GestureCaster h = Hands(me);
                int tier = Draw(h, Drawn(GestureTemplates.Kenaz, 200f, 0.9f, out precision));
                float hp = Hp(me);
                Throw(foe, Fire, 3, At(0f, 1.35f, 5.5f), Chest(me));
                Seconds(0.8f);
                Check("fire III at the player holding a fire drawn by hand", "swallowed", "held tier " + tier + ", damage " + N(hp - Hp(me)) + ", in the hand " + InHand(me)
                      + ", speed x" + N(Body(me).SpeedMultiplier) + (Body(me).SprintLocked ? ", sprint locked" : ""),
                      tier > 0 && hp - Hp(me) < 0.05f && h.HeldTier == 0 && Body(me).SpeedMultiplier == 1f && !Body(me).SprintLocked);
            }
        }

        /// <summary>A bot draws the first share of a rune, point by point, as it would over its head.</summary>
        static void Draw3(PlayerNet p, string rune, float share)
        {
            GestureCaster hands = Hands(p);
            if (!hands.BotDrawing) hands.BotBeginDraw();
            Vector2[] c = GestureTemplates.Corners(rune);
            const int Total = 40;
            for (int i = 0; i <= Total * share; i++)
            {
                float along = i / (float)Total * (c.Length - 1);
                int k = Mathf.Min(Mathf.FloorToInt(along), c.Length - 2);
                hands.BotStrokePoint(Vector2.Lerp(c[k], c[k + 1], along - k) * 0.16f);
            }
        }

        // ---------------------------------------------------------------- a baited interrupt

        /// <summary>How long after it is thrown an air shot from the hand knocks a rune out of the foe's, in frames.</summary>
        static int AirFlight(int tier)
        {
            Clear();
            Draw3(foe, GestureTemplates.Kenaz, 0.8f);
            Throw(me, Air, tier, At(Hand.x, Hand.y, Hand.z), Chest(foe));
            for (int f = 1; f < 120; f++) { Step(1); if (!Hands(foe).BotDrawing) return f; }
            return -1;
        }

        /// <summary>
        /// The foe draws most of a fire and throws it away <paramref name="before"/> seconds before an air shot
        /// lands on them. Whether the hands are steady after it.
        /// </summary>
        static bool Bait(int tier, float before, int flight)
        {
            Clear();
            Draw3(foe, GestureTemplates.Kenaz, 0.8f);
            int lead = Mathf.RoundToInt(before / dt);                  // frames from the button to the hit
            if (lead >= flight)
            {
                Hands(foe).BotCancelDraw();
                if (lead > flight) Step(lead - flight);
                Throw(me, Air, tier, At(Hand.x, Hand.y, Hand.z), Chest(foe));
                Step(flight + 3);
            }
            else
            {
                Throw(me, Air, tier, At(Hand.x, Hand.y, Hand.z), Chest(foe));
                if (flight > lead) Step(flight - lead);
                Hands(foe).BotCancelDraw();
                Step(lead + 3);
            }
            return Hands(foe).Steady;
        }

        /// <summary>The first share of a fire is up in steady hands; <paramref name="hit"/> comes; is it still being drawn?</summary>
        static void Withstands(string what, Action hit, float seconds)
        {
            Clear();
            Steadied(foe);
            Draw3(foe, GestureTemplates.Kenaz, 0.8f);
            Step(1);
            hit();
            Seconds(seconds);
            GestureCaster h = Hands(foe);
            bool still = h.BotDrawing;
            float locked = h.LockLeft(h.SpellByIndex(Fire));
            h.BotFinishDraw(h.SpellByIndex(Fire), CastQuality.Clean);
            Check("steady hands drawing a fire, and " + what, "the rune is finished", (still ? "still drawing" : "knocked out") + ", fire locked " + N(locked) + " s, then in the hand " + InHand(foe),
                  still && locked <= 0f && h.HeldTier == 2);
            Check("...and that was the one", "not steady any more", h.Steady ? "steady" : "not steady", !h.Steady);
        }

        static void Steadied(PlayerNet p)
        {
            GestureCaster h = Hands(p);
            typeof(GestureCaster).GetField("cancelledAt", Hidden).SetValue(h, Time.time);
            h.Interrupt(true, true);
        }

        static void BaitedInterrupts()
        {
            for (int tier = 1; tier <= 3; tier++)
            {
                int flight = AirFlight(tier);
                foreach (float before in new[] { 0.02f, 0.1f, 0.3f, 0.5f, 0.75f, 0.85f, 1.2f, 2f })
                {
                    bool steady = Bait(tier, before, flight);
                    bool want = before < SpellTiers.BaitWindow;
                    Check("air " + SpellTiers.Roman(tier) + " landing " + N(before) + " s after the rune was thrown away", want ? "steady hands" : "nothing", steady ? "steady hands" : "nothing", steady == want);
                }
            }

            // only what would have knocked a rune out
            foreach (byte spell in new[] { Fire, Ice, Bolt, Earth })
                for (int tier = 1; tier <= 3; tier++)
                {
                    Clear();
                    Projectile p = null;
                    Draw3(foe, GestureTemplates.Kenaz, 0.8f);
                    p = Throw(me, spell, tier, At(0f, 1.35f, 4.6f), Chest(foe));
                    Hands(foe).BotCancelDraw();
                    Seconds(0.7f);
                    bool want = spell == Earth && tier == 3;
                    Check(Names[spell] + " " + SpellTiers.Roman(tier) + " right after the rune was thrown away", want ? "steady hands" : "nothing", Hands(foe).Steady ? "steady hands" : "nothing", Hands(foe).Steady == want);
                }

            GestureCaster h = Hands(foe);
            int air = AirFlight(2);

            Clear();
            h.BotBeginDraw();
            h.BotStrokePoint(Vector2.zero);
            h.BotStrokePoint(new Vector2(0.04f, 0f));                   // 36 px of the 60 it takes
            h.BotCancelDraw();
            Throw(me, Air, 2, At(Hand.x, Hand.y, Hand.z), Chest(foe));
            Step(air + 3);
            Check("air after a flick of the pen, no rune to see", "nothing", h.Steady ? "steady hands" : "nothing", !h.Steady);

            Clear();
            Throw(me, Air, 2, At(Hand.x, Hand.y, Hand.z), Chest(foe));
            Step(air + 3);
            Check("air at somebody who drew nothing", "nothing", h.Steady ? "steady hands" : "nothing", !h.Steady);

            Clear();
            Draw3(foe, GestureTemplates.Kenaz, 0.8f);
            h.BotCancelDraw();
            Draw3(foe, GestureTemplates.Kenaz, 0.8f);
            Throw(me, Air, 2, At(Hand.x, Hand.y, Hand.z), Chest(foe));
            Step(air + 3);
            Check("thrown away, and already drawing the next when the air lands", "interrupted, fire locked", (h.BotDrawing ? "still drawing" : "out of the hand") + ", locked " + N(h.LockLeft(h.SpellByIndex(Fire))) + " s"
                  + (h.Steady ? ", steady" : ""), !h.BotDrawing && !h.Steady && h.LockLeft(h.SpellByIndex(Fire)) > 3f);

            Clear();
            Draw3(foe, GestureTemplates.Kenaz, 0.8f);
            h.BotCancelDraw();
            Throw(foe, Earth, 3, At(0f, 3f, 5f), At(0f, 0f, 5f));
            Seconds(0.6f);
            Check("one's own earth III at one's own feet", "no bait", h.Steady ? "steady hands" : "nothing", !h.Steady);

            Clear();
            Draw3(foe, GestureTemplates.Kenaz, 0.8f);
            h.BotCancelDraw();
            Patch(GroundEffect.Shock, 0f, 6f);
            Seconds(0.7f);
            Check("a shock patch underfoot", "no bait", h.Steady ? "steady hands" : "nothing", !h.Steady);

            for (int tier = 1; tier <= 3; tier++)
            {
                int k = tier;
                Withstands("an air " + SpellTiers.Roman(k) + " lands", () => Throw(me, Air, k, At(Hand.x, Hand.y, Hand.z), Chest(foe)), 0.6f);
            }
            Withstands("an earth III lands on them", () => Throw(me, Earth, 3, At(Hand.x, Hand.y, Hand.z), Chest(foe)), 1.6f);
            Withstands("a shock patch lies under them for 2 s", () => Patch(GroundEffect.Shock, 0f, 6f, 2.5f, 2f), 2.2f);

            // the shove is not taken away
            {
                Clear();
                Steadied(foe);
                Draw3(foe, GestureTemplates.Kenaz, 0.8f);
                Vector3 stood = Local(foe);
                Throw(me, Air, 2, At(Hand.x, Hand.y, Hand.z), Chest(foe));
                Seconds(0.6f);
                Check("an air II at steady hands still shoves", "over 2 m", N((Local(foe) - stood).magnitude) + " m", (Local(foe) - stood).magnitude > 2f);
            }

            // for one rune, begun in time
            foreach (float wait in new[] { 0f, 2f, 3.9f, 4.1f })
            {
                Clear();
                Steadied(foe);
                if (wait > 0f) Seconds(wait);
                Draw3(foe, GestureTemplates.Kenaz, 0.8f);
                Throw(me, Air, 2, At(Hand.x, Hand.y, Hand.z), Chest(foe));
                Seconds(0.6f);
                bool want = wait < SpellTiers.SteadySeconds;
                Check("begun " + N(wait) + " s after the bait", want ? "cannot be knocked out" : "knocked out", h.BotDrawing ? "still drawing" : "knocked out", h.BotDrawing == want);
            }
            {
                Clear();
                Steadied(foe);
                Draw3(foe, GestureTemplates.Kenaz, 1f);
                h.BotFinishDraw(h.SpellByIndex(Fire), CastQuality.Clean);
                h.BotDrop();
                Draw3(foe, GestureTemplates.Laguz, 0.8f);
                Throw(me, Air, 2, At(Hand.x, Hand.y, Hand.z), Chest(foe));
                Seconds(0.6f);
                Check("the rune after that one", "knocked out", h.BotDrawing ? "still drawing" : "knocked out", !h.BotDrawing);

                Clear();
                Steadied(foe);
                h.BotBeginDraw();
                h.BotCancelDraw();
                Check("a flick does not use it up", "still steady", h.Steady ? "steady" : "gone", h.Steady);
                Draw3(foe, GestureTemplates.Kenaz, 0.8f);
                h.BotCancelDraw();
                Check("a rune thrown away does", "gone", h.Steady ? "steady" : "gone", !h.Steady);

                Clear();
                Steadied(foe);
                Draw3(foe, GestureTemplates.Kenaz, 0.8f);
                h.Interrupt();
                Check("a menu or a ledge still takes the hand off it, and leaves it for the next", "not drawing, steady", (h.BotDrawing ? "drawing" : "not drawing") + (h.Steady ? ", steady" : ", gone"), !h.BotDrawing && h.Steady);

                Clear();
                Draw3(foe, GestureTemplates.Kenaz, 0.8f);
                h.BotCancelDraw();
                int baits = GestureCaster.Baits;
                Throw(me, Air, 1, At(-0.1f, 1.35f, 0.5f), Chest(foe));
                Throw(third, Air, 1, At(0.1f, 1.35f, 0.5f), Chest(foe));
                Step(air + 5);
                Near("two airs at one rune thrown away: baits", 1f, GestureCaster.Baits - baits, 0f);

                Clear();
                Steadied(foe);
                foe.GetComponent<Health>().TakeDamage(5000f, me.AttackerId);
                Step(3);
                Check("dead", "gone with the life", h.Steady ? "steady" : "gone", !h.Steady);
                Seconds(3.5f);
            }

            // what is seen of it: the sparks while it is there, and nothing left behind after
            {
                Clear();
                Steadied(foe);
                Step(3);
                bool there = foe.GetComponent<SteadyHands>() != null && foe.Steady.Value;
                Seconds(SpellTiers.SteadySeconds + 1f);
                bool gone = foe.GetComponent<SteadyHands>() == null && !foe.Steady.Value && GameObject.Find("Steady") == null;
                Check("the sparks round the hands", "there, and gone with it", (there ? "there" : "missing") + ", " + (gone ? "gone" : "left behind"), there && gone);
            }

            // the player's own hands
            {
                Clear();
                Put(foe, 0f, 6f, 180f);
                GestureCaster mine = Hands(me);
                typeof(GestureCaster).GetMethod("BeginDraw", Hidden).Invoke(mine, null);
                typeof(GestureCaster).GetField("strokeLength", Hidden).SetValue(mine, 200f);
                typeof(GestureCaster).GetMethod("CancelDraw", Hidden).Invoke(mine, null);
                Throw(foe, Air, 2, At(0f, 1.35f, 5.5f), Chest(me));
                Step(air + 5);
                Check("the player throws a rune away and the air lands", "steady hands, free to move", (mine.Steady ? "steady" : "nothing") + ", speed x" + N(Body(me).SpeedMultiplier),
                      mine.Steady && Body(me).SpeedMultiplier == 1f && !Body(me).SprintLocked);
                mine.LoseSteady();
            }
        }
        // ---------------------------------------------------------------- bots at it

        /// <summary>Whether bots do these things themselves, the whole brain running: a sharp one, and none at 0 %.</summary>
        static void BotsAtIt(float skill)
        {
            float was = BotBrain.Skill;
            bool ignored = BotBrain.IgnoreHumans;
            BotBrain.Skill = skill;
            BotBrain.IgnoreHumans = false;
            BotBrain brain = foe.GetComponent<BotBrain>();
            GestureCaster h = Hands(foe);
            string at = " at " + N(skill * 100f) + " %";
            try
            {
                // an air shot thrown from 14 m at a bot that has just begun a rune
                int trials = 0, steady = 0, caught = 0;
                for (int n = 0; n < 16; n++)
                {
                    Clear();
                    Put(foe, 0f, 14f, 180f);
                    brain.enabled = true;
                    bool began = false;
                    for (int f = 0; f < 600 && !began; f++) { Step(1); began = h.BotDrawing; }
                    if (!began) { brain.enabled = false; continue; }
                    Step(12);
                    trials++;
                    Throw(me, Air, 2, At(Hand.x, Hand.y, Hand.z), Chest(foe));
                    bool got = false;
                    float locked = 0f;
                    for (int f = 0; f < 60; f++)
                    {
                        Step(1);
                        got |= h.Steady;
                        foreach (byte s in Attacks) locked = Mathf.Max(locked, h.LockLeft(h.SpellByIndex(s)));
                    }
                    if (got) steady++; else if (locked > 0f) caught++;
                    brain.enabled = false;
                }
                Check("air from 14 m at a bot drawing" + at, skill > 0.9f ? "baited more than a third of the time" : "never baited",
                      steady + " of " + trials + " baited, " + caught + " locked by it", trials > 8 && (skill > 0.9f ? steady * 3 > trials : steady == 0));

                // what it throws at somebody who keeps holding a fire
                int fires = 0, others = 0;
                Clear();
                Put(foe, 0f, 10f, 180f);
                brain.enabled = true;
                var known = new HashSet<Projectile>();
                for (int f = 0; f < 60 * 40; f++)
                {
                    if (Hands(me).HeldTier == 0) Hold(me, Fire, 2);
                    me.GetComponent<Health>().ResetToFull();
                    foe.GetComponent<Health>().ResetToFull();
                    Step(1);
                    foreach (Projectile p in Projectile.Live)
                        if (p != null && p.Owner == foe.transform && known.Add(p))
                        {
                            Spell s = (Spell)typeof(Projectile).GetField("spell", Hidden).GetValue(p);
                            if (s == h.SpellByIndex(Fire)) fires++; else others++;
                        }
                }
                brain.enabled = false;
                Check("40 s against somebody who holds fire all the time" + at, skill > 0.9f ? "hardly any fire" : "fire like anything else",
                      fires + " fires and " + others + " others", skill > 0.9f ? fires * 8 <= others : fires > 0);
            }
            finally
            {
                brain.enabled = false;
                BotBrain.Skill = was;
                BotBrain.IgnoreHumans = ignored;
            }
        }
    }
}
