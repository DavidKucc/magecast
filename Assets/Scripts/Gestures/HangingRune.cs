using System.Collections.Generic;
using UnityEngine;

namespace MageCast.Gestures
{
    /// <summary>
    /// A rune somebody let go of half drawn -- threw it away, or had it knocked out of the hand by a spell.
    /// It does not vanish: it stays hanging where it was being drawn, for SpellTiers.HangSeconds, and
    /// whoever gets to it can finish it. Interrupt somebody and cast their spell; or leave one hanging on
    /// purpose and wait for whoever comes for it.
    ///
    ///   what hangs    the lines that were there, straight, as everybody saw them. Never a whole rune: if it was
    ///                 one already, its last line falls off, so there is always a line to draw -- the risk of
    ///                 this game is in the drawing (RuneSegments.Unfinished)
    ///   taking it up  look at it, within SpellTiers.HangReach, and draw: the stroke goes on from its loose end.
    ///                 On purpose it hangs over the head: you have to look up at it, so nobody goes on with an
    ///                 old rune when they meant to begin a new one, and its author has to step back from it
    ///   what it makes whatever the whole of it reads as, at the tier the whole of it is worth -- the same reader
    ///                 as for any rune. Somebody else's rune does not wait for the cooldown of that element of
    ///                 yours (GestureCaster.borrowed); a lock and the global cooldown it does
    ///   against it    everybody sees it, and any spell that flies into it breaks it, without being stopped by it
    ///
    /// One per player; a new one takes the old one away. The server says when there is one, who got it and
    /// whether it was broken; every machine shows its own copy and counts its time down.
    /// </summary>
    public class HangingRune : MonoBehaviour
    {
        static readonly List<HangingRune> all = new List<HangingRune>();
        public static List<HangingRune> All { get { return all; } }

        /// <summary>For measuring: left hanging, taken up and broken on this machine.</summary>
        public static int Left, TakenUp, Broken;

        /// <summary>The one the local player is looking at from close enough to take it up (GestureCaster).</summary>
        public static HangingRune Pointed;

        /// <summary>A line as long as the rune's longest, in metres.</summary>
        const float LineMetres = 0.8f;
        const float Width = 0.07f;
        const float FadeSeconds = 0.4f;
        const float ShatterSeconds = 0.55f;
        /// <summary>The last stretch, over which it flickers: about to go.</summary>
        const float WarnSeconds = 1f;

        static readonly Color Pale = new Color(0.92f, 0.94f, 1f, 0.95f);
        static readonly Color Lit = new Color(1f, 0.84f, 0.45f, 1f);
        /// <summary>
        /// The edge round every line. One looks up at it, and behind it is the sky: pale lines alone could hardly be
        /// told from it (24 Dec).
        /// </summary>
        static readonly Color Edge = new Color(0.05f, 0.04f, 0.14f, 1f);
        const float EdgeWidth = 0.1f;

        static ushort lastId;
        static Material material;

        ushort id;
        ulong author;
        Vector2[] corners;
        float until;
        float bornAt;

        LineRenderer line, end;
        readonly List<LineRenderer> edges = new List<LineRenderer>();       // behind the lines, the ring and the shards
        float goneAt = -1f;
        bool claimed;                   // taken or broken, as against having run out of time
        bool shattered;
        readonly List<LineRenderer> shards = new List<LineRenderer>();
        readonly List<Vector3> flying = new List<Vector3>();
        readonly List<float> turning = new List<float>();

        public ushort Id { get { return id; } }
        public ulong Author { get { return author; } }
        /// <summary>Its lines, corner to corner; the longest one is 1 long, the middle of it is at zero.</summary>
        public Vector2[] Corners { get { return corners; } }
        public float TimeLeft { get { return goneAt >= 0f ? 0f : Mathf.Max(0f, until - Time.time); } }
        /// <summary>Hanging, to be taken or broken.</summary>
        public bool Hangs { get { return goneAt < 0f && Time.time < until; } }

        public float BornAt { get { return bornAt; } }
        /// <summary>For the server: not taken nor broken, and its time up no longer than <paramref name="grace"/> ago.</summary>
        public bool StillHere(float grace) { return !claimed && Time.time < until + grace; }

        /// <summary>The server's (or offline) number for the next one. Never 0.</summary>
        public static ushort NextId() { if (++lastId == 0) lastId = 1; return lastId; }

        /// <summary>One taken up, as it was: to be put back if nothing is done with it.</summary>
        public struct Memory
        {
            public Vector2[] Corners;
            public Vector3 At;
            public float Until;
            public ulong Author;
        }

        public Memory Remember() { return new Memory { Corners = corners, At = transform.position, Until = until, Author = author }; }

        /// <summary>Whether this player has one hanging somewhere.</summary>
        public static bool HasOne(ulong author)
        {
            foreach (HangingRune r in all) if (r != null && r.Hangs && r.author == author) return true;
            return false;
        }

        /// <summary>Whether one hangs over this spot, within <paramref name="around"/> metres to the sides.</summary>
        public static bool Over(Vector3 feet, float around)
        {
            foreach (HangingRune r in all)
            {
                if (r == null || !r.Hangs) continue;
                Vector3 d = r.transform.position - feet;
                if (d.y > 1f && d.y < 6f && d.x * d.x + d.z * d.z < around * around) return true;
            }
            return false;
        }

        /// <summary>Corners of any size put into the size they are kept and sent in.</summary>
        public static Vector2[] Sized(IList<Vector2> raw)
        {
            Vector2 min = raw[0], max = raw[0];
            float longest = 1e-4f;
            for (int i = 0; i < raw.Count; i++)
            {
                min = Vector2.Min(min, raw[i]);
                max = Vector2.Max(max, raw[i]);
                if (i > 0) longest = Mathf.Max(longest, Vector2.Distance(raw[i - 1], raw[i]));
            }
            var sized = new Vector2[raw.Count];
            for (int i = 0; i < raw.Count; i++) sized[i] = (raw[i] - (min + max) * 0.5f) / longest;
            return sized;
        }

        /// <summary>
        /// Where a rune drawn by somebody standing at <paramref name="feet"/> hangs: over the head, where it was
        /// seen being drawn, and under whatever roof there is.
        /// </summary>
        public static Vector3 PlaceOver(Vector3 feet)
        {
            float height = SpellTiers.HangHeight;
            foreach (RaycastHit roof in Physics.RaycastAll(feet + Vector3.up * 1.7f, Vector3.up, SpellTiers.HangHeight, ~0, QueryTriggerInteraction.Ignore))
                if (OfTheMap(roof.collider)) height = Mathf.Min(height, Mathf.Max(2.2f, 1.7f + roof.distance - 0.6f));
            return feet + Vector3.up * height;
        }

        /// <summary>Not a person, a dummy nor a barrier.</summary>
        static bool OfTheMap(Collider c)
        {
            return c.GetComponentInParent<PlayerMotor>() == null && c.GetComponentInParent<Combat.Health>() == null
                   && c.GetComponentInParent<CastShield>() == null && c.GetComponentInParent<Projectile>() == null;
        }

        public static HangingRune Spawn(ushort id, Vector2[] corners, Vector3 at, float seconds, ulong author)
        {
            for (int i = all.Count - 1; i >= 0; i--)
                if (all[i] != null && (all[i].id == id || (all[i].Hangs && all[i].author == author))) all[i].FadeAway();

            var go = new GameObject("HangingRune");
            go.transform.position = at;
            HangingRune r = go.AddComponent<HangingRune>();
            r.id = id;
            r.author = author;
            r.corners = corners;
            r.bornAt = Time.time;
            r.until = Time.time + seconds;
            r.Build();
            all.Add(r);
            Left++;
            return r;
        }

        /// <summary>The one with this number, if it still hangs here.</summary>
        public static HangingRune Find(ushort id)
        {
            foreach (HangingRune r in all) if (r != null && r.id == id && !r.claimed) return r;
            return null;
        }

        /// <summary>
        /// The rune somebody looking along <paramref name="ahead"/> from <paramref name="eye"/> has under the
        /// crosshair, near enough to <paramref name="body"/> to be taken up, with nothing solid in front of it.
        /// </summary>
        public static HangingRune Under(Vector3 eye, Vector3 ahead, Transform body)
        {
            HangingRune best = null;
            float nearest = SpellTiers.HangAim;
            foreach (HangingRune r in all)
            {
                if (r == null || !r.Hangs || !r.InReach(body)) continue;
                Vector3 to = r.transform.position - eye;
                float along = Vector3.Dot(to, ahead);
                if (along <= 0f) continue;
                float off = (to - ahead * along).magnitude;
                if (off > nearest || !r.SeenFrom(eye, body)) continue;
                nearest = off;
                best = r;
            }
            return best;
        }

        public bool InReach(Transform body, float more = 0f)
        {
            Vector3 d = transform.position - body.position;
            return new Vector2(d.x, d.z).magnitude <= SpellTiers.HangReach + more && Mathf.Abs(d.y) < 8f + more;
        }

        /// <summary>Nothing of the map between an eye and it; people and barriers do not hide it.</summary>
        public bool SeenFrom(Vector3 eye, Transform body)
        {
            Vector3 d = transform.position - eye;
            foreach (RaycastHit h in Physics.RaycastAll(eye, d.normalized, d.magnitude, ~0, QueryTriggerInteraction.Ignore))
            {
                if (body != null && h.transform.IsChildOf(body)) continue;
                if (OfTheMap(h.collider)) return false;
            }
            return true;
        }

        /// <summary>
        /// The deciding copy of a shot flew from <paramref name="a"/> to <paramref name="b"/>: whatever hangs in its
        /// way is broken, on every machine. The shot flies on -- a rune is no cover.
        /// </summary>
        public static void Struck(Vector3 a, Vector3 b, float shotRadius, PlayerNet by)
        {
            if (all.Count == 0) return;
            float reach = SpellTiers.HangRadius + Mathf.Min(shotRadius, 0.3f);
            for (int i = all.Count - 1; i >= 0; i--)
            {
                HangingRune r = all[i];
                if (r == null || !r.Hangs) continue;
                Vector3 ab = b - a;
                float t = ab.sqrMagnitude > 1e-8f ? Mathf.Clamp01(Vector3.Dot(r.transform.position - a, ab) / ab.sqrMagnitude) : 0f;
                if ((a + ab * t - r.transform.position).sqrMagnitude > reach * reach) continue;
                ushort gone = r.id;
                r.Shatter();
                PlayerNet voice = by != null && by.IsSpawned ? by : PlayerNet.All.Count > 0 ? PlayerNet.All[0] : null;
                if (voice != null) voice.BroadcastRuneGone(gone, true);
            }
        }

        // ---------------------------------------------------------------- going

        /// <summary>Somebody took it up: it is over their head now.</summary>
        public void Taken()
        {
            if (claimed) return;
            claimed = true;
            TakenUp++;
            goneAt = Time.time - FadeSeconds * 0.6f;      // quick: the same rune has just appeared in their hands
        }

        /// <summary>Time is up, or a newer one of the same player's.</summary>
        void FadeAway()
        {
            if (goneAt < 0f) goneAt = Time.time;
        }

        /// <summary>Hit by a spell: its lines fly apart.</summary>
        public void Shatter()
        {
            if (claimed) return;
            claimed = true;
            Broken++;
            goneAt = Time.time;
            shattered = true;
            if (line != null) line.enabled = false;
            if (end != null) end.enabled = false;
            foreach (LineRenderer e in edges) e.enabled = false;
            edges.Clear();
            for (int i = 1; i < corners.Length; i++)
            {
                Vector2 a = corners[i - 1] * LineMetres, b = corners[i] * LineMetres, middle = (a + b) * 0.5f;
                var go = new GameObject("Shard");
                go.transform.SetParent(transform, false);
                go.transform.localPosition = middle;
                LineRenderer l = Line(go, Width);
                l.positionCount = 2;
                l.SetPosition(0, a - middle);
                l.SetPosition(1, b - middle);
                Edged(l);
                shards.Add(l);
                Vector2 out2 = middle.sqrMagnitude > 1e-4f ? middle.normalized : Vector2.up;
                flying.Add(new Vector3(out2.x * 1.3f + (i % 2 == 0 ? 0.4f : -0.4f), out2.y * 0.8f + 0.9f, 0f));
                turning.Add(i % 2 == 0 ? 220f : -260f);
            }
            Projectile.FlashAt(transform.position, Pale, 0.5f, 1.6f);
            SpellFx.Entry ward = SpellFx.ByName("BARRIER");
            if (ward != null) SpellFx.OneShot(ward.struck, transform.position, 0.4f);
        }

        // ---------------------------------------------------------------- the look

        LineRenderer Line(GameObject go, float width)
        {
            if (material == null) material = RuntimeMaterials.Line();
            LineRenderer l = go.AddComponent<LineRenderer>();
            l.useWorldSpace = false;
            l.widthMultiplier = width;
            l.numCornerVertices = 3;
            l.numCapVertices = 3;
            l.sharedMaterial = material;
            l.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            l.receiveShadows = false;
            l.sortingOrder = 1;
            return l;
        }

        /// <summary>The same line once more behind it, wider and dark.</summary>
        void Edged(LineRenderer over)
        {
            var go = new GameObject("Edge");
            go.transform.SetParent(over.transform, false);
            LineRenderer e = Line(go, over.widthMultiplier + EdgeWidth);
            e.sortingOrder = 0;
            e.loop = over.loop;
            e.positionCount = over.positionCount;
            for (int i = 0; i < over.positionCount; i++) e.SetPosition(i, over.GetPosition(i));
            edges.Add(e);
        }

        void Build()
        {
            line = Line(gameObject, Width);
            line.positionCount = corners.Length;
            for (int i = 0; i < corners.Length; i++) line.SetPosition(i, corners[i] * LineMetres);
            Edged(line);

            // the loose end: where the next line goes on from
            var tip = new GameObject("LooseEnd");
            tip.transform.SetParent(transform, false);
            tip.transform.localPosition = corners[corners.Length - 1] * LineMetres;
            end = Line(tip, 0.03f);
            end.loop = true;
            const int Points = 14;
            end.positionCount = Points;
            for (int i = 0; i < Points; i++)
            {
                float a = i / (float)Points * Mathf.PI * 2f;
                end.SetPosition(i, new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f) * 0.09f);
            }
            Edged(end);
            Show();
        }

        void Update()
        {
            if (goneAt < 0f && Time.time >= until) FadeAway();
            if (goneAt >= 0f && Time.time - goneAt > (shattered ? ShatterSeconds : FadeSeconds)) { Destroy(gameObject); return; }
            if (!shattered) return;
            for (int i = 0; i < shards.Count; i++)
            {
                flying[i] += Vector3.down * (6f * Time.deltaTime);
                shards[i].transform.localPosition += flying[i] * Time.deltaTime;
                shards[i].transform.Rotate(0f, 0f, turning[i] * Time.deltaTime, Space.Self);
            }
        }

        void LateUpdate()
        {
            Camera cam = Camera.main;
            if (cam != null) transform.rotation = cam.transform.rotation;      // read the way it was drawn, from anywhere
            Show();
        }

        void Show()
        {
            float alpha = 1f;
            if (goneAt >= 0f) alpha = Mathf.Clamp01(1f - (Time.time - goneAt) / (shattered ? ShatterSeconds : FadeSeconds));
            else
            {
                float left = until - Time.time;
                alpha = Mathf.Lerp(0.7f, 1f, 0.5f + 0.5f * Mathf.Sin((Time.time - bornAt) * 4f));
                if (left < WarnSeconds) alpha *= Mathf.Lerp(0.35f, 1f, Mathf.PingPong(left * 7f, 1f));
            }
            bool lit = Pointed == this && goneAt < 0f;
            Color c = lit ? Lit : Pale;
            c.a *= alpha;
            Color dark = new Color(Edge.r, Edge.g, Edge.b, Edge.a * alpha);
            foreach (LineRenderer e in edges) e.startColor = e.endColor = dark;
            if (shattered)
            {
                foreach (LineRenderer s in shards) s.startColor = s.endColor = c;
                return;
            }
            line.startColor = new Color(c.r, c.g, c.b, c.a * 0.75f);
            line.endColor = c;
            line.widthMultiplier = Width * (lit ? 1.3f : 1f);
            if (edges.Count > 0) edges[0].widthMultiplier = line.widthMultiplier + EdgeWidth;
            end.startColor = end.endColor = new Color(Lit.r, Lit.g, Lit.b, c.a);
            float beat = 1f + 0.35f * Mathf.Sin(Time.time * 7f);
            end.transform.localScale = Vector3.one * (lit ? 1.5f * beat : beat);
        }

        void OnDestroy()
        {
            all.Remove(this);
            if (Pointed == this) Pointed = null;
        }
    }
}
