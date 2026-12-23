using System.Collections.Generic;
using UnityEngine;

namespace MageCast
{
    /// <summary>
    /// Plays somebody else's movement back evenly, whatever way the word of it comes.
    ///
    /// Each message says where the body was and when, by the sender's own clock. How long the way takes is measured
    /// (the quickest of the last seconds), and the body is shown a little behind that: by <see cref="Least"/> as long
    /// as the messages come evenly, and by as much as their longest gap asks for when they do not, so there is always
    /// somewhere to go. The places are joined up and averaged over a tenth of a second, half of it on each side,
    /// which takes the corners off without putting the body further behind.
    /// </summary>
    public class MotionPlayback
    {
        /// <summary>How far behind the word of it a body is shown, in seconds: at least, and at most.</summary>
        public const double Least = 0.085, Most = 0.3;
        const double Half = 0.05;                   // the places are averaged over this much on each side
        const double Reach = 0.03;                  // and this much of it should be there before it is needed
        const double Slower = 0.3, Faster = 0.05;   // how fast the delay may grow and shrink, seconds a second,
        const double Pull = 2.0;                    // and how much of what is missing, so that a little is not seen
        const double Resync = 0.3;                  // out by more than this it is another clock, not a slower way
        const float Settle = 0.07f;                 // seconds in which a place that proved wrong is made good
        const float TooFar = 4f;                    // metres past which it is not worth pretending
        const int Buckets = 10;
        const double BucketSeconds = 0.5;           // what the way takes and what the gaps ask is kept for 5 s
        const double Never = 1e9;

        struct Place { public double Sent; public Vector3 At; public float Yaw; public byte How; }

        readonly List<Place> line = new List<Place>(64);
        readonly double[] quickest = new double[Buckets], latest = new double[Buckets];
        readonly long[] bucketOf = new long[Buckets];
        bool timed;
        double lag, played, way;
        Vector3 off; float offYaw;                  // how far what is shown is from the line

        public Vector3 Position { get; private set; }
        public float Yaw { get; private set; }
        /// <summary>What went with the place it is shown at (off the ground, climbing), as the sender put it.</summary>
        public byte How { get; private set; }

        /// <summary>
        /// The same of the place it is on its way to, from when it sets out for it. Between a place on the ground and one
        /// off it the body is going up already, and from a sender that stutters that is a fifth of a second.
        /// </summary>
        public byte Next { get; private set; }

        /// <summary>How far behind the word of it the body is shown now, in seconds.</summary>
        public float Behind { get { return timed ? (float)(lag - way) : (float)Least; } }

        /// <summary>The body is here now, whatever came before: it has just appeared, or been put somewhere else.</summary>
        public void Put(Vector3 at, float yaw, byte how)
        {
            line.Clear();
            Position = at; Yaw = yaw; How = Next = how;
            off = Vector3.zero; offYaw = 0f;
        }

        /// <summary>
        /// Word of where the body was at <paramref name="sent"/>, by the sender's clock, and until when it stood at the
        /// place before (nothing is sent while it stands, so a long gap alone does not tell).
        /// </summary>
        public void Add(double sent, double stoodUntil, Vector3 at, float yaw, byte how, double now)
        {
            if (line.Count == 0) line.Add(new Place { Sent = System.Math.Min(stoodUntil, sent - 0.001), At = Position, Yaw = Yaw, How = How });
            Place last = line[line.Count - 1];
            if (sent <= last.Sent) return;
            yaw = last.Yaw + Mathf.DeltaAngle(last.Yaw, yaw);

            if (stoodUntil > last.Sent && stoodUntil < sent) { last.Sent = stoodUntil; line.Add(last); }
            line.Add(new Place { Sent = sent, At = at, Yaw = yaw, How = how });

            // the way this one took, and how long the one before it had to last
            long bucket = (long)System.Math.Floor(now / BucketSeconds);
            int i = (int)(bucket % Buckets);
            if (bucketOf[i] != bucket) { bucketOf[i] = bucket; quickest[i] = Never; latest[i] = -Never; }
            quickest[i] = System.Math.Min(quickest[i], now - sent);
            latest[i] = System.Math.Max(latest[i], now - last.Sent);
        }

        /// <summary>Moves what is shown on to <paramref name="now"/>.</summary>
        public void Step(double now, float dt)
        {
            if (line.Count == 0) { played = now; return; }

            double quick = Never, late = -Never;
            long bucket = (long)System.Math.Floor(now / BucketSeconds);
            for (int i = 0; i < Buckets; i++)
            {
                if (bucketOf[i] == 0 || bucketOf[i] <= bucket - Buckets) continue;
                quick = System.Math.Min(quick, quickest[i]);
                late = System.Math.Max(late, latest[i]);
            }
            double want = lag;
            if (quick < Never)
            {
                way = quick;
                want = way + System.Math.Min(Most, System.Math.Max(Least, late - way + Reach));
                if (!timed || System.Math.Abs(want - lag) > Resync) { lag = want; timed = true; }
            }

            // what has come since may have moved the line from under the body: it goes on from where it is
            Vector3 at; float yaw;
            Line(played - lag, out at, out yaw);
            float left = Mathf.Exp(-dt / Settle);
            off = (Position - at) * left;
            offYaw = Mathf.DeltaAngle(yaw, Yaw) * left;
            if (off.sqrMagnitude > TooFar * TooFar) off = Vector3.zero;

            lag += System.Math.Max(-Faster, System.Math.Min(Slower, (want - lag) * Pull)) * dt;
            played = now;
            Line(now - lag, out at, out yaw);
            Position = at + off;
            Yaw = yaw + offYaw;
            int here = line.Count - 1;
            while (here > 0 && line[here].Sent > now - lag) here--;
            How = line[here].How;
            while (here < line.Count - 1 && line[here].Sent <= now - lag + Half * 0.8) here++;      // averaged, it sets out a little early
            Next = line[here].How;

            int gone = 0;
            while (gone < line.Count - 2 && line[gone + 1].Sent < now - lag - 0.2) gone++;
            if (gone > 0) line.RemoveRange(0, gone);
        }

        /// <summary>The line of places at a time, averaged over a little on each side of it.</summary>
        void Line(double t, out Vector3 at, out float yaw)
        {
            const int Points = 9;
            at = Vector3.zero; yaw = 0f;
            float sum = 0f;
            for (int i = 0; i < Points; i++)
            {
                float k = (i + 1f) / (Points + 1f);                       // 0..1 across the window
                float weight = 1f - Mathf.Abs(2f * k - 1f);
                Vector3 p; float y;
                Raw(t + (2.0 * k - 1.0) * Half, out p, out y);
                at += p * weight; yaw += y * weight; sum += weight;
            }
            at /= sum; yaw /= sum;
        }

        void Raw(double t, out Vector3 at, out float yaw)
        {
            int i = line.Count - 1;
            if (t >= line[i].Sent) { at = line[i].At; yaw = line[i].Yaw; return; }
            while (i > 0 && line[i - 1].Sent > t) i--;
            if (i == 0) { at = line[0].At; yaw = line[0].Yaw; return; }
            Place a = line[i - 1], b = line[i];
            float k = (float)((t - a.Sent) / (b.Sent - a.Sent));
            at = Vector3.LerpUnclamped(a.At, b.At, k);
            yaw = Mathf.LerpUnclamped(a.Yaw, b.Yaw, k);
        }
    }
}
