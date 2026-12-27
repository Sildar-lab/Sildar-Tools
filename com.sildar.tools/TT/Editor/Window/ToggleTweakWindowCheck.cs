using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.UIElements;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Avatars.ScriptableObjects;

namespace Sildar.ToggleTweak.Editor
{
    // The "Check" tab (pre-upload check): everything to look at before an upload, in one place.
    // It only reads; the buttons open the place where you can fix each problem.
    public partial class ToggleTweakWindow
    {
        private enum CheckLevel { Ok, Info, Warning, Error }

        private class CheckLine
        {
            public CheckLevel level;
            public string text;
            public ToggleConfiguration toggle;
            public ToggleGroup group;
            public string buttonText;
            public string buttonTip;
            public Action button;
            // A Lucide icon in front of buttonText.
            public string buttonIcon;
        }

        private class CheckSection
        {
            public string title;
            public readonly List<CheckLine> lines = new List<CheckLine>();
            // History sections (Recent actions) are information only: their lines never make the section a problem.
            public bool history;
            // A link button on the title row (e.g. "Open Parameters"); never changes the level.
            public string headerButtonText;
            public string headerButtonTip;
            public Action headerButton;
            public CheckLevel Level => history ? CheckLevel.Info : lines.Count == 0 ? CheckLevel.Ok : lines.Max(l => l.level);
        }

        private static Color LevelColor(CheckLevel level)
        {
            switch (level)
            {
                case CheckLevel.Error: return ToggleTweakStyle.LevelError;
                case CheckLevel.Warning: return ToggleTweakStyle.LevelWarning;
                case CheckLevel.Info: return ToggleTweakStyle.LevelInfo;
                default: return ToggleTweakStyle.LevelOk;
            }
        }

        private VisualElement BuildCheckTab()
        {
            VisualElement top;
            var area = MakeTabArea(out top);
            List<CheckSection> shownSections = null;
            string shownSummary = null;
            top.Add(MakeSmallButton("Check again", null, RebuildContent, 0f));
            top.Add(MakeSmallButton("Copy report", null, () => CopyCheckReport(shownSummary, shownSections)));
            area.Add(top);

            if (projectData == null || avatarRoot == null)
            {
                area.Add(MakeEmptyState(projectData == null ? (avatarRoot == null ? "Pick the avatar and Toggle Tweak data in Settings (\"Change...\" in the bar above) first." : "Pick Toggle Tweak data in Settings (\"Change...\" in the bar above) first.") : "Pick the avatar in Settings (\"Change...\" in the bar above) first."));
                if (avatarRoot == null)
                {
                    // Same Detect avatar as in Settings (selection first, then the open scenes).
                    var detectRow = new VisualElement();
                    detectRow.style.flexDirection = FlexDirection.Row;
                    detectRow.style.marginTop = 4;
                    detectRow.Add(ToggleTweakUi.WithLucide(MakeSmallButton("Detect avatar", null, () => { DetectAvatar(); RebuildContent(); }), "scan-search", "Detect avatar"));
                    area.Add(detectRow);
                }
                return area;
            }

            List<CheckSection> sections;
            try
            {
                EditorUtility.DisplayProgressBar("Toggle Tweak", "Checking the avatar...", 0.5f);
                sections = RunChecks();
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }

            int errors = sections.Sum(s => s.lines.Count(l => l.level == CheckLevel.Error));
            int warnings = sections.Sum(s => s.lines.Count(l => l.level == CheckLevel.Warning));
            string summary = errors == 0 && warnings == 0
                ? "Ready to upload: no problems found."
                : CountText(errors, "error", "errors") + ", " + CountText(warnings, "warning", "warnings") + ". Fix errors before upload. Check warnings.";
            var summaryBox = new HelpBox(summary, errors > 0 ? HelpBoxMessageType.Error : warnings > 0 ? HelpBoxMessageType.Warning : HelpBoxMessageType.Info);
            summaryBox.style.marginTop = 4;
            area.Add(summaryBox);

            // The action log is history: it is added after the summary was counted, so it never changes the summary.
            var shown = new List<CheckSection>(sections);
            CheckSection actionLog = BuildActionLogSection();
            if (actionLog != null)
                shown.Add(actionLog);
            shownSections = shown;
            shownSummary = summary;

            var scroll = new ScrollView();
            ToggleTweakUi.Flex(scroll, 1, 1);
            foreach (CheckSection section in shown)
                scroll.Add(BuildCheckSection(section));
            area.Add(scroll);
            return area;
        }

        private VisualElement BuildCheckSection(CheckSection section)
        {
            var box = new Box();
            box.style.marginTop = 6;
            ToggleTweakUi.Pad(box, 3, 6, 4, 6);
            box.style.borderLeftWidth = 4;
            box.style.borderLeftColor = LevelColor(section.Level);

            var header = new Label(section.title + (section.lines.Count == 0 ? "  -  OK" : ""));
            header.style.unityFontStyleAndWeight = FontStyle.Bold;
            if (section.headerButton != null)
            {
                var headerRow = new VisualElement();
                ToggleTweakUi.Row(headerRow);
                // The title takes the free width, so the button sits at the right edge (ADR 2026-11-23, Sildar 2026-11-28).
                ToggleTweakUi.Flex(header, 1, 1);
                headerRow.Add(header);
                headerRow.Add(MakeSmallButton(section.headerButtonText, section.headerButtonTip, section.headerButton));
                box.Add(headerRow);
            }
            else
                box.Add(header);

            foreach (CheckLine line in section.lines)
            {
                var row = new VisualElement();
                ToggleTweakUi.Row(row);
                row.style.marginTop = 2;

                var dot = new VisualElement();
                ToggleTweakUi.Size(dot, 8, 8);
                dot.style.minWidth = 8;
                dot.style.marginRight = 6;
                ToggleTweakStyle.Round(dot, 4);
                dot.style.backgroundColor = LevelColor(line.level);
                row.Add(dot);

                var text = new Label(line.text);
                text.style.whiteSpace = WhiteSpace.Normal;
                ToggleTweakUi.Flex(text, 1, 1);
                row.Add(text);

                if (line.toggle != null || line.group != null)
                {
                    ToggleConfiguration t = line.toggle;
                    ToggleGroup g = line.group;
                    row.Add(ToggleTweakUi.WithLucide(MakeSmallButton("Show", null, () => { checkMode = false; RevealInToggles(t, g); }), "eye", "Show"));
                }
                if (line.button != null)
                {
                    // A Remove / Delete line button is the red trash icon (word in its tooltip); the others keep their word.
                    bool removeLine = line.buttonText.StartsWith("Remove", System.StringComparison.Ordinal) || line.buttonText.StartsWith("Delete", System.StringComparison.Ordinal);
                    Button button = removeLine ? ToggleTweakUi.MakeRedTrashButton(line.buttonText, line.button, 4f)
                                               : MakeSmallButton(line.buttonText, line.buttonTip, line.button);
                    row.Add(line.buttonIcon != null ? ToggleTweakUi.WithLucide(button, line.buttonIcon, line.buttonText) : button);
                }
                box.Add(row);
            }
            return box;
        }

        // Recent actions (newest first). Null when there is no entry yet.
        private static CheckSection BuildActionLogSection()
        {
            List<ActionLogEntry> entries = ActionLog.Read();
            if (entries.Count == 0)
                return null;
            var section = new CheckSection { title = "Recent actions (" + entries.Count + ")", history = true };
            foreach (ActionLogEntry entry in entries)
            {
                CheckLevel level = entry.level == ActionLevel.Error ? CheckLevel.Error : entry.level == ActionLevel.Warning ? CheckLevel.Warning : CheckLevel.Ok;
                section.lines.Add(Line(level, entry.time + "  " + entry.action + ": " + entry.result));
            }
            return section;
        }

        // The report that is on screen, as plain text.
        private static void CopyCheckReport(string summary, List<CheckSection> sections)
        {
            if (sections == null)
                return;
            var text = new System.Text.StringBuilder();
            text.AppendLine(summary);
            foreach (CheckSection section in sections)
            {
                text.AppendLine(section.title + " - " + section.Level);
                foreach (string line in CollapseRepeats(section.lines.Select(l => "  [" + l.level + "] " + l.text)))
                    text.AppendLine(line);
            }
            EditorGUIUtility.systemCopyBuffer = text.ToString();
        }

        // The report lists a line that repeats word for word once, with its count ("(x3)"), in the order it first appears.
        // The window keeps every line: each one belongs to its own toggle and opens it on click.
        internal static List<string> CollapseRepeats(IEnumerable<string> lines)
        {
            var order = new List<string>();
            var counts = new Dictionary<string, int>();
            foreach (string line in lines)
            {
                if (counts.TryGetValue(line, out int n))
                    counts[line] = n + 1;
                else
                {
                    counts[line] = 1;
                    order.Add(line);
                }
            }
            return order.Select(l => counts[l] > 1 ? l + " (x" + counts[l] + ")" : l).ToList();
        }

        private static CheckLine Line(CheckLevel level, string text, ToggleConfiguration toggle = null, ToggleGroup group = null)
        {
            return new CheckLine { level = level, text = text, toggle = toggle, group = group };
        }

        private List<CheckSection> RunChecks()
        {
            var sections = new List<CheckSection>();
            VRCAvatarDescriptor descriptor = AvatarDescriptorUtility.GetDescriptor(avatarRoot);

            sections.Add(CheckAvatarFiles(descriptor, out AnimatorController fx));
            sections.Add(CheckSyncBudget(descriptor));
            // PC and Quest: only shown when another version of this avatar (OtherVersions) is in the open scenes.
            CheckSection platforms = CheckOtherPlatform(descriptor);
            if (platforms != null)
                sections.Add(platforms);
            sections.Add(CheckToggles(fx));
            if (fx != null)
                sections.Add(CheckFxLayers(fx));
            // Combined DBT: shown when the switch is on or a toggle is in the DBT layer.
            if (fx != null && (projectData.combinedDbt || projectData.toggles.Any(t => t != null && t.inDbt)))
                sections.Add(CheckCombinedDbt(fx));
            sections.Add(CheckValidation());
            CheckSection external = CheckExternalToggles();
            if (external != null)
                sections.Add(external);
            sections.Add(CheckMenus(descriptor));
            sections.Add(CheckLeftovers());

            return sections;
        }

        // 1. Avatar files.
        private CheckSection CheckAvatarFiles(VRCAvatarDescriptor descriptor, out AnimatorController fx)
        {
            var files = new CheckSection { title = "Avatar files" };
            fx = null;
            if (descriptor == null)
            {
                files.lines.Add(Line(CheckLevel.Error, "The avatar has no VRC Avatar Descriptor."));
            }
            else
            {
                fx = AvatarDescriptorUtility.GetFxController(descriptor, true);
                if (fx == null)
                    files.lines.Add(Line(CheckLevel.Error, "The avatar has no FX controller that Toggle Tweak can use."));
                if (descriptor.expressionParameters == null)
                    files.lines.Add(Line(CheckLevel.Error, "The avatar has no Expression Parameters asset."));
                if (descriptor.expressionsMenu == null)
                    files.lines.Add(Line(CheckLevel.Error, "The avatar has no Expressions Menu asset."));
                AddNewFilesButton(files.lines, descriptor, fx == null);
                string viewPoint = ViewPointCheck.Problem(descriptor);
                if (viewPoint != null)
                    files.lines.Add(Line(CheckLevel.Warning, viewPoint));
            }
            List<string> baked = BakedAvatarFiles.Find(descriptor, fx);
            if (baked.Count > 0)
                files.lines.Add(Line(CheckLevel.Warning, "Built avatar: " + string.Join(", ", baked) +
                                                         " - Modular Avatar / NDMF build output (Assets/ZZZ_GeneratedAssets). Toggle Tweak only sees what is in " +
                                                         "that output: toggles that Modular Avatar or VRCFury still apply at upload are not in it and cannot be imported. " +
                                                         "If the original avatar (with its components) is in the project, use it instead."));
            // "Assets/Sildar/TT/<avatar> ... 1": a numbered second folder (made by an old "Create new"); the FX may still use its files.
            string root = projectData != null ? (projectData.assetRoot ?? "").TrimEnd('/') : "";
            if (System.Text.RegularExpressions.Regex.IsMatch(root, @" \d+$"))
                files.lines.Add(Line(CheckLevel.Warning, "The data folder '" + root + "' ends with a number: it may be a second copy of another " +
                                                         "project folder. Check that this is the data you use before deleting either folder."));
            return files;
        }

        // "Make new files" on the first line of a file whose slot is empty: it makes all of them. Without a usable FX the FX
        // line is first; it only gets the button when the slot is empty too (not an Override Controller or a default layer).
        private void AddNewFilesButton(List<CheckLine> lines, VRCAvatarDescriptor descriptor, bool fxLine)
        {
            AvatarNewFiles.Missing missing = AvatarNewFiles.Find(descriptor);
            CheckLine line = lines.Skip(fxLine && !missing.fx ? 1 : 0).FirstOrDefault();
            if (!missing.Any || line == null)
                return;
            line.buttonText = "Make new files";
            line.buttonTip = NewFilesTip;
            line.buttonIcon = "plus";
            line.button = () =>
            {
                MakeNewFiles();
                RebuildContent();
            };
        }

        // 2. Sync budget.
        private CheckSection CheckSyncBudget(VRCAvatarDescriptor descriptor)
        {
            var budget = new CheckSection { title = "Sync budget" };
            if (descriptor != null && descriptor.expressionParameters != null)
            {
                GameObjectToggleBuilder.EstimateBudget(projectData, descriptor.expressionParameters, out int now, out int after);
                int max = VRCExpressionParameters.MAX_PARAMETER_COST;
                if (now > max)
                    budget.lines.Add(Line(CheckLevel.Warning, "The avatar uses " + now + " / " + max + " bits. This is above the VRChat limit. Remove synced parameters before upload."));
                else if (after > max)
                    budget.lines.Add(Line(CheckLevel.Warning, "After applying all toggles the avatar would use " + after + " / " + max + " bits. This is above the VRChat limit. Remove synced parameters or toggles."));
                budget.title += "  (" + now + " / " + max + " bits" + (after != now ? ", " + after + " after applying all" : "") + ")";
                budget.headerButtonText = "Open Parameters";
                budget.headerButtonTip = "Open the Parameters tab: every parameter with its cost.";
                budget.headerButton = () =>
                {
                    SelectTab("parameters");
                    RebuildContent();
                };
                if (now > max || after > max)
                {
                    budget.lines.Add(Line(CheckLevel.Info, BudgetDetails(descriptor.expressionParameters).Replace("\n", "  ")));
                    List<KeyValuePair<ToggleConfiguration, int>> fit = GameObjectToggleBuilder.FitBudgetSuggestions(projectData);
                    List<string> fitIds = fit.Select(f => f.Key.Id).ToList();
                    int saving = fit.Sum(f => GameObjectToggleBuilder.FitBudgetSaving(f.Key, f.Value));
                    if (fit.Count > 0 && saving > 0)
                        budget.lines.Add(new CheckLine
                        {
                            level = CheckLevel.Info,
                            text = "Fit budget: " + CountText(fit.Count, "card", "cards") + " could sync with fewer bits (about " + saving + " bits less).",
                            buttonText = "Fit budget...",
                            buttonTip = "Show the cards that can sync with fewer bits; asks before it changes them.",
                            button = () => ConfirmFitBudget(fitIds)
                        });
                }
                AddParameterFindings(budget, descriptor);
            }
            return budget;
        }

        // The suggestions of the open Avatar Data for these card ids (Undo made new card objects since the Check tab was
        // drawn). A card that is gone or no longer fits is skipped. Only the cards the user was shown: never other cards.
        internal static List<KeyValuePair<ToggleConfiguration, int>> LiveFitList(ToggleTweakProjectData project, ICollection<string> ids)
        {
            var wanted = new HashSet<string>(ids ?? new List<string>());
            return GameObjectToggleBuilder.FitBudgetSuggestions(project).Where(f => wanted.Contains(f.Key.Id)).ToList();
        }

        // Shows the suggested widths and sets them on "Use these" (one Undo step). The cards need Apply afterwards.
        private void ConfirmFitBudget(List<string> fitIds)
        {
            List<KeyValuePair<ToggleConfiguration, int>> fit = LiveFitList(projectData, fitIds);
            if (fit.Count == 0)
            {
                ActionLog.Add("Fit budget", "No card needs fewer bits any more.", ActionLevel.Ok);
                RebuildContent();
                return;
            }
            string list = LimitedList(fit.Select(f => f.Key.toggleName + ": " +
                (f.Key.kind == ToggleKind.Slider ? GameObjectToggleBuilder.ClampBits(f.Key.sliderBitWidth) + " -> " + f.Value + " bits"
                                                 : f.Key.choiceBitWidth + " bits -> Auto")), "\n", 25);
            string text = "Use fewer bits for these cards?\n\n" + list + "\n\n" +
                          "Fewer bits means fewer steps (Hue at 4 bits = 16 steps). The cards then need Apply. Ctrl+Z undoes it.";
            if (!EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, FitDialog(text), "Use these", "Cancel"))
                return;
            Undo.RecordObject(projectData, "Toggle Tweak: Fit budget");
            foreach (KeyValuePair<ToggleConfiguration, int> f in fit)
            {
                if (f.Key.kind == ToggleKind.Slider)
                    f.Key.sliderBitWidth = f.Value;
                else
                    f.Key.choiceBitWidth = f.Value;
                f.Key.applied = false;
            }
            MarkDirty();
            ActionLog.Add("Fit budget", "Fewer bits for " + CountText(fit.Count, "card", "cards") + ". Apply them next.", ActionLevel.Ok);
            RebuildList();
            UpdateStatus();
        }

        // 2b. PC and Quest versions: the parameter lists must have the same order and types, and the PhysBones that drive
        // Reaction cards the same names (also on an avatar that only shares the FX).
        private CheckSection CheckOtherPlatform(VRCAvatarDescriptor descriptor)
        {
            if (descriptor == null || descriptor.expressionParameters == null)
                return null;
            List<KeyValuePair<VRCAvatarDescriptor, string>> others = OtherVersions(descriptor,
                AvatarDescriptorUtility.SceneAvatars(), BlueprintIdOf, PlatformOverridesOf);
            var section = new CheckSection { title = "PC and Quest" };
            foreach (VRCAvatarDescriptor version in others.Select(o => o.Key).Concat(SharedAvatarFiles.Find(descriptor).Select(s => s.other)).Distinct())
                foreach (KeyValuePair<ToggleConfiguration, string> line in LiveValues.NameProblems(projectData, avatarRoot, version))
                    section.lines.Add(Line(CheckLevel.Warning, line.Value, line.Key));
            if (others.Count == 0 && section.lines.Count == 0)
                return null;

            foreach (KeyValuePair<VRCAvatarDescriptor, string> found in others)
            {
                VRCAvatarDescriptor other = found.Key;
                string who = "'" + other.gameObject.name + "' " + found.Value;
                if (found.Value == SameBlueprint)
                    section.lines.Add(Line(CheckLevel.Warning, SameBlueprintText(other.gameObject.name)));
                if (other.expressionParameters == null)
                {
                    section.lines.Add(Line(CheckLevel.Warning, who + ", but it has no Expression Parameters asset."));
                    continue;
                }
                List<string> problems = GameObjectToggleBuilder.CompareParameterOrder(descriptor.expressionParameters, other.expressionParameters);
                if (problems.Count == 0)
                    continue;
                section.lines.Add(Line(CheckLevel.Warning,
                    who + ", but its parameter list is different. " +
                    "VRChat matches PC and Quest parameters by order and type, so some toggles will not sync. " +
                    "Use the same Expression Parameters asset on both versions."));
                foreach (string problem in problems.Take(5))
                    section.lines.Add(Line(CheckLevel.Info, "  " + problem));
                if (problems.Count > 5)
                    section.lines.Add(Line(CheckLevel.Info, "  ... and " + (problems.Count - 5) + " more"));
            }
            return section;
        }

        // The other versions of this avatar among the scene avatars, each once, with how it was found: named by this
        // avatar's Per-Platform Overrides, naming this one in its own (both work before the first upload), named together with
        // this one by a third avatar's overrides (Android and iOS of one PC avatar), or only with the same Blueprint ID
        // (SameBlueprint: a PC / Quest pair, or a copy that would replace this avatar when it is uploaded).
        internal static List<KeyValuePair<VRCAvatarDescriptor, string>> OtherVersions(VRCAvatarDescriptor self,
            IEnumerable<VRCAvatarDescriptor> scene, Func<GameObject, string> blueprintId,
            Func<GameObject, List<KeyValuePair<UnityEngine.Object, BuildTarget>>> overridesOf)
        {
            var result = new List<KeyValuePair<VRCAvatarDescriptor, string>>();
            List<VRCAvatarDescriptor> avatars = scene.ToList();
            string blueprint = blueprintId(self.gameObject);
            List<KeyValuePair<UnityEngine.Object, BuildTarget>> mine = overridesOf(self.gameObject);
            foreach (VRCAvatarDescriptor other in avatars)
            {
                if (other == null || other == self)
                    continue;
                string how = null;
                foreach (KeyValuePair<UnityEngine.Object, BuildTarget> named in mine)
                    if (how == null && named.Key == other)
                        how = "is the " + PlatformName(named.Value) + " version of this avatar";
                if (how == null)
                    foreach (KeyValuePair<UnityEngine.Object, BuildTarget> named in overridesOf(other.gameObject))
                        if (how == null && named.Key == self)
                            how = "uses this avatar as its " + PlatformName(named.Value) + " version";
                if (how == null && !string.IsNullOrEmpty(blueprint) && blueprintId(other.gameObject) == blueprint)
                    how = avatars.Any(third => third != null && NamesBoth(overridesOf(third.gameObject), self, other))
                        ? "is another platform version of the same avatar" : SameBlueprint;
                if (how != null)
                    result.Add(new KeyValuePair<VRCAvatarDescriptor, string>(other, how));
            }
            return result;
        }

        private const string SameBlueprint = "has the same Blueprint ID";

        private static bool NamesBoth(List<KeyValuePair<UnityEngine.Object, BuildTarget>> overrides, VRCAvatarDescriptor a, VRCAvatarDescriptor b)
        {
            return overrides.Any(o => o.Key == a) && overrides.Any(o => o.Key == b);
        }

        // Something to check, not an error: a real PC / Quest pair can share the ID without overrides too.
        private static string SameBlueprintText(string otherName)
        {
            return "'" + otherName + "' " + SameBlueprint + ", and neither avatar names the other in its Per-Platform Overrides. " +
                   "Fine for a PC and Quest pair. If one is a copy (Ctrl+D), uploading it replaces the other one on VRChat: " +
                   "detach the copy's Blueprint ID in its Pipeline Manager first.";
        }

        private static string PlatformName(BuildTarget platform)
        {
            if (platform == BuildTarget.StandaloneWindows || platform == BuildTarget.StandaloneWindows64)
                return "PC";
            return platform.ToString(); // "Android", "iOS"
        }

        // The SDK's Per-Platform Overrides of an avatar: the avatars it names, with their platform. Read by name, so an SDK
        // without them (or an avatar with none) gives an empty list.
        internal static List<KeyValuePair<UnityEngine.Object, BuildTarget>> PlatformOverridesOf(GameObject avatar)
        {
            var result = new List<KeyValuePair<UnityEngine.Object, BuildTarget>>();
            Type type = AppDomain.CurrentDomain.GetAssemblies()
                .Select(a => a.GetType("VRC.SDK3A.Editor.PerPlatformOverrides"))
                .FirstOrDefault(t => t != null);
            System.Reflection.MethodInfo get = type != null ? type.GetMethod("GetPlatformOverrides", new[] { typeof(GameObject) }) : null;
            var options = get != null && avatar != null ? get.Invoke(null, new object[] { avatar }) as System.Collections.IEnumerable : null;
            if (options == null)
                return result;
            foreach (object option in options)
            {
                System.Reflection.FieldInfo named = option.GetType().GetField("avatar");
                System.Reflection.FieldInfo platform = option.GetType().GetField("platform");
                var other = named != null ? named.GetValue(option) as UnityEngine.Object : null;
                if (other != null && platform != null)
                    result.Add(new KeyValuePair<UnityEngine.Object, BuildTarget>(other, (BuildTarget)platform.GetValue(option)));
            }
            return result;
        }

        // The Blueprint ID of the Pipeline Manager (read by name, so no extra assembly reference is needed).
        private static string BlueprintIdOf(GameObject avatar)
        {
            if (avatar == null)
                return null;
            foreach (Component component in avatar.GetComponents<Component>())
            {
                if (component == null || component.GetType().Name != "PipelineManager")
                    continue;
                System.Reflection.FieldInfo field = component.GetType().GetField("blueprintId");
                return field != null ? field.GetValue(component) as string : null;
            }
            return null;
        }

        // 3. Toggles.
        private CheckSection CheckToggles(AnimatorController fx)
        {
            var toggles = new CheckSection { title = "All Toggles" };
            var noActions = new List<ToggleConfiguration>();
            foreach (ToggleConfiguration toggle in projectData.toggles.Where(t => t != null))
            {
                switch (GameObjectToggleBuilder.GetStatus(toggle, avatarRoot))
                {
                    case ToggleStatus.NotApplied:
                        toggles.lines.Add(Line(CheckLevel.Warning, "'" + toggle.toggleName + "' is not applied (changes are not on the avatar yet).", toggle));
                        break;
                    case ToggleStatus.MissingFromAvatar:
                        toggles.lines.Add(Line(CheckLevel.Error, "'" + toggle.toggleName + "': its FX layer is missing. Apply again.", toggle));
                        break;
                    case ToggleStatus.InvalidActions:
                        toggles.lines.Add(Line(CheckLevel.Error, "'" + toggle.toggleName + "' has invalid actions. Click Show and fix them.", toggle));
                        break;
                    case ToggleStatus.NoActions:
                        noActions.Add(toggle);
                        break;
                }

                // Choice cards: problems that stop Apply are errors; the rest are worth a look.
                if (GameObjectToggleBuilder.IsChoiceCard(toggle))
                {
                    foreach (string problem in GameObjectToggleBuilder.GetChoiceCardErrors(projectData, toggle))
                        toggles.lines.Add(Line(CheckLevel.Error, "Choice card '" + toggle.toggleName + "': " + problem, toggle));
                    foreach (string note in GameObjectToggleBuilder.GetChoiceCardWarnings(toggle))
                        toggles.lines.Add(Line(note.Contains("'More' page") ? CheckLevel.Info : CheckLevel.Warning,
                            "Choice card '" + toggle.toggleName + "': " + note, toggle));
                }
            }
            AddNoActionLines(toggles, noActions);
            AddClipExtrasLine(toggles);
            if (fx != null)
                foreach (string problem in GameObjectToggleBuilder.FindOutdatedVectorDefaults(projectData, avatarRoot, fx))
                    toggles.lines.Add(Line(CheckLevel.Warning, "Vector defaults: " + problem));

            // Material swaps: a swapped-in material that bakes on upload (Poiyomi) must be locked too.
            var checkedSwaps = new HashSet<Material>();
            foreach (ToggleConfiguration toggle in projectData.toggles.Where(t => t != null && t.actions != null))
            {
                foreach (ToggleAction action in toggle.actions)
                {
                    if (action == null || action.actionType != ToggleActionType.MaterialSwap)
                        continue;
                    foreach (Material material in new[] { action.onMaterial, action.offMaterial })
                    {
                        if (material == null || !checkedSwaps.Add(material))
                            continue;
                        IShaderAdapter adapter = ShaderAdapters.For(material);
                        if (adapter != null && adapter.NeedsAnimatedMark && !adapter.IsLocked(material))
                            toggles.lines.Add(Line(CheckLevel.Warning, "'" + toggle.toggleName + "' swaps in '" + material.name +
                                "' (" + adapter.DisplayName + "). This material is not locked. Lock it before upload.", toggle));
                    }
                }
            }

            // lilToon editor preview note (information only; it works in VRChat).
            var notedMaterials = new HashSet<Material>();
            foreach (ToggleConfiguration toggle in projectData.toggles.Where(t => t != null && t.actions != null))
            {
                foreach (ToggleAction action in toggle.actions)
                {
                    if (action == null || action.actionType != ToggleActionType.MaterialProperty)
                        continue;
                    Renderer renderer = GameObjectToggleBuilder.GetMaterialRenderer(avatarRoot, action.targetPath);
                    if (renderer == null)
                        continue;
                    foreach (Material material in renderer.sharedMaterials)
                    {
                        if (!GameObjectToggleBuilder.IsLilToonHsvgPreviewHidden(material, action.materialProperty) || !notedMaterials.Add(material))
                            continue;
                        toggles.lines.Add(Line(CheckLevel.Info, "'" + toggle.toggleName + "' (" + material.name + "): " +
                                                                GameObjectToggleBuilder.LilToonPreviewNote, toggle));
                    }
                }
            }
            AddPresetLines(toggles);
            AddRuleLines(toggles);
            AddMissingMaterialLines(toggles);
            return toggles;
        }

        // Toggles with no actions yet (for example right after Import Menu). Up to 3: one line each. More: one grouped line.
        // This is the only place in the Check tab for this message (the Validation section skips it). The grouped line, or the
        // first of the single lines, carries "Fill from FX" (FillActionsFromFx: asks first, fills every empty card it finds).
        private void AddNoActionLines(CheckSection section, List<ToggleConfiguration> list)
        {
            var lines = new List<CheckLine>();
            if (list.Count <= 3)
            {
                foreach (ToggleConfiguration toggle in list)
                    lines.Add(Line(CheckLevel.Warning, "'" + (string.IsNullOrWhiteSpace(toggle.toggleName) ? "(no name)" : toggle.toggleName) + "': The toggle has no actions.", toggle));
            }
            else
            {
                List<string> names = list.Select(x => string.IsNullOrWhiteSpace(x.toggleName) ? "(no name)" : x.toggleName).ToList();
                lines.Add(Line(CheckLevel.Warning, list.Count + " toggles have no actions yet\n  " + LimitedList(names, ", ", 5), list[0]));
            }
            if (lines.Count > 0)
            {
                lines[0].buttonText = "Fill from FX";
                lines[0].buttonTip = "Cards with a parameter but no actions get their rows from the FX clips. Shows what it fills and asks first.";
                lines[0].button = FillActionsFromFx;
            }
            section.lines.AddRange(lines);
        }

        // Clip extras (curves no row writes) of all cards: one Info line with "Remove extras" (RemoveExtrasOfAllCards: asks
        // first, one Undo). Imported cards are not counted (the dialog offers them); no line at 0.
        private void AddClipExtrasLine(CheckSection section)
        {
            int extras = 0, cards = 0;
            foreach (GameObjectToggleBuilder.ExtrasCard card in GameObjectToggleBuilder.CardsWithRemovableExtras(projectData.toggles))
            {
                if (card.imported)
                    continue;
                cards++;
                extras += card.extras.Count;
            }
            if (extras == 0)
                return;
            CheckLine line = Line(CheckLevel.Info, CountText(extras, "clip extra", "clip extras") + " on " +
                                                   CountText(cards, "card", "cards") + " (curves no row writes)");
            line.buttonText = "Remove extras";
            line.buttonTip = "Remove the clip extras of all cards. Asks first, one Undo brings everything back. Imported cards are left out unless you choose them in the dialog.";
            line.button = RemoveExtrasOfAllCards;
            section.lines.Add(line);
        }

        // Rules (shown inside "All Toggles"): the same decision as the Rules dot.
        private void AddRuleLines(CheckSection section)
        {
            if (projectData.rules == null || !projectData.rules.Any(r => r != null))
                return;
            RuleReport report;
            string tip;
            CheckLevel state = GetRulesState(out report, out tip);
            if (report.HasProblems)
            {
                foreach (string problem in report.problems)
                    section.lines.Add(Line(CheckLevel.Warning, problem, FindToggleNamedIn(problem)));
            }
            else if (state != CheckLevel.Ok && report.plans.Count > 0)
                section.lines.Add(Line(CheckLevel.Warning, "Rules changed. Press Apply rules."));
        }

        // The toggle that a rule message names, or null.
        private ToggleConfiguration FindToggleNamedIn(string text)
        {
            foreach (ToggleConfiguration toggle in projectData.toggles.Where(t => t != null && !string.IsNullOrEmpty(t.toggleName)))
            {
                string name = GameObjectToggleBuilder.RuleToggleName(toggle);
                if (text.StartsWith(name + " ", StringComparison.Ordinal) || text.Contains(": " + name + " is ") || text.Contains(": " + name + "."))
                    return toggle;
            }
            return null;
        }

        // Material swap actions with an empty material (ToggleTweakMaterialScan).
        private void AddMissingMaterialLines(CheckSection section)
        {
            const string reason = "a Material swap action has an empty material. Choose a material.";
            List<string> names = ToggleTweakMaterialScan.Scan(avatarRoot, projectData).missing.Select(m => m.toggleName).Distinct().ToList();
            if (names.Count > 3)
            {
                section.lines.Add(Line(CheckLevel.Warning, names.Count + " toggles: " + reason + "\n  " + LimitedList(names, ", ", 5)));
                return;
            }
            foreach (string name in names)
            {
                ToggleConfiguration toggle = projectData.toggles.FirstOrDefault(t => t != null && (string.IsNullOrWhiteSpace(t.toggleName) ? "(no name)" : t.toggleName) == name);
                section.lines.Add(Line(CheckLevel.Warning, "'" + name + "': " + reason, toggle));
            }
        }

        // 3b. Presets (shown inside "All Toggles").
        private void AddPresetLines(CheckSection presets)
        {
            foreach (PresetConfiguration preset in projectData.presets.Where(p => p != null))
            {
                string presetLabel = string.IsNullOrWhiteSpace(preset.presetName) ? "(no name)" : preset.presetName;
                List<string> notAppliedTargets;
                foreach (string problem in GameObjectToggleBuilder.GetPresetRowProblems(projectData, preset, out notAppliedTargets))
                    presets.lines.Add(Line(CheckLevel.Error, "Preset '" + presetLabel + "': " + problem));

                if (preset.NeedsApply)
                {
                    presets.lines.Add(Line(CheckLevel.Warning, "Preset '" + presetLabel + "' is not applied (the button is not on the avatar yet)."));
                    continue;
                }

                foreach (string name in notAppliedTargets.Distinct())
                    presets.lines.Add(Line(CheckLevel.Warning, "Preset '" + presetLabel + "' uses '" + name + "', which is not applied. Apply '" + name + "' first."));

                foreach (string problem in GameObjectToggleBuilder.FindPresetAvatarProblems(projectData, preset, avatarRoot))
                    presets.lines.Add(Line(CheckLevel.Error, "Preset '" + presetLabel + "': " + problem));
            }
        }

        // 3c. Combined DBT: counts, folder tree, toggles that stay layers, and what does not match the rules.
        private CheckSection CheckCombinedDbt(AnimatorController fx)
        {
            var dbt = new CheckSection { title = "Combined DBT" };
            // Read only: BuildDbtSyncPlan changes nothing. This is the only place in the Check tab with this message.
            if (projectData.combinedDbt)
            {
                DbtSyncPlan syncPlan = null;
                try
                {
                    syncPlan = GameObjectToggleBuilder.BuildDbtSyncPlan(projectData, avatarRoot);
                }
                catch (Exception e)
                {
                    dbt.lines.Add(Line(CheckLevel.Error, "Could not check if DBT is up to date: " + e.Message));
                }
                if (syncPlan != null && !syncPlan.HasErrors && !syncPlan.IsEmpty)
                {
                    CheckLine outOfDate = Line(CheckLevel.Warning, "DBT is out of date.");
                    outOfDate.buttonText = "Sync DBT";
                    outOfDate.buttonTip = "Bring the DBT layer up to date with the cards. Shows the plan and asks first.";
                    outOfDate.button = () => { SyncDbt(); RebuildContent(); };
                    dbt.lines.Add(outOfDate);
                }
            }
            string layerProblem = GameObjectToggleBuilder.DbtLayerProblem(fx);
            if (layerProblem.Length > 0)
                dbt.lines.Add(Line(CheckLevel.Error, layerProblem));

            List<DbtToggleStatus> status = GameObjectToggleBuilder.GetDbtStatusList(projectData, fx);
            List<DbtToggleStatus> inDbt = status.Where(s => s.isInDbt).ToList();
            // Marked as DBT, but the DBT entry is gone: neither in the DBT nor a layer. Sync DBT clears the mark.
            List<DbtToggleStatus> stale = status.Where(s => s.staleFlag).ToList();
            List<DbtToggleStatus> layers = status.Where(s => !s.isInDbt && !s.staleFlag).ToList();

            dbt.lines.Add(Line(CheckLevel.Info, "In DBT: " + inDbt.Count + ". Own layer: " + layers.Count + ". FX layers saved: " + Math.Max(0, inDbt.Count - 1) +
                                                 "."));

            // The folder tree: one folder per menu, nested like the menus.
            if (inDbt.Count > 0)
            {
                var order = new List<string>();
                var members = new Dictionary<string, List<string>>();
                foreach (DbtToggleStatus s in inDbt)
                {
                    string[] parts = s.folder.Length == 0 ? new string[0] : s.folder.Split(new[] { " / " }, StringSplitOptions.None);
                    for (int depth = 0; depth <= parts.Length; depth++)
                    {
                        string key = string.Join(" / ", parts.Take(depth).ToArray());
                        if (!members.ContainsKey(key))
                        {
                            members[key] = new List<string>();
                            order.Add(key);
                        }
                    }
                    members[s.folder].Add(string.IsNullOrWhiteSpace(s.toggle.toggleName) ? "(no name)" : s.toggle.toggleName);
                }

                const string pad = "\u00A0\u00A0\u00A0\u00A0";
                var tree = new System.Text.StringBuilder("DBT folders:");
                foreach (string key in order)
                {
                    string[] keyParts = key.Length == 0 ? new string[0] : key.Split(new[] { " / " }, StringSplitOptions.None);
                    int depth = keyParts.Length;
                    if (key.Length == 0 && members[key].Count == 0)
                        continue;
                    string headerIndent = string.Concat(Enumerable.Repeat(pad, depth).ToArray());
                    tree.Append("\n" + headerIndent + (key.Length == 0 ? "(no menu)" : keyParts[keyParts.Length - 1]));
                    foreach (string name in members[key])
                        tree.Append("\n" + headerIndent + pad + "- " + name);
                }
                dbt.lines.Add(Line(CheckLevel.Info, tree.ToString()));
            }

            // Toggles that stay layers, with the reason.
            const int layerLimit = 20;
            foreach (DbtToggleStatus s in layers.Take(layerLimit))
            {
                string why = s.shouldBeInDbt ? "it belongs in the DBT (press Sync DBT in Settings)." : s.reason;
                dbt.lines.Add(Line(CheckLevel.Info, "Layer: '" + s.toggle.toggleName + "': " + why, s.toggle));
            }
            if (layers.Count > layerLimit)
                dbt.lines.Add(Line(CheckLevel.Info, "... and " + CountText(layers.Count - layerLimit, "more toggle with its own layer.", "more toggles with their own layer.")));

            // What does not match the rules now (a rule, a preset or a same-property toggle changed after Apply).
            foreach (DbtToggleStatus s in inDbt)
            {
                if (!s.shouldBeInDbt)
                    dbt.lines.Add(Line(CheckLevel.Warning, "'" + s.toggle.toggleName + "' must not be in the DBT: " + s.reason +
                                                           " Press Sync DBT in Settings.", s.toggle));
                ToggleParameterKind kind = GameObjectToggleBuilder.GetKind(projectData, s.toggle);
                foreach (string reader in GameObjectToggleBuilder.FindDbtConditionUsers(fx, s.toggle.parameterName, kind))
                    dbt.lines.Add(Line(CheckLevel.Warning, "The FX layer '" + reader + "' reads '" + s.toggle.parameterName +
                                                           (kind == ToggleParameterKind.Toggle ? "' as a Bool" : "' with Int Equals") +
                                                           ". In the DBT it is a Float, so this condition does not work. Change it to a Float condition.", s.toggle));
            }
            foreach (DbtToggleStatus s in layers)
                if (DbtIndicator.IsOutOfSync(projectData, s.toggle, fx))
                    dbt.lines.Add(Line(CheckLevel.Warning, "'" + s.toggle.toggleName + "' has its own layer, but it belongs in the DBT. Press Sync DBT in Settings.", s.toggle));
            foreach (DbtToggleStatus s in stale)
                dbt.lines.Add(Line(CheckLevel.Warning, "'" + s.toggle.toggleName + "' is marked as DBT, but its DBT entry is gone. " +
                                                       "Press Sync DBT in Settings (it clears the mark), then Apply builds it again.", s.toggle));
            return dbt;
        }

        // 4. Validation (the same issues as in the Toggles tab).
        private CheckSection CheckValidation()
        {
            var validation = new CheckSection { title = "Validation" };
            ValidateProject();
            foreach (IssueEntry entry in issueEntries)
            {
                // "No actions" is shown once, in All Toggles.
                if (entry.toggle != null && entry.text.EndsWith(": The toggle has no actions.", StringComparison.Ordinal))
                    continue;
                CheckLevel level = entry.brokenAction != null ? CheckLevel.Error : CheckLevel.Warning;
                validation.lines.Add(Line(level, entry.text, entry.toggle, entry.group));
            }
            return validation;
        }

        // 5. Menus.
        private CheckSection CheckMenus(VRCAvatarDescriptor descriptor)
        {
            var menus = new CheckSection { title = "Menus" };
            if (descriptor != null && descriptor.expressionsMenu != null)
            {
                var seen = new HashSet<VRCExpressionsMenu>();
                var queue = new Queue<VRCExpressionsMenu>();
                queue.Enqueue(descriptor.expressionsMenu);
                while (queue.Count > 0)
                {
                    VRCExpressionsMenu menu = queue.Dequeue();
                    if (menu == null || !seen.Add(menu) || menu.controls == null)
                        continue;
                    if (menu.controls.Count > VRCExpressionsMenu.MAX_CONTROLS)
                        menus.lines.Add(new CheckLine
                        {
                            level = CheckLevel.Error,
                            text = "The menu '" + menu.name + "' has " + menu.controls.Count + " controls (VRChat allows " + VRCExpressionsMenu.MAX_CONTROLS + "). Move controls to a sub-menu.",
                            buttonText = "Select",
                            buttonTip = "Select this menu in the Project window.",
                            button = () => AssetShow.Show(menu)
                        });
                    // A menu renamed in 0.2.0 or older could show its cards twice (Squishy-cat 37).
                    foreach (KeyValuePair<string, int> twice in GameObjectToggleBuilder.DoubleControls(menu))
                        menus.lines.Add(new CheckLine
                        {
                            level = CheckLevel.Warning,
                            text = "'" + twice.Key + "' is " + twice.Value + " times in the menu '" + menu.name + "'. Delete the extra ones in the menu file.",
                            buttonText = "Select",
                            buttonTip = "Select this menu in the Project window.",
                            button = () => AssetShow.Show(menu)
                        });
                    foreach (VRCExpressionsMenu.Control control in menu.controls)
                    {
                        if (control == null)
                            continue;
                        if (control.type == VRCExpressionsMenu.Control.ControlType.SubMenu)
                        {
                            if (control.subMenu == null)
                                menus.lines.Add(Line(CheckLevel.Warning, "Sub-menu '" + control.name + "' in menu '" + menu.name + "' has no menu file. Choose a menu file."));
                            else
                                queue.Enqueue(control.subMenu);
                        }
                    }
                }
            }
            // Menu file of each group (same check as when a menu file is chosen). Groups without a menu file and the
            // normal 'More' pages are skipped.
            foreach (ToggleGroup group in projectData.groups.Where(g => g != null && g.subMenu != null))
            {
                string problem = GameObjectToggleBuilder.CheckGroupMenu(projectData, avatarRoot, group, group.subMenu);
                if (problem != null && !problem.StartsWith("This menu has 'More' pages", StringComparison.Ordinal))
                    menus.lines.Add(Line(CheckLevel.Warning, "Menu '" + group.groupName + "': " + problem, null, group));
            }
            return menus;
        }

        // 6. Leftovers and unused files.
        private CheckSection CheckLeftovers()
        {
            var leftovers = new CheckSection { title = "Leftovers" };
            CleanScan scan = CleanScanner.Scan(projectData, avatarRoot);
            int layers = scan.items.Count(i => i.category == CleanCategory.Leftovers);
            int ttParameters = scan.items.Count(i => i.category == CleanCategory.ExpressionParameters && i.label.StartsWith(GameObjectToggleBuilder.ParameterPrefix, StringComparison.Ordinal));
            int unusedFiles = scan.items.Count(i => i.category == CleanCategory.ToggleTweakFiles);
            const string OpenTrashTip = "Open the Clean up window with a fresh scan. Nothing is removed until you pick items and clean.";
            Action openClean = () =>
            {
                cleanScan = CleanScanner.Scan(projectData, avatarRoot);
                OpenTrashWindow();
            };
            // Another avatar with the same files: the "leftovers" may be its toggles.
            SharedAvatarFiles.Share share = SharedAvatarFiles.Find(AvatarDescriptorUtility.GetDescriptor(avatarRoot)).FirstOrDefault();
            string shared = share == null ? "" : " Careful: '" + share.Name + "' uses the same " + share.files + ", so this may belong to it.";
            if (layers > 0)
                leftovers.lines.Add(new CheckLine { level = CheckLevel.Warning, text = CountText(layers, "Toggle Tweak FX layer that no toggle uses (it still runs on the avatar).", "Toggle Tweak FX layers that no toggle uses (they still run on the avatar).") + " Use Clean up to clean " + (layers == 1 ? "it" : "them") + "." + shared, buttonText = "Clean up", buttonTip = OpenTrashTip, button = openClean });
            if (ttParameters > 0)
                leftovers.lines.Add(new CheckLine { level = CheckLevel.Warning, text = CountText(ttParameters, "Toggle Tweak parameter that nothing uses (it still uses sync budget).", "Toggle Tweak parameters that nothing uses (they still use sync budget).") + " Use Clean up to clean " + (ttParameters == 1 ? "it" : "them") + "." + shared, buttonText = "Clean up", buttonTip = OpenTrashTip, button = openClean });
            if (unusedFiles > 0)
                leftovers.lines.Add(new CheckLine { level = CheckLevel.Info, text = CountText(unusedFiles, "unused file in the project folder (not uploaded). You can clean it later.", "unused files in the project folder (not uploaded). You can clean them later."), buttonText = "Clean up", buttonTip = OpenTrashTip, button = openClean });
            return leftovers;
        }
    }
}
