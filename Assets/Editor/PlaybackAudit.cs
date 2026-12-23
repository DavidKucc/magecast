using System.Collections.Generic;
using System.Text;
using Unity.Netcode;
using UnityEditor;
using UnityEngine;

namespace MageCast.EditorTools
{
    /// <summary>
    /// How evenly somebody else's body moves on this screen, for senders and nets good and bad: one walk (jog, turns,
    /// a stop, a step up, a jump), sent the way the game sends it, played back by the library and by MotionPlayback.
    /// Needs no play mode.
    /// </summary>
    public static class PlaybackAudit
    {
        [MenuItem("Tools/Arena/Audit Playback")]
        public static void Menu() { Debug.Log(Report()); }

        class Case { public string Name; public float[] Frames; public float FrameJitter, Way, WayJitter, Stall; }

        const float Tick = 1f / 60f, Seconds = 40f, Jog = 5f;

        public static string Report()
        {
            var cases = new[]
            {
                new Case { Name = "60 fps, even net",      Frames = new[] { 1f / 60f }, FrameJitter = 0.001f, Way = 0.06f, WayJitter = 0.002f },
                new Case { Name = "144 fps, even net",     Frames = new[] { 1f / 144f }, FrameJitter = 0.0005f, Way = 0.06f, WayJitter = 0.002f },
                new Case { Name = "60 fps, uneven net",    Frames = new[] { 1f / 60f }, FrameJitter = 0.002f, Way = 0.06f, WayJitter = 0.03f },
                new Case { Name = "30 fps, uneven net",    Frames = new[] { 1f / 30f }, FrameJitter = 0.004f, Way = 0.06f, WayJitter = 0.02f },
                new Case { Name = "60 fps with hitches",   Frames = new[] { 1f / 60f }, FrameJitter = 0.002f, Way = 0.06f, WayJitter = 0.005f, Stall = 0.12f },
                new Case { Name = "15 fps, 70 and 200 ms", Frames = new[] { 0.069f, 0.069f, 0.202f }, FrameJitter = 0.003f, Way = 0.06f, WayJitter = 0.005f },
            };
            var sb = new StringBuilder("Playback of a jog, library -> ours (60 fps on this side)\n");
            foreach (Case c in cases)
            {
                float[] a = Run(c, true), b = Run(c, false);
                sb.AppendFormat(System.Globalization.CultureInfo.InvariantCulture,
                    "{0,-24} speed on the straight, m/s: lowest {1:F1} -> {2:F1}, highest {3:F1} -> {4:F1} | jump in a frame 99 % {5:F1} -> {6:F1} cm, worst {7:F1} -> {8:F1} cm | behind {9:F0} -> {10:F0} ms | off the way {11:F0} -> {12:F0} cm\n",
                    c.Name, a[0], b[0], a[1], b[1], a[2], b[2], a[3], b[3], a[4] * 1000f, b[4] * 1000f, a[5], b[5]);
            }
            return sb.ToString();
        }

        /// <summary>Where the body is: a 4 s round of jogging, turning, standing, climbing a step and jumping.</summary>
        static Vector3 Truth(double t)
        {
            float laps = Mathf.Floor((float)(t / 8.0)), u = (float)(t - laps * 8.0);
            Vector3 at = Vector3.zero;
            at.x = Jog * Mathf.Min(u, 2f);                                             // 0-2 s along x
            at.z = Jog * Mathf.Clamp(u - 2f, 0f, 1.5f);                                // 2-3.5 s along z
            if (u > 4.5f) at.x -= Jog * Mathf.Min(u - 4.5f, 2f);                       // stands a second, then back
            if (u > 6.5f) at.z -= Jog * Mathf.Min(u - 6.5f, 1.5f);
            if (u > 1.2f && u < 3f) at.y = 0.3f;                                       // up a step and down again
            if (u > 5f && u < 5.7f) at.y = 7f * (u - 5f) - 10f * (u - 5f) * (u - 5f);  // a jump
            return at;
        }

        static float[] Run(Case c, bool library)
        {
            var rnd = new System.Random(7);
            // ---- the sender: moves by its frames, and on each tick of the net says where the last one left it
            var sent = new List<double[]>();            // arrives, the library's stamp, x, y, z, the frame's time, stood until
            double t = 0.0, tick = 0.0, arrived = 0.0, stood = 0.0; Vector3 at = Truth(0.0), told = at; int f = 0;
            double word = 0.0, wordStood = 0.0; Vector3 wordAt = at; bool dirty = false;
            while (t < Seconds)
            {
                double frame = c.Frames[f++ % c.Frames.Length] + (rnd.NextDouble() * 2.0 - 1.0) * c.FrameJitter;
                if (c.Stall > 0f && rnd.NextDouble() < 0.012) frame += c.Stall;
                t += frame;
                while (tick + Tick <= t)
                {
                    tick += Tick;
                    if (!dirty) continue;
                    dirty = false;
                    arrived = System.Math.Max(arrived, t + c.Way + rnd.NextDouble() * c.WayJitter);
                    sent.Add(new[] { arrived, tick - c.Way - 0.05, wordAt.x, wordAt.y, wordAt.z, word + 1000.0, wordStood + 1000.0 });
                }
                at = Truth(t);
                if ((at - told).magnitude < 0.001f) stood = t;
                else { wordAt = told = at; word = t; wordStood = stood; dirty = true; }
            }

            // ---- the receiver
            var lib = new BufferedLinearInterpolatorVector3();
            var ours = new MotionPlayback();
            lib.ResetTo(Truth(0.0), 0.0); ours.Put(Truth(0.0), 0f, 0);
            const float dt = 1f / 60f;
            var shown = new List<Vector3>(); var when = new List<double>();
            int next = 0;
            for (double now = 0.2; now < Seconds; now += dt)
            {
                for (; next < sent.Count && sent[next][0] <= now; next++)
                {
                    var p = new Vector3((float)sent[next][2], (float)sent[next][3], (float)sent[next][4]);
                    if (library) lib.AddMeasurement(p, sent[next][1]); else ours.Add(sent[next][5], sent[next][6], p, 0f, 0, now);
                }
                if (library) shown.Add(lib.Update(dt, now - Tick, now));
                else { ours.Step(now, dt); shown.Add(ours.Position); }
                when.Add(now);
            }

            // ---- how far behind: the delay the shown way fits the true one best with
            double behind = 0.0, best = double.MaxValue;
            for (double d = 0.0; d < 0.6; d += 0.005)
            {
                double sum = 0.0;
                for (int i = 60; i < shown.Count; i += 3) sum += (shown[i] - Truth(when[i] - d)).sqrMagnitude;
                if (sum < best) { best = sum; behind = d; }
            }
            float lowest = float.MaxValue, highest = 0f, off = 0f;
            var jumps = new List<float>();
            for (int i = 122; i < shown.Count; i++)
            {
                double u = when[i] - behind; u -= System.Math.Floor(u / 8.0) * 8.0;
                Vector3 step = shown[i] - shown[i - 1], before = shown[i - 1] - shown[i - 2];
                jumps.Add((step - before).magnitude * 100f);
                off = Mathf.Max(off, (shown[i] - Truth(when[i] - behind)).magnitude * 100f);
                bool straight = u > 0.4 && u < 1.7 || u > 2.3 && u < 3.2 || u > 4.9 && u < 6.2 || u > 6.8 && u < 7.7;
                if (!straight) continue;
                step.y = 0f;
                lowest = Mathf.Min(lowest, step.magnitude / dt);
                highest = Mathf.Max(highest, step.magnitude / dt);
            }
            jumps.Sort();
            return new[] { lowest, highest, jumps[(int)(jumps.Count * 0.99f)], jumps[jumps.Count - 1], (float)(behind - c.Way), off };
        }
    }
}
