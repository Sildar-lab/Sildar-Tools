#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Sildar.TextureExtractor
{
    // Keeps the material list through a script compile or Play mode (TE-8): the materials, their ticked texture rows, folded
    // cards, the renderers of each material, the open tab, the list fold of the Add section and the Sync choices (source, ticked targets, search, ticked
    // properties, sections, open folds, folded groups) are
    // written to SessionState when the window is disabled and read back when it is enabled. Closing the window empties it,
    // as before; restarting Unity too (SessionState lives for the editor session).
    public partial class TextureExtractorWindow
    {
        private const string SessionKey = "TextureExtractor.Session";

        [Serializable]
        internal class SessionData
        {
            public int tab;                                       // the open tab in the OLDEST numbering (read only when tabIndex2 and tabIndex are -1)
            public int tabIndex = -1;                             // the open tab with the Materials tab first (read only when tabIndex2 is -1)
            public int tabIndex2 = -1;                            // the open tab, as TabNames is ordered; -1 = absent (older session)
            public bool materialsOpen;                            // the material list of the Add section is open (starts closed)
            public List<string> materials = new List<string>();  // GlobalObjectId of each listed material, in list order
            public List<string> selected = new List<string>();   // "<material index>|<property>" of each ticked texture row
            public List<int> folded = new List<int>();           // material indexes whose card is folded
            public string syncSource = "";
            public List<string> syncChecked = new List<string>();
            public string syncSearch = "";
            public List<string> syncTicked = new List<string>(); // "<property>=1" or "<property>=0"
            public List<string> syncOpen = new List<string>();
            public List<string> renderers = new List<string>();  // "<material index>|<GlobalObjectId>" of each renderer of a material (Sync groups)
            public List<string> syncFolded = new List<string>(); // SyncMaterialList.GroupKey of each folded Sync group
            public bool maskMeshFolded;                           // the Mask tab's From mesh card is folded
            public bool maskPackFolded;
            public bool maskLevelsFolded;
            public int maskRgbaMode;                              // RGBA Maker: 0 Pack, 1 Split
        }

        internal static string IdOf(UnityEngine.Object o)
        {
            return o != null ? GlobalObjectId.GetGlobalObjectIdSlow(o).ToString() : "";
        }

        internal static T FromId<T>(string id) where T : UnityEngine.Object
        {
            if (string.IsNullOrEmpty(id) || !GlobalObjectId.TryParse(id, out GlobalObjectId gid)) return null;
            return GlobalObjectId.GlobalObjectIdentifierToObjectSlow(gid) as T;
        }

        // The state to keep (also used by the tests).
        internal SessionData BuildSession()
        {
            var data = new SessionData { tabIndex2 = _tab, materialsOpen = _materialsOpen, syncSource = IdOf(_sync.Source), syncSearch = _sync.Search ?? "" };
            foreach (MaterialEntry e in _materials)
            {
                if (e == null || e.Material == null) continue;
                int index = data.materials.Count;
                data.materials.Add(IdOf(e.Material));
                if (!e.Foldout) data.folded.Add(index);
                foreach (TextureEntry t in e.Textures)
                    if (t.Selected) data.selected.Add(index + "|" + t.PropertyName);
                foreach (Renderer r in e.Renderers)
                    if (r != null) data.renderers.Add(index + "|" + IdOf(r));
            }
            data.syncFolded.AddRange(_sync.Folded);
            foreach (Material m in _sync.Checked) if (m != null) data.syncChecked.Add(IdOf(m));
            foreach (KeyValuePair<string, bool> pair in _syncTicked) data.syncTicked.Add(pair.Key + "=" + (pair.Value ? "1" : "0"));
            data.syncOpen.AddRange(_syncOpen);
            data.maskMeshFolded = _maskMeshFolded;
            data.maskPackFolded = _maskPackFolded;
            data.maskLevelsFolded = _maskLevelsFolded;
            data.maskRgbaMode = _maskRgbaMode;
            return data;
        }

        // Puts a kept state back: materials that no longer exist are left out.
        internal void RestoreSession(SessionData data)
        {
            if (data == null) return;
            var indexToEntry = new Dictionary<int, MaterialEntry>();
            for (int i = 0; i < data.materials.Count; i++)
            {
                Material m = FromId<Material>(data.materials[i]);
                if (m == null || _materials.Exists(x => x.Material == m)) continue;
                var entry = new MaterialEntry { Material = m, Foldout = !data.folded.Contains(i) };
                TextureScanner.ScanMaterial(entry);
                _materials.Add(entry);
                indexToEntry[i] = entry;
            }
            foreach (string s in data.selected)
            {
                int bar = s.IndexOf('|');
                if (bar <= 0 || !int.TryParse(s.Substring(0, bar), out int index) || !indexToEntry.TryGetValue(index, out MaterialEntry entry)) continue;
                string property = s.Substring(bar + 1);
                foreach (TextureEntry t in entry.Textures)
                    if (t.PropertyName == property) t.Selected = true;
            }
            // Renderers that no longer load (deleted, scene closed) are left out; an older session has none: "Other materials".
            if (data.renderers != null)
                foreach (string s in data.renderers)
                {
                    int bar = s.IndexOf('|');
                    if (bar <= 0 || !int.TryParse(s.Substring(0, bar), out int index) || !indexToEntry.TryGetValue(index, out MaterialEntry entry)) continue;
                    Renderer r = FromId<Renderer>(s.Substring(bar + 1));
                    if (r != null && !entry.Renderers.Contains(r)) entry.Renderers.Add(r);
                }
            if (data.syncFolded != null) foreach (string s in data.syncFolded) _sync.Folded.Add(s);
            _sync.Source = FromId<Material>(data.syncSource);
            _sync.Search = data.syncSearch ?? "";
            foreach (string id in data.syncChecked)
            {
                Material m = FromId<Material>(id);
                if (m != null) _sync.Checked.Add(m);
            }
            foreach (string s in data.syncTicked)
            {
                int eq = s.LastIndexOf('=');
                if (eq > 0) _syncTicked[s.Substring(0, eq)] = s.Substring(eq + 1) == "1";
            }
            foreach (string s in data.syncOpen) _syncOpen.Add(s);
            _maskMeshFolded = data.maskMeshFolded;
            _maskPackFolded = data.maskPackFolded;
            _maskLevelsFolded = data.maskLevelsFolded;
            _maskRgbaMode = Mathf.Clamp(data.maskRgbaMode, 0, 1);
            // The kept tab (every tab is open, also with an empty list).
            _tab = TabFromSession(data.tabIndex2, data.tabIndex, data.tab);
            _materialsOpen = data.materialsOpen;
        }

        private void SaveSession()
        {
            SessionState.SetString(SessionKey, JsonUtility.ToJson(BuildSession()));
        }

        private void LoadSession()
        {
            string json = SessionState.GetString(SessionKey, "");
            if (string.IsNullOrEmpty(json)) return;
            try { RestoreSession(JsonUtility.FromJson<SessionData>(json)); }
            catch (Exception ex)   // an unreadable state from an older version: start empty
            {
                Debug.LogWarning("Texture Extractor: the saved window state could not be read, starting empty. " + ex.Message);
            }
        }

        // Closing the window (not a compile or Play mode) empties the list, as before.
        private void OnDestroy()
        {
            SessionState.EraseString(SessionKey);
            MaskPaintLayer.EraseSession();
        }
    }
}
#endif
