namespace Sildar.ToggleTweak.Editor
{
    // The known Apply problems: the builder writes these texts into its messages, and the Apply dialog groups the
    // messages by the same texts (Kind). One place for both, so a reworded message cannot break the grouping.
    internal static class ApplyProblems
    {
        // Message parts (the builder adds names and details around them).
        internal const string FxTypeClash = " exists in the FX controller as ";
        internal const string ExpressionTypeClash = " exists in the Expression Parameters as ";
        internal const string DbtCannotStay = "This toggle is in the DBT layer, but it cannot stay there";
        internal const string NotOnAvatar = " is not on the avatar yet and is not part of this apply.";
        internal const string NoExpressionsMenu = "Assign an Expressions Menu asset in the Avatar Descriptor.";
        // "<label>: '<path>' was not found under the avatar." The Console adds a 'Find object' button to it.
        internal const string TargetNotFound = "' was not found under the avatar.";

        // A short "reason. fix." for a known problem message, or null when the message is not a known problem.
        internal static string Kind(string message)
        {
            string text = message ?? "";
            if (text.Contains(FxTypeClash) || text.Contains(ExpressionTypeClash))
                return "The parameter name is already used with another type. Use another parameter name.";
            if (text.Contains(DbtCannotStay))
                return "It cannot stay in the DBT layer. Press the orange Sync DBT button at the top, then Apply again.";
            if (text.Contains(NotOnAvatar))
                return "It uses a toggle that is not on the avatar yet. Apply that toggle first.";
            if (text.Contains(NoExpressionsMenu))
                return "The avatar has no Expressions Menu. Assign one in the Avatar Descriptor.";
            return null;
        }
    }
}
