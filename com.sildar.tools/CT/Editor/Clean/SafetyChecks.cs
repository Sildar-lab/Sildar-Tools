using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using VRC.Dynamics;
using VRC.SDK3.Avatars.Components;

namespace Sildar.ComponentTweak.Editor
{
    // The checks that stop Organize from moving, and Clean from removing or changing, a component that something else uses:
    // a Toggle Tweak toggle, an animation of the avatar, a Modular Avatar / VRCFury component, or AAO Merge PhysBone.
    // VRCFury and Modular Avatar make their animations at build time, so their components are read directly:
    // the objects and components they point at, and the clips / controllers they hold.
    // Read only. Built once per scan. Fails closed: one try per step / layer / component, and while animationError is set
    // no blocker says "safe" (ct-safety-helper). Parameter Drivers and other StateMachineBehaviours count as parameter readers.
    internal sealed class SafetyChecks
    {
        private readonly HashSet<string> animatedComponents = new HashSet<string>(); // "pb:" / "col:" + object path
        private readonly HashSet<string> animatedActive = new HashSet<string>();     // object paths whose m_IsActive is animated
        private readonly HashSet<string> animatedTransforms = new HashSet<string>(); // object paths whose transform is animated
        private readonly HashSet<int> addonComponents = new HashSet<int>();          // components a VRCFury / MA component points at
        private readonly HashSet<string> addonObjects = new HashSet<string>();       // object paths a VRCFury / MA component points at
        private readonly HashSet<Transform> addonRoots = new HashSet<Transform>();   // objects holding an MA component or a VRCFury Armature Link (the add-on prefab roots)
        private readonly Dictionary<string, HashSet<string>> parameterReaders = new Dictionary<string, HashSet<string>>(); // animator / expression parameter name -> where it is read
        private readonly HashSet<string> walkedControllers = new HashSet<string>();
        private readonly HashSet<string> boundPaths = new HashSet<string>();         // every object path a clip binds (any property)
        private Dictionary<GameObject, List<Component>> objectUsers;                 // EmptyObjectBlocker, read on first use
        private HashSet<Transform> humanBones;                                       // EmptyObjectBlocker, read on first use
        private Transform hips;                                                      // the armature (under it: end bones)
        private string objectUsersError;
        public string animationError;
        // Tests only: called before each VRCFury / MA component is read (a test makes one throw). Null in normal use.
        internal static Action<MonoBehaviour> addonReadHook;

        // The enum name of the property's value, or null when the value is not one of the enum's names (index -1).
        internal static string EnumName(SerializedProperty p)
        {
            if (p == null || p.propertyType != SerializedPropertyType.Enum)
                return null;
            int i = p.enumValueIndex;
            string[] names = p.enumNames;
            return names != null && i >= 0 && i < names.Length ? names[i] : null;
        }

        // Keeps the first read error (with where it happened); the read goes on with the next step / layer / component.
        private void NoteError(Exception e, string where)
        {
            if (animationError == null)
                animationError = e.Message + " (" + where + ")";
        }

        // While the read failed, nothing that depends on it is called safe (fail closed).
        private string ReadFailed()
        {
            return "Could not read the avatar's animations (" + animationError + "), so it is kept.";
        }

        // The checks of a scan, made once per scan (a new scan after any change makes them again).
        internal static SafetyChecks For(ScanResult scan)
        {
            if (scan.safety == null)
                scan.safety = For(scan.avatar);
            return scan.safety;
        }

        internal static SafetyChecks For(GameObject avatar)
        {
            var checks = new SafetyChecks();
            if (avatar == null)
                return checks;
            // One try per step (and inside, per layer / component): one bad part no longer hides the others.
            try { checks.ReadPlayableLayers(avatar); }
            catch (Exception e) { checks.NoteError(e, "playable layers"); }
            try { checks.ReadAddons(avatar); }
            catch (Exception e) { checks.NoteError(e, "add-ons"); }
            return checks;
        }

        internal string PhysBoneBlocker(PhysBoneInfo pb, bool checkHidden)
        {
            return Blocker(pb.component, pb.objectPath, pb.ttUsers, pb.addonLabel, pb.isAddon, "pb:", checkHidden);
        }

        internal string ColliderBlocker(ColliderInfo c, bool checkHidden)
        {
            return Blocker(c.component, c.objectPath, c.ttUsers, c.addonLabel, c.isAddon, "col:", checkHidden);
        }

        // Add-ons only (for list edits, which never break a path).
        internal static string AddonBlocker(string addonLabel, bool isAddon)
        {
            if (isAddon || (addonLabel != null && !addonLabel.StartsWith("AAO")))
                return "Part of an add-on (" + (addonLabel ?? "add-on") + ").";
            return null;
        }

        // Something can turn this PhysBone on (or show its object): a TT toggle, a clip, or a VRCFury / MA component. Null = nothing.
        internal string WhatTurnsOn(PhysBoneInfo pb)
        {
            if (pb.ttUsers.Count > 0)
                return "Used by Toggle Tweak toggle: " + string.Join(", ", pb.ttUsers.ToArray()) + ".";
            if (animatedComponents.Contains("pb:" + pb.objectPath))
                return "An animation turns it on or off.";
            string hidden = AncestorIn(pb.objectPath, animatedActive);
            if (hidden != null)
                return "An animation shows or hides '" + hidden + "'.";
            if (pb.component != null && addonComponents.Contains(pb.component.GetInstanceID()))
                return "A VRCFury / Modular Avatar component points at it.";
            string addon = AncestorIn(pb.objectPath, addonObjects);
            if (addon != null)
                return "VRCFury / Modular Avatar can show or hide '" + addon + "'.";
            return animationError != null ? ReadFailed() : null;
        }

        // A transform of the chain is animated (a clip of the playable layers or of VRCFury / MA, or a constraint on it). Returns why, or null.
        internal string AnimatedTransform(IEnumerable<Transform> chain, Transform avatar)
        {
            foreach (Transform t in chain)
            {
                if (t == null)
                    continue;
                string path = Sildar.ToggleTweak.Editor.AvatarDescriptorUtility.PathOf(t, avatar);
                if (animatedTransforms.Contains(path))
                    return "An animation moves '" + t.name + "'.";
                foreach (Component c in t.GetComponents<Component>())
                    if (c != null && (c is UnityEngine.Animations.IConstraint || c.GetType().Name.Contains("Constraint")))
                        return "A constraint moves '" + t.name + "'.";
            }
            return animationError != null ? ReadFailed() : null;
        }

        // Clean: why an object left with only its Transform must stay, or null (it may go). A clip binds its path, it is a
        // humanoid bone or under the Hips (an end bone), a PhysBone that stays moves it (in its chain), or another component
        // points at the object or its Transform (a skinned mesh bone, a PhysBone root or Ignore entry, a constraint source,
        // VRCFury / Modular Avatar). leaving = the component that goes with it (the
        // finder looks ahead; null after the removals). Short lower-case reason, no full stop. Fails closed.
        internal string EmptyObjectBlocker(GameObject go, Transform avatar, Component leaving)
        {
            if (go == null || avatar == null || go.transform == avatar || !go.transform.IsChildOf(avatar))
                return "not a part of the avatar";
            if (animationError != null)
                return "could not read the avatar's animations";
            if (boundPaths.Contains(Sildar.ToggleTweak.Editor.AvatarDescriptorUtility.PathOf(go.transform, avatar)))
                return "an animation uses it";
            ReadObjectUsers(avatar);
            if (objectUsersError != null)
                return "could not read the avatar's components";
            if (humanBones.Contains(go.transform))
                return "it is a body bone";
            if (hips != null && go.transform.IsChildOf(hips))
                return "it is in the armature";
            foreach (VRCPhysBoneBase pb in avatar.GetComponentsInChildren<VRCPhysBoneBase>(true))
            {
                if (pb == null || pb == leaving)
                    continue;
                Transform chainRoot = pb.rootTransform != null ? pb.rootTransform : pb.transform;
                if (go.transform.IsChildOf(chainRoot))
                    return "PhysBone on '" + pb.name + "' moves it";
            }
            List<Component> users;
            if (objectUsers.TryGetValue(go, out users))
                foreach (Component u in users)
                    if (u != null && u != leaving)
                        return u.GetType().Name + " on '" + u.name + "' points at it";
            return null;
        }

        // Every GameObject / Transform reference held by a component of the avatar (Transforms themselves skipped: they
        // only point at their parent and children), and the humanoid bones. Once per SafetyChecks.
        private void ReadObjectUsers(Transform avatar)
        {
            if (objectUsers != null)
                return;
            objectUsers = new Dictionary<GameObject, List<Component>>();
            humanBones = new HashSet<Transform>();
            try
            {
                Animator animator = avatar.GetComponent<Animator>();
                if (animator != null && animator.isHuman)
                    for (HumanBodyBones b = 0; b < HumanBodyBones.LastBone; b++)
                    {
                        Transform t = animator.GetBoneTransform(b);
                        if (t != null)
                            humanBones.Add(t);
                        if (b == HumanBodyBones.Hips)
                            hips = t;
                    }
                foreach (Component c in avatar.GetComponentsInChildren<Component>(true))
                {
                    if (c == null || c is Transform)
                        continue;
                    using (var so = new SerializedObject(c))
                    {
                        SerializedProperty p = so.GetIterator();
                        while (p.Next(true))
                        {
                            if (p.propertyType != SerializedPropertyType.ObjectReference)
                                continue;
                            UnityEngine.Object o = p.objectReferenceValue;
                            GameObject go = o is Transform ? ((Transform)o).gameObject : o as GameObject;
                            if (go == null)
                                continue;
                            List<Component> list;
                            if (!objectUsers.TryGetValue(go, out list))
                                objectUsers[go] = list = new List<Component>();
                            if (!list.Contains(c))
                                list.Add(c);
                        }
                    }
                }
            }
            catch (Exception e)
            {
                objectUsersError = e.Message;
            }
        }

        // Why the component must stay as it is, or null. checkHidden: also block when something shows or hides its object
        // or a parent (it matters when the component moves away from that object, not when it is removed).
        private string Blocker(Component component, string objectPath, List<string> ttUsers, string addonLabel, bool isAddon,
            string kind, bool checkHidden)
        {
            string addon = AddonBlocker(addonLabel, isAddon);
            if (addon != null)
                return addon;
            if (addonLabel != null)
                return "Used by " + addonLabel + ".";
            if (ttUsers != null && ttUsers.Count > 0)
                return "Used by Toggle Tweak toggle: " + string.Join(", ", ttUsers.ToArray()) + ".";
            if (animatedComponents.Contains(kind + objectPath))
                return "An animation turns it on or off.";
            if (component != null && addonComponents.Contains(component.GetInstanceID()))
                return "A VRCFury / Modular Avatar component points at it.";
            if (checkHidden)
            {
                string hidden = AncestorIn(objectPath, animatedActive);
                if (hidden != null)
                    return "An animation shows or hides " + (hidden == objectPath ? "its object" : "'" + hidden + "'") + ".";
                string shown = AncestorIn(objectPath, addonObjects);
                if (shown != null)
                    return "VRCFury / Modular Avatar can show or hide " + (shown == objectPath ? "its object" : "'" + shown + "'") + ".";
            }
            return animationError != null ? ReadFailed() : null;
        }

        // The object path itself or its nearest ancestor (not the avatar root) that is in the set, or null.
        private static string AncestorIn(string objectPath, HashSet<string> set)
        {
            string path = objectPath;
            while (!string.IsNullOrEmpty(path))
            {
                if (set.Contains(path))
                    return path;
                int slash = path.LastIndexOf('/');
                path = slash < 0 ? "" : path.Substring(0, slash);
            }
            return null;
        }

        // The same test as AvatarScanner.LinkAddons: only an Armature Link makes a VRCFury prefab an add-on.
        private static bool IsArmatureLink(string type, SerializedObject so)
        {
            if (type != "VF.Model.VRCFury")
                return false;
            SerializedProperty content = so.FindProperty("content");
            return content != null && content.propertyType == SerializedPropertyType.ManagedReference
                   && (content.managedReferenceFullTypename ?? "").Contains("ArmatureLink");
        }

        // Copy tab: the add-on prefab (Modular Avatar / VRCFury Armature Link) that holds this object, or null.
        internal string AddonAbove(Transform t, Transform avatar)
        {
            while (t != null && t != avatar)
            {
                if (addonRoots.Contains(t))
                    return t.name;
                t = t.parent;
            }
            return null;
        }

        // Copy tab: why nothing may be added to, overwritten or removed on this object of the TARGET avatar, or null.
        // existing = the component that would be overwritten or removed (null when a new one is added).
        internal string CopyBlocker(Component existing, Transform at, Transform avatar, ScanResult scan)
        {
            string addon = AddonAbove(at, avatar);
            if (addon != null)
                return "Part of an add-on ('" + addon + "'), never changed.";
            // Adding a new component to an object is allowed (only add-ons are protected); overwriting needs the checks below.
            if (existing == null)
                return null;
            if (scan != null)
            {
                PhysBoneInfo pb = scan.physBones.Find(p => p.component == existing);
                if (pb != null)
                    return PhysBoneBlocker(pb, false);
                ColliderInfo col = scan.colliders.Find(c => c.component == existing);
                if (col != null)
                    return ColliderBlocker(col, false);
            }
            if (addonComponents.Contains(existing.GetInstanceID()))
                return "A VRCFury / Modular Avatar component points at it.";
            string path = Sildar.ToggleTweak.Editor.AvatarDescriptorUtility.PathOf(existing.transform, avatar);
            if (animatedComponents.Contains("cmp:" + existing.GetType().FullName + ":" + path))
                return "An animation turns it on or off.";
            return animationError != null ? ReadFailed() : null;
        }

        // Every clip of the avatar's playable layers (FX, Gesture, Action, ...). Toggle Tweak's clips are in FX, so they count too.
        private void ReadPlayableLayers(GameObject avatar)
        {
            var descriptor = avatar.GetComponent<VRCAvatarDescriptor>();
            if (descriptor == null)
                return;
            var seen = new HashSet<AnimationClip>();
            AddLayers(descriptor.baseAnimationLayers, seen);
            AddLayers(descriptor.specialAnimationLayers, seen);
            if (descriptor.expressionParameters != null && descriptor.expressionParameters.parameters != null)
                foreach (var p in descriptor.expressionParameters.parameters)
                    if (p != null && !string.IsNullOrEmpty(p.name))
                        AddReader(p.name, "the avatar's expression parameters");
        }

        // ------------------------------------------------------------ Parameters read (PhysBone Parameter, ct-copy-polish P6)

        // Where the PhysBone parameters of this prefix (Prefix_IsGrabbed, _IsPosed, _Angle, _Stretch, _Squish) are read:
        // an animator layer (condition, blend tree, state speed / time), or the expression parameters. Empty = nothing reads them.
        internal List<string> ParameterReaders(string prefix)
        {
            var found = new List<string>();
            if (string.IsNullOrEmpty(prefix))
                return found;
            foreach (string suffix in AvatarScanner.PhysBoneParameterSuffixes)
            {
                HashSet<string> where;
                if (parameterReaders.TryGetValue(prefix + suffix, out where))
                    foreach (string w in where)
                    {
                        string text = w + " (" + prefix + suffix + ")";
                        if (!found.Contains(text))
                            found.Add(text);
                    }
            }
            return found;
        }

        // Tooltip text of the "Param" badge (ct-copy-polish P7): the 5 parameters the PhysBone writes and where each is read.
        internal string ParameterTip(string prefix)
        {
            prefix = (prefix ?? "").Trim();
            var lines = new List<string> { "Parameter '" + prefix + "'. VRChat writes:" };
            foreach (string suffix in AvatarScanner.PhysBoneParameterSuffixes)
            {
                HashSet<string> where;
                string text = parameterReaders.TryGetValue(prefix + suffix, out where) && where.Count > 0
                    ? "read by " + string.Join(", ", new List<string>(where).ToArray()) : "not read";
                lines.Add("  " + prefix + suffix + ": " + text);
            }
            return string.Join("\n", lines.ToArray());
        }

        private void AddReader(string parameter, string where)
        {
            if (string.IsNullOrEmpty(parameter))
                return;
            HashSet<string> set;
            if (!parameterReaders.TryGetValue(parameter, out set))
                parameterReaders[parameter] = set = new HashSet<string>();
            set.Add(where);
        }

        // Read only: names the controller's layers read. source: "FX layer", "Modular Avatar controller", ...
        private void ReadControllerParameters(RuntimeAnimatorController controller, string source)
        {
            var over = controller as AnimatorOverrideController;
            if (over != null)
                controller = over.runtimeAnimatorController;
            var ac = controller as AnimatorController;
            if (ac == null || !walkedControllers.Add(ac.GetInstanceID() + "|" + source))
                return;
            foreach (AnimatorControllerLayer layer in ac.layers)
                if (layer.stateMachine != null)
                    ReadMachine(layer.stateMachine, source + " '" + layer.name + "'");
        }

        // State machine behaviours that read parameters. A VRC Avatar Parameter Driver reads its Copy 'source' and the 'name'
        // of an Add / Random entry (they start from the current value); Set only writes. Any other behaviour: every string
        // field named ...parameter / ...param counts as read (fail closed: an unknown behaviour may read it).
        internal void ReadBehaviours(StateMachineBehaviour[] behaviours, string where)
        {
            if (behaviours == null)
                return;
            foreach (StateMachineBehaviour b in behaviours)
            {
                if (b == null)
                    continue;
                var driver = b as VRC.SDKBase.VRC_AvatarParameterDriver;
                if (driver != null)
                {
                    if (driver.parameters != null)
                        foreach (var p in driver.parameters)
                        {
                            if (p == null)
                                continue;
                            if (p.type == VRC.SDKBase.VRC_AvatarParameterDriver.ChangeType.Copy)
                                AddReader(p.source, where + " (Parameter Driver)");
                            else if (p.type != VRC.SDKBase.VRC_AvatarParameterDriver.ChangeType.Set)
                                AddReader(p.name, where + " (Parameter Driver)");
                        }
                    continue;
                }
                using (var so = new SerializedObject(b))
                {
                    SerializedProperty it = so.GetIterator();
                    while (it.Next(true))
                    {
                        if (it.propertyType != SerializedPropertyType.String)
                            continue;
                        string field = it.name.ToLowerInvariant();
                        if (field.EndsWith("parameter") || field.EndsWith("param"))
                            AddReader(it.stringValue, where + " (" + b.GetType().Name + ")");
                    }
                }
            }
        }

        private void ReadMachine(AnimatorStateMachine machine, string where)
        {
            ReadBehaviours(machine.behaviours, where);
            ReadTransitions(machine.anyStateTransitions, where);
            ReadTransitions(machine.entryTransitions, where);
            foreach (ChildAnimatorState cs in machine.states)
            {
                AnimatorState state = cs.state;
                if (state == null)
                    continue;
                if (state.speedParameterActive) AddReader(state.speedParameter, where);
                if (state.mirrorParameterActive) AddReader(state.mirrorParameter, where);
                if (state.cycleOffsetParameterActive) AddReader(state.cycleOffsetParameter, where);
                if (state.timeParameterActive) AddReader(state.timeParameter, where);
                ReadTransitions(state.transitions, where);
                ReadMotion(state.motion, where, 0);
                ReadBehaviours(state.behaviours, where);
            }
            foreach (ChildAnimatorStateMachine child in machine.stateMachines)
                if (child.stateMachine != null)
                {
                    ReadMachine(child.stateMachine, where);
                    ReadTransitions(machine.GetStateMachineTransitions(child.stateMachine), where);
                }
        }

        private void ReadTransitions(AnimatorTransitionBase[] transitions, string where)
        {
            if (transitions == null)
                return;
            foreach (AnimatorTransitionBase t in transitions)
                if (t != null)
                    foreach (AnimatorCondition c in t.conditions)
                        AddReader(c.parameter, where);
        }

        private void ReadMotion(Motion motion, string where, int depth)
        {
            var tree = motion as BlendTree;
            if (tree == null || depth > 16)
                return;
            if (tree.blendType != BlendTreeType.Direct)
            {
                AddReader(tree.blendParameter, where);
                if (tree.blendType != BlendTreeType.Simple1D)
                    AddReader(tree.blendParameterY, where);
            }
            foreach (ChildMotion child in tree.children)
            {
                if (tree.blendType == BlendTreeType.Direct)
                    AddReader(child.directBlendParameter, where);
                ReadMotion(child.motion, where, depth + 1);
            }
        }

        private void AddLayers(VRCAvatarDescriptor.CustomAnimLayer[] layers, HashSet<AnimationClip> seen)
        {
            if (layers == null)
                return;
            foreach (VRCAvatarDescriptor.CustomAnimLayer layer in layers)
                if (!layer.isDefault && layer.animatorController != null)
                {
                    try
                    {
                        AddController(layer.animatorController, seen);
                        ReadControllerParameters(layer.animatorController, layer.type + " layer");
                    }
                    catch (Exception e) { NoteError(e, layer.type + " layer"); }
                }
        }

        // prefix: the avatar-root path the clip paths start from ("" = the avatar root; a Modular Avatar Merge Animator in
        // Relative mode starts at its own object).
        private void AddController(RuntimeAnimatorController controller, HashSet<AnimationClip> seen, string prefix = "")
        {
            foreach (AnimationClip clip in controller.animationClips)
                AddClip(clip, seen, prefix);
        }

        private void AddClip(AnimationClip clip, HashSet<AnimationClip> seen, string prefix = "")
        {
            if (clip == null || !seen.Add(clip))
                return;
            foreach (EditorCurveBinding b in AnimationUtility.GetCurveBindings(clip))
                AddBinding(b, prefix);
            foreach (EditorCurveBinding b in AnimationUtility.GetObjectReferenceCurveBindings(clip))
                AddBinding(b, prefix);
        }

        private void AddBinding(EditorCurveBinding b, string prefix = "")
        {
            string path = prefix.Length == 0 ? b.path : b.path.Length == 0 ? prefix : prefix + "/" + b.path;
            boundPaths.Add(path);
            if (b.type == null)
                return;
            if (b.type == typeof(GameObject))
            {
                if (b.propertyName == "m_IsActive")
                    animatedActive.Add(path);
            }
            else if (typeof(Transform).IsAssignableFrom(b.type))
                animatedTransforms.Add(path);
            else if (typeof(VRCPhysBoneBase).IsAssignableFrom(b.type))
                animatedComponents.Add("pb:" + path);
            else if (typeof(VRCPhysBoneColliderBase).IsAssignableFrom(b.type))
                animatedComponents.Add("col:" + path);
            else if (typeof(Component).IsAssignableFrom(b.type))
                animatedComponents.Add("cmp:" + b.type.FullName + ":" + path); // contacts, constraints: used by the Copy tab
        }

        // A Modular Avatar Merge Animator in Relative mode: the avatar-root path of its relative root (its own object when
        // none is set). Null for anything else (clip paths are then avatar-root paths).
        private static string MergeAnimatorPrefix(MonoBehaviour mb, SerializedObject so, GameObject avatar)
        {
            if (mb.GetType().FullName != "nadena.dev.modular_avatar.core.ModularAvatarMergeAnimator")
                return null;
            SerializedProperty mode = so.FindProperty("pathMode");
            if (EnumName(mode) != "Relative")
                return null;
            Transform root = mb.transform;
            SerializedProperty target = so.FindProperty("relativePathRoot.targetObject");
            SerializedProperty refPath = so.FindProperty("relativePathRoot.referencePath");
            var go = target != null ? target.objectReferenceValue as GameObject : null;
            if (go != null)
                root = go.transform;
            else if (refPath != null && !string.IsNullOrEmpty(refPath.stringValue))
            {
                Transform found = avatar.transform.Find(refPath.stringValue);
                if (found != null)
                    root = found;
            }
            return root == avatar.transform || !root.IsChildOf(avatar.transform) ? "" : Sildar.ToggleTweak.Editor.AvatarDescriptorUtility.PathOf(root, avatar.transform);
        }

        // Every VRCFury / Modular Avatar component on the avatar: what it points at, and the clips it holds.
        private void ReadAddons(GameObject avatar)
        {
            var seen = new HashSet<AnimationClip>();
            foreach (MonoBehaviour mb in avatar.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (mb == null)
                    continue;
                string type = mb.GetType().FullName ?? "";
                // A known add-on script (MangoJelly Butt) marks its object as an add-on root; it has nothing else to read.
                if (AvatarScanner.KnownAddonLabel(type) != null)
                {
                    if (mb.transform != avatar.transform)
                        addonRoots.Add(mb.transform);
                    continue;
                }
                if (!type.StartsWith("VF.") && !type.StartsWith("nadena.dev."))
                    continue;
                // One try per component: one that throws no longer hides the later ones (its own facts stay unknown,
                // and animationError keeps every verdict that needs them blocked).
                try { ReadAddon(mb, type, avatar, seen); }
                catch (Exception e) { NoteError(e, mb.GetType().Name + " on '" + mb.name + "'"); }
            }
        }

        private void ReadAddon(MonoBehaviour mb, string type, GameObject avatar, HashSet<AnimationClip> seen)
        {
            if (addonReadHook != null)
                addonReadHook(mb);
            using (var so = new SerializedObject(mb))
            {
                if (mb.transform != avatar.transform && (type.StartsWith("nadena.dev.modular_avatar.", StringComparison.Ordinal) || IsArmatureLink(type, so)))
                    addonRoots.Add(mb.transform);
                string prefix = MergeAnimatorPrefix(mb, so, avatar);
                // Its own seen set: the same clip can be merged at another place.
                HashSet<AnimationClip> clipSeen = prefix != null ? new HashSet<AnimationClip>() : seen;
                // Only toggles show or hide objects. Armature links, constraint retargets and sockets point at bones
                // without hiding them, so their object references do not count.
                bool toggles = type.Contains("ObjectToggle");
                SerializedProperty content = so.FindProperty("content");
                if (content != null && content.propertyType == SerializedPropertyType.ManagedReference
                    && (content.managedReferenceFullTypename ?? "").Contains("Feature.Toggle"))
                    toggles = true;

                SerializedProperty p = so.GetIterator();
                while (p.Next(true))
                {
                    if (p.propertyType != SerializedPropertyType.ObjectReference || p.objectReferenceValue == null)
                        continue;
                    UnityEngine.Object o = p.objectReferenceValue;
                    if (o == mb || o == mb.gameObject)
                        continue; // Its own object (for example the add-on's own GameObject reference).
                    if (o is VRCPhysBoneBase || o is VRCPhysBoneColliderBase)
                        addonComponents.Add(o.GetInstanceID());
                    if (toggles)
                    {
                        var comp = o as Component;
                        GameObject go = comp != null ? comp.gameObject : o as GameObject;
                        if (go != null && go != avatar && go.transform.IsChildOf(avatar.transform))
                            addonObjects.Add(Sildar.ToggleTweak.Editor.AvatarDescriptorUtility.PathOf(go.transform, avatar.transform));
                    }
                    var clip = o as AnimationClip;
                    if (clip != null)
                        AddClip(clip, clipSeen, prefix ?? "");
                    var controller = o as RuntimeAnimatorController;
                    if (controller != null)
                    {
                        AddController(controller, clipSeen, prefix ?? "");
                        ReadControllerParameters(controller, type.StartsWith("VF.") ? "VRCFury controller" : "Modular Avatar controller");
                    }
                }
            }
        }
    }
}
