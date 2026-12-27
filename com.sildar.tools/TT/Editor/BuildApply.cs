using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Sildar.ToggleTweak.Editor
{
    // What "Apply with VRC build" did for one avatar.
    internal enum BuildApplyStatus
    {
        NoData,         // no avatar, or the avatar has no Toggle Tweak data: nothing to do, the build goes on
        NothingToApply, // everything is applied already: the build goes on
        Applied,        // the pending cards, presets and menus were applied: the build goes on
        Blocked         // something could not be applied: the build must stop (message lists why)
    }

    internal sealed class BuildApplyResult
    {
        public BuildApplyStatus status;
        public string message = "";
        public bool AllowsBuild { get { return status != BuildApplyStatus.Blocked; } }
    }

    // "Apply with VRC build": when the avatar is built (Build & Publish, Build & Test), everything that is not applied yet
    // is applied first, like Apply all, without a window or a confirm dialog. If something cannot be applied the build is
    // stopped, so half-applied data is never uploaded. The hook that calls it is in Sildar.ToggleTweak.BuildHook.
    internal static class BuildApply
    {
        private const string EnabledKey = "ToggleTweak.ApplyBeforeBuild";
        private const int MessageLineLimit = 12;

        // On unless the person switched it off in the Settings tab.
        internal static bool Enabled
        {
            get { return EditorPrefs.GetBool(EnabledKey, true); }
            set { EditorPrefs.SetBool(EnabledKey, value); }
        }

        // The build-stopped dialog (DisplayDialogComplex: 0 = Open Toggle Tweak, 1 = Stop build / Esc, 2 = the third button) lets
        // the person upload without applying, for this build only: the setting is not touched. Only the third button does it, so
        // Esc and the close box still stop the build.
        internal const int OpenToolOption = 0;
        internal const int UploadWithoutApplyingOption = 2;

        internal static bool BlockedDialogAllowsBuild(int dialogOption)
        {
            return dialogOption == UploadWithoutApplyingOption;
        }

        internal static bool BlockedDialogOpensTool(int dialogOption)
        {
            return dialogOption == OpenToolOption;
        }

        // The avatar's own data (the same lookup as the window).
        internal static BuildApplyResult Run(GameObject avatar)
        {
            if (avatar == null)
                return new BuildApplyResult { status = BuildApplyStatus.NoData, message = "No avatar selected." };
            List<ToggleTweakProjectData> own = ToggleAssetManager.FindDataFor<ToggleTweakProjectData>(avatar);
            if (own.Count == 0)
                return new BuildApplyResult { status = BuildApplyStatus.NoData, message = "'" + avatar.name + "' has no Toggle Tweak data." };
            if (own.Count > 1)
                Debug.LogWarning("Toggle Tweak (Apply with VRC build): '" + avatar.name + "' has " + own.Count +
                                 " Toggle Tweak data files. Using '" + own[0].name + "', the first one.");
            return Run(own[0], avatar);
        }

        // Any exception stops the build: an unfinished apply must never be uploaded.
        internal static BuildApplyResult Run(ToggleTweakProjectData project, GameObject avatar)
        {
            if (project == null || avatar == null)
                return new BuildApplyResult { status = BuildApplyStatus.NoData, message = "No Toggle Tweak data." };
            try
            {
                return RunApply(project, avatar);
            }
            catch (System.Exception exception)
            {
                Debug.LogException(exception);
                ActionLog.Add("Apply with VRC build", "Build stopped: " + exception.Message, ActionLevel.Error);
                return Blocked("Apply failed with an error.", new List<string> { exception.Message });
            }
        }

        private static BuildApplyResult RunApply(ToggleTweakProjectData project, GameObject avatar)
        {
            List<ToggleConfiguration> pendingToggles = BatchApply.PendingToggles(project, avatar);
            List<PresetConfiguration> pendingPresets = BatchApply.PendingPresets(project);
            BatchPlan plan = BatchApply.Collect(project, avatar, pendingToggles, pendingPresets, project.groups.Where(g => g != null).ToList());
            if (plan.IsEmpty)
                return new BuildApplyResult { status = BuildApplyStatus.NothingToApply, message = "Everything is applied." };

            if (plan.HasProblems)
            {
                List<string> lines = BatchApply.ProblemLines(plan.toggleProblems.Concat(plan.presetProblems).Concat(plan.menuProblems));
                ActionLog.Add("Apply with VRC build", "Build stopped: " + CountText.Of(lines.Count, "problem") + ".", ActionLevel.Warning);
                return Blocked("Nothing was changed.", lines);
            }

            BatchResult result = BatchApply.Execute(project, avatar, plan, "Toggle Tweak: Apply with VRC build", true);
            if (result.Crashed)
            {
                ActionLog.Add("Apply with VRC build", "Stopped at '" + result.crashedToggle + "'. Nothing was changed.", ActionLevel.Error);
                return Blocked("Apply stopped at '" + result.crashedToggle + "' and was undone: nothing was changed.",
                    new List<string> { result.crashMessage ?? "" });
            }

            List<KeyValuePair<string, string>> failures = result.Failures;
            if (failures.Count > 0)
            {
                ActionLog.Add("Apply with VRC build", CountText.Of(failures.Count, "item") + " could not be applied.", ActionLevel.Error);
                return Blocked("Some items could not be applied. The rest was applied.", BatchApply.ProblemLines(failures));
            }

            int moved = plan.menuMoves.Count + plan.presetMenuMoves.Count;
            string done = "applied " + CountText.Of(plan.members.Count, "toggle") + ", " + CountText.Of(plan.presets.Count, "preset") + ", " + CountText.Of(plan.newMenus.Count, "menu") + (moved > 0 ? ", " + moved + " moved (menu only)" : "");
            ActionLog.Add("Apply with VRC build", "Applied. Toggles: " + plan.members.Count + ", presets: " + plan.presets.Count + ", menus: " + plan.newMenus.Count + (moved > 0 ? ", moved: " + moved : "") + ".", ActionLevel.Ok);
            return new BuildApplyResult { status = BuildApplyStatus.Applied, message = done };
        }

        private static BuildApplyResult Blocked(string head, List<string> lines)
        {
            var text = new System.Text.StringBuilder(head);
            foreach (string line in lines.Take(MessageLineLimit))
                text.Append("\n- ").Append(line);
            if (lines.Count > MessageLineLimit)
                text.Append("\n... and ").Append(lines.Count - MessageLineLimit).Append(" more (see the Console).");
            foreach (string line in lines)
                Debug.LogWarning("Toggle Tweak (Apply with VRC build): " + line);
            return new BuildApplyResult { status = BuildApplyStatus.Blocked, message = text.ToString() };
        }
    }
}
