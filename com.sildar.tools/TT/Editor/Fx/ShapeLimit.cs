using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Sildar.ToggleTweak.Editor
{
    // Limit shapes (FX Layers tab): caps blend shapes of one mesh in every FX clip. A clip that goes over a limit gets a TT_<clip>.anim copy in
    // <assetRoot>/ShapeLimits (never the creator's file): every limited curve is scaled by max/100, values and tangents, so the motion keeps its
    // shape. The copy is always built from the ORIGINAL (the copy's .meta userData holds "ttShapeLimit:<original GUID>:<local id>"), so a new max never
    // scales twice. ClipSwap points the TT_ FX copy at the copies (Trash backup, one Undo group); TT card layers are left alone like in Swap clips.
    internal sealed class ShapeUse
    {
        public string shape = "";
        public List<AnimationClip> clips = new List<AnimationClip>();   // the ORIGINAL clips that write this shape on the mesh
        public float peak;                                              // highest key value of any of them
        public List<string> cards = new List<string>();                 // Toggle Tweak layers that also write it (never limited)
    }

    internal sealed class ShapeLimitPlan
    {
        public string error = "";
        public List<AnimationClip> clips = new List<AnimationClip>();   // original clips that get (or keep) a limited copy
        public int keys;                                                // keys scaled in total
        public int restored;                                            // clips whose limit copy goes back to the original (no limit left)
    }

    internal static class ShapeLimit
    {
        internal const string UserDataPrefix = "ttShapeLimit:";
        internal const string FolderName = "ShapeLimits";
        private const string BlendShapePrefix = "blendShape.";

        // The original of a limit copy, else null (the clip is not one).
        public static AnimationClip OriginalOf(AnimationClip clip)
        {
            string path = clip == null ? "" : AssetDatabase.GetAssetPath(clip);
            if (string.IsNullOrEmpty(path))
                return null;
            AssetImporter importer = AssetImporter.GetAtPath(path);
            if (importer == null || importer.userData == null || !importer.userData.StartsWith(UserDataPrefix, StringComparison.Ordinal))
                return null;
            // "<guid>:<local id>": one file can hold many clips (inside a controller, an FBX). Older copies hold only "<guid>".
            string rest = importer.userData.Substring(UserDataPrefix.Length);
            int colon = rest.IndexOf(':');
            string original = AssetDatabase.GUIDToAssetPath(colon < 0 ? rest : rest.Substring(0, colon));
            if (string.IsNullOrEmpty(original))
                return null;
            if (colon < 0)
                return AssetDatabase.LoadAssetAtPath<AnimationClip>(original);
            foreach (UnityEngine.Object o in AssetDatabase.LoadAllAssetsAtPath(original))
                if (o is AnimationClip && UserDataOf((AnimationClip)o) == importer.userData)
                    return (AnimationClip)o;
            return null;
        }

        // What a copy of this clip remembers, or null when the clip is not a file in the project.
        private static string UserDataOf(AnimationClip original)
        {
            string guid;
            long localId;
            return AssetDatabase.TryGetGUIDAndLocalFileIdentifier(original, out guid, out localId) && !string.IsNullOrEmpty(guid)
                ? UserDataPrefix + guid + ":" + localId : null;
        }

        // The FX clips as originals (a limit copy counts as its original), each once.
        private static List<AnimationClip> Originals(AnimatorController fx, ToggleTweakProjectData project)
        {
            var list = new List<AnimationClip>();
            foreach (FxClipUse use in ClipSwap.ClipsOf(fx, project, -1))
            {
                AnimationClip o = OriginalOf(use.clip) ?? use.clip;
                if (!list.Contains(o))
                    list.Add(o);
            }
            return list;
        }

        private static bool IsShape(EditorCurveBinding b, string rendererPath)
        {
            return b.type == typeof(SkinnedMeshRenderer) && b.path == rendererPath && b.propertyName.StartsWith(BlendShapePrefix, StringComparison.Ordinal);
        }

        // The mesh paths whose blend shapes some FX clip writes.
        public static List<string> Meshes(AnimatorController fx, ToggleTweakProjectData project)
        {
            var paths = new List<string>();
            foreach (AnimationClip clip in Originals(fx, project))
                foreach (EditorCurveBinding b in AnimationUtility.GetCurveBindings(clip))
                    if (b.type == typeof(SkinnedMeshRenderer) && b.propertyName.StartsWith(BlendShapePrefix, StringComparison.Ordinal) && !paths.Contains(b.path))
                        paths.Add(b.path);
            paths.Sort(StringComparer.Ordinal);
            return paths;
        }

        private static float Peak(AnimationClip clip, EditorCurveBinding b)
        {
            AnimationCurve curve = AnimationUtility.GetEditorCurve(clip, b);
            float peak = 0f;
            if (curve != null)
                foreach (Keyframe k in curve.keys)
                    peak = Mathf.Max(peak, k.value);
            return peak;
        }

        // For each blend shape the FX clips write on that mesh: the clips and the highest key value. Most used first.
        public static List<ShapeUse> Find(AnimatorController fx, ToggleTweakProjectData project, string rendererPath)
        {
            var byShape = new Dictionary<string, ShapeUse>();
            foreach (AnimationClip clip in Originals(fx, project))
                foreach (EditorCurveBinding b in AnimationUtility.GetCurveBindings(clip))
                {
                    if (!IsShape(b, rendererPath))
                        continue;
                    string shape = b.propertyName.Substring(BlendShapePrefix.Length);
                    ShapeUse use;
                    if (!byShape.TryGetValue(shape, out use))
                    {
                        use = new ShapeUse { shape = shape };
                        byShape[shape] = use;
                    }
                    if (!use.clips.Contains(clip))
                        use.clips.Add(clip);
                    use.peak = Mathf.Max(use.peak, Peak(clip, b));
                }
            // Toggle Tweak layers that write a listed shape: shown as "+N cards" (only shapes a creator clip writes get a row)
            foreach (var layer in ClipSwap.TtLayerClips(fx, project))
                foreach (AnimationClip clip in layer.Value)
                    foreach (EditorCurveBinding b in AnimationUtility.GetCurveBindings(clip))
                    {
                        ShapeUse use;
                        if (IsShape(b, rendererPath) && byShape.TryGetValue(b.propertyName.Substring(BlendShapePrefix.Length), out use) && !use.cards.Contains(layer.Key))
                            use.cards.Add(layer.Key);
                    }
            return byShape.Values.OrderByDescending(u => u.clips.Count).ThenBy(u => u.shape, StringComparer.Ordinal).ToList();
        }

        // The limits now applied on that mesh, read back from the limit copies the FX uses (no saved data): shape -> (max, clips). A copy's
        // curve is its original's scaled by max/100, so max = copy peak / original peak x 100, rounded to a whole percent. A shape whose copy
        // curve is not lower (original peak 0, or no change) is not counted. The max of a shape limited in several clips is the lowest one.
        public static Dictionary<string, KeyValuePair<int, int>> Applied(AnimatorController fx, ToggleTweakProjectData project, string rendererPath)
        {
            var applied = new Dictionary<string, KeyValuePair<int, int>>();
            if (fx == null)
                return applied;
            var seen = new HashSet<AnimationClip>();
            foreach (FxClipUse use in ClipSwap.ClipsOf(fx, project, -1))
            {
                AnimationClip original = OriginalOf(use.clip);
                if (original == null || !seen.Add(use.clip))
                    continue;
                foreach (EditorCurveBinding b in AnimationUtility.GetCurveBindings(use.clip))
                {
                    if (!IsShape(b, rendererPath))
                        continue;
                    float before = Peak(original, b), after = Peak(use.clip, b);
                    if (before <= 0f || after >= before - 0.0001f)
                        continue;
                    int max = Mathf.RoundToInt(after / before * 100f);
                    string shape = b.propertyName.Substring(BlendShapePrefix.Length);
                    KeyValuePair<int, int> was;
                    applied[shape] = applied.TryGetValue(shape, out was)
                        ? new KeyValuePair<int, int>(Mathf.Min(was.Key, max), was.Value + 1)
                        : new KeyValuePair<int, int>(max, 1);
                }
            }
            return applied;
        }

        // The limited curves of a clip that go over their max: binding -> factor. Shapes without an entry, or with 100 or more, are not limited.
        private static List<KeyValuePair<EditorCurveBinding, float>> Overs(AnimationClip original, string rendererPath, IDictionary<string, float> limits)
        {
            var list = new List<KeyValuePair<EditorCurveBinding, float>>();
            foreach (EditorCurveBinding b in AnimationUtility.GetCurveBindings(original))
            {
                float max;
                if (!IsShape(b, rendererPath) || !limits.TryGetValue(b.propertyName.Substring(BlendShapePrefix.Length), out max) || max >= 100f)
                    continue;
                max = Mathf.Max(0f, max);
                if (Peak(original, b) > max)
                    list.Add(new KeyValuePair<EditorCurveBinding, float>(b, max / 100f));
            }
            return list;
        }

        // What Run would do: the clips that go over a limit and how many keys change. Refuses a controller that is not a TT_ copy.
        public static ShapeLimitPlan Plan(AnimatorController fx, ToggleTweakProjectData project, string rendererPath, IDictionary<string, float> limits)
        {
            var plan = new ShapeLimitPlan();
            if (fx == null || !AvatarCopies.IsTtCopy(fx))
            {
                plan.error = "Only a TT_ copy is changed. Make the TT_ copies first (Settings).";
                return plan;
            }
            if (limits == null)
                return plan;
            foreach (AnimationClip original in Originals(fx, project))
            {
                var overs = Overs(original, rendererPath, limits);
                if (overs.Count == 0)
                    continue;
                plan.clips.Add(original);
                foreach (var o in overs)
                    plan.keys += AnimationUtility.GetEditorCurve(original, o.Key).length;
            }
            plan.restored = Originals(fx, project).Count(o => !plan.clips.Contains(o) && FxUsesCopyOf(fx, project, o));
            return plan;
        }

        private static bool FxUsesCopyOf(AnimatorController fx, ToggleTweakProjectData project, AnimationClip original)
        {
            return ClipSwap.ClipsOf(fx, project, -1).Any(u => u.clip != original && OriginalOf(u.clip) == original);
        }

        // The copy file of an original, if it has one in the ShapeLimits folder (found by its userData), else null.
        private static AnimationClip ExistingCopy(string folder, AnimationClip original)
        {
            string key = UserDataOf(original);
            if (key == null)
                return null;
            // A copy made before the local id was kept: only sure when the clip is the main asset of its file.
            string oldKey = AssetDatabase.IsMainAsset(original) ? key.Substring(0, key.LastIndexOf(':')) : null;
            foreach (string g in AssetDatabase.FindAssets("t:AnimationClip", new[] { folder }))
            {
                var c = AssetDatabase.LoadAssetAtPath<AnimationClip>(AssetDatabase.GUIDToAssetPath(g));
                string path = AssetDatabase.GetAssetPath(c);
                AssetImporter importer = AssetImporter.GetAtPath(path);
                if (importer != null && (importer.userData == key || (oldKey != null && importer.userData == oldKey)))
                    return c;
            }
            return null;
        }

        private static AnimationClip ScaledCopy(AnimationClip original, List<KeyValuePair<EditorCurveBinding, float>> overs)
        {
            AnimationClip copy = UnityEngine.Object.Instantiate(original);
            foreach (var o in overs)
            {
                AnimationCurve curve = AnimationUtility.GetEditorCurve(copy, o.Key);
                Keyframe[] keys = curve.keys;
                for (int i = 0; i < keys.Length; i++)
                {
                    keys[i].value *= o.Value;
                    if (!float.IsInfinity(keys[i].inTangent)) keys[i].inTangent *= o.Value;
                    if (!float.IsInfinity(keys[i].outTangent)) keys[i].outTangent *= o.Value;
                }
                curve.keys = keys;
                AnimationUtility.SetEditorCurve(copy, o.Key, curve);
            }
            return copy;
        }

        // Applies the limits: one TT_ copy per clip over a limit (made or rewritten from the original), then ClipSwap points the FX at it. A clip
        // that no longer goes over any limit goes back to its original. limits: shape name -> max (0..100); 100 = no limit.
        public static FxSwapResult Run(AnimatorController fx, ToggleTweakProjectData project, string rendererPath, IDictionary<string, float> limits, string backupRoot = null)
        {
            ShapeLimitPlan plan = Plan(fx, project, rendererPath, limits);
            if (plan.error.Length > 0)
                return new FxSwapResult { error = plan.error };
            string root = project == null || string.IsNullOrEmpty(project.assetRoot) ? ToggleAssetManager.TrashFolder(project) : project.assetRoot.TrimEnd('/');
            var map = new Dictionary<AnimationClip, AnimationClip>();
            string folder = null;
            foreach (AnimationClip original in Originals(fx, project))
            {
                AnimationClip existing = null;
                if (plan.clips.Contains(original))
                {
                    if (folder == null)
                        folder = ToggleAssetManager.EnsureFolder(root + "/" + FolderName);
                    existing = ExistingCopy(folder, original);
                    AnimationClip scaled = ScaledCopy(original, Overs(original, rendererPath, limits));
                    string name = GameObjectToggleBuilder.EditableCopyPrefix + original.name;
                    if (existing != null)
                    {
                        string keepName = existing.name;   // the file's own name (a unique-path copy is "TT_X 1"), not the "(Clone)" name
                        Undo.RecordObject(existing, "Limit shapes");
                        EditorUtility.CopySerialized(scaled, existing);
                        existing.name = keepName;
                        EditorUtility.SetDirty(existing);
                        UnityEngine.Object.DestroyImmediate(scaled);
                    }
                    else
                    {
                        scaled.name = name;
                        string path = AssetDatabase.GenerateUniqueAssetPath(folder + "/" + name + ".anim");
                        AssetDatabase.CreateAsset(scaled, path);
                        AssetImporter importer = AssetImporter.GetAtPath(path);
                        importer.userData = UserDataOf(original);
                        importer.SaveAndReimport();
                        existing = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
                    }
                    map[original] = existing;
                }
                else
                {
                    AnimationClip copy = FxCopyOf(fx, project, original);
                    if (copy != null)
                        map[copy] = original;
                }
            }
            AssetDatabase.SaveAssets();
            if (map.Count == 0)
                return new FxSwapResult { ok = true };
            return ClipSwap.Swap(fx, project, map, -1, backupRoot);
        }

        private static AnimationClip FxCopyOf(AnimatorController fx, ToggleTweakProjectData project, AnimationClip original)
        {
            FxClipUse use = ClipSwap.ClipsOf(fx, project, -1).FirstOrDefault(u => u.clip != original && OriginalOf(u.clip) == original);
            return use == null ? null : use.clip;
        }

        // Undo limits: every limit copy in the FX goes back to its original.
        public static FxSwapResult Restore(AnimatorController fx, ToggleTweakProjectData project, string backupRoot = null)
        {
            if (fx == null || !AvatarCopies.IsTtCopy(fx))
                return new FxSwapResult { error = "Only a TT_ copy is changed. Make the TT_ copies first (Settings)." };
            var map = new Dictionary<AnimationClip, AnimationClip>();
            foreach (FxClipUse use in ClipSwap.ClipsOf(fx, project, -1))
            {
                AnimationClip original = OriginalOf(use.clip);
                if (original != null)
                    map[use.clip] = original;
            }
            if (map.Count == 0)
                return new FxSwapResult { ok = true };
            return ClipSwap.Swap(fx, project, map, -1, backupRoot);
        }
    }
}
