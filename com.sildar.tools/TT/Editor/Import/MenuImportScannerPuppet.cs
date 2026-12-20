using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Avatars.ScriptableObjects;

namespace Sildar.ToggleTweak.Editor
{
    // Import Menu scan: a TwoAxis / FourAxis puppet control -> one Puppet card. Moved unchanged from MenuImportScanner.cs.
    internal static partial class MenuImportScanner
    {
        // TwoAxisPuppet / FourAxisPuppet -> one Puppet card (tt-axis-puppets P8). Whatever Toggle Tweak can not take stays in the
        // menu copy as it is, as before.
        private static ImportItem ScanPuppetControl(
            Ctx c, VRCExpressionsMenu.Control control, ImportItem item, VRCExpressionsMenu.Control.ControlType controlType, VRCExpressionsMenu menu)
        {
            int axes = controlType == VRCExpressionsMenu.Control.ControlType.TwoAxisPuppet ? 2 : 4;
            item.type = ImportItemType.Puppet;
            item.kind = ToggleParameterKind.Puppet;
            item.puppetAxes = axes;
            item.keepInCopy = true;
            item.keptAsIs = true;
            for (int i = 0; i < axes; i++)
                item.puppetParameters.Add(control.subParameters != null && i < control.subParameters.Length && control.subParameters[i] != null
                    ? control.subParameters[i].name ?? ""
                    : "");
            item.parameterName = item.puppetParameters[0];
            for (int i = 0; i < 4; i++)
            {
                bool has = control.labels != null && i < control.labels.Length;
                item.puppetLabels.Add(new ImportChoiceOption { value = i + 1, name = has ? control.labels[i].name ?? "" : "", icon = has ? control.labels[i].icon : null });
            }

            if (item.puppetParameters.Any(string.IsNullOrEmpty))
                return Unsupported(item, controlType + ": a parameter is missing. Kept as is in the menu copy.");
            if (item.puppetParameters.Distinct().Count() != axes)
                return Unsupported(item, controlType + ": two axes use the same parameter. Kept as is in the menu copy.");

            foreach (string parameter in item.puppetParameters)
            {
                if (MenuParameterCheck.IsBuiltIn(parameter))
                    return Unsupported(item, "Built-in parameter '" + parameter + "': not imported, kept as is in the menu copy.");
                if (AvatarPartKinds.IsFaceTrackingParameter(parameter))
                    return LeftAsIs(c, item, "Face tracking", c.hasFaceTracking);
                if (c.gestureOnlyParameters.Contains(parameter))
                    return LeftAsIs(c, item, "Gestures", true);
            }

            foreach (string parameter in item.puppetParameters)
            {
                VRCExpressionParameters.Parameter expr = FindExpression(c, parameter) ?? FindSourceExpression(c, parameter);
                if (expr != null && expr.valueType != VRCExpressionParameters.ValueType.Float)
                    return Unsupported(item, "The Expression Parameter '" + parameter + "' is " + expr.valueType + ", but a puppet needs Float. Kept as is in the menu copy.");
            }

            if (c.project.toggles.Any(t => t != null && item.puppetParameters.Any(p =>
                    t.parameterName == p || GameObjectToggleBuilder.PuppetParameterNames(t).Contains(p))))
            {
                item.keepInCopy = false;
                item.keptAsIs = false;
                item.status = ImportStatus.AlreadyInTool;
                item.include = false;
                item.reason = "This control is already a card in Toggle Tweak.";
                return item;
            }

            foreach (string parameter in item.puppetParameters)
                if (c.parameterOwners.TryGetValue(parameter, out KeyValuePair<string, VRCExpressionsMenu> owner))
                    return Unsupported(item, "Same parameter as '" + owner.Key + "' in '" + (owner.Value != null ? owner.Value.name : "") +
                                             "': one card for both. This control stays in the menu copy and works with that card.");
            foreach (string parameter in item.puppetParameters)
                c.parameterOwners[parameter] = new KeyValuePair<string, VRCExpressionsMenu>(item.name, menu);

            item.found.Add("Menu control (" + axes + " axes)");
            VRCExpressionParameters.Parameter first = FindExpression(c, item.parameterName);
            bool fromSource = first == null && FindSourceExpression(c, item.parameterName) != null;
            if (first == null)
                first = FindSourceExpression(c, item.parameterName);
            if (first != null)
            {
                item.found.Add("Expression parameters (Float, " + (first.saved ? "saved" : "not saved") + ")" +
                               (fromSource ? " in the prefab's '" + c.sourceParameters.name + "'" : ""));
                item.saved = first.saved;
                item.synced = first.networkSynced;
            }
            if (item.puppetParameters.Any(p => FindExpression(c, p) == null))
                item.notes.Add("A parameter of this puppet is not in the avatar parameters yet. Apply creates it.");

            // Marked external when a parameter exists in the avatar and no Toggle Tweak item owns it (the rule Apply uses).
            item.parameterExternal = item.puppetParameters.Any(p => IsExternalParameter(c, p));
            foreach (string layer in item.puppetParameters.Select(p => FindLayerUsing(c, p)).Where(l => l != null).Distinct())
                item.warnings.Add("The FX layer '" + layer + "' already uses a parameter of this puppet. " +
                                  "Apply would make a second layer for it. Check the layer before you Apply.");

            item.result = controlType + " -> Puppet (" + axes + " axes)" +
                          (item.parameterExternal ? "; parameter exists in the avatar: marked external" : "");
            item.status = ImportStatus.Complete;
            // Imported as a card (P9): selected, and its control stays in the menu copy where Apply finds it. ReadActions below
            // keeps it as is instead when the creator's layers use the parameters in a way Toggle Tweak can't read.
            item.include = true;
            item.keepInCopy = false;
            item.keptAsIs = false;
            ReadActions(c, item);
            return item;
        }
    }
}
