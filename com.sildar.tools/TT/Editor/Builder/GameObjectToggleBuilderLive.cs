using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Avatars.ScriptableObjects;

namespace Sildar.ToggleTweak.Editor
{
    // Reaction cards (liveSetup): a value of the avatar (PhysBone, Contact Receiver, VRChat) drives the card. Its FX layer is
    // Idle (Off clip, layer weight 0) and Live (weight 1) with a 1D tree on the value (Follow) or the On clip (Switch and
    // yes/no values), and transitions for the value, the menu switch, the pause values and "Only while". The wanted layer is
    // worked out first (PlanLive, also for the Apply plan's errors); every Apply rebuilds what differs from it. Also here: the
    // wanted order of the Reaction layers in the FX, the layers a card may not lose to and the "not applied" order check, the
    // name an unnamed PhysBone gets and the card's part of the signature.
    // What the rows of a Reaction card show about it (GameObjectToggleBuilder.ReadLiveCard).
    internal sealed class LiveCardInfo
    {
        public bool picked;              // something is picked under "Driven by" (it may be gone from the avatar)
        public LiveSourceItem item;      // the PhysBone or Contact Receiver; null for a VRChat value or when gone
        public LiveValueInfo value;      // null: nothing picked, or gone
        public bool yesNo;               // it switches on and off: no way to move to pick, no numbers
        public bool follows;             // as strong as the value: object, component and material swap rows are not used
        public string newBoneName;       // the name Apply gives the PhysBone, or null
        public readonly List<string> notes = new List<string>();        // yellow lines about the value
        public string losesToNote;       // yellow line under "Loses to", or null
        public string onlyWhileNote;     // yellow line under "Only while", or null
        public readonly List<string> sameLayers = new List<string>();   // "Loses to": layers that change the same things
        public readonly List<string> otherLayers = new List<string>();  // and all others it can lose to
        public readonly List<AnimatorControllerParameter> conditions = new List<AnimatorControllerParameter>(); // "Only while"
    }

    internal static partial class GameObjectToggleBuilder
    {
        internal const string LiveStateName = "Live";
        // Follow: the parts of the range the value must pass to start and fall back under to end.
        private const float LiveEnterPart = 0.02f;
        private const float LiveLeavePart = 0.01f;

        internal const string FaceTrackingParameter = "UserFaceTracking";
        // Set by face tracking add-ons: a pause value only when the avatar really has it.
        private static readonly string[] AddOnPauseParameters = { "EyeTrackingActive", "LipTrackingActive", "ExpressionTrackingActive" };

        private sealed class LiveWanted
        {
            public string parameter = "";   // the live value in the FX
            public bool numbers;            // false: it switches like a yes/no value
            // The value's own tests: Idle -> Live is one transition for each of `valueOn`, Live -> Idle one for each of `valueOff`.
            public readonly List<AnimatorCondition[]> valueOn = new List<AnimatorCondition[]>();
            public readonly List<AnimatorCondition[]> valueOff = new List<AnimatorCondition[]>();
            // The rest: every Idle -> Live also needs all of `on`; Live -> Idle is one more transition for each of `off`.
            public readonly List<AnimatorCondition> on = new List<AnimatorCondition>();
            public readonly List<AnimatorCondition> off = new List<AnimatorCondition>();
            // FX parameters to add, or (the live value only) to turn into a Float.
            public readonly Dictionary<string, AnimatorControllerParameterType> types = new Dictionary<string, AnimatorControllerParameterType>();
            public readonly List<string> errors = new List<string>();
            public readonly List<string> notes = new List<string>();
            public string naming;           // the Apply plan line when an unnamed PhysBone gets a name
        }

        // Read only. ownLayer: the card's own layer ("" = none yet). switchName: the menu switch parameter.
        private static LiveWanted PlanLive(ToggleTweakProjectData project, ToggleConfiguration toggle, GameObject avatar, AnimatorController fx,
                                           string ownLayer, string switchName)
        {
            var wanted = new LiveWanted();
            LiveReaction live = toggle.live;
            string problem = LiveValues.Problem(live, avatar);
            if (problem != null)
            {
                wanted.errors.Add(problem);
                return wanted;
            }

            // The name comes from the component as it is now, never from the stored name (a renamed component leaves it old).
            LiveSourceItem item = LiveValues.Resolve(live, avatar);
            LiveValueInfo info = item != null ? item.Value(live.value) : LiveValues.VrchatValues().First(v => v.value == live.value);
            string newName = NewBoneName(project, item, avatar, switchName);
            if (newName != null)
                wanted.naming = "PhysBone on '" + item.component.name + "': gets the parameter name '" + newName + "' (it has none)";
            string parameter = LiveValues.FxName(live.source, live.value, newName ?? (item != null ? item.parameter : ""));
            if (parameter == switchName)
            {
                wanted.errors.Add("The menu switch would get the same name as the value that drives the card ('" + parameter + "'). Rename the card.");
                return wanted;
            }
            wanted.parameter = parameter;

            var current = new Dictionary<string, AnimatorControllerParameterType>();
            foreach (AnimatorControllerParameter p in fx.parameters)
                current[p.name] = p.type;

            // A number needs a Float; a yes/no value keeps the type it has.
            wanted.numbers = !info.yesNo;
            bool there = current.TryGetValue(parameter, out AnimatorControllerParameterType type);
            if (!there)
                type = info.yesNo ? AnimatorControllerParameterType.Bool : AnimatorControllerParameterType.Float;
            else if (type == AnimatorControllerParameterType.Trigger)
                wanted.errors.Add("'" + parameter + "' is a trigger in the FX, so it can not drive a card.");
            else if (wanted.numbers && type != AnimatorControllerParameterType.Float)
            {
                if (type == AnimatorControllerParameterType.Bool && ReadAsBoolByOtherLayer(fx, parameter, ownLayer))
                {
                    wanted.numbers = false;
                    wanted.notes.Add("'" + parameter + "' is a yes/no value that another FX layer reads, so it stays one: " +
                                     "the card switches on and off with it and its numbers are not used.");
                }
                else if (type == AnimatorControllerParameterType.Int && ReadByOtherLayer(fx, parameter, ownLayer))
                    wanted.errors.Add("'" + parameter + "' is a whole number (Int) that another FX layer reads, so it can not become a Float.");
                else
                    type = AnimatorControllerParameterType.Float;
            }
            if (!there || current[parameter] != type)
                wanted.types[parameter] = type;

            if (!wanted.numbers)
            {
                wanted.valueOn.Add(new[] { IsTrue(parameter, type) });
                wanted.valueOff.Add(new[] { IsFalse(parameter, type) });
            }
            else if (live.move == LiveMove.Switch)
            {
                float onAt = LiveValues.Used(live, live.onAt), offAt = LiveValues.Used(live, live.offAt);
                bool rising = onAt > offAt, both = LiveValues.BothWays(live);
                wanted.valueOn.AddRange(rising ? Beyond(AtLeast, AtMost, onAt, parameter, both) : Within(AtLeast, AtMost, onAt, parameter, both));
                wanted.valueOff.AddRange(rising ? Within(AtLeast, AtMost, offAt, parameter, both) : Beyond(AtLeast, AtMost, offAt, parameter, both));
            }
            else
            {
                // Strict on both sides, so a value that rests exactly at "0% at" leaves.
                float start = LiveValues.Used(live, live.start), range = LiveValues.Used(live, live.end) - start;
                float enter = start + range * LiveEnterPart, leave = start + range * LiveLeavePart;
                bool both = LiveValues.BothWays(live);
                wanted.valueOn.AddRange(range > 0f ? Beyond(Above, Below, enter, parameter, both) : Within(Above, Below, enter, parameter, both));
                wanted.valueOff.AddRange(range > 0f ? Within(Above, Below, leave, parameter, both) : Beyond(Above, Below, leave, parameter, both));
            }

            if (live.menuSwitch)
            {
                if (!current.TryGetValue(switchName, out AnimatorControllerParameterType switchType))
                    switchType = AnimatorControllerParameterType.Bool;
                wanted.on.Add(IsTrue(switchName, switchType));
                wanted.off.Add(IsFalse(switchName, switchType));
            }

            if (live.pauseFaceTracking)
                foreach (KeyValuePair<string, AnimatorControllerParameterType> pause in PauseParameters(avatar, current))
                {
                    if (pause.Key == parameter)
                        continue;
                    if (!current.ContainsKey(pause.Key))
                        wanted.types[pause.Key] = pause.Value;
                    wanted.on.Add(IsFalse(pause.Key, pause.Value));
                    wanted.off.Add(IsTrue(pause.Key, pause.Value));
                }

            LiveCondition only = live.onlyWhile;
            if (only != null && !string.IsNullOrEmpty(only.parameter))
            {
                // Its type after this Apply: the card's own value may be turned into a Float just now.
                AnimatorControllerParameterType onlyType;
                if (wanted.types.TryGetValue(only.parameter, out onlyType) || current.TryGetValue(only.parameter, out onlyType))
                    AddOnlyWhile(wanted, only, onlyType);
                else
                    wanted.errors.Add("Only while: '" + only.parameter + "' is not in the FX anymore. Pick another parameter or none.");
            }
            CheckLosesTo(wanted, project, toggle, fx);
            if (wanted.numbers && live.move == LiveMove.Follow)
                CheckFollowRows(wanted, toggle);
            return wanted;
        }

        // A tree can not blend these: the rows a Radial refuses too.
        private static void CheckFollowRows(LiveWanted wanted, ToggleConfiguration toggle)
        {
            for (int i = 0; i < toggle.actions.Count; i++)
            {
                ToggleActionType type = toggle.actions[i].actionType;
                string what = type == ToggleActionType.GameObject ? "turn objects on and off"
                    : type == ToggleActionType.Component ? "turn components on and off"
                    : type == ToggleActionType.MaterialSwap ? "swap materials" : null;
                if (what != null)
                    wanted.errors.Add("Action " + (i + 1) + ": a card that follows a value cannot " + what +
                                      ". Pick 'Switches on and off' under Moves, or remove the row.");
            }
        }

        // ------------------------------------------------------------------ what the window shows

        // True once something is picked under "Driven by" (it may be gone from the avatar since).
        internal static bool LivePicked(LiveReaction live)
        {
            if (live == null || live.source == LiveSource.None)
                return false;
            return live.source == LiveSource.Contact ? !string.IsNullOrEmpty(live.sourceName) : live.value != LiveValue.None;
        }

        // What the card's rows show: the source, the lines Apply would say and the lists to pick from. Read only.
        internal static LiveCardInfo ReadLiveCard(ToggleTweakProjectData project, ToggleConfiguration toggle, GameObject avatar)
        {
            var info = new LiveCardInfo();
            LiveReaction live = toggle.live;
            info.picked = LivePicked(live);
            VRCAvatarDescriptor descriptor = avatar != null ? AvatarDescriptorUtility.GetDescriptor(avatar) : null;
            AnimatorController fx = descriptor != null ? GetFxAnimatorController(descriptor) : null;

            if (info.picked && avatar != null)
            {
                if (live.source == LiveSource.VRChat)
                    info.value = LiveValues.VrchatValues().FirstOrDefault(v => v.value == live.value);
                else
                {
                    info.item = LiveValues.Resolve(live, avatar);
                    info.value = info.item != null ? info.item.Value(live.value) : null;
                }
                info.yesNo = info.value != null && info.value.yesNo;
                string problem = LiveValues.Problem(live, avatar);
                if (problem != null)
                    info.notes.Add(problem);
                string note = LiveValues.Note(live, avatar);
                if (note != null)
                    info.notes.Add(note);
            }

            if (fx != null)
            {
                AddLosesToChoices(info, project, toggle, fx);
                info.conditions.AddRange(fx.parameters.Where(p => p.type != AnimatorControllerParameterType.Trigger &&
                    p.name != FaceTrackingParameter && !AddOnPauseParameters.Contains(p.name)));
            }

            if (info.picked && fx != null && descriptor.expressionParameters != null)
            {
                var c = new Context { avatar = avatar, descriptor = descriptor, controller = fx, parameters = descriptor.expressionParameters };
                // The switch name Apply will use: the PhysBone name it gives depends on it.
                string switchName = ResolveParameterName(project, toggle, c);
                LiveWanted wanted = PlanLive(project, toggle, avatar, fx, toggle.layerName ?? "", switchName);
                if (wanted.parameter.Length > 0)
                    info.yesNo = !wanted.numbers; // a yes/no value another layer reads stays one
                foreach (string line in wanted.notes.Concat(wanted.errors))
                {
                    if (line.StartsWith("Loses to:", StringComparison.Ordinal))
                        info.losesToNote = line;
                    else if (line.StartsWith("Only while:", StringComparison.Ordinal))
                        info.onlyWhileNote = line;
                    else if (wanted.notes.Contains(line))
                        info.notes.Add(line);
                }
                info.newBoneName = NewBoneName(project, info.item, avatar, switchName);
            }

            info.follows = info.picked && !info.yesNo && live.move == LiveMove.Follow;
            return info;
        }

        // "Loses to": the layers that change the same things as the card (as the layer order looks for them), then all
        // others. Layers a card can not lose to are left out.
        private static void AddLosesToChoices(LiveCardInfo info, ToggleTweakProjectData project, ToggleConfiguration toggle,
                                              AnimatorController fx)
        {
            var mine = new HashSet<string>(toggle.actions.Where(a => a != null)
                .SelectMany(a => AppliedBindingsOf(a))
                .Select(b => b.path + "|" + b.typeName + "|" + b.propertyName));
            foreach (AnimatorControllerLayer layer in fx.layers)
            {
                if (LosesToProblem(project, toggle, fx, layer.name) != null)
                    continue;
                bool same = mine.Count > 0 && layer.stateMachine != null && LayerOverwrites.CurvesOf(layer).Overlaps(mine);
                (same ? info.sameLayers : info.otherLayers).Add(layer.name);
            }
        }

        // ------------------------------------------------------------------ an unnamed PhysBone

        // The name the card's PhysBone gets at Apply; null when it has one (never changed) or the card uses none. The same
        // answer for the Apply plan and the write: the switch name counts as taken before and after the card is on the avatar.
        internal static string NewBoneName(ToggleTweakProjectData project, LiveSourceItem item, GameObject avatar, string switchName)
        {
            if (item == null || item.source != LiveSource.PhysBone || item.parameter.Length > 0)
                return null;
            HashSet<string> taken = LiveValues.TakenNames(avatar, project);
            taken.Add(switchName);
            return LiveValues.FreeName(item.component.name, taken);
        }

        // Apply: an unnamed PhysBone gets its name, on the scene object in Apply's Undo step (a prefab keeps its file and
        // gets an override). Every card that pointed at it without a name now points at it by that name.
        private static void NameLiveBone(ToggleTweakProjectData project, ToggleConfiguration toggle, GameObject avatar, string switchName)
        {
            if (!toggle.liveSetup || toggle.live.source != LiveSource.PhysBone)
                return;
            LiveSourceItem item = LiveValues.Resolve(toggle.live, avatar);
            string name = NewBoneName(project, item, avatar, switchName);
            if (name == null)
                return;
            using (var so = new SerializedObject(item.component))
            {
                so.FindProperty("parameter").stringValue = name;
                so.ApplyModifiedProperties();
            }
            string path = toggle.live.objectPath;
            foreach (ToggleConfiguration card in project.toggles.Where(t => t != null && t.liveSetup && t.live.source == LiveSource.PhysBone &&
                                                                            t.live.objectPath == path && string.IsNullOrEmpty(t.live.sourceName)))
                card.live.sourceName = name;
            toggle.live.sourceName = name; // also when the card still had an old name
        }

        // ------------------------------------------------------------------ "not applied"

        // True when a card with "Loses to" no longer stands right before that layer (a script or a hand move): only other
        // Reaction layers may stand in between. A layer that is gone only warns (Apply could not fix it). Read only and cheap
        // (GetStatus runs on every redraw): layer names, and the state names of a layer in between.
        internal static bool LiveOrderChanged(AnimatorController fx, ToggleConfiguration toggle)
        {
            if (!toggle.liveSetup || toggle.live == null || string.IsNullOrEmpty(toggle.live.losesToLayer))
                return false;
            int card = FindLayerIndex(fx, toggle.layerName);
            int to = FindLayerIndex(fx, toggle.live.losesToLayer);
            if (card < 0 || to <= 0 || to == card)
                return false;
            return card > to || fx.layers.Skip(card + 1).Take(to - card - 1).Any(layer => !HasLiveStates(layer));
        }

        // Clean up uses it too, to know a Reaction card's leftover layer.
        internal static bool HasLiveStates(AnimatorControllerLayer layer)
        {
            AnimatorStateMachine machine = layer.stateMachine;
            return machine != null && machine.states.Length == 2 &&
                   FindState(machine, IdleStateName) != null && FindState(machine, LiveStateName) != null;
        }

        // Every setting of a Reaction card, for its signature (a change shows "not applied"). Not addedParameters: Apply
        // fills that itself.
        private static void AppendLive(StringBuilder sb, LiveReaction live)
        {
            LiveCondition only = live.onlyWhile;
            sb.Append("|L[").Append(live.source).Append(';').Append(live.objectPath).Append(';').Append(live.sourceName)
              .Append(';').Append(live.value).Append(';').Append(live.move)
              .Append(';').Append(SigNum(live.start)).Append(';').Append(SigNum(live.end))
              .Append(';').Append(SigNum(live.onAt)).Append(';').Append(SigNum(live.offAt))
              .Append(';').Append(live.losesToLayer)
              .Append(';').Append(only?.parameter).Append(';').Append(only?.test).Append(';').Append(SigNum(only?.number ?? 0f))
              .Append(';').Append(live.menuSwitch ? '1' : '0').Append(live.pauseFaceTracking ? '1' : '0');
            // A Turning card applied before it counted both ways shows "not applied" once.
            if (LiveValues.BothWays(live))
                sb.Append(";both");
            sb.Append(']');
        }

        private static void AddOnlyWhile(LiveWanted wanted, LiveCondition only, AnimatorControllerParameterType type)
        {
            string name = only.parameter;
            float n = only.number;
            bool number = only.test == LiveTest.Above || only.test == LiveTest.Below;
            if (type == AnimatorControllerParameterType.Trigger)
                wanted.errors.Add("Only while: '" + name + "' is a trigger and can not be tested.");
            else if (!number)
            {
                bool on = only.test == LiveTest.IsOn;
                wanted.on.Add(on ? IsTrue(name, type) : IsFalse(name, type));
                wanted.off.Add(on ? IsFalse(name, type) : IsTrue(name, type));
            }
            else if (type == AnimatorControllerParameterType.Bool)
                wanted.errors.Add("Only while: '" + name + "' is a yes/no value now: pick 'is on' or 'is off'.");
            else if (type == AnimatorControllerParameterType.Int)
            {
                bool above = only.test == LiveTest.Above;
                float edge = above ? Mathf.Floor(n) : Mathf.Ceil(n);
                wanted.on.Add(Condition(above ? AnimatorConditionMode.Greater : AnimatorConditionMode.Less, edge, name));
                wanted.off.Add(Condition(above ? AnimatorConditionMode.Less : AnimatorConditionMode.Greater, above ? edge + 1f : edge - 1f, name));
            }
            else if (only.test == LiveTest.Above)
            {
                wanted.on.Add(Condition(AnimatorConditionMode.Greater, n, name));
                wanted.off.Add(AtMost(name, n));
            }
            else
            {
                wanted.on.Add(Condition(AnimatorConditionMode.Less, n, name));
                wanted.off.Add(AtLeast(name, n));
            }
        }

        // UserFaceTracking (VRChat's own, a yes/no value) and the add-on values the avatar has, with the type the FX has or the
        // add-on declares.
        private static List<KeyValuePair<string, AnimatorControllerParameterType>> PauseParameters(
            GameObject avatar, Dictionary<string, AnimatorControllerParameterType> current)
        {
            var result = new List<KeyValuePair<string, AnimatorControllerParameterType>>();
            List<AnimatorControllerParameter> addOn = ExternalToggles.FullControllerAnimators(avatar)
                .Concat(MaBuildParts.MergeAnimators(avatar).Select(m => m.controller).Where(m => m != null))
                .SelectMany(a => a.parameters).ToList();
            VRCAvatarDescriptor descriptor = AvatarDescriptorUtility.GetDescriptor(avatar);
            VRCExpressionParameters asset = descriptor != null ? descriptor.expressionParameters : null;
            var names = new HashSet<string>(ExternalToggles.FullControllerParameterNames(avatar));
            names.UnionWith(ExternalToggles.MaParameterNames(avatar).Select(p => p.Key));

            foreach (string name in new[] { FaceTrackingParameter }.Concat(AddOnPauseParameters))
            {
                AnimatorControllerParameterType type;
                if (!current.TryGetValue(name, out type))
                {
                    AnimatorControllerParameter declared = addOn.FirstOrDefault(p => p.name == name);
                    VRCExpressionParameters.Parameter expression = asset == null || asset.parameters == null
                        ? null : asset.parameters.FirstOrDefault(p => p != null && p.name == name);
                    if (declared != null)
                        type = declared.type;
                    else if (expression != null)
                        type = expression.valueType == VRCExpressionParameters.ValueType.Float ? AnimatorControllerParameterType.Float
                            : expression.valueType == VRCExpressionParameters.ValueType.Int ? AnimatorControllerParameterType.Int
                            : AnimatorControllerParameterType.Bool;
                    else if (name == FaceTrackingParameter || names.Contains(name))
                        type = AnimatorControllerParameterType.Bool;
                    else
                        continue;
                }
                result.Add(new KeyValuePair<string, AnimatorControllerParameterType>(name, type));
            }
            return result;
        }

        // True when a layer other than `ownLayer` has a condition on the parameter.
        private static bool ReadByOtherLayer(AnimatorController fx, string parameter, string ownLayer)
        {
            return fx.layers.Any(l => l.name != ownLayer && l.stateMachine != null &&
                                      MenuImportScanner.AllTransitions(l.stateMachine).Any(t => t.conditions.Any(c => c.parameter == parameter)));
        }

        // ------------------------------------------------------------------ layer order and "Loses to"

        // Why a card may not lose to this layer of the FX; null when it may.
        internal static string LosesToProblem(ToggleTweakProjectData project, ToggleConfiguration toggle, AnimatorController fx, string layer)
        {
            if (fx.layers.Length > 0 && layer == fx.layers[0].name)
                return "is the base layer, which always plays in full";
            if (layer == VectorDefaultsLayerName || layer == DbtLayerName)
                return "is a shared Toggle Tweak layer";
            if (layer == EyeReactionFind.ReactionsLayerName)
                return "is the Eyes setup reactions layer";
            if (layer == toggle.layerName)
                return "is this card's own layer";
            if (project.toggles.Any(t => t != null && t != toggle && t.liveSetup && t.layerName == layer))
                return "is another Reaction card's layer";
            return null;
        }

        private static void CheckLosesTo(LiveWanted wanted, ToggleTweakProjectData project, ToggleConfiguration toggle, AnimatorController fx)
        {
            string name = toggle.live.losesToLayer;
            if (string.IsNullOrEmpty(name))
                return;
            AnimatorControllerLayer layer = fx.layers.FirstOrDefault(l => l.name == name);
            if (layer == null)
            {
                wanted.notes.Add("Loses to: the layer '" + name + "' is not in the FX anymore, so the card wins over all layers.");
                return;
            }
            string problem = LosesToProblem(project, toggle, fx, name);
            if (problem != null)
                wanted.errors.Add("Loses to: '" + name + "' " + problem + ". Pick another layer or Nothing.");
            else if (WritesAtRest(layer, toggle))
                wanted.notes.Add("Loses to: '" + name + "' writes the same values even when nothing happens, so this card would never show.");
        }

        // The layer plays (weight above 0) and its first state writes a value the card's rows write.
        private static bool WritesAtRest(AnimatorControllerLayer layer, ToggleConfiguration toggle)
        {
            AnimatorState rest = layer.stateMachine != null ? layer.stateMachine.defaultState : null;
            if (rest == null || layer.defaultWeight <= 0f)
                return false;
            var mine = new HashSet<string>(toggle.actions.SelectMany(a => AppliedBindingsOf(a)).Select(b => b.path + "|" + b.propertyName));
            return AllClips(rest.motion, 0).Any(c => c != null && AnimationUtility.GetCurveBindings(c)
                .Concat(AnimationUtility.GetObjectReferenceCurveBindings(c))
                .Any(b => mine.Contains(b.path + "|" + b.propertyName)));
        }

        // A new Reaction card's layer does not stay at the end of the FX: it goes right behind the last Toggle Tweak layer, else right
        // before the layer that was last (a hand-made last layer stays last). Layers that write its values move it on later.
        private static int PlaceNewLiveLayer(AnimatorController fx, ToggleTweakProjectData project, int index)
        {
            AnimatorControllerLayer[] layers = fx.layers;
            int to = Math.Max(1, index - 1);
            for (int i = index - 1; i > 0; i--)
            {
                string name = layers[i].name;
                if (name != VectorDefaultsLayerName && (name.StartsWith(LayerPrefix, StringComparison.Ordinal) ||
                                                        FxLayerOwners.OwnerOf(project, name, out _) != FxLayerOwner.Creator))
                {
                    to = i + 1;
                    break;
                }
            }
            if (to >= index)
                return index;
            MoveLayerKeepControls(fx, index, to);
            return to;
        }

        // Every FX layer (by its index now) in the wanted order; only the Reaction layers (`managed`) change place. A card with
        // "Loses to" stands right before that layer. The others (Eyes setup first, then the cards in list order) stand right
        // behind the last other layer that writes their values; with no such layer they stay, in list order.
        private static List<int> WantedLayerOrder(ToggleTweakProjectData project, VRCAvatarDescriptor descriptor, AnimatorController fx,
                                                  out HashSet<int> managed)
        {
            AnimatorControllerLayer[] layers = fx.layers;
            var group = new List<int>();
            var losing = new Dictionary<string, List<int>>();
            var liveCurves = new HashSet<string>();
            managed = new HashSet<int>();

            int reactions = project.toggles.Any(t => t != null && t.reactionSetup) ? FindLayerIndex(fx, EyeReactionFind.ReactionsLayerName) : -1;
            if (reactions > 0 && managed.Add(reactions))
                group.Add(reactions);

            foreach (ToggleConfiguration card in project.toggles.Where(t => t != null && t.liveSetup && !string.IsNullOrEmpty(t.layerName)))
            {
                int index = FindLayerIndex(fx, card.layerName);
                if (index <= 0 || !managed.Add(index))
                    continue;
                string to = card.live != null ? card.live.losesToLayer : "";
                if (!string.IsNullOrEmpty(to) && FindLayerIndex(fx, to) >= 0 && LosesToProblem(project, card, fx, to) == null)
                {
                    if (!losing.ContainsKey(to))
                        losing[to] = new List<int>();
                    losing[to].Add(index);
                }
                else
                {
                    group.Add(index);
                    liveCurves.UnionWith(LayerOverwrites.CurvesOf(layers[index]));
                }
            }

            HashSet<int> moved = managed;
            List<int> others = Enumerable.Range(0, layers.Length).Where(i => !moved.Contains(i)).ToList();

            // The place in `others` the group stands behind; -1 when no other layer writes its values.
            int anchor = reactions > 0 ? others.IndexOf(EyelidWriterIndex(project, descriptor, fx)) : -1;
            for (int p = others.Count - 1; p > anchor && liveCurves.Count > 0; p--)
                if (LayerOverwrites.CurvesOf(layers[others[p]]).Overlaps(liveCurves))
                {
                    anchor = p;
                    break;
                }
            // Toggle Tweak's vector defaults stay right behind the base layer.
            if (anchor == 0 && others.Count > 1 && layers[others[1]].name == VectorDefaultsLayerName)
                anchor = 1;

            bool inOrder = group.SequenceEqual(group.OrderBy(i => i));
            System.Func<int, int> place = i => others.Count(o => o < i) - 1;
            var slot = new Dictionary<int, int>();
            foreach (int member in group)
                slot[member] = anchor >= 0 ? anchor : place(inOrder ? member : group.Min());

            var wanted = new List<int>();
            for (int p = 0; p < others.Count; p++)
            {
                string name = layers[others[p]].name;
                List<int> before;
                if (losing.TryGetValue(name, out before))
                {
                    wanted.AddRange(before);
                    losing.Remove(name);
                }
                wanted.Add(others[p]);
                wanted.AddRange(group.Where(m => slot[m] == p));
            }
            return wanted;
        }

        // ------------------------------------------------------------------ conditions

        private static AnimatorCondition Condition(AnimatorConditionMode mode, float threshold, string parameter)
        {
            return new AnimatorCondition { mode = mode, threshold = threshold, parameter = parameter };
        }

        private static AnimatorCondition Above(string parameter, float n) => Condition(AnimatorConditionMode.Greater, n, parameter);

        private static AnimatorCondition Below(string parameter, float n) => Condition(AnimatorConditionMode.Less, n, parameter);

        // The value is past n: one test, or for a value that counts both ways one transition for each way (past n, or past -n).
        private static IEnumerable<AnimatorCondition[]> Beyond(Func<string, float, AnimatorCondition> above, Func<string, float, AnimatorCondition> below,
                                                               float n, string parameter, bool both)
        {
            yield return new[] { above(parameter, n) };
            if (both)
                yield return new[] { below(parameter, -n) };
        }

        // The value is not past n: one test, or both tests of one transition (between -n and n).
        private static IEnumerable<AnimatorCondition[]> Within(Func<string, float, AnimatorCondition> above, Func<string, float, AnimatorCondition> below,
                                                               float n, string parameter, bool both)
        {
            yield return both ? new[] { below(parameter, n), above(parameter, -n) } : new[] { below(parameter, n) };
        }

        private static AnimatorCondition IsTrue(string parameter, AnimatorControllerParameterType type)
        {
            if (type == AnimatorControllerParameterType.Bool)
                return Condition(AnimatorConditionMode.If, 0f, parameter);
            return Condition(AnimatorConditionMode.Greater, type == AnimatorControllerParameterType.Int ? 0f : 0.5f, parameter);
        }

        private static AnimatorCondition IsFalse(string parameter, AnimatorControllerParameterType type)
        {
            if (type == AnimatorControllerParameterType.Bool)
                return Condition(AnimatorConditionMode.IfNot, 0f, parameter);
            return Condition(AnimatorConditionMode.Less, type == AnimatorControllerParameterType.Int ? 1f : 0.5f, parameter);
        }

        // value >= n and value <= n: Unity only has strict tests, so the threshold is the next float on the other side.
        private static AnimatorCondition AtLeast(string parameter, float n)
        {
            return Condition(AnimatorConditionMode.Greater, -NextUp(-n), parameter);
        }

        private static AnimatorCondition AtMost(string parameter, float n)
        {
            return Condition(AnimatorConditionMode.Less, NextUp(n), parameter);
        }

        private static float NextUp(float x)
        {
            if (x == 0f)
                return 1.2e-38f;
            int bits = BitConverter.ToInt32(BitConverter.GetBytes(x), 0);
            return BitConverter.ToSingle(BitConverter.GetBytes(x > 0f ? bits + 1 : bits - 1), 0);
        }

        // ------------------------------------------------------------------ the layer

        // Remembers an FX parameter Toggle Tweak added for the card, so Remove never takes a creator's.
        private static void RememberLiveParameter(ToggleConfiguration toggle, string name)
        {
            if (!toggle.live.addedParameters.Contains(name))
                toggle.live.addedParameters.Add(name);
        }

        // Builds or refreshes the card's layer. False (nothing changed): the layer has states that are not the card's, or the
        // card can not be built (the Apply plan already refused that).
        private static bool EnsureLiveStates(ToggleTweakProjectData project, AnimatorController fx, AnimatorStateMachine machine,
                                             ToggleConfiguration toggle, GameObject avatar, int layerIndex, bool writeDefaults, string layerName, string switchName)
        {
            AnimatorState idle = FindState(machine, IdleStateName);
            AnimatorState live = FindState(machine, LiveStateName);
            if (machine.states.Length > 0 && (idle == null || live == null || machine.states.Length != 2))
            {
                Debug.LogWarning("Toggle Tweak: layer '" + layerName + "' has a different structure than expected. It was left unchanged.");
                return false;
            }
            LiveWanted wanted = PlanLive(project, toggle, avatar, fx, layerName, switchName);
            if (wanted.errors.Count > 0)
            {
                Debug.LogWarning("Toggle Tweak: " + wanted.errors[0]);
                return false;
            }

            foreach (KeyValuePair<string, AnimatorControllerParameterType> pair in wanted.types)
                EnsureLiveParameter(fx, toggle, pair.Key, pair.Value);

            if (machine.states.Length == 0)
            {
                idle = AddStateForUndo(machine, IdleStateName, new Vector3(300f, 0f, 0f));
                live = AddStateForUndo(machine, LiveStateName, new Vector3(300f, 100f, 0f));
                idle.writeDefaultValues = writeDefaults;
                live.writeDefaultValues = writeDefaults;
            }
            SetLayerWeightControl(idle, layerIndex, 0f);
            SetLayerWeightControl(live, layerIndex, 1f);

            SetLiveMotion(fx, idle, toggle.offClip);
            if (wanted.numbers && toggle.live.move == LiveMove.Follow)
                EnsureLiveTree(fx, live, toggle, wanted.parameter);
            else
                SetLiveMotion(fx, live, toggle.onClip);

            EnsureLiveTransitions(idle, live, wanted.valueOn.Select(v => v.Concat(wanted.on).ToArray()).ToList());
            EnsureLiveTransitions(live, idle, wanted.valueOff.Concat(wanted.off.Select(c => new[] { c })).ToList());

            SetDefaultState(machine, idle);
            EditorUtility.SetDirty(machine);
            return true;
        }

        private static void EnsureLiveParameter(AnimatorController fx, ToggleConfiguration toggle, string name, AnimatorControllerParameterType type)
        {
            AnimatorControllerParameter[] all = fx.parameters;
            int at = Array.FindIndex(all, p => p.name == name);
            RecordNow(fx);
            if (at < 0)
            {
                fx.AddParameter(new AnimatorControllerParameter { name = name, type = type });
                RememberLiveParameter(toggle, name);
            }
            else
            {
                all[at].type = type;
                all[at].defaultFloat = 0f;
                all[at].defaultInt = 0;
                all[at].defaultBool = false;
                fx.parameters = all;
            }
        }

        // A state's motion; a blend tree it leaves behind (a sub-asset of the controller) is deleted.
        private static void SetLiveMotion(AnimatorController fx, AnimatorState state, Motion motion)
        {
            var old = state.motion as BlendTree;
            if (state.motion == motion)
                return;
            SetMotion(state, motion);
            if (old != null && AssetDatabase.GetAssetPath(old) == AssetDatabase.GetAssetPath(fx))
                Undo.DestroyObjectImmediate(old);
        }

        // The Follow tree: the Off clip at "0% at", the On clip at "100% at", lower number first (a falling range). A value that
        // counts both ways has the same places again below 0 (On -3, Off 0, On 3).
        private static void EnsureLiveTree(AnimatorController fx, AnimatorState state, ToggleConfiguration toggle, string parameter)
        {
            float start = LiveValues.Used(toggle.live, toggle.live.start), end = LiveValues.Used(toggle.live, toggle.live.end);
            var places = new List<ChildMotion>
            {
                new ChildMotion { motion = toggle.offClip, threshold = start, timeScale = 1f },
                new ChildMotion { motion = toggle.onClip, threshold = end, timeScale = 1f }
            };
            if (LiveValues.BothWays(toggle.live))
                places.AddRange(places.Where(c => c.threshold != 0f)
                    .Select(c => new ChildMotion { motion = c.motion, threshold = -c.threshold, timeScale = 1f }).ToList());
            ChildMotion[] children = places.OrderBy(c => c.threshold).ToArray();

            var tree = state.motion as BlendTree;
            if (tree == null || tree.blendType != BlendTreeType.Simple1D || AssetDatabase.GetAssetPath(tree) != AssetDatabase.GetAssetPath(fx))
            {
                tree = new BlendTree
                {
                    name = "Live " + toggle.toggleName,
                    blendType = BlendTreeType.Simple1D,
                    blendParameter = parameter,
                    useAutomaticThresholds = false,
                    hideFlags = HideFlags.HideInHierarchy
                };
                AssetDatabase.AddObjectToAsset(tree, fx);
                Undo.RegisterCreatedObjectUndo(tree, UndoName);
                RecordNow(tree);
                tree.children = children;
                SetLiveMotion(fx, state, tree);
            }
            else if (tree.blendParameter != parameter || tree.useAutomaticThresholds || !SameChildren(tree.children, children))
            {
                RecordNow(tree);
                tree.blendParameter = parameter;
                tree.useAutomaticThresholds = false;
                tree.children = children;
                EditorUtility.SetDirty(tree);
            }
        }

        // The transitions of `from`, all faded ones to `to`: left alone when they are as wanted, else made again.
        private static void EnsureLiveTransitions(AnimatorState from, AnimatorState to, List<AnimatorCondition[]> wanted)
        {
            AnimatorStateTransition[] have = from.transitions;
            bool same = have.Length == wanted.Count && !have.Where((t, i) =>
                t.destinationState != to || t.hasExitTime || !Mathf.Approximately(t.duration, ReactionFade) ||
                t.conditions.Length != wanted[i].Length ||
                t.conditions.Where((c, j) => c.mode != wanted[i][j].mode || c.parameter != wanted[i][j].parameter ||
                                             !Mathf.Approximately(c.threshold, wanted[i][j].threshold)).Any()).Any();
            if (same)
                return;

            foreach (AnimatorStateTransition old in have)
            {
                RecordNow(from);
                from.RemoveTransition(old);
            }
            foreach (AnimatorCondition[] conditions in wanted)
            {
                AnimatorStateTransition transition = AddInstantTransition(from, to);
                transition.duration = ReactionFade;
                foreach (AnimatorCondition c in conditions)
                    transition.AddCondition(c.mode, c.threshold, c.parameter);
            }
        }
    }
}
