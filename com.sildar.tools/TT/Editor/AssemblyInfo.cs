// The automatic tests may use the internal code of Toggle Tweak: the package tests
// (Packages/com.sildar.tools/TT/Tests/Editor).
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Sildar.ToggleTweak.PackageTests")]
// Component Tweak (the sibling tool) uses Toggle Tweak's helpers (style, UI, avatar).
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Sildar.ComponentTweak")]
// The SDK build hook (Apply with VRC build) calls the apply code of Toggle Tweak.
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Sildar.ToggleTweak.BuildHook")]
// The dev helpers (CtDev, TtDev, ...) live in Component Tweak's package tests (Tests/Editor/Dev) and open TT's windows.
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Sildar.ComponentTweak.PackageTests")]
