using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Sildar.ToggleTweak.Editor
{
    // DBT sync: compares the shared DBT layer with the cards and rebuilds its folder structure (RebuildDbtStructure).

    // One toggle in the DBT list: where it is now and where it should be.
    internal class DbtToggleStatus
    {
        public ToggleConfiguration toggle;
        public bool isInDbt;
        // Marked as DBT, but its DBT entry is gone (only known with the FX controller). Sync DBT clears the mark.
        public bool staleFlag;
        public bool shouldBeInDbt;
        // Why it is (or must stay) a layer. Empty when it belongs in the DBT.
        public string reason = "";
        // The DBT folder of the toggle (menu names, for example "Outfits / Shoes"). Empty = the root.
        public string folder = "";
    }

    internal class DbtSyncItem
    {
        public ToggleConfiguration toggle;
        public string reason = "";
        public string folder = "";
    }

    // The result of BuildDbtSyncPlan. Nothing changes until ApplyDbtSyncPlan runs it.
    internal class DbtSyncPlan
    {
        public readonly List<DbtSyncItem> toDbt = new List<DbtSyncItem>();
        public readonly List<DbtSyncItem> toLayer = new List<DbtSyncItem>();
        // Marked as DBT, but the DBT has no entry for them (layer or leaf deleted by hand): the flag is cleared.
        public readonly List<DbtSyncItem> clearFlag = new List<DbtSyncItem>();
        // Folder and tree changes: create, move, remove, rename, settings.
        public readonly List<string> structure = new List<string>();
        public readonly List<string> skipped = new List<string>();
        public readonly List<string> warnings = new List<string>();
        public readonly List<string> errors = new List<string>();

        public bool HasErrors { get { return errors.Count > 0; } }
        public bool IsEmpty { get { return toDbt.Count == 0 && toLayer.Count == 0 && clearFlag.Count == 0 && structure.Count == 0; } }

        private const string ClearFlagTitle = "Marked as DBT, but the DBT entry is gone (flag cleared, Apply builds them again)";

        public string ToText()
        {
            var sb = new System.Text.StringBuilder();
            if (errors.Count > 0)
            {
                sb.AppendLine("Cannot sync the DBT:");
                foreach (string e in errors) sb.AppendLine("  - " + e);
                return sb.ToString().TrimEnd();
            }
            if (IsEmpty)
                sb.AppendLine("The DBT is in sync. Nothing to change.");

            if (toDbt.Count > 0)
            {
                sb.AppendLine("Move into the DBT (" + toDbt.Count + "):");
                foreach (DbtSyncItem item in toDbt)
                    sb.AppendLine("  - " + item.toggle.toggleName + " -> " + (item.folder.Length == 0 ? "root" : item.folder));
            }
            if (toLayer.Count > 0)
            {
                if (sb.Length > 0) sb.AppendLine();
                sb.AppendLine("Move back to their own FX layers (" + toLayer.Count + "):");
                foreach (DbtSyncItem item in toLayer)
                    sb.AppendLine("  - " + item.toggle.toggleName + ": " + item.reason);
            }
            if (clearFlag.Count > 0)
            {
                if (sb.Length > 0) sb.AppendLine();
                sb.AppendLine(ClearFlagTitle + " (" + clearFlag.Count + "):");
                foreach (DbtSyncItem item in clearFlag)
                    sb.AppendLine("  - " + item.toggle.toggleName + ": " + item.reason);
            }
            if (structure.Count > 0)
            {
                if (sb.Length > 0) sb.AppendLine();
                sb.AppendLine("DBT folders and trees:");
                foreach (string s in structure) sb.AppendLine("  - " + s);
            }
            if (skipped.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("Not changed (" + skipped.Count + "):");
                foreach (string s in skipped) sb.AppendLine("  - " + s);
            }
            if (warnings.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("Notes:");
                foreach (string w in warnings) sb.AppendLine("  - " + w);
            }
            return sb.ToString().TrimEnd();
        }

        // Most lines a summary shows of one list before "... and N more".
        private const int SummaryListLimit = 6;

        // The short text of the Sync DBT confirm window: counts per top folder and per kind of change, all notes.
        // The full list (ToText) goes to the Unity Console. Display only: the plan itself does not change.
        public string ToSummaryText()
        {
            if (errors.Count > 0 || IsEmpty)
                return ToText();

            var sb = new System.Text.StringBuilder();
            // Notes first: when FitDialog cuts a long text it cuts the end, and the plan lists are in the Console.
            if (warnings.Count > 0)
            {
                sb.AppendLine("Notes:");
                foreach (string w in warnings) sb.AppendLine("  - " + w);
            }
            if (toDbt.Count > 0)
            {
                if (sb.Length > 0) sb.AppendLine();
                sb.AppendLine("Move into the DBT (" + toDbt.Count + "):");
                // One line per top folder (the first part of the folder path), in the order of the plan.
                var tops = new List<string>();
                var counts = new Dictionary<string, int>();
                var folders = new Dictionary<string, HashSet<string>>();
                foreach (DbtSyncItem item in toDbt)
                {
                    string folder = item.folder ?? "";
                    int cut = folder.IndexOf(" / ", StringComparison.Ordinal);
                    string top = folder.Length == 0 ? "root" : (cut < 0 ? folder : folder.Substring(0, cut));
                    if (!counts.ContainsKey(top))
                    {
                        tops.Add(top);
                        counts[top] = 0;
                        folders[top] = new HashSet<string>();
                    }
                    counts[top]++;
                    folders[top].Add(folder);
                }
                foreach (string top in tops)
                {
                    string line = "  - " + top + ": " + ToggleTweakWindow.CountText(counts[top], "toggle", "toggles");
                    if (folders[top].Count > 1)
                        line += " in " + folders[top].Count + " folders";
                    sb.AppendLine(line);
                }
            }
            if (toLayer.Count > 0)
            {
                if (sb.Length > 0) sb.AppendLine();
                sb.AppendLine("Move back to their own FX layers (" + toLayer.Count + "):");
                AppendLimited(sb, toLayer.Select(item => item.toggle.toggleName + ": " + item.reason));
            }
            if (clearFlag.Count > 0)
            {
                if (sb.Length > 0) sb.AppendLine();
                sb.AppendLine(ClearFlagTitle + " (" + clearFlag.Count + "):");
                AppendLimited(sb, clearFlag.Select(item => item.toggle.toggleName));
            }
            if (structure.Count > 0)
            {
                if (sb.Length > 0) sb.AppendLine();
                sb.AppendLine("DBT folders and trees:");
                // Many lines of the same kind become one count line; the rare lines are shown as they are.
                int create = structure.Count(s => s.StartsWith("Create the folder ", StringComparison.Ordinal));
                int remove = structure.Count(s => s.StartsWith("Remove the folder ", StringComparison.Ordinal));
                int move = structure.Count(s => s.StartsWith("Move '", StringComparison.Ordinal));
                int rename = structure.Count(s => s.StartsWith("Rename the blend tree of ", StringComparison.Ordinal));
                var other = structure.Where(s => !s.StartsWith("Create the folder ", StringComparison.Ordinal) &&
                                                 !s.StartsWith("Remove the folder ", StringComparison.Ordinal) &&
                                                 !s.StartsWith("Move '", StringComparison.Ordinal) &&
                                                 !s.StartsWith("Rename the blend tree of ", StringComparison.Ordinal)).ToList();
                AppendLimited(sb, other);
                string layer = "'" + GameObjectToggleBuilder.DbtLayerName + "'";
                if (create > 0) sb.AppendLine("  - Create " + ToggleTweakWindow.CountText(create, "folder", "folders") + " in " + layer + ".");
                if (remove > 0) sb.AppendLine("  - Remove " + ToggleTweakWindow.CountText(remove, "empty folder", "empty folders") + ".");
                if (move > 0) sb.AppendLine("  - Move " + ToggleTweakWindow.CountText(move, "toggle tree", "toggle trees") + " to another folder.");
                if (rename > 0) sb.AppendLine("  - Rename " + ToggleTweakWindow.CountText(rename, "toggle tree", "toggle trees") + ".");
            }
            if (skipped.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("Not changed (" + skipped.Count + "):");
                AppendLimited(sb, skipped);
            }
            sb.AppendLine();
            sb.Append("The full list is in the Unity Console.");
            return sb.ToString().TrimEnd();
        }

        private static void AppendLimited(System.Text.StringBuilder sb, IEnumerable<string> items)
        {
            List<string> all = items.ToList();
            foreach (string s in all.Take(SummaryListLimit)) sb.AppendLine("  - " + s);
            if (all.Count > SummaryListLimit)
                sb.AppendLine("  - ... and " + (all.Count - SummaryListLimit) + " more");
        }
    }

    // Keeps the Combined DBT in sync with the data: which toggles are in it, and the folders (one per menu).
    // The whole folder structure is rebuilt from the data in one step. The leaves (one 1D tree per toggle) are reused.
    internal static partial class GameObjectToggleBuilder
    {
        // ------------------------------------------------------------ lists

        // Every toggle of the project: in the DBT now, should be in the DBT, and why not.
        // With the FX controller, other layers that read a card's parameter keep it out (see ShouldBeInDbt).
        public static List<DbtToggleStatus> GetDbtStatusList(ToggleTweakProjectData project, AnimatorController controller = null)
        {
            var list = new List<DbtToggleStatus>();
            if (project == null)
                return list;
            foreach (ToggleConfiguration toggle in project.toggles)
            {
                if (toggle == null)
                    continue;
                string reason;
                bool should = ShouldBeInDbt(project, toggle, out reason, controller);
                bool really = IsReallyInDbt(toggle, controller);
                list.Add(new DbtToggleStatus
                {
                    toggle = toggle,
                    isInDbt = really,
                    staleFlag = toggle.inDbt && !really,
                    shouldBeInDbt = should,
                    reason = reason,
                    folder = GetDbtFolderPath(project, toggle)
                });
            }
            return list;
        }

        // The DBT folder of a toggle: its menu names from the top, for example "Outfits / Shoes". Empty = the root.
        public static string GetDbtFolderPath(ToggleTweakProjectData project, ToggleConfiguration toggle)
        {
            return string.Join(" / ", DbtGroupChain(project, toggle).Select(g => DbtMenuName(g)).ToArray());
        }

        private static List<ToggleGroup> DbtGroupChain(ToggleTweakProjectData project, ToggleConfiguration toggle)
        {
            ToggleGroup group = FindGroupOf(project, toggle);
            if (group == null)
                return new List<ToggleGroup>();
            string error;
            // A menu with a parent cycle or too deep: its toggles go to the root.
            return GetGroupChain(project, group, out error) ?? new List<ToggleGroup>();
        }

        private static string DbtMenuName(ToggleGroup group)
        {
            return group == null || string.IsNullOrWhiteSpace(group.groupName) ? "Menu" : group.groupName.Trim();
        }

        // ------------------------------------------------------------ wanted layout

        private class DbtFolderSpec
        {
            public ToggleGroup group;
            public string treeName = "";
            public string label = "";
            // The tree names from the root, each after a '/'. "" = the root.
            public string key = "";
            public readonly List<DbtFolderSpec> folders = new List<DbtFolderSpec>();
            public readonly List<ToggleConfiguration> leaves = new List<ToggleConfiguration>();
        }

        // The wanted folders: one per menu that has DBT toggles (in it or in a menu inside it), nested like the menus.
        // Sub-menu folders come first (in menu order), then the leaves (in the order of the Toggles tab).
        private static DbtFolderSpec BuildDbtLayout(ToggleTweakProjectData project, IEnumerable<ToggleConfiguration> dbtToggles)
        {
            var root = new DbtFolderSpec();
            var byGroup = new Dictionary<ToggleGroup, DbtFolderSpec>();
            foreach (ToggleConfiguration toggle in dbtToggles.Where(t => t != null).Distinct().OrderBy(t => project.ToggleRank(t)))
            {
                DbtFolderSpec spec = root;
                foreach (ToggleGroup group in DbtGroupChain(project, toggle))
                {
                    DbtFolderSpec next;
                    if (!byGroup.TryGetValue(group, out next))
                    {
                        next = new DbtFolderSpec { group = group };
                        byGroup[group] = next;
                        spec.folders.Add(next);
                    }
                    spec = next;
                }
                spec.leaves.Add(toggle);
            }
            NameDbtFolders(project, root);
            return root;
        }

        // Folder name = "(WD On) " + menu name. Two sibling menus with the same name: the later one gets a short id suffix.
        private static void NameDbtFolders(ToggleTweakProjectData project, DbtFolderSpec spec)
        {
            spec.folders.Sort((a, b) => project.groups.IndexOf(a.group).CompareTo(project.groups.IndexOf(b.group)));
            var used = new HashSet<string>();
            foreach (DbtFolderSpec folder in spec.folders)
            {
                string name = DbtMenuName(folder.group);
                string treeName = DbtWdOnPrefix + name;
                if (!used.Add(treeName))
                {
                    string id = folder.group.Id ?? "";
                    treeName = DbtWdOnPrefix + name + " [" + (id.Length > 6 ? id.Substring(0, 6) : id) + "]";
                    used.Add(treeName);
                }
                folder.treeName = treeName;
                folder.label = spec.label.Length == 0 ? name : spec.label + " / " + name;
                folder.key = spec.key + "/" + treeName;
                NameDbtFolders(project, folder);
            }
        }

        private static void CollectDbtWanted(DbtFolderSpec spec, Dictionary<string, string> folderLabels, Dictionary<string, DbtFolderSpec> leafSpec)
        {
            foreach (ToggleConfiguration toggle in spec.leaves)
                if (!string.IsNullOrEmpty(toggle.parameterName))
                    leafSpec[toggle.parameterName] = spec;
            foreach (DbtFolderSpec folder in spec.folders)
            {
                folderLabels[folder.key] = folder.label;
                CollectDbtWanted(folder, folderLabels, leafSpec);
            }
        }

        // ------------------------------------------------------------ what is there now

        private class DbtScan
        {
            // Parameter -> leaf, and parameter -> key of the folder that holds it.
            public readonly Dictionary<string, BlendTree> leaves = new Dictionary<string, BlendTree>();
            public readonly Dictionary<string, string> leafKey = new Dictionary<string, string>();
            // Key -> folder.
            public readonly Dictionary<string, BlendTree> folders = new Dictionary<string, BlendTree>();
            public readonly List<BlendTree> allFolders = new List<BlendTree>();
            // The current child entry of every motion (keeps its time scale and other values).
            public readonly Dictionary<Motion, ChildMotion> entries = new Dictionary<Motion, ChildMotion>();
            // Motions that are not a leaf (a clip or tree added by hand): they are kept at the root.
            public readonly List<Motion> others = new List<Motion>();
            public bool settingsWrong;
        }

        private static DbtScan ScanDbt(BlendTree root)
        {
            var scan = new DbtScan();
            if (root != null)
                ScanDbtTree(root, "", scan, 0);
            return scan;
        }

        private static void ScanDbtTree(BlendTree tree, string key, DbtScan scan, int depth)
        {
            if (tree.blendParameter != DbtWeightParameter || IsNormalizedBlendValuesOn(tree))
                scan.settingsWrong = true;
            foreach (ChildMotion child in tree.children)
            {
                if (child.motion == null)
                    continue;
                if (child.directBlendParameter != DbtWeightParameter)
                    scan.settingsWrong = true;
                if (!scan.entries.ContainsKey(child.motion))
                    scan.entries[child.motion] = child;

                var sub = child.motion as BlendTree;
                if (sub != null && sub.blendType == BlendTreeType.Direct && depth < DbtMaxDepth && !scan.allFolders.Contains(sub))
                {
                    string subKey = key + "/" + sub.name;
                    scan.allFolders.Add(sub);
                    if (!scan.folders.ContainsKey(subKey))
                        scan.folders[subKey] = sub;
                    ScanDbtTree(sub, subKey, scan, depth + 1);
                }
                else if (sub != null && sub.blendType != BlendTreeType.Direct && !string.IsNullOrEmpty(sub.blendParameter) &&
                         !scan.leaves.ContainsKey(sub.blendParameter))
                {
                    scan.leaves[sub.blendParameter] = sub;
                    scan.leafKey[sub.blendParameter] = key;
                }
                else if (!scan.others.Contains(child.motion))
                {
                    scan.others.Add(child.motion);
                }
            }
        }

        private static string DbtKeyLabel(string key)
        {
            string[] parts = (key ?? "").Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(p => p.StartsWith(DbtWdOnPrefix, StringComparison.Ordinal) ? p.Substring(DbtWdOnPrefix.Length) : p)
                .ToArray();
            return parts.Length == 0 ? "the root" : "'" + string.Join(" / ", parts) + "'";
        }

        // The toggles in the DBT whose leaf is in the tree (one toggle per parameter).
        private static List<ToggleConfiguration> DbtMembers(ToggleTweakProjectData project, DbtScan scan)
        {
            var seen = new HashSet<string>();
            return project.toggles
                .Where(t => t != null && t.inDbt && !string.IsNullOrEmpty(t.parameterName) &&
                            scan.leaves.ContainsKey(t.parameterName) && seen.Add(t.parameterName))
                .ToList();
        }

        // ------------------------------------------------------------ rebuild

        // Rebuilds the folders of the DBT from the data in one step: state and root names, one folder per menu, every
        // leaf in the folder of its menu, empty folders removed, settings fixed. Leaves keep their parameter, clips and
        // thresholds. Motions that are not a leaf of a DBT toggle stay at the root. Running it twice changes nothing.
        // When nothing is left, the layer and 'TT_Weight' go. Call it inside an Undo group.
        internal static void RebuildDbtStructure(ToggleTweakProjectData project, AnimatorController controller)
        {
            if (project == null || controller == null)
                return;
            AnimatorState state;
            BlendTree root = GetDbtRoot(controller, out state);
            if (root == null)
                return;

            DbtScan scan = ScanDbt(root);
            List<ToggleConfiguration> members = DbtMembers(project, scan);
            var memberParameters = new HashSet<string>(members.Select(t => t.parameterName));
            var others = new List<Motion>(scan.others);
            foreach (KeyValuePair<string, BlendTree> pair in scan.leaves)
                if (!memberParameters.Contains(pair.Key))
                    others.Add(pair.Value);

            DbtFolderSpec layout = BuildDbtLayout(project, members);
            var reused = new HashSet<BlendTree>();
            List<ChildMotion> top = BuildDbtChildren(controller, layout, scan, reused);
            foreach (Motion motion in others)
                top.Add(DbtEntry(motion, scan));

            ApplyDbtTreeSettings(root, DbtStateName);
            SetDbtChildren(root, top.ToArray());

            if (state.name != DbtStateName || !state.writeDefaultValues)
            {
                RecordNow(state);
                state.name = DbtStateName;
                state.writeDefaultValues = true;
                EditorUtility.SetDirty(state);
            }

            List<BlendTree> unused = scan.allFolders.Where(f => !reused.Contains(f)).ToList();
            if (top.Count == 0)
                RemoveDbtLayer(controller);
            DeleteBlendTrees(controller, unused);
        }

        private static List<ChildMotion> BuildDbtChildren(AnimatorController controller, DbtFolderSpec spec, DbtScan scan, HashSet<BlendTree> reused)
        {
            var list = new List<ChildMotion>();
            foreach (DbtFolderSpec folderSpec in spec.folders)
            {
                BlendTree folder;
                if (!scan.folders.TryGetValue(folderSpec.key, out folder) || reused.Contains(folder))
                    folder = NewDbtDirectTree(controller, folderSpec.treeName);
                reused.Add(folder);
                ApplyDbtTreeSettings(folder, folderSpec.treeName);
                SetDbtChildren(folder, BuildDbtChildren(controller, folderSpec, scan, reused).ToArray());
                list.Add(DbtEntry(folder, scan));
            }
            foreach (ToggleConfiguration toggle in spec.leaves)
            {
                BlendTree leaf = scan.leaves[toggle.parameterName];
                string name = DbtLeafName(toggle.toggleName);
                if (leaf.name != name)
                {
                    RecordNow(leaf);
                    leaf.name = name;
                    EditorUtility.SetDirty(leaf);
                }
                list.Add(DbtEntry(leaf, scan));
            }
            return list;
        }

        private static ChildMotion DbtEntry(Motion motion, DbtScan scan)
        {
            ChildMotion entry;
            if (!scan.entries.TryGetValue(motion, out entry))
                entry = new ChildMotion { timeScale = 1f };
            entry.motion = motion;
            entry.directBlendParameter = DbtWeightParameter;
            if (entry.timeScale == 0f)
                entry.timeScale = 1f;
            return entry;
        }

        private static void ApplyDbtTreeSettings(BlendTree tree, string name)
        {
            if (tree.name != name || tree.blendType != BlendTreeType.Direct || tree.blendParameter != DbtWeightParameter)
            {
                RecordNow(tree);
                tree.name = name;
                tree.blendType = BlendTreeType.Direct;
                tree.blendParameter = DbtWeightParameter;
                EditorUtility.SetDirty(tree);
            }
            SetNormalizedBlendValuesOff(tree);
        }

        private static void SetDbtChildren(BlendTree tree, ChildMotion[] children)
        {
            ChildMotion[] now = tree.children;
            bool same = now.Length == children.Length;
            for (int i = 0; same && i < now.Length; i++)
                same = now[i].motion == children[i].motion && now[i].directBlendParameter == children[i].directBlendParameter;
            if (same)
                return;
            RecordNow(tree);
            tree.children = children;
            EditorUtility.SetDirty(tree);
        }

        // Lines for the plan: what the rebuild changes when 'after' are the DBT toggles.
        private static void DescribeDbtStructure(ToggleTweakProjectData project, AnimatorController controller,
                                                 List<ToggleConfiguration> after, HashSet<string> leaving, List<string> lines)
        {
            AnimatorState state;
            BlendTree root = GetDbtRoot(controller, out state);
            DbtScan scan = ScanDbt(root);
            DbtFolderSpec layout = BuildDbtLayout(project, after);
            var wantedFolders = new Dictionary<string, string>();
            var leafSpec = new Dictionary<string, DbtFolderSpec>();
            CollectDbtWanted(layout, wantedFolders, leafSpec);

            if (root == null)
            {
                if (after.Count > 0)
                    lines.Add("Create the FX layer '" + DbtLayerName + "' (state '" + DbtStateName + "', Write Defaults on) and the Animator parameter '" + DbtWeightParameter + "'.");
            }
            else
            {
                var afterParameters = new HashSet<string>(after.Select(t => t.parameterName));
                int othersLeft = scan.others.Count + scan.leaves.Keys.Count(k => !afterParameters.Contains(k) && !leaving.Contains(k));
                if (after.Count == 0 && othersLeft == 0)
                {
                    lines.Add("Remove the FX layer '" + DbtLayerName + "' and the Animator parameter '" + DbtWeightParameter + "' (no toggle is left in it).");
                    return;
                }
                if (state.name != DbtStateName)
                    lines.Add("Rename the DBT state '" + state.name + "' to '" + DbtStateName + "'.");
                if (root.name != DbtStateName)
                    lines.Add("Rename the root blend tree '" + root.name + "' to '" + DbtStateName + "'.");
            }

            foreach (KeyValuePair<string, string> pair in wantedFolders)
                if (!scan.folders.ContainsKey(pair.Key))
                    lines.Add("Create the folder '" + pair.Value + "'.");
            foreach (KeyValuePair<string, BlendTree> pair in scan.folders)
                if (!wantedFolders.ContainsKey(pair.Key))
                    lines.Add("Remove the folder " + DbtKeyLabel(pair.Key) + " (no DBT toggle is left in that menu).");

            foreach (ToggleConfiguration toggle in after)
            {
                string have;
                DbtFolderSpec want;
                if (!scan.leafKey.TryGetValue(toggle.parameterName, out have) || !leafSpec.TryGetValue(toggle.parameterName, out want))
                    continue;
                if (have != want.key)
                    lines.Add("Move '" + toggle.toggleName + "' from " + DbtKeyLabel(have) + " to " + DbtKeyLabel(want.key) + ".");
                else if (scan.leaves[toggle.parameterName].name != DbtLeafName(toggle.toggleName))
                    lines.Add("Rename the blend tree of '" + toggle.toggleName + "' to 'TT " + toggle.toggleName + "'.");
            }

            if (root != null && scan.settingsWrong)
                lines.Add("Fix the settings of the DBT trees (Direct parameter '" + DbtWeightParameter + "', Normalized Blend Values off).");
        }

        // ------------------------------------------------------------ sync plan

        // Compares where every applied toggle should be with where it is, and the DBT folders with the menus.
        // Changes nothing.
        public static DbtSyncPlan BuildDbtSyncPlan(ToggleTweakProjectData project, GameObject avatar)
        {
            var plan = new DbtSyncPlan();
            var errors = new List<string>();
            RemovalContext c = ResolveForRemoval(project, avatar, errors);
            if (c == null)
            {
                plan.errors.AddRange(errors);
                return plan;
            }
            string problem = DbtLayerProblem(c.controller);
            if (problem.Length > 0)
            {
                plan.errors.Add(problem);
                return plan;
            }

            var after = new List<ToggleConfiguration>();
            var leaving = new HashSet<string>();
            foreach (ToggleConfiguration toggle in project.toggles)
            {
                if (toggle == null)
                    continue;

                bool hasLeaf = !string.IsNullOrEmpty(toggle.parameterName) && DbtHasChild(c.controller, toggle.parameterName);
                // Marked as DBT, but its entry is gone (applied or not): the flag is cleared, Apply builds it again.
                if (toggle.inDbt && !hasLeaf)
                {
                    plan.clearFlag.Add(new DbtSyncItem { toggle = toggle, reason = ClearFlagReason(project, toggle, c.controller) });
                    continue;
                }
                // A card that sits in the DBT but may not any more (moved into a menu a preset turns off) must be seen even
                // when it is not applied: Apply refuses it with "press Sync DBT", so Sync DBT has to take it.
                if (!toggle.applied && !(toggle.inDbt && hasLeaf && GetDbtBlocker(project, toggle).Length > 0))
                    continue;

                string reason;
                bool want = ShouldBeInDbt(project, toggle, out reason, c.controller);

                if (toggle.inDbt)
                {
                    if (want)
                    {
                        if (hasLeaf)
                            after.Add(toggle);
                        else
                            plan.skipped.Add(toggle.toggleName + ": it is marked as DBT, but its blend tree is not in the FX layer '" + DbtLayerName + "'. Apply again.");
                        continue;
                    }
                    string back = GetMigrateBackBlocker(project, toggle, c.controller);
                    if (back.Length == 0)
                    {
                        plan.toLayer.Add(new DbtSyncItem { toggle = toggle, reason = reason });
                        leaving.Add(toggle.parameterName);
                    }
                    else
                    {
                        plan.skipped.Add(toggle.toggleName + ": should leave the DBT (" + reason + "), but cannot: " + back);
                        if (hasLeaf)
                            after.Add(toggle);
                    }
                }
                else if (want && !string.IsNullOrEmpty(toggle.layerName))
                {
                    string block = GetMigrateToDbtBlocker(project, toggle, c.controller);
                    if (block.Length == 0)
                    {
                        plan.toDbt.Add(new DbtSyncItem
                        {
                            toggle = toggle,
                            reason = "Nothing blocks it.",
                            folder = GetDbtFolderPath(project, toggle)
                        });
                        after.Add(toggle);
                    }
                    else
                    {
                        plan.skipped.Add(toggle.toggleName + ": " + block);
                    }
                }
            }

            DescribeDbtStructure(project, c.controller, after, leaving, plan.structure);

            if (!project.combinedDbt)
                plan.warnings.Add("Combined DBT is off: toggles with their own layer are not moved in. Toggles in the DBT stay unless something blocks them.");
            if (!plan.IsEmpty)
            {
                plan.warnings.Add("A copy of the FX controller is saved in the Trash folder first. Edit > Undo also works.");
                if (plan.toDbt.Any(i => GetKind(project, i.toggle) == ToggleParameterKind.Toggle))
                    plan.warnings.Add("On/off toggles that move in get a Float Animator parameter (their Expression parameter stays a Bool, 1 bit).");
                if (plan.toLayer.Any(i => GetKind(project, i.toggle) == ToggleParameterKind.Toggle))
                    plan.warnings.Add("On/off toggles that move back get a Bool Animator parameter again.");
                if (plan.toDbt.Any(i => GetKind(project, i.toggle) == ToggleParameterKind.ChoiceCard))
                    plan.warnings.Add("Choice cards that move in get a Float Animator parameter (their Expression parameter stays an Int, same bits).");
                if (plan.toLayer.Any(i => GetKind(project, i.toggle) == ToggleParameterKind.ChoiceCard))
                    plan.warnings.Add("Choice cards that move back get an Int Animator parameter again.");
            }
            return plan;
        }

        // A card with a cleared stale flag that Apply will give its own layer: its old DBT Float goes back to a Bool / Int now,
        // so the next Apply has no type clash. False when it goes back into the DBT (it keeps the Float) or other layers use the Float.
        private static bool ClearFlagTurnsFloatBack(ToggleTweakProjectData project, ToggleConfiguration toggle, AnimatorController controller)
        {
            if (string.IsNullOrEmpty(toggle.parameterName))
                return false;
            ToggleParameterKind kind = GetKind(project, toggle);
            bool backIntoDbt = WantsDbtFresh(project, toggle) && FxReaderBlocker(project, toggle, controller, toggle.parameterName).Length == 0;
            return !backIntoDbt && CanTurnStaleFloatBack(controller, toggle.parameterName, kind);
        }

        private static string ClearFlagReason(ToggleTweakProjectData project, ToggleConfiguration toggle, AnimatorController controller)
        {
            return "marked as DBT, but its DBT entry is gone: the flag is cleared (Apply builds it again)" +
                   (ClearFlagTurnsFloatBack(project, toggle, controller)
                       ? "; its Animator parameter goes back to " + KindTypeName(GetKind(project, toggle)) + "."
                       : ".");
        }

        private static bool SameDbtPlan(DbtSyncPlan a, DbtSyncPlan b)
        {
            return a.toDbt.Select(i => i.toggle).SequenceEqual(b.toDbt.Select(i => i.toggle)) &&
                   a.toLayer.Select(i => i.toggle).SequenceEqual(b.toLayer.Select(i => i.toggle)) &&
                   a.clearFlag.Select(i => i.toggle).SequenceEqual(b.clearFlag.Select(i => i.toggle)) &&
                   a.structure.SequenceEqual(b.structure);
        }

        // Runs a plan from BuildDbtSyncPlan in one Undo group, after a backup of the FX controller in the Trash folder.
        // The plan is checked again first; if the data changed since, nothing is changed.
        public static bool ApplyDbtSyncPlan(ToggleTweakProjectData project, GameObject avatar, DbtSyncPlan plan, out string message)
        {
            if (plan == null)
            {
                message = "No plan.";
                return false;
            }
            if (plan.HasErrors)
            {
                message = plan.ToText();
                return false;
            }

            DbtSyncPlan fresh = BuildDbtSyncPlan(project, avatar);
            if (fresh.HasErrors)
            {
                message = fresh.ToText();
                return false;
            }
            if (!SameDbtPlan(plan, fresh))
            {
                message = "The project or the FX controller changed after the plan was made. Nothing was changed. Check the plan again.";
                return false;
            }
            if (fresh.IsEmpty)
            {
                message = fresh.ToText();
                return true;
            }

            var errors = new List<string>();
            RemovalContext c = ResolveForRemoval(project, avatar, errors);
            if (c == null)
            {
                message = string.Join("\n", errors.ToArray());
                return false;
            }

            TogglePreview.Stop();
            const string undoName = DbtSyncUndoName;
            int undoGroup = UndoGroup.Begin(undoName);
            string backupPath = null;

            try
            {
                Undo.RegisterCompleteObjectUndo(new UnityEngine.Object[] { project, c.controller }, undoName);

                AssetDatabase.SaveAssets();
                backupPath = BackupController(project, c.controller);

                foreach (DbtSyncItem item in fresh.toLayer)
                    MigrateOneBack(project, item.toggle, c.controller);
                foreach (DbtSyncItem item in fresh.toDbt)
                    MigrateOneToDbt(item.toggle, c.controller);
                foreach (DbtSyncItem item in fresh.clearFlag)
                {
                    // Decided before the flag changes (WantsDbtFresh reads the card as it will be after).
                    bool floatBack = ClearFlagTurnsFloatBack(project, item.toggle, c.controller);
                    item.toggle.inDbt = false;
                    // Its parameter and menu control are still on the avatar (only Apply sets inDbt): it stays "built by
                    // Toggle Tweak" (IsOnAvatar), so Remove deletes them and Apply does not take its parameter for an external
                    // one. GetStatus says MissingFromAvatar (applied, no layer, no DBT entry): Apply all builds it again.
                    item.toggle.applied = true;
                    item.toggle.menuMoved = false;
                    if (floatBack)
                        FloatParameterBackToKind(c.controller, item.toggle.parameterName, GetKind(project, item.toggle));
                }
                RebuildDbtStructure(project, c.controller);

                EditorUtility.SetDirty(c.controller);
                EditorUtility.SetDirty(project);
                AssetDatabase.SaveAssets();

                RecordFinalState(project, c.controller);
                message = "DBT synced: " + fresh.toDbt.Count + " moved in, " + fresh.toLayer.Count + " moved back, " +
                          (fresh.clearFlag.Count > 0 ? ToggleTweakWindow.CountText(fresh.clearFlag.Count, "stale DBT flag", "stale DBT flags") + " cleared, " : "") +
                          ToggleTweakWindow.CountText(fresh.structure.Count, "folder/tree change", "folder/tree changes") + ".\nBackup of the FX controller: " + backupPath +
                          (fresh.skipped.Count > 0 ? "\n\nNot changed:\n  - " + string.Join("\n  - ", fresh.skipped.ToArray()) : "");
                return true;
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                message = "Syncing the DBT failed: " + exception.Message +
                          "\nSome assets may have been partly changed. Use Edit > Undo to revert" +
                          (backupPath != null ? ", or copy the backup back: " + backupPath : "") + ".";
                return false;
            }
            finally
            {
                Undo.CollapseUndoOperations(undoGroup);
            }
        }
    }
}
