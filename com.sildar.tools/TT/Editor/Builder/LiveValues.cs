using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Avatars.ScriptableObjects;

namespace Sildar.ToggleTweak.Editor
{
    // LiveValues: what can drive a Reaction card. The avatar's PhysBones and Contact Receivers, the short VRChat list with
    // ready numbers, the FX parameter name of each value, a free name for an unnamed PhysBone, why a value can not be used
    // and what the value is now in Play mode.
    // Read only: it changes no component and no asset. The VRChat Dynamics types are read by type name and SerializedObject.

    // One value a card can follow.
    internal sealed class LiveValueInfo
    {
        public LiveValue value;
        public string label;
        public bool yesNo;          // switches on and off: no way to move to choose, no numbers
        public float start, end;    // ready "0% at" / "100% at" (Follow)
        public float onAt, offAt;   // ready "On at" / "Off at" (Switch)
        public string blocked;      // why it can not be used, or null
    }

    // One PhysBone or Contact Receiver of the avatar.
    internal sealed class LiveSourceItem
    {
        public LiveSource source;
        public Component component;
        public string objectPath = "";
        public string parameter = "";   // "" = a PhysBone without a name
        public string label = "";
        public string addOn;            // the VRCFury / MA add-on it belongs to, or null
        public readonly List<LiveValueInfo> values = new List<LiveValueInfo>();

        public LiveValueInfo Value(LiveValue value)
        {
            return values.FirstOrDefault(v => v.value == value);
        }
    }

    internal static class LiveValues
    {
        private const string PhysBoneType = "VRCPhysBone";
        private const string ReceiverType = "VRCContactReceiver";
        private const BindingFlags AnyField = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        // The VRCContactReceiver.ReceiverType values.
        private const int ReceiverConstant = 0;
        private const int ReceiverOnEnter = 1;

        private static readonly LiveValue[] PhysBoneValues = { LiveValue.Grabbed, LiveValue.Posed, LiveValue.Angle, LiveValue.Stretch, LiveValue.Squish };

        // ------------------------------------------------------------------ the lists

        // The PhysBones and Contact Receivers of the avatar, in hierarchy order. Left out: a receiver without a parameter name
        // (it sets nothing), and a PhysBone of a VRCFury / MA add-on without a name (we never name it).
        public static List<LiveSourceItem> Find(GameObject avatar)
        {
            var items = new List<LiveSourceItem>();
            if (avatar == null)
                return items;
            foreach (Component component in avatar.GetComponentsInChildren<Component>(true))
            {
                if (component == null)
                    continue;
                string typeName = component.GetType().Name;
                bool bone = typeName == PhysBoneType;
                if (!bone && typeName != ReceiverType)
                    continue;
                using (var so = new SerializedObject(component))
                {
                    var item = new LiveSourceItem
                    {
                        source = bone ? LiveSource.PhysBone : LiveSource.Contact,
                        component = component,
                        objectPath = AvatarDescriptorUtility.PathOf(component.transform, avatar),
                        parameter = StringOf(so, "parameter"),
                        addOn = AddOn(component, avatar)
                    };
                    if (item.parameter.Length == 0 && (!bone || item.addOn != null))
                        continue;
                    if (bone)
                        AddPhysBoneValues(item, so);
                    else
                        item.values.Add(ContactValue(IntOf(so, "receiverType")));
                    items.Add(item);
                }
            }
            SetLabels(items, avatar);
            return items;
        }

        // The VRChat values a card can follow. A new list each call.
        public static List<LiveValueInfo> VrchatValues()
        {
            return new List<LiveValueInfo>
            {
                Number(LiveValue.Voice, "Voice", 0f, 1f, 0.65f, 0.4f),
                Number(LiveValue.Falling, "Falling", -2f, -10f, -5f, -3f),
                Number(LiveValue.Rising, "Rising", 0.5f, 3f, 1.5f, 0.5f),
                Number(LiveValue.WalkSpeed, "Walking speed", 0f, 4f, 1f, 0.5f),
                Number(LiveValue.Turning, "Turning", 0f, 3f, 1f, 0.5f),
                Number(LiveValue.CrouchHeight, "Crouch height", 1f, 0.4f, 0.65f, 0.75f),
                Number(LiveValue.TriggerLeft, "Left trigger squeeze", 0f, 1f, 0.8f, 0.5f),
                Number(LiveValue.TriggerRight, "Right trigger squeeze", 0f, 1f, 0.8f, 0.5f),
                YesNo(LiveValue.Afk, "AFK")
            };
        }

        // Turning is minus one way and plus the other: the card's numbers count for both ways, without the sign.
        public static bool BothWays(LiveReaction live)
        {
            return live != null && live.source == LiveSource.VRChat && live.value == LiveValue.Turning;
        }

        // The card's number as it is used: without the sign for a value that counts both ways.
        public static float Used(LiveReaction live, float number)
        {
            return BothWays(live) ? Mathf.Abs(number) : number;
        }

        // The FX parameter the value is read from. sourceName = the component's own parameter name (not used for VRChat).
        // "" = not known: nothing picked, or a PhysBone without a name.
        public static string FxName(LiveSource source, LiveValue value, string sourceName)
        {
            switch (source)
            {
                case LiveSource.Contact:
                    return sourceName ?? "";
                case LiveSource.PhysBone:
                    return string.IsNullOrEmpty(sourceName) || !PhysBoneValues.Contains(value) ? "" : sourceName + PhysBoneSuffix(value);
                case LiveSource.VRChat:
                    switch (value)
                    {
                        case LiveValue.Voice: return "Voice";
                        case LiveValue.Falling:
                        case LiveValue.Rising: return "VelocityY";
                        case LiveValue.WalkSpeed: return "VelocityMagnitude";
                        case LiveValue.Turning: return "AngularY";
                        case LiveValue.CrouchHeight: return "Upright";
                        case LiveValue.TriggerLeft: return "GestureLeftWeight";
                        case LiveValue.TriggerRight: return "GestureRightWeight";
                        case LiveValue.Afk: return "AFK";
                        default: return "";
                    }
                default:
                    return "";
            }
        }

        // ------------------------------------------------------------------ a card's source

        // The component the card means: the one on its object with the stored name, else the only one of its kind there
        // (its name was changed by hand, or it got one). Null when that is gone or not clear.
        public static LiveSourceItem Resolve(LiveReaction live, GameObject avatar)
        {
            if (live == null || (live.source != LiveSource.PhysBone && live.source != LiveSource.Contact))
                return null;
            List<LiveSourceItem> there = Find(avatar).Where(i => i.source == live.source && i.objectPath == live.objectPath).ToList();
            LiveSourceItem named = there.FirstOrDefault(i => i.parameter == (live.sourceName ?? ""));
            return named ?? (there.Count == 1 ? there[0] : null);
        }

        // The Reaction cards that do nothing on another version of the avatar (Quest): its FX waits for the value, but its
        // PhysBone on the same object has no name or another one (Apply names only the avatar it works on). Read only. A
        // PhysBone that is not there at all gets no line: a Quest version often leaves some out.
        public static List<KeyValuePair<ToggleConfiguration, string>> NameProblems(ToggleTweakProjectData project, GameObject avatar, VRCAvatarDescriptor other)
        {
            var lines = new List<KeyValuePair<ToggleConfiguration, string>>();
            AnimatorController fx = other == null ? null : AvatarDescriptorUtility.GetFxController(other, false);
            if (project == null || fx == null)
                return lines;
            var waitsFor = new HashSet<string>(fx.parameters.Select(p => p.name));
            List<LiveSourceItem> theirs = null;
            foreach (ToggleConfiguration card in project.toggles)
            {
                if (card == null || !card.liveSetup || card.live == null || card.live.source != LiveSource.PhysBone || !GameObjectToggleBuilder.IsOnAvatar(card))
                    continue;
                LiveSourceItem mine = Resolve(card.live, avatar);
                if (mine == null || mine.parameter.Length == 0 || !waitsFor.Contains(FxName(card.live.source, card.live.value, mine.parameter)))
                    continue;
                if (theirs == null)
                    theirs = Find(other.gameObject).Where(i => i.source == LiveSource.PhysBone).ToList();
                LiveSourceItem same = theirs.FirstOrDefault(i => i.objectPath == mine.objectPath);
                if (same == null || theirs.Any(i => i.parameter == mine.parameter))
                    continue;
                lines.Add(new KeyValuePair<ToggleConfiguration, string>(card,
                    "'" + card.toggleName + "' does nothing on '" + other.gameObject.name + "': its PhysBone on '" + mine.objectPath + "' has " +
                    (same.parameter.Length == 0 ? "no parameter name" : "the parameter name '" + same.parameter + "'") +
                    ". Set its Parameter to '" + mine.parameter + "' there."));
            }
            return lines;
        }

        // Why the card's source and numbers can not be used, or null.
        public static string Problem(LiveReaction live, GameObject avatar)
        {
            if (live == null || live.source == LiveSource.None)
                return "Pick what drives the card.";
            LiveValueInfo info;
            if (live.source == LiveSource.VRChat)
                info = VrchatValues().FirstOrDefault(v => v.value == live.value);
            else
            {
                LiveSourceItem item = Resolve(live, avatar);
                if (item == null)
                    return GoneText(live, avatar);
                info = item.Value(live.value);
            }
            if (info == null)
                return "Pick a value.";
            if (info.blocked != null)
                return info.blocked;
            if (info.yesNo)
                return null;
            if (live.move == LiveMove.Follow && Used(live, live.start) == Used(live, live.end))
                return "'0% at' and '100% at' are the same number.";
            if (live.move == LiveMove.Switch && Used(live, live.onAt) == Used(live, live.offAt))
                return "'On at' and 'Off at' are the same number.";
            return null;
        }

        // What to know about the card's PhysBone or contact, or null. First: the card can never react (a PhysBone nobody can grab
        // or pose), or only the wearer sees it (a Local Only contact). Then what happens when the PhysBone is switched off in the
        // middle of a pull: its 'resetWhenDisabled' option decides, off = the values stay, on = they go back to 0.
        public static string Note(LiveReaction live, GameObject avatar)
        {
            if (live == null || live.source != LiveSource.PhysBone && live.source != LiveSource.Contact)
                return null;
            LiveSourceItem item = Resolve(live, avatar);
            LiveValueInfo info = item == null ? null : item.Value(live.value);
            if (info == null)
                return null;
            using (var so = new SerializedObject(item.component))
            {
                if (live.source == LiveSource.Contact)
                    return info.blocked == null && BoolOf(so, "localOnly") && !IsSynced(avatar, item.parameter)
                        ? "This contact is Local Only: other players do not see the reaction." : null;
                string never = NeverText(live.value, so);
                if (never != null)
                    return never;
                if (!BoolOf(so, "resetWhenDisabled"))
                    return "If this PhysBone is switched off in the middle of a pull, the card stays where it was.";
            }
            if (info.yesNo || !OnAtZero(live))
                return null;
            return "If this PhysBone is switched off, its value goes to 0 and the card goes fully on.";
        }

        // Why Grabbed or Posed can never happen on this PhysBone (posing starts with a grab), or null. Angle, Stretch and Squish
        // also move without a grab. "Other" is not off: some players may still do it.
        private static string NeverText(LiveValue value, SerializedObject so)
        {
            if (value != LiveValue.Grabbed && value != LiveValue.Posed)
                return null;
            bool noGrab = IsOff(so, "allowGrabbing"), noPose = value == LiveValue.Posed && IsOff(so, "allowPosing");
            if (!noGrab && !noPose)
                return null;
            return (noGrab && noPose ? "Allow Grabbing and Allow Posing are" : noGrab ? "Allow Grabbing is" : "Allow Posing is") +
                   " off on this PhysBone, so this never happens.";
        }

        // A Local Only contact with a synced expression parameter of the same name: VRChat sends its value to the other players.
        private static bool IsSynced(GameObject avatar, string parameter)
        {
            VRCAvatarDescriptor descriptor = AvatarDescriptorUtility.GetDescriptor(avatar);
            VRCExpressionParameters asset = descriptor == null ? null : descriptor.expressionParameters;
            return asset != null && asset.parameters != null && asset.parameters.Any(p => p != null && p.name == parameter && p.networkSynced);
        }

        // True when the value 0 is on the "on" side: Follow is at 100% there, or a Switch turns on there.
        private static bool OnAtZero(LiveReaction live)
        {
            if (live.move == LiveMove.Switch)
                return live.onAt > live.offAt ? 0f >= live.onAt : live.onAt < live.offAt && 0f <= live.onAt;
            return live.start != live.end && (0f - live.start) / (live.end - live.start) >= 1f;
        }

        private static string GoneText(LiveReaction live, GameObject avatar)
        {
            string kind = live.source == LiveSource.PhysBone ? "PhysBone" : "Contact Receiver";
            Transform at = avatar == null ? null
                : string.IsNullOrEmpty(live.objectPath) ? avatar.transform : avatar.transform.Find(live.objectPath);
            if (at == null)
                return "'" + live.objectPath + "' is not on the avatar anymore.";
            // Find leaves out a receiver without a name and an add-on's unnamed PhysBone: they are there, but can not be used.
            bool bone = live.source == LiveSource.PhysBone;
            foreach (Component component in at.GetComponents<Component>())
            {
                if (component == null || component.GetType().Name != (bone ? PhysBoneType : ReceiverType) ||
                    bone && AddOn(component, avatar) == null)
                    continue;
                using (var so = new SerializedObject(component))
                    if (StringOf(so, "parameter").Length == 0)
                        return "The " + kind + " on '" + live.objectPath + "' has no parameter name" +
                               (bone ? ", and Toggle Tweak does not name an add-on's PhysBone." : ".");
            }
            return "The " + kind + " on '" + live.objectPath + "' is not there anymore.";
        }

        // ------------------------------------------------------------------ names

        // Every parameter name the avatar already has a use for.
        public static HashSet<string> TakenNames(GameObject avatar, ToggleTweakProjectData project)
        {
            HashSet<string> taken = ParameterHints.ComponentParameterNames(avatar);
            VRCAvatarDescriptor descriptor = AvatarDescriptorUtility.GetDescriptor(avatar);
            if (descriptor != null)
            {
                VRCExpressionParameters asset = descriptor.expressionParameters;
                if (asset != null && asset.parameters != null)
                    taken.UnionWith(asset.parameters.Where(p => p != null && !string.IsNullOrEmpty(p.name)).Select(p => p.name));
                foreach (VRCAvatarDescriptor.CustomAnimLayer layer in (descriptor.baseAnimationLayers ?? new VRCAvatarDescriptor.CustomAnimLayer[0])
                             .Concat(descriptor.specialAnimationLayers ?? new VRCAvatarDescriptor.CustomAnimLayer[0]))
                {
                    var controller = layer.animatorController as AnimatorController;
                    if (controller != null)
                        taken.UnionWith(controller.parameters.Select(p => p.name));
                }
            }
            if (project != null)
            {
                foreach (ToggleConfiguration card in (project.toggles ?? new List<ToggleConfiguration>()).Where(t => t != null))
                {
                    taken.Add(card.parameterName ?? "");
                    taken.UnionWith(card.puppetParameters ?? new List<string>());
                }
                foreach (PresetConfiguration preset in (project.presets ?? new List<PresetConfiguration>()).Where(p => p != null))
                    taken.Add(preset.parameterName ?? "");
            }
            taken.UnionWith(ExternalToggles.FullControllerParameterNames(avatar));
            taken.UnionWith(ExternalToggles.MaParameterNames(avatar).Select(p => p.Key));
            taken.Remove("");
            return taken;
        }

        // A name for an unnamed PhysBone: the object's name, or that with _2, _3, ... A name is free when neither it nor one
        // of the five names VRChat makes from it is taken or set by VRChat.
        public static string FreeName(string objectName, ISet<string> taken)
        {
            string baseName = string.IsNullOrEmpty(objectName) || objectName.Trim().Length == 0 ? "PhysBone" : objectName.Trim();
            string name = baseName;
            for (int i = 2; !IsFree(name, taken); i++)
                name = baseName + "_" + i;
            return name;
        }

        private static bool IsFree(string name, ISet<string> taken)
        {
            return !MenuParameterCheck.IsBuiltIn(name) && !taken.Contains(name) &&
                   PhysBoneValues.All(v => !taken.Contains(name + PhysBoneSuffix(v)));
        }

        private static string PhysBoneSuffix(LiveValue value)
        {
            switch (value)
            {
                case LiveValue.Grabbed: return "_IsGrabbed";
                case LiveValue.Posed: return "_IsPosed";
                default: return "_" + value;
            }
        }

        // ------------------------------------------------------------------ Play mode (reads only)

        // The avatar that runs: the window's own while it is active, else the copy a Play mode tool made of it. Null = none.
        public static GameObject RunningAvatar(GameObject avatar, string name)
        {
            if (avatar != null && avatar.activeInHierarchy)
                return avatar;
            if (string.IsNullOrEmpty(name))
                return null;
            return Object.FindObjectsOfType<VRCAvatarDescriptor>().Select(d => d.gameObject)
                .FirstOrDefault(o => o.name == name || o.name == name + "(Clone)");
        }

        // The card's component on the running avatar. A build at Play may move objects, so the only one of its kind
        // with the card's parameter name counts too.
        public static Component RunningSource(LiveReaction live, GameObject avatar)
        {
            if (live == null || avatar == null)
                return null;
            LiveSourceItem item = Resolve(live, avatar);
            if (item == null && !string.IsNullOrEmpty(live.sourceName))
            {
                List<LiveSourceItem> named = Find(avatar).Where(i => i.source == live.source && i.parameter == live.sourceName).ToList();
                if (named.Count == 1)
                    item = named[0];
            }
            return item == null ? null : item.component;
        }

        // The card's value as Play mode holds it now (a yes/no value reads 0 or 1). False: "why" says why it can not be read.
        // A PhysBone or Contact Receiver keeps its own values (source = the component); a VRChat value exists only in the
        // Animator that a Play mode tool runs.
        public static bool TryReadNow(LiveReaction live, Component source, GameObject avatar, out float value, out string why)
        {
            value = 0f;
            why = null;
            if (live == null || live.source == LiveSource.None)
                why = "nothing drives the card yet.";
            else if (avatar == null)
                why = "the avatar is not running.";
            else if (live.source == LiveSource.VRChat)
                why = ReadFromAnimator(avatar, FxName(live.source, live.value, null), out value);
            else
                why = ReadFromComponent(live, source, out value);
            return why == null;
        }

        private static string ReadFromComponent(LiveReaction live, Component source, out float value)
        {
            value = 0f;
            bool bone = live.source == LiveSource.PhysBone;
            string kind = bone ? "PhysBone" : "receiver";
            if (source == null)
                return "the " + kind + " is not on the running avatar.";
            string access = "paramAccess", field = "paramValue";
            if (bone)
            {
                string part = live.value == LiveValue.Grabbed ? "IsGrabbed" : live.value == LiveValue.Posed ? "IsPosed" : live.value.ToString();
                access = "param_" + part;
                field = access + "Value";
            }
            FieldInfo accessField = source.GetType().GetField(access, AnyField);
            FieldInfo valueField = source.GetType().GetField(field, AnyField);
            if (accessField == null || valueField == null)
                return "this VRChat SDK version does not show it.";
            // No access = the SDK does not work the value out (no parameter name), so the number would be a false 0.
            if (accessField.GetValue(source) == null)
                return "the " + kind + " is not setting it (no parameter name, or not started).";
            value = System.Convert.ToSingle(valueField.GetValue(source));
            return null;
        }

        // Gesture Manager, Av3Emulator and the like run the controllers as Playables; else a controller on the Animator.
        private static string ReadFromAnimator(GameObject avatar, string name, out float value)
        {
            value = 0f;
            Animator animator = avatar.GetComponent<Animator>();
            bool running = false;
            if (animator != null)
            {
                foreach (PlayableGraph graph in UnityEditor.Playables.Utility.GetAllGraphs())
                {
                    if (!graph.IsValid())
                        continue;
                    for (int i = 0; i < graph.GetOutputCountByType<AnimationPlayableOutput>(); i++)
                    {
                        var output = (AnimationPlayableOutput)graph.GetOutputByType<AnimationPlayableOutput>(i);
                        if (output.GetTarget() != animator)
                            continue;
                        running = true;
                        if (ReadFromPlayable(output.GetSourcePlayable(), name, 0, out value))
                            return null;
                    }
                }
                if (animator.runtimeAnimatorController != null && animator.isInitialized)
                {
                    running = true;
                    foreach (AnimatorControllerParameter p in animator.parameters)
                    {
                        if (p.name != name)
                            continue;
                        value = p.type == AnimatorControllerParameterType.Float ? animator.GetFloat(name)
                            : p.type == AnimatorControllerParameterType.Int ? animator.GetInteger(name)
                            : animator.GetBool(name) ? 1f : 0f;
                        return null;
                    }
                }
            }
            return running ? "the running controllers have no \"" + name + "\" (Apply the card first)."
                : "only a Play mode tool sets \"" + name + "\" (Gesture Manager, for example).";
        }

        private static bool ReadFromPlayable(Playable playable, string name, int depth, out float value)
        {
            value = 0f;
            if (!playable.IsValid() || depth > 16)
                return false;
            if (playable.GetPlayableType() == typeof(AnimatorControllerPlayable))
            {
                var controller = (AnimatorControllerPlayable)playable;
                for (int i = 0; i < controller.GetParameterCount(); i++)
                {
                    AnimatorControllerParameter p = controller.GetParameter(i);
                    if (p.name != name)
                        continue;
                    value = p.type == AnimatorControllerParameterType.Float ? controller.GetFloat(name)
                        : p.type == AnimatorControllerParameterType.Int ? controller.GetInteger(name)
                        : controller.GetBool(name) ? 1f : 0f;
                    return true;
                }
                return false;
            }
            for (int i = 0; i < playable.GetInputCount(); i++)
                if (ReadFromPlayable(playable.GetInput(i), name, depth + 1, out value))
                    return true;
            return false;
        }

        // ------------------------------------------------------------------ one component

        // The VRCFury / MA add-on the component belongs to (a prefab dropped onto the avatar that has parts of one of them),
        // or null. A plain prefab, such as hair without them, is the avatar's own.
        private static string AddOn(Component component, GameObject avatar)
        {
            if (ExternalToggles.AddOnName(component, avatar) == null)
                return null;
            GameObject root = PrefabUtility.GetNearestPrefabInstanceRoot(component.gameObject);
            while (root != null && root != avatar && root.transform.IsChildOf(avatar.transform))
            {
                if (root.GetComponentsInChildren<MonoBehaviour>(true).Any(IsAddOnPart))
                    return root.name;
                Transform parent = root.transform.parent;
                root = parent == null ? null : PrefabUtility.GetNearestPrefabInstanceRoot(parent.gameObject);
            }
            return null;
        }

        private static bool IsAddOnPart(MonoBehaviour behaviour)
        {
            string name = behaviour == null ? null : behaviour.GetType().FullName;
            return name != null && (name == ExternalProps.VrcFuryType || name.StartsWith(ExternalProps.MaPrefix, System.StringComparison.Ordinal));
        }

        private static void AddPhysBoneValues(LiveSourceItem item, SerializedObject so)
        {
            item.values.Add(YesNo(LiveValue.Grabbed, "Grabbed"));
            item.values.Add(YesNo(LiveValue.Posed, "Posed"));
            item.values.Add(Number(LiveValue.Angle, "Angle", 0f, 1f, 0.5f, 0.3f));
            LiveValueInfo stretch = Number(LiveValue.Stretch, "Stretch", 0f, 1f, 0.5f, 0.3f);
            if (FloatOf(so, "maxStretch") <= 0f)
                stretch.blocked = "This PhysBone may not stretch (Max Stretch is 0).";
            item.values.Add(stretch);
            LiveValueInfo squish = Number(LiveValue.Squish, "Squish", 0f, 1f, 0.5f, 0.3f);
            if (IntOf(so, "version") == 0)
                squish.blocked = "This PhysBone may not squish (Version 1.0 has no squish).";
            else if (FloatOf(so, "maxSquish") <= 0f)
                squish.blocked = "This PhysBone may not squish (Max Squish is 0).";
            item.values.Add(squish);
        }

        private static LiveValueInfo ContactValue(int receiverType)
        {
            if (receiverType == ReceiverConstant)
                return YesNo(LiveValue.None, "Touched");
            if (receiverType == ReceiverOnEnter)
            {
                LiveValueInfo once = YesNo(LiveValue.None, "Touch start");
                once.blocked = "This receiver is on for one moment only (OnEnter): a card can not use that yet.";
                return once;
            }
            return Number(LiveValue.None, "Proximity", 0f, 1f, 0.5f, 0.3f);
        }

        // The object's name and the parameter; the whole path where two entries would read the same.
        private static void SetLabels(List<LiveSourceItem> items, GameObject avatar)
        {
            System.Func<LiveSourceItem, string, string> label = (item, name) =>
                name + " (" + (item.parameter.Length == 0 ? "no name" : item.parameter) + ")";
            foreach (LiveSourceItem item in items)
                item.label = label(item, item.component.gameObject.name);
            foreach (var same in items.GroupBy(i => i.source + "|" + i.label).Where(g => g.Count() > 1).ToList())
                foreach (LiveSourceItem item in same)
                    item.label = label(item, item.objectPath.Length == 0 ? avatar.name : item.objectPath.Replace("/", " > "));
        }

        private static LiveValueInfo Number(LiveValue value, string label, float start, float end, float onAt, float offAt)
        {
            return new LiveValueInfo { value = value, label = label, start = start, end = end, onAt = onAt, offAt = offAt };
        }

        private static LiveValueInfo YesNo(LiveValue value, string label)
        {
            return new LiveValueInfo { value = value, label = label, yesNo = true };
        }

        // ------------------------------------------------------------------ serialized fields

        private static string StringOf(SerializedObject so, string field)
        {
            SerializedProperty p = so.FindProperty(field);
            return p != null && p.propertyType == SerializedPropertyType.String ? p.stringValue ?? "" : "";
        }

        private static float FloatOf(SerializedObject so, string field)
        {
            SerializedProperty p = so.FindProperty(field);
            return p != null && p.propertyType == SerializedPropertyType.Float ? p.floatValue : 0f;
        }

        private static int IntOf(SerializedObject so, string field)
        {
            SerializedProperty p = so.FindProperty(field);
            return p == null ? -1 : p.propertyType == SerializedPropertyType.Enum ? p.enumValueIndex : p.intValue;
        }

        // True when a False / True / Other option of the SDK is False. A field that is not there is not off.
        private static bool IsOff(SerializedObject so, string field)
        {
            SerializedProperty p = so.FindProperty(field);
            return p != null && p.propertyType == SerializedPropertyType.Enum && p.enumValueIndex >= 0 && p.enumValueIndex < p.enumNames.Length &&
                   p.enumNames[p.enumValueIndex] == "False";
        }

        private static bool BoolOf(SerializedObject so, string field)
        {
            SerializedProperty p = so.FindProperty(field);
            return p != null && p.propertyType == SerializedPropertyType.Boolean && p.boolValue;
        }
    }
}
