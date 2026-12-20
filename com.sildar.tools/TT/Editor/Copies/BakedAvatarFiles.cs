using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Animations;
using VRC.SDK3.Avatars.Components;

namespace Sildar.ToggleTweak.Editor
{
    // Finds the avatar files that are Modular Avatar / NDMF build output (Assets/ZZZ_GeneratedAssets). Such an avatar was built
    // already: what Modular Avatar and VRCFury still apply at upload is not in those files, so Import Menu finds no driver for
    // those toggles. The Check tab warns about it.
    internal static class BakedAvatarFiles
    {
        private const string BuildFolder = "/ZZZ_GeneratedAssets/";

        internal static bool IsBuildOutput(string assetPath)
        {
            return !string.IsNullOrEmpty(assetPath) && assetPath.Replace('\\', '/').Contains(BuildFolder);
        }

        // The names of the avatar's FX controller, Expression Parameters and Menu that are build output. A TT_ menu copy counts
        // through the menu it was copied from ("Menu (copied from it)"): only the menu copy remembers its source, so a TT_ copy of
        // the FX controller or the parameters is not found. VRCFury's own output and old Modular Avatar folders are not found either.
        // Empty when none is.
        internal static List<string> Find(VRCAvatarDescriptor descriptor, AnimatorController fx)
        {
            var found = new List<string>();
            if (descriptor == null)
                return found;
            if (fx != null && IsBuildOutput(AssetDatabase.GetAssetPath(fx)))
                found.Add("FX controller");
            if (descriptor.expressionParameters != null && IsBuildOutput(AssetDatabase.GetAssetPath(descriptor.expressionParameters)))
                found.Add("Expression Parameters");
            if (descriptor.expressionsMenu != null)
            {
                if (IsBuildOutput(AssetDatabase.GetAssetPath(descriptor.expressionsMenu)))
                    found.Add("Menu");
                else if (IsBuildOutput(AssetDatabase.GetAssetPath(AvatarCopies.ImportSource(descriptor.expressionsMenu))))
                    found.Add("Menu (copied from it)");
            }
            return found;
        }
    }
}
