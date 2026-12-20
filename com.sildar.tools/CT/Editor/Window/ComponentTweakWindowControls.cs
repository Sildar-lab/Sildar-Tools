using System;
using Sildar.ToggleTweak.Editor;
using UnityEditor;
using UnityEngine.UIElements;

namespace Sildar.ComponentTweak.Editor
{
    // Shared small controls of the CT tabs (plan ct-ui-cleanup, P2): the same action looks the same in every tab. Use
    // suggestions / Keep all and the named pick row. No layout change, only one code path.
    // (No Check all / Uncheck all helper: every CT pick list has group boxes, STYLE.md "Pick lists".)
    public partial class ComponentTweakWindow
    {
        // "Use suggestions" and "Keep all" of Balance (By PhysBone and By collider).
        private static void AddUseSuggestionsKeepAll(VisualElement into, string useTip, Action onUse, string keepTip, Action onKeep)
        {
            into.Add(ToggleTweakUi.MakeSmallButton("Use suggestions", useTip, onUse));
            into.Add(ToggleTweakUi.MakeSmallButton("Keep all", keepTip, onKeep));
        }

        // Pick list indents of CT (STYLE.md "Pick lists"), all from the shared pick row numbers. One section bar
        // (StyleSectionBar): left border 4 + padding 3 = the inset of a child row; border 4 + padding 4 = where the bar's
        // fold arrow starts (BarContentX). A pick list under a bar starts at BarContentX; its level 1 row (one PickStep, the
        // fold arrow slot) has its box under the bar's box, each further level one PickStep more.
        private const float BarInset = 7f;
        private const float BarContentX = 8f;

        // A pick row with a name column: box, dot, name; the caller adds the rest (note, counts) to Root. The indent comes
        // only from the level (the shared row, SetPickLevel on a rebind); where the list starts is the list's container's
        // job. boxOn = the box value. Name replaces the helper's label, so the caller keeps its own label look.
        // iconKind (A2-3, TypeIcons.ForKind): null = no icon slot; "" = an empty slot (an unknown kind too), so the names line up
        // with the rows that have an icon; "bone" / "collider" / ... = the 14 px type icon between the dot and the name.
        private static ToggleTweakUi.PickRow MakeNamedPickRow(int level, bool boxOn, VisualElement dot, Label name, string iconKind = null)
        {
            ToggleTweakUi.PickRow row = ToggleTweakUi.MakePickRow(level, false, ToggleTweakUi.DotSlotWidth);
            row.Root.style.minHeight = TreeRowHeight;
            row.Box.SetValueWithoutNotify(boxOn);
            row.Dot.style.flexDirection = FlexDirection.Row;
            row.Dot.style.justifyContent = Justify.Center;
            dot.style.marginLeft = 0;
            dot.style.marginRight = 0;
            row.Dot.Add(dot);
            row.Root.Insert(row.Root.IndexOf(row.Name), name);
            row.Root.Remove(row.Name);
            if (iconKind != null)
                row.Root.Insert(row.Root.IndexOf(name), TypeIcons.Slot(TypeIcons.ForKind(iconKind)));
            row.Root.Remove(row.Rest);
            row.Name = name;
            return row;
        }
    }
}
