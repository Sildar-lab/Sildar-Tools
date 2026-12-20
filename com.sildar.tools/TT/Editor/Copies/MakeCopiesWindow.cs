using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // The dialog of "Make TT copies": what the avatar's files hold, by kind, and the two choices (face tracking, creator layers).
    internal class MakeCopiesWindow : EditorWindow
    {
        private AvatarCopies.Summary summary;
        private Action<bool, bool> onMake;
        private bool keepFaceTracking = true;
        private bool keepCreatorLayers = true;

        // One window at a time: a second one made a second set of copies from the creator files (audit POP-3).
        private static MakeCopiesWindow current;

        public static void Open(AvatarCopies.Summary summary, Action<bool, bool> onMake)
        {
            if (current != null)
                current.Close();
            var window = CreateInstance<MakeCopiesWindow>();
            current = window;
            window.titleContent = new GUIContent("Make TT copies");
            window.summary = summary;
            window.onMake = onMake;
            window.minSize = new Vector2(460, 420);
            window.Build();
            window.ShowUtility();
        }

        // After a script reload Unity reopens the window without its summary and callback: close it (audit POP-11).
        private void OnEnable()
        {
            EditorApplication.delayCall += () =>
            {
                if (this != null && summary == null)
                    Close();
            };
        }

        private void OnDestroy()
        {
            if (current == this)
                current = null;
        }

        private void Build()
        {
            VisualElement root = rootVisualElement;
            root.Clear();
            root.style.paddingLeft = 8;
            root.style.paddingRight = 8;
            root.style.paddingTop = 6;
            root.style.paddingBottom = 6;

            var scroll = new ScrollView();
            scroll.style.flexGrow = 1;
            root.Add(scroll);

            scroll.Add(Text("Toggle Tweak works on TT_ copies of the avatar's files. The originals are never changed. " +
                            "The copies go into the Duplicates folder of the Avatar Data and the avatar uses them (Ctrl+Z undoes it).", true));

            scroll.Add(Title("Files"));
            scroll.Add(FileLine("FX Controller", summary.fx, summary.copyFx, "full copy, same layer order"));
            scroll.Add(FileLine("Parameters", summary.parameters, summary.copyParameters, "full copy"));
            scroll.Add(FileLine("Menu", summary.menu, summary.copyMenu, "a new empty main menu; Import Menu fills it"));

            scroll.Add(Title("Always kept"));
            scroll.Add(KindLine(AvatarPartKind.Base, "the first FX layer: Unity always plays it and VRChat uses its mask"));
            if (summary.Layers(AvatarPartKind.Vrchat).Count > 0 || summary.Parameters(AvatarPartKind.Vrchat).Count > 0)
                scroll.Add(KindLine(AvatarPartKind.Vrchat, null));
            scroll.Add(KindLine(AvatarPartKind.Gestures, "hand gestures and gesture faces"));

            scroll.Add(Title("Choices"));
            int ftLayers = summary.Layers(AvatarPartKind.FaceTracking).Count;
            int ftParams = summary.Parameters(AvatarPartKind.FaceTracking).Count;
            Toggle ft = ToggleTweakUi.MakeLabeledCheck("Face tracking", keepFaceTracking,
                "Copy face tracking layers, parameters and menu. Toggle Tweak never changes them.");
            ft.RegisterValueChangedCallback(evt => keepFaceTracking = evt.newValue);
            scroll.Add(ft);
            scroll.Add(Text(ftLayers + ftParams == 0
                ? "None in these files. Face tracking added by VRCFury or Modular Avatar components is not affected."
                : ToggleTweakWindow.CountText(ftLayers, "layer", "layers") + ", " + ToggleTweakWindow.CountText(ftParams, "parameter", "parameters") +
                  " (" + summary.Bits(AvatarPartKind.FaceTracking) + " bits). Uncheck to leave it out (for face tracking added by VRCFury / Modular Avatar).", true, 16));

            int toggles = summary.Layers(AvatarPartKind.CreatorToggle).Count;
            int other = summary.Layers(AvatarPartKind.Other).Count;
            Toggle creator = ToggleTweakUi.MakeLabeledCheck("Creator layers", keepCreatorLayers,
                "Keep the creator's other layers. Each creator toggle is replaced when you Apply its card.");
            creator.RegisterValueChangedCallback(evt => keepCreatorLayers = evt.newValue);
            scroll.Add(creator);
            scroll.Add(Text(ToggleTweakWindow.CountText(toggles, "toggle layer", "toggle layers") + " (each is replaced when its imported card is applied), " +
                            ToggleTweakWindow.CountText(other, "other layer", "other layers") +
                            (other > 0 ? ": " + string.Join(", ", summary.Layers(AvatarPartKind.Other).Take(6).ToArray()) + (other > 6 ? ", ..." : "") : "") +
                            ". Uncheck for a clean copy: layers not imported stop working.", true, 16));

            var buttons = new VisualElement();
            buttons.style.flexDirection = FlexDirection.Row;
            buttons.style.justifyContent = Justify.FlexEnd;
            buttons.style.marginTop = 6;
            var make = new Button(() =>
            {
                Action<bool, bool> callback = onMake;
                bool keepFt = keepFaceTracking, keepCreator = keepCreatorLayers;
                Close();
                callback?.Invoke(keepFt, keepCreator);
            }) { text = "Make copies", tooltip = "Make the TT_ copies and switch the avatar to them (Ctrl+Z undoes it)." };
            ToggleTweakUi.StyleApplyButton(make);
            make.SetEnabled(!summary.NothingToCopy);
            var cancel = new Button(Close) { text = "Cancel", tooltip = "Close without making copies." };
            buttons.Add(cancel);
            buttons.Add(make);
            root.Add(buttons);
        }

        private static Label Title(string text)
        {
            var label = new Label(text);
            label.style.unityFontStyleAndWeight = FontStyle.Bold;
            label.style.marginTop = 8;
            label.style.marginBottom = 2;
            return label;
        }

        private static Label Text(string text, bool dim, float indent = 0f)
        {
            var label = new Label(text);
            label.style.whiteSpace = WhiteSpace.Normal;
            label.style.marginLeft = indent;
            if (dim)
                label.style.opacity = 0.75f;
            return label;
        }

        private static Label FileLine(string what, UnityEngine.Object file, bool copy, string how)
        {
            string text = what + ": " + (file == null ? "none" : file.name + (copy ? "  ->  " + AvatarCopies.CopyPrefix + file.name + " (" + how + ")" : " (already a TT_ copy, kept)"));
            return Text(text, false, 8);
        }

        private Label KindLine(AvatarPartKind kind, string note)
        {
            List<string> layers = summary.Layers(kind);
            int parameters = summary.Parameters(kind).Count;
            string text = AvatarPartKinds.Label(kind) + ": " + (layers.Count == 0 ? "no layers" : string.Join(", ", layers.Take(4).ToArray()) + (layers.Count > 4 ? ", ..." : "")) +
                          (parameters > 0 ? "; " + ToggleTweakWindow.CountText(parameters, "parameter", "parameters") : "") +
                          (note != null ? "  (" + note + ")" : "");
            return Text(text, false, 8);
        }
    }
}
