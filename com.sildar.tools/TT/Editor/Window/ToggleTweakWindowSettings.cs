using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Avatars.ScriptableObjects;

namespace Sildar.ToggleTweak.Editor
{
    // The Settings tab: the avatar, the Avatar Data asset and the avatar files (FX controller, parameters, menu) with "Make TT copies" and "Make new files".
    public partial class ToggleTweakWindow
    {
        private ObjectField fxFileField;
        private ObjectField parametersFileField;
        private ObjectField menuFileField;
        private Button makeCopiesButton;
        private Button newFilesButton;
        private Label newFilesText;
        private VisualElement baseLayerWarning;
        // The warning that another avatar shares the files: the icon left of New and the line under it.
        private VisualElement sharedFilesIcon;
        private VisualElement sharedFilesRow;
        private Label sharedFilesText;

        private enum AvatarFileKind
        {
            Fx,
            Parameters,
            Menu
        }

        // Without an avatar or without Avatar Data the Settings tab opens by itself.
        private void OpenSettingIfNeeded()
        {
            if (projectData == null || avatarRoot == null)
                SelectTab("setting");
        }

        private void ClearSettingFields()
        {
            // avatarField and dataField stay: they are reused (see BuildAvatarAndDataBox).
            fxFileField = null;
            parametersFileField = null;
            menuFileField = null;
            makeCopiesButton = null;
            newFilesButton = null;
            newFilesText = null;
            baseLayerWarning = null;
            sharedFilesIcon = null;
            sharedFilesRow = null;
            sharedFilesText = null;
            dbtSyncLabel = null;
            dbtSyncDot = null;
            dbtListBox = null;
            dbtToggle = null;
        }

        private VisualElement BuildSettingTab()
        {
            // No top row: Detect avatar sits next to the Avatar field in Setup.
            VisualElement area = MakeTabArea(out _);

            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            ToggleTweakUi.Flex(scroll, 1, 1);
            scroll.Add(BuildAvatarAndDataBox());
            scroll.Add(BuildAvatarFilesBox());
            scroll.Add(BuildToolsBox());
            scroll.Add(BuildDbtBox());
            area.Add(scroll);

            RefreshAvatarFiles();
            return area;
        }

        // One section of the Settings tab (the shared helper is in ToggleTweakUi).
        private static VisualElement MakeSettingsSection(string title, string tooltip, out Label titleLabel)
            => ToggleTweakUi.MakeSettingsSection(title, tooltip, out titleLabel);

        private static VisualElement MakeSettingsSection(string title, string tooltip)
            => ToggleTweakUi.MakeSettingsSection(title, tooltip);

        private VisualElement BuildAvatarAndDataBox()
        {
            VisualElement box = MakeSettingsSection("Setup", null);
            box.Add(statusLabel);

            // The Avatar and Avatar Data fields are made once and reused by every redraw: a new field would cut off Unity's
            // object picker that is still open on the old one, and the pick was lost (dcain, 2026-11-10).
            if (avatarField == null)
            {
                avatarField = new ObjectField("Avatar") { objectType = typeof(GameObject), allowSceneObjects = true };
                avatarField.RegisterValueChangedCallback(evt =>
                {
                    var chosen = evt.newValue as GameObject;
                    if (chosen != null && !AvatarDescriptorUtility.IsSceneObject(chosen))
                    {
                        // A prefab file: TT would change the file itself (CT audit SET-1, same gap here).
                        avatarField.SetValueWithoutNotify(evt.previousValue);
                        EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, "Choose an avatar in the scene (not a prefab asset).", "OK");
                        return;
                    }
                    SetAvatar(chosen);
                });
            }
            avatarField.SetValueWithoutNotify(avatarRoot);
            // Detect avatar right of the field it fills.
            var avatarRow = new VisualElement();
            ToggleTweakUi.Row(avatarRow);
            ToggleTweakUi.Flex(avatarField, 1, 1);
            avatarField.style.minWidth = 0;
            avatarRow.Add(avatarField);
            avatarRow.Add(ToggleTweakUi.WithLucide(MakeSmallButton("Detect avatar", null, DetectAvatar), "scan-search", "Detect avatar"));
            box.Add(avatarRow);

            if (dataField == null)
            {
                dataField = new ObjectField("Avatar Data") { objectType = typeof(ToggleTweakProjectData), allowSceneObjects = false };
                dataField.RegisterValueChangedCallback(evt => SetProject(evt.newValue as ToggleTweakProjectData));
            }
            dataField.SetValueWithoutNotify(projectData);
            // New sits right of the field it fills (like Detect avatar), not on a row of its own.
            var dataRow = new VisualElement();
            ToggleTweakUi.Row(dataRow);
            ToggleTweakUi.Flex(dataField, 1, 1);
            dataField.style.minWidth = 0;
            dataRow.Add(dataField);
            sharedFilesIcon = MakeWarningIcon("");
            dataRow.Add(sharedFilesIcon);
            dataRow.Add(MakeSmallButton("New",
                "Creates '" + ToggleAssetManager.TtRoot + "/<avatar name>' for all files Toggle Tweak makes.", CreateDataAsset));
            box.Add(dataRow);

            // Filled by RefreshSharedFiles: only shown when another avatar with cards uses the same files.
            sharedFilesRow = new VisualElement();
            ToggleTweakUi.Row(sharedFilesRow);
            sharedFilesRow.style.marginTop = 2;
            sharedFilesRow.Add(MakeWarningIcon(""));
            sharedFilesText = new Label();
            ToggleTweakUi.Flex(sharedFilesText, 1, 1);
            sharedFilesText.style.minWidth = 0;
            sharedFilesText.style.marginLeft = 4;
            sharedFilesText.style.whiteSpace = WhiteSpace.Normal;
            sharedFilesText.style.color = ToggleTweakStyle.WarningText;
            sharedFilesRow.Add(sharedFilesText);
            box.Add(sharedFilesRow);

            var dataButtons = new VisualElement();
            dataButtons.style.flexDirection = FlexDirection.Row;
            // Only for older projects that live somewhere else: one move into the fixed place.
            if (projectData != null && !ToggleAssetManager.IsInStandardPlace(projectData))
            {
                Button moveButton = MakeSmallButton("Move to " + ToggleAssetManager.DataRoot,
                    "Moves '" + projectData.assetRoot + "' there. Links are kept.",
                    MoveProjectFolder);
                dataButtons.Add(moveButton);
            }
            if (dataButtons.childCount > 0)
                box.Add(dataButtons);

            // On by default: Build & Publish (and Build & Test) first applies what is not applied yet, like Apply all.
            Toggle applyBeforeBuild = ToggleTweakUi.MakeLabeledCheck("Apply before build", BuildApply.Enabled,
                "Also applies everything when you build or publish with the VRChat SDK. If something cannot be applied, the build stops.");
            applyBeforeBuild.RegisterValueChangedCallback(evt => BuildApply.Enabled = evt.newValue);
            box.Add(applyBeforeBuild);
            return box;
        }

        // The "Tools" section: Import Menu (bring toggles from an older menu) and Clean up, side by side.
        private VisualElement BuildToolsBox()
        {
            VisualElement box = MakeSettingsSection("Tools", null);
            var row = new VisualElement();
            ToggleTweakUi.Row(row);

            var importButton = MakeSmallButton("Import Menu...",
                null, OpenImportWindow);
            row.Add(importButton);
            row.Add(BuildTrashButton());
            box.Add(row);
            return box;
        }

        private VisualElement BuildAvatarFilesBox()
        {
            VisualElement box = MakeSettingsSection("Avatar files", null);

            fxFileField = MakeAvatarFileField("FX Controller", typeof(AnimatorController));
            parametersFileField = MakeAvatarFileField("Parameters", typeof(VRCExpressionParameters));
            menuFileField = MakeAvatarFileField("Menu", typeof(VRCExpressionsMenu));
            box.Add(MakeAvatarFileRow(fxFileField));
            box.Add(MakeAvatarFileRow(parametersFileField));
            box.Add(MakeAvatarFileRow(menuFileField));

            fxFileField.RegisterValueChangedCallback(evt => ChooseAvatarFile(AvatarFileKind.Fx, evt.newValue));
            parametersFileField.RegisterValueChangedCallback(evt => ChooseAvatarFile(AvatarFileKind.Parameters, evt.newValue));
            menuFileField.RegisterValueChangedCallback(evt => ChooseAvatarFile(AvatarFileKind.Menu, evt.newValue));

            makeCopiesButton = MakeSmallButton("Make TT copies",
                "Make TT_ copies of the FX, Parameters and Menu for Toggle Tweak. The base layer, gestures and, if you want, " +
                "face tracking are kept as they are. Originals stay unchanged.", MakeTtCopies);
            var copiesRow = new VisualElement();
            ToggleTweakUi.Row(copiesRow);
            copiesRow.style.marginTop = 2;
            copiesRow.Add(makeCopiesButton);
            // Only shown when a file is missing (RefreshNewFiles).
            newFilesButton = ToggleTweakUi.WithLucide(MakeSmallButton("Make new files", NewFilesTip, MakeNewFiles), "plus", "Make new files");
            copiesRow.Add(newFilesButton);
            newFilesText = new Label();
            ToggleTweakUi.Flex(newFilesText, 1, 1);
            newFilesText.style.minWidth = 0;
            newFilesText.style.marginLeft = 4;
            newFilesText.style.whiteSpace = WhiteSpace.Normal;
            copiesRow.Add(newFilesText);
            box.Add(copiesRow);

            // An FX copy made by the old Duplicate has no base layer (and no gestures): offer the creator's files again.
            baseLayerWarning = new VisualElement();
            ToggleTweakUi.Row(baseLayerWarning);
            baseLayerWarning.style.marginTop = 3;
            var warning = new HelpBox("The FX copy has no base layer (made by the old Duplicate). Switch back to the creator's files, " +
                                      "Make TT copies, import again.",
                                      HelpBoxMessageType.Warning);
            ToggleTweakUi.Flex(warning, 1, 1);
            baseLayerWarning.Add(warning);
            baseLayerWarning.Add(MakeSmallButton("Use creator's files", null,
                UseCreatorFiles));
            box.Add(baseLayerWarning);

            return box;
        }

        // True when the avatar's FX is a TT_ copy whose first layer is not the creator's (empty, or a Toggle Tweak layer).
        private static bool FxCopyLacksBaseLayer(VRCAvatarDescriptor descriptor)
        {
            AnimatorController fx = AvatarDescriptorUtility.GetFxController(descriptor, false);
            if (fx == null || !AvatarCopies.IsTtCopy(fx))
                return false;
            AnimatorControllerLayer[] layers = fx.layers;
            return layers.Length == 0 || layers[0].name == GameObjectToggleBuilder.DbtLayerName ||
                   layers[0].name.StartsWith(GameObjectToggleBuilder.LayerPrefix, System.StringComparison.Ordinal);
        }

        // The prefab's FX, Parameters and Menu go back on the avatar in one Undo step.
        private void UseCreatorFiles()
        {
            VRCAvatarDescriptor descriptor = AvatarDescriptorUtility.GetDescriptor(avatarRoot);
            VRCAvatarDescriptor source = AvatarCopies.PrefabSourceDescriptor(avatarRoot);
            if (descriptor == null || source == null)
            {
                EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, "The avatar has no prefab with the creator's files. Choose them in the fields above.", "OK");
                return;
            }
            SetAvatarFiles(descriptor, AvatarDescriptorUtility.GetFxController(source, false), source.expressionParameters, source.expressionsMenu,
                           "Toggle Tweak: Use creator's files");
            RefreshAfterAvatarFileChange();
            RefreshAvatarFiles();
        }

        // Puts the given FX, Parameters and Menu (null = keep the avatar's) on the avatar as one Undo step.
        internal void SetAvatarFiles(VRCAvatarDescriptor descriptor, AnimatorController fx, VRCExpressionParameters parameters, VRCExpressionsMenu menu, string undoName)
        {
            int group = UndoGroup.Begin(undoName);
            if (fx != null) SetAvatarFile(descriptor, AvatarFileKind.Fx, fx, undoName);
            if (parameters != null) SetAvatarFile(descriptor, AvatarFileKind.Parameters, parameters, undoName);
            if (menu != null) SetAvatarFile(descriptor, AvatarFileKind.Menu, menu, undoName);
            Undo.CollapseUndoOperations(group);
        }

        private static ObjectField MakeAvatarFileField(string label, System.Type type)
        {
            var field = new ObjectField(label) { objectType = type, allowSceneObjects = false };
            field.tooltip = "Choose a file to switch the avatar to it. Ctrl+Z undoes it.";
            SizeFlexible(field);
            RelaxMinWidth(field);
            return field;
        }

        // A field sized with SizeFlexible needs a row around it (in the vertical box it would get no height).
        private static VisualElement MakeAvatarFileRow(ObjectField field)
        {
            var row = new VisualElement();
            ToggleTweakUi.Row(row);
            row.Add(field);
            return row;
        }

        // Shows the files of the avatar descriptor. The fields are null until the Settings tab is built.
        private void RefreshAvatarFiles()
        {
            if (fxFileField == null || parametersFileField == null || menuFileField == null)
                return;

            VRCAvatarDescriptor descriptor = AvatarDescriptorUtility.GetDescriptor(avatarRoot);
            fxFileField.SetValueWithoutNotify(AvatarDescriptorUtility.GetFxController(descriptor, false));
            parametersFileField.SetValueWithoutNotify(descriptor != null ? descriptor.expressionParameters : null);
            menuFileField.SetValueWithoutNotify(descriptor != null ? descriptor.expressionsMenu : null);
            makeCopiesButton?.SetEnabled(descriptor != null && AvatarCopies.NeedsCopies(descriptor));
            RefreshNewFiles(descriptor);
            if (baseLayerWarning != null)
                baseLayerWarning.style.display = FxCopyLacksBaseLayer(descriptor) ? DisplayStyle.Flex : DisplayStyle.None;
            RefreshSharedFiles(descriptor);
        }

        private const string NewFilesTip = "Fills the empty fields only, with new, empty TT_ files.";

        private void RefreshNewFiles(VRCAvatarDescriptor descriptor)
        {
            if (newFilesButton == null)
                return;
            int missing = AvatarNewFiles.Find(descriptor).Count;
            DisplayStyle shown = missing > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            newFilesButton.style.display = shown;
            newFilesText.style.display = shown;
            newFilesText.text = missing == 0 ? "" : missing == 1 ? "1 file is missing." : missing + " files are missing.";
        }

        // "Make new files": asks, then makes the empty files and puts them on the avatar (MakeNewFilesNow).
        private void MakeNewFiles()
        {
            VRCAvatarDescriptor descriptor = AvatarDescriptorUtility.GetDescriptor(avatarRoot);
            if (descriptor == null)
            {
                EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, "Select the avatar first.", "OK");
                return;
            }
            AvatarNewFiles.Missing missing = AvatarNewFiles.Find(descriptor);
            if (!missing.Any)
                return;
            // Checked before any file is made: without the FX entry there is nowhere to put the controller.
            if (missing.fx && !AvatarNewFiles.HasFxSlot(descriptor))
            {
                EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, NoPlayableLayersText, "OK");
                return;
            }
            if (!EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle,
                    AvatarNewFiles.Question(missing, ToggleAssetManager.DuplicatesFolder(projectData, avatarRoot)), "Make new files", "Cancel"))
                return;

            string failedText = MakeNewFilesNow(descriptor);
            if (failedText != null)
                EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, failedText, "OK");
        }

        internal const string NoPlayableLayersText = "The avatar's playable layers are not set up yet. Nothing was made. Select the avatar " +
                                                     "once in the Hierarchy, so the Inspector shows it, then try again.";

        // The work of "Make new files" after the question, without dialogs. Null when done (or nothing was missing), else what
        // went wrong: then no file is left and nothing on the avatar changed.
        internal string MakeNewFilesNow(VRCAvatarDescriptor descriptor)
        {
            AvatarNewFiles.Missing missing = AvatarNewFiles.Find(descriptor);
            if (!missing.Any)
                return null;
            if (missing.fx && !AvatarNewFiles.HasFxSlot(descriptor))
                return NoPlayableLayersText;

            string folder = ChooseDuplicateFolder();
            AvatarCopies.Made made = AvatarNewFiles.Make(missing, folder,
                ToggleAssetManager.AvatarFolderName(descriptor.gameObject) ?? "Avatar");
            if (made.Failed)
            {
                string failedText = "Could not make " + string.Join(", ", made.failed.ToArray()) + " in " + folder +
                                    ". No file was made and the avatar is unchanged.";
                ActionLog.Add("Make new files", failedText, ActionLevel.Warning);
                return failedText;
            }

            SetAvatarFiles(descriptor, made.fx, made.parameters, made.menu, "Toggle Tweak: Use new files");
            RefreshAfterAvatarFileChange();
            RefreshAvatarFiles();
            ActionLog.Add("Make new files", "Made the " + missing.Names + " in " + folder + ".", ActionLevel.Ok);
            return null;
        }

        // The warning by Avatar Data. It stays after New: an empty Avatar Data next to shared files is when Clean up and new
        // toggles would change the other avatar.
        private void RefreshSharedFiles(VRCAvatarDescriptor descriptor)
        {
            if (sharedFilesRow == null)
                return;
            string note = SharedAvatarFiles.SettingsNote(projectData, descriptor);
            DisplayStyle shown = note != null ? DisplayStyle.Flex : DisplayStyle.None;
            sharedFilesIcon.style.display = shown;
            sharedFilesRow.style.display = shown;
            sharedFilesIcon.tooltip = note ?? "";
            sharedFilesText.text = note ?? "";
        }

        private static Object GetAvatarFile(VRCAvatarDescriptor descriptor, AvatarFileKind kind)
        {
            if (descriptor == null)
                return null;
            if (kind == AvatarFileKind.Fx)
                return AvatarDescriptorUtility.GetFxController(descriptor, false);
            return kind == AvatarFileKind.Parameters ? (Object)descriptor.expressionParameters : descriptor.expressionsMenu;
        }

        private static string AvatarFileName(AvatarFileKind kind)
        {
            return kind == AvatarFileKind.Fx ? "FX controller" : kind == AvatarFileKind.Parameters ? "Expression Parameters" : "Expressions Menu";
        }

        // "Make TT copies": shows what the avatar's files hold, then makes TT_ copies (originals never changed) and puts them on
        // the avatar in one Undo step. Base layer, VRChat and gesture layers are always kept; face tracking and creator layers
        // are the user's choice. Then offers Import Menu for the old main menu.
        internal void MakeTtCopies()
        {
            VRCAvatarDescriptor descriptor = AvatarDescriptorUtility.GetDescriptor(avatarRoot);
            if (descriptor == null)
            {
                EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, "Select the avatar first.", "OK");
                return;
            }
            AvatarCopies.Summary summary = AvatarCopies.Read(descriptor);
            if (summary.NothingToCopy)
            {
                EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, "The avatar already uses TT_ copies of its FX, Parameters and Menu.", "OK");
                return;
            }

            // The window is not modal: the avatar or its data may change while it is open. The copies are only made for the
            // avatar and data it was opened for (audit SET-1).
            GameObject openedFor = avatarRoot;
            ToggleTweakProjectData openedData = projectData;
            MakeCopiesWindow.Open(summary, (keepFaceTracking, keepCreatorLayers) =>
            {
                if (this == null || descriptor == null)
                    return;
                if (avatarRoot != openedFor || projectData != openedData)
                {
                    EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, "The avatar or its Avatar Data changed while the window was open. Nothing was made. " +
                                                "Press Make TT copies again.", "OK");
                    return;
                }
                // The avatar's files changed since the window opened (copies made meanwhile, a file switched): the summary
                // is old, and copying it again would make a second set from the creator files (audit POP-3).
                AvatarCopies.Summary now = AvatarCopies.Read(descriptor);
                if (now.fx != summary.fx || now.parameters != summary.parameters || now.menu != summary.menu)
                {
                    EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, "The avatar's FX, Parameters or Menu changed while the window was open. Nothing was made. " +
                                                "Press Make TT copies again.", "OK");
                    return;
                }
                string folder = ChooseDuplicateFolder();
                if (folder == null)
                    return;
                AvatarCopies.Made made = AvatarCopies.Make(summary, folder, keepFaceTracking, keepCreatorLayers);
                if (made.Failed)
                {
                    // A half set (a TT_ menu with the creator's FX) is worse than none: no file is switched.
                    string failedText = AvatarCopies.FailedText(made, folder);
                    ActionLog.Add("Make TT copies", failedText, ActionLevel.Warning);
                    EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, failedText, "OK");
                    return;
                }

                SetAvatarFiles(descriptor, made.fx, made.parameters, made.menu, "Toggle Tweak: Use TT copies");
                var names = new List<string>();
                if (made.fx != null) names.Add(made.fx.name);
                if (made.parameters != null) names.Add(made.parameters.name);
                if (made.menu != null) names.Add(made.menu.name);
                RefreshAfterAvatarFileChange();
                RefreshAvatarFiles();

                ActionLog.Add("Make TT copies", "Made " + string.Join(", ", names.ToArray()) + " in " + folder + "." +
                              (made.removedLayers.Count > 0 ? " Left out " + CountText(made.removedLayers.Count, "layer", "layers") + "." : "") +
                              (made.removedParameters > 0 ? " Left out " + CountText(made.removedParameters, "parameter", "parameters") + "." : ""),
                              ActionLevel.Ok);

                if (made.menu != null && summary.menu != null &&
                    EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle,
                        "The avatar now uses the TT_ copies. The new main menu is empty.\n\nOpen Import Menu to add the toggles of '" + summary.menu.name + "'?",
                        "Import Menu", "Later"))
                    OpenImportWindow(summary.menu);
            });
        }

        // True when Eyes setup can open: an avatar with a descriptor and its Avatar Data (the "+" menu greys the entry out otherwise).
        internal bool CanOpenBlinkSetup()
        {
            return avatarRoot != null && projectData != null && AvatarDescriptorUtility.GetDescriptor(avatarRoot) != null;
        }

        // "Eyes setup..." (main "+" menu): opens the dialog for this avatar and its Avatar Data. After a Build the window is refreshed like after Apply all.
        internal void OpenBlinkSetup()
        {
            if (!CanOpenBlinkSetup())
            {
                EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, "Select the avatar and its Avatar Data first.", "OK");
                return;
            }
            GameObject openedFor = avatarRoot;
            ToggleTweakProjectData openedData = projectData;
            BlinkSetupWindow.Open(openedFor, openedData,
                () => this != null && avatarRoot == openedFor && projectData == openedData,
                (getCurrent, getChoices, onPick) => MakeMenuPicker(getCurrent, getChoices, onPick, 11f),
                (current, picked) => ResolveItemTarget(current, picked),
                built =>
                {
                    if (this == null)
                        return;
                    RefreshAfterAvatarFileChange();
                    RefreshAvatarFiles();
                    ActionLog.Add("Eyes setup", built.ok ? "Blink setup built." + (built.replaced.Count > 0 ? " " + built.replaced[0] : "") : built.error,
                        built.ok ? ActionLevel.Ok : ActionLevel.Error);
                },
                built =>
                {
                    if (this == null)
                        return;
                    RefreshAfterAvatarFileChange();
                    RefreshAvatarFiles();
                    ActionLog.Add("Eyes setup", built.ok ? "Reactions built." + (built.replaced.Count > 0 ? " " + built.replaced[0] : "") : built.error,
                        built.ok ? ActionLevel.Ok : ActionLevel.Error);
                });
        }

        // The destination folder is fixed: "<project folder>/Duplicates" (no folder dialog).
        private string ChooseDuplicateFolder()
        {
            return ToggleAssetManager.EnsureFolder(ToggleAssetManager.DuplicatesFolder(projectData, avatarRoot));
        }

        // Puts a file into the avatar descriptor (with Undo, one step). When the main menu is switched, the project's root 'More' pages
        // are cleared in the same step: they belong to the old menu and the new main menu does not link to them.
        private void SetAvatarFile(VRCAvatarDescriptor descriptor, AvatarFileKind kind, Object file, string undoName)
        {
            bool clearPages = kind == AvatarFileKind.Menu && projectData != null && projectData.rootOverflowPages != null &&
                              projectData.rootOverflowPages.Count > 0 && descriptor.expressionsMenu != file;
            if (clearPages)
                Undo.RecordObjects(new Object[] { descriptor, projectData }, undoName);
            else
                Undo.RecordObject(descriptor, undoName);
            if (kind == AvatarFileKind.Fx)
            {
                // The FX layer only counts when 'Customize' is on for the playable layers (the builder checks it too).
                if (SetDescriptorFxController(descriptor, file as AnimatorController))
                    descriptor.customizeAnimationLayers = true;
            }
            else if (kind == AvatarFileKind.Parameters)
            {
                descriptor.expressionParameters = file as VRCExpressionParameters;
                descriptor.customExpressions = true;
            }
            else
            {
                descriptor.expressionsMenu = file as VRCExpressionsMenu;
                descriptor.customExpressions = true;
            }

            PrefabUtility.RecordPrefabInstancePropertyModifications(descriptor);
            EditorUtility.SetDirty(descriptor);
            if (clearPages)
            {
                projectData.rootOverflowPages.Clear();
                MarkDirty();
            }
        }

        // The same refresh as after Undo/Redo.
        private void RefreshAfterAvatarFileChange()
        {
            RebuildList();
            UpdateStatus();
            cleanScan = null;
            cleanMessage = "";
            RefreshCleanView();
            if (dbtSyncDot != null)
                UpdateDbtSyncState();
            if (importWindow != null)
            {
                importScan = null;
                RescanImportLater();
            }
        }

        // A file was chosen in one of the three fields: switch the avatar descriptor to it (one Undo step).
        // An empty field is refused: the field shows the file of the descriptor again.
        private void ChooseAvatarFile(AvatarFileKind kind, Object value)
        {
            VRCAvatarDescriptor descriptor = AvatarDescriptorUtility.GetDescriptor(avatarRoot);
            if (descriptor == null || value == null || value == GetAvatarFile(descriptor, kind) ||
                (kind == AvatarFileKind.Fx && !(value is AnimatorController)))
            {
                RefreshAvatarFiles();
                return;
            }

            SetAvatarFile(descriptor, kind, value, "Toggle Tweak: Change " + AvatarFileName(kind));
            RefreshAfterAvatarFileChange();
        }

        // Returns true when the descriptor has an FX layer that was set.
        private static bool SetDescriptorFxController(VRCAvatarDescriptor descriptor, AnimatorController controller)
        {
            bool found = false;
            VRCAvatarDescriptor.CustomAnimLayer[] layers = descriptor.baseAnimationLayers;
            if (layers == null)
                return false;
            for (int i = 0; i < layers.Length; i++)
            {
                if (layers[i].type != VRCAvatarDescriptor.AnimLayerType.FX)
                    continue;
                layers[i].animatorController = controller;
                layers[i].isDefault = false;
                found = true;
            }
            descriptor.baseAnimationLayers = layers;
            return found;
        }
    }
}
