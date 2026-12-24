using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using VRC.SDK3.Avatars.Components;

namespace Sildar.ToggleTweak.Editor
{
    // Read only: what the avatar already has for headpat and eye poke reactions (Eyes setup). Lists the contact receivers
    // (parameter, tags, part guess by parameter or object name, Local Only), the creator FX layers that read a receiver
    // parameter (with their clips and whether they read it as a Bool), the layers that write the eyelid blend shapes, the
    // Reactions card (TT_Contacts) and the Blink state (none / creator layer / Toggle Tweak card), and whether VRCFury is on
    // the avatar (its parts are not visible here). Nothing is changed and nothing is guessed: two receivers that look like
    // the same part are both listed and the part is ambiguous. Toggle Tweak's own layers never count as the creator's.
    internal enum EyeReactionPart
    {
        Unknown,
        Headpat,
        PokeLeft,
        PokeRight,
        // A poke receiver whose side the name does not say.
        PokeUnknownSide
    }

    internal enum EyeBlinkState
    {
        None,
        // A creator layer that passes LoopLayerFind's simple loop check.
        Creator,
        // A creator blink that LoopLayerFind refuses (listed with the reason, never replaced).
        CreatorRefused,
        // A Toggle Tweak Blink card.
        ToggleTweak
    }

    internal sealed class EyeReceiver
    {
        public VRCAvatarDescriptor owner;
        public Component component;
        public string path = "";
        public string parameter = "";
        public readonly List<string> tags = new List<string>();
        // Constant 0, OnEnter 1, Proximity 2 (the SDK's ReceiverType).
        public int receiverType = -1;
        public bool localOnly;
        public EyeReactionPart part;
    }

    internal sealed class EyeParameterReader
    {
        public int layerIndex;
        public string layerName = "";
        public string parameter = "";
        public EyeReactionPart part;
        public readonly List<AnimationClip> clips = new List<AnimationClip>();
        public bool writesEyelids;
    }

    internal sealed class EyelidWriter
    {
        public int layerIndex;
        public string layerName = "";
        // The shape names written: "Eye Closed", "Eye Closed L", "Eye Closed R".
        public readonly List<string> shapes = new List<string>();
        public bool isToggleTweak;
        public bool isReactionsLayer;
        public bool isLiveLayer; // a Reaction card's layer
    }

    internal sealed class EyeReactionFindResult
    {
        public readonly List<EyeReceiver> receivers = new List<EyeReceiver>();
        public readonly List<EyeParameterReader> readers = new List<EyeParameterReader>();
        public readonly List<EyelidWriter> eyelidWriters = new List<EyelidWriter>();
        public ToggleConfiguration reactionsCard;
        // The FX layer 'TT Reactions'; -1 when the avatar has none.
        public int reactionsLayerIndex = -1;
        public EyeBlinkState blink;
        public string blinkLayerName = "";
        public string blinkRefusal = "";
        public bool vrcFury;

        // The receivers that look like this part. Two with different parameters = ambiguous (never guessed).
        public List<EyeReceiver> ReceiversOf(EyeReactionPart part) => receivers.Where(r => r.part == part).ToList();

        public bool IsAmbiguous(EyeReactionPart part) =>
            ReceiversOf(part).Select(r => r.parameter).Distinct().Count() > 1;

        // The only receiver of the part, or null when there is none or more than one parameter (ambiguous).
        public EyeReceiver Single(EyeReactionPart part)
        {
            List<EyeReceiver> list = ReceiversOf(part);
            return list.Count > 0 && !IsAmbiguous(part) ? list[0] : null;
        }

        // The last FX layer that writes an eyelid shape, not counting Reaction layers (they would jump over each other);
        // -1 when none.
        public int LastWriterIndex() =>
            eyelidWriters.Where(w => !w.isReactionsLayer && !w.isLiveLayer).Select(w => w.layerIndex).DefaultIfEmpty(-1).Max();
    }

    internal static class EyeReactionFind
    {
        internal const string ReactionsParameter = "TT_Contacts";
        internal const string ReactionsLayerName = GameObjectToggleBuilder.LayerPrefix + "Reactions";
        private static readonly string[] EyelidShapes = { "Eye Closed", "Eye Closed L", "Eye Closed R" };

        public static EyeReactionFindResult Find(AnimatorController fx, VRCAvatarDescriptor descriptor, ToggleTweakProjectData project)
        {
            var result = new EyeReactionFindResult();
            GameObject avatar = descriptor == null ? null : descriptor.gameObject;
            if (avatar != null)
            {
                result.vrcFury = HasVrcFury(avatar);
                ReadReceivers(avatar, descriptor, result);
            }
            result.reactionsCard = FindReactionsCard(project);
            ReadBlink(fx, descriptor, project, result);
            if (fx == null)
                return result;

            HashSet<string> ttLayers = TtLayerNames(project);
            var receiverParameters = new HashSet<string>(result.receivers.Where(r => r.parameter.Length > 0).Select(r => r.parameter));
            var liveLayers = new HashSet<string>(project != null && project.toggles != null
                ? project.toggles.Where(t => t != null && t.liveSetup).Select(t => t.layerName)
                : Enumerable.Empty<string>());
            AnimatorControllerLayer[] layers = fx.layers;
            for (int i = 0; i < layers.Length; i++)
            {
                bool isTt = IsTtLayer(layers[i].name, ttLayers);
                bool isReactions = layers[i].name == ReactionsLayerName;
                if (isReactions && result.reactionsLayerIndex < 0)
                    result.reactionsLayerIndex = i;
                AnimatorStateMachine machine = layers[i].stateMachine;
                if (machine == null)
                    continue;

                List<AnimationClip> clips = MenuImportScanner.AllStates(machine).SelectMany(s => Clips(s.motion, 0)).Distinct().ToList();
                var writer = new EyelidWriter { layerIndex = i, layerName = layers[i].name, isToggleTweak = isTt, isReactionsLayer = isReactions };
                writer.isLiveLayer = liveLayers.Contains(layers[i].name);
                foreach (string shape in EyelidShapes)
                    if (clips.Any(c => WritesShape(c, shape)))
                        writer.shapes.Add(shape);
                if (writer.shapes.Count > 0)
                    result.eyelidWriters.Add(writer);

                // A Toggle Tweak layer never counts as the creator's.
                if (isTt)
                    continue;
                foreach (string parameter in receiverParameters)
                {
                    bool reads = false;
                    foreach (AnimatorTransitionBase t in MenuImportScanner.AllTransitions(machine))
                        foreach (AnimatorCondition cond in t.conditions)
                            if (cond.parameter == parameter)
                                reads = true;
                    if (!reads && MenuImportScanner.AllStates(machine).Any(s => BlendUsesParameter(s.motion, parameter, 0)))
                        reads = true;
                    if (!reads)
                        continue;
                    var reader = new EyeParameterReader
                    {
                        layerIndex = i, layerName = layers[i].name, parameter = parameter,
                        part = result.receivers.First(r => r.parameter == parameter).part,
                        writesEyelids = writer.shapes.Count > 0
                    };
                    reader.clips.AddRange(clips);
                    result.readers.Add(reader);
                }
            }
            return result;
        }

        // ------------------------------------------------------------------ receivers

        // The VRChat Dynamics components are read by type name and SerializedObject (like ParameterHints), so a project
        // without them still compiles and finds nothing.
        private static void ReadReceivers(GameObject avatar, VRCAvatarDescriptor descriptor, EyeReactionFindResult result)
        {
            foreach (Component component in avatar.GetComponentsInChildren<Component>(true))
            {
                if (component == null || component.GetType().Name != "VRCContactReceiver")
                    continue;
                using (var serialized = new SerializedObject(component))
                {
                    var receiver = new EyeReceiver
                    {
                        owner = descriptor, component = component,
                        path = AvatarDescriptorUtility.PathOf(component.transform, avatar),
                        parameter = StringOf(serialized, "parameter"),
                        receiverType = IntOf(serialized, "receiverType", -1),
                        localOnly = BoolOf(serialized, "localOnly")
                    };
                    SerializedProperty tags = serialized.FindProperty("collisionTags");
                    if (tags != null && tags.isArray)
                        for (int i = 0; i < tags.arraySize; i++)
                            receiver.tags.Add(tags.GetArrayElementAtIndex(i).stringValue);
                    receiver.part = GuessPart(receiver.parameter, component.gameObject.name);
                    result.receivers.Add(receiver);
                }
            }
        }

        private static string StringOf(SerializedObject so, string field)
        {
            SerializedProperty p = so.FindProperty(field);
            return p != null && p.propertyType == SerializedPropertyType.String ? p.stringValue ?? "" : "";
        }

        private static int IntOf(SerializedObject so, string field, int fallback)
        {
            SerializedProperty p = so.FindProperty(field);
            return p == null ? fallback : p.propertyType == SerializedPropertyType.Enum ? p.enumValueIndex : p.intValue;
        }

        private static bool BoolOf(SerializedObject so, string field)
        {
            SerializedProperty p = so.FindProperty(field);
            return p != null && p.propertyType == SerializedPropertyType.Boolean && p.boolValue;
        }

        // The part a receiver looks like, by its parameter first, then by its object name. A name that says nothing = Unknown.
        internal static EyeReactionPart GuessPart(string parameter, string objectName)
        {
            EyeReactionPart part = GuessFromName(parameter);
            return part != EyeReactionPart.Unknown ? part : GuessFromName(objectName);
        }

        private static EyeReactionPart GuessFromName(string name)
        {
            if (string.IsNullOrEmpty(name))
                return EyeReactionPart.Unknown;
            // The last segment of "Contacts/EyePokeL"; letters only, lower case ("eyepokel").
            string last = name.Substring(name.LastIndexOf('/') + 1);
            string letters = new string(last.Where(char.IsLetter).ToArray()).ToLowerInvariant();
            if (letters.Contains("headpat") || letters.Contains("headpet") || letters == "pat" || letters == "pet")
                return EyeReactionPart.Headpat;
            int poke = letters.IndexOf("poke", StringComparison.Ordinal);
            if (poke < 0)
                return EyeReactionPart.Unknown;
            string before = letters.Substring(0, poke);
            string after = letters.Substring(poke + 4);
            if (after.StartsWith("left", StringComparison.Ordinal) || after == "l" || before.EndsWith("left", StringComparison.Ordinal))
                return EyeReactionPart.PokeLeft;
            if (after.StartsWith("right", StringComparison.Ordinal) || after == "r" || before.EndsWith("right", StringComparison.Ordinal))
                return EyeReactionPart.PokeRight;
            return EyeReactionPart.PokeUnknownSide;
        }

        private static bool HasVrcFury(GameObject avatar)
        {
            foreach (MonoBehaviour mb in avatar.GetComponentsInChildren<MonoBehaviour>(true))
                if (mb != null && mb.GetType().FullName == ExternalProps.VrcFuryType)
                    return true;
            return false;
        }

        // ------------------------------------------------------------------ cards, blink

        private static ToggleConfiguration FindReactionsCard(ToggleTweakProjectData project)
        {
            if (project == null || project.toggles == null)
                return null;
            return project.toggles.FirstOrDefault(t => t != null && (t.parameterName == ReactionsParameter || t.layerName == ReactionsLayerName));
        }

        private static void ReadBlink(AnimatorController fx, VRCAvatarDescriptor descriptor, ToggleTweakProjectData project,
                                      EyeReactionFindResult result)
        {
            ToggleConfiguration card = project == null || project.toggles == null ? null : project.toggles.FirstOrDefault(t => t != null && t.loopSetup);
            if (card != null)
            {
                result.blink = EyeBlinkState.ToggleTweak;
                result.blinkLayerName = card.layerName ?? "";
                return;
            }
            LoopLayerFindResult loop = LoopLayerFind.Find(fx, descriptor, project);
            if (loop.candidates.Count > 0)
            {
                result.blink = EyeBlinkState.Creator;
                result.blinkLayerName = loop.candidates[0].layerName;
            }
            else if (loop.Refusal != null)
            {
                result.blink = EyeBlinkState.CreatorRefused;
                result.blinkRefusal = loop.Refusal;
                if (loop.refused.Count > 0)
                    result.blinkLayerName = loop.refused[0].layerName;
            }
        }

        // ------------------------------------------------------------------ layers

        private static HashSet<string> TtLayerNames(ToggleTweakProjectData project)
        {
            var names = new HashSet<string>();
            if (project != null && project.toggles != null)
                foreach (ToggleConfiguration t in project.toggles)
                    if (t != null && !string.IsNullOrEmpty(t.layerName))
                        names.Add(t.layerName);
            return names;
        }

        private static bool IsTtLayer(string name, HashSet<string> ttLayers) =>
            !string.IsNullOrEmpty(name) &&
            (ttLayers.Contains(name) || name.StartsWith(GameObjectToggleBuilder.LayerPrefix, StringComparison.Ordinal));

        private static bool WritesShape(AnimationClip clip, string shape)
        {
            if (clip == null)
                return false;
            string property = "blendShape." + shape;
            return AnimationUtility.GetCurveBindings(clip).Any(b => b.propertyName == property);
        }

        private static bool BlendUsesParameter(Motion motion, string parameter, int depth)
        {
            if (!(motion is BlendTree tree) || depth > 8)
                return false;
            if (tree.blendParameter == parameter || tree.blendParameterY == parameter)
                return true;
            foreach (ChildMotion child in tree.children)
                if (child.directBlendParameter == parameter || BlendUsesParameter(child.motion, parameter, depth + 1))
                    return true;
            return false;
        }

        private static IEnumerable<AnimationClip> Clips(Motion motion, int depth)
        {
            if (motion is AnimationClip clip)
                yield return clip;
            else if (motion is BlendTree tree && depth < 8)
                foreach (ChildMotion child in tree.children)
                    foreach (AnimationClip c in Clips(child.motion, depth + 1))
                        yield return c;
        }
    }
}
