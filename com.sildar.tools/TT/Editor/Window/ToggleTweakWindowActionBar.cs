using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // The action bar under the tab bar, on every tab: the avatar (click = select it in the Hierarchy), "Change..." (opens Settings),
    // the apply state (dot and "n not applied"), the orange Sync DBT (only while the DBT is out of date), Update (everything
    // again, also what is applied) and the green Apply All.
    // The bar is made once and put back into the content after each rebuild, so its buttons keep their state.
    // UpdateApplyAllDot (ToggleTweakWindowApply.cs) fills it.
    public partial class ToggleTweakWindow
    {
        private VisualElement actionBar;
        private Label actionAvatarLabel;
        private Label applyCountLabel;
        private Button applyAllButton;

        private Button reapplyButton;

        // Reapply all (was Update): every toggle and preset again, also the ones already applied (rewrites their clips). Same batch and
        // confirm window as Apply All, its own name in Recent actions and Undo; the shaders are read again first.
        private void ReapplyAll()
        {
            if (projectData == null)
                return;
            ShaderTemplates.Reset();
            rebuildForFilterOnly = false;
            List<ToggleConfiguration> members = projectData.toggles.Where(t => t != null).ToList();
            List<PresetConfiguration> presets = projectData.presets.Where(p => p != null).ToList();
            ApplyBatch("all menus", members, presets, projectData.groups.Where(g => g != null).ToList(), true, true);
        }

        private VisualElement GetActionBar()
        {
            if (actionBar != null)
                return actionBar;

            VisualElement right;
            actionBar = ToolWindowChrome.MakeActionBar(out actionAvatarLabel, () => avatarRoot,
                () =>
                {
                    SelectTab("setting");
                    RebuildContent();
                }, "Choose another avatar or Avatar Data in the Settings tab.", out right);

            applyAllDot = MakeStatusDot(ToggleTweakStyle.Grey, "");
            right.Add(applyAllDot);
            applyCountLabel = new Label();
            applyCountLabel.style.flexShrink = 0;
            applyCountLabel.style.marginRight = 6;
            right.Add(applyCountLabel);

            // Same handler as the button in Settings: the plan first, nothing changes before confirm.
            headerSyncDbtButton = MakeSmallButton("Sync DBT", "", SyncDbt, 4f, 18f, 0f);
            headerSyncDbtButton.style.backgroundColor = ToggleTweakStyle.Orange;
            headerSyncDbtButton.style.color = ToggleTweakStyle.DarkText;
            headerSyncDbtButton.style.display = dbtOutOfDate ? DisplayStyle.Flex : DisplayStyle.None;
            right.Add(headerSyncDbtButton);

            // Reapply all (was Update): applies every toggle and preset again, also the ones already applied. One confirm window first.
            reapplyButton = MakeSmallButton("Reapply all", "Apply every toggle and preset again, plus the rules not applied yet (asks first).", ReapplyAll, 4f, 18f, 0f);
            right.Add(reapplyButton);

            applyAllButton = MakeSmallButton("Apply All", "Apply all toggles, presets and rules that are not applied yet. One Undo step.", ApplyAll, 4f, 18f, 0f);
            ToggleTweakUi.StyleApplyButton(applyAllButton);
            right.Add(applyAllButton);
            return actionBar;
        }

        // The avatar name, and Apply All / count / dot hidden when there is no avatar or no Avatar Data.
        private void UpdateActionBarAvatar()
        {
            if (actionBar == null)
                return;
            bool usable = projectData != null && avatarRoot != null;
            actionAvatarLabel.text = avatarRoot != null ? avatarRoot.name : projectData != null ? "No avatar" : "No Avatar Data";
            actionAvatarLabel.tooltip = avatarRoot != null ? "Select '" + avatarRoot.name + "' in the Hierarchy."
                : projectData != null ? "No avatar is set. Use Change... to pick one."
                : "Create or pick Avatar Data in Settings first.";
            if (avatarRoot != null)
                actionAvatarLabel.style.color = StyleKeyword.Null;
            else
                actionAvatarLabel.style.color = ToggleTweakStyle.Grey;
            DisplayStyle shown = usable ? DisplayStyle.Flex : DisplayStyle.None;
            applyAllDot.style.display = shown;
            applyCountLabel.style.display = shown;
            applyAllButton.style.display = shown;
            reapplyButton.style.display = shown;
            if (!usable)
                headerSyncDbtButton.style.display = DisplayStyle.None;
            else
                headerSyncDbtButton.style.display = dbtOutOfDate ? DisplayStyle.Flex : DisplayStyle.None;
        }
    }
}
