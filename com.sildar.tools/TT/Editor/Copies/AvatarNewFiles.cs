using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Avatars.ScriptableObjects;

namespace Sildar.ToggleTweak.Editor
{
    // "Make new files": new, empty TT_ FX controller, Expression Parameters and menu for the avatar's empty slots. Only
    // empty slots count: a file that is there is never replaced. Nothing is put on the descriptor here.
    internal static class AvatarNewFiles
    {
        internal const string BaseLayerName = "Base Layer";

        // Which of the three slots are empty.
        internal class Missing
        {
            public bool fx, parameters, menu;

            public int Count => (fx ? 1 : 0) + (parameters ? 1 : 0) + (menu ? 1 : 0);
            public bool Any => Count > 0;

            // "FX controller, Expression Parameters file and Expressions Menu"
            public string Names
            {
                get
                {
                    var names = new List<string>();
                    if (fx) names.Add("FX controller");
                    if (parameters) names.Add("Expression Parameters file");
                    if (menu) names.Add("Expressions Menu");
                    if (names.Count < 2)
                        return string.Join("", names.ToArray());
                    return string.Join(", ", names.Take(names.Count - 1).ToArray()) + " and " + names[names.Count - 1];
                }
            }
        }

        // Saves a new object as an asset. A test replaces it to see what happens when one file can not be made.
        internal static System.Action<Object, string> CreateAsset = AssetDatabase.CreateAsset;

        // An Override Controller or a file in a layer still set to default is in the slot, so the FX is not missing.
        internal static Missing Find(VRCAvatarDescriptor descriptor)
        {
            var missing = new Missing();
            if (descriptor == null)
                return missing;
            missing.fx = !FxLayers(descriptor).Any(l => l.animatorController != null);
            missing.parameters = descriptor.expressionParameters == null;
            missing.menu = descriptor.expressionsMenu == null;
            return missing;
        }

        // False: there is no FX entry to put a controller in (the avatar was never shown in the Inspector).
        internal static bool HasFxSlot(VRCAvatarDescriptor descriptor)
        {
            return descriptor != null && FxLayers(descriptor).Any();
        }

        private static IEnumerable<VRCAvatarDescriptor.CustomAnimLayer> FxLayers(VRCAvatarDescriptor descriptor)
        {
            return (descriptor.baseAnimationLayers ?? new VRCAvatarDescriptor.CustomAnimLayer[0])
                .Where(l => l.type == VRCAvatarDescriptor.AnimLayerType.FX);
        }

        // The question before the files are made.
        internal static string Question(Missing missing, string folder)
        {
            return "Make " + (missing.Count == 1 ? "a new, empty " : "new, empty ") + missing.Names + " in '" + folder +
                   "'?\n\nThe avatar then stops using VRChat's default files for " + (missing.Count == 1 ? "it." : "them.") +
                   " Ctrl+Z takes " + (missing.Count == 1 ? "it" : "them") + " off the avatar again; the " +
                   (missing.Count == 1 ? "file stays." : "files stay.");
        }

        // Makes the missing files in `folder`, named 'TT_<name> ...'. All or nothing: when one can not be made, the ones this
        // call made are deleted again and `Made.failed` names it.
        internal static AvatarCopies.Made Make(Missing missing, string folder, string name)
        {
            var made = new AvatarCopies.Made();
            var newPaths = new List<string>();
            bool ok = AssetDatabase.IsValidFolder(folder);
            string what = "the files (there is no such folder)";
            try
            {
                if (ok && missing.fx)
                {
                    what = "the FX controller";
                    made.fx = Save(new AnimatorController(), folder, name + " FX.controller", newPaths);
                    ok = made.fx != null;
                    if (ok)
                        AddBaseLayer(made.fx);
                }
                if (ok && missing.parameters)
                {
                    what = "the Expression Parameters";
                    var parameters = ScriptableObject.CreateInstance<VRCExpressionParameters>();
                    parameters.parameters = new VRCExpressionParameters.Parameter[0];
                    made.parameters = Save(parameters, folder, name + " Parameters.asset", newPaths);
                    ok = made.parameters != null;
                }
                if (ok && missing.menu)
                {
                    what = "the Expressions Menu";
                    var menu = ScriptableObject.CreateInstance<VRCExpressionsMenu>();
                    menu.controls = new List<VRCExpressionsMenu.Control>();
                    made.menu = Save(menu, folder, name + " Menu.asset", newPaths);
                    ok = made.menu != null;
                }
            }
            catch (System.Exception e)
            {
                ok = false;
                Debug.LogWarning("Toggle Tweak: could not make " + what + ": " + e.Message);
            }
            if (ok)
            {
                AssetDatabase.SaveAssets();
                return made;
            }

            foreach (string path in newPaths)
                AssetDatabase.DeleteAsset(path);
            var failed = new AvatarCopies.Made();
            failed.failed.Add(what);
            return failed;
        }

        private static T Save<T>(T asset, string folder, string fileName, List<string> newPaths) where T : Object
        {
            string path = AvatarCopies.CopyPath(folder, fileName);
            newPaths.Add(path);
            CreateAsset(asset, path);
            T saved = AssetDatabase.LoadAssetAtPath<T>(path);
            if (saved == null && !EditorUtility.IsPersistent(asset))
                Object.DestroyImmediate(asset);
            return saved;
        }

        // One empty base layer. Set directly (no AddLayer): that would put an Undo step on the file, and Ctrl+Z after
        // "Make new files" only takes the files off the avatar again.
        private static void AddBaseLayer(AnimatorController fx)
        {
            var machine = new AnimatorStateMachine { name = BaseLayerName, hideFlags = HideFlags.HideInHierarchy };
            AssetDatabase.AddObjectToAsset(machine, fx);
            fx.layers = new[] { new AnimatorControllerLayer { name = BaseLayerName, stateMachine = machine, defaultWeight = 1f } };
            EditorUtility.SetDirty(fx);
        }
    }
}
