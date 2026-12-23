using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Unity.Netcode;
using UnityEditor;
using UnityEngine;

namespace MageCast.EditorTools
{
    /// <summary>
    /// Films the bodies other machines move as they are shown here, in play mode in a joined or hosted game: where each
    /// one is in every frame, its bones, what its animator plays, and for comparison where the library's smoothing would
    /// have had it with the same messages. One text file for each body, Library/net_(who).txt, "finished" at its end.
    /// </summary>
    public static class NetMotionAudit
    {
        static readonly HumanBodyBones[] Bones =
        {
            HumanBodyBones.Hips, HumanBodyBones.Head, HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot,
            HumanBodyBones.LeftToes, HumanBodyBones.RightToes, HumanBodyBones.LeftHand, HumanBodyBones.RightHand
        };

        class Film
        {
            public PlayerNet Who; public Animator Anim; public StringBuilder Text = new StringBuilder();
            public BufferedLinearInterpolatorVector3 Library; public double Shift; public System.Action<double, Vector3> Hear;
        }

        static readonly Dictionary<PlayerNet, Film> films = new Dictionary<PlayerNet, Film>();
        static float until;
        static int last;
        public static bool Running { get; private set; }

        /// <summary>From the first moment somebody else's body is there.</summary>
        public static void Start(float seconds)
        {
            foreach (string f in Directory.GetFiles("Library", "net_*.txt")) File.Delete(f);
            films.Clear();
            until = -seconds;
            last = -1;
            if (!Running) EditorApplication.update += Tick;
            Running = true;
        }

        static void Tick()
        {
            if (Application.isPlaying && Time.frameCount == last) return;
            last = Time.frameCount;
            bool any = false;
            if (Application.isPlaying)
                foreach (PlayerNet p in PlayerNet.All)
                    if (p != null && p.IsRemote) { any = true; Shoot(p); }
            if (any && until < 0f) until = Time.realtimeSinceStartup - until;
            if (Application.isPlaying && (until < 0f || any && Time.realtimeSinceStartup < until)) return;

            EditorApplication.update -= Tick;
            Running = false;
            foreach (Film f in films.Values)
                File.WriteAllText("Library/net_" + (f.Text.Length > 0 && f.Who != null && f.Who.IsBot ? "bot" : "guest") + ".txt", f.Text + "finished");
        }

        static void Shoot(PlayerNet p)
        {
            Film f;
            if (!films.TryGetValue(p, out f))
            {
                f = new Film { Who = p, Anim = p.GetComponentInChildren<Animator>(), Library = new BufferedLinearInterpolatorVector3() };
                f.Library.ResetTo(p.transform.position, NetworkManager.Singleton.ServerTime.Time);
                Film film = f;
                f.Hear = (sent, at) =>
                {
                    // the library's own time on it is later than it should be by the way there and back, and 50 ms
                    double now = NetworkManager.Singleton.ServerTime.Time;
                    if (film.Shift == 0.0 || System.Math.Abs(sent + film.Shift - now) > 1.0) film.Shift = now - 0.15 - sent;
                    film.Library.AddMeasurement(at, sent + film.Shift);
                };
                p.GetComponent<OwnerNetworkTransform>().Received += f.Hear;
                films[p] = f;
            }
            double time = NetworkManager.Singleton.ServerTime.Time;
            Vector3 library = f.Library.Update(Time.deltaTime, time - 1.0 / 60.0, time);
            AnimatorStateInfo now0 = f.Anim.GetCurrentAnimatorStateInfo(0);
            CultureInfo ci = CultureInfo.InvariantCulture;
            Vector3 r = p.transform.position;
            f.Text.AppendFormat(ci, "{0:F4} {1:F4} {2:F4} {3:F4} {4:F1}", Time.deltaTime, r.x, r.y, r.z, p.transform.eulerAngles.y);
            foreach (HumanBodyBones b in Bones)
            {
                Vector3 v = f.Anim.GetBoneTransform(b).position;
                f.Text.AppendFormat(ci, " {0:F4} {1:F4} {2:F4}", v.x, v.y, v.z);
            }
            f.Text.AppendFormat(ci, " {0:F4} {1:F4} {2:F4} {3} {4} {5} {6:F0} {7:F0} {8}\n", library.x, library.y, library.z,
                now0.shortNameHash, f.Anim.IsInTransition(0) ? 1 : 0, p.ShownInAir ? 0 : 1, p.GetComponent<OwnerNetworkTransform>().Behind * 1000f,
                p.GetComponent<Combat.Health>().Current, Time.frameCount);
        }
    }
}
