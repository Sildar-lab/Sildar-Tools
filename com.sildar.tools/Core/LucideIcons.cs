using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak
{
    // Lucide icons (lucide.dev, ISC licence, see THIRD-PARTY-NOTICES.md) drawn with Painter2D. The path data is generated
    // by docs/dev/lucide_to_cs.py into LucideIconData.cs (LucideIcons.Data). Lucide icons are strokes: 2 px lines on a
    // 24 x 24 grid with round caps, so the line width scales with the icon size (2 * size / 24).
    internal static partial class LucideIcons
    {
        internal const float Grid = 24f;

        private enum Op : byte { Move, Line, Curve, Close }

        private struct Cmd
        {
            public Op Op;
            public float A, B, C, D, E, F;
        }

        private static readonly Dictionary<string, Cmd[]> Parsed = new Dictionary<string, Cmd[]>();

        internal static IEnumerable<string> Names => Data.Keys;

        internal static bool Has(string name) => !string.IsNullOrEmpty(name) && Data.ContainsKey(name);

        // The icon colour of the open theme: light grey in the dark theme, dark grey in the light theme.
        internal static Color ThemeColor() => EditorGUIUtility.isProSkin ? new Color(0.82f, 0.82f, 0.82f) : new Color(0.15f, 0.15f, 0.15f);

        // A size x size element that draws the icon. color is read on every paint (null = ThemeColor), so a theme switch
        // or a hover tint needs no rebuild. Returns null for an unknown name: the caller keeps its Unity icon or text.
        internal static VisualElement Make(string name, float size = 14f, Func<Color> color = null)
        {
            Cmd[] cmds = Get(name);
            if (cmds == null)
                return null;
            var e = new VisualElement { pickingMode = PickingMode.Ignore };
            e.style.width = size;
            e.style.height = size;
            e.style.flexShrink = 0;
            e.generateVisualContent += ctx => Paint(ctx, cmds, e.contentRect.width, color != null ? color() : ThemeColor());
            return e;
        }

        private static void Paint(MeshGenerationContext ctx, Cmd[] cmds, float size, Color color)
        {
            if (size <= 0f)
                return;
            float s = size / Grid;
            Painter2D p = ctx.painter2D;
            p.lineWidth = 2f * s;
            p.lineCap = LineCap.Round;
            p.lineJoin = LineJoin.Round;
            p.strokeColor = color;
            p.BeginPath();
            foreach (Cmd c in cmds)
            {
                switch (c.Op)
                {
                    case Op.Move: p.MoveTo(new Vector2(c.A * s, c.B * s)); break;
                    case Op.Line: p.LineTo(new Vector2(c.A * s, c.B * s)); break;
                    case Op.Curve: p.BezierCurveTo(new Vector2(c.A * s, c.B * s), new Vector2(c.C * s, c.D * s), new Vector2(c.E * s, c.F * s)); break;
                    case Op.Close: p.ClosePath(); break;
                }
            }
            p.Stroke();
        }

        private static Cmd[] Get(string name)
        {
            if (!Has(name))
                return null;
            if (!Parsed.TryGetValue(name, out Cmd[] cmds))
            {
                cmds = Parse(Data[name]);
                Parsed[name] = cmds;
            }
            return cmds;
        }

        // "M x y", "L x y", "C x1 y1 x2 y2 x y", "Z", separated by spaces (the generator's format).
        internal static int ArgCount(char op) => op == 'M' || op == 'L' ? 2 : op == 'C' ? 6 : 0;

        internal static string[] Tokens(string data) => data.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);

        private static Cmd[] Parse(string data)
        {
            string[] t = Tokens(data);
            var list = new List<Cmd>();
            int i = 0;
            while (i < t.Length)
            {
                char op = t[i][0];
                i++;
                int n = ArgCount(op);
                if (op != 'M' && op != 'L' && op != 'C' && op != 'Z')
                    throw new FormatException("Lucide icon data has an unsupported command '" + op + "' (the converter writes only M, L, C, Z).");
                var v = new float[6];
                for (int k = 0; k < n; k++)
                    v[k] = float.Parse(t[i++], CultureInfo.InvariantCulture);
                var c = new Cmd { A = v[0], B = v[1], C = v[2], D = v[3], E = v[4], F = v[5] };
                c.Op = op == 'M' ? Op.Move : op == 'L' ? Op.Line : op == 'C' ? Op.Curve : Op.Close;
                list.Add(c);
            }
            return list.ToArray();
        }

        // The icon's path data text (the generator's format above), null for an unknown name. For the Icon Maker, which draws it on pixels.
        internal static string PathData(string name) => Has(name) ? Data[name] : null;

        // Number of drawing commands of an icon (0 for an unknown name). For tests.
        internal static int CommandCount(string name) => Get(name)?.Length ?? 0;
    }
}
