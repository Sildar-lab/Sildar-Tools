using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // "Clip extras" under a card's rows: curves in the card's clips that no row writes (GameObjectToggleBuilder.ClipExtras).
    // They keep working on Apply; here you see them and can remove them (asks first, Undo).
    public partial class ToggleTweakWindow
    {
        // Card ids whose "Also in the clip" section is folded to its title row (view state: this session, no Undo).
        private readonly HashSet<string> clipExtrasFolded = new HashSet<string>();

        // Null when the card has no extras.
        private VisualElement BuildClipExtras(ToggleConfiguration toggle)
        {
            List<ClipExtra> extras = GameObjectToggleBuilder.ClipExtras(toggle);
            if (extras.Count == 0)
                return null;

            var box = new VisualElement();
            box.style.marginTop = 2;
            box.style.marginLeft = 4;
            box.style.marginRight = 2;

            string id = toggle.Id ?? "";
            bool folded = clipExtrasFolded.Contains(id);
            var titleRow = new VisualElement();
            ToggleTweakUi.Row(titleRow);
            titleRow.Add(ToggleTweakUi.MakeFoldButton(folded, () =>
            {
                if (!clipExtrasFolded.Remove(id))
                    clipExtrasFolded.Add(id);
                RebuildList();
            }));
            var title = new Label("Also in the clip (" + extras.Count + ")");
            title.tooltip = "Curves no row changes. They are kept on Apply and keep working.";
            title.style.fontSize = 11;
            title.style.unityFontStyleAndWeight = FontStyle.Italic;
            title.style.color = ToggleTweakStyle.LightGrey;
            title.style.flexGrow = 1;
            titleRow.Add(title);
            AddRemoveAllButton(titleRow, toggle, extras);
            box.Add(titleRow);
            if (folded)
                return box;

            foreach (ClipExtra extra in extras.FindAll(e => !e.sameInEveryState))
                box.Add(BuildClipExtraRow(toggle, extra));

            // Curves with the same value in every state change nothing between states: one short line, not one row each.
            List<ClipExtra> same = extras.FindAll(e => e.sameInEveryState);
            if (same.Count > 0)
            {
                var row = new VisualElement();
                ToggleTweakUi.Row(row);
                row.style.marginTop = 1;
                row.style.paddingLeft = 4;
                var label = new Label(CountText(same.Count, "curve has", "curves have") + " the same value in every state: " + SameValueText(same));
                label.tooltip = string.Join("\n", same.ConvertAll(e => e.path + "  " + FriendlyExtraName(e) + ": " + e.values).ToArray());
                label.style.opacity = 0.6f;
                ToggleTweakUi.Flex(label, 1, 1);
                label.style.minWidth = 0;
                label.style.whiteSpace = WhiteSpace.Normal;
                row.Add(label);
                row.Add(MakeSmallRemoveButton("Remove these curves from the card's clips. Asks first; Undo brings them back.",
                    () => RemoveClipExtrasOf(toggle, same)));
                box.Add(row);
            }
            return box;
        }

        // "Hips scale 1, Ear 0 and 3 more": the first two names with their one value (the text of the first clip, without its label).
        internal static string SameValueText(List<ClipExtra> same)
        {
            var parts = new List<string>();
            for (int i = 0; i < same.Count && i < 2; i++)
            {
                string first = same[i].values;
                int slash = first.IndexOf(" / ", System.StringComparison.Ordinal);
                if (slash >= 0)
                    first = first.Substring(0, slash);
                int space = first.IndexOf(' ');
                parts.Add(FriendlyExtraName(same[i]) + " " + (space >= 0 ? first.Substring(space + 1) : first));
            }
            string text = string.Join(", ", parts.ToArray());
            return same.Count > 2 ? text + " and " + (same.Count - 2) + " more" : text;
        }

        // "Remove all (n)": red, from 2 extras on (n = curves that change between states; the "same value" group has its own button).
        private void AddRemoveAllButton(VisualElement row, ToggleConfiguration toggle, List<ClipExtra> extras)
        {
            List<ClipExtra> removable = extras.FindAll(e => !e.sameInEveryState);
            if (removable.Count < 2)
                return;
            row.Add(ToggleTweakUi.MakeRedTrashButton("Remove all (" + removable.Count + ")",
                "Remove these " + removable.Count + " curves from this card's clips. Asks first; one Undo brings them back.",
                () => RemoveAllClipExtras(toggle), 6f));
        }

        private void RemoveAllClipExtras(ToggleConfiguration toggle)
        {
            RemoveClipExtrasOf(toggle, GameObjectToggleBuilder.RemovableExtras(toggle, true));
        }

        // "Remove all (n)", the row "x" and the "same value in every state" "x": all ask first and go through RemoveClipExtras
        // (shared-clip guard, read-only clips skipped, one Undo step; review wave 2 TT #2).
        private void RemoveClipExtrasOf(ToggleConfiguration toggle, List<ClipExtra> extras)
        {
            ClipExtraRemoval result = RemoveClipExtrasAsked(toggle, extras, projectData != null ? projectData.toggles : null,
                text => UnityEditor.EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, FitDialog(text), "Remove", "Cancel"));
            if (result != null)
                RebuildList();
        }

        // Asks with ClipExtrasRemoveText, removes on a yes and logs it. Null = nothing to remove or cancelled.
        internal static ClipExtraRemoval RemoveClipExtrasAsked(ToggleConfiguration toggle, List<ClipExtra> extras,
            IEnumerable<ToggleConfiguration> allToggles, System.Func<string, bool> ask)
        {
            if (extras == null || extras.Count == 0 || !ask(ClipExtrasRemoveText(toggle, extras)))
                return null;
            ClipExtraRemoval result = GameObjectToggleBuilder.RemoveClipExtras(toggle, extras, allToggles);
            string message = "Removed " + CountText(result.removed, "clip extra", "clip extras") + " from " + CardName(toggle);
            if (result.keptShared > 0)
                message += "; kept " + CountText(result.keptShared, "curve", "curves") + " another card writes";
            if (result.skippedReadOnly > 0)
                message += "; skipped " + CountText(result.skippedReadOnly, "read-only clip", "read-only clips");
            ActionLog.Add("Remove clip extras", message, result.keptShared > 0 || result.skippedReadOnly > 0 ? ActionLevel.Warning : ActionLevel.Ok);
            return result;
        }

        private static string CardName(ToggleConfiguration toggle)
        {
            return string.IsNullOrEmpty(toggle.toggleName) ? "this card" : "'" + toggle.toggleName + "'";
        }

        // The question before a clip extra remove: what goes (first 10), the imported-card warning, Undo.
        internal static string ClipExtrasRemoveText(ToggleConfiguration toggle, List<ClipExtra> extras)
        {
            var text = new System.Text.StringBuilder();
            text.Append("Remove ").Append(CountText(extras.Count, "clip extra", "clip extras")).Append(" from ").Append(CardName(toggle))
                .Append("?\n" + "\nThey are removed from the clip assets:\n");
            for (int i = 0; i < extras.Count && i < 10; i++)
            {
                string path = extras[i].path;
                text.Append("- ").Append(string.IsNullOrEmpty(path) ? "(avatar root)" : path.Substring(path.LastIndexOf('/') + 1))
                    .Append(": ").Append(FriendlyExtraName(extras[i])).Append('\n');
            }
            if (extras.Count > 10)
                text.Append("+").Append(extras.Count - 10).Append(" more\n");
            if (GameObjectToggleBuilder.IsImportedCard(toggle))
                text.Append("\nThis card was imported: these curves came from the creator's clips.\n");
            text.Append("\nA curve another card writes in a shared clip stays. Edit > Undo brings them all back.");
            return text.ToString();
        }

        // The text and button labels of the "Remove extras" dialog (Check tab). includeLabel null = a plain two-button dialog.
        // Only imported cards: the dialog says so and its one remove button is "Remove imported (N)" (it used to say "Remove 0
        // clip extras from 0 cards?" with two Cancel buttons).
        internal static string AllCardsExtrasDialog(List<GameObjectToggleBuilder.ExtrasCard> own, List<GameObjectToggleBuilder.ExtrasCard> imported,
            out string okLabel, out string cancelLabel, out string includeLabel)
        {
            int ownCount = 0, importedCount = 0;
            own.ForEach(c => ownCount += c.extras.Count);
            imported.ForEach(c => importedCount += c.extras.Count);
            cancelLabel = "Cancel";
            includeLabel = null;
            var text = new System.Text.StringBuilder();
            if (own.Count == 0)
            {
                okLabel = "Remove imported (" + importedCount + ")";
                text.Append("Only imported cards have clip extras: ").Append(CountText(importedCount, "extra", "extras")).Append(" on ")
                    .Append(CountText(imported.Count, "imported card", "imported cards"))
                    .Append(" (their curves came from the creator's clips).\n\nThey are removed from the clip assets:\n");
                AppendCardCounts(text, imported);
                text.Append("\nEdit > Undo brings them all back.");
                return text.ToString();
            }
            okLabel = "Remove";
            text.Append("Remove ").Append(CountText(ownCount, "clip extra", "clip extras")).Append(" from ")
                .Append(CountText(own.Count, "card", "cards")).Append("?\n\nThey are removed from the clip assets:\n");
            AppendCardCounts(text, own);
            if (imported.Count > 0)
            {
                text.Append("\nLeft out: ").Append(CountText(imported.Count, "imported card", "imported cards")).Append(" with ")
                    .Append(CountText(importedCount, "extra", "extras")).Append(" (their curves came from the creator's clips).\n");
                includeLabel = "Include imported (" + importedCount + ")";
            }
            text.Append("\nEdit > Undo brings them all back.");
            return text.ToString();
        }

        // "Remove extras" on the Check tab line (AddClipExtrasLine): the clip extras of all cards, asks first, one Undo.
        private void RemoveExtrasOfAllCards()
        {
            List<GameObjectToggleBuilder.ExtrasCard> cards = GameObjectToggleBuilder.CardsWithRemovableExtras(projectData != null ? projectData.toggles : null);
            var own = cards.FindAll(c => !c.imported);
            var imported = cards.FindAll(c => c.imported);
            if (own.Count == 0 && imported.Count == 0)
                return;
            string text = AllCardsExtrasDialog(own, imported, out string okLabel, out string cancelLabel, out string includeLabel);
            bool includeImported = false;
            if (includeLabel != null)
            {
                // 0 = first button, 1 = Cancel, 2 = Include imported.
                int choice = UnityEditor.EditorUtility.DisplayDialogComplex(ToggleTweakUi.DialogTitle, FitDialog(text),
                    okLabel, cancelLabel, includeLabel);
                if (choice == 1)
                    return;
                includeImported = choice == 2;
            }
            else if (!UnityEditor.EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, FitDialog(text), okLabel, cancelLabel))
                return;
            else if (own.Count == 0)
                includeImported = true;

            var chosen = includeImported ? cards : own;
            var total = new ClipExtraRemoval();
            // One Undo step for all cards: each RemoveClipExtras makes its own group, collapsed here.
            UnityEditor.Undo.IncrementCurrentGroup();
            int group = UnityEditor.Undo.GetCurrentGroup();
            foreach (GameObjectToggleBuilder.ExtrasCard card in chosen)
            {
                ClipExtraRemoval r = GameObjectToggleBuilder.RemoveClipExtras(card.toggle, card.extras, projectData.toggles);
                total.removed += r.removed;
                total.keptShared += r.keptShared;
                total.skippedReadOnly += r.skippedReadOnly;
            }
            UnityEditor.Undo.CollapseUndoOperations(group);
            string message = "Removed " + CountText(total.removed, "clip extra", "clip extras") + " from " + CountText(chosen.Count, "card", "cards");
            if (total.keptShared > 0)
                message += "; kept " + CountText(total.keptShared, "curve", "curves") + " another card writes";
            if (total.skippedReadOnly > 0)
                message += "; skipped " + CountText(total.skippedReadOnly, "read-only clip", "read-only clips");
            ActionLog.Add("Remove clip extras", message, total.keptShared > 0 || total.skippedReadOnly > 0 ? ActionLevel.Warning : ActionLevel.Ok);
            RebuildContent(); // the Check tab: the line goes
        }

        // "- Hat (3)" per card: the first 10, then "+n more".
        private static void AppendCardCounts(System.Text.StringBuilder text, List<GameObjectToggleBuilder.ExtrasCard> cards)
        {
            for (int i = 0; i < cards.Count && i < 10; i++)
            {
                string name = string.IsNullOrEmpty(cards[i].toggle.toggleName) ? "(no name)" : cards[i].toggle.toggleName;
                text.Append("- ").Append(name).Append(" (").Append(cards[i].extras.Count).Append(")\n");
            }
            if (cards.Count > 10)
                text.Append("+").Append(cards.Count - 10).Append(" more\n");
        }

        private VisualElement BuildClipExtraRow(ToggleConfiguration toggle, ClipExtra extra)
        {
            var row = new VisualElement();
            ToggleTweakUi.Row(row);
            row.style.marginTop = 1;
            row.style.paddingLeft = 4;
            row.style.backgroundColor = ToggleTweakStyle.Tint;
            ToggleTweakStyle.Round(row, 3);

            string objectName = string.IsNullOrEmpty(extra.path) ? "(avatar root)" : extra.path.Substring(extra.path.LastIndexOf('/') + 1);
            var name = new Label(objectName + "  ·  " + FriendlyExtraName(extra));
            name.tooltip = (string.IsNullOrEmpty(extra.path) ? "(avatar root)" : extra.path) + "\n" + extra.typeName + "." + extra.property +
                           "\nIn: " + string.Join(", ", extra.clips.ConvertAll(c => c.name).ToArray());
            name.style.flexShrink = 0;
            name.style.maxWidth = Length.Percent(50);
            ToggleTweakUi.Ellipsis(name);
            row.Add(name);

            var values = new Label(extra.values);
            values.tooltip = extra.values;
            values.style.opacity = 0.6f;
            values.style.marginLeft = 6;
            ToggleTweakUi.Flex(values, 1, 1);
            values.style.minWidth = 0;
            ToggleTweakUi.Ellipsis(values, true);
            row.Add(values);

            // A Transform extra of a toggle or radial can become a Transform row (Choice cards: Stage 2b).
            if (CanMakeTransformRow(toggle, extra))
            {
                ClipExtra forRow = extra;
                row.Add(MakeSmallButton("Make row", "Turn this curve into a Transform row you can edit.",
                    () => MakeTransformRow(toggle, forRow)));
            }

            string path = extra.path;
            if (extra.typeName != "Animator")
                row.Add(ToggleTweakUi.MakePingButton(() => avatarRoot != null ? GameObjectToggleBuilder.ResolveTarget(avatarRoot, path) : null,
                    "Show this object in the Hierarchy"));
            ClipExtra captured = extra;
            row.Add(MakeSmallRemoveButton("Remove this curve from the card's clips. Asks first; Undo brings it back.",
                () => RemoveClipExtrasOf(toggle, new List<ClipExtra> { captured })));
            return row;
        }

        private static bool CanMakeTransformRow(ToggleConfiguration toggle, ClipExtra extra)
        {
            return toggle.kind != ToggleKind.Choice && extra.typeName == "Transform" &&
                   (extra.property == "m_LocalPosition" || extra.property == "localEulerAnglesRaw" || extra.property == "m_LocalScale");
        }

        // Values from the On and Off clips; an axis a clip does not set keeps the object's value in the scene.
        private void MakeTransformRow(ToggleConfiguration toggle, ClipExtra extra)
        {
            var row = new ToggleAction { actionType = ToggleActionType.Transform, targetPath = extra.path, transformProperty = extra.property };
            SetTransformFromScene(row);
            row.onVector = ClipVector(toggle.onClip, extra, row.onVector);
            row.offVector = ClipVector(toggle.offClip, extra, row.offVector);
            EditToggle(toggle, "Toggle Tweak: Make Transform Row", () => toggle.actions.Add(row));
        }

        private static Vector3 ClipVector(AnimationClip clip, ClipExtra extra, Vector3 fallback)
        {
            if (clip == null)
                return fallback;
            Vector3 v = fallback;
            for (int axis = 0; axis < 3; axis++)
            {
                var binding = UnityEditor.EditorCurveBinding.FloatCurve(extra.path, typeof(Transform), extra.property + "." + "xyz"[axis]);
                AnimationCurve curve = UnityEditor.AnimationUtility.GetEditorCurve(clip, binding);
                if (curve != null && curve.length > 0)
                    v[axis] = curve.Evaluate(0f);
            }
            return v;
        }

        // "Transform scale", "Animator parameter 'X'", "Material _Color", "BlendShape Smile", ...
        private static string FriendlyExtraName(ClipExtra extra)
        {
            string p = extra.property;
            switch (p)
            {
                case "m_LocalScale": return "Transform scale";
                case "m_LocalPosition": return "Transform position";
                case "localEulerAnglesRaw":
                case "m_LocalRotation":
                case "m_LocalEulerAngles": return "Transform rotation";
                case "m_IsActive": return "GameObject on/off";
                case "m_Enabled": return extra.typeName + " on/off";
            }
            if (extra.typeName == "Animator")
                return "Animator parameter '" + p + "'";
            if (p.StartsWith("blendShape.", System.StringComparison.Ordinal))
                return "BlendShape " + p.Substring("blendShape.".Length);
            if (p.StartsWith("material.", System.StringComparison.Ordinal))
                return "Material " + p.Substring("material.".Length);
            return extra.typeName + " " + p;
        }
    }
}
