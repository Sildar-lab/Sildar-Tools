using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Sildar.ToggleTweak.Editor
{
    // Opens a clip in Unity's Animation window on the avatar, so scrubbing moves the avatar. The window only keeps a clip that the
    // root Animator's controller holds, and a VRChat avatar's Animator has none; so while a clip is open, a temporary controller
    // (in memory, HideFlags.DontSave, never an asset) holding only that clip sits on the Animator. Close() puts the old controller
    // back; it runs on the next Open, scene save / close, Prefab Mode save, Play mode, script reload, quit, and when TT's window closes or
    // changes tab. Apply Overrides on the avatar's prefab puts the old controller back into the prefab file (RepairPrefabAfterApply).
    internal static class AnimationWindowBridge
    {
        private static Animator tempAnimator;
        private static RuntimeAnimatorController previousController;
        private static AnimatorController tempController;

        [InitializeOnLoadMethod]
        private static void Hook()
        {
            EditorSceneManager.sceneSaving += (scene, path) => Close();
            EditorSceneManager.sceneClosing += (scene, removing) => Close();
            EditorApplication.playModeStateChanged += state => Close();
            AssemblyReloadEvents.beforeAssemblyReload += Close;
            EditorApplication.quitting += Close;
            // A prefab saved in Prefab Mode, or Apply Overrides on a prefab instance, must not keep the temporary controller
            // (the prefab file lost its Animator controller; audit TAB-7).
            PrefabStage.prefabSaving += root => Close();
            PrefabUtility.prefabInstanceUpdated += RepairPrefabAfterApply;
        }

        // Apply Overrides wrote the temporary controller (saved as nothing) into the prefab file: put the old controller back there.
        private static void RepairPrefabAfterApply(GameObject instanceRoot)
        {
            if (tempController == null || tempAnimator == null || instanceRoot == null ||
                !tempAnimator.transform.IsChildOf(instanceRoot.transform))
                return;
            Animator source = PrefabUtility.GetCorrespondingObjectFromSource(tempAnimator);
            // Only when the prefab took the temporary controller (an Apply while the clip is open): it holds it, or already nothing
            // (it is never saved), while the avatar had a controller. A prefab with its own other controller is never touched.
            if (source == null || previousController == null ||
                (source.runtimeAnimatorController != null && source.runtimeAnimatorController != tempController))
                return;
            string path = AssetDatabase.GetAssetPath(source);
            if (string.IsNullOrEmpty(path))
                return;
            source.runtimeAnimatorController = previousController;
            EditorUtility.SetDirty(source);
            PrefabUtility.SavePrefabAsset(source.transform.root.gameObject);
        }

        // True while the temporary controller sits on an Animator.
        public static bool IsOpen => tempController != null;

        // Opens the Animation window with the clip on the avatar root. No Animator on the root (or no root): the window opens with the
        // clip asset selected (no avatar preview) and the result is false.
        public static bool Open(GameObject avatarRoot, AnimationClip clip)
        {
            Close();
            if (clip == null)
                return false;
            TogglePreview.Stop(); // TT's Scene preview and the Animation window preview would both sample the avatar

            AnimationWindow window = EditorWindow.GetWindow<AnimationWindow>();
            window.Show();
            window.Focus();
            Animator animator = avatarRoot != null ? avatarRoot.GetComponent<Animator>() : null;
            if (!Install(animator, clip))
            {
                AssetShow.Show(clip);
                return false;
            }
            Selection.activeGameObject = avatarRoot;
            window.animationClip = clip;
            // An open window reads the new selection a frame later and then drops a clip set before that: set it again on the
            // next editor updates until it holds.
            pendingWindow = window;
            pendingClip = clip;
            pendingFrames = 0;
            EditorApplication.update -= SetPendingClip;
            EditorApplication.update += SetPendingClip;
            return true;
        }

        private static AnimationWindow pendingWindow;
        private static AnimationClip pendingClip;
        private static int pendingFrames;

        private static void SetPendingClip()
        {
            pendingFrames++;
            bool gone = pendingWindow == null || pendingClip == null || tempController == null;
            if (!gone && pendingWindow.animationClip != pendingClip)
                pendingWindow.animationClip = pendingClip;
            if (gone || pendingFrames >= 10)
            {
                EditorApplication.update -= SetPendingClip;
                pendingWindow = null;
                pendingClip = null;
            }
        }

        // Puts a temporary controller holding only this clip on the Animator and remembers the old one. Tests call it directly.
        internal static bool Install(Animator animator, AnimationClip clip)
        {
            Close();
            if (animator == null || clip == null)
                return false;
            var controller = new AnimatorController { name = "Toggle Tweak preview (temporary)", hideFlags = HideFlags.DontSave };
            controller.AddLayer("Base Layer");
            AnimatorStateMachine machine = controller.layers[0].stateMachine;
            machine.hideFlags = HideFlags.DontSave;
            AnimatorState state = machine.AddState(clip.name);
            state.hideFlags = HideFlags.DontSave;
            state.motion = clip;

            tempAnimator = animator;
            previousController = animator.runtimeAnimatorController;
            tempController = controller;
            animator.runtimeAnimatorController = controller;
            return true;
        }

        // Stops the Animation window preview and puts the old controller back. Safe to call any time, also twice or after the
        // avatar was deleted.
        public static void Close()
        {
            if (tempController == null)
                return;
            foreach (AnimationWindow window in Resources.FindObjectsOfTypeAll<AnimationWindow>())
            {
                if (window != null && window.previewing)
                    window.previewing = false;
            }
            if (tempAnimator != null && tempAnimator.runtimeAnimatorController == tempController)
                tempAnimator.runtimeAnimatorController = previousController;
            AnimatorController controller = tempController;
            tempAnimator = null;
            previousController = null;
            tempController = null;
            foreach (AnimatorControllerLayer layer in controller.layers)
            {
                if (layer.stateMachine == null)
                    continue;
                foreach (ChildAnimatorState child in layer.stateMachine.states)
                    Object.DestroyImmediate(child.state);
                Object.DestroyImmediate(layer.stateMachine);
            }
            Object.DestroyImmediate(controller);
        }
    }
}
