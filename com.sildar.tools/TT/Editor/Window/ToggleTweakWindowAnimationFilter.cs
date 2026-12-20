using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // Search and filter of the Animation tab. Own state (memory only), independent from the other tabs.
    public partial class ToggleTweakWindow
    {
        private string animSearchText = "";
        private int animFilter;
        private Label animCountLabel;

        // Options of the Animation filter popup. The index is the value of animFilter.
        private static readonly List<string> AnimFilterOptions = new List<string>
        {
            "All", "Bool (B)", "Float (F)", "Int (I)", "Preset (P)", "Missing clip", "Not applied", "Out of date", "Target missing"
        };

        private VisualElement BuildAnimationFilterBar()
        {
            Label count;
            VisualElement bar = BuildSearchFilterBar(animSearchText, AnimFilterOptions, animFilter,
                "Show only toggles and presets of this kind or status.",
                text =>
                {
                    animSearchText = text ?? "";
                    RebuildAnimationList();
                },
                index =>
                {
                    animFilter = Mathf.Clamp(index, 0, AnimFilterOptions.Count - 1);
                    RebuildAnimationList();
                },
                out count,
                searchTooltip: "Search matches toggle, preset and menu names and clip file names.");
            animCountLabel = count;
            return bar;
        }

        private bool AnimFilterActive
        {
            get { return !string.IsNullOrEmpty(animSearchText) || animFilter > 0; }
        }

        private bool AnimItemMatches(object item)
        {
            var toggle = item as ToggleConfiguration;
            var preset = item as PresetConfiguration;
            if (toggle == null && preset == null)
                return false;

            if (!string.IsNullOrEmpty(animSearchText))
            {
                bool textMatch;
                if (toggle != null)
                {
                    textMatch = TreeNameMatches(toggle.toggleName, animSearchText);
                    if (!textMatch)
                    {
                        foreach (AnimClipRow clipRow in AnimClipRowsOf(toggle))
                        {
                            if (clipRow.clip != null && TreeNameMatches(AnimInfoOf(clipRow.clip).fileName, animSearchText))
                            {
                                textMatch = true;
                                break;
                            }
                        }
                    }
                }
                else
                {
                    textMatch = TreeNameMatches(preset.presetName, animSearchText);
                }
                if (!textMatch)
                    return false;
            }

            switch (animFilter)
            {
                case 1:
                case 2:
                case 3:
                    return KindFilterMatches(toggle, animFilter);
                case 4:
                    return preset != null;
                case 5:
                    return toggle != null && AnimToggleMissingClip(toggle);
                default:
                    return AnimExtraFilterMatches(toggle, preset);
            }
        }

        // The items of a menu in the Animation tree, reduced by the search and filter (all items when none is active).
        private List<object> AnimVisibleItems(string groupId)
        {
            List<object> items = TreeItemsOf(groupId);
            if (!AnimFilterActive)
                return items;
            var result = new List<object>();
            foreach (object item in items)
                if (AnimItemMatches(item))
                    result.Add(item);
            return result;
        }

        private void UpdateAnimCountLabel(bool active, int shown, int total)
        {
            if (animCountLabel == null)
                return;
            animCountLabel.text = shown + " of " + CountText(total, "item", "items");
            animCountLabel.style.display = active ? DisplayStyle.Flex : DisplayStyle.None;
        }
    }
}
