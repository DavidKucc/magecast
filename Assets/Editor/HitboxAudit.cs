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
    /// Whether what you see is what you hit: straight shots past and through a body in every pose, each
    /// judged twice -- by the hurtbox (as the game does) and by the skin as it is drawn that frame.
    /// Tools > Arena > Audit Hitboxes, play mode, training. Report also in Library/HitboxAudit.txt.
    ///
    ///   through    the middle of the shot goes through the skin and the game says miss
    ///   touch      the ball visibly brushes the skin (at least 3 cm into it) and the game says miss
    ///   phantom    the game says hit and there is more than 10 cm of air between the ball and the skin
    /// </summary>
    public static class HitboxAudit
    {
        const float Dt = 1f / 60f;

        [MenuItem("Tools/Arena/Audit Hitboxes")]
        public static void Run() { Debug.Log(Report(1500)); }

        public static string Report(int shots)
        {
            if (!EditorApplication.isPlaying || PlayerNet.Local == null) return "[Hitbox] enter play mode with a player in the arena first";
            bool paused = EditorApplication.isPaused;
            float capture = Time.captureDeltaTime, fixedDt = Time.fixedDeltaTime;
            EditorApplication.isPaused = true;
            Time.captureDeltaTime = Time.fixedDeltaTime = Dt;
            var sb = new StringBuilder("[Hitbox] skin against hurtbox, " + shots + " shots a pose and size\n");
            PlayerNet bot = null;
            try
            {
                MatchDirector.RemoveBots();
                Step(2);
                MatchDirector.SpawnBot();
                foreach (PlayerNet p in PlayerNet.All) if (p.IsBot) bot = p;
                BotBrain brain = bot.GetComponent<BotBrain>();
                if (brain != null) brain.enabled = false;
                PlayerMotor motor = bot.GetComponent<PlayerMotor>();
                GestureCaster hands = bot.GetComponent<GestureCaster>();
                Vector3 home = bot.transform.position;
                float yaw = bot.transform.eulerAngles.y;
                motor.ScriptedYaw = yaw;

                Step(40);
                Pose(sb, "standing", bot, shots, 1);
                motor.ScriptedMove = new Vector2(0f, 1f);
                Step(25);
                Pose(sb, "jogging", bot, shots, 2);
                Step(9);
                Pose(sb, "jogging, other leg", bot, shots, 3);
                motor.ScriptedMove = Vector2.zero; motor.TeleportTo(home, yaw); Step(20);
                motor.ScriptedMove = new Vector2(1f, 0f);
                Step(25);
                Pose(sb, "strafing", bot, shots, 4);
                motor.ScriptedMove = Vector2.zero; motor.TeleportTo(home, yaw); Step(20);
                hands.BotBeginDraw();
                Step(30);
                Pose(sb, "drawing", bot, shots, 5);
                hands.BotFinishDraw(hands.SpellByIndex(GestureCaster.FireId), CastQuality.Clean, 0.8f);
                Step(30);
                Pose(sb, "holding a spell", bot, shots, 6);
                hands.BotDrop();
                Step(20);
                motor.ScriptedJump = true;
                Step(18);
                Pose(sb, "in a jump", bot, shots, 7);
                Step(60);
            }
            finally
            {
                MatchDirector.RemoveBots();
                Time.captureDeltaTime = capture;
                Time.fixedDeltaTime = fixedDt;
                EditorApplication.isPaused = paused;
            }
            File.WriteAllText("Library/HitboxAudit.txt", sb.ToString());
            return sb.ToString();
        }

        static void Step(int n) { for (int i = 0; i < n; i++) EditorApplication.Step(); }

        static List<Vector3> Skin(PlayerNet p)
        {
            var points = new List<Vector3>();
            foreach (SkinnedMeshRenderer r in p.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if (!r.enabled) continue;
                var baked = new Mesh();
                r.BakeMesh(baked, true);
                Matrix4x4 m = r.transform.localToWorldMatrix;
                Vector3[] v = baked.vertices;
                int every = Mathf.Max(1, v.Length / 5000);
                for (int i = 0; i < v.Length; i += every) points.Add(m.MultiplyPoint3x4(v[i]));
                Object.DestroyImmediate(baked);
            }
            return points;
        }

        static void Pose(StringBuilder sb, string name, PlayerNet p, int shots, int seed)
        {
            List<Vector3> skin = Skin(p);
            Hurtbox box = p.GetComponent<Hurtbox>();
            Vector3 feet = p.transform.position;
            float top = 0f, wide = 0f, furthest = 0f;
            Vector3 stray = Vector3.zero;
            foreach (Vector3 v in skin)
            {
                top = Mathf.Max(top, v.y - feet.y);
                wide = Mathf.Max(wide, new Vector2(v.x - feet.x, v.z - feet.z).magnitude);
                float d = Vector3.Distance(v, box.Nearest(v));
                if (d > furthest) { furthest = d; stray = v - feet; }
            }
            int far18 = 0, far30 = 0;
            foreach (Vector3 v in skin) { float d = Vector3.Distance(v, box.Nearest(v)); if (d > 0.18f) far18++; if (d > 0.3f) far30++; }
            sb.AppendLine("  " + name + ": " + skin.Count + " points, " + N(top) + " m tall, " + N(wide) + " m at its widest from the middle; furthest skin from the hurtbox "
                          + N(furthest) + " m at " + N(stray.y) + " m up; over 18 cm " + Pct(far18, skin.Count) + ", over 30 cm " + Pct(far30, skin.Count));

            var rnd = new System.Random(seed);
            foreach (KeyValuePair<string, float> size in new[] { new KeyValuePair<string, float>("lightning 0.18", 0.18f), new KeyValuePair<string, float>("fire, ice 0.30", 0.3f), new KeyValuePair<string, float>("air 0.45", 0.45f) })
            {
                float r = size.Value;
                int hits = 0, through = 0, throughMiss = 0, touch = 0, touchMiss = 0, phantom = 0;
                float worst = 0f;
                for (int i = 0; i < shots; i++)
                {
                    float a = (float)rnd.NextDouble() * Mathf.PI * 2f, tilt = ((float)rnd.NextDouble() - 0.5f) * 0.3f;
                    Vector3 dir = new Vector3(Mathf.Cos(a), tilt, Mathf.Sin(a)).normalized;
                    Vector3 side = Vector3.Cross(Vector3.up, dir).normalized;
                    Vector3 mid = feet + side * (((float)rnd.NextDouble() - 0.5f) * 2.2f) + Vector3.up * ((float)rnd.NextDouble() * 2.5f - 0.1f);
                    Vector3 from = mid - dir * 4f, to = mid + dir * 4f;
                    float t; Vector3 at, n;
                    bool hit = box.Sweep(from, to, r, out t, out at, out n);
                    float gap = float.MaxValue;
                    foreach (Vector3 v in skin)
                    {
                        Vector3 rel = v - from;
                        gap = Mathf.Min(gap, (rel - dir * Vector3.Dot(rel, dir)).sqrMagnitude);
                    }
                    gap = Mathf.Sqrt(gap);
                    if (hit) hits++;
                    if (gap < 0.02f) { through++; if (!hit) throughMiss++; }
                    if (gap < r - 0.03f) { touch++; if (!hit) touchMiss++; }
                    if (hit && gap > r + 0.1f) { phantom++; worst = Mathf.Max(worst, gap - r); }
                }
                sb.AppendLine("    " + size.Key + ": " + hits + " hits; through the skin and missed " + throughMiss + "/" + through + "; brushed it and missed " + touchMiss + "/" + touch
                              + " (" + Pct(touchMiss, touch) + "); hit with over 10 cm of air " + phantom + (phantom > 0 ? " (worst " + N(worst) + " m)" : ""));
            }
        }

        static string N(float v) { return v.ToString("0.00", CultureInfo.InvariantCulture); }
        static string Pct(int part, int all) { return all == 0 ? "-" : (100f * part / all).ToString("0.0", CultureInfo.InvariantCulture) + " %"; }
    }
}
