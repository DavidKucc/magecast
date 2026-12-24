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
    }
}
