using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // Help for new users without extra text on screen: the help box at the bottom follows the open tab,
    // and every tab has a tooltip.
    public partial class ToggleTweakWindow
    {
        // The footer holder, so the help text follows the open tab.
        private VisualElement footerHolder;

        // The footer text for the open tab.
        private string TabHelp()
        {
            if (checkMode)
                return "Checks the toggles, menus and the sync budget, and lists what Toggle Tweak did in this session.";
            if (settingMode)
                return "Avatar, data asset, the avatar's FX, Parameters and Menu, import an old menu, DBT, and Clean up for leftover files.";
            if (ParametersTabOpen())
                return "Every expression parameter with its owner, type, default, Saved, Synced and sync cost. Search, sort, group by menu, or click an owner chip to hide its rows.";
            if (FxLayersTabOpen())
                return "Every layer of the FX controller (or another playable layer) with owner, weight, states and Write Defaults. Open a row to see the parameters it reads; Animator opens the controller on that layer.";
            if (extraTab == "tree")
                return "The avatar menu as VRChat will show it. Green = applied, orange = press Apply. Hover a chip or dot for details.";
            if (extraTab == "animation")
                return "The clips each toggle makes. Orange = a clip or target is missing: Apply again.";
            return "Add toggles with '+' (many at once with the list button), then press Apply on a card or Apply All in the bar above. The red trash icon takes an item off the avatar; Clean up (in Settings) cleans files.";
        }

        // One tooltip per tab.
        private static string TabTip(string tab)
        {
            switch (tab)
            {
                case "tree": return "The avatar menu as a tree, with the apply state of every toggle. Clips shows the clips of each toggle.";
                case "parameters": return "All expression parameters, who owns them and what they cost.";
                case "fx": return "The layers of the FX controller: owner, states, Write Defaults and the parameters they read. Opens the Animator window.";
                case "check": return "Checks, sync budget and the recent actions.";
                case "setting": return "Avatar, data asset, avatar files, import, DBT and Clean up.";
                default: return "Edit menus, toggles and presets.";
            }
        }
    }
}
