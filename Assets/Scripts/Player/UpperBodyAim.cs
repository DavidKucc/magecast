using UnityEngine;
using UnityEngine.Animations.Rigging;

namespace MageCast
{
    /// <summary>
    /// Turns the chest and head towards whatever the crosshair is on.
    ///
    /// The body already faces the camera's yaw -- the motor does that every frame -- but yaw is all it
    /// does, so aiming up at a platform or down at someone below leaves the character staring flatly
    /// ahead while the spell flies off at an angle. This adds the pitch, and a little of the lead-in a
    /// person gives with their shoulders before they throw something.
    ///
    /// Runs before the animator so the constraints evaluate against this frame's target. The camera
    /// moves in LateUpdate, so the point being aimed at is one frame old, which at these angles is not
    /// something an eye can catch.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public class UpperBodyAim : MonoBehaviour
    {
        [SerializeField] Transform target;
        [SerializeField] Rig rig;
        [SerializeField] ThirdPersonCamera cam;

        /// <summary>
        /// How much of the aim the upper body takes. Turn it down for a stiffer, more grounded stance;
        /// up for a character that visibly tracks you. The per-bone split is in the rig itself, where
        /// the chest takes a third of what the head does.
        /// </summary>
        [SerializeField, Range(0f, 1f)] float weight = 1f;

        /// <summary>
        /// Nothing closer than this in front of the head counts as something to look at. The camera sits
        /// over a shoulder, so a point on a wall right in front of the character lies well off to one
        /// side of the head, and it turned to stare at it (27 Oct). From this far on, looking at the
        /// crosshair and looking ahead are within a few degrees of each other.
        /// </summary>
        [SerializeField] float lookAhead = 6f;

        [SerializeField] float maxDistance = 200f;

        /// <summary>How fast the aim point catches up. The raw crosshair jumps the moment a raycast
        /// slides off an edge, and the head would snap with it.</summary>
        [SerializeField] float smoothing = 14f;

        Vector3 shown;
        bool started;
        PlayerNet net;

        void Awake()
        {
            if (cam == null) cam = FindObjectOfType<ThirdPersonCamera>();
            net = GetComponent<PlayerNet>();
        }

        void Update()
        {
            if (target == null) return;

            // Somebody else's player looks where THEY are aiming, not where this machine's camera is.
            if (net != null && (net.IsRemote || (net.IsSpawned && net.IsBot)))
            {
                Vector3 theirs = net.AimPoint.Value;
                if (theirs == Vector3.zero) theirs = transform.position + Vector3.up * 1.5f + transform.forward * 10f;
                if (!started) { shown = theirs; started = true; }
                else shown = Swing(shown, theirs);
                target.position = InFront(shown);
                if (rig != null) rig.weight = weight;
                return;
            }

            if (cam == null) return;

            Vector3 origin = cam.AimOrigin;
            Vector3 forward = cam.AimDirection;

            // Same cast the caster uses to decide where a spell goes, so the character looks at the
            // thing she is about to hit rather than merely along the camera.
            RaycastHit hit;
            float distance = Physics.Raycast(origin, forward, out hit, maxDistance, ~0,
                                             QueryTriggerInteraction.Ignore)
                             ? hit.distance : maxDistance;

            // measured from the head, not the camera: how far the camera is behind it changes with every wall
            float headAlong = Vector3.Dot(transform.position + Vector3.up * 1.6f - origin, forward);
            Vector3 wanted = origin + forward * Mathf.Max(distance, headAlong + lookAhead);

            if (!started) { shown = wanted; started = true; }
            else shown = Swing(shown, wanted);

            target.position = InFront(shown);
            if (rig != null) rig.weight = weight;

            // passed on only when it has moved enough to see -- a head does not need millimetres
            if (net != null && net.IsSpawned && net.IsOwner && (net.AimPoint.Value - shown).sqrMagnitude > 0.04f)
                net.AimPoint.Value = shown;
        }
    
        Vector3 Eyes { get { return transform.position + Vector3.up * 1.6f; } }

        /// <summary>
        /// The point goes round the body, not straight across: on a look over the shoulder the straight line went
        /// through the head, which looked at its own feet on the way and snapped over (27 cm in a frame, 23 Dec 2026).
        /// </summary>
        Vector3 Swing(Vector3 from, Vector3 to)
        {
            Vector3 a = from - Eyes, b = to - Eyes;
            float k = 1f - Mathf.Exp(-smoothing * Time.deltaTime), yaw, pitch;
            yaw = Mathf.LerpAngle(Yaw(a), Yaw(b), k);
            pitch = Mathf.Lerp(Pitch(a), Pitch(b), k);
            return Eyes + Quaternion.Euler(pitch, yaw, 0f) * Vector3.forward * Mathf.Lerp(a.magnitude, b.magnitude, k);
        }

        /// <summary>No further round than a neck goes: the rest of the turn is the body's.</summary>
        Vector3 InFront(Vector3 point)
        {
            Vector3 v = point - Eyes;
            float facing = transform.eulerAngles.y, off = Mathf.DeltaAngle(facing, Yaw(v));
            if (Mathf.Abs(off) <= NeckTurn) return point;
            // behind the back there is no telling left from right: less and less of either
            off = Mathf.Sign(off) * NeckTurn * Mathf.InverseLerp(180f, NeckTurn, Mathf.Abs(off));
            return Eyes + Quaternion.Euler(Pitch(v), facing + off, 0f) * Vector3.forward * v.magnitude;
        }
        const float NeckTurn = 70f;

        static float Yaw(Vector3 v) { return Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg; }
        static float Pitch(Vector3 v) { return -Mathf.Atan2(v.y, new Vector2(v.x, v.z).magnitude) * Mathf.Rad2Deg; }
}
}
