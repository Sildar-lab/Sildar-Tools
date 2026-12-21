using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // The window parts Toggle Tweak and Component Tweak share, so both windows look the same: header, tab bar, tabs,
    // tab area and the closable help box.
    internal static class ToolWindowChrome
    {
        internal const string LogoPath = "Packages/com.sildar.tools/Core/Logo/sildar-logo.png";
        internal const string LogoElementName = "st-logo";
        internal const float LogoSize = 24f;

        // The logo image of the header (null when the file is not there, e.g. a package without the Logo folder).
        internal static Texture2D LoadLogo() => AssetDatabase.LoadAssetAtPath<Texture2D>(LogoPath);

        // The title band: bold tool name, version, "by Sildar" (takes the free width). A darker band behind the title;
        // it wraps instead of cutting the text in a narrow window. The caller adds its own extras (CT: margin, '?').
        // grey: the colour of "by Sildar" (null = Core's Grey; TE passes its own, a little darker on the light theme).
        internal static VisualElement MakeHeader(string toolName, string version, Color? grey = null)
        {
            var header = new VisualElement();
            header.style.flexDirection = FlexDirection.Row;
            header.style.alignItems = Align.Center;
            header.style.flexShrink = 0;
            header.style.flexWrap = Wrap.Wrap;
            header.style.backgroundColor = ToggleTweakStyle.HeaderBg;
            header.style.paddingLeft = 8;
            header.style.paddingRight = 8;
            header.style.paddingTop = 4;
            header.style.paddingBottom = 4;
            ToggleTweakStyle.Round(header, 3);

            // The Sildar logo (24 px) left of the tool name; no logo (and no error) when the file is missing.
            Texture2D logoTexture = LoadLogo();
            if (logoTexture != null)
            {
                var logo = new Image { image = logoTexture, scaleMode = ScaleMode.ScaleToFit, name = LogoElementName };
                logo.style.width = LogoSize;
                logo.style.height = LogoSize;
                logo.style.flexShrink = 0;
                logo.style.marginRight = 6;
                header.Add(logo);
            }

            var title = new Label(toolName);
            title.style.unityFontStyleAndWeight = FontStyle.Bold;
            title.style.fontSize = 18;
            // Light theme: an explicit text color, readable on the light HeaderBg (the dark theme keeps Unity's own).
            if (!EditorGUIUtility.isProSkin)
                title.style.color = ToggleTweakStyle.TabTextSelected;
            header.Add(title);

            var versionLabel = new Label(version);
            if (!EditorGUIUtility.isProSkin)
                versionLabel.style.color = ToggleTweakStyle.TabText;
            versionLabel.style.marginLeft = 6;
            versionLabel.style.marginTop = 4;
            header.Add(versionLabel);

            var author = new Label("by Sildar");
            author.style.marginLeft = 6;
            author.style.marginTop = 4;
            author.style.flexGrow = 1;
            author.style.color = grey ?? ToggleTweakStyle.Grey;
            header.Add(author);
            return header;
        }

        // The help box at the bottom of a window, with a small close button in its corner (closeIcon: an editor icon, or
        // null for the plain "x"). namePrefix: the element-name prefix of the close icon (TE passes "te").
        internal static HelpBox MakeClosableHelpBox(string text, string closeIcon, Action onClose, string namePrefix = "tt")
        {
            var footer = new HelpBox(text, HelpBoxMessageType.Info);
            footer.style.marginTop = 8;
            footer.style.paddingRight = 26;

            var close = new Button(onClose);
            close.text = "x";
            if (closeIcon != null)
                ToggleTweakUi.SetButtonIcon(close, closeIcon, null, 14f, null, namePrefix);
            close.style.position = Position.Absolute;
            close.style.top = 4;
            close.style.right = 4;
            close.style.width = 18;
            close.style.height = 18;
            close.style.paddingLeft = 0;
            close.style.paddingRight = 0;
            close.style.paddingTop = 0;
            close.style.paddingBottom = 0;
            footer.Add(close);
            return footer;
        }

        // The bar the tabs sit in. A narrow window: the tabs shrink, and wrap to a second line if they still do not fit.
        internal static VisualElement MakeTabBar()
        {
            var bar = new VisualElement();
            bar.style.flexDirection = FlexDirection.Row;
            bar.style.flexWrap = Wrap.Wrap;
            bar.style.flexShrink = 0;
            bar.style.marginBottom = 4;
            // No padding: the selected tab covers the whole height of the bar.
            bar.style.paddingLeft = 0;
            bar.style.paddingRight = 0;
            bar.style.paddingTop = 0;
            bar.style.paddingBottom = 0;
            bar.style.backgroundColor = ToggleTweakStyle.TabBarBg;
            ToggleTweakStyle.Round(bar, 3);
            return bar;
        }

        // The area of a tab: it fills the window. "top" is its first row for the tab's own buttons, left-aligned so they sit
        // next to the content they act on. No title: the tab bar already shows the name (like CT, ADR 2026-11-20-ct-main-action-below-list).
        internal static VisualElement MakeTabArea(out VisualElement top)
        {
            var area = new VisualElement();
            area.style.flexGrow = 1;
            area.style.flexShrink = 1;

            top = new VisualElement();
            top.style.flexDirection = FlexDirection.Row;
            top.style.alignItems = Align.Center;
            top.style.flexShrink = 0;
            // A narrow window: the buttons wrap to a second line instead of being cut off.
            top.style.flexWrap = Wrap.Wrap;
            top.style.marginBottom = 2;
            return area;
        }

        // The action bar under the tab bar: the avatar name (click = select and ping it), "Change..." (onChange), a flexible
        // space and "right" (the tool puts its state and main buttons there). avatar is read at click time.
        // Same look in Toggle Tweak and Component Tweak.
        internal static VisualElement MakeActionBar(out Label avatarLabel, Func<GameObject> avatar, Action onChange,
            string changeTooltip, out VisualElement right)
        {
            var bar = new VisualElement();
            ToggleTweakUi.Row(bar);
            bar.style.flexShrink = 0;
            bar.style.backgroundColor = ToggleTweakStyle.Shade;
            ToggleTweakUi.Pad(bar, 2, 4, 2, 6);
            bar.style.marginBottom = 2;
            bar.style.minHeight = 22;

            var label = new Label();
            label.style.unityFontStyleAndWeight = FontStyle.Bold;
            label.style.flexShrink = 1;
            ToggleTweakUi.Ellipsis(label, true);
            label.RegisterCallback<ClickEvent>(evt =>
            {
                GameObject go = avatar();
                if (go == null)
                    return;
                Selection.activeGameObject = go;
                EditorGUIUtility.PingObject(go);
            });
            bar.Add(label);
            avatarLabel = label;

            bar.Add(ToggleTweakUi.MakeSmallButton("Change...", changeTooltip, onChange, 6f, 18f, 0f));

            var space = new VisualElement();
            ToggleTweakUi.Flex(space, 1, 1);
            bar.Add(space);

            right = new VisualElement();
            ToggleTweakUi.Row(right);
            right.style.flexShrink = 0;
            bar.Add(right);
            return bar;
        }

        // Pushes the following tabs to the right end of the bar.
        internal static VisualElement MakeTabSpacer()
        {
            var spacer = new VisualElement();
            spacer.style.flexGrow = 1;
            spacer.style.flexShrink = 1;
            spacer.style.flexBasis = 0;
            return spacer;
        }

        // One tab: icon + label, highlighted when active, hover colour otherwise. enabled false: greyed, no hover, no click
        // (whyGreyed is then the tooltip; an enabled tab has none). disabledGrey: the text colour when not enabled (null = Core's Grey).
        internal static VisualElement MakeTab(string text, string iconName, bool active, Action onClick, bool enabled = true, string whyGreyed = null, Color? disabledGrey = null)
        {
            var item = new VisualElement { name = "tab" };
            if (!enabled)
                item.tooltip = whyGreyed;
            item.style.flexDirection = FlexDirection.Row;
            item.style.alignItems = Align.Center;
            item.style.flexShrink = 1;
            item.style.minWidth = 0;
            item.style.paddingLeft = 10;
            item.style.paddingRight = 10;
            item.style.paddingTop = 5;
            item.style.paddingBottom = 5;
            // 3 px taller than the old 28 px tab; alignItems Center keeps the icon and label centered.
            item.style.minHeight = 31;
            item.style.backgroundColor = active ? ToggleTweakStyle.TabSelected : ToggleTweakStyle.Transparent;
            ToggleTweakStyle.Round(item, 3);

            Color textColor = active ? ToggleTweakStyle.TabTextSelected : ToggleTweakStyle.TabText;
            if (!enabled)
                textColor = disabledGrey ?? ToggleTweakStyle.Grey;
            var icon = new Image { image = EditorGUIUtility.IconContent(ToggleTweakUi.Icon(iconName)).image };
            icon.scaleMode = ScaleMode.ScaleToFit;
            icon.tintColor = textColor;
            icon.style.width = 18;
            icon.style.height = 18;
            icon.style.flexShrink = 0;
            icon.style.marginRight = 4;
            item.Add(icon);

            var label = new Label(text);
            label.style.color = textColor;
            label.style.unityFontStyleAndWeight = active ? FontStyle.Bold : FontStyle.Normal;
            label.style.flexShrink = 1;
            label.style.minWidth = 0;
            label.style.overflow = Overflow.Hidden;
            label.style.textOverflow = TextOverflow.Ellipsis;
            item.Add(label);

            if (!enabled)
                return item;
            if (!active)
            {
                item.RegisterCallback<MouseEnterEvent>(evt => item.style.backgroundColor = ToggleTweakStyle.TabHover);
                item.RegisterCallback<MouseLeaveEvent>(evt => item.style.backgroundColor = ToggleTweakStyle.Transparent);
            }
            item.RegisterCallback<ClickEvent>(evt => onClick());
            return item;
        }
    }
}
