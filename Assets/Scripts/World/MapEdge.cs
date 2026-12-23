using UnityEngine;
using UnityEngine.SceneManagement;

namespace MageCast.World
{
    /// <summary>
    /// The outer walls, as tall as you like -- for bodies only. The walls of the maps are 5 to 7 m high, and a
    /// leap (4 m) with a pull-up on top (1.3 m) gets over them: on the Ruins from the ground, elsewhere off a
    /// block or a tower roof. Outside there is nothing to stand on, and whoever went over fell for ever
    /// (23 Dec; on the web since the leap, 14 Nov). A body that comes over a wall is held at its inner face, so
    /// it slides down inside; spells fly over as they always did, since there is no collider here to hit.
    ///
    /// Read off the four walls every map is built with (Wall_N, Wall_S, Wall_E, Wall_W); a map without them
    /// has no edge.
    /// </summary>
    public static class MapEdge
    {
        /// <summary>Below this nobody is in any map any more: the server counts it as going down (PlayerNet).</summary>
        public const float Bottom = -30f;

        /// <summary>For the editor's audits, whose bare stage stands far outside the map: no edge while it is on.</summary>
        public static bool Off;

        static int scene = -1;
        static bool known;
        static float west, east, south, north;

        static void Find()
        {
            Scene now = SceneManager.GetActiveScene();
            if (now.handle == scene) return;
            scene = now.handle;
            Collider w = Wall("Wall_W"), e = Wall("Wall_E"), s = Wall("Wall_S"), n = Wall("Wall_N");
            known = w != null && e != null && s != null && n != null;
            if (!known) return;
            west = w.bounds.max.x;
            east = e.bounds.min.x;
            south = s.bounds.max.z;
            north = n.bounds.min.z;
        }

        static Collider Wall(string name)
        {
            GameObject g = GameObject.Find(name);
            return g != null ? g.GetComponent<Collider>() : null;
        }

        /// <summary>Whether a body of <paramref name="radius"/> at <paramref name="at"/> is past an outer wall's inner face.</summary>
        public static bool Beyond(Vector3 at, float radius)
        {
            Vector3 held = at;
            return Hold(ref held, radius);
        }

        /// <summary>Puts <paramref name="at"/> back to the inner face of whichever wall it is past. True if it was.</summary>
        public static bool Hold(ref Vector3 at, float radius)
        {
            if (Off) return false;
            Find();
            if (!known) return false;
            Vector3 was = at;
            at.x = Mathf.Clamp(at.x, west + radius, east - radius);
            at.z = Mathf.Clamp(at.z, south + radius, north - radius);
            return at != was;
        }
    }
}
