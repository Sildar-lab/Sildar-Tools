#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEngine;

namespace Sildar.TextureExtractor
{
    // The picture while it is made: one byte of weight and one island number per pixel (0 = empty, else island id + 1, capped).
    // Row 0 is the bottom row (v = 0), like Unity textures.
    internal sealed class MaskRaster
    {
        internal int Size;
        internal byte[] Value;
        internal ushort[] Island;
        internal int SkippedTriangles;  // triangles with a UV outside 0..1
        internal bool Overlap;          // two islands drew on the same pixel (the larger weight won)
    }

    // The mesh -> UV rasterizer of the Mask tab (CPU, single thread): triangles to pixels with the weight interpolated, then
    // the Edge options (Soft blur inside an island / Hard threshold), invert and padding. Pure functions, no Unity assets.
    internal static class MaskRasterizer
    {
        private const float UvEpsilon = 1e-4f;

        // Draws every triangle (flat list) into a size x size picture. weights = one value 0..1 per mesh vertex,
        // triangleIsland = island id per triangle. A pixel is drawn when its center is inside the triangle; where two
        // triangles of different islands meet, the larger weight wins.
        internal static MaskRaster Rasterize(int size, Vector2[] uv, float[] weights, int[] triangles, int[] triangleIsland)
        {
            var r = new MaskRaster { Size = size, Value = new byte[size * size], Island = new ushort[size * size] };
            for (int t = 0; t + 2 < triangles.Length; t += 3)
            {
                int i0 = triangles[t], i1 = triangles[t + 1], i2 = triangles[t + 2];
                if (Outside(uv[i0]) || Outside(uv[i1]) || Outside(uv[i2])) { r.SkippedTriangles++; continue; }
                Vector2 a = uv[i0] * size, b = uv[i1] * size, c = uv[i2] * size;
                float area = (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);
                if (Mathf.Abs(area) < 1e-9f) continue;
                int island = Mathf.Min(triangleIsland[t / 3] + 1, 65535);
                int x0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.x, Mathf.Min(b.x, c.x))));
                int x1 = Mathf.Min(size - 1, Mathf.CeilToInt(Mathf.Max(a.x, Mathf.Max(b.x, c.x))));
                int y0 = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.y, Mathf.Min(b.y, c.y))));
                int y1 = Mathf.Min(size - 1, Mathf.CeilToInt(Mathf.Max(a.y, Mathf.Max(b.y, c.y))));
                float wa = weights[i0], wb = weights[i1], wc = weights[i2];
                for (int y = y0; y <= y1; y++)
                {
                    float py = y + 0.5f;
                    for (int x = x0; x <= x1; x++)
                    {
                        float px = x + 0.5f;
                        float l0 = ((b.x - px) * (c.y - py) - (b.y - py) * (c.x - px)) / area;
                        float l1 = ((c.x - px) * (a.y - py) - (c.y - py) * (a.x - px)) / area;
                        float l2 = 1f - l0 - l1;
                        if (l0 < -1e-4f || l1 < -1e-4f || l2 < -1e-4f) continue;
                        byte v = (byte)Mathf.RoundToInt(Mathf.Clamp01(l0 * wa + l1 * wb + l2 * wc) * 255f);
                        int index = y * size + x;
                        int existing = r.Island[index];
                        if (existing == 0) { r.Value[index] = v; r.Island[index] = (ushort)island; }
                        else
                        {
                            if (existing != island) r.Overlap = true;
                            if (v > r.Value[index]) { r.Value[index] = v; r.Island[index] = (ushort)island; }
                        }
                    }
                }
            }
            return r;
        }

        // The edges of the triangles (flat list) as thin lines in UV space on a transparent size x size picture, for showing a UV layout.
        // Row 0 is V 0 (like a texture). Points outside 0..1 are clipped; lines are 1 px wide.
        internal static Color32[] WirePixels(Vector2[] uv, int[] triangles, int size, Color32 color)
        {
            var pixels = new Color32[size * size];
            for (int t = 0; t + 2 < triangles.Length; t += 3)
                for (int k = 0; k < 3; k++)
                {
                    Vector2 a = uv[triangles[t + k]] * (size - 1), b = uv[triangles[t + (k + 1) % 3]] * (size - 1);
                    int steps = Mathf.Max(1, Mathf.CeilToInt(Mathf.Max(Mathf.Abs(b.x - a.x), Mathf.Abs(b.y - a.y))));
                    for (int s = 0; s <= steps; s++)
                    {
                        Vector2 p = Vector2.Lerp(a, b, s / (float)steps);
                        int x = Mathf.RoundToInt(p.x), y = Mathf.RoundToInt(p.y);
                        if (x >= 0 && y >= 0 && x < size && y < size) pixels[y * size + x] = color;
                    }
                }
            return pixels;
        }

        private static bool Outside(Vector2 uv)
        {
            return uv.x < -UvEpsilon || uv.x > 1f + UvEpsilon || uv.y < -UvEpsilon || uv.y > 1f + UvEpsilon;
        }

        // Hard edge: every drawn pixel becomes 0 or 255 (255 from the threshold up, 128 = 0.5).
        internal static void Threshold(MaskRaster r, byte threshold)
        {
            for (int i = 0; i < r.Value.Length; i++)
                if (r.Island[i] != 0) r.Value[i] = r.Value[i] >= threshold ? (byte)255 : (byte)0;
        }

        // Soft edge: a box blur of radius px (pixels), done per island: a pixel only averages pixels of its own island, so a
        // gradient never leaks across an island border into the next one. Horizontal pass, then vertical.
        internal static void Blur(MaskRaster r, int radius)
        {
            if (radius <= 0) return;
            int n = r.Size;
            var temp = new byte[r.Value.Length];
            var prefix = new int[n + 1];
            for (int y = 0; y < n; y++) BlurLine(r.Value, r.Island, temp, y * n, 1, n, radius, prefix);
            for (int x = 0; x < n; x++) BlurLine(temp, r.Island, r.Value, x, n, n, radius, prefix);
        }

        // One row or column: start, step. Splits the line into runs of the same island and averages inside each run.
        private static void BlurLine(byte[] src, ushort[] island, byte[] dst, int start, int step, int n, int radius, int[] prefix)
        {
            prefix[0] = 0;
            for (int i = 0; i < n; i++) prefix[i + 1] = prefix[i] + src[start + i * step];
            int runStart = 0;
            while (runStart < n)
            {
                ushort id = island[start + runStart * step];
                int runEnd = runStart;
                while (runEnd + 1 < n && island[start + (runEnd + 1) * step] == id) runEnd++;
                for (int i = runStart; i <= runEnd; i++)
                {
                    if (id == 0) { dst[start + i * step] = src[start + i * step]; continue; }
                    int lo = Mathf.Max(runStart, i - radius), hi = Mathf.Min(runEnd, i + radius);
                    int sum = prefix[hi + 1] - prefix[lo];
                    dst[start + i * step] = (byte)((sum + (hi - lo + 1) / 2) / (hi - lo + 1));
                }
                runStart = runEnd + 1;
            }
        }

        internal static void Invert(MaskRaster r)
        {
            for (int i = 0; i < r.Value.Length; i++)
                if (r.Island[i] != 0) r.Value[i] = (byte)(255 - r.Value[i]);
        }

        // Padding: spreads the drawn pixels outward, one pixel (4 neighbours) per step, for px steps. Only EMPTY pixels are
        // filled, so a pixel of another island is never changed and a spread can not jump over an island.
        internal static void Pad(MaskRaster r, int px)
        {
            if (px <= 0) return;
            int n = r.Size;
            var frontier = new List<int>();
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    int i = y * n + x;
                    if (r.Island[i] == 0) continue;
                    if ((x > 0 && r.Island[i - 1] == 0) || (x < n - 1 && r.Island[i + 1] == 0) || (y > 0 && r.Island[i - n] == 0) || (y < n - 1 && r.Island[i + n] == 0))
                        frontier.Add(i);
                }
            var next = new List<int>();
            for (int step = 0; step < px && frontier.Count > 0; step++)
            {
                next.Clear();
                foreach (int i in frontier)
                {
                    int x = i % n, y = i / n;
                    if (x > 0) Fill(r, i, i - 1, next);
                    if (x < n - 1) Fill(r, i, i + 1, next);
                    if (y > 0) Fill(r, i, i - n, next);
                    if (y < n - 1) Fill(r, i, i + n, next);
                }
                List<int> swap = frontier; frontier = next; next = swap;
            }
        }

        private static void Fill(MaskRaster r, int from, int to, List<int> next)
        {
            if (r.Island[to] != 0) return;
            r.Value[to] = r.Value[from];
            r.Island[to] = r.Island[from];
            next.Add(to);
        }

        // The finished picture as grayscale pixels (R = G = B = weight, alpha 255).
        internal static MaskPixels ToPixels(MaskRaster r)
        {
            var pixels = new MaskPixels { Width = r.Size, Height = r.Size, Data = new Color32[r.Value.Length] };
            for (int i = 0; i < r.Value.Length; i++)
            {
                byte v = r.Value[i];
                pixels.Data[i] = new Color32(v, v, v, 255);
            }
            return pixels;
        }

        // The whole chain in the order: draw, Edge (Soft blur / Hard threshold), painted pixels, invert, padding.
        // The painted layer (optional) comes before Invert, so Invert flips the painted pixels too; a painted pixel outside every
        // island counts as drawn (island 1) so Invert flips it and Padding does not overwrite it.
        internal static MaskRaster Make(int size, Vector2[] uv, float[] weights, int[] triangles, int[] triangleIsland,
            bool hard, int blurPx, bool invert, int padPx, byte[] paint = null, int paintSize = 0)
        {
            MaskRaster r = Rasterize(size, uv, weights, triangles, triangleIsland);
            if (hard) Threshold(r, 128); else Blur(r, blurPx);
            if (paint != null)
            {
                MaskPaintLayer.Combine(r, paint, paintSize);
                for (int i = 0; i < r.Value.Length; i++) if (r.Value[i] > 0 && r.Island[i] == 0) r.Island[i] = 1;
            }
            if (invert) Invert(r);
            Pad(r, padPx);
            return r;
        }
    }
}
#endif
