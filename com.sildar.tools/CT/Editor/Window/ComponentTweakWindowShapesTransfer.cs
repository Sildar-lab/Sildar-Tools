using System;
using System.Collections.Generic;
using System.Linq;
using Sildar.ToggleTweak.Editor;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ComponentTweak.Editor
{
    // Shapes tab, Transform view, Transfer...: copies the avatar's bone changes onto an outfit or hair armature of the same avatar. The review
    // takes the place of the list (like Load): From (the avatar's armature, read only), To (pick), the three value ticks, "Matched n", a tick
    // per bone with now -> after, Cancel / Apply (one Undo step). The matching and the values are BoneTransfer; this file is the review.
    public partial class ComponentTweakWindow
    {
        [NonSerialized] private bool shapesTfXfer;                                               // the review is open
        [NonSerialized] private GameObject shapesTfXferAvatar;                                   // the avatar the review belongs to
        [NonSerialized] private Transform shapesTfTo;                                            // the armature to copy to
        [NonSerialized] private readonly TransferOptions shapesTfXferOptions = new TransferOptions();
        [NonSerialized] private TransferPlan shapesTfXferPlan;                                   // made again on every fill
        [NonSerialized] private readonly HashSet<string> shapesTfXferSkip = new HashSet<string>();   // TransferEntry.path of the unticked bones
        [NonSerialized] private readonly HashSet<string> shapesTfXferOpen = new HashSet<string>();
        [NonSerialized] private bool shapesTfXferNotFoundOpen;

        internal void OpenTransfer()
        {
            if (workAvatar == null)
                return;
            shapesTfXfer = true;
            shapesTfXferAvatar = workAvatar;
            shapesTfTo = null;
            shapesTfXferSkip.Clear();
            shapesTfXferOpen.Clear();
            shapesTfXferNotFoundOpen = false;
            FillShapesBody();
        }

        internal void CancelTransfer()
        {
            shapesTfXfer = false;
            shapesTfXferPlan = null;
            FillShapesBody();
        }

        internal void SetTransferTarget(Transform to)
        {
            shapesTfTo = to;
            shapesTfXferSkip.Clear();
            shapesTfXferOpen.Clear();
            shapesTfXferNotFoundOpen = false;
            if (to != null && workAvatar != null)
                foreach (TransferEntry e in BoneTransfer.Plan(workAvatar, to, shapesTfXferOptions).entries)
                {
                    shapesTfXferOpen.Add(e.group);   // the first region opens, the rest start closed
                    break;
                }
            FillShapesBody();
        }

        private int TransferTicked()
        {
            TransferPlan p = shapesTfXferPlan;
            return p == null ? 0 : p.entries.Count(e => e.blocker == null && !shapesTfXferSkip.Contains(e.path));
        }

        internal void ApplyTransfer()
        {
            if (!shapesTfXfer || shapesTfXferPlan == null)
                return;
            int changed = BoneTransfer.Apply(shapesTfXferPlan, shapesTfXferSkip);
            shapesTfXfer = false;
            shapesTfXferPlan = null;
            FillShapesBody();
            ShowShapesNote(changed + (changed == 1 ? " bone" : " bones") + " set on " + (shapesTfTo != null ? shapesTfTo.name : "the target") + ". Ctrl+Z undoes it.");
        }

        // Bottom bar of the review: "n already the same", Cancel, Apply (n).
        private void FillTransferBottom()
        {
            int n = TransferTicked();
            Label info = ToggleTweakUi.MakeLabel((shapesTfXferPlan != null ? shapesTfXferPlan.same : 0) + " already the same", ToggleTweakStyle.LightGrey, null, false);
            info.style.flexGrow = 1;
            info.style.flexShrink = 1;
            info.style.alignSelf = Align.Center;
            ToggleTweakUi.Ellipsis(info, true);
            shapesBottom.Add(info);
            Button cancel = ToggleTweakUi.MakeSmallButton("Cancel", "Leave the review; nothing changes.", CancelTransfer);
            cancel.name = "TransferCancel";
            shapesBottom.Add(cancel);
            Button apply = ToggleTweakUi.MakeSmallButton("Apply" + (n > 0 ? " (" + n + ")" : ""),
                "Set the checked bones of the target armature. Ctrl+Z undoes it in one step.", ApplyTransfer);
            apply.name = "TransferApply";
            ToggleTweakUi.StyleApplyButton(apply);
            apply.SetEnabled(n > 0);
            shapesBottom.Add(apply);
        }

        private void FillTransferBody(VisualElement body)
        {
            Label title = ToggleTweakUi.MakeLabel("Transfer to an outfit armature", null, FontStyle.Bold);
            title.tooltip = "Copies what you changed on the avatar's bones onto the bones of an outfit or hair armature. Nothing changes until Apply.";
            title.style.marginBottom = 2;
            body.Add(title);
            body.Add(MakeTransferFromRow());
            body.Add(MakeTransferToRow());
            body.Add(MakeTransferOptionsRow());
            TransferPlan plan = shapesTfXferPlan;
            if (plan == null)
                return;
            if (plan.error != null)
            {
                body.Add(MakeEmptyState(plan.error));
                return;
            }
            if (plan.mergeArmature)
                body.Add(ToggleTweakUi.MakeLabel("Modular Avatar merges this armature itself and follows the avatar's bones: it drops the outfit bone's own scale, " +
                    "so Transfer only changes how the outfit looks before the build. For the build, use Match Scale Adjusters on the Merge Armature.",
                    ToggleTweakStyle.NoteText, null, true));
            // Nothing is wrong here: the quiet grey, not the warning colour (P9).
            body.Add(ToggleTweakUi.MakeLabel("Matched " + plan.matched + " · by name " + plan.byName + " · not found " + plan.notFound.Count,
                ToggleTweakStyle.LightGrey, null, false));
            if (plan.entries.Count == 0)
                body.Add(MakeEmptyState(plan.matched == 0 ? "No bone of the target matches a changed bone of the avatar."
                    : "Nothing to change: " + plan.same + " bones already have the values."));
            foreach (string group in CopyTransforms.Groups)
            {
                List<TransferEntry> inGroup = plan.entries.FindAll(e => e.group == group);
                if (inGroup.Count > 0)
                    body.Add(MakeTransferGroup(group, inGroup));
            }
            if (plan.notFound.Count > 0)
            {
                var fold = new Foldout { text = "Not found (" + plan.notFound.Count + ")", value = shapesTfXferNotFoundOpen };
                fold.name = "TransferNotFound";
                fold.tooltip = "Changed bones of the avatar that the target armature has no partner for. They are left alone.";
                DarkHeader(fold);
                // The title in the same white as the other section bars (it came out blue, P9).
                Label notFoundTitle = fold.Q<Label>(className: "unity-toggle__text");
                if (notFoundTitle != null)
                    notFoundTitle.style.color = ToggleTweakStyle.GroupHeaderText;
                fold.style.marginTop = 4;
                const int maxLines = 200;
                for (int i = 0; i < plan.notFound.Count && i < maxLines; i++)
                    fold.Add(ToggleTweakUi.MakeLabel(plan.notFound[i], ToggleTweakStyle.LightGrey, null, false));
                if (plan.notFound.Count > maxLines)
                    fold.Add(ToggleTweakUi.MakeLabel("+" + (plan.notFound.Count - maxLines) + " more", ToggleTweakStyle.LightGrey));
                fold.RegisterValueChangedCallback(evt =>
                {
                    if (evt.target == fold)
                        shapesTfXferNotFoundOpen = evt.newValue;
                });
                body.Add(fold);
            }
        }

        private VisualElement MakeTransferFromRow()
        {
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            row.style.marginBottom = 2;
            Label l = ToggleTweakUi.MakeLabel("From", null, FontStyle.Bold);
            l.style.width = 34;
            row.Add(l);
            Transform root = BoneTransforms.ArmatureRoot(workAvatar);
            Label v = ToggleTweakUi.MakeLabel(root != null ? root.name + " (" + workAvatar.name + ")" : "-", ToggleTweakStyle.LightGrey, null, false);
            v.name = "TransferFrom";
            v.tooltip = "The avatar's own armature: its changed bones are the source.";
            ToggleTweakUi.Ellipsis(v, true);
            row.Add(v);
            return row;
        }

        private VisualElement MakeTransferToRow()
        {
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            row.style.marginBottom = 2;
            Label l = ToggleTweakUi.MakeLabel("To", null, FontStyle.Bold);
            l.style.width = 34;
            row.Add(l);
            var field = new ObjectField { objectType = typeof(Transform), allowSceneObjects = true, name = "TransferTo" };
            field.tooltip = "The root of the outfit or hair armature (for example Armature.1) to copy to.";
            field.SetValueWithoutNotify(shapesTfTo);
            field.style.flexGrow = 1;
            field.style.flexShrink = 1;
            field.RegisterValueChangedCallback(evt => SetTransferTarget(evt.newValue as Transform));
            row.Add(field);
            Button pick = ToggleTweakUi.WithLucide(ToggleTweakUi.MakeSmallButton("Select from Scene", "Use the object selected in the Hierarchy as the target armature.",
                () => { if (Selection.activeTransform != null) SetTransferTarget(Selection.activeTransform); }, 4), "crosshair", "Select from Scene");
            pick.name = "TransferSelect";
            row.Add(pick);
            return row;
        }

        private VisualElement MakeTransferOptionsRow()
        {
            TransferOptions o = shapesTfXferOptions;
            VisualElement row = MakeOptionsBar(null);
            row.style.marginLeft = 0;
            row.Add(MakeCheck("Scale (as change)", o.scale, "The outfit bone's own scale times the avatar's change from its prefab. Safe with an FBX scale of 100.",
                on => { o.scale = on; FillShapesBody(); }, out Toggle _));
            VisualElement pos = MakeCheck("Position", o.position, "Adds the avatar's position change from its prefab to the outfit bone.",
                on => { o.position = on; FillShapesBody(); }, out Toggle _);
            pos.style.marginLeft = 12;
            row.Add(pos);
            VisualElement rot = MakeCheck("Rotation", o.rotation, "Adds the avatar's rotation change from its prefab to the outfit bone.",
                on => { o.rotation = on; FillShapesBody(); }, out Toggle _);
            rot.style.marginLeft = 12;
            row.Add(rot);
            return row;
        }

        private VisualElement MakeTransferGroup(string group, List<TransferEntry> list)
        {
            Func<TransferEntry, bool> on = e => e.blocker == null && !shapesTfXferSkip.Contains(e.path);
            int ticked = list.Count(on);
            int pickable = list.Count(e => e.blocker == null);
            bool open = shapesTfXferOpen.Contains(group);
            var box = new VisualElement();
            ToggleTweakUi.PickRow groupRow = MakePickCheck(0, true, group, group + "\nCheck or uncheck every bone of this region below.", FontStyle.Bold);
            groupRow.Fold.Add(ToggleTweakUi.MakeFoldButton(!open, () =>
            {
                if (!shapesTfXferOpen.Remove(group))
                    shapesTfXferOpen.Add(group);
                FillShapesBody();
            }));
            ToggleTweakUi.SetGroupBox(groupRow.Box, ticked, pickable);
            ToggleTweakUi.OnGroupBox(groupRow.Box, tick =>
            {
                foreach (TransferEntry e in list)
                    if (tick)
                        shapesTfXferSkip.Remove(e.path);
                    else
                        shapesTfXferSkip.Add(e.path);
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
                rows.Add(MakeTransferBone(list[i], i % 2 == 1));
            box.Add(rows);
            return box;
        }

        private VisualElement MakeTransferBone(TransferEntry e, bool tinted)
        {
            bool off = e.blocker != null || shapesTfXferSkip.Contains(e.path);
            string tip = e.path + (e.byName ? "\n(matched by bone name with " + e.from.name + ")" : "") + (e.blocker != null ? "\n" + e.blocker : "");
            var block = new VisualElement();
            block.name = "TransferBone";
            block.tooltip = tip;
            block.style.paddingTop = 1;
            block.style.paddingBottom = 1;
            if (tinted)
                block.style.backgroundColor = ToggleTweakStyle.BoxTint;
            ToggleTweakStyle.Round(block, 2);
            if (off)
                block.style.opacity = 0.55f;
            ToggleTweakUi.PickRow tick = MakePickCheck(1, true, e.to != null ? e.to.name : e.path, tip);
            tick.Box.SetValueWithoutNotify(!off);
            tick.Box.SetEnabled(e.blocker == null);
            tick.Box.RegisterValueChangedCallback(evt =>
            {
                shapesTfXferSkip.Remove(e.path);
                if (!evt.newValue)
                    shapesTfXferSkip.Add(e.path);
                FillShapesBody();
            });
            block.Add(tick.Root);
            if (e.byName)
                tick.Root.Add(ToggleTweakUi.MakeBadge("N", "Matched by bone name (not by path): " + e.from.name, ToggleTweakStyle.Grey));
            if (e.physBone)
                tick.Root.Add(ToggleTweakUi.MakeBadge("PB", "A PhysBone sits on this bone: scaling it changes how it moves.", ToggleTweakStyle.Yellow));
            if (e.blocker != null)
                block.Add(IndentedXferLine(ToggleTweakUi.MakeLabel(e.blocker, ToggleTweakStyle.LightGrey, null, true)));
            if (e.posDiff)
                block.Add(IndentedXferLine(MakeXformValueLine(ToggleTweakUi.MakeBadge("P", "Position (local)", ToggleTweakStyle.Blue),
                    V3(e.fromPos), V3(e.toPos), ToggleTweakStyle.NoteText, "Position (local)")));
            if (e.rotDiff)
                block.Add(IndentedXferLine(MakeXformValueLine(ToggleTweakUi.MakeBadge("R", "Rotation (local euler angles)", ToggleTweakUi.FloatBadgeColor),
                    V3(e.fromRot.eulerAngles, "0.#"), V3(e.toRot.eulerAngles, "0.#"), ToggleTweakStyle.NoteText, "Rotation (local euler angles)")));
            if (e.scaleDiff)
                block.Add(IndentedXferLine(MakeXformValueLine(ToggleTweakUi.MakeBadge("S", "Scale (local)", ToggleTweakStyle.Yellow),
                    V3(e.fromScale), V3(e.toScale), ToggleTweakStyle.NoteText, "Scale (local)")));
            return block;
        }

        private static VisualElement IndentedXferLine(VisualElement line)
        {
            line.style.marginLeft = ToggleTweakUi.PickBoxX(1, true);
            return line;
        }
    }
}
