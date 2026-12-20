#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using Sildar.ToggleTweak.Editor;

namespace Sildar.TextureExtractor
{
    // The Add section (UI Toolkit) above every tab except Mask and Log (BuildShell): drop zone, the three pickers and the
    // material list that all work tabs share. The list row: fold "N materials" (left), Add Selected and Clear (right); the
    // fold opens the list (ping and remove per row, scrolls after about 8 rows; starts closed, kept in the session).
    // The shell is built once per render; adding, removing, clearing and folding only update the list row,
    // so an open object picker is never rebuilt (a rebuilt field loses the pick).
    public partial class TextureExtractorWindow
    {
        private VisualElement _addedHost;
        private HashSet<Material> _avatarBrought, _folderBrought;
        private UnityEngine.Object _avatarBroughtFor, _folderBroughtFor;
        private readonly HashSet<Material> _addedByHand = new HashSet<Material>(); // dropped or added from the Project selection: no field removes them
        private ObjectField _materialField;
        private ObjectField _folderField;
        private ObjectField _avatarField;

        private Label _listCount;
        private Button _listFold;
        private Button _listClear;
        internal bool _materialsOpen; // the list of the Add section is open (SessionData.materialsOpen)
        private const float ListMaxHeight = 150f; // about 8 rows, then the list scrolls

        // The Add card: the header of every tab except Mask and Log. No title bar: taking an asset out of its field (None)
        // takes the materials it brought out of the list; Clear on the list row empties it. The drop box always shows its text.
        private VisualElement MakeAddSection()
        {
            var add = new VisualElement { name = "te-source" };
            ToggleTweakStyle.StyleBox(add);
            ToggleTweakUi.StyleCardBoxSpacing(add);
            add.style.flexShrink = 0;
            AddDropBox(add);
            AddMaterialField(add);
            AddFolderField(add);
            AddAvatarField(add);
            AddListRow(add);

            UpdateSource();
            return add;
        }

        private void AddDropBox(VisualElement add)
        {
            var drop = new Label("Drop materials, folders or avatars here");
            drop.name = "te-drop";
            drop.tooltip = "Drag materials, folders or an avatar here, or use Add Selected.";
            ToggleTweakStyle.StyleBox(drop);
            drop.style.minHeight = 28; // no top margin: the card's padding is the same above and below, so the box sits centred
            drop.style.unityTextAlign = TextAnchor.MiddleCenter;
            drop.style.color = ToggleTweakStyle.LightGrey;
            drop.RegisterCallback<DragUpdatedEvent>(evt => { DragAndDrop.visualMode = DragAndDropVisualMode.Copy; });
            drop.RegisterCallback<DragPerformEvent>(evt =>
            {
                DragAndDrop.AcceptDrag();
                var mats = new List<Material>();
                var folders = new List<DefaultAsset>();
                var avatars = new List<GameObject>();
                foreach (UnityEngine.Object obj in DragAndDrop.objectReferences)
                {
                    if (obj is Material material) mats.Add(material);
                    else if (obj is GameObject avatar) avatars.Add(avatar);
                    else if (obj is DefaultAsset folder && AssetDatabase.IsValidFolder(AssetDatabase.GetAssetPath(folder))) folders.Add(folder);
                }
                // Handled a moment later, outside the drag event: AddFolder / AddAvatar can open a dialog.
                rootVisualElement.schedule.Execute(() =>
                {
                // One dropped item of a kind fills its field (taking it out of the field takes its materials out of the list);
                // several of a kind have no single field row and are kept like Add Selected.
                // A field that gets replaced keeps its old materials in the list as hand-added ones (no field row removes them any more).
                if (mats.Count == 1) { KeepPickedByHand(_lastPickedMaterial, null, null); _lastPickedMaterial = mats[0]; }
                else foreach (Material m in mats) _addedByHand.Add(m);
                foreach (Material m in mats) AddMaterial(m);
                foreach (DefaultAsset f in folders)
                {
                    string path = AssetDatabase.GetAssetPath(f);
                    if (folders.Count == 1) { KeepPickedByHand(null, _lastPickedFolder, null); _lastPickedFolder = f; } else foreach (Material m in TextureScanner.FindMaterialsInFolder(path)) _addedByHand.Add(m);
                    AddFolder(path);
                }
                foreach (GameObject a in avatars)
                {
                    if (avatars.Count == 1) { KeepPickedByHand(null, null, _lastPickedAvatar); _lastPickedAvatar = a; } else foreach (Material m in TextureScanner.FindMaterialsOnAvatar(a)) _addedByHand.Add(m);
                    AddAvatar(a);
                }
                UpdateAddRows();
                Refresh();
                }).StartingIn(60);
            });
            add.Add(drop);
        }

        private void AddMaterialField(VisualElement add)
        {
            // The field shows the last picked material, so the name stays visible.
            _materialField = new ObjectField("Material") { objectType = typeof(Material), allowSceneObjects = false };
            _materialField.tooltip = "Pick a material to add it to the list.";
            _materialField.SetValueWithoutNotify(_lastPickedMaterial);
            _materialField.style.marginTop = 4;
            ToggleTweakUi.RelaxMinWidth(_materialField);
            _materialField.RegisterValueChangedCallback(evt =>
            {
                if (evt.newValue != null) KeepPickedByHand(evt.previousValue as Material, null, null);
                _lastPickedMaterial = evt.newValue as Material;
                if (_lastPickedMaterial == null) { RemovePicked(evt.previousValue as Material); UpdateAddRows(); return; }
                AddMaterial(_lastPickedMaterial);
                Refresh();
            });
            add.Add(_materialField);
        }

        private void AddFolderField(VisualElement add)
        {
            // Folder input: adds every .mat file inside the folder and its subfolders.
            _folderField = new ObjectField("Folder") { objectType = typeof(DefaultAsset), allowSceneObjects = false };
            _folderField.tooltip = "Pick a folder. Every .mat file inside it (and its subfolders) is added.";
            _folderField.SetValueWithoutNotify(_lastPickedFolder);
            _folderField.style.marginTop = 2;
            ToggleTweakUi.RelaxMinWidth(_folderField);
            _folderField.RegisterValueChangedCallback(evt =>
            {
                var folder = evt.newValue as DefaultAsset;
                if (folder == null)
                {
                    var oldFolder = evt.previousValue as DefaultAsset;
                    _lastPickedFolder = null;
                    string oldPath = oldFolder != null ? AssetDatabase.GetAssetPath(oldFolder) : null;
                    if (!string.IsNullOrEmpty(oldPath) && AssetDatabase.IsValidFolder(oldPath)) RemovePicked(TextureScanner.FindMaterialsInFolder(oldPath));
                    UpdateAddRows();
                    return;
                }

                string folderPath = AssetDatabase.GetAssetPath(folder);
                if (AssetDatabase.IsValidFolder(folderPath))
                {
                    KeepPickedByHand(null, _lastPickedFolder, null);
                    _lastPickedFolder = folder;
                    AddFolder(folderPath);
                    Refresh();
                }
                else
                {
                    _folderField.SetValueWithoutNotify(_lastPickedFolder);
                    EditorUtility.DisplayDialog(Title, "The selected asset is not a folder.", "OK");
                }
            });
            add.Add(_folderField);
        }

        private void AddAvatarField(VisualElement add)
        {
            // Avatar input: adds every material used by the avatar's renderers (scene object or prefab).
            _avatarField = new ObjectField("Avatar") { objectType = typeof(GameObject), allowSceneObjects = true };
            _avatarField.tooltip = "Pick an avatar (scene object or prefab). Every material its renderers use is added.";
            _avatarField.SetValueWithoutNotify(_lastPickedAvatar);
            _avatarField.style.marginTop = 2;
            ToggleTweakUi.RelaxMinWidth(_avatarField);
            _avatarField.RegisterValueChangedCallback(evt =>
            {
                var avatar = evt.newValue as GameObject;
                if (avatar == null)
                {
                    var oldAvatar = evt.previousValue as GameObject;
                    _lastPickedAvatar = null;
                    if (oldAvatar != null) RemovePicked(TextureScanner.FindMaterialsOnAvatar(oldAvatar));
                    UpdateAddRows();
                    return;
                }
                KeepPickedByHand(null, null, _lastPickedAvatar);
                _lastPickedAvatar = avatar;
                AddAvatar(avatar);
                Refresh();
            });
            add.Add(_avatarField);
        }

        private void AddListRow(VisualElement add)
        {
            // The list row: fold + count on the left, Add Selected and Clear on the right; the list opens under it.
            var listRow = new VisualElement { name = "te-list" };
            ToggleTweakUi.Row(listRow);
            listRow.style.marginTop = 4;
            _listFold = TeUi.MakeFoldButton(!_materialsOpen, ToggleMaterialsList);
            listRow.Add(_listFold);
            _listCount = ToggleTweakUi.MakeLabel("", null, null, false, 1f, 0f);
            ToggleTweakUi.Flex(_listCount, 1, 1); // the count takes the free space: the buttons sit at the right edge
            _listCount.name = "te-list-count";
            _listCount.tooltip = "All materials the tabs work on. Open the list to show or remove one.";
            _listCount.RegisterCallback<ClickEvent>(evt => ToggleMaterialsList());
            listRow.Add(_listCount);
            listRow.Add(ToggleTweakUi.MakeSmallButton("Add Selected",
                "Add the materials and folders that are selected in the Project window.", AddSelectedFromProject, 4f));
            _listClear = TeUi.WithLucide(ToggleTweakUi.MakeSmallButton("Clear", "Take every material out of the list. No file is touched.", ClearListClicked, 4f), "eraser", "Clear");
            listRow.Add(_listClear);
            add.Add(listRow);
            _addedHost = new VisualElement { name = "te-added" };
            add.Add(_addedHost);
        }

        internal void ToggleMaterialsList()
        {
            _materialsOpen = !_materialsOpen;
            if (_listFold != null) TeUi.SetFoldState(_listFold, !_materialsOpen);
            UpdateSource();
        }

        // The Clear button: two or more materials ask first (one is quick to add again). Null = no question.
        internal static string ClearListQuestion(int count)
        {
            return count >= 2 ? "Take " + count + " materials out of the list? No file is touched." : null;
        }

        private void ClearListClicked()
        {
            string question = ClearListQuestion(_materials.Count);
            if (question != null && !EditorUtility.DisplayDialog(Title, question, "Clear", "Cancel")) return;
            ClearMaterialList();
        }

        // Clear on the list row: every material leaves the list, the pickers are emptied (no field keeps materials that
        // are gone), the scans start over. Files are not touched.
        internal void ClearMaterialList()
        {
            int count = _materials.Count;
            if (count == 0) return;
            _materials.Clear();
            _addedByHand.Clear();
            _lastPickedMaterial = null; _lastPickedFolder = null; _lastPickedAvatar = null;
            _avatarBrought = null; _avatarBroughtFor = null; _folderBrought = null; _folderBroughtFor = null;
            ResetScans();
            ActionLog.Add("Clear list", CountText.Of(count, "material") + " taken out of the list.", ActionLevel.Ok);
            Refresh();
        }

        // An asset that was picked or dropped is gone (the scene object is deleted, the folder is deleted or moved away): its materials leave
        // the list, and so do materials whose file is gone. Called when the scene or the project changes.
        private void CleanGone()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) return; // objects are briefly null during a reimport / reload
            var gone = new HashSet<Material>();
            if (!ReferenceEquals(_lastPickedAvatar, null) && _lastPickedAvatar == null)
            {
                _lastPickedAvatar = null;
                if (_avatarBrought != null) gone.UnionWith(_avatarBrought);
                _avatarBrought = null; _avatarBroughtFor = null;
            }
            if (!ReferenceEquals(_lastPickedFolder, null))
            {
                string path = _lastPickedFolder == null ? null : AssetDatabase.GetAssetPath(_lastPickedFolder);
                if (string.IsNullOrEmpty(path) || !AssetDatabase.IsValidFolder(path))
                {
                    _lastPickedFolder = null;
                    if (_folderBrought != null) gone.UnionWith(_folderBrought);
                    _folderBrought = null; _folderBroughtFor = null;
                }
            }
            if (!ReferenceEquals(_lastPickedMaterial, null) && _lastPickedMaterial == null) _lastPickedMaterial = null;
            bool changed = gone.Count > 0;
            if (changed) RemovePicked(gone);
            if (_materials.RemoveAll(e => e == null || e.Material == null) > 0) { ResetScans(); changed = true; }
            if (changed) { UpdateAddRows(); Refresh(); }
        }

        private void OnHierarchyChange() { if (_materials != null) CleanGone(); }
        private void OnProjectChange() { if (_materials != null) CleanGone(); }

        // The one remove path (Extract card "x", list row "x"): list, hand-added mark, scans, and the Add field that
        // held it (emptied so picking the same thing again adds it, audit EX-6; the other fields stay).
        internal void RemoveMaterialFromList(MaterialEntry entry)
        {
            if (entry == null) return;
            _materials.Remove(entry);
            Material material = entry.Material;
            if (material != null)
            {
                _addedByHand.Remove(material);
                if (_lastPickedMaterial == material) _lastPickedMaterial = null;
                if (_lastPickedFolder != null)
                {
                    string path = AssetDatabase.GetAssetPath(_lastPickedFolder);
                    if (!string.IsNullOrEmpty(path) && TextureScanner.FindMaterialsInFolder(path).Contains(material)) _lastPickedFolder = null;
                }
                if (_lastPickedAvatar != null && TextureScanner.FindMaterialsOnAvatar(_lastPickedAvatar).Contains(material)) _lastPickedAvatar = null;
            }
            ResetScans();
            Refresh();
        }

        private void ResetScans()
        {
            _cleaner.Scanned = false; _cleaner.Data.Clear();
            _missing.Scanned = false; _missing.Data.Clear();
            _dups = null;
        }

        private void KeepPickedByHand(Material material, DefaultAsset folder, GameObject avatar)
        {
            if (material != null) _addedByHand.Add(material);
            string path = folder != null ? AssetDatabase.GetAssetPath(folder) : null;
            if (!string.IsNullOrEmpty(path) && AssetDatabase.IsValidFolder(path)) foreach (Material m in TextureScanner.FindMaterialsInFolder(path)) _addedByHand.Add(m);
            if (avatar != null) foreach (Material m in TextureScanner.FindMaterialsOnAvatar(avatar)) _addedByHand.Add(m);
        }

        // The Material / Folder / Avatar rows are only there while they hold something (a drop or a pick fills them).
        private void UpdateAddRows()
        {
            // What the avatar / folder field brought, remembered while it is there: if the asset is deleted later its materials still leave (CleanGone).
            if (_lastPickedAvatar != null && !ReferenceEquals(_avatarBroughtFor, _lastPickedAvatar))
            {
                _avatarBroughtFor = _lastPickedAvatar;
                _avatarBrought = new HashSet<Material>(TextureScanner.FindMaterialsOnAvatar(_lastPickedAvatar));
            }
            if (_lastPickedFolder != null && !ReferenceEquals(_folderBroughtFor, _lastPickedFolder))
            {
                _folderBroughtFor = _lastPickedFolder;
                string folderPath = AssetDatabase.GetAssetPath(_lastPickedFolder);
                _folderBrought = AssetDatabase.IsValidFolder(folderPath) ? new HashSet<Material>(TextureScanner.FindMaterialsInFolder(folderPath)) : new HashSet<Material>();
            }
            if (_materialField != null) _materialField.SetValueWithoutNotify(_lastPickedMaterial);
            if (_folderField != null) _folderField.SetValueWithoutNotify(_lastPickedFolder);
            if (_avatarField != null) _avatarField.SetValueWithoutNotify(_lastPickedAvatar);
            SetRowShown(_materialField, _lastPickedMaterial != null);
            SetRowShown(_folderField, _lastPickedFolder != null);
            SetRowShown(_avatarField, _lastPickedAvatar != null);
        }

        private static void SetRowShown(VisualElement row, bool shown)
        {
            if (row != null) row.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
        }

        // The list row (count, Clear) and the list of added materials when the fold is open. Safe to call while a picker is open.
        private void UpdateSource()
        {
            if (_listCount != null) _listCount.text = _materials.Count + (_materials.Count == 1 ? " material" : " materials");
            if (_listClear != null) _listClear.SetEnabled(_materials.Count > 0);
            UpdateAddRows();
            if (_addedHost == null) return;

            _addedHost.Clear();
            _addedHost.style.display = _materialsOpen ? DisplayStyle.Flex : DisplayStyle.None;
            if (!_materialsOpen) return;
            if (_materials.Count == 0)
            {
                _addedHost.Add(TeUi.MakeEmptyState("No materials yet."));
                return;
            }

            // A real list: a bordered box with striped rows (every second row a little darker).
            var list = new ScrollView();
            list.name = "te-added-list";
            list.style.maxHeight = ListMaxHeight;
            list.style.marginTop = 2;
            list.style.borderTopWidth = list.style.borderBottomWidth = list.style.borderLeftWidth = list.style.borderRightWidth = 1;
            list.style.borderTopColor = list.style.borderBottomColor = list.style.borderLeftColor = list.style.borderRightColor = ToggleTweakStyle.BoxBorder;
            ToggleTweakStyle.Round(list, 3);
            int index = 0;
            foreach (MaterialEntry entry in _materials)
            {
                MaterialEntry current = entry;
                var row = new VisualElement();
                ToggleTweakUi.Row(row);
                row.style.paddingLeft = 4;
                row.style.paddingTop = 1;
                row.style.paddingBottom = 1;
                if (index++ % 2 == 1) row.style.backgroundColor = ToggleTweakStyle.Shade;
                var name = ToggleTweakUi.MakeLabel(current.Material != null ? current.Material.name : "(missing material)", null, null, false, 1f, 0f);
                // The name does not grow: the ping button follows it; the remove button stays at the right edge.
                ToggleTweakUi.Flex(name, 0, 1);
                name.style.minWidth = 0;
                ToggleTweakUi.Ellipsis(name, true);
                row.Add(name);
                if (current.Material != null)
                {
                    Button ping = TeUi.MakePingButton(() => current.Material, "Show this material in the Project window.");
                    ping.style.marginLeft = 4;
                    row.Add(ping);
                }
                // Every material can leave by hand, also the ones no field brought (several dropped at once, Add Selected).
                Button remove = TeUi.MakeSmallRemoveButton("Remove this material from the list. The file is not touched.", () => RemoveMaterialFromList(current), 2f, 3f);
                remove.style.marginLeft = StyleKeyword.Auto;
                row.Add(remove);
                list.Add(row);
            }
            _addedHost.Add(list);
        }

        private void AddSelectedFromProject()
        {
            // Takes every material and folder selected in the Project window. The materials go in by name, not in the
            // order they were clicked (Selection keeps the click order).
            foreach (Material material in SortedByName(Selection.GetFiltered(typeof(Material), SelectionMode.Assets).OfType<Material>()))
            {
                _addedByHand.Add(material);
                AddMaterial(material);
            }

            foreach (UnityEngine.Object obj in Selection.GetFiltered(typeof(DefaultAsset), SelectionMode.Assets))
            {
                string path = AssetDatabase.GetAssetPath(obj);
                if (!AssetDatabase.IsValidFolder(path)) continue;
                foreach (Material inFolder in TextureScanner.FindMaterialsInFolder(path)) _addedByHand.Add(inFolder);
                AddFolder(path);
            }
            Refresh();
        }

        // Materials by name the way the Project window sorts them (Mat2 before Mat10); nulls are dropped.
        internal static List<Material> SortedByName(IEnumerable<Material> materials)
        {
            return materials.Where(m => m != null).OrderBy(m => m.name, Comparer<string>.Create(EditorUtility.NaturalCompare)).ToList();
        }

        private void RemovePicked(Material material)
        {
            if (material != null) RemovePicked(new List<Material> { material });
        }

        // An asset was taken out of its field (None): its materials leave the list, unless another field (still filled) brought
        // the same material. Materials added by the drop box or Add Selected have no field and stay.
        private void RemovePicked(IEnumerable<Material> picked)
        {
            var gone = new HashSet<Material>(picked.Where(m => m != null));
            var keep = new HashSet<Material>(_addedByHand);
            if (_lastPickedMaterial != null) keep.Add(_lastPickedMaterial);
            if (_lastPickedFolder != null)
            {
                string path = AssetDatabase.GetAssetPath(_lastPickedFolder);
                if (AssetDatabase.IsValidFolder(path)) foreach (Material m in TextureScanner.FindMaterialsInFolder(path)) keep.Add(m);
            }
            if (_lastPickedAvatar != null) foreach (Material m in TextureScanner.FindMaterialsOnAvatar(_lastPickedAvatar)) keep.Add(m);

            int removed = _materials.RemoveAll(e => e != null && e.Material != null && gone.Contains(e.Material) && !keep.Contains(e.Material));
            if (removed == 0) return;
            ResetScans();
            ActionLog.Add("Remove from list", CountText.Of(removed, "material") + " removed with their source.", ActionLevel.Ok);
            Refresh();
        }

        // Deferred, so it is also safe inside a click handler that rebuilds the UI.
        private void Refresh()
        {
            rootVisualElement.schedule.Execute(RefreshNow);
        }

        private void RefreshNow()
        {
            _syncDiff = null; // materials may have changed (Undo, Rescan, add / remove): the Sync dots compare again
            UpdateSource();
            UpdateBar();
            if (_extractHost != null) BuildCards();
            if (_issueRebuild != null) _issueRebuild();
            if (_tab == SyncTab) RebuildSyncTab();
        }
    }
}
#endif
