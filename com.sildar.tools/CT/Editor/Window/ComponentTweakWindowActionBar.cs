using System;
using Sildar.ToggleTweak.Editor;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ComponentTweak.Editor
{
    // The action bar under the tab bar (built on ToolWindowChrome.MakeActionBar): the avatar (click = select it),
    // "Change..." (opens Settings) and the scan state (dot and text). The tabs' main buttons are NOT here: they are in the
    // bottom bar under each list (ADR 2026-11-20-ct-main-action-below-list). Made once; UpdateActionBar fills it.
    public partial class ComponentTweakWindow
    {
        private VisualElement actionBar;
        private Label actionAvatarLabel;
        private VisualElement actionDot;
        private Label actionScanLabel;

        private VisualElement GetActionBar()
        {
            if (actionBar != null)
                return actionBar;

            VisualElement right;
            actionBar = ToolWindowChrome.MakeActionBar(out actionAvatarLabel, () => avatarRoot,
                () =>
                {
                    currentTab = "settings";
                    RebuildContent();
                }, "Choose another avatar or data asset in the Settings tab.", out right);

            // The scan state sits at the right end of the bar.
            actionDot = ToggleTweakUi.MakeStatusDot(ToggleTweakStyle.Grey, "");
            right.Add(actionDot);
            actionScanLabel = new Label();
            actionScanLabel.style.flexShrink = 0;
            actionScanLabel.style.marginRight = 6;
            right.Add(actionScanLabel);

            return actionBar;
        }

        // The avatar name and the scan state. Safe to call before the bar exists.
        internal void UpdateActionBar()
        {
            if (actionBar == null)
                return;
            actionAvatarLabel.text = avatarRoot != null ? avatarRoot.name : projectData != null ? "No avatar" : "No data asset";
            actionAvatarLabel.tooltip = avatarRoot != null ? "Select '" + avatarRoot.name + "' in the Hierarchy."
                : projectData != null ? "No avatar is set. Use Change... to pick one."
                : "Create or pick a data asset in Settings first.";
            if (avatarRoot != null)
                actionAvatarLabel.style.color = StyleKeyword.Null;
            else
                actionAvatarLabel.style.color = ToggleTweakStyle.Grey;

            Color dot = ToggleTweakStyle.Grey;
            string text;
            if (avatarRoot == null)
                text = "";
            else if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                dot = ToggleTweakStyle.Yellow;
                text = "Paused in Play mode";
            }
            else if (scan == null)
                text = "Not scanned";
            else
            {
                dot = ToggleTweakStyle.Green;
                text = CountText.Of(scan.sdkComponents, "PhysBone") + ", " + CountText.Of(scan.sdkColliders, "collider");
            }
            actionDot.style.backgroundColor = dot;
            actionDot.tooltip = text;
            actionScanLabel.text = text;
            DisplayStyle shown = text.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            actionDot.style.display = shown;
            actionScanLabel.style.display = shown;
        }
    }
}
