using System;
using UnityEngine;

namespace Sildar.ToggleTweak.Editor
{
    // Icon Maker rasterizer: anti-aliased shapes drawn into a Color32 array (straight alpha, row 0 = bottom, pixel
    // coordinates, pixel centre at +0.5). Disc, ring, line (round caps), arrow and polygon fill. Coverage comes from a
    // signed distance (discs, rings, lines) or 4x4 sampling (polygons); colour is blended "over" what is there.
    // UI Toolkit's Painter2D only draws inside a panel, so the icon pictures use this instead.
    internal static class IconRaster
    {
        public static void FillCircle(Color32[] px, int w, int h, Vector2 c, float radius, Color32 color)
            => Paint(px, w, h, c.x - radius - 1, c.y - radius - 1, c.x + radius + 1, c.y + radius + 1, color,
                p => Cover(radius - Vector2.Distance(p, c)));

        // Ring: stroke centred on `radius`, `width` thick.
        public static void StrokeCircle(Color32[] px, int w, int h, Vector2 c, float radius, float width, Color32 color)
        {
            float outer = radius + width * 0.5f;
            Paint(px, w, h, c.x - outer - 1, c.y - outer - 1, c.x + outer + 1, c.y + outer + 1, color,
                p => Cover(width * 0.5f - Mathf.Abs(Vector2.Distance(p, c) - radius)));
        }

        // Line with round caps.
        public static void StrokeLine(Color32[] px, int w, int h, Vector2 a, Vector2 b, float width, Color32 color)
        {
            float hw = width * 0.5f;
            Paint(px, w, h, Mathf.Min(a.x, b.x) - hw - 1, Mathf.Min(a.y, b.y) - hw - 1,
                Mathf.Max(a.x, b.x) + hw + 1, Mathf.Max(a.y, b.y) + hw + 1, color,
                p => Cover(hw - DistToSegment(p, a, b)));
        }

        // Arrow from `from` to `to`: a shaft and a filled triangle head at `to` (head is `headLength` long, `headWidth` wide).
        public static void Arrow(Color32[] px, int w, int h, Vector2 from, Vector2 to, float width, float headLength,
            float headWidth, Color32 color)
        {
            Vector2 d = to - from;
            if (d.sqrMagnitude < 0.0001f) return;
            Vector2 dir = d.normalized;
            float head = Mathf.Min(headLength, d.magnitude);
            Vector2 baseC = to - dir * head;
            Vector2 side = new Vector2(-dir.y, dir.x) * (headWidth * 0.5f);
            StrokeLine(px, w, h, from, baseC + dir * 0.5f, width, color);
            FillPolygon(px, w, h, new[] { to, baseC + side, baseC - side }, color);
        }

        // Even-odd fill, 4x4 samples per pixel.
        public static void FillPolygon(Color32[] px, int w, int h, Vector2[] pts, Color32 color)
        {
            if (pts == null || pts.Length < 3) return;
            float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
            foreach (Vector2 p in pts)
            {
                minX = Mathf.Min(minX, p.x); maxX = Mathf.Max(maxX, p.x);
                minY = Mathf.Min(minY, p.y); maxY = Mathf.Max(maxY, p.y);
            }
            const int n = 4;
            Paint(px, w, h, minX - 1, minY - 1, maxX + 1, maxY + 1, color, p =>
            {
                int hit = 0;
                for (int sy = 0; sy < n; sy++)
                    for (int sx = 0; sx < n; sx++)
                    {
                        var s = new Vector2(p.x - 0.5f + (sx + 0.5f) / n, p.y - 0.5f + (sy + 0.5f) / n);
                        if (Inside(pts, s)) hit++;
                    }
                return hit / (float)(n * n);
            });
        }

        // Coverage 0..1 from a signed distance in pixels (positive = inside): a one pixel wide soft edge.
        static float Cover(float signedDistance) => Mathf.Clamp01(signedDistance + 0.5f);

        static void Paint(Color32[] px, int w, int h, float minX, float minY, float maxX, float maxY, Color32 color,
            Func<Vector2, float> coverage)
        {
            int x0 = Mathf.Max(0, Mathf.FloorToInt(minX)), x1 = Mathf.Min(w - 1, Mathf.CeilToInt(maxX));
            int y0 = Mathf.Max(0, Mathf.FloorToInt(minY)), y1 = Mathf.Min(h - 1, Mathf.CeilToInt(maxY));
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    float c = coverage(new Vector2(x + 0.5f, y + 0.5f));
                    if (c <= 0f) continue;
                    var src = new Color32(color.r, color.g, color.b, (byte)Mathf.RoundToInt(color.a * c));
                    px[y * w + x] = IconImageOps.Over(src, px[y * w + x]);
                }
        }

        static float DistToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float len2 = ab.sqrMagnitude;
            float t = len2 < 0.0001f ? 0f : Mathf.Clamp01(Vector2.Dot(p - a, ab) / len2);
            return Vector2.Distance(p, a + ab * t);
        }

        static bool Inside(Vector2[] pts, Vector2 p)
        {
            bool inside = false;
            for (int i = 0, j = pts.Length - 1; i < pts.Length; j = i++)
            {
                Vector2 a = pts[i], b = pts[j];
                if ((a.y > p.y) != (b.y > p.y) && p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x)
                    inside = !inside;
            }
            return inside;
        }
    }
}
