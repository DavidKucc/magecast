using System.Collections.Generic;
using MageCast.Combat;
using UnityEngine;

namespace MageCast.Gestures
{
    /// <summary>
    /// Air aimed at the floor close in front of you: instead of flying, it stands there as a spinning
    /// column of wind for a moment -- air's answer to the ice wall and the fire line, and nothing like
    /// either. It stops nobody and no shot. A fire, ice or air shot that flies into it is carried round
    /// and thrown out another way (Projectile.Caught): always the same way round (clockwise seen from
    /// above, so to the shot's right), by the angle the tier gives, and from then on it is the shot of
    /// whoever cast the vortex -- it can come back at whoever threw it. At tier III it flies back to
    /// where it was thrown from. A fire comes out fanned, bigger and hotter.
    ///
    /// What keeps it from being a shield: it lasts a second or two, it costs the air and the attack
    /// rhythm, lightning goes straight through and a lobbed stone drops into it, it turns its caster's
    /// own shots like anybody's, and nothing is turned twice.
    ///
    /// No dice: where a shot goes is the geometry -- the way it came, the turn of the tier. Six people
    /// make that chaos enough.
    ///
    /// Every machine stands its own copy where the caster said and turns its own copies of the shots;
    /// the times are the server's clock (the cast's SentAt), so it is up for the same shots everywhere.
    /// The look is made here -- ribbons of wind winding up a funnel, a ring on the floor at its reach,
    /// dust carried round -- with the air pack's sounds where the pack is there.
    /// </summary>
    public class Vortex : MonoBehaviour
    {
        static readonly List<Vortex> all = new List<Vortex>();

        /// <summary>For measuring: raised on this machine, and shots turned by them.</summary>
        public static int Made, Turned;

        const float RiseTime = 0.15f;
        const float FadeTime = 0.3f;
        const float SpinRate = 620f;          // degrees a second, clockwise from above
        const float LoopVolume = 0.22f;
        const float RibbonAlpha = 0.45f;
        const float RibbonGlow = 0.85f;
        const int Ribbons = 4;
        const int RibbonSteps = 30;

        float radius, height, life, age, turn;
        int tier;
        ulong ownerId = Health.NoAttacker;
        Transform owner;
        Color colour;

        Transform spin;
        Material ribbon;
        Mesh ribbonMesh;
        LineRenderer ring;
        ParticleSystem dust;
        AudioSource loop;

        public float Turn { get { return turn; } }
        public int Tier { get { return tier; } }
        public ulong OwnerId { get { return ownerId; } }
        public Transform Owner { get { return owner; } }
        public float Radius { get { return radius; } }

        /// <summary>Turning shots: from the moment it is cast until its time is up.</summary>
        public bool Spinning { get { return age < life; } }

        /// <summary>
        /// Stands a vortex on <paramref name="ground"/>. <paramref name="alreadyGone"/>: how long ago it was
        /// cast (a copy that arrived over the network is that much through its life already). A caster has
        /// one at a time; a new one takes the old one away.
        /// </summary>
        public static Vortex Spawn(Vector3 ground, int tier, Color colour, ulong ownerId, Transform owner, float alreadyGone = 0f)
        {
            tier = Mathf.Clamp(tier, 1, 3);
            for (int i = all.Count - 1; i >= 0; i--)
                if (all[i] != null && owner != null && all[i].owner == owner) Destroy(all[i].gameObject);

            var go = new GameObject("Vortex");
            go.transform.position = ground;
            Vortex v = go.AddComponent<Vortex>();
            v.tier = tier;
            v.radius = SpellTiers.VortexRadius;
            v.height = SpellTiers.VortexHeight;
            v.life = SpellTiers.VortexSeconds[tier];
            v.turn = SpellTiers.VortexTurn[tier];
            v.age = Mathf.Max(0f, alreadyGone);
            v.ownerId = ownerId;
            v.owner = owner;
            v.colour = colour;
            v.Build();
            all.Add(v);
            Made++;
            return v;
        }

        /// <summary>
        /// The first vortex a shot moving from <paramref name="a"/> to <paramref name="b"/> flies into, and
        /// how far along that step it meets it (0: it starts inside one). Null if none.
        /// </summary>
        public static Vortex Entered(Vector3 a, Vector3 b, out float share)
        {
            share = 1f;
            Vortex first = null;
            foreach (Vortex v in all)
            {
                if (v == null || !v.Spinning) continue;
                float t;
                if (v.Meets(a, b, out t) && (first == null || t < share)) { first = v; share = t; }
            }
            return first;
        }

        /// <summary>The step against the column: an upright cylinder from just under the floor to its top.</summary>
        bool Meets(Vector3 a, Vector3 b, out float t)
        {
            t = 0f;
            Vector3 c = transform.position;
            float bottom = c.y - 0.3f, top = c.y + height;
            Vector2 f = new Vector2(a.x - c.x, a.z - c.z);
            Vector2 d = new Vector2(b.x - a.x, b.z - a.z);
            float dy = b.y - a.y;

            // the stretch of the step that lies inside the circle, seen from above
            float enter = 0f, exit = 1f;
            float dd = d.sqrMagnitude;
            float inside = f.sqrMagnitude - radius * radius;
            if (dd < 1e-10f)
            {
                if (inside > 0f) return false;
            }
            else
            {
                float half = Vector2.Dot(f, d);
                float disc = half * half - dd * inside;
                if (disc < 0f) return false;
                float root = Mathf.Sqrt(disc);
                enter = Mathf.Max(0f, (-half - root) / dd);
                exit = Mathf.Min(1f, (-half + root) / dd);
                if (enter > exit) return false;
            }

            // and of that, the stretch between the floor and the top
            if (Mathf.Abs(dy) < 1e-6f)
            {
                if (a.y < bottom || a.y > top) return false;
            }
            else
            {
                float t0 = (bottom - a.y) / dy, t1 = (top - a.y) / dy;
                if (t0 > t1) { float s = t0; t0 = t1; t1 = s; }
                enter = Mathf.Max(enter, t0);
                exit = Mathf.Min(exit, t1);
                if (enter > exit) return false;
            }
            t = enter;
            return true;
        }

        /// <summary>A shot was caught: a puff where it went in, and the gust's own sound.</summary>
        public void ShowCatch(Vector3 at)
        {
            Turned++;
            Projectile.FlashAt(at, colour, 0.7f, 2.2f);
            SpellFx.Entry fx = SpellFx.ByName("AIR");
            if (fx != null) SpellFx.OneShot(fx.launch, at, 0.55f);
        }

        // ---------------------------------------------------------------- the look

        void Build()
        {
            var spinGo = new GameObject("Spin");
            spinGo.transform.SetParent(transform, false);
            spin = spinGo.transform;

            ribbonMesh = RibbonMesh(radius, height * 0.86f);
            spinGo.AddComponent<MeshFilter>().sharedMesh = ribbonMesh;
            var r = spinGo.AddComponent<MeshRenderer>();
            // Wind is seen by its own pale light, not by the sun on it: next to no colour of its own for the
            // light to shade (lit, one side of every ribbon was dark grey, the other glaring white) and no shine.
            ribbon = RuntimeMaterials.Fade(colour * 0.12f, RibbonAlpha, 0f);
            ribbon.SetColor("_EmissionColor", colour * RibbonGlow);
            if (ribbon.HasProperty("_Glossiness")) ribbon.SetFloat("_Glossiness", 0f);
            r.material = ribbon;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;

            // the reach, on the floor: what flies in over this ring is turned
            var ringGo = new GameObject("Reach");
            ringGo.transform.SetParent(transform, false);
            ring = ringGo.AddComponent<LineRenderer>();
            ring.useWorldSpace = false;
            ring.loop = true;
            ring.widthMultiplier = 0.07f;
            ring.material = RuntimeMaterials.Line();
            ring.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ring.receiveShadows = false;
            const int Points = 48;
            ring.positionCount = Points;
            for (int i = 0; i < Points; i++)
            {
                float a = i / (float)Points * Mathf.PI * 2f;
                ring.SetPosition(i, new Vector3(Mathf.Cos(a) * radius, 0.05f, Mathf.Sin(a) * radius));
            }

            BuildDust();

            SpellFx.Entry fx = SpellFx.ByName("AIR");
            Vector3 middle = transform.position + Vector3.up * 0.4f;
            if (age < 0.3f)
            {
                // raised just now (not a copy that arrives late): the gust it comes up with
                if (fx != null && fx.impact != null) SpellFx.Play(fx.impact, middle, Quaternion.LookRotation(Vector3.up), fx.impactScale * 1.3f);
                else Projectile.FlashAt(middle, colour, radius * 1.4f, 1.8f);
            }
            if (fx != null && fx.zoneLoop != null)
            {
                loop = gameObject.AddComponent<AudioSource>();
                SpellFx.MakeSpatial(loop);
                loop.clip = fx.zoneLoop;
                loop.loop = true;
                loop.pitch = 1.25f;
                loop.volume = 0f;
                loop.Play();
            }
        }

        /// <summary>
        /// Ribbons of wind winding up a funnel, narrow at the floor and as wide as the reach at the top;
        /// both faces, so they are seen from inside and out. Wide and thin ones by turns.
        /// </summary>
        static Mesh RibbonMesh(float radius, float height)
        {
            var v = new List<Vector3>();
            var n = new List<Vector3>();
            var t = new List<int>();
            for (int k = 0; k < Ribbons; k++)
            {
                float offset = k / (float)Ribbons * Mathf.PI * 2f;
                float width = k % 2 == 0 ? 0.34f : 0.16f;
                float turns = k % 2 == 0 ? 1.15f : 1.6f;
                float lift = k % 2 == 0 ? 0f : 0.12f;

                // Each face has its own vertices and its own normals -- outwards, and inwards. Shared between
                // the two faces, the normals work out as nothing at all and half the ribbon is drawn black.
                for (int face = 0; face < 2; face++)
                {
                    int start = v.Count;
                    for (int i = 0; i <= RibbonSteps; i++)
                    {
                        float s = i / (float)RibbonSteps;
                        // climbs against the spin, so the turning column looks like it is drawing the air up
                        float a = offset - s * turns * Mathf.PI * 2f;
                        float r = radius * (0.32f + 0.68f * Mathf.Pow(s, 0.75f));
                        float y = 0.15f + (height - 0.3f) * Mathf.Clamp01(s + lift * (1f - s));
                        // thin at both ends, so a ribbon tapers in and out instead of starting as a cut edge
                        float w = width * Mathf.Sin(Mathf.Clamp01(s) * Mathf.PI) * 0.5f + 0.015f;
                        Vector3 outward = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                        Vector3 p = outward * r + Vector3.up * y;
                        v.Add(p - Vector3.up * w);
                        v.Add(p + Vector3.up * w);
                        n.Add(face == 0 ? outward : -outward);
                        n.Add(face == 0 ? outward : -outward);
                    }
                    for (int i = 0; i < RibbonSteps; i++)
                    {
                        int a0 = start + i * 2;
                        if (face == 0) t.AddRange(new[] { a0, a0 + 3, a0 + 1, a0, a0 + 2, a0 + 3 });
                        else t.AddRange(new[] { a0, a0 + 1, a0 + 3, a0, a0 + 3, a0 + 2 });
                    }
                }
            }
            var mesh = new Mesh { name = "VortexRibbons" };
            mesh.SetVertices(v);
            mesh.SetNormals(n);
            mesh.SetTriangles(t, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>Dust and grit carried round and up: it lives in the spinning part, so the spin is its orbit.</summary>
        void BuildDust()
        {
            var go = new GameObject("Dust");
            go.transform.SetParent(spin, false);
            dust = go.AddComponent<ParticleSystem>();
            dust.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = dust.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1f);
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.1f);
            main.startColor = new Color(colour.r, colour.g, colour.b, 0.85f);
            main.maxParticles = 140;

            var emission = dust.emission;
            emission.rateOverTime = 90f;

            var shape = dust.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = radius * 0.85f;
            shape.radiusThickness = 0.7f;
            shape.rotation = new Vector3(-90f, 0f, 0f);      // flat on the floor

            var size = dust.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.2f));

            // born at rest on the floor and drawn upwards, faster the longer it has been in the wind
            var force = dust.forceOverLifetime;
            force.enabled = true;
            force.space = ParticleSystemSimulationSpace.Local;
            force.x = new ParticleSystem.MinMaxCurve(0f, 0f);
            force.y = new ParticleSystem.MinMaxCurve(5f, 8f);
            force.z = new ParticleSystem.MinMaxCurve(0f, 0f);

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = RuntimeMaterials.Line();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            dust.Play();
        }

        // ---------------------------------------------------------------- living

        void Update()
        {
            age += Time.deltaTime;
            float left = life - age;

            // up in a moment, and at the end drawn thin and gone
            float up = Mathf.Clamp01(age / RiseTime);
            float shown = Mathf.Clamp01(left / FadeTime + 1f);      // 1 while it spins, down to 0 over FadeTime after
            if (spin != null)
            {
                spin.Rotate(0f, SpinRate * Time.deltaTime, 0f, Space.Self);
                float wide = Mathf.Lerp(0.35f, 1f, shown);
                spin.localScale = new Vector3(wide, Mathf.Lerp(0.15f, 1f, up * (2f - up)), wide);
            }
            if (ribbon != null)
            {
                Color c = ribbon.color;
                c.a = RibbonAlpha * shown * up;
                ribbon.color = c;
                ribbon.SetColor("_EmissionColor", colour * (RibbonGlow * shown));
            }
            if (ring != null)
            {
                // the ring is the promise: it goes the moment the vortex stops turning shots
                Color rc = new Color(colour.r, colour.g, colour.b, left > 0f ? 0.85f * up : 0f);
                ring.startColor = ring.endColor = rc;
            }
            if (dust != null && left <= 0f && dust.isEmitting) dust.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            if (loop != null) loop.volume = LoopVolume * SpellFx.Volume * shown * up;

            if (left <= -FadeTime) Destroy(gameObject);
        }

        void OnDestroy()
        {
            all.Remove(this);
            if (ribbon != null) Destroy(ribbon);
            if (ring != null) Destroy(ring.sharedMaterial);
            if (dust != null) Destroy(dust.GetComponent<ParticleSystemRenderer>().sharedMaterial);
            if (ribbonMesh != null) Destroy(ribbonMesh);
        }
    }
}
