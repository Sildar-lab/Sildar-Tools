using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using VRC.Dynamics;

namespace Sildar.ComponentTweak.Editor
{
    // Organize Apply and Move back. Each one is a single Undo step (Ctrl+Z restores everything).
    // A component is "moved" by adding the same component on the new object, copying every setting,
    // pointing its Root Transform at the bone, re-linking the PhysBone collider lists, and removing the old one.
    // On a prefab instance the removals are overrides on the avatar; nothing is applied to the source prefab.
    internal static class Organizer
    {
        internal const string ApplyUndoName = "Component Tweak: Organize";
        internal const string MoveBackUndoName = "Component Tweak: Back to bones";

        internal sealed class Result
        {
            public int physBones, colliders, regrouped, removedObjects;
            // Move back: organized items left in place because they are switched off or EditorOnly (audit AV-1).
            public int stayedOff;
            public string error;
        }

        // True when the object (or a parent up to the avatar root) is switched off or tagged EditorOnly: moving its component
        // onto an active bone would turn it on, or put it into the upload (audit AV-1, AV-2).
        internal static bool OffOrEditorOnly(Transform t, GameObject avatar)
        {
            Transform stop = avatar != null ? avatar.transform : null;
            for (Transform x = t; x != null && x != stop; x = x.parent)
                if (!x.gameObject.activeSelf || x.CompareTag("EditorOnly"))
                    return true;
            return false;
        }

        // True when the organized component has no bone to go back to (Root Transform empty or its own object): Move back
        // leaves it where it is (audit AV-4: the dialog counted it as moved).
        internal static bool NoBoneToGoBack(Component c)
        {
            Transform bone = c is VRCPhysBoneBase pb ? pb.rootTransform : c is VRCPhysBoneColliderBase col ? col.rootTransform : null;
            return bone == null || bone == c.transform;
        }

        // The first existing CT folder that new components would go into but is switched off or EditorOnly, or null (audit AV-2).
        internal static string OffContainer(GameObject avatar, OrganizePlan plan)
        {
            Transform colRoot = FindChild(avatar.transform, OrganizePlanner.ColliderRootName);
            Transform pbRoot = FindChild(avatar.transform, OrganizePlanner.PhysBoneRootName);
            bool colliders = false;
            foreach (OrganizeEntry e in plan.colliders)
                if (e.state == MoveState.Ready && e.col.component != null)
                    colliders = true;
            if (colliders && colRoot != null && OffOrEditorOnly(colRoot, avatar))
                return colRoot.name;
            foreach (OrganizeEntry e in plan.physBones)
            {
                if (e.pb.component == null || !(e.state == MoveState.Ready || (e.state == MoveState.Organized && e.regroup)))
                    continue;
                if (pbRoot != null && OffOrEditorOnly(pbRoot, avatar))
                    return pbRoot.name;
                Transform folder = pbRoot != null ? FindChild(pbRoot, e.group) : null;
                if (folder != null && OffOrEditorOnly(folder, avatar))
                    return pbRoot.name + "/" + folder.name;
            }
            return null;
        }

        // ------------------------------------------------------------------ Apply

        // data (optional): its body-part picks of moved colliders follow them (keyed by object path; audit CT-AVATAR-3).
        internal static Result Apply(GameObject avatar, OrganizePlan plan, ComponentTweakProjectData data = null)
        {
            var result = new Result();
            // New components must not land in a CT folder that is off or EditorOnly: they would stop running or leave the upload.
            string off = OffContainer(avatar, plan);
            if (off != null)
            {
                result.error = "'" + off + "' is switched off or EditorOnly. Turn it on (or rename it) first; nothing was moved.";
                return result;
            }
            int group = Sildar.ToggleTweak.Editor.UndoGroup.Begin(ApplyUndoName);
            try
            {
                var oldToNew = new Dictionary<VRCPhysBoneColliderBase, VRCPhysBoneColliderBase>();
                var movedPaths = new Dictionary<string, List<string>>(); // collider object path before -> every path after
                var toRemove = new List<Component>();

                // Colliders first, so the PhysBone lists can be re-linked to the new ones.
                Transform colRoot = null;
                foreach (OrganizeEntry e in plan.colliders)
                {
                    if (e.state != MoveState.Ready || e.col.component == null)
                        continue;
                    if (colRoot == null)
                        colRoot = GetOrCreateChild(avatar.transform, OrganizePlanner.ColliderRootName);
                    var old = e.col.component;
                    var moved = (VRCPhysBoneColliderBase)CopyTo(old, NewObject(colRoot, e.targetName));
                    if (moved.rootTransform == null)
                        moved.rootTransform = old.transform;
                    oldToNew[old] = moved;
                    AddMovedPath(movedPaths, AvatarScanner.PathOf(old.transform, avatar), AvatarScanner.PathOf(moved.transform, avatar));
                    toRemove.Add(old);
                    result.colliders++;
                }

                Transform pbRoot = null;
                foreach (OrganizeEntry e in plan.physBones)
                {
                    if (e.pb.component == null)
                        continue;
                    if (e.state == MoveState.Organized && e.regroup)
                    {
                        if (pbRoot == null)
                            pbRoot = GetOrCreateChild(avatar.transform, OrganizePlanner.PhysBoneRootName);
                        Undo.SetTransformParent(e.pb.component.transform, GetOrCreateChild(pbRoot, e.group), "Component Tweak: Change Group");
                        result.regrouped++;
                        continue;
                    }
                    if (e.state != MoveState.Ready)
                        continue;
                    if (pbRoot == null)
                        pbRoot = GetOrCreateChild(avatar.transform, OrganizePlanner.PhysBoneRootName);
                    var old = e.pb.component;
                    var moved = (VRCPhysBoneBase)CopyTo(old, NewObject(GetOrCreateChild(pbRoot, e.group), e.targetName));
                    if (moved.rootTransform == null)
                        moved.rootTransform = old.transform;
                    toRemove.Add(old);
                    result.physBones++;
                }

                RelinkColliders(avatar, oldToNew);
                MovePicks(data, movedPaths, toRemove, avatar);

                foreach (Component c in toRemove)
                    Undo.DestroyObjectImmediate(c);

                Undo.CollapseUndoOperations(group);
            }
            catch (Exception ex)
            {
                // Nothing half done: undo what this group did so far.
                Undo.CollapseUndoOperations(group);
                Undo.RevertAllDownToGroup(group);
                result.error = ex.Message;
            }
            return result;
        }

        // The body-part picks of moved colliders follow them: their key is the object path (BodyZones.KeyOf). Same Undo group.
        private static void AddMovedPath(Dictionary<string, List<string>> movedPaths, string from, string to)
        {
            List<string> list;
            if (!movedPaths.TryGetValue(from, out list))
                movedPaths[from] = list = new List<string>();
            if (!list.Contains(to))
                list.Add(to);
        }

        // Body-part picks follow their colliders (keyed by object path). Two colliders on one object both keep the pick (each
        // new object gets it); two that come back onto one bone leave one pick (audit AV-3).
        private static void MovePicks(ComponentTweakProjectData data, Dictionary<string, List<string>> movedPaths,
            List<Component> toRemove, GameObject avatar)
        {
            if (data == null || data.zonePicks == null || movedPaths.Count == 0)
                return;
            // A collider that stays on the old object (off, EditorOnly, kept) keeps the pick there too.
            var moving = new HashSet<Component>(toRemove);
            foreach (Component c in toRemove)
                if (c is VRCPhysBoneColliderBase && Array.Exists(c.GetComponents<VRCPhysBoneColliderBase>(), o => !moving.Contains(o)))
                {
                    string path = AvatarScanner.PathOf(c.transform, avatar);
                    AddMovedPath(movedPaths, path, path);
                }
            var result = new List<ZonePick>();
            var seen = new HashSet<string>();
            bool changed = false;
            foreach (ZonePick z in data.zonePicks)
            {
                List<string> to;
                if (z == null || z.key == null || !z.key.StartsWith("col:", StringComparison.Ordinal) ||
                    !movedPaths.TryGetValue(z.key.Substring(4), out to))
                {
                    if (z != null && seen.Add(z.key ?? ""))
                        result.Add(z);
                    else
                        changed = true;
                    continue;
                }
                changed = true;
                foreach (string path in to)
                    if (seen.Add("col:" + path))
                        result.Add(new ZonePick { key = "col:" + path, part = z.part });
            }
            if (!changed)
                return;
            Undo.RecordObject(data, "Component Tweak: Organize");
            data.zonePicks.Clear();
            data.zonePicks.AddRange(result);
            EditorUtility.SetDirty(data);
        }

        // -------------------------------------------------------------- Move back

        // keep: organized components that must stay where they are (OrganizeEntry.moveBlocker: something uses their object).
        internal static Result MoveBack(GameObject avatar, ICollection<Component> keep = null, ComponentTweakProjectData data = null)
        {
            var result = new Result();
            Transform pbRoot = FindChild(avatar.transform, OrganizePlanner.PhysBoneRootName);
            Transform colRoot = FindChild(avatar.transform, OrganizePlanner.ColliderRootName);
            if (pbRoot == null && colRoot == null)
                return result;

            int group = Sildar.ToggleTweak.Editor.UndoGroup.Begin(MoveBackUndoName);
            try
            {
                var oldToNew = new Dictionary<VRCPhysBoneColliderBase, VRCPhysBoneColliderBase>();
                var movedPaths = new Dictionary<string, List<string>>(); // collider object path before -> every path after
                var toRemove = new List<Component>();
                var usedRemoved = new HashSet<Component>();

                if (colRoot != null)
                {
                    foreach (VRCPhysBoneColliderBase c in colRoot.GetComponentsInChildren<VRCPhysBoneColliderBase>(true))
                    {
                        Transform bone = c.rootTransform;
                        if (bone == null || bone == c.transform)
                            continue; // No bone to go back to: it stays.
                        if (keep != null && keep.Contains(c))
                            continue; // Something uses its object: moving it would break that.
                        if (OffOrEditorOnly(c.transform, avatar))
                        {
                            result.stayedOff++;
                            continue; // Switched off or EditorOnly: on its bone it would run (and upload).
                        }
                        var back = (VRCPhysBoneColliderBase)CopyBack(c, bone.gameObject, usedRemoved);
                        back.rootTransform = null; // The component sits on its bone again.
                        PrefabUtility.RecordPrefabInstancePropertyModifications(back);
                        oldToNew[c] = back;
                        AddMovedPath(movedPaths, AvatarScanner.PathOf(c.transform, avatar), AvatarScanner.PathOf(back.transform, avatar));
                        toRemove.Add(c);
                        result.colliders++;
                    }
                }

                if (pbRoot != null)
                {
                    foreach (VRCPhysBoneBase pb in pbRoot.GetComponentsInChildren<VRCPhysBoneBase>(true))
                    {
                        Transform bone = pb.rootTransform;
                        if (bone == null || bone == pb.transform)
                            continue;
                        if (keep != null && keep.Contains(pb))
                            continue;
                        if (OffOrEditorOnly(pb.transform, avatar))
                        {
                            result.stayedOff++;
                            continue;
                        }
                        var back = (VRCPhysBoneBase)CopyBack(pb, bone.gameObject, usedRemoved);
                        back.rootTransform = null;
                        PrefabUtility.RecordPrefabInstancePropertyModifications(back);
                        toRemove.Add(pb);
                        result.physBones++;
                    }
                }

                RelinkColliders(avatar, oldToNew);
                MovePicks(data, movedPaths, toRemove, avatar);

                // Remove the moved components, then every container object left with nothing on it.
                foreach (Component c in toRemove)
                    Undo.DestroyObjectImmediate(c);
                if (colRoot != null)
                    result.removedObjects += RemoveEmpty(colRoot);
                if (pbRoot != null)
                    result.removedObjects += RemoveEmpty(pbRoot);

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

        // ---------------------------------------------------------------- helpers

        // Adds a component of the same type on target and copies every setting of source onto it.
        private static Component CopyTo(Component source, GameObject target)
        {
            Component copy = Undo.AddComponent(target, source.GetType());
            Undo.RecordObject(copy, "Component Tweak: Copy Settings");
            EditorUtility.CopySerialized(source, copy);
            return copy;
        }

        // Move back onto a prefab-instance bone: if the prefab's own component was removed there by Organize,
        // bring that one back (fewer overrides) and copy the current settings onto it. Otherwise add a new one.
        private static Component CopyBack(Component source, GameObject bone, HashSet<Component> usedRemoved)
        {
            Component restored = RestoreRemoved(source.GetType(), bone, usedRemoved);
            if (restored == null)
                return CopyTo(source, bone);
            Undo.RecordObject(restored, "Component Tweak: Copy Settings");
            EditorUtility.CopySerialized(source, restored);
            return restored;
        }

        private static Component RestoreRemoved(Type type, GameObject bone, HashSet<Component> usedRemoved)
        {
            if (!PrefabUtility.IsPartOfPrefabInstance(bone))
                return null;
            GameObject root = PrefabUtility.GetOutermostPrefabInstanceRoot(bone);
            if (root == null)
                return null;
            foreach (var removed in PrefabUtility.GetRemovedComponents(root))
            {
                if (removed.containingInstanceGameObject != bone || removed.assetComponent == null
                    || removed.assetComponent.GetType() != type || usedRemoved.Contains(removed.assetComponent))
                    continue;
                usedRemoved.Add(removed.assetComponent);
                removed.Revert(InteractionMode.UserAction);
                foreach (Component c in bone.GetComponents(type))
                    if (PrefabUtility.GetCorrespondingObjectFromSource(c) == removed.assetComponent)
                        return c;
                return null;
            }
            return null;
        }

        // Every PhysBone of the avatar: list entries that point at a moved collider point at its new copy.
        private static void RelinkColliders(GameObject avatar, Dictionary<VRCPhysBoneColliderBase, VRCPhysBoneColliderBase> oldToNew)
        {
            if (oldToNew.Count == 0)
                return;
            foreach (VRCPhysBoneBase pb in avatar.GetComponentsInChildren<VRCPhysBoneBase>(true))
            {
                if (pb.colliders == null)
                    continue;
                bool changed = false;
                for (int i = 0; i < pb.colliders.Count; i++)
                {
                    VRCPhysBoneColliderBase c = pb.colliders[i];
                    VRCPhysBoneColliderBase replacement;
                    if (c != null && oldToNew.TryGetValue(c, out replacement))
                    {
                        if (!changed)
                            Undo.RecordObject(pb, "Component Tweak: Re-link Colliders");
                        pb.colliders[i] = replacement;
                        changed = true;
                    }
                }
                if (changed)
                {
                    EditorUtility.SetDirty(pb);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(pb);
                }
            }
        }

        private static Transform FindChild(Transform parent, string name)
        {
            for (int i = 0; i < parent.childCount; i++)
                if (parent.GetChild(i).name == name)
                    return parent.GetChild(i);
            return null;
        }

        internal static Transform GetOrCreateChild(Transform parent, string name)
        {
            Transform found = FindChild(parent, name);
            return found != null ? found : NewObject(parent, name).transform;
        }

        // An empty object at the parent's position (local position, rotation and scale reset).
        internal static GameObject NewObject(Transform parent, string name)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            Undo.RegisterCreatedObjectUndo(go, "Component Tweak: Create Object");
            return go;
        }

        // Removes the children (and the object itself) that hold nothing but a Transform. Returns how many were removed.
        private static int RemoveEmpty(Transform t)
        {
            int removed = 0;
            for (int i = t.childCount - 1; i >= 0; i--)
                removed += RemoveEmpty(t.GetChild(i));
            if (t.childCount == 0 && t.GetComponents<Component>().Length == 1)
            {
                Undo.DestroyObjectImmediate(t.gameObject);
                removed++;
            }
            return removed;
        }
    }
}
