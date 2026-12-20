// The automatic tests (Tests/Editor) may use the internal code of Texture Extractor.
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Sildar.TextureExtractor.PackageTests")]
// The dev helpers (TeDev in Component Tweak's package tests, Tests/Editor/Dev) call some TextureExtractorWindow members
// directly (material list, tab, Mask "From mesh" fields): they are internal for that.
[assembly: System.Runtime.CompilerServices.InternalsVisibleTo("Sildar.ComponentTweak.PackageTests")]
