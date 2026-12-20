using System.Linq;

namespace Sildar.ToggleTweak.Editor
{
    // Who made an FX layer (FX Layers tab): a Toggle Tweak card (its stored layer name), the old option layers of an
    // imported Choice card (legacyLayerNames), the combined DBT layer, or the creator / another tool (Creator). Read only.
    // The stored layer name wins over the name test, so a creator layer that only looks like a card is not mislabelled.
    internal enum FxLayerOwner
    {
        TtCard,
        TtLegacy,
        Dbt,
        // A shared Toggle Tweak layer that belongs to no single card: a preset's layer, a rule layer, 'TT Vector Defaults'.
        TtOther,
        Creator
    }

    internal static class FxLayerOwners
    {
        public static string Label(FxLayerOwner owner)
        {
            switch (owner)
            {
                case FxLayerOwner.TtCard: return "TT card";
                case FxLayerOwner.TtLegacy: return "TT old option layer";
                case FxLayerOwner.Dbt: return "TT DBT";
                case FxLayerOwner.TtOther: return "TT preset / rule";
                default: return "Creator / other";
            }
        }

        // Order: the DBT layer, a card's stored layer name, a card's legacy layer name, else Creator. card is the card
        // found (null for DBT / Creator). The project may be null.
        public static FxLayerOwner OwnerOf(ToggleTweakProjectData project, string layerName, out ToggleConfiguration card)
        {
            card = null;
            if (string.IsNullOrEmpty(layerName))
                return FxLayerOwner.Creator;
            if (layerName == GameObjectToggleBuilder.DbtLayerName)
                return FxLayerOwner.Dbt;
            if (project == null || project.toggles == null)
                return FxLayerOwner.Creator;
            card = project.toggles.FirstOrDefault(t => t != null && !t.inDbt && t.layerName == layerName);
            if (card != null)
                return FxLayerOwner.TtCard;
            // An old option layer counts as Toggle Tweak's only while its card is not applied (Apply may still remove it). After
            // that Apply never touches it again (a hand-changed one is kept): it is a creator layer that Set all WD, Swap clips
            // and the trash button may change (audit FX-3).
            card = project.toggles.FirstOrDefault(t => t != null && !t.applied && t.legacyLayerNames != null && t.legacyLayerNames.Contains(layerName));
            if (card != null)
                return FxLayerOwner.TtLegacy;
            // Shared Toggle Tweak layers (with Avatar Data only, like the cards): a preset's stored layer, rule layers, vector defaults.
            if (project.presets != null && project.presets.Any(p => p != null && p.layerName == layerName) ||
                layerName.StartsWith(GameObjectToggleBuilder.RuleLayerPrefix, System.StringComparison.Ordinal) ||
                layerName == GameObjectToggleBuilder.VectorDefaultsLayerName)
                return FxLayerOwner.TtOther;
            return FxLayerOwner.Creator;
        }
    }
}
