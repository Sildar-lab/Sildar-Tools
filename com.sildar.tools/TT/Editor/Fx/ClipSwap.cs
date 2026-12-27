using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Sildar.ToggleTweak.Editor
{
    // Swap clips (FX Layers tab): the clips a creator layer uses (states and blend tree children, sub state machines included) and
    // "replace clip A with clip B" on the TT_ FX copy. TT-owned layers (cards, old option layers, the DBT layer) and synced layers are
    // never written: Apply rebuilds the card clips. A blend tree that is not stored inside the TT_ controller file (its own .asset, not copied by
    // AvatarCopies) is skipped with a "copy it first" count, so a creator file is never written. A copy of the controller goes to the
    // Trash folder first, then one Undo group writes the motions. Idea from VRLabs AV3 Manager "Swap animations" (MIT), written our own way.
    internal sealed class FxClipUse
    {
        public AnimationClip clip;
        public int uses;                // states and blend tree children that use it (writable ones only)
        public int lockedUses;          // uses inside a blend tree file that is not part of the controller
    }

    internal sealed class FxSwapPlan
    {
        public int replacements;        // states + blend tree children that will change
        public int skippedExternal;     // uses in a blend tree stored in its own file
        public int skippedTtLayers;
        public int skippedSynced;
    }

    internal sealed class FxSwapResult
    {
        public bool ok;
        public int changed;
        public string backup = "";
        public string error = "";
    }

    internal static class ClipSwap
    {
        // One walk: the controller file path, the blend trees that a left-alone layer (TT card, DBT, preset, rule, synced) also reaches (never written),
        // and the trees already visited (a tree shared by two states is counted once, like Swap writes it once).
        private sealed class Ctx
        {
            public string path;
            public HashSet<BlendTree> locked = new HashSet<BlendTree>();
            public HashSet<BlendTree> seen = new HashSet<BlendTree>();
            public HashSet<int> syncSources = new HashSet<int>();   // layers that a synced layer uses (its states are shared): never written
        }

        private static Ctx MakeCtx(AnimatorController controller, ToggleTweakProjectData project)
        {
            var ctx = new Ctx { path = AssetDatabase.GetAssetPath(controller) };
            AnimatorControllerLayer[] layers = controller.layers;
            for (int i = 0; i < layers.Length; i++)
            {
                if (layers[i].syncedLayerIndex >= 0)
                {
                    ctx.syncSources.Add(layers[i].syncedLayerIndex);
                    if (layers[i].syncedLayerIndex < layers.Length)
                        LockOverrides(layers[i], layers[layers[i].syncedLayerIndex].stateMachine, ctx, new HashSet<AnimatorStateMachine>());
                }
                bool synced;
                if (!WriteDefaultsFix.IsLeftAlone(layers[i], project, out synced))
                    continue;
                // visiting with a throwaway visitor fills "seen"; keep those trees as locked
                var tmp = new Ctx { path = ctx.path };
                WalkMachine(layers[i].stateMachine, (c, w, a) => false, tmp, new HashSet<AnimatorStateMachine>());
                foreach (BlendTree t in tmp.seen)
                    ctx.locked.Add(t);
            }
            return ctx;
        }

        // The clips of one layer (layerIndex >= 0) or of the whole controller (-1), most used first. Left-alone layers are not listed.
        public static List<FxClipUse> ClipsOf(AnimatorController controller, ToggleTweakProjectData project, int layerIndex)
        {
            var uses = new Dictionary<AnimationClip, FxClipUse>();
            if (controller == null)
                return new List<FxClipUse>();
            Ctx ctx = MakeCtx(controller, project);
            Walk(controller, project, layerIndex, (clip, writable, apply) =>
            {
                FxClipUse u;
                if (!uses.TryGetValue(clip, out u))
                {
                    u = new FxClipUse { clip = clip };
                    uses[clip] = u;
                }
                if (writable) u.uses++; else u.lockedUses++;
                return false;
            }, ctx, null);
            return uses.Values.OrderByDescending(u => u.uses + u.lockedUses).ThenBy(u => u.clip.name).ToList();
        }

        // The clips of each Toggle Tweak layer (card, DBT, preset, rule; not synced layers) by layer name: read only, for the Limit shapes
        // "+N cards" tag (those clips are never limited).
        public static List<KeyValuePair<string, List<AnimationClip>>> TtLayerClips(AnimatorController controller, ToggleTweakProjectData project)
        {
            var list = new List<KeyValuePair<string, List<AnimationClip>>>();
            if (controller == null)
                return list;
            foreach (AnimatorControllerLayer layer in controller.layers)
            {
                bool synced;
                if (!WriteDefaultsFix.IsLeftAlone(layer, project, out synced) || synced)
                    continue;
                var clips = new List<AnimationClip>();
                var tmp = new Ctx { path = AssetDatabase.GetAssetPath(controller) };
                WalkMachine(layer.stateMachine, (c, w, a) =>
                {
                    if (!clips.Contains(c)) clips.Add(c);
                    return false;
                }, tmp, new HashSet<AnimatorStateMachine>());
                list.Add(new KeyValuePair<string, List<AnimationClip>>(layer.name, clips));
            }
            return list;
        }

        // Visits every clip use. visitor(clip, writable, _) returns true when it changed the motion (counted by the caller).
        // writable: the state, or the blend tree, belongs to the controller file.
        private delegate bool Visit(AnimationClip clip, bool writable, bool apply);

        private static void Walk(AnimatorController controller, ToggleTweakProjectData project, int layerIndex, Visit visitor,
            Ctx ctx, FxSwapPlan plan)
        {
            AnimatorControllerLayer[] layers = controller.layers;
            for (int i = 0; i < layers.Length; i++)
            {
                if (layerIndex >= 0 && i != layerIndex)
                    continue;
                bool synced;
                if (WriteDefaultsFix.IsLeftAlone(layers[i], project, out synced))
                {
                    if (plan != null)
                    {
                        if (synced) plan.skippedSynced++; else plan.skippedTtLayers++;
                    }
                    continue;
                }
                if (ctx.syncSources.Contains(i))
                {
                    if (plan != null) plan.skippedSynced++;
                    continue;
                }
                WalkMachine(layers[i].stateMachine, visitor, ctx, new HashSet<AnimatorStateMachine>());
            }
        }

        private static void WalkMachine(AnimatorStateMachine machine, Visit visitor, Ctx ctx, HashSet<AnimatorStateMachine> seen)
        {
            if (machine == null || !seen.Add(machine))
                return;
            foreach (ChildAnimatorState cs in machine.states)
            {
                AnimatorState s = cs.state;
                if (s == null || s.motion == null)
                    continue;
                WalkMotion(s.motion, visitor, ctx);
            }
            foreach (ChildAnimatorStateMachine sub in machine.stateMachines)
                WalkMachine(sub.stateMachine, visitor, ctx, seen);
        }

        // A synced layer keeps its own motion for a state of its source layer (override): the blend trees there, nested ones included, are never written
        // when the synced layer is left alone, even if a creator layer uses the same tree.
        private static void LockOverrides(AnimatorControllerLayer synced, AnimatorStateMachine source, Ctx ctx, HashSet<AnimatorStateMachine> seen)
        {
            if (source == null || !seen.Add(source))
                return;
            foreach (ChildAnimatorState cs in source.states)
            {
                if (cs.state == null)
                    continue;
                var tmp = new Ctx { path = ctx.path };
                WalkMotion(synced.GetOverrideMotion(cs.state), (c, w, x) => false, tmp);
                foreach (BlendTree t in tmp.seen)
                    ctx.locked.Add(t);
            }
            foreach (ChildAnimatorStateMachine sub in source.stateMachines)
                LockOverrides(synced, sub.stateMachine, ctx, seen);
        }

        private static bool InController(UnityEngine.Object asset, string controllerPath)
        {
            return asset != null && !string.IsNullOrEmpty(controllerPath) && AssetDatabase.GetAssetPath(asset) == controllerPath;
        }

        // A state's motion: a clip is visited with the state as owner, a blend tree with its children.
        private static void WalkMotion(Motion motion, Visit visitor, Ctx ctx)
        {
            var clip = motion as AnimationClip;
            if (clip != null)
            {
                visitor(clip, true, false);
                return;
            }
            var tree = motion as BlendTree;
            if (tree != null)
                WalkTree(tree, visitor, ctx);
        }

        private static void WalkTree(BlendTree tree, Visit visitor, Ctx ctx)
        {
            if (tree == null || !ctx.seen.Add(tree))
                return;
            bool writable = InController(tree, ctx.path) && !ctx.locked.Contains(tree);
            foreach (ChildMotion child in tree.children)
            {
                var clip = child.motion as AnimationClip;
                if (clip != null)
                    visitor(clip, writable, false);
                else if (child.motion is BlendTree)
                    WalkTree((BlendTree)child.motion, visitor, ctx);
            }
        }

        // What Swap would do for the pairs (old clip -> new clip). layerIndex < 0 = every creator layer.
        public static FxSwapPlan Plan(AnimatorController controller, ToggleTweakProjectData project, IDictionary<AnimationClip, AnimationClip> map, int layerIndex = -1)
        {
            var plan = new FxSwapPlan();
            if (controller == null || map == null)
                return plan;
            Ctx ctx = MakeCtx(controller, project);
            Walk(controller, project, layerIndex, (clip, writable, apply) =>
            {
                AnimationClip target;
                if (map.TryGetValue(clip, out target) && target != null && target != clip)
                {
                    if (writable) plan.replacements++; else plan.skippedExternal++;
                }
                return false;
            }, ctx, plan);
            return plan;
        }

        // The words of the confirm dialog.
        internal static string ConfirmText(FxSwapPlan plan, IDictionary<AnimationClip, AnimationClip> map)
        {
            var lines = new List<string>();
            foreach (KeyValuePair<AnimationClip, AnimationClip> p in map)
                if (p.Key != null && p.Value != null && p.Key != p.Value)
                    lines.Add(p.Key.name + "  ->  " + p.Value.name);
            string text = "Replace " + lines.Count + (lines.Count == 1 ? " clip" : " clips") + " (" + plan.replacements +
                (plan.replacements == 1 ? " use" : " uses") + ") in the TT_ FX copy?\n\n" + string.Join("\n", lines.Take(12).ToArray());
            if (lines.Count > 12)
                text += "\n... " + (lines.Count - 12) + " more";
            if (plan.skippedExternal > 0)
                text += "\n\n" + CountText.Of(plan.skippedExternal, "use is", "uses are") + " in a blend tree that is saved as its own file or shared with a Toggle Tweak layer: it is left as it is (copy it first).";
            text += "\n\nToggle Tweak layers keep their clips: Apply rebuilds them. A copy of the controller goes to the Trash folder first. Ctrl+Z also undoes it.";
            return text;
        }

        // Replaces clips. Refuses a controller that is not a TT_ copy. backupRoot: folder for the controller copy (null = Trash folder).
        public static FxSwapResult Swap(AnimatorController controller, ToggleTweakProjectData project, IDictionary<AnimationClip, AnimationClip> map,
            int layerIndex = -1, string backupRoot = null)
        {
            var result = new FxSwapResult();
            if (controller == null)
            {
                result.error = "No FX controller.";
                return result;
            }
            string path = AssetDatabase.GetAssetPath(controller);
            if (string.IsNullOrEmpty(path) || !AvatarCopies.IsTtCopy(controller))
            {
                result.error = "Only a TT_ copy is changed. Make the TT_ copies first (Settings).";
                return result;
            }
            if (map == null || !map.Any(p => p.Key != null && p.Value != null && p.Key != p.Value))
            {
                result.error = "Pick a new clip first.";
                return result;
            }
            FxSwapPlan plan = Plan(controller, project, map, layerIndex);
            if (plan.replacements == 0)
            {
                result.ok = true;
                return result;
            }
            AssetDatabase.SaveAssets();
            string root = backupRoot ?? ToggleAssetManager.TrashFolder(project);
            string folder = ToggleAssetManager.EnsureFolder(root + "/" + DateTime.Now.ToString("yyyy-MM-dd_HHmmss") + "_before_swap_clips");
            string target = AssetDatabase.GenerateUniqueAssetPath(folder + "/" + System.IO.Path.GetFileName(path));
            if (!AssetDatabase.CopyAsset(path, target))
            {
                result.error = "Could not save a copy of the FX controller in the Trash folder. Nothing was changed.";
                return result;
            }
            result.backup = target;
            Ctx ctx = MakeCtx(controller, project);
            int group = UndoGroup.Begin("Swap clips");
            try
            {
                AnimatorControllerLayer[] layers = controller.layers;
                for (int i = 0; i < layers.Length; i++)
                {
                    if (layerIndex >= 0 && i != layerIndex)
                        continue;
                    bool synced;
                    if (WriteDefaultsFix.IsLeftAlone(layers[i], project, out synced) || ctx.syncSources.Contains(i))
                        continue;
                    result.changed += SwapMachine(layers[i].stateMachine, map, ctx, new HashSet<AnimatorStateMachine>());
                }
                EditorUtility.SetDirty(controller);
                Undo.CollapseUndoOperations(group);
                AssetDatabase.SaveAssets();
                FxLayerCache.Invalidate();
                result.ok = true;
            }
            catch (Exception e)
            {
                result.error = UndoGroup.Failed("Swap clips", e);
            }
            return result;
        }

        private static AnimationClip Lookup(IDictionary<AnimationClip, AnimationClip> map, Motion m)
        {
            var clip = m as AnimationClip;
            AnimationClip target;
            if (clip != null && map.TryGetValue(clip, out target) && target != null && target != clip)
                return target;
            return null;
        }

        private static int SwapMachine(AnimatorStateMachine machine, IDictionary<AnimationClip, AnimationClip> map, Ctx ctx,
            HashSet<AnimatorStateMachine> seen)
        {
            if (machine == null || !seen.Add(machine))
                return 0;
            int changed = 0;
            foreach (ChildAnimatorState cs in machine.states)
            {
                AnimatorState s = cs.state;
                if (s == null || s.motion == null)
                    continue;
                AnimationClip direct = Lookup(map, s.motion);
                if (direct != null)
                {
                    Undo.RecordObject(s, "Swap clips");
                    s.motion = direct;
                    EditorUtility.SetDirty(s);
                    changed++;
                }
                else if (s.motion is BlendTree)
                    changed += SwapTree((BlendTree)s.motion, map, ctx);
            }
            foreach (ChildAnimatorStateMachine sub in machine.stateMachines)
                changed += SwapMachine(sub.stateMachine, map, ctx, seen);
            return changed;
        }

        private static int SwapTree(BlendTree tree, IDictionary<AnimationClip, AnimationClip> map, Ctx ctx)
        {
            if (tree == null || !ctx.seen.Add(tree))
                return 0;
            int changed = 0;
            bool writable = InController(tree, ctx.path) && !ctx.locked.Contains(tree);
            ChildMotion[] children = tree.children;
            bool any = false;
            for (int i = 0; i < children.Length; i++)
            {
                AnimationClip target = Lookup(map, children[i].motion);
                if (target != null)
                {
                    if (writable)
                    {
                        children[i].motion = target;
                        any = true;
                        changed++;
                    }
                }
                else if (children[i].motion is BlendTree)
                    changed += SwapTree((BlendTree)children[i].motion, map, ctx);
            }
            if (any)
            {
                Undo.RecordObject(tree, "Swap clips");
                tree.children = children;
                EditorUtility.SetDirty(tree);
            }
            return changed;
        }

        // One line for the message under the layer picker row.
        internal static string ResultText(FxSwapResult result)
        {
            if (!result.ok)
                return result.error;
            if (result.changed == 0)
                return "Nothing to change: no writable layer uses those clips.";
            return "Swapped " + result.changed + (result.changed == 1 ? " use" : " uses") + ". Copy of the controller: " + result.backup + ". Ctrl+Z undoes it.";
        }
    }
}
