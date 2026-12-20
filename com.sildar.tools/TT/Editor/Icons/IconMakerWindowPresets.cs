using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // Icon Maker window, style presets: a row under the bar with a Preset dropdown (picking one puts its camera, light and
    // layers on this icon), a name field and "Save preset" (keeps this icon's look under the name, in the avatar's
    // IconRecipes asset). "Make missing" uses a preset for icons that have no recipe yet.
    internal partial class IconMakerWindow
    {
        const string NoPreset = "Pick a preset";

        TextField presetName;

        void BuildPresetRow(VisualElement root)
        {
            IconRecipes saved = IconRecipes.Load(projectFolder, false);
            var names = new List<string> { NoPreset };
            if (saved != null)
                foreach (IconStylePreset p in saved.presets)
                    if (p != null) names.Add(p.name);
            var row = new VisualElement();
            row.style.flexDirection = FlexDirection.Row;
            row.style.alignItems = Align.Center;
            row.style.marginBottom = 2;
            Label label = ToggleTweakUi.MakeSmallLabel("Preset", 0f);
            label.style.width = LabelWidth;
            label.style.flexShrink = 0;
            row.Add(label);
            var pick = new PopupField<string>(names, 0);
            pick.name = "tt-iconmaker-preset";
            pick.tooltip = "A saved look: camera, light and layers. Picking one puts it on this icon.";
            pick.style.flexGrow = 1;
            pick.style.flexShrink = 1;
            pick.style.flexBasis = 0;
            pick.style.marginLeft = 0;
            pick.style.marginRight = 4;
            pick.RegisterValueChangedCallback(evt =>
            {
                if (pick.index <= 0) return;
                ApplyPreset(evt.newValue);
            });
            row.Add(pick);
            presetName = new TextField { value = "" };
            presetName.name = "tt-iconmaker-presetname";
            presetName.tooltip = "Name for the preset. Saving the same name replaces that preset.";
            presetName.style.flexGrow = 1;
            presetName.style.flexShrink = 1;
            presetName.style.flexBasis = 0;
            presetName.style.minWidth = 70;
            presetName.style.marginLeft = 0;
            presetName.style.marginRight = 4;
            row.Add(presetName);
            Button save = ToggleTweakUi.MakeSmallButton("Save preset", "Keep this icon's camera, light and layers under the name.", SavePreset);
            save.name = "tt-iconmaker-presetsave";
            save.style.flexShrink = 0;
            row.Add(save);
            root.Add(row);
        }

        void ApplyPreset(string name)
        {
            IconRecipes saved = IconRecipes.Load(projectFolder, false);
            IconStylePreset preset = saved != null ? saved.presets.Find(p => p != null && p.name == name) : null;
            if (preset == null) return;
            preset.ApplyTo(recipe);
            recipe.EnsurePhoto();
            Build();
            Render();
            SetMessage("Preset \"" + name + "\" applied.");
        }

        void SavePreset()
        {
            // No "/" in a dropdown text: Unity reads it as a sub-menu.
            string name = presetName != null ? presetName.value.Trim().Replace('/', '-') : "";
            if (name.Length == 0)
            {
                SetMessage("Type a name for the preset first.");
                return;
            }
            IconRecipes recipes = IconRecipes.Load(projectFolder, true);
            if (recipes == null)
            {
                SetMessage("Make the Avatar Data first: there is no folder to keep the preset in.");
                return;
            }
            IconStylePreset made = IconStylePreset.From(name, recipe);
            int at = recipes.presets.FindIndex(p => p != null && p.name == name);
            if (at >= 0) recipes.presets[at] = made; else recipes.presets.Add(made);
            EditorUtility.SetDirty(recipes);
            AssetDatabase.SaveAssets();
            Build();
            Render();
            SetMessage("Preset \"" + name + "\" saved.");
        }
    }
}
