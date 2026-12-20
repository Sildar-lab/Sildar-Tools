using System;
using UnityEngine;

namespace Sildar.ToggleTweak.Editor
{
    // Icon Maker picture operations on plain Color32 arrays (straight alpha, row 0 = bottom like Texture2D): brightness,
    // contrast, hue, saturation, tint, black and white, silhouette, outline / glow from the alpha edge, resize and the
    // "over" blend. No Unity objects, so every step is testable without a scene. Methods return a new array.
    internal static class IconImageOps
    {
        public static Color32[] Adjust(Color32[] src, float brightness, float contrast, float hueDegrees, float saturation,
            Color tint, float tintAmount, bool blackWhite)
        {
            var dst = new Color32[src.Length];
            for (int i = 0; i < src.Length; i++)
            {
                Color32 p = src[i];
                if (p.a == 0) { dst[i] = p; continue; }
                float r = p.r / 255f, g = p.g / 255f, b = p.b / 255f;
                if (Mathf.Abs(hueDegrees) > 0.001f || Mathf.Abs(saturation - 1f) > 0.001f)
                {
                    Color.RGBToHSV(new Color(r, g, b), out float h, out float s, out float v);
                    h = Mathf.Repeat(h + hueDegrees / 360f, 1f);
                    s = Mathf.Clamp01(s * saturation);
                    Color c = Color.HSVToRGB(h, s, v);
                    r = c.r; g = c.g; b = c.b;
                }
                if (blackWhite)
                {
                    float l = 0.299f * r + 0.587f * g + 0.114f * b;
                    r = g = b = l;
                }
                if (tintAmount > 0f)
                {
                    r = Mathf.Lerp(r, r * tint.r, tintAmount);
                    g = Mathf.Lerp(g, g * tint.g, tintAmount);
                    b = Mathf.Lerp(b, b * tint.b, tintAmount);
                }
                r = (r - 0.5f) * contrast + 0.5f + brightness;
                g = (g - 0.5f) * contrast + 0.5f + brightness;
                b = (b - 0.5f) * contrast + 0.5f + brightness;
                dst[i] = new Color32(To8(r), To8(g), To8(b), p.a);
            }
            return dst;
        }

        // Every pixel with alpha becomes the colour, alpha kept (times the colour's own alpha).
        public static Color32[] Silhouette(Color32[] src, Color32 color)
        {
            var dst = new Color32[src.Length];
            for (int i = 0; i < src.Length; i++)
                dst[i] = new Color32(color.r, color.g, color.b, (byte)(src[i].a * color.a / 255));
            return dst;
        }

        // Outline / glow: a band of `radius` pixels around the alpha shape, drawn BEHIND the picture, so pixels the picture
        // already covers keep their value. softness 0 = hard edge, 1 = fades out to the band's end.
        public static Color32[] Outline(Color32[] src, int w, int h, Color32 color, int radius, float softness)
        {
            if (radius < 1) return (Color32[])src.Clone();
            var band = new Color32[src.Length];
            int r = radius;
            // Kernel offsets with their strength, built once.
            int k = 0;
            var ox = new int[(2 * r + 1) * (2 * r + 1)];
            var oy = new int[ox.Length];
            var ow = new float[ox.Length];
            for (int dy = -r; dy <= r; dy++)
                for (int dx = -r; dx <= r; dx++)
                {
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    if (d > r) continue;
                    ox[k] = dx; oy[k] = dy;
                    ow[k] = Mathf.Lerp(1f, 1f - d / r, Mathf.Clamp01(softness));
                    k++;
                }
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    float best = 0f;
                    for (int j = 0; j < k; j++)
                    {
                        int sx = x + ox[j], sy = y + oy[j];
                        if (sx < 0 || sy < 0 || sx >= w || sy >= h) continue;
                        float a = src[sy * w + sx].a / 255f * ow[j];
                        if (a > best) best = a;
                    }
                    band[y * w + x] = new Color32(color.r, color.g, color.b, (byte)Mathf.RoundToInt(best * color.a));
                }
            var dst = (Color32[])band.Clone();
            for (int i = 0; i < dst.Length; i++) dst[i] = Over(src[i], band[i]);
            return dst;
        }

        // The picture cut to a shape centred in the square: Circle, Rounded (corner radius 22 % of the side) or Square, each
        // with a 5 % margin so a shadow fits. Edges are smoothed over one pixel; None returns a copy.
        public static Color32[] CutToShape(Color32[] src, int size, IconPhotoShape shape)
        {
            var dst = (Color32[])src.Clone();
            if (shape == IconPhotoShape.None) return dst;
            float half = size * 0.5f * 0.9f;
            float corner = shape == IconPhotoShape.Circle ? half : shape == IconPhotoShape.Rounded ? size * 0.9f * 0.22f : 0f;
            float c = size * 0.5f;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    // Signed distance to a rounded box (corner 0 = square, corner = half = circle): below 0 is inside.
                    float qx = Mathf.Abs(x + 0.5f - c) - (half - corner), qy = Mathf.Abs(y + 0.5f - c) - (half - corner);
                    float outside = new Vector2(Mathf.Max(qx, 0f), Mathf.Max(qy, 0f)).magnitude + Mathf.Min(Mathf.Max(qx, qy), 0f) - corner;
                    float keep = Mathf.Clamp01(0.5f - outside);
                    if (keep >= 1f) continue;
                    int i = y * size + x;
                    dst[i].a = (byte)Mathf.RoundToInt(dst[i].a * keep);
                }
            return dst;
        }

        // A soft dark shadow of the picture's shape, 3 % down and right, drawn under it (the picture keeps its pixels).
        public static Color32[] ShadowUnder(Color32[] src, int size)
        {
            int shift = Mathf.Max(1, Mathf.RoundToInt(size * 0.03f));
            int blur = Mathf.Max(1, Mathf.RoundToInt(size * 0.025f));
            var a = new float[src.Length];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    int sx = x - shift, sy = y + shift; // down = smaller y in the picture (0,0 = bottom left)
                    if (sx >= 0 && sy < size) a[y * size + x] = src[sy * size + sx].a / 255f;
                }
            a = BoxBlur(BoxBlur(a, size, blur, true), size, blur, false);
            var dst = new Color32[src.Length];
            for (int i = 0; i < dst.Length; i++)
                dst[i] = Over(src[i], new Color32(0, 0, 0, (byte)Mathf.RoundToInt(a[i] * 0.55f * 255f)));
            return dst;
        }

        // One box blur pass of radius r along x (horizontal) or y, edges count as empty.
        static float[] BoxBlur(float[] src, int size, int r, bool horizontal)
        {
            var dst = new float[src.Length];
            float n = 2 * r + 1;
            for (int line = 0; line < size; line++)
            {
                float sum = 0f;
                for (int k = -r; k <= r; k++) sum += At(src, size, line, k, horizontal);
                for (int p = 0; p < size; p++)
                {
                    dst[horizontal ? line * size + p : p * size + line] = sum / n;
                    sum += At(src, size, line, p + r + 1, horizontal) - At(src, size, line, p - r, horizontal);
                }
            }
            return dst;
        }

        static float At(float[] src, int size, int line, int p, bool horizontal)
        {
            if (p < 0 || p >= size) return 0f;
            return src[horizontal ? line * size + p : p * size + line];
        }

        // Bilinear resize (also used to bring a shot to 256).
        public static Color32[] Resize(Color32[] src, int w, int h, int newW, int newH)
        {
            if (w == newW && h == newH) return (Color32[])src.Clone();
            var dst = new Color32[newW * newH];
            for (int y = 0; y < newH; y++)
            {
                float fy = (y + 0.5f) * h / newH - 0.5f;
                int y0 = Mathf.Clamp(Mathf.FloorToInt(fy), 0, h - 1), y1 = Mathf.Min(y0 + 1, h - 1);
                float ty = Mathf.Clamp01(fy - y0);
                for (int x = 0; x < newW; x++)
                {
                    float fx = (x + 0.5f) * w / newW - 0.5f;
                    int x0 = Mathf.Clamp(Mathf.FloorToInt(fx), 0, w - 1), x1 = Mathf.Min(x0 + 1, w - 1);
                    float tx = Mathf.Clamp01(fx - x0);
                    // Premultiplied mix so a transparent neighbour does not darken the edge.
                    float a = 0f, r = 0f, g = 0f, b = 0f;
                    Acc(src[y0 * w + x0], (1 - tx) * (1 - ty), ref r, ref g, ref b, ref a);
                    Acc(src[y0 * w + x1], tx * (1 - ty), ref r, ref g, ref b, ref a);
                    Acc(src[y1 * w + x0], (1 - tx) * ty, ref r, ref g, ref b, ref a);
                    Acc(src[y1 * w + x1], tx * ty, ref r, ref g, ref b, ref a);
                    dst[y * newW + x] = a <= 0.0001f ? new Color32(0, 0, 0, 0)
                        : new Color32(To8(r / a), To8(g / a), To8(b / a), To8(a));
                }
            }
            return dst;
        }

        static void Acc(Color32 p, float wt, ref float r, ref float g, ref float b, ref float a)
        {
            float pa = p.a / 255f * wt;
            r += p.r / 255f * pa; g += p.g / 255f * pa; b += p.b / 255f * pa; a += pa;
        }

        // "src over dst" with straight alpha.
        public static Color32 Over(Color32 src, Color32 dst)
        {
            if (src.a == 255) return src;
            if (src.a == 0) return dst;
            float sa = src.a / 255f, da = dst.a / 255f;
            float oa = sa + da * (1f - sa);
            if (oa <= 0f) return new Color32(0, 0, 0, 0);
            float r = (src.r * sa + dst.r * da * (1f - sa)) / oa;
            float g = (src.g * sa + dst.g * da * (1f - sa)) / oa;
            float b = (src.b * sa + dst.b * da * (1f - sa)) / oa;
            return new Color32(To8(r / 255f), To8(g / 255f), To8(b / 255f), To8(oa));
        }

        static byte To8(float v) => (byte)Mathf.Clamp(Mathf.RoundToInt(v * 255f), 0, 255);
    }
}
