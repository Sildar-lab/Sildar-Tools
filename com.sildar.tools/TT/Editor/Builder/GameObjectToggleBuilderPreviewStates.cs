using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Sildar.ToggleTweak.Editor
{
    // Scene preview of a Choice option and of a Preset. Same technique as the Bool preview: one temporary clip IN MEMORY
    // (never an asset) that AnimationMode samples. The clip is built from a list of (action, state) items, so several
    // toggles can be combined in ONE clip. A later item wins when two items write the same property.
    internal static partial class GameObjectToggleBuilder
    {
        // One action in the state the preview shows. radial >= 0: a Radial value (0 to 1) between the Off and On values.
        internal sealed class PreviewItem
        {
            public ToggleAction action;
            public bool on;
            public float radial = -1f;
            // A puppet item: the curves of the pad position (Center plus the weighted direction parts). Null for other items.
            public List<KeyValuePair<string, float>> curves;
        }

        // The rows of a card the running preview really uses (for the highlight of their rows in the card), each with the item
        // the preview writes for it (for a per-option Choice row: the copy that holds the option's value), so the card can say
        // what the row does in the preview (PreviewShowsOff, PreviewTagText). mode is the kind of the running preview: Radial
        // at slider value radialValue, Bool (the Default state), or a Choice option. Same rules as the
        // preview itself (a skipped or blocked action is not in the set).
        internal static Dictionary<ToggleAction, PreviewItem> PreviewedRows(ToggleConfiguration toggle, GameObject avatar,
            TogglePreview.PreviewMode mode, float radialValue, int choiceValue)
        {
            var items = new List<PreviewItem>();
            var set = new Dictionary<ToggleAction, PreviewItem>();
            switch (mode)
            {
                case TogglePreview.PreviewMode.Radial:
                    AddRadialItems(toggle, radialValue, avatar, items, null);
                    break;
                case TogglePreview.PreviewMode.Bool:
                    AddStateItems(toggle, TogglePreview.BoolShowsOn(toggle), avatar, items, null);
                    break;
                case TogglePreview.PreviewMode.Choice:
                    // Same grouping as CollectChoiceItems, but the set holds the rows of the card itself: for a per-option row
                    // the preview works on a copy (ForOption), so the copy is mapped back to its row.
                    foreach (System.Linq.IGrouping<string, ToggleAction> same in toggle.actions.Where(x => x != null).GroupBy(BindingKey))
                    {
                        List<ToggleAction> rows = same.ToList();
                        ToggleAction source = ChoiceSource(rows, choiceValue, out bool isOn);
                        if (!ClassifyPreviewAction(source, avatar, isOn, out string blocking, out string skip))
                            continue;
                        set[rows.FirstOrDefault(r => r.HasOptionValues) ?? source] = new PreviewItem { action = source, on = isOn };
                    }
                    break;
                case TogglePreview.PreviewMode.Puppet:
                    AddPuppetRows(toggle, avatar, TogglePreview.PuppetPad, set);
                    break;
            }
            foreach (PreviewItem item in items)
                if (item.action != null)
                    set[item.action] = item;
            return set;
        }

        // True when the row ends Off in the preview: a GameObject or Component row that hides or turns off its target (the
        // result, so a row that hides its object while the toggle shows On is Off), a Blend Shape or Material row at value 0,
        // any other row on its Off value. A Radial
        // item is never Off (it sits between the two values).
        internal static bool PreviewShowsOff(PreviewItem item)
        {
            if (item == null || item.action == null || item.radial >= 0f)
                return false;
            ToggleAction action = item.action;
            if (action.actionType == ToggleActionType.GameObject || action.actionType == ToggleActionType.Component)
                return action.GetValue(item.on) < 0.5f;
            // A Blend Shape or Material value of 0 is Off too (a per-option Choice row is always read as On, with the
            // option's value as its On value, so 0 there must still show grey).
            if (!action.IsColorAction && (action.actionType == ToggleActionType.BlendShape || action.actionType == ToggleActionType.MaterialProperty) &&
                Mathf.Approximately(item.curves != null && item.curves.Count > 0 ? item.curves[0].Value : action.GetValue(item.on), 0f))
                return true;
            return !item.on;
        }

        // The short text of the preview tag of a row: ON / OFF (GameObject, Component), the value (Blend Shape, Material
        // property; Radial: the value at the slider), #RRGGBB (color property, see PreviewTagColor), the material name
        // (Material swap), x, y, z (Transform).
        internal static string PreviewTagText(PreviewItem item)
        {
            if (item == null || item.action == null)
                return "";
            ToggleAction action = item.action;
            var invariant = System.Globalization.CultureInfo.InvariantCulture;
            switch (action.actionType)
            {
                case ToggleActionType.GameObject:
                case ToggleActionType.Component:
                    return PreviewShowsOff(item) ? "OFF" : "ON";
                case ToggleActionType.MaterialSwap:
                    Material material = action.GetMaterial(item.on);
                    return material != null ? material.name : "None";
                case ToggleActionType.Transform:
                    Vector3 v = action.GetVector(item.on);
                    return v.x.ToString("0.##", invariant) + ", " + v.y.ToString("0.##", invariant) + ", " + v.z.ToString("0.##", invariant);
            }
            Color? color = PreviewTagColor(item);
            if (color.HasValue)
                return "#" + ColorUtility.ToHtmlStringRGB(color.Value);
            float value = item.curves != null && item.curves.Count > 0 ? item.curves[0].Value
                : item.radial >= 0f ? Mathf.Lerp(action.offValue, action.onValue, item.radial) : action.GetValue(item.on);
            return value.ToString("0.##", invariant);
        }

        // The color a color Material row shows in the preview (Radial: between Off and On), else null.
        internal static Color? PreviewTagColor(PreviewItem item)
        {
            if (item == null || item.action == null || !item.action.IsColorAction)
                return null;
            ToggleAction action = item.action;
            if (item.curves != null && item.curves.Count >= 3)
                return new Color(item.curves[0].Value, item.curves[1].Value, item.curves[2].Value, item.curves.Count > 3 ? item.curves[3].Value : 1f);
            return item.radial >= 0f ? Color.Lerp(action.offColor, action.onColor, item.radial) : action.GetColor(item.on);
        }

        // ------------------------------------------------------------ collecting items

        // All actions of a toggle in one state (Bool: On or Off). Returns a blocking reason or null.
        private static string AddStateItems(ToggleConfiguration toggle, bool on, GameObject avatar, List<PreviewItem> items, List<string> skipped)
        {
            foreach (ToggleAction action in toggle.actions)
            {
                if (action == null)
                    continue;
                if (ClassifyPreviewAction(action, avatar, on, out string blocking, out string skip))
                    items.Add(new PreviewItem { action = action, on = on });
                else if (blocking != null)
                    return blocking;
                else if (skip != null && skipped != null)
                    skipped.Add(skip);
            }
            return null;
        }

        // A Radial toggle at slider value s. Only Blend Shape and Material property actions are used (as in Radial).
        private static string AddRadialItems(ToggleConfiguration toggle, float s, GameObject avatar, List<PreviewItem> items, List<string> skipped)
        {
            foreach (ToggleAction action in toggle.actions)
            {
                if (action == null)
                    continue;
                if (action.actionType != ToggleActionType.BlendShape && action.actionType != ToggleActionType.MaterialProperty)
                {
                    if (skipped != null)
                        skipped.Add("Radial toggle '" + toggle.toggleName + "' ignores " + action.actionType + " actions");
                    continue;
                }
                if (ClassifyPreviewAction(action, avatar, true, out string blocking, out string skip))
                    items.Add(new PreviewItem { action = action, on = true, radial = Mathf.Clamp01(s) });
                else if (blocking != null)
                    return blocking;
                else if (skip != null && skipped != null)
                    skipped.Add(skip);
            }
            return null;
        }

        // One option of a Choice toggle: the same rule as the option clip <Name>_V<value> (EnsureCardClip).
        // Rows are grouped by binding; the first row that is On for the value gives the On state, else the Off state.
        private static string CollectChoiceItems(ToggleConfiguration toggle, int value, GameObject avatar, List<PreviewItem> items, List<string> skipped)
        {
            foreach (IGrouping<string, ToggleAction> same in toggle.actions.Where(a => a != null).GroupBy(BindingKey))
            {
                List<ToggleAction> rows = same.ToList();
                ToggleAction source = ChoiceSource(rows, value, out bool isOn);
                if (ClassifyPreviewAction(source, avatar, isOn, out string blocking, out string skip))
                    items.Add(new PreviewItem { action = source, on = isOn });
                else if (blocking != null)
                    return blocking;
                else if (skip != null && skipped != null)
                    skipped.Add(skip);
            }
            return null;
        }

        // Null when the option can be previewed, otherwise the reason.
        public static string AnalyzeChoicePreview(ToggleConfiguration toggle, GameObject avatar, int value, List<string> skipped)
        {
            var items = new List<PreviewItem>();
            string reason = CollectChoiceItems(toggle, value, avatar, items, skipped);
            if (reason != null)
                return reason;
            return items.Count == 0 ? "No action of this toggle can be previewed." : null;
        }

        public static AnimationClip BuildChoicePreviewClip(ToggleConfiguration toggle, GameObject avatar, int value)
        {
            var items = new List<PreviewItem>();
            if (CollectChoiceItems(toggle, value, avatar, items, null) != null)
                return null;
            return BuildItemsClip(items, avatar);
        }

        // ------------------------------------------------------------ puppet pad

        // The weight of each position (index = option value 0..4: Center, Up, Right, Down, Left) at a pad place (x right, y up,
        // both -1..1; a FourAxis card uses 0..1 on the same sides). Center keeps its weight 1; the others are the part of the
        // difference clip, as the FX tree adds them (exact at the 5 positions and on the axes).
        public static float[] PuppetPadWeights(Vector2 pad)
        {
            float x = Mathf.Clamp(pad.x, -1f, 1f);
            float y = Mathf.Clamp(pad.y, -1f, 1f);
            return new[] { 1f, Mathf.Max(y, 0f), Mathf.Max(x, 0f), Mathf.Max(-y, 0f), Mathf.Max(-x, 0f) };
        }

        // The rows of a puppet card at a pad place: per binding the Center value plus the weighted (position minus Center)
        // differences. Only blend shape, Material property and Transform rows; others are skipped (like Radial).
        private static string CollectPuppetItems(ToggleConfiguration toggle, Vector2 pad, GameObject avatar, List<PreviewItem> items, List<string> skipped)
        {
            float[] weights = PuppetPadWeights(pad);
            foreach (IGrouping<string, ToggleAction> same in toggle.actions.Where(a => a != null).GroupBy(BindingKey))
            {
                List<ToggleAction> rows = same.ToList();
                ToggleAction center = ChoiceSource(rows, 0, out bool centerOn);
                if (center.actionType == ToggleActionType.GameObject || center.actionType == ToggleActionType.Component ||
                    center.actionType == ToggleActionType.MaterialSwap)
                {
                    if (skipped != null)
                        skipped.Add("A puppet card ignores " + center.actionType + " actions");
                    continue;
                }
                if (!ClassifyPreviewAction(center, avatar, centerOn, out string blocking, out string skip))
                {
                    if (blocking != null)
                        return blocking;
                    if (skip != null && skipped != null)
                        skipped.Add(skip);
                    continue;
                }
                List<KeyValuePair<string, float>> baseCurves = ActionCurves(center, centerOn);
                var result = new List<KeyValuePair<string, float>>();
                for (int c = 0; c < baseCurves.Count; c++)
                {
                    float value = baseCurves[c].Value;
                    for (int position = 1; position < 5; position++)
                    {
                        if (weights[position] <= 0f)
                            continue;
                        ToggleAction source = ChoiceSource(rows, position, out bool on);
                        List<KeyValuePair<string, float>> other = ActionCurves(source, on);
                        if (c < other.Count)
                            value += weights[position] * (other[c].Value - baseCurves[c].Value);
                    }
                    result.Add(new KeyValuePair<string, float>(baseCurves[c].Key, value));
                }
                items.Add(new PreviewItem { action = center, on = centerOn, curves = result });
            }
            return null;
        }

        // Null when a puppet card can be previewed, otherwise the reason.
        public static string AnalyzePuppetPreview(ToggleConfiguration toggle, GameObject avatar, List<string> skipped)
        {
            var items = new List<PreviewItem>();
            string reason = CollectPuppetItems(toggle, Vector2.zero, avatar, items, skipped);
            if (reason != null)
                return reason;
            return items.Count == 0 ? "No row of this puppet can be previewed." : null;
        }

        public static AnimationClip BuildPuppetPreviewClip(ToggleConfiguration toggle, GameObject avatar, Vector2 pad)
        {
            var items = new List<PreviewItem>();
            if (CollectPuppetItems(toggle, pad, avatar, items, null) != null)
                return null;
            return BuildItemsClip(items, avatar);
        }

        // The items of the running puppet preview (for the green highlight of the rows and their value tags).
        private static void AddPuppetRows(ToggleConfiguration toggle, GameObject avatar, Vector2 pad, Dictionary<ToggleAction, PreviewItem> set)
        {
            var items = new List<PreviewItem>();
            if (CollectPuppetItems(toggle, pad, avatar, items, null) != null)
                return;
            foreach (PreviewItem item in items)
            {
                ToggleAction row = toggle.actions.FirstOrDefault(r => r != null && r.HasOptionValues && BindingKey(r) == BindingKey(item.action)) ?? item.action;
                set[row] = item;
            }
        }

        // The items of a preset. 'Turn off Menu(s)' items come first (the same set as Apply: GetTurnOffTargets, only
        // toggles that are on the avatar, shown in the Off state), then the rows in order. A later item wins.
        // Returns a blocking reason or null.
        public static string CollectPresetItems(ToggleTweakProjectData project, PresetConfiguration preset, GameObject avatar,
            List<PreviewItem> items, List<string> notes)
        {
            if (project == null || preset == null)
                return "No Toggle Tweak data.";

            bool hasRows = preset.rows != null && preset.rows.Any(r => r != null);
            List<ToggleConfiguration> turnOff = GetTurnOffTargets(project, preset, true);
            if (!hasRows && turnOff.Count == 0)
                return "This preset has no rows.";

            foreach (ToggleConfiguration target in turnOff)
            {
                var part = new List<PreviewItem>();
                string problem = AddStateItems(target, false, avatar, part, notes);
                if (problem != null)
                {
                    notes.Add("'" + target.toggleName + "' is not turned off in the preview (" + problem + ")");
                    continue;
                }
                items.AddRange(part);
            }

            foreach (PresetRow row in preset.rows ?? new List<PresetRow>())
            {
                if (row == null)
                    continue;
                if (string.IsNullOrEmpty(row.targetToggleId))
                    return "A row has no toggle. Pick one or remove the row.";
                ToggleConfiguration target = FindPresetTarget(project, row);
                if (target == null)
                    return "A row uses a toggle that no longer exists. Pick another or remove the row.";

                if (target.kind == ToggleKind.Puppet)
                {
                    notes.Add("'" + target.toggleName + "' is a puppet and is not part of a preset");
                    continue;
                }

                string problem;
                if (target.kind == ToggleKind.Slider)
                    problem = AddRadialItems(target, row.floatValue, avatar, items, notes);
                else if (target.kind == ToggleKind.Choice)
                {
                    if (target.FindChoiceOption(row.choiceValue) == null)
                        return "The option " + row.choiceValue + " of '" + target.toggleName + "' does not exist.";
                    problem = CollectChoiceItems(target, row.choiceValue, avatar, items, notes);
                }
                else
                    problem = AddStateItems(target, row.boolValue, avatar, items, notes);

                if (problem != null)
                    return "'" + target.toggleName + "': " + problem;
            }

            return items.Count == 0 ? "No row of this preset can be previewed." : null;
        }

        public static AnimationClip BuildPresetPreviewClip(ToggleTweakProjectData project, PresetConfiguration preset, GameObject avatar)
        {
            var items = new List<PreviewItem>();
            if (CollectPresetItems(project, preset, avatar, items, new List<string>()) != null)
                return null;
            return BuildItemsClip(items, avatar);
        }

        // ------------------------------------------------------------ the clip

        // The curves of one item. A Radial item gives the value between Off and On.
        private static List<KeyValuePair<string, float>> ItemCurves(PreviewItem item)
        {
            ToggleAction action = item.action;
            if (item.curves != null)
                return item.curves;
            if (item.radial < 0f)
                return ActionCurves(action, item.on);

            var curves = new List<KeyValuePair<string, float>>();
            float s = item.radial;
            if (!action.IsColorAction)
            {
                curves.Add(new KeyValuePair<string, float>(action.BindingProperty, Mathf.Lerp(action.offValue, action.onValue, s)));
                return curves;
            }
            Color color = Color.Lerp(action.offColor, action.onColor, s);
            for (int i = 0; i < ColorChannels.Length; i++)
                curves.Add(new KeyValuePair<string, float>(action.BindingProperty + ColorChannels[i], color[i]));
            return curves;
        }

        // Builds ONE clip (not an asset: hidden and not saved) from the items; every preview clip comes from here (BuildPreviewClip too).
        // Items are written in order, so the later item wins for the same property. Null if the clip would be empty.
        public static AnimationClip BuildItemsClip(List<PreviewItem> items, GameObject avatar)
        {
            var clip = new AnimationClip { name = "TT_Preview", hideFlags = HideFlags.HideAndDontSave };
            var written = new HashSet<string>();
            var vectorActions = new List<ToggleAction>();
            int count = 0;

            foreach (PreviewItem item in items)
            {
                ToggleAction action = item.action;
                if (action == null)
                    continue;

                if (action.actionType == ToggleActionType.MaterialSwap)
                {
                    Renderer swapRenderer = GetMaterialRenderer(avatar, action.targetPath);
                    Material material = action.GetMaterial(item.on);
                    ObjectReferenceKeyframe[] keys = ConstantKeys(material);
                    AnimationUtility.SetObjectReferenceCurve(clip,
                        ToReferenceBinding(action.targetPath, GetRendererTypeName(swapRenderer) ?? action.BindingTypeName, action.BindingProperty), keys);
                    count++;
                    continue;
                }

                string typeName = action.BindingTypeName;
                if (action.actionType == ToggleActionType.MaterialProperty)
                    typeName = GetRendererTypeName(GetMaterialRenderer(avatar, action.targetPath)) ?? typeName;

                foreach (KeyValuePair<string, float> curve in ItemCurves(item))
                    AnimationUtility.SetEditorCurve(clip, ToEditorBinding(action.targetPath, typeName, curve.Key),
                        ConstantCurve(curve.Value));

                if (action.actionType == ToggleActionType.MaterialProperty && !action.IsColorAction)
                {
                    string baseName = MaterialPropertyName.Base(action.materialProperty, out int part);
                    if (part >= 0)
                    {
                        written.Add(action.targetPath + "|" + typeName + "|" + baseName + "|" + part);
                        vectorActions.Add(action);
                    }
                }
                count++;
            }

            // A Vector part alone would set the other parts to 0: the other parts get the material's own values
            // (only the parts that no item wrote).
            foreach (ToggleAction action in vectorActions)
            {
                Renderer renderer = GetMaterialRenderer(avatar, action.targetPath);
                string typeName = GetRendererTypeName(renderer) ?? action.BindingTypeName;
                string baseName = MaterialPropertyName.Base(action.materialProperty, out int part);
                Material source = renderer != null ? renderer.sharedMaterials.FirstOrDefault(m => m != null && m.HasProperty(baseName)) : null;
                if (source == null)
                    continue;
                Vector4 value = source.GetVector(baseName);
                for (int p = 0; p < 4; p++)
                {
                    if (p == part || !written.Add(action.targetPath + "|" + typeName + "|" + baseName + "|" + p))
                        continue;
                    AnimationUtility.SetEditorCurve(clip,
                        ToEditorBinding(action.targetPath, typeName, "material." + baseName + MaterialPropertyName.Part(p)),
                        ConstantCurve(value[p]));
                }
            }

            if (count == 0)
            {
                UnityEngine.Object.DestroyImmediate(clip);
                return null;
            }
            return clip;
        }
    }
}
