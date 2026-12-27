using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Sildar.ToggleTweak.Editor
{
    // The "Setup" section of the Settings tab, the same one in Toggle Tweak and Component Tweak: the avatar, the data file of each
    // tool, "New" (makes the data files that are missing), "Apply with VRC build" and "Duplicate avatar...". A window tells it what it shows and what a pick does (Host).
    internal sealed class SetupBox
    {
        // The window the section is in.
        internal sealed class Host
        {
            public string dialogTitle;
            // The data type of the window's own tool. The other tools' fields show the file the avatar has.
            public Type ownType;
            public Func<GameObject> avatar;
            public Func<ScriptableObject> data;
            // A scene object, or null.
            public Action<GameObject> pickAvatar;
            public Action<ScriptableObject> pickData;
            public Action detect;
            // The button that moves the window's own older data into the fixed place; null when it is there already.
            public Func<Button> moveButton;
        }

        // Toggle Tweak's own part. Not in SetupParts: "Duplicate avatar" copies its data with the avatar's files (AvatarDuplicateFiles).
        private sealed class ToggleTweakPart : SetupPart
        {
            public override string Name { get { return "Toggle Tweak"; } }
            public override Type DataType { get { return typeof(ToggleTweakProjectData); } }
            public override string PlaceFor(GameObject avatar) { return ToggleAssetManager.NewProjectFolder(avatar); }

            public override ScriptableObject Find(GameObject avatar)
            {
                return ToggleAssetManager.FindDataFor<ToggleTweakProjectData>(avatar).FirstOrDefault();
            }

            public override ScriptableObject Create(GameObject avatar)
            {
                return ToggleAssetManager.CreateProjectDataInFolder(PlaceFor(avatar), avatar);
            }

            public override ScriptableObject CopyData(GameObject original, GameObject copy)
            {
                throw new NotSupportedException("AvatarDuplicateFiles copies the Toggle Tweak data.");
            }
        }

        private static readonly SetupPart toggleTweak = new ToggleTweakPart();

        private readonly Host host;
        // The fields are made once and reused by every redraw: a new field would cut off Unity's object picker that is still open on
        // the old one, and the pick was lost (dcain, 2026-11-10).
        private readonly Dictionary<Type, ObjectField> dataFields = new Dictionary<Type, ObjectField>();
        private VisualElement noteIcon;
        private VisualElement noteRow;
        private Label noteText;
        private Toggle applyBeforeBuild;
        private Button duplicate;

        public SetupBox(Host host)
        {
            this.host = host;
            AvatarField = new ObjectField("Avatar") { objectType = typeof(GameObject), allowSceneObjects = true };
            AvatarField.RegisterValueChangedCallback(evt => OnAvatar(evt.newValue as GameObject));
            foreach (SetupPart part in Parts())
            {
                SetupPart picked = part;
                var field = new ObjectField(part.Name) { objectType = part.DataType, allowSceneObjects = false };
                field.RegisterValueChangedCallback(evt => OnData(picked, evt.newValue as ScriptableObject));
                dataFields[part.DataType] = field;
            }
        }

        public ObjectField AvatarField { get; private set; }

        public ObjectField DataField(Type type)
        {
            return dataFields[type];
        }

        // The window's tool name, the title of every dialog here (DialogTitleTests reads this name in the source).
        private string DialogTitle { get { return host.dialogTitle; } }

        // Every tool with a data file, Toggle Tweak first.
        internal static List<SetupPart> Parts()
        {
            var parts = new List<SetupPart> { toggleTweak };
            parts.AddRange(SetupParts.All);
            return parts;
        }

        // ------------------------------------------------------------------ look

        // `status`: the window's own message line under the title, or null.
        public VisualElement Build(VisualElement status)
        {
            VisualElement box = ToggleTweakUi.MakeSettingsSection("Setup", null);
            if (status != null)
                box.Add(status);

            // Detect avatar and New sit right of the field they fill.
            VisualElement avatarRow = FieldRow(AvatarField);
            avatarRow.Add(ToggleTweakUi.WithLucide(ToggleTweakUi.MakeSmallButton("Detect avatar", null, host.detect), "scan-search", "Detect avatar"));
            box.Add(avatarRow);

            foreach (SetupPart part in Parts())
            {
                if (!dataFields.TryGetValue(part.DataType, out ObjectField field))
                    continue;
                VisualElement row = FieldRow(field);
                box.Add(row);
                if (part != toggleTweak)
                    continue;
                noteIcon = ToggleTweakWindow.MakeWarningIcon("");
                row.Add(noteIcon);
                row.Add(ToggleTweakUi.WithLucide(ToggleTweakUi.MakeSmallButton("New", "Makes the data files this avatar does not have yet.", OnNew), "plus", "New"));
                box.Add(BuildNoteRow());
            }

            Button move = host.moveButton();
            if (move != null)
            {
                var moveRow = new VisualElement();
                moveRow.style.flexDirection = FlexDirection.Row;
                moveRow.Add(move);
                box.Add(moveRow);
            }

            // On by default: Build & Publish (and Build & Test) first applies what is not applied yet, like Apply all.
            applyBeforeBuild = ToggleTweakUi.MakeLabeledCheck("Apply with VRC build", BuildApply.Enabled,
                "Applies everything before a VRChat SDK build; a problem stops the build.");
            applyBeforeBuild.RegisterValueChangedCallback(evt => OnApplyWithBuild(evt.newValue));
            duplicate = ToggleTweakUi.WithLucide(ToggleTweakUi.MakeSmallButton("Duplicate avatar...", null, () => DuplicateAvatarWindow.Open(host.avatar()), 12),
                "copy", "Duplicate avatar...");
            var lastRow = new VisualElement();
            ToggleTweakUi.Row(lastRow);
            lastRow.Add(applyBeforeBuild);
            lastRow.Add(duplicate);
            box.Add(lastRow);
            // A deleted avatar or data file: no event reaches both windows for it (an asset has none), so the fields are looked at twice a
            // second, only while the section is shown.
            box.schedule.Execute(RefreshIfDeleted).Every(500);
            Refresh();
            return box;
        }

        private static VisualElement FieldRow(ObjectField field)
        {
            var row = new VisualElement();
            ToggleTweakUi.Row(row);
            ToggleTweakUi.Flex(field, 1, 1);
            field.style.minWidth = 0;
            row.Add(field);
            return row;
        }

        // Only shown when another avatar with cards uses the same files. It stays after New: with empty data next to shared files, Clean up and
        // new toggles would change the other avatar.
        private VisualElement BuildNoteRow()
        {
            noteRow = new VisualElement();
            ToggleTweakUi.Row(noteRow);
            noteRow.style.marginTop = 2;
            noteRow.Add(ToggleTweakWindow.MakeWarningIcon(""));
            noteText = new Label();
            ToggleTweakUi.Flex(noteText, 1, 1);
            noteText.style.minWidth = 0;
            noteText.style.marginLeft = 4;
            noteText.style.whiteSpace = WhiteSpace.Normal;
            noteText.style.color = ToggleTweakStyle.WarningText;
            noteRow.Add(noteText);
            return noteRow;
        }

        // A field that still holds a deleted object says "Missing (...)"; after a redraw it says "None".
        private void RefreshIfDeleted()
        {
            if (IsDeleted(AvatarField.value) || dataFields.Values.Any(f => IsDeleted(f.value)))
                Refresh();
        }

        private static bool IsDeleted(Object shown)
        {
            return !ReferenceEquals(shown, null) && shown == null;
        }

        // Shows the window's avatar and its data files. Nothing is changed.
        public void Refresh()
        {
            if (noteRow == null)
                return;
            GameObject avatar = host.avatar();
            // A deleted object is not null for the field: it would show "Missing".
            AvatarField.SetValueWithoutNotify(avatar != null ? avatar : null);
            ScriptableObject cards = null;
            foreach (SetupPart part in Parts())
            {
                if (!dataFields.TryGetValue(part.DataType, out ObjectField field))
                    continue;
                ScriptableObject data = Shown(part, avatar);
                field.SetValueWithoutNotify(data != null ? data : null);
                if (part == toggleTweak)
                    cards = data;
            }
            applyBeforeBuild.SetValueWithoutNotify(BuildApply.Enabled);
            bool canDuplicate = AvatarDescriptorUtility.GetDescriptor(avatar) != null;
            duplicate.SetEnabled(canDuplicate);
            duplicate.tooltip = canDuplicate ? "" : "Needs an avatar with a VRC Avatar Descriptor.";

            string note = SharedAvatarFiles.SettingsNote(cards as ToggleTweakProjectData, AvatarDescriptorUtility.GetDescriptor(avatar));
            DisplayStyle shown = note != null ? DisplayStyle.Flex : DisplayStyle.None;
            noteIcon.style.display = shown;
            noteRow.style.display = shown;
            noteIcon.tooltip = note ?? "";
            noteText.text = note ?? "";
        }

        private ScriptableObject Shown(SetupPart part, GameObject avatar)
        {
            return part.DataType == host.ownType ? host.data() : part.Find(avatar);
        }

        // ------------------------------------------------------------------ picks

        private void OnApplyWithBuild(bool on)
        {
            BuildApply.Enabled = on;
            AvatarPick.Redraw(this); // the box in the other window shows the same tick
        }

        private void OnAvatar(GameObject chosen)
        {
            if (chosen != null && !AvatarDescriptorUtility.IsSceneObject(chosen))
                // A prefab file: the tools would change the file itself (audit SET-1).
                EditorUtility.DisplayDialog(DialogTitle, "Choose an avatar in the scene (not a prefab asset).", "OK");
            else
                host.pickAvatar(chosen);
            // The window may have kept its avatar, or taken the avatar above the picked object.
            AvatarField.SetValueWithoutNotify(host.avatar());
        }

        private void OnData(SetupPart part, ScriptableObject data)
        {
            if (part.DataType == host.ownType)
            {
                host.pickData(data);
                return;
            }
            // Another tool's file: the window goes to the avatar it belongs to. The file itself is chosen in that tool.
            string problem = OtherDataProblem(part, data, host.avatar(), out GameObject owner);
            if (problem != null)
                EditorUtility.DisplayDialog(DialogTitle, problem, "OK");
            else if (owner != null && owner != host.avatar())
                host.pickAvatar(owner);
            Refresh();
        }

        // Why another tool's file can not be picked here, or null. `owner`: the avatar the file belongs to.
        internal static string OtherDataProblem(SetupPart part, ScriptableObject data, GameObject avatar, out GameObject owner)
        {
            owner = null;
            if (data == null)
                return null;
            using (var serialized = new SerializedObject(data))
                owner = AvatarReference.FromId(serialized.FindProperty("avatarGlobalId")?.stringValue);
            if (owner == null)
                return "'" + data.name + "' belongs to no avatar in the open scenes. To use it for this avatar, pick it in the " + part.Name + " window.";
            ScriptableObject used = part.Find(owner);
            if (used != data)
                return "'" + owner.name + "' uses '" + (used != null ? used.name : "no file") + "', not '" + data.name + "'. To use this one, pick it in the " +
                       part.Name + " window.";
            return null;
        }

        // ------------------------------------------------------------------ New

        private void OnNew()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                // The avatar in Play mode is a copy with another ID: a file made now would lose its avatar.
                EditorUtility.DisplayDialog(DialogTitle, "Leave Play mode first.", "OK");
                return;
            }
            GameObject avatar = host.avatar();
            if (avatar == null)
                avatar = AvatarDescriptorUtility.FindAvatarRoot(Selection.activeGameObject);
            if (avatar == null)
            {
                EditorUtility.DisplayDialog(DialogTitle, "Choose the avatar first (or click Detect avatar).", "OK");
                return;
            }
            if (ToggleAssetManager.AvatarFolderName(avatar) == null)
            {
                EditorUtility.DisplayDialog(DialogTitle, "The avatar has no name that can be used for a folder. Rename the avatar first.", "OK");
                return;
            }
            List<SetupPart> missing = Missing(avatar, host.ownType);
            string text = NewText(avatar, missing);
            if (!EditorUtility.DisplayDialog(DialogTitle, text, missing.Count > 0 ? "Create" : "Use existing", "Cancel"))
                return;
            MakeMissing(avatar, host.ownType);
            ShowNew(avatar);
        }

        // After New: the window goes to its file of this avatar when it shows none of it (a second file of the avatar stays), and the
        // other window shows the new file.
        private void ShowNew(GameObject avatar)
        {
            if (host.data() == null || host.avatar() != avatar)
                host.pickData(Parts().First(p => p.DataType == host.ownType).Find(avatar));
            Refresh();
            AvatarPick.Pick(this, avatar);
        }

        // The tools that have no data file for this avatar yet. Component Tweak also works on an avatar without a Descriptor; Toggle Tweak
        // can do nothing there, so its file is only made from its own window.
        internal static List<SetupPart> Missing(GameObject avatar, Type ownType)
        {
            bool hasDescriptor = AvatarDescriptorUtility.GetDescriptor(avatar) != null;
            return Parts().Where(p => (hasDescriptor || p != toggleTweak || p.DataType == ownType) && p.Find(avatar) == null).ToList();
        }

        // Makes the missing data files and nothing else: an avatar never gets a second one.
        internal static List<ScriptableObject> MakeMissing(GameObject avatar, Type ownType)
        {
            return Missing(avatar, ownType).Select(p => p.Create(avatar)).ToList();
        }

        // The question before New.
        internal static string NewText(GameObject avatar, List<SetupPart> missing)
        {
            var lines = new List<string>();
            foreach (SetupPart part in Parts())
            {
                Object there = part.Find(avatar);
                if (there != null)
                    lines.Add(part.Name + ": keeps " + AssetDatabase.GetAssetPath(there));
                else if (missing.Contains(part))
                    lines.Add(part.Name + ": new in " + part.PlaceFor(avatar));
            }
            return (missing.Count > 0 ? "Create the data files for " + avatar.name + "?\n\n" : avatar.name + " already has its data files:\n\n") +
                   string.Join("\n", lines) + (missing.Count > 0 ? "" : "\n\nUse them? For a second set, duplicate or rename the avatar first.");
        }
    }
}
