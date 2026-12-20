using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace Sildar.ToggleTweak.Editor
{
    // Icon Maker overlays: ready-made pictures (Color32[], straight alpha, row 0 = bottom) for Image layers: a Lucide
    // symbol, arrows, movement lines, text, and two badges (red "off" slash, colour wheel). Each returns a square (text:
    // width x height) array (an Image layer takes it as pixels). Shapes come from IconRaster; the symbol
    // path data comes from the Lucide table (LucideIcons.PathData). Text is read from the font's glyph atlas on the CPU.
    internal static class IconOverlays
    {
        const int CurveSteps = 12;

        // Lucide symbol on its 24 grid, stroked with round caps (2 / 24 of the size, times strokeScale). Unknown name: empty picture.
        public static Color32[] Symbol(string lucideName, int size, Color32 color, float strokeScale = 1f)
        {
            var px = new Color32[size * size];
            string data = LucideIcons.PathData(lucideName);
            if (data == null) return px;
            float s = size / LucideIcons.Grid;
            float width = 2f * s * strokeScale;
            foreach (List<Vector2> line in Flatten(data))
                for (int i = 1; i < line.Count; i++)
                    IconRaster.StrokeLine(px, size, size, ToPixel(line[i - 1], s, size), ToPixel(line[i], s, size), width, color);
            return px;
        }

        // Arrow through the centre at `angleDegrees` (0 = pointing right, 90 = up); bothWays puts a head at each end.
        public static Color32[] Arrow(int size, Color32 color, float angleDegrees, bool bothWays)
        {
            var px = new Color32[size * size];
            Vector2 c = new Vector2(size, size) * 0.5f;
            Vector2 dir = new Vector2(Mathf.Cos(angleDegrees * Mathf.Deg2Rad), Mathf.Sin(angleDegrees * Mathf.Deg2Rad));
            float half = size * 0.42f, w = size * 0.08f, head = size * 0.26f;
            IconRaster.Arrow(px, size, size, bothWays ? c - dir * (half - head * 0.5f) : c - dir * half, c + dir * half, w, head, head * 0.9f, color);
            if (bothWays)
                IconRaster.Arrow(px, size, size, c + dir * (half - head * 0.5f), c - dir * half, w, head, head * 0.9f, color);
            return px;
        }

        // Three parallel speed lines (the middle one longest) that point along `angleDegrees` (0 = right, 90 = up).
        public static Color32[] MovementLines(int size, Color32 color, float angleDegrees)
        {
            var px = new Color32[size * size];
            Vector2 c = new Vector2(size, size) * 0.5f;
            Vector2 dir = new Vector2(Mathf.Cos(angleDegrees * Mathf.Deg2Rad), Mathf.Sin(angleDegrees * Mathf.Deg2Rad));
            Vector2 side = new Vector2(-dir.y, dir.x);
            float[] length = { 0.30f, 0.44f, 0.30f };
            for (int i = 0; i < 3; i++)
            {
                Vector2 mid = c + side * ((i - 1) * size * 0.2f);
                float half = length[i] * size;
                IconRaster.StrokeLine(px, size, size, mid - dir * half, mid + dir * half, size * 0.06f, color);
            }
            return px;
        }

        // The "off" badge: a ring with a slash from top left to bottom right (the "not allowed" sign), default red.
        public static Color32[] OffSlash(int size, Color32 color)
        {
            var px = new Color32[size * size];
            Vector2 c = new Vector2(size, size) * 0.5f;
            float r = size * 0.42f, w = size * 0.09f;
            IconRaster.StrokeCircle(px, size, size, c, r, w, color);
            Vector2 d = new Vector2(1f, -1f).normalized * r;
            IconRaster.StrokeLine(px, size, size, c - d, c + d, w, color);
            return px;
        }

        // The colour badge: a disc with hue around the circle and saturation from the white centre outwards, soft edge.
        public static Color32[] ColorWheel(int size)
        {
            var px = new Color32[size * size];
            Vector2 c = new Vector2(size, size) * 0.5f;
            float r = size * 0.45f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    Vector2 d = new Vector2(x + 0.5f, y + 0.5f) - c;
                    float dist = d.magnitude;
                    float cover = Mathf.Clamp01(r - dist + 0.5f);
                    if (cover <= 0f) continue;
                    float hue = Mathf.Atan2(d.y, d.x) / (2f * Mathf.PI);
                    Color col = Color.HSVToRGB(hue < 0f ? hue + 1f : hue, Mathf.Clamp01(dist / r), 1f);
                    px[y * size + x] = new Color32((byte)Mathf.RoundToInt(col.r * 255f), (byte)Mathf.RoundToInt(col.g * 255f),
                        (byte)Mathf.RoundToInt(col.b * 255f), (byte)Mathf.RoundToInt(cover * 255f));
                }
            return px;
        }

        // `text` in a width x height picture, as large as fits (9/10 of the box), centred, `color` with its alpha as the
        // top opacity. The glyphs come from the font's atlas (Unity's built-in font, else Arial); empty text: empty picture.
        public static Color32[] Text(string text, int width, int height, Color32 color, bool bold = false)
        {
            var px = new Color32[width * height];
            if (string.IsNullOrEmpty(text)) return px;
            Font font = LoadFont(out bool owned);
            if (font == null) return px;
            try
            {
                const int fontSize = 96;
                FontStyle style = bold ? FontStyle.Bold : FontStyle.Normal;
                font.RequestCharactersInTexture(text, fontSize, style);
                var chars = new List<CharacterInfo>();
                foreach (char ch in text)
                    if (font.GetCharacterInfo(ch, out CharacterInfo ci, fontSize, style)) chars.Add(ci);
                if (chars.Count == 0) return px;
                Color32[] atlas = ReadAtlas(font.material.mainTexture, out int aw, out int ah);
                if (atlas == null) return px;

                // Layout on the baseline: glyph boxes, then one bitmap that holds all of them.
                float x = 0f, minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue;
                var boxes = new List<Rect>();
                foreach (CharacterInfo ci in chars)
                {
                    var box = Rect.MinMaxRect(x + ci.minX, ci.minY, x + ci.maxX, ci.maxY);
                    boxes.Add(box);
                    if (box.width > 0f && box.height > 0f)
                    {
                        minX = Mathf.Min(minX, box.xMin); maxX = Mathf.Max(maxX, box.xMax);
                        minY = Mathf.Min(minY, box.yMin); maxY = Mathf.Max(maxY, box.yMax);
                    }
                    x += ci.advance;
                }
                if (minX >= maxX || minY >= maxY) return px;
                int bw = Mathf.CeilToInt(maxX - minX), bh = Mathf.CeilToInt(maxY - minY);
                var bmp = new Color32[bw * bh];
                for (int g = 0; g < chars.Count; g++)
                    DrawGlyph(bmp, bw, bh, chars[g], boxes[g], minX, minY, atlas, aw, ah, color);

                float fit = Mathf.Min(width * 0.9f / bw, height * 0.9f / bh);
                int tw = Mathf.Max(1, Mathf.RoundToInt(bw * fit)), th = Mathf.Max(1, Mathf.RoundToInt(bh * fit));
                Color32[] scaled = IconImageOps.Resize(bmp, bw, bh, tw, th);
                int ox = (width - tw) / 2, oy = (height - th) / 2;
                for (int yy = 0; yy < th; yy++)
                    for (int xx = 0; xx < tw; xx++)
                        px[(oy + yy) * width + ox + xx] = scaled[yy * tw + xx];
                return px;
            }
            finally
            {
                if (owned) Object.DestroyImmediate(font);
            }
        }

        static void DrawGlyph(Color32[] bmp, int bw, int bh, CharacterInfo ci, Rect box, float minX, float minY,
            Color32[] atlas, int aw, int ah, Color32 color)
        {
            if (box.width <= 0f || box.height <= 0f) return;
            int x0 = Mathf.FloorToInt(box.xMin - minX), x1 = Mathf.CeilToInt(box.xMax - minX);
            int y0 = Mathf.FloorToInt(box.yMin - minY), y1 = Mathf.CeilToInt(box.yMax - minY);
            for (int y = Mathf.Max(0, y0); y < Mathf.Min(bh, y1); y++)
                for (int x = Mathf.Max(0, x0); x < Mathf.Min(bw, x1); x++)
                {
                    float fx = Mathf.Clamp01((x + 0.5f + minX - box.xMin) / box.width);
                    float fy = Mathf.Clamp01((y + 0.5f + minY - box.yMin) / box.height);
                    // Bilinear over the glyph's four atlas corners, so a glyph stored rotated in the atlas still reads right.
                    Vector2 uv = ci.uvBottomLeft + fx * (ci.uvBottomRight - ci.uvBottomLeft) + fy * (ci.uvTopLeft - ci.uvBottomLeft);
                    int ax = Mathf.Clamp(Mathf.FloorToInt(uv.x * aw), 0, aw - 1), ay = Mathf.Clamp(Mathf.FloorToInt(uv.y * ah), 0, ah - 1);
                    byte cover = atlas[ay * aw + ax].a;
                    if (cover == 0) continue;
                    var src = new Color32(color.r, color.g, color.b, (byte)Mathf.RoundToInt(color.a * cover / 255f));
                    bmp[y * bw + x] = IconImageOps.Over(src, bmp[y * bw + x]);
                }
        }

        // The atlas texture's pixels (it is not readable): copied through a temporary render texture.
        static Color32[] ReadAtlas(Texture atlas, out int w, out int h)
        {
            w = h = 0;
            if (atlas == null) return null;
            w = atlas.width; h = atlas.height;
            RenderTexture rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            RenderTexture prev = RenderTexture.active;
            try
            {
                Graphics.Blit(atlas, rt);
                RenderTexture.active = rt;
                var tex = new Texture2D(w, h, TextureFormat.RGBA32, false, true);
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                Color32[] px = tex.GetPixels32();
                Object.DestroyImmediate(tex);
                return px;
            }
            finally
            {
                RenderTexture.active = prev;
                RenderTexture.ReleaseTemporary(rt);
            }
        }

        static Font LoadFont(out bool owned)
        {
            owned = false;
            Font f = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (f != null) return f;
            owned = true;
            return Font.CreateDynamicFontFromOSFont("Arial", 96);
        }

        // Lucide row 0 is the top; the picture's row 0 is the bottom.
        static Vector2 ToPixel(Vector2 p, float s, int size) => new Vector2(p.x * s, size - p.y * s);

        // Path data (M, L, C, Z absolute commands) -> polylines on the 24 grid, curves cut into CurveSteps pieces.
        internal static List<List<Vector2>> Flatten(string data)
        {
            var lines = new List<List<Vector2>>();
            string[] t = LucideIcons.Tokens(data);
            List<Vector2> cur = null;
            Vector2 start = Vector2.zero, pos = Vector2.zero;
            int i = 0;
            while (i < t.Length)
            {
                char op = t[i++][0];
                int n = LucideIcons.ArgCount(op);
                var v = new float[6];
                for (int k = 0; k < n; k++) v[k] = float.Parse(t[i++], CultureInfo.InvariantCulture);
                switch (op)
                {
                    case 'M':
                        cur = new List<Vector2>();
                        lines.Add(cur);
                        start = pos = new Vector2(v[0], v[1]);
                        cur.Add(pos);
                        break;
                    case 'L':
                        if (cur == null) break;
                        pos = new Vector2(v[0], v[1]);
                        cur.Add(pos);
                        break;
                    case 'C':
                        if (cur == null) break;
                        Vector2 p0 = pos, p1 = new Vector2(v[0], v[1]), p2 = new Vector2(v[2], v[3]), p3 = new Vector2(v[4], v[5]);
                        for (int s = 1; s <= CurveSteps; s++)
                        {
                            float u = s / (float)CurveSteps, m = 1f - u;
                            cur.Add(m * m * m * p0 + 3f * m * m * u * p1 + 3f * m * u * u * p2 + u * u * u * p3);
                        }
                        pos = p3;
                        break;
                    case 'Z':
                        if (cur == null) break;
                        cur.Add(start);
                        pos = start;
                        break;
                }
            }
            return lines;
        }
    }
}
