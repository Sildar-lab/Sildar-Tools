using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // The open card of a toggle in the Menus tab (BuildToggleBox): header, status box, one row per action
    // (BuildActionRow: object, BlendShape picker, On/Off values) and the add-action row (BuildAddActionRow).
    public partial class ToggleTweakWindow : EditorWindow
    {
        // A card with more rows than LongCardRows shows ShortCardRows rows and a "Show N more" line.
        private const int LongCardRows = 8;
        private const int ShortCardRows = 6;
        // Cards whose "Show N more" was clicked (this session only).
        private readonly HashSet<string> rowListsShownInFull = new HashSet<string>();

        // One toggle: a header row (name, default, group, status, buttons) followed by
        // one row for each action and a row with the "add action" buttons.
private VisualElement BuildToggleBox(ToggleConfiguration toggle)
        {
            var box = new VisualElement();
            StyleCardBoxSpacing(box);
            ToggleTweakStyle.StyleBox(box);
            if (IsCollapsedView(toggle))
                ToggleTweakStyle.StyleFoldedBox(box);

            // Header row. A folded card is only this line.
            RegisterRow(toggle.Id, box);
            MakeReorderTarget(box, toggle);
            // Clicking another toggle resets a running preview.
            string boxToggleId = toggle.Id;
            box.RegisterCallback<PointerDownEvent>(evt => TogglePreview.StopIfNotFor(boxToggleId), TrickleDown.TrickleDown);
            box.Add(BuildToggleHeader(toggle));
            if (IsCollapsedView(toggle))
                return box;

            // A Reaction card has its own rows instead of Type and Default.
            LiveCardInfo live = toggle.liveSetup ? GameObjectToggleBuilder.ReadLiveCard(projectData, toggle, avatarRoot) : null;
            if (live != null)
                box.Add(BuildLiveRows(toggle, live));
            else
            {
                box.Add(BuildOptionsRow(toggle));
                if (IsAdvancedView(AdvancedKeyOf(toggle)))
                    box.Add(BuildAdvancedRow(toggle));
            }
            bool follows = live != null && live.follows;
            if (toggle.kind == ToggleKind.Choice)
                box.Add(BuildChoiceOptionsLine(toggle));
            else if (toggle.kind == ToggleKind.Puppet)
            {
                box.Add(BuildPuppetLabelsLine(toggle));
                VisualElement puppetNote = BuildPuppetNote(toggle);
                if (puppetNote != null)
                    box.Add(puppetNote);
            }

            // Action rows. A long card shows its first rows and a "Show N more" line (until clicked, for this session).
            int rowsShown = 0;
            List<ToggleAction> allRows = toggle.actions.Where(a => a != null).ToList();
            bool shortList = allRows.Count > LongCardRows && !rowListsShownInFull.Contains(toggle.Id ?? "");
            foreach (ToggleAction action in allRows)
            {
                if (shortList && rowsShown >= ShortCardRows)
                    break;
                bool perOption = GameObjectToggleBuilder.UsesOptions(toggle) && action.HasOptionValues;
                VisualElement actionRow = perOption ? BuildOptionValuesRow(toggle, action) : BuildActionRow(toggle, action);
                if (toggle.kind == ToggleKind.Choice && !perOption)
                    AddChoiceValuesButton(actionRow, toggle, action);
                if (follows && IsUnusedWhenFollowing(action))
                    MarkNotUsed(actionRow, "Not used while the card follows a value. Pick 'Switches on and off' under Moves, or remove it.");
                else
                    MarkUnsupportedAction(actionRow, toggle, action);
                WirePreviewHighlight(actionRow, toggle, action);
                ToggleAction rowAction = action;
                (actionRow.Q(OptionRowHeadName) ?? actionRow).Insert(0, MakeRowGrip(toggle.actions, rowAction, () => DescribeShort(rowAction)));
                MakeRowReorderTarget(actionRow, toggle.actions, rowAction, change => EditToggle(toggle, "Toggle Tweak: Move Action", change));
                // A thin line between rows, so a two-line row reads as one block.
                if (rowsShown++ > 0)
                {
                    actionRow.style.borderTopWidth = 1;
                    actionRow.style.borderTopColor = ToggleTweakStyle.BoxBorder;
                    actionRow.style.paddingTop = 2;
                }
                box.Add(actionRow);
            }

            if (shortList)
            {
                string id = toggle.Id ?? "";
                var more = MakeSmallButton("Show " + CountText(allRows.Count - rowsShown, "more row", "more rows"),
                    null, () =>
                {
                    rowListsShownInFull.Add(id);
                    RebuildList();
                });
                more.style.alignSelf = Align.FlexStart;
                more.style.marginLeft = ActionIndent;
                box.Add(more);
            }

            // No rows, but the clips do the work (an imported dissolve or other animation is kept as the creator made it).
            if (allRows.Count == 0 && GameObjectToggleBuilder.HasClipOnlyContent(toggle))
            {
                var clipOnly = new Label("The actions are in the clip (kept as the creator made it, also animations like a dissolve). " +
                                         "Apply keeps it; see the curves below or edit them in the Animation window.");
                clipOnly.style.whiteSpace = WhiteSpace.Normal;
                clipOnly.style.opacity = 0.75f;
                clipOnly.style.marginLeft = ActionIndent;
                clipOnly.style.marginTop = 2;
                box.Add(clipOnly);
            }

            // "Edit in Animation window" per state, then the curves no row writes (redesign plan A1 / Stage 2a).
            VisualElement editClips = BuildEditClipRow(toggle);
            if (editClips != null)
                box.Add(editClips);
            VisualElement extras = BuildClipExtras(toggle);
            if (extras != null)
                box.Add(extras);

            // Add-action row.
            box.Add(BuildAddActionRow(toggle, follows));
            return box;
        }

        // The header row of a toggle: grip, kind badge, fold button, name, status (warning and dot), icon and remove button.
private VisualElement BuildToggleHeader(ToggleConfiguration toggle)
        {
            bool folded = IsCollapsedView(toggle);
            // The row with the toggle name has the color of the vertical line.
            // A Choice card makes a sub-menu, so its row is dark grey like the bar of a menu.
            VisualElement row = MakeCardHeader(toggle.kind == ToggleKind.Choice
                ? ToggleTweakStyle.Shade
                : CardHeaderBg);

            row.Add(MakeKindBadge(toggle, HeaderLeftMargin));
            row.Add(MakeFoldButton(folded, () => SetToggleCollapsed(toggle, !toggle.collapsed)));

            // Folded: a name chip. Opened: the name field.
            VisualElement name = folded ? MakeNameChip(toggle.toggleName, WithReason(GetToggleSummary(toggle), StatusReason(toggle))) : BuildNameField(toggle);
            // Opened: the parent button sits right after the name field; the header does not wrap.
            if (!folded)
                row.style.flexWrap = Wrap.NoWrap;
            row.Add(MakeRowMiddle(
                folded ? MiddleMinWidth : HeaderNameMinWidth + HeaderParentMinWidth,
                name,
                toggle.liveSetup ? MakeLiveTag() : null,
                folded ? null : BuildToggleParentButton(toggle),
                // Without a menu switch the stored name is not a parameter of the avatar.
                MakeParameterLabel(GameObjectToggleBuilder.IsSwitchless(toggle) ? null : toggle.parameterName),
                null));

            row.Add(MakeRowEnd(
                MakeToggleWarning(toggle),
                BuildStatusBox(toggle),
                MakeIconField(
                    toggle.icon,
                    "Icon in the menu. Drag a texture here. VRChat recommends 256x256 or smaller.",
                    newIcon =>
                    {
                        EditToggle(toggle, "Toggle Tweak: Change Toggle Icon", () =>
                        {
                            toggle.icon = newIcon;
                        }, false);
                    },
                    IconTarget.For(toggle)),
                MakeRemoveButton(
                    () => DeleteToggle(toggle))));
            return row;
        }

        private static string WithReason(string tip, string reason)
        {
            return reason == null ? tip : string.IsNullOrEmpty(tip) ? reason : tip + "\n" + reason;
        }

        // The name field of a toggle (renaming is delayed until Enter or focus loss).
        private VisualElement BuildNameField(ToggleConfiguration toggle)
        {
            var name = new TextField { value = toggle.toggleName, isDelayed = true };
            name.tooltip = StatusReason(toggle);
            if (focusNameToggleId != null && focusNameToggleId == toggle.Id)
            {
                focusNameToggleId = null;
                name.schedule.Execute(() =>
                {
                    name.Focus();
                    name.SelectAll();
                }).ExecuteLater(120);
            }
            SizeFlexible(name);
            RelaxMinWidth(name);
            name.style.minWidth = HeaderNameMinWidth;
            name.RegisterValueChangedCallback(evt =>
            {
                EditToggle(toggle, "Toggle Tweak: Rename Toggle", () =>
                {
                    toggle.toggleName = evt.newValue;
                });
            });
            return name;
        }

        // The checkbox for the default state of a toggle.
private VisualElement BuildDefaultToggle(ToggleConfiguration toggle)
        {
            var defaultToggle = new Toggle { value = toggle.defaultEnabled };
            defaultToggle.tooltip = "Default state of this toggle in the avatar (checked = on).";
            SizeFixed(defaultToggle, OnWidth);
            defaultToggle.RegisterValueChangedCallback(evt =>
            {
                EditToggle(toggle, "Toggle Tweak: Change Toggle Default", () =>
                {
                    toggle.defaultEnabled = evt.newValue;
                    // (default state saved below)
                });
            });
            return defaultToggle;
        }

        private const float HeaderNameMinWidth = 80f;
        private const float HeaderParentMinWidth = 70f;

        // The parent button in a header: right after the name field, same height, shrinks first down to 70 px.
        private static VisualElement StyleHeaderParentButton(VisualElement button)
        {
            button.style.marginLeft = 2;
            button.style.alignSelf = Align.Stretch;
            button.style.flexShrink = 1;
            return button;
        }

        // The small parent name button that moves a toggle to another menu (grouped list, same choices as before).
        private VisualElement BuildToggleParentButton(ToggleConfiguration toggle)
        {
            string boxId = toggle.Id;
            System.Func<List<string>> choices = () =>
            {
                var groupIds = new List<string> { "" };
                groupIds.AddRange(projectData.groups.Where(g => g != null).Select(g => g.Id));
                return groupIds;
            };
            VisualElement button = MakeMenuPicker(
                () =>
                {
                    string id = toggle.groupId ?? "";
                    return choices().Contains(id) ? id : "";
                },
                choices,
                newId =>
                {
                    // The card captured here may be an old object (Undo made new ones): act on the live card with this id.
                    ToggleConfiguration live = projectData != null && projectData.toggles != null
                        ? projectData.toggles.FirstOrDefault(t => t != null && t.Id == boxId)
                        : null;
                    if (live == null)
                        return;

                    // A full menu offers a "-->" sub-menu (null = the user cancelled).
                    string resolvedGroup = ResolveItemTarget(live.groupId, newId);
                    if (resolvedGroup == null)
                        return;

                    EditToggle(live, "Toggle Tweak: Move Toggle Menu", () =>
                    {
                        live.groupId = resolvedGroup;
                    });
                },
                11f);
            return StyleHeaderParentButton(button);
        }

        // The status text and the green/orange dot of a toggle.
        private VisualElement BuildStatusBox(ToggleConfiguration toggle)
        {
            // Only the dot (saves width).
            // Green only when Apply all would not take it (not out of date): the same test as the action bar count (audit MENUS-2).
            bool isApplied = !IsPendingToggle(toggle);

            // The warning icon is added by the header, left of this fixed dot slot.
            // Green dot = applied, orange dot = not applied (or needs attention).
            return MakeDotSlot(MakeStatusDot(isApplied ? ToggleTweakStyle.Green : ToggleTweakStyle.Orange));
        }

        // A Radial or Puppet (Float) card cannot use GameObject, Component or Material swap actions.
        private static bool IsUnsupportedForKind(ToggleConfiguration toggle, ToggleAction action)
        {
            return (toggle.kind == ToggleKind.Slider || toggle.kind == ToggleKind.Puppet) &&
                   (action.actionType == ToggleActionType.GameObject ||
                    action.actionType == ToggleActionType.Component ||
                    action.actionType == ToggleActionType.MaterialSwap);
        }

        private static int CountUnsupportedActions(ToggleConfiguration toggle)
        {
            int count = 0;
            if (toggle.actions != null)
                foreach (ToggleAction action in toggle.actions)
                    if (action != null && IsUnsupportedForKind(toggle, action))
                        count++;
            return count;
        }

        // While the Scene preview of this card runs, the rows of the actions it shows get a green side bar and tint (Radial:
        // Blend Shape and Material property rows; Bool: the rows used for the shown state; Choice: the row used for the
        // shown option). The row follows the preview (start, stop, Choice option change, an edit that restarts it).
        // A row that ends Off in the preview (object hidden, component off, Off value used, value 0) is grey instead of green,
        // and each lit row gets a tag before its "x" that says what it does there (ON / OFF, the value, the material; Radial:
        // follows the slider).
        private const string PreviewTagName = "tt-preview-tag";

        private void WirePreviewHighlight(VisualElement row, ToggleConfiguration toggle, ToggleAction action)
        {
            bool lit = false;
            StyleColor savedBackground = default(StyleColor);
            StyleFloat savedWidth = default(StyleFloat);
            StyleColor savedColor = default(StyleColor);
            Label tag = MakePreviewTag();
            System.Action refresh = () =>
            {
                GameObjectToggleBuilder.PreviewItem item = null;
                bool on = TogglePreview.IsActiveFor(toggle.Id) && avatarRoot != null &&
                          GameObjectToggleBuilder.PreviewedRows(toggle, avatarRoot, TogglePreview.ActiveMode, TogglePreview.Value,
                              TogglePreview.ChoiceValue).TryGetValue(action, out item);
                if (on && !lit)
                {
                    savedBackground = row.style.backgroundColor;
                    savedWidth = row.style.borderLeftWidth;
                    savedColor = row.style.borderLeftColor;
                    VisualElement host = row.Q(OptionRowHeadName) ?? row;
                    VisualElement remove = host.Q(ActionRemoveName) ?? (host != row && host.childCount > 0 ? host[host.childCount - 1] : null);
                    if (remove != null && remove.parent == host)
                        host.Insert(host.IndexOf(remove), tag);
                    else
                        host.Add(tag);
                }
                else if (!on && lit)
                {
                    row.style.backgroundColor = savedBackground;
                    row.style.borderLeftWidth = savedWidth;
                    row.style.borderLeftColor = savedColor;
                    tag.RemoveFromHierarchy();
                }
                lit = on;
                if (!on)
                    return;
                bool off = GameObjectToggleBuilder.PreviewShowsOff(item);
                Color bar = off ? ToggleTweakStyle.Grey : ToggleTweakStyle.Green;
                row.style.backgroundColor = new Color(bar.r, bar.g, bar.b, 0.16f);
                row.style.borderLeftWidth = 3;
                row.style.borderLeftColor = bar;
                tag.text = GameObjectToggleBuilder.PreviewTagText(item);
                tag.style.backgroundColor = off ? ToggleTweakStyle.Grey : ToggleTweakStyle.GreenButton;
                Color? swatch = GameObjectToggleBuilder.PreviewTagColor(item);
                tag.style.borderLeftWidth = swatch.HasValue ? 10 : 0;
                tag.style.borderLeftColor = swatch ?? Color.clear;
                tag.tooltip = (off ? "Off" : "On") + " in the running Scene preview: " + tag.text;
            };
            row.RegisterCallback<AttachToPanelEvent>(evt =>
            {
                TogglePreview.Changed += refresh;
                TogglePreview.ValueChanged += refresh;
                refresh();
            });
            row.RegisterCallback<DetachFromPanelEvent>(evt =>
            {
                TogglePreview.Changed -= refresh;
                TogglePreview.ValueChanged -= refresh;
            });
        }

        // The small tag of a lit row (text and colors are set by WirePreviewHighlight).
        private static Label MakePreviewTag()
        {
            var tag = new Label { name = PreviewTagName };
            tag.style.height = 16;
            tag.style.flexShrink = 0;
            tag.style.maxWidth = 110;
            tag.style.marginLeft = 3;
            tag.style.paddingLeft = 4;
            tag.style.paddingRight = 4;
            tag.style.alignSelf = Align.Center;
            tag.style.unityTextAlign = TextAnchor.MiddleCenter;
            tag.style.unityFontStyleAndWeight = FontStyle.Bold;
            tag.style.fontSize = 10;
            tag.style.color = Color.white;
            ToggleTweakStyle.Round(tag, 3);
            ToggleTweakUi.Ellipsis(tag, true);
            return tag;
        }

        // Orange left border, light tint and a short "Not used" label on an action the type does not support.
        private static void MarkUnsupportedAction(VisualElement row, ToggleConfiguration toggle, ToggleAction action)
        {
            if (!IsUnsupportedForKind(toggle, action))
                return;
            MarkNotUsed(row, toggle.kind == ToggleKind.Puppet ? "Not used by puppets (the values blend). Remove it before Apply."
                : "Not used by Radial toggles. Remove it before Apply.");
        }

        // A Reaction card that follows a value blends it, like a Radial: no object, component or material swap rows.
        private static bool IsUnusedWhenFollowing(ToggleAction action)
        {
            return action.actionType == ToggleActionType.GameObject ||
                   action.actionType == ToggleActionType.Component ||
                   action.actionType == ToggleActionType.MaterialSwap;
        }

        private static void MarkNotUsed(VisualElement row, string tip)
        {
            Color orange = ToggleTweakStyle.Orange;
            row.style.borderLeftWidth = 3;
            row.style.borderLeftColor = orange;
            row.style.backgroundColor = new Color(orange.r, orange.g, orange.b, 0.12f);
            row.tooltip = tip;

            var label = new Label("Not used");
            label.tooltip = tip;
            label.style.flexShrink = 0;
            label.style.color = ToggleTweakStyle.WarningText;   // dark theme: the same orange; light theme: a darker one, readable on the tint
            label.style.fontSize = 10;
            label.style.marginLeft = 2;
            label.style.marginRight = 3;
            row.Insert(0, label);
        }

        // A Radial or Puppet card blends values: no GameObject, Component or Material swap rows.
        private static bool BlendsOnly(ToggleConfiguration toggle)
        {
            return toggle.kind == ToggleKind.Slider || toggle.kind == ToggleKind.Puppet;
        }

        // The row with the "+ GameObject", "+ BlendShape", "+ Material"... buttons.
        private VisualElement BuildAddActionRow(ToggleConfiguration toggle, bool follows = false)
        {
            bool blends = BlendsOnly(toggle) || follows;
            var addRow = new VisualElement();
            addRow.style.flexDirection = FlexDirection.Row;
            addRow.style.flexWrap = Wrap.Wrap;
            addRow.style.marginLeft = ActionIndent;
            addRow.style.marginTop = 2;

            // "+", the type's icon and its name (the rows above show only the icon).
            var addObject = MakeSmallButton("+ GameObject", null,
                () => AddAction(toggle, ToggleActionType.GameObject));
            ToggleTweakUi.SetButtonIcon(addObject, "GameObject Icon", "+", 14f, "GameObject");
            if (!blends)
                addRow.Add(addObject);

            var addShape = MakeSmallButton("+ BlendShape", null,
                () => AddAction(toggle, ToggleActionType.BlendShape));
            ToggleTweakUi.SetButtonIcon(addShape, "SkinnedMeshRenderer Icon", "+", 14f, "BlendShape");
            addRow.Add(addShape);

            var addMaterial = MakeSmallButton("+ Material",
                "Changes a float or color of a material.",
                () => AddAction(toggle, ToggleActionType.MaterialProperty));
            ToggleTweakUi.SetButtonIcon(addMaterial, "Material Icon", "+", 14f, "Material");
            addRow.Add(addMaterial);

            var addSwap = MakeSmallButton("+ Material swap",
                "Replaces the material in one slot, for example outfit colors in a Choice card.",
                () => AddAction(toggle, ToggleActionType.MaterialSwap));
            ToggleTweakUi.SetButtonIcon(addSwap, "d_PreMatSphere", "+", 14f, "Material swap");
            if (!blends)
                addRow.Add(addSwap);

            var addComponent = MakeSmallButton("+ Component",
                null,
                () => AddAction(toggle, ToggleActionType.Component));
            ToggleTweakUi.SetButtonIcon(addComponent, "cs Script Icon", "+", 14f, "Component");
            if (!blends)
                addRow.Add(addComponent);

            var addTransform = MakeSmallButton("+ Transform", "Changes position, rotation or scale.",
                () => AddAction(toggle, ToggleActionType.Transform));
            ToggleTweakUi.SetButtonIcon(addTransform, "Transform Icon", "+", 14f, "Transform");
            addRow.Add(addTransform);

            // "++" (Add many at once): always shown, like the "+" buttons next to it (dcain, Nov 9).
            addRow.Add(MakeMultiAddButton(toggle));

            return addRow;
        }

        private VisualElement BuildActionRow(ToggleConfiguration toggle, ToggleAction action)
        {
            var row = new VisualElement();
            ToggleTweakUi.Row(row);
            // The first control (margin 2) starts at the same edge as the first control of a preset row.
            row.style.marginLeft = CardRowIndent - 2f;
            row.style.marginTop = 2;

            bool isShape = action.actionType == ToggleActionType.BlendShape;

            // Material property actions have their own row layout.
            if (action.actionType == ToggleActionType.MaterialProperty)
                return BuildMaterialRow(toggle, action, row);
            if (action.actionType == ToggleActionType.MaterialSwap)
                return BuildMaterialSwapRow(toggle, action, row);
            if (action.actionType == ToggleActionType.Component)
                return BuildComponentRow(toggle, action, row);
            if (action.IsTransformAction)
                return BuildTransformRow(toggle, action, row);

            // Action type.
            row.Add(MakeTypePopup(toggle, action));

            // Target object.
            var target = new ObjectField
            {
                objectType = typeof(GameObject),
                allowSceneObjects = true,
                value = GameObjectToggleBuilder.ResolveTarget(avatarRoot, action.targetPath)
            };
            SizeFlexible(target);
            RelaxMinWidth(target);
            // Keeps the object name readable when the row is narrow (set after RelaxMinWidth, which clears it).
            target.style.minWidth = TargetMinWidth;
            target.RegisterValueChangedCallback(evt =>
            {
                GameObject chosen = evt.newValue as GameObject;
                if (chosen != null && !IsValidTarget(chosen))
                {
                    EditorUtility.DisplayDialog(
                        ToggleTweakUi.DialogTitle,
                        "Choose an object inside the avatar, not the avatar root.",
                        "OK");
                    target.SetValueWithoutNotify(evt.previousValue);
                    return;
                }

                if (chosen != null && isShape && chosen.GetComponent<SkinnedMeshRenderer>() == null)
                {
                    EditorUtility.DisplayDialog(
                        ToggleTweakUi.DialogTitle,
                        "A BlendShape action needs an object that has a SkinnedMeshRenderer.",
                        "OK");
                    target.SetValueWithoutNotify(evt.previousValue);
                    return;
                }

                EditToggle(toggle, "Toggle Tweak: Assign Action Target", () =>
                {
                    string newPath = chosen != null
                        ? AvatarDescriptorUtility.PathOf(chosen.transform, avatarRoot.transform)
                        : "";
                    if (newPath != action.targetPath)
                        action.blendShapeName = isShape ? "" : action.blendShapeName;
                    action.targetPath = newPath;
                });
            });
            row.Add(target);

            if (isShape)
            {
                // Blendshape name (typed or picked from the list).
                var shapeName = new TextField { value = action.blendShapeName, isDelayed = true };
                SizeFlexible(shapeName);
                RelaxMinWidth(shapeName);
                shapeName.RegisterValueChangedCallback(evt =>
                {
                    EditToggle(toggle, "Toggle Tweak: Change BlendShape Name", () =>
                    {
                        action.blendShapeName = evt.newValue.Trim();
                    });
                });
                row.Add(shapeName);

                Button pick = ToggleTweakUi.MakePickButton(null, b => ShowBlendShapePicker(toggle, action, b.worldBound), PickWidth);
                UpdatePickButton(pick, action);
                row.Add(pick);

                // [On][slider][Off]: the slider runs 0 to 100 (a typed value outside widens it).
                row.Add(MakeSliderGroup(toggle, action, MakeValueField(toggle, action, true),
                    MakeValueField(toggle, action, false), 0f, 100f, "Toggle Tweak: Change BlendShape Value"));
            }
            else
            {
                var modeOptions = new List<string> { ShowWhenOn, HideWhenOn };
                var modePopup = new PopupField<string>("", modeOptions, action.activeWhenOn ? 0 : 1);
                SizeFixed(modePopup, ModeWidth);
                RelaxMinWidth(modePopup);
                modePopup.RegisterValueChangedCallback(evt =>
                {
                    EditToggle(toggle, "Toggle Tweak: Change Action Mode", () =>
                    {
                        action.activeWhenOn = evt.newValue == ShowWhenOn;
                    });
                });
                row.Add(modePopup);
            }

            row.Add(MakeActionRemoveButton(toggle, action));

            return row;
        }

        private FloatField MakeValueField(ToggleConfiguration toggle, ToggleAction action, bool isOnValue)
        {
            var field = new FloatField { value = isOnValue ? action.onValue : action.offValue, isDelayed = true };
            bool sliderKind = toggle.kind == ToggleKind.Slider;
            field.tooltip = isOnValue
                ? (sliderKind ? "BlendShape value when the Radial is at 1." : "BlendShape value when the toggle is on.")
                : (sliderKind ? "BlendShape value when the Radial is at 0." : "BlendShape value when the toggle is off.");
            SizeFixed(field, ValueWidth);
            RelaxMinWidth(field);
            field.RegisterValueChangedCallback(evt =>
            {
                EditToggle(toggle, "Toggle Tweak: Change BlendShape Value", () =>
                {
                    if (isOnValue) action.onValue = evt.newValue;
                    else action.offValue = evt.newValue;
                });
            });
            return field;
        }

        // The "..." button works when the chosen object has a mesh with blendshapes; otherwise it is off and says why.
        private void UpdatePickButton(Button pick, ToggleAction action)
        {
            SkinnedMeshRenderer renderer = GameObjectToggleBuilder.GetRenderer(avatarRoot, action.targetPath);
            string problem = renderer == null || renderer.sharedMesh == null
                ? "Choose an object with a SkinnedMeshRenderer first."
                : !PropertyPicker.HasBlendShapes(renderer.sharedMesh) ? "This mesh has no blend shapes to pick." : "";
            pick.SetEnabled(problem.Length == 0);
            pick.tooltip = problem;
        }

        private void ShowBlendShapePicker(ToggleConfiguration toggle, ToggleAction action, Rect buttonBounds)
        {
            SkinnedMeshRenderer renderer = GameObjectToggleBuilder.GetRenderer(avatarRoot, action.targetPath);
            if (renderer == null || renderer.sharedMesh == null)
                return;

            List<PickerItem> items = PropertyPicker.ForBlendShapes(renderer.sharedMesh);
            // The text in the name field filters the list; a complete blendshape name is the current choice.
            string filter = (action.blendShapeName ?? "").Trim();
            if (items.Any(i => i.name == filter))
                filter = "";
            PropertyPicker.ShowBlendShapes(buttonBounds, items, filter, action.blendShapeName, item =>
            {
                EditToggle(toggle, "Toggle Tweak: Pick BlendShape", () =>
                {
                    action.blendShapeName = item.name;
                });
            });
        }
    }
}
