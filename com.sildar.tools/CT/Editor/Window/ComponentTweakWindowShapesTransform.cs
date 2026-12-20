using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Sildar.ToggleTweak.Editor;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ComponentTweak.Editor
{
    // Shapes tab, Transform view: the bones of the work avatar's armature that differ from the avatar prefab (or carry a Modular Avatar
    // Scale Adjuster), in a fold per body region with P / R / S / MA values and a reset arrow; the bottom bar has Load... / Save... /
    // Reset to prefab. Load shows a "now -> after" review (tick per bone and per value, "not found" fold) and Apply is one Undo step.
    // The work is done by BoneTransforms and TransformsFile; this file is the view state, the switch row and the lists.
    public partial class ComponentTweakWindow
    {
        // The switch at the top of the Shapes tab: false = Blendshapes, true = Transform. Only one view is built at a time.
        [SerializeField] private bool shapesTransformView;
        [NonSerialized] private string shapesTfSearch = "";
        [NonSerialized] private bool shapesTfAllBones;                                            // Filter: false = Changed, true = All bones
        [NonSerialized] private readonly HashSet<string> shapesTfClosed = new HashSet<string>(); // folded regions of the list
        [NonSerialized] private int shapesTfChanged;                                             // bones the list shows as changed (bottom bar)
        [NonSerialized] private string shapesTfSig = "";                                         // what the list was built from (a poll compares it)
        [NonSerialized] private TransformsLoad shapesTfLoad;                                     // the file waiting for Apply
        [NonSerialized] private readonly HashSet<string> shapesTfSkip = new HashSet<string>();   // TransformsFile.Key(path) / Key(path, kind) unticked
        [NonSerialized] private readonly HashSet<string> shapesTfLoadOpen = new HashSet<string>();
        [NonSerialized] private bool shapesTfNotFoundOpen;
        private static readonly string[] TransformFilterNames = { "Changed", "All bones" };

        // [Blendshapes | Transform]: a view switch (ToggleTweakUi.MakeViewSwitch), the open view green.
        private VisualElement MakeShapesSwitch()
        {
            VisualElement row = ToggleTweakUi.MakeViewSwitch(new[] { "Blendshapes", "Transform" },
                new[] { "Sliders of the avatar's blendshapes.", "Bones you moved, turned or scaled: list, save, load, reset." },
                shapesTransformView ? 1 : 0, pick => SetShapesView(pick == 1));
            row.style.marginBottom = 2;
            row[0].name = "ShapesViewBlend";
            row[1].name = "ShapesViewTransform";
            return row;
        }

        internal void SetShapesView(bool transform)
        {
            if (shapesTransformView == transform)
                return;
            shapesTransformView = transform;
            shapesLoad = null;
            shapesTfLoad = null;
            shapesTfXfer = false;
            if (currentTab == "shapes")
                RebuildContent();
        }

        // The Transform view's bar, list and bottom bar (BuildShapesTab calls it instead of the blendshape ones).
        private void BuildTransformParts(VisualElement area)
        {
            var bar = new VisualElement();
            bar.style.flexDirection = FlexDirection.Row;
            bar.style.alignItems = Align.Center;
            bar.style.flexShrink = 0;
            bar.style.marginBottom = 2;
            bar.Add(MakeFoldIconButton("d_scrollup", "Collapse All", () => FoldAllTransform(true), 0f));
            bar.Add(MakeFoldIconButton("d_scrolldown", "Expand All", () => FoldAllTransform(false), -1f));
            var search = new ToolbarSearchField { value = shapesTfSearch };
            search.name = "TransformSearch";
            search.tooltip = "Bone names and paths. Only the matching bones are listed.";
            search.style.flexGrow = 1;
            search.style.flexShrink = 1;
            search.style.marginLeft = 6;
            search.RegisterValueChangedCallback(evt =>
            {
                shapesTfSearch = evt.newValue ?? "";
                FillShapesBody();
            });
            bar.Add(search);
            var filter = new DropdownField(new List<string>(TransformFilterNames), shapesTfAllBones ? 1 : 0);
            filter.name = "TransformFilter";
            filter.tooltip = "Changed: bones that differ from the avatar prefab, or have a Modular Avatar Scale Adjuster. All bones: the whole armature.";
            filter.style.width = 100;
            filter.style.flexShrink = 0;
            filter.style.marginLeft = 4;
            filter.RegisterValueChangedCallback(evt =>
            {
                shapesTfAllBones = evt.newValue == TransformFilterNames[1];
                FillShapesBody();
            });
            bar.Add(filter);
            Button refresh = ToggleTweakUi.MakeSmallButton("", "Read the bones again.", FillShapesBody, 4);
            refresh.name = "TransformRefresh";
            ToggleTweakUi.SetLucideButtonIcon(refresh, "refresh-cw", "d_Refresh");
            bar.Add(refresh);
            shapesBar = bar;
            area.Add(bar);

            shapesScroll = new ScrollView(ScrollViewMode.Vertical);
            shapesScroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            shapesScroll.style.flexGrow = 1;
            shapesScroll.style.flexShrink = 1;
            area.Add(shapesScroll);

            shapesBottom = MakeBottomBar();
            area.Add(shapesBottom);
            // Undo, the Inspector or a slider change a bone: the list reads it again by itself (only when its values changed).
            shapesScroll.schedule.Execute(() =>
            {
                if (!shapesTransformView || shapesTfLoad != null || shapesTfXfer || workAvatar == null || shapesScroll == null || shapesScroll.panel == null)
                    return;
                if (TransformSignature(BoneTransforms.List(workAvatar, shapesTfAllBones)) != shapesTfSig)
                    FillShapesBody();
            }).Every(500);
            FillShapesBody();
        }

        private static string TransformSignature(List<BoneEntry> list)
        {
            var sb = new StringBuilder();
            foreach (BoneEntry e in list)
            {
                if (e.bone == null)
                    continue;
                sb.Append(e.path).Append('|').Append(e.pos.ToString("F4")).Append(e.rot.ToString("F4")).Append(e.scale.ToString("F4"));
                if (e.hasMa)
                    sb.Append(e.maScale.ToString("F4"));
                sb.Append(';');
            }
            return sb.ToString();
        }

        private void FoldAllTransform(bool fold)
        {
            shapesTfClosed.Clear();
            if (fold)
                foreach (string g in CopyTransforms.Groups)
                    shapesTfClosed.Add(g);
            FillShapesBody();
        }

        // The list area of the Transform view (FillShapesBody calls it first when the view is open).
        private void FillTransformBody()
        {
            if (shapesScroll == null)
                return;
            Vector2 offset = shapesScroll.scrollOffset;
            VisualElement body = shapesScroll.contentContainer;
            body.Clear();
            if (workAvatarField != null)
                workAvatarField.SetValueWithoutNotify(workAvatar);
            UpdateWorkAvatarNote();
            if (shapesTfLoad != null && shapesTfLoad.avatar != workAvatar)
                shapesTfLoad = null;   // a loaded list belongs to its avatar
            if (shapesTfXfer && shapesTfXferAvatar != workAvatar)
                shapesTfXfer = false;   // a review belongs to its avatar
            if (shapesBar != null)
                shapesBar.style.display = shapesTfLoad != null || shapesTfXfer ? DisplayStyle.None : DisplayStyle.Flex;
            if (workAvatar == null)
            {
                shapesTfChanged = 0;
                FillShapesBottom();
                body.Add(MakeEmptyState("No avatar chosen yet. Pick the Avatar above."));
                return;
            }
            if (BoneTransforms.ArmatureRoot(workAvatar) == null)
            {
                shapesTfChanged = 0;
                FillShapesBottom();
                body.Add(MakeEmptyState(workAvatar.name + " has no armature (no humanoid Hips and no child named Armature)."));
                return;
            }
            List<BoneEntry> all = BoneTransforms.List(workAvatar, true);
            shapesTfChanged = all.Count(e => e.Changed);
            shapesTfSig = TransformSignature(shapesTfAllBones ? all : all.FindAll(e => e.Changed));
            shapesTfXferPlan = shapesTfXfer ? BoneTransfer.Plan(workAvatar, shapesTfTo, shapesTfXferOptions) : null;
            FillShapesBottom();
            if (shapesTfXfer)
            {
                FillTransferBody(body);
                return;
            }
            if (shapesTfLoad != null)
            {
                FillTransformLoad(body);
                return;
            }
            string q = (shapesTfSearch ?? "").Trim();
            List<BoneEntry> shown = all.FindAll(e => (shapesTfAllBones || e.Changed)
                && (q.Length == 0 || e.path.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0));
            if (shown.Count == 0)
            {
                body.Add(MakeEmptyState(q.Length > 0 ? "No bone matches \"" + q + "\"."
                    : shapesTfAllBones ? workAvatar.name + " has no bones." : "No bone differs from the prefab. Move a bone, or pick All bones."));
                return;
            }
            if (!shown.Any(e => e.hasRef) && shapesTfChanged == 0)
                body.Add(ToggleTweakUi.MakeLabel("This avatar has no prefab to compare with: only Scale Adjusters show as changed.", ToggleTweakStyle.NoteText, null, true));
            foreach (string group in CopyTransforms.Groups)
            {
                List<BoneEntry> inGroup = shown.FindAll(e => e.group == group);
                if (inGroup.Count > 0)
                    body.Add(MakeTransformGroup(group, inGroup, q.Length > 0));
            }
            shapesScroll.schedule.Execute(() => shapesScroll.scrollOffset = offset);
        }

        private VisualElement MakeTransformGroup(string group, List<BoneEntry> list, bool searching)
        {
            var fold = new Foldout { text = group + "  (" + list.Count + ")", value = searching || !shapesTfClosed.Contains(group) };
            fold.name = "TransformGroup";
            fold.style.marginTop = 2;
            DarkHeader(fold);
            bool built = false;
            Action build = () =>
            {
                if (built)
                    return;
                built = true;
                for (int i = 0; i < list.Count; i++)
                    fold.Add(MakeTransformRow(list[i], i % 2 == 0 ? ShapeRowDark : ShapeRowLight));
            };
            if (fold.value)
                build();
            fold.RegisterValueChangedCallback(evt =>
            {
                if (evt.target != fold)
                    return;
                if (evt.newValue)
                {
                    shapesTfClosed.Remove(group);
                    build();
                }
                else
                    shapesTfClosed.Add(group);
            });
            return fold;
        }

        private static string V3(Vector3 v, string format = "0.###")
        {
            return v.x.ToString(format) + "  " + v.y.ToString(format) + "  " + v.z.ToString(format);
        }

        // [name] [P / R / S / MA values of what differs] ... [↺]. A click on the row selects the bone in the Hierarchy.
        private VisualElement MakeTransformRow(BoneEntry e, Color stripe)
        {
            var row = new VisualElement();
            row.name = "TransformRow";
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            row.style.backgroundColor = stripe;
            row.tooltip = e.path + "\nClick: select the bone.";
            Label name = ToggleTweakUi.MakeLabel(e.bone != null ? e.bone.name : e.path, null, e.Changed ? FontStyle.Bold : FontStyle.Normal);
            name.style.width = 150;
            name.style.minWidth = 70;
            name.style.flexShrink = 1;
            ToggleTweakUi.Ellipsis(name, true);
            row.Add(name);
            var values = new VisualElement();
            values.style.flexGrow = 1;
            values.style.flexShrink = 1;
            values.style.minWidth = 0;
            values.style.marginLeft = 4;
            if (e.posChanged)
                values.Add(MakeTransformValue("P", "Position (local)", ToggleTweakStyle.Blue, V3(e.pos), "prefab " + V3(e.refPos)));
            if (e.rotChanged)
                values.Add(MakeTransformValue("R", "Rotation (local euler angles)", ToggleTweakUi.FloatBadgeColor, V3(e.rot.eulerAngles, "0.#"),
                    "prefab " + V3(e.refRot.eulerAngles, "0.#")));
            if (e.scaleChanged)
                values.Add(MakeTransformValue("S", "Scale (local)", ToggleTweakStyle.Yellow, V3(e.scale), "prefab " + V3(e.refScale)));
            if (e.hasMa)
                values.Add(MakeTransformValue("MA", "Modular Avatar Scale Adjuster scale (multiplies the bone's scale at build time)", ToggleTweakStyle.Green,
                    V3(e.maScale), e.MaChanged ? "default 1  1  1" : "no change"));
            if (values.childCount == 0)
                values.Add(ToggleTweakUi.MakeLabel("same as the prefab", ToggleTweakStyle.LightGrey, null, false));
            row.Add(values);
            var revert = new Button { text = "↺", tooltip = "Back to the prefab's values (and the Scale Adjuster back to 1)." };
            revert.name = "TransformReset";
            revert.style.width = 22;
            revert.style.flexShrink = 0;
            revert.style.marginLeft = 4;
            revert.style.visibility = e.Changed ? Visibility.Visible : Visibility.Hidden;   // keeps the column
            revert.clicked += () =>
            {
                BoneTransforms.Reset(new List<BoneEntry> { e });
                FillShapesBody();
            };
            row.Add(revert);
            row.RegisterCallback<ClickEvent>(evt =>
            {
                if (evt.target is Button || e.bone == null)
                    return;
                Selection.activeGameObject = e.bone.gameObject;
                EditorGUIUtility.PingObject(e.bone.gameObject);
            });
            return row;
        }

        private static VisualElement MakeTransformValue(string letter, string tip, Color color, string now, string was)
        {
            var line = new VisualElement();
            line.style.flexDirection = FlexDirection.Row;
            line.style.alignItems = Align.Center;
            Label badge = ToggleTweakUi.MakeBadge(letter, tip, color);
            badge.style.marginRight = 3;
            line.Add(badge);
            line.Add(ToggleTweakUi.MakeLabel(now, null, null, false));
            Label ref2 = ToggleTweakUi.MakeLabel("(" + was + ")", ToggleTweakStyle.LightGrey, null, false);
            ref2.style.marginLeft = 6;
            ref2.style.flexShrink = 1;
            ToggleTweakUi.Ellipsis(ref2, true);
            line.Add(ref2);
            return line;
        }

        // ---- bottom bar ----

        private void FillTransformBottom()
        {
            if (shapesBottom == null)
                return;
            shapesBottom.Clear();
            if (shapesTfXfer)
            {
                FillTransferBottom();
                return;
            }
            if (shapesTfLoad != null)
            {
                int n = TransformTicked(shapesTfLoad);
                Label info = ToggleTweakUi.MakeLabel(shapesTfLoad.same + " already the same", ToggleTweakStyle.NoteText, null, false);
                info.style.flexGrow = 1;
                info.style.flexShrink = 1;
                info.style.alignSelf = Align.Center;
                ToggleTweakUi.Ellipsis(info, true);
                shapesBottom.Add(info);
                Button cancel = ToggleTweakUi.MakeSmallButton("Cancel", "Leave the loaded file; nothing changes.", CancelTransformLoad);
                cancel.name = "TransformCancel";
                shapesBottom.Add(cancel);
                Button apply = ToggleTweakUi.MakeSmallButton("Apply" + (n > 0 ? " (" + n + ")" : ""),
                    "Set the checked values of the file on " + workAvatar.name + ". Ctrl+Z undoes it in one step.", ApplyTransformLoad);
                apply.name = "TransformApply";
                ToggleTweakUi.StyleApplyButton(apply);
                apply.SetEnabled(n > 0);
                shapesBottom.Add(apply);
                return;
            }
            Label count = ToggleTweakUi.MakeLabel("Changed: " + shapesTfChanged, ToggleTweakStyle.NoteText, null, false);
            count.name = "TransformCount";
            count.style.flexGrow = 1;
            count.style.flexShrink = 1;
            count.style.alignSelf = Align.Center;
            shapesBottom.Add(count);
            bool has = workAvatar != null && BoneTransforms.ArmatureRoot(workAvatar) != null;
            Button transfer = ToggleTweakUi.MakeSmallButton("Transfer...", "Copy the changed bones onto an outfit or hair armature of this avatar. You see what changes before Apply.", OpenTransfer);
            transfer.name = "TransformTransfer";
            transfer.SetEnabled(has && shapesTfChanged > 0);
            shapesBottom.Add(transfer);
            Button load = ToggleTweakUi.WithLucide(ToggleTweakUi.MakeSmallButton("Load...", "Read a transforms file and see what it would change. Nothing changes until you press Apply.", LoadTransformsFile, 4), "folder-open", "Load...");
            load.name = "TransformLoad";
            load.SetEnabled(has);
            shapesBottom.Add(load);
            Button save = ToggleTweakUi.WithLucide(ToggleTweakUi.MakeSmallButton("Save...", "Write the position, rotation and scale of every changed bone (and Scale Adjusters) to a transforms file (text).", SaveTransformsFile, 4), "save", "Save...");
            save.name = "TransformSave";
            save.SetEnabled(has);
            shapesBottom.Add(save);
            Button reset = ToggleTweakUi.MakeSmallButton("Reset to prefab", "Put every changed bone back to its prefab values and Scale Adjusters to 1. Ctrl+Z undoes it in one step.", ResetTransformsToPrefab, 4);
            reset.name = "TransformResetAll";
            reset.SetEnabled(has && shapesTfChanged > 0);
            shapesBottom.Add(reset);
        }

        private void ResetTransformsToPrefab()
        {
            if (workAvatar == null)
                return;
            int n = BoneTransforms.Reset(BoneTransforms.List(workAvatar, false));
            FillShapesBody();
            ShowShapesNote(n + (n == 1 ? " bone" : " bones") + " back to the prefab. Ctrl+Z undoes it.");
        }

        private void SaveTransformsFile()
        {
            if (workAvatar == null)
                return;
            string path = EditorUtility.SaveFilePanel(DialogTitle, "", workAvatar.name + "-transforms", "json");
            if (string.IsNullOrEmpty(path))
                return;
            string note = WriteTransformsFile(path);
            if (note != null && note.StartsWith("Could not"))
                EditorUtility.DisplayDialog(DialogTitle, note, "OK");
            else if (note != null)
                ShowShapesNote(note);
        }

        // Writes the file; returns the line to show ("Saved n bones to x.json." or "Could not write ...").
        internal string WriteTransformsFile(string path)
        {
            if (workAvatar == null)
                return "Pick the Avatar first.";
            TransformsFileData data = TransformsFile.Capture(workAvatar);
            try
            {
                TransformsFile.Write(path, data);
            }
            catch (Exception ex)
            {
                return "Could not write the file: " + ex.Message;
            }
            return "Saved " + data.bones.Count + (data.bones.Count == 1 ? " bone" : " bones") + " to " + Path.GetFileName(path) + ".";
        }

        private void LoadTransformsFile()
        {
            if (workAvatar == null)
                return;
            string path = EditorUtility.OpenFilePanel(DialogTitle, "", "json");
            if (string.IsNullOrEmpty(path))
                return;
            string error = StartTransformsLoad(path);
            if (error != null)
                EditorUtility.DisplayDialog(DialogTitle, error, "OK");
        }

        // Reads the file and shows its list. Returns the reason when the file can not be used, else null.
        internal string StartTransformsLoad(string path)
        {
            if (workAvatar == null)
                return "Pick the Avatar first.";
            string error;
            TransformsFileData data = TransformsFile.Read(path, out error);
            if (data == null)
                return error;
            shapesTfLoad = TransformsFile.Plan(data, workAvatar, Path.GetFileName(path));
            shapesTfSkip.Clear();
            shapesTfLoadOpen.Clear();
            shapesTfNotFoundOpen = shapesTfLoad.entries.Count == 0;
            foreach (TransformsEntry c in shapesTfLoad.entries)
            {
                shapesTfLoadOpen.Add(c.group);
                break;   // the first region opens, the rest start closed
            }
            FillShapesBody();
            return null;
        }

        private void CancelTransformLoad()
        {
            shapesTfLoad = null;
            FillShapesBody();
        }

        private void ApplyTransformLoad()
        {
            if (shapesTfLoad == null)
                return;
            int changed = TransformsFile.Apply(shapesTfLoad, shapesTfSkip);
            shapesTfLoad = null;
            FillShapesBody();
            ShowShapesNote(changed + (changed == 1 ? " bone" : " bones") + " set. Ctrl+Z undoes it.");
        }

        // ---- Load review ----

        private static bool[] DiffKinds(TransformsEntry e)
        {
            return new[] { e.posDiff, e.rotDiff, e.scaleDiff, e.maDiff };
        }

        private static readonly string[] TransformKinds =
            { TransformsFile.KindPosition, TransformsFile.KindRotation, TransformsFile.KindScale, TransformsFile.KindMa };

        // True when something of the entry is still ticked (bone not left out, at least one differing kind not left out).
        private bool TransformEntryOn(TransformsEntry e)
        {
            if (shapesTfSkip.Contains(TransformsFile.Key(e.path)))
                return false;
            bool[] d = DiffKinds(e);
            for (int i = 0; i < 4; i++)
                if (d[i] && !shapesTfSkip.Contains(TransformsFile.Key(e.path, TransformKinds[i])))
                    return true;
            return false;
        }

        private int TransformTicked(TransformsLoad load)
        {
            return load.entries.Count(TransformEntryOn);
        }

        private void FillTransformLoad(VisualElement body)
        {
            TransformsLoad load = shapesTfLoad;
            int ticked = TransformTicked(load);
            Label title = ToggleTweakUi.MakeLabel("Loaded " + load.fileName, null, FontStyle.Bold);
            title.tooltip = "Nothing has changed yet. Uncheck what to leave out, then Apply.";
            Label count = ToggleTweakUi.MakeLabel(ticked + " of " + load.entries.Count + " checked", TickCountColor(ticked, load.entries.Count));
            VisualElement header = MakeSplitRow(title, count);
            header.style.marginBottom = 2;
            body.Add(header);
            foreach (string note in load.byName)
                body.Add(ToggleTweakUi.MakeLabel("Matched by bone name only: " + note, ToggleTweakStyle.NoteText, null, true));
            if (load.entries.Count == 0)
                body.Add(MakeEmptyState("Nothing to change: " + load.same + " bones of the file already have its values."));
            foreach (string group in CopyTransforms.Groups)
            {
                List<TransformsEntry> inGroup = load.entries.FindAll(c => c.group == group);
                if (inGroup.Count > 0)
                    body.Add(MakeTransformLoadGroup(group, inGroup));
            }
            if (load.notFound.Count > 0)
            {
                var fold = new Foldout { text = "Not found (" + load.notFound.Count + ")", value = shapesTfNotFoundOpen };
                fold.name = "TransformNotFound";
                fold.tooltip = "Bones of the file that " + load.avatar.name + " does not have. They are left alone.";
                DarkHeader(fold);
                fold.style.marginTop = 4;
                const int maxLines = 200;
                for (int i = 0; i < load.notFound.Count && i < maxLines; i++)
                    fold.Add(ToggleTweakUi.MakeLabel(load.notFound[i], ToggleTweakStyle.LightGrey, null, false));
                if (load.notFound.Count > maxLines)
                    fold.Add(ToggleTweakUi.MakeLabel("+" + (load.notFound.Count - maxLines) + " more", ToggleTweakStyle.LightGrey));
                fold.RegisterValueChangedCallback(evt =>
                {
                    if (evt.target == fold)
                        shapesTfNotFoundOpen = evt.newValue;
                });
                body.Add(fold);
            }
        }

        // One body region of the loaded file: a tick for all its bones, "n of m checked", then a block per bone.
        private VisualElement MakeTransformLoadGroup(string group, List<TransformsEntry> list)
        {
            int ticked = list.Count(TransformEntryOn);
            bool open = shapesTfLoadOpen.Contains(group);
            var box = new VisualElement();
            ToggleTweakUi.PickRow groupRow = MakePickCheck(0, true, group, group + "\nCheck or uncheck every bone of this region below.", FontStyle.Bold);
            groupRow.Fold.Add(ToggleTweakUi.MakeFoldButton(!open, () =>
            {
                if (!shapesTfLoadOpen.Remove(group))
                    shapesTfLoadOpen.Add(group);
                FillShapesBody();
            }));
            ToggleTweakUi.SetGroupBox(groupRow.Box, ticked, list.Count);
            ToggleTweakUi.OnGroupBox(groupRow.Box, on =>
            {
                foreach (TransformsEntry c in list)
                {
                    shapesTfSkip.Remove(TransformsFile.Key(c.path));
                    if (on)
                        foreach (string kind in TransformKinds)
                            shapesTfSkip.Remove(TransformsFile.Key(c.path, kind));   // ticking the region ticks every value again
                    else
                        shapesTfSkip.Add(TransformsFile.Key(c.path));
                }
                FillShapesBody();
            });
            Label count = ToggleTweakUi.MakeLabel(ticked + " of " + list.Count + " checked", TickCountColor(ticked, list.Count));
            VisualElement bar = MakeSplitRow(groupRow.Root, count);
            ToggleTweakUi.StyleSectionBar(bar, GroupBarColor(ticked));
            bar.style.marginTop = 4;
            box.Add(bar);
            if (!open)
                return box;
            var rows = new VisualElement();
            rows.style.marginLeft = CopyBarInset;
            rows.style.marginTop = 2;
            rows.style.marginBottom = 4;
            for (int i = 0; i < list.Count; i++)
                rows.Add(MakeTransformLoadBone(list[i], i % 2 == 1));
            box.Add(rows);
            return box;
        }

        private VisualElement MakeTransformLoadBone(TransformsEntry c, bool tinted)
        {
            string boneKey = TransformsFile.Key(c.path);
            bool boneOff = shapesTfSkip.Contains(boneKey);
            string tip = c.path + (c.filePath != c.path ? "\n(file: " + c.filePath + ")" : "");
            var block = new VisualElement();
            block.name = "TransformLoadBone";
            block.tooltip = tip;
            block.style.paddingTop = 1;
            block.style.paddingBottom = 1;
            if (tinted)
                block.style.backgroundColor = ToggleTweakStyle.BoxTint;
            ToggleTweakStyle.Round(block, 2);
            if (boneOff)
                block.style.opacity = 0.55f;
            ToggleTweakUi.PickRow tick = MakePickCheck(1, true, c.bone != null ? c.bone.name : c.path, tip);
            tick.Box.SetValueWithoutNotify(!boneOff);
            tick.Box.RegisterValueChangedCallback(evt =>
            {
                shapesTfSkip.Remove(boneKey);
                if (!evt.newValue)
                    shapesTfSkip.Add(boneKey);
                FillShapesBody();
            });
            block.Add(tick.Root);
            bool[] d = DiffKinds(c);
            AddKindLine(block, c, d[0], 0, "P", "Position (local)", ToggleTweakStyle.Blue, V3(c.fromPos), V3(c.toPos));
            AddKindLine(block, c, d[1], 1, "R", "Rotation (local euler angles)", ToggleTweakUi.FloatBadgeColor,
                V3(c.fromRot.eulerAngles, "0.#"), V3(c.toRot.eulerAngles, "0.#"));
            AddKindLine(block, c, d[2], 2, "S", "Scale (local)", ToggleTweakStyle.Yellow, V3(c.fromScale), V3(c.toScale));
            AddKindLine(block, c, d[3], 3, "MA", "Modular Avatar Scale Adjuster scale", ToggleTweakStyle.Green, V3(c.fromMa), V3(c.toMa));
            return block;
        }

        // A value line with its own tick (a value left out stays as it is).
        private void AddKindLine(VisualElement block, TransformsEntry c, bool differs, int kind, string letter, string tip, Color color, string from, string to)
        {
            if (!differs)
                return;
            string key = TransformsFile.Key(c.path, TransformKinds[kind]);
            var line = new VisualElement();
            line.style.flexDirection = FlexDirection.Row;
            line.style.alignItems = Align.Center;
            line.style.marginLeft = ToggleTweakUi.PickBoxX(1, true);
            var box = new Toggle { name = "TransformKindBox" };
            box.tooltip = "Check to set this value.";
            box.SetValueWithoutNotify(!shapesTfSkip.Contains(key));
            box.RegisterValueChangedCallback(evt =>
            {
                shapesTfSkip.Remove(key);
                if (!evt.newValue)
                    shapesTfSkip.Add(key);
                FillShapesBody();
            });
            box.style.marginRight = 2;
            line.Add(box);
            line.Add(MakeXformValueLine(ToggleTweakUi.MakeBadge(letter, tip, color), from, to, ToggleTweakStyle.NoteText, tip));
            block.Add(line);
        }
    }
}
