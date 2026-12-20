using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Sildar.ToggleTweak.Editor
{
    // Material scan of the toggles (ToggleTweakMaterialScan.Scan), read by the Check tab (missing materials). No window UI.

    // A Material swap action that points to an empty material.
    public class MaterialMissing
    {
        public string toggleName;
        public string detail;
    }

    public class MaterialScanResult
    {
        public readonly List<MaterialMissing> missing = new List<MaterialMissing>();
    }

    // Read-only scan: the Material swap actions with an empty On / Off material. It changes nothing.
    public static class ToggleTweakMaterialScan
    {
        public static MaterialScanResult Scan(GameObject root, ToggleTweakProjectData data)
        {
            var result = new MaterialScanResult();
            if (root == null)
                return result;

            if (data != null && data.toggles != null)
            {
                foreach (ToggleConfiguration toggle in data.toggles)
                {
                    if (toggle == null || toggle.actions == null)
                        continue;
                    string toggleName = string.IsNullOrWhiteSpace(toggle.toggleName) ? "(no name)" : toggle.toggleName;
                    foreach (ToggleAction action in toggle.actions)
                    {
                        if (action == null || action.actionType != ToggleActionType.MaterialSwap)
                            continue;
                        for (int i = 0; i < 2; i++)
                        {
                            Material material = i == 0 ? action.onMaterial : action.offMaterial;
                            if (material != null)
                                continue;
                            string side = i == 0 ? "On" : "Off";
                            string detail = "slot " + action.materialSlot + ", " + side + " material is empty";
                            if (!result.missing.Any(m => m.toggleName == toggleName && m.detail == detail))
                                result.missing.Add(new MaterialMissing { toggleName = toggleName, detail = detail });
                        }
                    }
                }
            }
            return result;
        }
    }
}
