using UnityEngine;

namespace MageCast.Gestures
{
    /// <summary>
    /// Steady hands: somebody threw a rune away, an enemy wasted an interrupt on it, and the next rune cannot be
    /// knocked out of the hand (GestureCaster.Interrupt). Seen by everyone as gold light round both hands,
    /// because the answer to it is to wait -- an effect nobody can see is not a decision for anybody.
    ///
    /// On every machine, while PlayerNet.Steady says so. The effect only; the rule is with the hands.
    /// </summary>
    public class SteadyHands : MonoBehaviour
    {
        public static readonly Color Gold = new Color(1f, 0.82f, 0.38f);

        static Material material;

        ParticleSystem[] parts;         // a glow and sparks at each hand
        Transform[] hands;

        public static void Show(GameObject body, bool on)
        {
            SteadyHands s = body.GetComponent<SteadyHands>();
            if (on)
            {
                if (s == null) body.AddComponent<SteadyHands>();
            }
            else if (s != null) Destroy(s);
        }

        void Start()
        {
            hands = new Transform[2];
            foreach (Animator a in GetComponentsInChildren<Animator>())
            {
                if (!a.isHuman) continue;
                hands[0] = a.GetBoneTransform(HumanBodyBones.LeftHand);
                hands[1] = a.GetBoneTransform(HumanBodyBones.RightHand);
                break;
            }
            parts = new ParticleSystem[4];
            for (int i = 0; i < 2; i++)
            {
                parts[i] = Make(i, true);
                parts[i + 2] = Make(i, false);
            }
            LateUpdate();
        }

        /// <summary>
        /// A soft light round the hand, to be seen from across a fight, or the sparks that say what it is. (Sparks
        /// alone, as it was first, were nothing at 10 m -- and whoever does not see it cannot wait for it to go.)
        /// </summary>
        ParticleSystem Make(int side, bool glow)
        {
            var go = new GameObject("Steady");
            // not under the hand: a bone's own scale would come with it
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(side == 0 ? -0.4f : 0.4f, 1.1f, 0.3f);
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.startLifetime = glow ? new ParticleSystem.MinMaxCurve(0.45f, 0.6f) : new ParticleSystem.MinMaxCurve(0.35f, 0.65f);
            main.startSpeed = glow ? new ParticleSystem.MinMaxCurve(0f) : new ParticleSystem.MinMaxCurve(0.15f, 0.5f);
            main.startSize = glow ? new ParticleSystem.MinMaxCurve(0.42f, 0.6f) : new ParticleSystem.MinMaxCurve(0.06f, 0.12f);
            main.startColor = glow ? new ParticleSystem.MinMaxGradient(new Color(Gold.r, Gold.g * 0.86f, Gold.b * 0.5f, 0.42f))
                                   : new ParticleSystem.MinMaxGradient(Gold, new Color(1f, 0.95f, 0.75f));
            main.gravityModifier = glow ? 0f : -0.08f;
            main.simulationSpace = glow ? ParticleSystemSimulationSpace.Local : ParticleSystemSimulationSpace.World;
            main.maxParticles = 40;
            var emission = ps.emission;
            emission.rateOverTime = glow ? 9f : 34f;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = glow ? 0.02f : 0.12f;
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, glow ? new AnimationCurve(new Keyframe(0f, 0.5f), new Keyframe(0.5f, 1f), new Keyframe(1f, 0.5f))
                                                                : AnimationCurve.Linear(0f, 1f, 1f, 0f));
            var fade = ps.colorOverLifetime;
            fade.enabled = glow;
            if (glow)
            {
                var g = new Gradient();
                g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                          new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.5f), new GradientAlphaKey(0f, 1f) });
                fade.color = new ParticleSystem.MinMaxGradient(g);
            }
            var r = go.GetComponent<ParticleSystemRenderer>();
            if (material == null) material = new Material(RuntimeMaterials.Line()) { mainTexture = MenuArt.Soft };
            r.sharedMaterial = material;
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.sortingOrder = glow ? 0 : 1;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            ps.Play();
            return ps;
        }

        void LateUpdate()
        {
            if (parts == null) return;
            for (int i = 0; i < parts.Length; i++)
                if (hands[i % 2] != null && parts[i] != null) parts[i].transform.position = hands[i % 2].position;
        }

        void OnDestroy()
        {
            if (parts == null) return;
            foreach (ParticleSystem ps in parts)
            {
                if (ps == null) continue;
                ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                ps.transform.SetParent(null, true);
                Destroy(ps.gameObject, 0.7f);
            }
        }
    }
}
