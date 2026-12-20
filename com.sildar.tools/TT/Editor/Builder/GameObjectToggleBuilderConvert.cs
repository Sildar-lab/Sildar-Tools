using System.Collections.Generic;
using UnityEditor.Animations;
using UnityEngine;

namespace Sildar.ToggleTweak.Editor
{
    // Converting imported Choice cards: removes the creator's old one-layer-per-option FX layers (legacyLayerNames)
    // once the card's own layer exists (RemoveLegacyChoiceLayers).
    internal static partial class GameObjectToggleBuilder
    {
        // Imported cards: the old one-layer-per-option layers are removed once the card layer exists.
        // A layer that does not have the states Off and On (changed by hand) is never removed.
        private static void RemoveLegacyChoiceLayers(AnimatorController controller, ToggleConfiguration toggle)
        {
            if (toggle.legacyLayerNames == null || toggle.legacyLayerNames.Count == 0)
                return;

            var kept = new List<string>();
            foreach (string name in toggle.legacyLayerNames)
            {
                if (string.IsNullOrEmpty(name) || name == toggle.layerName)
                    continue;
                int index = FindLayerIndex(controller, name);
                if (index < 0)
                    continue;
                if (!HasExpectedLayerStructure(controller.layers[index]))
                {
                    Debug.LogWarning("Toggle Tweak: the old layer '" + name + "' was changed by hand, so it stays on the avatar.");
                    kept.Add(name);
                    continue;
                }
                RemoveLayerWithTrees(controller, index);
            }
            toggle.legacyLayerNames = kept;
        }
    }
}
