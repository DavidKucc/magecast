using System.Collections.Generic;
using MageCast.Gestures;
using UnityEngine;

namespace MageCast
{
    /// <summary>
    /// Runes that draw themselves over and over, for the help: white while the line is being made, in the spell's
    /// colour once it is whole -- as over a player's head.
    ///
    /// Painted into a texture as they go. The menus' own lines are turned by GUI.matrix, which lands them in the wrong
    /// place inside a scroll view (MenuArt.Line).
    /// </summary>
    public static class HelpRunes
    {
        const int Size = 192;
        const float Core = 3.6f, Halo = 13f;          // radius of the line and of the light round it, in texture pixels
        static readonly Color Forming = new Color(0.92f, 0.94f, 1f);

        class Drawing
        {
            public Texture2D Picture;
            public byte[] Ink;                        // how much light in every pixel
            public Color32[] Pixels;
            public List<Vector2> Path;                // in texture pixels, a point every pixel or so
            public int Done;
            public int Round = -1;
        }

        static readonly Dictionary<string, Drawing> drawings = new Dictionary<string, Drawing>();

        /// <summary>The rune as it is meant to be, along its corners.</summary>
        public static void Draw(Rect box, string rune, Color colour, float seconds = 1.1f, float hold = 1.5f, float late = 0f)
        {
            Draw(box, rune, () => new List<Vector2>(GestureTemplates.Corners(rune)), colour, seconds, hold, late);
        }

        /// <summary>
        /// Any stroke, kept under <paramref name="key"/>: points as GestureTemplates.Corners gives them.
        /// <paramref name="late"/> shifts its turn, so that a row of them does not move as one.
        /// </summary>
        public static void Draw(Rect box, string key, System.Func<List<Vector2>> stroke, Color colour, float seconds, float hold, float late = 0f)
        {
            if (Event.current.type != EventType.Repaint) return;
            Drawing d;
            if (!drawings.TryGetValue(key, out d) || d.Picture == null) drawings[key] = d = Make(stroke());
            if (d.Path.Count == 0) return;

            const float Gone = 0.35f;
            float time = Time.unscaledTime + 100f - late, turn = seconds + hold + Gone;
            int round = Mathf.FloorToInt(time / turn);
            float at = time - round * turn;
            if (round != d.Round) { d.Round = round; Wipe(d); }
            // an even pace with a little ease at both ends, as a hand has
            float drawn = Mathf.Clamp01(at / seconds);
            drawn = Mathf.Lerp(drawn, Mathf.SmoothStep(0f, 1f, drawn), 0.6f);
            int upTo = Mathf.RoundToInt(drawn * d.Path.Count);
            if (upTo > d.Done) Paint(d, upTo);

            float whole = Mathf.Clamp01((at - seconds) / 0.18f);
            float left = 1f - Mathf.Clamp01((at - seconds - hold) / Gone);
            Color c = Color.Lerp(Forming, colour, whole);
            float scale = box.width / Size;
            float flash = whole > 0f ? Mathf.Clamp01(1f - (at - seconds) / 0.5f) : 0f;
            if (flash > 0f) MenuArt.Glow(box.center, box.width * 1.5f, new Color(colour.r, colour.g, colour.b, 0.35f * flash));
            Color keep = GUI.color;
            GUI.color = new Color(c.r, c.g, c.b, left);
            GUI.DrawTexture(box, d.Picture);
            GUI.color = keep;
            if (whole <= 0f && upTo > 0)
            {
                Vector2 pen = d.Path[Mathf.Min(upTo, d.Path.Count) - 1];
                MenuArt.Glow(new Vector2(box.x + pen.x * scale, box.yMax - pen.y * scale), box.width * 0.22f, new Color(colour.r, colour.g, colour.b, 0.9f));
            }
        }

        static Drawing Make(List<Vector2> stroke)
        {
            var d = new Drawing
            {
                Picture = new Texture2D(Size, Size, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp },
                Ink = new byte[Size * Size],
                Pixels = new Color32[Size * Size],
                Path = new List<Vector2>()
            };
            // fitted into the box: the runes do not share extents
            Vector2 min = stroke[0], max = stroke[0];
            foreach (Vector2 p in stroke) { min = Vector2.Min(min, p); max = Vector2.Max(max, p); }
            Vector2 span = max - min, middle = (min + max) * 0.5f;
            float scale = (Size - 2f * Halo - 4f) / Mathf.Max(0.001f, Mathf.Max(span.x, span.y));
            for (int i = 1; i < stroke.Count; i++)
            {
                Vector2 a = (stroke[i - 1] - middle) * scale + Vector2.one * Size * 0.5f, b = (stroke[i] - middle) * scale + Vector2.one * Size * 0.5f;
                int n = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(a, b) / 1.2f));
                for (int k = i == 1 ? 0 : 1; k <= n; k++) d.Path.Add(Vector2.Lerp(a, b, k / (float)n));
            }
            Wipe(d);
            return d;
        }

        static void Wipe(Drawing d)
        {
            d.Done = 0;
            System.Array.Clear(d.Ink, 0, d.Ink.Length);
            for (int i = 0; i < d.Pixels.Length; i++) d.Pixels[i] = new Color32(255, 255, 255, 0);
            d.Picture.SetPixels32(d.Pixels);
            d.Picture.Apply();
        }

        static void Paint(Drawing d, int upTo)
        {
            for (; d.Done < upTo; d.Done++)
            {
                Vector2 p = d.Path[d.Done];
                int x0 = Mathf.Max(0, (int)(p.x - Halo)), x1 = Mathf.Min(Size - 1, (int)(p.x + Halo) + 1);
                int y0 = Mathf.Max(0, (int)(p.y - Halo)), y1 = Mathf.Min(Size - 1, (int)(p.y + Halo) + 1);
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        float away = Mathf.Sqrt((x + 0.5f - p.x) * (x + 0.5f - p.x) + (y + 0.5f - p.y) * (y + 0.5f - p.y));
                        float line = Mathf.Clamp01(Core + 0.5f - away);
                        float halo = Mathf.Clamp01(1f - away / Halo);
                        byte ink = (byte)(255f * Mathf.Max(line, 0.34f * halo * halo));
                        int i = y * Size + x;
                        if (ink <= d.Ink[i]) continue;
                        d.Ink[i] = ink;
                        d.Pixels[i].a = ink;
                    }
            }
            d.Picture.SetPixels32(d.Pixels);
            d.Picture.Apply();
        }
    }
}
