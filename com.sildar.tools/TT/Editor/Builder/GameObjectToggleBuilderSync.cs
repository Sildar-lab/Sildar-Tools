using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using VRC.SDK3.Avatars.ScriptableObjects;

namespace Sildar.ToggleTweak.Editor
{
    // How a parameter is synced: Bit Width, Lerp Duration and Representation (VRChat SDK 3.10.6 or newer).
    //   Toggle (Bool): always 1 bit. Nothing to set.
    //   Slider (Float): sliderBitWidth bits, Unsigned (0 to 1, so all steps are inside the slider range),
    //                   optional Lerp Duration.
    //   Choice (Int):   the group's bit width (Auto = smallest that fits), Unsigned, no Lerp
    //                   (a Lerp would pass through the other options).
    internal struct SyncSettings
    {
        public int bits;
        public bool unsignedFloat;
        public float lerp; // 0 = off
    }

    internal static partial class GameObjectToggleBuilder
    {
        public const int MinBits = 2;
        public const int MaxBits = 8;
        public const float MaxLerp = 300f;

        public static int ClampBits(int bits)
        {
            if (bits < MinBits || bits > MaxBits)
                return MaxBits;
            return bits;
        }

        // Number of steps a Float parameter has with this many bits.
        public static int StepsOf(int bits)
        {
            return 1 << ClampBits(bits);
        }

        // Largest value an unsigned Int parameter can hold with this many bits.
        public static int MaxIntValue(int bits)
        {
            return (1 << ClampBits(bits)) - 1;
        }

        // Smallest bit width that can hold maxValue (VRChat minimum is 2 bits).
        public static int MinBitsFor(int maxValue)
        {
            int bits = MinBits;
            while (bits < MaxBits && MaxIntValue(bits) < maxValue)
                bits++;
            return bits;
        }

        public static SyncSettings GetSyncSettings(ToggleTweakProjectData project, ToggleConfiguration toggle, ToggleParameterKind kind)
        {
            switch (kind)
            {
                case ToggleParameterKind.Slider:
                    return new SyncSettings
                    {
                        bits = ClampBits(toggle.sliderBitWidth),
                        unsignedFloat = true,
                        lerp = Mathf.Clamp(toggle.lerpDuration, 0f, MaxLerp)
                    };
                case ToggleParameterKind.Puppet:
                    return new SyncSettings { bits = 8, unsignedFloat = false, lerp = 0f };
                case ToggleParameterKind.ChoiceCard:
                    return new SyncSettings
                    {
                        bits = GetCardChoiceBits(toggle),
                        unsignedFloat = false,
                        lerp = 0f
                    };
                default:
                    return new SyncSettings { bits = 1, unsignedFloat = false, lerp = 0f };
            }
        }

        // Bits this parameter costs in the sync budget.
        public static int SyncCost(ToggleParameterKind kind, SyncSettings sync)
        {
            return kind == ToggleParameterKind.Toggle ? 1 : sync.bits;
        }

        // Bits this toggle costs: 0 when the toggle is not synced.
        public static int SyncCostOf(ToggleTweakProjectData project, ToggleConfiguration toggle, ToggleParameterKind kind, SyncSettings sync)
        {
            return !IsSwitchless(toggle) && GetSynced(project, toggle) ? SyncCost(kind, sync) : 0;
        }

        // Cost of an existing parameter (0 when it is not synced).
        private static int ExistingCost(VRCExpressionParameters.Parameter p)
        {
            if (p == null || !p.networkSynced)
                return 0;
            return p.GetBitWidthByType();
        }

        private static float ExistingLerp(VRCExpressionParameters.Parameter p)
        {
            float? lerp = p.GetCustomLerpDuration();
            return lerp.HasValue ? lerp.Value : 0f;
        }

        // True when the existing parameter has different sync settings. Bool parameters never differ.
        public static bool SyncDiffers(VRCExpressionParameters.Parameter p, ToggleParameterKind kind, SyncSettings sync)
        {
            if (p == null || kind == ToggleParameterKind.Toggle)
                return false;

            if (p.GetBitWidthByType() != sync.bits)
                return true;
            if (!Mathf.Approximately(ExistingLerp(p), sync.lerp))
                return true;
            if (kind == ToggleParameterKind.Slider && p.flippedRepresentation != sync.unsignedFloat)
                return true;
            if (kind == ToggleParameterKind.ChoiceCard && p.flippedRepresentation)
                return true;
            return false;
        }

        public static string DescribeSync(ToggleParameterKind kind, SyncSettings sync)
        {
            if (kind == ToggleParameterKind.Toggle)
                return "1 bit";

            string text = sync.bits + " bits";
            if (kind == ToggleParameterKind.Puppet)
                return text + " each (-1 to 1)";
            if (kind == ToggleParameterKind.Slider)
            {
                text += " (" + StepsOf(sync.bits) + " steps, 0 to 1)";
                if (sync.lerp > 0f)
                    text += ", Lerp " + sync.lerp.ToString("0.##") + " s";
            }
            else
            {
                text += " (values 0 to " + MaxIntValue(sync.bits) + ")";
            }
            return text;
        }

        private static string DescribeSyncChange(VRCExpressionParameters.Parameter p, ToggleParameterKind kind, SyncSettings sync)
        {
            var parts = new List<string>();
            if (p.GetBitWidthByType() != sync.bits)
                parts.Add("bits " + p.GetBitWidthByType() + " -> " + sync.bits);
            float oldLerp = ExistingLerp(p);
            if (!Mathf.Approximately(oldLerp, sync.lerp))
                parts.Add("Lerp " + (oldLerp > 0f ? oldLerp.ToString("0.##") + " s" : "off") + " -> " +
                          (sync.lerp > 0f ? sync.lerp.ToString("0.##") + " s" : "off"));
            bool wantFlip = kind == ToggleParameterKind.Slider && sync.unsignedFloat;
            if (p.flippedRepresentation != wantFlip)
                parts.Add(kind == ToggleParameterKind.Slider
                    ? (wantFlip ? "range -1..1 -> 0..1" : "range 0..1 -> -1..1")
                    : "signed -> unsigned");
            return string.Join(", ", parts.ToArray());
        }

        // Writes the sync settings into the parameter. Bool parameters are left unchanged.
        private static void ApplySync(VRCExpressionParameters.Parameter p, ToggleParameterKind kind, SyncSettings sync)
        {
            if (p == null || kind == ToggleParameterKind.Toggle)
                return;

            p.bitWidth = (byte)sync.bits;
            p.flippedRepresentation = kind == ToggleParameterKind.Slider && sync.unsignedFloat;
            p.useCustomLerpDuration = sync.lerp > 0f;
            p.customLerpDuration = sync.lerp;
        }

        // PC and Quest: VRChat matches the parameters of the two versions by their place in the list
        // and their type, not by their name. Returns one line for each place that is different.
        public static List<string> CompareParameterOrder(VRCExpressionParameters first, VRCExpressionParameters second)
        {
            var problems = new List<string>();
            if (first == null || second == null || first == second)
                return problems;

            VRCExpressionParameters.Parameter[] a = first.parameters ?? new VRCExpressionParameters.Parameter[0];
            VRCExpressionParameters.Parameter[] b = second.parameters ?? new VRCExpressionParameters.Parameter[0];
            int count = System.Math.Max(a.Length, b.Length);
            for (int i = 0; i < count; i++)
            {
                string left = DescribeForOrder(i < a.Length ? a[i] : null);
                string right = DescribeForOrder(i < b.Length ? b[i] : null);
                if (left != right)
                    problems.Add("Place " + (i + 1) + ": " + left + " / " + right);
            }
            return problems;
        }

        private static string DescribeForOrder(VRCExpressionParameters.Parameter p)
        {
            if (p == null)
                return "(nothing)";
            return "'" + p.name + "' " + p.valueType + (p.networkSynced ? "" : " not synced");
        }

        // "Fit budget": cards that could sync with fewer bits, with the width suggested (a proposal; nothing changes here).
        // Radials by name (the test avatar fit with Hue 4 and Sat / Brightness 3, dcain 2026-11-10); Choice cards with a fixed width
        // larger than their values need go back to Auto (0). Only synced cards, only when the new width is smaller.
        internal static List<KeyValuePair<ToggleConfiguration, int>> FitBudgetSuggestions(ToggleTweakProjectData project)
        {
            var list = new List<KeyValuePair<ToggleConfiguration, int>>();
            if (project == null || project.toggles == null)
                return list;
            foreach (ToggleConfiguration toggle in project.toggles)
            {
                if (toggle == null || !GetSynced(project, toggle))
                    continue;
                if (toggle.kind == ToggleKind.Slider)
                {
                    string name = ((toggle.toggleName ?? "") + " " + (toggle.parameterName ?? "")).ToLowerInvariant();
                    // dcain 2026-11-11: Hue, Shadow, Booba and Booty 4 bits; Sat, Brightness and Gamma 3 bits.
                    int target = name.Contains("hue") || name.Contains("shadow") || name.Contains("booba") || name.Contains("booty") ? 4
                        : name.Contains("sat") || name.Contains("bright") || name.Contains("gamma") ? 3
                        : 0;
                    if (target > 0 && ClampBits(toggle.sliderBitWidth) > target)
                        list.Add(new KeyValuePair<ToggleConfiguration, int>(toggle, target));
                }
                else if (toggle.kind == ToggleKind.Choice && toggle.choiceBitWidth > 0 &&
                         toggle.choiceBitWidth > MinBitsFor(toggle.MaxChoiceValue()))
                {
                    list.Add(new KeyValuePair<ToggleConfiguration, int>(toggle, 0));
                }
            }
            return list;
        }

        // Bits saved by a suggestion (Choice: Auto = the smallest width that fits).
        internal static int FitBudgetSaving(ToggleConfiguration toggle, int newBits)
        {
            if (toggle.kind == ToggleKind.Slider)
                return ClampBits(toggle.sliderBitWidth) - newBits;
            return toggle.choiceBitWidth - MinBitsFor(toggle.MaxChoiceValue());
        }

        // Sync budget of the avatar now, and after every toggle in the project is applied.
        public static void EstimateBudget(ToggleTweakProjectData project, VRCExpressionParameters parameters, out int now, out int after)
        {
            now = parameters != null ? parameters.CalcTotalCost() : 0;
            after = now;
            if (project == null || parameters == null)
                return;

            var seen = new HashSet<string>();
            foreach (ToggleConfiguration toggle in project.toggles)
            {
                // A card without rows still counts when its clip does the work (imported dissolve cards).
                if (toggle == null || ((toggle.actions == null || toggle.actions.Count == 0) && !HasClipOnlyContent(toggle)))
                    continue;

                // Without a menu switch only an old switch that the next Apply takes changes the budget.
                if (IsSwitchless(toggle) && !SwitchLeaves(project, toggle, parameters))
                    continue;

                ToggleParameterKind kind = GetKind(project, toggle);
                string name = toggle.parameterName;

                // A puppet card owns 2 or 4 Float parameters, each with the cost of one.
                if (IsPuppet(toggle))
                {
                    int one = SyncCostOf(project, toggle, kind, GetSyncSettings(project, toggle, kind));
                    List<string> puppetNames = PuppetParameterNames(toggle);
                    if (puppetNames.Count == 0)
                        after += one * PuppetAxisCount(toggle);
                    else
                        foreach (string puppetName in puppetNames)
                            if (seen.Add(puppetName))
                                after += one - ExistingCost(parameters.FindParameter(puppetName));
                    continue;
                }

                if (string.IsNullOrEmpty(name))
                {
                    // Not on the avatar yet.
                    after += SyncCostOf(project, toggle, kind, GetSyncSettings(project, toggle, kind));
                    continue;
                }

                if (!seen.Add(name))
                    continue;

                VRCExpressionParameters.Parameter existing = parameters.FindParameter(name);
                int newCost = SyncCostOf(project, toggle, kind, GetSyncSettings(project, toggle, kind));
                after += newCost - ExistingCost(existing);
            }
        }
    }
}
