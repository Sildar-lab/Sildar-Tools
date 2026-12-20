using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ComponentTweak.Editor
{
    // The body map picture (plan ct-body-map-mannequin): two generic art mannequins (no male / female look) with clear gaps,
    // front (every body part) and back (Hair, Back, Lower back, Butt, Tail, Wings; the limbs again): tapered limbs split at
    // the joints by clear gaps, a smooth torso in three pieces, an egg-shaped head without a face. Front and back use the same sizes.
    // Parts are solid: grey = nothing on it (display only), green -> amber -> red = cost, blue = selected. Counts are
    // badges outside the figures with a thin leader line. Pairs (Boob, Butt, Ear) show as one part when they come from
    // one root bone. Every part and badge has a dark outline so it stands out from the background. Drawn with Painter2D
    // at its real pixel size (no scale transform, so lines and text stay sharp): the window picks a zoom (1 - MaxZoom)
    // from its free width and the shapes are rebuilt at that size. It never changes the avatar.
    internal sealed class BodyMapView : VisualElement
    {
        // Width / Height: the size at zoom 1.
        internal const float Width = 240f, Height = 174f, Scale = 0.54f;
        internal const float MaxZoom = 1.6f;
        // y 11: room above the bigger head and ears (dcain, 2026-11-11: head, ears and wings bigger).
        private static readonly Vector2 FrontOffset = new Vector2(60f, 11f), BackOffset = new Vector2(180f, 11f);
        // The head, hair, ears and horns are drawn bigger, around the top of the neck.
        private static readonly Vector2 HeadPivot = new Vector2(0, 38);
        private const float HeadGrow = 1.25f;
        // ... and then lifted, so the taller neck keeps its 4-unit gaps to the head and the chest (horn tips stay on the map).
        private const float HeadLift = 1.5f;
        // The dark outline around every part and badge (Sildar, 2026-11-26: make it pop). The overlay parts (Boob, Butt,
        // Wings) get a thicker one, so they stay apart from the part under them when both get the same cost color.
        private static Color Edge { get { return DarkTheme ? new Color(0f, 0f, 0f, 0.8f) : new Color(0f, 0f, 0f, 0.6f); } }
        private float EdgeWidth { get { return Mathf.Max(1f, 0.9f * zoom); } }
        private const float OverlayEdgeExtra = 0.5f;
        private const float BadgeRadius = 7f, BadgeGap = 15f, BadgeFont = 9f;
        private static readonly float[] Columns = { 10.5f, 109.5f, 130.5f, 229.5f }; // front L, front R, back L, back R

        private static readonly Color Empty = Hex(0x5F5E5A), Base = Hex(0x4A4945), Selected = Hex(0x378ADD);
        private static readonly Color Green = Hex(0x97C459), Amber = Hex(0xEF9F27), Red = Hex(0xE24B4A), Leader = Hex(0x888780);
        // The hover tip's background and the dot where a badge's leader line meets its part.
        private static readonly Color TipBg = new Color(0.1f, 0.1f, 0.1f, 0.92f), AnchorDot = new Color(0.83f, 0.82f, 0.78f);

        private sealed class Shape
        {
            public string name;      // a fixed part name; null with pairBase set; both null = base (not interactive)
            public string pairBase;  // "Boob", "Butt", "Ear": the name depends on root / left-right
            public string side;      // "L" / "R" for pairs
            public string extra;     // set: drawn only while that extra is shown
            public string coveredBy; // set: left out while that extra is shown (it would hide the shape)
            public bool back;
            public Vector2[] points; // screen space polygon

            public bool Contains(Vector2 p) { return Inside(points, p); }
        }

        // Even-odd polygon test (screen space).
        internal static bool Inside(Vector2[] points, Vector2 p)
        {
            bool inside = false;
            for (int i = 0, j = points.Length - 1; i < points.Length; j = i++)
                if ((points[i].y > p.y) != (points[j].y > p.y)
                    && p.x < (points[j].x - points[i].x) * (p.y - points[i].y) / (points[j].y - points[i].y) + points[i].x)
                    inside = !inside;
            return inside;
        }

        private sealed class Callout
        {
            public string part;
            public Vector2 anchor, badge;
            public bool left;
            public bool back;   // on the back figure (its badge goes in a back column)
            public Label label;
        }

        private readonly List<Shape> shapes = new List<Shape>();
        private readonly List<Callout> callouts = new List<Callout>();
        private BodyMapData data;
        private bool showColliders;
        private int metric; // 0 = collision checks, 1 = transforms
        private ICollection<string> hiddenExtras = new List<string>();
        private string hovered;
        private readonly Label tip;
        private float zoom = 1f;

        internal float Zoom { get { return zoom; } }
        // Badges grow half as fast as the figures, so the numbers stay small next to the bigger body.
        private float BadgeZoom { get { return 1f + (zoom - 1f) * 0.5f; } }
        private float BadgeR { get { return BadgeRadius * BadgeZoom; } }

        public Action<string> onClick;              // a click on a part that has something on it
        public Func<string, bool> isSelected;       // the part is selected (all its rows ticked)
        public Func<string, string> tipText;        // the hover tip text of a part

        public BodyMapView() : this(1f) { }

        public BodyMapView(float startZoom)
        {
            zoom = ClampZoom(startZoom);
            ApplySize();
            style.flexShrink = 0;
            BuildShapes();
            generateVisualContent += Draw;

            tip = new Label { pickingMode = PickingMode.Ignore };
            tip.style.position = Position.Absolute;
            tip.style.display = DisplayStyle.None;
            tip.style.fontSize = 11;
            tip.style.color = Color.white;
            tip.style.backgroundColor = TipBg;
            tip.style.paddingLeft = 6;
            tip.style.paddingRight = 6;
            tip.style.paddingTop = 3;
            tip.style.paddingBottom = 3;
            tip.style.borderTopLeftRadius = 3;
            tip.style.borderTopRightRadius = 3;
            tip.style.borderBottomLeftRadius = 3;
            tip.style.borderBottomRightRadius = 3;
            tip.style.whiteSpace = WhiteSpace.NoWrap;
            Add(tip);

            RegisterCallback<PointerMoveEvent>(e =>
            {
                string part = PartAt(e.localPosition);
                SetHovered(part);
                MoveTip(part, e.localPosition);
            });
            RegisterCallback<PointerLeaveEvent>(e =>
            {
                SetHovered(null);
                tip.style.display = DisplayStyle.None;
            });
            RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.button != 0)
                    return;
                string part = PartAt(e.localPosition);
                if (part != null && HasAny(part) && onClick != null)
                    onClick(part);
                e.StopPropagation();
            });
        }

        public void SetData(BodyMapData mapData, bool colliders, int costMetric, ICollection<string> hidden)
        {
            data = mapData;
            showColliders = colliders;
            metric = costMetric;
            hiddenExtras = hidden ?? new List<string>();
            LayoutCallouts();
            MarkDirtyRepaint();
        }

        internal static float ClampZoom(float z) { return float.IsNaN(z) ? 1f : Mathf.Clamp(z, 1f, MaxZoom); }

        // The window's free width picks the zoom; the shapes and badges are rebuilt at the new size.
        public void SetZoom(float newZoom)
        {
            newZoom = ClampZoom(newZoom);
            if (Mathf.Abs(newZoom - zoom) < 0.01f)
                return;
            zoom = newZoom;
            ApplySize();
            shapes.Clear();
            BuildShapes();
            LayoutCallouts();
            MarkDirtyRepaint();
        }

        private void ApplySize()
        {
            style.width = Width * zoom;
            style.height = Height * zoom;
        }

        private static Color Hex(int rgb) { return new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, 1f); }

        // ------------------------------------------------------------ the mannequins (figure-local units, plan v9)

        private void BuildShapes()
        {
            foreach (bool back in new[] { false, true })
            {
                // Seen from the front, local x < 0 is the character's right; seen from behind it is the character's left.
                string neg = back ? "L" : "R", pos = back ? "R" : "L";
                Func<Vector2[], Vector2[]> mirror = pts => pts.Select(p => new Vector2(-p.x, p.y)).Reverse().ToArray();
                Func<Vector2[], Vector2[]> head = pts => pts.Select(HeadPoint).ToArray();

                if (!back)
                {
                    // Cat-head ear (Sildar, 2026-11-28): a wide base, a sharp tip up and out, a near-straight outer edge and a
                    // softly hollow inner edge that runs into the top of the head.
                    Vector2[] ear = head(Path(P(-11, 17)).Quad(P(-13.5f, 9), P(-13.5f, 0)).Quad(P(-8, 4), P(-2, 9)).Points);
                    AddPair("Ear", neg, ear, back, BodyZones.Ears);
                    AddPair("Ear", pos, mirror(ear), back, BodyZones.Ears);
                    // Straight up, not leaning out (Sildar, 2026-11-24): a spike that narrows to its tip.
                    Vector2[] horn = head(Path(P(-9, 10)).Quad(P(-8.5f, 1), P(-6, -7)).Quad(P(-3.5f, 1), P(-3, 10)).Points);
                    Add(BodyZones.Horns, horn, back, BodyZones.Horns);
                    Add(BodyZones.Horns, mirror(horn), back, BodyZones.Horns);
                    Vector2[] elf = head(Path(P(-13, 20)).Quad(P(-26, 13), P(-30, 12)).Quad(P(-24, 20), P(-13, 28)).Points);
                    Add(BodyZones.ElfEars, elf, back, BodyZones.ElfEars);
                    Add(BodyZones.ElfEars, mirror(elf), back, BodyZones.ElfEars);
                }

                // Egg-shaped head, no face. On the back the hair covers it, so there it is only the base.
                Add(back ? null : "Head", head(Egg(0, 22, 12, 14)), back);
                if (back)
                    Add("Hair", head(Path(P(-13, 22)).Arc(P(0, 22), 13, 15, 180f, 360f).Line(P(12.5f, 33)).Quad(P(0, 36), P(-12.5f, 33)).Points), back);
                else // The front shows the hair too: a fringe on top of the head (same part as the back hair).
                    Add("Hair", head(Path(P(-13, 22)).Arc(P(0, 22), 13, 15, 180f, 360f).Line(P(10, 15)).Quad(P(0, 11), P(-10, 15)).Points), back);
                // Head bottom at 34 (after the lift), neck 38 - 45.5 (about 4 px tall, Sildar 2026-11-24), chest top at 49.5:
                // 4-unit gaps on both sides.
                Add(back ? null : "Neck", RoundRect(-5, 38f, 10, 7.5f, 2.5f), back);
                // One smooth torso in three pieces split by clear gaps: chest (back), waist (spine / lower back), pelvis (hip).
                Vector2[] chest = Path(P(-14, 49.5f)).Line(P(14, 49.5f)).Cubic(P(21, 49.5f), P(25, 52.5f), P(25.5f, 58)).Cubic(P(26, 70), P(21, 88), P(17.5f, 97))
                    .Line(P(-17.5f, 97)).Cubic(P(-21, 88), P(-26, 70), P(-25.5f, 58)).Cubic(P(-25, 52.5f), P(-21, 49.5f), P(-14, 49.5f)).Points;
                Add(back ? "Back" : "Chest", chest, back);
                Vector2[] waist = Path(P(-16.5f, 101)).Line(P(16.5f, 101)).Cubic(P(15, 108), P(15, 116), P(17.5f, 124))
                    .Line(P(-17.5f, 124)).Cubic(P(-15, 116), P(-15, 108), P(-16.5f, 101)).Points;
                Add(back ? "Lower back" : "Spine", waist, back);
                Vector2[] hip = Path(P(-18.5f, 128)).Line(P(18.5f, 128)).Cubic(P(22, 134), P(24, 144), P(23, 152)).Cubic(P(21, 160), P(10, 167), P(0, 168))
                    .Cubic(P(-10, 167), P(-21, 160), P(-23, 152)).Cubic(P(-24, 144), P(-22, 134), P(-18.5f, 128)).Points;
                Add(back ? null : "Hip", hip, back);
                if (!back)
                {
                    // Same Boob shape as before, 4 units higher on the chest (Sildar, 2026-11-24).
                    Vector2[] boob = Path(P(-4, 58)).Cubic(P(-10, 56), P(-18, 59), P(-22, 68)).Cubic(P(-25, 76), P(-21, 83), P(-14, 84))
                        .Cubic(P(-7, 85), P(-3, 81), P(-2, 76)).Cubic(P(-1, 69), P(-2, 62), P(-4, 58)).Points;
                    AddPair("Boob", neg, boob, back);
                    AddPair("Boob", pos, mirror(boob), back);
                }
                else
                {
                    Vector2[] butt = Path(P(-1, 133)).Cubic(P(-8, 131), P(-19, 133), P(-22, 144)).Cubic(P(-24, 157), P(-15, 165), P(-6, 163))
                        .Cubic(P(-2, 161), P(-1, 156), P(-1, 147)).Points;
                    AddPair("Butt", neg, butt, back);
                    AddPair("Butt", pos, mirror(butt), back);
                }

                foreach (float s in new[] { -1f, 1f })
                {
                    string side = s < 0 ? neg : pos;
                    // Art-mannequin limbs: each piece narrows toward the next joint, split from it by a clear gap of 4 units
                    // (the same as the torso gaps). Only parts are drawn: no joint balls without a part (Sildar, 2026-11-24);
                    // the shoulder ball is the Shoulder part. Part names follow the bones: Elbow = forearm, Wrist = hand,
                    // Knee = shin. Limbs about 25% thicker than the first draft (Sildar, 2026-11-24).
                    // On the back the wings cover the shoulder ball: it is left out there while Wings show (the front has it).
                    Add("Shoulder " + side, Circle(s * 34, 52, 6.5f), back, null, back ? BodyZones.Wings : null);
                    Add("Arm " + side, Taper(P(s * 37.5f, 69), P(s * 39, 96), 6.8f, 5f), back);
                    Add("Elbow " + side, Taper(P(s * 40, 110.5f), P(s * 41.5f, 143), 5.3f, 3.8f), back);
                    Add("Wrist " + side, Ellipse(s * 42, 159, 6.5f, 8f), back);
                    Add("Leg " + side, Taper(P(s * 13, 180), P(s * 14, 226), 11.5f, 8.5f), back);
                    Add("Knee " + side, Taper(P(s * 14, 246.5f), P(s * 14.5f, 282), 7.8f, 5f), back);
                    Add("Foot " + side, Ellipse(s * 15, 295.8f, 8.5f, 4.8f), back);
                }

                if (back)
                {
                    // Wings grow from the shoulder blades, drawn in front of the back and the arms (Sildar, 2026-11-26: wings
                    // at the front): a leading edge up to a tip above the shoulder, three feathers.
                    Vector2[] wing = Path(P(-4, 58)).Cubic(P(-20, 40), P(-40, 30), P(-58, 32)).Quad(P(-58, 50), P(-50, 58))
                        .Quad(P(-50, 70), P(-38, 72)).Quad(P(-34, 84), P(-22, 84)).Quad(P(-12, 86), P(-4, 76)).Points;
                    Add(BodyZones.Wings, wing, back, BodyZones.Wings);
                    Add(BodyZones.Wings, mirror(wing), back, BodyZones.Wings);
                    // The tail starts above the butt, at the top of the hip (Sildar, 2026-11-26), runs out over the butt's top
                    // corner (the butt stays clickable) and curls down and up on the right.
                    Add(BodyZones.Tail, Stroke(P(3, 129), P(28, 128), P(46, 196), P(56, 166), 7), back, BodyZones.Tail);
                }
            }
        }

        private static Vector2 P(float x, float y) { return new Vector2(x, y); }

        // A point scaled by k around a pivot (figure-local units).
        private static Vector2 Grow(Vector2 p, Vector2 pivot, float k) { return pivot + (p - pivot) * k; }

        // A head point (head, hair, ears, horns): grown around the top of the neck, then lifted.
        internal static Vector2 HeadPoint(Vector2 p) { return Grow(p, HeadPivot, HeadGrow) - new Vector2(0f, HeadLift); }

        private static Vector3 HeadAnchor(float x, float y, float figure)
        {
            Vector2 p = HeadPoint(new Vector2(x, y));
            return new Vector3(p.x, p.y, figure);
        }

        // Parts drawn on top of another part (Boob over Chest, Butt over the back hip, Wings over Back): they get the dark edge.
        internal static bool IsOverlay(string pairBase, string name)
        {
            return pairBase == "Boob" || pairBase == "Butt" || name == BodyZones.Wings;
        }

        private void Add(string name, Vector2[] local, bool back, string extra = null, string coveredBy = null)
        {
            shapes.Add(new Shape { name = name, back = back, extra = extra, coveredBy = coveredBy, points = ToScreen(local, back) });
        }

        private void AddPair(string pairBase, string side, Vector2[] local, bool back, string extra = null)
        {
            shapes.Add(new Shape { pairBase = pairBase, side = side, back = back, extra = extra, points = ToScreen(local, back) });
        }

        private Vector2[] ToScreen(Vector2[] local, bool back)
        {
            Vector2 offset = back ? BackOffset : FrontOffset;
            float z = zoom;
            return local.Select(p => (offset + p * Scale) * z).ToArray();
        }

        // ------------------------------------------------------------ shape builders (figure-local units)

        private sealed class PathBuilder
        {
            private readonly List<Vector2> pts = new List<Vector2>();
            public PathBuilder(Vector2 start) { pts.Add(start); }
            private Vector2 Last { get { return pts[pts.Count - 1]; } }
            public Vector2[] Points { get { return pts.ToArray(); } }

            public PathBuilder Line(Vector2 to) { pts.Add(to); return this; }

            public PathBuilder Quad(Vector2 c, Vector2 to)
            {
                Vector2 a = Last;
                for (int i = 1; i <= 8; i++)
                {
                    float t = i / 8f, u = 1f - t;
                    pts.Add(u * u * a + 2f * u * t * c + t * t * to);
                }
                return this;
            }

            public PathBuilder Cubic(Vector2 c1, Vector2 c2, Vector2 to)
            {
                Vector2 a = Last;
                for (int i = 1; i <= 8; i++)
                {
                    float t = i / 8f, u = 1f - t;
                    pts.Add(u * u * u * a + 3f * u * u * t * c1 + 3f * u * t * t * c2 + t * t * t * to);
                }
                return this;
            }

            // An arc around a center, from one angle to another (degrees, 0 = +x, 90 = +y down).
            public PathBuilder Arc(Vector2 center, float r, float from, float to) { return Arc(center, r, r, from, to); }

            // The same on an ellipse with radii rx, ry.
            public PathBuilder Arc(Vector2 center, float rx, float ry, float from, float to)
            {
                for (int i = 1; i <= 12; i++)
                {
                    float a = Mathf.Deg2Rad * Mathf.Lerp(from, to, i / 12f);
                    pts.Add(center + new Vector2(Mathf.Cos(a) * rx, Mathf.Sin(a) * ry));
                }
                return this;
            }
        }

        private static PathBuilder Path(Vector2 start) { return new PathBuilder(start); }

        private static Vector2[] Circle(float cx, float cy, float r) { return Ellipse(cx, cy, r, r); }

        private static Vector2[] Ellipse(float cx, float cy, float rx, float ry)
        {
            var pts = new Vector2[28];
            for (int i = 0; i < pts.Length; i++)
            {
                float a = Mathf.PI * 2f * i / pts.Length;
                pts[i] = P(cx + Mathf.Cos(a) * rx, cy + Mathf.Sin(a) * ry);
            }
            return pts;
        }

        private static Vector2[] RoundRect(float x, float y, float w, float h, float r)
        {
            return Path(P(x + r, y)).Line(P(x + w - r, y)).Arc(P(x + w - r, y + r), r, 270f, 360f)
                .Line(P(x + w, y + h - r)).Arc(P(x + w - r, y + h - r), r, 0f, 90f)
                .Line(P(x + r, y + h)).Arc(P(x + r, y + h - r), r, 90f, 180f)
                .Line(P(x, y + r)).Arc(P(x + r, y + r), r, 180f, 270f).Points;
        }

        // An egg: an ellipse whose lower half narrows toward the bottom (the head; no face).
        private static Vector2[] Egg(float cx, float cy, float rx, float ry)
        {
            var pts = new Vector2[32];
            for (int i = 0; i < pts.Length; i++)
            {
                float a = Mathf.PI * 2f * i / pts.Length, s = Mathf.Sin(a);
                pts[i] = P(cx + Mathf.Cos(a) * rx * (1f - 0.22f * Mathf.Max(0f, s)), cy + s * ry);
            }
            return pts;
        }

        // A limb piece from a to b with radius ra at a and rb at b and round ends (the hull of the two end circles).
        private static Vector2[] Taper(Vector2 a, Vector2 b, float ra, float rb)
        {
            Vector2 d = b - a;
            float u = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
            float beta = Mathf.Acos(Mathf.Clamp((ra - rb) / d.magnitude, -1f, 1f)) * Mathf.Rad2Deg;
            var path = Path(a + Dir(u + beta) * ra);
            path.Line(b + Dir(u + beta) * rb);
            path.Arc(b, rb, u + beta, u - beta);
            path.Line(a + Dir(u - beta) * ra);
            path.Arc(a, ra, u - beta, u + beta - 360f);
            return path.Points;
        }

        private static Vector2 Dir(float degrees)
        {
            float r = degrees * Mathf.Deg2Rad;
            return new Vector2(Mathf.Cos(r), Mathf.Sin(r));
        }

        // A cubic curve drawn as a stroke of constant width with round caps (the tail).
        private static Vector2[] Stroke(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, float width)
        {
            float r = width / 2f;
            const int steps = 32;
            var left = new List<Vector2>();
            var right = new List<Vector2>();
            Vector2 startDir = Vector2.right, endDir = Vector2.right;
            for (int i = 0; i <= steps; i++)
            {
                float t = (float)i / steps, u = 1f - t;
                Vector2 c = u * u * u * p0 + 3f * u * u * t * p1 + 3f * u * t * t * p2 + t * t * t * p3;
                Vector2 d = (3f * u * u * (p1 - p0) + 6f * u * t * (p2 - p1) + 3f * t * t * (p3 - p2)).normalized;
                Vector2 n = new Vector2(-d.y, d.x);
                left.Add(c + n * r);
                right.Add(c - n * r);
                if (i == 0) startDir = d;
                if (i == steps) endDir = d;
            }
            var pts = new List<Vector2>(left);
            float endAngle = Mathf.Atan2(endDir.y, endDir.x) * Mathf.Rad2Deg;
            for (int i = 1; i < 8; i++)
            {
                float a = Mathf.Deg2Rad * (endAngle + 90f - 180f * i / 8f);
                pts.Add(p3 + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r);
            }
            for (int i = right.Count - 1; i >= 0; i--)
                pts.Add(right[i]);
            float startAngle = Mathf.Atan2(startDir.y, startDir.x) * Mathf.Rad2Deg;
            for (int i = 1; i < 8; i++)
            {
                float a = Mathf.Deg2Rad * (startAngle - 90f - 180f * i / 8f);
                pts.Add(p0 + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r);
            }
            return pts.ToArray();
        }

        // ------------------------------------------------------------ data

        private System.Collections.IDictionary Parts
        {
            get { return data == null ? null : showColliders ? (System.Collections.IDictionary)data.colliders : data.physBones; }
        }

        private bool Merged(string pairBase)
        {
            if (data == null)
                return false;
            return showColliders ? BodyZones.IsMerged(data.colliders, pairBase) : BodyZones.IsMerged(data.physBones, pairBase);
        }

        private string NameOf(Shape s)
        {
            if (s.pairBase == null)
                return s.name;
            if (Merged(s.pairBase))
                foreach (string[] pair in BodyZones.Pairs)
                    if (pair[0] == s.pairBase)
                        return pair[1];
            return s.pairBase + " " + s.side;
        }

        private bool Visible(Shape s)
        {
            if (s.coveredBy != null && ExtraShown(s.coveredBy))
                return false;
            return s.extra == null || ExtraShown(s.extra);
        }

        private bool ExtraShown(string extra)
        {
            return data != null && data.extrasPresent.Contains(extra) && !hiddenExtras.Contains(extra);
        }

        private int Count(string part)
        {
            if (data == null || part == null)
                return 0;
            return showColliders ? data.ColliderCount(part) : data.PhysBoneCount(part);
        }

        // Something is on the part: a PhysBone or a collider (a part with colliders only is clickable too; its number
        // badge counts PhysBones, so it has none).
        private bool HasAny(string part)
        {
            return data != null && part != null && data.PhysBoneCount(part) + data.ColliderCount(part) > 0;
        }

        private int Cost(string part)
        {
            if (data == null || part == null)
                return 0;
            if (showColliders)
                return data.ColliderCount(part);
            return metric == 1 ? data.Transforms(part) : data.Checks(part);
        }

        private int MaxCost()
        {
            int max = 0;
            System.Collections.IDictionary parts = Parts;
            if (parts != null)
                foreach (string part in parts.Keys)
                    max = Mathf.Max(max, Cost(part));
            return max;
        }

        // Green when cheap, amber in the middle, red for the most expensive parts.
        private Color CostColor(string part, int maxCost)
        {
            float t = maxCost > 0 ? (float)Cost(part) / maxCost : 0f;
            return t < 0.06f ? Green : t < 0.5f ? Amber : Red;
        }

        private Color FillOf(string part, int maxCost)
        {
            if (part == null)
                return Base;
            Color c = !HasAny(part) ? Empty : (isSelected != null && isSelected(part) ? Selected : CostColor(part, maxCost));
            if (part == hovered)
                c = Hover(c);
            return c;
        }

        // Hover: lighter on the dark theme, darker on the light theme (white vanished on the light grey background).
        private static bool DarkTheme { get { return UnityEditor.EditorGUIUtility.isProSkin; } }
        private static Color Hover(Color c) { return DarkTheme ? Color.Lerp(c, Color.white, 0.3f) : Color.Lerp(c, Color.black, 0.25f); }
        private static Color HotLeader { get { return DarkTheme ? Color.white : new Color(0.12f, 0.12f, 0.12f); } }

        // The visible parts' shapes (screen space) with the name they have now (pairs merged or L / R); for the tests.
        internal List<KeyValuePair<string, Vector2[]>> VisibleShapes()
        {
            return shapes.Where(s => NameOf(s) != null && Visible(s))
                .Select(s => new KeyValuePair<string, Vector2[]>(NameOf(s), s.points)).ToList();
        }

        internal string PartAt(Vector2 local)
        {
            foreach (Callout c in callouts)
                if ((local - c.badge).sqrMagnitude <= (BadgeR + 1f) * (BadgeR + 1f))
                    return c.part;
            for (int i = shapes.Count - 1; i >= 0; i--)
            {
                Shape s = shapes[i];
                string name = NameOf(s);
                if (name != null && Visible(s) && s.Contains(local))
                    return name;
            }
            return null;
        }

        private void SetHovered(string part)
        {
            if (part == hovered)
                return;
            hovered = part;
            MarkDirtyRepaint();
        }

        // The tip next to the mouse (12 px right and below); it flips to the other side near the right or bottom edge.
        private void MoveTip(string part, Vector2 mouse)
        {
            string text = part != null && tipText != null ? tipText(part) : null;
            if (string.IsNullOrEmpty(text))
            {
                tip.style.display = DisplayStyle.None;
                return;
            }
            tip.text = text;
            tip.style.display = DisplayStyle.Flex;
            tip.BringToFront();
            float w = float.IsNaN(tip.resolvedStyle.width) || tip.resolvedStyle.width < 1f ? 130f : tip.resolvedStyle.width;
            float h = float.IsNaN(tip.resolvedStyle.height) || tip.resolvedStyle.height < 1f ? 34f : tip.resolvedStyle.height;
            float x = mouse.x + 12f, y = mouse.y + 12f;
            if (x + w > Width * zoom)
                x = mouse.x - w - 8f;
            if (y + h > Height * zoom)
                y = mouse.y - h - 8f;
            tip.style.left = Mathf.Max(0f, x);
            tip.style.top = Mathf.Max(0f, y);
        }

        // ------------------------------------------------------------ callouts

        // Where a part's leader line ends (figure-local) and on which figure. Parts not listed use their first shape's center.
        private static readonly Dictionary<string, Vector3> Anchors = new Dictionary<string, Vector3>
        {
            // x, y, figure (0 = front, 1 = back)
            { "Hair", HeadAnchor(0, 30, 1) }, { BodyZones.Ears, HeadAnchor(-11, 4, 0) },
            { "Ear R", HeadAnchor(-11, 4, 0) }, { "Ear L", HeadAnchor(11, 4, 0) },
            { BodyZones.ElfEars, HeadAnchor(-24, 18, 0) }, { BodyZones.Horns, HeadAnchor(-6, 2, 0) },
            { "Boobs", new Vector3(0, 72, 0) }, { "Boob R", new Vector3(-13, 72, 0) }, { "Boob L", new Vector3(13, 72, 0) },
            { "Chest", new Vector3(0, 54, 0) }, { "Spine", new Vector3(0, 112, 0) }, { "Hip", new Vector3(0, 148, 0) },
            { "Back", new Vector3(0, 72, 1) }, { "Lower back", new Vector3(0, 112, 1) }, { BodyZones.Wings, new Vector3(-22, 66, 1) },
            { "Butt", new Vector3(0, 150, 1) }, { "Butt L", new Vector3(-12, 150, 1) }, { "Butt R", new Vector3(12, 150, 1) },
            { BodyZones.Tail, new Vector3(50, 176, 1) }, { "Head", HeadAnchor(0, 21, 0) }, { "Neck", new Vector3(0, 41.5f, 0) }
        };

        // Where a part's leader line ends (screen space) and whether it is on the back figure.
        internal bool TryAnchor(string part, out Vector2 anchor, out bool back)
        {
            Vector3 known;
            if (Anchors.TryGetValue(part, out known))
            {
                back = known.z > 0.5f;
                anchor = ((back ? BackOffset : FrontOffset) + new Vector2(known.x, known.y) * Scale) * zoom;
                return true;
            }
            Shape first = shapes.FirstOrDefault(s => NameOf(s) == part && !s.back) ?? shapes.FirstOrDefault(s => NameOf(s) == part);
            if (first == null)
            {
                anchor = Vector2.zero;
                back = false;
                return false;
            }
            back = first.back;
            anchor = first.points.Aggregate(Vector2.zero, (a, b) => a + b) / first.points.Length;
            return true;
        }

        private void LayoutCallouts()
        {
            foreach (Callout c in callouts)
                if (c.label != null)
                    c.label.RemoveFromHierarchy();
            callouts.Clear();
            System.Collections.IDictionary parts = Parts;
            if (parts == null)
                return;
            foreach (string part in parts.Keys)
            {
                if (Count(part) == 0)
                    continue;
                Vector2 anchor;
                bool back;
                if (!TryAnchor(part, out anchor, out back))
                    continue;
                if (BodyZones.Extras.Contains(part) && (!data.extrasPresent.Contains(part) || hiddenExtras.Contains(part)))
                    continue;
                if ((part == "Ear L" || part == "Ear R") && hiddenExtras.Contains(BodyZones.Ears))
                    continue;
                float center = (back ? BackOffset : FrontOffset).x * zoom;
                callouts.Add(new Callout { part = part, anchor = anchor, left = anchor.x <= center + 0.01f, back = back });
            }
            float r = BadgeR, bz = BadgeZoom;
            for (int column = 0; column < 4; column++)
            {
                bool back = column >= 2, left = column % 2 == 0;
                List<Callout> list = callouts.Where(c => c.back == back && c.left == left).OrderBy(c => c.anchor.y).ToList();
                float last = -100f;
                foreach (Callout c in list)
                {
                    float y = Mathf.Max(c.anchor.y, last + BadgeGap * bz, r + 1f);
                    c.badge = new Vector2(Columns[column] * zoom, y);
                    last = y;
                }
                float overflow = last - (Height * zoom - r - 1f);
                if (overflow > 0f)
                    foreach (Callout c in list)
                        c.badge = new Vector2(c.badge.x, Mathf.Max(r + 1f, c.badge.y - overflow));
            }
            foreach (Callout c in callouts)
            {
                var label = new Label(Count(c.part).ToString()) { pickingMode = PickingMode.Ignore };
                label.style.position = Position.Absolute;
                label.style.left = c.badge.x - 9f * bz;
                label.style.top = c.badge.y - 7f * bz;
                label.style.width = 18f * bz;
                label.style.height = 14f * bz;
                label.style.unityTextAlign = TextAnchor.MiddleCenter;
                label.style.fontSize = Mathf.Round(BadgeFont * bz);
                label.style.unityFontStyleAndWeight = FontStyle.Bold;
                label.style.color = Color.white;
                label.style.paddingLeft = 0;
                label.style.paddingRight = 0;
                label.style.marginLeft = 0;
                label.style.marginTop = 0;
                Add(label);
                c.label = label;
            }
        }

        // ------------------------------------------------------------ drawing

        private void Draw(MeshGenerationContext ctx)
        {
            Painter2D p = ctx.painter2D;
            int maxCost = MaxCost();
            Color edgeColor = Edge;
            float edgeWidth = EdgeWidth;
            foreach (Shape s in shapes)
            {
                if (!Visible(s))
                    continue;
                p.BeginPath();
                p.MoveTo(s.points[0]);
                for (int i = 1; i < s.points.Length; i++)
                    p.LineTo(s.points[i]);
                p.ClosePath();
                p.fillColor = FillOf(NameOf(s), maxCost);
                p.Fill();
                p.strokeColor = edgeColor;
                p.lineWidth = IsOverlay(s.pairBase, s.name) ? edgeWidth + OverlayEdgeExtra : edgeWidth;
                p.lineJoin = LineJoin.Round;
                p.Stroke();
            }

            float r = BadgeR;
            foreach (Callout c in callouts)
            {
                bool hot = c.part == hovered;
                float edge = c.left ? c.badge.x + r : c.badge.x - r;
                p.BeginPath();
                p.MoveTo(new Vector2(edge, c.badge.y));
                p.LineTo(c.anchor);
                p.strokeColor = hot ? HotLeader : Leader;
                p.lineWidth = hot ? 1.5f : 1f;
                p.Stroke();

                p.BeginPath();
                p.Arc(c.anchor, 1.25f * BadgeZoom, 0f, 360f);
                p.fillColor = AnchorDot;
                p.Fill();

                Color fill = isSelected != null && isSelected(c.part) ? Selected : CostColor(c.part, maxCost);
                if (hot)
                    fill = Hover(fill);
                p.BeginPath();
                p.Arc(c.badge, r, 0f, 360f);
                p.fillColor = fill;
                p.Fill();
                p.strokeColor = edgeColor;
                p.lineWidth = edgeWidth;
                p.Stroke();
            }
        }
    }
}
