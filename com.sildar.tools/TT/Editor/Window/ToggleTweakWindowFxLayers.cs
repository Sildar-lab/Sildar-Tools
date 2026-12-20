using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.UIElements;
using VRC.SDK3.Avatars.Components;

namespace Sildar.ToggleTweak.Editor
{
    // The FX Layers tab (Write Defaults fix in ToggleTweakWindowFxStates.cs, swap clips in ...FxSwap.cs, merge in ...FxMerge.cs; the rest is read only): one row per layer of a playable layer controller (FX first; Base, Additive, Gesture, Action and
    // Sitting can be picked and are only listed). Each row shows owner, weight, state count, Write Defaults, flags and, folded open, the
    // parameters it reads (a chip jumps to the Parameters tab). Rows come from FxLayerCache. Search, owner chips and a Flagged chip hide rows.
    // The red trash button of a row (BuildFxDeleteCell) removes a TT card, or a creator / old option layer from the TT_ FX copy (FxLayerRemove).
    public partial class ToggleTweakWindow
    {
        private const float FxOwnerWidth = 112f;
        private const float FxWeightWidth = 52f;
        private const float FxStatesWidth = 44f;
        private const float FxWdWidth = 70f;
        private const float FxActionWidth = 64f;
        private const float FxDeleteWidth = ToggleTweakUi.DeleteWidth;
        private const float FxNarrowWidth = 520f;
        private const float FxBarWidth = 3f;   // the owner color bar left of each layer row

        private struct FxPlayable
        {
            public string label;
            public AnimatorController controller;
            public bool isFx;
            public bool isDefault;
        }

        private static readonly List<string> FxSortOptions = new List<string> { "Layer order", "Name", "States" };

        private int fxPlayable;     // index in the dropdown; 0 = FX
        private string fxSearchText = "";
        private int fxSort;
        private bool fxOnlyFlagged;
        private readonly HashSet<FxLayerOwner> fxHiddenOwners = new HashSet<FxLayerOwner>();
        private readonly HashSet<string> fxOpenRows = new HashSet<string>();   // layer names, so a removed layer above does not shift them
        private List<FxLayerRow> fxRows = new List<FxLayerRow>();
        private ScrollView fxList;
        private Label fxTitleLabel;
        private bool fxNarrow;
        private VisualElement fxHeaderOwner;
        private AnimatorController fxController;
        private bool fxIsFx;
        private string fxMessage = "";

        // FX first, then the other playable layers of the descriptor.
        private List<FxPlayable> FxPlayableLayers(VRCAvatarDescriptor descriptor)
        {
            var list = new List<FxPlayable>();
            if (descriptor == null)
                return list;
            var seen = new List<VRCAvatarDescriptor.CustomAnimLayer>();
            if (descriptor.baseAnimationLayers != null)
                seen.AddRange(descriptor.baseAnimationLayers);
            if (descriptor.specialAnimationLayers != null)
                seen.AddRange(descriptor.specialAnimationLayers);
            // FX always first, so index 0 is the editable one later.
            foreach (VRCAvatarDescriptor.CustomAnimLayer l in seen.OrderBy(l => l.type == VRCAvatarDescriptor.AnimLayerType.FX ? 0 : 1))
            {
                if (l.type == VRCAvatarDescriptor.AnimLayerType.TPose || l.type == VRCAvatarDescriptor.AnimLayerType.IKPose)
                    continue;
                list.Add(new FxPlayable
                {
                    label = l.type.ToString(),
                    controller = l.animatorController as AnimatorController,
                    isFx = l.type == VRCAvatarDescriptor.AnimLayerType.FX,
                    isDefault = l.isDefault || l.animatorController == null
                });
            }
            return list;
        }

        private VisualElement BuildFxLayersTab()
        {
            VisualElement top;
            VisualElement area = ToolWindowChrome.MakeTabArea(out top);
            VRCAvatarDescriptor descriptor = AvatarDescriptorUtility.GetDescriptor(avatarRoot);
            List<FxPlayable> playables = FxPlayableLayers(descriptor);
            if (playables.Count == 0)
            {
                area.Add(top);
                area.Add(MakeEmptyState("Detect or pick an avatar with a descriptor first."));
                return area;
            }
            fxPlayable = Mathf.Clamp(fxPlayable, 0, playables.Count - 1);
            FxPlayable current = playables[fxPlayable];
            fxController = current.controller;
            fxIsFx = current.isFx;

            var dropdown = new DropdownField(playables.Select(p => p.label).ToList(), fxPlayable);
            dropdown.tooltip = "Playable layer to list. Only FX is Toggle Tweak's; the others are read only.";
            dropdown.style.width = 110;
            dropdown.style.flexShrink = 0;
            dropdown.RegisterValueChangedCallback(evt =>
            {
                fxPlayable = Mathf.Max(0, dropdown.index);
                fxOpenRows.Clear();
                fxMessage = "";
                RebuildContent();
            });
            top.Add(dropdown);
            top.Add(ToggleTweakUi.MakePingButton(() => current.controller, "Show the controller asset in the Project window."));
            if (current.controller != null && !current.isDefault)
            {
                AnimatorController animatorTarget = current.controller;
                top.Add(ToggleTweakUi.MakeSmallButton("Open in Animator", "Open this controller in Unity's Animator window.",
                    () => OpenInAnimator(animatorTarget, -1, null), 4f));
            }
            top.Add(BuildFxViewSwitch());
            area.Add(top);
            if (!string.IsNullOrEmpty(fxMessage))
                area.Add(new HelpBox(fxMessage, HelpBoxMessageType.Info));
            if (fxMergeOpen && FxCanWriteWd())
                area.Add(BuildFxMergePanel());
            if (fxLimitOpen && FxCanWriteWd())
                area.Add(BuildFxLimitPanel());

            if (current.controller == null || current.isDefault)
            {
                fxRows = new List<FxLayerRow>();
                area.Add(MakeEmptyState(current.label + " uses the default VRChat layer. It has no controller of its own to list."));
                return area;
            }

            fxRows = FxLayerCache.Get(current.controller, current.isFx ? projectData : null);
            LoadFxMaParts(current.label);
            ForgetGoneFxLayers();
            // One card: title, owner chips, Write Defaults, then search and the list (only the rows scroll).
            var listBox = new VisualElement();
            ToggleTweakStyle.StyleBox(listBox);
            ToggleTweakUi.StyleCardBoxSpacing(listBox);
            ToggleTweakUi.Flex(listBox, 1, 1);
            var head = new VisualElement();
            ToggleTweakUi.StyleSectionBar(head, ToggleTweakStyle.Blue);
            head.style.marginBottom = 3;
            head.style.flexShrink = 0;
            head.tooltip = "Every layer of the " + current.label + " controller and its states.";
            fxTitleLabel = new Label(FxTitleText(fxRows.Count, fxRows.Count, false));
            fxTitleLabel.style.unityFontStyleAndWeight = FontStyle.Bold;
            head.Add(fxTitleLabel);
            listBox.Add(head);
            listBox.Add(BuildFxSummary(current));
            if (current.isFx)
                listBox.Add(BuildFxWdBox());
            var rule = new VisualElement();
            rule.style.height = 1;
            rule.style.flexShrink = 0;
            rule.style.backgroundColor = ToggleTweakStyle.BoxBorder;
            ToggleTweakUi.Margin(rule, 5, 0, 3, 0);
            listBox.Add(rule);
            listBox.Add(BuildFxFilterBar());
            fxNarrow = false;
            VisualElement header = BuildFxHeader();
            listBox.Add(header);
            var list = new ScrollView(ScrollViewMode.Vertical);
            list.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            ToggleTweakUi.Flex(list, 1, 1);
            // The rows lose the scrollbar's width: the header loses it too, so the columns stay under their titles.
            list.contentViewport.RegisterCallback<GeometryChangedEvent>(evt =>
                header.style.paddingRight = 4f + Mathf.Max(0f, header.worldBound.xMax - list.contentViewport.worldBound.xMax));
            fxList = list;
            RebuildFxList();
            listBox.Add(list);
            listBox.RegisterCallback<GeometryChangedEvent>(evt =>
            {
                bool narrow = evt.newRect.width < FxNarrowWidth;
                if (narrow == fxNarrow)
                    return;
                fxNarrow = narrow;
                if (fxHeaderOwner != null)
                    fxHeaderOwner.style.display = narrow ? DisplayStyle.None : DisplayStyle.Flex;
                listBox.schedule.Execute(RebuildFxList);
            });
            area.Add(listBox);
            return area;
        }

        // [Merge controller | Limit shapes] in the layer picker row: a view switch (ToggleTweakUi.MakeViewSwitch); the green one's
        // panel shows under the row, only one at a time; a click on the green one closes it. Disabled unless the dropdown shows a
        // TT_ FX copy.
        private VisualElement BuildFxViewSwitch()
        {
            bool canWrite = FxCanWriteWd();
            int active = !canWrite ? -1 : fxMergeOpen ? 0 : fxLimitOpen ? 1 : -1;   // no green on a disabled switch
            VisualElement row = ToggleTweakUi.MakeViewSwitch(new[] { "Merge controller", "Limit shapes" },
                new[] { "Copy the layers and parameters of another controller into the TT_ FX copy.",
                        "Cap blend shapes (for example eyelids) in every FX clip at once." },
                active, pick =>
                {
                    fxMergeOpen = pick == 0;
                    fxLimitOpen = pick == 1;
                    RebuildContent();
                }, true);
            row.style.marginLeft = 4;
            Button merge = (Button)row[0];
            Button limit = (Button)row[1];
            merge.name = "FxViewMerge";
            limit.name = "FxViewLimit";
            row.SetEnabled(canWrite);
            if (!canWrite)
            {
                merge.tooltip = fxIsFx ? "Make the TT_ copies first (Settings): the creator's controller is never changed."
                    : "Only the FX controller takes a merge.";
                limit.tooltip = fxIsFx ? "Make the TT_ copies first (Settings): the creator's clips are never changed."
                    : "Only the FX controller takes shape limits.";
            }
            return row;
        }

        // The title of the list card: "My Layers (17) · 42 states", "My Layers (5 of 17) · 42 states" while a search or chip hides rows.
        private string FxTitleText(int shown, int total, bool filtered)
        {
            int states = fxRows.Sum(r => r.stateCount);
            return "My Layers (" + (filtered ? shown + " of " + total : total.ToString()) + ") · " + CountText(states, "state", "states");
        }

        // Owner chips and the Flagged chip (and notes), the first part of the Layers card.
        private VisualElement BuildFxSummary(FxPlayable current)
        {
            FxLayerTotals t = FxLayerRows.Totals(fxRows);
            var box = new VisualElement();
            box.style.flexShrink = 0;
            var chips = new VisualElement();
            ToggleTweakUi.Row(chips);
            chips.style.flexWrap = Wrap.Wrap;
            chips.style.flexShrink = 0;
            chips.style.marginTop = 2;
            if (current.isFx)
            {
                foreach (FxLayerOwner owner in System.Enum.GetValues(typeof(FxLayerOwner)))
                {
                    int n = fxRows.Count(r => r.owner == owner);
                    if (n == 0)
                        continue;
                    FxLayerOwner chipOwner = owner;
                    var chip = new Button { text = FxLayerOwners.Label(owner) + " " + n };
                    chip.style.borderLeftWidth = 4;
                    chip.style.borderLeftColor = FxOwnerColor(owner);
                    chip.style.flexShrink = 0;
                    ToggleTweakUi.Margin(chip, 0, 3, 2, 0);
                    StyleFxChip(chip, FxLayerOwners.Label(owner) + ": " + CountText(n, "layer", "layers") + ". ", fxHiddenOwners.Contains(owner));
                    chip.clicked += () =>
                    {
                        if (!fxHiddenOwners.Remove(chipOwner))
                            fxHiddenOwners.Add(chipOwner);
                        StyleFxChip(chip, FxLayerOwners.Label(chipOwner) + ": " + CountText(n, "layer", "layers") + ". ", fxHiddenOwners.Contains(chipOwner));
                        RebuildFxList();
                    };
                    chips.Add(chip);
                }
            }
            if (t.flagged > 0)
            {
                var flagged = new Button { text = "Flagged " + t.flagged };
                flagged.style.borderLeftWidth = 4;
                flagged.style.borderLeftColor = ToggleTweakStyle.Orange;
                flagged.style.flexShrink = 0;
                ToggleTweakUi.Margin(flagged, 0, 3, 2, 0);
                StyleFxFlaggedChip(flagged);
                flagged.clicked += () =>
                {
                    fxOnlyFlagged = !fxOnlyFlagged;
                    StyleFxFlaggedChip(flagged);
                    RebuildFxList();
                };
                chips.Add(flagged);
            }
            box.Add(chips);
            if (current.isFx && t.couldGoToDbt > 0)
                box.Add(ToggleTweakUi.MakeLabel(CountText(t.couldGoToDbt, "TT layer", "TT layers") + " could go to the combined DBT.",
                    ToggleTweakStyle.LightGrey, null, true, null, null, null, null, null, 2f));
            if (!current.isFx)
                box.Add(ToggleTweakUi.MakeLabel("Read only: Toggle Tweak only works on FX.", ToggleTweakStyle.LightGrey, null, true, null, null, null, null, null, 2f));
            return box;
        }

        private static void StyleFxChip(Button chip, string head, bool hidden)
        {
            chip.style.opacity = hidden ? 0.45f : 1f;
            chip.tooltip = head + (hidden ? "Hidden. Click to show the rows." : "Click to hide the rows.");
        }

        private void StyleFxFlaggedChip(Button chip)
        {
            chip.style.opacity = fxOnlyFlagged ? 1f : 0.7f;
            chip.tooltip = fxOnlyFlagged ? "Showing only flagged layers. Click to show all." : "Click to show only flagged layers.";
        }

        private static Color FxOwnerColor(FxLayerOwner owner)
        {
            switch (owner)
            {
                case FxLayerOwner.TtCard: return ToggleTweakStyle.Green;
                case FxLayerOwner.TtLegacy: return ToggleTweakStyle.Green;
                case FxLayerOwner.TtOther: return ToggleTweakStyle.Green;
                case FxLayerOwner.Dbt: return ToggleTweakStyle.Blue;
                default: return ToggleTweakStyle.Grey;
            }
        }

        private VisualElement BuildFxFilterBar()
        {
            var wrap = new VisualElement();
            wrap.style.flexShrink = 0;
            Label unused;
            VisualElement bar = BuildSearchFilterBar(fxSearchText, FxSortOptions, fxSort,
                "Sort the layers by order, name or state count.",
                text =>
                {
                    fxSearchText = text ?? "";
                    RebuildFxList();
                },
                index =>
                {
                    fxSort = Mathf.Clamp(index, 0, FxSortOptions.Count - 1);
                    RebuildFxList();
                },
                out unused, null, "Search matches layer names and the parameters a layer reads.");
            TextField search = bar.Q<TextField>();
            if (search != null)
                search.style.maxWidth = 260;
            wrap.Add(bar);
            return wrap;
        }

        private VisualElement BuildFxHeader()
        {
            VisualElement header = FxRowShell();
            header.style.marginTop = 4;
            header.style.paddingLeft = 4 + FxBarWidth;   // the rows have a 3 px owner bar: keep the columns under their titles
            Label name = ToggleTweakUi.MakeLabel("Layer");
            ToggleTweakUi.Flex(name, 1, 1);
            name.style.minWidth = 60;
            header.Add(FxFoldSlot(null));
            header.Add(name);
            Label owner = FxCell("Owner", FxOwnerWidth, TextAnchor.MiddleCenter);
            fxHeaderOwner = owner;
            header.Add(owner);
            header.Add(FxCell("Weight", FxWeightWidth, TextAnchor.MiddleCenter));
            header.Add(FxCell("States", FxStatesWidth, TextAnchor.MiddleCenter));
            header.Add(FxCell("WD", FxWdWidth, TextAnchor.MiddleCenter));
            header.Add(FxCell("", FxActionWidth, TextAnchor.MiddleLeft));
            header.Add(FxCell("", FxDeleteWidth, TextAnchor.MiddleLeft));
            foreach (VisualElement cell in header.Children())
                if (cell is Label label)
                {
                    label.style.unityFontStyleAndWeight = FontStyle.Bold;
                    label.style.color = ToggleTweakStyle.LightGrey;
                }
            return header;
        }

        private static VisualElement FxFoldSlot(VisualElement inner)
        {
            var slot = new VisualElement();
            ToggleTweakUi.SizeFixed(slot, 20f);
            slot.style.flexShrink = 0;
            if (inner != null)
                slot.Add(inner);
            return slot;
        }

        private static VisualElement FxRowShell()
        {
            var line = new VisualElement();
            ToggleTweakUi.Row(line);
            line.style.flexShrink = 0;
            ToggleTweakUi.Pad(line, 1, 4, 1, 4);
            return line;
        }

        private static Label FxCell(string text, float width, TextAnchor align)
        {
            Label label = ToggleTweakUi.MakeLabel(text);
            ToggleTweakUi.SizeFixed(label, width);
            label.style.flexShrink = 0;
            label.style.unityTextAlign = align;
            ToggleTweakUi.Ellipsis(label, true);
            return label;
        }

        // The layer rows, then the read-only Modular Avatar fold (ToggleTweakWindowFxMa.cs).
        private void RebuildFxList()
        {
            if (fxList == null)
                return;
            FillFxList();
            VisualElement ma = BuildFxMaSection();
            if (ma != null)
                fxList.Add(ma);
        }

        private void FillFxList()
        {
            fxList.Clear();
            if (fxRows.Count == 0)
            {
                fxList.Add(ToggleTweakUi.MakeLabel("This controller has no layers.", ToggleTweakStyle.LightGrey, null, true, null, null, null, null, null, 4f));
                return;
            }
            List<FxLayerRow> shown = ShownFxRows();
            bool active = !string.IsNullOrEmpty(fxSearchText) || fxHiddenOwners.Count > 0 || fxOnlyFlagged;
            if (fxTitleLabel != null)
                fxTitleLabel.text = FxTitleText(shown.Count, fxRows.Count, active);
            if (shown.Count == 0)
            {
                fxList.Add(ToggleTweakUi.MakeLabel("No layer matches. Clear the search or show the hidden chips.", ToggleTweakStyle.LightGrey, null, true, null, null, null, null, null, 4f));
                return;
            }
            // Dividers are headings only in layer order; a divider with a flag left (a shared name) stays a normal row, so its
            // flag line says why the Flagged chip counts it. Stripes count the layer rows only.
            int stripe = 0;
            foreach (FxLayerRow row in shown)
            {
                if (FxShowsAsDivider(row, fxSort))
                    fxList.Add(BuildFxDividerRow(row));
                else
                    fxList.Add(BuildFxRow(row, stripe++));
            }
        }

        internal static bool FxShowsAsDivider(FxLayerRow row, int sort)
        {
            return row.divider && sort == 0 && row.flags == FxLayerFlags.None;
        }

        // A creator divider layer ("-----Body-----") as a heading line: its name between two lines, and the trash button.
        private VisualElement BuildFxDividerRow(FxLayerRow row)
        {
            VisualElement line = FxRowShell();
            ToggleTweakUi.Margin(line, 4, 0, 1, 0);
            line.style.paddingLeft = 4 + FxBarWidth;
            line.tooltip = "Layer " + row.index + ": " + row.name + "\nAn empty creator layer used as a divider: it has no states and changes nothing.";
            line.Add(FxFoldSlot(null));
            line.Add(FxDividerRule());
            if (!string.IsNullOrEmpty(row.dividerLabel))
            {
                Label name = ToggleTweakUi.MakeLabel(row.dividerLabel, ToggleTweakStyle.LightGrey);
                name.style.unityFontStyleAndWeight = FontStyle.Bold;
                name.style.flexShrink = 1;
                ToggleTweakUi.Ellipsis(name, true);
                ToggleTweakUi.Margin(name, 0, 6, 0, 6);
                line.Add(name);
                line.Add(FxDividerRule());
            }
            var spacer = new VisualElement();
            ToggleTweakUi.SizeFixed(spacer, FxActionWidth);
            spacer.style.flexShrink = 0;
            line.Add(spacer);
            line.Add(BuildFxDeleteCell(row));
            return line;
        }

        private static VisualElement FxDividerRule()
        {
            var rule = new VisualElement();
            rule.style.height = 2;
            ToggleTweakUi.Flex(rule, 1, 1);
            rule.style.minWidth = 12;
            rule.style.backgroundColor = ToggleTweakStyle.Grey;
            return rule;
        }

        private List<FxLayerRow> ShownFxRows()
        {
            return SortFxRows(fxRows.Where(r => FxRowMatches(r, fxSearchText, fxHiddenOwners, fxOnlyFlagged)), fxSort);
        }

        // Search is a case-blind part of the layer name or of a parameter it reads; a hidden owner hides its rows; Flagged keeps flagged rows only.
        internal static bool FxRowMatches(FxLayerRow row, string search, ICollection<FxLayerOwner> hiddenOwners, bool onlyFlagged)
        {
            if (hiddenOwners != null && hiddenOwners.Contains(row.owner))
                return false;
            if (onlyFlagged && row.flags == FxLayerFlags.None)
                return false;
            return string.IsNullOrEmpty(search) || TreeNameMatches(row.name, search) || row.parameters.Any(p => TreeNameMatches(p, search));
        }

        // 0 = layer order, 1 = name A-Z, 2 = most states first (then layer order).
        internal static List<FxLayerRow> SortFxRows(IEnumerable<FxLayerRow> rows, int mode)
        {
            List<FxLayerRow> list = rows.ToList();
            switch (mode)
            {
                case 1: return list.OrderBy(r => r.name ?? "", System.StringComparer.OrdinalIgnoreCase).ThenBy(r => r.index).ToList();
                case 2: return list.OrderByDescending(r => r.stateCount).ThenBy(r => r.index).ToList();
                default: return list.OrderBy(r => r.index).ToList();
            }
        }

        // One layer row: a 3 px owner color bar on the left, stripes A / B; opened, its details sit in an indented box with the same bar.
        private VisualElement BuildFxRow(FxLayerRow row, int stripe)
        {
            string key = row.name ?? "";
            bool open = fxOpenRows.Contains(key);
            Color ownerColor = FxOwnerColor(row.owner);
            var wrap = new VisualElement();
            wrap.style.flexShrink = 0;
            wrap.style.borderLeftWidth = FxBarWidth;
            wrap.style.borderLeftColor = ownerColor;
            wrap.style.backgroundColor = stripe % 2 == 0 ? ToggleTweakStyle.RowStripeA : ToggleTweakStyle.RowStripeB;
            VisualElement line = FxRowShell();
            if (row.parameters.Count > 0 || (row.card != null && projectData != null) || row.stateCount > 0)
                line.Add(FxFoldSlot(ToggleTweakUi.MakeFoldButton(!open, () =>
                {
                    if (!fxOpenRows.Remove(key))
                        fxOpenRows.Add(key);
                    RebuildFxList();
                })));
            else
                line.Add(FxFoldSlot(null));

            Label name = ToggleTweakUi.MakeLabel(string.IsNullOrEmpty(row.name) ? "(no name)" : row.name);
            ToggleTweakUi.Flex(name, 1, 1);
            name.style.minWidth = 60;
            ToggleTweakUi.Ellipsis(name, true);
            name.tooltip = "Layer " + row.index + ": " + row.name + (row.parameters.Count > 0 ? "\nReads " + CountText(row.parameters.Count, "parameter", "parameters") + "." : "");
            line.Add(name);

            Label owner = FxCell(FxLayerOwners.Label(row.owner), FxOwnerWidth, TextAnchor.MiddleCenter);
            owner.style.color = FxOwnerColor(row.owner) == ToggleTweakStyle.Green ? ToggleTweakStyle.OkText : ToggleTweakStyle.LightGrey;
            if (fxNarrow)
            {
                owner.style.display = DisplayStyle.None;
                name.tooltip += "\nOwner: " + FxLayerOwners.Label(row.owner);
            }
            line.Add(owner);
            line.Add(FxCell(row.weight.ToString("0.##"), FxWeightWidth, TextAnchor.MiddleCenter));
            line.Add(FxCell(row.stateCount.ToString(), FxStatesWidth, TextAnchor.MiddleCenter));
            line.Add(BuildFxWdCell(row));
            line.Add(BuildFxActionCell(row));
            line.Add(BuildFxDeleteCell(row));
            wrap.Add(line);

            if (row.flags != FxLayerFlags.None)
                wrap.Add(BuildFxFlagLine(row));
            if (open)
            {
                var details = new VisualElement();
                details.style.flexShrink = 0;
                ToggleTweakUi.Margin(details, 1, 4, 4, 20);
                details.style.borderLeftWidth = 2;
                details.style.borderLeftColor = ownerColor;
                details.style.backgroundColor = ToggleTweakStyle.BoxTint;
                ToggleTweakStyle.Round(details, 2);
                ToggleTweakUi.Pad(details, 2, 0, 2, 0);
                details.Add(BuildFxParameterChips(row));
                if (row.stateCount > 0)
                    details.Add(BuildFxStateList(row));
                foreach (VisualElement part in details.Children())
                    part.style.paddingLeft = 6;   // the parts indent 24 px on their own; the box does it now
                wrap.Add(details);
            }
            return wrap;
        }

        // The red trash button of a row (same look as the Menus tab). TT card layer: removes the card (Menus tab dialog and Undo).
        // Creator / old option layer of the TT_ FX copy: removes the layer (FxLayerRemove: backup, one Undo step). The combined DBT
        // layer, other playable layers and a creator FX get a greyed button whose tooltip says why.
        private VisualElement BuildFxDeleteCell(FxLayerRow row)
        {
            string tip;
            System.Action click = null;
            AnimatorController controller = fxController;
            int index = row.index;
            string layerName = row.name;
            if (!fxIsFx)
                tip = "Read only: Toggle Tweak only changes the FX controller.";
            else if (row.owner == FxLayerOwner.TtCard && row.card != null && projectData != null)
            {
                ToggleConfiguration card = row.card;
                tip = "Remove the card '" + card.toggleName + "' with its layer, like the red button in the Menus tab.";
                click = () => { DeleteToggle(card); FxLayerCache.Invalidate(); RebuildContent(); };
            }
            else if (row.owner == FxLayerOwner.Dbt)
                tip = "The combined DBT layer holds many cards: remove the cards in the Menus or Parameters tab.";
            else if (row.owner == FxLayerOwner.TtCard)
                tip = "Toggle Tweak owns this layer: remove its card in the Menus tab.";
            else if (row.owner == FxLayerOwner.TtOther)
                tip = "Toggle Tweak owns this layer (a preset, a rule or the vector defaults): remove the preset or rule in the Menus tab; Apply keeps it up to date.";
            else if (!FxCanWriteWd())
                tip = "Make the TT copies first (Settings): the creator's FX is never changed.";
            else
            {
                tip = "Remove this layer from the TT_ FX copy. A copy of the controller goes to the Trash folder first.";
                click = () => ConfirmFxLayerRemove(controller, index, layerName, row.parameters, row.owner);
            }

            Button button = ToggleTweakUi.MakeRemoveButton(tip, click);
            ToggleTweakUi.SizeFixed(button, FxDeleteWidth);
            if (click == null)
                button.SetEnabled(false);
            return button;
        }

        private void ConfirmFxLayerRemove(AnimatorController controller, int index, string layerName, List<string> parameters, FxLayerOwner owner)
        {
            string refusal = FxLayerRemove.Refusal(controller, index, layerName);
            if (refusal != null)
            {
                EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, "Cannot remove the layer '" + layerName + "'.\n\n" + refusal, "OK");
                return;
            }
            string text = "Remove the layer '" + layerName + "' from the TT_ FX copy?\n\n"
                + (owner == FxLayerOwner.TtLegacy ? "It is an old option layer of an imported Choice card that is not applied yet: Apply of the card would remove it too (unless it was changed by hand).\n\n" : "")
                + (parameters != null && parameters.Count > 0
                    ? "It reads: " + LimitedList(parameters, ", ") + ". The parameters stay (the Parameters tab can remove unused ones).\n\n" : "")
                + "Layer controls that point at later FX layers are renumbered: in this FX and in the avatar's other controllers that are TT_ copies."
                + OtherControllersNote(controller, index) + "\n\n"
                + "A copy of the controller goes to the Trash folder first. Ctrl+Z also undoes it.";
            if (!EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, text, "Remove", "Cancel"))
                return;
            FxLayerRemoveResult result = FxLayerRemove.Remove(controller, projectData, index, layerName);
            fxMessage = result.ok ? "Removed the layer '" + layerName + "'. Copy of the controller: " + result.backup + ". Ctrl+Z undoes it." +
                                    (result.notes.Count > 0 ? "\n" + string.Join("\n", result.notes.ToArray()) : "")
                                  : result.error;
            if (result.ok)
                foreach (string note in result.notes)
                    ActionLog.Add("Remove FX layer", note, ActionLevel.Warning);
            ActionLog.Add("Remove FX layer", result.ok ? "Removed '" + layerName + "'." : result.error, result.ok ? ActionLevel.Ok : ActionLevel.Warning);
            RebuildContent();
        }

        // The remove dialog's line about layer controls in the avatar's other controllers that are creator originals (never changed):
        // they point one FX layer off after the remove. "" when there are none.
        private static string OtherControllersNote(AnimatorController controller, int index)
        {
            List<string> names = FxLayerRemove.OtherControllerFxControls(controller)
                .Where(o => o.control.layer > index && !AvatarCopies.IsTtCopy(o.controller))
                .Select(o => "'" + o.controller.name + "' (layer '" + o.layerName + "')").Distinct().ToList();
            if (names.Count == 0)
                return "";
            return "\n\nNot changed (not TT_ copies), so they will point one FX layer off: " + LimitedList(names, ", ") + ". Fix them by hand after the remove.";
        }

        // The row's "Animator" button: opens the controller and selects this layer.
        private VisualElement BuildFxActionCell(FxLayerRow row)
        {
            var cell = new VisualElement();
            ToggleTweakUi.SizeFixed(cell, FxActionWidth);
            cell.style.flexShrink = 0;
            AnimatorController controller = fxController;
            int index = row.index;
            string name = row.name;
            cell.Add(ToggleTweakUi.MakeSmallButton("Animator", "Open this controller in the Animator window and select layer " + row.index + ".",
                () => OpenInAnimator(controller, index, name), 0f, 16f));
            return cell;
        }

        // Opens the controller in the Animator window; the message line says which layer to pick when it could not be selected.
        private void OpenInAnimator(AnimatorController controller, int layerIndex, string layerName)
        {
            bool selected;
            bool opened = AnimatorWindowBridge.Open(controller, layerIndex, out selected);
            fxMessage = AnimatorWindowBridge.Message(controller, layerIndex, layerName, opened, selected);
            RebuildContent();
        }

        // On / off / mixed. Mixed is a warning, softened to grey when VRCFury is on the avatar (its Fix Write Defaults can even it out at upload).
        private Label BuildFxWdCell(FxLayerRow row)
        {
            string text;
            switch (row.writeDefaults)
            {
                case FxWriteDefaults.On: text = "WD on"; break;
                case FxWriteDefaults.Off: text = "WD off"; break;
                case FxWriteDefaults.Mixed: text = "WD mixed"; break;
                default: text = "-"; break;
            }
            Label cell = FxCell(text, FxWdWidth, TextAnchor.MiddleCenter);
            bool warn;
            string tip = FxWdTooltip(row.writeDefaults, HasVrcFury(), out warn);
            if (tip != null)
                cell.tooltip = tip;
            if (row.writeDefaults == FxWriteDefaults.Mixed)
                cell.style.color = warn ? ToggleTweakStyle.WarningText : ToggleTweakStyle.LightGrey;
            return cell;
        }

        // Tooltip of the WD cell. Mixed warns (warn = true), softened (warn = false) when VRCFury is on the avatar.
        internal static string FxWdTooltip(FxWriteDefaults wd, bool vrcFury, out bool warn)
        {
            warn = wd == FxWriteDefaults.Mixed && !vrcFury;
            if (wd == FxWriteDefaults.Mixed)
                return "Some states have Write Defaults on and some off." +
                    (vrcFury ? " VRCFury is on this avatar: its Fix Write Defaults can even this out at upload." : " Mixed Write Defaults can make states jump.");
            return wd == FxWriteDefaults.None ? null : "Write Defaults of every state of this layer.";
        }

        // The flags of a row in words ("" when none). Undriven = parameter not in the controller (Parameter Driver behaviours are not read).
        internal static string FxFlagText(FxLayerRow row)
        {
            var parts = new List<string>();
            if ((row.flags & FxLayerFlags.Empty) != 0) parts.Add("no states");
            if ((row.flags & FxLayerFlags.WeightZero) != 0) parts.Add("weight 0");
            if ((row.flags & FxLayerFlags.UndrivenParameter) != 0)
                parts.Add("parameter not in controller: " + string.Join(", ", row.undriven));
            if ((row.flags & FxLayerFlags.DuplicateName) != 0) parts.Add("another layer has this name");
            return string.Join("; ", parts);
        }

        internal const string FxFlagTooltip = "Not in the controller means the parameter is not in its parameter list. Parameter Driver behaviours are not read.";

        // The flags of a row in words, plus the card link and the owner of a TT layer.
        private VisualElement BuildFxFlagLine(FxLayerRow row)
        {
            var line = new VisualElement();
            ToggleTweakUi.Row(line);
            line.style.flexShrink = 0;
            ToggleTweakUi.Pad(line, 0, 4, 1, 24);
            Label note = ToggleTweakUi.MakeLabel(FxFlagText(row), ToggleTweakStyle.NoteText, null, true);
            ToggleTweakUi.Flex(note, 1, 1);
            note.tooltip = FxFlagTooltip;
            line.Add(note);
            if (fxIsFx)
                line.Add(ToggleTweakUi.MakeSmallButton("Clean up", "Open the Clean up window: empty layers and unused files can be moved to the Trash folder there.",
                    OpenTrashWindow, 4f));
            return line;
        }

        // The parameters a layer reads; a chip jumps to its row in the Parameters tab. Not in the controller = orange. Card link for TT layers.
        private VisualElement BuildFxParameterChips(FxLayerRow row)
        {
            var box = new VisualElement();
            ToggleTweakUi.Row(box);
            box.style.flexWrap = Wrap.Wrap;
            box.style.flexShrink = 0;
            ToggleTweakUi.Pad(box, 0, 4, 2, 24);
            if (row.card != null && projectData != null)
            {
                ToggleConfiguration card = row.card;
                box.Add(ToggleTweakUi.MakeSmallButton("Card", "Open this layer's toggle card in the Menus tab.", () => RevealInToggles(card, null), 0f));
            }
            bool canJump = ParametersTabAvailable();
            foreach (string p in row.parameters)
            {
                string param = p;
                bool undriven = row.undriven.Contains(p);
                var chip = new Button(() => JumpToParameter(param)) { text = p };
                chip.style.flexShrink = 0;
                ToggleTweakUi.Margin(chip, 0, 3, 2, 0);
                if (undriven)
                    chip.style.color = ToggleTweakStyle.WarningText;
                chip.tooltip = undriven ? p + ": not in the controller's parameter list. Click to look in the Parameters tab."
                    : p + ": click to show it in the Parameters tab.";
                chip.SetEnabled(canJump);
                box.Add(chip);
            }
            return box;
        }

        // The Parameters tab with the search set to this name and no owner hidden, so its row is the one shown.
        private void JumpToParameter(string name)
        {
            if (!ParametersTabAvailable())
                return;
            paramSearchText = name ?? "";
            paramHiddenOwners.Clear();
            SelectTab("parameters");
            RebuildContent();
        }
    }
}
