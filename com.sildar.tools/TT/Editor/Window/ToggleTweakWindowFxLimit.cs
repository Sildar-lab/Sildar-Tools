using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using VRC.SDK3.Avatars.Components;

namespace Sildar.ToggleTweak.Editor
{
    // The Limit shapes panel of the FX Layers tab: "Limit shapes" in the layer picker row's view switch opens it (TT_ FX copy only). Pick a mesh, tick the
    // blend shapes to cap and give each a max (percent); "Apply" asks first, then every FX clip that goes over a limit gets a TT_ copy scaled by
    // max/100 (Apply tooltip: peak x max / 100). One mesh per Apply: an Apply for another mesh drops the first mesh's limits. "Undo limits" points the FX
    // back at the original clips. The shapes are grouped by their name's first part ("Mouth_O" -> Mouth; FxLimitGroups) in a
    // scroll list; each group folds and has a group box; Collapse All / Expand All sit left of "Mesh". The panel opens on the limits the FX has
    // now (ShapeLimit.Applied, read back from the limit copies): those shapes come ticked with their max, a green tag marks them, a line
    // counts them and each group header says how many it has. Logic: Fx/ShapeLimit.cs.
    public partial class ToggleTweakWindow
    {
        private const float FxLimitDefaultMax = 100f;
        internal const string FxLimitOtherGroup = "Other shapes";
        private const float FxLimitScrollHeight = 360f;

        private bool fxLimitOpen;
        private string fxLimitMesh;   // renderer path; null = the first mesh found
        private readonly Dictionary<string, float> fxLimitMax = new Dictionary<string, float>();      // shape -> max (percent), ticked shapes only
        private readonly HashSet<string> fxLimitTicked = new HashSet<string>();
        private readonly HashSet<string> fxLimitFolded = new HashSet<string>();   // folded group names
        private float fxLimitScroll;   // the list's scroll offset, kept over a rebuild
        private string fxLimitSearch = "";   // the search text of the list (FxLimitMatches)
        // The limits now in the FX for the shown mesh (ShapeLimit.Applied: shape -> max, clips), read on every build. fxLimitLoaded = the
        // controller + mesh + applied limits that were copied into the ticks and maxes; any change (another mesh, an Apply, Undo limits,
        // Ctrl+Z) gives another key and loads them again.
        private Dictionary<string, KeyValuePair<int, int>> fxLimitApplied = new Dictionary<string, KeyValuePair<int, int>>();
        private string fxLimitLoaded;

        // Groups shapes by the part of the name before the first "_" ("Eyelid_Smile_L" -> Eyelid). Names with no "_" and groups
        // of one shape go in "Other shapes" (last). Groups and the shapes in them are sorted by name, case ignored.
        internal static List<KeyValuePair<string, List<string>>> FxLimitGroups(IEnumerable<string> shapes)
        {
            var byPrefix = new Dictionary<string, List<string>>(System.StringComparer.OrdinalIgnoreCase);
            foreach (string shape in shapes)
            {
                int cut = shape.IndexOf('_');
                string key = cut > 0 ? shape.Substring(0, cut) : FxLimitOtherGroup;
                List<string> list;
                if (!byPrefix.TryGetValue(key, out list))
                    byPrefix[key] = list = new List<string>();
                list.Add(shape);
            }
            var other = new List<string>();
            List<string> noPrefix;
            if (byPrefix.TryGetValue(FxLimitOtherGroup, out noPrefix))
            {
                other.AddRange(noPrefix);
                byPrefix.Remove(FxLimitOtherGroup);
            }
            var groups = new List<KeyValuePair<string, List<string>>>();
            foreach (var pair in byPrefix.OrderBy(p => p.Key, System.StringComparer.OrdinalIgnoreCase))
            {
                if (pair.Value.Count == 1)
                    other.Add(pair.Value[0]);
                else
                    groups.Add(new KeyValuePair<string, List<string>>(pair.Key, pair.Value.OrderBy(s => s, System.StringComparer.OrdinalIgnoreCase).ToList()));
            }
            if (other.Count > 0)
                groups.Add(new KeyValuePair<string, List<string>>(FxLimitOtherGroup, other.OrderBy(s => s, System.StringComparer.OrdinalIgnoreCase).ToList()));
            return groups;
        }

        private void ResetFxLimit()
        {
            fxLimitMax.Clear();
            fxLimitTicked.Clear();
            fxLimitScroll = 0f;
            fxLimitLoaded = null;
        }

        // Ticks the applied shapes with their applied max, once per controller + mesh + applied limits, so the panel opens on what the FX
        // has now and an Apply keeps the limits that are not changed. Unapplied edits stay until the applied limits change.
        private void LoadFxLimitApplied(string mesh)
        {
            string key = (fxController != null ? fxController.GetInstanceID() : 0) + "|" + mesh + "|" +
                string.Join(",", fxLimitApplied.OrderBy(p => p.Key, System.StringComparer.Ordinal).Select(p => p.Key + "=" + p.Value.Key).ToArray());
            if (fxLimitLoaded == key)
                return;
            fxLimitMax.Clear();
            fxLimitTicked.Clear();
            foreach (var pair in fxLimitApplied)
            {
                fxLimitTicked.Add(pair.Key);
                fxLimitMax[pair.Key] = pair.Value.Key;
            }
            fxLimitLoaded = key;
        }

        // A group header count: "16 shapes" (or "3 of 16 shapes" while searching), plus ", 2 limited" when the FX limits some of them.
        internal static string FxLimitCountText(int matches, int total, bool searching, int limited)
        {
            string text = searching ? matches + " of " + total + " shapes" : total + (total == 1 ? " shape" : " shapes");
            return limited > 0 ? text + ", " + limited + " limited" : text;
        }

        private Dictionary<string, float> FxLimitsPicked()
        {
            var limits = new Dictionary<string, float>();
            foreach (string shape in fxLimitTicked)
            {
                float max;
                limits[shape] = fxLimitMax.TryGetValue(shape, out max) ? max : FxLimitDefaultMax;
            }
            return limits;
        }

        // The panel under the layer picker row.
        private VisualElement BuildFxLimitPanel()
        {
            VisualElement box = ToggleTweakUi.MakeSettingsSection("Limit shapes",
                "Cap blend shapes: FX clips over a max get a scaled-down TT_ copy.");

            List<string> meshes = ShapeLimit.Meshes(fxController, projectData);
            if (meshes.Count == 0)
            {
                box.Add(ToggleTweakUi.MakeLabel("No FX clip writes a blend shape.", ToggleTweakStyle.LightGrey, null, true));
                box.Add(BuildFxLimitButtons(null));
                return box;
            }
            if (fxLimitMesh == null || !meshes.Contains(fxLimitMesh))
                fxLimitMesh = meshes[0];
            string mesh = fxLimitMesh;
            fxLimitApplied = ShapeLimit.Applied(fxController, projectData, mesh);
            LoadFxLimitApplied(mesh);

            var groupNames = new List<string>();   // filled below, used by the fold pair
            var meshLine = new VisualElement();
            ToggleTweakUi.Row(meshLine);
            meshLine.style.flexShrink = 0;
            InsertFoldAllButtons(meshLine, 0, () => FoldFxLimitGroups(groupNames, true), () => FoldFxLimitGroups(groupNames, false));
            meshLine.Add(ToggleTweakUi.MakeLabel("Mesh"));
            var dropdown = new DropdownField(meshes.Select(m => string.IsNullOrEmpty(m) ? "(avatar root)" : m).ToList(), meshes.IndexOf(mesh));
            dropdown.tooltip = "The mesh whose blend shapes are listed. One mesh per Apply.";
            ToggleTweakUi.Flex(dropdown, 1, 1);
            dropdown.RegisterValueChangedCallback(evt =>
            {
                fxLimitMesh = meshes[Mathf.Max(0, dropdown.index)];
                ResetFxLimit();
                RebuildContent();
            });
            meshLine.Add(dropdown);
            var search = new UnityEditor.UIElements.ToolbarSearchField { value = fxLimitSearch };
            search.tooltip = "Show only the shapes whose name has this text (case ignored). Groups with a match open.";
            search.style.width = 160;
            search.style.flexShrink = 0;
            search.style.marginLeft = 4;
            meshLine.Add(search);
            box.Add(meshLine);

            VRCAvatarDescriptor descriptor = AvatarDescriptorUtility.GetDescriptor(avatarRoot);
            if (LoopLayerFind.HasDescriptorBlink(descriptor))
            {
                Label blink = ToggleTweakUi.MakeLabel("Descriptor blink: clips can't cap the eyelid shape (hover for why).", ToggleTweakStyle.LightGrey, null, true, null, null, null, null, null, 2f);
                blink.tooltip = "The descriptor's blink always drives its shape to 100, and Eyes setup blink cards are left alone.";
                box.Add(blink);
            }
            box.Add(ToggleTweakUi.MakeLabel("One mesh per Apply: Apply for another mesh drops these limits.",
                ToggleTweakStyle.LightGrey, null, true, null, null, null, null, null, 2f));
            int limitedShapes = fxLimitApplied.Count;
            Label applied = ToggleTweakUi.MakeLabel(limitedShapes == 0 ? "No limits applied on this mesh."
                    : "Applied: " + limitedShapes + (limitedShapes == 1 ? " shape" : " shapes") + " limited on this mesh.",
                limitedShapes == 0 ? ToggleTweakStyle.LightGrey : ToggleTweakStyle.OkText, null, true, null, null, null, null, null, 2f);
            applied.tooltip = "Read from the FX: the shapes its clips now cap (green tag on their rows).";
            box.Add(applied);

            List<ShapeUse> shapes = ShapeLimit.Find(fxController, projectData, mesh);
            var uses = new Dictionary<string, ShapeUse>();
            foreach (ShapeUse use in shapes)
                uses[use.shape] = use;

            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.style.maxHeight = FxLimitScrollHeight;
            scroll.style.flexShrink = 0;
            scroll.style.marginTop = 2;
            var filters = new List<System.Func<bool>>();   // each group: apply fxLimitSearch, true when it shows a shape
            foreach (var group in FxLimitGroups(uses.Keys))
            {
                groupNames.Add(group.Key);
                scroll.Add(BuildFxLimitGroup(group.Key, group.Value.Select(s => uses[s]).ToList(), filters));
            }
            Label none = ToggleTweakUi.MakeLabel("No shape matches the search.", ToggleTweakStyle.LightGrey);
            scroll.Add(none);
            System.Action applySearch = () =>
            {
                bool any = false;
                foreach (var filter in filters)
                    any |= filter();
                none.style.display = any ? DisplayStyle.None : DisplayStyle.Flex;
            };
            applySearch();
            search.RegisterValueChangedCallback(evt =>
            {
                fxLimitSearch = evt.newValue ?? "";
                applySearch();
            });
            scroll.verticalScroller.valueChanged += v => fxLimitScroll = v;
            float keep = fxLimitScroll;
            scroll.schedule.Execute(() => scroll.scrollOffset = new Vector2(0f, keep));
            box.Add(scroll);
            box.Add(BuildFxLimitButtons(mesh));
            return box;
        }

        // A group: fold, group box ([x] all / [ ] none / [-] some ticked), name, shape count; its shapes under it.
        // The fold only hides the shapes (no rebuild), so the scroll stays where it is. While a search is typed, only the matching
        // shapes show, the group shows open (its fold state is kept for later), a group with no match hides, and the group box and
        // count only cover the matching shapes. Adds the group's filter to filters.
        // The header is one near-black bar with white text (ToggleTweakStyle.GroupHeaderBg / GroupHeaderText), the same for every group.
        private VisualElement BuildFxLimitGroup(string group, List<ShapeUse> uses, List<System.Func<bool>> filters)
        {
            var root = new VisualElement();
            root.style.flexShrink = 0;
            root.style.marginTop = 5;
            ToggleTweakUi.PickRow head = ToggleTweakUi.MakePickRow(0, true);
            head.Root.style.backgroundColor = ToggleTweakStyle.GroupHeaderBg;
            head.Root.style.paddingTop = 2;
            head.Root.style.paddingBottom = 2;
            head.Name.style.color = ToggleTweakStyle.GroupHeaderText;
            ToggleTweakUi.StyleChecksOnBar(head.Root);   // the group box border stays seen on the dark bar
            head.Name.text = group;
            head.Name.style.unityFontStyleAndWeight = FontStyle.Bold;
            head.Name.tooltip = group == FxLimitOtherGroup ? "Shapes whose name has no \"_\" part shared with another shape." : "Shapes whose name starts with " + group + "_.";
            Color countColor = ToggleTweakStyle.GroupHeaderText;
            countColor.a = 0.7f;   // the count a step dimmer than the name
            int limited = uses.Count(u => fxLimitApplied.ContainsKey(u.shape));
            Label count = ToggleTweakUi.MakeLabel(FxLimitCountText(uses.Count, uses.Count, false, limited), countColor);
            head.Rest.Add(count);
            root.Add(head.Root);

            var body = new VisualElement();
            bool folded = fxLimitFolded.Contains(group);
            body.style.display = folded ? DisplayStyle.None : DisplayStyle.Flex;
            root.Add(body);

            var ticks = new List<Toggle>();
            var lines = new List<VisualElement>();
            System.Func<int, bool> shown = i => FxLimitMatches(uses[i].shape, fxLimitSearch);
            System.Action refresh = () =>
            {
                int total = 0, on = 0;
                for (int i = 0; i < uses.Count; i++)
                {
                    if (!shown(i)) continue;
                    total++;
                    if (fxLimitTicked.Contains(uses[i].shape)) on++;
                }
                ToggleTweakUi.SetGroupBox(head.Box, on, total);
            };
            foreach (ShapeUse use in uses)
            {
                VisualElement line = BuildFxLimitLine(use, ticks, refresh);
                lines.Add(line);
                body.Add(line);
            }
            head.Box.tooltip = "Tick or untick every " + group + " shape (while searching: the matching ones).";
            ToggleTweakUi.OnGroupBox(head.Box, on =>
            {
                for (int i = 0; i < uses.Count; i++)
                {
                    if (!shown(i)) continue;
                    if (on) fxLimitTicked.Add(uses[i].shape); else fxLimitTicked.Remove(uses[i].shape);
                    ticks[i].SetValueWithoutNotify(on);
                }
                refresh();
            });

            System.Action showBody = () =>
            {
                bool searching = !string.IsNullOrWhiteSpace(fxLimitSearch);
                body.style.display = searching || !fxLimitFolded.Contains(group) ? DisplayStyle.Flex : DisplayStyle.None;
            };
            Button fold = null;
            fold = ToggleTweakUi.MakeFoldButton(folded, () =>
            {
                bool nowFolded = !fxLimitFolded.Contains(group);
                if (nowFolded) fxLimitFolded.Add(group); else fxLimitFolded.Remove(group);
                showBody();
                ToggleTweakUi.SetFoldState(fold, nowFolded);
            });
            head.Fold.Add(fold);

            filters.Add(() =>
            {
                bool searching = !string.IsNullOrWhiteSpace(fxLimitSearch);
                int matches = 0;
                for (int i = 0; i < uses.Count; i++)
                {
                    bool show = shown(i);
                    lines[i].style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
                    if (!show) continue;
                    lines[i].style.backgroundColor = matches % 2 == 0 ? ToggleTweakStyle.RowStripeA : ToggleTweakStyle.RowStripeB;   // stripes over the shown rows
                    matches++;
                }
                root.style.display = matches > 0 ? DisplayStyle.Flex : DisplayStyle.None;
                fold.SetEnabled(!searching);
                count.text = FxLimitCountText(matches, uses.Count, searching, limited);
                showBody();
                refresh();
                return matches > 0;
            });
            return root;
        }

        // The search of the Limit shapes list: an empty search matches every shape; else the name holds the text, case ignored.
        internal static bool FxLimitMatches(string shape, string search)
        {
            return string.IsNullOrWhiteSpace(search) || shape.IndexOf(search.Trim(), System.StringComparison.OrdinalIgnoreCase) >= 0;
        }

        // Collapse All / Expand All of the Limit shapes list: folds or opens every group (view state, no Undo step).
        private void FoldFxLimitGroups(List<string> groups, bool fold)
        {
            foreach (string g in groups)
                if (fold) fxLimitFolded.Add(g); else fxLimitFolded.Remove(g);
            RebuildContent();
        }

        // One shape: [x] name, clip count, peak, max slider with a number field. A child of its group row (box under the group's name).
        private VisualElement BuildFxLimitLine(ShapeUse use, List<Toggle> ticks, System.Action refreshGroup)
        {
            string shape = use.shape;
            ToggleTweakUi.PickRow row = ToggleTweakUi.MakePickRow(1, true);
            VisualElement line = row.Root;
            line.style.flexShrink = 0;
            Toggle tick = row.Box;
            tick.SetValueWithoutNotify(fxLimitTicked.Contains(shape));
            tick.tooltip = "Cap " + shape + " in every FX clip that drives it.";
            tick.RegisterValueChangedCallback(evt =>
            {
                if (evt.newValue) fxLimitTicked.Add(shape); else fxLimitTicked.Remove(shape);
                refreshGroup();
            });
            ticks.Add(tick);
            Label name = row.Name;
            name.text = shape;
            name.style.minWidth = 60;
            ToggleTweakUi.Ellipsis(name, true);
            name.tooltip = shape + "\n" + string.Join("\n", use.clips.Take(15).Select(c => c.name).ToArray());
            Label count = ToggleTweakUi.MakeLabel(use.clips.Count + (use.clips.Count == 1 ? " clip" : " clips") + ", peak " + Mathf.RoundToInt(use.peak), ToggleTweakStyle.LightGrey);
            count.tooltip = "Clips that drive this shape and the highest key value in them.";
            ToggleTweakUi.SizeFixed(count, 110f);
            count.style.flexShrink = 0;
            row.Rest.Add(count);
            // "+N cards": Toggle Tweak layers that also write this shape are never limited (empty on other rows, so the sliders line up)
            Label cards = ToggleTweakUi.MakeLabel(use.cards.Count == 0 ? "" : "+" + use.cards.Count + (use.cards.Count == 1 ? " card" : " cards"), ToggleTweakStyle.Orange);
            if (use.cards.Count > 0)
                cards.tooltip = "Not limited: these Toggle Tweak layers set " + shape + " themselves. Change their values in the Menus tab.\n" +
                    string.Join("\n", use.cards.Take(15).ToArray());
            ToggleTweakUi.SizeFixed(cards, 60f);
            cards.style.flexShrink = 0;
            row.Rest.Add(cards);
            // The limit the FX applies now (green dot + max), empty on other rows so the sliders line up.
            KeyValuePair<int, int> now;
            bool isLimited = fxLimitApplied.TryGetValue(shape, out now);
            Label limitTag = ToggleTweakUi.MakeLabel(isLimited ? "● " + now.Key : "", ToggleTweakStyle.OkText);
            if (isLimited)
                limitTag.tooltip = "Applied: limited to " + now.Key + " in " + now.Value + (now.Value == 1 ? " clip." : " clips.");
            ToggleTweakUi.SizeFixed(limitTag, 40f);
            limitTag.style.flexShrink = 0;
            row.Rest.Add(limitTag);
            float max;
            var slider = new Slider(0f, 100f) { showInputField = true };
            slider.SetValueWithoutNotify(fxLimitMax.TryGetValue(shape, out max) ? max : FxLimitDefaultMax);
            slider.tooltip = "The highest value this shape may reach (percent).";
            slider.style.width = 140;
            slider.style.flexShrink = 0;
            slider.RegisterValueChangedCallback(evt =>
            {
                float v = Mathf.Clamp(Mathf.Round(evt.newValue), 0f, 100f);
                fxLimitMax[shape] = v;
                fxLimitTicked.Add(shape);
                tick.SetValueWithoutNotify(true);
                refreshGroup();
                if (v != evt.newValue)
                    slider.SetValueWithoutNotify(v);
            });
            row.Rest.Add(slider);
            return line;
        }

        private VisualElement BuildFxLimitButtons(string mesh)
        {
            var buttons = new VisualElement();
            ToggleTweakUi.Row(buttons);
            buttons.style.flexShrink = 0;
            buttons.style.marginTop = 3;
            buttons.style.justifyContent = Justify.FlexEnd;
            buttons.Add(ToggleTweakUi.MakeSmallButton("Undo limits", "Point the FX back at the original clips (asks first).", ConfirmFxLimitUndo, 0f));
            buttons.Add(ToggleTweakUi.MakeSmallButton("Cancel", "Close the panel; unapplied changes are dropped.", () =>
            {
                fxLimitOpen = false;
                ResetFxLimit();
                RebuildContent();
            }, 4f));
            Button apply = ToggleTweakUi.MakeSmallButton("Apply", "Cap the ticked shapes in every FX clip: peak x max / 100 (asks first).", () => ConfirmFxLimit(mesh), 4f);
            apply.SetEnabled(mesh != null);
            buttons.Add(apply);
            return buttons;
        }

        private void ConfirmFxLimit(string mesh)
        {
            if (!FxCanWriteWd() || mesh == null)
                return;
            Dictionary<string, float> limits = FxLimitsPicked();
            ShapeLimitPlan plan = ShapeLimit.Plan(fxController, projectData, mesh, limits);
            if (plan.error.Length > 0)
            {
                fxMessage = plan.error;
                RebuildContent();
                return;
            }
            if (plan.clips.Count == 0 && plan.restored == 0)
            {
                fxMessage = limits.Count == 0 ? "Tick a shape first." : "Nothing to change: no clip goes over those limits.";
                RebuildContent();
                return;
            }
            string text = "Limit " + limits.Count + (limits.Count == 1 ? " shape" : " shapes") + " on " + (string.IsNullOrEmpty(mesh) ? "(avatar root)" : mesh) + ":\n"
                + plan.clips.Count + (plan.clips.Count == 1 ? " clip" : " clips") + " get a TT_ copy (" + plan.keys + " keys scaled)"
                + (plan.restored > 0 ? ", " + plan.restored + " go back to the original" : "") + ".\n"
                + "The copies go in the ShapeLimits folder next to your Toggle Tweak files; a copy of the FX controller is kept in the Trash folder. Ctrl+Z undoes it.";
            if (!EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, text, "Apply", "Cancel"))
                return;
            FxSwapResult result = ShapeLimit.Run(fxController, projectData, mesh, limits);
            fxLimitLoaded = null;   // the panel reads the new limits back
            fxMessage = result.ok && result.changed == 0 ? "Nothing to change." : ClipSwap.ResultText(result);
            RebuildContent();
        }

        private void ConfirmFxLimitUndo()
        {
            if (!FxCanWriteWd())
                return;
            if (!EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, "Point the FX back at the original clips? The limited copies stay in the ShapeLimits folder.", "Undo limits", "Cancel"))
                return;
            FxSwapResult result = ShapeLimit.Restore(fxController, projectData);
            fxLimitLoaded = null;
            fxMessage = result.ok && result.changed == 0 ? "No limited clips in the FX." : ClipSwap.ResultText(result);
            RebuildContent();
        }
    }
}
