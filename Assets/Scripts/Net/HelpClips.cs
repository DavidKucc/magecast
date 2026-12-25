using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Video;

namespace MageCast
{
    /// <summary>
    /// The short silent loops the help shows, filmed in the game itself (HelpFilm in the editor) and kept in
    /// StreamingAssets/Help. Nothing is loaded with the game: in a browser a clip is downloaded when the page it is on
    /// is first looked at, and let go of a moment after it is scrolled out of sight.
    /// </summary>
    public static class HelpClips
    {
        /// <summary>The shape of every clip: as wide to as high.</summary>
        public const float Shape = 16f / 9f;

        /// <summary>Playing at the same time, at most; more than fit on a screen.</summary>
        const int Most = 9;
        /// <summary>Seconds a clip nobody looks at is kept, so that scrolling back and forth does not load it anew.</summary>
        const float KeepFor = 1.5f;
        /// <summary>A clip that would not load is tried again after this long.</summary>
        const float TryAgain = 6f;

        static readonly Color Dark = new Color(0.036f, 0.039f, 0.059f);

        class Reel
        {
            public string Name;
            public VideoPlayer Player;
            public RenderTexture Picture;
            public float SeenAt, ShownAt = -1f, FailedAt = -1f;
        }

        static readonly Dictionary<string, Reel> reels = new Dictionary<string, Reel>();
        static Projector projector;
        static int startedOn = -1;

        /// <summary>For the tests: clips on now, and how many of them have a picture.</summary>
        public static int Loaded { get { return reels.Count; } }
        public static int Showing { get { int n = 0; foreach (Reel r in reels.Values) if (r.ShownAt >= 0f) n++; return n; } }
        public static string LastError { get; private set; }

        /// <summary>
        /// The clip in <paramref name="box"/>, from its beginning over and over. Called only for what can be seen: a
        /// clip not asked for is put away.
        /// </summary>
        public static void Draw(Rect box, string name, Color tint)
        {
            if (Event.current.type != EventType.Repaint) return;
            Reel reel = Get(name);
            MenuArt.RoundRect(box, Dark, 8f);
            float shown = reel != null && reel.ShownAt >= 0f ? Mathf.Clamp01((Time.unscaledTime - reel.ShownAt) / 0.25f) : 0f;
            if (shown < 1f) Waiting(box, reel, tint);
            if (shown > 0f)
            {
                Color keep = GUI.color;
                GUI.color = new Color(1f, 1f, 1f, shown);
                GUI.DrawTexture(box, reel.Picture, ScaleMode.StretchToFill, false);
                GUI.color = keep;
            }
            MenuArt.RoundRect(box, new Color(tint.r, tint.g, tint.b, 0.35f), 4f, 1.2f);
        }

        /// <summary>Three dots taking turns while it loads; a word if it would not.</summary>
        static void Waiting(Rect box, Reel reel, Color tint)
        {
            if (reel != null && reel.FailedAt >= 0f)
            {
                GUIStyle s = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 13 };
                s.normal.textColor = new Color(1f, 1f, 1f, 0.5f);
                GUI.Label(box, "ukázka se nenačetla", s);
                return;
            }
            for (int i = 0; i < 3; i++)
            {
                float on = Mathf.Max(0f, Mathf.Sin(Time.unscaledTime * 4f - i * 0.8f));
                MenuArt.Glow(box.center + new Vector2((i - 1) * 20f, 0f), 16f, new Color(tint.r, tint.g, tint.b, 0.2f + 0.7f * on));
            }
        }

        static Reel Get(string name)
        {
            Reel reel;
            if (reels.TryGetValue(name, out reel))
            {
                reel.SeenAt = Time.unscaledTime;
                if (reel.FailedAt < 0f || Time.unscaledTime - reel.FailedAt < TryAgain) return reel;
                Drop(reel);
            }
            // one new clip a frame, or a page of them opens with a stutter
            if (reels.Count >= Most || startedOn == Time.frameCount) return null;
            startedOn = Time.frameCount;
            if (projector == null)
            {
                var go = new GameObject("HelpClips");
                Object.DontDestroyOnLoad(go);
                projector = go.AddComponent<Projector>();
            }
            reel = new Reel { Name = name, SeenAt = Time.unscaledTime };
            reel.Picture = new RenderTexture(640, 360, 0, RenderTextureFormat.ARGB32) { hideFlags = HideFlags.DontSave };
            VideoPlayer p = projector.gameObject.AddComponent<VideoPlayer>();
            reel.Player = p;
            p.playOnAwake = false;
            p.source = VideoSource.Url;
            p.url = Application.streamingAssetsPath + "/Help/" + name + ".mp4";
            p.renderMode = VideoRenderMode.RenderTexture;
            p.targetTexture = reel.Picture;
            p.audioOutputMode = VideoAudioOutputMode.None;
            p.isLooping = true;
            p.skipOnDrop = true;
            p.errorReceived += (who, why) => { LastError = name + ": " + why; reel.FailedAt = Time.unscaledTime; };
            p.Play();
            reels[name] = reel;
            return reel;
        }

        static void Drop(Reel reel)
        {
            reels.Remove(reel.Name);
            if (reel.Player != null) { reel.Player.Stop(); Object.Destroy(reel.Player); }
            if (reel.Picture != null) { reel.Picture.Release(); Object.Destroy(reel.Picture); }
        }

        /// <summary>Carries the players, sees when a picture is there, and puts away what nobody looks at.</summary>
        class Projector : MonoBehaviour
        {
            readonly List<Reel> old = new List<Reel>();

            void Update()
            {
                foreach (Reel r in reels.Values)
                {
                    if (r.ShownAt < 0f && r.Player != null && r.Player.isPrepared && r.Player.frame > 0) r.ShownAt = Time.unscaledTime;
                    if (Time.unscaledTime - r.SeenAt > KeepFor) old.Add(r);
                }
                foreach (Reel r in old) Drop(r);
                old.Clear();
            }

            void OnDestroy()
            {
                foreach (Reel r in new List<Reel>(reels.Values)) Drop(r);
            }
        }
    }
}
