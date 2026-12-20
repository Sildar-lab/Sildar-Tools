using System;
using System.Collections.Generic;
using System.Globalization;
using Sildar.ToggleTweak.Editor;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ComponentTweak.Editor
{
    // Settings tab: "Skinned Mesh Renderer" (dcain, 2026-11-16; names only since 2026-11-27). A list of the names of every
    // Skinned Mesh Renderer of the avatar, the avatar's own meshes first, then one group per add-on. The quick setup buttons
    // in the header: "Anchor Override" and "Set all Bounds" (every mesh, add-ons too, Center (0, 0, 0), Extent (1, 1, 1)),
    // each one Undo step.
    public partial class ComponentTweakWindow
    {
        internal const string BoundsFoldInitKey = "Sildar.CT.BoundsFoldInit";
        private const string BoundsFoldKey = "SettingsBounds", BoundsGroupFoldKey = "SettingsBounds\n";
        private const string BoundsSetAllUndoName = "Component Tweak: Set all bounds";
        // "Set all": the same box for every mesh, in its own root bone's space (dcain's fixed value).
        private const float BoundsGroupIndent = 12f; // left gap of a group bar under the card header
        internal static readonly Bounds SetAllBoundsValue = new Bounds(Vector3.zero, new Vector3(2f, 2f, 2f)); // extents 1, 1, 1

        // One mesh of the list: the renderer and its add-on (null = the avatar's own).
        private sealed class BoundsMesh
        {
            public SkinnedMeshRenderer smr;
            public string addon;
        }

        private List<BoundsMesh> BoundsMeshes()
        {
            var list = new List<BoundsMesh>();
            if (avatarRoot == null)
                return list;
            // The scan's checks when the scan is of this avatar, else the avatar's own (the Settings tab does not scan; audit SET-2).
            SafetyChecks safety = scan != null && scan.avatar == avatarRoot ? SafetyChecks.For(scan) : SafetyChecks.For(avatarRoot);
            foreach (SkinnedMeshRenderer smr in avatarRoot.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                string addon = safety.AddonAbove(smr.transform, avatarRoot.transform) != null
                    ? AvatarScanner.TopUnderAvatar(smr.transform, avatarRoot) : null;
                list.Add(new BoundsMesh { smr = smr, addon = addon });
            }
            return list;
        }

        // The "Bounds" section (below Setup): "Set all" next to the title, a foldable list (a click on the bar), the
        // add-on groups fold on their own.
        private VisualElement BuildBoundsBox()
        {
            Label title;
            VisualElement box = ToggleTweakUi.MakeSettingsSection("Skinned Mesh Renderer", "Every Skinned Mesh Renderer of the avatar (click a name to select it). Quick setup for all of them: " +
                "Anchor Override and Set all Bounds (Bounds: the box Unity and VRChat use to decide when the mesh is on screen).", out title);
            List<BoundsMesh> meshes = BoundsMeshes();
            title.tooltip = CleanFinder.Count(meshes.Count, "skinned mesh", "skinned meshes");
            // The card starts folded on the first open of an editor session (audit C7); the user's fold counts after that.
            if (!SessionState.GetBool(BoundsFoldInitKey, false))
            {
                SessionState.SetBool(BoundsFoldInitKey, true);
                if (!cleanFolded.Contains(BoundsFoldKey))
                    cleanFolded.Add(BoundsFoldKey);
            }
            bool folded = cleanFolded.Contains(BoundsFoldKey);
            VisualElement bar = title.parent;
            bar.style.flexDirection = FlexDirection.Row;
            bar.style.alignItems = Align.Center;
            // The fold arrow ignores clicks (as in every section header): a click on the bar, not on its button, folds the list.
            bar.Insert(0, MakeFoldGlyph(folded));
            // Unity's own icon of the component (as in its inspector header).
            Texture componentIcon = EditorGUIUtility.ObjectContent(null, typeof(SkinnedMeshRenderer)).image;
            if (componentIcon != null)
            {
                var icon = new Image { image = componentIcon };
                icon.style.width = 16;
                icon.style.height = 16;
                icon.style.marginRight = 4;
                icon.style.flexShrink = 0;
                icon.pickingMode = PickingMode.Ignore;
                bar.Insert(1, icon);
            }
            // The title does not grow: the two buttons follow it; the rest of the bar still folds the list on a click.
            title.style.flexGrow = 0;
            Button anchor = ToggleTweakUi.MakeSmallButton("Anchor Override",
                "Set the Anchor Override of every Mesh Renderer and Skinned Mesh Renderer (add-ons too) to the Hips bone. Ctrl+Z undoes it.",
                AnchorOverrideToHips, 8f);
            anchor.SetEnabled(!EditorApplication.isPlayingOrWillChangePlaymode);
            bar.Add(anchor);
            Button setAll = ToggleTweakUi.MakeSmallButton("Set all Bounds",
                "Give every skinned mesh (add-ons too) Bounds Center (0, 0, 0) and Extent (1, 1, 1). Ctrl+Z undoes it.",
                () => SetAllBounds(meshes), 4f);
            setAll.SetEnabled(meshes.Count > 0 && !EditorApplication.isPlayingOrWillChangePlaymode);
            bar.Add(setAll);
            bar.RegisterCallback<ClickEvent>(evt =>
            {
                var target = evt.target as VisualElement;
                if (target != null && (target is Button || target.GetFirstAncestorOfType<Button>() != null))
                    return;
                if (!cleanFolded.Remove(BoundsFoldKey))
                    cleanFolded.Add(BoundsFoldKey);
                RebuildContent();
            });
            if (folded)
                return box;
            if (meshes.Count == 0)
            {
                box.Add(ToggleTweakUi.MakeLabel("No Skinned Mesh Renderer on this avatar.", ToggleTweakStyle.Grey));
                return box;
            }

            // The avatar's own meshes, then each add-on (A-Z).
            var names = new List<string>();
            foreach (BoundsMesh m in meshes)
                if (m.addon != null && !names.Contains(m.addon))
                    names.Add(m.addon);
            names.Sort(StringComparer.OrdinalIgnoreCase);
            List<BoundsMesh> own = meshes.FindAll(m => m.addon == null);
            if (names.Count == 0)
            {
                foreach (BoundsMesh m in own)
                    box.Add(MakeBoundsRow(m, 6));
                return box;
            }
            AddBoundsGroup(box, "Main Body", "The avatar's own meshes.", own, false);
            foreach (string addon in names)
                AddBoundsGroup(box, addon, "Meshes of the add-on '" + addon + "'.", meshes.FindAll(m => m.addon == addon), true);
            return box;
        }

        private void AddBoundsGroup(VisualElement box, string name, string tip, List<BoundsMesh> group, bool addon)
        {
            if (group.Count == 0)
                return;
            string key = BoundsGroupFoldKey + (addon ? "addon:" : "") + name;
            bool folded = cleanFolded.Contains(key);
            var bar = new VisualElement();
            bar.style.flexDirection = FlexDirection.Row;
            bar.style.alignItems = Align.Center;
            bar.style.marginTop = 3;
            bar.style.marginLeft = BoundsGroupIndent; // groups sit inside the card, their meshes one step further in
            bar.style.height = TreeRowHeight - 4;
            ToggleTweakUi.StyleSectionBar(bar, addon ? ToggleTweakStyle.Blue : ToggleTweakStyle.Grey);
            bar.style.paddingTop = 0;
            bar.style.paddingBottom = 0;
            bar.tooltip = tip;
            bar.Add(MakeFoldGlyph(folded));
            Label label = ToggleTweakUi.MakeLabel(name + " (" + group.Count + ")", null, FontStyle.Bold);
            label.style.flexGrow = 1;
            bar.Add(label);
            bar.RegisterCallback<ClickEvent>(evt =>
            {
                if (!cleanFolded.Remove(key))
                    cleanFolded.Add(key);
                RebuildContent();
            });
            box.Add(bar);
            if (folded)
                return;
            foreach (BoundsMesh m in group)
                box.Add(MakeBoundsRow(m, BoundsGroupIndent + 20));
        }

        // One mesh: its name only (click selects; the tooltip gives its path, root bone and Bounds). The quick setup
        // buttons in the card header change every mesh at once.
        private VisualElement MakeBoundsRow(BoundsMesh m, float indent)
        {
            SkinnedMeshRenderer smr = m.smr;
            Bounds b = smr.localBounds;
            Label name = ToggleTweakUi.MakeLabel(smr.name);
            name.style.marginLeft = indent;
            name.style.paddingTop = 1;
            name.style.paddingBottom = 1;
            name.style.borderBottomWidth = 1;
            name.style.borderBottomColor = CtStyle.RowLine;
            name.tooltip = Sildar.ToggleTweak.Editor.AvatarDescriptorUtility.PathOf(smr.transform, avatarRoot.transform) + "\nRoot bone: " +
                           (smr.rootBone != null ? smr.rootBone.name : "(none: its own object)") +
                           "\nBounds: Center " + Vec(b.center) + ", Extent " + Vec(b.extents) + "\n(click to select)";
            name.RegisterCallback<ClickEvent>(evt => ShowObject(smr.gameObject));
            return name;
        }

        private static string Vec(Vector3 v)
        {
            return "(" + v.x.ToString("0.###", CultureInfo.InvariantCulture) + ", " + v.y.ToString("0.###", CultureInfo.InvariantCulture)
                   + ", " + v.z.ToString("0.###", CultureInfo.InvariantCulture) + ")";
        }

        // The question before Set all Bounds (n = skinned meshes that are set).
        internal static string SetAllBoundsQuestion(int n)
        {
            return "Set the bounds of " + CleanFinder.Count(n, "skinned mesh", "skinned meshes")
                + " to Center (0, 0, 0), Extent (1, 1, 1)? Ctrl+Z undoes it.";
        }

        private void SetAllBounds(List<BoundsMesh> meshes)
        {
            var list = meshes.ConvertAll(m => m.smr);
            int count = list.FindAll(smr => smr != null).Count;
            if (count > 0 && !EditorUtility.DisplayDialog(DialogTitle, SetAllBoundsQuestion(count), "Set all", "Cancel"))
                return;
            int n = SetAllBoundsTo(list, SetAllBoundsValue);
            ActionLog.Add("Set all bounds", CleanFinder.Count(n, "skinned mesh", "skinned meshes") + ": Center (0, 0, 0), Extent (1, 1, 1)",
                ActionLevel.Ok);
            RebuildContent();
        }

        // Every mesh gets the same localBounds, as one Undo step. Returns how many were set.
        internal static int SetAllBoundsTo(IList<SkinnedMeshRenderer> meshes, Bounds bounds)
        {
            var targets = new List<SkinnedMeshRenderer>();
            foreach (SkinnedMeshRenderer smr in meshes)
                if (smr != null)
                    targets.Add(smr);
            if (targets.Count == 0)
                return 0;
            int group = UndoGroup.Begin(BoundsSetAllUndoName);
            Undo.RecordObjects(targets.ToArray(), BoundsSetAllUndoName);
            foreach (SkinnedMeshRenderer smr in targets)
            {
                smr.localBounds = bounds;
                EditorUtility.SetDirty(smr);
                PrefabUtility.RecordPrefabInstancePropertyModifications(smr);
            }
            Undo.CollapseUndoOperations(group);
            return targets.Count;
        }
    }
}
