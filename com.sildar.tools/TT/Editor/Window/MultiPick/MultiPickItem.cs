using System;
using System.Collections.Generic;

namespace Sildar.ToggleTweak.Editor
{
    // One row of a '++' multi-selection window (a node of a tree; a flat list uses only roots).
    internal class MultiPickItem
    {
        public string key;
        public string label;
        // Grey text after the label in the tree. In a search the window shows the parent path instead.
        public string detail = "";
        public int depth;
        public MultiPickItem parent;
        public readonly List<MultiPickItem> children = new List<MultiPickItem>();
        // GameObject, Component, Renderer... (what the caller needs to build the action).
        public object payload;
        // Group row (a renderer or an object that holds the real rows): its checkbox ticks all its rows and it is never
        // returned to the caller. Searches list the rows of a group, not the group itself.
        public bool isGroup;
        // Already used by the target toggle: shown checked and greyed, never added again.
        public bool alreadyAdded;
        // Live check of alreadyAdded (null = fixed). The window asks it again while it is open, so a row removed or added in
        // the main window (or by Undo) follows (audit POP-8).
        public Func<bool> addedNow;
        public bool isChecked;
        public bool expanded;

        // Every row below this one that is not a group (a nested group's rows too, in tree order).
        public IEnumerable<MultiPickItem> Leaves()
        {
            foreach (MultiPickItem child in children)
            {
                if (!child.isGroup)
                    yield return child;
                else
                    foreach (MultiPickItem leaf in child.Leaves())
                        yield return leaf;
            }
        }

        // A subtree built before it was attached gets its levels here (a nested group's rows are one level deeper each).
        private void SetDepth(int level)
        {
            depth = level;
            foreach (MultiPickItem child in children)
                child.SetDepth(level + 1);
        }

        public MultiPickItem AddChild(MultiPickItem child)
        {
            child.parent = this;
            child.SetDepth(depth + 1);
            children.Add(child);
            return child;
        }
    }
}
