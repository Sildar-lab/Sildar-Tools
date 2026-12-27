using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Sildar.ToggleTweak.Editor;

namespace Sildar.ComponentTweak.Editor
{
    // Component Tweak's part of an avatar's setup: its data file "Assets/Sildar/CT/CT<avatar>.asset" (a used name gets a number).
    [InitializeOnLoad]
    internal sealed class CtSetupPart : SetupPart
    {
        static CtSetupPart()
        {
            SetupParts.Register(new CtSetupPart());
        }

        public override string Name { get { return "Component Tweak"; } }
        public override Type DataType { get { return typeof(ComponentTweakProjectData); } }

        public override ScriptableObject Find(GameObject avatar) { return ToggleAssetManager.FindDataFor<ComponentTweakProjectData>(avatar).FirstOrDefault(); }
        public override string PlaceFor(GameObject avatar) { return ToggleAssetManager.CtRoot; }

        public override ScriptableObject Create(GameObject avatar)
        {
            var data = ScriptableObject.CreateInstance<ComponentTweakProjectData>();
            data.avatarGlobalId = AvatarReference.ToId(avatar);
            AssetDatabase.CreateAsset(data, NewPath(avatar));
            AssetDatabase.SaveAssets();
            return data;
        }

        // Everything is copied as it is (the data holds names and paths inside the avatar), only the old clean reports are not.
        public override ScriptableObject CopyData(GameObject original, GameObject copy)
        {
            List<ComponentTweakProjectData> own = ToggleAssetManager.FindDataFor<ComponentTweakProjectData>(original);
            if (own.Count == 0)
                return null;
            string path = NewPath(copy);
            ComponentTweakProjectData data = UnityEngine.Object.Instantiate(own[0]); // also what is not saved to its file yet
            data.avatarGlobalId = AvatarReference.ToId(copy);
            data.cleanReports.Clear();
            AssetDatabase.CreateAsset(data, path);
            AssetDatabase.SaveAssetIfDirty(data);
            if (AssetDatabase.LoadAssetAtPath<ComponentTweakProjectData>(path) == null)
                throw new InvalidOperationException("Could not make '" + path + "'.");
            return data;
        }

        private static string NewPath(GameObject avatar)
        {
            string folder = ToggleAssetManager.EnsureFolder(ToggleAssetManager.CtRoot);
            string name = ToggleAssetManager.AvatarFolderName(avatar);
            return AssetDatabase.GenerateUniqueAssetPath(folder + "/" + (name == null ? "ComponentTweakProject.asset" : "CT" + name + ".asset"));
        }
    }
}
