using MageCast.Combat;
using UnityEngine;

namespace MageCast.Gestures
{
    /// <summary>
    /// Somebody on fire: damage over a few seconds, and flames on them for as long as it lasts.
    ///
    /// Put on the one hit by a tier II+ fire -- on every machine, since every machine's copy of the shot
    /// hits them, so everyone sees the flames at once. Only the copy that decides (the server's, or
    /// offline) deals the damage. A second burn does not stack: it restarts the clock, at the stronger
    /// of the two.
    /// </summary>
    public class Burning : MonoBehaviour
    {
        const float Tick = 0.25f;

        Health health;
        float until;
        float perSecond;
        float nextTick;
        ulong attacker;
        bool authoritative;
        GameObject flames;

        public static void Apply(Health target, float perSecond, float seconds, ulong attacker, bool authoritative,
                                 SpellFx.Entry look)
        {
            if (target == null || target.IsDead) return;

            // Wet: fire only steams. No burning, and they are dry again -- the one upside of being soaked.
            if (Wet.Is(target))
            {
                Wet.Remove(target);
                WorldPopups.Word(target.transform, "STEAM", new Color(0.85f, 0.9f, 0.95f));
                return;
            }

            Burning b = target.GetComponent<Burning>();
            bool fresh = b == null;
            if (fresh) b = target.gameObject.AddComponent<Burning>();

            b.health = target;
            b.perSecond = fresh ? perSecond : Mathf.Max(b.perSecond, perSecond);
            b.until = Time.time + seconds;
            b.attacker = attacker;
            b.authoritative |= authoritative;
            if (fresh) b.nextTick = Time.time + Tick;

            if (b.flames == null && look != null && look.status != null)
            {
                b.flames = SpellFx.Play(look.status, target.transform.position, Quaternion.identity,
                                        look.statusScale, target.transform);
                SpellFx.KeepBurning(b.flames, 8f);      // the pack's fire is one puff; this burns on until it ends
                SpellFx.OneShot(look.statusSound, target.transform.position, 0.4f, seconds);   // a loud loop: under the fight
            }
        }

        void Update()
        {
            // Every tick due by now, the one that falls on the very end included, and only then the end: the last
            // one used to be lost to it, and two seconds of burning paid out a second and three quarters.
            float due = Mathf.Min(Time.time, until) + 1e-3f;
            while (authoritative && health != null && !health.IsDead && nextTick <= due)
            {
                nextTick += Tick;
                health.TakeDamage(perSecond * Tick, attacker, DamageCause.Burn);
            }
            if (health == null || health.IsDead || Time.time >= until)
            {
                SpellFx.Release(flames);
                Destroy(this);
            }
        }

        void OnDestroy()
        {
            if (flames != null) SpellFx.Release(flames);
        }
    }
}
