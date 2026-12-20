using System;
using System.Collections.Generic;
using System.IO;
using Sildar.ToggleTweak.Editor;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ComponentTweak.Editor
{
    // Shapes tab, the Save and Load buttons: Save writes a shapes file of the work avatar. Load reads one, then shows the "now -> after" list
    // (like Copy > Blendshapes) with a tick per shape and a "not found" list; nothing changes until Apply, which is one Undo step.
    // The work is done by ShapesFile; this file is the state, the bottom bar buttons and the list.
    public partial class ComponentTweakWindow
    {
        [NonSerialized] private ShapesLoad shapesLoad;                                       // the file waiting for Apply (null = the slider list shows)
        [NonSerialized] private readonly HashSet<string> shapesLoadSkip = new HashSet<string>();   // CopyBlendEntry.Key of the unticked shapes
        [NonSerialized] private readonly HashSet<string> shapesLoadOpen = new HashSet<string>();   // open mesh paths of the review ("" = the root)
        [NonSerialized] private bool shapesNotFoundOpen;

        // The bottom bar: Load... / Save... / Reset all to 0 on the sliders, Cancel / Apply while a loaded file waits.
        private void FillShapesBottom()
        {
            if (shapesBottom == null)
                return;
            if (shapesTransformView)
            {
                FillTransformBottom();
                return;
            }
            shapesBottom.Clear();
            if (shapesLoad != null)
            {
                int n = shapesLoad.entries.FindAll(c => !shapesLoadSkip.Contains(c.Key)).Count;
                Label info = ToggleTweakUi.MakeLabel(shapesLoad.same + " already the same", ToggleTweakStyle.NoteText, null, false);
                info.style.flexGrow = 1;
                info.style.flexShrink = 1;
                info.style.alignSelf = Align.Center;
                ToggleTweakUi.Ellipsis(info, true);
                shapesBottom.Add(info);
                shapesBottom.Add(ToggleTweakUi.MakeSmallButton("Cancel", "Leave the loaded file; nothing changes.", CancelShapesLoad));
                Button apply = ToggleTweakUi.MakeSmallButton("Apply" + (n > 0 ? " (" + n + ")" : ""),
                    "Set the checked shapes to the weights of the file, on " + workAvatar.name + ". Ctrl+Z undoes it in one step.", ApplyShapesLoad);
                ToggleTweakUi.StyleApplyButton(apply);
                apply.SetEnabled(n > 0);
                shapesBottom.Add(apply);
                return;
            }
            Label hint = ToggleTweakUi.MakeLabel("Pin with right-click", ToggleTweakStyle.NoteText, null, false);
            hint.style.flexGrow = 1;
            hint.style.flexShrink = 1;
            hint.style.alignSelf = Align.Center;
            ToggleTweakUi.Ellipsis(hint, true);
            shapesBottom.Add(hint);
            if (shapesCompare)
            {
                Button setDiff = ToggleTweakUi.MakeSmallButton("Set differing to 2nd", "Set the shapes now listed (search and filter count) whose weight differs to the 2nd Avatar's weight. The 2nd Avatar is not changed. Ctrl+Z undoes it in one step.", SetDifferingToSecond);
                setDiff.SetEnabled(shapesCompareData != null);
                shapesBottom.Add(setDiff);
            }
            bool has = workAvatar != null && !shapesCompare;   // Save and Load work on one avatar: off while Compare is ticked
            Button load = ToggleTweakUi.WithLucide(ToggleTweakUi.MakeSmallButton("Load...", "Read a shapes file and see what it would change. Nothing changes until you press Apply.", LoadShapesFile), "folder-open", "Load...");
            load.SetEnabled(has);
            if (shapesCompare)
                load.tooltip = "Untick Compare to save or load: a shapes file belongs to one avatar.";
            shapesBottom.Add(load);
            Button save = ToggleTweakUi.WithLucide(ToggleTweakUi.MakeSmallButton("Save...", "Write the weights of every shape of this avatar to a shapes file (text). Visemes (vrc.) are left out.", SaveShapesFile, 4), "save", "Save...");
            save.SetEnabled(has);
            if (shapesCompare)
                save.tooltip = load.tooltip;
            shapesBottom.Add(save);
            shapesBottom.Add(ToggleTweakUi.MakeSmallButton("Reset all to 0", "Set every listed shape of the avatar to 0 in the scene. Ctrl+Z undoes it.", ResetAllShapes, 4));
        }

        // Compare: the weights of the shown, differing shapes of the first avatar to the 2nd avatar's, one Undo step. The 2nd is never changed.
        private void SetDifferingToSecond()
        {
            if (workAvatar == null || shapesCompareData == null)
                return;
            List<CopyBlendEntry> entries = shapesCompareData.Entries(ShapeList.Build(workAvatar),
                (m, g) => ShapeList.Visible(m, g, shapesSearch, shapesFilter, shapesFacts, shapesPinned, shapesBaseline, shapesCompareData));
            if (entries.Count == 0)
            {
                ShowShapesNote("Nothing differs in the listed shapes.");
                return;
            }
            Undo.IncrementCurrentGroup();   // a slider edit of the same frame stays its own step
            Undo.SetCurrentGroupName("Set differing blendshapes");
            int group = Undo.GetCurrentGroup();
            var result = new CopyResult();
            CopyBlendShapes.ApplyEntries(entries, "Set differing blendshapes", result);
            Undo.CollapseUndoOperations(group);
            FillShapesBody();
            ShowShapesNote(result.blendShapes + (result.blendShapes == 1 ? " weight" : " weights") + " set to the 2nd Avatar's. Ctrl+Z undoes it.");
        }

        private void SaveShapesFile()
        {
            if (workAvatar == null || shapesCompare)
                return;
            string path = EditorUtility.SaveFilePanel(DialogTitle, "", workAvatar.name + "-shapes", "json");
            if (string.IsNullOrEmpty(path))
                return;
            ShapesFileData data = ShapesFile.Capture(workAvatar);
            try
            {
                ShapesFile.Write(path, data);
            }
            catch (Exception e)
            {
                EditorUtility.DisplayDialog(DialogTitle, "Could not write the file: " + e.Message, "OK");
                return;
            }
            shapesBaseline = ShapesFile.BaselineOf(data);
            ShowShapesNote("Saved " + data.meshes.Count + (data.meshes.Count == 1 ? " mesh" : " meshes") + " to " + Path.GetFileName(path) + ".");
        }

        private void LoadShapesFile()
        {
            if (workAvatar == null)
                return;
            string path = EditorUtility.OpenFilePanel(DialogTitle, "", "json");
            if (string.IsNullOrEmpty(path))
                return;
            string error = StartShapesLoad(path);
            if (error != null)
                EditorUtility.DisplayDialog(DialogTitle, error, "OK");
        }

        // Reads the file and shows its list. Returns the reason when the file can not be used, else null.
        internal string StartShapesLoad(string path)
        {
            if (workAvatar == null || shapesCompare)
                return shapesCompare ? "Untick Compare to load a file." : "Pick the Avatar first.";
            string error;
            ShapesFileData data = ShapesFile.Read(path, out error);
            if (data == null)
                return error;
            shapesLoad = ShapesFile.Plan(data, workAvatar, Path.GetFileName(path));
            shapesLoadSkip.Clear();
            shapesLoadOpen.Clear();
            shapesNotFoundOpen = shapesLoad.entries.Count == 0;
            foreach (CopyBlendEntry c in shapesLoad.entries)
            {
                shapesLoadOpen.Add(c.path);
                break;   // the first mesh opens, the rest start closed
            }
            FillShapesBody();
            return null;
        }

        private void CancelShapesLoad()
        {
            shapesLoad = null;
            FillShapesBody();
        }

        private void ApplyShapesLoad()
        {
            if (shapesLoad == null)
                return;
            int changed = ShapesFile.Apply(shapesLoad, shapesLoadSkip);
            shapesBaseline = shapesLoad.baseline;
            foreach (CopyBlendEntry c in shapesLoad.entries)
                if (shapesLoadSkip.Contains(c.Key))
                    shapesBaseline.Remove(ShapeFacts.Key(c.path, c.shape));   // left out on purpose: not "changed since load"
            shapesLoad = null;
            FillShapesBody();
            ShowShapesNote(changed + (changed == 1 ? " weight" : " weights") + " set. Ctrl+Z undoes it.");
        }

        // A short grey line at the top of the list (the list is built again by the next change).
        private void ShowShapesNote(string text)
        {
            if (shapesScroll == null)
                return;
            Label note = ToggleTweakUi.MakeLabel(text, ToggleTweakStyle.NoteText, null, true);
            note.style.marginBottom = 2;
            shapesScroll.contentContainer.Insert(0, note);
        }

        // The review of a loaded file in the list area: header, one foldout per mesh with a row per shape, then "Not found".
        private void FillShapesLoad(VisualElement body)
        {
            ShapesLoad load = shapesLoad;
            int ticked = load.entries.FindAll(c => !shapesLoadSkip.Contains(c.Key)).Count;

            Label title = ToggleTweakUi.MakeLabel("Loaded " + load.fileName, null, FontStyle.Bold);
            title.tooltip = "Nothing has changed yet. Uncheck what to leave out, then Apply.";
            Label count = ToggleTweakUi.MakeLabel(ticked + " of " + load.entries.Count + " checked", TickCountColor(ticked, load.entries.Count));
            VisualElement header = MakeSplitRow(title, count);
            header.style.marginBottom = 2;
            body.Add(header);
            foreach (string note in load.byName)
            {
                Label l = ToggleTweakUi.MakeLabel("Matched by mesh name only: " + note, ToggleTweakStyle.NoteText, null, true);
                body.Add(l);
            }
            if (load.entries.Count == 0)
                body.Add(MakeEmptyState("Nothing to change: " + load.same + " shapes of the file already have its weight."));

            var paths = new List<string>();
            foreach (CopyBlendEntry c in load.entries)
                if (!paths.Contains(c.path))
                    paths.Add(c.path);
            foreach (string path in paths)
                body.Add(MakeLoadMesh(path, load.entries.FindAll(c => c.path == path)));

            if (load.notFound.Count > 0)
            {
                var fold = new Foldout { text = "Not found (" + load.notFound.Count + ")", value = shapesNotFoundOpen };
                fold.tooltip = "Meshes or shapes of the file that " + load.avatar.name + " does not have. They are left alone.";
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
                        shapesNotFoundOpen = evt.newValue;
                });
                body.Add(fold);
            }
        }

        // One mesh of the loaded file: a tick for all its shapes, "n of m checked", then a row per shape (now -> after).
        private VisualElement MakeLoadMesh(string path, List<CopyBlendEntry> shapes)
        {
            const int maxRows = 300;
            int ticked = shapes.FindAll(c => !shapesLoadSkip.Contains(c.Key)).Count;
            bool open = shapesLoadOpen.Contains(path);
            string meshName = shapes[0].target != null ? shapes[0].target.name : path;

            var box = new VisualElement();
            ToggleTweakUi.PickRow meshRow = MakePickCheck(0, true, meshName,
                (path.Length > 0 ? path : meshName) + "\nCheck or uncheck every shape of this mesh below.", FontStyle.Bold);
            meshRow.Fold.Add(ToggleTweakUi.MakeFoldButton(!open, () =>
            {
                if (!shapesLoadOpen.Remove(path))
                    shapesLoadOpen.Add(path);
                FillShapesBody();
            }));
            ToggleTweakUi.SetGroupBox(meshRow.Box, ticked, shapes.Count);
            ToggleTweakUi.OnGroupBox(meshRow.Box, on =>
            {
                foreach (CopyBlendEntry c in shapes)
                {
                    shapesLoadSkip.Remove(c.Key);
                    if (!on)
                        shapesLoadSkip.Add(c.Key);
                }
                FillShapesBody();
            });
            Label count = ToggleTweakUi.MakeLabel(ticked + " of " + shapes.Count + " checked", TickCountColor(ticked, shapes.Count));
            VisualElement bar = MakeSplitRow(meshRow.Root, count);
            ToggleTweakUi.StyleSectionBar(bar, GroupBarColor(ticked));
            bar.style.marginTop = 4;
            box.Add(bar);
            if (!open)
                return box;

            var rows = new VisualElement();
            rows.style.marginLeft = CopyBarInset;
            rows.style.marginTop = 2;
            rows.style.marginBottom = 4;
            for (int i = 0; i < shapes.Count && i < maxRows; i++)
            {
                CopyBlendEntry c = shapes[i];
                string describe = c.shape + "\n" + c.from.ToString("0.##") + " -> " + c.to.ToString("0.##");
                ToggleTweakUi.PickRow tickRow = MakePickCheck(1, true, c.shape, describe);
                bool unticked = shapesLoadSkip.Contains(c.Key);
                tickRow.Box.SetValueWithoutNotify(!unticked);
                tickRow.Box.RegisterValueChangedCallback(evt =>
                {
                    shapesLoadSkip.Remove(c.Key);
                    if (!evt.newValue)
                        shapesLoadSkip.Add(c.Key);
                    FillShapesBody();
                });
                VisualElement tick = tickRow.Root;
                SizeXformNameColumn(tick, ToggleTweakUi.PickBoxX(1, true));

                var line = new VisualElement();
                line.style.flexDirection = FlexDirection.Row;
                line.style.alignItems = Align.Center;
                line.style.paddingTop = 1;
                line.style.paddingBottom = 1;
                line.tooltip = describe;
                if (i % 2 == 1)
                    line.style.backgroundColor = ToggleTweakStyle.BoxTint;
                ToggleTweakStyle.Round(line, 2);
                if (unticked)
                    line.style.opacity = 0.55f;
                line.Add(tick);
                line.Add(MakeXformValueLine(null, c.from.ToString("0.##"), c.to.ToString("0.##"), ToggleTweakStyle.NoteText, null));
                rows.Add(line);
            }
            if (shapes.Count > maxRows)
                rows.Add(ToggleTweakUi.MakeLabel("+" + (shapes.Count - maxRows) + " more (the mesh box reaches them too)", ToggleTweakStyle.LightGrey));
            box.Add(rows);
            return box;
        }
    }
}
