using System.Collections.Generic;
using System.Text;

namespace Sildar.ToggleTweak.Editor
{
    // The status of a card and the ApplyPlan: what applying a card will do, shown before Apply (built by
    // GameObjectToggleBuilder.BuildPlan). Moved unchanged from GameObjectToggleBuilder.cs.
    internal enum ToggleStatus
    {
        NoAvatar,
        NoActions,
        InvalidActions,
        NotApplied,
        Applied,
        // The toggle was applied, but its FX layer is no longer in the FX controller.
        MissingFromAvatar
    }

    // Describes what applying a toggle will do, before anything is changed.
    internal class ApplyPlan
    {
        public readonly List<string> actions = new List<string>();
        public readonly List<string> create = new List<string>();
        public readonly List<string> modify = new List<string>();
        public readonly List<string> warnings = new List<string>();
        public readonly List<string> errors = new List<string>();

        public bool HasErrors => errors.Count > 0;

        public string ToText()
        {
            var sb = new StringBuilder();
            if (errors.Count > 0)
            {
                sb.AppendLine("Cannot apply:");
                foreach (string e in errors) sb.AppendLine("  - " + e);
                return sb.ToString().TrimEnd();
            }

            AppendSection(sb, "Actions (when the toggle is on / off):", actions);
            AppendSection(sb, "Will create:", create);
            AppendSection(sb, "Will modify:", modify);
            AppendSection(sb, "Warnings:", warnings);
            return sb.ToString().TrimEnd();
        }

        private static void AppendSection(StringBuilder sb, string title, List<string> lines)
        {
            if (lines.Count == 0)
                return;

            sb.AppendLine(title);
            foreach (string line in lines) sb.AppendLine("  - " + line);
            sb.AppendLine();
        }
    }
}
