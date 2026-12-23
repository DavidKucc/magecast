using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;

namespace MageCast.EditorTools
{
    /// <summary>
    /// Runs the player's own body all over the open map, frame by frame, and counts where it goes wrong:
    /// Tools > Arena > Audit Walking (play mode, training, on the map in question). Report also in
    /// Library/WalkAudit_&lt;map&gt;.txt.
    ///
    ///   stuck     told to go somewhere and getting nowhere for a second and a half, hopping included
    ///   fell      below the lowest floor of the map: out of the world, and nothing brings you back
    ///   jolt      up or down by more than a stride's worth in one frame while on the ground (steps are
    ///             up to 0.4 m on purpose; the count is of what is over StepJolt)
    ///   off       share of frames off the ground while running down something -- in the air there is no
    ///             steering and no stopping
    ///   out       got over the outer wall, by leap and by climb, from the floor and from every high spot
    /// </summary>
    public static class WalkAudit
    {
        const float Dt = 1f / 60f;
        const float StepJolt = 0.3f;

        static PlayerMotor motor;
        static Transform body;

        [MenuItem("Tools/Arena/Audit Walking")]
        public static void Run() { Start(24, 7); }

        static string N(float v) { return v.ToString("0.00", CultureInfo.InvariantCulture); }
        static string P(Vector3 v) { return "(" + v.x.ToString("0.0", CultureInfo.InvariantCulture) + ", " + v.y.ToString("0.0", CultureInfo.InvariantCulture) + ", " + v.z.ToString("0.0", CultureInfo.InvariantCulture) + ")"; }

        // In slices, one per editor update -- see SpellAudit for why.
        static readonly List<System.Action> queue = new List<System.Action>();
        static StringBuilder sb;
        static string file;

        public static bool Running { get { return queue.Count > 0; } }

        /// <summary><paramref name="runs"/> runs of twelve seconds each, from random spots, half of them hopping. Returns at once.</summary>
        public static void Start(int runs, int seed)
        {
            if (!EditorApplication.isPlaying || PlayerNet.Local == null) { Debug.LogWarning("[Walk] enter play mode with a player in the arena first"); return; }
            if (Running) return;
            motor = PlayerNet.Local.GetComponent<PlayerMotor>();
            body = motor.transform;
            string map = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            file = "Library/WalkAudit_" + map + ".txt";
            sb = new StringBuilder("[Walk] " + map + "\n");
            File.WriteAllText(file, "running\n");
            BotNav.EnsureBaked();
            lowest = Lowest();
            rnd = new System.Random(seed);
            stuck = fell = jolts = downFrames = downOff = frames = 0;
            distance = worstJolt = 0f;
            where.Clear();
            joltAt.Clear();
            for (int i = 0; i < runs; i++) { int run = i; queue.Add(() => OneRun(run)); }
            queue.Add(() => Totals(runs));
            queue.Add(Pads);
            queue.Add(PlanEscapes);
            EditorApplication.update += Slice;
        }

        static void Slice()
        {
            if (!EditorApplication.isPlaying || queue.Count == 0 || UnityEngine.Profiling.Profiler.GetTotalReservedMemoryLong() > 6L << 30)
            {
                EditorApplication.update -= Slice;
                bool finished = queue.Count == 0;
                queue.Clear();
                File.WriteAllText(file, (finished ? "done\n" : "STOPPED\n") + sb);
                Debug.Log(sb.ToString());
                return;
            }
            System.Action next = queue[0];
            queue.RemoveAt(0);
            Vector3 home = body.position;
            float homeYaw = body.eulerAngles.y;
            bool paused = EditorApplication.isPaused;
            float capture = Time.captureDeltaTime, fixedDt = Time.fixedDeltaTime;
            EditorApplication.isPaused = true;
            Time.captureDeltaTime = Time.fixedDeltaTime = Dt;      // stepped while paused, a frame is a fixed step long
            List<Camera> dark = Blind();
            try { next(); }
            catch (System.Exception e) { sb.AppendLine("  STOPPED: " + e); }
            finally
            {
                motor.ScriptedMove = null;
                motor.ScriptedYaw = null;
                motor.ScriptedSprint = false;
                motor.TeleportTo(home, homeYaw);
                foreach (Camera c in dark) if (c != null) c.enabled = true;
                Time.captureDeltaTime = capture;
                Time.fixedDeltaTime = fixedDt;
                EditorApplication.isPaused = paused;
            }
            File.WriteAllText(file, "running, " + queue.Count + " to go\n" + sb);
        }

        /// <summary>Nobody is watching: drawing every stepped frame is most of what a step costs. Returns what to switch back on.</summary>
        public static List<Camera> Blind()
        {
            var off = new List<Camera>();
            foreach (Camera c in Object.FindObjectsOfType<Camera>()) if (c.enabled) { c.enabled = false; off.Add(c); }
            return off;
        }

        static float lowest;
        static System.Random rnd;
        static int stuck, fell, jolts, downFrames, downOff, frames;
        static float distance, worstJolt;
        static readonly List<string> where = new List<string>();
        static readonly List<string> joltAt = new List<string>();
        static readonly List<string> trail = new List<string>();

        /// <summary>The lowest walkable spot: anything well below it is out of the world.</summary>
        static float Lowest()
        {
            NavMeshTriangulation t = NavMesh.CalculateTriangulation();
            float y = 0f;
            foreach (Vector3 v in t.vertices) y = Mathf.Min(y, v.y);
            return y;
        }

        /// <summary>The first corner of a way all the way there, or -1 (a goal on top of something only a jump gets to).</summary>
        static int Way(Vector3 goal, NavMeshPath path)
        {
            return BotNav.Path(body.position, goal, path) && path.status == NavMeshPathStatus.PathComplete ? 1 : -1;
        }

        /// <summary>A random place on the floor with room for a body: the walkable surface has patches inside solid blocks too.</summary>
        static Vector3 Spot()
        {
            for (int i = 0; ; i++)
            {
                Vector3 p = BotNav.RandomPoint(Vector3.zero, 24f, rnd);
                bool room = true;
                foreach (Collider c in Physics.OverlapCapsule(p + Vector3.up * 0.55f, p + Vector3.up * 1.6f, 0.42f, ~0, QueryTriggerInteraction.Ignore))
                    if (!c.transform.IsChildOf(body)) { room = false; break; }
                if (room || i > 30) return p;
            }
        }

        static void Go(Vector3 towards)
        {
            towards.y = 0f;
            float yaw = Mathf.Atan2(towards.x, towards.z) * Mathf.Rad2Deg;
            motor.ScriptedYaw = yaw;
            motor.ScriptedMove = new Vector2(0f, 1f);
        }

        static void OneRun(int run)
        {
            var path = new NavMeshPath();
            {
                Vector3 from = Spot();
                motor.TeleportTo(from, 0f);
                motor.ScriptedMove = Vector2.zero;
                for (int i = 0; i < 10; i++) EditorApplication.Step();
                bool hopping = run % 2 == 1;
                Vector3 goal = BotNav.RandomPoint(Vector3.zero, 24f, rnd);
                int corner = Way(goal, path);
                Vector3 mark = body.position;
                float markAt = 0f, straightUntil = -1f;
                Vector3 straight = Vector3.forward;
                Vector3 last = body.position;
                bool grounded = true;
                for (float t = 0f; t < 12f; t += Dt)
                {
                    // along the walkable surface; every few seconds a straight dash at whatever is in the way
                    Vector3 way;
                    if (t < straightUntil) way = straight;
                    else
                    {
                        while (corner > 0 && corner < path.corners.Length && Flat(path.corners[corner] - body.position).sqrMagnitude < 0.4f) corner++;
                        if (corner < 0 || corner >= path.corners.Length)
                        {
                            goal = BotNav.RandomPoint(Vector3.zero, 24f, rnd);
                            corner = Way(goal, path);
                            straight = Quaternion.Euler(0f, (float)rnd.NextDouble() * 360f, 0f) * Vector3.forward;
                            straightUntil = t + 1.2f;
                            continue;
                        }
                        way = path.corners[corner] - body.position;
                    }
                    Go(way);
                    motor.ScriptedSprint = !motor.Winded;
                    if (hopping && rnd.NextDouble() < 0.02) motor.ScriptedJump = true;
                    bool climbing = motor.IsClimbing;
                    EditorApplication.Step();
                    frames++;

                    Vector3 step = body.position - last;
                    distance += Flat(step).magnitude;
                    if (grounded && motor.IsGrounded && !climbing && Mathf.Abs(step.y) > StepJolt)
                    {
                        jolts++;
                        if (Mathf.Abs(step.y) > worstJolt) worstJolt = Mathf.Abs(step.y);
                        if (joltAt.Count < 6 || Mathf.Abs(step.y) > 0.7f)
                            joltAt.Add(P(body.position) + " " + N(step.y) + (Mathf.Abs(step.y) > 0.7f ? "   the way there: " + string.Join(" ", trail.ToArray()) : ""));
                    }
                    // running down something: the floor under the feet is sloping or stepping away
                    RaycastHit under;
                    if (!hopping && !climbing && step.y < -0.015f && Physics.Raycast(body.position + Vector3.up * 0.5f, Vector3.down, out under, 1f, ~0, QueryTriggerInteraction.Ignore))
                    {
                        downFrames++;
                        if (!motor.IsGrounded) downOff++;
                    }
                    grounded = motor.IsGrounded;
                    last = body.position;
                    trail.Add("(" + N(last.x) + "," + N(last.y) + "," + N(last.z) + (grounded ? " g" : " a") + (motor.IsClimbing ? "c" : "") + ")");
                    if (trail.Count > 8) trail.RemoveAt(0);

                    if (body.position.y < lowest - 4f)
                    {
                        fell++;
                        where.Add("fell out from " + P(mark));
                        break;
                    }
                    if (t - markAt >= 1.5f)
                    {
                        if (t >= straightUntil && Flat(body.position - mark).magnitude < 0.25f && !motor.IsClimbing)
                        {
                            stuck++;
                            where.Add("stuck at " + P(body.position) + " heading " + P(way.normalized));
                            goal = BotNav.RandomPoint(Vector3.zero, 24f, rnd);
                            motor.TeleportTo(Spot(), 0f);
                            corner = Way(goal, path);
                            last = body.position;
                        }
                        mark = body.position;
                        markAt = t;
                    }
                }
            }
 }

        static void Totals(int runs)
        {
            sb.AppendLine("  " + runs + " runs, " + N(frames * Dt / 60f) + " min, " + N(distance) + " m");
            sb.AppendLine("  stuck " + stuck + ", fell out of the world " + fell + ", jolts over " + N(StepJolt) + " m in a frame " + jolts + (jolts > 0 ? " (worst " + N(worstJolt) + ")" : ""));
            sb.AppendLine("  running down: off the ground " + (downFrames > 0 ? (100f * downOff / downFrames).ToString("0") : "-") + " % of " + downFrames + " frames");
            foreach (string w in where) sb.AppendLine("    " + w);
            foreach (string w in joltAt) sb.AppendLine("    jolt " + w);
        }

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

        /// <summary>
        /// Out over the outer wall: from walkable spots all round the edge, and from everything high, a
        /// leap outwards (tier II and III, running and standing) and a pull-up on whatever it meets.
        /// </summary>
        /// <summary>Every launch pad, from its middle and its rim: does the throw end where it is meant to?</summary>
        static void Pads()
        {
            foreach (World.LaunchPad pad in World.LaunchPad.All.ToArray())
            {
                int landed = 0, all = 0;
                string misses = "";
                for (int i = 0; i < 5; i++)
                {
                    Vector3 off = i == 0 ? Vector3.zero : Quaternion.Euler(0f, i * 90f, 0f) * Vector3.forward * 0.9f;
                    motor.ScriptedMove = Vector2.zero;
                    motor.TeleportTo(pad.transform.position + off + Vector3.up * 0.3f, 0f);
                    all++;
                    for (float s = 0f; s < 3.2f; s += Dt) EditorApplication.Step();
                    if ((body.position - pad.landing).magnitude < 1.6f) landed++; else misses += " " + P(body.position);
                }
                sb.AppendLine("  pad at " + P(pad.transform.position) + ": " + landed + " of " + all + " throws land on top" + (misses.Length > 0 ? ", the others at" + misses : ""));
            }
        }

        static void PlanEscapes()
        {
            NavMeshTriangulation t = NavMesh.CalculateTriangulation();
            hx = hz = 0f;
            foreach (Vector3 v in t.vertices) { hx = Mathf.Max(hx, Mathf.Abs(v.x)); hz = Mathf.Max(hz, Mathf.Abs(v.z)); }
            var spots = new List<Vector3>();
            var seen = new HashSet<Vector2Int>();
            foreach (Vector3 v in t.vertices)
            {
                bool edge = hx - Mathf.Abs(v.x) < 4f || hz - Mathf.Abs(v.z) < 4f;
                if (!edge && v.y < 1.5f) continue;
                if (!seen.Add(new Vector2Int(Mathf.RoundToInt(v.x / 7f), Mathf.RoundToInt(v.z / 7f)))) continue;
                NavMeshHit hit;
                if (NavMesh.SamplePosition(v, out hit, 1f, NavMesh.AllAreas)) spots.Add(hit.position);
            }
            // a sample: a map with hills has hundreds of "high" spots
            int every = Mathf.Max(1, spots.Count / 40);
            if (every > 1) spots = spots.FindAll(s => spots.IndexOf(s) % every == 0);
            tries = over = lost = 0;
            how.Clear();
            int all = spots.Count;
            foreach (Vector3 spot in spots) { Vector3 s = spot; queue.Add(() => Escape(s)); }
            queue.Add(() =>
            {
                sb.AppendLine("  leaps at the edge: " + tries + " from " + all + " spots, over the outer wall " + over + ", of them falling for ever " + lost
                              + " (walkable to x " + N(hx) + ", z " + N(hz) + ")");
                foreach (string w in how) sb.AppendLine("    " + w);
            });
        }

        static float hx, hz;
        static int tries, over, lost;
        static readonly List<string> how = new List<string>();

        static void Escape(Vector3 spot)
        {
            {
                // the nearest way out
                Vector3 outward = hx - Mathf.Abs(spot.x) < hz - Mathf.Abs(spot.z) ? new Vector3(Mathf.Sign(spot.x), 0f, 0f) : new Vector3(0f, 0f, Mathf.Sign(spot.z));
                for (int k = 0; k < 2; k++)
                {
                    bool standing = k == 1;
                    motor.TeleportTo(spot, 0f);
                    motor.ScriptedMove = Vector2.zero;
                    for (int i = 0; i < 6; i++) EditorApplication.Step();
                    tries++;
                    Go(outward);
                    motor.ScriptedSprint = true;
                    // up to the wall first, for the standing one; then up
                    for (int i = 0; i < (standing ? 60 : 8); i++) EditorApplication.Step();
                    motor.Leap(standing ? Vector3.zero : outward * Gestures.SpellTiers.LeapAlong[3], standing ? Gestures.SpellTiers.LeapUp[3] : Gestures.SpellTiers.LeapRunUp[3]);
                    bool gone = false;
                    for (float s = 0f; s < 4f && !gone; s += Dt)
                    {
                        EditorApplication.Step();
                        if (s > 0.4f && motor.IsGrounded && !motor.IsClimbing && Mathf.Abs(body.position.y - spot.y) < 0.3f) break;     // back where it was
                        Vector3 p = body.position;
                        if (Mathf.Abs(p.x) > hx + 2.2f || Mathf.Abs(p.z) > hz + 2.2f)
                        {
                            over++;
                            gone = true;
                            string end = "";
                            for (float f = 0f; f < 2.5f && body.position.y > lowest - 4f; f += Dt) EditorApplication.Step();
                            if (body.position.y < lowest - 4f) { lost++; end = ", falling for ever"; }
                            else end = ", standing outside at " + P(body.position);
                            if (how.Count < 8) how.Add("over from " + P(spot) + (standing ? " standing leap and pull-up" : " running leap") + end);
                        }
                    }
                }
            }
        }
    }
}
