using System;
using System.Collections.Generic;
using Sildar.ToggleTweak.Editor;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using VRC.Dynamics;

namespace Sildar.ComponentTweak.Editor
{
    // Body colliders window, rows: the old collider groups and rows, and the body part line.
    public partial class ComponentTweakWindow
    {
        // The old colliders by the region of their part; with "Same left and right" the k-th old collider on a left part pairs
        // with the k-th on the right part (same count and state).
        private void AddOldBodyGroups(VisualElement body, List<OldBodyCollider> replaced)
        {
            foreach (string region in BodyFit.ListRegions)
            {
                // In part order (Chest, Boobs, Spine, Hips, Butt); stable, so the k-th left / right pairing keeps its order.
                var inRegion = new List<OldBodyCollider>();
                foreach (BodyPart bp in Enum.GetValues(typeof(BodyPart)))
                    inRegion.AddRange(bodyPlan.old.FindAll(o => o.fit.part == bp && BodyFit.ListRegionOf(bp) == region));
                var rows = new List<List<OldBodyCollider>>();
                var done = new HashSet<OldBodyCollider>();
                foreach (OldBodyCollider o in inRegion)
                {
                    if (done.Contains(o))
                        continue;
                    var row = new List<OldBodyCollider> { o };
                    BodyPart m = BodyFit.Mirror(o.fit.part);
                    if (bodySame && m != o.fit.part)
                    {
                        var mine = inRegion.FindAll(x => x.fit.part == o.fit.part);
                        var other = inRegion.FindAll(x => x.fit.part == m);
                        // The twin by mirrored name first (Leg_L <-> Leg_R), else the k-th one: the sibling order can differ per
                        // side (audit COL-4).
                        string mirrored = o.col != null && o.col.component != null ? ColliderHelper.MirrorName(o.col.component.name) : null;
                        OldBodyCollider twin = mirrored != null
                            ? other.Find(x => x.col != null && x.col.component != null && x.col.component.name == mirrored)
                            : null;
                        if (twin == null && mine.Count == other.Count)
                            twin = other[mine.IndexOf(o)];
                        if (twin != null && !done.Contains(twin) && twin.state == o.state)
                            row.Insert(twin.fit.part < o.fit.part ? 0 : 1, twin); // left first
                    }
                    done.UnionWith(row);
                    rows.Add(row);
                }
                if (rows.Count == 0)
                    continue;
                if (rows.Count == 1)
                {
                    body.Add(MakeOldBodyRow(rows[0], replaced, 0));
                    continue;
                }
                var free = inRegion.FindAll(o => o.state != OldBodyState.Blocked);
                int on = free.FindAll(replaced.Contains).Count, users = 0;
                foreach (OldBodyCollider o in inRegion)
                    users += o.users;
                string key = "BodyOld\n" + region;
                body.Add(MakeBodyGroupHeader(key, region, on + " of " + inRegion.Count + " replaced · " + CleanFinder.Count(users, "user", "users"),
                    on, free.Count, value =>
                    {
                        foreach (OldBodyCollider o in free)
                            if (replaced.Contains(o) != value && !bodyFlipped.Remove(o.col.component))
                                bodyFlipped.Add(o.col.component);
                        FillCollidersBody();
                    }));
                if (!cleanFolded.Contains(key))
                    foreach (List<OldBodyCollider> row in rows)
                        body.Add(MakeOldBodyRow(row, replaced, 1));
            }
        }

        // One old collider, or a left / right pair on one row (one tick for both, users added up).
        private VisualElement MakeOldBodyRow(List<OldBodyCollider> rs, List<OldBodyCollider> replaced, int level)
        {
            OldBodyCollider r = rs[0];
            bool blocked = r.state == OldBodyState.Blocked;
            int chosen = rs.FindAll(replaced.Contains).Count;
            Color dot = blocked ? ToggleTweakStyle.Orange : r.state == OldBodyState.Keep ? ToggleTweakStyle.Yellow : ToggleTweakStyle.Green;
            string status = blocked ? "blocked" : r.state == OldBodyState.Keep ? "keep (other shape)" : "replace";
            Label name = ToggleTweakUi.MakeLabel(rs.Count == 2 ? BodyFit.PairName(r.col.DisplayName, rs[1].col.DisplayName) : r.col.DisplayName);
            ToggleTweakUi.PickRow pick = MakeNamedPickRow(BodyRowLevel + level, chosen == rs.Count,
                ToggleTweakUi.MakeStatusDot(dot, r.why ?? "Same shape as the new one."), name, "collider");
            VisualElement line = pick.Root;
            line.style.marginLeft = BodyListLeft;
            Toggle tick = pick.Box;
            // A pair row: mixed when only one side is replaced.
            tick.showMixedValue = chosen > 0 && chosen < rs.Count;
            tick.tooltip = blocked ? "Blocked: it stays." : "Checked = replaced.";
            tick.SetEnabled(!blocked);
            tick.RegisterValueChangedCallback(evt =>
            {
                foreach (OldBodyCollider o in rs)
                    if (replaced.Contains(o) != evt.newValue && !bodyFlipped.Remove(o.col.component))
                        bodyFlipped.Add(o.col.component);
                FillCollidersBody();
            });


            VRCPhysBoneColliderBase c = r.col.component;
            name.style.width = 175 - level * ToggleTweakUi.PickStep; // wide enough for "Upper arm L/R" next to the Edit Mode button (P9)
            name.style.flexGrow = 0;
            name.style.flexShrink = 0;
            name.style.overflow = Overflow.Hidden;
            name.tooltip = string.Join("\n", rs.ConvertAll(o => o.col.objectPath).ToArray()) + " (click to select)";
            if (c != null)
                name.RegisterCallback<ClickEvent>(evt => ShowObject(c));

            Label part = ToggleTweakUi.MakeLabel(rs.Count == 2 ? BodyFit.PairName(r.fit.name, rs[1].fit.name) : r.fit.name, ToggleTweakStyle.LightGrey);
            part.style.width = 90;
            part.style.flexShrink = 0;
            line.Add(part);

            int userCount = 0, addonCount = 0;
            foreach (OldBodyCollider o in rs)
            {
                userCount += o.users;
                addonCount += o.addonUsers;
            }
            string users = CleanFinder.Count(userCount, "user", "users") + (addonCount > 0 ? " (" + addonCount + " add-on, kept there)" : "");
            Label note = ToggleTweakUi.MakeLabel(status + ", " + users, blocked ? ToggleTweakStyle.WarningText : r.state == OldBodyState.Keep ? ToggleTweakStyle.NoteText : ToggleTweakStyle.Grey);
            note.tooltip = r.why ?? "";
            note.style.flexGrow = 1;
            note.style.flexShrink = 1;
            note.style.minWidth = 40;
            note.style.marginLeft = 6;
            note.style.whiteSpace = WhiteSpace.Normal;
            line.Add(note);
            return line;
        }

        private VisualElement MakeBodyPartLine(List<FitPart> fps, int level)
        {
            FitPart fp = fps[0];
            bool allOk = fps.TrueForAll(x => x.ok), anyOk = fps.Exists(x => x.ok);
            FitPart warned = fps.Find(x => x.warning != null) ?? fps.Find(x => !x.ok);
            Color dot = !anyOk ? ToggleTweakStyle.Grey : warned != null ? ToggleTweakStyle.Orange : ToggleTweakStyle.Green;
            Label name = ToggleTweakUi.MakeLabel(fps.Count == 2 ? BodyFit.PairName(fp.name, fps[1].name) : fp.name, allOk ? (Color?)null : ToggleTweakStyle.Grey);
            int on = fps.FindAll(x => bodyTicked.Contains(x.part)).Count;
            ToggleTweakUi.PickRow pick = MakeNamedPickRow(BodyRowLevel + level, on == fps.Count, ToggleTweakUi.MakeStatusDot(dot, warned == null ? "Measured."
                : !warned.ok ? warned.name + " not measured: " + warned.note : warned.name + " measured, but " + warned.warning + "."), name);
            VisualElement line = pick.Root;
            line.style.marginLeft = BodyListLeft;
            Toggle tick = pick.Box;
            // A pair row: mixed when only one side is ticked.
            tick.showMixedValue = on > 0 && on < fps.Count;
            tick.tooltip = "Checked = gets a body collider.";
            tick.SetEnabled(anyOk);
            tick.RegisterValueChangedCallback(evt =>
            {
                foreach (FitPart x in fps)
                    if (evt.newValue && x.ok) bodyTicked.Add(x.part);
                    else bodyTicked.Remove(x.part);
                FillCollidersBody(); // The old colliders list follows the ticked parts.
            });


            name.style.width = 130 - level * ToggleTweakUi.PickStep;
            name.style.flexGrow = 0;
            name.style.flexShrink = 0;
            if (fp.bone != null)
            {
                name.tooltip = "Bone: " + string.Join(", ", fps.ConvertAll(x => x.bone != null ? x.bone.name : "-").ToArray()) + " (click to select)";
                name.RegisterCallback<ClickEvent>(evt => ShowObject(fp.bone));
            }

            // Edit / Lock (+ Reset) where the shape text was; the shape is in the tooltip (dcain, 2026-11-16).
            var shapes = new List<string>();
            foreach (FitPart x in fps)
                if (!shapes.Contains(x.ShapeText))
                    shapes.Add(x.ShapeText);
            string shapeTip = string.Join(" / ", shapes.ToArray()) + " (radius x length, metres).";
            var edit = new VisualElement();
            edit.style.flexDirection = FlexDirection.Row;
            edit.style.alignItems = Align.Center;
            edit.style.width = 140;
            edit.style.flexShrink = 0;
            edit.style.marginLeft = 4;
            bool editing = fps.Exists(x => bodyEditParts.Contains(x.part));
            bool edited = fps.Exists(x => x.edited);
            bool canEdit = allOk && fp.shape != VRCPhysBoneColliderBase.ShapeType.Plane && !EditorApplication.isPlayingOrWillChangePlaymode;
            if (editing)
            {
                Button lockButton = ToggleTweakUi.MakeSmallButton("Lock", "Keep this placement and close the sliders. Ctrl+Z undoes the whole edit.",
                    LockBodyEdit, 0f);
                ToggleTweakStyle.StyleColorBold(lockButton, ToggleTweakStyle.Green, Color.white);
                edit.SetEnabled(!EditorApplication.isPlayingOrWillChangePlaymode);
                edit.Add(lockButton);
                edit.Add(ToggleTweakUi.WithLucide(ToggleTweakUi.MakeSmallButton("Reset", "Back to the measured shape.", () => ResetBodyEdit(fps), 4f), "rotate-ccw", "Reset"));
            }
            else if (fp.shape != VRCPhysBoneColliderBase.ShapeType.Plane)
            {
                Button editButton = ToggleTweakUi.MakeSmallButton(edited ? "Edited" : "Edit Mode",
                    shapeTip + "\n" + (edited ? "Placed by hand. " : "") + "Move, resize or turn it by hand.", () => StartBodyEdit(fps), 0f);
                if (edited)
                    editButton.style.unityFontStyleAndWeight = FontStyle.Bold;
                editButton.SetEnabled(canEdit);
                edit.Add(editButton);
            }
            edit.tooltip = shapeTip;
            line.Add(edit);

            string usersTip;
            string users = BodyUsersText(fps, out usersTip);
            var notes = new List<string>();
            foreach (FitPart x in fps)
            {
                string n = BodyNote(x);
                if (n.Length > 0 && !notes.Contains(n))
                    notes.Add(n);
            }
            string noteText = string.Join("; ", notes.ToArray());
            // Measured fine: who uses it on the row, the details (vertices, twist bones) in the tooltip.
            bool quiet = users != null && warned == null;
            Label note = ToggleTweakUi.MakeLabel(users == null ? noteText : quiet ? users : users + ", " + noteText,
                allOk && warned == null ? ToggleTweakStyle.Grey : ToggleTweakStyle.WarningText);
            note.tooltip = quiet && noteText.Length > 0 ? (usersTip.Length > 0 ? usersTip + "\n" : "") + noteText : usersTip;
            note.style.flexGrow = 1;
            note.style.flexShrink = 1;
            note.style.minWidth = 40;
            note.style.marginLeft = 6;
            note.style.whiteSpace = WhiteSpace.Normal;
            line.Add(note);
            return line;
        }
    }
}
