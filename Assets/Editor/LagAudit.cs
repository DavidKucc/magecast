using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using MageCast.Combat;
using MageCast.Gestures;
using Unity.Netcode;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace MageCast.EditorTools
{
    /// <summary>
    /// What the network costs a guest's aim. A development server (Tools > Arena > Build Lag Server) runs in its
    /// own process and is joined through Relay like any room; on it a target jogs to and fro on a line that
    /// depends only on the server's clock (LagProbe). The editor is the guest, so it knows where the target
    /// really is at any moment, and compares it with where it sees it; then it shoots, leading by the flight of
    /// the spell and by a little more each time, and the lead that hits says how much the network asks for.
    ///
    ///   Builds/LagServer/MageCastLag.exe -batchmode -nographics -server -lagprobe -logFile lag.log
    ///   LagAudit.Start(CODE) in play mode from the main menu; the report is in Library/LagAudit.txt.
    /// </summary>
    public static class LagAudit
    {
        public const string Exe = "Builds/LagServer/MageCastLag.exe";
        public const string ReportPath = "Library/LagAudit.txt";

        [MenuItem("Tools/Arena/Build Lag Server")]
        public static void Build()
        {
            string[] scenes = System.Array.ConvertAll(System.Array.FindAll(EditorBuildSettings.scenes, s => s.enabled), s => s.path);
            BuildReport r = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            { scenes = scenes, locationPathName = Exe, target = BuildTarget.StandaloneWindows64, options = BuildOptions.Development });
            Debug.Log("[Lag] server build " + r.summary.result + ", " + r.summary.totalErrors + " errors, " + r.summary.totalTime.TotalSeconds.ToString("0") + " s");
        }

        static int stage;
        static float wait;
        static PlayerNet target;
        static readonly StringBuilder sb = new StringBuilder();
        static readonly List<float> delays = new List<float>();
        static readonly List<ulong> rtts = new List<ulong>();

        struct Shot { public byte Spell; public float Extra; }
        static readonly List<Shot> shots = new List<Shot>();
        static readonly Dictionary<string, int[]> hits = new Dictionary<string, int[]>();
        static Shot current;
        static float health, judgeAt;
        static bool flying;

        public static string Start(string code, bool lightning = false)
        {
            spells = new[] { lightning ? GestureCaster.LightningId : GestureCaster.FireId };
            if (!EditorApplication.isPlaying || NetSession.Instance == null) return "[Lag] enter play mode first";
            NetSession.Instance.JoinOnline(code);
            stage = 0;
            wait = Time.realtimeSinceStartup + 4f;
            sb.Length = 0;
            delays.Clear(); rtts.Clear(); shots.Clear(); hits.Clear();
            flying = false;
            Say("joining");
            EditorApplication.update += Tick;
            return "[Lag] joining " + code;
        }

        static void Say(string s) { File.WriteAllText(ReportPath, s + "\n" + sb); }
        static string N(float v) { return v.ToString("0.00", CultureInfo.InvariantCulture); }

        static void Tick()
        {
            if (!EditorApplication.isPlaying) { EditorApplication.update -= Tick; return; }
            if (Time.realtimeSinceStartup < wait) return;
            NetworkManager nm = NetworkManager.Singleton;
            switch (stage)
            {
                case 0:
                    if (Lobby.Instance == null || !nm.IsConnectedClient) return;
                    Lobby.Instance.AddBot();
                    wait = Time.realtimeSinceStartup + 1.5f;
                    stage = 1;
                    return;
                case 1:
                    string why;
                    if (!Lobby.Instance.CanStart(out why)) { Say("cannot start: " + why); return; }
                    Lobby.Instance.StartMatch();
                    Say("starting the match");
                    wait = Time.realtimeSinceStartup + 6f;
                    stage = 2;
                    return;
                case 2:
                    if (PlayerNet.Local == null) return;
                    foreach (PlayerNet p in PlayerNet.All) if (p.IsBot) target = p;
                    if (target == null) return;
                    PlayerNet.Local.GetComponent<PlayerMotor>().enabled = false;
                    PlayerNet.Local.transform.position = LagProbe.Middle - Vector3.forward * 10f;
                    Say("watching");
                    wait = Time.realtimeSinceStartup + 2f;
                    stage = 3;
                    return;
                case 3:
                    Watch(nm);
                    if (delays.Count < 600) return;
                    delays.Sort();
                    rtts.Sort();
                    float mean = 0f;
                    foreach (float d in delays) mean += d;
                    mean /= delays.Count;
                    sb.AppendLine("[Lag] guest in the editor, server in its own process, both through Relay");
                    sb.AppendLine("  round trip " + rtts[rtts.Count / 2] + " ms (median), " + rtts[rtts.Count * 95 / 100] + " ms (95 %)");
                    sb.AppendLine("  the target is seen " + N(mean * 1000f) + " ms behind the server's clock as the guest has it (median " + N(delays[delays.Count / 2] * 1000f)
                                  + ", 95 % " + N(delays[delays.Count * 95 / 100] * 1000f) + "): " + N(mean * LagProbe.Speed) + " m at a jog, " + N(mean * 7.2f) + " m at a sprint");
                    foreach (byte spell in spells)
                        for (int round = 0; round < rounds; round++)
                            for (int k = -2; k <= 6; k++) shots.Add(new Shot { Spell = spell, Extra = k * 0.05f });
                    Say("smoothing");
                    bound = 0;
                    jitter = 0.0; jitters = 0;
                    delays.Clear();
                    Smooth(Bounds[0]);
                    wait = Time.realtimeSinceStartup + 0.7f;
                    stage = 6;
                    return;
                case 6:
                    // the same with less smoothing of what the network brings: how much later, and how rough
                    Rough(nm);
                    if (delays.Count < 400) return;
                    float sum = 0f;
                    foreach (float d in delays) sum += d;
                    sb.AppendLine("  smoothed over " + N(Bounds[bound] * 1000f) + " ms: seen " + N(sum / delays.Count * 1000f) + " ms late, its speed on screen strays by "
                                  + N(Mathf.Sqrt((float)(jitter / System.Math.Max(1, jitters)))) + " m/s from frame to frame");
                    delays.Clear(); jitter = 0.0; jitters = 0;
                    bound++;
                    bool more = bound < Bounds.Length;
                    Smooth(more ? Bounds[bound] : 0.1f);
                    wait = Time.realtimeSinceStartup + 0.7f;
                    lastX = float.NaN;
                    if (!more) { Say("shooting"); stage = 4; }
                    return;
                case 4:
                    Shoot(nm);
                    if (shots.Count > 0 || flying) return;
                    foreach (KeyValuePair<string, int[]> h in hits) sb.AppendLine("  " + h.Key + ": " + h.Value[0] + " of " + h.Value[1]);
                    Say("done");
                    Debug.Log(sb.ToString());
                    stage = 5;
                    EditorApplication.update -= Tick;
                    return;
            }
        }

        static readonly float[] Bounds = { 0.1f, 0.05f, 0.033f, 0.017f };
        static int bound, jitters, rounds = 4;
        static byte[] spells = { GestureCaster.FireId };
        static double jitter;
        static float lastX = float.NaN;
        static int lastFrame;

        /// <summary>
        /// The package eases every position it is given over this long (BufferedLinearInterpolator, 0.1 s), which on
        /// a steady run is that much lag. Its setting is not public on the NetworkTransform.
        /// </summary>
        static void Smooth(float seconds)
        {
            object eased = typeof(Unity.Netcode.Components.NetworkTransform)
                .GetField("m_PositionInterpolator", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
                .GetValue(target.GetComponent<OwnerNetworkTransform>());
            eased.GetType().GetField("MaximumInterpolationTime").SetValue(eased, seconds);
        }

        static void Rough(NetworkManager nm)
        {
            if (Time.frameCount == lastFrame) return;          // the editor's loop turns more often than the game's
            lastFrame = Time.frameCount;
            Watch(nm);
            float x = target.transform.position.x;
            if (Mathf.Abs(x) < LagProbe.HalfWay - 3f && !float.IsNaN(lastX) && Time.deltaTime > 0.001f && Time.deltaTime < 0.03f)
            {
                float v = Mathf.Abs(x - lastX) / Time.deltaTime - LagProbe.Speed;
                jitter += v * v;
                jitters++;
            }
            lastX = x;
        }

        static void Watch(NetworkManager nm)
        {
            float way;
            Vector3 truth = LagProbe.At(nm.ServerTime.Time, out way);
            if (Mathf.Abs(truth.x) > LagProbe.HalfWay - 2.5f) return;          // near a turn the two go opposite ways
            float behind = (truth.x - target.transform.position.x) * way / LagProbe.Speed;
            delays.Add(behind);
            rtts.Add(nm.NetworkConfig.NetworkTransport.GetCurrentRtt(NetworkManager.ServerClientId));
        }

        static Vector3 before;
        static float beforeAt, going;

        static void Shoot(NetworkManager nm)
        {
            Health h = target.GetComponent<Health>();
            Vector3 seen = target.transform.position;
            if (flying)
            {
                if (Time.time < judgeAt) return;
                string key = target.GetComponent<GestureCaster>().SpellByIndex(current.Spell).displayName + " led by its flight " + (current.Extra >= 0f ? "+" : "-") + " " + N(Mathf.Abs(current.Extra)) + " s";
                int[] row;
                if (!hits.TryGetValue(key, out row)) hits[key] = row = new int[2];
                row[1]++;
                if (h.Current < health - 0.5f || h.Current > health + 0.5f) row[0]++;       // hurt, or hurt and healed since
                flying = false;
                before = seen; beforeAt = Time.time;
                return;
            }
            if (Time.time - beforeAt >= 0.1f)
            {
                going = Mathf.Sign(seen.x - before.x);
                before = seen;
                beforeAt = Time.time;
            }
            // in the middle of the line, so it does not turn while the shot flies
            if (seen.x * going > 1.5f || seen.x * going < -6f) return;
            current = shots[0];
            shots.RemoveAt(0);
            GestureCaster hands = PlayerNet.Local.GetComponent<GestureCaster>();
            Spell spell = hands.SpellByIndex(current.Spell);
            Vector3 from = PlayerNet.Local.transform.position + Vector3.up * 1.35f;
            Vector3 aim = seen + Vector3.up * 1.15f;
            float flight = Vector3.Distance(from, aim) / spell.speedTierI;
            aim += Vector3.right * (going * LagProbe.Speed * (flight + current.Extra));
            health = h.Current;
            PlayerNet.Local.RequestCast(new CastData
            {
                Spell = current.Spell, Quality = (byte)CastQuality.Weak, Precision = 0.5f,        // tier I: no burn left over to be taken for the next hit
                 SizeScale = 1f, Muzzle = from,
                Direction = (aim - from).normalized, Feet = PlayerNet.Local.transform.position, SentAt = nm.ServerTime.Time
            });
            flying = true;
            judgeAt = Time.time + flight + 0.55f;
        }
    }
}
