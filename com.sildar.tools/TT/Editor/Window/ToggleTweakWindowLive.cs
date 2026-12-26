using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // The rows of an opened Reaction card (liveSetup) in the Menus tab, above its action rows (BuildLiveRows): Driven by,
    // Moves, Range, Loses to, Menu switch, Pause and Only while, and the edits they make (one Undo step each); in Play mode
    // the line under Range with the value now and the highest (or lowest) since Play started.
    public partial class ToggleTweakWindow : EditorWindow
    {
        private const float LiveLabelWidth = 72f;

        // The small "Reaction" tag after the name in the card header.
        private static Label MakeLiveTag()
        {
            var tag = new Label("Reaction") { name = "tt-live-tag" };
            tag.style.flexShrink = 0;
            tag.style.alignSelf = Align.Center;
            tag.style.marginLeft = 4;
            tag.style.marginRight = 2;
            tag.style.paddingLeft = 5;
            tag.style.paddingRight = 5;
            tag.style.fontSize = 10;
            tag.style.color = ToggleTweakStyle.LightGrey;
            tag.style.backgroundColor = ToggleTweakStyle.ChipBg;
            ToggleTweakStyle.Round(tag, 3);
            return tag;
        }

        // Nothing picked under "Driven by": only that row. A yes/no value has no Moves and no Range row.
        private VisualElement BuildLiveRows(ToggleConfiguration toggle, LiveCardInfo info)
        {
            var box = new VisualElement();
            box.Add(BuildLiveSourceRow(toggle, info));
            if (!info.picked)
                return box;

            if (info.newBoneName != null)
                box.Add(MakeLiveNote("Apply gives this PhysBone the name \"" + info.newBoneName + "\".", ToggleTweakStyle.LightGrey));
            if (!info.yesNo)
            {
                box.Add(BuildLiveMoveRow(toggle));
                box.Add(BuildLiveRangeRow(toggle));
                box.Add(MakeLiveNowLine(toggle));
            }
            foreach (string note in info.notes)
                box.Add(MakeLiveNote(note, ToggleTweakStyle.NoteText));
            box.Add(BuildLosesToRow(toggle, info));
            if (info.losesToNote != null)
                box.Add(MakeLiveNote(info.losesToNote, ToggleTweakStyle.NoteText));
            box.Add(BuildLiveMenuRow(toggle));
            box.Add(BuildLivePauseRow(toggle));
            box.Add(BuildOnlyWhileRow(toggle, info));
            if (info.onlyWhileNote != null)
                box.Add(MakeLiveNote(info.onlyWhileNote, ToggleTweakStyle.NoteText));
            if (IsAdvancedView(AdvancedKeyOf(toggle)))
            {
                // A card without a menu switch has no parameter of its own: no name field.
                if (!GameObjectToggleBuilder.IsSwitchless(toggle))
                {
                    VisualElement grid = MakeFieldGrid();
                    grid.Add(BuildParameterField(toggle));
                    box.Add(grid);
                }
                box.Add(BuildBoolPreviewRow(toggle));
            }
            return box;
        }

        private static VisualElement MakeLiveRow(string text)
        {
            VisualElement row = MakeFieldGrid();
            Label label = MakeSmallLabel(text, 0f);
            label.style.width = LiveLabelWidth;
            label.style.minWidth = LiveLabelWidth;
            row.Add(label);
            return row;
        }

        // A line under a row, at the left edge of its controls.
        private static Label MakeLiveNote(string text, Color color)
        {
            var note = new Label(text);
            note.style.whiteSpace = WhiteSpace.Normal;
            note.style.color = color;
            note.style.marginLeft = ActionIndent + LiveLabelWidth + 3f;
            note.style.marginTop = 1;
            return note;
        }

        // A dropdown that reports the picked place in the list. "/" would open a sub-menu, so it is drawn as a look-alike.
        private DropdownField MakeLivePopup(string name, List<string> texts, int index, float width, Action<int> picked)
        {
            var popup = new DropdownField(texts.Select(t => t.Replace("/", "\u2215")).ToList(),
                Mathf.Clamp(index, 0, texts.Count - 1)) { name = name };
            popup.style.width = width;
            popup.style.minWidth = 60f;
            popup.style.flexShrink = 1;
            popup.style.marginLeft = 0;
            popup.style.marginRight = 3;
            popup.RegisterValueChangedCallback(evt =>
            {
                // The pick comes from the drop-down's own menu, which takes the mouse-up: the click is over, so the
                // list is drawn again at once (not after the wait for a pointer that never comes up here).
                pointerHeld = false;
                picked(popup.index);
            });
            return popup;
        }

        private VisualElement BuildLiveSourceRow(ToggleConfiguration toggle, LiveCardInfo info)
        {
            LiveReaction live = toggle.live;
            VisualElement row = MakeLiveRow("Driven by");

            bool none = live.source == LiveSource.None;
            var kinds = new List<string> { "PhysBone", "Contact", "VRChat" };
            if (none)
                kinds.Insert(0, "(pick)");
            int first = none ? 1 : 0; // the place of "PhysBone"
            row.Add(MakeLivePopup("tt-live-source", kinds, none ? 0 : (int)live.source - 1, 90f,
                i => PickLiveKind(toggle, (LiveSource)(i - first + 1))));

            if (live.source == LiveSource.PhysBone || live.source == LiveSource.Contact)
            {
                List<LiveSourceItem> items = LiveValues.Find(avatarRoot).Where(i => i.source == live.source).ToList();
                if (items.Count == 0 && !info.picked)
                {
                    row.Add(MakeSmallLabel(live.source == LiveSource.PhysBone ? "No PhysBone on the avatar."
                        : "No Contact Receiver with a parameter on the avatar.", 3f));
                    return row;
                }
                int current = info.item == null ? -1 : items.FindIndex(i => i.component == info.item.component);
                List<string> texts = items.Select(i => i.label).ToList();
                int shift = current < 0 ? 1 : 0;
                if (current < 0)
                    texts.Insert(0, info.picked ? "(gone) " + (live.objectPath.Length == 0 ? live.sourceName : live.objectPath) : "(pick)");
                row.Add(MakeLivePopup("tt-live-object", texts, Mathf.Max(current, 0), 190f, i =>
                {
                    if (i >= shift)
                        PickLiveObject(toggle, items[i - shift]);
                }));

                if (live.source == LiveSource.PhysBone && info.item != null)
                    row.Add(MakeLiveValuePopup(toggle, info.item.values));
                else if (live.source == LiveSource.Contact && info.value != null)
                    row.Add(MakeSmallLabel(info.value.label, 3f));
            }
            else if (live.source == LiveSource.VRChat)
                row.Add(MakeLiveValuePopup(toggle, LiveValues.VrchatValues()));
            return row;
        }

        private DropdownField MakeLiveValuePopup(ToggleConfiguration toggle, IList<LiveValueInfo> values)
        {
            int current = -1;
            for (int i = 0; i < values.Count; i++)
                if (values[i].value == toggle.live.value)
                    current = i;
            List<string> texts = values.Select(v => v.label).ToList();
            int shift = current < 0 ? 1 : 0;
            if (current < 0)
                texts.Insert(0, "(pick)");
            return MakeLivePopup("tt-live-value", texts, Mathf.Max(current, 0), 130f, i =>
            {
                if (i >= shift)
                    PickLiveValue(toggle, values[i - shift]);
            });
        }

        private VisualElement BuildLiveMoveRow(ToggleConfiguration toggle)
        {
            VisualElement row = MakeLiveRow("Moves");
            row.Add(MakeLivePopup("tt-live-move", new List<string> { "Follows the value", "Switches on and off" },
                (int)toggle.live.move, 170f,
                i => EditToggle(toggle, "Toggle Tweak: Change Moves", () => toggle.live.move = (LiveMove)i)));
            return row;
        }

        private VisualElement BuildLiveRangeRow(ToggleConfiguration toggle)
        {
            LiveReaction live = toggle.live;
            bool follow = live.move == LiveMove.Follow;
            VisualElement row = MakeLiveRow("Range");
            row.Add(MakeSmallLabel(follow ? "0% at" : "On at", 0f));
            row.Add(MakeLiveNumber(toggle, "tt-live-start", "Toggle Tweak: Change Range", follow ? live.start : live.onAt, value =>
            {
                if (follow)
                    toggle.live.start = value;
                else
                    toggle.live.onAt = value;
            }));
            row.Add(MakeSmallLabel(follow ? "100% at" : "Off at", 10f));
            row.Add(MakeLiveNumber(toggle, "tt-live-end", "Toggle Tweak: Change Range", follow ? live.end : live.offAt, value =>
            {
                if (follow)
                    toggle.live.end = value;
                else
                    toggle.live.offAt = value;
            }));
            return row;
        }

        private FloatField MakeLiveNumber(ToggleConfiguration toggle, string name, string undoName, float value, Action<float> set)
        {
            var field = new FloatField { value = value, isDelayed = true, name = name };
            SizeFixed(field, ValueWidth);
            RelaxMinWidth(field);
            field.RegisterValueChangedCallback(evt => EditToggle(toggle, undoName, () => set(evt.newValue)));
            return field;
        }

        private VisualElement BuildLosesToRow(ToggleConfiguration toggle, LiveCardInfo info)
        {
            VisualElement row = MakeLiveRow("Loses to");
            string current = toggle.live.losesToLayer;
            Button button = null;
            button = MakeSmallButton((string.IsNullOrEmpty(current) ? "Nothing" : current) + "  \u25BE", null,
                () => MakeLosesToMenu(toggle, info).DropDown(button.worldBound));
            button.name = "tt-live-loses";
            button.style.flexShrink = 1;
            button.style.minWidth = 90f;
            ToggleTweakUi.Ellipsis(button, true);
            row.Add(button);
            return row;
        }

        // Nothing, the layers that change the same things as the card, a line, then all other layers in a sub-menu.
        private GenericMenu MakeLosesToMenu(ToggleConfiguration toggle, LiveCardInfo info)
        {
            string current = toggle.live.losesToLayer ?? "";
            var menu = new GenericMenu();
            menu.AddItem(new GUIContent("Nothing"), current.Length == 0, () => SetLosesTo(toggle, ""));
            foreach (string layer in info.sameLayers)
            {
                string name = layer;
                menu.AddItem(new GUIContent(name.Replace("/", "\u2215")), name == current, () => SetLosesTo(toggle, name));
            }
            menu.AddSeparator("");
            foreach (string layer in info.otherLayers)
            {
                string name = layer;
                menu.AddItem(new GUIContent("All other layers/" + name.Replace("/", "\u2215")), name == current,
                    () => SetLosesTo(toggle, name));
            }
            return menu;
        }

        private void SetLosesTo(ToggleConfiguration toggle, string layer)
        {
            if ((toggle.live.losesToLayer ?? "") != layer)
                EditToggle(toggle, "Toggle Tweak: Change Loses To", () => toggle.live.losesToLayer = layer);
        }

        // The menu switch with its Saved and Synced, and the Advanced button (parameter name, Preview).
        private VisualElement BuildLiveMenuRow(ToggleConfiguration toggle)
        {
            VisualElement row = MakeLiveRow("Menu");
            Toggle menuSwitch = ToggleTweakUi.MakeLabeledCheck("Menu switch", toggle.live.menuSwitch);
            menuSwitch.name = "tt-live-switch";
            menuSwitch.RegisterValueChangedCallback(evt =>
                EditToggle(toggle, "Toggle Tweak: Change Menu Switch", () => toggle.live.menuSwitch = evt.newValue));
            row.Add(menuSwitch);
            if (toggle.live.menuSwitch)
                AddSavedAndSynced(row, toggle);
            Button advanced = MakeAdvancedButton(AdvancedKeyOf(toggle));
            advanced.style.width = 90f;
            advanced.style.minWidth = 90f;
            advanced.style.marginLeft = 12;
            row.Add(advanced);
            return row;
        }

        private VisualElement BuildLivePauseRow(ToggleConfiguration toggle)
        {
            VisualElement row = MakeLiveRow("Pause");
            Toggle pause = ToggleTweakUi.MakeLabeledCheck("While face tracking is on", toggle.live.pauseFaceTracking);
            pause.name = "tt-live-pause";
            pause.RegisterValueChangedCallback(evt =>
                EditToggle(toggle, "Toggle Tweak: Change Pause", () => toggle.live.pauseFaceTracking = evt.newValue));
            row.Add(pause);
            return row;
        }

        // "Only while": (always), or a parameter of the FX with a test that fits its type.
        private VisualElement BuildOnlyWhileRow(ToggleConfiguration toggle, LiveCardInfo info)
        {
            LiveCondition only = toggle.live.onlyWhile;
            string picked = only.parameter ?? "";
            VisualElement row = MakeLiveRow("Only while");

            List<AnimatorControllerParameter> parameters = info.conditions;
            int current = picked.Length == 0 ? 0 : parameters.FindIndex(p => p.name == picked) + 1;
            var texts = new List<string> { "(always)" };
            texts.AddRange(parameters.Select(p => p.name));
            bool gone = picked.Length > 0 && current == 0;
            if (gone)
            {
                current = texts.Count;
                texts.Add("(gone) " + picked);
            }
            row.Add(MakeLivePopup("tt-live-while", texts, current, 150f, i =>
            {
                if (i <= parameters.Count)
                    PickOnlyWhile(toggle, i == 0 ? null : parameters[i - 1]);
            }));
            if (picked.Length == 0 || gone)
                return row;

            bool yesNo = parameters[current - 1].type == AnimatorControllerParameterType.Bool;
            var tests = yesNo ? new List<LiveTest> { LiveTest.IsOn, LiveTest.IsOff } : new List<LiveTest> { LiveTest.Above, LiveTest.Below };
            if (!tests.Contains(only.test))
                tests.Insert(0, only.test); // the type changed since it was picked
            row.Add(MakeLivePopup("tt-live-test", tests.Select(TestText).ToList(), tests.IndexOf(only.test), 90f,
                i => EditToggle(toggle, "Toggle Tweak: Change Only While", () => toggle.live.onlyWhile.test = tests[i])));
            if (only.test == LiveTest.Above || only.test == LiveTest.Below)
                row.Add(MakeLiveNumber(toggle, "tt-live-number", "Toggle Tweak: Change Only While", only.number,
                    value => toggle.live.onlyWhile.number = value));
            return row;
        }

        private static string TestText(LiveTest test)
        {
            return test == LiveTest.IsOn ? "is on" : test == LiveTest.IsOff ? "is off" : test == LiveTest.Above ? "is above" : "is below";
        }

        // ------------------------------------------------------------------ the live number (Play mode)

        // What one value did since Play started. Kept by source and value, not by label: a redraw loses nothing.
        private sealed class LiveReading
        {
            public float now, high, low;
            public bool read;       // high and low hold real numbers
            public string why;      // why it can not be read now, or null
            public Component source;
            public double nextSearch;
        }

        private readonly Dictionary<string, LiveReading> liveReadings = new Dictionary<string, LiveReading>();
        private string liveAvatarName;
        private ToggleTweakProjectData liveProject; // another Avatar Data = other values: the peaks start over

        private static string LiveKey(LiveReaction live)
        {
            return live.source + "|" + live.value + "|" + live.objectPath + "|" + live.sourceName;
        }

        // The line under Range: hidden outside Play mode and until the first read.
        private Label MakeLiveNowLine(ToggleConfiguration toggle)
        {
            Label line = MakeLiveNote("", ToggleTweakStyle.LightGrey);
            line.name = "tt-live-now";
            line.userData = toggle;
            ShowLiveLine(line);
            return line;
        }

        // On every editor update (a redraw would miss a short peak). Every Reaction card is read, opened or not, so
        // "Highest" counts from the start of Play.
        private void TickLiveNumbers()
        {
            TickLiveNumbers(EditorApplication.isPlaying);
        }

        private void TickLiveNumbers(bool playing)
        {
            if (!playing)
            {
                if (liveReadings.Count == 0)
                    return;
                liveReadings.Clear();
            }
            else
            {
                if (avatarRoot != null)
                    liveAvatarName = avatarRoot.name;
                if (projectData == null || projectData.toggles == null)
                    return;
                if (liveProject != projectData)
                {
                    liveReadings.Clear();
                    liveProject = projectData;
                }
                GameObject avatar = null;
                var done = new HashSet<string>();
                foreach (ToggleConfiguration toggle in projectData.toggles)
                {
                    if (toggle == null || !toggle.liveSetup || toggle.live == null || toggle.live.source == LiveSource.None
                        || !done.Add(LiveKey(toggle.live)))
                        continue;
                    if (avatar == null)
                        avatar = LiveValues.RunningAvatar(avatarRoot, liveAvatarName);
                    ReadLiveNumber(toggle.live, avatar);
                }
                if (done.Count == 0)
                    return;
            }
            rootVisualElement.Query<Label>("tt-live-now").ForEach(ShowLiveLine);
        }

        private void ReadLiveNumber(LiveReaction live, GameObject avatar)
        {
            string key = LiveKey(live);
            if (!liveReadings.TryGetValue(key, out LiveReading reading))
                liveReadings[key] = reading = new LiveReading();
            // The component is looked for once, and once a second while it is not there: the search walks the whole avatar.
            if (live.source != LiveSource.VRChat && avatar != null
                && (reading.source == null || !reading.source.transform.IsChildOf(avatar.transform))
                && EditorApplication.timeSinceStartup >= reading.nextSearch)
            {
                reading.source = LiveValues.RunningSource(live, avatar);
                reading.nextSearch = EditorApplication.timeSinceStartup + 1.0;
            }
            if (!LiveValues.TryReadNow(live, reading.source, avatar, out float value, out reading.why))
                return;
            value = LiveValues.Used(live, value); // Turning: the same number for both ways, as the card uses it
            reading.now = value;
            reading.high = reading.read ? Mathf.Max(reading.high, value) : value;
            reading.low = reading.read ? Mathf.Min(reading.low, value) : value;
            reading.read = true;
        }

        private void ShowLiveLine(Label line)
        {
            LiveReaction live = (line.userData as ToggleConfiguration)?.live;
            LiveReading reading = null;
            if (live != null)
                liveReadings.TryGetValue(LiveKey(live), out reading);
            line.style.display = reading == null ? DisplayStyle.None : DisplayStyle.Flex;
            if (reading == null)
                return;
            // A range that runs downwards (falling, crouching) is about the lowest number.
            bool falling = live.move == LiveMove.Follow
                ? LiveValues.Used(live, live.end) < LiveValues.Used(live, live.start) : LiveValues.Used(live, live.onAt) < LiveValues.Used(live, live.offAt);
            string text = reading.why != null ? "Now: can not be read, " + reading.why
                : "Now " + NumberText(reading.now) + (falling ? "    Lowest " + NumberText(reading.low)
                    : "    Highest " + NumberText(reading.high));
            if (line.text != text)
                line.text = text;
        }

        private static string NumberText(float value)
        {
            return value.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture);
        }

        // ------------------------------------------------------------------ the edits

        private void PickLiveKind(ToggleConfiguration toggle, LiveSource source)
        {
            if (toggle.live.source == source)
                return;
            EditToggle(toggle, "Toggle Tweak: Change Driven By", () =>
            {
                toggle.live.source = source;
                toggle.live.objectPath = "";
                toggle.live.sourceName = "";
                toggle.live.value = LiveValue.None;
            });
        }

        // Another PhysBone keeps the picked value when it has it; else its first usable number value, with its ready
        // numbers. Another Contact Receiver is another value: its ready numbers.
        private void PickLiveObject(ToggleConfiguration toggle, LiveSourceItem item)
        {
            EditToggle(toggle, "Toggle Tweak: Change Driven By", () =>
            {
                LiveReaction live = toggle.live;
                if (item.source == LiveSource.Contact)
                {
                    bool same = live.objectPath == item.objectPath && live.sourceName == item.parameter;
                    live.objectPath = item.objectPath;
                    live.sourceName = item.parameter;
                    live.value = LiveValue.None;
                    if (!same)
                        TakeReadyNumbers(live, item.values[0]);
                    return;
                }
                live.objectPath = item.objectPath;
                live.sourceName = item.parameter;
                LiveValueInfo kept = item.Value(live.value);
                if (kept != null && kept.blocked == null)
                    return;
                LiveValueInfo first = item.values.FirstOrDefault(v => !v.yesNo && v.blocked == null)
                                      ?? item.values.FirstOrDefault(v => v.blocked == null) ?? item.values[0];
                live.value = first.value;
                TakeReadyNumbers(live, first);
            });
        }

        private void PickLiveValue(ToggleConfiguration toggle, LiveValueInfo value)
        {
            if (toggle.live.value == value.value)
                return;
            EditToggle(toggle, "Toggle Tweak: Change Driven By", () =>
            {
                toggle.live.value = value.value;
                TakeReadyNumbers(toggle.live, value);
            });
        }

        // A yes/no value has no numbers: the card keeps its own.
        private static void TakeReadyNumbers(LiveReaction live, LiveValueInfo value)
        {
            if (value.yesNo)
                return;
            live.start = value.start;
            live.end = value.end;
            live.onAt = value.onAt;
            live.offAt = value.offAt;
        }

        // A newly picked parameter gets the test that fits its type.
        private void PickOnlyWhile(ToggleConfiguration toggle, AnimatorControllerParameter parameter)
        {
            EditToggle(toggle, "Toggle Tweak: Change Only While", () =>
            {
                LiveCondition only = toggle.live.onlyWhile;
                only.parameter = parameter == null ? "" : parameter.name;
                if (parameter == null)
                    return;
                only.test = parameter.type == AnimatorControllerParameterType.Bool ? LiveTest.IsOn : LiveTest.Above;
                only.number = parameter.type == AnimatorControllerParameterType.Float ? 0.5f : 0f;
            });
        }
    }
}
