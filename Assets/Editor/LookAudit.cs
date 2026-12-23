using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using MageCast.Combat;
using MageCast.Gestures;
using UnityEditor;
using UnityEngine;

namespace MageCast.EditorTools
{
    /// <summary>
    /// Three things about how a map looks that can be counted. Play mode, training: LookAudit.Report(). Also in
    /// Library/LookAudit_&lt;map&gt;.txt.
    ///
    ///   sharpness   texture pixels per metre on what you can walk up to -- the screen shows about 200 a metre
    ///               at the camera's 4.5 m
    ///   weight      triangles, renderers and distinct textures in the scene
    ///   standing out  each spell in flight 10 m off, drawn with and without it from several spots: how
    ///               different its pixels are from what was behind them (CIE Lab; under 10 is hard to see at a
    ///               glance, over 25 jumps out) and how big it is on the screen
    /// </summary>
    public static class LookAudit
    {
        [MenuItem("Tools/Arena/Audit Look")]
        public static void Run() { Debug.Log(Report()); }

        static string N(float v) { return v.ToString("0.0", CultureInfo.InvariantCulture); }

        public static string Report()
        {
            if (!EditorApplication.isPlaying || PlayerNet.Local == null) return "[Look] enter play mode with a player in the arena first";
            string map = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            var sb = new StringBuilder("[Look] " + map + "\n");
            Sharpness(sb);
            StandingOut(sb);
            File.WriteAllText("Library/LookAudit_" + map + ".txt", sb.ToString());
            return sb.ToString();
        }

        // ---------------------------------------------------------------- textures

        static void Sharpness(StringBuilder sb)
        {
            var rows = new Dictionary<string, float>();
            var textures = new HashSet<Texture>();
            long triangles = 0, bytes = 0;
            int renderers = 0;
            foreach (MeshRenderer r in Object.FindObjectsOfType<MeshRenderer>())
            {
                if (!r.enabled || r.sharedMaterial == null) continue;
                MeshFilter f = r.GetComponent<MeshFilter>();
                if (f == null || f.sharedMesh == null) continue;
                renderers++;
                if (!r.isPartOfStaticBatch) for (int i = 0; i < f.sharedMesh.subMeshCount; i++) triangles += f.sharedMesh.GetIndexCount(i) / 3;
                Material m = r.sharedMaterial;
                foreach (string p in m.GetTexturePropertyNames())
                {
                    Texture t = m.GetTexture(p);
                    if (t != null && textures.Add(t)) bytes += UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(t);
                }
                Texture main = m.HasProperty("_MainTex") ? m.GetTexture("_MainTex") : null;
                if (main == null || r.bounds.min.y > 4f) continue;
                Vector3 at = r.bounds.ClosestPoint(new Vector3(0f, 1f, 0f));
                if (Mathf.Abs(at.x) > 30f || Mathf.Abs(at.z) > 30f) continue;
                float perMetre = m.HasProperty("_Scale") ? main.width / m.GetFloat("_Scale") : Density(f.sharedMesh, r, main);
                if (perMetre <= 0f) continue;
                float had;
                if (!rows.TryGetValue(m.name, out had) || perMetre < had) rows[m.name] = perMetre;
            }
            var list = new List<KeyValuePair<string, float>>(rows);
            list.Sort((a, b) => a.Value.CompareTo(b.Value));
            sb.AppendLine("  " + renderers + " renderers, " + textures.Count + " textures (" + bytes / 1048576 + " MB in the editor)");
            sb.Append("  pixels per metre: ");
            foreach (KeyValuePair<string, float> k in list) sb.Append(k.Key + " " + k.Value.ToString("0") + ", ");
            sb.AppendLine();
        }

        static float Density(Mesh mesh, Renderer r, Texture t)
        {
            if (!mesh.isReadable || r.isPartOfStaticBatch) return -1f;
            Vector3[] v = mesh.vertices;
            Vector2[] uv = mesh.uv;
            int[] tri = mesh.triangles;
            if (uv.Length != v.Length) return -1f;
            double world = 0, flat = 0;
            Matrix4x4 m = r.transform.localToWorldMatrix;
            for (int i = 0; i < tri.Length; i += 3)
            {
                Vector3 a = m.MultiplyPoint3x4(v[tri[i]]), b = m.MultiplyPoint3x4(v[tri[i + 1]]), c = m.MultiplyPoint3x4(v[tri[i + 2]]);
                world += Vector3.Cross(b - a, c - a).magnitude * 0.5;
                Vector2 p = uv[tri[i + 1]] - uv[tri[i]], q = uv[tri[i + 2]] - uv[tri[i]];
                flat += System.Math.Abs(p.x * q.y - p.y * q.x) * 0.5;
            }
            return world > 1e-6 ? (float)System.Math.Sqrt(flat * t.width * t.height / world) : -1f;
        }

        // ---------------------------------------------------------------- spells against the map

        static void StandingOut(StringBuilder sb)
        {
            Camera main = Camera.main;
            if (main == null) { sb.AppendLine("  no camera"); return; }
            const int W = 960, H = 540;
            var go = new GameObject("LookAuditCamera");
            Camera cam = go.AddComponent<Camera>();
            cam.CopyFrom(main);
            cam.enabled = false;
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt;
            var shot = new Texture2D(W, H, TextureFormat.RGB24, false);
            GestureCaster hands = PlayerNet.Local.GetComponent<GestureCaster>();
            byte[] spells = { GestureCaster.FireId, GestureCaster.IceId, GestureCaster.LightningId, GestureCaster.AirId, GestureCaster.EarthId };
            bool paused = EditorApplication.isPaused;
            float fixedDt = Time.fixedDeltaTime, capture = Time.captureDeltaTime;
            EditorApplication.isPaused = true;
            Time.fixedDeltaTime = Time.captureDeltaTime = 1f / 60f;
            try
            {
                foreach (byte spell in spells)
                {
                    var diffs = new List<float>();
                    float pixels = 0f, worst = float.MaxValue;
                    int looks = 0;
                    foreach (string from in new[] { "SpawnA_0", "SpawnA_1", "SpawnA_2", "SpawnB_0", "SpawnB_1", "SpawnB_2" })
                    {
                        GameObject s = GameObject.Find("Arena/Spawns/" + from);
                        if (s == null) continue;
                        Vector3 eye = s.transform.position + Vector3.up * 1.9f - s.transform.forward * 1f;
                        Vector3 look = s.transform.position + s.transform.forward * 9f + Vector3.up * 1.3f;
                        cam.transform.position = eye;
                        cam.transform.rotation = Quaternion.LookRotation(look - eye);
                        // across the view, so what is seen is its side
                        Vector3 across = s.transform.right;
                        Spell what = hands.SpellByIndex(spell);
                        Vector3 start = look - across * (what.speed * 0.15f);
                        int before = Projectile.Live.Count;
                        hands.SpawnCast(new CastData { Spell = spell, Quality = (byte)CastQuality.Clean, Precision = 0.75f, SizeScale = 1f, Muzzle = start,
                                                       Direction = across, Feet = start, Speed = spell == GestureCaster.EarthId ? 12f : 0f }, true);
                        if (Projectile.Live.Count <= before) continue;
                        Projectile p = Projectile.Live[Projectile.Live.Count - 1];
                        for (int i = 0; i < 9 && p != null && !p.Finished; i++) EditorApplication.Step();
                        if (p == null || p.Finished) continue;
                        Color[] with = Draw(cam, rt, shot);
                        var hidden = new List<Renderer>();
                        foreach (Renderer r in p.GetComponentsInChildren<Renderer>()) if (r.enabled) { r.enabled = false; hidden.Add(r); }
                        Color[] without = Draw(cam, rt, shot);
                        Object.DestroyImmediate(p.gameObject);
                        float sum = 0f;
                        int n = 0;
                        for (int i = 0; i < with.Length; i++)
                        {
                            float d = Lab(with[i], without[i]);
                            if (d < 4f) continue;
                            sum += d;
                            n++;
                        }
                        looks++;
                        pixels += n;
                        float mean = n > 0 ? sum / n : 0f;
                        diffs.Add(mean);
                        worst = Mathf.Min(worst, mean);
                    }
                    float all = 0f;
                    foreach (float d in diffs) all += d;
                    sb.AppendLine("  " + hands.SpellByIndex(spell).displayName + " in flight, 9 m off: stands out by " + (looks > 0 ? N(all / looks) + " on average, " + N(worst) + " at worst; "
                                  + N(Mathf.Sqrt(pixels / looks)) + " px across at 540p" : "-") + " (" + looks + " views)");
                }
            }
            finally
            {
                Time.fixedDeltaTime = fixedDt;
                Time.captureDeltaTime = capture;
                EditorApplication.isPaused = paused;
                cam.targetTexture = null;
                Object.DestroyImmediate(rt);
                Object.DestroyImmediate(shot);
                Object.DestroyImmediate(go);
            }
        }

        static Color[] Draw(Camera cam, RenderTexture rt, Texture2D into)
        {
            cam.Render();
            RenderTexture keep = RenderTexture.active;
            RenderTexture.active = rt;
            into.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            RenderTexture.active = keep;
            return into.GetPixels();
        }

        /// <summary>CIE76 distance between two sRGB colours.</summary>
        static float Lab(Color a, Color b)
        {
            if (Mathf.Abs(a.r - b.r) + Mathf.Abs(a.g - b.g) + Mathf.Abs(a.b - b.b) < 0.01f) return 0f;
            return Vector3.Distance(ToLab(a), ToLab(b));
        }

        static Vector3 ToLab(Color c)
        {
            float r = Mathf.GammaToLinearSpace(c.r), g = Mathf.GammaToLinearSpace(c.g), b = Mathf.GammaToLinearSpace(c.b);
            float x = F((0.4124f * r + 0.3576f * g + 0.1805f * b) / 0.95047f);
            float y = F(0.2126f * r + 0.7152f * g + 0.0722f * b);
            float z = F((0.0193f * r + 0.1192f * g + 0.9505f * b) / 1.08883f);
            return new Vector3(116f * y - 16f, 500f * (x - y), 200f * (y - z));
        }

        static float F(float t) { return t > 0.008856f ? Mathf.Pow(t, 1f / 3f) : 7.787f * t + 16f / 116f; }
    }
}
