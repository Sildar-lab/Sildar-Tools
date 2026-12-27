using UnityEditor;
using UnityEngine;

namespace Sildar.ToggleTweak.Editor
{
    // Stores the avatar root as a persistent scene identifier. A project asset cannot
    // hold a direct reference to a scene object, but a GlobalObjectId string survives
    // closing and reopening the scene.
    internal static class AvatarReference
    {
        public static string ToId(GameObject avatar)
        {
            if (avatar == null)
                return "";

            return GlobalObjectId.GetGlobalObjectIdSlow(avatar).ToString();
        }

        public static GameObject FromId(string id)
        {
            if (string.IsNullOrEmpty(id))
                return null;

            // TryParse refuses the id of an object in an unsaved scene (no scene GUID), so it falls through to the scene search.
            GameObject found = GlobalObjectId.TryParse(id, out GlobalObjectId globalId)
                ? GlobalObjectId.GlobalObjectIdentifierToObjectSlow(globalId) as GameObject
                : null;
            return found != null ? found : SceneAvatarWithId(id);
        }

        // Direct resolving fails for objects in an unsaved scene (no scene GUID in the id) and sometimes right after a scene
        // reload. Then the id is compared with the ids of the scene's avatars. Without this, the first avatar of an unsaved
        // scene looked "gone" and its data was handed to the second avatar (full-review notes, 2026-11-14).
        private static GameObject SceneAvatarWithId(string id)
        {
            if (EditorApplication.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode)
                return null;
            var avatars = new System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<GameObject, string>>();
            foreach (VRC.SDK3.Avatars.Components.VRCAvatarDescriptor d in AvatarDescriptorUtility.SceneAvatars())
                if (d != null)
                    avatars.Add(new System.Collections.Generic.KeyValuePair<GameObject, string>(d.gameObject, ToId(d.gameObject)));
            return MatchId(id, avatars);
        }

        // The id of an object in an unsaved scene has an all-zero scene GUID.
        private const string NoSceneGuid = "00000000000000000000000000000000";

        // True for an id made while its scene was not saved yet ("GlobalObjectId_V1-2-000...0-<object>-<prefab>").
        public static bool IsUnsavedSceneId(string id)
        {
            return ObjectPart(id, out string sceneGuid) != null && sceneGuid == NoSceneGuid;
        }

        // "GlobalObjectId_V1-<type>-<scene guid>-<object id>-<prefab id>": "<type>-<object id>-<prefab id>", or null.
        private static string ObjectPart(string id, out string sceneGuid)
        {
            sceneGuid = null;
            string[] parts = (id ?? "").Split('-');
            if (parts.Length != 5)
                return null;
            sceneGuid = parts[2];
            return parts[1] + "-" + parts[3] + "-" + parts[4];
        }

        // The avatar whose id is this id. An id made in an unsaved scene also matches the same object once its scene is
        // saved: the scene GUID is then filled in, the object part stays the same. Without this, data made before the first
        // save looked avatar-less after it and the next avatar picked took it over (2026-11-15 click test). Only one
        // such match counts; two (the same object id in two saved scenes) give none.
        internal static GameObject MatchId(string id, System.Collections.Generic.IEnumerable<System.Collections.Generic.KeyValuePair<GameObject, string>> avatars)
        {
            string objectPart = IsUnsavedSceneId(id) ? ObjectPart(id, out _) : null;
            GameObject saved = null;
            int savedCount = 0;
            foreach (var pair in avatars)
            {
                if (pair.Key == null)
                    continue;
                if (pair.Value == id)
                    return pair.Key;
                if (objectPart != null && !IsUnsavedSceneId(pair.Value) && ObjectPart(pair.Value, out _) == objectPart)
                {
                    saved = pair.Key;
                    savedCount++;
                }
            }
            return savedCount == 1 ? saved : null;
        }
    }

    internal static class ToggleAssetManager
    {
        // Trash folder of older versions (before it moved into the project folder).
        public const string LegacyTrash = "Assets/_ToggleTweak_Trash";

        // Fixed places for every file the tools make (dcain, Nov 9): "Assets/Sildar/TT/<avatar name>/..." and "Assets/Sildar/CT/".
        public const string DataRoot = "Assets/Sildar";
        public const string TtRoot = DataRoot + "/TT";
        public const string CtRoot = DataRoot + "/CT";

        // The folder for a NEW project: "Assets/Sildar/TT/<avatar name>". A folder that is already used gets a number.
        // Null when the avatar name gives no folder name.
        public static string NewProjectFolder(GameObject avatar)
        {
            string name = AvatarFolderName(avatar);
            if (name == null)
                return null;
            string folder = AvatarFolderIn(TtRoot, name);
            return AssetDatabase.IsValidFolder(folder) ? AssetDatabase.GenerateUniqueAssetPath(folder) : folder;
        }

        // The data assets (Toggle Tweak or Component Tweak) whose avatar is this avatar, read by the field name avatarGlobalId.
        // The one in the avatar's own folder comes first. Backup copies in a "Trash" folder are left out: they have the
        // same avatar id as the real data.
        public static System.Collections.Generic.List<T> FindDataFor<T>(GameObject avatar) where T : ScriptableObject
        {
            var list = new System.Collections.Generic.List<T>();
            if (avatar == null)
                return list;
            string id = AvatarReference.ToId(avatar);
            foreach (string guid in AssetDatabase.FindAssets("t:" + typeof(T).Name))
            {
                string assetPath = AssetDatabase.GUIDToAssetPath(guid);
                if (assetPath.Contains("/Trash/"))
                    continue;
                var asset = AssetDatabase.LoadAssetAtPath<T>(assetPath);
                if (asset == null)
                    continue;
                using (var so = new SerializedObject(asset))
                {
                    SerializedProperty p = so.FindProperty("avatarGlobalId");
                    // An id from before the scene was first saved still names this avatar (AvatarReference.MatchId).
                    if (p != null && p.propertyType == SerializedPropertyType.String &&
                        (p.stringValue == id || AvatarReference.IsUnsavedSceneId(p.stringValue) && AvatarReference.FromId(p.stringValue) == avatar))
                        list.Add(asset);
                }
            }
            // First: in the avatar's own folder (TT) or named after the avatar (CT "CT<avatar>.asset"), then by path.
            string name = AvatarFolderName(avatar) ?? "";
            string own = "/" + name + "/";
            System.Func<string, int> rank = path =>
                path.Contains(own) ? 0
                : System.IO.Path.GetFileNameWithoutExtension(path).EndsWith(name, System.StringComparison.Ordinal) ? 1 : 2;
            list.Sort((a, b) =>
            {
                string pa = AssetDatabase.GetAssetPath(a), pb = AssetDatabase.GetAssetPath(b);
                int ra = rank(pa), rb = rank(pb);
                return ra != rb ? ra.CompareTo(rb) : string.CompareOrdinal(pa, pb);
            });
            return list;
        }

        // True when data with this avatar id may become the data of this avatar: it has no avatar, it already is this
        // avatar's, or its avatar is gone from a scene that is open (deleted). False when its avatar is in the open scenes,
        // or its id names a saved scene that is not loaded now: that avatar still exists, so its data is never re-pointed
        // (the old BelongsToOtherAvatar saw "scene not loaded" as "avatar gone"; audit 2026-11-16 CT-SET-1).
        public static bool DataMayMoveTo(string dataAvatarId, GameObject avatar)
        {
            if (string.IsNullOrEmpty(dataAvatarId) || avatar == null)
                return true;
            GameObject owner = AvatarReference.FromId(dataAvatarId);
            if (owner != null)
                return owner == avatar;
            if (AvatarReference.IsUnsavedSceneId(dataAvatarId) || !GlobalObjectId.TryParse(dataAvatarId, out GlobalObjectId id))
                return true;
            string scenePath = AssetDatabase.GUIDToAssetPath(id.assetGUID.ToString());
            if (string.IsNullOrEmpty(scenePath))
                return true; // the scene file is gone too
            return UnityEngine.SceneManagement.SceneManager.GetSceneByPath(scenePath).isLoaded;
        }

        // True when the project folder is inside "Assets/Sildar/TT".
        public static bool IsInStandardPlace(ToggleTweakProjectData project)
        {
            string root = project != null ? (project.assetRoot ?? "").TrimEnd('/') : "";
            return root.StartsWith(TtRoot + "/", System.StringComparison.Ordinal);
        }

        // The folder was renamed or moved: assetRoot names no folder, but the data file still lies in <X>/Configurations, so
        // <X> is the project folder. A valid assetRoot is never touched. No Undo and no SaveAssets on purpose: it runs by
        // itself (also while a plan is only shown) and can repeat safely. True when it changed the folder; with `write` false it
        // changes nothing and says whether it would.
        public static bool RepairRoot(ToggleTweakProjectData project, bool write = true)
        {
            if (project == null)
                return false;
            string old = (project.assetRoot ?? "").TrimEnd('/');
            if (old.Length > 0 && AssetDatabase.IsValidFolder(old))
                return false;
            string path = AssetDatabase.GetAssetPath(project);
            int end = string.IsNullOrEmpty(path) ? -1 : path.LastIndexOf("/Configurations/", System.StringComparison.Ordinal);
            if (end <= 0 || end != path.LastIndexOf('/') - "/Configurations".Length)
                return false;
            if (!write)
                return true;
            project.assetRoot = path.Substring(0, end);
            EditorUtility.SetDirty(project);
            ActionLog.Add("Asset folder", (old.Length == 0 ? "No folder was set." : "The folder '" + old + "' is gone.") +
                          " Toggle Tweak uses '" + project.assetRoot + "' now, where the data file is.", ActionLevel.Ok);
            return true;
        }

        // "<assetRoot>/Duplicates": the TT_ copies of FX, Parameters and Menu. Without a project: "Assets/Sildar/TT/<avatar>/Duplicates".
        public static string DuplicatesFolder(ToggleTweakProjectData project, GameObject avatar)
        {
            if (project != null && !string.IsNullOrEmpty(project.assetRoot))
                return project.assetRoot.TrimEnd('/') + "/Duplicates";
            return AvatarFolderIn(TtRoot, AvatarFolderName(avatar) ?? "Avatar") + "/Duplicates";
        }

        // "<assetRoot>/Trash". Without a project: the old trash folder.
        public static string TrashFolder(ToggleTweakProjectData project)
        {
            if (project == null || string.IsNullOrEmpty(project.assetRoot))
                return LegacyTrash;
            return project.assetRoot.TrimEnd('/') + "/Trash";
        }

        // File name of a NEW data asset: "TT" + the cleaned avatar name, e.g. "TTMy Avatar 2.1.asset".
        // This is the only place that builds the name. Existing data assets keep their name (they are found by type, never by name).
        public const string ProjectFilePrefix = "TT";
        private const string FallbackProjectFileName = "ToggleTweakProject.asset";

        public static string ProjectFileName(GameObject avatar)
        {
            string name = AvatarFolderName(avatar);
            return name == null ? FallbackProjectFileName : ProjectFilePrefix + name + ".asset";
        }

        // The folder name for an avatar: its name without characters that are not valid in folder names. Null when nothing is left.
        public static string AvatarFolderName(GameObject avatar)
        {
            if (avatar == null)
                return null;
            string name = avatar.name ?? "";
            foreach (char invalid in System.IO.Path.GetInvalidFileNameChars())
                name = name.Replace(invalid.ToString(), "");
            name = name.Trim().TrimEnd('.');
            return name.Length == 0 ? null : name;
        }

        // "<parentFolder>/<avatar name>" (the folder may not exist yet).
        public static string AvatarFolderIn(string parentFolder, string folderName)
        {
            return parentFolder.TrimEnd('/') + "/" + folderName;
        }

        // True when the folder exists and holds a Toggle Tweak project.
        public static bool FolderHasProject(string folder)
        {
            return AssetDatabase.IsValidFolder(folder) &&
                   AssetDatabase.FindAssets("t:ToggleTweakProjectData", new[] { folder }).Length > 0;
        }

        // Creates the folder (if needed) and the project data in it. All files of the project go inside this folder.
        public static ToggleTweakProjectData CreateProjectDataInFolder(string folder, GameObject avatar)
        {
            if (string.IsNullOrEmpty(folder) || !folder.StartsWith("Assets/", System.StringComparison.Ordinal))
                throw new System.ArgumentException("Choose a valid folder inside Assets.");
            return CreateProjectData(EnsureFolder(folder), avatar);
        }

        // Moves the whole project folder to the folder "destination" ("<chosen folder>/<avatar name>"). Unity keeps every link
        // (GUIDs), so the avatar, menus and clips keep working. Returns an error text, or null.
        public static string MoveProjectFolder(ToggleTweakProjectData project, string destination, bool moveLegacyTrash)
        {
            string oldRoot = (project.assetRoot ?? "").TrimEnd('/');
            if (!AssetDatabase.IsValidFolder(oldRoot))
                return "The current project folder was not found: " + oldRoot;
            if (string.IsNullOrEmpty(destination) || !destination.StartsWith("Assets/", System.StringComparison.Ordinal))
                return "Choose a valid folder inside Assets.";
            destination = destination.TrimEnd('/');
            if (destination == oldRoot)
                return "The project folder is already there.";
            if (destination.StartsWith(oldRoot + "/", System.StringComparison.Ordinal))
                return "The new place cannot be inside the current project folder.";
            string newParent = System.IO.Path.GetDirectoryName(destination).Replace('\\', '/');
            if (!AssetDatabase.IsValidFolder(newParent))
                return "Choose a valid folder inside Assets.";
            if (AssetDatabase.IsValidFolder(destination))
                return "'" + destination + "' already exists. Choose another folder, or rename or remove that folder first.";

            string error = AssetDatabase.MoveAsset(oldRoot, destination);
            if (!string.IsNullOrEmpty(error))
                return error;

            // The folder move itself cannot be undone, so the new path is not an Undo step either
            // (Ctrl+Z would point the data back at the old, now empty place).
            project.assetRoot = destination;
            EditorUtility.SetDirty(project);

            if (moveLegacyTrash && AssetDatabase.IsValidFolder(LegacyTrash))
            {
                string trash = TrashFolder(project);
                if (!AssetDatabase.IsValidFolder(trash))
                {
                    error = AssetDatabase.MoveAsset(LegacyTrash, trash);
                }
                else
                {
                    foreach (string sub in AssetDatabase.GetSubFolders(LegacyTrash))
                    {
                        string target = trash + "/" + System.IO.Path.GetFileName(sub);
                        if (!AssetDatabase.IsValidFolder(target))
                            error = AssetDatabase.MoveAsset(sub, target) ?? error;
                    }
                }
                if (!string.IsNullOrEmpty(error))
                    return "The project folder was moved, but the old trash folder could not be moved: " + error;
            }

            AssetDatabase.SaveAssets();
            return null;
        }

        // Copies a menu into "<assetRoot>/Menus". A file with the same name is reused, unless a group, an extra page or a
        // Choice card uses it (then _Copy, _Copy2 ...), like the menu copies of Import Menu.
        public static VRC.SDK3.Avatars.ScriptableObjects.VRCExpressionsMenu CopyMenuIntoProject(
            ToggleTweakProjectData project, VRC.SDK3.Avatars.ScriptableObjects.VRCExpressionsMenu source)
        {
            string folder = EnsureFolder(project.assetRoot.TrimEnd('/') + "/Menus");
            string baseName = string.Join("_", source.name.Split(System.IO.Path.GetInvalidFileNameChars()));
            string sourcePath = AssetDatabase.GetAssetPath(source);
            string path = folder + "/" + baseName + ".asset";
            int number = 0;
            while (path == sourcePath ||
                   GameObjectToggleBuilder.MenuFileInUse(project,
                       AssetDatabase.LoadAssetAtPath<VRC.SDK3.Avatars.ScriptableObjects.VRCExpressionsMenu>(path)))
            {
                number++;
                path = folder + "/" + baseName + "_Copy" + (number > 1 ? number.ToString() : "") + ".asset";
            }

            var copy = AssetDatabase.LoadAssetAtPath<VRC.SDK3.Avatars.ScriptableObjects.VRCExpressionsMenu>(path);
            if (copy == null)
            {
                copy = ScriptableObject.CreateInstance<VRC.SDK3.Avatars.ScriptableObjects.VRCExpressionsMenu>();
                AssetDatabase.CreateAsset(copy, path);
            }
            EditorUtility.CopySerialized(source, copy);
            copy.name = System.IO.Path.GetFileNameWithoutExtension(path);
            EditorUtility.SetDirty(copy);
            AssetDatabase.SaveAssets();
            return copy;
        }

        public static bool IsInProjectFolder(ToggleTweakProjectData project, UnityEngine.Object asset)
        {
            string path = AssetDatabase.GetAssetPath(asset);
            string root = (project.assetRoot ?? "").TrimEnd('/');
            return root.Length > 0 && path.StartsWith(root + "/", System.StringComparison.Ordinal);
        }

        public static ToggleTweakProjectData CreateProjectData(string rootFolder, GameObject avatar)
        {
            if (string.IsNullOrEmpty(rootFolder) || !AssetDatabase.IsValidFolder(rootFolder))
                throw new System.ArgumentException("Choose a valid folder inside Assets.");

            string configFolder = EnsureFolder(rootFolder.TrimEnd('/') + "/Configurations");
            string assetPath = AssetDatabase.GenerateUniqueAssetPath(
                configFolder + "/" + ProjectFileName(avatar));

            ToggleTweakProjectData data =
                ScriptableObject.CreateInstance<ToggleTweakProjectData>();

            data.assetRoot = rootFolder.TrimEnd('/');
            data.avatarGlobalId = AvatarReference.ToId(avatar);
            data.dataVersion = ToggleTweakProjectData.CurrentDataVersion; // new data needs no upgrade (audit T5)
            data.EnsureIds();

            AssetDatabase.CreateAsset(data, assetPath);
            AssetDatabase.SaveAssets();

            return data;
        }

        // Folders made during an asset batch (BeginAssetBatch): Unity's IsValidFolder only sees them after the batch, so
        // without this list a second EnsureFolder of the same folder would make "Menus 1". Null = no batch.
        private static System.Collections.Generic.HashSet<string> batchFolders;
        private static int assetBatchDepth;

        // Apply all / Apply menu: the files are written as before, but Unity imports them once at EndAssetBatch instead of
        // after each new file. Every Begin must have its End in a finally (while a batch runs, Unity imports nothing).
        internal static void BeginAssetBatch()
        {
            if (assetBatchDepth++ > 0)
                return;
            batchFolders = new System.Collections.Generic.HashSet<string>();
            AssetDatabase.StartAssetEditing();
        }

        internal static void EndAssetBatch()
        {
            if (assetBatchDepth == 0 || --assetBatchDepth > 0)
                return;
            batchFolders = null;
            AssetDatabase.StopAssetEditing();
        }

        // A rename or move of a file does not belong in a batch (InAssetBatch): the save at its end writes the old path again.
        internal static bool InAssetBatch { get { return assetBatchDepth > 0; } }

        // Creates the folder and any missing parent folders. Never deletes anything.
        public static string EnsureFolder(string folderPath)
        {
            folderPath = folderPath.TrimEnd('/');
            if (AssetDatabase.IsValidFolder(folderPath) || (batchFolders != null && batchFolders.Contains(folderPath)))
                return folderPath;

            string parent = string.IsNullOrEmpty(folderPath) ? null : System.IO.Path.GetDirectoryName(folderPath);
            if (string.IsNullOrEmpty(parent))
                throw new System.ArgumentException("Not a folder inside Assets: '" + folderPath + "'.");
            parent = parent.Replace('\\', '/');
            string name = System.IO.Path.GetFileName(folderPath);

            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, name);
            if (batchFolders != null)
                batchFolders.Add(folderPath);
            return folderPath;
        }
    }
}
