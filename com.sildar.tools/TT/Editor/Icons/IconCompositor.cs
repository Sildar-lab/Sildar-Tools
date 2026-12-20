using System;
using System.Collections.Generic;
using UnityEngine;

namespace Sildar.ToggleTweak.Editor
{
    // Icon Maker layers and compositor: IconLayer (serializable recipe layer) and IconCompositor (photo + layer stack ->
    // one 256 picture, alpha kept, first layer at the bottom).
    public enum IconLayerKind { Photo, Ring, Disc, Arrow, Image }
    // What an Image layer shows (its pixels are rebuilt from these fields, they are not saved).
    public enum IconOverlayKind { Symbol, ArrowPicture, MovementLines, Text, OffSlash, ColorWheel, CornerPicture }
    // Where a corner picture sits.
    public enum IconCorner { BottomRight, BottomLeft, TopRight, TopLeft }
    // The shape a Photo layer is cut to (None = as shot).
    public enum IconPhotoShape { None, Circle, Rounded, Square }

    // One layer of an icon recipe. Positions are 0..1 of the picture (0,0 = bottom left), sizes are fractions of the
    // picture width, so the same recipe works at any output size. Only the fields of its kind are used.
    [Serializable]
    public class IconLayer
    {
        public IconLayerKind kind = IconLayerKind.Photo;
        public bool enabled = true;
        public Color color = Color.white;

        // Photo look.
        public float brightness;
        public float contrast = 1f;
        public float hue;
        public float saturation = 1f;
        public Color tint = Color.white;
        public float tintAmount;
        public bool blackWhite;
        public bool silhouette;
        public int outlinePixels;
        public Color outlineColor = Color.white;
        public float outlineSoftness;

        // Shapes: Ring / Disc use center + radius (+ width for a ring); Arrow uses from -> to + width.
        public Vector2 center = new Vector2(0.5f, 0.5f);
        public float radius = 0.45f;
        public float width = 0.04f;
        public Vector2 from = new Vector2(0.5f, 0.2f);
        public Vector2 to = new Vector2(0.5f, 0.8f);

        // Image layer (a prepared overlay such as a symbol or text): its pixels, size, and where it sits.
        [NonSerialized] public Color32[] pixels;
        public int pixelsWidth;
        public int pixelsHeight;
        public float scale = 1f;
        // What the Image layer shows, so its pixels can be rebuilt after loading.
        public IconOverlayKind overlay = IconOverlayKind.Symbol;
        public string symbol = "star";
        public string text = "Text";
        public float angle;
        public bool bothWays;
        public bool bold;

        // Photo shape: the photo cut to a circle, rounded square or square (a small margin left for the shadow), and a
        // soft dark shadow under it. The defaults change nothing, so older recipes look as before.
        public IconPhotoShape shape = IconPhotoShape.None;
        public bool shadowUnder;

        // Corner picture (Image layer): any picked texture, only read, drawn small in one corner.
        public Texture2D picture;
        public IconCorner corner = IconCorner.BottomRight;

        public IconLayer Clone() { return (IconLayer)MemberwiseClone(); }
    }

    // Icon Maker compositor: the photo plus a layer stack -> one square picture, alpha kept. Layers are drawn in list
    // order, the first at the bottom. The Photo layer's look is applied to the studio shot; a recipe has at most one
    // Photo layer in use (the first enabled one), the other kinds draw over or under it by their place in the list.
    internal static class IconCompositor
    {
        public const int OutputSize = 256;

        public static Color32[] Compose(Color32[] photo, int photoSize, IList<IconLayer> layers, int size = OutputSize)
        {
            var canvas = new Color32[size * size];
            bool photoUsed = false;
            if (layers != null)
                foreach (IconLayer l in layers)
                {
                    if (l == null || !l.enabled) continue;
                    switch (l.kind)
                    {
                        case IconLayerKind.Photo:
                            if (photoUsed || photo == null) break;
                            photoUsed = true;
                            DrawOver(canvas, size, ApplyPhoto(IconImageOps.Resize(photo, photoSize, photoSize, size, size), size, l));
                            break;
                        case IconLayerKind.Ring:
                            IconRaster.StrokeCircle(canvas, size, size, l.center * size, l.radius * size, l.width * size, ToColor32(l.color));
                            break;
                        case IconLayerKind.Disc:
                            IconRaster.FillCircle(canvas, size, size, l.center * size, l.radius * size, ToColor32(l.color));
                            break;
                        case IconLayerKind.Arrow:
                            IconRaster.Arrow(canvas, size, size, l.from * size, l.to * size, l.width * size,
                                l.width * size * 3f, l.width * size * 3f, ToColor32(l.color));
                            break;
                        case IconLayerKind.Image:
                            DrawImage(canvas, size, l);
                            break;
                    }
                }
            return canvas;
        }

        // A Range picture: `min` on one side of the cut, `max` on the other (diagonal: min top left; side by side: min on
        // the left), with a 2 px see-through gap between them. Both are size x size.
        public static Color32[] Split(Color32[] min, Color32[] max, int size, IconSplit style)
        {
            var result = new Color32[size * size];
            float gap = Mathf.Max(1f, size / 128f);
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    // Signed distance in pixels from the cut: negative = min side.
                    float d = style == IconSplit.Diagonal ? (x - y) / 1.41421356f : x + 0.5f - size * 0.5f;
                    int i = y * size + x;
                    if (Mathf.Abs(d) < gap) result[i] = default(Color32);
                    else result[i] = d < 0f ? min[i] : max[i];
                }
            return result;
        }

        public static Color32[] ApplyPhoto(Color32[] px, int size, IconLayer l)
        {
            // A Photo layer with no colour change (the default) skips the per-pixel pass: it ran on every drag frame.
            bool neutral = l.brightness == 0f && l.contrast == 1f && Mathf.Repeat(l.hue, 360f) == 0f && l.saturation == 1f
                && l.tintAmount == 0f && !l.blackWhite;
            Color32[] r = neutral ? px : IconImageOps.Adjust(px, l.brightness, l.contrast, l.hue, l.saturation, l.tint, l.tintAmount, l.blackWhite);
            if (l.silhouette) r = IconImageOps.Silhouette(r, ToColor32(l.color));
            // Cut before the outline, so the outline follows the shape's edge.
            if (l.shape != IconPhotoShape.None) r = IconImageOps.CutToShape(r, size, l.shape);
            // outlinePixels is in pixels of the saved 256 px icon: scaled to this size, so the preview shows it as saved.
            if (l.outlinePixels > 0)
                r = IconImageOps.Outline(r, size, size, ToColor32(l.outlineColor),
                    Mathf.Max(1, Mathf.RoundToInt(l.outlinePixels * size / (float)OutputSize)), l.outlineSoftness);
            if (l.shadowUnder) r = IconImageOps.ShadowUnder(r, size);
            return r;
        }

        static void DrawOver(Color32[] canvas, int size, Color32[] layer)
        {
            for (int i = 0; i < canvas.Length; i++) canvas[i] = IconImageOps.Over(layer[i], canvas[i]);
        }

        // Image layer: centred on `center`, scaled by `scale` (1 = its own pixel size relative to a 256 picture).
        static void DrawImage(Color32[] canvas, int size, IconLayer l)
        {
            if (l.pixels == null || l.pixelsWidth < 1 || l.pixelsHeight < 1) return;
            int w = Mathf.Max(1, Mathf.RoundToInt(l.pixelsWidth * l.scale * size / OutputSize));
            int h = Mathf.Max(1, Mathf.RoundToInt(l.pixelsHeight * l.scale * size / OutputSize));
            Color32[] px = IconImageOps.Resize(l.pixels, l.pixelsWidth, l.pixelsHeight, w, h);
            int ox = Mathf.RoundToInt(l.center.x * size - w * 0.5f), oy = Mathf.RoundToInt(l.center.y * size - h * 0.5f);
            for (int y = 0; y < h; y++)
            {
                int cy = oy + y;
                if (cy < 0 || cy >= size) continue;
                for (int x = 0; x < w; x++)
                {
                    int cx = ox + x;
                    if (cx < 0 || cx >= size) continue;
                    canvas[cy * size + cx] = IconImageOps.Over(px[y * w + x], canvas[cy * size + cx]);
                }
            }
        }

        static Color32 ToColor32(Color c) => c;
    }
}
