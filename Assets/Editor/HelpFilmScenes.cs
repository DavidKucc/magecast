using System;
using System.Collections;
using MageCast.Combat;
using MageCast.Gestures;
using UnityEngine;

namespace MageCast.EditorTools
{
    /// <summary>
    /// What happens in each of the help's clips. a stands on the left and shows the thing, b on the right has it done
    /// to them, c joins where it takes two. The names are the ones HelpScreen asks for.
    /// </summary>
    public static partial class HelpFilm
    {
        static Clip Add(string name, float seconds, Func<IEnumerator> act, Action before = null)
        {
            var k = new Clip { Name = name, Seconds = seconds, Act = act, Before = before };
            clips.Add(k);
            return k;
        }

        /// <summary>The clip from further back, for what goes high or wide.</summary>
        static void Wide(Clip k, float fov = 37f, float lookY = 2.6f, float x = 0f)
        {
            k.Fov = fov;
            k.Look = new Vector3(x, lookY, 0f);
            k.Eye.x = x;
        }

        /// <summary>From behind the left shoulder: what stands across the way is a line from the side.</summary>
        static void Slant(Clip k)
        {
            k.Eye = new Vector3(-6.2f, 3.6f, -7.4f);
            k.Look = new Vector3(-0.5f, 2.2f, 0f);
            k.Fov = 33f;
        }

        static void Scenes()
        {
            // ---- fire
            Add("fire_1", 2.8f, () => Cast(a, Fire, 1, () => Chest(b)));
            Add("fire_2", 4.2f, () => Cast(a, Fire, 2, () => At(2.2f, 0f)));
            Add("fire_3", 3.4f, () => Cast(a, Fire, 3, () => Chest(b)), () => Put(c, 4.1f, 1.3f, -110f));
            Slant(Add("fire_line", 4.6f, FireLineScene));

            // ---- ice
            Add("ice_1", 3.8f, () => HitWalker(Ice, 1));
            Add("ice_2", 4.6f, IcePatchScene);
            Add("ice_3", 3.8f, () => HitWalker(Ice, 3));
            Slant(Add("ice_wall", 4.2f, IceWallScene));

            // ---- lightning
            Add("bolt_1", 2.6f, () => Cast(a, Bolt, 1, () => Chest(b)));
            Add("bolt_2", 3f, () => Cast(a, Bolt, 2, () => Chest(b)), () => { Put(b, 1.6f, -0.3f, -90f); Put(c, 4.2f, 0.9f, -100f); });
            Add("bolt_3", 4.6f, ShockScene);

            // ---- air
            Add("air_1", 3.2f, () => Cast(a, Air, 1, () => Chest(b)), () => Block(4.6f, 0f, 0.8f, 2.6f, 3.2f));
            Wide(Add("air_2", 4.4f, UpdraftScene, () => { Put(b, 13f, -7f, 0f); Block(3.2f, 0.3f, 2.6f, 2.5f, 2.8f); }), 42f, 3f);
            Add("air_vortex", 4.2f, VortexScene);
            Wide(Add("air_leap", 3.4f, LeapScene, () => { Put(b, 13f, -7f, 0f); Block(-0.2f, 0.2f, 0.6f, 1.6f, 3.4f); }), 37f, 2.5f);

            // ---- earth
            // far enough apart for the stone to rise over a wall: from six metres it comes in flat
            Wide(Add("earth_1", 3.6f, () => Cast(a, Earth, 1, () => At(4.2f, 0f)), () => { Put(a, -4.4f, 0f, 90f); Put(b, 4.2f, 0f, -90f); Block(-0.1f, 0f, 0.6f, 1.8f, 3.4f); }), 39f, 2.6f);
            Add("earth_2", 4.6f, FenceScene);
            Add("earth_3", 4f, KnockdownScene, () => { Put(b, 2.4f, -0.4f, -90f); Put(c, 4.2f, 0.9f, -110f); });

            // ---- the barrier
            Slant(Add("ward_1", 3.8f, () => WardScene(1, false)));
            Slant(Add("ward_2", 4.6f, () => WardScene(2, true), () => { Put(b, 3f, -0.8f, -90f); Put(c, 3.4f, 2f, -110f); }));
            Add("ward_3", 5f, DomeScene);

            // ---- the rules
            Clip near = Add("rule_read", 3.6f, ReadScene, () => { Put(a, 0f, 0f, 125f); Put(b, 13f, -7f, 0f); });
            near.Eye = new Vector3(0f, 3f, -8.4f); near.Look = new Vector3(0f, 2.45f, 0f);
            Add("rule_absorb", 4f, AbsorbScene);
            Wide(Add("rule_bait", 5.8f, BaitScene, () => Put(b, 0.8f, 0f, -90f)), 36f, 2.5f, 1.3f);
            Wide(Add("rule_lock", 3.8f, LockScene, () => Put(b, 0.8f, 0f, -90f)), 36f, 2.5f, 1.3f);
            Add("rule_drop", 3.8f, DropScene);
            Clip four = Add("rule_patches", 3.6f, null, () =>
            {
                Put(a, 13f, -7f, 0f); Put(b, 13f, -7f, 0f);
                Patch(GroundEffect.Burn, -4.5f, 0f, 1.4f, a); Patch(GroundEffect.Ice, -1.5f, 0f, 1.4f, a);
                Patch(GroundEffect.Shock, 1.5f, 0f, 1.4f, b); Patch(GroundEffect.Updraft, 4.5f, 0f, 1.4f, b);
            });
            four.Eye = new Vector3(0f, 5.4f, -9.2f); four.Look = new Vector3(0f, 0.7f, 0f); four.Fov = 37f;

            // ---- the controls: through the player's own eyes
            Add("ctl_cast", 4.6f, OwnCastScene, () => { Put(a, 13f, -7f, 0f); Put(b, 5f, 3f, 180f); Own(4.6f, -5.2f, 0f, 4f); }).OwnView = true;
            Add("ctl_cancel", 3.2f, OwnCancelScene, () => { Put(a, 13f, -7f, 0f); Put(b, 5f, 3f, 180f); Own(4.6f, -5.2f, 0f, 4f); }).OwnView = true;
            Add("ctl_place", 4.6f, OwnPlaceScene, () => { Put(a, 13f, -7f, 0f); Put(b, 5f, 3f, 180f); Own(4.6f, -5.2f, 0f, 4f); }).OwnView = true;
            Add("ctl_climb", 3.2f, ClimbScene, () => { Put(b, 13f, -7f, 0f); Put(a, -2.6f, 0f, 90f); Block(2.2f, 0.2f, 3.4f, 2.3f, 3.4f); });

            // ---- the combinations
            Add("combo_water", 3.8f, () => Cast(a, Ice, 2, () => At(1.6f, 0f)), () => { Put(b, 13f, -7f, 0f); Patch(GroundEffect.Burn, 1.6f, 0f); });
            Add("combo_conduct", 3.4f, () => Cast(a, Bolt, 2, () => At(2.4f, 0f)), () => { Put(b, 1.6f, -0.5f, -90f); Put(c, 3.6f, 0.6f, -100f); Patch(GroundEffect.Water, 2.6f, 0f); });
            Add("combo_freeze", 4.4f, FreezeScene, () => { Put(b, 3.1f, 0f, -90f); Patch(GroundEffect.Water, 2.2f, 0f); });
            Wide(Add("combo_wave", 4.2f, () => Cast(a, Air, 2, () => At(-0.7f, 0f)), () => { Put(b, 2f, 0f, -90f); Patch(GroundEffect.Burn, -0.5f, 0f, 1.8f); }), 37f, 2.6f, 1.6f);
            Wide(Add("combo_slip", 4.2f, () => Cast(a, Air, 2, () => At(1.4f, 0f)), () => { Put(b, 1.6f, -0.5f, -90f); Put(c, 2.8f, 0.7f, -100f); Patch(GroundEffect.Ice, 2f, 0f); }), 37f, 2.6f, 1.6f);
            Add("combo_bomb", 4.4f, () => Cast(a, Air, 3, () => At(1.8f, 0f)), () => { Put(b, 4.2f, -0.3f, -90f); Put(c, 0.2f, 0.9f, 80f); Patch(GroundEffect.Ice, 1.8f, 0f); });
            Slant(Add("combo_ram", 4f, () => Cast(a, Air, 2, () => At(-0.8f, 0f, 1.2f)), () => { Put(b, 3.4f, 0f, -90f); IceWall.Spawn(At(-0.8f, 0f), Vector3.right, 2, a.AttackerId, true); }));
            // a slow shot: fire at tier I is only nudged
            Wide(Add("combo_updraft", 4f, () => Cast(b, Ice, 2, () => Chest(a)), () => { Put(b, 4f, 0f, -90f); Patch(GroundEffect.Updraft, 0.8f, 0f, 2f); }), 36f, 2.6f, 0.4f);
            Slant(Add("combo_wet", 4.2f, () => Cast(a, Ice, 1, () => Chest(b)), () => FireLine.Spawn(At(-0.4f, 0f), Vector3.right, 2, me.AttackerId, true)));
            Add("combo_wetshock", 3.2f, () => Cast(a, Bolt, 1, () => Chest(b)), () => Wet.Apply(Hp(b), 6f));
            Add("combo_wetice", 4.2f, WetIceScene, () => { Put(a, 13f, -7f, 0f); Put(b, 3.6f, 0f, -90f); Patch(GroundEffect.Ice, 0f, 0f, 2.2f); Wet.Apply(Hp(b), 6f); });
            Wide(Add("combo_magma", 4.6f, () => Cast(a, Earth, 2, () => At(1.8f, 0f)), () => { Put(b, 13f, -7f, 0f); Patch(GroundEffect.Burn, 1.8f, 0f); }), 34f, 2.3f);
            Wide(Add("combo_mud", 5.2f, MudScene, () => { Put(b, 4.4f, 0f, -90f); Patch(GroundEffect.Water, 1f, 0f); }), 34f, 2.3f);
        }

        static IEnumerator Late(float seconds, IEnumerator part)
        {
            for (var s = Wait(seconds); s.MoveNext();) yield return null;
            while (part.MoveNext()) yield return null;
        }

        // ---------------------------------------------------------------- fire

        /// <summary>A line of fire across the way: b goes through it all the same and burns.</summary>
        static IEnumerator FireLineScene()
        {
            for (var s = Cast(a, Fire, 2, () => At(0f, 0f), true); s.MoveNext();) yield return null;
            for (var s = Wait(0.5f); s.MoveNext();) yield return null;
            Walk(b, 0f, 1f);
            for (var s = Wait(1f); s.MoveNext();) yield return null;
            Walk(b, 0f, 0f);
        }

        // ---------------------------------------------------------------- ice

        /// <summary>b runs across the picture and is hit on the way.</summary>
        static IEnumerator HitWalker(byte spell, int tier)
        {
            Put(b, 3.6f, 1.6f, -100f);
            for (var s = Draw(a, spell, tier); s.MoveNext();) yield return null;
            for (var s = Wait(0.15f); s.MoveNext();) yield return null;
            Walk(b, 0f, 1f);
            for (var s = Wait(0.2f); s.MoveNext();) yield return null;
            Send(a, Chest(b) + new Vector3(-0.8f, 0f, -0.2f));
            for (var s = Wait(1.2f); s.MoveNext();) yield return null;
            Walk(b, 0f, 0f);
        }

        /// <summary>Ice on the floor, and b turning round on it goes on sliding.</summary>
        static IEnumerator IcePatchScene()
        {
            for (var s = Cast(a, Ice, 2, () => At(1.2f, 0f)); s.MoveNext();) yield return null;
            for (var s = Wait(0.5f); s.MoveNext();) yield return null;
            Walk(b, 0f, 1f);
            for (var s = Wait(0.55f); s.MoveNext();) yield return null;
            Walk(b, 0f, -1f);
            for (var s = Wait(1.2f); s.MoveNext();) yield return null;
            Walk(b, 0f, 0f);
        }

        /// <summary>The wall takes b's fire, and is gone with it.</summary>
        static IEnumerator IceWallScene()
        {
            Also(Late(0.9f, Cast(b, Fire, 1, () => Chest(a))));
            return Cast(a, Ice, 2, () => At(-0.9f, 0f), true, 0.25f);
        }

        // ---------------------------------------------------------------- lightning

        /// <summary>The floor under b is live, and the rune b draws on it falls apart.</summary>
        static IEnumerator ShockScene()
        {
            for (var s = Cast(a, Bolt, 3, () => Chest(b)); s.MoveNext();) yield return null;
            for (var s = Wait(0.7f); s.MoveNext();) yield return null;
            for (var s = Stroke(b, Fire, 0.7f); s.MoveNext();) yield return null;
        }

        // ---------------------------------------------------------------- air

        static IEnumerator UpdraftScene()
        {
            for (var s = Cast(a, Air, 2, () => At(0f, 0f)); s.MoveNext();) yield return null;
            for (var s = Wait(0.45f); s.MoveNext();) yield return null;
            Walk(a, 0f, 1f);
            for (var s = Wait(1.5f); s.MoveNext();) yield return null;
            Walk(a, 0f, 0f);
        }

        /// <summary>b's fire goes into a's vortex and comes back to b.</summary>
        static IEnumerator VortexScene()
        {
            Also(Late(0.35f, Cast(b, Fire, 2, () => At(-0.8f, 0f, 1.2f), false, 0.65f)));
            for (var s = Draw(a, Air, 3); s.MoveNext();) yield return null;
            for (var s = Wait(0.5f); s.MoveNext();) yield return null;
            SendAir(a, false, At(-0.8f, 0f));
        }

        static IEnumerator LeapScene()
        {
            Put(a, -4.2f, 0f, 90f);
            for (var s = Draw(a, Air, 2); s.MoveNext();) yield return null;
            Walk(a, 0f, 1f);
            for (var s = Wait(0.4f); s.MoveNext();) yield return null;
            SendAir(a, true, Vector3.zero);
            for (var s = Wait(0.75f); s.MoveNext();) yield return null;
            Walk(a, 0f, 0f);
        }

        // ---------------------------------------------------------------- earth

        /// <summary>The fence round b: walking out of it does not work.</summary>
        static IEnumerator FenceScene()
        {
            for (var s = Cast(a, Earth, 2, () => At(2.2f, -0.9f)); s.MoveNext();) yield return null;
            for (var s = Wait(1.4f); s.MoveNext();) yield return null;
            Walk(b, 0f, 1f);
            for (var s = Wait(1f); s.MoveNext();) yield return null;
            Walk(b, 0f, 0f);
        }

        static IEnumerator KnockdownScene()
        {
            Also(Late(0.9f, Stroke(b, Fire, 1.4f)));
            return Cast(a, Earth, 3, () => At(3.2f, 0f), false, 0.2f);
        }

        // ---------------------------------------------------------------- the barrier

        static IEnumerator WardScene(int tier, bool two)
        {
            Also(Late(0.8f, Cast(b, Fire, 1, () => Chest(a))));
            if (two) Also(Late(1.2f, Cast(c, Ice, 1, () => Chest(a))));
            return Cast(a, Ward, tier, () => Chest(b), false, 0.2f);
        }

        /// <summary>The dome walks with a, keeps b's fire out and lets a's own lightning through.</summary>
        static IEnumerator DomeScene()
        {
            Also(Late(1f, Cast(b, Fire, 1, () => Chest(a))));
            for (var s = Cast(a, Ward, 3, () => Chest(b), false, 0.2f); s.MoveNext();) yield return null;
            for (var s = Wait(0.3f); s.MoveNext();) yield return null;
            Walk(a, 0f, 0.6f);
            for (var s = Wait(0.9f); s.MoveNext();) yield return null;
            for (var s = Draw(a, Bolt, 1); s.MoveNext();) yield return null;
            Walk(a, 0f, 0f);
            for (var s = Wait(0.3f); s.MoveNext();) yield return null;
            Send(a, Chest(b));
        }

        // ---------------------------------------------------------------- the rules

        static IEnumerator ReadScene()
        {
            for (var s = Wait(0.2f); s.MoveNext();) yield return null;
            for (var s = Draw(a, Fire, 3, 1f); s.MoveNext();) yield return null;
        }

        /// <summary>a holds ice, and b's ice does nothing.</summary>
        static IEnumerator AbsorbScene()
        {
            Also(Late(0.7f, Cast(b, Ice, 2, () => Chest(a), false, 0.4f)));
            return Draw(a, Ice, 2);
        }

        /// <summary>b throws a rune away as a's air is coming; the next one not even earth III can knock out of the hand.</summary>
        static IEnumerator BaitScene()
        {
            for (var s = Draw(a, Air, 1); s.MoveNext();) yield return null;
            Also(Stroke(b, Fire, 0.9f, 0.7f));
            for (var s = Wait(0.7f); s.MoveNext();) yield return null;
            Hands(b).BotCancelDraw();
            Send(a, Chest(b));
            for (var s = Wait(0.5f); s.MoveNext();) yield return null;
            Also(Draw(a, Earth, 3, 0.7f));
            for (var s = Wait(0.7f); s.MoveNext();) yield return null;
            Also(Draw(b, Bolt, 2, 1.4f));
            for (var s = Wait(0.3f); s.MoveNext();) yield return null;
            Send(a, b.transform.position);
            for (var s = Wait(1.5f); s.MoveNext();) yield return null;
            Send(b, Chest(a));
        }

        /// <summary>Air knocks the rune out of b's hand, and the element is locked.</summary>
        static IEnumerator LockScene()
        {
            for (var s = Draw(a, Air, 1); s.MoveNext();) yield return null;
            Also(Stroke(b, Fire, 1f));
            for (var s = Wait(0.7f); s.MoveNext();) yield return null;
            Send(a, Chest(b));
        }

        /// <summary>Hit with a spell in the hand: it drops a tier.</summary>
        static IEnumerator DropScene()
        {
            Also(Draw(b, Fire, 3));
            return Late(0.5f, Cast(a, Bolt, 1, () => Chest(b), false, 0.3f));
        }

        // ---------------------------------------------------------------- the controls

        static IEnumerator OwnCastScene()
        {
            for (var s = Wait(0.5f); s.MoveNext();) yield return null;
            for (var s = OwnStroke(Fire, 0.9f); s.MoveNext();) yield return null;
            for (var s = Wait(0.12f); s.MoveNext();) yield return null;
            Mine("EndDraw");
            for (var s = Wait(1f); s.MoveNext();) yield return null;
            Mine("Send");
        }

        static IEnumerator OwnCancelScene()
        {
            for (var s = Wait(0.5f); s.MoveNext();) yield return null;
            for (var s = OwnStroke(Bolt, 1.1f, 0.7f); s.MoveNext();) yield return null;
            for (var s = Wait(0.3f); s.MoveNext();) yield return null;
            Mine("CancelDraw");
        }

        /// <summary>Ice in the hand, the aim lowered to the floor: the outline, WALL by the name, and up it comes.</summary>
        static IEnumerator OwnPlaceScene()
        {
            for (var s = Wait(0.3f); s.MoveNext();) yield return null;
            for (var s = OwnStroke(Ice, 0.7f); s.MoveNext();) yield return null;
            Mine("EndDraw");
            for (var s = Wait(0.3f); s.MoveNext();) yield return null;
            float began = Time.time;
            while (Time.time - began < 0.6f) { LookAt(0f, Mathf.SmoothStep(4f, 24f, (Time.time - began) / 0.6f)); yield return null; }
            for (var s = Wait(0.8f); s.MoveNext();) yield return null;
            Mine("Send");
        }

        static IEnumerator ClimbScene()
        {
            for (var s = Wait(0.3f); s.MoveNext();) yield return null;
            Walk(a, 0f, 1f);
            for (var s = Wait(0.45f); s.MoveNext();) yield return null;
            Body(a).ScriptedJump = true;
            for (var s = Wait(1.35f); s.MoveNext();) yield return null;
            Body(a).ScriptedJump = false;
            Walk(a, 0f, 0f);
        }

        // ---------------------------------------------------------------- the combinations

        /// <summary>Ice into the water: it freezes over, and b slides on it.</summary>
        static IEnumerator FreezeScene()
        {
            for (var s = Cast(a, Ice, 2, () => At(1.2f, 0f)); s.MoveNext();) yield return null;
            for (var s = Wait(0.7f); s.MoveNext();) yield return null;
            Walk(b, 0f, 1f);
            for (var s = Wait(0.6f); s.MoveNext();) yield return null;
            Walk(b, 0f, 0f);
        }

        /// <summary>b, wet, walks onto ice and freezes to it.</summary>
        static IEnumerator WetIceScene()
        {
            for (var s = Wait(0.6f); s.MoveNext();) yield return null;
            Walk(b, 0f, 1f);
            for (var s = Wait(1.75f); s.MoveNext();) yield return null;
            Walk(b, 0f, 0f);
        }

        static IEnumerator MudScene()
        {
            for (var s = Cast(a, Earth, 2, () => At(1f, 0f)); s.MoveNext();) yield return null;
            for (var s = Wait(1.1f); s.MoveNext();) yield return null;
            Walk(b, 0f, 1f);
            for (var s = Wait(2.4f); s.MoveNext();) yield return null;
            Walk(b, 0f, 0f);
        }
    }
}
