namespace Sildar.ToggleTweak.Editor
{
    // The one place a count and its noun are joined: "1 PhysBone", "2 PhysBones", "0 colliders". No "(s)" in any tool text.
    internal static class CountText
    {
        // many = null: the plural is one + "s". Pass many for a noun that does not follow that ("group choice" / "group choices" does; "check" does).
        internal static string Of(int n, string one, string many = null)
        {
            return n + " " + (n == 1 ? one : many ?? one + "s");
        }
    }
}
