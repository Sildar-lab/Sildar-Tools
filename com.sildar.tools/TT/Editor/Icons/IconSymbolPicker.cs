using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // Icon Maker symbol pick: IconSymbolField shows the picked Lucide icon and its name; a click opens IconSymbolPopup, a
    // grid of every icon (hover = its name, click = pick and close).
    internal class IconSymbolField : BaseField<string>
    {
        const float IconSize = 14f;

        readonly VisualElement iconSlot;
        readonly TextElement nameText;

        // host: the window the field sits in (the popup drops down from the field's place in it).
        public IconSymbolField(string value, EditorWindow host) : this(value, host, new VisualElement()) { }

        IconSymbolField(string value, EditorWindow host, VisualElement input) : base(null, input)
        {
            // The classes of Unity's own dropdown, so the field looks like the ones above and below it.
            AddToClassList(BasePopupField<string, string>.ussClassName);
            input.AddToClassList(BasePopupField<string, string>.inputUssClassName);
            input.style.flexDirection = FlexDirection.Row;
            input.style.alignItems = Align.Center;
            iconSlot = new VisualElement { name = "tt-iconmaker-symbol-icon", pickingMode = PickingMode.Ignore };
            ToggleTweakUi.Size(iconSlot, IconSize, IconSize);
            iconSlot.style.flexShrink = 0;
            iconSlot.style.marginRight = 4;
            input.Add(iconSlot);
            nameText = new TextElement { pickingMode = PickingMode.Ignore };
            nameText.AddToClassList(BasePopupField<string, string>.textUssClassName);
            input.Add(nameText);
            var arrow = new VisualElement { pickingMode = PickingMode.Ignore };
            arrow.AddToClassList(BasePopupField<string, string>.arrowUssClassName);
            input.Add(arrow);
            Action open = () => IconSymbolPopup.Show(host, worldBound, this.value, picked => this.value = picked);
            input.RegisterCallback<ClickEvent>(e => open());
            RegisterCallback<NavigationSubmitEvent>(e => open());
            SetValueWithoutNotify(value);
        }

        public override void SetValueWithoutNotify(string newValue)
        {
            base.SetValueWithoutNotify(newValue);
            // Not nameText.text: that sends a ChangeEvent<string> of its own, which bubbles up as if this field changed.
            ((INotifyValueChanged<string>)nameText).SetValueWithoutNotify(newValue ?? "");
            iconSlot.Clear();
            VisualElement icon = LucideIcons.Make(newValue, IconSize);
            if (icon != null)
                iconSlot.Add(icon);
        }
    }

    // The grid of symbols that IconSymbolField opens.
    internal class IconSymbolPopup : EditorWindow
    {
        const int Columns = 10;
        const float Cell = 36f, IconSize = 22f, Edge = 4f;

        Action<string> onPick;

        // Every Lucide icon in the data, by name.
        internal static List<string> Names()
        {
            var names = new List<string>(LucideIcons.Names);
            names.Sort(StringComparer.Ordinal);
            return names;
        }

        internal static Vector2 SizeFor(int count)
        {
            int rows = Mathf.Max(1, Mathf.CeilToInt(count / (float)Columns));
            return new Vector2(Columns * Cell + Edge * 2f, rows * Cell + Edge * 2f);
        }

        internal static void Show(EditorWindow host, Rect field, string current, Action<string> onPick)
        {
            List<string> names = Names();
            var screen = new Rect(host.position.position + field.position, field.size);
            IconSymbolPopup popup = CreateInstance<IconSymbolPopup>();
            popup.titleContent = new GUIContent("Symbols");
            popup.onPick = onPick;
            popup.ShowAsDropDown(screen, SizeFor(names.Count));
            popup.Build(names, current);
        }

        // After a script reload onPick is gone and a click would do nothing: close one tick later (Show sets it right after CreateInstance).
        void OnEnable()
        {
            EditorApplication.delayCall += () =>
            {
                if (this != null && onPick == null)
                    Close();
            };
        }

        void Build(List<string> names, string current)
        {
            VisualElement root = rootVisualElement;
            ToggleTweakUi.Pad(root, Edge);
            root.Add(MakeGrid(names, current, picked =>
            {
                Action<string> pick = onPick;
                Close();
                pick(picked);
            }));
            // Esc closes the picker, like the other pickers; it needs the focus.
            root.focusable = true;
            root.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode != KeyCode.Escape) return;
                Close();
                e.StopPropagation();
            }, TrickleDown.TrickleDown);
            root.schedule.Execute(() => root.Focus()).ExecuteLater(50);
        }

        // One button per name, with the icon only (the name is its tooltip); the current one is blue.
        internal static VisualElement MakeGrid(List<string> names, string current, Action<string> onPick)
        {
            var grid = new VisualElement();
            grid.style.flexDirection = FlexDirection.Row;
            grid.style.flexWrap = Wrap.Wrap;
            foreach (string name in names)
            {
                bool on = name == current;
                var cell = new Button(() => onPick(name)) { name = "tt-iconmaker-symbol-cell", tooltip = name };
                ToggleTweakUi.Size(cell, Cell - 2f, Cell - 2f);
                ToggleTweakUi.Margin(cell, 1f);
                ToggleTweakUi.Pad(cell, 0f);
                cell.style.flexShrink = 0;
                cell.style.alignItems = Align.Center;
                cell.style.justifyContent = Justify.Center;
                if (on)
                    cell.style.backgroundColor = ToggleTweakStyle.SwitchOn;
                cell.Add(LucideIcons.Make(name, IconSize, () => on ? Color.white : LucideIcons.ThemeColor()));
                grid.Add(cell);
            }
            return grid;
        }
    }
}
