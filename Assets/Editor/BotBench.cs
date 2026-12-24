using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using MageCast.Combat;
using MageCast.Gestures;
using UnityEditor;
using UnityEngine;

namespace MageCast.EditorTools
{
    /// <summary>
    /// Bots fighting each other for a set time, and what came of it: shots, hits, damage and kills by element,
    /// how long somebody lasts from the first wound, at what range people are hit, what they die of that was
    /// their own doing. Play mode, training, on the map in question:
    /// BotBench.Start(6, 0.6f, 180f, 3f, "a") or Tools > Arena > Bot Fight (3 min). The report goes to the
    /// console and to Library/BotBench_&lt;map&gt;_&lt;label&gt;.txt.
    ///
    /// Bots do not use the vortex or the leap, and dodge and aim as bots do: this says how the numbers fall out
    /// between equals, not what a person will find strong.
    /// </summary>
    public static class BotBench
    {
        class Life
        {
            public PlayerNet Who;
            public Health Health;
            public System.Action<float, float> Changed;
            public float Last, WoundedAt = -1f;
            public Vector3 Mark;
            public float FightAt = -99f, BornAt = -99f;       // last gave or took damage; last came to life
            public bool Fresh;
        }

        static readonly List<Life> lives = new List<Life>();
        static readonly Dictionary<string, float> damage = new Dictionary<string, float>();
        static readonly Dictionary<string, int> kills = new Dictionary<string, int>();
        static readonly int[] byRange = new int[5];
        static readonly List<float> toDeath = new List<float>();
        static readonly HashSet<int> seenShields = new HashSet<int>();
        static int selfKills, shields, frames, materials0, meshes0;
        static int checks, going, standing, fighting, alone;
        static readonly List<float> firstContact = new List<float>();
        static float nextCheck;
        static float selfDamage, startedAt, seconds, worstFrame, scaleBefore;
        static string label, map;
        static GameObject stand;

        public static bool Running { get; private set; }

        [MenuItem("Tools/Arena/Bot Fight (3 min)")]
        public static void Run() { Start(6, 0.6f, 180f, 3f, "menu"); }

        public static string Start(int bots, float skill, float forSeconds, float timeScale, string name)
        {
            if (!EditorApplication.isPlaying || PlayerNet.Local == null) return "[Bench] enter play mode with a player in an arena first";
            if (Running) return "[Bench] already running";
            map = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            label = name;
            seconds = forSeconds;
            Forget();
            damage.Clear(); kills.Clear(); toDeath.Clear(); seenShields.Clear();
            System.Array.Clear(byRange, 0, byRange.Length);
            selfKills = shields = frames = 0;
            selfDamage = worstFrame = 0f;
            checks = going = standing = fighting = alone = 0;
            firstContact.Clear();
            stuckAt.Clear();
            nextCheck = 0f;
            HitStats.Reset();
            IceWall.Made = IceWall.Shattered = FireLine.Laid = 0;
            BotBrain.Dodges = BotBrain.Retreats = 0;
            GestureCaster.SoakedShots = GestureCaster.Baits = GestureCaster.Unbrokens = GestureCaster.MadeFromHanging = 0;
            HangingRune.Left = HangingRune.TakenUp = HangingRune.Broken = 0;
            BotBrain.Skill = skill;
            BotBrain.IgnoreHumans = true;

            // the player out of everybody's way
            stand = GameObject.CreatePrimitive(PrimitiveType.Cube);
            stand.transform.position = new Vector3(0f, 59.5f, 0f);
            stand.transform.localScale = new Vector3(6f, 1f, 6f);
            Physics.SyncTransforms();
            PlayerNet.Local.GetComponent<PlayerMotor>().TeleportTo(new Vector3(0f, 60f, 0f), 0f);

            // the practice dummies too, as in a match: they stop shots meant for somebody else
            foreach (TrainingDummy d in Object.FindObjectsOfType<TrainingDummy>())
            {
                foreach (Collider c in d.GetComponentsInChildren<Collider>()) c.enabled = false;
                Hurtbox box = d.GetComponent<Hurtbox>();
                if (box != null) box.enabled = false;
            }

            MatchDirector.RemoveBots();
            for (int i = 0; i < bots; i++) MatchDirector.SpawnBot();
            foreach (PlayerNet p in PlayerNet.All)
            {
                if (!p.IsBot) continue;
                var life = new Life { Who = p, Health = p.GetComponent<Health>() };
                life.Last = life.Health.Current;
                life.Changed = (now, max) => Changed(life, now, max);
                life.Health.Changed += life.Changed;
                lives.Add(life);
            }
            materials0 = Resources.FindObjectsOfTypeAll<Material>().Length;
            meshes0 = Resources.FindObjectsOfTypeAll<Mesh>().Length;
            startedAt = Time.time;
            scaleBefore = Time.timeScale;
            Time.timeScale = timeScale;
            Running = true;
            EditorApplication.update += Watch;
            return "[Bench] " + bots + " bots at " + (skill * 100f).ToString("0") + " % on " + map + " for " + forSeconds + " s";
        }

        static void Forget()
        {
            foreach (Life l in lives) if (l.Health != null) l.Health.Changed -= l.Changed;
            lives.Clear();
        }

        static void Add(Dictionary<string, float> d, string k, float v) { float had; d.TryGetValue(k, out had); d[k] = had + v; }
        static void Add(Dictionary<string, int> d, string k) { int had; d.TryGetValue(k, out had); d[k] = had + 1; }

        static void Changed(Life l, float now, float max)
        {
            float lost = l.Last - now;
            bool wasFull = l.Last >= max - 0.01f;
            l.Last = now;
            if (lost <= 0f) { if (now >= max - 0.01f) { l.WoundedAt = -1f; l.BornAt = Time.time; l.Fresh = true; } return; }
            if (wasFull || l.WoundedAt < 0f) l.WoundedAt = Time.time;

            string cause = l.Health.LastCause.ToString();
            bool own = l.Health.LastAttacker == l.Who.AttackerId || l.Health.LastAttacker == Health.NoAttacker;
            if (own) selfDamage += lost; else Add(damage, cause, lost);
            PlayerNet by = PlayerNet.Find(l.Health.LastAttacker);
            foreach (Life o in lives)
                if (o == l || (!own && o.Who == by))
                {
                    o.FightAt = Time.time;
                    if (o.Fresh && o.BornAt > 0f) firstContact.Add(Time.time - o.BornAt);
                    o.Fresh = false;
                }
            if (!own && by != null && l.Health.LastCause != DamageCause.Burn && l.Health.LastCause != DamageCause.Magma)
            {
                float d = Vector3.Distance(by.transform.position, l.Who.transform.position);
                byRange[d < 4f ? 0 : d < 8f ? 1 : d < 12f ? 2 : d < 18f ? 3 : 4]++;
            }
            if (now > 0f) return;
            if (own) selfKills++; else Add(kills, cause);
            toDeath.Add(Time.time - l.WoundedAt);
            l.WoundedAt = -1f;
        }

        static readonly Dictionary<string, int> stuckAt = new Dictionary<string, int>();

        /// <summary>Where it walks on the spot, and against what.</summary>
        static void Stuck(Life l, PlayerMotor m)
        {
            Vector3 p = l.Who.transform.position;
            Vector3 way = l.Who.transform.rotation * new Vector3(m.ScriptedMove.Value.x, 0f, m.ScriptedMove.Value.y);
            string against = "nothing in the way";
            float nearest = float.MaxValue;
            foreach (RaycastHit h in Physics.CapsuleCastAll(p + Vector3.up * 0.5f, p + Vector3.up * 1.5f, 0.35f, way.normalized, 0.6f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (h.collider.transform.IsChildOf(l.Who.transform) || h.distance >= nearest) continue;
                nearest = h.distance;
                against = h.collider.GetComponentInParent<PlayerNet>() != null ? "somebody" : h.collider.name;
            }
            BotBrain brain = l.Who.GetComponent<BotBrain>();
            object target = typeof(BotBrain).GetField("target", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(brain);
            Add(stuckAt, (target != null ? "fighting" : "wandering") + ", against " + against + " at (" + Mathf.RoundToInt(p.x) + ", " + p.y.ToString("0.0", CultureInfo.InvariantCulture) + ", " + Mathf.RoundToInt(p.z) + ")");
        }

        static void Watch()
        {
            if (!EditorApplication.isPlaying) { Running = false; EditorApplication.update -= Watch; Forget(); return; }
            frames++;
            worstFrame = Mathf.Max(worstFrame, Time.deltaTime);
            foreach (CastShield s in Object.FindObjectsOfType<CastShield>()) if (seenShields.Add(s.GetInstanceID())) shields++;
            // wanting to go somewhere and getting nowhere, second by second
            if (Time.time >= nextCheck)
            {
                nextCheck = Time.time + 1f;
                foreach (Life l in lives)
                {
                    if (l.Who == null || l.Health.IsDead) continue;
                    PlayerMotor m = l.Who.GetComponent<PlayerMotor>();
                    checks++;
                    if (Time.time - l.FightAt < 3f) fighting++;
                    float nearest = float.MaxValue;
                    foreach (Life o in lives) if (o != l && o.Who != null && !o.Health.IsDead) nearest = Mathf.Min(nearest, (o.Who.transform.position - l.Who.transform.position).magnitude);
                    if (nearest > 18f) alone++;
                    bool wants = m.ScriptedMove.HasValue && m.ScriptedMove.Value.sqrMagnitude > 0.1f;
                    float went = (l.Who.transform.position - l.Mark).magnitude;
                    if (wants && went < 0.3f && m.CurrentSlow > 0f) { going++; Stuck(l, m); }
                    if (!wants && went < 0.1f) standing++;
                    l.Mark = l.Who.transform.position;
                }
            }
            if (Time.time - startedAt < seconds) return;
            Running = false;
            EditorApplication.update -= Watch;
            string text = Report();
            File.WriteAllText("Library/BotBench_" + map + "_" + label + ".txt", text);
            Debug.Log(text);
            Time.timeScale = scaleBefore;
            Forget();
            MatchDirector.RemoveBots();
            BotBrain.IgnoreHumans = false;
            if (stand != null) Object.Destroy(stand);
            Transform home = MatchDirector.PickSpawn(PlayerNet.Local);
            if (home != null) PlayerNet.Local.GetComponent<PlayerMotor>().TeleportTo(home.position, home.eulerAngles.y);
        }

        static string N(float v) { return v.ToString("0.0", CultureInfo.InvariantCulture); }

        static string Report()
        {
            float minutes = (Time.time - startedAt) / 60f;
            var sb = new StringBuilder("[Bench] " + map + " " + label + ": " + lives.Count + " bots at " + (BotBrain.Skill * 100f).ToString("0") + " %, " + N(minutes) + " min\n");
            float all = 0f;
            int dead = 0;
            foreach (float v in damage.Values) all += v;
            foreach (int v in kills.Values) dead += v;
            foreach (string cause in System.Enum.GetNames(typeof(DamageCause)))
            {
                float d; int k;
                damage.TryGetValue(cause, out d);
                kills.TryGetValue(cause, out k);
                if (d > 0f || k > 0) sb.AppendLine("  " + cause.PadRight(10) + " damage " + N(d / minutes).PadLeft(6) + "/min (" + N(100f * d / Mathf.Max(1f, all)).PadLeft(4) + " %), kills " + k);
            }
            toDeath.Sort();
            float mean = 0f;
            foreach (float t in toDeath) mean += t;
            sb.AppendLine("  deaths " + N((dead + selfKills) / minutes) + "/min, by their own spell " + selfKills + " (own damage " + N(selfDamage / minutes) + "/min)");
            if (toDeath.Count > 0) sb.AppendLine("  first wound to death: mean " + N(mean / toDeath.Count) + " s, median " + N(toDeath[toDeath.Count / 2]) + " s, shortest " + N(toDeath[0]) + " s, " + toDeath.Count + " deaths");
            sb.AppendLine("  wounded from: under 4 m " + byRange[0] + ", 4-8 " + byRange[1] + ", 8-12 " + byRange[2] + ", 12-18 " + byRange[3] + ", over 18 " + byRange[4]);
            sb.AppendLine("  barriers " + shields + ", ice walls " + IceWall.Made + ", fire lines " + FireLine.Laid + ", dodges " + BotBrain.Dodges + ", retreats " + BotBrain.Retreats);
            sb.AppendLine("  same element in the hand swallowed " + GestureCaster.SoakedShots + " shots; interrupts baited " + GestureCaster.Baits + ", runes that held through one "
                          + GestureCaster.Unbrokens + "; runes left hanging " + HangingRune.Left + ", taken up " + HangingRune.TakenUp + " (spells made of them " + GestureCaster.MadeFromHanging
                          + "), broken " + HangingRune.Broken);
            sb.AppendLine("  " + HitStats.Report().Replace("\n", "\n  "));
 firstContact.Sort();
            sb.AppendLine("  in a fight (gave or took damage in the last 3 s) " + N(100f * fighting / Mathf.Max(1, checks)) + " % of the time alive; nobody within 18 m " + N(100f * alone / Mathf.Max(1, checks))
                          + " %; from respawn to the first blow " + (firstContact.Count > 0 ? N(firstContact[firstContact.Count / 2]) + " s (median)" : "-"));
            sb.AppendLine("  walking on the spot " + N(100f * going / Mathf.Max(1, checks)) + " % of the time, standing still " + N(100f * standing / Mathf.Max(1, checks)) + " %");
            var places = new List<KeyValuePair<string, int>>(stuckAt);
            places.Sort((a, b) => b.Value.CompareTo(a.Value));
            for (int i = 0; i < places.Count && i < 10; i++) sb.AppendLine("    " + places[i].Value + " s " + places[i].Key);
            sb.AppendLine("  materials " + materials0 + " -> " + Resources.FindObjectsOfTypeAll<Material>().Length + ", meshes " + meshes0 + " -> " + Resources.FindObjectsOfTypeAll<Mesh>().Length
                          + "; " + frames + " frames, longest step " + (worstFrame * 1000f).ToString("0") + " ms");
            return sb.ToString();
        }
    }
}
