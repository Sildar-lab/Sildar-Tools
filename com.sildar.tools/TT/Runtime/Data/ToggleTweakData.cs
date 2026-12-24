using System;
using System.Collections.Generic;
using UnityEngine;
using VRC.SDK3.Avatars.ScriptableObjects;

namespace Sildar.ToggleTweak
{
    // The saved data of a card: ToggleConfiguration (one card: toggle, radial or Choice), ToggleAction (one action row),
    // ToggleGroup (a menu or sub-menu), ChoiceOption, OptionValue, RadialStep and the enums. Saved in the Avatar Data.

    // New values are only added at the end, so saved data keeps its meaning.
    public enum ToggleActionType
    {
        GameObject,
        BlendShape,
        MaterialProperty,
        // Replaces the material in one slot of a renderer (for example outfit color variants).
        MaterialSwap,
        // Turns one component on or off (for example a PhysBone, a Light or a Particle System).
        Component,
        // Position, rotation or scale of an object (three curves x/y/z). Redesign plan Stage 2a, 2026-11-10.
        Transform
    }

    // One change that a toggle makes when it is switched on or off.
    // GameObject: the object is active when the toggle is on, hidden when it is off.
    // BlendShape: the blendshape weight is onValue when the toggle is on, offValue when off.
    // MaterialProperty: the float property of the material is onValue when on, offValue when off.
    [Serializable]
    public class ToggleAction
    {
        public ToggleActionType actionType = ToggleActionType.GameObject;

        // Path relative to the avatar root. For a BlendShape or MaterialProperty action this is
        // the path of the object that has the renderer.
        public string targetPath = "";

        // Stored by name, not by index, because indexes can change when an FBX is re-imported.
        public string blendShapeName = "";
        public float onValue = 100f;

        // GameObject actions only: true = the object is active when the toggle is on.
        // false = the object is hidden when the toggle is on (for example to hide an
        // outfit piece that is replaced by another one).
        public bool activeWhenOn = true;
        public float offValue = 0f;

        // MaterialProperty actions only: the shader property name WITHOUT spaces,
        // for example "_UDIMDiscardRow0_1" (the Animation window shows it with spaces).
        public string materialProperty = "";

        // MaterialProperty actions only: "SkinnedMeshRenderer" or "MeshRenderer".
        // The animation binding type depends on it. It is detected again when the toggle is applied.
        public string rendererTypeName = "SkinnedMeshRenderer";

        // MaterialSwap actions only: the material slot of the renderer, and the material for On and Off.
        // Off is normally the slot's original material. Slots are counted from 0.
        public int materialSlot;
        public Material onMaterial;
        public Material offMaterial;

        // Component actions only: the full type name of the component, for example "UnityEngine.Light".
        // activeWhenOn = true: the component is on when the toggle is on.
        public string componentType = "";

        // Choice cards only: the values of the card's Int parameter for which this row is "On".
        // For every other value the row is "Off". A row can belong to several values, for example 1 and 2.
        public List<int> choiceValues = new List<int>();

        // Color actions only (a MaterialProperty action with isColor = true): the Color property is animated with
        // four curves (r g b a). The color when the toggle is On and when it is Off. The window sets Off from the
        // material when the property is picked.
        public bool isColor;
        public Color onColor = Color.white;
        public Color offColor = Color.white;

        // Transform actions only: "m_LocalPosition", "localEulerAnglesRaw" (rotation in degrees) or "m_LocalScale",
        // and the value when the toggle is On and Off. Keep these fields at the end.
        public string transformProperty = "m_LocalScale";
        public Vector3 onVector = Vector3.one;
        public Vector3 offVector = Vector3.one;

        public bool IsTransformAction => actionType == ToggleActionType.Transform;

        // Choice cards only (redesign plan Stage 2b): one value per option. When set, the row gives every option its own
        // value and choiceValues / onValue / offValue are not used (they stay as they were). Keep this field at the end.
        public List<OptionValue> optionValues = new List<OptionValue>();

        public bool HasOptionValues => optionValues != null && optionValues.Count > 0;

        // A shallow copy (the lists are shared): used to read a per-option row as an On/Off row.
        public ToggleAction ShallowCopy() => (ToggleAction)MemberwiseClone();

        public Vector3 GetVector(bool toggleOn)
        {
            return toggleOn ? onVector : offVector;
        }

        public bool IsOnForChoice(int value)
        {
            return choiceValues != null && choiceValues.Contains(value);
        }

        public bool IsColorAction => actionType == ToggleActionType.MaterialProperty && isColor;

        public Color GetColor(bool toggleOn)
        {
            return toggleOn ? onColor : offColor;
        }

        public Material GetMaterial(bool toggleOn)
        {
            return toggleOn ? onMaterial : offMaterial;
        }

        public string BindingTypeName
        {
            get
            {
                switch (actionType)
                {
                    case ToggleActionType.BlendShape:
                        return "SkinnedMeshRenderer";
                    case ToggleActionType.MaterialProperty:
                    case ToggleActionType.MaterialSwap:
                        return rendererTypeName == "MeshRenderer" ? "MeshRenderer" : "SkinnedMeshRenderer";
                    case ToggleActionType.Component:
                        return componentType;
                    case ToggleActionType.Transform:
                        return "Transform";
                    default:
                        return "GameObject";
                }
            }
        }

        public string BindingProperty
        {
            get
            {
                switch (actionType)
                {
                    case ToggleActionType.BlendShape:
                        return "blendShape." + blendShapeName;
                    case ToggleActionType.MaterialProperty:
                        return "material." + materialProperty;
                    case ToggleActionType.MaterialSwap:
                        return "m_Materials.Array.data[" + materialSlot + "]";
                    case ToggleActionType.Component:
                        // A Particle System is turned on and off through its emission.
                        return componentType == "UnityEngine.ParticleSystem" ? "EmissionModule.enabled" : "m_Enabled";
                    case ToggleActionType.Transform:
                        return string.IsNullOrEmpty(transformProperty) ? "m_LocalScale" : transformProperty;
                    default:
                        return "m_IsActive";
                }
            }
        }

        public float GetValue(bool toggleOn)
        {
            if (actionType == ToggleActionType.BlendShape || actionType == ToggleActionType.MaterialProperty)
                return toggleOn ? onValue : offValue;

            // GameObject: 1 = active, 0 = hidden.
            return (toggleOn == activeWhenOn) ? 1f : 0f;
        }
    }

    // What a toggle controls. Toggle = on/off (Bool). Slider = a value from 0 to 1 (Float).
    // Choice = one card with several options of one Int parameter (each action row has its values).
    // Old way: a toggle in a choice list group is an option of one Int parameter.
    // New values are only added at the end, so saved data keeps its meaning.
    public enum ToggleKind
    {
        Toggle,
        Slider,
        Choice,
        // A two-axis or four-axis puppet (puppetAxes): Float parameters, one clip per position (choiceOptions 0-4).
        Puppet
    }

    // The value of a Choice row in one option (redesign plan Stage 2b). The field used depends on the row type:
    // number (GameObject / Component: 1 = on, 0 = off; BlendShape and Material: the value), color (a color Material
    // row), vector (Transform), material (Material swap).
    [Serializable]
    public class OptionValue
    {
        public int value;
        public float number;
        public Color color = Color.white;
        public Vector3 vector = Vector3.one;
        public Material material;
    }

    // The reactions of a Reactions card (Eyes setup). New values are only added at the end.
    public enum EyeReactionKind
    {
        Headpat,
        PokeLeft,
        PokeRight,
        // Both eyes poked: has no receiver of its own (it is PokeLeft and PokeRight together), only a clip.
        PokeBoth
    }

    // One reaction of a Reactions card: the contact receiver's parameter (what the layer reads), the receiver's path on the
    // avatar, the clip that plays, whether TT made the clip (created) and the creator layer it replaced ("" = none).
    [Serializable]
    public class EyeReaction
    {
        public EyeReactionKind kind;
        public string parameter = "";
        public string receiverPath = "";
        public AnimationClip clip;
        public bool created;
        public string sourceLayer = "";
    }

    // Reaction cards (live cards): a card that moves by itself with a value. Saved data: new values are only added at the end
    // of these enums, and later features only ADD fields to LiveReaction.

    // What drives the card. None = a new card, nothing picked yet.
    public enum LiveSource
    {
        None,
        PhysBone,
        Contact,
        VRChat
    }

    // Which value of the source. A Contact Receiver writes one value only, so it stays None there.
    public enum LiveValue
    {
        None,
        // PhysBone
        Grabbed,
        Posed,
        Angle,
        Stretch,
        Squish,
        // VRChat
        Voice,
        Falling,
        Rising,
        WalkSpeed,
        Turning,
        CrouchHeight,
        TriggerLeft,
        TriggerRight,
        Afk
    }

    // Follow = as strong as the value (start = 0%, end = 100%). Switch = on at onAt, off again at offAt.
    public enum LiveMove
    {
        Follow,
        Switch
    }

    public enum LiveTest
    {
        IsOn,
        IsOff,
        Above,
        Below
    }

    // "Only while": one condition on a parameter the FX already has. An empty name = no condition.
    [Serializable]
    public class LiveCondition
    {
        public string parameter = "";
        public LiveTest test;
        public float number;
    }

    [Serializable]
    public class LiveReaction
    {
        public LiveSource source;
        // PhysBone / Contact: the object with the component, relative to the avatar root.
        public string objectPath = "";
        // The component's own parameter name, to tell two components on one object apart. "" = a PhysBone without a name.
        public string sourceName = "";
        public LiveValue value;
        public LiveMove move;
        public float start = 0f;
        public float end = 1f;
        public float onAt = 0.5f;
        public float offAt = 0.3f;
        // "Loses to": the FX layer this card must stay before. "" = Nothing, the card wins over all.
        public string losesToLayer = "";
        public LiveCondition onlyWhile = new LiveCondition();
        public bool menuSwitch = true;
        public bool pauseFaceTracking;
        // FX parameters that Toggle Tweak added for this card, so Remove never takes a creator's.
        public List<string> addedParameters = new List<string>();
    }

    // A middle step of a Radial card (redesign plan Stage 2b): the clip at this position of the slider. Off is at 0 and
    // On at 1 (offClip / onClip); a step sits between them (Boob Size 1 / 2 / 3: the creator's clip at 0.5).
    [Serializable]
    public class RadialStep
    {
        public float threshold = 0.5f;
        public AnimationClip clip;
    }

    // A creator's main-menu control that Import kept as is (not Toggle Tweak's): its name, and how many Toggle Tweak main-menu
    // entries came before it in the creator's menu, so the main menu keeps the creator's order (a creator avatar C1 'Hand sign').
    [Serializable]
    public class KeptRootControl
    {
        public string name = "";
        public int before;
    }

    // One option of a Choice card. Value 0 is the default state; it has no menu button
    // (VRChat sets the parameter back to 0 when the active option button is turned off).
    [Serializable]
    public class ChoiceOption
    {
        public int value;
        public string optionName = "";

        // Icon of the option's menu button (optional).
        public Texture2D icon;

        // Generated clip of this value. It is written by Apply.
        public AnimationClip clip;
    }

    // Records a curve that Toggle Tweak wrote into the clips. It lets a later apply
    // remove curves that are no longer needed without touching curves that you added by hand.
    [Serializable]
    public class AppliedBinding
    {
        public string path;
        public string typeName;
        public string propertyName;
    }

    [Serializable]
    public class ToggleConfiguration
    {
        [SerializeField] private string id;
        public string Id => id;

        public string toggleName = "New Toggle";

        // Icon of the menu control (optional). VRChat recommends 256x256 or smaller.
        public Texture2D icon;

        // What this toggle changes. One toggle uses one parameter and one menu control,
        // no matter how many actions it has.
        public List<ToggleAction> actions = new List<ToggleAction>();

        // Old single-target field from the first version. It is converted into an action
        // by MigrateLegacy and then cleared.
        [HideInInspector] public string targetPath = "";

        public bool defaultEnabled = true;

        // Toggle (on/off) or Slider (0 to 1).
        public ToggleKind kind = ToggleKind.Toggle;

        // Default value of a slider (0 to 1).
        public float defaultSlider = 0f;

        // Saved: VRChat remembers the value when you change avatar or world.
        public bool saved = true;

        // Synced: other players see the change and it costs sync bits. Not synced = only local, 0 bits.
        public bool synced = true;

        // Sliders only: bits used to sync the Float parameter (2 to 8). 8 = full accuracy.
        // Fewer bits use less of the sync budget, but the slider has fewer steps.
        public int sliderBitWidth = 8;

        // Sliders only: time in seconds to move to a new value (Lerp Duration). 0 = off.
        public float lerpDuration = 0f;

        // Choice cards only: the options, in menu order. Value 0 is always present (default state).
        public List<ChoiceOption> choiceOptions = new List<ChoiceOption>();

        // Choice cards only: the value the parameter has by default.
        public int defaultChoice = 0;

        // Choice cards only: bits used to sync the Int parameter. 0 = Auto (the smallest width
        // that fits all values). 2 to 8 = fixed width.
        public int choiceBitWidth = 0;

        // Choice cards only: the sub-menu asset with the option buttons. Created by Apply.
        public VRCExpressionsMenu choiceMenu;
        // The menu this card was imported from (Import Menu makes a copy). Lets the scan know it was imported.
        public VRCExpressionsMenu importedFromMenu;

        // Choice cards only: extra pages ("More" pages) of the card's menu, in order. Page 1 is choiceMenu.
        public List<VRCExpressionsMenu> choiceMenuPages = new List<VRCExpressionsMenu>();

        // Choice cards from Import Menu: names of the old one-layer-per-option FX layers. Apply removes them
        // (only layers made by Toggle Tweak, with the states Off and On) when it makes the card layer.
        public List<string> legacyLayerNames = new List<string>();

        // Window only: the details of this toggle are hidden.
        public bool collapsed = false;
        public string groupId;

        // Generated names. They are stored so that renaming a toggle later never
        // breaks Animator or Expression Parameter content that already exists.
        // They are cleared when the toggle is removed from the avatar.
        public string parameterName;
        public string layerName;

        // Generated clips. Asset-to-asset references are safe to store.
        public AnimationClip onClip;
        public AnimationClip offClip;

        // Curves written into the clips by the last apply.
        public List<AppliedBinding> appliedBindings = new List<AppliedBinding>();

        // True after this toggle was successfully applied to the avatar.
        public bool applied;

        // True when an applied card was only moved (menu, order) after its last Apply. Apply then changes the menu
        // assets only (no FX layer, no clips). Cleared by Apply; ignored while `applied` is false.
        public bool menuMoved;

        // Combined DBT: true when this toggle is a child of the shared "TT DBT" FX layer (one Direct Blend Tree)
        // and has no FX layer of its own (layerName stays empty). Its Animator parameter is a Float;
        // the Expression parameter stays a Bool.
        public bool inDbt;

        // Import Menu with actions: the creator's FX driver this card was read from, "dbt|<layer>|<parameter>" or
        // "layer|<layer>|<parameter>". The first Apply removes that driver from a TT_ copy of the FX (never from an original)
        // and clears this field. Empty for everything else.
        public string importedDriver = "";

        // Choice cards only: true = the options open in their own sub-menu (the default, also for old data).
        // false = the option buttons go directly into the menu of the card's group.
        public bool createSubMenu = true;

        // Choice cards only: true = value 0 (the Default option) also gets a menu button, with the Default option's name and
        // icon. Import sets it when the creator's menu had a value-0 button. Old data: false = no button, as before.
        public bool choiceZeroButton;

        // Choice cards only: true = value 0 writes nothing (its clip has no curves), so with Write Defaults OFF the last
        // option's look stays. Import sets it when the creator's value-0 state is empty and Write Defaults is OFF (a creator avatar
        // 'Face Particle'). Old data: false = value 0 writes every row's value, as before.
        public bool choiceZeroKeeps;

        // Written by Apply: a text of everything that decides the clip content (see ToggleClipSignature).
        // Empty = unknown (the toggle was applied before this field existed). It is never read as 'out of date'.
        public string appliedSignature = "";

        // Radial cards only: middle steps between Off (0) and On (1), from an imported 1D tree with more than two clips.
        // Rows still set the Off and On values; a middle step's clip is edited in the Animation window. Empty = two ends.
        public List<RadialStep> radialSteps = new List<RadialStep>();

        // Blink setup (Settings, later Loop on/off): a card that replaced a creator's looping FX layer. Its layer is Off -> Idle
        // -> On. loopSourceLayer = the creator layer it replaced ("" = a new layer); loopSourceParameter = that layer's Bool, for
        // Remove. Old data: false / "".
        public bool loopSetup;
        public string loopSourceLayer = "";
        public string loopSourceParameter = "";
        // Blink setup: hand gestures that pause the blink while held, one mask per hand. Bit n = the VRChat gesture value n
        // (1 Fist, 2 Open, 3 Point, 4 Victory, 5 Rock, 6 Gun, 7 Thumbs up); bit 0 (Neutral) is never used. Old data: 0 = no pause.
        // The Reactions card uses the same two masks for the gestures that change the eyes: while one is held no headpat or eye poke
        // reaction starts (the gesture's eyes win) and a reaction in progress ends.
        public int pauseGesturesLeft;
        public int pauseGesturesRight;

        // Eyes setup, Reactions card (TT_Contacts): true = the card has no rows and its layer 'TT Reactions' plays the headpat and
        // eye poke reactions of eyeReactions (Idle / Headpat / Poke Both / Poke L / Poke R). Old data: false / empty.
        public bool reactionSetup;
        public List<EyeReaction> eyeReactions = new List<EyeReaction>();

        // Reaction cards: true = the card moves by itself with the value in 'live'. Only this bool decides: Unity fills an
        // empty 'live' on load, so it is never null. parameterName is then the menu switch. Old data: false.
        public bool liveSetup;
        public LiveReaction live = new LiveReaction();

        // True when the parameter already existed on the avatar (not made by Toggle Tweak). Apply does not change it
        // and Remove never deletes it. Old data: false = made by the tool.
        public bool parameterIsExternal;

        // Puppet cards only: 2 (TwoAxis: X, Y) or 4 (FourAxis: Up, Right, Down, Left). Old data: 2 (not read for other kinds).
        public int puppetAxes = 2;

        // Puppet cards only: the Float parameters (2 or 4 names, in control order). parameterName is the first one. Old data: empty.
        public List<string> puppetParameters = new List<string>();

        // FourAxis puppet cards only: the clips of the Direct tree, made by Apply: 4 difference clips (Up, Right, Down, Left value minus
        // Center value) and the zero clip (same curves at 0). Old data: empty. Listed by ClipsOf so Remove and Clean know them.
        public List<AnimationClip> puppetDiffClips = new List<AnimationClip>();

        public void EnsureId()
        {
            if (string.IsNullOrEmpty(id))
                id = Guid.NewGuid().ToString("N");
        }

        // Choice cards only: makes sure the option list exists and has value 0.
        // Returns true if anything changed.
        public bool EnsureChoiceOptions()
        {
            bool changed = false;
            if (choiceOptions == null) { choiceOptions = new List<ChoiceOption>(); changed = true; }
            if (FindChoiceOption(0) == null)
            {
                choiceOptions.Insert(0, new ChoiceOption { value = 0, optionName = "Default" });
                changed = true;
            }
            if (actions != null)
            {
                foreach (ToggleAction action in actions)
                {
                    if (action != null && action.choiceValues == null)
                    {
                        action.choiceValues = new List<int>();
                        changed = true;
                    }
                }
            }
            return changed;
        }

        public ChoiceOption FindChoiceOption(int value)
        {
            if (choiceOptions == null) return null;
            foreach (ChoiceOption option in choiceOptions)
                if (option != null && option.value == value) return option;
            return null;
        }

        // The smallest free value above 0, for a new option.
        public int NextChoiceValue()
        {
            int value = 1;
            while (FindChoiceOption(value) != null) value++;
            return value;
        }

        // The highest value used by an option (0 if there is only the default).
        public int MaxChoiceValue()
        {
            int max = 0;
            if (choiceOptions != null)
                foreach (ChoiceOption option in choiceOptions)
                    if (option != null && option.value > max) max = option.value;
            return max;
        }

        // Converts the old single-target data into one GameObject action.
        // Returns true if anything changed.
        public bool MigrateLegacy()
        {
            if (actions == null) actions = new List<ToggleAction>();
            if (appliedBindings == null) appliedBindings = new List<AppliedBinding>();

            if (string.IsNullOrEmpty(targetPath))
                return false;

            if (actions.Count == 0)
            {
                actions.Add(new ToggleAction
                {
                    actionType = ToggleActionType.GameObject,
                    targetPath = targetPath
                });

                // The clips of an applied legacy toggle contain this curve.
                if (applied)
                {
                    appliedBindings.Add(new AppliedBinding
                    {
                        path = targetPath,
                        typeName = "GameObject",
                        propertyName = "m_IsActive"
                    });
                }
            }

            targetPath = "";
            return true;
        }
    }

    [Serializable]
    public class ToggleGroup
    {
        [SerializeField] private string id;

        // The Expressions Menu asset that is created for this group. Toggles in the group
        // are placed in this sub-menu. The group name is the name of the sub-menu control.
        public VRCExpressionsMenu subMenu;
        // The menu this group was imported from (Import Menu makes a copy). Lets the scan know it was imported.
        public VRCExpressionsMenu importedFromMenu;

        public string groupName = "New Menu";

        // Window only: the content of this group is hidden.
        public bool collapsed = false;

        // Icon of the sub-menu control (optional).
        public Texture2D icon;

        // ID of the parent group. Empty = the sub-menu control of this group is in the root menu.
        public string parentGroupId = "";

        // Extra pages ("More" pages) of this group's sub-menu, in order. Page 1 is subMenu.
        public List<VRCExpressionsMenu> overflowPages = new List<VRCExpressionsMenu>();

        public string Id => id;

        public void EnsureId()
        {
            if (string.IsNullOrEmpty(id))
                id = Guid.NewGuid().ToString("N");
        }
    }
}
