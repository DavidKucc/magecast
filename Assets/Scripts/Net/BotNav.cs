using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

namespace MageCast
{
    /// <summary>
    /// A walkable surface for bots, worked out from the map's colliders the first time a bot needs it in
    /// a scene. The maps are generated, so there is nothing baked to load; building it at run time keeps
    /// every map, present and future, playable by bots without a step anybody has to remember.
    ///
    /// Sized for this character: 0.45 m wide, 2 m tall, 0.4 m steps (the controller's step offset),
    /// 45 degree slopes. Ledges that need a jump or a pull-up are not on it -- bots take the stairs.
    /// </summary>
    public static class BotNav
    {
        static NavMeshDataInstance instance;
        static string bakedFor;

        public static void EnsureBaked()
        {
            string scene = SceneManager.GetActiveScene().name;
            if (instance.valid && bakedFor == scene) return;
            if (instance.valid) instance.Remove();

            var bounds = new Bounds(Vector3.zero, new Vector3(240f, 100f, 240f));
            var sources = new List<NavMeshBuildSource>();
            NavMeshBuilder.CollectSources(bounds, ~0, NavMeshCollectGeometry.PhysicsColliders, 0,
                                          new List<NavMeshBuildMarkup>(), sources);
            // people, dummies and barriers come and go: they are not the map
            sources.RemoveAll(s => s.component != null
                                   && (s.component.GetComponentInParent<PlayerMotor>() != null
                                       || s.component.GetComponentInParent<Combat.TrainingDummy>() != null
                                       || s.component.GetComponentInParent<Gestures.CastShield>() != null));

            int colliders = sources.Count;
            CloseSolids(sources);

            NavMeshBuildSettings settings = NavMesh.GetSettingsByID(0);
            settings.agentRadius = 0.45f;
            settings.agentHeight = 2f;
            settings.agentClimb = 0.4f;
            settings.agentSlope = 45f;
            NavMeshData data = NavMeshBuilder.BuildNavMeshData(settings, sources, bounds, Vector3.zero, Quaternion.identity);
            instance = NavMesh.AddNavMeshData(data);
            bakedFor = scene;
            Debug.Log("[Bots] walkable surface built for " + scene + " from " + colliders + " colliders");
        }

        /// <summary>
        /// Takes the insides of solid blocks off the surface. The builder sees a block as its faces, so the floor
        /// under a big one counted as a room to walk in: a tenth of the Sanctum was inside its core, and three
        /// pillars had a pocket in them. A bot on a pillar's foot took the pocket for the nearest ground and went
        /// on hopping into the stone, half a minute at a time (23 Dec 2026).
        ///
        /// Kept well off the sides and the top, so what can be stood on stays as it was; and a little below the
        /// underside, for a block standing on the floor has that floor exactly at its foot.
        /// </summary>
        static void CloseSolids(List<NavMeshBuildSource> sources)
        {
            const float Off = 0.3f;         // under the 0.45 m the surface keeps from a wall anyway
            const float Below = 0.15f;
            int count = sources.Count;
            for (int i = 0; i < count; i++)
            {
                NavMeshBuildSource s = sources[i];
                if (s.shape != NavMeshBuildSourceShape.Box) continue;

                // which of its axes stands up, however the block is turned
                int up = 0;
                for (int axis = 1; axis < 3; axis++)
                    if (Mathf.Abs(((Vector3)s.transform.GetColumn(axis)).normalized.y)
                        > Mathf.Abs(((Vector3)s.transform.GetColumn(up)).normalized.y)) up = axis;

                Vector3 size = s.size, centre = Vector3.zero;
                bool room = true;
                for (int axis = 0; axis < 3; axis++)
                {
                    Vector3 along = s.transform.GetColumn(axis);
                    float scale = along.magnitude;
                    if (scale <= 0f || size[axis] * scale <= 2f * Off) { room = false; break; }
                    if (axis != up) { size[axis] -= 2f * Off / scale; continue; }
                    size[axis] += (Below - Off) / scale;
                    centre[axis] = -Mathf.Sign(along.y) * (Off + Below) * 0.5f / scale;
                }
                if (!room) continue;
                sources.Add(new NavMeshBuildSource
                {
                    shape = NavMeshBuildSourceShape.ModifierBox,
                    transform = s.transform * Matrix4x4.Translate(centre),
                    size = size,
                    area = NotWalkable
                });
            }
        }

        /// <summary>Unity's own area of that name.</summary>
        const int NotWalkable = 1;

        /// <summary>
        /// The walkable point nearest to somebody standing here -- on their own level or below it. The nearest of
        /// all can be over their head: under the ramp of the Temple's tower it was the ramp, and a bot down there
        /// followed the way from up there into the wall for half a minute.
        /// </summary>
        static bool Ground(Vector3 from, float within, out NavMeshHit hit)
        {
            if (!NavMesh.SamplePosition(from, out hit, within, NavMesh.AllAreas)) return false;
            if (hit.position.y < from.y + OwnLevel) return true;
            NavMeshHit overhead = hit;
            for (float away = 0.6f; away <= within; away += 0.6f)
                for (int i = 0; i < 8; i++)
                {
                    Vector3 near = from + Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward * away;
                    if (NavMesh.SamplePosition(near, out hit, 0.5f, NavMesh.AllAreas) && hit.position.y < from.y + OwnLevel) return true;
                }
            hit = overhead;
            return true;
        }

        /// <summary>Higher than this over somebody's feet is not where they stand, m.</summary>
        const float OwnLevel = 0.7f;

        /// <summary>A path from one point to another, both snapped onto the walkable surface. False if none.</summary>
        public static bool Path(Vector3 from, Vector3 to, NavMeshPath path)
        {
            NavMeshHit a, b;
            if (!Ground(from, 3f, out a)) return false;
            if (!NavMesh.SamplePosition(to, out b, 4f, NavMesh.AllAreas)) return false;
            return NavMesh.CalculatePath(a.position, b.position, NavMesh.AllAreas, path)
                   && path.status != NavMeshPathStatus.PathInvalid && path.corners.Length > 0;
        }

        /// <summary>Whether a straight step from here, this far that way, stays on walkable ground.</summary>
        public static bool Open(Vector3 from, Vector3 direction, float distance)
        {
            NavMeshHit hit;
            if (!Ground(from, 2f, out hit)) return false;
            return !NavMesh.Raycast(hit.position, hit.position + direction.normalized * distance, out hit, NavMesh.AllAreas);
        }

        /// <summary>A random walkable point within <paramref name="radius"/> of a centre.</summary>
        public static Vector3 RandomPoint(Vector3 centre, float radius, System.Random rnd)
        {
            for (int i = 0; i < 12; i++)
            {
                Vector3 p = centre + new Vector3(((float)rnd.NextDouble() - 0.5f) * 2f * radius, 0f,
                                                 ((float)rnd.NextDouble() - 0.5f) * 2f * radius);
                NavMeshHit hit;
                if (NavMesh.SamplePosition(p, out hit, 3f, NavMesh.AllAreas)) return hit.position;
            }
            return centre;
        }
    }
}
