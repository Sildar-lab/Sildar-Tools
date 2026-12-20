using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using VRC.SDK3.Avatars.Components;

namespace Sildar.ToggleTweak.Editor
{
    // Icon Maker studio: a hidden PreviewRenderUtility scene with a copy of the avatar (only Transforms, mesh renderers,
    // mesh filters and the Animator are kept: VRChat, PhysBone, Modular Avatar and every other script is removed, so
    // nothing runs or writes), studio lights (Soft front, Rim, Top, Flat), a camera that frames the focus from an angle
    // preset plus orbit, and Shot() = a square RGBA picture with a transparent background. The scene avatar is never
    // changed. Dispose() removes the copy.
    internal sealed class IconStudio : IDisposable
    {
        public const int DefaultSize = 256;
        const float FieldOfView = 30f;

        readonly GameObject source;
        PreviewRenderUtility pru;
        GameObject copy;
        Material dim;

        // Each copy renderer's state right after the copy was made, put back before every shot.
        readonly List<(Renderer r, bool enabled, Material[] mats)> rendererState = new List<(Renderer, bool, Material[])>();
        readonly List<(GameObject go, bool active)> activeState = new List<(GameObject, bool)>();

        // The upper arm bones of the copy and their local rotation as made, for the Pose (humanoid avatars only).
        readonly List<(Transform arm, Transform next, Quaternion local)> armState = new List<(Transform, Transform, Quaternion)>();

        public const float APoseDegrees = 40f;

        // Modular Avatar outfits (Merge Armature): each outfit bone, the body bone it merges onto, its pose relative to
        // that body bone and its local state as made. A pose turns only body bones; the outfit bones follow them, as MA's
        // armature lock does in the Scene (the copy has no MA scripts). Found on an MA test avatar, 2026-12-18.
        readonly List<(Transform outfit, Transform body, Vector3 relPos, Quaternion relRot, Vector3 localPos, Quaternion localRot)> follow =
            new List<(Transform, Transform, Vector3, Quaternion, Vector3, Quaternion)>();

        // Pose Idle: every copy bone's local state as made (taken the first time Idle is used) and the idle clip.
        List<(Transform t, Vector3 pos, Quaternion rot, Vector3 scale)> boneState;
        bool idleSearched;
        AnimationClip idleClip;
        bool idleApplied;

        // True when the avatar (or the VRChat standing pose) gives an idle clip for Pose Idle.
        public bool HasIdle { get { FindIdle(); return idleClip != null; } }

        public GameObject Copy => copy;

        public IconStudio(GameObject avatar)
        {
            source = avatar ?? throw new ArgumentNullException(nameof(avatar));
            pru = new PreviewRenderUtility();
            copy = MakeCopy(avatar, out List<(Transform outfit, Transform body)> outfitPairs);
            pru.AddSingleGO(copy);
            foreach (var (o, b) in outfitPairs)
                if (o != null && b != null)
                {
                    Quaternion inv = Quaternion.Inverse(b.rotation);
                    follow.Add((o, b, inv * (o.position - b.position), inv * o.rotation, o.localPosition, o.localRotation));
                }
            foreach (Renderer r in copy.GetComponentsInChildren<Renderer>(true))
            {
                rendererState.Add((r, r.enabled, r.sharedMaterials));
                // Skin matrices are otherwise made once per editor frame: a second shot in the same frame with another
                // pose drew the first pose (an MA test avatar: "As is" then Idle gave two T-poses; also Make missing / Remake all).
                if (r is SkinnedMeshRenderer smr)
                    smr.forceMatrixRecalculationPerRender = true;
            }
            foreach (Transform t in copy.GetComponentsInChildren<Transform>(true))
                activeState.Add((t.gameObject, t.gameObject.activeSelf));
            CollectArms(avatar);
            Shader unlit = Shader.Find("Unlit/Color");
            if (unlit != null)
            {
                dim = new Material(unlit) { hideFlags = HideFlags.HideAndDontSave };
                dim.color = new Color(0.35f, 0.35f, 0.38f, 1f);
            }
        }

        // The copy: made under an inactive holder (so no script wakes up), stripped, then placed at the origin facing +Z.
        static GameObject MakeCopy(GameObject avatar, out List<(Transform outfit, Transform body)> outfitPairs)
        {
            var holder = new GameObject("TT Icon Studio holder") { hideFlags = HideFlags.HideAndDontSave };
            holder.SetActive(false);
            try
            {
                GameObject c = UnityEngine.Object.Instantiate(avatar, holder.transform, false);
                c.name = avatar.name;
                outfitPairs = OutfitPairs(c); // before Strip: it reads the MA components
                Strip(c);
                c.transform.SetParent(null, false);
                c.transform.localPosition = Vector3.zero;
                c.transform.localRotation = Quaternion.identity;
                c.hideFlags = HideFlags.HideAndDontSave;
                c.SetActive(true);
                return c;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(holder);
            }
        }

        // Modular Avatar Merge Armature, read by field name (TT has no MA reference): the outfit armature's bones and the
        // avatar bones of the same name (prefix / suffix removed) they merge onto at build time, parents before children.
        internal static List<(Transform outfit, Transform body)> OutfitPairs(GameObject root)
        {
            var pairs = new List<(Transform, Transform)>();
            foreach (Component c in root.GetComponentsInChildren<Component>(true))
            {
                if (c == null || c.GetType().Name != "ModularAvatarMergeArmature")
                    continue;
                var so = new SerializedObject(c);
                string path = so.FindProperty("mergeTarget.referencePath")?.stringValue;
                Transform target = string.IsNullOrEmpty(path) ? null : root.transform.Find(path);
                if (target == null || target == c.transform)
                    continue;
                PairChildren(c.transform, target, so.FindProperty("prefix")?.stringValue ?? "",
                    so.FindProperty("suffix")?.stringValue ?? "", pairs);
            }
            return pairs;
        }

        internal static void PairChildren(Transform outfit, Transform body, string prefix, string suffix, List<(Transform, Transform)> pairs)
        {
            foreach (Transform o in outfit)
            {
                string name = o.name;
                if (prefix.Length > 0 && name.StartsWith(prefix, StringComparison.Ordinal))
                    name = name.Substring(prefix.Length);
                if (suffix.Length > 0 && name.EndsWith(suffix, StringComparison.Ordinal))
                    name = name.Substring(0, name.Length - suffix.Length);
                Transform b = body.Find(name);
                if (b == null || b == o)
                    continue;
                pairs.Add((o, b));
                PairChildren(o, b, prefix, suffix, pairs);
            }
        }

        // Outfit bones back onto their body bones after a pose (parents first, so each child lands on its own body bone).
        void Follow()
        {
            foreach (var f in follow)
                if (f.outfit != null && f.body != null)
                    f.outfit.SetPositionAndRotation(f.body.position + f.body.rotation * f.relPos, f.body.rotation * f.relRot);
        }

        static bool Keep(Component c)
        {
            return c is Transform || c is MeshFilter || c is MeshRenderer || c is SkinnedMeshRenderer || c is Animator;
        }

        // Removes every component that is not kept. A component another one needs ([RequireComponent]) goes after it.
        public static void Strip(GameObject root)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                GameObjectUtility.RemoveMonoBehavioursWithMissingScript(t.gameObject);
            var left = new List<Component>();
            foreach (Component c in root.GetComponentsInChildren<Component>(true))
                if (c != null && !Keep(c))
                    left.Add(c);
            for (int pass = 0; pass < 8 && left.Count > 0; pass++)
            {
                for (int i = left.Count - 1; i >= 0; i--)
                {
                    Component c = left[i];
                    if (c == null) { left.RemoveAt(i); continue; }
                    if (NeededByAnother(c, left))
                        continue;
                    UnityEngine.Object.DestroyImmediate(c);
                    left.RemoveAt(i);
                }
            }
        }

        static bool NeededByAnother(Component c, List<Component> left)
        {
            Type type = c.GetType();
            foreach (Component other in left)
            {
                if (other == null || other == c || other.gameObject != c.gameObject)
                    continue;
                foreach (RequireComponent req in Attribute.GetCustomAttributes(other.GetType(), typeof(RequireComponent), true))
                    foreach (Type t in new[] { req.m_Type0, req.m_Type1, req.m_Type2 })
                        if (t != null && t.IsAssignableFrom(type))
                            return true;
            }
            return false;
        }

        // The copy's humanoid upper arms (found by the scene avatar's bone paths) and the bone each one points at.
        void CollectArms(GameObject avatar)
        {
            Animator anim = avatar.GetComponent<Animator>();
            if (anim == null || !anim.isHuman || anim.avatar == null)
                return;
            AddArm(anim, avatar.transform, HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand);
            AddArm(anim, avatar.transform, HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand);
        }

        void AddArm(Animator anim, Transform sourceRoot, HumanBodyBones upper, HumanBodyBones lower, HumanBodyBones hand)
        {
            Transform a = InCopy(anim.GetBoneTransform(upper), sourceRoot);
            Transform b = InCopy(anim.GetBoneTransform(lower), sourceRoot) ?? InCopy(anim.GetBoneTransform(hand), sourceRoot);
            if (a != null && b != null)
                armState.Add((a, b, a.localRotation));
        }

        Transform InCopy(Transform sourceBone, Transform sourceRoot)
        {
            if (sourceBone == null)
                return null;
            string path = AnimationUtility.CalculateTransformPath(sourceBone, sourceRoot);
            return string.IsNullOrEmpty(path) ? copy.transform : copy.transform.Find(path);
        }

        // The turn (about the avatar's forward axis) that puts an arm pointing along armDir at targetDown degrees below
        // the horizontal, seen from the front (0 = T-pose, positive = lower). The arm's outward side is whichever of
        // +right / -right it already points to. Pure math, so it is the same for a T-pose and an A-pose avatar.
        public static Quaternion ArmTurn(Vector3 armDir, Vector3 right, Vector3 up, Vector3 forward, float targetDown)
        {
            float side = Vector3.Dot(armDir, right) < 0f ? -1f : 1f;
            float out_ = Vector3.Dot(armDir, right) * side;
            float up_ = Vector3.Dot(armDir, up);
            float down = Mathf.Atan2(-up_, out_) * Mathf.Rad2Deg;
            float lower = targetDown - down;
            // +angle about forward turns +right toward +up, so lowering the +right arm needs the negative angle.
            return Quaternion.AngleAxis(-side * lower, forward);
        }

        void FindIdle()
        {
            if (idleSearched) return;
            idleSearched = true;
            idleClip = IconIdle.Find(source);
        }

        // Pose Idle: frame 0 of the idle clip on the copy's bones. Reset() puts every bone back.
        void ApplyIdle()
        {
            FindIdle();
            Animator anim = copy.GetComponent<Animator>();
            if (idleClip == null || anim == null || !anim.isHuman)
                return;
            if (boneState == null)
            {
                boneState = new List<(Transform, Vector3, Quaternion, Vector3)>();
                foreach (Transform t in copy.GetComponentsInChildren<Transform>(true))
                    boneState.Add((t, t.localPosition, t.localRotation, t.localScale));
            }
            // Muscles set straight from the clip's frame 0: SampleAnimation left a zero-length pose clip (an MA test avatar's
            // standing pose clip, one key per curve) without effect. Body position and turn stay as they are.
            using (var handler = new HumanPoseHandler(anim.avatar, copy.transform))
            {
                var hp = new HumanPose();
                handler.GetHumanPose(ref hp);
                foreach (EditorCurveBinding b in AnimationUtility.GetCurveBindings(idleClip))
                {
                    int i = b.type == typeof(Animator) ? IconIdle.MuscleIndex(b.propertyName) : -1;
                    if (i >= 0 && i < hp.muscles.Length)
                        hp.muscles[i] = AnimationUtility.GetEditorCurve(idleClip, b).Evaluate(0f);
                }
                handler.SetHumanPose(ref hp);
            }
            idleApplied = true;
        }

        void ApplyPose(IconPose pose)
        {
            if (pose == IconPose.Idle)
            {
                ApplyIdle();
                Follow();
                return;
            }
            if (pose == IconPose.AsIs)
                return;
            float target = pose == IconPose.APose ? APoseDegrees : 0f;
            Transform root = copy.transform;
            foreach (var s in armState)
            {
                if (s.arm == null || s.next == null)
                    continue;
                Quaternion turn = ArmTurn(s.next.position - s.arm.position, root.right, root.up, root.forward, target);
                s.arm.rotation = turn * s.arm.rotation;
            }
            Follow();
        }

        // Camera direction of an angle preset, in degrees around Y (0 = in front of the avatar, looking at its face).
        public static float AngleYaw(IconAngle angle)
        {
            switch (angle)
            {
                case IconAngle.ThreeQuarter: return 35f;
                case IconAngle.Side: return 90f;
                case IconAngle.Back: return 180f;
                default: return 0f;
            }
        }

        // Places the camera so the whole box is in the picture (bounding sphere in the field of view), from the angle
        // preset plus the orbit. zoom > 1 comes closer.
        // panX / panY move the camera sideways / up in the picture plane, in framing radii.
        public static void Frame(Camera cam, Bounds box, Transform avatarRoot, float yaw, float pitch, float zoom, float panX = 0f, float panY = 0f)
        {
            float radius = Mathf.Max(box.extents.magnitude, 0.01f);
            float dist = radius * 1.08f / Mathf.Sin(FieldOfView * 0.5f * Mathf.Deg2Rad) / Mathf.Max(zoom, 0.1f);
            Quaternion rot = avatarRoot.rotation * Quaternion.Euler(pitch, yaw + 180f, 0f);
            cam.fieldOfView = FieldOfView;
            cam.aspect = 1f;
            cam.transform.rotation = rot;
            cam.transform.position = box.center + (rot * Vector3.right * panX + rot * Vector3.up * panY) * radius - rot * Vector3.forward * dist;
            cam.nearClipPlane = Mathf.Max(0.005f, dist - radius * 2f);
            cam.farClipPlane = dist + radius * 2f;
        }

        // Puts the copy back as it was made (renderers, materials, active objects).
        void Reset()
        {
            foreach (var s in activeState)
                if (s.go != null)
                    s.go.SetActive(s.active);
            foreach (var s in rendererState)
                if (s.r != null)
                {
                    s.r.enabled = s.enabled;
                    s.r.sharedMaterials = s.mats;
                }
            foreach (var s in armState)
                if (s.arm != null)
                    s.arm.localRotation = s.local;
            if (idleApplied && boneState != null)
            {
                foreach (var b in boneState)
                    if (b.t != null)
                        b.t.SetLocalPositionAndRotation(b.pos, b.rot);
                foreach (var b in boneState)
                    if (b.t != null)
                        b.t.localScale = b.scale;
                idleApplied = false;
            }
            foreach (var f in follow)
                if (f.outfit != null)
                    f.outfit.SetLocalPositionAndRotation(f.localPos, f.localRot);
        }

        void SetLights(IconLight preset, Color color, float strength, Quaternion camRot)
        {
            Light key = pru.lights[0], fill = pru.lights.Length > 1 ? pru.lights[1] : null;
            float k, f, ambient;
            Vector3 keyEuler, fillEuler;
            switch (preset)
            {
                case IconLight.Rim: keyEuler = new Vector3(20f, 160f, 0f); k = 1.3f; fillEuler = new Vector3(10f, -20f, 0f); f = 0.35f; ambient = 0.2f; break;
                case IconLight.Top: keyEuler = new Vector3(80f, 0f, 0f); k = 1.1f; fillEuler = new Vector3(10f, 0f, 0f); f = 0.25f; ambient = 0.25f; break;
                case IconLight.Flat: keyEuler = Vector3.zero; k = 0.6f; fillEuler = Vector3.zero; f = 0f; ambient = 0.8f; break;
                default: keyEuler = new Vector3(30f, 30f, 0f); k = 1f; fillEuler = new Vector3(-10f, -140f, 0f); f = 0.5f; ambient = 0.35f; break;
            }
            strength = Mathf.Max(0f, strength);
            key.type = LightType.Directional;
            key.transform.rotation = camRot * Quaternion.Euler(keyEuler);
            key.color = color;
            key.intensity = k * strength;
            if (fill != null)
            {
                fill.type = LightType.Directional;
                fill.transform.rotation = camRot * Quaternion.Euler(fillEuler);
                fill.color = color;
                fill.intensity = f * strength;
            }
            pru.ambientColor = color * (ambient * strength);
        }

        // One picture of the copy. parts = the toggle's object paths (for ToggleParts focus and Isolate).
        // Returns a new Texture2D (RGBA32, size x size, linear = false); the caller destroys it.
        // state (Setting / Range shots): a toggle's actions at a value, put on the copy for this shot only.
        public Texture2D Shot(IconRecipe recipe, IList<string> parts, int size = DefaultSize, IconToggleState state = null)
        {
            try { return ShotCore(recipe, parts, size, state); }
            finally { if (state != null) state.Revert(); }
        }

        // The live view while the camera is dragged: the same set-up as Shot, drawn into rt on the graphics card and never
        // read back to the CPU, so it keeps up with the mouse (no layers: the window puts the full Shot back when the mouse
        // rests). rt is the caller's; state is reverted after, as in Shot.
        public void ShotLive(IconRecipe recipe, IList<string> parts, RenderTexture rt, IconToggleState state = null)
        {
            try
            {
                Camera cam = Prepare(recipe, parts, state);
                // BeginPreview (not BeginStaticPreview): it sets up the preview lighting the same way, but its End gives
                // back the preview's own target instead of reading the picture into a new Texture2D.
                pru.BeginPreview(new Rect(0, 0, rt.width, rt.height), GUIStyle.none);
                cam.targetTexture = rt;
                try { pru.Render(true, false); }
                finally
                {
                    cam.targetTexture = null;
                    pru.EndPreview();
                }
            }
            finally { if (state != null) state.Revert(); }
        }

        Texture2D ShotCore(IconRecipe recipe, IList<string> parts, int size, IconToggleState state)
        {
            Camera cam = Prepare(recipe, parts, state);
            var desc = new RenderTextureDescriptor(size, size, RenderTextureFormat.ARGB32, 24) { sRGB = true, msaaSamples = 4 };
            return RenderToTexture(cam, desc, size);
        }

        // Everything before the render, shared by Shot and ShotLive: the pose, the parts and Isolate, the framing box, the
        // camera, the background and the lights. Returns the preview camera.
        Camera Prepare(IconRecipe recipe, IList<string> parts, IconToggleState state)
        {
            if (pru == null)
                throw new ObjectDisposedException(nameof(IconStudio));
            recipe = recipe ?? new IconRecipe();
            Reset();
            ApplyPose(recipe.pose);
            List<Transform> partTransforms = IconFocus.Find(copy.transform, parts);
            if (partTransforms.Count > 0)
            {
                IconFocus.ShowParts(copy.transform, partTransforms);
                IconFocus.Isolate(copy.transform, IconFocus.PartRenderers(partTransforms), recipe.isolate, dim);
            }
            // The box is taken before the state is applied: Part, Setting and every Range shot share one framing.
            Bounds box = IconFocus.FocusBounds(copy.transform, source, recipe.focus, partTransforms);
            if (state != null)
            {
                state.Apply(copy.transform);
                ForceReskin();
            }

            Camera cam = pru.camera;
            Frame(cam, box, copy.transform, AngleYaw(recipe.angle) + recipe.orbitYaw, 5f + recipe.orbitPitch, recipe.zoom, recipe.panX, recipe.panY);
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            SetLights(recipe.light, recipe.lightColor, recipe.lightStrength, cam.transform.rotation);
            return cam;
        }

        // The prepared camera drawn into a temporary target and read back into a new Texture2D (the caller destroys it).
        Texture2D RenderToTexture(Camera cam, RenderTextureDescriptor desc, int size)
        {
            RenderTexture rt = RenderTexture.GetTemporary(desc);
            RenderTexture prevActive = RenderTexture.active;
            Texture2D tex = null;
            try
            {
                tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
                // BeginStaticPreview sets up the preview scene's lighting; the picture goes to our own RGBA target.
                pru.BeginStaticPreview(new Rect(0, 0, size, size));
                cam.targetTexture = rt;
                pru.Render(true, false);
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, size, size), 0, 0);
                tex.Apply();
            }
            catch
            {
                if (tex != null)
                    UnityEngine.Object.DestroyImmediate(tex);
                throw;
            }
            finally
            {
                RenderTexture.active = prevActive;
                cam.targetTexture = null;
                Texture2D unused = pru.EndStaticPreview();
                if (unused != null)
                    UnityEngine.Object.DestroyImmediate(unused);
                RenderTexture.ReleaseTemporary(rt);
            }
            return tex;
        }

        // A skinned mesh is skinned once per editor frame: a second shot in the same frame would draw the first shot's
        // blend shapes. Switching the renderer off and on makes it skin again.
        void ForceReskin()
        {
            foreach (SkinnedMeshRenderer smr in copy.GetComponentsInChildren<SkinnedMeshRenderer>(false))
            {
                if (!smr.enabled) continue;
                smr.enabled = false;
                smr.enabled = true;
            }
        }

        public void Dispose()
        {
            if (pru != null)
            {
                pru.Cleanup(); // also destroys the copy (it was added with AddSingleGO)
                pru = null;
            }
            if (copy != null)
                UnityEngine.Object.DestroyImmediate(copy);
            copy = null;
            if (dim != null)
                UnityEngine.Object.DestroyImmediate(dim);
            dim = null;
            IconFocus.ReleaseBakeBuffer();
        }
    }

    // Pose Idle: finds the clip of the avatar's own idle. First the default state of every layer of the FX, then the Base
    // controller (custom ones only) that is a humanoid clip (a blend tree gives its first such clip); none of those (the
    // layers use VRChat's default) = the VRChat SDK's standing pose clip when the SDK sample is imported; else null.
    internal static class IconIdle
    {
        const string SdkClipName = "proxy_stand_still";

        public static AnimationClip Find(GameObject avatar)
        {
            VRCAvatarDescriptor d = avatar != null ? avatar.GetComponent<VRCAvatarDescriptor>() : null;
            if (d != null && d.baseAnimationLayers != null)
                foreach (VRCAvatarDescriptor.AnimLayerType type in new[] { VRCAvatarDescriptor.AnimLayerType.FX, VRCAvatarDescriptor.AnimLayerType.Base })
                    foreach (VRCAvatarDescriptor.CustomAnimLayer layer in d.baseAnimationLayers)
                    {
                        var controller = layer.type == type && !layer.isDefault ? layer.animatorController as AnimatorController : null;
                        AnimationClip clip = controller != null ? FromController(controller) : null;
                        if (clip != null)
                            return clip;
                    }
            return SdkStandingClip();
        }

        public static AnimationClip FromController(AnimatorController controller)
        {
            foreach (AnimatorControllerLayer layer in controller.layers)
            {
                if (layer.stateMachine == null) continue;
                AnimatorState state = layer.stateMachine.defaultState;
                if (state == null && layer.stateMachine.stateMachines.Length > 0)
                    state = layer.stateMachine.stateMachines[0].stateMachine.defaultState;
                AnimationClip clip = state != null ? FromMotion(state.motion, 0) : null;
                if (clip != null)
                    return clip;
            }
            return null;
        }

        static AnimationClip FromMotion(Motion m, int depth)
        {
            if (m is AnimationClip c)
                return IsBodyClip(c) ? c : null;
            if (m is BlendTree tree && depth < 4)
                foreach (ChildMotion child in RestFirst(tree))
                {
                    AnimationClip found = FromMotion(child.motion, depth + 1);
                    if (found != null)
                        return found;
                }
            return null;
        }

        // The HumanTrait muscle index of a clip's curve name; -1 for a non-muscle curve (RootT, RootQ, IK goals).
        // Finger curves are written "LeftHand.Index.1 Stretched" in a clip and "Left Index 1 Stretched" in HumanTrait.
        internal static int MuscleIndex(string property)
        {
            if (string.IsNullOrEmpty(property))
                return -1;
            string name = property;
            if (name.StartsWith("LeftHand.", StringComparison.Ordinal))
                name = "Left " + name.Substring(9).Replace('.', ' ');
            else if (name.StartsWith("RightHand.", StringComparison.Ordinal))
                name = "Right " + name.Substring(10).Replace('.', ' ');
            return Array.IndexOf(HumanTrait.MuscleName, name);
        }

        // A humanoid clip that poses the body (root, spine or legs), not only the hands: a gesture clip with finger
        // muscles is humanMotion too, and sampling it would put every other muscle at 0.
        internal static bool IsBodyClip(AnimationClip c)
        {
            if (c == null || !c.humanMotion)
                return false;
            foreach (EditorCurveBinding b in AnimationUtility.GetCurveBindings(c))
                if (b.type == typeof(Animator) && (b.propertyName.StartsWith("RootT", StringComparison.Ordinal)
                    || b.propertyName.StartsWith("Spine", StringComparison.Ordinal) || b.propertyName.Contains("Leg")))
                    return true;
            return false;
        }

        // A blend tree's children, the one at rest first: smallest |threshold| (1D) or position nearest (0, 0) (2D);
        // list order breaks ties. VRChat's standing tree lists the sprint first and has stand still at (0, 0): an
        // MA test avatar's Idle picked proxy_sprint_forward (2026-12-18).
        internal static List<ChildMotion> RestFirst(BlendTree tree)
        {
            ChildMotion[] kids = tree.children;
            var order = new List<int>();
            for (int i = 0; i < kids.Length; i++)
                order.Add(i);
            float Rest(int i) => tree.blendType == BlendTreeType.Simple1D ? Mathf.Abs(kids[i].threshold)
                : tree.blendType == BlendTreeType.Direct ? 0f : kids[i].position.sqrMagnitude;
            order.Sort((a, b) => { int r = Rest(a).CompareTo(Rest(b)); return r != 0 ? r : a.CompareTo(b); });
            var sorted = new List<ChildMotion>();
            foreach (int i in order)
                sorted.Add(kids[i]);
            return sorted;
        }

        static AnimationClip SdkStandingClip()
        {
            foreach (string guid in AssetDatabase.FindAssets(SdkClipName + " t:AnimationClip"))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (path.StartsWith("Packages/com.vrchat.avatars/") && path.EndsWith("/" + SdkClipName + ".anim"))
                    return AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            }
            return null;
        }
    }
}
