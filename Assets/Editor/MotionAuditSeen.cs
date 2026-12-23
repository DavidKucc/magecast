using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using Unity.Netcode;
using UnityEngine;

namespace MageCast.EditorTools
{
    /// <summary>
    /// The same trials as the others see them: beside the body that is tried stands a second one that is told only
    /// what the net would tell it, and as late and as unevenly. What it does is measured against the first.
    /// MotionAudit.StartSeen(null, net): the report is in Library/MotionSeen.txt, the hardest snaps with it.
    /// </summary>
    public static partial class MotionAudit
    {
        /// <summary>Good: 60 fps at the other end, even. Uneven: its messages 0-30 ms late. Slow: frames of 70, 70 and 200 ms.</summary>
        public enum Net { Good, Uneven, Slow }

        const float Way = 0.06f;
        static readonly string[] SeenParts = { "gait jog", "gait sprint", "change", "turn", "ground", "stairs", "jump", "wall", "climb" };

        static bool seen, judged;
        static Net net;
        static PlayerNet ghost;
        static Animator ghostFigure;
        static readonly List<Frame> mine = new List<Frame>(), theirs = new List<Frame>();
        static readonly List<int> cuts = new List<int>();
        static readonly StringBuilder seenReport = new StringBuilder(), seenSnaps = new StringBuilder();
        static System.Random dice;
        static int sinceSent, waitFor, slowTurn;
        static double lastArrival;

        class Word { public double Arrives; public object Pose; public bool Grounded, Climbing; public Vector4 Edge; public Vector3 Into; }
        static readonly Queue<Word> onTheWay = new Queue<Word>();
        static object heard;
        static int ghostPut;
        static double clock;

        /// <summary><paramref name="judge"/>: the usual report, but of the second body -- its feet on the ground, itself against walls.</summary>
        public static void StartSeen(string group, Net how, bool judge = false)
        {
            if (Running) { Debug.LogWarning("[Motion] already running"); return; }
            seen = true; net = how; judged = judge;
            dice = new System.Random(5);
            seenReport.Length = seenSnaps.Length = 0;
            Start(group ?? string.Join(",", SeenParts));
            if (!Running) seen = judged = false;
        }

        // ---------------------------------------------------------------- the second body

        static void MakeGhost()
        {
            GameObject g = UnityEngine.Object.Instantiate(NetSession.Instance.PlayerPrefab, me.transform.position, me.transform.rotation);
            g.name = "MotionAuditGhost";
            // belongs to somebody who is not here, so this machine shows it as it shows any other player
            g.GetComponent<NetworkObject>().SpawnWithOwnership(99, true);
            ghost = g.GetComponent<PlayerNet>();
            ghostFigure = ghost.GetComponentInChildren<Animator>();
            PlayerNet.All.Remove(ghost);                                   // nobody aims at it
            foreach (Collider c in g.GetComponentsInChildren<Collider>()) c.enabled = false;
            onTheWay.Clear();
            heard = null; clock = 0.0; lastArrival = 0.0; sinceSent = waitFor = slowTurn = 0;
        }

        static void DropGhost()
        {
            if (ghost != null)
            {
                NetworkObject n = ghost.GetComponent<NetworkObject>();
                if (n != null && n.IsSpawned) n.Despawn(true); else UnityEngine.Object.DestroyImmediate(ghost.gameObject);
            }
            ghost = null;
        }

        /// <summary>After each frame: what the first body says goes out, and what has come is told to the second.</summary>
        static void TellGhost()
        {
            if (ghost == null) return;
            clock += Dt;
            object pose = typeof(OwnerNetworkTransform).GetField("pose", Hidden).GetValue(me.GetComponent<OwnerNetworkTransform>());
            object value = pose.GetType().GetProperty("Value").GetValue(pose, null);
            if (++sinceSent >= waitFor)
            {
                sinceSent = 0;
                waitFor = net != Net.Slow ? 1 : slowTurn++ % 3 == 2 ? 12 : 4;
                lastArrival = Math.Max(lastArrival, clock + Way + (net == Net.Uneven ? dice.NextDouble() * 0.03 : 0.0));
                onTheWay.Enqueue(new Word
                {
                    Arrives = lastArrival, Pose = value, Grounded = me.Grounded.Value,
                    Climbing = me.Climbing.Value, Edge = me.ClimbEdge.Value, Into = me.ClimbInto.Value
                });
            }
            while (onTheWay.Count > 0 && onTheWay.Peek().Arrives <= clock)
            {
                Word w = onTheWay.Dequeue();
                if (heard == null || !heard.Equals(w.Pose))
                    typeof(OwnerNetworkTransform).GetMethod("Hear", Hidden).Invoke(ghost.GetComponent<OwnerNetworkTransform>(),
                        new[] { heard ?? Activator.CreateInstance(w.Pose.GetType()), w.Pose });
                heard = w.Pose;
                Tell(ghost.Grounded, w.Grounded); Tell(ghost.Climbing, w.Climbing);
                Tell(ghost.ClimbEdge, w.Edge); Tell(ghost.ClimbInto, w.Into);
            }
        }

        static void Tell<T>(NetworkVariable<T> what, T value)
        {
            what.GetType().GetField("m_InternalValue", Hidden).SetValue(what, value);
        }

        // ---------------------------------------------------------------- what is measured

        static void FilmGhost()
        {
            if (ghost == null || film.Count == 0) return;
            if (film.Count == 1) cuts.Add(mine.Count);
            mine.Add(film[film.Count - 1]);
            if (ghost.TimesPut != ghostPut) { ghostPut = ghost.TimesPut; cuts.Add(theirs.Count); cuts.Add(theirs.Count + 1); }
            theirs.Add(Look(ghost.transform, ghostFigure, !ghost.ShownInAir));
        }

        static float[] SnapsOf(List<Frame> f, int bone)
        {
            var all = new float[f.Count];
            for (int i = 2; i < f.Count; i++)
            {
                if (cuts.Contains(i) || cuts.Contains(i - 1)) continue;
                Vector3 a = f[i - 2].P[bone] - f[i - 2].Root, b = f[i - 1].P[bone] - f[i - 1].Root, c = f[i].P[bone] - f[i].Root;
                all[i] = (c - 2f * b + a).magnitude * 100f;
            }
            return all;
        }

        static float[] Shoves(List<Frame> f)
        {
            var all = new float[f.Count];
            for (int i = 2; i < f.Count; i++)
                if (!cuts.Contains(i) && !cuts.Contains(i - 1)) all[i] = (f[i].Root - 2f * f[i - 1].Root + f[i - 2].Root).magnitude * 100f;
            return all;
        }

        static string Best(float[] all)
        {
            var s = (float[])all.Clone();
            Array.Sort(s);
            return s.Length == 0 ? "-" : N1(s[(int)(s.Length * 0.99f)]) + " / " + N1(s[s.Length - 1]);
        }

        static void CompareGhost(string part)
        {
            if (mine.Count < 10) return;
            float down, up;
            float slipMine = SlipAll(mine, out down), slipTheirs = SlipAll(theirs, out up);
            seenReport.AppendLine("== " + part + ", " + mine.Count + " frames (99 % / worst; the body itself -> as seen)");
            seenReport.AppendLine("  the whole body, cm: " + Best(Shoves(mine)) + " -> " + Best(Shoves(theirs)));
            foreach (int b in new[] { Hips, Head, LF, RF, LH, RH })
                seenReport.AppendLine("  " + Bones[b] + ", cm: " + Best(SnapsOf(mine, b)) + " -> " + Best(SnapsOf(theirs, b)));
            seenReport.AppendLine("  a foot on the ground slides, m/s: " + N(slipMine) + " -> " + N(slipTheirs) + "; a foot is down " + N(down * 100f) + " -> " + N(up * 100f) + " %");

            // where the seen one snaps and the body itself did not, about that time
            foreach (int b in new[] { Hips, LF, RF })
            {
                float[] own = SnapsOf(mine, b), other = SnapsOf(theirs, b);
                for (int shown = 0; shown < 4; shown++)
                {
                    int at = -1;
                    for (int i = 0; i < other.Length; i++) if (at < 0 || other[i] > other[at]) at = i;
                    if (at < 0 || other[at] < (b == Hips ? 3f : 9f)) break;
                    float near = 0f;
                    for (int i = Mathf.Max(0, at - 24); i <= at; i++) near = Mathf.Max(near, own[i]);
                    seenSnaps.AppendLine("[" + part + "] " + Bones[b] + " " + N1(other[at]) + " cm at " + at + ", the body itself at most " + N1(near));
                    for (int i = Mathf.Max(1, at - 5); i <= Mathf.Min(theirs.Count - 1, at + 3); i++)
                    {
                        Frame f = theirs[i], m = mine[i];
                        Quaternion back = Quaternion.Inverse(Quaternion.Euler(0f, f.Yaw, 0f));
                        Vector3 p = back * (f.P[b] - f.Root) * 100f;
                        seenSnaps.AppendLine(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                            "  {0}{1,5}: {2,6:F1} {3,6:F1} {4,6:F1}  root y {5:F2} v {6:F1} speed {7:F2} {8} {9} | itself v {10:F1} {11} {12}",
                            i == at ? ">" : " ", i, p.x, p.y, p.z, f.Root.y, (f.Root - theirs[i - 1].Root).magnitude / Dt, f.Speed,
                            f.Grounded ? "ground" : "air", f.State, (m.Root - mine[i - 1].Root).magnitude / Dt, m.Grounded ? "ground" : "air", m.State));
                    }
                    for (int i = Mathf.Max(0, at - 15); i < Mathf.Min(other.Length, at + 16); i++) other[i] = 0f;
                }
            }
            mine.Clear(); theirs.Clear(); cuts.Clear();
        }

        /// <summary>How fast a foot goes over the ground while it is as low as it gets in the half second around.</summary>
        static float SlipAll(List<Frame> f, out float down)
        {
            float slip = 0f; int on = 0, any = 0;
            for (int i = 1; i < f.Count; i++)
            {
                if (cuts.Contains(i)) continue;
                bool some = false;
                foreach (int t in new[] { LT, RT })
                {
                    float low = float.MaxValue;
                    for (int k = Mathf.Max(0, i - 15); k < Mathf.Min(f.Count, i + 16); k++) low = Mathf.Min(low, Mathf.Min(f[k].P[LT].y, f[k].P[RT].y));
                    if (f[i].P[t].y > low + 0.03f || f[i - 1].P[t].y > low + 0.03f || !f[i].Grounded) continue;
                    slip += Flat(f[i].P[t] - f[i - 1].P[t]) / Dt; on++; some = true;
                }
                if (some) any++;
            }
            down = any / (float)Mathf.Max(1, f.Count - 1);
            return on > 0 ? slip / on : 0f;
        }

        static void SeenDone()
        {
            if (judged) File.Copy(ReportPath, "Library/Judged_" + net + ".txt", true);
            File.WriteAllText("Library/MotionSeen.txt", "[Motion] as the others see it, " + net + " net" + ", done\n" + seenReport + "\n" + seenSnaps);
            seen = judged = false;
        }
    }
}
