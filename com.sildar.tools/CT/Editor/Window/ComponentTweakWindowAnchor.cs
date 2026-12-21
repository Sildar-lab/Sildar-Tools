using System.Collections.Generic;
using Sildar.ToggleTweak.Editor;
using UnityEditor;
using UnityEngine;

namespace Sildar.ComponentTweak.Editor
{
    // Settings tab: "Anchor Override" button in the Skinned Mesh Renderer card header. Sets the Anchor Override of every Mesh Renderer and
    // Skinned Mesh Renderer of the avatar (add-ons too) to the Hips bone, as ONE Undo step.
    public partial class ComponentTweakWindow
    {
        private const string AnchorUndoName = "Component Tweak: Anchor Override";

        // The Hips bone: the humanoid Hips of the avatar's Animator, else a child named "Hips" / "Hip".
        internal static Transform FindHips(GameObject root)
        {
            if (root == null)
                return null;
            var animator = root.GetComponent<Animator>();
            if (animator != null && animator.isHuman)
            {
                Transform hips = animator.GetBoneTransform(HumanBodyBones.Hips);
                if (hips != null)
                    return hips;
            }
            // Not humanoid: the match closest to the avatar root (an outfit armature may have its own Hips deeper down).
            Transform best = null;
            int bestDepth = int.MaxValue;
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (!string.Equals(t.name, "Hips", System.StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(t.name, "Hip", System.StringComparison.OrdinalIgnoreCase))
                    continue;
                int depth = 0;
                for (Transform p = t; p != null && p != root.transform; p = p.parent)
                    depth++;
                if (depth < bestDepth)
                {
                    best = t;
                    bestDepth = depth;
                }
            }
            return best;
        }

        // The Mesh Renderers and Skinned Mesh Renderers whose anchor is not 'anchor' yet (the ones Anchor Override changes).
        internal static List<Renderer> AnchorTargets(GameObject root, Transform anchor)
        {
            var targets = new List<Renderer>();
            foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
                if ((r is MeshRenderer || r is SkinnedMeshRenderer) && r.probeAnchor != anchor)
                    targets.Add(r);
            return targets;
        }

        // The question before Anchor Override (n = renderers that change, never 0).
        internal static string AnchorQuestion(int n, string hipsName)
        {
            return "Set the Anchor Override of " + CleanFinder.Count(n, "renderer", "renderers") + " to " + hipsName + "? Ctrl+Z undoes it.";
        }

        // Every renderer gets the same anchor, as one Undo step. Returns how many were set.
        internal static int SetAnchorOverride(GameObject root, Transform anchor)
        {
            List<Renderer> targets = AnchorTargets(root, anchor);
            if (targets.Count == 0)
                return 0;
            int group = UndoGroup.Begin(AnchorUndoName);
            Undo.RecordObjects(targets.ToArray(), AnchorUndoName);
            foreach (Renderer r in targets)
            {
                r.probeAnchor = anchor;
                EditorUtility.SetDirty(r);
                PrefabUtility.RecordPrefabInstancePropertyModifications(r);
            }
            Undo.CollapseUndoOperations(group);
            return targets.Count;
        }

        private void AnchorOverrideToHips()
        {
            if (avatarRoot == null)
            {
                EditorUtility.DisplayDialog(DialogTitle, "Choose the avatar first (or click Detect avatar).", "OK");
                return;
            }
            Transform hips = FindHips(avatarRoot);
            if (hips == null)
            {
                EditorUtility.DisplayDialog(DialogTitle, "The avatar has no humanoid Hips bone (and no object named Hips).", "OK");
                return;
            }
            // Nothing to change: no question, the log line says so.
            int change = AnchorTargets(avatarRoot, hips).Count;
            if (change > 0 && !EditorUtility.DisplayDialog(DialogTitle, AnchorQuestion(change, hips.name), "Set", "Cancel"))
                return;
            int n = SetAnchorOverride(avatarRoot, hips);
            ActionLog.Add("Anchor Override", n == 0 ? "All renderers already use " + hips.name
                : CleanFinder.Count(n, "renderer", "renderers") + " set to " + hips.name, ActionLevel.Ok);
            RebuildContent();
        }
    }
}
