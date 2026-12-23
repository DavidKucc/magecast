using Unity.Netcode;
using UnityEngine;

namespace MageCast
{
    /// <summary>
    /// Each player moves their own character and the rest are told where it went.
    ///
    /// The library's NetworkTransform makes the server move everyone, which means every keypress waits a
    /// round trip before the character responds -- through a relay that is a tenth of a second of
    /// mush on every step, in a game about dodging. Owner authority costs cheat-resistance, which a
    /// test build between friends does not need.
    ///
    /// The library can do that too, but then its smoothing does nothing: it writes a time on each place that is always
    /// too old for whoever gets it, so the body drove at the newest place there was and stood when there was none, and
    /// every wave in the net or slow frame at the other end showed. So the word goes our own way: the place, the very
    /// frame the body was there in, and until when it stood before. <see cref="MotionPlayback"/> plays it back. Whether
    /// it was on the ground or climbing goes with it: told apart from the place, it was shown before the body got there.
    /// </summary>
    public class OwnerNetworkTransform : NetworkBehaviour
    {
        /// <summary>Where the body was in one frame of its owner's.</summary>
        struct Pose : INetworkSerializable
        {
            public uint Time;          // of that frame by the owner's clock, 0.1 ms; 0 = nothing said yet
            public ushort Stood;       // how long before it the body was still standing at the place before, 0.1 ms
            public Vector3 At;
            public ushort Yaw;
            public byte Jumps;         // goes up when the body is put somewhere and not to be seen going there
            public byte How;           // InAir, OnLedge, Loose

            public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
            {
                s.SerializeValue(ref Time);
                s.SerializeValue(ref Stood);
                s.SerializeValue(ref At);
                s.SerializeValue(ref Yaw);
                s.SerializeValue(ref Jumps);
                s.SerializeValue(ref How);
            }
        }

        const byte InAir = 1, OnLedge = 2, Loose = 4;
        const double Unit = 0.0001;                       // of the times above, seconds
        const float Moved = 0.001f, Turned = 0.02f;       // metres and degrees that are worth a word

        readonly NetworkVariable<Pose> pose = new NetworkVariable<Pose>(default(Pose),
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        readonly MotionPlayback playback = new MotionPlayback();

        PlayerMotor motor;
        BodyMotion figure;
        Vector3 saidAt; float saidYaw; byte saidHow;      // the owner's: what was said last,
        double stoodUntil; bool said;                     // and the last frame the body was still there
        byte jumps;

        /// <summary>Somebody else's body as it is shown: off the ground, pulling itself up a ledge.</summary>
        public bool ShownInAir { get { return ((playback.How | playback.Next) & InAir) != 0; } }
        public bool ShownClimbing { get { return (playback.How & OnLedge) != 0; } }
        /// <summary>Nothing touches it, which is so a few frames before it counts as off the ground.</summary>
        public bool ShownLoose { get { return ((playback.How | playback.Next) & Loose) != 0; } }

        /// <summary>Goes up whenever the body is put somewhere at once, on every machine.</summary>
        public int Jumps { get; private set; }

        /// <summary>How far behind the word of it somebody else's body is shown, in seconds.</summary>
        public float Behind { get { return playback.Behind; } }

#if UNITY_EDITOR
        /// <summary>For the audits: a place that came (when the body was there, where), before it is played back.</summary>
        public event System.Action<double, Vector3> Received;
#endif

        void Awake() { motor = GetComponent<PlayerMotor>(); }

        public override void OnNetworkSpawn()
        {
            said = false;
            if (IsOwner) return;
            Pose p = pose.Value;
            if (p.Time != 0) transform.SetPositionAndRotation(p.At, Quaternion.Euler(0f, Degrees(p.Yaw), 0f));
            playback.Put(transform.position, transform.eulerAngles.y, p.How);
            pose.OnValueChanged += Hear;
        }

        public override void OnNetworkDespawn()
        {
            pose.OnValueChanged -= Hear;
        }

        /// <summary>Puts the body somewhere at once; nobody sees it go there. Only on the machine that moves it.</summary>
        public void Teleport(Vector3 at, float yaw)
        {
            transform.SetPositionAndRotation(at, Quaternion.Euler(0f, yaw, 0f));
            jumps++;
            Jumps++;
            said = false;
        }

        // the owner's, once the frame's movement is done; it leaves on the net's next tick
        void LateUpdate()
        {
            if (!IsSpawned || !IsOwner) return;
            double now = Time.unscaledTimeAsDouble;
            Vector3 at = transform.position;
            float yaw = transform.eulerAngles.y;
            if (figure == null) figure = GetComponent<BodyMotion>();
            byte how = motor == null ? (byte)0 : (byte)((motor.IsGrounded ? 0 : InAir) | (motor.IsClimbing ? OnLedge : 0)
                                                        | (figure != null && figure.IsLoose ? Loose : 0));

            if (said && how == saidHow && (at - saidAt).sqrMagnitude < Moved * Moved && Mathf.Abs(Mathf.DeltaAngle(saidYaw, yaw)) < Turned)
            {
                stoodUntil = now;
                return;
            }
            // (Not "until the frame before": two frames may share a tick, and then the first is never heard of.)
            double stood = said ? now - stoodUntil : 0.0;
            pose.Value = new Pose
            {
                Time = (uint)(now / Unit) + 1u,
                Stood = (ushort)Mathf.Clamp((float)(stood / Unit), 0f, ushort.MaxValue),
                At = at,
                Yaw = (ushort)Mathf.RoundToInt(Mathf.Repeat(yaw, 360f) / 360f * 65536f),
                Jumps = jumps,
                How = how
            };
            saidAt = at; saidYaw = yaw; saidHow = how;
            if (!said) stoodUntil = now;
            said = true;
        }

        void Hear(Pose before, Pose p)
        {
            float yaw = Degrees(p.Yaw);
            if (p.Jumps != before.Jumps || before.Time == 0) { playback.Put(p.At, yaw, p.How); Jumps++; Show(); }
            double sent = p.Time * Unit;
            playback.Add(sent, sent - p.Stood * Unit, p.At, yaw, p.How, Time.unscaledTimeAsDouble);
#if UNITY_EDITOR
            if (Received != null) Received(sent, p.At);
#endif
        }

        void Update()
        {
            if (!IsSpawned || IsOwner) return;
            playback.Step(Time.unscaledTimeAsDouble, Time.unscaledDeltaTime);
            Show();
        }

        void Show()
        {
            transform.SetPositionAndRotation(playback.Position, Quaternion.Euler(0f, playback.Yaw, 0f));
        }

        static float Degrees(ushort yaw) { return yaw / 65536f * 360f; }
    }
}
