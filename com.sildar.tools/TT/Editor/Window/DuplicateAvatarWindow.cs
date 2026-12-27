using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // The window behind "Duplicate avatar..." (SetupBox): the name of the new avatar, what it gets of its own and what stays shared, then
    // the report (Show, links to other avatars, shared add-on menus) or the error. Every rule and every count comes from AvatarDuplicate; opening the window changes nothing.
    internal sealed class DuplicateAvatarWindow : EditorWindow
    {
        // Serialized: an open window comes back after a script reload.
        [SerializeField] private GameObject original;
        [SerializeField] private string newName = "";
        // What the run made; an empty name = not run yet.
        [SerializeField] private AvatarDuplicate.Report report = new AvatarDuplicate.Report();

        private const int LinksShown = 3;

        private AvatarDuplicate.Preview preview;
        // Why the last run made nothing; stays until the name changes.
        private string error;
        private VisualElement details;
        private Label own, shared, warning, message;
        private Button duplicate;
        // The report: both follow whether the new avatar is still there.
        private Button show;
        private Label filesLine;

        public static void Open(GameObject avatar)
        {
            var window = GetWindow<DuplicateAvatarWindow>(true, "Duplicate avatar");
            window.minSize = new Vector2(420, 210);
            // Unity opens it at the size of last time, or far too high.
            window.position = new Rect(window.position.position, new Vector2(440, 280));
            window.StartWith(avatar);
        }

        internal void StartWith(GameObject avatar)
        {
            original = avatar;
            newName = "";
            report = new AvatarDuplicate.Report();
            CreateGUI();
        }

        // The avatar may have changed while another window was in front. Only texts change: a new button would lose the click that
        // brought the window to the front.
        internal void OnFocus()
        {
            if (duplicate != null)
                Refresh();
            ShowAvatarState();
        }

        // Ctrl+Z or a delete takes the new avatar away, Ctrl+Y brings it back.
        internal void OnHierarchyChange()
        {
            ShowAvatarState();
        }

        internal void CreateGUI()
        {
            VisualElement root = rootVisualElement;
            root.Clear();
            ToggleTweakUi.Pad(root, 8);
            duplicate = null;
            show = null;
            error = null;
            // A long text scrolls; the buttons below it stay in view.
            var content = new ScrollView();
            ToggleTweakUi.Flex(content, 0, 1);
            root.Add(content);
            if (report.name.Length > 0)
            {
                BuildReport(content);
                root.Add(Buttons(ToggleTweakUi.MakeSmallButton("Close", null, Close, 0)));
                return;
            }

            content.Add(Line("From", ToggleTweakUi.MakeLabel(original != null ? original.name : "none", wrap: true)));
            var name = new TextField { value = newName };
            name.RegisterValueChangedCallback(evt =>
            {
                newName = evt.newValue;
                error = null;
                ShowState();
            });
            content.Add(Line("Name", name));
            details = new VisualElement();
            details.Add(Line("Own files", own = ToggleTweakUi.MakeLabel("", wrap: true)));
            details.Add(Line("Shared", shared = ToggleTweakUi.MakeLabel("", wrap: true)));
            details.Add(warning = ToggleTweakUi.MakeLabel("", ToggleTweakStyle.WarningText, wrap: true, marginTop: 6));
            content.Add(details);
            content.Add(message = ToggleTweakUi.MakeLabel("", ToggleTweakStyle.WarningText, wrap: true, marginTop: 6));

            duplicate = ToggleTweakUi.MakeSmallButton("Duplicate", null, Duplicate, 0);
            ToggleTweakUi.StyleApplyButton(duplicate);
            root.Add(Buttons(duplicate, ToggleTweakUi.MakeSmallButton("Cancel", null, Close)));
            Refresh();
        }

        private void BuildReport(VisualElement content)
        {
            var done = new VisualElement();
            ToggleTweakUi.Row(done);
            Label title = ToggleTweakUi.MakeLabel("Done: " + report.name, null, FontStyle.Bold, true);
            ToggleTweakUi.Flex(title, 1, 1);
            done.Add(title);
            done.Add(show = ToggleTweakUi.MakeSmallButton("Show", null, () => AssetShow.Show(report.avatar)));
            content.Add(done);

            int links = report.links.Length;
            content.Add(ToggleTweakUi.MakeLabel("Links to other avatars: " + links, links > 0 ? ToggleTweakStyle.WarningText : (Color?)null, wrap: true, marginTop: 6));
            foreach (string link in report.links.Take(LinksShown))
                content.Add(ToggleTweakUi.MakeLabel(link, ToggleTweakStyle.WarningText, wrap: true));
            if (links > LinksShown)
                content.Add(ToggleTweakUi.MakeLabel("and " + (links - LinksShown) + " more", ToggleTweakStyle.WarningText));
            content.Add(ToggleTweakUi.MakeLabel("Add-on menus: " + (report.addOnMenus.Length > 0 ? string.Join(", ", report.addOnMenus) + " (shared)" : "none shared"), wrap: true, marginTop: 4));
            if (report.noCards.Length > 0)
                content.Add(ToggleTweakUi.MakeLabel(report.noCards, wrap: true, marginTop: 4));
            content.Add(filesLine = ToggleTweakUi.MakeLabel("", ToggleTweakStyle.LightGrey, wrap: true, marginTop: 4));
            ShowAvatarState();
        }

        private void ShowAvatarState()
        {
            if (show == null)
                return;
            bool there = report.avatar != null;
            show.SetEnabled(there);
            filesLine.text = (there ? "Ctrl+Z removes the avatar (press it twice after Show), its files stay in '" : "The avatar is not in the scene. Its files are still in '") + report.folder + "'.";
        }

        private void Refresh()
        {
            preview = AvatarDuplicate.Look(original);
            own.text = preview.own;
            shared.text = preview.shared;
            SetText(warning, preview.warning);
            SetShown(details, preview.problem == null);
            ShowState();
        }

        // Why Duplicate is greyed. An empty name says it on the button only.
        private void ShowState()
        {
            string nameProblem = AvatarDuplicate.NameProblem(original, newName);
            bool empty = string.IsNullOrWhiteSpace(newName);
            SetText(message, preview.problem ?? error ?? (empty ? null : nameProblem));
            duplicate.SetEnabled(preview.problem == null && nameProblem == null);
            duplicate.tooltip = preview.problem == null && empty ? nameProblem : "";
        }

        private void Duplicate()
        {
            AvatarDuplicate.Result result = AvatarDuplicate.Run(original, newName);
            if (result.error != null)
            {
                error = result.error;
                Refresh();
                return;
            }
            report = AvatarDuplicate.Describe(result);
            CreateGUI();
            AvatarPick.Pick(this, result.avatar);
        }

        private static void SetText(Label label, string text)
        {
            label.text = text ?? "";
            SetShown(label, !string.IsNullOrEmpty(text));
        }

        private static void SetShown(VisualElement element, bool shown)
        {
            element.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private static VisualElement Line(string title, VisualElement content)
        {
            var row = new VisualElement();
            ToggleTweakUi.Row(row);
            row.style.marginBottom = 4;
            Label label = ToggleTweakUi.MakeLabel(title, ToggleTweakStyle.LightGrey);
            ToggleTweakUi.SizeFixed(label, 70);
            row.Add(label);
            ToggleTweakUi.Flex(content, 1, 1);
            content.style.minWidth = 0;
            row.Add(content);
            return row;
        }

        private static VisualElement Buttons(params Button[] buttons)
        {
            var row = new VisualElement();
            ToggleTweakUi.Row(row);
            row.style.marginTop = 10;
            foreach (Button button in buttons)
                row.Add(button);
            return row;
        }
    }
}
