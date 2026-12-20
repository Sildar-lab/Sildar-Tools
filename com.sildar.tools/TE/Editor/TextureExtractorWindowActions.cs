#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using Sildar.ToggleTweak.Editor;

namespace Sildar.TextureExtractor
{
    // The Copy / Move action box of the Texture Scan tab: mode (Copy / Move), output folder and what it gets (parts), the
    // option boxes (one fixed box per mode) and the help, and the Copy / Move button state. Moved out of TextureExtractorWindowExtract.cs (TE-12).
    public partial class TextureExtractorWindow
    {
        private VisualElement MakeActionBox()
        {
            VisualElement box = TeUi.MakeSection("Settings", "How the textures are copied or moved.");
            box.name = "te-action";

            var modeRow = new VisualElement();
            ToggleTweakUi.Row(modeRow);
            modeRow.style.marginTop = 4;
            _copyModeButton = ToggleTweakUi.MakeSmallButton("Copy", "Copy the textures into a folder next to each material. The originals stay.",
                () => SetMode(TransferMode.Copy));
            _moveModeButton = ToggleTweakUi.MakeSmallButton("Move", "Move the textures into a folder next to each material (no undo).",
                () => SetMode(TransferMode.Move), 2f);
            ToggleTweakUi.Flex(_copyModeButton, 1, 1);
            ToggleTweakUi.Flex(_moveModeButton, 1, 1);
            modeRow.Add(_copyModeButton);
            modeRow.Add(_moveModeButton);
            box.Add(modeRow);

            // Output folder: empty = textures go next to each material. Set = everything goes into this folder.
            // Same row as the Mask tab (path + "..." + "Clear"), so a folder made in Explorer and not imported yet still shows.
            VisualElement destRow = MakeOutputFolderRow("te-dest-folder", _destFolder, "next to each material", 0f,
                "Optional output folder. Textures used by two or more materials go into \"" + TextureTransfer.SharedFolderName + "\".",
                PickDestFolder, () => SetDestFolder(""), out _destFolderField);
            destRow.style.marginTop = 4;
            box.Add(destRow);

            // Folders to skip: textures in these folders are never copied or moved (EditorPrefs, this computer only).
            var skipHead = new VisualElement { name = "te-skip-row" };
            ToggleTweakUi.Row(skipHead);
            skipHead.style.marginTop = 4;
            Label skipLabel = ToggleTweakUi.MakeLabel("Folders to skip", null, null, false, 1f, 0f, null, 3f);
            skipLabel.tooltip = "Textures in these folders are never copied or moved. Saved on this computer.";
            skipHead.Add(skipLabel);
            skipHead.Add(TeUi.WithLucide(ToggleTweakUi.MakeSmallButton("+ Add...", "Pick a folder inside Assets to skip.", PickSkipFolder, 4f), "plus", "Add..."));
            box.Add(skipHead);
            _skipList = new VisualElement { name = "te-skip-list" };
            box.Add(_skipList);
            RebuildSkipList();

            // What goes into the output folder. Only visible when a folder is set.
            _partsRow = new VisualElement();
            ToggleTweakUi.Row(_partsRow);
            _partsRow.style.marginTop = 4;
            _partsBoth = ToggleTweakUi.MakeSmallButton("Materials and textures", "Put the materials and their selected textures into the output folder.",
                () => SetParts(TransferParts.Both));
            _partsMaterials = ToggleTweakUi.MakeSmallButton("Materials only", "Only the .mat files go into the output folder. The textures are not touched.",
                () => SetParts(TransferParts.MaterialsOnly), 2f);
            _partsTextures = ToggleTweakUi.MakeSmallButton("Textures only", "Only the selected textures go into the output folder. The materials stay.",
                () => SetParts(TransferParts.TexturesOnly), 2f);
            ToggleTweakUi.Flex(_partsBoth, 1, 1);
            ToggleTweakUi.Flex(_partsMaterials, 1, 1);
            ToggleTweakUi.Flex(_partsTextures, 1, 1);
            _partsRow.Add(_partsBoth);
            _partsRow.Add(_partsMaterials);
            _partsRow.Add(_partsTextures);
            box.Add(_partsRow);

            // One fixed box per mode, each with its own pref; only the box of the current mode is shown.
            _reassignToggle = MakeOptionToggle("te-option-reassign",
                "Assign the copied textures to the material slots (changes the materials)",
                "After copying, each slot points to its copy. Ctrl+Z undoes the slot change; the copied files stay.",
                _reassignAfterCopy, v => _reassignAfterCopy = v);
            box.Add(_reassignToggle);
            _copySharedToggle = MakeOptionToggle("te-option-copy-shared",
                "Copy shared textures instead of moving them (changes the materials)",
                "A shared texture is used by two or more materials in the list. With this on, each material gets its own copy.",
                _copyShared, v => _copyShared = v);
            box.Add(_copySharedToggle);

            _modeHelp = new HelpBox("", HelpBoxMessageType.None);
            _modeHelp.style.marginTop = 2;
            box.Add(_modeHelp);

            // The main action sits in the bottom bar of the window (ADR 2026-11-21).
            _applyButton = new Button(ProcessAll);
            _applyButton.name = "te-apply";
            _applyButton.style.flexShrink = 0;
            ToggleTweakUi.StyleApplyButton(_applyButton);
            _barSlot.Add(_applyButton);
            return box;
        }

        private Toggle MakeOptionToggle(string name, string label, string tooltip, bool value, Action<bool> set)
        {
            var toggle = new Toggle(label) { name = name, tooltip = tooltip };
            toggle.style.marginTop = 4;
            CompactMaskToggle(toggle); // text left of the box (STYLE.md: "Text [x]")
            toggle.SetValueWithoutNotify(value);
            toggle.RegisterValueChangedCallback(evt =>
            {
                set(evt.newValue);
                SavePrefs();
                UpdateActionUi();
            });
            return toggle;
        }

        private VisualElement _partsRow;
        private Button _partsBoth, _partsMaterials, _partsTextures;
        private TextField _destFolderField;

        // "..." of the Extract Output folder: a folder inside Assets. Assets itself is refused: every texture of the project
        // is "already in" it, so all would be skipped (audit EX-2).
        private void PickDestFolder()
        {
            string picked = EditorUtility.OpenFolderPanel("Output folder", string.IsNullOrEmpty(_destFolder) ? "Assets" : _destFolder, "");
            if (string.IsNullOrEmpty(picked)) return;
            string project = System.IO.Path.GetFullPath(Application.dataPath + "/..").Replace('\\', '/');
            string folder = MaskFolderInAssets(project, picked);
            if (folder == null || folder == "Assets")
            {
                SetMessage("Pick a folder inside Assets (not Assets itself).", ToggleTweakStyle.WarningText);
                return;
            }
            SetDestFolder(folder);
        }

        private VisualElement _skipList;

        // One row per skipped folder: path at the left, red "x" at the right.
        private void RebuildSkipList()
        {
            if (_skipList == null) return;
            _skipList.Clear();
            foreach (string folder in new List<string>(TextureScanner.IgnoredFolders))
            {
                string path = folder;
                var row = new VisualElement();
                ToggleTweakUi.Row(row);
                row.style.marginTop = 2;
                row.style.marginLeft = 8;
                Label name = ToggleTweakUi.MakeLabel(path, ToggleTweakStyle.LightGrey, null, true, 1f, 0f, null, 3f);
                name.tooltip = path;
                row.Add(name);
                row.Add(ToggleTweakUi.MakeSmallRemoveButton("Do not skip " + path + " any more.", () => RemoveSkipFolder(path), 4f, 3f, "te"));
                _skipList.Add(row);
            }
        }

        // "+ Add..." of Folders to skip: a folder inside Assets (Assets itself would skip every texture).
        private void PickSkipFolder()
        {
            string picked = EditorUtility.OpenFolderPanel("Folder to skip", "Assets", "");
            if (string.IsNullOrEmpty(picked)) return;
            string project = System.IO.Path.GetFullPath(Application.dataPath + "/..").Replace('\\', '/');
            AddSkipFolder(MaskFolderInAssets(project, picked));
        }

        internal void AddSkipFolder(string folder)
        {
            if (string.IsNullOrEmpty(folder) || folder == "Assets")
            {
                SetMessage("Pick a folder inside Assets (not Assets itself).", ToggleTweakStyle.WarningText);
                return;
            }
            var list = new List<string>(TextureScanner.IgnoredFolders);
            if (list.Exists(f => f.Equals(folder, StringComparison.OrdinalIgnoreCase)))
            {
                SetMessage(folder + " is already in the list.", ToggleTweakStyle.LightGrey);
                return;
            }
            list.Add(folder);
            ApplySkipFolders(list, "Skipping " + folder + ".");
        }

        internal void RemoveSkipFolder(string folder)
        {
            var list = new List<string>(TextureScanner.IgnoredFolders);
            if (list.RemoveAll(f => f.Equals(folder, StringComparison.OrdinalIgnoreCase)) == 0) return;
            ApplySkipFolders(list, "Not skipping " + folder + " any more.");
        }

        // The list changed: save it and read the materials again, so the cards show what is skipped now.
        private void ApplySkipFolders(List<string> list, string message)
        {
            TextureScanner.SetIgnoredFolders(list);
            RebuildSkipList();
            RescanAll(true);
            SetMessage(message, ToggleTweakStyle.OkText);
        }

        private void SetDestFolder(string folder)
        {
            _destFolder = folder ?? "";
            if (_destFolderField != null) _destFolderField.SetValueWithoutNotify(_destFolder);
            SavePrefs();
            UpdateActionUi();
            BuildCards(); // The "Target:" line of each card changes.
            SetMessage(_destFolder.Length == 0 ? "Output folder: next to each material." : "Output folder: " + _destFolder + ".",
                _destFolder.Length == 0 ? ToggleTweakStyle.LightGrey : ToggleTweakStyle.OkText);
        }

        private void SetParts(TransferParts parts)
        {
            _parts = parts;
            SavePrefs();
            UpdateActionUi();
        }

        private void SetMode(TransferMode mode)
        {
            _mode = mode;
            SavePrefs();
            UpdateActionUi();
        }

        private void UpdateActionUi()
        {
            if (_applyButton == null) return;
            bool copy = _mode == TransferMode.Copy;
            StyleModeButton(_copyModeButton, copy);
            StyleModeButton(_moveModeButton, !copy);

            _reassignToggle.SetValueWithoutNotify(_reassignAfterCopy);
            _copySharedToggle.SetValueWithoutNotify(_copyShared);

            bool toFolder = !string.IsNullOrEmpty(_destFolder);
            _partsRow.style.display = toFolder ? DisplayStyle.Flex : DisplayStyle.None;
            StyleModeButton(_partsBoth, _parts == TransferParts.Both);
            StyleModeButton(_partsMaterials, _parts == TransferParts.MaterialsOnly);
            StyleModeButton(_partsTextures, _parts == TransferParts.TexturesOnly);
            // With an output folder "copy shared" does not apply (shared textures go to one shared folder).
            // "Assign the copies" applies only to textures-only copies (a copied material already uses its copies).
            bool showReassign = copy && (!toFolder || _parts == TransferParts.TexturesOnly);
            bool showCopyShared = !copy && !toFolder;
            _reassignToggle.style.display = showReassign ? DisplayStyle.Flex : DisplayStyle.None;
            _copySharedToggle.style.display = showCopyShared ? DisplayStyle.Flex : DisplayStyle.None;
            if (toFolder)
            {
                string noun = _parts == TransferParts.MaterialsOnly ? "Materials"
                    : _parts == TransferParts.TexturesOnly ? "Textures" : "Materials and Textures";
                _modeHelp.style.display = DisplayStyle.Flex;
                _modeHelp.text = FolderModeHelp(copy, _parts, _reassignAfterCopy);
                _applyButton.text = (copy ? "Copy " : "Move ") + noun;
                _applyButton.tooltip = "Put the " + noun.ToLowerInvariant() + " of the list into " + _destFolder + ".";
                UpdateSelectionUi();
                return;
            }

            _modeHelp.style.display = copy ? DisplayStyle.None : DisplayStyle.Flex;
            _modeHelp.text = "A shared texture is used by two or more materials in the list. " +
                (_copyShared
                    ? "Each material gets its own copy, and its slot is assigned to that copy. The original file stays where it is. "
                    : "It moves to the folder of the first material only. ") +
                "Unity Undo cannot revert a move. Use a backup or version control.";

            _applyButton.text = copy ? "Copy Selected Textures" : "Move Selected Textures";
            _applyButton.tooltip = copy
                ? "Copy the selected textures into the folder next to each material."
                : "Move the selected textures into the folder next to each material. Ctrl+Z cannot undo this.";
            UpdateSelectionUi();
        }

        // The help box of "Into output folder": one sentence on what the mode does, plus the undo warning for a move. The
        // details (subfolders, the shared folder, skipped names, locked materials) are in the confirm dialog (ProcessAll).
        internal static string FolderModeHelp(bool copy, TransferParts parts, bool reassign)
        {
            string help;
            if (parts == TransferParts.MaterialsOnly)
                help = copy ? "Copies the materials into the output folder; the copies keep the original textures."
                            : "Moves the materials into the output folder.";
            else if (parts == TransferParts.TexturesOnly)
                help = copy ? "Copies the selected textures into the output folder" +
                              (reassign ? " and assigns the copies to the material slots." : "; the materials keep their slots.")
                            : "Moves the selected textures into the output folder; the materials keep their slots.";
            else
                help = copy ? "Copies the materials and their selected textures into the output folder; the originals stay."
                            : "Moves the materials and their selected textures into the output folder.";
            if (!copy) help += " Unity Undo cannot revert a move. Use a backup or version control.";
            return help;
        }

        private static void StyleModeButton(Button button, bool pressed)
        {
            if (pressed)
            {
                ToggleTweakStyle.StyleColorBold(button, ToggleTweakStyle.AdvancedButtonOpenBg, Color.white);
            }
            else
            {
                button.style.backgroundColor = StyleKeyword.Null;
                button.style.color = StyleKeyword.Null;
                button.style.unityFontStyleAndWeight = StyleKeyword.Null;
            }
        }
    }
}
#endif
