using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using VRC.SDK3.Avatars.Components;

namespace Sildar.ToggleTweak.Editor
{
    // Eyes setup, Reactions card (TT_Contacts): the layer 'TT Reactions' plays the headpat and eye poke reactions of the card's
    // eyeReactions. One layer plays one state at a time (Idle / Headpat / Poke Both / Poke L / Poke R), so a pat and a poke never
    // stack. Idle sets the layer's own weight to 0 and every reaction state sets it to 1 (VRChat Animator Layer Control, FX, blend
    // time = the fade), so the layer writes nothing between reactions and the Blink under it is back. First true transition wins:
    // Idle: Headpat > Poke Both > Poke L > Poke R; a poke state goes to Headpat when a pat starts, Poke L / R <-> Poke Both
    // when the other eye is poked or let go; any state goes to Idle when its value drops or TT_Contacts is off. Receivers are
    // never changed: a Bool receiver parameter becomes a Float only when no other layer reads it as a Bool. Picked gestures
    // (the card's pauseGestures masks) hold the reactions back: none starts while one is held and one in progress ends.
    internal static partial class GameObjectToggleBuilder
    {
        internal const string ReactionsCardName = "Reactions";
        internal const string ReactionsParameterName = EyeReactionFind.ReactionsParameter;
        internal const string HeadpatStateName = "Headpat";
        internal const string PokeBothStateName = "Poke Both";
        internal const string PokeLeftStateName = "Poke L";
        internal const string PokeRightStateName = "Poke R";
        // A reaction starts above this value and ends below the lower one (the gap stops flicker).
        internal const float ReactionEnter = 0.05f;
        internal const float ReactionLeave = 0.01f;
        // Seconds: the transition fade and the layer weight blend (equal, or the eyes snap open).
        internal const float ReactionFade = 0.1f;

        // The parameter of a reaction ("" = the card has none of that part).
        internal static string ReactionParameter(ToggleConfiguration toggle, EyeReactionKind kind)
        {
            EyeReaction reaction = toggle.eyeReactions == null ? null : toggle.eyeReactions.FirstOrDefault(r => r != null && r.kind == kind);
            return reaction == null || string.IsNullOrEmpty(reaction.parameter) ? "" : reaction.parameter;
        }

        private static AnimationClip ReactionClip(ToggleConfiguration toggle, EyeReactionKind kind)
        {
            EyeReaction reaction = toggle.eyeReactions == null ? null : toggle.eyeReactions.FirstOrDefault(r => r != null && r.kind == kind);
            return reaction == null ? null : reaction.clip;
        }

        // True when a layer other than `ownLayer` reads the parameter with If / IfNot (the type must stay a Bool then).
        internal static bool ReadAsBoolByOtherLayer(AnimatorController fx, string parameter, string ownLayer)
        {
            foreach (AnimatorControllerLayer layer in fx.layers)
            {
                if (layer.name == ownLayer || layer.stateMachine == null)
                    continue;
                foreach (AnimatorTransitionBase t in MenuImportScanner.AllTransitions(layer.stateMachine))
                    foreach (AnimatorCondition cond in t.conditions)
                        if (cond.parameter == parameter && (cond.mode == AnimatorConditionMode.If || cond.mode == AnimatorConditionMode.IfNot))
                            return true;
            }
            return false;
        }

        // The Animator parameters of the card: TT_Contacts (Bool, default on) and every receiver parameter. A missing receiver
        // parameter is added as a Float; a Bool one becomes a Float only when no other layer reads it as a Bool; every other type
        // stays. No Expression Parameter (contacts need no sync).
        private static void EnsureReactionParameters(AnimatorController fx, ToggleConfiguration toggle, string ownLayer)
        {
            EnsureAnimatorParameterOfKind(fx, toggle.parameterName, ToggleParameterKind.Toggle, toggle.defaultEnabled ? 1f : 0f, toggle.parameterIsExternal);
            foreach (string name in toggle.eyeReactions.Where(r => r != null && !string.IsNullOrEmpty(r.parameter)).Select(r => r.parameter).Distinct())
            {
                AnimatorControllerParameter[] all = fx.parameters;
                int at = System.Array.FindIndex(all, p => p.name == name);
                if (at < 0)
                {
                    RecordNow(fx);
                    fx.AddParameter(new AnimatorControllerParameter { name = name, type = AnimatorControllerParameterType.Float });
                }
                else if (all[at].type == AnimatorControllerParameterType.Bool && !ReadAsBoolByOtherLayer(fx, name, ownLayer))
                {
                    RecordNow(fx);
                    all[at].type = AnimatorControllerParameterType.Float;
                    all[at].defaultFloat = 0f;
                    all[at].defaultBool = false;
                    fx.parameters = all;
                }
            }
            // The gesture parameters the card waits on (VRChat fills them in; no Expression Parameter).
            foreach (string name in PausePairs(toggle).Select(p => p.Key).Distinct())
                if (!fx.parameters.Any(p => p.name == name))
                {
                    RecordNow(fx);
                    fx.AddParameter(new AnimatorControllerParameter { name = name, type = AnimatorControllerParameterType.Int });
                }
        }

        private static AnimatorControllerParameterType ReactionParameterType(AnimatorController fx, string name)
        {
            AnimatorControllerParameter p = fx.parameters.FirstOrDefault(x => x.name == name);
            return p == null ? AnimatorControllerParameterType.Float : p.type;
        }

        // "The reaction is on": Bool If, Int > 0, Float > 0.05.
        private static void AddReactionOn(AnimatorStateTransition t, string parameter, AnimatorControllerParameterType type)
        {
            if (type == AnimatorControllerParameterType.Bool)
                t.AddCondition(AnimatorConditionMode.If, 0f, parameter);
            else if (type == AnimatorControllerParameterType.Int)
                t.AddCondition(AnimatorConditionMode.Greater, 0f, parameter);
            else
                t.AddCondition(AnimatorConditionMode.Greater, ReactionEnter, parameter);
        }

        // "The reaction is not on" (to start another one): Bool IfNot, Int < 1, Float < 0.05.
        private static void AddReactionNotOn(AnimatorStateTransition t, string parameter, AnimatorControllerParameterType type)
        {
            if (type == AnimatorControllerParameterType.Bool)
                t.AddCondition(AnimatorConditionMode.IfNot, 0f, parameter);
            else if (type == AnimatorControllerParameterType.Int)
                t.AddCondition(AnimatorConditionMode.Less, 1f, parameter);
            else
                t.AddCondition(AnimatorConditionMode.Less, ReactionEnter, parameter);
        }

        // "The reaction is over": Bool IfNot, Int < 1, Float < 0.01.
        private static void AddReactionOver(AnimatorStateTransition t, string parameter, AnimatorControllerParameterType type)
        {
            if (type == AnimatorControllerParameterType.Bool)
                t.AddCondition(AnimatorConditionMode.IfNot, 0f, parameter);
            else if (type == AnimatorControllerParameterType.Int)
                t.AddCondition(AnimatorConditionMode.Less, 1f, parameter);
            else
                t.AddCondition(AnimatorConditionMode.Less, ReactionLeave, parameter);
        }

        private sealed class ReactionPart
        {
            public string parameter;
            public AnimatorControllerParameterType type;
            public void On(AnimatorStateTransition t) => AddReactionOn(t, parameter, type);
            public void NotOn(AnimatorStateTransition t) => AddReactionNotOn(t, parameter, type);
            public void Over(AnimatorStateTransition t) => AddReactionOver(t, parameter, type);
        }

        // A faded transition (0.1 s) that waits on the card's switch (TT_Contacts is on) and then on what `conditions` adds.
        private static AnimatorStateTransition ReactionTransition(AnimatorState from, AnimatorState to, string gate, bool needsGate)
        {
            AnimatorStateTransition t = AddInstantTransition(from, to);
            t.duration = ReactionFade;
            if (needsGate)
                t.AddCondition(AnimatorConditionMode.If, 0f, gate);
            return t;
        }

        // The VRChat Layer Control of a state: the FX layer at `layerIndex` goes to `weight` over the fade.
        private static void SetLayerWeightControl(AnimatorState state, int layerIndex, float weight)
        {
            VRCAnimatorLayerControl control = state.behaviours.OfType<VRCAnimatorLayerControl>().FirstOrDefault();
            if (control == null)
            {
                RecordNow(state);
                control = state.AddStateMachineBehaviour<VRCAnimatorLayerControl>();
            }
            RecordNow(control);
            control.playable = VRC.SDKBase.VRC_AnimatorLayerControl.BlendableLayer.FX;
            control.layer = layerIndex;
            control.goalWeight = weight;
            control.blendDuration = ReactionFade;
            EditorUtility.SetDirty(control);
        }

        // The layer's own index everywhere it points at itself (a layer that was moved before the next Apply).
        private static void FixReactionLayerControls(AnimatorStateMachine machine, int layerIndex)
        {
            foreach (VRC.SDKBase.VRC_AnimatorLayerControl c in FxLayerRemove.FxLayerControls(machine, 0).ToList())
                if (c.layer != layerIndex)
                {
                    RecordNow(c);
                    c.layer = layerIndex;
                    EditorUtility.SetDirty(c);
                }
        }

        // The Reactions layer of a Reactions card. An empty machine is built; a machine that already has the Idle state only gets
        // empty motions filled, its layer controls pointed at its own place and the default state set (a second Apply changes
        // nothing). Anything else is left as it is.
        private static bool EnsureReactionStates(AnimatorController fx, AnimatorStateMachine machine, ToggleConfiguration toggle,
                                                 int layerIndex, bool writeDefaults, string layerName)
        {
            AnimatorState idle = FindState(machine, IdleStateName);
            if (machine.states.Length > 0 && idle == null)
            {
                Debug.LogWarning("Toggle Tweak: layer '" + layerName + "' has a different structure than expected. It was left unchanged.");
                return false;
            }
            EnsureReactionParameters(fx, toggle, layerName);
            string gate = toggle.parameterName;

            if (machine.states.Length == 0)
            {
                idle = AddStateForUndo(machine, IdleStateName, new Vector3(300f, 0f, 0f));
                idle.writeDefaultValues = writeDefaults;
                SetLayerWeightControl(idle, layerIndex, 0f);

                var parts = new Dictionary<EyeReactionKind, ReactionPart>();
                // A kept creator headpat (entry with a receiver and no clip): no Headpat state, the pokes wait for it.
                ReactionPart K = null;
                foreach (EyeReactionKind kind in new[] { EyeReactionKind.Headpat, EyeReactionKind.PokeLeft, EyeReactionKind.PokeRight })
                {
                    string parameter = ReactionParameter(toggle, kind);
                    if (parameter == "")
                        continue;
                    var part = new ReactionPart { parameter = parameter, type = ReactionParameterType(fx, parameter) };
                    if (kind == EyeReactionKind.Headpat && ReactionClip(toggle, kind) == null)
                        K = part;
                    else
                        parts[kind] = part;
                }
                bool hasPat = parts.ContainsKey(EyeReactionKind.Headpat);
                bool hasL = parts.ContainsKey(EyeReactionKind.PokeLeft);
                bool hasR = parts.ContainsKey(EyeReactionKind.PokeRight);
                bool hasBoth = hasL && hasR;

                AnimatorState Make(string name, EyeReactionKind kind, Vector3 position)
                {
                    AnimatorState s = AddStateForUndo(machine, name, position);
                    SetMotion(s, ReactionClip(toggle, kind));
                    s.writeDefaultValues = writeDefaults;
                    SetLayerWeightControl(s, layerIndex, 1f);
                    return s;
                }
                AnimatorState pat = hasPat ? Make(HeadpatStateName, EyeReactionKind.Headpat, new Vector3(600f, -100f, 0f)) : null;
                AnimatorState both = hasBoth ? Make(PokeBothStateName, EyeReactionKind.PokeBoth, new Vector3(600f, 0f, 0f)) : null;
                AnimatorState pokeL = hasL ? Make(PokeLeftStateName, EyeReactionKind.PokeLeft, new Vector3(600f, 100f, 0f)) : null;
                AnimatorState pokeR = hasR ? Make(PokeRightStateName, EyeReactionKind.PokeRight, new Vector3(600f, 200f, 0f)) : null;
                ReactionPart H = hasPat ? parts[EyeReactionKind.Headpat] : null;
                ReactionPart L = hasL ? parts[EyeReactionKind.PokeLeft] : null;
                ReactionPart R = hasR ? parts[EyeReactionKind.PokeRight] : null;

                // A picked gesture (one that changes the eyes) is held: no reaction starts, and one in progress ends first, so the
                // gesture's eyes win. One Equals transition per picked gesture (an OR), added before the others so it wins.
                List<KeyValuePair<string, int>> held = PausePairs(toggle);
                foreach (AnimatorState state in new[] { pat, both, pokeL, pokeR }.Where(s => s != null))
                    foreach (KeyValuePair<string, int> pair in held)
                        ReactionTransition(state, idle, gate, false).AddCondition(AnimatorConditionMode.Equals, pair.Value, pair.Key);

                // Idle: Headpat > Poke Both > Poke L (not R) > Poke R (not L), while no picked gesture is held.
                if (hasPat) { AnimatorStateTransition t = ReactionTransition(idle, pat, gate, true); H.On(t); AddNoneHeld(t, held); }
                if (hasBoth) { AnimatorStateTransition t = ReactionTransition(idle, both, gate, true); L.On(t); R.On(t); if (K != null) K.NotOn(t); AddNoneHeld(t, held); }
                if (hasL) { AnimatorStateTransition t = ReactionTransition(idle, pokeL, gate, true); L.On(t); if (hasR) R.NotOn(t); if (K != null) K.NotOn(t); AddNoneHeld(t, held); }
                if (hasR) { AnimatorStateTransition t = ReactionTransition(idle, pokeR, gate, true); R.On(t); if (hasL) L.NotOn(t); if (K != null) K.NotOn(t); AddNoneHeld(t, held); }

                // Every reaction state: the switch off ends it first; a pat starts from a poke state.
                foreach (AnimatorState state in new[] { pat, both, pokeL, pokeR }.Where(s => s != null))
                    AddBoolTransition(state, idle, gate, false).duration = ReactionFade;
                // The creator's headpat starts: a poke in progress ends.
                if (K != null)
                    foreach (AnimatorState poke in new[] { both, pokeL, pokeR }.Where(s => s != null))
                        K.On(ReactionTransition(poke, idle, gate, false));
                if (hasPat)
                {
                    foreach (AnimatorState poke in new[] { both, pokeL, pokeR }.Where(s => s != null))
                        H.On(ReactionTransition(poke, pat, gate, false));
                    H.Over(ReactionTransition(pat, idle, gate, false));
                }
                if (hasBoth)
                {
                    // Both poked: one eye let go -> the other eye's poke; both let go -> Idle.
                    { AnimatorStateTransition t = ReactionTransition(both, idle, gate, false); L.Over(t); R.Over(t); }
                    L.Over(ReactionTransition(both, pokeR, gate, false));
                    R.Over(ReactionTransition(both, pokeL, gate, false));
                    R.On(ReactionTransition(pokeL, both, gate, false));
                    L.On(ReactionTransition(pokeR, both, gate, false));
                }
                if (hasL) L.Over(ReactionTransition(pokeL, idle, gate, false));
                if (hasR) R.Over(ReactionTransition(pokeR, idle, gate, false));
            }
            else
            {
                foreach (EyeReactionKind kind in new[] { EyeReactionKind.Headpat, EyeReactionKind.PokeLeft, EyeReactionKind.PokeRight, EyeReactionKind.PokeBoth })
                {
                    string name = kind == EyeReactionKind.Headpat ? HeadpatStateName : kind == EyeReactionKind.PokeLeft ? PokeLeftStateName
                        : kind == EyeReactionKind.PokeRight ? PokeRightStateName : PokeBothStateName;
                    AnimatorState state = FindState(machine, name);
                    if (state != null && state.motion == null && ReactionClip(toggle, kind) != null)
                        SetMotion(state, ReactionClip(toggle, kind));
                }
                FixReactionLayerControls(machine, layerIndex);
            }

            SetDefaultState(machine, FindState(machine, IdleStateName));
            EditorUtility.SetDirty(machine);
            return true;
        }

        // The Reactions layer starts at weight 0: it writes nothing until a reaction sets its weight to 1.
        private static void SetReactionLayerWeightZero(AnimatorController fx, int layerIndex)
        {
            AnimatorControllerLayer[] layers = fx.layers;
            if (layerIndex < 0 || layerIndex >= layers.Length || layers[layerIndex].defaultWeight == 0f)
                return;
            RecordNow(fx);
            layers[layerIndex].defaultWeight = 0f;
            fx.layers = layers;
        }
    }
}
