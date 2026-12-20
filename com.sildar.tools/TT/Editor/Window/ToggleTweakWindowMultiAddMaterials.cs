using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Sildar.ToggleTweak.Editor
{
    // '++ > Materials...' (Bool, Choice and Float cards): opens the Materials window in Add properties mode and turns
    // its result into MaterialProperty rows. Same defaults as the single '+ Material' (On 1, Off 0; a color is On white,
    // Off = the color now). The rows are added by AddActionsFromPicks (duplicates skipped, one Undo step).
    public partial class ToggleTweakWindow
    {
        private static ToggleAction MakeMaterialPropertyAction(string rendererPath, string rendererTypeName, string property)
        {
            return new ToggleAction
            {
                actionType = ToggleActionType.MaterialProperty,
                targetPath = rendererPath,
                rendererTypeName = rendererTypeName,
                materialProperty = property
            };
        }

        private void OpenMaterialsPicker(string toggleId)
        {
            ToggleConfiguration toggle;
            if (!PickerReady(toggleId, out toggle))
                return;
            if (projectData == null)
                return;
            // Asks the card live (Undo or an edit in the main window while the window is open).
            Func<string, string, bool> isAdded = (path, property) =>
            {
                ToggleConfiguration live = FindToggleForMultiAdd(toggleId);
                if (live == null || live.actions == null)
                    return false;
                ToggleAction candidate = MakeMaterialPropertyAction(path, "", property);
                return live.actions.Any(a => a != null && SameAction(a, candidate));
            };
            MaterialsWindow.OpenAdd(projectData, avatarRoot, toggle, isAdded, result => OnMaterialsPicked(toggleId, result), MakePickerValidity());
        }

        private void OnMaterialsPicked(string toggleId, MaterialAddResult result)
        {
            if (result == null)
                return;
            if (this == null || projectData == null || avatarRoot == null)
            {
                ReportNothingAdded(result.rows.Count, 0);
                return;
            }
            var actions = new List<ToggleAction>();
            foreach (MaterialPropertyRow row in result.rows)
            {
                if (row == null || row.pick == null)
                    continue;
                // The renderer must still be on the avatar.
                Renderer renderer = GameObjectToggleBuilder.GetMaterialRenderer(avatarRoot, row.targetPath);
                if (renderer == null)
                    continue;
                ToggleAction action = MakeMaterialPropertyAction(row.targetPath,
                    GameObjectToggleBuilder.GetRendererTypeName(renderer) ?? row.rendererTypeName, row.property);
                MaterialPickValues.ApplyTo(action, row.pick);
                if (row.pick.isColor)
                {
                    // On white / Off = the color the renderer has now (like picking a color in the single row), then the chosen On color.
                    UpdateColorKind(action, true, "");
                    action.onColor = row.pick.onColor;
                }
                actions.Add(action);
            }
            FinishPick(toggleId, result.rows.Count, actions);
        }
    }
}
