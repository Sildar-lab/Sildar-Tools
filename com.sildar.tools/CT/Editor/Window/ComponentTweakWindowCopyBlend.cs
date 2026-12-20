using System;
using System.Collections.Generic;
using Sildar.ToggleTweak.Editor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ComponentTweak.Editor
{
    // Copy tab, the Blendshapes group (under Transforms): one "Weights" tick, then "Shapes that differ" with one foldout per mesh
    // and one row per shape (From now -> To after copy). The work is done by CopyBlendShapes; this file is the state and the list.
    public partial class ComponentTweakWindow
    {
        [SerializeField] private bool copyBlend;
        [SerializeField] private List<string> copyBlendSkip = new List<string>();   // CopyBlendShapes.KeyOf of the unticked shapes
        [SerializeField] private bool copyBlendOpen;

        [NonSerialized] private List<CopyBlendEntry> copyBlendCands;
        [NonSerialized] private GameObject copyBlendSource, copyBlendAvatar;
        [NonSerialized] private HashSet<string> copyBlendMeshesOpen = new HashSet<string>();

        // The shapes the list shows. Cached; a scan, a copy, or a change of the source or the target makes it again.
        private List<CopyBlendEntry> BlendCandidates()
        {
            if (copySource == null || CopyTarget == null || !copyBlend)
                return new List<CopyBlendEntry>();
            bool stale = copyBlendCands != null && copyBlendCands.Exists(c => c.source == null || c.target == null);
            if (stale || copyBlendCands == null || copyBlendSource != copySource || copyBlendAvatar != CopyTarget)
            {
                SafetyChecks targetSafety = scan != null && scan.avatar == CopyTarget ? SafetyChecks.For(scan) : SafetyChecks.For(CopyTarget);
                copyBlendCands = CopyBlendShapes.Candidates(copySource, CopyTarget, SourceSafety(), targetSafety);
                copyBlendSource = copySource;
                copyBlendAvatar = CopyTarget;
            }
            return copyBlendCands;
        }

        // True when at least one listed shape is ticked (Copy then has something to do even with no type ticked).
        private bool AnyBlendTicked()
        {
            foreach (CopyBlendEntry c in BlendCandidates())
                if (!copyBlendSkip.Contains(c.Key))
                    return true;
            return false;
        }

        private void AddBlendOptions(CopyOptions o)
        {
            o.copyBlendShapes = copyBlend;
            foreach (string key in copyBlendSkip)
                o.blendSkip.Add(key);
        }

        // The mesh paths of the list, in list order (for Collapse / Expand All too).
        private List<string> BlendMeshPaths(List<CopyBlendEntry> cands)
        {
            var paths = new List<string>();
            foreach (CopyBlendEntry c in cands)
                if (!paths.Contains(c.path))
                    paths.Add(c.path);
            return paths;
        }

        private void AddBlendGroup(VisualElement body)
        {
            body.Add(MakeSectionTitle("Blendshapes",
                "Set the blendshape weights of the meshes that exist on both avatars (same path), from the source. Only shapes with the " +
                "same name on both meshes and a different weight. Only the weights change: not the mesh, materials or bones. Not add-ons."));
            var row = MakeOptionsBar(null);
            row.Add(MakeCheck("Weights", copyBlend, "Copy the blendshape weights of the shapes you pick below.", on => { copyBlend = on; FillCopyBody(); }, out Toggle _));
            body.Add(row);
            if (!copyBlend)
                return;

            List<CopyBlendEntry> cands = BlendCandidates();
            if (cands.Count == 0)
            {
                Label none = ToggleTweakUi.MakeLabel("No blendshape differs.", ToggleTweakStyle.LightGrey);
                none.style.marginLeft = CopyBarInset;
                body.Add(none);
                return;
            }
            int ticked = cands.FindAll(c => !copyBlendSkip.Contains(c.Key)).Count;

            var head = new VisualElement();
            head.style.flexDirection = FlexDirection.Row;
            head.style.alignItems = Align.Center;
            head.Add(ToggleTweakUi.MakeFoldButton(!copyBlendOpen, () =>
            {
                copyBlendOpen = !copyBlendOpen;
                FillCopyBody();
            }));
            head.Add(ToggleTweakUi.MakeLabel("Shapes that differ", null, FontStyle.Bold));
            Label count = ToggleTweakUi.MakeLabel(ticked + " of " + cands.Count + " checked", TickCountColor(ticked, cands.Count));
            count.tooltip = "Only the checked shapes change.";
            VisualElement header = MakeSplitRow(head, count);
            header.style.marginLeft = CopyBarInset;   // lines up with the Options bar above
            header.style.marginTop = 4;
            body.Add(header);
            if (!copyBlendOpen)
                return;

            var groups = new VisualElement();
            groups.style.marginLeft = XformListLeft;
            groups.Add(MakeXformColumnHeader("Shape", "Blendshape weights (0 to 100 on most meshes)."));
            foreach (string path in BlendMeshPaths(cands))
                groups.Add(MakeBlendMesh(path, cands.FindAll(c => c.path == path)));
            body.Add(groups);
        }

        // One mesh: a tick for all its shapes, "n of m checked" at the right, one row per shape.
        private VisualElement MakeBlendMesh(string path, List<CopyBlendEntry> shapes)
        {
            const int maxRows = 300;
            int ticked = shapes.FindAll(c => !copyBlendSkip.Contains(c.Key)).Count;
            bool open = copyBlendMeshesOpen.Contains(path);
            string meshName = shapes[0].target != null ? shapes[0].target.name : path;

            var box = new VisualElement();
            ToggleTweakUi.PickRow meshRow = MakePickCheck(0, true, meshName,
                (path.Length > 0 ? path : meshName) + "\nCheck or uncheck every shape of this mesh below.", FontStyle.Bold);
            meshRow.Fold.Add(ToggleTweakUi.MakeFoldButton(!open, () =>
            {
                if (!copyBlendMeshesOpen.Remove(path))
                    copyBlendMeshesOpen.Add(path);
                FillCopyBody();
            }));
            ToggleTweakUi.SetGroupBox(meshRow.Box, ticked, shapes.Count);
            ToggleTweakUi.OnGroupBox(meshRow.Box, on =>
            {
                foreach (CopyBlendEntry c in shapes)
                {
                    copyBlendSkip.Remove(c.Key);
                    if (!on)
                        copyBlendSkip.Add(c.Key);
                }
                FillCopyBody();
            });
            Label count = ToggleTweakUi.MakeLabel(ticked + " of " + shapes.Count + " checked", TickCountColor(ticked, shapes.Count));
            count.tooltip = "Shapes of this mesh that differ, and how many are checked.";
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
                bool unticked = copyBlendSkip.Contains(c.Key);
                tickRow.Box.SetValueWithoutNotify(!unticked);
                tickRow.Box.RegisterValueChangedCallback(evt =>
                {
                    copyBlendSkip.Remove(c.Key);
                    if (!evt.newValue)
                        copyBlendSkip.Add(c.Key);
                    FillCopyBody();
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
