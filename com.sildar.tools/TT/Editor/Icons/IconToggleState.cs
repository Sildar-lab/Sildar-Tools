using System;
using System.Collections.Generic;
using UnityEngine;

namespace Sildar.ToggleTweak.Editor
{
    // Icon Maker toggle state: puts a toggle's actions at a value (0 = Off, 1 = On; a slider anywhere between) on the
    // studio COPY only, for a Setting or Range shot. GameObject, BlendShape, MaterialProperty (float or colour, also
    // Poiyomi dissolve and the UV Tile Discard _UDIMDiscard* tiles), MaterialSwap, Transform and Component rows.
    // Material values go in a MaterialPropertyBlock, so the creator's material assets are never touched. A locked
    // material whose property is not marked Animated can not show the effect: it is skipped and listed in Warnings.
    // Revert() puts the copy back; the studio calls it after every shot.
    internal sealed class IconToggleState
    {
        readonly ToggleConfiguration toggle;
        readonly ChoiceOption option;
        readonly List<Action> undo = new List<Action>();
        readonly List<string> warnings = new List<string>();

        // 0 = Off, 1 = On. A Choice option ignores it (the option decides).
        public float Value { get; private set; } = 1f;
        public IList<string> Warnings => warnings;

        public IconToggleState(ToggleConfiguration toggle, ChoiceOption option = null)
        {
            this.toggle = toggle;
            this.option = option;
        }

        // Names the effects of this toggle that a Part shot can not show (it never runs the toggle): "UV Tile Discard",
        // "dissolve" or both; null when it has none. A MaterialProperty row named _UDIMDiscard* or *Dissolve*.
        public static string EffectsPartCanNotShow(ToggleConfiguration toggle)
        {
            if (toggle == null || toggle.actions == null) return null;
            bool udim = false, dissolve = false;
            foreach (ToggleAction a in toggle.actions)
            {
                if (a == null || a.actionType != ToggleActionType.MaterialProperty || string.IsNullOrEmpty(a.materialProperty)) continue;
                if (a.materialProperty.StartsWith("_UDIMDiscard", StringComparison.OrdinalIgnoreCase)) udim = true;
                else if (a.materialProperty.IndexOf("Dissolve", StringComparison.OrdinalIgnoreCase) >= 0) dissolve = true;
            }
            if (udim && dissolve) return "UV Tile Discard and dissolve";
            return udim ? "UV Tile Discard" : dissolve ? "dissolve" : null;
        }

        public IconToggleState At(float value)
        {
            Value = Mathf.Clamp01(value);
            return this;
        }

        // What one row shows at this state.
        struct Val
        {
            public bool on;
            public float number;
            public Color color;
            public Vector3 vector;
            public Material material;
            public bool active;
        }

        Val Resolve(ToggleAction a)
        {
            var v = new Val();
            if (option != null)
            {
                OptionValue ov = null;
                if (a.HasOptionValues)
                    foreach (OptionValue o in a.optionValues)
                        if (o != null && o.value == option.value) { ov = o; break; }
                if (a.HasOptionValues)
                {
                    // A per-option row: no entry for this option = the row's Off values.
                    v.on = ov != null && ov.number > 0.5f;
                    v.active = v.on;
                    v.number = ov != null ? ov.number : a.offValue;
                    v.color = ov != null ? ov.color : a.offColor;
                    v.vector = ov != null ? ov.vector : a.offVector;
                    v.material = ov != null && ov.material != null ? ov.material : a.offMaterial;
                }
                else
                {
                    v.on = a.IsOnForChoice(option.value);
                    Fill(ref v, a, v.on ? 1f : 0f);
                }
                return v;
            }
            Fill(ref v, a, Value);
            return v;
        }

        static void Fill(ref Val v, ToggleAction a, float t)
        {
            v.on = t >= 0.5f;
            v.active = v.on == a.activeWhenOn;
            v.number = Mathf.Lerp(a.offValue, a.onValue, t);
            v.color = Color.Lerp(a.offColor, a.onColor, t);
            v.vector = Vector3.Lerp(a.offVector, a.onVector, t);
            v.material = v.on ? a.onMaterial : a.offMaterial;
        }

        // Applies every row to the copy under `root` (the avatar root of the studio copy).
        public void Apply(Transform root)
        {
            warnings.Clear();
            if (toggle == null || toggle.actions == null || root == null) return;
            foreach (ToggleAction a in toggle.actions)
            {
                if (a == null || string.IsNullOrEmpty(a.targetPath)) continue;
                Transform tr = root.Find(a.targetPath);
                if (tr == null) continue;
                Val v = Resolve(a);
                switch (a.actionType)
                {
                    case ToggleActionType.GameObject: SetActive(tr.gameObject, v.active); break;
                    case ToggleActionType.BlendShape: SetBlendShape(tr, a, v.number); break;
                    case ToggleActionType.MaterialProperty: SetMaterialProperty(tr, a, v); break;
                    case ToggleActionType.MaterialSwap: SetMaterial(tr, a, v.material); break;
                    case ToggleActionType.Transform: SetTransform(tr, a, v.vector); break;
                    case ToggleActionType.Component: SetComponent(tr, a, v.active); break;
                }
            }
        }

        // Puts the copy back as it was before Apply.
        public void Revert()
        {
            for (int i = undo.Count - 1; i >= 0; i--)
            {
                try { undo[i](); }
                catch (Exception) { /* the object may be gone with the studio */ }
            }
            undo.Clear();
        }

        void SetActive(GameObject go, bool active)
        {
            bool old = go.activeSelf;
            go.SetActive(active);
            undo.Add(() => { if (go != null) go.SetActive(old); });
        }

        void SetBlendShape(Transform tr, ToggleAction a, float weight)
        {
            var smr = tr.GetComponent<SkinnedMeshRenderer>();
            if (smr == null || smr.sharedMesh == null) return;
            int index = smr.sharedMesh.GetBlendShapeIndex(a.blendShapeName);
            if (index < 0) return;
            float old = smr.GetBlendShapeWeight(index);
            smr.SetBlendShapeWeight(index, weight);
            undo.Add(() => { if (smr != null) smr.SetBlendShapeWeight(index, old); });
        }

        void SetMaterial(Transform tr, ToggleAction a, Material material)
        {
            var r = tr.GetComponent<Renderer>();
            if (r == null || material == null) return;
            Material[] old = r.sharedMaterials;
            if (a.materialSlot < 0 || a.materialSlot >= old.Length) return;
            var changed = (Material[])old.Clone();
            changed[a.materialSlot] = material;
            r.sharedMaterials = changed;
            undo.Add(() => { if (r != null) r.sharedMaterials = old; });
        }

        void SetTransform(Transform tr, ToggleAction a, Vector3 vector)
        {
            Vector3 pos = tr.localPosition, scale = tr.localScale;
            Quaternion rot = tr.localRotation;
            string p = a.transformProperty ?? "";
            if (p == "m_LocalPosition") tr.localPosition = vector;
            else if (p == "localEulerAnglesRaw") tr.localEulerAngles = vector;
            else if (p == "m_LocalScale") tr.localScale = vector;
            else return; // an unknown property: leave the copy as it is
            undo.Add(() =>
            {
                if (tr == null) return;
                tr.localPosition = pos;
                tr.localRotation = rot;
                tr.localScale = scale;
            });
        }

        void SetComponent(Transform tr, ToggleAction a, bool on)
        {
            foreach (Component c in tr.GetComponents<Component>())
            {
                if (c == null || c.GetType().FullName != a.componentType) continue;
                var ps = c as ParticleSystem;
                if (ps != null)
                {
                    bool oldEmission = ps.emission.enabled;
                    var em = ps.emission;
                    em.enabled = on;
                    undo.Add(() => { if (ps != null) { var e = ps.emission; e.enabled = oldEmission; } });
                    return;
                }
                var b = c as Behaviour;
                if (b != null)
                {
                    bool old = b.enabled;
                    b.enabled = on;
                    undo.Add(() => { if (b != null) b.enabled = old; });
                    return;
                }
                var r = c as Renderer;
                if (r != null)
                {
                    bool old = r.enabled;
                    r.enabled = on;
                    undo.Add(() => { if (r != null) r.enabled = old; });
                    return;
                }
                var col = c as Collider;
                if (col != null)
                {
                    bool old = col.enabled;
                    col.enabled = on;
                    undo.Add(() => { if (col != null) col.enabled = old; });
                }
                return;
            }
        }

        // A material value of one row, per material slot, in a property block (the asset is never written).
        void SetMaterialProperty(Transform tr, ToggleAction a, Val v)
        {
            var r = tr.GetComponent<Renderer>();
            if (r == null || string.IsNullOrEmpty(a.materialProperty)) return;
            Material[] mats = r.sharedMaterials;
            for (int slot = 0; slot < mats.Length; slot++)
            {
                Material m = mats[slot];
                if (m == null) continue;
                string name = a.materialProperty;
                IShaderAdapter adapter = ShaderAdapters.For(m);
                if (adapter != null && adapter.IsLocked(m))
                {
                    string mark = adapter.NeedsAnimatedMark ? adapter.GetAnimatedMark(m, name) : "Animated";
                    if (mark == "Renamed")
                        name = adapter.GetRenamedName(m, name) ?? name;
                    else if (mark != "Animated")
                    {
                        string text = "'" + m.name + "' is locked and '" + a.materialProperty + "' is not marked Animated: the shot shows it without the effect.";
                        if (!warnings.Contains(text)) warnings.Add(text);
                        continue;
                    }
                }
                else if (!m.HasProperty(name))
                    continue;
                var block = new MaterialPropertyBlock();
                r.GetPropertyBlock(block, slot);
                if (a.isColor) block.SetColor(name, v.color);
                else block.SetFloat(name, v.number);
                r.SetPropertyBlock(block, slot);
                int s = slot;
                undo.Add(() => { if (r != null) r.SetPropertyBlock(null, s); });
            }
        }
    }
}
