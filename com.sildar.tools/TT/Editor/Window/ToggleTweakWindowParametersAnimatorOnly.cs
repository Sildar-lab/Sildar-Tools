using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Avatars.ScriptableObjects;

namespace Sildar.ToggleTweak.Editor
{
    // The Animator only section of the Parameters tab: parameters the FX controller uses that no menu or card lists (Add, Add all).
    public partial class ToggleTweakWindow
    {
        private VisualElement BuildAnimatorOnlySection()
        {
            if (paramAnimatorOnly.Count == 0)
            {
                var none = new VisualElement();
                none.style.flexShrink = 0;
                ToggleTweakUi.Margin(none, 6, 0, 2, 0);
                none.Add(ToggleTweakUi.MakeLabel("Animator only: none. Every parameter a layer uses is in the Expression Parameters.", ToggleTweakStyle.LightGrey, null, true));
                return none;
            }

            // A part of the card, not a card of its own: a grey bar (fold, title, cost, Add all at the right edge), then the
            // Saved / Synced options and the rows in the same stripes as the list.
            var box = new VisualElement();
            box.style.flexShrink = 0;
            box.style.marginTop = 6;
            var bar = new VisualElement();
            ToggleTweakUi.Row(bar);
            ToggleTweakUi.StyleSectionBar(bar, ToggleTweakStyle.Grey);
            bar.tooltip = "Parameters a layer uses that the Expression Parameters lack: VRChat cannot sync or save them.";
            bar.Add(ToggleTweakUi.MakeFoldButton(paramAnimatorOnlyFolded, () =>
            {
                paramAnimatorOnlyFolded = !paramAnimatorOnlyFolded;
                RebuildParameterList();
            }));
            Label title = ToggleTweakUi.MakeLabel("Animator only (" + paramAnimatorOnly.Count + ")", null, FontStyle.Bold);
            ToggleTweakUi.Flex(title, 1, 1);
            bar.Add(title);

            int cost = paramAnimatorOnlySynced ? paramAnimatorOnly.Sum(a => a.bits) : 0;
            int now = ParameterRows.TotalNow(paramRows);
            bool over = now + cost > VRCExpressionParameters.MAX_PARAMETER_COST;
            Label costLabel = ToggleTweakUi.MakeLabel("Add all: " + cost + " bits (" + now + " + " + cost + " of " + VRCExpressionParameters.MAX_PARAMETER_COST + ")",
                over ? ToggleTweakStyle.WarningText : (Color?)null);
            costLabel.style.flexShrink = 0;
            costLabel.tooltip = over ? "Over the VRChat limit: Add all refuses." : "The sync bits of every row below, added to the bits used now.";
            bar.Add(costLabel);
            Button addAll = ToggleTweakUi.MakeSmallButton("Add all", "Add every parameter below to the Expression Parameters. Needs Avatar Data.", AddAllAnimatorOnly, 6f);
            addAll.SetEnabled(projectData != null);
            bar.Add(addAll);
            box.Add(bar);
            if (paramAnimatorOnlyFolded)
                return box;

            var options = new VisualElement();
            ToggleTweakUi.Row(options);
            options.style.flexWrap = Wrap.Wrap;
            ToggleTweakUi.Margin(options, 2, 0, 2, 0);
            options.Add(MakeAnimatorOnlyFlag("Saved", "Add them with Saved on.", paramAnimatorOnlySaved, value => paramAnimatorOnlySaved = value));
            options.Add(MakeAnimatorOnlyFlag("Synced", "Add them with Synced on. Costs sync bits.", paramAnimatorOnlySynced, value => paramAnimatorOnlySynced = value));
            box.Add(options);

            for (int i = 0; i < paramAnimatorOnly.Count; i++)
                box.Add(BuildAnimatorOnlyRow(paramAnimatorOnly[i], i));
            return box;
        }

        private VisualElement MakeAnimatorOnlyFlag(string text, string tooltip, bool value, System.Action<bool> set)
        {
            Toggle check = ToggleTweakUi.MakeLabeledCheck(text, value, tooltip);
            check.style.marginLeft = 6;
            check.RegisterValueChangedCallback(evt =>
            {
                set(evt.newValue);
                RebuildParameterList();
            });
            return check;
        }

        private VisualElement BuildAnimatorOnlyRow(AnimatorOnlyParameter item, int stripe)
        {
            VisualElement line = ParameterRowShell(false, ParameterStripe(stripe));
            // The name starts where the list's names start (after the indent, pick box and hint slot).
            line.Add(ParameterIndent(ParameterBoxX() + ToggleTweakUi.PickStep + ParamHintWidth));
            Label name = ToggleTweakUi.MakeLabel(item.name);
            ToggleTweakUi.Flex(name, 1, 1);
            name.style.minWidth = 60;
            ToggleTweakUi.Ellipsis(name, true);
            name.tooltip = item.name + "\nUsed in: " + item.usedIn;
            line.Add(name);
            var cells = new List<VisualElement>();
            AddParameterCell(cells, TypeName(item.type), ParamTypeWidth, TextAnchor.MiddleLeft);
            AddParameterCell(cells, item.usedIn, ParamOwnerWidth + ParamDefaultWidth, TextAnchor.MiddleLeft);
            AddParameterCell(cells, paramAnimatorOnlySynced ? item.bits.ToString() : "-", ParamBitsWidth, TextAnchor.MiddleRight);
            foreach (VisualElement cell in cells)
                line.Add(cell);
            Button add = ToggleTweakUi.MakeSmallButton("Add", "Add it to the Expression Parameters. Needs Avatar Data.", () => AddAnimatorOnly(new[] { item }), 6f);
            add.SetEnabled(projectData != null);
            line.Add(add);
            return line;
        }
    }
}
