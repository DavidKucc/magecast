using System;
using System.Collections.Generic;
using System.Reflection;
using MageCast.Combat;
using MageCast.Gestures;
using UnityEditor;
using UnityEngine;

namespace MageCast.EditorTools
{
    /// <summary>
    /// The part of Audit Spells about what is in the hands: a spell that swallows a shot of its own element, an
    /// interrupt somebody was baited into, a rune left hanging in the air. Groups "same", "bait", "hanging".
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
        static void Draw3(PlayerNet p, string rune, float share, bool turned = false)
        {
            GestureCaster hands = Hands(p);
            if (!hands.BotDrawing) hands.BotBeginDraw();
            Vector2[] c = (Vector2[])GestureTemplates.Corners(rune).Clone();
            if (turned) Array.Reverse(c);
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
                typeof(GestureCaster).GetMethod("BeginDraw", Hidden).Invoke(mine, new object[] { null });
                typeof(GestureCaster).GetField("strokeLength", Hidden).SetValue(mine, 200f);
                typeof(GestureCaster).GetMethod("CancelDraw", Hidden).Invoke(mine, null);
                Throw(foe, Air, 2, At(0f, 1.35f, 5.5f), Chest(me));
                Step(air + 5);
                Check("the player throws a rune away and the air lands", "steady hands, free to move", (mine.Steady ? "steady" : "nothing") + ", speed x" + N(Body(me).SpeedMultiplier),
                      mine.Steady && Body(me).SpeedMultiplier == 1f && !Body(me).SprintLocked);
                mine.LoseSteady();
            }
        }

        // ---------------------------------------------------------------- a rune left hanging in the air

        static HangingRune Hanging()
        {
            for (int i = HangingRune.All.Count - 1; i >= 0; i--) if (HangingRune.All[i] != null && HangingRune.All[i].Hangs) return HangingRune.All[i];
            return null;
        }

        static int HangCount()
        {
            int n = 0;
            foreach (HangingRune r in HangingRune.All) if (r != null && r.Hangs) n++;
            return n;
        }

        /// <summary>What it could become, by the spells' names.</summary>
        static string Could(HangingRune r)
        {
            var runes = new List<string>();
            RuneSegments.CouldBecome(r.Corners, runes);
            var names = new List<string>();
            foreach (string id in runes) names.Add(Names[SpellOfRune(id)]);
            return string.Join("/", names.ToArray());
        }

        static byte SpellOfRune(string id)
        {
            foreach (byte s in new[] { Fire, Ice, Bolt, Air, Earth, Ward }) if (Hands(me).SpellByIndex(s).gesture == id) return s;
            return GestureCaster.MisfireId;
        }

        /// <summary>A bot draws a share of a rune and throws it away.</summary>
        static HangingRune LeftBy(PlayerNet p, string rune, float share)
        {
            Draw3(p, rune, share);
            Hands(p).BotCancelDraw();
            return Hanging();
        }

        /// <summary>The player takes one up, as a press of LMB with it under the crosshair does.</summary>
        static bool TakeByHand(HangingRune r)
        {
            typeof(GestureCaster).GetMethod("BeginDraw", Hidden).Invoke(Hands(me), new object[] { r });
            return (bool)typeof(GestureCaster).GetField("taken", Hidden).GetValue(Hands(me));
        }

        /// <summary>...draws on towards a rune, a share of what is missing...</summary>
        static void PenOn(Vector2[] corners, string rune, float share)
        {
            Vector2[] rest = RuneSegments.Rest(corners, rune);
            Type t = typeof(GestureCaster);
            var pts = (List<Vector2>)t.GetField("stroke", Hidden).GetValue(Hands(me));
            float length = 0f, whole = 0f;
            for (int i = 1; i < rest.Length; i++) whole += Vector2.Distance(rest[i - 1], rest[i]) * 90f;
            Vector2 origin = pts[pts.Count - 1];
            for (int i = 1; i < rest.Length; i++)
            {
                float piece = Vector2.Distance(rest[i - 1], rest[i]) * 90f;
                for (float along = 4f; along <= piece && length < whole * share; along += 4f)
                {
                    pts.Add(origin + (Vector2.Lerp(rest[i - 1], rest[i], along / piece) - rest[0]) * 90f);
                    length += 4f;
                }
            }
            t.GetField("strokeLength", Hidden).SetValue(Hands(me), length);
        }

        /// <summary>...and lets go.</summary>
        static int LetGo()
        {
            Type t = typeof(GestureCaster);
            FieldInfo log = t.GetField("logCasts", Hidden);
            bool logged = (bool)log.GetValue(Hands(me));
            log.SetValue(Hands(me), false);
            t.GetMethod("EndDraw", Hidden).Invoke(Hands(me), null);
            log.SetValue(Hands(me), logged);
            return Hands(me).HeldTier;
        }

        static string Place(HangingRune r) { return r == null ? "nothing hangs" : (r.Corners.Length - 1) + (r.Corners.Length == 2 ? " line" : " lines") + ", could be " + Could(r); }

        /// <summary>Every rune, from both ends, broken off after every share of it: what is left, and that it can be finished.</summary>
        static void WhatHangs(byte spell)
        {
            string rune = Hands(me).SpellByIndex(spell).gesture;
            foreach (bool turned in new[] { false, true })
                foreach (float share in new[] { 0.2f, 0.35f, 0.5f, 0.65f, 0.8f, 0.95f, 1f })
                {
                    Clear();
                    Put(me, 0f, 1f, 0f);
                    Draw3(foe, rune, share, turned);
                    Hands(foe).Interrupt(true, true);
                    HangingRune r = Hanging();
                    string what = Names[spell] + (turned ? " from its other end" : "") + ", " + N(share * 100f) + " % drawn";
                    if (r == null) { Check(what, "something hangs", "nothing hangs", false); continue; }
                    string left = Place(r);
                    Vector2[] corners = (Vector2[])r.Corners.Clone();
                    var could = new List<string>();
                    RuneSegments.CouldBecome(corners, could);
                    bool ok = could.Contains(rune) && corners.Length - 1 < GestureTemplates.Corners(rune).Length - 1 + 1;

                    // finished by hand to each of them: the game's own reader has to say so
                    var made = new List<string>();
                    foreach (string goal in could)
                    {
                        Hands(me).LoseSteady();
                        if (Hands(me).HeldTier > 0) typeof(GestureCaster).GetMethod("ClearHeld", Hidden).Invoke(Hands(me), null);
                        if (HangCount() == 0) HangingRune.Spawn(HangingRune.NextId(), corners, At(0f, 3.4f, 6f), 4f, foe.AttackerId);
                        if (!TakeByHand(Hanging())) { made.Add(Names[SpellOfRune(goal)] + ": not taken"); ok = false; continue; }
                        PenOn(corners, goal, 1f);
                        int tier = LetGo();
                        string got = InHand(me);
                        made.Add(got);
                        if (tier < 2 || Hands(me).HeldSpell.gesture != goal) ok = false;
                    }
                    Check(what, "hangs, and can be finished to any of those", left + " -> finished: " + string.Join(", ", made.ToArray()), ok);
                }
        }

        static void HangingWhen()
        {
            GestureCaster h = Hands(foe);
            Action<string, bool, Action> after = (name, want, how) =>
            {
                Clear();
                how();
                Check(name, want ? "hangs" : "nothing hangs", Place(Hanging()), (Hanging() != null) == want);
            };
            after("thrown away with the right button", true, () => { Draw3(foe, GestureTemplates.Kenaz, 0.8f); h.BotCancelDraw(); });
            for (int tier = 1; tier <= 3; tier++)
            {
                int k = tier;
                after("knocked out by air " + SpellTiers.Roman(k), true, () => { Draw3(foe, GestureTemplates.Kenaz, 0.8f); Throw(me, Air, k, At(Hand.x, Hand.y, Hand.z), Chest(foe)); Seconds(0.5f); });
            }
            after("knocked out by somebody's earth III", true, () => { Draw3(foe, GestureTemplates.Kenaz, 0.8f); Throw(me, Earth, 3, At(0f, 3f, 5f), At(0f, 0f, 5.5f)); Seconds(0.5f); });
            after("knocked out by one's own earth III", false, () => { Draw3(foe, GestureTemplates.Kenaz, 0.8f); Throw(foe, Earth, 3, At(0f, 3f, 5f), At(0f, 0f, 5f)); Seconds(0.5f); });
            after("in a shock patch", false, () => { Draw3(foe, GestureTemplates.Kenaz, 0.8f); Patch(GroundEffect.Shock, 0f, 6f); Seconds(0.7f); });
            after("a menu, a ledge or a death in the way", false, () => { Draw3(foe, GestureTemplates.Kenaz, 0.8f); h.Interrupt(); });
            after("a flick", false, () => { h.BotBeginDraw(); h.BotStrokePoint(Vector2.zero); h.BotStrokePoint(new Vector2(0.03f, 0.03f)); h.BotCancelDraw(); });
            after("a fizzle", false, () => { Draw3(foe, GestureTemplates.Kenaz, 0.8f); h.BotFinishDraw(null, CastQuality.Fizzle); });
            after("finished and sent", false, () => { Draw3(foe, GestureTemplates.Kenaz, 1f); h.BotFinishDraw(h.SpellByIndex(Fire), CastQuality.Clean); h.BotSend(At(0f, 1f, -9f)); Step(3); });
            after("air at steady hands", false, () => { Steadied(foe); Draw3(foe, GestureTemplates.Kenaz, 0.8f); Throw(me, Air, 2, At(Hand.x, Hand.y, Hand.z), Chest(foe)); Seconds(0.5f); });
            after("killed while drawing", false, () => { Draw3(foe, GestureTemplates.Kenaz, 0.8f); foe.GetComponent<Health>().TakeDamage(5000f, me.AttackerId); Step(3); if (h.BotDrawing) h.Interrupt(); });
            Seconds(3.5f);

            // where
            Clear();
            HangingRune r = LeftBy(foe, GestureTemplates.Kenaz, 0.8f);
            Near("it hangs above the ground at", SpellTiers.HangHeight, r.transform.position.y - Stage.y, 0.05f, " m");
            Near("...from whoever left it", 0f, new Vector2(r.transform.position.x - foe.transform.position.x, r.transform.position.z - foe.transform.position.z).magnitude, 0.05f, " m");
            foreach (float roof in new[] { 2.6f, 3.2f, 5f, 9f })
            {
                Clear();
                Box(0f, roof + 0.25f, 6f, 4f, 0.5f, 4f);
                r = LeftBy(foe, GestureTemplates.Kenaz, 0.8f);
                float high = r.transform.position.y - Stage.y;
                Check("under a roof at " + N(roof) + " m", "at " + N(Mathf.Clamp(roof - 0.6f, 2.2f, SpellTiers.HangHeight)) + " m", N(high) + " m", high < roof && Mathf.Abs(high - Mathf.Clamp(roof - 0.6f, 2.2f, SpellTiers.HangHeight)) < 0.06f);
            }

            // how long
            Clear();
            r = LeftBy(foe, GestureTemplates.Kenaz, 0.8f);
            float lived = 0f;
            while (r != null && r.Hangs && lived < 8f) { Step(1); lived += dt; }
            Near("it hangs for", SpellTiers.HangSeconds, lived, 0.05f, " s");
            Seconds(0.8f);
            Check("...and then there is nothing left of it", "gone", UnityEngine.Object.FindObjectsOfType<HangingRune>().Length + " objects", UnityEngine.Object.FindObjectsOfType<HangingRune>().Length == 0);

            // one a player
            Clear();
            LeftBy(foe, GestureTemplates.Kenaz, 0.8f);
            LeftBy(foe, GestureTemplates.Ehwaz, 0.8f);
            Check("the same player leaves another", "the first goes", HangCount() + " hang, the last " + Place(Hanging()), HangCount() == 1 && Hanging().Corners.Length - 1 >= 2);
            LeftBy(third, GestureTemplates.Kenaz, 0.8f);
            Check("somebody else leaves one", "both hang", HangCount() + " hang", HangCount() == 2);

            // a bait and a rune in the air at once
            Clear();
            Draw3(foe, GestureTemplates.Kenaz, 0.8f);
            h.BotCancelDraw();
            Throw(me, Air, 2, At(0f, 1.35f, 4f), Chest(foe));
            Seconds(0.3f);
            Check("thrown away, and the air wasted on it", "steady hands and a rune in the air", (h.Steady ? "steady" : "not steady") + ", " + Place(Hanging()), h.Steady && Hanging() != null);
        }

        static void HangingTaken()
        {
            string kenaz = GestureTemplates.Kenaz;
            HangingRune r;

            // by whom
            foreach (PlayerNet who in new[] { me, third, foe })
            {
                Clear();
                Put(me, 0f, 1f, 0f);
                Put(third, 3f, 2f, 0f);
                r = LeftBy(foe, kenaz, 0.8f);
                Vector2[] corners = r.Corners;
                string name = who == me ? "an enemy, by hand" : who == third ? "an enemy, a bot" : "its author";
                if (who == me) { TakeByHand(r); PenOn(corners, kenaz, 1f); LetGo(); }
                else
                {
                    Hands(who).BotBeginDraw(r);
                    foreach (Vector2 p in RuneSegments.Rest(corners, kenaz)) Hands(who).BotStrokePoint((p - corners[corners.Length - 1]) * GestureCaster.BotSeed);
                    Hands(who).BotFinishDraw(Hands(who).SpellByIndex(Fire), CastQuality.Clean);
                }
                Step(2);
                Check("finished by " + name, "a fire in the hand, nothing in the air", InHand(who) + ", " + HangCount() + " hang", Hands(who).HeldTier >= 2 && Hands(who).HeldSpell.gesture == kenaz && HangCount() == 0);
            }

            // two at once: the first has it
            Clear();
            Put(me, 0f, 1f, 0f);
            Put(third, 3f, 2f, 0f);
            r = LeftBy(foe, kenaz, 0.8f);
            Hands(third).BotBeginDraw(r);
            bool second = TakeByHand(r);
            Check("two reach for it at once", "the first has it, the second begins a new one", (Hands(third).BotDrawing ? "first draws" : "first has nothing") + ", second " + (second ? "has it too" : Hands(me).BotDrawing ? "draws a new one" : "stands there"),
                  Hands(third).BotDrawing && !second && Hands(me).BotDrawing);
            Hands(me).Interrupt();

            // told too late by the server: while drawing, and with the spell already made
            Clear();
            Put(me, 0f, 1f, 0f);
            r = LeftBy(foe, kenaz, 0.8f);
            ushort id = r.Id;
            TakeByHand(r);
            Hands(me).RuneRefused(id);
            Check("the server says no, while it is being drawn", "out of the hand, nothing hangs", (Hands(me).BotDrawing ? "still drawing" : "not drawing") + ", " + HangCount() + " hang, speed x" + N(Body(me).SpeedMultiplier),
                  !Hands(me).BotDrawing && HangCount() == 0 && Body(me).SpeedMultiplier == 1f && !Body(me).SprintLocked);
            Clear();
            Put(me, 0f, 1f, 0f);
            r = LeftBy(foe, kenaz, 0.8f);
            id = r.Id;
            Vector2[] lines = r.Corners;
            TakeByHand(r); PenOn(lines, kenaz, 1f); LetGo();
            Hands(me).RuneRefused((ushort)(id + 1));
            string still = InHand(me);
            Hands(me).RuneRefused(id);
            Check("...and with the spell already in the hand", "lost; no other spell is", "after a no to another rune " + still + ", after this one " + InHand(me), still != "nothing" && Hands(me).HeldTier == 0);

            // from where: how far off, from under it, with something in the way; through the game's camera
            ThirdPersonCamera cam = UnityEngine.Object.FindObjectOfType<ThirdPersonCamera>();
            foreach (float off in new[] { 0f, 1f, 2f, 2.5f, 3f, 5f, 6.9f, 7.2f, 10f })
            {
                Clear();
                Put(me, 0f, 6f - off, 0f);
                r = LeftBy(foe, kenaz, 0.8f);
                Put(foe, 20f, 20f, 0f);
                bool found = Seen(cam, r);
                bool want = off >= 2f && off <= 7f;
                Check("looked up at from " + N(off) + " m", want ? "can be taken" : "cannot", found ? "can be taken" : "cannot", found == want);
            }
            Clear();
            Put(me, 0f, 1f, 0f);
            r = LeftBy(foe, kenaz, 0.8f);
            Box(0f, 2.5f, 4f, 6f, 5f, 0.4f);
            Step(1);
            Check("with a wall in between", "cannot", Seen(cam, r) ? "can be taken" : "cannot", !Seen(cam, r));
            Clear();
            Put(me, 0f, 1f, 0f);
            r = LeftBy(foe, kenaz, 0.8f);
            Stand(third, Ward, 2, At(0f, 0f, 3.5f), Vector3.forward, 0);
            Put(third, 0f, 3f, 0f);
            Step(2);
            Check("with somebody and a barrier in between", "can be taken", Seen(cam, r) ? "can be taken" : "cannot", Seen(cam, r));
        }

        /// <summary>Whether there is any way for the player to look so that it is under the crosshair.</summary>
        static bool Seen(ThirdPersonCamera cam, HangingRune r)
        {
            PropertyInfo pitch = typeof(ThirdPersonCamera).GetProperty("Pitch"), yaw = typeof(ThirdPersonCamera).GetProperty("Yaw");
            bool found = false;
            for (float p = -30f; p <= 20f && !found; p += 5f)
                foreach (float y in new[] { 0f, -5f, -10f })                // the shoulder looks past the head
                {
                    pitch.SetValue(cam, p, null);
                    yaw.SetValue(cam, y, null);
                    Step(p == -30f && y == 0f ? 12 : 2);
                    if (HangingRune.Under(cam.AimOrigin, cam.AimDirection, me.transform) == r) { found = true; break; }
                }
            pitch.SetValue(cam, 10f, null);
            return found;
        }

        static void HangingLetGo()
        {
            string kenaz = GestureTemplates.Kenaz;
            GestureCaster mine = Hands(me);
            Type t = typeof(GestureCaster);
            Action<string, Action> back = (name, how) =>
            {
                Clear();
                Put(me, 0f, 1f, 0f);
                HangingRune r = LeftBy(foe, kenaz, 0.8f);
                Vector3 at = r.transform.position;
                string was = Place(r);
                Seconds(1f);
                TakeByHand(r);
                int during = HangCount();
                Seconds(0.5f);
                how();
                HangingRune now = Hanging();
                Check(name, "back where it hung, with the time it had left (2.5 s)", during + " hung meanwhile, then " + Place(now) + (now != null ? ", " + N(now.TimeLeft) + " s, " + N((now.transform.position - at).magnitude) + " m off" : ""),
                      during == 0 && now != null && Place(now) == was && Mathf.Abs(now.TimeLeft - 2.5f) < 0.06f && (now.transform.position - at).magnitude < 0.01f && now.Author == foe.AttackerId);
            };
            back("taken up and let go at once", () => LetGo());
            back("taken up, the last line only made longer", () =>
            {
                var pts = (List<Vector2>)t.GetField("stroke", Hidden).GetValue(mine);
                Vector2 along = (pts[pts.Count - 1] - pts[pts.Count - 5]).normalized;
                for (int i = 0; i < 20; i++) pts.Add(pts[pts.Count - 1] + along * 4f);
                t.GetField("strokeLength", Hidden).SetValue(mine, 80f);
                LetGo();
            });
            back("taken up, and a twitch of 20 px to the side", () =>
            {
                var pts = (List<Vector2>)t.GetField("stroke", Hidden).GetValue(mine);
                for (int i = 0; i < 5; i++) pts.Add(pts[pts.Count - 1] + Vector2.right * 4f);
                t.GetField("strokeLength", Hidden).SetValue(mine, 20f);
                LetGo();
            });
            back("taken up and thrown away with nothing drawn", () => t.GetMethod("CancelDraw", Hidden).Invoke(mine, null));
            back("taken up, and a menu or a ledge in the way", () => mine.Interrupt());
            back("taken up, a line drawn, and a menu in the way", () => { PenOn(new[] { Vector2.zero, new Vector2(-0.85f, -0.53f) }, kenaz, 0.9f); mine.Interrupt(); });
            back("taken up, and an air lands before anything is drawn", () => mine.Interrupt(true, true));

            // nothing of it left
            Action<string, Action> gone = (name, how) =>
            {
                Clear();
                Put(me, 0f, 1f, 0f);
                HangingRune r = LeftBy(foe, kenaz, 0.8f);
                TakeByHand(r);
                how();
                Check(name, "nothing hangs", Place(Hanging()), Hanging() == null);
            };
            gone("taken up, and a shock patch underfoot", () => mine.Interrupt(true));
            gone("taken up, and held past its time", () => { Seconds(SpellTiers.HangSeconds + 0.2f); LetGo(); });
            gone("taken up, and its author leaves another meanwhile (put back it would be two)", () =>
            {
                LeftBy(foe, GestureTemplates.Ehwaz, 0.8f);
                LetGo();
                if (HangCount() == 1) UnityEngine.Object.DestroyImmediate(Hanging().gameObject);
            });

            // left again with more on it
            foreach (bool hit in new[] { false, true })
            {
                Clear();
                Put(me, 0f, 1f, 0f);
                HangingRune r = LeftBy(foe, GestureTemplates.Ehwaz, 0.3f);
                int before = r.Corners.Length - 1;
                Vector2[] c = r.Corners;
                Seconds(2f);
                TakeByHand(r);
                PenOn(c, GestureTemplates.Ehwaz, 0.7f);
                if (hit) mine.Interrupt(true, true); else t.GetMethod("CancelDraw", Hidden).Invoke(mine, null);
                HangingRune now = Hanging();
                Check("taken up, drawn on, and " + (hit ? "knocked out by air" : "thrown away"), "a new one with more lines, for 4 s, over whoever drew on", before + " -> " + Place(now) + (now != null ? ", " + N(now.TimeLeft) + " s" : ""),
                      now != null && now.Corners.Length - 1 > before && now.TimeLeft > 3.9f && now.Author == me.AttackerId && HangCount() == 1);
            }
        }

        static void HangingCooldowns()
        {
            string kenaz = GestureTemplates.Kenaz;
            GestureCaster mine = Hands(me);
            Type t = typeof(GestureCaster);
            var ready = (Dictionary<byte, float>)t.GetField("readyAt", Hidden).GetValue(mine);
            var locked = (Dictionary<byte, float>)t.GetField("lockedUntil", Hidden).GetValue(mine);
            var global = (Dictionary<SpellRole, float>)t.GetField("globalReadyAt", Hidden).GetValue(mine);
            Func<ulong, string> finish = author =>
            {
                Vector2[] c = { Vector2.zero, new Vector2(-0.85f, -0.53f) };
                HangingRune r = HangingRune.Spawn(HangingRune.NextId(), HangingRune.Sized(c), At(0f, 3.4f, 6f), 4f, author);
                TakeByHand(r);
                PenOn(r.Corners, kenaz, 1f);
                LetGo();
                return InHand(me);
            };

            Clear(); Put(me, 0f, 1f, 0f);
            ready[Fire] = Time.time + 2.5f;
            string got = finish(foe.AttackerId);
            float wait = mine.CooldownLeft(mine.SpellByIndex(Fire));
            Check("somebody else's fire, with one's own fire on cooldown", "made, and can be sent at once", got + ", waits " + N(wait) + " s", mine.HeldTier > 0 && wait <= 0f);
            mine.BotSend(At(0f, 1f, 20f));
            Check("...and sending it puts fire on cooldown like any other", N(SpellTiers.ElementCooldown) + " s", N(mine.BlockLeft(mine.SpellByIndex(Fire))) + " s", Mathf.Abs(mine.BlockLeft(mine.SpellByIndex(Fire)) - SpellTiers.ElementCooldown) < 0.05f);

            Clear(); Put(me, 0f, 1f, 0f);
            ready[Fire] = Time.time + 2.5f;
            got = finish(me.AttackerId);
            Check("one's own fire, with fire on cooldown", "NOT READY", got, mine.HeldTier == 0);

            Clear(); Put(me, 0f, 1f, 0f);
            locked[Fire] = Time.time + 3f;
            got = finish(foe.AttackerId);
            Check("somebody else's fire, with fire locked", "LOCKED, nothing made", got, mine.HeldTier == 0);

            Clear(); Put(me, 0f, 1f, 0f);
            global[SpellTiers.RoleOf(Fire)] = Time.time + 1.5f;
            got = finish(foe.AttackerId);
            wait = mine.CooldownLeft(mine.SpellByIndex(Fire));
            Check("somebody else's fire during the global cooldown", "made, and waits it out", got + ", waits " + N(wait) + " s", mine.HeldTier > 0 && Mathf.Abs(wait - 1.5f) < 0.05f);

            // a spell made of a borrowed rune is a spell like any other afterwards
            Clear(); Put(me, 0f, 1f, 0f);
            finish(foe.AttackerId);
            float hp = Hp(me);
            Throw(foe, Fire, 3, At(0f, 1.35f, 5.5f), Chest(me));
            Seconds(0.6f);
            Check("their fire thrown at whoever finished their rune", "swallowed", "damage " + N(hp - Hp(me)) + ", in the hand " + InHand(me), hp - Hp(me) < 0.05f && mine.HeldTier == 0);
            ready[Fire] = Time.time + 2f;
            Check("...and the next fire of one's own waits as ever", "2 s", N(mine.BlockLeft(mine.SpellByIndex(Fire))) + " s", mine.BlockLeft(mine.SpellByIndex(Fire)) > 1.9f);

            // the lock an interrupt puts on its author does not reach whoever takes the rune
            Clear(); Put(me, 0f, 1f, 0f);
            Draw3(foe, kenaz, 0.8f);
            Hands(foe).Interrupt(true, true);
            HangingRune left = Hanging();
            Vector2[] lines = left.Corners;
            TakeByHand(left); PenOn(lines, kenaz, 1f); LetGo();
            Check("knocked out of the foe's hand and finished", "their fire is locked, ours is made", "theirs locked " + N(Hands(foe).LockLeft(Hands(foe).SpellByIndex(Fire))) + " s, in our hand " + InHand(me),
                  Hands(foe).LockLeft(Hands(foe).SpellByIndex(Fire)) > 3f && mine.HeldTier > 0);
        }

        static void HangingBroken()
        {
            foreach (byte spell in Attacks)
                for (int tier = 1; tier <= 3; tier += 2)
                {
                    Clear();
                    Put(third, 5f, 6f, 180f);
                    HangingRune r = LeftBy(third, GestureTemplates.Kenaz, 0.8f);
                    Put(third, 40f, 40f, 0f);
                    Vector3 at = r.transform.position;
                    int broken = HangingRune.Broken;
                    // straight through it, at the foe standing behind and below
                    Put(foe, 5f, 12f, 180f);
                    Step(2);
                    float hp = Hp(foe);
                    Vector3 stood = Local(foe);
                    Vector3 to = Chest(foe), from = spell == Earth ? at + Vector3.up * 1.5f : at + (at - to).normalized * 4f;
                    if (spell == Earth) to = at + Vector3.down * 3.4f;
                    Throw(me, spell, tier, from, to);
                    float seconds = 0f;
                    while (HangingRune.Broken == broken && seconds < 1.5f) { Step(1); seconds += dt; }
                    bool flies = Projectile.Live.Count > 0;
                    Seconds(1f);
                    bool hit = Hp(foe) < hp - 1f || (Local(foe) - stood).magnitude > 0.1f;
                    Check(Names[spell] + " " + SpellTiers.Roman(tier) + " through it", spell == Earth ? "broken, flies on" : "broken, flies on and hits whoever is behind",
                          (HangingRune.Broken > broken ? "broken" : "still there") + (flies ? ", flies on" : ", stopped") + (hit ? ", hits" : ", hits nobody"),
                          HangingRune.Broken == broken + 1 && flies && (hit || spell == Earth) && Hanging() == null);
                }
            foreach (float beside in new[] { 0.3f, 0.6f, 1.2f })
            {
                Clear();
                HangingRune r = LeftBy(foe, GestureTemplates.Kenaz, 0.8f);
                Vector3 at = r.transform.position + Vector3.right * beside;
                Throw(me, Bolt, 2, at + Vector3.back * 4f, at + Vector3.forward * 4f);
                Seconds(0.4f);
                bool want = beside < SpellTiers.HangRadius + 0.18f;
                Check("a lightning passing " + N(beside) + " m beside its middle", want ? "broken" : "still there", Hanging() == null ? "broken" : "still there", (Hanging() == null) == want);
            }
            {
                Clear();
                HangingRune r = LeftBy(foe, GestureTemplates.Kenaz, 0.8f);
                Throw(me, Fire, 3, At(Hand.x, Hand.y, Hand.z), Chest(foe));
                Seconds(0.6f);
                Check("a shot at the chest of whoever stands under it", "still there", Hanging() == r ? "still there" : "broken", Hanging() == r);

                Clear();
                r = LeftBy(foe, GestureTemplates.Kenaz, 0.8f);
                Box(0f, 3f, 4f, 6f, 6f, 0.4f);
                Vector3 at = r.transform.position;
                Throw(me, Fire, 2, at + Vector3.back * 5f, at);
                Seconds(0.6f);
                Check("a shot at it that a wall stops first", "still there", Hanging() == r ? "still there" : "broken", Hanging() == r);

                Clear();
                r = LeftBy(foe, GestureTemplates.Kenaz, 0.8f);
                Rate(20);
                at = r.transform.position;
                Throw(me, Bolt, 1, at + Vector3.back * 5f, at + Vector3.forward * 5f);
                Step(8);
                Rate(60);
                Check("a lightning I through it at 20 frames a second (2.6 m a frame)", "broken", Hanging() == null ? "broken" : "still there", Hanging() == null);

                Clear();
                r = LeftBy(foe, GestureTemplates.Kenaz, 0.8f);
                at = r.transform.position;
                Throw(foe, Fire, 1, at + Vector3.back * 4f, at + Vector3.forward * 4f);
                Seconds(0.4f);
                Check("its author's own shot through it", "broken", Hanging() == null ? "broken" : "still there", Hanging() == null);
                Seconds(1f);
                Check("...and nothing of it is left", "no objects", UnityEngine.Object.FindObjectsOfType<HangingRune>().Length + " objects", UnityEngine.Object.FindObjectsOfType<HangingRune>().Length == 0);

                // broken in the moment it is reached for
                Clear();
                Put(me, 0f, 1f, 0f);
                r = LeftBy(foe, GestureTemplates.Kenaz, 0.8f);
                r.Shatter();
                bool had = TakeByHand(r);
                Check("reached for just after it was broken", "a new rune instead", had ? "taken" : Hands(me).BotDrawing ? "draws a new one" : "stands there", !had && Hands(me).BotDrawing);
                Hands(me).Interrupt();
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

                // somebody's rune hanging 5 m off
                int taken = 0, made = 0;
                trials = 0;
                for (int n = 0; n < 12; n++)
                {
                    Clear();
                    Put(foe, 0f, 12f, 180f);
                    brain.enabled = true;
                    Seconds(0.6f);
                    if (h.BotBusy) { typeof(GestureCaster).GetMethod("ClearHeld", Hidden).Invoke(h, null); if (h.BotDrawing) h.Interrupt(); }
                    trials++;
                    int before = GestureCaster.MadeFromHanging, up = HangingRune.TakenUp;
                    HangingRune.Spawn(HangingRune.NextId(), HangingRune.Sized(new[] { Vector2.zero, new Vector2(-0.85f, -0.53f) }), At(2f, 3.4f, 7f), 4f, third.AttackerId);
                    Seconds(5f);
                    if (HangingRune.TakenUp > up) taken++;
                    if (GestureCaster.MadeFromHanging > before) made++;
                    brain.enabled = false;
                }
                Check("somebody's rune hanging 5 m from a bot" + at, skill > 0.9f ? "finished more than a third of the time" : "left alone",
                      taken + " of " + trials + " taken up, " + made + " finished", skill > 0.9f ? made * 3 > trials : taken == 0);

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
