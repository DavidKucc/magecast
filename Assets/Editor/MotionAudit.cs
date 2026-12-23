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
    /// How the figure moves, measured on its bones as they are drawn: whether the feet hold the ground they
    /// stand on, whether anything snaps when one movement turns into another, where the feet and hands are
    /// against stairs, slopes and walls, and what the body does when it is hit or turned on the spot.
    /// Tools > Arena > Audit Motion, play mode, training. Report in Library/MotionAudit.txt.
    ///
    /// Like Audit Spells it builds a bare stage off the map and steps the game at 60 frames a second, so two
    /// runs give the same numbers. <see cref="Film"/> writes any of the trials as pictures, from a camera
    /// beside the body, for looking at -- numbers do not say how it looks.
    /// </summary>
    public static partial class MotionAudit
    {
        public const string ReportPath = "Library/MotionAudit.txt";
        const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static;
        static readonly Vector3 Stage = new Vector3(420f, 0f, 300f);
        static float Dt = 1f / 60f;

        static PlayerNet me, foe;
        static PlayerMotor motor;
        static ThirdPersonCamera view;
        static Animator figure;
        static GameObject floor;
        static readonly List<GameObject> props = new List<GameObject>();
        static readonly StringBuilder report = new StringBuilder();
        static readonly List<KeyValuePair<string, Action>> queue = new List<KeyValuePair<string, Action>>();
        static string reportFile;
        static float lookYaw;

        static readonly HumanBodyBones[] Bones =
        {
            HumanBodyBones.Hips, HumanBodyBones.Head, HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot,
            HumanBodyBones.LeftToes, HumanBodyBones.RightToes, HumanBodyBones.LeftHand, HumanBodyBones.RightHand,
            HumanBodyBones.LeftLowerLeg, HumanBodyBones.RightLowerLeg
        };
        const int Hips = 0, Head = 1, LF = 2, RF = 3, LT = 4, RT = 5, LH = 6, RH = 7, LK = 8, RK = 9;

        class Frame
        {
            public Vector3 Root;
            public Vector3[] P = new Vector3[10];
            public float HipYaw, Yaw, Speed, Ankle;      // Ankle: between shin and foot, the sharper of the two, degrees
            public bool Grounded, Stale;                    // Stale: nobody saw it, it was in the middle of a hitch
            public string State;
        }
        static readonly List<Frame> film = new List<Frame>();
        /// <summary>The frames around every hard snap, for whoever goes looking for its cause: Library/MotionSnaps.txt.</summary>
        static readonly System.Text.StringBuilder close = new System.Text.StringBuilder();
        static string partName; static int closeUps;

        [MenuItem("Tools/Arena/Audit Motion")]
        public static void Run() { Start(null); }

        public static bool Running { get { return queue.Count > 0; } }

        static readonly string[] All = { "gait jog", "gait sprint", "gait holding", "headings", "change", "turn", "ground", "stairs", "jump", "wall", "hit", "cast", "climb" };

        /// <summary>
        /// Starts it and returns at once. <paramref name="group"/>: comma-separated parts, or null for all. At 30 frames
        /// a second a snap is worth four times as many centimetres as at 60, for the same movement.
        /// </summary>
        public static void Start(string group, int fps = 60, bool hitches = false)
        {
            if (!EditorApplication.isPlaying || PlayerNet.Local == null) { Debug.LogWarning("[Motion] enter play mode with a player in an arena first"); return; }
            if (Running) { Debug.LogWarning("[Motion] already running"); return; }
            Dt = 1f / fps;
            rough = hitches; roughAt = owed = 0;
            report.Length = close.Length = 0;
            reportFile = ReportPath;
            File.WriteAllText(reportFile, "running\n");
            string[] want = group == null ? All : group.Split(',');
            foreach (string part in All)
                if (Array.Exists(want, w => part.StartsWith(w)))
                { string k = part; queue.Add(new KeyValuePair<string, Action>(k, () => Part(k))); }
            EditorApplication.update += Slice;
        }

        /// <summary>
        /// Whose body is watched from here on. Spells are cast by the bot: the player's own hands put down at once
        /// whatever no mouse button is holding.
        /// </summary>
        static void Be(PlayerNet who)
        {
            me = who;
            motor = who.GetComponent<PlayerMotor>();
            figure = who.GetComponentInChildren<Animator>();
        }

        static void AsBot(Action what)
        {
            PlayerNet player = me, bot = foe;
            Clear();
            foe = player; Be(bot);
            try { what(); }
            finally { Clear(); foe = bot; Be(player); }
        }

        static void Part(string k)
        {
            switch (k)
            {
                case "gait jog": Gait(false, false); break;
                case "gait sprint": Gait(true, false); break;
                case "gait holding": AsBot(() => Gait(false, true)); break;
                case "headings": Headings(); break;
                case "change": Changes(); break;
                case "turn": Turns(); break;
                case "ground": Ground(); break;
                case "jump": Jumps(); break;
                case "wall": Walls(); Along(); break;
                case "hit": Hits(); break;
                case "cast": AsBot(Casts); break;
                case "climb": Climbs(); break;
                case "stairs": Risers(); Kerbs(); break;
            }
        }

        static void Slice()
        {
            if (!EditorApplication.isPlaying || queue.Count == 0)
            {
                EditorApplication.update -= Slice;
                queue.Clear();
                File.WriteAllText(reportFile, "[Motion] done\n" + report);
                File.WriteAllText("Library/MotionSnaps.txt", close.ToString());
                Debug.Log("[Motion] done\n" + report);
                if (seen) SeenDone();
                return;
            }
            KeyValuePair<string, Action> next = queue[0];
            queue.RemoveAt(0);
            report.AppendLine("== " + next.Key);
            partName = next.Key; closeUps = 0;
            OnStage(next.Value);
            File.WriteAllText(reportFile, "running, " + queue.Count + " parts to go\n" + report);
        }

        static void OnStage(Action what)
        {
            bool wasPaused = EditorApplication.isPaused;
            float capture = Time.captureDeltaTime, fixedDt = Time.fixedDeltaTime;
            Vector3 home = PlayerNet.Local.transform.position;
            float homeYaw = PlayerNet.Local.transform.eulerAngles.y;
            EditorApplication.isPaused = true;
            Time.captureDeltaTime = Time.fixedDeltaTime = Dt;
            List<Camera> dark = WalkAudit.Blind();
            World.MapEdge.Off = true;
            try { SetUp(); if (seen) MakeGhost(); what(); if (seen && !judged) CompareGhost(partName); }
            catch (Exception e) { report.AppendLine("  STOPPED: " + e); }
            finally
            {
                DropGhost();
                Be(PlayerNet.Local);
                Clear();
                motor.ScriptedMove = null; motor.ScriptedYaw = null; motor.ScriptedSprint = false;
                motor.TeleportTo(home, homeYaw);
                view.LookEnabled = true;
                MatchDirector.RemoveBots();
                if (floor != null) UnityEngine.Object.DestroyImmediate(floor);
                Step(2);
                foreach (Camera c in dark) if (c != null) c.enabled = true;
                World.MapEdge.Off = false;
                Time.captureDeltaTime = capture; Time.fixedDeltaTime = fixedDt;
                EditorApplication.isPaused = wasPaused;
            }
        }

        static void SetUp()
        {
            Be(PlayerNet.Local);
            view = UnityEngine.Object.FindObjectOfType<ThirdPersonCamera>();
            MatchDirector.RemoveBots();
            Step(2);
            MatchDirector.SpawnBot();
            foreach (PlayerNet p in PlayerNet.All) if (p.IsBot) foe = p;
            BotBrain brain = foe.GetComponent<BotBrain>();
            if (brain != null) brain.enabled = false;
            floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "MotionAuditFloor";
            floor.transform.position = Stage + Vector3.down * 0.5f;
            floor.transform.localScale = new Vector3(160f, 1f, 160f);
            floor.GetComponent<Renderer>().material.color = new Color(0.42f, 0.42f, 0.45f);
            Physics.SyncTransforms();
            Step(2);
            Clear();
        }

        static void Clear()
        {
            foreach (GameObject g in props) if (g != null) UnityEngine.Object.DestroyImmediate(g);
            props.Clear();
            foreach (Projectile p in UnityEngine.Object.FindObjectsOfType<Projectile>()) UnityEngine.Object.DestroyImmediate(p.gameObject);
            foreach (SpellZone z in UnityEngine.Object.FindObjectsOfType<SpellZone>()) UnityEngine.Object.DestroyImmediate(z.gameObject);
            foreach (CastShield s in UnityEngine.Object.FindObjectsOfType<CastShield>()) UnityEngine.Object.DestroyImmediate(s.gameObject);
            GestureCaster hands = me.GetComponent<GestureCaster>();
            if (hands.BotDrawing) hands.Interrupt();
            if (hands.HeldTier > 0) hands.BotDrop();
            foreach (string f in new[] { "readyAt", "globalReadyAt", "lockedUntil" })
                ((System.Collections.IDictionary)typeof(GestureCaster).GetField(f, Hidden).GetValue(hands)).Clear();
            foreach (PlayerNet p in new[] { me, foe })
            {
                if (p == null) continue;
                PlayerMotor m = p.GetComponent<PlayerMotor>();
                m.ScriptedMove = Vector2.zero; m.ScriptedSprint = false; m.ScriptedYaw = null;
                p.GetComponent<Health>().ResetToFull();
            }
            view.LookEnabled = false;
            Put(0f, 0f, 0f);
            if (foe.IsBot) foe.GetComponent<PlayerMotor>().ScriptedYaw = 180f;
            foe.GetComponent<PlayerMotor>().TeleportTo(Stage + new Vector3(50f, 0f, 50f), 180f);
            Physics.SyncTransforms();
            Step(45);
        }

        static void Put(float x, float z, float yaw, float y = 0f)
        {
            if (seen) me.GetComponent<OwnerNetworkTransform>().Teleport(Stage + new Vector3(x, y, z), yaw);
            motor.TeleportTo(Stage + new Vector3(x, y, z), yaw);
            Look(yaw);
        }

        /// <summary>The camera, and with it the way the body wants to face -- as the mouse would turn it.</summary>
        static void Look(float yaw)
        {
            lookYaw = yaw;
            if (me.IsBot) { motor.ScriptedYaw = yaw; return; }
            typeof(ThirdPersonCamera).GetProperty("Yaw", Hidden).SetValue(view, yaw, null);
            typeof(ThirdPersonCamera).GetProperty("Pitch", Hidden).SetValue(view, 8f, null);
        }

        static GameObject Box(float x, float y, float z, float sx, float sy, float sz, float pitch = 0f, float yaw = 0f)
        {
            GameObject g = GameObject.CreatePrimitive(PrimitiveType.Cube);
            g.name = "MotionAuditBox";
            g.transform.position = Stage + new Vector3(x, y, z);
            g.transform.localScale = new Vector3(sx, sy, sz);
            g.transform.rotation = Quaternion.Euler(pitch, yaw, 0f);
            g.GetComponent<Renderer>().material.color = new Color(0.6f, 0.52f, 0.42f);
            props.Add(g);
            Physics.SyncTransforms();
            return g;
        }

        // ---------------------------------------------------------------- recording

        static void Step(int frames) { for (int i = 0; i < frames; i++) One(); }

        /// <summary>
        /// A sixtieth of a second: one frame of it, or -- rough -- four, with 50 ms in one piece every 0.4 s, the way a
        /// quick machine that hitches runs. What moves by the frame and not by the time shows only there.
        /// </summary>
        static bool rough, stale;
        static int roughAt, owed;

        static void One()
        {
            stale = false;
            if (rough)
            {
                if (++roughAt % 24 < 2) { owed++; stale = true; return; }
                int parts = owed > 0 ? 1 : 4;
                Time.captureDeltaTime = Time.fixedDeltaTime = Dt * (owed + 1) / parts;     // stepped, the editor goes by the second
                owed = 0;
                for (int i = 0; i < parts; i++) EditorApplication.Step();
                return;
            }
            EditorApplication.Step();
            if (seen) TellGhost();
        }

        /// <summary>Goes on for this long, keeping every frame.</summary>
        static void Go(float seconds)
        {
            int n = Mathf.Max(1, Mathf.RoundToInt(seconds / Dt));
            for (int i = 0; i < n; i++)
            {
                One();
                Frame f = judged ? Look(ghost.transform, ghostFigure, !ghost.ShownInAir) : Look(me.transform, figure, motor.IsGrounded);
                f.Ankle = Mathf.Min(AnkleOf(true), AnkleOf(false));
                f.Stale = stale;
                film.Add(f);
                if (!stale) FillIn();
                if (seen && !judged) FilmGhost();
                if (camera != null) Shoot();
            }
        }

        /// <summary>What nobody saw, between the frames before and after a hitch: straight across.</summary>
        static void FillIn()
        {
            int to = film.Count - 1, from = to - 1;
            while (from >= 0 && film[from].Stale) from--;
            for (int i = from + 1; i < to; i++)
            {
                if (from < 0) continue;
                float k = (i - from) / (float)(to - from);
                film[i].Root = Vector3.Lerp(film[from].Root, film[to].Root, k);
                for (int b = 0; b < film[i].P.Length; b++) film[i].P[b] = Vector3.Lerp(film[from].P[b], film[to].P[b], k);
                film[i].Stale = false;
            }
        }

        static Frame Look(Transform body, Animator a, bool grounded)
        {
            var f = new Frame { Root = body.position, Grounded = grounded };
            for (int b = 0; b < Bones.Length; b++) f.P[b] = a.GetBoneTransform(Bones[b]).position;
            f.HipYaw = a.GetBoneTransform(HumanBodyBones.Hips).eulerAngles.y;
            f.Yaw = body.eulerAngles.y;
            f.Speed = a.GetFloat("Speed");
            AnimatorStateInfo st = a.GetCurrentAnimatorStateInfo(0);
            f.State = Named(st.shortNameHash) + " " + N(st.normalizedTime) + (a.IsInTransition(0) ? " > " + Named(a.GetNextAnimatorStateInfo(0).shortNameHash) : "");
            return f;
        }

        static float AnkleOf(bool left)
        {
            Animator a = judged ? ghostFigure : figure;
            Vector3 foot = a.GetBoneTransform(left ? HumanBodyBones.LeftFoot : HumanBodyBones.RightFoot).position;
            return Vector3.Angle(a.GetBoneTransform(left ? HumanBodyBones.LeftToes : HumanBodyBones.RightToes).position - foot,
                                 a.GetBoneTransform(left ? HumanBodyBones.LeftLowerLeg : HumanBodyBones.RightLowerLeg).position - foot);
        }

        /// <summary>The furthest an ankle was bent up; under 60 degrees or so it is broken.</summary>
        static string Ankles(int from, int to)
        {
            float least = 180f;
            int at = from;
            for (int i = from; i < Mathf.Min(film.Count, to); i++) if (film[i].Ankle < least) { least = film[i].Ankle; at = i; }
            return ", ankle bent to " + least.ToString("0") + " deg" + (least < 60f ? " (" + film[at].State + ", frame " + at + ")" : "");
        }

        static readonly string[] States = { "Locomotion", "JumpUp", "JumpAir", "JumpLand", "JumpBackUp", "JumpBackAir", "JumpBackLand", "JumpRunUp", "JumpRunAir", "JumpRunLand",
                                            "LandRoll", "Climb", "ClimbStand", "Death0", "Death1", "Death2", "Death3" };
        static string Named(int hash)
        {
            foreach (string s in States) if (Animator.StringToHash(s) == hash) return s;
            return hash.ToString();
        }

        static void Press(float x, float z, bool sprint = false)
        {
            motor.ScriptedMove = new Vector2(x, z);
            motor.ScriptedSprint = sprint;
        }

        static float Flat(Vector3 v) { return new Vector2(v.x, v.z).magnitude; }
        static string N(float v) { return v.ToString("0.00", CultureInfo.InvariantCulture); }
        static string N1(float v) { return v.ToString("0.0", CultureInfo.InvariantCulture); }
        static void Say(string what, string how) { report.AppendLine("  " + what + ": " + how); }

        /// <summary>
        /// The hardest snap of a bone between frames, cm: how far it is from where its last two frames were taking
        /// it, relative to the body. A smooth movement, however fast, keeps this small; a cut does not.
        /// </summary>
        static float Snap(int bone, int from, int to) { int at; return Snap(bone, from, to, out at); }

        static float Snap(int bone, int from, int to, out int at)
        {
            float worst = 0f;
            at = from;
            for (int i = Mathf.Max(2, from); i < Mathf.Min(film.Count, to); i++)
            {
                Vector3 a = film[i - 2].P[bone] - film[i - 2].Root, b = film[i - 1].P[bone] - film[i - 1].Root, c = film[i].P[bone] - film[i].Root;
                float snap = (c - 2f * b + a).magnitude;
                if (snap > worst) { worst = snap; at = i; }
            }
            return worst * 100f;
        }

        static string Snaps(int from, int to)
        {
            foreach (int bone in new[] { Hips, Head, LF, RF, LH, RH })
            {
                int at;
                float s = Snap(bone, from, to, out at);
                if (s < (bone == Hips ? 2.5f : bone == Head ? 4f : 8f)) continue;
                close.Append("[" + partName + " #" + (++closeUps) + "] " + Bones[bone] + " " + N1(s) + " cm at frame " + at + " of " + from + ".." + to + "\n");
                for (int i = Mathf.Max(from, at - 4); i <= Mathf.Min(film.Count - 1, at + 3); i++)
                {
                    Quaternion back = Quaternion.Inverse(Quaternion.Euler(0f, film[i].Yaw, 0f));
                    Vector3 p = back * (film[i].P[bone] - film[i].Root) * 100f, h = back * (film[i].P[Hips] - film[i].Root) * 100f;
                    close.Append(string.Format(CultureInfo.InvariantCulture, "   {0}{1,4} {2}: {3,6:F1} {4,6:F1} {5,6:F1}  hips {6,5:F1} {7,5:F1} {8,5:F1}  root y {9:F2} v {10:F1}  yaw {11:F0} hips {12:F0}  speed {13:F2} {14} {15}\n",
                        i == at ? ">" : " ", i, bone, p.x, p.y, p.z, h.x, h.y, h.z, film[i].Root.y, i > 0 ? Flat(film[i].Root - film[i - 1].Root) / Dt : 0f, film[i].Yaw, film[i].HipYaw, film[i].Speed, film[i].Grounded ? "ground" : "air", film[i].State));
                }
            }
            return "snap in one frame, cm: hips " + N1(Snap(Hips, from, to)) + ", head " + N1(Snap(Head, from, to))
                   + ", hands " + N1(Mathf.Max(Snap(LH, from, to), Snap(RH, from, to)))
                   + ", feet " + N1(Mathf.Max(Snap(LF, from, to), Snap(RF, from, to))) + Ankles(from, to);
        }

        /// <summary>How fast a foot travels over the ground while it is on it, m/s (mean), and the share of time a foot is down.</summary>
        static float Slip(int from, int to, out float down)
        {
            float slip = 0f; int on = 0, any = 0;
            var lows = new float[10];
            foreach (int t in new[] { LT, RT })
            {
                lows[t] = float.MaxValue;
                for (int i = from; i < to; i++) lows[t] = Mathf.Min(lows[t], film[i].P[t].y);
            }
            for (int i = from + 1; i < to; i++)
            {
                bool some = false;
                foreach (int t in new[] { LT, RT })
                {
                    float low = lows[t];
                    if (film[i].P[t].y > low + 0.03f || film[i - 1].P[t].y > low + 0.03f) continue;
                    slip += Flat(film[i].P[t] - film[i - 1].P[t]) / Dt; on++; some = true;
                }
                if (some) any++;
            }
            down = any / (float)Mathf.Max(1, to - from - 1);
            return on > 0 ? slip / on : 0f;
        }

        static int Steps(int from, int to)
        {
            int n = 0;
            for (int i = from + 1; i < to - 1; i++)
                foreach (int k in new[] { LF, RF })
                {
                    // the foot passes forwards of the hips' middle: once a step
                    Vector3 way = (film[to - 1].Root - film[from].Root); way.y = 0f; way.Normalize();
                    float a = Vector3.Dot(film[i].P[k] - film[i].P[Hips], way), b = Vector3.Dot(film[i + 1].P[k] - film[i + 1].P[Hips], way);
                    if (a < 0f && b >= 0f) n++;
                }
            return n;
        }

        // ---------------------------------------------------------------- the trials

        static readonly KeyValuePair<string, Vector2>[] Ways =
        {
            new KeyValuePair<string, Vector2>("forward", new Vector2(0f, 1f)),
            new KeyValuePair<string, Vector2>("forward right", new Vector2(0.707f, 0.707f)),
            new KeyValuePair<string, Vector2>("right", new Vector2(1f, 0f)),
            new KeyValuePair<string, Vector2>("back right", new Vector2(0.707f, -0.707f)),
            new KeyValuePair<string, Vector2>("back", new Vector2(0f, -1f)),
            new KeyValuePair<string, Vector2>("back left", new Vector2(-0.707f, -0.707f)),
            new KeyValuePair<string, Vector2>("left", new Vector2(-1f, 0f)),
            new KeyValuePair<string, Vector2>("forward left", new Vector2(-0.707f, 0.707f)),
        };

        static void Hold()
        {
            GestureCaster hands = me.GetComponent<GestureCaster>();
            hands.BotBeginDraw();
            Step(6);
            hands.BotFinishDraw(hands.SpellByIndex(GestureCaster.FireId), CastQuality.Clean);
            Step(4);
        }

        static void Gait(bool sprint, bool hold)
        {
            foreach (KeyValuePair<string, Vector2> way in Ways)
            {
                Clear();
                film.Clear();
                if (hold) Hold();
                Press(way.Value.x, way.Value.y, sprint);
                Step(60);
                Go(1.6f);
                float body = Flat(film[film.Count - 1].Root - film[0].Root) / ((film.Count - 1) * Dt);
                float down, slip = Slip(0, film.Count, out down);
                float hipLow = 9f, hipHigh = -9f;
                foreach (Frame f in film) { float y = f.P[Hips].y - f.Root.y; hipLow = Mathf.Min(hipLow, y); hipHigh = Mathf.Max(hipHigh, y); }
                float steps = Steps(0, film.Count) / (film.Count * Dt);
                Say(way.Key, "body " + N(body) + " m/s, feet on the ground slide " + N(slip) + " m/s (" + (100f * slip / Mathf.Max(0.1f, body)).ToString("0") + " %), "
                    + N1(steps) + " steps/s of " + N(body / Mathf.Max(0.1f, steps)) + " m, a foot down " + (100f * down).ToString("0") + " % of the time, hips bob "
                    + N1((hipHigh - hipLow) * 100f) + " cm; " + Snaps(2, film.Count));
            }
        }

        /// <summary>
        /// Between the eight ways the keys go: the body turns to what the crosshair is on, so next to a wall it goes any way
        /// against its own front. How much the feet slide, all the way round, come to from the forward and the backward side.
        /// </summary>
        static void Headings()
        {
            var ways = new List<float>();
            for (int h = 0; h < 90; h += 15) ways.Add(h);
            for (int h = 90; h < 140; h += 5) ways.Add(h);
            for (int h = 140; h <= 180; h += 10) ways.Add(h);
            foreach (float from in new[] { 0f, 180f })
                foreach (float side in new[] { 1f, -1f })
                {
                    string line = ""; float worst = 0f, sum = 0f, at = 0f;
                    foreach (float h in ways)
                    {
                        Clear(); film.Clear();
                        Vector2 first = Rotated(from * side), then = Rotated(h * side);
                        Press(first.x, first.y); Step(25);
                        Press(then.x, then.y); Step(60); Go(1.2f);          // a change of way takes two thirds of a second
                        float body = Flat(film[film.Count - 1].Root - film[0].Root) / ((film.Count - 1) * Dt), down;
                        float part = 100f * Slip(0, film.Count, out down) / Mathf.Max(0.1f, body);
                        line += " " + h.ToString("0") + ":" + part.ToString("0"); sum += part;
                        if (part > worst) { worst = part; at = h; }
                    }
                    Say("to the " + (side > 0f ? "right" : "left") + ", coming from " + (from > 0f ? "backing off" : "a run"), "the feet slide by " + (sum / ways.Count).ToString("0") + " % of the body's speed on average, "
                        + worst.ToString("0") + " % at most (" + at.ToString("0") + " deg); deg:%" + line);
                }
        }
        static Vector2 Rotated(float deg) { return new Vector2(Mathf.Sin(deg * Mathf.Deg2Rad), Mathf.Cos(deg * Mathf.Deg2Rad)); }

        static void Changes()
        {
            Action<string, Action, Action, float> trial = (name, before, then, after) =>
            {
                Clear(); film.Clear();
                before(); Go(0.8f);
                int mark = film.Count;
                then(); Go(after);
                // how long the hips carry on, and lean
                Say(name, Snaps(mark, film.Count) + "; hips against the feet's middle, up to " + N1(Lean(mark, film.Count) * 100f) + " cm");
            };
            trial("stand still", () => Press(0, 0), () => Press(0, 0), 1f);
            trial("start to jog", () => Press(0, 0), () => Press(0, 1), 0.7f);
            trial("start to sprint", () => Press(0, 0), () => Press(0, 1, true), 0.8f);
            trial("stop from a jog", () => Press(0, 1), () => Press(0, 0), 0.8f);
            trial("stop from a sprint", () => Press(0, 1, true), () => Press(0, 0), 0.9f);
            trial("jog to sprint", () => Press(0, 1), () => Press(0, 1, true), 0.7f);
            trial("forward to back", () => Press(0, 1), () => Press(0, -1), 1f);
            trial("left to right", () => Press(-1, 0), () => Press(1, 0), 1f);
            trial("forward to right", () => Press(0, 1), () => Press(1, 0), 0.8f);
            trial("right to back", () => Press(1, 0), () => Press(0, -1), 0.8f);
            trial("a tap of a step", () => Press(0, 0), () => { Press(1, 0); Go(0.12f); Press(0, 0); }, 0.7f);
        }

        /// <summary>The furthest the hips get from over the middle of the feet, along the ground.</summary>
        static float Lean(int from, int to)
        {
            float worst = 0f;
            for (int i = from; i < to; i++) worst = Mathf.Max(worst, Flat(film[i].P[Hips] - (film[i].P[LF] + film[i].P[RF]) * 0.5f));
            return worst;
        }

        static void Turns()
        {
            foreach (float turn in new[] { 30f, 60f, 90f, -90f, 180f })
            {
                Clear(); film.Clear();
                Go(0.2f);
                int mark = film.Count;
                Look(turn); Go(1.2f);
                Say("standing, the mouse flicks " + turn + " deg", Turned(mark));
            }
            foreach (float rate in new[] { 45f, 120f, 240f })
            {
                Clear(); film.Clear();
                Go(0.2f);
                int mark = film.Count;
                for (int i = 0; i < 120; i++) { Look(rate * Dt * (i + 1)); Go(Dt); }
                Go(0.6f);
                Say("standing, the mouse turns " + rate + " deg/s for 2 s", Turned(mark));
            }
            foreach (bool sprint in new[] { false, true })
            {
                Clear(); film.Clear();
                Press(0, 1, sprint); Step(50); Go(0.2f);
                int mark = film.Count;
                Look(90f); Go(0.8f);
                Say((sprint ? "sprinting" : "jogging") + ", the mouse flicks 90 deg", Turned(mark));
            }
        }

        static string Turned(int mark)
        {
            float slid = 0f, fastest = 0f;
            var lows = new float[10];
            foreach (int t in new[] { LT, RT }) { lows[t] = float.MaxValue; for (int i = mark; i < film.Count; i++) lows[t] = Mathf.Min(lows[t], film[i].P[t].y); }
            for (int i = mark; i < film.Count; i++)
            {
                foreach (int t in new[] { LT, RT })
                    if (film[i].P[t].y < lows[t] + 0.015f && film[i - 1].P[t].y < lows[t] + 0.015f) slid += Flat(film[i].P[t] - film[i - 1].P[t]);
                fastest = Mathf.Max(fastest, Mathf.Abs(Mathf.DeltaAngle(film[i - 1].HipYaw, film[i].HipYaw)) / Dt);
            }
            float done = 0f;
            float end = film[film.Count - 1].HipYaw;
            for (int i = film.Count - 1; i > mark; i--) if (Mathf.Abs(Mathf.DeltaAngle(film[i].HipYaw, end)) > 5f) { done = (i - mark) * Dt; break; }
            return "feet dragged over the floor " + N(slid) + " m, hips up to " + fastest.ToString("0") + " deg/s, there after " + N(done) + " s; " + Snaps(mark, film.Count);
        }

        // ---- the ground under the feet

        static float soleFoot, soleToe;       // how high the ankle and the toe bone are over a floor stood on

        static void Soles()
        {
            Clear(); film.Clear(); Go(0.5f);
            soleFoot = soleToe = 0f;
            foreach (Frame f in film) { soleFoot += (f.P[LF].y + f.P[RF].y) * 0.5f - Stage.y; soleToe += (f.P[LT].y + f.P[RT].y) * 0.5f - Stage.y; }
            soleFoot /= film.Count; soleToe /= film.Count;
        }

        static float Under(Vector3 p)
        {
            float best = float.MinValue;
            foreach (RaycastHit h in Physics.RaycastAll(p + Vector3.up * 0.7f, Vector3.down, 3f, ~0, QueryTriggerInteraction.Ignore))
                if (h.collider.GetComponentInParent<PlayerMotor>() == null) best = Mathf.Max(best, h.point.y);
            return best;
        }

        /// <summary>How far the feet are in the ground at worst, and how far off it the lower foot is, cm.</summary>
        static string Contact(int from)
        {
            float into = 0f, off = 0f, offMean = 0f; int n = 0;
            string where = "";
            for (int i = from; i < film.Count; i++)
            {
                float lowest = float.MaxValue;
                for (int s = 0; s < 2; s++)
                {
                    float foot = film[i].P[LF + s].y - Under(film[i].P[LF + s]) - soleFoot, toe = film[i].P[LT + s].y - Under(film[i].P[LT + s]) - soleToe;
                    float g = Mathf.Min(foot, toe);
                    if (-g > into) { into = -g; where = ", " + (toe < foot ? "toes" : "ankle") + " " + (i - from) + " frames after, " + film[i].State; }
                    lowest = Mathf.Min(lowest, g);
                }
                off = Mathf.Max(off, lowest); offMean += Mathf.Max(0f, lowest); n++;
            }
            return "deepest in the ground " + N1(into * 100f) + " cm" + (into > 0.02f ? where : "") + ", lower foot off it " + N1(offMean / Mathf.Max(1, n) * 100f) + " cm on average (" + N1(off * 100f) + " at most)";
        }

        /// <summary>
        /// On the move: how far off the ground a foot is while it carries the body -- while it stays where it is in the
        /// world. (By the lowest point of a step it was wrong on stairs: a foot swinging over an edge is low there too.)
        /// </summary>
        static string Footfalls(string dump = null)
        {
            if (dump != null)
            {
                var t = new System.Text.StringBuilder();
                for (int i = 1; i < film.Count - 1; i++)
                {
                    t.Append(i.ToString().PadLeft(3) + " root z " + film[i].Root.z.ToString("0.00") + " y " + film[i].Root.y.ToString("0.00") + " hips y " + film[i].P[Hips].y.ToString("0.00"));
                    for (int s = 0; s < 2; s++)
                    {
                        Vector3 foot = film[i].P[LF + s], toe = film[i].P[LT + s], m = film[i + 1].P[LF + s] - film[i - 1].P[LF + s], r = film[i + 1].Root - film[i - 1].Root;
                        m.y = r.y = 0f;
                        t.Append((s == 0 ? "  | L " : "  | R ") + (foot.z - film[i].Root.z).ToString("+0.00;-0.00") + " y " + foot.y.ToString("0.00") + " off heel " + ((foot.y - Under(foot) - soleFoot) * 100f).ToString("0").PadLeft(4)
                                 + " toe " + ((toe.y - Under(toe) - soleToe) * 100f).ToString("0").PadLeft(4) + (m.magnitude < r.magnitude * 0.35f ? " ON" : "   "));
                    }
                    t.Append("\n");
                }
                System.IO.File.WriteAllText("Library/MotionFeet-" + dump + ".txt", t.ToString());
            }
            float sum = 0f, off = 0f, into = 0f, deep = 0f; int n = 0, steps = 0;
            for (int s = 0; s < 2; s++)
            {
                bool was = false;
                for (int i = 0; i < film.Count; i++)
                {
                    float gap = Mathf.Min(film[i].P[LF + s].y - Under(film[i].P[LF + s]) - soleFoot, film[i].P[LT + s].y - Under(film[i].P[LT + s]) - soleToe);
                    into = Mathf.Max(into, -gap);
                    if (i == 0 || i == film.Count - 1) continue;
                    Vector3 foot = film[i + 1].P[LF + s] - film[i - 1].P[LF + s], root = film[i + 1].Root - film[i - 1].Root;
                    foot.y = root.y = 0f;
                    bool on = root.magnitude > 0.03f && foot.magnitude < root.magnitude * 0.35f;
                    if (on) { sum += gap; off = Mathf.Max(off, gap); deep = Mathf.Max(deep, -gap); n++; if (!was) steps++; }
                    was = on;
                }
            }
            float fast = float.MinValue, slow = float.MaxValue, feet = 0f;
            for (int i = 2; i < film.Count; i++)
            {
                float v = (film[i].P[Hips].y - film[i - 1].P[Hips].y) * 100f;
                fast = Mathf.Max(fast, v); slow = Mathf.Min(slow, v);
                for (int s = 0; s < 2; s++) feet = Mathf.Max(feet, Mathf.Abs(film[i].P[LF + s].y - 2f * film[i - 1].P[LF + s].y + film[i - 2].P[LF + s].y) * 100f);
            }
            string even = "; the hips rise " + N1(slow) + " to " + N1(fast) + " cm a frame, a foot's height snaps by " + N1(feet) + " cm";
            return n == 0 ? "no footfalls" + even : steps + " footfalls, carrying it " + N1(sum / n * 100f) + " cm off the ground on average (" + N1(off * 100f) + " at most, " + N1(deep * 100f)
                   + " in it), deepest in it at any time " + N1(into * 100f) + " cm" + even;
        }

        static void Ground()
        {
            Soles();
            Say("sole", "ankle " + N1(soleFoot * 100f) + " cm, toes " + N1(soleToe * 100f) + " cm over the floor standing");
            Clear(); film.Clear(); Press(0, 1); Step(40); Go(0.8f);
            Say("jogging on the flat", Footfalls());
            foreach (float pitch in new[] { 15f, 28f })
                foreach (float yaw in new[] { 0f, 90f })
                {
                    Clear(); film.Clear();
                    Box(0f, 0f, 10f, 12f, 0.4f, 16f, -pitch);
                    Put(0f, 10f, yaw, 0.4f); Step(50); Go(0.4f);
                    Say("standing on a " + pitch + " deg slope, " + (yaw == 0f ? "facing up it" : "side on"), Contact(0));
                }
            foreach (bool up in new[] { true, false })
            {
                Clear(); film.Clear();
                Box(0f, 2.55f, 10f, 12f, 0.4f, 16f, -20f);
                Put(0f, up ? 4.5f : 15f, up ? 0f : 180f, up ? 1.2f : 4.9f); Step(30);
                Press(0, 1); Step(30); Go(0.8f);
                Say("jogging " + (up ? "up" : "down") + " a 20 deg slope", Footfalls(up ? "slopeup" : "slopedown"));
            }
            foreach (float z in new[] { 5.0f, 5.25f })
            {
                Clear(); film.Clear(); Stairs();
                Put(0f, z, 0f, 1.2f); Step(50); Go(0.4f);
                Say("standing on stairs, z " + N(z), Contact(0));
            }
            foreach (bool up in new[] { true, false })
            {
                Clear(); film.Clear(); Stairs();
                Put(0f, up ? 1f : 11f, up ? 0f : 180f, up ? 0f : 2.45f); Step(20);
                Press(0, 1); Step(22); Go(0.8f);                  // on the steps themselves: they are four metres
                Say("jogging " + (up ? "up" : "down") + " stairs", Footfalls(up ? "up" : "down"));
            }
            Clear(); film.Clear();
            Box(0f, 0.4f, 0f, 2f, 0.8f, 2f);
            Put(0f, 1.1f, 0f, 0.85f); Step(50); Go(0.4f);
            Say("standing on the edge of a 0.8 m block", Contact(0));
            Clear(); film.Clear();
            Box(0.35f, 0.1f, 0f, 0.6f, 0.2f, 1.2f);
            Put(0f, 0f, 0f, 0.3f); Step(50); Go(0.4f);
            Say("standing with one foot on a 0.2 m kerb", Contact(0));
        }

        /// <summary>
        /// On stairs in ten different phases of the step: is a foot in the front of a stair, and how far. Straight down
        /// from the ankle it looks a stair deep in the ground when the heel is a centimetre in the one behind it.
        /// </summary>
        static void Risers()
        {
            foreach (bool up in new[] { true, false })
                foreach (bool sprint in new[] { false, true })
                {
                    float deepest = 0f, sum = 0f; int frames = 0, bad = 0; string where = "";
                    for (int k = 0; k < 10; k++)
                    {
                        Clear(); film.Clear(); Stairs();
                        Put(0f, (up ? 1f : 11f) + k * 0.17f, up ? 0f : 180f, up ? 0f : 2.45f); Step(20);
                        Press(0, 1, sprint); Step(18); Go(0.8f);
                        for (int i = 0; i < film.Count; i++)
                            for (int s = 0; s < 4; s++)
                            {
                                Vector3 p = film[i].P[LF + s] - Stage;
                                p.y -= s < 2 ? soleFoot : soleToe;
                                frames++;
                                int step = Mathf.FloorToInt((p.z - 4f) / 0.5f);
                                if (step < 0 || step > 7 || p.y > 0.3f * (step + 1) - 0.03f) continue;
                                float d = p.z - 4f - step * 0.5f;            // behind the front of the stair it is in
                                bad++; sum += d;
                                if (d > deepest) { deepest = d; where = (s < 2 ? "ankle" : "toes") + " " + N1((0.3f * (step + 1) - p.y) * 100f) + " cm under the top, run " + k + " frame " + i; }
                            }
                    }
                    Say((sprint ? "sprinting " : "jogging ") + (up ? "up" : "down") + " stairs, 10 runs", "a foot is in the front of a stair in " + N1(100f * bad / Mathf.Max(1, frames)) + " % of the frames, "
                        + N1(sum / Mathf.Max(1, bad) * 100f) + " cm on average, " + N1(deepest * 100f) + " cm at most (" + where + ")");
                }
        }

        /// <summary>
        /// Into the corner between something low and a wall, facing four ways and stopping in eight phases of the step:
        /// is a foot flung up on it. A bot backing off into such a corner had one jump by 23 cm (23 Dec 2026).
        /// </summary>
        static void Kerbs()
        {
            foreach (float high in new[] { 0.2f, 0.3f, 0.45f, 0.8f })
            {
                float snap = 0f, top = 0f; string where = "";
                for (int k = 0; k < 32; k++)
                {
                    float yaw = 90f * (k / 8), worst = 0f;
                    Clear(); film.Clear();
                    Box(high < 0.4f ? 2.2f : 2.44f, high * 0.5f, 6f, 4f, high, 20f);
                    Box(0f, 0.8f, 7f, 12f, 1.6f, 1f);
                    Put(0f, 4f, yaw); Step(20);
                    Vector3 way = Quaternion.Euler(0f, -yaw, 0f) * new Vector3(high < 0.4f ? 0f : 0.35f, 0f, 1f);
                    Press(way.x, way.z); Step(10 + k % 8 * 3); Go(0.5f); Press(0f, 0f); Go(0.6f);
                    for (int s = 0; s < 2; s++)
                    {
                        int at; float v = Snap(LF + s, 0, film.Count, out at);
                        worst = Mathf.Max(worst, v);
                        if (v > snap) { snap = v; where = (s == 0 ? "left" : "right") + ", facing " + yaw + ", run " + k % 8 + " frame " + at; }
                        top = Mathf.Max(top, film[film.Count - 1].P[LF + s].y - film[film.Count - 1].Root.y - soleFoot);
                    }
                    if (worst > 14f) Snaps(0, film.Count);                 // the close-up goes in Library/MotionSnaps.txt
                }
                Say("into the corner of a " + high + " m block and a wall, 32 runs", "a foot snaps by " + N1(snap) + " cm at most (" + where + "), stands " + N1(top * 100f) + " cm up at the end");
            }
        }

        static void Stairs()
        {
            for (int i = 0; i < 8; i++) Box(0f, 0.3f * (i + 1) * 0.5f, 4f + 0.5f * (i + 0.5f), stairsWide, 0.3f * (i + 1), 0.5f);
            Box(0f, 1.2f, 16f, stairsWide, 2.4f, 16f);
        }
        static float stairsWide = 4f;                       // narrow for a film: from the side a wide one hides where the feet are

        static void Jumps()
        {
            Soles();
            Action<string, Action, float> trial = (name, go, after) =>
            {
                go();
                int mark = Mathf.Max(0, film.Count - 1);
                Go(after);
                float up = -1f, down = -1f;
                for (int i = mark; i < film.Count; i++)
                {
                    if (up < 0f && !film[i].Grounded) up = i;
                    if (up >= 0f && down < 0f && film[i].Grounded) down = i;
                }
                float dip = 0f, stand = film[film.Count - 1].P[Hips].y - film[film.Count - 1].Root.y;
                for (int i = (int)Mathf.Max(0, down); i < film.Count; i++) dip = Mathf.Max(dip, stand - (film[i].P[Hips].y - film[i].Root.y));
                Say(name, Snaps(mark, film.Count) + "; after touching down the hips dip " + N1(dip * 100f) + " cm; " + (down > 0 ? Contact((int)down) : "never landed"));
            };
            trial("jump on the spot", () => { Clear(); film.Clear(); Go(0.1f); motor.ScriptedJump = true; }, 1.6f);
            trial("jump from a jog", () => { Clear(); film.Clear(); Press(0, 1); Step(40); Go(0.1f); motor.ScriptedJump = true; }, 1.4f);
            trial("jump sideways", () => { Clear(); film.Clear(); Press(1, 0); Step(40); Go(0.1f); motor.ScriptedJump = true; }, 1.4f);
            trial("jump backwards", () => { Clear(); film.Clear(); Press(0, -1); Step(40); Go(0.1f); motor.ScriptedJump = true; }, 1.4f);
            foreach (float h in new[] { 0.6f, 1.2f, 2.4f, 4.8f })
            {
                float k = h;
                trial("dropped from " + N1(k) + " m, still", () => { Clear(); film.Clear(); Put(0f, 0f, 0f, k); Go(0.05f); }, 1.8f);
            }
            trial("ran off a 1.2 m block", () => { Clear(); film.Clear(); Box(0f, 0.6f, 0f, 4f, 1.2f, 8f); Put(0f, 0f, 0f, 1.25f); Step(10); Press(0, 1); Step(30); Go(0.1f); }, 1.4f);
            Turning();
        }

        /// <summary>
        /// Off a high block at a run, turning about in the air and going on the same way: do the legs change places on
        /// the way down. Those of a bot that turned to its enemy did, by 28 cm in a frame (23 Dec 2026).
        /// </summary>
        static void Turning()
        {
            foreach (float turn in new[] { 540f, -540f })
            {
                float snap = 0f; string where = "";
                for (int k = 0; k < 8; k++)
                {
                    Clear(); film.Clear();
                    Box(0f, 1.2f, 0f, 4f, 2.4f, 8f);
                    Put(0f, 1f, 0f, 2.45f); Step(10);
                    Press(0, 1); Step(12 + k * 3);
                    float yaw = 0f;
                    for (int i = 0; i < 80; i++)
                    {
                        if (!motor.IsGrounded) yaw += turn * Dt;
                        Look(yaw);
                        Vector3 way = Quaternion.Euler(0f, -me.transform.eulerAngles.y, 0f) * Vector3.forward;
                        Press(way.x, way.z);
                        Go(Dt);
                    }
                    Press(0, 0); Go(0.3f);
                    float worst = 0f;
                    for (int s = 0; s < 2; s++)
                    {
                        int at; float v = Snap(LF + s, 0, film.Count, out at);
                        worst = Mathf.Max(worst, v);
                        if (v > snap) { snap = v; where = (s == 0 ? "left" : "right") + ", run " + k + " frame " + at + (film[at].Grounded ? ", on the ground" : ", in the air"); }
                    }
                    if (worst > 18f) Snaps(0, film.Count);
                }
                Say("off a 2.4 m block, turning " + turn + " deg/s, 8 runs", "a foot snaps by " + N1(snap) + " cm at most (" + where + ")");
            }
        }

        /// <summary>Held against a wall at an angle the body goes along it, slower and not where the keys say: do the feet go with it.</summary>
        static void Along()
        {
            foreach (var key in new[] { new Vector2(0, 1), new Vector2(1, 0), new Vector2(0, -1), new Vector2(-1, 0) })
                foreach (float push in new[] { 35f, 50f, 65f })
                {
                    Clear(); film.Clear();
                    Box(0f, 1.5f, 3.5f, 60f, 3f, 1f);
                    float keys = Mathf.Atan2(key.x, key.y) * Mathf.Rad2Deg;
                    Put(-6f, 1.8f, push - keys); Step(10);
                    Press(key.x, key.y); Step(50); Go(1.2f);
                    float body = Flat(film[film.Count - 1].Root - film[0].Root) / ((film.Count - 1) * Dt), down, slip = Slip(0, film.Count, out down);
                    float heads = Mathf.DeltaAngle(film[film.Count - 1].Yaw, 90f), legs = 0f;
                    foreach (Frame f in film) legs += f.Speed / film.Count;
                    Say("along a wall, keys " + keys + ", " + push + " deg off it", "body " + N(body) + " m/s, " + heads.ToString("0") + " deg off its front, feet on the ground slide " + N(slip) + " m/s ("
                        + (100f * slip / Mathf.Max(0.1f, body)).ToString("0") + " %), a foot down " + (100f * down).ToString("0") + " % of the time; " + Snaps(2, film.Count));
                }
        }

        static void Walls()
        {
            foreach (float yaw in new[] { 0f, 45f })
                foreach (bool sprint in new[] { false, true })
                {
                    Clear(); film.Clear();
                    Box(0f, 1.5f, 5.5f, 60f, 3f, 1f);
                    Put(0f, 0f, yaw);
                    Press(0, 1, sprint);
                    Go(2.4f);
                    int from = film.Count - 40;
                    float body = Flat(film[film.Count - 1].Root - film[from].Root) / (39 * Dt), legs = 0f, face = Stage.z + 5f, inWall = 0f;
                    for (int i = from; i < film.Count; i++) legs += film[i].Speed / 40f;
                    var deep = new float[10];
                    foreach (Frame f in film) for (int b = 0; b < 10; b++) { deep[b] = Mathf.Max(deep[b], f.P[b].z - face); inWall = Mathf.Max(inWall, deep[b]); }
                    int which = Array.IndexOf(deep, inWall);
                    int hit = 0; while (hit < film.Count - 1 && Flat(film[hit + 1].Root - film[hit].Root) > 0.02f || hit < 20) hit++;
                    Say((sprint ? "sprinting" : "jogging") + " into a wall at " + yaw + " deg and pushing on", "body " + N(body) + " m/s, the legs run at " + N(legs) + " of a jog; "
                        + "up to " + N1(inWall * 100f) + " cm in the wall (" + (which >= 0 ? Bones[which].ToString() : "nothing") + "); at the hit " + Snaps(hit - 5, hit + 20));
                }
            Clear(); film.Clear();
            Box(0f, 1.5f, 5.5f, 20f, 3f, 1f);
            Press(0, 1); Go(1.6f); Press(1, 0); int m = film.Count; Go(0.6f);
            Say("from pushing at the wall to a sidestep", Snaps(m, film.Count));
            Clear(); film.Clear();
            foe.GetComponent<PlayerMotor>().TeleportTo(Stage + new Vector3(0f, 0f, 4f), 180f);
            Press(0, 1); Go(1.6f);
            float at = Flat(film[film.Count - 1].Root - film[film.Count - 30].Root) / (29 * Dt), l = 0f;
            for (int i = film.Count - 30; i < film.Count; i++) l += film[i].Speed / 30f;
            Say("jogging into somebody", "body " + N(at) + " m/s, the legs run at " + N(l) + " of a jog, apart " + N(Flat(foe.transform.position - me.transform.position)) + " m");
        }

        static void Hits()
        {
            foreach (string side in new[] { "front", "back", "left", "right" })
            {
                Clear(); film.Clear();
                Vector3 off = side == "front" ? Vector3.forward : side == "back" ? Vector3.back : side == "left" ? Vector3.left : Vector3.right;
                foe.GetComponent<PlayerMotor>().TeleportTo(Stage + off * 6f, 0f);
                Step(20); Go(0.3f);
                Vector3 head = film[film.Count - 1].P[Head] - film[film.Count - 1].Root, hips = film[film.Count - 1].P[Hips] - film[film.Count - 1].Root;
                int mark = film.Count;
                me.GetComponent<Health>().TakeDamage(16f, foe.AttackerId);
                Go(1f);
                float worst = 0f, when = 0f, hip = 0f; Vector3 way = Vector3.zero;
                for (int i = mark; i < film.Count; i++)
                {
                    Vector3 d = film[i].P[Head] - film[i].Root - head;
                    if (d.magnitude > worst) { worst = d.magnitude; when = (i - mark) * Dt; way = d; }
                    hip = Mathf.Max(hip, (film[i].P[Hips] - film[i].Root - hips).magnitude);
                }
                Say("hit from the " + side + " standing", "the head moves " + N1(worst * 100f) + " cm (" + N1(-Vector3.Dot(way, off) * 100f) + " cm away from it) after " + N(when) + " s, the hips " + N1(hip * 100f) + " cm; " + Snaps(mark, film.Count));
            }
            foreach (float push in new[] { 6f, 12f })
            {
                Clear(); film.Clear(); Go(0.2f);
                int mark = film.Count;
                motor.AddImpulse(Vector3.back * push);
                Go(1.2f);
                float down, slip = Slip(mark, mark + 40, out down);
                Say("shoved back at " + push + " m/s", "went " + N(Flat(film[film.Count - 1].Root - film[mark].Root)) + " m, feet slide " + N(slip) + " m/s, legs at " + N(film[mark + 12].Speed) + " of a jog; " + Snaps(mark, film.Count));
            }
            Clear(); film.Clear(); Go(0.2f);
            int t = film.Count;
            motor.Toss(Vector3.back * 4f, 6f); Go(1.6f);
            Say("tossed back", Snaps(t, film.Count));
        }

        static void Casts()
        {
            GestureCaster hands = me.GetComponent<GestureCaster>();
            foreach (bool moving in new[] { false, true })
            {
                string where = moving ? "jogging" : "standing";
                Clear(); film.Clear();
                if (moving) { Press(0, 1); Step(40); }
                Go(0.2f); int a = film.Count; hands.BotBeginDraw(); Go(0.6f);
                Say(where + ", starts to draw", Snaps(a, film.Count) + "; hands moved " + N1(Moved(a, RH)) + " cm (right), " + N1(Moved(a, LH)) + " cm (left)");
                a = film.Count; hands.BotFinishDraw(hands.SpellByIndex(GestureCaster.FireId), CastQuality.Clean); Go(0.6f);
                Say(where + ", spell in hand", Snaps(a, film.Count));
                a = film.Count; hands.BotSend(Stage + new Vector3(0f, 1.2f, 30f)); Go(1.1f);
                Say(where + ", throws it", Snaps(a, film.Count) + "; hand moved " + N1(Moved(a, RH)) + " cm");
                Clear(); film.Clear();
                if (moving) { Press(0, 1); Step(40); }
                hands.BotBeginDraw(); Step(10); hands.BotFinishDraw(hands.SpellByIndex(GestureCaster.BarrierId), CastQuality.Clean); Go(0.2f);
                a = film.Count; hands.BotSend(Stage + new Vector3(0f, 1.2f, 30f)); Go(1.2f);
                Say(where + ", puts up a barrier", Snaps(a, film.Count));
            }
        }

        static float Moved(int from, int bone)
        {
            float most = 0f;
            Vector3 was = film[from - 1].P[bone] - film[from - 1].Root;
            for (int i = from; i < film.Count; i++) most = Mathf.Max(most, (film[i].P[bone] - film[i].Root - was).magnitude);
            return most * 100f;
        }

        static void Climbs()
        {
            foreach (float h in new[] { 1.7f, 2.4f })
            {
                Clear(); film.Clear();
                Box(0f, h * 0.5f, 6f, 6f, h, 6f);
                Put(0f, 1.2f, 0f);
                Press(0, 1); Go(0.25f); motor.ScriptedJump = true;
                int a = film.Count; Go(2.2f);
                int on = -1, off = -1;
                for (int i = a; i < film.Count; i++) if (film[i].Root.y > Stage.y + h - 0.1f) { off = i; break; }
                for (int i = a; i < film.Count; i++) if (Flat(film[i].Root - film[i - 1].Root) < 0.001f) { on = i; break; }
                Say("up a " + N1(h) + " m ledge", Snaps(a, film.Count) + (off > 0 ? "; on top after " + N((off - a) * Dt) + " s" : "; NOT UP"));
            }
        }

        // ---------------------------------------------------------------- pictures

        static Camera camera;
        static RenderTexture target;
        static Texture2D page;
        static string filmTo;
        static int shot;
        static Vector3 cameraOff;

        /// <summary>
        /// Films a few seconds of one trial into <paramref name="folder"/> as numbered pictures (every second frame).
        /// </summary>
        public static void Film(string folder, Vector3 from, params string[] which)
        {
            EditorApplication.CallbackFunction once = null;
            once = () =>
            {
                EditorApplication.update -= once;
                Directory.CreateDirectory(folder);
                Dt = 1f / 60f;
                OnStage(() =>
                {
                    foreach (string w in which)
                    {
                        Clear(); film.Clear();
                        filmTo = folder + "/" + w; shot = 0; cameraOff = from;
                        Directory.CreateDirectory(filmTo);
                        var go = new GameObject("MotionCamera");
                        camera = go.AddComponent<Camera>();
                        camera.enabled = false; camera.fieldOfView = 34f; camera.nearClipPlane = 0.05f;
                        target = new RenderTexture(520, 480, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB) { antiAliasing = 4 };
                        page = new Texture2D(520, 480, TextureFormat.RGB24, false);
                        camera.targetTexture = target;
                        try { Scene(w); }
                        finally
                        {
                            UnityEngine.Object.DestroyImmediate(go); camera = null;
                            UnityEngine.Object.DestroyImmediate(target); UnityEngine.Object.DestroyImmediate(page);
                        }
                    }
                });
                File.WriteAllText(folder + "/done.txt", "done");
            };
            EditorApplication.update += once;
        }

        static void Shoot()
        {
            if (shot++ % 2 != 0) return;
            Vector3 at = me.transform.position + Vector3.up * 1.0f;
            at.y = Mathf.Lerp(at.y, Stage.y + 1f, 0.5f);
            camera.transform.position = at + cameraOff;
            camera.transform.LookAt(at);
            camera.Render();
            RenderTexture.active = target;
            page.ReadPixels(new Rect(0, 0, 520, 480), 0, 0); page.Apply();
            RenderTexture.active = null;
            File.WriteAllBytes(filmTo + "/" + (shot / 2).ToString("0000") + ".jpg", page.EncodeToJPG(88));
        }

        /// <summary>Markers on the floor, so that sliding shows.</summary>
        static void Ruler()
        {
            for (int i = -14; i <= 24; i++)
            {
                GameObject g = Box(0f, 0.002f, i * 0.5f, 6f, 0.004f, i % 2 == 0 ? 0.05f : 0.015f);
                UnityEngine.Object.DestroyImmediate(g.GetComponent<Collider>());
                g.GetComponent<Renderer>().material.color = new Color(0.2f, 0.2f, 0.22f);
                g = Box(i * 0.5f, 0.002f, 0f, i % 2 == 0 ? 0.05f : 0.015f, 0.004f, 30f);
                UnityEngine.Object.DestroyImmediate(g.GetComponent<Collider>());
                g.GetComponent<Renderer>().material.color = new Color(0.2f, 0.2f, 0.22f);
            }
        }

        static void Scene(string w)
        {
            GestureCaster hands = me.GetComponent<GestureCaster>();
            switch (w)
            {
                case "jog": Ruler(); Go(0.3f); Press(0, 1); Go(1.6f); Press(0, 0); Go(0.8f); break;
                case "sprint": Ruler(); Go(0.2f); Press(0, 1, true); Go(1.6f); Press(0, 0); Go(0.9f); break;
                case "strafe": Ruler(); Go(0.2f); Press(1, 0); Go(1.2f); Press(-1, 0); Go(1.4f); Press(0, 0); Go(0.6f); break;
                case "back": Ruler(); Go(0.2f); Press(0, 1); Go(0.9f); Press(0, -1); Go(1.4f); Press(0, 0); Go(0.6f); break;
                case "walk": Ruler(); Hold(); Go(0.2f); Press(0, 1); Go(1.4f); Press(1, 0); Go(1.2f); Press(0, 0); Go(0.5f); break;
                case "turn": Ruler(); Go(0.3f); Look(90f); Go(1.1f); Look(-60f); Go(1.2f); for (int i = 0; i < 90; i++) { Look(-60f + i * 1.5f); Go(Dt); } Go(0.6f); break;
                case "zigzag": Ruler(); Press(0, 1); Go(0.8f); Press(0.7f, 0.7f); Go(0.5f); Press(-0.7f, 0.7f); Go(0.6f); Press(-1, 0); Go(0.5f); Press(0.7f, -0.7f); Go(0.7f); Press(0, 0); Go(0.5f); break;
                case "wall": Box(0f, 1.5f, 4.5f, 2f, 3f, 0.6f); Go(0.1f); Press(0, 1); Go(1.6f); Press(0, 0); Go(0.6f); break;
                case "stairs": stairsWide = 0.9f; Stairs(); stairsWide = 4f; Put(0f, 1.5f, 0f); Step(20); Press(0, 1); Go(1.7f); Press(0, 0); Go(0.5f); break;
                case "stand": Stairs(); Put(0f, 5.1f, 0f, 1.2f); Step(50); Go(0.4f); break;
                case "slope": Box(0f, 0f, 10f, 12f, 0.4f, 16f, -25f); Put(0f, 11f, 90f, 1f); Step(50); Go(0.4f); Look(0f); Go(1f); break;
                case "stairsdown": stairsWide = 0.9f; Stairs(); stairsWide = 4f; Put(0f, 10f, 180f, 2.45f); Step(20); Press(0, 1); Go(1.9f); Press(0, 0); Go(0.5f); break;
                case "jump": Ruler(); Go(0.2f); motor.ScriptedJump = true; Go(1.5f); Press(0, 1); Go(0.6f); motor.ScriptedJump = true; Go(1.4f); Press(0, 0); Go(0.6f); break;
                case "drop": Put(0f, 0f, 0f, 2.4f); Go(1.9f); break;
                case "hit":
                    foe.GetComponent<PlayerMotor>().TeleportTo(Stage + Vector3.forward * 6f, 180f); Step(20); Go(0.2f);
                    me.GetComponent<Health>().TakeDamage(16f, foe.AttackerId); Go(0.9f);
                    foe.GetComponent<PlayerMotor>().TeleportTo(Stage + Vector3.right * 6f, 180f); Step(20);
                    me.GetComponent<Health>().TakeDamage(16f, foe.AttackerId); Go(0.9f);
                    Press(0, 1); Go(0.7f); foe.GetComponent<PlayerMotor>().TeleportTo(Stage + Vector3.forward * 16f, 180f); Go(0.1f);
                    me.GetComponent<Health>().TakeDamage(16f, foe.AttackerId); Go(0.8f); break;
                case "shove": Ruler(); Go(0.2f); motor.AddImpulse(Vector3.back * 10f); Go(1.4f); break;
                case "cast":
                    Go(0.2f); hands.BotBeginDraw(); Go(0.9f); hands.BotFinishDraw(hands.SpellByIndex(GestureCaster.FireId), CastQuality.Clean); Go(0.5f);
                    hands.BotSend(Stage + new Vector3(0f, 1.2f, 30f)); Go(1f); break;
                case "castrun":
                    Ruler(); Press(0, 1); Go(0.4f); hands.BotBeginDraw(); Go(0.8f); hands.BotFinishDraw(hands.SpellByIndex(GestureCaster.FireId), CastQuality.Clean); Go(0.4f);
                    hands.BotSend(Stage + new Vector3(0f, 1.2f, 60f)); Go(1f); break;
                case "climb": Box(0f, 1.2f, 6f, 6f, 2.4f, 6f); Put(0f, 1f, 0f); Press(0, 1); Go(0.25f); motor.ScriptedJump = true; Go(2.2f); break;
            }
        }
    }
}
