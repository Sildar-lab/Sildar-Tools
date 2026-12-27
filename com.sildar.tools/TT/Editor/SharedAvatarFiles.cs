using System.Collections.Generic;
using System.Linq;
using UnityEditor.Animations;
using VRC.SDK3.Avatars.Components;

namespace Sildar.ToggleTweak.Editor
{
    // Other avatars in the open scenes that use the same FX controller, Expressions Menu or Expression Parameters asset as
    // this avatar (often the PC and Quest version). Read only. Used by the note in Settings under Avatar Data, by the
    // Clean up scan (what the other avatar still uses goes to "Other or unknown") and by the Check tab's Leftovers lines.
    internal static class SharedAvatarFiles
    {
        internal sealed class Share
        {
            public VRCAvatarDescriptor other;
            // "menu", "menu and parameters", "FX, menu and parameters" ...
            public string files;

            // The cards and presets of the other avatar's Avatar Data, read on first use.
            private List<ToggleTweakProjectData> data;

            public string Name { get { return other.gameObject.name; } }

            private List<ToggleTweakProjectData> Data
            {
                get { return data ?? (data = ToggleAssetManager.FindDataFor<ToggleTweakProjectData>(other.gameObject)); }
            }

            public bool HasCards(ToggleTweakProjectData notThis)
            {
                return Data.Any(d => d != notThis && d.toggles.Any(t => t != null));
            }

            // The same rule as the Clean up scan has for this avatar's own data (cards, presets, the Combined DBT layer).
            public bool OwnsLayer(AnimatorControllerLayer layer, ToggleTweakProjectData notThis)
            {
                return Data.Any(d => d != notThis && (d.toggles.Any(t => t != null && t.layerName == layer.name) ||
                                                      d.presets.Any(p => p != null && p.layerName == layer.name) ||
                                                      layer.name == GameObjectToggleBuilder.DbtLayerName && CleanScanner.DbtLayerOwned(d, layer.stateMachine)));
            }
        }

        public static List<Share> Find(VRCAvatarDescriptor descriptor)
        {
            var list = new List<Share>();
            if (descriptor == null)
                return list;
            AnimatorController fx = AvatarDescriptorUtility.GetFxController(descriptor, false);
            foreach (VRCAvatarDescriptor other in GameObjectToggleBuilder.FindOtherAvatars(descriptor))
            {
                var same = new List<string>();
                if (fx != null && AvatarDescriptorUtility.GetFxController(other, false) == fx)
                    same.Add("FX");
                if (descriptor.expressionsMenu != null && other.expressionsMenu == descriptor.expressionsMenu)
                    same.Add("menu");
                if (descriptor.expressionParameters != null && other.expressionParameters == descriptor.expressionParameters)
                    same.Add("parameters");
                if (same.Count > 0)
                    list.Add(new Share { other = other, files = Join(same) });
            }
            return list;
        }

        // The note in Settings: null when no sharing avatar has cards of its own. Without cards in `project` (or without
        // Avatar Data) the toggles belong to the other avatar, so the note sends the user there.
        // The way out is the button in the same section.
        public static string SettingsNote(ToggleTweakProjectData project, VRCAvatarDescriptor descriptor)
        {
            Share owner = Find(descriptor).FirstOrDefault(s => s.HasCards(project));
            if (owner == null)
                return null;
            bool ownCards = project != null && project.toggles.Any(t => t != null);
            return "Shares its " + owner.files + " with '" + owner.Name + "'. " +
                   (ownCards ? "A toggle made here changes those files for both." : "Make and change toggles there.") +
                   " 'Duplicate avatar...' makes a new avatar with its own files.";
        }

        // One "Careful" note per avatar for the Clean up window and its question (at most 3, then a count).
        public static List<string> CleanNotes(List<Share> shares)
        {
            var notes = shares.Take(3).Select(s => "Careful: '" + s.Name + "' uses the same " + s.files +
                                                   ". Cleaning changes it too. What it still uses is under 'Other or unknown'.").ToList();
            if (shares.Count > 3)
                notes.Add("Careful: " + ToggleTweakWindow.CountText(shares.Count - 3, "more avatar shares", "more avatars share") + " files with this one.");
            return notes;
        }

        private static string Join(List<string> names)
        {
            return names.Count < 2 ? string.Concat(names.ToArray())
                : string.Join(", ", names.Take(names.Count - 1).ToArray()) + " and " + names[names.Count - 1];
        }
    }
}
