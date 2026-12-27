using UnityEditor;
using UnityEngine;
using VRC.SDK3A.Editor;
using VRC.SDKBase.Editor.BuildPipeline;

namespace Sildar.ToggleTweak.Editor
{
    // "Apply with VRC build": the VRChat SDK asks every IVRCSDKBuildRequestedCallback before it builds. This one applies what
    // Toggle Tweak has not applied yet to the avatar that is selected in the SDK Builder (BuildApply.Run), and stops the
    // build when something cannot be applied. It lives in its own assembly, so an SDK that does not match only switches this
    // hook off, not the whole tool. The setting is in the Settings tab (on by default).
    public class BuildApplyCallback : IVRCSDKBuildRequestedCallback
    {
        // Early, so the avatar is complete before the other build callbacks look at it.
        public int callbackOrder { get { return -5000; } }

        public bool OnBuildRequested(VRCSDKRequestedBuildType requestedBuildType)
        {
            if (requestedBuildType != VRCSDKRequestedBuildType.Avatar || !BuildApply.Enabled)
                return true;
            // Applying writes assets and Undo steps: not while Unity is in or entering Play mode.
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                return true;

            GameObject avatar = null;
            if (EditorWindow.HasOpenInstances<VRCSdkControlPanel>() &&
                VRCSdkControlPanel.TryGetBuilder<IVRCSdkAvatarBuilderApi>(out IVRCSdkAvatarBuilderApi builder))
                avatar = builder.SelectedAvatar;
            if (avatar == null)
            {
                Debug.LogWarning("Toggle Tweak: the avatar of this build was not found, so nothing was applied before the build.");
                return true;
            }

            BuildApplyResult result = BuildApply.Run(avatar);
            switch (result.status)
            {
                case BuildApplyStatus.Applied:
                    Debug.Log("Toggle Tweak: " + result.message + " before the build of '" + avatar.name + "'.");
                    return true;
                case BuildApplyStatus.Blocked:
                    int choice = EditorUtility.DisplayDialogComplex(ToggleTweakUi.DialogTitle,
                        "Toggle Tweak could not apply everything before the build of '" + avatar.name + "', so the build was stopped.\n\n" +
                        result.message + "\n\nFix this in Toggle Tweak, switch off 'Apply with VRC build' in its Settings tab, " +
                        "or upload without applying (this build only).", "Open Toggle Tweak", "Stop build", "Upload without applying (this build only)");
                    if (BuildApply.BlockedDialogAllowsBuild(choice))
                    {
                        Debug.LogWarning("Toggle Tweak: '" + avatar.name + "' is uploaded without applying what Toggle Tweak could not apply (this build only).");
                        return true;
                    }
                    // Not inside the SDK's build call: the window opens when the stopped build is over.
                    if (BuildApply.BlockedDialogOpensTool(choice))
                        EditorApplication.delayCall += () => ToggleTweakWindow.OpenFor(avatar);
                    return false;
                default:
                    return true;
            }
        }
    }
}
