using System.Collections.Generic;
using System.Linq;
using VRC.SDK3.Avatars.ScriptableObjects;

namespace Sildar.ToggleTweak.Editor
{
    // One row of the Parameters tab: an expression parameter (or a card whose parameter is not on the avatar yet) with its
    // owner, type, default, Saved, Synced and sync cost now / after Apply all. The cost uses the builder's own widths
    // (SyncCostOf, custom bit widths), so the rows add up to EstimateBudget.
    internal sealed class ParameterRow
    {
        public string name = "";
        public ParameterOwner owner;
        public VRCExpressionParameters.ValueType type;
        public float defaultValue;
        public bool saved;
        public bool synced;
        public int bitsNow;     // 0 when not synced or not on the avatar
        public int bitsAfter;   // after every card is applied
        public bool pending;    // card without a parameter on the avatar yet
        public int index = -1;  // place in the expression parameters (-1 = pending)
        public ToggleConfiguration card;
        public PresetConfiguration preset;
    }

    internal static class ParameterRows
    {
        // Rows in avatar order, then the pending cards. No parameters asset -> no rows (same as EstimateBudget).
        // project and buildTimeNames may be null: only built-in, build-time and Other rows are possible then.
        // fx (optional): the avatar's FX controller; a card marked as DBT whose DBT entry is gone then counts as a plain card.
        public static List<ParameterRow> Build(ToggleTweakProjectData project, VRCExpressionParameters parameters, ISet<string> buildTimeNames,
                                               UnityEditor.Animations.AnimatorController fx = null)
        {
            var rows = new List<ParameterRow>();
            if (parameters == null)
                return rows;

            // The cards EstimateBudget counts: first card of each name, cards without rows only when a clip does the work.
            var counted = new Dictionary<string, ToggleConfiguration>();
            var pendingCards = new List<ToggleConfiguration>();
            if (project != null && project.toggles != null)
            {
                foreach (ToggleConfiguration toggle in project.toggles)
                {
                    if (toggle == null || ((toggle.actions == null || toggle.actions.Count == 0) && !GameObjectToggleBuilder.HasClipOnlyContent(toggle)))
                        continue;
                    if (GameObjectToggleBuilder.IsSwitchless(toggle))
                    {
                        // Never "waiting for Apply". An old switch that the next Apply takes costs nothing after it.
                        if (GameObjectToggleBuilder.SwitchLeaves(project, toggle, parameters) && parameters.FindParameter(toggle.parameterName) != null &&
                            !counted.ContainsKey(toggle.parameterName))
                            counted[toggle.parameterName] = toggle;
                        continue;
                    }
                    if (string.IsNullOrEmpty(toggle.parameterName))
                        pendingCards.Add(toggle);
                    else
                        // A puppet card counts under each of its parameters.
                        foreach (string owned in GameObjectToggleBuilder.OwnedParameterNames(toggle))
                            if (!counted.ContainsKey(owned))
                                counted[owned] = toggle;
                }
            }

            var first = new HashSet<string>();
            VRCExpressionParameters.Parameter[] list = parameters.parameters ?? new VRCExpressionParameters.Parameter[0];
            for (int i = 0; i < list.Length; i++)
            {
                VRCExpressionParameters.Parameter p = list[i];
                if (p == null)
                    continue;
                var row = new ParameterRow
                {
                    name = p.name ?? "",
                    owner = ParameterOwners.OwnerOf(project, p.name, buildTimeNames, fx),
                    type = p.valueType,
                    defaultValue = p.defaultValue,
                    saved = p.saved,
                    synced = p.networkSynced,
                    bitsNow = p.networkSynced ? p.GetBitWidthByType() : 0,
                    index = i,
                    card = ParameterOwners.CardOf(project, p.name),
                    preset = ParameterOwners.PresetOf(project, p.name)
                };
                row.bitsAfter = row.bitsNow;
                // FindParameter returns the first entry of a name: that one is replaced by the card's new cost.
                ToggleConfiguration counter;
                if (!string.IsNullOrEmpty(p.name) && first.Add(p.name) && counted.TryGetValue(p.name, out counter))
                {
                    row.card = counter;
                    ToggleParameterKind kind = GameObjectToggleBuilder.GetKind(project, counter);
                    row.bitsAfter = GameObjectToggleBuilder.SyncCostOf(project, counter, kind, GameObjectToggleBuilder.GetSyncSettings(project, counter, kind));
                }
                rows.Add(row);
            }

            // Cards whose parameter is not on the avatar yet (no name, or a name the avatar does not have). A named puppet card
            // adds one row per parameter it owns that the avatar lacks, as the avatar will look after Apply.
            foreach (ToggleConfiguration card in pendingCards)
                rows.Add(PendingRow(project, card, fx, null));
            foreach (KeyValuePair<string, ToggleConfiguration> owned in counted)
                if (parameters.FindParameter(owned.Key) == null)
                    rows.Add(PendingRow(project, owned.Value, fx, owned.Key));
            return rows;
        }

        // name: the owned parameter this row stands for; null = the card has no name yet.
        private static ParameterRow PendingRow(ToggleTweakProjectData project, ToggleConfiguration card, UnityEditor.Animations.AnimatorController fx, string name)
        {
            ToggleParameterKind kind = GameObjectToggleBuilder.GetKind(project, card);
            bool floatKind = kind == ToggleParameterKind.Slider || kind == ToggleParameterKind.Puppet;
            VRCExpressionParameters.ValueType type = floatKind ? VRCExpressionParameters.ValueType.Float
                : kind == ToggleParameterKind.ChoiceCard ? VRCExpressionParameters.ValueType.Int : VRCExpressionParameters.ValueType.Bool;
            float def = kind == ToggleParameterKind.Puppet ? 0f
                : kind == ToggleParameterKind.Slider ? card.defaultSlider
                : kind == ToggleParameterKind.ChoiceCard ? card.defaultChoice : (card.defaultEnabled ? 1f : 0f);
            return new ParameterRow
            {
                name = name ?? card.parameterName ?? "",
                owner = GameObjectToggleBuilder.IsReallyInDbt(card, fx) ? ParameterOwner.Dbt : ParameterOwner.TtCard,
                type = type,
                defaultValue = def,
                saved = card.saved,
                synced = card.synced,
                bitsNow = 0,
                // A puppet card with no names yet has one row but 2 or 4 parameters: the row carries all their bits.
                bitsAfter = GameObjectToggleBuilder.SyncCostOf(project, card, kind, GameObjectToggleBuilder.GetSyncSettings(project, card, kind)) *
                            (string.IsNullOrEmpty(card.parameterName) && GameObjectToggleBuilder.IsPuppet(card) ? GameObjectToggleBuilder.PuppetAxisCount(card) : 1),
                pending = true,
                card = card
            };
        }

        public static int TotalNow(IEnumerable<ParameterRow> rows) { return rows.Sum(r => r.bitsNow); }

        public static int TotalAfter(IEnumerable<ParameterRow> rows) { return rows.Sum(r => r.bitsAfter); }

        // Bits per owner, only owners with more than 0 bits.
        public static Dictionary<ParameterOwner, int> BreakdownNow(IEnumerable<ParameterRow> rows)
        {
            return rows.Where(r => r.bitsNow > 0).GroupBy(r => r.owner).ToDictionary(g => g.Key, g => g.Sum(r => r.bitsNow));
        }

        public static Dictionary<ParameterOwner, int> BreakdownAfter(IEnumerable<ParameterRow> rows)
        {
            return rows.Where(r => r.bitsAfter > 0).GroupBy(r => r.owner).ToDictionary(g => g.Key, g => g.Sum(r => r.bitsAfter));
        }
    }
}
