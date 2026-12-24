using System.Globalization;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace Sildar.ToggleTweak.Editor
{
    // A text that describes everything that decides the content of the clips of a toggle.
    // Apply saves it in ToggleConfiguration.appliedSignature. Later the Animation tab builds it again:
    // when the two texts differ, the toggle changed after the last Apply. Read only: it changes nothing.
    internal static partial class GameObjectToggleBuilder
    {
        public static string BuildClipSignature(ToggleTweakProjectData project, ToggleConfiguration toggle)
        {
            if (toggle == null)
                return "";

            var sb = new StringBuilder();
            sb.Append("kind=").Append(GetKind(project, toggle));

            if (toggle.radialSteps != null)
                foreach (RadialStep step in toggle.radialSteps)
                    if (step != null && step.clip != null)
                        sb.Append("|S[").Append(SigNum(step.threshold)).Append(';').Append(SigAsset(step.clip)).Append(']');
            if (toggle.actions != null)
            {
                foreach (ToggleAction action in toggle.actions)
                {
                    if (action == null)
                        continue;
                    sb.Append("|A[").Append(BindingKey(action)).Append(';').Append(action.actionType);
                    switch (action.actionType)
                    {
                        case ToggleActionType.BlendShape:
                            sb.Append(';').Append(SigNum(action.onValue)).Append(';').Append(SigNum(action.offValue));
                            break;
                        case ToggleActionType.MaterialProperty:
                            if (action.isColor)
                                sb.Append(";c;").Append(SigColor(action.onColor)).Append(';').Append(SigColor(action.offColor));
                            else
                                sb.Append(';').Append(SigNum(action.onValue)).Append(';').Append(SigNum(action.offValue));
                            break;
                        case ToggleActionType.MaterialSwap:
                            sb.Append(';').Append(SigMaterial(action.onMaterial)).Append(';').Append(SigMaterial(action.offMaterial));
                            break;
                        case ToggleActionType.Transform:
                            sb.Append(';').Append(action.BindingProperty).Append(';')
                              .Append(SigNum(action.onVector.x)).Append(',').Append(SigNum(action.onVector.y)).Append(',').Append(SigNum(action.onVector.z)).Append(';')
                              .Append(SigNum(action.offVector.x)).Append(',').Append(SigNum(action.offVector.y)).Append(',').Append(SigNum(action.offVector.z));
                            break;
                        default:
                            // GameObject and Component: on or off.
                            sb.Append(';').Append(action.activeWhenOn ? '1' : '0');
                            break;
                    }
                    sb.Append(";v=");
                    if (action.HasOptionValues)
                        sb.Append("per:").Append(string.Join(",", action.optionValues.OrderBy(o => o.value)
                            .Select(o => o.value + "=" + SigNum(o.number) + "/" + SigColor(o.color) + "/" + SigNum(o.vector.x) + "," +
                                         SigNum(o.vector.y) + "," + SigNum(o.vector.z) + "/" + SigMaterial(o.material)).ToArray()));
                    else if (action.choiceValues != null)
                        sb.Append(string.Join(",", action.choiceValues));
                    sb.Append(']');
                }
            }

            if (toggle.kind == ToggleKind.Puppet)
            {
                // Positions, axes and the names of the parameters and labels (a choiceZeroKeeps flag is ignored).
                sb.Append("|U[").Append(toggle.puppetAxes).Append(';').Append(string.Join(",", GameObjectToggleBuilder.PuppetParameterNames(toggle).ToArray()));
                if (toggle.choiceOptions != null)
                    foreach (ChoiceOption option in toggle.choiceOptions)
                        if (option != null)
                            sb.Append(';').Append(option.value).Append('=').Append(option.optionName ?? "");
                sb.Append(']');
            }
            else if (toggle.kind == ToggleKind.Choice && toggle.choiceOptions != null)
            {
                sb.Append("|O[");
                foreach (ChoiceOption option in toggle.choiceOptions)
                    if (option != null)
                        sb.Append(option.value).Append(',');
                sb.Append(']');
                // Only when set, so the signatures of older cards stay the same.
                if (toggle.choiceZeroKeeps)
                    sb.Append("|Z");
            }
            if (toggle.liveSetup)
                AppendLive(sb, toggle.live);
            // The parameter name is last, so older saved signatures (without it) can still be compared.
            sb.Append("|P=").Append(toggle.parameterName ?? "");
            return sb.ToString();
        }

        // True if the saved signature differs from the current one. A signature saved before the parameter name
        // was added has no '|P=' part: it is compared without that part.
        public static bool SignatureDiffers(string stored, string current)
        {
            if (stored == current)
                return false;
            if (stored != null && current != null && stored.IndexOf("|P=", System.StringComparison.Ordinal) < 0)
            {
                int cut = current.IndexOf("|P=", System.StringComparison.Ordinal);
                if (cut >= 0)
                    return stored != current.Substring(0, cut);
            }
            return true;
        }

        private static string SigNum(float value)
        {
            return value.ToString("R", CultureInfo.InvariantCulture);
        }

        private static string SigColor(Color color)
        {
            return SigNum(color.r) + "," + SigNum(color.g) + "," + SigNum(color.b) + "," + SigNum(color.a);
        }

        private static string SigAsset(UnityEngine.Object asset)
        {
            string path = asset != null ? AssetDatabase.GetAssetPath(asset) : "";
            return string.IsNullOrEmpty(path) ? (asset != null ? asset.name : "none") : AssetDatabase.AssetPathToGUID(path);
        }

        private static string SigMaterial(Material material)
        {
            if (material == null)
                return "none";
            string path = AssetDatabase.GetAssetPath(material);
            return string.IsNullOrEmpty(path) ? material.name : AssetDatabase.AssetPathToGUID(path) + ":" + material.name;
        }
    }
}
