using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Sildar.ToggleTweak.Editor
{
    // Window helpers for nested groups (a group inside a group).
    public partial class ToggleTweakWindow
    {
        // Groups in tree order: each group is followed by the groups inside it.
        // The value is the nesting level (0 = inside the root menu).
        private List<KeyValuePair<ToggleGroup, int>> GetGroupsInDisplayOrder()
        {
            var result = new List<KeyValuePair<ToggleGroup, int>>();
            WalkMenus((group, depth, leading) => result.Add(new KeyValuePair<ToggleGroup, int>(group, depth)), null, null);
            return result;
        }

        // Walks the menus in the shared order (sub-menus and items mixed). Calls onGroup(group, depth, items before its first
        // sub-menu) for every menu, then its sub-menus the same way; items after a sub-menu come as onRun(group, depth, items)
        // after that sub-menu's whole subtree. onRootRun(items) is the same for the root menu. Callbacks may be null.
        // Items are not filtered. Menus in a parent cycle are shown at the top level.
        private void WalkMenus(Action<ToggleGroup, int, List<object>> onGroup, Action<ToggleGroup, int, List<object>> onRun,
            Action<List<object>> onRootRun)
        {
            var visited = new HashSet<ToggleGroup>();
            List<ToggleGroup> all = projectData.groups.Where(g => g != null).ToList();

            void Visit(ToggleGroup group, int depth)
            {
                if (!visited.Add(group))
                    return;

                List<object> pieces = string.IsNullOrEmpty(group.Id) ? new List<object>() : MenuPieces(group.Id);
                var leading = new List<object>();
                int i = 0;
                while (i < pieces.Count && !(pieces[i] is ToggleGroup))
                    leading.Add(pieces[i++]);
                if (onGroup != null)
                    onGroup(group, depth, leading);

                var run = new List<object>();
                for (; i < pieces.Count; i++)
                {
                    var child = pieces[i] as ToggleGroup;
                    if (child == null)
                    {
                        run.Add(pieces[i]);
                        continue;
                    }
                    if (child == group || visited.Contains(child))
                        continue;
                    if (run.Count > 0)
                    {
                        if (onRun != null)
                            onRun(group, depth, run);
                        run = new List<object>();
                    }
                    Visit(child, depth + 1);
                }
                if (run.Count > 0 && onRun != null)
                    onRun(group, depth, run);
            }

            // Top menus: no parent, or a parent that does not exist. The root menu's own order comes first.
            var rootRun = new List<object>();
            foreach (object piece in MenuPieces(""))
            {
                var top = piece as ToggleGroup;
                if (top == null)
                {
                    rootRun.Add(piece);
                    continue;
                }
                if (rootRun.Count > 0)
                {
                    if (onRootRun != null)
                        onRootRun(rootRun);
                    rootRun = new List<object>();
                }
                Visit(top, 0);
            }
            if (rootRun.Count > 0 && onRootRun != null)
                onRootRun(rootRun);

            foreach (ToggleGroup group in all)
                if (GameObjectToggleBuilder.FindGroup(projectData, group.parentGroupId) == null)
                    Visit(group, 0);

            // Menus in a parent cycle are never reached above. Show them at the top level.
            foreach (ToggleGroup group in all)
                Visit(group, 0);
        }

        // IDs for the Parent popup: "" = root menu, then every group that is allowed as a parent.
        // The current parent is always kept in the list, even if it is not valid, so it stays visible.
        private List<string> GetParentChoices(ToggleGroup group)
        {
            var ids = new List<string> { "" };
            foreach (ToggleGroup candidate in projectData.groups)
            {
                if (candidate == null) continue;
                if (GameObjectToggleBuilder.CanBeParent(projectData, group, candidate) ||
                    (!string.IsNullOrEmpty(group.parentGroupId) && candidate.Id == group.parentGroupId && candidate != group))
                    ids.Add(candidate.Id);
            }

            return ids;
        }

        // Adds messages for a parent cycle, a missing parent or nesting that is too deep.
        private void AddGroupChainIssues(ToggleGroup group, List<string> issues)
        {
            string error;
            if (GameObjectToggleBuilder.GetGroupChain(projectData, group, out error) == null)
                issues.Add(error);

            if (!string.IsNullOrEmpty(group.parentGroupId) &&
                GameObjectToggleBuilder.FindGroup(projectData, group.parentGroupId) == null)
                issues.Add("The parent of menu '" + group.groupName + "' was not found. The menu is treated as part of the root menu.");
        }
    }
}
