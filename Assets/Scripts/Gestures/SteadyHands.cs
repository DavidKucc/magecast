using UnityEngine;

namespace MageCast.Gestures
{
    /// <summary>
    /// Steady hands: somebody threw a rune away, an enemy wasted an interrupt on it, and the next rune cannot be
    /// knocked out of the hand (GestureCaster.Interrupt). Seen by everyone as gold sparks round both hands,
    /// because the answer to it is to wait -- an effect nobody can see is not a decision for anybody.
    ///
    /// On every machine, while PlayerNet.Steady says so. The effect only; the rule is with the hands.
    /// </summary>
    public class SteadyHands : MonoBehaviour
    {
        public static readonly Color Gold = new Color(1f, 0.82f, 0.38f);

        static Material material;

        ParticleSystem[] sparks;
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
            sparks = new ParticleSystem[2];
            for (int i = 0; i < 2; i++) sparks[i] = Sparks(i);
            LateUpdate();
        }

        ParticleSystem Sparks(int side)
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
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.3f, 0.55f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.1f, 0.35f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.025f, 0.055f);
            main.startColor = new ParticleSystem.MinMaxGradient(Gold, Color.white);
            main.gravityModifier = -0.05f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 40;
            var emission = ps.emission;
            emission.rateOverTime = 38f;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.13f;
            shape.radiusThickness = 0.2f;
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0f));
            var r = go.GetComponent<ParticleSystemRenderer>();
            if (material == null) material = RuntimeMaterials.Line();
            r.sharedMaterial = material;
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            ps.Play();
            return ps;
        }

        void LateUpdate()
        {
            if (sparks == null) return;
            for (int i = 0; i < 2; i++)
                if (hands[i] != null && sparks[i] != null) sparks[i].transform.position = hands[i].position;
        }

        void OnDestroy()
        {
            if (sparks == null) return;
            foreach (ParticleSystem ps in sparks)
            {
                if (ps == null) continue;
                ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                ps.transform.SetParent(null, true);
                Destroy(ps.gameObject, 0.7f);
            }
        }
    }
}
