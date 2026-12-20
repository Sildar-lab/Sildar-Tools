using System;
using Sildar.ToggleTweak.Editor;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ComponentTweak.Editor
{
    // Small helps for new users: the help text of each tab (footer), colour legends, and the "no avatar" box.
    public partial class ComponentTweakWindow
    {
        // The footer text for the open tab.
        private string TabHelp()
        {
            switch (currentTab)
            {
                case "clean":
                    return "Green = safe, yellow = review first, orange = blocked (hover for why). Clean removes the checked rows. Ctrl+Z undoes it.";
                case "colliders":
                    return "Body colliders: one collider per body part. Balance: drop colliders by PhysBone or by collider; Apply all suggestions applies every suggestion. Ctrl+Z undoes any change.";
                case "copy":
                    return "Pick the Avatar to copy onto, then the avatar to copy from. Components go to the object with the same path. Copy does it. Ctrl+Z undoes it.";
                case "shapes":
                    return "Every blendshape of the avatar's meshes, face first. A slider changes the weight in the scene. Ctrl+Z undoes it. Hover the Filter, Compare, Save... and Load... for more.";
                case "settings":
                    return "The avatar, its data asset, and what Component Tweak did (Recent actions, Change history).";
                default:
                    return "Every PhysBone and collider and its cost. Check rows to edit them together; Organize puts the rows in their groups. Ctrl+Z undoes any change.";
            }
        }

        // An empty state: one grey wrapped line that says what to do next (Core has the one copy).
        private static Label MakeEmptyState(string text) => ToggleTweakUi.MakeEmptyState(text);

        // The box shown when no avatar is chosen: what to do (an empty-state line), and a button that opens Settings.
        private VisualElement MakeNoAvatarBox(string text)
        {
            var box = new VisualElement();
            box.Add(MakeEmptyState(text));
            Button open = ToggleTweakUi.MakeSmallButton("Change...", "Choose the avatar in the Settings tab.", () =>
            {
                SwitchTab("settings");
            });
            open.style.alignSelf = Align.FlexStart;
            open.style.marginTop = 4;
            box.Add(open);
            return box;
        }
    }
}
