using UnityEditor.Animations;
using UnityEngine;

namespace Sildar.ToggleTweak.Editor
{
    // The DBT / Layer / Sync chip of a toggle (ChipFor) and its tooltips: is an applied toggle in the combined DBT
    // where it belongs (IsOutOfSync)? Only reads data. Pass the avatar's FX controller when it is known: then the chips
    // follow the same rules as Apply and Sync DBT (a stale DBT mark, hand-made layers that read the parameter).
    internal static class DbtIndicator
    {
        public static readonly Color TealColor = new Color(0.1f, 0.65f, 0.65f);

        // The one chip of a toggle: "Sync" (out of sync), "DBT" (in the DBT), "Layer" (own FX layer, on purpose),
        // or "" (not applied yet).
        public static string ChipFor(ToggleTweakProjectData project, ToggleConfiguration toggle, AnimatorController controller = null)
        {
            if (toggle == null)
                return "";
            if (IsOutOfSync(project, toggle, controller))
                return "Sync";
            if (GameObjectToggleBuilder.IsReallyInDbt(toggle, controller))
                return "DBT";
            return string.IsNullOrEmpty(toggle.layerName) ? "" : "Layer";
        }

        // The tooltip of the orange "Sync" chip.
        public static string SyncTip(ToggleTweakProjectData project, ToggleConfiguration toggle, AnimatorController controller = null)
        {
            if (controller != null && GameObjectToggleBuilder.HasStaleDbtFlag(toggle, controller, toggle.parameterName))
                return "Press the orange Sync DBT button at the top.\nThis toggle is marked as DBT, but its DBT entry is gone: " +
                       "Sync DBT clears the mark, then Apply builds it again.";
            string reason;
            bool should = GameObjectToggleBuilder.ShouldBeInDbt(project, toggle, out reason, controller);
            string what = should ? "This toggle will move into the DBT." : "This toggle will move back to its own FX layer: " + reason;
            return "Press the orange Sync DBT button at the top.\n" + what;
        }

        // True when an applied toggle is not where it belongs: it should be in the DBT but has its own layer,
        // it is in the DBT but must be a layer, or (with the controller) its DBT mark is stale. Only reads data
        // (the same rules as the DBT sync plan).
        public static bool IsOutOfSync(ToggleTweakProjectData project, ToggleConfiguration toggle, AnimatorController controller = null)
        {
            if (project == null || toggle == null)
                return false;
            if (controller != null && GameObjectToggleBuilder.HasStaleDbtFlag(toggle, controller, toggle.parameterName))
                return true;
            if (!toggle.applied)
                return false;
            string reason;
            bool should = GameObjectToggleBuilder.ShouldBeInDbt(project, toggle, out reason, controller);
            if (toggle.inDbt)
                return !should;
            return should && !string.IsNullOrEmpty(toggle.layerName);
        }

        // The tooltip of the teal "DBT" chip.
        public static string DbtTip(ToggleTweakProjectData project, ToggleConfiguration toggle)
        {
            string folder = project != null && toggle != null ? GameObjectToggleBuilder.GetDbtFolderPath(project, toggle) : "";
            return "This toggle is in the DBT layer ('TT DBT')." + (folder.Length > 0 ? "\nFolder: " + folder : "");
        }

        // Why a toggle has its own layer (the tooltip of the "Layer" chip).
        public static string LayerReason(ToggleTweakProjectData project, ToggleConfiguration toggle, AnimatorController controller = null)
        {
            if (project == null || toggle == null)
                return "This toggle has its own FX layer.";
            string reason;
            GameObjectToggleBuilder.ShouldBeInDbt(project, toggle, out reason, controller);
            if (!project.combinedDbt && reason == "Combined DBT is off.")
                return "Combined DBT is off in Settings, so this toggle keeps its own FX layer.";
            return "Layer: " + reason;
        }
    }
}
