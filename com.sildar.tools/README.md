# Sildar Tools

Editor tools for VRChat avatars, in one package: Toggle Tweak, Component Tweak and Texture Extractor.

- Unity 2022.3, VRChat Avatars SDK 3.10 or newer.
- Open them from Tools > Sildar.
- Files the tools make go to `Assets/Sildar/TT/`, `Assets/Sildar/CT/` and the folders you pick, never into this package.
- Folders: `TT` Toggle Tweak, `CT` Component Tweak, `TE` Texture Extractor, `Core` shared UI and helpers.
- Tests: add `com.sildar.tools` to `testables` in the project manifest, then run the EditMode tests.

## Toggle Tweak
Toggles, Choice and Float cards, presets and menus, built into animations, parameters and the Expressions Menu.

## Component Tweak
VRChat PhysBones and colliders: scan with SDK stats, organize, and clean what the avatar does not need. Copy tab: copies PhysBones, contacts, constraints, other components, add-on prefabs and (optionally) transforms from another avatar in the scene (matched by object path, one Ctrl+Z).

## Texture Extractor
Copy or move material textures into a subfolder next to each material. Tabs: Extract, Cleaner, Sync (Poiyomi), Mask, Log. Copy and Move of files cannot be undone with Ctrl+Z (use a backup or version control).
