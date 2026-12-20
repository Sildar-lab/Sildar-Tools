using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // Icon batch window: "Make missing" (an icon for every menu item with an empty icon field) and "Remake all" (redo the
    // icons the Icon Maker made, after an outfit change), with an optional style preset for items that have no recipe yet.
    // It works one item per editor frame and shows a grid of the results: Redo makes one again, Drop puts the icon field
    // back to what it held before (the PNG file stays in the Icons folder). One window at a time.
    // "Restyle pictures" (needs a preset): every icon field that holds a picture the Icon Maker did not make gets a new PNG
    // with that picture as its Source Picture and the preset's look over it; the picture itself is not changed.
    internal sealed class IconBatchWindow : EditorWindow
    {
        const int Tile = 84;

        static IconBatchWindow current;

        ToggleTweakProjectData project;
        GameObject avatar;
        Action<IconBatchItem, Texture2D> setIcon;
        Action done;
        List<IconBatchItem> items = new List<IconBatchItem>();
        readonly Queue<IconBatchItem> queue = new Queue<IconBatchItem>();
        readonly List<IconBatchResult> results = new List<IconBatchResult>();
        IconStudio studio;
        IconStylePreset preset;
        Label status;
        VisualElement grid;
        Button makeMissing, remakeAll, restyle;
        bool running;
        bool restyleRun; // the queued items are restyled (IconBatch.MakeOne restyle)

        public static IconBatchWindow Current => current;

        // setIcon puts a texture in the item's icon field (one Undo step each); done lets the caller redraw its list.
        public static IconBatchWindow Open(ToggleTweakProjectData project, GameObject avatar, Action<IconBatchItem, Texture2D> setIcon, Action done)
        {
            if (project == null || avatar == null) return null;
            if (current != null) current.Close();
            var w = CreateInstance<IconBatchWindow>();
            current = w;
            w.titleContent = new GUIContent("Icon batch");
            w.project = project;
            w.avatar = avatar;
            w.setIcon = setIcon;
            w.done = done;
            w.minSize = new Vector2(460, 420);
            w.Build();
            w.Show();
            return w;
        }

        void OnEnable()
        {
            EditorApplication.delayCall += () => { if (this != null && project == null) Close(); };
        }

        void OnDisable()
        {
            EditorApplication.update -= Tick;
            running = false;
            Stop();
        }

        void OnDestroy()
        {
            if (current == this) current = null;
        }

        void Stop()
        {
            if (studio != null) studio.Dispose();
            studio = null;
        }

        IconRecipes Recipes(bool create) { return IconRecipes.Load(project.assetRoot, create); }

        void Build()
        {
            VisualElement root = rootVisualElement;
            root.Clear();
            root.style.paddingLeft = 8;
            root.style.paddingRight = 8;
            root.style.paddingTop = 6;
            root.style.paddingBottom = 6;
            items = IconBatch.Items(project);
            IconRecipes recipes = Recipes(false);

            var presetRow = new VisualElement();
            presetRow.style.flexDirection = FlexDirection.Row;
            presetRow.style.alignItems = Align.Center;
            Label label = ToggleTweakUi.MakeSmallLabel("Preset", 0f);
            label.style.width = 52;
            label.style.flexShrink = 0;
            presetRow.Add(label);
            var names = new List<string> { "None (plain default)" };
            if (recipes != null)
                foreach (IconStylePreset p in recipes.presets)
                    if (p != null) names.Add(p.name);
            var pick = new PopupField<string>(names, 0);
            pick.name = "tt-iconbatch-preset";
            pick.tooltip = "The look for icons that have no recipe yet. Icons with a saved recipe keep it. Save presets in the Icon Maker.";
            pick.style.flexGrow = 1;
            pick.style.marginLeft = 0;
            pick.RegisterValueChangedCallback(evt =>
            {
                IconRecipes r = Recipes(false);
                preset = pick.index > 0 && r != null ? r.presets.Find(p => p != null && p.name == evt.newValue) : null;
                UpdateCounts();
            });
            presetRow.Add(pick);
            root.Add(presetRow);

            var bar = new VisualElement();
            bar.style.flexDirection = FlexDirection.Row;
            bar.style.justifyContent = Justify.FlexEnd;
            bar.style.marginTop = 4;
            restyle = ToggleTweakUi.MakeSmallButton("Restyle pictures", "Make a new icon from every picture you or the creator put in an icon field, in the chosen preset's look. The picture itself stays as it is; Drop puts it back. Pick a preset first.", () => RunBatch(Run.Restyle));
            restyle.name = "tt-iconbatch-restyle";
            restyle.style.marginRight = 4;
            remakeAll = ToggleTweakUi.MakeSmallButton("Remake all", "Redo every icon the Icon Maker made (its recipe, its PNG). Icons you put there yourself are left alone.", () => RunBatch(Run.Remake));
            remakeAll.name = "tt-iconbatch-remake";
            remakeAll.style.marginRight = 4;
            makeMissing = ToggleTweakUi.MakeSmallButton("Make missing", "Make an icon for every menu item whose icon field is empty.", () => RunBatch(Run.Missing));
            makeMissing.name = "tt-iconbatch-missing";
            ToggleTweakUi.StyleApplyButton(makeMissing);
            bar.Add(restyle);
            bar.Add(remakeAll);
            bar.Add(makeMissing);
            root.Add(bar);

            status = ToggleTweakUi.MakeLabel("", null, null, true, 0f);
            status.name = "tt-iconbatch-status";
            status.style.marginTop = 4;
            root.Add(status);

            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.style.flexGrow = 1;
            scroll.style.marginTop = 4;
            grid = new VisualElement();
            grid.style.flexDirection = FlexDirection.Row;
            grid.style.flexWrap = Wrap.Wrap;
            scroll.Add(grid);
            root.Add(scroll);
            UpdateCounts();
        }

        void UpdateCounts()
        {
            int missing = IconBatch.Missing(items).Count;
            int remake = IconBatch.Remakable(items, Recipes(false)).Count;
            int foreign = IconBatch.Restylable(items, Recipes(false)).Count;
            makeMissing.text = "Make missing (" + missing + ")";
            remakeAll.text = "Remake all (" + remake + ")";
            restyle.text = "Restyle pictures (" + foreign + ")";
            makeMissing.SetEnabled(!running && missing > 0);
            remakeAll.SetEnabled(!running && remake > 0);
            restyle.SetEnabled(!running && foreign > 0 && preset != null);
            if (!running && status.text.Length == 0)
                status.text = CountText.Of(missing, "item") + " without an icon. " + CountText.Of(remake, "icon") + " made by the Icon Maker. "
                    + CountText.Of(foreign, "picture") + " from elsewhere.";
        }

        enum Run { Missing, Remake, Restyle }

        void RunBatch(Run run)
        {
            IconRecipes recipes = Recipes(true);
            if (recipes == null)
            {
                status.text = "Make the Avatar Data first: there is no folder to save the icons in.";
                return;
            }
            queue.Clear();
            if (run == Run.Restyle && preset == null) return;
            List<IconBatchItem> picked = run == Run.Remake ? IconBatch.Remakable(items, recipes)
                : run == Run.Restyle ? IconBatch.Restylable(items, recipes) : IconBatch.Missing(items);
            foreach (IconBatchItem i in picked)
                queue.Enqueue(i);
            restyleRun = run == Run.Restyle;
            if (queue.Count == 0) return;
            results.Clear();
            grid.Clear();
            Begin();
        }

        void Begin()
        {
            if (studio == null) studio = new IconStudio(avatar);
            running = true;
            makeMissing.SetEnabled(false);
            remakeAll.SetEnabled(false);
            restyle.SetEnabled(false);
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
        }

        // One item per editor frame.
        void Tick()
        {
            if (queue.Count == 0)
            {
                EditorApplication.update -= Tick;
                running = false;
                Stop();
                AssetDatabase.SaveAssets();
                ShowGrid(); // the pictures were imported again: draw them fresh
                status.text = "Done: " + results.FindAll(r => r.Ok).Count + " of " + results.Count + " made.";
                UpdateCounts();
                done?.Invoke();
                return;
            }
            IconBatchItem item = queue.Dequeue();
            status.text = "Making " + item.Name + " (" + queue.Count + " left)";
            IconRecipes recipes = Recipes(true);
            IconBatchResult r = IconBatch.MakeOne(studio, project.assetRoot, item, recipes, preset, restyleRun);
            if (r.Ok)
            {
                EditorUtility.SetDirty(recipes);
                if (r.Before != r.After) setIcon(item, r.After);
            }
            int at = results.FindIndex(x => x.Item == item);
            // A Redo keeps what the field held before the first run, so Drop still puts the creator's picture back.
            if (at >= 0) { r.Before = results[at].Before; results[at] = r; } else results.Add(r);
            ShowGrid();
        }

        void ShowGrid()
        {
            grid.Clear();
            foreach (IconBatchResult r in results)
                grid.Add(MakeTile(r));
        }

        VisualElement MakeTile(IconBatchResult r)
        {
            var tile = new VisualElement();
            tile.style.width = Tile + 8;
            tile.style.marginRight = 6;
            tile.style.marginBottom = 6;
            var img = new Image { image = r.Ok ? r.After : null, scaleMode = ScaleMode.ScaleToFit };
            img.style.width = Tile;
            img.style.height = Tile;
            img.style.backgroundColor = ToggleTweakStyle.BoxTint;
            img.tooltip = r.Ok ? AssetDatabase.GetAssetPath(r.After) : r.Note;
            tile.Add(img);
            Label name = ToggleTweakUi.MakeSmallLabel(r.Item.Name, 0f);
            name.style.overflow = Overflow.Hidden;
            name.style.height = 14;
            name.tooltip = r.Item.Name + (r.Note.Length > 0 ? "\n" + r.Note : "");
            tile.Add(name);
            var buttons = new VisualElement();
            buttons.style.flexDirection = FlexDirection.Row;
            IconBatchResult captured = r;
            Button redo = ToggleTweakUi.MakeSmallButton("Redo", "Make this icon again.", () => Redo(captured));
            redo.name = "tt-iconbatch-redo";
            Button drop = ToggleTweakUi.MakeSmallButton("Drop", "Put the icon field back to what it held before. The PNG stays in the Icons folder.", () => Drop(captured));
            drop.name = "tt-iconbatch-drop";
            drop.SetEnabled(r.Ok && r.Before != r.After); // a remade icon is the same file: nothing to put back
            buttons.Add(redo);
            buttons.Add(drop);
            tile.Add(buttons);
            return tile;
        }

        void Redo(IconBatchResult r)
        {
            if (running) return;
            // Only an empty field or the maker's own PNG: a picture the creator put there since is left alone.
            if (r.Item.GetIcon() != null && !IconBatch.Owns(r.Item, Recipes(false)))
            {
                r.Ok = false;
                r.Note = "Not redone: the icon field now holds a picture the Icon Maker did not make.";
                ShowGrid();
                return;
            }
            queue.Enqueue(r.Item);
            restyleRun = false; // a restyled icon is the maker's PNG now: its recipe (Source Picture) makes it again
            Begin();
        }

        void Drop(IconBatchResult r)
        {
            setIcon(r.Item, r.Before);
            r.Ok = false;
            r.Note = "Dropped: the icon field is back as it was.";
            ShowGrid();
            UpdateCounts();
            done?.Invoke();
        }
    }
}
