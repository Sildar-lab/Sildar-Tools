using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using VRC.Dynamics;

namespace Sildar.ComponentTweak.Editor
{
    // Applies the ticked Clean findings as ONE Undo step ("Component Tweak: Clean"), with the report saved in the data asset.
    // On a prefab instance the removals are overrides on the avatar; nothing is applied to the source prefab.
    internal static class Cleaner
    {
        internal const string UndoName = "Component Tweak: Clean";
        private const int ReportsKept = 20;

        internal sealed class Result
        {
            public readonly List<string> lines = new List<string>();
            public string error;
        }

        internal static Result Apply(GameObject avatar, List<CleanFinding> ticked, ComponentTweakProjectData data, string summaryHint)
        {
            var result = new Result();
            int group = Sildar.ToggleTweak.Editor.UndoGroup.Begin(UndoName);
            try
            {
                // 1. List edits (they never remove a component).
                foreach (CleanFinding f in ticked)
                {
                    if (f.rule == CleanRule.EmptySlot && f.pb != null && f.pb.colliders != null)
                    {
                        Record(f.pb);
                        int n = f.pb.colliders.RemoveAll(c => c == null);
                        // A collider listed twice: the first entry stays.
                        var seen = new HashSet<VRC.Dynamics.VRCPhysBoneColliderBase>();
                        int repeated = f.pb.colliders.RemoveAll(c => !seen.Add(c));
                        Done(f.pb, result, f.name + ": removed " + (n > 0 ? CleanFinder.Count(n, "empty collider slot", "empty collider slots") : "") +
                                           (n > 0 && repeated > 0 ? " and " : "") +
                                           (repeated > 0 ? CleanFinder.Count(repeated, "repeated entry", "repeated entries") : ""));
                    }
                    else if (f.rule == CleanRule.BrokenReference && f.pb != null)
                    {
                        Record(f.pb);
                        Transform a = avatar.transform;
                        if (f.pb.rootTransform != null && !f.pb.rootTransform.IsChildOf(a))
                            f.pb.rootTransform = null;
                        if (f.pb.colliders != null)
                            f.pb.colliders.RemoveAll(c => c != null && !c.transform.IsChildOf(a));
                        if (f.pb.ignoreTransforms != null)
                            f.pb.ignoreTransforms.RemoveAll(t => t == null || !t.IsChildOf(a));
                        Done(f.pb, result, f.name + ": " + f.action);
                    }
                    else if (f.rule == CleanRule.BrokenReference && f.collider != null)
                    {
                        Record(f.collider);
                        f.collider.rootTransform = null;
                        Done(f.collider, result, f.name + ": " + f.action);
                    }
                    else if ((f.rule == CleanRule.UnreachableCollider || f.rule == CleanRule.RedundantCollider) && f.pb != null && f.pb.colliders != null && f.collider != null)
                    {
                        Record(f.pb);
                        VRCPhysBoneColliderBase target = f.collider;
                        f.pb.colliders.RemoveAll(c => c == target);
                        Done(f.pb, result, f.name + ": removed from the list (" +
                            (f.rule == CleanRule.UnreachableCollider ? "unreachable" : "redundant") + ")");
                    }
                    else if (f.ignore != null && !f.removePb && f.pb != null)
                    {
                        // Overlapping / End bones / Tiny tips: new Ignore Transforms entries (and the Endpoint Position).
                        Record(f.pb);
                        if (f.pb.ignoreTransforms == null)
                            f.pb.ignoreTransforms = new List<Transform>();
                        foreach (Transform t in f.ignore)
                            if (t != null && !f.pb.ignoreTransforms.Contains(t))
                                f.pb.ignoreTransforms.Add(t);
                        if (f.rule == CleanRule.EndBones)
                            f.pb.endpointPosition = f.endpoint;
                        Done(f.pb, result, f.name + ": " + f.action + (f.detail != null ? " (" + f.detail + ")" : ""));
                    }
                    else if (f.rule == CleanRule.ParameterUnread && f.pb != null)
                    {
                        Record(f.pb);
                        string old = f.pb.parameter;
                        f.pb.parameter = "";
                        Done(f.pb, result, f.name + ": Parameter '" + old + "' cleared");
                    }
                    else if (f.rule == CleanRule.IsAnimated && f.pb != null)
                    {
                        Record(f.pb);
                        f.pb.isAnimated = false;
                        Done(f.pb, result, f.name + ": Is Animated turned off");
                    }
                }

                // 2. Duplicates: every list points at the collider that stays (no double entries), then the copy goes.
                var merged = new Dictionary<VRCPhysBoneColliderBase, VRCPhysBoneColliderBase>();
                foreach (CleanFinding f in ticked)
                    if (f.rule == CleanRule.DuplicateCollider && f.collider != null && f.keep != null)
                        merged[f.collider] = f.keep;
                if (merged.Count > 0)
                    foreach (VRCPhysBoneBase pb in avatar.GetComponentsInChildren<VRCPhysBoneBase>(true))
                        Relink(pb, merged);

                // 3. Removals, each with its Component Tweak container object when that is left empty.
                var left = new LeftBehind();
                foreach (CleanFinding f in ticked)
                {
                    if (f.rule == CleanRule.DuplicateCollider && f.collider != null)
                    {
                        string keepName = f.keep != null ? f.keep.name : "?";
                        Remove(f.collider, avatar, left);
                        result.lines.Add(f.name + ": duplicate removed, merged into '" + keepName + "'");
                    }
                    else if (f.rule == CleanRule.UnusedCollider && f.collider != null)
                    {
                        Remove(f.collider, avatar, left);
                        result.lines.Add(f.name + ": unused collider removed");
                    }
                    else if ((f.rule == CleanRule.EmptyPhysBone || f.rule == CleanRule.DeadPhysBone || f.rule == CleanRule.NoMesh || f.removePb) && f.pb != null)
                    {
                        Remove(f.pb, avatar, left);
                        result.lines.Add(f.name + (f.rule == CleanRule.EmptyPhysBone ? ": empty PhysBone removed"
                            : f.rule == CleanRule.NoMesh ? ": PhysBone with no mesh removed"
                            : f.removePb ? ": PhysBone on the same bones removed" : ": dead PhysBone removed"));
                    }
                }

                // 3b. The colliders only a removed no-mesh PhysBone used, when no PhysBone left on the avatar lists them.
                var listed = new HashSet<VRCPhysBoneColliderBase>();
                bool anyAlso = false;
                foreach (CleanFinding f in ticked)
                    if (f.rule == CleanRule.NoMesh && f.alsoColliders != null && f.alsoColliders.Count > 0)
                        anyAlso = true;
                if (anyAlso)
                {
                    foreach (VRCPhysBoneBase pb in avatar.GetComponentsInChildren<VRCPhysBoneBase>(true))
                        if (pb != null && pb.colliders != null)
                            foreach (VRCPhysBoneColliderBase c in pb.colliders)
                                if (c != null)
                                    listed.Add(c);
                    foreach (CleanFinding f in ticked)
                    {
                        if (f.rule != CleanRule.NoMesh || f.alsoColliders == null)
                            continue;
                        foreach (VRCPhysBoneColliderBase c in f.alsoColliders)
                        {
                            if (c == null || listed.Contains(c))
                                continue;
                            string colName = c.rootTransform != null ? c.rootTransform.name : c.name;
                            Remove(c, avatar, left);
                            result.lines.Add(colName + ": collider removed (only a no-mesh PhysBone used it)");
                        }
                    }
                }

                // 4. Empty folders (checked again: an earlier step may have changed them).
                foreach (CleanFinding f in ticked)
                {
                    if (f.rule != CleanRule.EmptyFolder || f.folder == null || !CleanFinder.IsEmptyTree(f.folder.transform))
                        continue;
                    string name = f.folder.name;
                    Undo.DestroyObjectImmediate(f.folder);
                    result.lines.Add(name + ": empty folder removed");
                }

                // 5. What the removals left empty: CT folders, and the creator's own objects when nothing uses them.
                RemoveLeftBehind(avatar, left, result);

                SaveReport(data, result.lines, summaryHint);
                Undo.CollapseUndoOperations(group);
            }
            catch (Exception ex)
            {
                Undo.CollapseUndoOperations(group);
                Undo.RevertAllDownToGroup(group);
                result.error = ex.Message;
            }
            return result;
        }

        private static void Record(UnityEngine.Object target)
        {
            Undo.RecordObject(target, "Component Tweak: Clean");
        }

        private static void Done(Component c, Result result, string line)
        {
            EditorUtility.SetDirty(c);
            PrefabUtility.RecordPrefabInstancePropertyModifications(c);
            result.lines.Add(line);
        }

        // Also used by Make body colliders (old body colliders -> the new ones).
        internal static void Relink(VRCPhysBoneBase pb,Dictionary<VRCPhysBoneColliderBase, VRCPhysBoneColliderBase> merged)
        {
            if (pb.colliders == null)
                return;
            bool changed = false;
            for (int i = pb.colliders.Count - 1; i >= 0; i--)
            {
                VRCPhysBoneColliderBase c = pb.colliders[i];
                VRCPhysBoneColliderBase keep;
                if (c == null || !merged.TryGetValue(c, out keep))
                    continue;
                if (!changed)
                    Record(pb);
                changed = true;
                if (pb.colliders.Contains(keep))
                    pb.colliders.RemoveAt(i);
                else
                    pb.colliders[i] = keep;
            }
            if (changed)
            {
                EditorUtility.SetDirty(pb);
                PrefabUtility.RecordPrefabInstancePropertyModifications(pb);
            }
        }

        // The objects the removals of one Clean left behind.
        private sealed class LeftBehind
        {
            public readonly List<Transform> folders = new List<Transform>();      // parents of removed CT container objects
            public readonly List<GameObject> objects = new List<GameObject>();    // the creator's own objects (not in a CT container)
        }

        private static void Remove(Component c, GameObject avatar, LeftBehind left)
        {
            Transform t = c.transform;
            if (OrganizePlanner.IsOrganized(t, avatar.transform))
            {
                if (t.parent != null && t.parent != avatar.transform && !left.folders.Contains(t.parent))
                    left.folders.Add(t.parent);
            }
            else if (t != avatar.transform && !left.objects.Contains(c.gameObject))
                left.objects.Add(c.gameObject);
            RemoveComponent(c, avatar);
        }

        // An object with no children and only its Transform.
        internal static bool IsBare(Transform t)
        {
            return t != null && t.childCount == 0 && t.GetComponents<Component>().Length == 1;
        }

        // A CT folder a removal emptied goes, then its parent folders up to and with the CT container, while empty.
        // A creator's object left bare goes when SafetyChecks.EmptyObjectBlocker finds nothing that uses it; then its
        // parents the same way (a creator's "PhysBones" folder), never the avatar root. All inside the caller's Undo group.
        private static void RemoveLeftBehind(GameObject avatar, LeftBehind left, Result result)
        {
            Transform root = avatar.transform;
            foreach (Transform folder in left.folders)
                for (Transform p = folder; p != null && p != root && OrganizePlanner.IsOrganized(p, root) && CleanFinder.IsEmptyTree(p); )
                {
                    Transform up = p.parent;
                    string name = p.name;
                    Undo.DestroyObjectImmediate(p.gameObject);
                    result.lines.Add(name + ": empty folder removed");
                    p = up;
                }

            SafetyChecks safety = null;   // read after the removals, so the removed components no longer count as users
            foreach (GameObject go in left.objects)
            {
                if (go == null || !IsBare(go.transform))
                    continue;
                if (safety == null)
                    safety = SafetyChecks.For(avatar);
                string keep = safety.EmptyObjectBlocker(go, root, null);
                if (keep != null)
                {
                    result.lines.Add(go.name + ": empty object kept (" + keep + ")");
                    continue;
                }
                for (Transform p = go.transform; p != null && p != root && IsBare(p) && safety.EmptyObjectBlocker(p.gameObject, root, null) == null; )
                {
                    Transform up = p.parent;
                    string name = p.name;
                    Undo.DestroyObjectImmediate(p.gameObject);
                    result.lines.Add(name + ": empty object removed");
                    p = up;
                }
            }
        }

        // Removes the component; if it sat on a Component Tweak container object that is now empty, that object goes too.
        internal static void RemoveComponent(Component c, GameObject avatar)
        {
            GameObject go = c.gameObject;
            bool organized = OrganizePlanner.IsOrganized(go.transform, avatar.transform);
            Undo.DestroyObjectImmediate(c);
            if (organized && go != null && go.transform.childCount == 0 && go.GetComponents<Component>().Length == 1)
                Undo.DestroyObjectImmediate(go);
        }

        // Newest first, the last ReportsKept entries. Also used by the Collider helper, with its own Undo name (Unity may name
        // the Undo step after this last record).
        internal static void SaveReport(ComponentTweakProjectData data, List<string> lines, string summary, string undoName = UndoName)
        {
            if (data == null)
                return;
            Undo.RecordObject(data, undoName);
            data.cleanReports.Insert(0, new CleanReport
            {
                date = DateTime.Now.ToString("yyyy-MM-dd HH:mm"),
                summary = summary,
                lines = new List<string>(lines)
            });
            while (data.cleanReports.Count > ReportsKept)
                data.cleanReports.RemoveAt(data.cleanReports.Count - 1);
            EditorUtility.SetDirty(data);
        }
    }
}
