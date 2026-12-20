using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;
using VRC.SDK3.Avatars.ScriptableObjects;

namespace Sildar.ToggleTweak.Editor
{
    // The top of the Parameters tab's one card: the title with the sync bits (now / after Apply All), the bar with one part per
    // owner, one row with the owner chips (hide or show that owner's rows) and the search, sort and Group by menu, and the
    // "not used" line with Unsync unused.
    public partial class ToggleTweakWindow
    {
        private static Color ParameterOwnerColor(ParameterOwner owner)
        {
            switch (owner)
            {
                case ParameterOwner.TtCard: return ToggleTweakStyle.Green;
                case ParameterOwner.TtPreset: return ToggleTweakStyle.Green;
                case ParameterOwner.Dbt: return ToggleTweakStyle.Blue;
                case ParameterOwner.BuildTime: return ToggleTweakUi.FloatBadgeColor;
                default: return ToggleTweakStyle.Grey;
            }
        }

        // The one card of the tab, top part: "Parameters (94) · 143 / 256 bits (150 after Apply All)", the bar with one colored
        // part per owner, the owner chips on the search / sort / group row, then the read-only and "not used" lines. The caller
        // adds the bulk bar, the column header and the list under it.
        private VisualElement BuildParameterCard(List<ParameterRow> rows)
        {
            int max = VRCExpressionParameters.MAX_PARAMETER_COST;
            int now = ParameterRows.TotalNow(rows);
            int after = ParameterRows.TotalAfter(rows);
            bool over = now > max || after > max;

            paramBudgetText = " · " + now + " / " + max + " bits" + (after != now ? " (" + after + " after Apply All)" : "");
            string tip = "Every expression parameter of the avatar. " + (over
                ? (HasVrcFury() ? "Over the VRChat limit. VRCFury may compress it at upload." : "Over the VRChat limit of " + max + " bits.")
                : "Sync memory used: the limit is " + max + " bits.");
            VisualElement box = ToggleTweakUi.MakeSettingsSection("Parameters (" + rows.Count + ")" + paramBudgetText, tip, out paramTitleLabel);
            if (over)
                paramTitleLabel.style.color = ToggleTweakStyle.WarningText;

            Dictionary<ParameterOwner, int> parts = ParameterRows.BreakdownNow(rows);
            var track = new VisualElement();
            ToggleTweakUi.Row(track);
            track.style.height = 10;
            track.style.marginTop = 2;
            track.style.backgroundColor = ToggleTweakStyle.FieldBg;
            ToggleTweakStyle.Round(track, 3);
            track.style.overflow = Overflow.Hidden;
            float scale = Mathf.Max(max, now);
            foreach (ParameterOwner owner in System.Enum.GetValues(typeof(ParameterOwner)))
            {
                int bits;
                if (!parts.TryGetValue(owner, out bits))
                    continue;
                var part = new VisualElement();
                part.style.width = Length.Percent(100f * bits / scale);
                part.style.height = Length.Percent(100f);   // Row centers its children: without a height a part is 0 px tall
                part.style.flexShrink = 0;
                part.style.backgroundColor = over ? ToggleTweakStyle.Orange : ParameterOwnerColor(owner);
                part.tooltip = ParameterOwners.Label(owner) + ": " + bits + " bits";
                track.Add(part);
            }
            box.Add(track);

            // ONE row of chips, one per owner that has rows: click hides or shows that owner's rows.
            Dictionary<ParameterOwner, int> partsAfter = ParameterRows.BreakdownAfter(rows);
            var chips = new VisualElement();
            ToggleTweakUi.Row(chips);
            chips.style.flexWrap = Wrap.Wrap;
            chips.style.flexShrink = 0;
            chips.style.marginRight = 4;
            foreach (ParameterOwner owner in System.Enum.GetValues(typeof(ParameterOwner)))
            {
                int n = rows.Count(r => r.owner == owner);
                if (n == 0)
                    continue;
                int bitsNow, bitsAfter;
                parts.TryGetValue(owner, out bitsNow);
                partsAfter.TryGetValue(owner, out bitsAfter);
                ParameterOwner chipOwner = owner;
                var chip = new Button { text = ParameterOwners.Label(owner) + " " + bitsNow + (bitsAfter != bitsNow ? " > " + bitsAfter : "") };
                chip.style.borderLeftWidth = 4;
                chip.style.borderLeftColor = ParameterOwnerColor(owner);
                chip.style.flexShrink = 0;
                ToggleTweakUi.Margin(chip, 0, 3, 2, 0);
                StyleOwnerChip(chip, owner, n, bitsNow);
                chip.clicked += () =>
                {
                    if (!paramHiddenOwners.Remove(chipOwner))
                        paramHiddenOwners.Add(chipOwner);
                    StyleOwnerChip(chip, chipOwner, n, bitsNow);
                    RebuildParameterList();
                };
                chips.Add(chip);
            }
            box.Add(BuildParameterFilterBar(chips));

            if (projectData == null)
                box.Add(ToggleTweakUi.MakeLabel("Read only: no Avatar Data for this avatar.", ToggleTweakStyle.LightGrey, null, true, null, null, null, null, null, 2f));

            List<ParameterRow> hinted = HintedUnsyncRows();
            List<ParameterRow> removable = ParameterEdit.UnusedRows(paramRows, projectData != null, paramUnused);
            List<ParameterRow> notUsed = paramRows.Where(r => paramUnused.Contains(r.name ?? "") && ParameterEdit.CanEditFlags(r, projectData != null)).ToList();
            if (hinted.Count > 0 || removable.Count > 0)
            {
                var line = new VisualElement();
                ToggleTweakUi.Row(line);
                line.style.flexShrink = 0;
                line.style.marginTop = 2;
                Label note = ToggleTweakUi.MakeLabel(notUsed.Count + " not used: " + notUsed.Sum(r => r.bitsNow) + " bits", ToggleTweakStyle.NoteText, null, true);
                ToggleTweakUi.Flex(note, 1, 1);
                line.Add(note);
                if (hinted.Count > 0)
                    line.Add(ToggleTweakUi.MakeSmallButton("Unsync unused (" + hinted.Count + ")", "Stop syncing the parameters that no layer or menu uses.", UnsyncAllHinted, 8f));
                if (removable.Count > 0)
                {
                    line.Add(ToggleTweakUi.MakeRedTrashButton("Remove unused (" + removable.Count + ")", "Remove the parameters that no layer or menu control uses.", RemoveUnusedParameters, 4f));
                }
                box.Add(line);
            }
            return box;
        }

        private void StyleOwnerChip(Button chip, ParameterOwner owner, int rowCount, int bits)
        {
            bool hidden = paramHiddenOwners.Contains(owner);
            chip.style.opacity = hidden ? 0.45f : 1f;
            string head = ParameterOwners.Label(owner) + ": " + CountText(rowCount, "row", "rows") + ", " + bits + " bits. ";
            chip.tooltip = head + (hidden ? "Hidden. Click to show the rows." : "Click to hide the rows.");
        }

        // The compact row: owner chips, then search / sort / group (it wraps in a narrow window).
        private VisualElement BuildParameterFilterBar(VisualElement chips)
        {
            var wrap = new VisualElement();
            wrap.style.flexShrink = 0;
            wrap.style.marginTop = 4;

            Label unusedCount;
            VisualElement bar = BuildSearchFilterBar(paramSearchText, ParamSortOptions, paramSort,
                "Sort the rows by menu order, name or sync cost.",
                text =>
                {
                    paramSearchText = text ?? "";
                    RebuildParameterList();
                },
                index =>
                {
                    paramSort = Mathf.Clamp(index, 0, ParamSortOptions.Count - 1);
                    RebuildParameterList();
                },
                out unusedCount,
                toolbar =>
                {
                    Toggle group = ToggleTweakUi.MakeLabeledCheck("Group by menu", paramGroupByMenu, "Show the rows under the menu that uses them.");
                    group.style.marginLeft = 6;
                    group.RegisterValueChangedCallback(evt =>
                    {
                        paramGroupByMenu = evt.newValue;
                        RebuildParameterList();
                    });
                    toolbar.Add(group);
                },
                "Search matches parameter names.");
            TextField search = bar.Q<TextField>();
            if (search != null)
            {
                search.style.maxWidth = 260;
                search.parent.Insert(0, chips);
            }
            wrap.Add(bar);
            return wrap;
        }
    }
}
