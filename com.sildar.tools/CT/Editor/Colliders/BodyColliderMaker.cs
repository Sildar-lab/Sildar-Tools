using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using VRC.Dynamics;
using VRC.SDK3.Dynamics.PhysBone.Components;

namespace Sildar.ComponentTweak.Editor
{
    // "Make body colliders" P2: creates the new colliders and replaces the chosen old ones, as ONE Undo step with one Clean
    // history report (the same try / revert as Cleaner.Apply). Contacts are never touched; add-on PhysBone lists are never edited.
    internal static class BodyColliderMaker
    {
        internal const string UndoName = "Component Tweak: Make Body Colliders";

        internal static Cleaner.Result Apply(GameObject avatar, BodyColliderPlan plan, List<OldBodyCollider> chosen,
            ComponentTweakProjectData data, string summary)
        {
            var result = new Cleaner.Result();
            int group = Sildar.ToggleTweak.Editor.UndoGroup.Begin(UndoName);
            try
            {
                // 1. The new colliders under "CT Colliders", "COL <part>", on their bone.
                var made = new Dictionary<FitPart, VRCPhysBoneColliderBase>();
                List<FitPart> parts = BodyColliderPlanner.PartsToMake(plan, chosen);
                if (parts.Count > 0)
                {
                    Transform colRoot = null;
                    foreach (FitPart fp in parts)
                    {
                        // The floor plane of an earlier run is used again (never two "COL Floor").
                        if (fp.part == BodyPart.Floor && plan.floor != null)
                        {
                            made[fp] = plan.floor;
                            result.lines.Add(plan.floor.name + ": already there, used again");
                            continue;
                        }
                        // The collider is already what Make gives: kept as it is (only the PhysBone lists change below).
                        VRCPhysBoneColliderBase same = BodyColliderPlanner.Existing(plan, chosen, fp);
                        if (same != null)
                        {
                            made[fp] = same;
                            result.lines.Add(same.name + ": already there, kept (lists updated)");
                            continue;
                        }
                        if (colRoot == null)
                            colRoot = Organizer.GetOrCreateChild(avatar.transform, OrganizePlanner.ColliderRootName);
                        GameObject go = Organizer.NewObject(colRoot, BodyColliderPlanner.ColliderName(fp));
                        var col = Undo.AddComponent<VRCPhysBoneCollider>(go);
                        col.rootTransform = fp.bone;
                        col.shapeType = fp.shape;
                        col.insideBounds = false;
                        col.radius = fp.radius;
                        col.height = fp.height;
                        col.position = fp.position;
                        col.rotation = fp.rotation;
                        EditorUtility.SetDirty(col);
                        PrefabUtility.RecordPrefabInstancePropertyModifications(col);
                        made[fp] = col;
                        result.lines.Add(go.name + ": made (" + fp.ShapeText + ", bone " + fp.bone.name + ")");
                    }
                }

                // 2. Every editable PhysBone list: the old collider -> the new one of its part, or out of the list when the
                //    chain's cell for that region is unchecked (chains table).
                var merged = new Dictionary<VRCPhysBoneColliderBase, VRCPhysBoneColliderBase>();
                foreach (OldBodyCollider r in chosen)
                {
                    VRCPhysBoneColliderBase to;
                    if (r.col.component != null && made.TryGetValue(r.fit, out to) && to != r.col.component) // same = kept as it is
                        merged[r.col.component] = to;
                }
                foreach (KeyValuePair<VRCPhysBoneBase, PhysBoneInfo> kv in plan.info)
                {
                    VRCPhysBoneBase pb = kv.Key;
                    if (pb == null || pb.colliders == null)
                        continue;
                    var mine = new Dictionary<VRCPhysBoneColliderBase, VRCPhysBoneColliderBase>();
                    var drop = new HashSet<VRCPhysBoneColliderBase>();
                    foreach (OldBodyCollider r in chosen)
                    {
                        VRCPhysBoneColliderBase c = r.col.component, to;
                        if (c == null || !pb.colliders.Contains(c))
                            continue;
                        if (!BodyColliderPlanner.IsOn(plan, chosen, kv.Value, BodyFit.RegionOf(r.fit.part)))
                            drop.Add(c);
                        else if (merged.TryGetValue(c, out to))
                            mine[c] = to;
                    }
                    if (drop.Count > 0)
                    {
                        Undo.RecordObject(pb, UndoName);
                        pb.colliders.RemoveAll(c => c != null && drop.Contains(c));
                        EditorUtility.SetDirty(pb);
                        PrefabUtility.RecordPrefabInstancePropertyModifications(pb);
                        foreach (VRCPhysBoneColliderBase c in drop)
                            result.lines.Add(kv.Value.DisplayName + ": '" + c.name + "' removed from the list (unchecked in the chains table)");
                    }
                    if (mine.Count > 0)
                        Cleaner.Relink(pb, mine);
                }

                // 3. The other chains that use a new collider (Auto adds, cells checked in the chains table) get it (an empty
                //    slot first).
                foreach (KeyValuePair<FitPart, VRCPhysBoneColliderBase> kv in made)
                {
                    VRCPhysBoneColliderBase to = kv.Value;
                    foreach (PhysBoneInfo p in BodyColliderPlanner.Users(plan, chosen, kv.Key.part))
                    {
                        VRCPhysBoneBase pb = p.component;
                        if (pb == null || (pb.colliders != null && pb.colliders.Contains(to)))
                            continue;
                        Undo.RecordObject(pb, UndoName);
                        if (pb.colliders == null)
                            pb.colliders = new List<VRCPhysBoneColliderBase>();
                        int empty = pb.colliders.IndexOf(null);
                        if (empty >= 0)
                            pb.colliders[empty] = to;
                        else
                            pb.colliders.Add(to);
                        EditorUtility.SetDirty(pb);
                        PrefabUtility.RecordPrefabInstancePropertyModifications(pb);
                        result.lines.Add(p.DisplayName + ": '" + to.name + "' added to the list");
                    }
                }

                // 4. Old colliders no PhysBone lists any more are removed (an add-on user keeps its collider).
                VRCPhysBoneBase[] all = avatar.GetComponentsInChildren<VRCPhysBoneBase>(true);
                foreach (OldBodyCollider r in chosen)
                {
                    VRCPhysBoneColliderBase c = r.col.component;
                    VRCPhysBoneColliderBase kept;
                    if (c == null || (made.TryGetValue(r.fit, out kept) && kept == c)) // kept as it is: nothing replaced, nothing to report
                        continue;
                    string name = r.col.DisplayName;
                    VRCPhysBoneColliderBase to;
                    string into = merged.TryGetValue(c, out to) ? " by '" + to.name + "'" : "";
                    if (Array.Exists(all, pb => pb.colliders != null && pb.colliders.Contains(c)))
                    {
                        result.lines.Add(name + ": replaced" + into + " in the lists; kept for " +
                                         CleanFinder.Count(r.addonUsers, "add-on PhysBone", "add-on PhysBones"));
                        continue;
                    }
                    Cleaner.RemoveComponent(c, avatar);
                    result.lines.Add(name + ": " + (into.Length > 0 ? "replaced" + into + " and removed" : "unused old body collider removed"));
                }

                Cleaner.SaveReport(data, result.lines, summary, UndoName);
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
    }
}
