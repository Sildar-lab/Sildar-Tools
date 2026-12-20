using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // ToggleTweakUi: the pick-list row builders (box left of the name). Moved unchanged from ToggleTweakUi.cs.
    internal static partial class ToggleTweakUi
    {
        // ---- Pick lists (STYLE.md "Pick lists", ADR 2026-11-24-pick-list-box-left) ----
        // One row shape for every pick list: indent from the level, fold arrow (or an empty slot of the same width),
        // box, optional dot, name, then the rest (counts / buttons). The box is always 18 px, so a child's box sits
        // under its group's dot / name. (A copy of this block is in TeUi: TE has no TT reference.)
        internal const float PickBoxWidth = 18f;
        internal const float PickBoxGap = 4f;
        internal const float PickStep = PickBoxWidth + PickBoxGap;
        // The fold slot: the fold button plus its right margin (MakeFoldButton).
        internal const float PickFoldSlotWidth = FoldWidth + 2f;

        internal sealed class PickRow
        {
            internal VisualElement Root;
            internal VisualElement Indent;
            // Null when the row has no fold column; else the slot (empty, or holds the row's fold button).
            internal VisualElement Fold;
            internal Toggle Box;
            // Null when the row has no dot.
            internal VisualElement Dot;
            internal Label Name;
            internal VisualElement Rest;
            internal int Level;
            // Only on a Texture Extractor MakePickRowWithPreview row: the thumbnail and the text column (Name is null there).
            internal Image Preview;
            internal VisualElement Text;
        }

        // x of the box of a row (from the row's left edge).
        internal static float PickBoxX(int level, bool foldColumn)
        {
            return level * PickStep + (foldColumn ? PickFoldSlotWidth : 0f);
        }

        // A pick box: 18 x 18, never shrinks, the gap to the name on its right. mixed shows the [-] look.
        internal static Toggle MakePickBox(bool value, bool mixed = false)
        {
            var box = new Toggle { value = value };
            box.showMixedValue = mixed;
            box.style.width = PickBoxWidth;
            box.style.minWidth = PickBoxWidth;
            box.style.height = PickBoxWidth;
            box.style.flexShrink = 0;
            box.style.marginLeft = 0;
            box.style.marginRight = PickBoxGap;
            return box;
        }

        // Builds the row. The caller fills Name.text, adds a fold button to Fold, content to Rest and wires Box.
        // dotWidth above 0 adds a slot of that width (the caller puts the dot or icon in it).
        internal static PickRow MakePickRow(int level, bool foldColumn, float dotWidth = 0f)
        {
            var row = new PickRow { Level = level };
            var root = new VisualElement();
            root.style.flexDirection = FlexDirection.Row;
            root.style.alignItems = Align.Center;
            row.Root = root;

            row.Indent = new VisualElement();
            row.Indent.style.flexShrink = 0;
            row.Indent.style.width = level * PickStep;
            root.Add(row.Indent);

            if (foldColumn)
            {
                row.Fold = new VisualElement();
                row.Fold.style.flexShrink = 0;
                row.Fold.style.flexDirection = FlexDirection.Row;
                row.Fold.style.width = PickFoldSlotWidth;
                root.Add(row.Fold);
            }

            row.Box = MakePickBox(false);
            root.Add(row.Box);

            if (dotWidth > 0f)
            {
                row.Dot = new VisualElement();
                row.Dot.style.flexShrink = 0;
                row.Dot.style.width = dotWidth;
                row.Dot.style.marginRight = PickBoxGap;
                root.Add(row.Dot);
            }

            row.Name = new Label();
            row.Name.style.flexGrow = 1;
            row.Name.style.flexShrink = 1;
            row.Name.style.minWidth = 0;
            row.Name.style.overflow = Overflow.Hidden;
            row.Name.style.whiteSpace = WhiteSpace.NoWrap;
            row.Name.style.unityTextAlign = TextAnchor.MiddleLeft;
            root.Add(row.Name);

            row.Rest = new VisualElement();
            row.Rest.style.flexShrink = 0;
            row.Rest.style.flexDirection = FlexDirection.Row;
            row.Rest.style.alignItems = Align.Center;
            root.Add(row.Rest);
            return row;
        }

        // For a ListView row that is rebound: sets the indent again (the row element is reused for other levels).
        internal static void SetPickLevel(PickRow row, int level)
        {
            row.Level = level;
            row.Indent.style.width = level * PickStep;
        }

        // The state of a group box over total checkable rows of which on are ticked: value = all on, mixed = some on
        // (value stays false then, so a click turns everything on), enabled = there is anything to tick.
        internal static (bool value, bool mixed, bool enabled) PickGroupState(int on, int total)
        {
            if (total <= 0)
                return (false, false, false);
            bool all = on >= total;
            return (all, !all && on > 0, true);
        }

        internal static void SetGroupBox(Toggle box, int on, int total)
        {
            var state = PickGroupState(on, total);
            box.SetValueWithoutNotify(state.value);
            box.showMixedValue = state.mixed;
            box.SetEnabled(state.enabled);
        }

        // A click on [ ] or [-] sends true (all on), on [x] false. Replaces the group's old callback, never adds to it.
        internal static void OnGroupBox(Toggle box, Action<bool> setAll)
        {
            if (GroupCallbacks.TryGetValue(box, out var previous))
                box.UnregisterValueChangedCallback(previous);
            EventCallback<ChangeEvent<bool>> callback = evt => setAll(evt.newValue);
            GroupCallbacks.Remove(box);
            GroupCallbacks.Add(box, callback);
            box.RegisterValueChangedCallback(callback);
        }

        // The callback OnGroupBox registered on each group box (a rebound ListView row calls it again).
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Toggle, EventCallback<ChangeEvent<bool>>> GroupCallbacks =
            new System.Runtime.CompilerServices.ConditionalWeakTable<Toggle, EventCallback<ChangeEvent<bool>>>();
    }
}
