#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using MageCast.Combat;
using Unity.Netcode;
using UnityEngine;

namespace MageCast
{
    /// <summary>
    /// For measuring what a guest has to aim ahead of a running target (Tools > Arena > Audit Lag). On a server
    /// started with -lagprobe the first bot does not play: it runs to and fro on a straight line high over the
    /// map, and where it is depends on nothing but the server's clock. So a guest, who has that clock too, knows
    /// where the target really is, and can compare it with where it sees it.
    ///
    /// Not in a release build at all.
    /// </summary>
    public class LagProbe : MonoBehaviour
    {
        public const float Speed = 4.95f;         // a jog
        public const float HalfWay = 10f;
        public static readonly Vector3 Middle = new Vector3(0f, 60f, 10f);

        /// <summary>Where the target is at a moment of the server's time, and which way it is going (-1 or 1).</summary>
        public static Vector3 At(double time, out float way)
        {
            double lap = HalfWay * 4.0 / Speed;
            double t = time - Math.Floor(time / lap) * lap;
            double along = t * Speed;
            bool back = along >= HalfWay * 2.0;
            way = back ? -1f : 1f;
            return Middle + Vector3.right * (float)(back ? HalfWay * 3.0 - along : along - HalfWay);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Begin()
        {
            foreach (string a in Environment.GetCommandLineArgs())
                if (a.ToLowerInvariant() == "-lagprobe")
                {
                    var go = new GameObject("LagProbe");
                    DontDestroyOnLoad(go);
                    go.AddComponent<LagProbe>();
                    return;
                }
        }

        PlayerNet runner;

        void Update()
        {
            NetworkManager nm = NetworkManager.Singleton;
            if (nm == null || !nm.IsServer) return;
            Gestures.Projectile.AimAssist = false;           // it would bend the misses that are being counted
            if (runner == null)
            {
                foreach (PlayerNet p in PlayerNet.All)
                {
                    if (!p.IsBot) continue;
                    runner = p;
                    BotBrain brain = p.GetComponent<BotBrain>();
                    if (brain != null) brain.enabled = false;
                    p.GetComponent<PlayerMotor>().enabled = false;
                    break;
                }
                if (runner == null) return;
            }
            float way;
            runner.transform.position = At(nm.ServerTime.Time, out way);
            Health h = runner.GetComponent<Health>();
            if (h.Current < h.Max * 0.5f) h.ResetToFull();
        }
    }
}
#endif
