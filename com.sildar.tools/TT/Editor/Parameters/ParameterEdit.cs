using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using VRC.SDK3.Avatars.ScriptableObjects;

namespace Sildar.ToggleTweak.Editor
{
    // The edits of the Parameters tab: Saved / Synced (every Toggle Tweak card with that parameter name plus the asset, one
    // Undo step), Default / Type (Type also moves the FX animator parameter of that name) / Remove for Other rows, and AddParameters for parameters only the animator uses (or a merged controller brings).
    // Only a TT_ copy of the Expression Parameters is written, never the creator's original. DBT, preset, VRChat built-in
    // and build-time rows are read only. Every method returns null when it worked, else the reason (nothing was changed).
    internal static class ParameterEdit
    {
        internal struct NewParameter
        {
            public string name;
            public VRCExpressionParameters.ValueType type;
            public bool? synced;        // null = the synced value passed to AddParameters
            public float defaultValue;
        }

        // Why the asset may not be written (null = it may).
        public static string AssetRefusal(VRCExpressionParameters asset)
        {
            if (asset == null)
                return "The avatar has no Expression Parameters.";
            if (!AvatarCopies.IsTtCopy(asset))
                return "The Expression Parameters are the creator's original. Make TT copies first.";
            return null;
        }

        // Saved / Synced: Toggle Tweak card rows, and Other rows.
        public static bool CanEditFlags(ParameterRow row, bool hasProject)
        {
            return hasProject && row != null && (row.owner == ParameterOwner.TtCard || row.owner == ParameterOwner.Other);
        }

        // Default, Type, Remove: Other rows only (the card owns the rest).
        public static bool CanEditOther(ParameterRow row, bool hasProject)
        {
            return hasProject && row != null && row.owner == ParameterOwner.Other && !row.pending && row.index >= 0;
        }

        public static string SetSaved(ToggleTweakProjectData project, VRCExpressionParameters asset, ParameterRow row, bool value)
        {
            return SetFlag(project, asset, row, value, true);
        }

        public static string SetSynced(ToggleTweakProjectData project, VRCExpressionParameters asset, ParameterRow row, bool value)
        {
            return SetFlag(project, asset, row, value, false);
        }

        private static string SetFlag(ToggleTweakProjectData project, VRCExpressionParameters asset, ParameterRow row, bool value, bool saved)
        {
            if (project == null)
                return "No Toggle Tweak data: the tab is read only.";
            if (!CanEditFlags(row, true))
                return "This row is read only.";
            string refusal = AssetRefusal(asset);
            if (refusal != null)
                return refusal;
            VRCExpressionParameters.Parameter p = ParameterAt(asset, row);
            if (p == null && !row.pending)
                return "The parameter '" + row.name + "' changed. Reopen the tab.";

            if (!saved && value && p != null && !p.networkSynced)
            {
                string over = OverLimit(asset, p.GetBitWidthByType());
                if (over != null)
                    return over;
            }

            string name = saved ? "Toggle Tweak: Change Parameter Saved" : "Toggle Tweak: Change Parameter Synced";
            int group = UndoGroup.Begin(name);
            Undo.RecordObject(asset, name);
            if (project != null)
                Undo.RecordObject(project, name);
            if (p != null)
            {
                if (saved)
                    p.saved = value;
                else
                    p.networkSynced = value;
            }
            // Every card with this parameter name, so Apply all writes the same value again.
            if (row.owner == ParameterOwner.TtCard && project.toggles != null)
                foreach (ToggleConfiguration card in project.toggles)
                    if (WritesCard(row, card))
                    {
                        if (saved)
                            card.saved = value;
                        else
                            card.synced = value;
                    }
            Finish(asset, project, group);
            return null;
        }

        // Saved (saved = true) or Synced of many rows in one Undo step (bulk buttons, "Unsync all hinted"). Rows that are
        // read only are skipped; nothing editable left, a changed asset, or turning Synced on past the VRChat limit refuses all.
        public static string SetMany(ToggleTweakProjectData project, VRCExpressionParameters asset, IList<ParameterRow> rows, bool saved, bool value)
        {
            if (project == null)
                return "No Toggle Tweak data: the tab is read only.";
            string refusal = AssetRefusal(asset);
            if (refusal != null)
                return refusal;
            var targets = new List<ParameterRow>();
            var places = new List<VRCExpressionParameters.Parameter>();
            int extraBits = 0;
            foreach (ParameterRow row in (rows ?? new List<ParameterRow>()).Where(r => CanEditFlags(r, true)))
            {
                VRCExpressionParameters.Parameter p = ParameterAt(asset, row);
                if (p == null && !row.pending)
                    return "The parameter '" + row.name + "' changed. Reopen the tab.";
                targets.Add(row);
                places.Add(p);
                if (!saved && value && p != null && !p.networkSynced)
                    extraBits += p.GetBitWidthByType();
            }
            if (targets.Count == 0)
                return "None of the selected rows can be changed.";
            if (extraBits > 0)
            {
                string over = OverLimit(asset, extraBits);
                if (over != null)
                    return over;
            }

            string name = saved ? "Toggle Tweak: Change Parameters Saved" : "Toggle Tweak: Change Parameters Synced";
            int group = UndoGroup.Begin(name);
            Undo.RecordObject(asset, name);
            Undo.RecordObject(project, name);
            for (int i = 0; i < targets.Count; i++)
            {
                if (places[i] != null)
                {
                    if (saved)
                        places[i].saved = value;
                    else
                        places[i].networkSynced = value;
                }
                if (targets[i].owner == ParameterOwner.TtCard && project.toggles != null)
                    foreach (ToggleConfiguration card in project.toggles)
                        if (WritesCard(targets[i], card))
                        {
                            if (saved)
                                card.saved = value;
                            else
                                card.synced = value;
                        }
            }
            Finish(asset, project, group);
            return null;
        }

        public static string SetDefault(VRCExpressionParameters asset, ParameterRow row, float value)
        {
            string refusal = OtherRefusal(asset, row);
            if (refusal != null)
                return refusal;
            VRCExpressionParameters.Parameter p = ParameterAt(asset, row);
            if (p == null)
                return "The parameter '" + row.name + "' changed. Reopen the tab.";
            int group = UndoGroup.Begin("Toggle Tweak: Change Parameter Default");
            Undo.RecordObject(asset, "Toggle Tweak: Change Parameter Default");
            p.defaultValue = Clamp(p.valueType, value);
            Finish(asset, null, group);
            return null;
        }

        // fx (optional): the FX controller. A parameter of the same name there with another type (not a Trigger) gets the
        // new type and its default converted, in the same Undo step. Refused when that controller is not a TT_ copy.
        public static string SetType(VRCExpressionParameters asset, ParameterRow row, VRCExpressionParameters.ValueType type,
            UnityEditor.Animations.AnimatorController fx = null)
        {
            string refusal = OtherRefusal(asset, row);
            if (refusal != null)
                return refusal;
            VRCExpressionParameters.Parameter p = ParameterAt(asset, row);
            if (p == null)
                return "The parameter '" + row.name + "' changed. Reopen the tab.";
            if (p.networkSynced && type != p.valueType)
            {
                int newBits = type == VRCExpressionParameters.ValueType.Bool ? 1 : (p.bitWidth == 0 ? 8 : p.bitWidth);
                string over = OverLimit(asset, newBits - p.GetBitWidthByType());
                if (over != null)
                    return over;
            }
            int animIndex = AnimatorParameterToAlign(fx, row.name, type);
            if (animIndex >= 0 && !AvatarCopies.IsTtCopy(fx))
                return "The FX controller is the creator's original, and it has '" + row.name + "' as another type. Make TT copies first.";
            int group = UndoGroup.Begin("Toggle Tweak: Change Parameter Type");
            Undo.RecordObject(asset, "Toggle Tweak: Change Parameter Type");
            p.valueType = type;
            if (type != VRCExpressionParameters.ValueType.Bool && p.bitWidth == 0)
                p.bitWidth = 8;
            p.defaultValue = Clamp(type, p.defaultValue);
            if (animIndex >= 0)
            {
                Undo.RecordObject(fx, "Toggle Tweak: Change Parameter Type");
                AnimatorControllerParameter[] list = fx.parameters;
                list[animIndex] = Converted(list[animIndex], type);
                fx.parameters = list;
                EditorUtility.SetDirty(fx);
            }
            Finish(asset, null, group);
            return null;
        }

        // The index of the FX parameter named name whose type differs from type (Triggers are left alone); -1 when none.
        internal static int AnimatorParameterToAlign(UnityEditor.Animations.AnimatorController fx, string name, VRCExpressionParameters.ValueType type)
        {
            if (fx == null || string.IsNullOrEmpty(name))
                return -1;
            AnimatorControllerParameter[] list = fx.parameters;
            AnimatorControllerParameterType wanted = AnimatorType(type);
            for (int i = 0; i < list.Length; i++)
                if (list[i].name == name)
                    return list[i].type == wanted || list[i].type == AnimatorControllerParameterType.Trigger ? -1 : i;
            return -1;
        }

        private static AnimatorControllerParameterType AnimatorType(VRCExpressionParameters.ValueType type)
        {
            return type == VRCExpressionParameters.ValueType.Bool ? AnimatorControllerParameterType.Bool
                : type == VRCExpressionParameters.ValueType.Int ? AnimatorControllerParameterType.Int : AnimatorControllerParameterType.Float;
        }

        // A copy of source with the new type; the default keeps its value (Bool true = 1, Int clamped to 0-255).
        private static AnimatorControllerParameter Converted(AnimatorControllerParameter source, VRCExpressionParameters.ValueType type)
        {
            float value = source.type == AnimatorControllerParameterType.Bool ? (source.defaultBool ? 1f : 0f)
                : source.type == AnimatorControllerParameterType.Int ? source.defaultInt : source.defaultFloat;
            value = Clamp(type, value);
            return new AnimatorControllerParameter
            {
                name = source.name,
                type = AnimatorType(type),
                defaultBool = value != 0f,
                defaultInt = Mathf.RoundToInt(value),
                defaultFloat = value,
            };
        }

        public static string Remove(VRCExpressionParameters asset, ParameterRow row)
        {
            string refusal = OtherRefusal(asset, row);
            if (refusal != null)
                return refusal;
            if (ParameterAt(asset, row) == null)
                return "The parameter '" + row.name + "' changed. Reopen the tab.";
            int group = UndoGroup.Begin("Toggle Tweak: Remove Parameter");
            Undo.RecordObject(asset, "Toggle Tweak: Remove Parameter");
            var list = asset.parameters.ToList();
            list.RemoveAt(row.index);
            asset.parameters = list.ToArray();
            Finish(asset, null, group);
            return null;
        }

        // A row that "Remove unused" may take: an Other row (CanEditOther) whose name is in the unused set.
        public static bool CanRemoveUnused(ParameterRow row, bool hasProject, ICollection<string> unused)
        {
            return CanEditOther(row, hasProject) && unused != null && unused.Contains(row.name);
        }

        // The rows the bulk "Remove unused" button takes (CanRemoveUnused), in row order.
        public static List<ParameterRow> UnusedRows(IEnumerable<ParameterRow> rows, bool hasProject, ICollection<string> unused)
        {
            return (rows ?? new List<ParameterRow>()).Where(r => CanRemoveUnused(r, hasProject, unused)).ToList();
        }

        // Removes many Other rows in one Undo step (bulk "Remove unused"). Rows that are read only are skipped; the creator's
        // asset, a stale row (the name is no longer at the row's place) or nothing left refuses all and changes nothing.
        public static string RemoveMany(VRCExpressionParameters asset, IList<ParameterRow> rows)
        {
            string refusal = AssetRefusal(asset);
            if (refusal != null)
                return refusal;
            var targets = new List<ParameterRow>();
            foreach (ParameterRow row in (rows ?? new List<ParameterRow>()).Where(r => CanEditOther(r, true)))
            {
                if (ParameterAt(asset, row) == null)
                    return "The parameter '" + row.name + "' changed. Reopen the tab.";
                if (targets.All(t => t.index != row.index))
                    targets.Add(row);
            }
            if (targets.Count == 0)
                return "None of these rows can be removed.";

            int group = UndoGroup.Begin("Toggle Tweak: Remove Parameters");
            Undo.RecordObject(asset, "Toggle Tweak: Remove Parameters");
            var list = asset.parameters.ToList();
            foreach (ParameterRow row in targets.OrderByDescending(t => t.index))
                list.RemoveAt(row.index);
            asset.parameters = list.ToArray();
            Finish(asset, null, group);
            return null;
        }

        // Adds parameters that exist in a playable layer but not in the Expression Parameters (P5 "Animator only" rows).
        // Names the asset already has are skipped. Refused when the sync cost would pass the VRChat limit.
        public static string AddParameters(VRCExpressionParameters asset, IList<NewParameter> items, bool saved, bool synced)
        {
            string refusal = AssetRefusal(asset);
            if (refusal != null)
                return refusal;
            if (items == null || items.Count == 0)
                return null;

            List<VRCExpressionParameters.Parameter> fresh = Fresh(asset, items, saved, synced);
            if (fresh.Count == 0)
                return null;

            int max = VRCExpressionParameters.MAX_PARAMETER_COST;
            int total = asset.CalcTotalCost() + fresh.Sum(p => p.networkSynced ? p.GetBitWidthByType() : 0);
            if (total > max)
                return "Adding these would use " + total + " of " + max + " sync bits. Nothing was added.";

            int group = UndoGroup.Begin("Toggle Tweak: Add Parameters");
            Undo.RecordObject(asset, "Toggle Tweak: Add Parameters");
            asset.parameters = (asset.parameters ?? new VRCExpressionParameters.Parameter[0]).Concat(fresh).ToArray();
            Finish(asset, null, group);
            return null;
        }

        // The sync bits the asset would use after AddParameters (names it already has are not counted).
        public static int CostAfterAdd(VRCExpressionParameters asset, IList<NewParameter> items, bool synced)
        {
            if (asset == null)
                return 0;
            int now = asset.CalcTotalCost();
            if (items == null)
                return now;
            return now + Fresh(asset, items, true, synced).Sum(p => p.networkSynced ? p.GetBitWidthByType() : 0);
        }

        // The entries AddParameters would add: no empty name, none the asset already has, each name once.
        private static List<VRCExpressionParameters.Parameter> Fresh(VRCExpressionParameters asset, IList<NewParameter> items, bool saved, bool synced)
        {
            var fresh = new List<VRCExpressionParameters.Parameter>();
            var seen = new HashSet<string>();
            foreach (NewParameter item in items)
            {
                if (string.IsNullOrEmpty(item.name) || asset.FindParameter(item.name) != null || !seen.Add(item.name))
                    continue;
                var p = new VRCExpressionParameters.Parameter
                {
                    name = item.name,
                    valueType = item.type,
                    saved = saved,
                    networkSynced = item.synced ?? synced,
                    defaultValue = Clamp(item.type, item.defaultValue)
                };
                if (item.type != VRCExpressionParameters.ValueType.Bool)
                    p.bitWidth = 8;
                fresh.Add(p);
            }
            return fresh;
        }

        // Menu controls that use a parameter (own parameter or a puppet sub-parameter), as "Main/Clothes: Hat".
        public static List<string> MenuControlsUsing(VRCExpressionsMenu root, string name)
        {
            var users = new List<string>();
            if (root != null && !string.IsNullOrEmpty(name))
                WalkMenu(root, "Main", name, users, new HashSet<VRCExpressionsMenu>());
            return users;
        }

        private static void WalkMenu(VRCExpressionsMenu menu, string path, string name, List<string> users, HashSet<VRCExpressionsMenu> seen)
        {
            if (menu == null || !seen.Add(menu) || menu.controls == null)
                return;
            foreach (VRCExpressionsMenu.Control control in menu.controls)
            {
                if (control == null)
                    continue;
                bool uses = control.parameter != null && control.parameter.name == name;
                if (!uses && control.subParameters != null)
                    uses = control.subParameters.Any(s => s != null && s.name == name);
                if (uses)
                    users.Add(path + ": " + (string.IsNullOrEmpty(control.name) ? "(no name)" : control.name));
                if (control.type == VRCExpressionsMenu.Control.ControlType.SubMenu && control.subMenu != null)
                    WalkMenu(control.subMenu, path + "/" + (string.IsNullOrEmpty(control.name) ? control.subMenu.name : control.name), name, users, seen);
            }
        }

        // Refusal text when adding `extraBits` to the asset's sync cost would pass the VRChat limit (null = fits).
        private static string OverLimit(VRCExpressionParameters asset, int extraBits)
        {
            int max = VRCExpressionParameters.MAX_PARAMETER_COST;
            int total = asset.CalcTotalCost() + extraBits;
            return total > max ? "That would use " + total + " of " + max + " sync bits. Nothing was changed." : null;
        }

        private static string OtherRefusal(VRCExpressionParameters asset, ParameterRow row)
        {
            if (!CanEditOther(row, true))
                return "This row is read only.";
            return AssetRefusal(asset);
        }

        // The cards a Saved / Synced change of this row writes: every card with the row's name (they share the
        // parameter; a named pending row stands for all of them). A pending row with no name is one card's own row
        // (ParameterRows.Build lists each nameless card): only that card, not every other nameless card.
        private static bool WritesCard(ParameterRow row, ToggleConfiguration card)
        {
            if (card == null)
                return false;
            return string.IsNullOrEmpty(row.name) ? card == row.card : card.parameterName == row.name;
        }

        // The asset entry of a row; null when the place no longer holds that name (the asset changed since the tab was built).
        private static VRCExpressionParameters.Parameter ParameterAt(VRCExpressionParameters asset, ParameterRow row)
        {
            if (asset == null || asset.parameters == null || row == null || row.index < 0 || row.index >= asset.parameters.Length)
                return null;
            VRCExpressionParameters.Parameter p = asset.parameters[row.index];
            return p != null && p.name == row.name ? p : null;
        }

        private static float Clamp(VRCExpressionParameters.ValueType type, float value)
        {
            switch (type)
            {
                case VRCExpressionParameters.ValueType.Bool: return value > 0.5f ? 1f : 0f;
                case VRCExpressionParameters.ValueType.Int: return Mathf.Clamp(Mathf.Round(value), 0f, 255f);
                default: return Mathf.Clamp(value, -1f, 1f);
            }
        }

        private static void Finish(VRCExpressionParameters asset, ToggleTweakProjectData project, int group)
        {
            EditorUtility.SetDirty(asset);
            if (project != null)
                EditorUtility.SetDirty(project);
            AssetDatabase.SaveAssets();
            Undo.CollapseUndoOperations(group);
        }
    }
}
