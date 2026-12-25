using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using MageCast.Combat;
using MageCast.Gestures;
using UnityEditor;
using UnityEditor.Media;
using UnityEngine;

namespace MageCast.EditorTools
{
    /// <summary>
    /// Films the short loops the help shows (HelpScreen, HelpClips): each a few seconds of the real game -- bots with
    /// their brains off draw the rune over their heads and do what the text beside it says. Filmed again whenever a
    /// spell changes, so the help cannot show something the game no longer does.
    ///
    /// Play mode, training on Ruins: Tools > Arena > Film the Help, or HelpFilm.Start("fire_1,fire_2"). It films the
    /// Game window, words over heads and all, one frame at a time at a fixed step, so it does not matter how fast the
    /// machine is. Clips go to Assets/StreamingAssets/Help, the report to Library/HelpFilm.txt ("finished" at the end).
    ///
    /// The scenes themselves are in HelpFilmScenes.cs.
    /// </summary>
    public static partial class HelpFilm
    {
        public const string Folder = "Assets/StreamingAssets/Help";
        const string ReportPath = "Library/HelpFilm.txt";
        const int Width = 640, Height = 360, Fps = 30;
        /// <summary>The clip goes in and out of the dark of the page it is shown on, so where it starts over is plain.</summary>
        const int FadeIn = 5, FadeOut = 7;
        static readonly Color32 Dark = new Color32(9, 10, 15, 255);

        const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static;

        class Clip
        {
            public string Name;
            public float Seconds;
            public Func<IEnumerator> Act;
            /// <summary>What has to be there before the first frame: patches, walls, people in other places.</summary>
            public Action Before;
            public Vector3 Eye = new Vector3(0f, 3.3f, -9.4f), Look = new Vector3(0f, 2.4f, 0f);
            public float Fov = 31f;
            /// <summary>Through a player's own eyes, with their screen: filmed half as large again, or the panels would cover it all.</summary>
            public bool OwnView;
        }

        static readonly List<Clip> clips = new List<Clip>();
        static readonly StringBuilder log = new StringBuilder();
        static readonly List<GameObject> props = new List<GameObject>();
        static readonly List<IEnumerator> running = new List<IEnumerator>();

        /// <summary>The middle of the set: open floor along the north wall of Ruins. x is to the right of the picture, z away from it.</summary>
        static readonly Vector3 Set = new Vector3(0f, 0f, 18.2f);

        static PlayerNet me, a, b, c;
        /// <summary>What stands in the way on the set, put aside for the filming.</summary>
        static readonly List<GameObject> aside = new List<GameObject>();
        /// <summary>The sun and the sky turned down a little: spells are light, and pale stone at noon swallows ice whole.</summary>
        const float Dusk = 0.72f;
        static ThirdPersonCamera rig;

        public static bool Running { get; private set; }

        [MenuItem("Tools/Arena/Film the Help")]
        public static void All() { Debug.Log(Start(null)); }

        /// <summary><paramref name="names"/>: the beginnings of the clips' names, by commas; null for every one.</summary>
        public static string Start(string names)
        {
            if (!Application.isPlaying || PlayerNet.Local == null || NetSession.Instance == null) return "[Film] play mode, training on Ruins first";
            if (!UnityEngine.SceneManagement.SceneManager.GetActiveScene().name.Contains("Ruins")) return "[Film] the set is on Ruins";
            if (Running) return "[Film] already rolling";
            clips.Clear();
            Scenes();
            if (names != null)
            {
                string[] want = names.Split(',');
                clips.RemoveAll(k => !Array.Exists(want, w => k.Name.StartsWith(w)));
            }
            Running = true;
            log.Length = 0;
            Directory.CreateDirectory(Folder);
            NetSession.Instance.StartCoroutine(Roll());
            return "[Film] " + clips.Count + " clips";
        }

        /// <summary>Whether the help has everything it shows: a clip for every card and no clip left over, and the three
        /// strokes of the tiers worth what is written under them.</summary>
        [MenuItem("Tools/Arena/Check the Help")]
        public static string Check()
        {
            var wrong = new List<string>();
            var asked = new HashSet<string>(HelpScreen.Clips);
            foreach (string name in asked) if (!File.Exists(Folder + "/" + name + ".mp4")) wrong.Add("no clip " + name);
            foreach (string file in Directory.GetFiles(Folder, "*.mp4"))
                if (!asked.Contains(Path.GetFileNameWithoutExtension(file))) wrong.Add("nobody shows " + file);
            MethodInfo grade = typeof(GestureCaster).GetMethod("PrecisionTier", Hidden);
            for (int tier = 1; tier <= 3; tier++)
            {
                RuneSegments.Match m = RuneSegments.Recognise(HelpScreen.TierStroke(tier).ConvertAll(p => p * 130f));
                int got = m.Name == null ? 0 : SpellTiers.Of((CastQuality)grade.Invoke(null, new object[] { m.Precision }));
                if (got != tier) wrong.Add("the stroke for tier " + tier + " is worth " + got + " (" + m.Name + " " + m.Precision.ToString("0.00") + ")");
            }
            string said = "[Help] " + asked.Count + " clips, " + (wrong.Count == 0 ? "all there" : string.Join("; ", wrong.ToArray()));
            if (wrong.Count == 0) Debug.Log(said); else Debug.LogError(said);
            return said;
        }

        static void Say(string head) { File.WriteAllText(ReportPath, head + "\n" + log); }

        // ---------------------------------------------------------------- the camera work

        static IEnumerator Roll()
        {
            uint wasW, wasH;
            PlayModeWindow.GetRenderingResolution(out wasW, out wasH);
            float capture = Time.captureDeltaTime, fixedDt = Time.fixedDeltaTime;
            bool mute = EditorUtility.audioMasterMute;
            EditorUtility.audioMasterMute = true;
            Time.captureDeltaTime = 1f / Fps;
            Time.fixedDeltaTime = 1f / 60f;

            Clear(true);
            float sun = RenderSettings.sun != null ? RenderSettings.sun.intensity : 0f, sky = RenderSettings.ambientIntensity;
            Color ambient = RenderSettings.ambientLight, above = RenderSettings.ambientSkyColor, round = RenderSettings.ambientEquatorColor, below = RenderSettings.ambientGroundColor;
            if (RenderSettings.sun != null) RenderSettings.sun.intensity = sun * Dusk;
            RenderSettings.ambientIntensity = sky * Dusk;
            RenderSettings.ambientSkyColor = above * Dusk; RenderSettings.ambientEquatorColor = round * Dusk; RenderSettings.ambientGroundColor = below * Dusk;

            me = PlayerNet.Local;
            rig = Camera.main.GetComponent<ThirdPersonCamera>();
            FindScreen();
            FieldInfo notes = typeof(GestureCaster).GetField("logCasts", Hidden);     // the training notes under the card
            object noted = notes.GetValue(Hands(me));
            notes.SetValue(Hands(me), false);
            MatchDirector.RemoveBots();
            yield return null;
            for (int i = 0; i < 3; i++) MatchDirector.SpawnBot();
            yield return null;
            a = b = c = null;
            foreach (PlayerNet p in PlayerNet.All)
            {
                if (p == null || !p.IsBot) continue;
                p.GetComponent<BotBrain>().enabled = false;
                if (a == null) a = p; else if (b == null) b = p; else c = p;
            }

            int done = 0;
            foreach (Clip clip in clips)
            {
                Say("filming " + clip.Name + ", " + done + " of " + clips.Count + " done");
                int wide = clip.OwnView ? Width * 3 / 2 : Width, high = clip.OwnView ? Height * 3 / 2 : Height;
                PlayModeWindow.SetCustomRenderingResolution((uint)wide, (uint)high, "help " + wide);
                Strike();
                Screens(clip.OwnView);
                // whatever the last clip left hanging in the air burns out first
                for (int i = 0; i < 75; i++) yield return null;
                Strike();
                Exception wrong = null;
                try { if (clip.Before != null) clip.Before(); }
                catch (Exception e) { wrong = e; }
                Aim(clip);
                for (int i = 0; i < 14; i++) { Bars(); yield return null; }
                running.Clear();
                if (clip.Act != null) running.Add(clip.Act());
                if (clip.OwnView) { BotHands(true); Camera.onPreCull += BeforeScreen; }

                string path = Folder + "/" + clip.Name + ".mp4";
                int frames = Mathf.RoundToInt(clip.Seconds * Fps);
                var h264 = new H264EncoderAttributes { gopSize = 60, numConsecutiveBFrames = 2, profile = UnityEditor.VideoEncodingProfile.H264High };
                var track = new VideoTrackEncoderAttributes(h264)
                { frameRate = new MediaRational(Fps), width = Width, height = Height, includeAlpha = false, targetBitRate = 800000 };
                using (var film = new MediaEncoder(path, track))
                {
                    for (int f = 0; f < frames && wrong == null; f++)
                    {
                        try { Play(); }
                        catch (Exception e) { wrong = e; break; }
                        Bars();
                        yield return new WaitForEndOfFrame();
                        if (clip.OwnView) BotHands(true);
                        Texture2D frame = Frame(Mathf.Min(1f, Mathf.Min((f + 1f) / FadeIn, (frames - f) / (float)FadeOut)));
                        film.AddFrame(frame);
                        UnityEngine.Object.DestroyImmediate(frame);
                    }
                }
                if (clip.OwnView) { Camera.onPreCull -= BeforeScreen; BotHands(false); rig.LookEnabled = true; }
                log.AppendLine((wrong != null ? "WRONG " : "ok    ") + clip.Name + "  " + clip.Seconds.ToString("0.0") + " s  "
                               + new FileInfo(path).Length / 1024 + " KB" + (wrong != null ? "  " + wrong : ""));
                done++;
            }

            running.Clear();
            Strike();
            Screens(true);
            foreach (Behaviour k in screen) if (k != null) k.enabled = true;
            notes.SetValue(Hands(me), noted);
            MatchDirector.RemoveBots();
            Clear(false);
            if (RenderSettings.sun != null) RenderSettings.sun.intensity = sun;
            RenderSettings.ambientIntensity = sky;
            RenderSettings.ambientLight = ambient;
            RenderSettings.ambientSkyColor = above; RenderSettings.ambientEquatorColor = round; RenderSettings.ambientGroundColor = below;
            Time.captureDeltaTime = capture;
            Time.fixedDeltaTime = fixedDt;
            EditorUtility.audioMasterMute = mute;
            PlayModeWindow.SetCustomRenderingResolution(wasW, wasH, "Game");
            Running = false;
            Say("finished, " + clips.Count + " clips");
            Debug.Log("[Film] finished\n" + log);
        }

        /// <summary>The Game window as it stands, at the clip's size, so far out of the dark.</summary>
        static Texture2D Frame(float light)
        {
            Texture2D shot = ScreenCapture.CaptureScreenshotAsTexture();
            RenderTexture small = RenderTexture.GetTemporary(Width, Height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            shot.filterMode = FilterMode.Bilinear;
            Graphics.Blit(shot, small);
            RenderTexture was = RenderTexture.active;
            RenderTexture.active = small;
            var frame = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
            frame.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
            RenderTexture.active = was;
            RenderTexture.ReleaseTemporary(small);
            UnityEngine.Object.DestroyImmediate(shot);
            Color32[] px = frame.GetPixels32();
            for (int i = 0; i < px.Length; i++)
            {
                if (light < 1f) px[i] = Color32.Lerp(Dark, px[i], light);
                px[i].a = 255;
            }
            frame.SetPixels32(px);
            frame.Apply();
            return frame;
        }

        static void Aim(Clip clip)
        {
            if (clip.OwnView) return;
            View(clip.Eye, clip.Look, clip.Fov);
        }

        static void View(Vector3 eye, Vector3 look, float fov)
        {
            Transform cam = Camera.main.transform;
            cam.position = At(eye);
            cam.rotation = Quaternion.LookRotation(At(look) - cam.position);
            Camera.main.fieldOfView = fov;
        }

        /// <summary>The map's own walls and columns off the set, or back where they were.</summary>
        static void Clear(bool away)
        {
            foreach (GameObject g in aside) if (g != null) g.SetActive(true);
            aside.Clear();
            if (!away) return;
            GameObject motes = GameObject.Find("Arena/Look/Motes");      // specks of dust by the lens are balls of light in a small picture
            if (motes != null) { motes.SetActive(false); aside.Add(motes); }
            foreach (string side in new[] { "Half_0", "Half_1", "Targets" })
            {
                GameObject half = GameObject.Find("Arena/" + side) ?? GameObject.Find(side);
                if (half == null) continue;
                foreach (Transform piece in half.transform)
                {
                    Collider k = piece.GetComponentInChildren<Collider>();
                    Vector3 at = (k != null ? k.bounds.center : piece.position) - Set;
                    if (Mathf.Abs(at.x) > 11f || at.z < -10f || at.z > 4.5f) continue;
                    piece.gameObject.SetActive(false);
                    aside.Add(piece.gameObject);
                }
            }
        }

        static readonly List<Behaviour> screen = new List<Behaviour>();

        /// <summary>Everything the player's own screen is made of.</summary>
        static void FindScreen()
        {
            screen.Clear();
            foreach (MonoBehaviour m in UnityEngine.Object.FindObjectsOfType<MonoBehaviour>())
                if (m.enabled && (m is PlayerHud || m is SpellBar || m is ArenaHud)) screen.Add(m);
            foreach (Canvas k in UnityEngine.Object.FindObjectsOfType<Canvas>())
                if (k.enabled && k.renderMode != RenderMode.WorldSpace) screen.Add(k);
            screen.Add(Hands(me));
        }

        static float ownFov;

        /// <summary>The player's own screen on or off. Off, the camera stands where the clip puts it.</summary>
        static void Screens(bool on)
        {
            if (ownFov <= 0f) ownFov = Camera.main.fieldOfView;
            rig.enabled = on;
            if (on) Camera.main.fieldOfView = ownFov;
            // only what was on before: a bot's body has the same parts, asleep
            foreach (Behaviour k in screen) if (k != null) k.enabled = on && !(k is ArenaHud);

        }

        static readonly FieldInfo barAimed = typeof(HealthBar).GetField("aimedAt", Hidden);

        /// <summary>Everybody's health stays up: in the game it shows on whoever the crosshair is on.</summary>
        static void Bars()
        {
            foreach (PlayerNet p in new[] { a, b, c })
            {
                HealthBar bar = p != null ? p.GetComponentInChildren<HealthBar>() : null;
                if (bar != null) barAimed.SetValue(bar, Time.time);
            }
        }

        // ---------------------------------------------------------------- the stage hands

        static Vector3 At(float x, float z, float y = 0f) { return Set + new Vector3(x, y, z); }
        static Vector3 At(Vector3 v) { return Set + v; }

        static GestureCaster Hands(PlayerNet p) { return p.GetComponent<GestureCaster>(); }
        static PlayerMotor Body(PlayerNet p) { return p.GetComponent<PlayerMotor>(); }
        static Health Hp(PlayerNet p) { return p.GetComponent<Health>(); }
        static Vector3 Chest(PlayerNet p) { return p.GetComponent<Hurtbox>().Centre; }

        static void Put(PlayerNet p, float x, float z, float yaw, float y = 0.03f)
        {
            Body(p).TeleportTo(At(x, z, y), yaw);
            Body(p).ScriptedYaw = yaw;
        }

        static void Wipe<T>() where T : Component
        {
            foreach (T t in UnityEngine.Object.FindObjectsOfType<T>()) UnityEngine.Object.DestroyImmediate(t.gameObject);
        }

        /// <summary>Nothing left of the last clip; a on the left, b on the right, c and the player out of the picture.</summary>
        static void Strike()
        {
            foreach (GameObject g in props) if (g != null) UnityEngine.Object.DestroyImmediate(g);
            props.Clear();
            Wipe<Projectile>(); Wipe<SpellZone>(); Wipe<IceWall>(); Wipe<CastShield>(); Wipe<FireLine>();
            Wipe<FireWave>(); Wipe<Vortex>(); Wipe<LandingMark>();
            foreach (PlayerNet p in new[] { me, a, b, c })
            {
                if (p == null) continue;
                foreach (Component k in new Component[] { p.GetComponent<Burning>(), p.GetComponent<Wet>(), p.GetComponent<Frozen>() })
                    if (k != null) UnityEngine.Object.DestroyImmediate(k);
                GestureCaster h = Hands(p);
                foreach (string f in new[] { "readyAt", "globalReadyAt", "lockedUntil" })
                    ((IDictionary)typeof(GestureCaster).GetField(f, Hidden).GetValue(h)).Clear();
                if (h.HeldTier > 0) Do(h, "ClearHeld");
                if (h.BotDrawing) h.Interrupt();
                h.LoseSteady();
                GlyphDisplay glyph = p.GetComponentInChildren<GlyphDisplay>();
                if (glyph != null) glyph.Begin();
                PlayerMotor m = Body(p);
                m.ScriptedMove = Vector2.zero;
                m.ScriptedSprint = m.ScriptedJump = false;
                Hp(p).ResetToFull();
            }
            Put(a, -3f, 0f, 90f);
            Put(b, 3f, 0f, -90f);
            Put(c, 13f, -9f, 0f);
            Put(me, 5.5f, -11.5f, 0f);
            Physics.SyncTransforms();
        }

        static object Do(object on, string method, params object[] with)
        {
            foreach (MethodInfo m in on.GetType().GetMethods(Hidden))
                if (m.Name == method && m.GetParameters().Length == with.Length) return m.Invoke(on, with);
            throw new Exception("no " + method + " with " + with.Length);
        }

        /// <summary>A block to stand behind or on, in the stone of the map's own wall.</summary>
        static GameObject Block(float x, float z, float width, float height, float depth)
        {
            GameObject g = GameObject.CreatePrimitive(PrimitiveType.Cube);
            g.name = "HelpBlock";
            g.transform.position = At(x, z, height * 0.5f);
            g.transform.localScale = new Vector3(width, height, depth);
            g.GetComponent<Renderer>().sharedMaterial = Stone();
            props.Add(g);
            Physics.SyncTransforms();
            return g;
        }

        static Material stone;
        static Material Stone()
        {
            if (stone != null) return stone;
            RaycastHit hit;
            Renderer from = Physics.Raycast(At(0f, 1f, 1.6f), Vector3.forward, out hit, 12f, ~0, QueryTriggerInteraction.Ignore) ? hit.collider.GetComponentInChildren<Renderer>() : null;
            stone = from != null && from.sharedMaterial != null ? from.sharedMaterial : new Material(Shader.Find("Standard")) { color = new Color(0.45f, 0.42f, 0.4f) };
            return stone;
        }

        static SpellZone Patch(GroundEffect kind, float x, float z, float radius = 2.3f, PlayerNet by = null)
        {
            by = by ?? me;
            float strength = kind == GroundEffect.Burn ? 3f : kind == GroundEffect.Magma ? 4.8f : kind == GroundEffect.Ice ? 0.12f
                           : kind == GroundEffect.Updraft ? 9.4f : kind == GroundEffect.Mud ? SpellTiers.MudSlow : 0f;
            Color colour = kind == GroundEffect.Burn ? new Color(1f, 0.45f, 0.15f) : kind == GroundEffect.Ice ? new Color(0.55f, 0.85f, 1f)
                         : kind == GroundEffect.Shock ? new Color(1f, 0.9f, 0.35f) : kind == GroundEffect.Updraft ? new Color(0.8f, 0.95f, 0.9f)
                         : kind == GroundEffect.Water ? new Color(0.25f, 0.5f, 0.9f) : Color.white;
            return SpellZone.Spawn(At(x, z), kind, radius, 30f, strength, colour, true, by.AttackerId, by.AttackerId);
        }

        // ---------------------------------------------------------------- the actors

        const byte Fire = GestureCaster.FireId, Ice = GestureCaster.IceId, Bolt = GestureCaster.LightningId,
                   Air = GestureCaster.AirId, Earth = GestureCaster.EarthId, Ward = GestureCaster.BarrierId;

        static readonly CastQuality[] Quality = { CastQuality.Fizzle, CastQuality.Weak, CastQuality.Clean, CastQuality.Perfect };

        static string RuneOf(byte spell)
        {
            return spell == Fire ? GestureTemplates.Kenaz : spell == Ice ? GestureTemplates.Laguz : spell == Bolt ? GestureTemplates.Sowulo
                 : spell == Air ? GestureTemplates.Ehwaz : spell == Earth ? GestureTemplates.Thurisaz : GestureTemplates.Uruz;
        }

        /// <summary>One frame of everybody's part.</summary>
        static void Play()
        {
            for (int i = running.Count - 1; i >= 0; i--)
                if (!running[i].MoveNext()) running.RemoveAt(i);
        }

        /// <summary>Something done at the same time as the rest.</summary>
        static void Also(IEnumerator part) { running.Add(part); }

        static IEnumerator Wait(float seconds)
        {
            float until = Time.time + seconds;
            while (Time.time < until) yield return null;
        }

        /// <summary>How large a rune is drawn over a head, in screen heights: as a person would, and readable in a small picture.</summary>
        const float RuneSize = 0.36f;
        /// <summary>And how much higher than usual, so that the spell's name does not lie across it.</summary>
        const float RuneLift = 0.22f;

        /// <summary>The first <paramref name="share"/> of a rune drawn over somebody's head, line by line.</summary>
        static IEnumerator Stroke(PlayerNet p, byte spell, float seconds = 0.6f, float share = 1f)
        {
            GestureCaster h = Hands(p);
            h.BotBeginDraw();
            Vector2[] k = GestureTemplates.Corners(RuneOf(spell));
            float total = 0f;
            for (int i = 1; i < k.Length; i++) total += Vector2.Distance(k[i - 1], k[i]);
            float drawn = 0f, began = Time.time;
            while (drawn < share && h.BotDrawing)
            {
                float to = Mathf.Min(share, (Time.time - began + 1f / Fps) / seconds);
                for (int n = 1; n <= 4; n++) h.BotStrokePoint(Along(k, total * Mathf.Lerp(drawn, to, n / 4f)) * RuneSize + Vector2.up * RuneLift);
                drawn = to;
                yield return null;
            }
        }

        static Vector2 Along(Vector2[] k, float way)
        {
            for (int i = 1; i < k.Length; i++)
            {
                float len = Vector2.Distance(k[i - 1], k[i]);
                if (way <= len) return Vector2.Lerp(k[i - 1], k[i], way / len);
                way -= len;
            }
            return k[k.Length - 1];
        }

        /// <summary>Drawn whole, and the spell in the hand.</summary>
        static IEnumerator Draw(PlayerNet p, byte spell, int tier, float seconds = 0.6f)
        {
            IEnumerator s = Stroke(p, spell, seconds);
            while (s.MoveNext()) yield return null;
            Hold(p, spell, tier);
        }

        static void Hold(PlayerNet p, byte spell, int tier)
        {
            GestureCaster h = Hands(p);
            if (!h.BotDrawing) h.BotBeginDraw();
            h.BotFinishDraw(h.SpellByIndex(spell), Quality[tier]);
        }

        static void Send(PlayerNet p, Vector3 at, bool place = false)
        {
            if (!Hands(p).BotSend(at, place)) throw new Exception(p.name + " had nothing to send");
        }

        /// <summary>Drawn, held for a moment and sent.</summary>
        static IEnumerator Cast(PlayerNet p, byte spell, int tier, Func<Vector3> at, bool place = false, float hold = 0.35f)
        {
            IEnumerator s = Draw(p, spell, tier);
            while (s.MoveNext()) yield return null;
            s = Wait(hold);
            while (s.MoveNext()) yield return null;
            Send(p, at(), place);
        }

        /// <summary>Air that stands as a vortex, or throws whoever sends it: forms a bot has no way of its own to choose.</summary>
        static void SendAir(PlayerNet p, bool leap, Vector3 spot)
        {
            GestureCaster h = Hands(p);
            Spell air = h.SpellByIndex(Air);
            CastQuality q = Quality[h.HeldTier];
            Do(h, "Spend", air);
            Do(h, "ClearHeld");
            p.OwnerStrokeEnd(StrokeOutcome.Sent, Air);
            if (leap) Do(h, "CastLeap", air, q);
            else Do(h, "CastWall", air, spot, q, CastData.Vortex);
        }

        // ---------------------------------------------------------------- the player's own hands
        //
        // The local player's caster reads the mouse every frame, and would let go of a rune nobody holds a button for.
        // So between frames it is told it is a bot -- a bot waits for somebody else to move its hand -- and told the
        // truth again before the screen is drawn, because a bot has no screen.

        static void BotHands(bool on) { typeof(GestureCaster).GetProperty("IsBot").GetSetMethod(true).Invoke(Hands(me), new object[] { on }); }
        static void BeforeScreen(Camera cam) { if (cam == Camera.main) BotHands(false); }

        /// <summary>Through the player's eyes from (x, z), looking the way of <paramref name="yaw"/>.</summary>
        static void Own(float x, float z, float yaw, float pitch)
        {
            Put(me, x, z, yaw);
            rig.SetTarget(me.transform, yaw);
            rig.LookEnabled = false;
            LookAt(yaw, pitch);
        }

        static void LookAt(float yaw, float pitch)
        {
            typeof(ThirdPersonCamera).GetProperty("Yaw").GetSetMethod(true).Invoke(rig, new object[] { yaw });
            typeof(ThirdPersonCamera).GetProperty("Pitch").GetSetMethod(true).Invoke(rig, new object[] { pitch });
            Body(me).ScriptedYaw = yaw;
        }

        static object Mine(string method)
        {
            BotHands(false);
            object got = Do(Hands(me), method);
            BotHands(true);
            rig.LookEnabled = false;
            return got;
        }

        /// <summary>The mouse going along the rune, as ContinueDraw follows it.</summary>
        static IEnumerator OwnStroke(byte spell, float seconds, float share = 1f)
        {
            Mine("BeginDraw");
            GestureCaster h = Hands(me);
            Type t = typeof(GestureCaster);
            var stroke = (List<Vector2>)t.GetField("stroke", Hidden).GetValue(h);
            var trail = (GestureTrail)t.GetField("trail", Hidden).GetValue(h);
            FieldInfo length = t.GetField("strokeLength", Hidden);
            Vector2[] k = GestureTemplates.Corners(RuneOf(spell));
            float total = 0f;
            for (int i = 1; i < k.Length; i++) total += Vector2.Distance(k[i - 1], k[i]);
            Vector2 start = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            stroke.Clear();
            trail.Begin(null);
            float drawn = 0f, began = Time.time;
            while (drawn < share)
            {
                float to = Mathf.Min(share, (Time.time - began + 1f / Fps) / seconds);
                for (int n = 1; n <= 5; n++)
                {
                    Vector2 at = start + Along(k, total * Mathf.Lerp(drawn, to, n / 5f)) * Screen.height * 0.23f;
                    if (stroke.Count > 0) length.SetValue(h, (float)length.GetValue(h) + Vector2.Distance(stroke[stroke.Count - 1], at));
                    stroke.Add(at);
                    trail.Push(at);
                }
                Mine("UpdatePreview");
                drawn = to;
                yield return null;
            }
        }

        static void Walk(PlayerNet p, float right, float forward, bool sprint = false)
        {
            Body(p).ScriptedMove = new Vector2(right, forward);
            Body(p).ScriptedSprint = sprint;
        }

        static void Face(PlayerNet p, float yaw) { Body(p).ScriptedYaw = yaw; }
    }
}
