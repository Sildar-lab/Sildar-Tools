using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // The material list of the Materials window (UI Toolkit): All / None, Search and one check box
    // per material with its NAME only (no shader or renderer details; the tooltip is the asset path).
    // The data (entries, search text, ticked rows) is the shared MaterialListModel.
    internal class MaterialsNameList : VisualElement
    {
        private const float MaxListHeight = 180f;

        private readonly MaterialListModel model;
        private readonly ScrollView scroll;

        // Runs after the ticked rows changed by a click in this list.
        public Action changed;

        public MaterialsNameList(MaterialListModel model)
        {
            this.model = model;

            var bar = new VisualElement();
            ToggleTweakUi.Row(bar);
            bar.style.marginTop = 2;
            bar.style.marginBottom = 3;
            bar.Add(ToggleTweakUi.MakeSmallButton("All", "Check the materials that match the search.", () =>
            {
                model.SelectVisible();
                Fill();
                Notify();
            }, 0f));
            bar.Add(ToggleTweakUi.MakeSmallButton("None", "Uncheck all materials.", ClearAll, 4f));

            var search = new TextField("Search");
            search.SetValueWithoutNotify(model.search ?? "");
            search.labelElement.style.minWidth = 46f;
            search.labelElement.style.width = 46f;
            ToggleTweakUi.Flex(search, 1f, 1f);
            search.RegisterValueChangedCallback(evt =>
            {
                model.search = evt.newValue ?? "";
                Fill();
            });
            bar.Add(search);
            Add(bar);

            scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.style.maxHeight = MaxListHeight;
            scroll.style.flexShrink = 0f;
            Add(scroll);
            Fill();
        }

        // Draws the rows again (after the ticked rows were changed from outside).
        public void Rebuild()
        {
            Fill();
        }

        private void ClearAll()
        {
            model.ClearSelection();
            Fill();
            Notify();
        }

        private void Notify()
        {
            if (changed != null)
                changed();
        }

        private void Fill()
        {
            scroll.Clear();
            var rows = model.Visible();
            foreach (MaterialListModel.Entry entry in rows)
                scroll.Add(MakeRow(entry));
            if (rows.Count == 0)
            {
                var none = new Label(model.EmptyText());
                none.style.color = ToggleTweakStyle.Grey;
                none.style.paddingLeft = 6f;
                scroll.Add(none);
            }
        }

        private VisualElement MakeRow(MaterialListModel.Entry entry)
        {
            bool on = model.IsOn(entry.material);

            var row = new VisualElement();
            ToggleTweakUi.Row(row);
            row.style.minHeight = 20f;
            row.style.paddingLeft = 4f;
            row.style.paddingRight = 4f;
            row.style.overflow = Overflow.Hidden;
            row.tooltip = AssetDatabase.GetAssetPath(entry.material);

            // Pick list (STYLE.md): the box first, then the name as its own label (a click on the name ticks too).
            Toggle box = ToggleTweakUi.MakePickBox(on);
            var name = new Label(entry.material.name);
            name.style.unityFontStyleAndWeight = on ? FontStyle.Bold : FontStyle.Normal;
            name.style.unityTextAlign = TextAnchor.MiddleLeft;
            ToggleTweakUi.Flex(name, 1, 1);
            name.style.minWidth = 0;
            ToggleTweakUi.Ellipsis(name, true);
            Material material = entry.material;
            box.RegisterValueChangedCallback(evt =>
            {
                model.SetSelected(material, evt.newValue);
                Fill();
                Notify();
            });
            name.RegisterCallback<ClickEvent>(evt => box.value = !box.value);
            row.Add(box);
            row.Add(name);

            row.RegisterCallback<MouseEnterEvent>(evt => row.style.backgroundColor = ToggleTweakStyle.BoxTint);
            row.RegisterCallback<MouseLeaveEvent>(evt => row.style.backgroundColor = ToggleTweakStyle.Transparent);
            return row;
        }
    }
}
