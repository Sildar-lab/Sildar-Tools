using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Sildar.ToggleTweak.Editor
{
    // One blend shape of a reaction clip made from a shape list (value 0..100).
    internal sealed class ReactionShape
    {
        public string shape = "";
        public float value;
    }

    // Eyes setup, reaction clips: Create (a TT_ clip from a shape list, one key per curve), Use clip (a clip the person picked:
    // checked, never written, never deleted) and Make editable copy (a TT_ copy of a used clip). A clip holds blend shapes only.
    internal static partial class GameObjectToggleBuilder
    {
        internal const string ReactionClipPrefix = "Reaction_";
        internal const string EditableCopyPrefix = "TT_";
        private const string EyeClosedShape = "Eye Closed";
        private const string EyeClosedLeftShape = "Eye Closed L";
        private const string EyeClosedRightShape = "Eye Closed R";

        // The shapes a new clip of this reaction starts with: Headpat / Poke Both close both eyes; a poke closes its own eye
        // and sets the shared lid to 0, so the poke wins over a blink on that shape.
        internal static List<ReactionShape> DefaultReactionShapes(EyeReactionKind kind)
        {
            switch (kind)
            {
                case EyeReactionKind.PokeLeft:
                    return new List<ReactionShape> { new ReactionShape { shape = EyeClosedLeftShape, value = 100f }, new ReactionShape { shape = EyeClosedShape, value = 0f } };
                case EyeReactionKind.PokeRight:
                    return new List<ReactionShape> { new ReactionShape { shape = EyeClosedRightShape, value = 100f }, new ReactionShape { shape = EyeClosedShape, value = 0f } };
                default:
                    return new List<ReactionShape> { new ReactionShape { shape = EyeClosedShape, value = 100f } };
            }
        }

        // Null when the shape list can make a clip, else why not (nothing is changed).
        internal static string ReactionShapesRefusal(List<ReactionShape> shapes, GameObject avatar)
        {
            if (shapes == null || shapes.Count == 0)
                return "Add at least one blend shape to the reaction clip.";
            var seen = new HashSet<string>();
            foreach (ReactionShape s in shapes)
            {
                if (s == null || string.IsNullOrEmpty(s.shape))
                    return "A blend shape of the reaction clip has no name.";
                if (!seen.Add(s.shape))
                    return "The blend shape '" + s.shape + "' is in the reaction clip twice.";
                if (s.value < 0f || s.value > 100f)
                    return "The value of '" + s.shape + "' must be between 0 and 100.";
                if (avatar != null && ReactionShapePaths(avatar, s.shape).Count == 0)
                    return "No mesh of the avatar has the blend shape '" + s.shape + "'.";
            }
            return null;
        }

        // Null when the picked clip can be used for a reaction, else why not. A used clip is never written.
        internal static string ReactionClipRefusal(AnimationClip clip)
        {
            if (clip == null)
                return "Pick the reaction animation (.anim).";
            if (AnimationUtility.GetObjectReferenceCurveBindings(clip).Length > 0)
                return "The animation '" + clip.name + "' must animate BlendShapes only (it also changes other things).";
            EditorCurveBinding[] bindings = AnimationUtility.GetCurveBindings(clip);
            if (bindings.Length == 0)
                return "The animation '" + clip.name + "' has no curves.";
            if (bindings.Any(b => b.type != typeof(SkinnedMeshRenderer) || !b.propertyName.StartsWith("blendShape.", System.StringComparison.Ordinal)))
                return "The animation '" + clip.name + "' must animate BlendShapes only (it also changes other things).";
            return null;
        }

        // The mesh paths (on the avatar) whose renderer has the blend shape.
        private static List<string> ReactionShapePaths(GameObject avatar, string shape)
        {
            var paths = new List<string>();
            foreach (SkinnedMeshRenderer renderer in avatar.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                if (renderer.sharedMesh != null && renderer.sharedMesh.GetBlendShapeIndex(shape) >= 0)
                    paths.Add(AvatarDescriptorUtility.PathOf(renderer.transform, avatar));
            return paths;
        }

        // The face mesh of the avatar: the descriptor's viseme mesh (as Component Tweak's Shapes tab), or null.
        internal static SkinnedMeshRenderer ReactionFaceMesh(GameObject avatar)
        {
            var descriptor = avatar != null ? avatar.GetComponent<VRC.SDK3.Avatars.Components.VRCAvatarDescriptor>() : null;
            SkinnedMeshRenderer face = descriptor != null ? descriptor.VisemeSkinnedMesh : null;
            return face != null && face.transform.IsChildOf(avatar.transform) ? face : null;
        }

        // The blend shape names a reaction shape row can pick: every mesh of the avatar (a shape name works on any mesh
        // that has it), each name once, the face mesh's shapes first, then the other meshes in Hierarchy order; viseme
        // shapes ("vrc.") are left out, as in the BlendShape picker.
        internal static List<string> ReactionShapeChoices(GameObject avatar)
        {
            var names = new List<string>();
            if (avatar == null)
                return names;
            var seen = new HashSet<string>();
            var renderers = new List<SkinnedMeshRenderer>(avatar.GetComponentsInChildren<SkinnedMeshRenderer>(true));
            SkinnedMeshRenderer face = ReactionFaceMesh(avatar);
            if (face != null && renderers.Remove(face))
                renderers.Insert(0, face);
            foreach (SkinnedMeshRenderer renderer in renderers)
            {
                Mesh mesh = renderer.sharedMesh;
                for (int i = 0; mesh != null && i < mesh.blendShapeCount; i++)
                {
                    string name = mesh.GetBlendShapeName(i);
                    if (!name.StartsWith("vrc.", System.StringComparison.OrdinalIgnoreCase) && seen.Add(name))
                        names.Add(name);
                }
            }
            return names;
        }

        private static void WriteReactionCurves(AnimationClip clip, GameObject avatar, List<ReactionShape> shapes)
        {
            foreach (EditorCurveBinding old in AnimationUtility.GetCurveBindings(clip))
                AnimationUtility.SetEditorCurve(clip, old, null);
            foreach (ReactionShape s in shapes)
                foreach (string path in ReactionShapePaths(avatar, s.shape))
                    AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(path, typeof(SkinnedMeshRenderer), "blendShape." + s.shape),
                        ConstantCurve(s.value));
        }

        private static string ReactionClipFolder(ToggleTweakProjectData project) =>
            ToggleAssetManager.EnsureFolder(project.assetRoot.TrimEnd('/') + "/Animations");

        // True when the clip is a file Toggle Tweak made for a reaction (a Create clip or an editable copy): in this project's
        // Animations folder and named Reaction_* or TT_*. Any other clip is the person's and is never written or deleted.
        internal static bool IsTtReactionClip(ToggleTweakProjectData project, AnimationClip clip)
        {
            string path = clip == null ? "" : AssetDatabase.GetAssetPath(clip);
            if (string.IsNullOrEmpty(path) || project == null || string.IsNullOrEmpty(project.assetRoot))
                return false;
            string folder = project.assetRoot.TrimEnd('/') + "/Animations/";
            string name = System.IO.Path.GetFileName(path);
            return path.StartsWith(folder, System.StringComparison.Ordinal) &&
                   (name.StartsWith(ReactionClipPrefix, System.StringComparison.Ordinal) || name.StartsWith(EditableCopyPrefix, System.StringComparison.Ordinal));
        }

        private static string ReactionKindFileName(EyeReactionKind kind) =>
            kind == EyeReactionKind.Headpat ? "Headpat" : kind == EyeReactionKind.PokeLeft ? "PokeL" : kind == EyeReactionKind.PokeRight ? "PokeR" : "PokeBoth";

        // A new Reaction_<part>.anim made from the shape list: one key per curve, no loop. A leftover file of an undone Build that no
        // card uses gets the new content (same file, same GUID); a file a card uses is never touched (a new unique file then).
        internal static AnimationClip CreateReactionClip(ToggleTweakProjectData project, GameObject avatar, EyeReactionKind kind, List<ReactionShape> shapes)
        {
            string name = ReactionClipPrefix + ReactionKindFileName(kind);
            var source = new AnimationClip();
            WriteReactionCurves(source, avatar, shapes);
            return SaveReactionClip(project, source, name);
        }

        // Preview (Eyes setup): a clip in memory made from the shape list; never saved, the preview destroys it on Stop.
        internal static AnimationClip ReactionPreviewClip(GameObject avatar, List<ReactionShape> shapes)
        {
            var clip = new AnimationClip { name = "Preview", hideFlags = HideFlags.HideAndDontSave };
            WriteReactionCurves(clip, avatar, shapes);
            return clip;
        }

        // Preview of a Use clip: a copy in memory (the person's clip is never handed to the preview, which destroys its clip).
        internal static AnimationClip ReactionPreviewCopy(AnimationClip source)
        {
            AnimationClip copy = Object.Instantiate(source);
            copy.name = "Preview";
            copy.hideFlags = HideFlags.HideAndDontSave;
            return copy;
        }

        // Null when the clip can be previewed on this avatar, else why not: it is a blend shape clip (ReactionClipRefusal) and at
        // least one of its meshes is on the avatar (a clip made for another avatar would show nothing).
        internal static string ReactionPreviewRefusal(AnimationClip clip, GameObject avatar)
        {
            string refusal = ReactionClipRefusal(clip);
            if (refusal != null)
                return refusal;
            if (avatar != null && !AnimationUtility.GetCurveBindings(clip).Any(b => avatar.transform.Find(b.path) != null))
                return "None of the meshes of the animation '" + clip.name + "' are on this avatar.";
            return null;
        }

        // The shapes of an existing TT clip are rewritten in place (Undo records the clip).
        internal static void RewriteReactionClip(ToggleTweakProjectData project, AnimationClip clip, GameObject avatar, List<ReactionShape> shapes)
        {
            if (!IsTtReactionClip(project, clip))
                throw new System.InvalidOperationException("The clip '" + clip.name + "' is not a Toggle Tweak clip and is never written.");
            Undo.RecordObject(clip, UndoName);
            WriteReactionCurves(clip, avatar, shapes);
            EditorUtility.SetDirty(clip);
        }

        // Make editable copy: a TT_<name>.anim copy of a clip the person picked (the original is not touched).
        internal static AnimationClip MakeEditableReactionCopy(ToggleTweakProjectData project, AnimationClip source)
        {
            string refusal = ReactionClipRefusal(source);
            if (refusal != null)
                throw new System.InvalidOperationException(refusal);
            return SaveReactionClip(project, Object.Instantiate(source), EditableCopyPrefix + source.name);
        }

        private static AnimationClip SaveReactionClip(ToggleTweakProjectData project, AnimationClip source, string name)
        {
            string folder = ReactionClipFolder(project);
            string path = folder + "/" + name + ".anim";
            var existing = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            bool used = existing != null && project.toggles != null && project.toggles.Any(t => t != null && ClipsOf(t).Contains(existing));
            if (existing != null && !used)
            {
                EditorUtility.CopySerialized(source, existing);
                existing.name = name;
                EditorUtility.SetDirty(existing);
                Object.DestroyImmediate(source);
                return existing;
            }
            source.name = name;
            AssetDatabase.CreateAsset(source, existing != null ? AssetDatabase.GenerateUniqueAssetPath(path) : path);
            return source;
        }
    }
}
