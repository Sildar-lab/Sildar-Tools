using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEditor.Animations;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Avatars.ScriptableObjects;

namespace Sildar.ToggleTweak.Editor
{
    // The Check tab lines that come from the Parameters and FX Layers tabs (CheckTabFindings: pure, tested): in Sync budget a
    // type mismatch (warning), synced parameters nothing uses and parameters only the animator has (info); a new "FX layers"
    // section with layers that mix Write Defaults inside (warning, info with VRCFury), on and off layers in one FX (info),
    // flagged layers (info) and parameters nothing sets (info, NeverSetParameters), with "Open FX Layers".
    internal sealed class CheckFinding
    {
        public bool warning;
        public string text;
    }

    internal static class CheckTabFindings
    {
        private const int MaxNames = 6;

        private static string Names(IEnumerable<string> names)
        {
            List<string> list = names.ToList();
            return string.Join(", ", list.Take(MaxNames).ToArray()) + (list.Count > MaxNames ? " and " + (list.Count - MaxNames) + " more" : "");
        }

        public static List<CheckFinding> Parameters(IList<ParameterRow> rows, IDictionary<string, ParameterHint> hints,
            ICollection<string> unused, IList<AnimatorOnlyParameter> animatorOnly)
        {
            var result = new List<CheckFinding>();
            if (hints != null)
                foreach (KeyValuePair<string, ParameterHint> h in hints.Where(h => h.Value != null && h.Value.kind == ParameterHintKind.TypeMismatch))
                    result.Add(new CheckFinding { warning = true, text = h.Key + ": " + h.Value.text });

            List<ParameterRow> wasted = (rows ?? new List<ParameterRow>())
                .Where(r => r.synced && r.bitsNow > 0 && unused != null && unused.Contains(r.name ?? "")).ToList();
            if (wasted.Count > 0)
                result.Add(new CheckFinding
                {
                    text = wasted.Count + (wasted.Count == 1 ? " synced parameter" : " synced parameters") + " that no layer, menu control, PhysBone or contact uses ("
                        + wasted.Sum(r => r.bitsNow) + " bits): " + Names(wasted.Select(r => r.name))
                        + ". OSC and VRCFury may still use them; \"Unsync unused\" or \"Remove unused\" in the Parameters tab frees the bits."
                });

            if (animatorOnly != null && animatorOnly.Count > 0)
                result.Add(new CheckFinding
                {
                    text = animatorOnly.Count + (animatorOnly.Count == 1 ? " parameter a layer reads is" : " parameters a layer reads are")
                        + " not in the Expression Parameters, so they stay local: " + Names(animatorOnly.Select(a => a.name))
                        + ". Fine when a contact, PhysBone or the layer itself sets them; else add them in the Parameters tab."
                });
            return result;
        }

        // Parameters that transitions read and nothing sets (NeverSetParameters): one line each, at most MaxNames.
        public static List<CheckFinding> NeverSet(IList<NeverSetParameter> found)
        {
            List<CheckFinding> result = found.Take(MaxNames).Select(p => new CheckFinding
            {
                text = p.name + (p.driven ? ": only states that can not run set it" : ": nothing on the avatar sets it") + " (stays " + p.value.ToString("0.###", CultureInfo.InvariantCulture) + "). "
                    + p.states + " of " + p.total + (p.total == 1 ? " state" : " states") + " in " + Names(p.layers.Select(l => "\"" + l + "\""))
                    + " may never run. An OSC app can still set it."
            }).ToList();
            if (found.Count > MaxNames)
                result.Add(new CheckFinding { text = "and " + (found.Count - MaxNames) + " more parameters that nothing sets." });
            return result;
        }

        // A slider card imported from a creator's Motion Time clip that has more key positions than the card holds (the card was
        // imported before every position became a point). Only while the creator's layer is still in the FX: after Apply it is gone.
        public static List<CheckFinding> Sliders(IEnumerable<ToggleConfiguration> cards, AnimatorController fx)
        {
            var result = new List<CheckFinding>();
            if (cards == null || fx == null)
                return result;
            foreach (ToggleConfiguration card in cards)
            {
                if (card == null || card.kind != ToggleKind.Slider || string.IsNullOrEmpty(card.importedDriver) ||
                    !card.importedDriver.StartsWith("layer|", System.StringComparison.Ordinal))
                    continue;
                string[] parts = card.importedDriver.Split('|');
                if (parts.Length < 3)
                    continue;
                string parameter = string.Join("|", parts.Skip(2));
                AnimatorControllerLayer layer = fx.layers.FirstOrDefault(l => l.name == parts[1]);
                if (layer == null || layer.stateMachine == null)
                    continue;
                AnimatorState state = MenuImportScanner.AllStates(layer.stateMachine).FirstOrDefault(s => s.timeParameterActive && s.timeParameter == parameter);
                List<float> points = MotionTimePoints.Of(MotionTimePoints.ClipOf(state));
                int held = 2 + (card.radialSteps == null ? 0 : card.radialSteps.Count(s => s != null && s.clip != null));
                if (MotionTimePoints.IsPointList(points) && points.Count > held)
                    result.Add(new CheckFinding
                    {
                        warning = true,
                        text = card.toggleName + ": the creator's clip has " + points.Count + " key positions, the card holds " + held
                            + ". Re-import the slider to get every look as a point."
                    });
            }
            return result;
        }

        public static List<CheckFinding> FxLayers(IList<FxLayerRow> rows, bool vrcFury)
        {
            return FxLayers(rows, vrcFury, null, false);
        }

        // maParts = the Modular Avatar Merge Animators that merge into FX. Their layers count in the Write Defaults lines, except
        // those of a controller with "Match avatar WD" (MA sets them to the avatar's at build: one info line says so).
        public static List<CheckFinding> FxLayers(IList<FxLayerRow> rows, bool vrcFury, IList<MaMergePart> maParts, bool maUnreadable)
        {
            var result = new List<CheckFinding>();
            List<FxLayerRow> list = (rows ?? new List<FxLayerRow>()).Where(r => r != null).ToList();
            int matched = 0;
            foreach (MaMergePart part in maParts ?? new List<MaMergePart>())
            {
                if (part == null)
                    continue;
                if (part.animator.matchAvatarWriteDefaults)
                    matched += part.rows.Count;
                else
                    list.AddRange(part.rows.Where(r => r != null));
            }
            if (maUnreadable)
                result.Add(new CheckFinding
                {
                    warning = true,
                    text = "A Modular Avatar Merge Animator could not be read (another MA version?). What it adds at build is unknown, so "
                        + "\"Remove unused\" and Clean up list no parameters."
                });

            List<FxLayerRow> mixed = list.Where(r => r.writeDefaults == FxWriteDefaults.Mixed).ToList();
            if (mixed.Count > 0)
                result.Add(new CheckFinding
                {
                    warning = !vrcFury,
                    text = mixed.Count + (mixed.Count == 1 ? " layer mixes" : " layers mix") + " Write Defaults on and off inside the layer: "
                        + Names(mixed.Select(r => r.name)) + "."
                        + (vrcFury ? " VRCFury is on this avatar: its Fix Write Defaults can even this out at upload." : " States can jump; the FX Layers tab can set them all on or off.")
                });

            // The combined DBT layer is always on by design: it does not count (audit CHECK-3).
            int on = list.Count(r => r.writeDefaults == FxWriteDefaults.On && r.owner != FxLayerOwner.Dbt);
            int off = list.Count(r => r.writeDefaults == FxWriteDefaults.Off && r.owner != FxLayerOwner.Dbt);
            if (on > 0 && off > 0)
                result.Add(new CheckFinding
                {
                    text = "Write Defaults: " + on + (on == 1 ? " layer" : " layers") + " on, " + off + " off. Toggle Tweak layers follow the avatar's majority; when a creator "
                        + "layer with off leaves a value behind, \"Set all WD on\" in the FX Layers tab evens them out (TT_ copy, Ctrl+Z undoes it)."
                        + (vrcFury ? " VRCFury's Fix Write Defaults can also do it at upload." : "")
                });

            if (matched > 0)
                result.Add(new CheckFinding
                {
                    text = matched + (matched == 1 ? " Modular Avatar layer follows" : " Modular Avatar layers follow")
                        + " the avatar's Write Defaults at build (Match avatar WD), so they are not counted above."
                });

            // Flags are the avatar's own layers only: an MA controller reads parameters that MA adds at build, which would all look undriven.
            List<FxLayerRow> flagged = (rows ?? new List<FxLayerRow>()).Where(r => r != null && r.flags != FxLayerFlags.None).ToList();
            if (flagged.Count > 0)
                result.Add(new CheckFinding
                {
                    text = flagged.Count + (flagged.Count == 1 ? " flagged layer: " : " flagged layers: ")
                        + Names(flagged.Select(r => r.name + " (" + ToggleTweakWindow.FxFlagText(r) + ")")) + "."
                });
            return result;
        }
    }

    public partial class ToggleTweakWindow
    {
        // Sync budget: the Parameters tab findings (same data as the tab).
        private void AddParameterFindings(CheckSection budget, VRCAvatarDescriptor descriptor)
        {
            VRCExpressionParameters asset = descriptor != null ? descriptor.expressionParameters : null;
            if (asset == null)
                return;
            HashSet<string> buildTime = ParameterOwners.BuildTimeNames(avatarRoot);
            List<ParameterRow> rows = ParameterRows.Build(projectData, asset, buildTime, AvatarDescriptorUtility.GetFxController(descriptor, false));
            List<AnimatorController> controllers = CleanScanner.AllControllers(descriptor).ToList();
            Dictionary<string, ParameterHint> hints = ParameterHints.Find(rows, controllers, descriptor.expressionsMenu, avatarRoot, out HashSet<string> foundUnused);
            HashSet<string> unused = controllers.Count > 0 ? foundUnused : new HashSet<string>();
            List<AnimatorOnlyParameter> animatorOnly = ParameterHints.FindAnimatorOnly(controllers, asset, projectData, buildTime, avatarRoot);
            foreach (CheckFinding f in CheckTabFindings.Parameters(rows, hints, unused, animatorOnly))
                budget.lines.Add(Line(f.warning ? CheckLevel.Warning : CheckLevel.Info, f.text));
        }

        // FX layers: the FX Layers tab findings, with a link to the tab.
        private CheckSection CheckFxLayers(AnimatorController fx)
        {
            var section = new CheckSection
            {
                title = "FX layers",
                headerButtonText = "Open FX Layers",
                headerButtonTip = "Open the FX Layers tab: every layer with its Write Defaults and flags.",
                headerButton = () =>
                {
                    SelectTab("fx");
                    RebuildContent();
                }
            };
            foreach (CheckFinding f in CheckTabFindings.Sliders(projectData.toggles, fx))
                section.lines.Add(Line(CheckLevel.Warning, f.text));
            List<MaMergePart> ma = MaBuildParts.Parts(avatarRoot, "FX");
            foreach (CheckFinding f in CheckTabFindings.FxLayers(FxLayerCache.Get(fx, projectData), HasVrcFury(), ma, MaBuildParts.HasUnreadable(avatarRoot)))
                section.lines.Add(Line(f.warning ? CheckLevel.Warning : CheckLevel.Info, f.text));
            foreach (string text in LayerOverwrites.Lines(fx, projectData))
                section.lines.Add(Line(CheckLevel.Info, text));
            List<NeverSetParameter> neverSet = NeverSetParameters.Find(avatarRoot.GetComponent<VRCAvatarDescriptor>(), projectData,
                ParameterOwners.BuildTimeNames(avatarRoot));
            foreach (CheckFinding f in CheckTabFindings.NeverSet(neverSet))
                section.lines.Add(Line(CheckLevel.Info, f.text));
            return section;
        }
    }
}
