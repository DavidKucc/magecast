using System.Collections;
using System.Collections.Generic;
using MageCast.Gestures;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MageCast.World
{
    /// <summary>
    /// Shows every spell effect once, far too small to be seen, as a map opens.
    ///
    /// A browser compiles a shader the first time something is drawn with it, and it stands still until
    /// that is done: the first fireball of a match cost 82 ms, the first barrier 65, and in a fight where
    /// several came at once up to 287. The same work is done here, while the map is only just appearing.
    /// The rune templates are worked out here as well; they used to be at the end of the first rune (80 ms).
    /// </summary>
    public class EffectWarmup : MonoBehaviour
    {
        const float Tiny = 0.0003f;       // under a tenth of a pixel, a metre from the camera
        const int Frames = 3;

        static readonly HashSet<string> warmed = new HashSet<string>();     // each map has its own light and fog

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Hook()
        {
            SceneManager.sceneLoaded += (scene, mode) => Begin(scene, Camera.main);
            Begin(SceneManager.GetActiveScene(), Camera.main);
        }

        static void Begin(Scene scene, Camera cam)
        {
            // a server with no window draws nothing
            if (Application.isBatchMode) return;
            if (cam == null || cam.GetComponent<ThirdPersonCamera>() == null) return;
            if (!warmed.Add(scene.name)) return;
            EffectWarmup w = new GameObject("EffectWarmup").AddComponent<EffectWarmup>();
            w.StartCoroutine(w.Run(cam));
        }

        IEnumerator Run(Camera cam)
        {
            if (GestureTemplates.All == null) yield break;      // asked for, they are worked out and kept

            // Switched off until all is in place: nothing makes a sound or runs a script of its own.
            var tray = new GameObject("Tray");
            tray.SetActive(false);
            tray.transform.SetParent(cam.transform, false);
            tray.transform.localPosition = Vector3.forward;
            tray.transform.localScale = Vector3.one * Tiny;

            var made = new List<Material>();
            var prefabs = new HashSet<GameObject>();
            var materials = new HashSet<Material>();
            foreach (string name in new[] { "FIRE", "ICE", "LIGHTNING", "AIR", "EARTH", "BARRIER", "WATER", "MUD", "MAGMA" })
            {
                SpellFx.Entry e = SpellFx.ByName(name);
                if (e == null) continue;
                foreach (GameObject p in new[] { e.cast, e.projectile, e.impact, e.status, e.special, e.zone, e.wallRaise, e.wallBreak, e.linePiece })
                    if (p != null) prefabs.Add(p);
                if (e.wallPieceMaterial != null) materials.Add(e.wallPieceMaterial);
            }
            foreach (GameObject p in prefabs) Lay(p, tray.transform);

            Material wall = Resources.Load<Material>("RuntimeMaterials/EnergyWall");
            if (wall != null) materials.Add(wall);
            made.Add(RuntimeMaterials.Emissive(Color.white, 1f));
            made.Add(RuntimeMaterials.Fade(Color.white, 0.5f, 1f));
            foreach (Material m in made) materials.Add(m);
            Mesh speck = Speck();
            foreach (Material m in materials)
            {
                var go = new GameObject(m.name);
                go.transform.SetParent(tray.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = speck;
                go.AddComponent<MeshRenderer>().sharedMaterial = m;
            }
            Material line = RuntimeMaterials.Line();
            made.Add(line);
            var stroke = new GameObject("Line").AddComponent<LineRenderer>();
            stroke.transform.SetParent(tray.transform, false);
            stroke.useWorldSpace = false;
            stroke.widthMultiplier = Tiny;
            stroke.sharedMaterial = line;
            stroke.SetPositions(new[] { Vector3.zero, Vector3.up });

            tray.SetActive(true);
            foreach (ParticleSystem ps in tray.GetComponentsInChildren<ParticleSystem>()) ps.Emit(1);
            foreach (TrailRenderer t in tray.GetComponentsInChildren<TrailRenderer>())
            {
                t.widthMultiplier = Tiny;
                t.AddPosition(t.transform.position);
                t.AddPosition(t.transform.position + cam.transform.up * Tiny);
            }

            for (int i = 0; i < Frames; i++) yield return null;

            Destroy(tray);
            foreach (Material m in made) Destroy(m);
            Destroy(speck);
            Destroy(gameObject);
        }

        static void Lay(GameObject prefab, Transform tray)
        {
            GameObject go = Instantiate(prefab, tray);
            go.transform.localPosition = Vector3.zero;
            SpellFx.Tame(go);
            foreach (AudioSource a in go.GetComponentsInChildren<AudioSource>(true)) DestroyImmediate(a);
        }

        /// <summary>A little two-sided square with all a shader may ask of a mesh.</summary>
        static Mesh Speck()
        {
            var m = new Mesh { name = "Speck" };
            m.vertices = new[] { new Vector3(-1, -1), new Vector3(1, -1), new Vector3(1, 1), new Vector3(-1, 1) };
            m.uv = new[] { Vector2.zero, Vector2.right, Vector2.one, Vector2.up };
            m.colors = new[] { Color.white, Color.white, Color.white, Color.white };
            m.triangles = new[] { 0, 2, 1, 0, 3, 2, 0, 1, 2, 0, 2, 3 };
            m.RecalculateNormals();
            m.RecalculateTangents();
            return m;
        }
    }
}
