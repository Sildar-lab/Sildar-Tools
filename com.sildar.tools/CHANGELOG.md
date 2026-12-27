# Changelog

One package, `com.sildar.tools`. Version 0.0.1 is the first release of the one package; it holds everything
listed below. The history of each tool before the merge is kept in its own part (Toggle Tweak 0.53.0, Component Tweak
0.28.1, Texture Extractor 0.16.0 were the last separate releases).

## 0.5.1 (2026-12-27)

- Toggle Tweak and Component Tweak: the checkbox **Apply with VRC build** in Settings, Setup is now called **Apply on VRC build**. It does the same as before. No saved-data change.

## 0.5.0 (2026-12-27)

- Toggle Tweak: when **Apply with VRC build** stops a build, the message now has the buttons **Open Toggle Tweak** (stops the build and opens the window on that avatar) and **Stop build**. Before, OK and Cancel did the same.
- Toggle Tweak: messages with a count read right for one, for example "1 file" and "1 row added" instead of "1 files" and "1 rows added".
- Texture Extractor, Mask from Mesh: change a mask you made before. Pick it in the new field **Made mask** and the card gets back all its settings, the picked vertices and the painted pixels. **Replace this file** then draws it again into the same file, so materials keep using it and its import settings stay. It asks before the first replace of a file, and when something would be lost. Masks made before this version have no settings in them.
- Saved data: new masks keep their settings in their `.meta` file; older Avatar Data loads unchanged, nothing to re-apply. Not clicked: build-dialog-counts.

## 0.4.1 (2026-12-27)

- Toggle Tweak: the Check tab warns when the avatar's view point is not at the height of its eyes, and says which View Position Y to set. This happens when you scale an avatar, because the view point does not scale with it. No saved-data change.
- Toggle Tweak: when you put a part of an avatar in the Avatar field, the field takes the whole avatar, as Component Tweak already did. No saved-data change.
- Toggle Tweak and Component Tweak: after you delete the avatar or a data file, the Setup fields say "None" instead of "Missing". No saved-data change.

## 0.4.0 (2026-12-27)

- Toggle Tweak: PC and Quest on the Check tab says when two avatars in the open scenes have the same Blueprint ID and neither names the other in its Per-Platform Overrides. That is fine for a PC and Quest pair, but uploading a copy (Ctrl+D) replaces the first avatar on VRChat. No saved-data change.
- Toggle Tweak and Component Tweak: new button **Duplicate avatar...** in Settings. It makes a second version of an avatar with its own cards, FX, parameters, menus, clips, icons and Component Tweak settings, so a change on one never reaches the other. Materials, textures and an add-on's empty menu stay shared. A copy made with Ctrl+D still shares all files. No saved-data change.
- Toggle Tweak and Component Tweak: the **Setup** section in Settings is the same in both windows, and both always show the same avatar. **New** makes the data files that are missing, for both tools. **Apply before build** is now called **Apply with VRC build**; "Avatar Data" and "Data Asset" are now called Toggle Tweak data and Component Tweak data. No saved-data change.

## 0.3.1 (2026-12-26)

- Toggle Tweak: a **Reaction** card shows a yellow note when it can never react, because **Allow Grabbing** or **Allow Posing** is off on its PhysBone, or when only you see it, because its contact is **Local Only** and its parameter is not synced. No saved-data change.
- Toggle Tweak: importing a VRCFury or Modular Avatar toggle now says what a card can not do (for example a VRCFury action that is not an on/off, blend shape, material or clip) before it removes the component. Before, that part was lost without a message. Ctrl+Z brings the component back. No saved-data change.
- Toggle Tweak: **Use a copy** for a menu file no longer writes over a menu file of the same name that a Choice card or an extra page still uses; the copy gets another name. No saved-data change.
- Toggle Tweak: **Limit shapes** with two clips that are stored in one file (inside a controller, an FBX or a build file) now makes one copy for each clip. Before, both got the same copy, and **Undo limits** could put the wrong clip back. If you used it on such clips, press **Undo limits**, check those clips in the FX, and apply again. No saved-data change.
- Toggle Tweak: a toggle row on a locked Poiyomi material always gets a warning when its property is not marked A (Animated) or RA (Renamed), because only those can move. Before, it only got an information line when a clip in the FX already used the property, which said that it works in game. No saved-data change.
- Toggle Tweak: the Check tab (PC and Quest) warns when a **Reaction** card does nothing on the other version of the avatar, because the PhysBone there has no parameter name or another one. It names the card, the object and the name to type. The other avatar must be in the open scenes; it is never changed. No saved-data change.
- Toggle Tweak: a **Reaction** card on **Turning** now reacts when you turn left and when you turn right. Before, only one way did something. The numbers count without a minus: 3 is a fast turn to either side. Cards you already made show "not applied": press **Apply** once. No saved-data change.
- Toggle Tweak: a Trash folder with files that are still used no longer goes to the Recycle Bin. This can happen after Ctrl+Z: the menu button or card comes back, but its file stays in the Trash folder. Clean up now keeps that folder and says to press **Restore** on it. No saved-data change.
- Toggle Tweak: Clean up now also knows an avatar that shares the FX but is in a scene that is not open (often the Quest version). Its toggles are under "Other or unknown" with a note, not under "This avatar". Before, only avatars in the open scenes counted. No saved-data change.
- Toggle Tweak: Clean up now removes a leftover **Reaction** layer completely. Before, the layer stayed ("changed by hand"), and a leftover Reaction with "Only while" on one of your toggles took that toggle's menu button away. A leftover layer never takes the parameter or button of a card you still have. No saved-data change.
- Toggle Tweak: the tooltip of **+** names the Reaction card too, and inside a menu it no longer speaks of Eyes setup, which is only in the main menu's **+**. No saved-data change.
- Toggle Tweak: Clean up shows a progress bar while it checks if a Trash folder is still used. In a big project the first check after opening Unity can take many seconds. No saved-data change.

## 0.3.0 (2026-12-26)

- Toggle Tweak: a card or preset that you remove and make again now gets its icon under the same file name (`Snow.png`), instead of a new file each time (`Snow 2.png`, `Snow 3.png`). Only a picture the Icon Maker made, whose card is gone and that nothing else uses, is replaced; your own pictures are never touched. If you undo the removal after that, the old card shows the new picture. No saved-data change.
- Toggle Tweak: renaming a menu and pressing Apply all no longer leaves a second menu file with the old name. Before, changes made in the same Apply could end up in the wrong file, and cards could show twice after the next Apply. A menu renamed back to its old name also gets that file name again, without a " 2". Doubles and extra files from an earlier version stay: check the menu once, and the Clean up window lists the unused files. No saved-data change.
- Toggle Tweak: a "More" page that gets empty because its cards moved to another menu now goes away with its button at the next Apply; its file goes to the Trash folder. Undo brings it back. No saved-data change.
- Toggle Tweak: an empty menu that an add-on on the avatar points at (a menu file in a Modular Avatar or VRCFury component) is no longer removed. Before, removing the last card of such a menu took the menu away too. No saved-data change.
- Toggle Tweak: the Check tab (Menus) warns when the same control is more than once on a menu page, with a Select button for the menu file. No saved-data change.
- Toggle Tweak: in the Icon Maker, the **Symbol** of a layer is now picked from a grid of the icons themselves instead of a list of names, and the field shows the picked icon. Point at an icon to see its name. No saved-data change.
- Toggle Tweak: the Clean up window also lists menu icons that nothing uses any more, for example of cards and presets you removed. They go to the Trash folder (Restore brings them back) and their Icon Maker recipe goes with them. A picture the Icon Maker did not make is listed under "Other or unknown". No saved-data change.
- No saved-data change.

## 0.2.0 (2026-12-23)

- Toggle Tweak: new **Reaction** card (**+** > **Reaction**): a card that moves by itself when someone pulls a tongue (PhysBone), touches the avatar (Contact Receiver), talks, falls, walks, turns, crouches, squeezes a trigger or is AFK. It has the same rows as a toggle and either follows the value or switches fully on and off. The value costs no sync bits; the optional menu switch costs 1. **Loses to**, **Pause while face tracking is on** and **Only while** set when something else wins, and in Play mode the card shows the live number. New saved data on Reaction cards only; older Avatar Data loads unchanged.
- Toggle Tweak: removing a card that is in an exclusive rule with shared properties now takes its FX layer and parameters too. Before, they stayed on the avatar with a message that the layer was changed by hand. No saved-data change.
- Saved data: new fields for Reaction cards, with safe defaults; older Avatar Data loads unchanged, nothing to re-apply. Not clicked: the preset and rule messages for a card without a menu switch.

## 0.1.10 (2026-12-23)

- Component Tweak: a collider with Global Collision set to "Other" is no longer listed as unused, so Clean does not offer to remove it. No saved-data change.
- Texture Extractor: saved masks now have Streaming Mipmaps on, so the VRChat SDK no longer shows an error for them. A mask made before gets it when you save it again (Replace this file). No saved-data change.
- Toggle Tweak: "Set all WD off" and "This layer WD off" (FX Layers) leave additive layers as they are, since these need Write Defaults on. The confirm text says how many. No saved-data change.

## 0.1.9 (2026-12-23)

- Toggle Tweak: **Make new files** (Settings, and the Check tab) lets an avatar without an FX controller, parameters or menu start: it makes only the missing ones as new, empty `TT_` files, and one Undo removes the links. No saved-data change.
- Toggle Tweak: the Check tab no longer says "it changes nothing" about options that differ only in their own clips. "Remove extras" on a card without rows says that these curves are all it does. No saved-data change.
- Toggle Tweak: when you rename or move the avatar's data folder, Toggle Tweak follows it instead of making the old folder again. No saved-data change.
- Toggle Tweak: menu pictures. Icon Maker also lists option 0 when the card has a button for it, a "More" button gets the icon of its card or menu (on a menu, an icon you set by hand stays), and 11 new symbols (music, volume, smile, light bulb, sliders, arrows and more). No saved-data change.
- Toggle Tweak: the Check tab (FX layers) says when a later layer writes the same value as a card and so wins over it. At most 6 lines, information only. No saved-data change.
- Toggle Tweak: PC and Quest on the Check tab also finds the other version through the SDK's Per-Platform Overrides, so it works before the first upload. No saved-data change.

## 0.1.8 (2026-12-23)

- Toggle Tweak: "Remove extras" on the Check tab leaves out cards without rows. Their own clips are all they do, so the button used to empty them and their switch did nothing. No saved-data change.
- Toggle Tweak: when another avatar in the open scenes uses the same menu, parameters or FX file (often the PC and Quest version), Settings shows a warning by Avatar Data that names the files and the avatar with the toggles. Clean up lists what that avatar still uses under "Other or unknown" instead of "This avatar", and its note names the avatar. The Check tab's Leftovers lines say it too. No saved-data change.

## 0.1.7 (2026-12-22)

- Toggle Tweak: the Check tab's "may never run" lines (FX layers) now also find a parameter that only a Parameter Driver on a state that can never run would switch on, as in some old gesture layers. Before, any driver counted, so such a layer got no line. A driver that only sets the start value again, or that a deleted layer left in the controller file, does not count. No saved-data change.

## 0.1.6 (2026-12-22)

- Toggle Tweak: toggles and menus that older VRCFury prefabs save in the old format (GoGo Loco and others) now show in the Tree Menu's "Added at build" list and in the overlap warnings. Read only; Import does not take them. No saved-data change.
- Toggle Tweak: the Check tab (FX layers) lists parameters that animations wait for but nothing on the avatar sets (a missing contact, a removed menu button), with how many states of which layer may never run. At most 6 lines, information only: an OSC app can still set them. No line when a VRCFury or Modular Avatar part cannot be read. No saved-data change.
- Toggle Tweak: `VRCFaceBlendH` and `VRCFaceBlendV` (16 sync bits together) can be unsynced or removed when nothing uses them and the avatar has its own FX controller; before, they were locked as built-in. A parameter that a VRCFury Full Controller brings in its parameter file, writes or reads is never offered for removal. "Animator only" no longer lists parameters that a PhysBone or contact sets. No saved-data change.
- Toggle Tweak: VRChat's face tracking parameters `UserFaceTracking` and `UserEyeTracking` count as built-in. Merge controller no longer renames them (a renamed copy never turned on), and "Animator only" no longer offers to add them for sync bits. No saved-data change.

## 0.1.5 (2026-12-21)

- All tools: far fewer tooltips. Status dots, red remove buttons, tabs, magnifiers, refresh, close, drag handles and buttons whose word already says it no longer show one. A tooltip now means there is something to know: why a control is greyed, what a badge letter means, what costs sync bits. Why a row is orange is now on the row's name. No saved-data change.
- All tools: red now only means "removes something". Component Tweak's Make N colliders and Texture Extractor's Merge all are green, and Clear missing is a normal button.
- Component Tweak: the Organize line shows "to move", "blocked" and "done" in the colours of the row dots.
- Texture Extractor: a shared texture says "(shared)" in its row.
- All tools: button names use one style, only the first word has a capital ("Apply all", "Use selection", "Copy selected textures"). A switch that is on (Copy or Move, Body colliders or Balance, Merge controller or Limit shapes) is blue everywhere, so green only means Apply or OK.
- Component Tweak: without an avatar, the second Change... button under the message is gone; the one in the bar above does the same.
- Toggle Tweak: the "no configuration errors found" box is gone; the box only shows when there is something to fix.
- Toggle Tweak: the Rules text says "Press Preview." (it named a button that does not exist); the Settings button "Move to ..." is no longer as wide as the window.
- Texture Extractor: a fast brush stroke in Select vertices (on the UV picture and in the Scene view) now paints a solid line instead of separate dots.
- No saved-data change.

## 0.1.4 (2026-12-21)

- Changelog cleanup: removed developer-only test notes from older entries and an internal plan reference from a code comment. No tool behaviour change.
- No saved-data change.

## 0.1.3 (2026-12-20)

- Update button: in every tool window it now sits in the header directly left of the "?" button (before, it came after Report), and it has a download icon. It still shows only when a newer version is out; the click works as before. No saved-data change.
- README and user guide: the install lines are marked as the latest update and link to the latest release page for notes and PDF guides. The user guide's two install lines (and its PDF) said st-1.0.0, a tag that does not exist yet, so copying them gave an install error; every release now keeps them on the newest tag. No change in the tools. No saved-data change.

## 0.1.2 (2026-12-20)

- Licence files: `LICENSE` and the package's `LICENSE.md` are the plain MIT text, so GitHub shows the licence as MIT (the notes on third-party parts and on the name and logo are in the README and `BRANDING.md`). `THIRD-PARTY-NOTICES.md` names Lucide and Feather with their licence texts, without a list of icons. No change in the tools. No saved-data change.
- Guide PDFs: the Note, Tip and Warning boxes show as coloured boxes with their icon again; the 0.1.1 PDFs (built on GitHub with a newer pandoc) showed them as a plain "Note" line. No change in the tools. No saved-data change.

## 0.1.1 (2026-12-20)

- Guide pages on GitHub: the icons, the Toggle Tweak demo GIF and the guide PDFs (on the Release of each version) now go out with the release; in 0.1.0 they were missing, so the README and the guides showed broken pictures and the PDF links led nowhere. No change in the tools. No saved-data change.

## 0.1.0 (2026-12-20)

- Component Tweak, Copy tab: the help text of Add-on prefabs says "a prop" instead of a product name. Comments in the code no longer name bought avatars, outfits or add-ons. No behaviour change.
- Package: `LICENSE.md` (MIT) is now inside the package; `package.json` author is "Sildar-lab" and has `"license": "MIT"`. `THIRD-PARTY-NOTICES.md` lists only the 3 Feather-derived icons that are in the package (crosshair, trash, x).
- Guide pages: README and the four pages in `docs/` (tt, ct, te, user-guide) are replaced by the new guide, with new pictures, `docs/images/icons/` (Lucide, with its LICENSE) and the PDF build (`.github/pdf/`, `guide-pdfs.yml`); `build/` is git-ignored.
- Texture Extractor has a new "Folders to skip" setting, and the default list now skips only Assets/_PoiyomiShaders. Users who want other folders skipped can add them there. Saved data: new preference with safe defaults; older settings load unchanged, nothing to re-apply.
- Texture Extractor, Mask tab, Select vertices window: Tiles X / Y (1 to 4, left of Grow) draw a tile grid with the tile names behind the wire, for UVs laid out over several tiles like the shaders' UV tile grids; changing it shows the whole grid. Display only, 1 x 1 at every open. No saved-data change.
- Texture Extractor, Mask tab, Select vertices window: a new Projected check next to Scene (shown while Scene is on). With it on, the Scene brush paints every surface of the mesh along the view ray, like Blender X-ray, not only the nearest one. Off = as before. No saved-data change.
- Texture Extractor, Mask tab: the cards are now Mask from Mesh, Adjust Texture, RGBA Maker (top to bottom); Adjust Texture and RGBA Maker start folded. No saved-data change.
- Texture Extractor, Mask tab: the Mask from Mesh card and the Select vertices window show their controls in the order you use them, with icons on the buttons (the window opens taller, Islands / Mirror / Scene and Paint pixels light up while on). No behaviour or saved-data change.
- Texture Extractor, Mask tab: while "White where" is Selection and no vertex is picked, the empty preview shows the three steps (Select vertices, check the mask, Create mask) instead of one line. No saved-data change.
- All three tools: a new "?" button left of Report in the window header opens the tool's guide on GitHub for your installed version. In Component Tweak the old header "?" (brings the closed help box back) is now called "Show help". No saved-data change.
- Toggle Tweak, Clean up window: the file rows no longer put the Show button over the details. The name column is as wide as the longest name, and the details show the kind and the folder under the Toggle Tweak folder ("Clip - Animations") instead of the whole path; the full path is in the tooltip. The window now stays open when scripts recompile (it closed before); click Scan again for the list. The Import Menu window stays open on a recompile too. No saved-data change.
- Toggle Tweak, light theme: the orange "Not used" label on a Radial or Puppet action row is darker and easier to read. Dark theme unchanged. No saved-data change.
- Toggle Tweak, Settings tab: the Avatar files card is 3 lines shorter. Its help text moved into the tooltip of Make TT copies (base layer, gestures and face tracking are kept as they are; the originals stay unchanged). No saved-data change.

- Toggle Tweak, Menus tab: the "+ Option" button of a Choice card sits beside the last option when that line has a free half, instead of on a line of its own. No saved-data change.

- Toggle Tweak, Menus tab: in a Choice card, the option values of a number row (blend shape, material number) show the name above its field, so six options fit on one line instead of wrapping 4 + 2 (about 11 px less per row, and the names are wider). Check box, color, material and transform rows are unchanged. No saved-data change.

## 0.0.8 (2026-12-18)

- The tools are now under the MIT licence (LICENSE); BRANDING.md says how the Sildar name and logo may be used.

- Toggle Tweak, Settings tab: shorter cards. "Create New Data Asset" is a New button next to Avatar Data, the "Avatar descriptor detected." line only shows when something is wrong, and Import Menu and Clean up share one Tools card. No saved-data change.
- Component Tweak: on the Body map the Ears extra is called "A. ears" (animal ears), so it is not mixed up with Elf ears. No saved-data change.
- Component Tweak: the four stat tiles are shorter (number and rank on one line); Toggle Tweak and Component Tweak windows have 4 px padding like Texture Extractor. No saved-data change.
- The Sildar logo (ST in a hexagon) now shows at the left of the title in the Toggle Tweak, Component Tweak and Texture Extractor windows. No saved-data change.
- Icon Maker: Save and the batch Make store an icon's recipe through one shared step; no behaviour change. No saved-data change.

## 0.0.7 (2026-12-18)

- Code comments only (Icon Maker): test notes no longer name private test projects; no behaviour change. No saved-data change.

## 0.0.6 (2026-12-18)

- Toggle Tweak Icon Maker: Pose "Idle" now shows the avatar's standing pose. It used the first clip of a locomotion blend tree (often the sprint), ignored a pose clip with only one frame, and on Modular Avatar outfits left the clothes behind while the body moved. Several icons made in one go (Make missing, Remake all) no longer show the pose of the icon before. No saved-data change.
- Component Tweak Copy tab: the Copy button works again when the tab's own avatar differs from the window's avatar (it stopped silently before its confirm dialog and nothing was copied). Contact Receivers and Contact Senders now have icons. No saved-data change.
- Toggle Tweak Menus tab: in a narrow window the icon fields of Choice options shrink so the two option columns no longer run into each other (the camera and remove buttons stay in their cell). No saved-data change.
- Toggle Tweak Menus tab: in a narrow window the icon field on a menu card shrinks and the camera button stays inside its row (it no longer overlaps "Slots"). No saved-data change.
- Toggle Tweak Menus tab: the two camera buttons (Icon batch in the search bar, Icon Maker next to each icon field) are now the same square size as the "+" button beside them, with an even gap. No saved-data change.
- Toggle Tweak Icon Maker (new): a camera button next to every icon field makes the icon from a photo of the avatar's own parts on a hidden studio copy (Part, Setting and Range shots, focus, angle, pose, light), styled in layers (colour, frame, outline, arrow, movement lines, Lucide symbol, text, badge, Off copy), saved as a 256 px PNG in the avatar's Icons folder with its recipe. Style presets keep a look under a name. The camera button in the Menus search bar opens Icon batch: Make missing fills every empty icon field, Remake all redoes only the icons the maker made (a picture you put there yourself is never touched). Saved in the avatar's Icons folder as IconRecipes.asset; no change to existing saved data.
- Toggle Tweak Icon Maker: Source Picture restyles an existing icon (such as the creator's) with the same layers and presets in place of a studio shot; the original picture is kept for Remake all and never changed. Idea from Haï~'s IconGen (MIT), our own code. Adds two fields to saved recipes; older recipes open as before.
- Toggle Tweak Icon Maker: dragging the camera in the preview is smooth again, and the window resizes: a smaller minimum size, the preview grows and shrinks with the window (sharp at large sizes), no empty gap under Layers (the layer settings area only keeps its room while a layer is selected). The outline around the photo now shows in the preview at the width the saved icon has. No saved-data change.
- Toggle Tweak Icon batch: a new Restyle pictures button makes a new icon from every picture you or the creator put in an icon field, in the chosen preset's look (a preset is needed). The picture itself is never changed; Drop puts it back, also after a Redo. Adds no new saved fields.
- Toggle Tweak Icon Maker: the Photo layer has a Shape (None, Circle, Rounded, Square) that cuts the photo to that shape, and Shadow under, a soft dark shadow under it. Both are off by default, so older icons look the same. Adds two fields to saved recipes; older recipes open as before. A new icon now starts in the Idle pose (icons you already made keep their pose).
- Toggle Tweak Icon Maker: a new layer, Picture (corner), puts any picture you pick (a logo, another icon) small in one corner of the icon: about 40 % wide, Bottom right by default, and you can pick another corner or drag it. The picture itself is never changed. Adds two fields to saved recipes; older recipes open as before.
- Toggle Tweak Icon Maker: in the Photo settings, rows that do nothing right now are greyed (Tint while Tint amount is 0, Silhouette color while Silhouette is off, Outline color and Outline soft while Outline is 0); Tint amount now comes before Tint. The check boxes line up with the sliders and color fields. Changing the Size of a Picture (corner) layer keeps it in its corner. No saved-data change.
- Toggle Tweak Icon Maker: turning, moving and zooming the camera in the preview now follows the mouse with no lag: while you drag, the preview shows the live camera view (without the layers), and the finished picture with its layers comes back a moment after you stop. No saved-data change.
- Toggle Tweak Icon Maker: calmer window. Parts and Layers are cards (Parts folded at first), every layer setting has a reset button back to its default, the labels share one width and the settings no longer sit under the scroll bar. The big preview shows the saved square with a frame and a dark veil outside it, the small picture is labelled 64 px, and a grey hint under the bar says when Kind Part can not show the toggle's UV Tile Discard or dissolve effects (they show with Kind Setting). No saved-data change.
- Report button in the header of Toggle Tweak, Component Tweak and Texture Extractor: opens a prefilled GitHub issue form (tool, version, Unity and VRChat SDK version). No data is sent by the tool itself; you review the form and submit it yourself.
- Comment and notice cleanup only; no behaviour change. No saved-data change.
- Saved data: new fields for the Icon Maker (icon recipes and style presets, kept in a new IconRecipes.asset per avatar), with safe defaults; older Avatar Data loads unchanged, nothing to re-apply.

## 0.0.5 (2026-12-17)

- Texture Extractor Sync: copies look values between two lilToon Multi materials (any Multi variant, Multi to Multi only). After the copy, lilToon's own setup sets the target's shader keywords, inside the same Ctrl+Z step. If lilToon is missing, Multi targets are skipped with the line "N Multi without lilToon"; if the keyword step fails, the values are still copied and the result line warns.
- No saved-data change.

## 0.0.4 (2026-12-15)

- All tools: small, sharp Lucide icons. The Rescan buttons (Texture Extractor header, Toggle Tweak Import, the three Component Tweak refresh buttons) are one refresh icon with the old words in the tooltip. "Select from Scene", "Detect Avatar" and "Use Selection" get an icon in front of the word. Load..., Save..., Copy, Reset, Clear and Show get an icon too. The Lucide licence is in THIRD-PARTY-NOTICES.md.
- All tools: the red Remove buttons (Remove unused, Remove all, Remove Rules, Remove extras, the collider helper's Remove) are now a red trash icon with no word; the tooltip starts with the old text and count ("Remove unused (3)").
- Component Tweak: rows that name a PhysBone, a collider, a mesh or an empty folder (Clean, Collider helper, Body colliders, Shapes) show a small type icon, so the names line up. The bone is now the Lucide bone.
- Texture Extractor: Cleaner cards show a material icon and a texture icon on each slot row. The Extract tab hides "Select all" and Icon size while the list is empty.
- Look fixes: Component Tweak Body colliders names no longer touch the Edit Mode button; the Transfer review notes are grey (not warning colour) and its "Not found" title is white; Toggle Tweak icon fields are wider (110 px); Texture Extractor Mask texture fields end with "..." when narrow, the Sync target list is taller, and the Log result text starts at the same place on every row.
- No saved-data change.

## 0.0.3 (2026-12-15)

- Component Tweak: the Shapes tab no longer errors on a deleted or swapped mesh, the search waits a quarter second while you type, and the list refreshes after a mesh swap or delete. Undo in Component Tweak keeps the scroll position and the result lines. Texture Extractor: Undo keeps the Identical scan when the list is unchanged.
- Toggle Tweak: the Check tab "Remove extras" dialog, when only imported cards have clip extras, now says so and has the buttons "Remove imported (N)" / "Cancel" (it read "Remove 0 clip extras from 0 cards?"). Texture Extractor: Clear on the material list asks first when it would take out two or more materials; "can not" is "cannot" in the Replace dialog.
- Internal cleanup, no user change: Texture Extractor now uses the shared update check, Update button, action log, styles and window frame from `Core` instead of its own copies; its update dialog uses the same title and text as the other tools. The Collapse All / Expand All icon button and the empty-state line live once in `Core`. Action log warnings in the Console now start with "Sildar Tools:".
- Internal cleanup, no user change: Texture Extractor's buttons (icon, fold, ping, small remove), header, tabs, empty state and closable help box are the `Core` ones too; `TeUi` keeps only thin wrappers for its element names and its grey.
- All tools: counts read correctly for one and for many ("1 PhysBone", "2 PhysBones"), with no "(s)" in Component Tweak and Texture Extractor texts; one shared helper builds them.
- All tools: every small remove button (the x) is red with a white icon, and the text remove buttons (Component Tweak group remove, Texture Extractor "Replace this file", Toggle Tweak Check "Remove", "Remove unused", "Remove Rules") are red too.
- Toggle Tweak: the Check tab unlock / mark / lock dialog buttons are now "Fix this one", "Fix all N" and "Unlock and mark" (they read "This one", "All N", "Do it").
- All tools: one wording for the undo hint ("Ctrl+Z undoes it."); Texture Extractor said "reverts" and Toggle Tweak said "works" in places.
- Component Tweak: the colours of a differing blendshape row (Shapes tab) follow the window's orange and warning text colours.
- No saved-data change.

## 0.0.1 (2026-12-15)

- Toggle Tweak, Component Tweak and Texture Extractor are one package now (folders `TT`, `CT`, `TE`, shared `Core`). No saved-data change.
- Update check: Toggle Tweak and Component Tweak look for tags `st-x.y.z` of this package; one click updates the whole package. Old `tt-` / `ct-` installs do not update to it by themselves. The Texture Extractor Update button looks for the same `st-` tags.
- Also in this first release: the changes listed as Unreleased under Toggle Tweak, Component Tweak and Texture Extractor below (slider points, "Also in the clip", Check tab warnings, Shapes search fix, TE button colour).

## Toggle Tweak history

### Unreleased
- Import Menu: a slider that plays one clip by Motion Time and has several key positions (creator avatar Breast: 3, Ear_Type: 5 looks) now imports every position as its own point of the Radial, not only the clip start and end. A clip with more than 8 positions is a smooth motion and is still read as start and end. No saved-data change.
- Check tab, FX layers: a warning for a slider card imported before that change, while the creator's Motion Time layer is still in the FX and its clip has more key positions than the card holds ("re-import the slider"). No saved-data change.
- Import Menu: a fade of a quarter second or less that then holds its last value for a moment (for example 0 at 0 s, 1 at 0.17 s, 1 at 0.33 s, as in a creator avatar's Rim_Shade on the AFK Neko meshes) is now read as a quick fade and gets a normal On / Off row. Before, the held key made it look like a slow fade, so the curve was kept as is in both the On and Off clips and Off ended on the On value. No saved-data change.
- Import Menu: a Motion Time slider whose clip switches a component or an object on or off between two looks (creator avatar Breast: the Breast PhysBones) now gets a point before and after that switch, so the PhysBone is turned off at the same slider value as in the creator's clip, not only at the next look. Breast now imports with 5 points, not 3. Cards imported before need a re-import (the Check tab warning tells which). No saved-data change.
- Cards: "Clip extras (n)" is now "Also in the clip (n)". It is open by default (no "Show" button, no limit of 3), with a fold arrow left of the title that closes it to the title row (this session only). On a Radial the values read in slider order with the step as a percent ("Off 0 / 33% 1 / 50% 1 / On 1") instead of the step's file name. The line for curves with the same value in every state now names the first two and their value. No saved-data change.

### 0.53.0 (2026-12-14)
- Check tab and Menus tab: a locked material whose property is not marked as Animated is no longer a warning when a clip of the FX controller already animates that property (it works in game, seen in Play mode). Those rows are counted in one Info line in the Check tab's Validation section, and the row icons and Menus-tab warnings for them are gone. Clips that exist only in Modular Avatar merge animators are not seen before build, so such a row still shows the warning. When the warning still shows (no clip animates it), it no longer says the toggle does nothing in game: it says the upload may mark it by itself, and that 'Unlock, mark, lock' is for when the toggle changes nothing in game.
- Check tab, Copy report: a line that repeats word for word (for example the same locked-material warning on several toggles) is listed once with its count, "(x3)". The Check list in the window still shows every line, so each one opens its own toggle.
- Apply: a menu file that could not be renamed because the new name was taken (a file made moments before, not yet known to Unity) now gets the next free name ("Toggles 3") instead of a warning.
- Import Menu: a menu with controls but nothing Toggle Tweak can import (an add-on's own menu, for example GoGo Loco) is left out and stays in the menu copy, so it still opens there. A control named with spaces only reads as "(no name)", so Apply All no longer stops on a blank menu name. A menu with no control at all is imported as before.
- Check tab: a warning when the avatar's FX controller, Expression Parameters or Menu (or the menu a TT_ copy was made from) is Modular Avatar / NDMF build output (Assets/ZZZ_GeneratedAssets). Toggle Tweak only sees what is in that output, so toggles that Modular Avatar or VRCFury still apply at upload cannot be imported. No saved-data change.
- Make TT copies: the FX copy now owns its whole layer graph (state machines, states, transitions, Direct Blend Tree blend trees, behaviours). Before, an avatar built by NDMF / Modular Avatar (Assets/ZZZ_GeneratedAssets) kept most of those in other files, so Apply All (the take-over of a creator's toggle) edited the creator's ORIGINAL files and broke the avatar's own toggles. A TT_ copy made by an older version gets its own graph before its first take-over. Animation clips stay shared (Toggle Tweak does not write them). No saved-data change.
- Import Menu, "Avatar menu": a TT_ menu copy now leads to the right menu when its source file holds many menus (NDMF / Modular Avatar output). Before it opened the first menu of that file. A copy made by an older version still opens that first menu: use Rescan with the menu picked by hand, or make the copy again.
- Apply: a toggle whose Animator parameter is a Float in the FX controller (a creator's Direct Blend Tree weight that stays) now tests it against 0.5 instead of If / IfNot, which never fire on a Float and made the toggle do nothing in play (Unity: "not compatible with condition type"). When the avatar already pairs that parameter with a Bool Expression parameter, Reapply now shows a warning instead of refusing with "already used with another type". A Float with no Bool Expression parameter is still refused. If the Float later becomes a Bool, the conditions go back to If / IfNot. No saved-data change.
- Settings, Make TT copies: when the avatar's FX controller is one of several controllers in the same file (VRCFury / NDMF build output), the avatar now gets the copy of that controller. Before, it got the first controller of the file, an empty one, and lost its base, gesture and creator layers. No saved-data change.
- Code comments only: two test comments say that the plan files they name were deleted. Nothing changes in the window. No saved-data change.
- No saved-data change.

### 0.52.2 (2026-12-04)
- Animation tab, Add clip: picking a card's own clip on a card with no rows now says to pick the creator's original clip to get rows, instead of only "This is the card's own clip". No saved-data change.
- Choice card: "+ Option" moved under the option list, on its own line, next to what it adds to. "Per-option rows" (shown only for older cards) took its place on the Type row, right of Default. No saved-data change.
- Choice card: option 0 now has its own line. Its Button, Writes nothing and icon field overlapped option 1 when two options shared a line. No saved-data change.
- Rules tab: the option popup of a Choice in slot A now lists option 0 as "(default, can't trigger)" instead of hiding it. Picking it keeps the option you had, since option 0 is on when the avatar loads and would fire the rule at once. No saved-data change.

### 0.52.1 (2026-12-03)
- Bottom bar: renaming the avatar in the Hierarchy now shows the new name right away (it kept the old one until the avatar was picked again). The avatar keeps its Avatar Data after a rename, as before. No saved-data change.
- Tree Menu tab, "Added at build" list: each row's magnifier moved from right after the name to the far right edge, after the status dot, like the toggle list above. No saved-data change.
- Import Menu: a fade of 0.25 s or less in the creator's clip (creator avatar costumes, body shapes, Rim_Shade: 0 to 1 over 0.17 s) is read as a normal On / Off row, with Off at the fade's start, instead of an empty card or a control kept as is. Longer fades (a dissolve) stay in the clip. No saved-data change.

### 0.52.0 (2026-12-03)
- Add many > Components: the list is a tree like the Hierarchy (child objects under their parents, group boxes [x] / [ ] / [-]). The pick windows open bigger (560 wide, 85% of the editor height; the saved size is reset once).
- Rules: a Link or Requires rule can use a Choice card. A Choice in slot A fires when it is set to the option you pick in the small popup next to it (not option 0); a Choice as a Link target is set to the option you pick; a Choice as a Requires target is set back to option 0. Exclusive rules stay Bool-only. Renumbering a Choice keeps the rule options in step.
- Menus tab: a new toggle made from a selected object is named after the object only, without the " Toggle" suffix.
- Saved data: rules gain a list "slotOptions", with safe defaults; older Avatar Data loads and builds unchanged, nothing to re-apply.

### 0.51.0 (2026-12-03)
- Eyes setup, Blink: a switch "Use clip / Make from shapes". Make from shapes builds the looping blink clip for you from the eyelid blend shapes you pick (name, "..." picker, value, "+ Shape"), with "Blink every (s)" (4.0) and "Eyes closed for (s)" (0.1). No .anim file needed; the original files are never changed. With a creator blink layer found the switch starts on Use clip.
- No saved-data change.

### 0.50.0 (2026-12-03)
- Eyes setup, Reactions: each blend shape row of a Create clip has a '...' button next to the name. It opens the same BlendShape picker as a toggle card (search and groups) with the shapes of the avatar's meshes, so you pick the shape instead of typing it. Typing still works. The face mesh's shapes (the avatar's viseme mesh) come first in their own open section; the other meshes' shapes are in a folded "Other meshes" section. No saved-data change.

### 0.49.0 (2026-12-03)
- Import Menu: a Toggle or Radial whose FX layer changes nothing Toggle Tweak can show as a row (it may only trigger other layers) is no longer imported as an empty card. It is kept as is in the menu copy, so the creator's layer keeps working. Before, Apply took that layer over and the control stopped working.
- Eyes setup, Add receiver: the new contact receiver allows Self and Others and is no longer Local Only, so other players see the reaction and you can trigger it yourself. Receivers already on the avatar are not changed. No saved-data change.
- Eyes setup, Add receiver: the receiver now sits where a hand or finger really touches it, not at the middle of the head. Headpat is a capsule on top of the head (Hand), each eye poke a small sphere just in front of that eye (Finger), sized to the avatar by its eye distance and correct on rotated bones. They go under a "Contacts" object at the avatar root, with Proximity (Float) parameters `Contacts/HeadPat`, `Contacts/EyePokeL`, `Contacts/EyePokeR`. An eye poke needs the avatar's eye bone; headpat still works without it. No saved-data change.
- Import Menu: a control kept as is whose parameter is missing from the avatar parameters no longer says "Apply creates it" (Apply never adds the parameter of a control it does not take over). It now says the control does nothing in game until you add the parameter in the Parameters tab. No saved-data change.
- No saved-data change.

### 0.48.0 (2026-12-02)
- New: Eyes setup, Reactions: an "Add receiver" button when a reaction has no receiver. It adds a VRC Contact Receiver on the Head bone (Bool parameter named like the reaction, standard tags, Local Only; one Undo), and the row picks it right away.
- Import Menu: "Avatar menu" now reads the creator's menu when the avatar uses a TT_ copy, not the copy.
- Eyes setup: when a blink can not be replaced because it sits in another kind of layer, the message names it (the base layer, a VRChat layer, a gesture layer, a face tracking layer).
- The action log lists an Apply's result before the window refreshes, so the lines show in the right order.
- A failed FX backup no longer leaves an empty backup folder behind. New Avatar Data starts at the current data version, so it never runs an upgrade.
- Fixed: after Ctrl+Z of an Apply, the next Apply All (or "Apply before build", which then stopped the upload) failed once with "Could not save a backup of the FX controller". No saved-data change.
- Make TT copies: a creator layer that only pauses while face tracking is on (for example a Blink that stops for eye tracking) is no longer counted as face tracking, so unchecking "Face tracking" keeps it, and Eyes setup can replace that blink. Face tracking layers (FT/v2/..., Face_Tracking) are still left out as before. No saved-data change.
- No saved-data change.

### 0.47.0 (2026-12-02)
- Eyes setup: when your avatar's own blink can not be replaced, the Blink part shows one box that says so (and that Reactions still work) instead of the intro, the Found text, the animation field, the gesture rows and a greyed Build. An older blink card still shows its Convert row. No saved-data change.
- Eyes setup: Blink and Reactions now end the same way: a bold "Menu place" title and the Menu picker as the last row above the Build button.
- Eyes setup: a reaction that starts unchecked says why under its name ("Two receivers fit: tick it and pick one.", "No receiver found for it.", "Not in the Reactions card."). No saved-data change.
- Tests only: Choice cards with "Submenu" unchecked now have tests for what Apply puts in the menu (one button per option), for switching Submenu on and off, and for Remove. No change in the tool. No saved-data change.
- No saved-data change.

### 0.46.0 (2026-12-02)
- Eyes setup: click a gesture name in "Reset blink on gestures" or "Eyes change on gestures" to see on the avatar what that gesture does to the face (blend shapes only, the clicked hand only); click it again, or close the window, to put the face back. The box still ticks on its own. A grey name has nothing to show (hover says why). A tick no longer rebuilds the whole window. Nothing is saved. No saved-data change.
- Modular Avatar: parameters of a Merge Animator controller now count as used at build, so the Parameters tab no longer calls them unused and "Remove unused" / Clean up never offer them. If a Merge Animator can not be read, nothing is listed as unused and the Check tab says why. No saved-data change.
- Tree Menu: a Modular Avatar Menu Installer and a Menu Item of type SubMenu (menu asset) show as one read-only row with a ping button, like a VRCFury Full Controller. No saved-data change.
- FX Layers: a new fold "Added at build by Modular Avatar" under the layer list lists the Merge Animator controllers that merge into the picked layer (add-on, layer count, "match avatar WD") with their layers, a ping button and Open in Animator. The Check tab counts those layers in its Write Defaults lines (not those with Match avatar WD). No saved-data change.
- FX Layers: "Merge controller" and "Limit shapes" are now one switch in the layer picker row: the open panel's button is green, only one panel is open at a time, and a click on the green button closes it. The list card is now called "My Layers (17) · 42 states". No saved-data change.
- Parameters: the Sync budget, Parameters and Animator only cards are now one "Parameters (9) · 23 / 256 bits" card: the budget bar, then the owner chips on the Search row, then the list. The rows alternate grey and dark (the same shades as FX Layers), a selected row is tinted blue, and Animator only is a fold at the bottom of the list with "Add all" at the right of its bar. No saved-data change.
- Parameters: the sync budget bar under the card title now fills: one part per owner in its color (orange when over the limit). It was always drawn empty. The ping button (magnifier) now sits right of "Open Inspector". No saved-data change.
- No saved-data change.

### 0.45.1 (2026-12-01)
- Light Editor theme: the striped rows of FX Layers and Limit shapes use a lighter grey, and orange / green text is a little darker, so warnings like "no motion" and the "TT card" owner read clearly on every row and in an opened row's details. The dark theme is unchanged. No saved-data change.

### 0.45.0 (2026-12-01)
- FX Layers: the totals, Write Defaults and Layers cards are now one "Layers (17) · 42 states" card: owner chips, then a Write Defaults line with a dot (green when every layer is set the same way, orange when layers differ or mix; yellow with VRCFury), the Set all buttons, then search and the list. Only the rows scroll. No saved-data change.
- FX Layers: each layer row has a thin bar in its owner color (green Toggle Tweak, blue DBT, grey creator) and the rows alternate two shades; an opened row's chips, warnings and states sit in an indented box with the same bar, so you can see where a layer ends. No saved-data change.
- FX Layers: a creator layer with no states named like "-----Body-----" now shows as a divider line with its name (in Layer order), and no longer counts as flagged ("no states; weight 0"), in the Flagged chip and the Check tab too. A divider that shares its name with another layer stays a normal flagged row. Its trash button still removes it from the TT_ FX copy. No saved-data change.

### 0.44.0 (2026-12-01)
- Limit shapes: the panel now shows the limits the FX has: limited shapes open ticked with their max, carry a green "● 60" tag, the panel says how many are applied ("Applied: 2 shapes limited on this mesh.") and each group header counts them ("16 shapes, 1 limited"). Apply keeps the limits you did not change instead of dropping them. Collapse All / Expand All arrows sit left of "Mesh". No saved-data change.
- Limit shapes: a shape that a Toggle Tweak card (or the DBT, a preset or a rule layer) also sets shows an orange "+N cards" tag on its row; its tooltip names those layers. Those clips are never limited, so a card can still push the shape past the max: change its value in the Menus tab. No saved-data change.
- Limit shapes: every group header is now the same black bar with white text (no color per group), so it stands apart from the striped rows, and the panel's help is one short line (the descriptor-blink line explains itself on hover; the max formula is in the Apply tooltip). Shorter tooltips on Reapply all, the card's On / Off swap, the Import Show filter and the Animator only section. No saved-data change.

### 0.43.0 (2026-11-30)
- Limit shapes: the blend shapes are now grouped by the first part of their name (Mouth, Eyelid, ...; names with no shared part go in "Other shapes"), each group folds and has a box that ticks all its shapes, and the list scrolls inside the panel (all shapes listed, no 80-shape cap). A new max starts at 100 instead of 67. No saved-data change.
- Limit shapes: a search field on the Mesh row shows only the shapes whose name has the text (groups with a match open, the group box ticks only the matching shapes, "3 of 59 shapes"); each group header has its own color (stripe, tint, name) and a colored line above it. The shape rows alternate grey and dark grey, so a long list reads row by row (also while searching). No saved-data change.

### 0.42.0 (2026-11-30)
- New: "Limit shapes..." in the FX Layers tab (TT_ FX copy only). Pick a mesh, tick blend shapes (for example the eyelid ones) and give each a max in percent; Apply (asks first) makes a TT_ copy of every FX clip that goes over a limit, with that shape scaled by max/100, and points the FX at it. The creator's clips are never changed; a new max scales from the original again, not twice. "Undo limits" points the FX back at the original clips; Ctrl+Z undoes an Apply. One mesh per Apply. The descriptor's own eyelid blink, and a blink card from Eyes setup, can not be capped by clips (the panel says so). No saved-data change.

### 0.41.0 (2026-11-30)
- New: an Update button in the window header when GitHub has a newer Toggle Tweak release than the installed one (projects that use the GitHub URL; never for a local folder). One click asks first (Update / Cancel / What's new), then Package Manager installs the new tag. Checked once a day, silent when offline. New menu Tools > Sildar > Check for updates checks all three tools now. No saved-data change.

### 0.40.3 (2026-11-29)
- Fix: on an object with no renderer, changing an action's type to Material no longer sets the renderer type to MeshRenderer (it keeps SkinnedMeshRenderer, as when the card was made), and the Apply plan no longer names a MeshRenderer that is not there. No saved-data change.
- Internal cleanup, nothing changes in the window: the Clean up file scan, Apply All / Apply Menu and the preset row are split into short named steps (same checks, same dialogs, same order), and the pick-list row builders have their own file (code moved unchanged). No saved-data change.

### 0.40.2 (2026-11-28)
- Internal cleanup, nothing changes in the window: the Apply step of a Toggle card is split into short named steps (Undo objects, clips, animator side, mark applied; same order, same Undo step), and the material scan keeps only the missing-material list the Check tab reads (the unused usage list is gone). No saved-data change.

### 0.40.1 (2026-11-28)
- Internal cleanup, nothing changes in the window: the nested Build plan and Remove step classes of a Toggle card each have their own file (code moved unchanged), and two more unused fields of the Eyes setup Reactions finder are gone. No saved-data change.

### 0.40.0 (2026-11-28)
- Fold arrows have a new look: no grey square, a bigger triangle (right = folded, down = open) that turns light blue under the mouse. The Collapse All / Expand All pair uses the same flat triangles and sits closer together. No saved-data change.
- Right-edge buttons on cards: a preset card's Apply sits with its dot, icon and remove button, a Rule card's "+" sits next to its remove button, and a Check section's button (for example Remove extras) sits at the right. A preset card's Preview button is on the Parameter line. The two add-many buttons (menu bar and card) show the Hierarchy icon, and a preset's "+ Row" button shows a list icon between "+" and "Row". No saved-data change.
- More bars keep the name at the left and their controls at the right edge: the Tree Menu "Root menu" bar, the Animation tab (root bar, menu bars, toggle rows with clip count / Add clip / Go to toggle, clip rows with Open / Show), the "Added at build" bar and the Rules header (Preview, Apply Rules, Remove Rules, + Rule). A preset's info text in the Animation tab stays after its name. No saved-data change.
- Tree Menu tab: on a menu bar the slots count, the magnifier and the red remove button sit at the right edge; on a toggle row the "?" warning, status dot, +R and magnifier sit at the right edge (the name and the DBT / Layer chip stay on the left). Menus tab: the "+", list button and slots of the main menu bar sit at the right edge. No saved-data change.
- Internal cleanup, nothing changes in the window: the Scene preview of a Toggle card builds its clip with the same code as the Choice / Radial / preset previews (was a second copy), the Menus list code has its own file, and two unused helpers of the Eyes setup Reactions finder are gone. No saved-data change.
- Internal cleanup, nothing changes in the window: the long Build plan and Remove steps of a Toggle card are each split into short named steps (same plan lines, same files, same Undo step). No saved-data change.

### 0.39.1 (2026-11-28)
- Internal only, nothing changes in the window: new tests for "Off (other on)" (Exclusive cards that share a property), "Fill from FX" and the VRCFury / Modular Avatar import; two large code files split up (code moved unchanged). No saved-data change.

### 0.39.0 (2026-11-27)
- Apply All and Reapply all also apply pending Rules, in the same confirm ("Rules: N new layers ...") and the same Undo step (one Ctrl+Z takes back cards and rules). Rules with a problem are left out and the result says "Rules not applied: <problem> (see Rules > Preview)"; the cards are still applied. With only rules pending, Apply All no longer says "Everything is already applied". The "Apply Rules now?" question and the Settings box "Ask to apply rules after Apply All" are gone. No saved-data change.
- "Remove extras" moved from the Menus tab bar to the Check tab: the "All Toggles" section shows "N clip extras on M cards (curves no row writes)" with a "Remove extras" button (same dialog, one Undo); no line when there are none. Imported cards are still left out of the count. No saved-data change.
- Settings: the "Materials (N)" box is gone (the Check tab still lists Material swap actions with an empty material). No saved-data change.
- "Fill actions from FX" moved from Settings to the Check tab: the "has no actions" line (or the first of them) has a "Fill from FX" button; it shows what it fills and asks first, Ctrl+Z restores the cards. Settings Import keeps only "Import Menu...". No saved-data change.
- "Eyes setup..." moved from Settings (Avatar files) to the main "+" menu, under Toggle / Preset / Menu; it is greyed out until the avatar and its Avatar Data are set. No saved-data change.
- Reapply all has its own name in Check > Recent actions and in the Undo menu ("Toggle Tweak: Reapply all"); before, it was written as "Apply All", so the two could not be told apart. No saved-data change.
- One rule for "unused Expression Parameter": Clean up's "Expression Parameters that no menu or animator uses" now lists the same names as the Parameters tab "Remove unused (N)" (and the Check line count follows). A name an animator only declares, but no layer reads or drives, is now listed; names VRCFury / Modular Avatar add at build are no longer listed; gesture / face tracking names and TT_Weight (while the DBT layer exists) are never listed in either place. No saved-data change.

### 0.38.0 (2026-11-27)
- One name per idea: the avatar budget is "Sync budget" everywhere (Parameters bar, FX merge; the Settings status line no longer repeats it); Detect Avatar has one tooltip; the Check section is titled "Added at build (VRCFury / Modular Avatar)" like the Tree Menu; Parameters "Show asset" is the ping icon; Settings DBT is a "Combined DBT" check box and Sync DBT a status label (the action bar and Check line run the sync). Both "++" buttons are a list icon now (menu bars: one toggle card per picked item; in a card: one row per picked item), with the explanation in the tooltip; the "+" menu and the pick menus lose their "+" / "++" prefixes. No saved-data change.
- Component row: when an object has two component types with the same short name, the popup shows their full names, so either one can be picked (before, the menu showed one entry and the second type could not be chosen). No saved-data change.
- Text changes only: check boxes are now "checked" / "unchecked" everywhere, not "ticked" / "unticked" (Eyes setup, Make copies, FX merge, Clean up, Import, Choice values). No saved-data change.
- Text changes only: the cleaner window is called "Clean up" everywhere (Settings section and button, window title, FX Layers line button, Check leftovers lines, help texts; "Trash" stays the name of the folder); the Rules header button "Check" is now "Preview"; the action bar button "Update" is now "Reapply all"; the Choice check box "Keeps" is now "Writes nothing". No saved-data change.

### 0.37.0 (2026-11-27)
- Eyes setup: the Settings button "Blink setup" and its dialog are now "Eyes setup". Under the Blink part there is a Reactions part for headpat and eye poke: pick the contact receiver of each reaction, make its clip from a blend shape list or use your own .anim (with "Make editable copy"), keep or replace a creator layer that already reads the receiver, pick the menu place, then Build (or Update). The Blink part works as before. Ctrl+Z undoes a Build. Each reaction has a Preview button that shows its blend shapes on the avatar in the Scene view (nothing is saved; Build, closing the window or another preview resets it).
- "Eyes change on gestures" ticks (starting from the gestures picked for the blink): while a ticked gesture is held no pat or poke starts and one in progress ends, so a gesture that closes the eyes keeps them closed.
- The Reactions card in the Menus tab never shows "The toggle has no actions" and its clips are not offered as "Clip extras" to remove (Remove extras used to empty them); if the reactions stopped working after that, open Eyes setup and press Update once to write them again. The Blink card's clips are protected from Remove extras the same way, and the Eyes setup window keeps its scroll position when you tick a gesture.
- Saved data: new fields for the Reactions card only, with safe defaults; older Avatar Data loads unchanged, nothing to re-apply.

### 0.36.1 (2026-11-26)
- Colours and buttons: the window's colours are named theme colours (grey hint texts follow the light / dark theme); empty states (no Avatar Data, no avatar, no descriptor, no parameters, nothing to clean, no or empty Trash folder, a default VRChat layer) are one grey line instead of an Info box; the small hand-built buttons (Rules "+" / "+R", "Show more rows", "Per-option rows", clip "Show" / "Remove all", Add clip, preset "+ Row" / menus, "<->", Blink Cancel / Update / Build) use the shared small button. New tooltips: Check line dots (level), "Show" and the line buttons, the Import button, Blink Cancel / Close. The sync budget says what to do when over the limit; the Tree Menu tooltip names the "Show Hidden" box. No saved-data change.
- ++ Materials "Add" with "Mark unmarked properties" makes a TT_ copy only of the materials that really get a mark; a material that needs none (lilToon, or already marked) keeps the creator material in its slots. No saved-data change.

### 0.36.0 (2026-11-26)
- Pick lists and buttons: the Parameters tab and Trash / Clean lists use the shared pick rows (box left of the name, one indent per level); "Group by menu" heads get a group box ([x] / [ ] / [-], shown rows only) and rows that can not be picked show a greyed box with the reason. MultiPick drops All / None next to group boxes, the Materials window its second "Clear selection". Buttons sit right after what they act on: Check section buttons after the title, Rules "+" after the type, Presets Apply after the name, External ping after the name, clip "Open" / "Show" after the file name; "Clean selected" sits left under the list. No saved-data change.

### 0.35.0 (2026-11-26)
- Marks go on a TT_ copy: Check "Mark as Animated / Renamed", "Unlock, mark, lock" and ++ Materials "Mark unmarked properties on Add" make (or reuse) the avatar's TT_ copy of each material in the Duplicates folder, switch every slot of the avatar to it and mark the copy. The creator's .mat file is never changed. A log warning names TT cards and FX clips that put the creator material back. Undo takes back the slot switch; the new .mat stays.
- Parameters tab: the memory bar after Apply All counts a named puppet card once (8 bits), not once per axis; the unused-parameter hints scan PhysBones once per build; editing a Default value no longer eats the click that moved the focus (also on Enter). Clean refuses a controller under `Packages/` or not open for edit and says why (nothing is written). No saved-data change.
- Card rows: the component popup picks the entry you click when two components share a short name; picking "N: (missing)" in a swap slot changes nothing (it used to empty the Off material); the Radial card shows the "x" only after step buttons, not after Off / On; multi-pick keeps same-named sibling objects apart; the Materials window forgets its Poiyomi button cache when it opens. No saved-data change.
- Tree Menu: typing in Search or changing the filter no longer re-validates the whole project on every key. Small guards: removing a Choice option with empty data, the group menu step after the group was removed, and the Add clip window closed before its callback no longer throw; "Remove extras" turns grey again at 0. No saved-data change.
- Check tab: a second Show within 1.5 s keeps the row's real colour (it used to stay orange); a menu parameter fix that changes nothing now says "Nothing was changed" and writes a Warning to the log. The tab bar marks Menus when Parameters / FX Layers can not open (avatar gone, Avatar Data still loaded). The Import list scroll restore unregisters itself. The action log and Trash folder size reads write a console warning instead of failing silently. No saved-data change.
- Window state: after Undo the Check tab, "Use these" in the Fit budget dialog and the rule and card menu pickers act on the live data (never on old cards or rules); the Blink setup dialog greys Build with "Pick the blink animation." when its Animation field is cleared; the multi menu picker's group box only ticks the menus the search shows; menu and property pickers close after a script reload; FX Layers keeps an open row and the Swap clips panel on the same layer by name when a layer above is removed or merged (a removed layer's panel goes). No saved-data change.
- Presets: the "+ Row" button now sits at the bottom of the preset card, left of "Turn off menus", right under the rows it adds (it used to have its own row above Parameter). No saved-data change.
- Texts: the Clean window's leftovers title and help now name the Menus tab (no longer the old Toggles tab or removed buttons), and the Sync DBT hints point to the orange Sync DBT button at the top of the window. No saved-data change.
- Clean: removing leftovers is much faster in projects with many avatars (about 5 s less per Clean). A leftover clip that another controller still uses stays, also when only a blend tree, an override controller, or the base controller of an override (even one in the Trash folder) uses it. No saved-data change.
- Dialogs: every Toggle Tweak dialog now has the title "Toggle Tweak"; what the dialog is about moved into the first sentence of its text. No saved-data change.
- Trash folder "Restore" and Blink setup "Update" now ask first (Cancel changes nothing). The Restore question says Ctrl+Z does not undo file moves. No saved-data change.
- Settings: "Use creator's files" and "Make TT copies" switch the FX, Parameters and Menu as one Undo step, so one Ctrl+Z puts all three back. No saved-data change.
- No saved-data change.

### 0.34.0 (2026-11-26)
- Material property picker: an eyedropper button next to Search. Press it, then change a value in the Material inspector (drag a slider, type a number, pick a color) or click the Animated / Renamed marker of a property: Toggle Tweak takes that property as the pick and puts the material back as it was (values, keywords, render queue, tags; Ctrl+Z / Ctrl+Y leave it unchanged). Works in the material row and the Materials window (card, menu bar, Add window). A small "Eyedropper" window shows what to do and has Cancel; with several materials it has a "Select material" dropdown. A locked Poiyomi material must be unlocked first.
- Clean: the "Cleaning made N more items unused" rounds tick only this avatar's items; files that may belong to another avatar stay unticked and are named. The clean and all its rounds are one Undo step.
- Clip extras: the row "x" and the "same value in every state" "x" now ask first, like "Remove all", and keep a curve another card writes in a shared clip (they used to remove it for both cards).
- Clean: animations and behaviours on states inside sub-state machines that a synced layer overrides are no longer listed as unused (Clean used to remove them).
- Parameters tab: select-all and the bulk Saved / Synced buttons act only on the rows you see (not rows hidden by Search, an owner chip or a folded "Group by menu" group). The select-all box shows [x] / [ ] / [-], and cards with the same or no name no longer select together.
- Remove menu: when one part fails, the parts already removed are put back, so the avatar is never left half changed. Import Menu: an error during the import is undone and reported instead of leaving the import half done.
- ++ Materials and multi-pick: Enter in a Search or text field no longer runs Add and closes the window. "Mark unmarked properties on Add" marks nothing when Add finds no new row and saves only the materials it marked.
- Settings > Materials: a material deleted after Scan no longer throws an error on every redraw.
- Sync DBT and the Check tab: a DBT plan that fails is shown and written to the log (the Check tab used to look clean).
- Presets: the menu picker and the row target picker write into the current preset after Ctrl+Z (they used to write into an old copy).
- Menu full: "-->" moves the item shown last in the menu (also a preset), not the last toggle in the list.
- Colour swatches: each swatch is its own Undo step (On then Off within a second used to be one step).
- Drag and drop keeps the main menu bar's shade after a drop or a cancelled drag. The Blink setup window closes itself after a script reload instead of staying blank.
- No saved-data change.

### 0.33.2 (2026-11-25)
- Moving a layer (Vector Defaults layer, Make TT copies dropping layers) keeps the VRChat Layer Control indexes right: controls in `TT_` copies are shifted; a creator's original controller is never changed, a warning names it instead.
- Clean no longer edits a file that is not a `TT_` copy (Expression Parameters, FX layers, FX parameters, unused controller objects): it skips it and says so.
- Apply All reports and reverts a failure at the end of the batch (it was silent before); a failed batch no longer marks the next one.
- One "is this menu file in use" check for group menus, extra pages and Choice card menus: two groups with the same name, or a group named like a Choice card, no longer wipe each other's menu files.
- Import Menu uses the same check: an imported menu named like a Choice card's menu or page gets a `_Copy` name and never overwrites it.
- Moving a card or preset to another menu without a full Apply checks the target menu first (a full menu is refused with a message, nothing changes) and puts the menus back if anything fails; Apply All stops and undoes the batch when such a move fails. Inside Apply All each move now checks room itself, so a page filled by an earlier move in the same batch gives a "full" message.
- Apply and Remove curve no longer write into a read-only clip (package, model, locked): Apply says which clip and changes nothing, Remove curve skips it. Clips made by Apply are saved at once.
- Unlock, mark, lock of a shader material always locks the material again (one retry; an error names a material that stays unlocked), also when the unlock fails halfway.
- Sync DBT no longer moves a toggle or Choice card back to its own layer while another FX layer reads its parameter as a Float (Greater / Less, blend tree): it stays in the DBT and the message names those layers (the parameter used to become a Bool / Int and break them).
- Remove puts the shared "TT Vector Defaults" clip into its Undo step, so Ctrl+Z brings the curves back too.
- Parameters tab: changing an Other row's type (Bool / Int / Float) also changes the FX animator parameter of that name, in the same Undo step, and the dialog says so (they used to stop matching). A creator's original FX is never changed: the change is refused with a message.
- Import VRCFury / MA toggles: a Modular Avatar Menu Item inside another one keeps its own Object Toggles, Shape Changers and Material Setters (the parent took them and removed them); a VRCFury toggle with more than one clip keeps the curves of every clip in its On clip (only the first was kept).
- Apply preset stops before changing anything when the FX already has a layer of the preset's name with other states, or a parameter of its name that is not a Bool; the plan says which (it used to leave the layer, mark the preset applied, and keep a wrong-type parameter).
- A failed Apply that is undone no longer collapses its Undo group a second time.
- Clean keeps a leftover's clip when any animator or override controller in Assets/ still uses it (an avatar copy's `TT_` FX shares the original's clips), not only this avatar's FX.
- No saved-data change.

### 0.33.1 (2026-11-25)
- Apply All and Apply Menu are faster in big projects: the new files are imported once at the end instead of one by one (20 cards: about 4 s -> 1 s in a project with many assets).
- No saved-data change.

### 0.33.0 (2026-11-25)
- Import Menu window: Collapse / Expand all are now the two fold icons left of Search, like the other tabs. The All / None buttons are gone: tick a menu's group box to pick all of it, or a row's own box for one item.
- No saved-data change.

### 0.32.3 (2026-11-25)
- Option check boxes now sit right next to their text: FX Layers "Skip direct blend trees", Parameters "Group by menu" and the Animator only "Saved" / "Synced", Make TT copies "Face tracking" / "Creator layers" (FX merge rows look the same).
- No saved-data change.

### 0.32.2 (2026-11-25)
- Menus tab menu bar: the icon field moved up to line 1, next to "Slots"; it shares the free width evenly with the menu file field. The menu name always keeps room to show.
- Menus tab menu bar, line 2: the warning, status dot, Apply, "+" and "++" now sit on the right, with a small gap before the red remove button.
- Import Menu and Trash windows no longer go blank after a script reload, and a second click no longer opens a duplicate window.
- No saved-data change.

### 0.32.1 (2026-11-25)
- Puppet cards: changing a Puppet control's shape (TwoAxis / FourAxis, Freeform, Simple 1D) now removes the old parameters, trees and control cleanly instead of leaving them behind.
- Moving a menu control checks that the target menu has room, and the move no longer runs while the avatar is refreshing or a build hook is active.
- Upload no longer applies the pending changes first.
- Import window: the Import Menu list and the VRCFury / Modular Avatar rows use the shared pick row with group boxes; the Settings checks use the shared labeled check.
- No saved-data change.

### 0.32.0 (2026-11-25)
- Pick windows (Add GameObjects, BlendShapes, Components, New toggles): the name column is flexible again (it takes the free width; a long name ends in "...") and the detail text sits right-aligned at the row's end. The boxes still line up.
- Materials window name list: a ticked row is only bold now (no blue bar and tint); the hover tint stays.
- Menu picker (several menus): each menu group has a group box left of its name ([x] all, [-] some, [ ] none of the menus in it; a click on [ ] / [-] ticks all, on [x] unticks all). It does not fold the group.
- Trash window: the Trash folder, group and sub-group headers share one builder (same look and behaviour).
- No saved-data change.

### 0.31.0 (2026-11-24)
- New: Puppet cards. The new Type "Puppet" makes a TwoAxis or FourAxis Puppet menu control (Axes: 2 or 4) with its own Float parameters (X, Y or Up, Right, Down, Left), four labels with icons, and rows with one value per position (Center, Up, Right, Down, Left). Apply builds the FX layer, the parameters and the menu control; Remove, Clean, the Parameters tab, Apply All and Add clip know the card.
- FourAxis: Apply builds a Direct tree with a difference clip per direction, so the values of the directions add up. A row that needs a rotation curve (clip extras) is refused with a message that names the card.
- Import: a TwoAxis control of the creator (for example a creator avatar's `Eye Look`) becomes a Puppet card with its labels and its 5 clips as rows; Apply takes the creator's layer over (only in the TT_ copy; the creator's files are never changed). A FourAxis tree of another shape stays kept as is.
- Preview: a puppet card has a Preview button with a pad. Drag = X / Y on the avatar in the Scene view, release goes back to the centre (FourAxis: each side 0 to 1 from the centre). Exact at the 5 positions and on the axes. A real puppet keeps its value when it closes; the preview does not.
- A puppet card is not offered in presets and rules. Rows are Blend Shape, Material property and Transform (no GameObject, Component or Material swap).
- Menus tab: the help text at the bottom now names the red trash icon as the button that takes an item off the avatar (it still said red '-').
- Check boxes: the text sits left of its box ("Text [x]") everywhere: Clips, Show Hidden, Choice Button / Keeps, the option cells of Choice and Puppet rows, Blink gestures, the Materials window, and the list rows of Import Menu, Trash, Trash folders, the menu picker and the pick windows (the box follows the name).
- Fold arrows and Collapse All / Expand All have no tooltip anymore.
- Pick lists: every list (Trash, Trash folders, Multi pick, menu picker, Materials names) builds its rows with one helper, so the boxes are the same size (18 px) and line up under the name of their group. A group box shows [x] / [ ] / [-]; a click on [-] checks all.
- Trash: the All / None buttons on the group headers (Trash folder, This avatar, Other or unknown, each sub-group) are replaced by a group box. It works on the items you can see (a folded group is greyed) and never cleans.
- Trash: each level of the list is indented by one box, so a row's box sits under its group's name (it was 10 px too far left).
- Pick windows (Add GameObjects, BlendShapes, Components, New toggles): the names have one fixed column, so every box sits at the same place on every row and depth; a long name ends in "..." and shows in full on hover.
- An unticked box on a dark bar (Import Menu group rows such as VRCFury / Modular Avatar, section bars) has a brighter border, so it can be seen (new theme color `BarCheckBorder`).
- Fix: Import Menu kept the menu of the previous avatar after you switched Toggle Tweak to another avatar, and read it against the new one (Import would have added the other avatar's controls). The Menu field now belongs to its avatar and is empty for another one; press Avatar menu or drop a menu.
- Fix: Import read the Off values of a toggle whose idle state is an empty clip from the scene (a creator avatar's "Ear Accessory C" got 0 rows when the scene showed C). Off now takes the values of the always-on layers above it; a control with no row shows and counts as "No actions" with a note.
- Saved data: new kind value `Puppet` (3) and two new card fields (`puppetAxes`, `puppetParameters`). Old data loads unchanged; an older Toggle Tweak that opens a card with a puppet shows a wrong kind.

### 0.30.1 (2026-11-24)
- Settings (DBT, Materials) and Trash: Collapse / Expand All are first in their row, at the far left right above the list they fold.
- No saved-data change.

### 0.30.0 (2026-11-24)
- Fix: a DBT card that can no longer stay in the DBT (a preset sets it, or 'Turn off menus' covers it) and is missing a clip (a Choice option added after the last Apply, a deleted clip file) was stuck: Apply asked for Sync DBT and Sync DBT refused ("It has no clips."). Sync DBT now makes the missing clips and moves the card back to its own FX layer; then Apply works.
- When Sync DBT cannot move such a card back for another reason (a reserved parameter name, the Animator parameter missing or not a Float), the Apply error now says what blocks it instead of only "Press Sync DBT".
- Window layout: no title row on the tabs (the tab bar shows the name) and the tabs fit one row at the usual width. Buttons sit next to what they act on: Collapse / Expand All left of Search, Detect Avatar beside the Avatar field, the menu and row buttons right after their name (the status dot and the red remove button stay at the right edge).
- The Animation tab is now the "Clips" switch of the Tree Menu tab (same tree, same search, filter and Add clip...).
- No saved-data change.

### 0.29.1 (2026-11-20)
- Fix: dragging a toggle, radial, Choice card or preset to another menu (or changing its order) is now a menu change only. Apply, Apply Menu, Apply All and Apply before build move the control in the menu and sort the menus, without rebuilding the FX layer or the clips, so an FX problem can no longer block it. It works with Undo. The card and the menu bars still show "not applied" until you apply.
- A preset's own Apply button does the same for a moved preset.
- Fix: a card in the shared DBT layer that you move into a menu a "Turn off menus" preset covers now takes the normal Apply (it needs its own FX layer). Sync DBT also takes such a card when it is not applied; before, Apply said "press Sync DBT" and Sync DBT said "DBT is up to date".
- Apply before build: the log line also counts moved cards.
- Saved data: one new field on cards and presets (`menuMoved`, off by default). Old data loads as before; nothing needs to be re-applied.

### 0.29.0 (2026-11-19)
- New: Apply before build. When you press Build & Publish or Build & Test in the VRChat SDK, Toggle Tweak first applies everything that is not applied yet on the avatar you are building (cards, presets, new menus), like Apply All but without a confirm window. If something cannot be applied, or an error happens, the change is undone and the build is stopped with a list of what is wrong, so a half-applied avatar is never uploaded. An avatar with no Toggle Tweak data, and cards without actions, never block a build.
- Settings tab: the new checkbox "Apply before build" (on by default) switches it off.
- The `<->` (swap On and Off) button on a card no longer keeps keyboard focus after a click, so a later Space or Enter cannot swap that card again by accident.
- Apply All and Apply Menu now share their apply code with the build hook. They work as before.
- No saved-data change. The new setting is stored in the Unity editor settings of each person.

### 0.28.0 (2026-11-19)
- Menus tab and Tree Menu tab: the bars of menus and sub-menus are lighter with each level (a menu is the darkest, then each sub-menu level a step lighter), so the nesting is easy to see. In the Menus tab each bar also has a thin outline like the toggle cards.
- Material swap action row: the fields now show Off first, then On (like the value fields and the slider). Only the order on screen changed.
- Blink setup, Update: the button is never greyed out for a hand-edited layer or unchanged picks. It rebuilds the three states' transitions from the picks (a hand edit of those transitions is replaced). It is still refused when the layer, a state or the card is missing, or a gesture parameter has another type.
- The action bar's Reapply button is now called Update (same action).
- Blink setup: the gesture pause is now a reset. The blink never stops: while a picked gesture is held the layer keeps playing the blink loop, and when a picked gesture starts or ends the eyelids go to open for one frame and the blink starts again, so nothing stays stuck after a gesture swap. The row is now "Reset blink on gestures".
- Limit: a swap from one picked gesture straight to another has no reset frame (the blink just keeps running).
- A Blink card built with 0.25.0 or later keeps its old empty Idle state until you Remove it and set the blink up again (Update refuses it as "changed by hand").
- No saved-data change.

### 0.27.1 (2026-11-19)
- Fixed a lost first click. If you typed in a card (a name, a value) without pressing Enter and then clicked a menu's or a preset's Apply, the edit was saved but the click did nothing, and you had to click again. Now one click works. The same goes for any button in the list right after renaming a menu.
- No saved-data change.

### 0.27.0 (2026-11-19)
- The Refresh button in the action bar is now Reapply: it applies every toggle and preset again, also the ones already applied (one confirm window, one Ctrl+Z step).
- Edits made outside Toggle Tweak are noticed. Say you delete a TT layer in the Animator window, empty its states, or remove its parameter or menu control. The card's dot now turns orange within a second and the bar shows "not applied". Apply All builds the missing part again. Before, the card stayed green with "All applied".
- Blink setup: Toggle Tweak's own layers are no longer taken for the creator's blink layer.
- Blink setup: Build next to an older blink card that loops the same shapes is refused and points to Convert.
- Blink setup: Convert of a card in the combined DBT is refused.
- Blink setup: Convert also removes the old card's own parameter.
- Blink setup: a still pose with Loop Time on no longer counts as a blink loop.
- Blink setup: clips left by an undone Build are reused.
- Blink setup: Build and Convert are refused up front when the picked menu is full. Before, Apply stopped halfway and the Build was undone.
- Clips that hold one value now write one key per curve instead of two equal keys. The Blink setup's Off clip keeps its two keys.
- No saved-data change.

### 0.26.1 (2026-11-18)
- Blink setup, Convert: when the FX copy still has the creator's blink layer next to the old card, Convert now stops and changes nothing (before, it left two blink layers and the creator's Bool behind). The message says to Remove the old card first; Blink setup then replaces the creator's layer.
- No saved-data change.

### 0.26.0 (2026-11-18)
- Parameters tab: FX parameters that no layer reads (and that are not Expression Parameters) now show at the bottom of the list with a yellow mark, "FX only" as owner and a red trash button. Click the trash, confirm, and the parameter leaves the FX controller (one Ctrl+Z step). The search box filters them by name. They cost no sync bits. They are the same ones the Trash window's Clean scan lists.
- Blink setup dialog: ticking a gesture or changing a field no longer scrolls the dialog back to the top.
- Blink setup dialog: Ctrl+Z / Ctrl+Y while it is open updates the ticks to the saved picks and removes the old "Done" list.
- No saved-data change.

### 0.25.0 (2026-11-18)
- Blink setup: pause the blink while a picked hand gesture is held. A new row "Pause blink during gestures" has a Left hand and a Right hand list (Fist, Open, Point, Victory, Rock, Gun, Thumbs up). While a picked gesture is held the blink stops (one frame of open eyelids, then nothing is written), so a gesture that closes or winks the eyes shows by itself. Release it and the blink starts again. Default: nothing picked, the blink works as before.
- An already built Blink setup opens in Update mode: change the picks and press Update (one Ctrl+Z step). A layer whose transitions you edited by hand is left unchanged.
- Adds the Int parameters GestureLeft / GestureRight to the TT_ FX copy when they are missing (VRChat fills them in; no sync bit).
- Two new saved fields on the Blink card (old data loads unchanged, nothing to re-apply).

### 0.24.1 (2026-11-18)
- Internal cleanup (no change for you): the Import Menu code is split into smaller files, and the VRCFury / Modular Avatar reading helpers are shared. No saved-data change.

### 0.24.0 (2026-11-18)
- Undo DBT button removed (it copied Ctrl+Z through Unity's internal Undo list). Sync DBT and its result window now say "Ctrl+Z undoes it."
- The DBT switch shows the sync plan at once when it has changes: "Apply now" syncs, "Later" only switches (the dot turns orange). Switch and sync are one Undo step.
- The Validation line "DBT is out of date." no longer has its own Sync DBT button; click it to open Settings. The orange Sync DBT in the action bar and the one in Settings stay.
- No saved-data change.

### 0.23.3 (2026-11-18)
- Undo DBT works again: in 0.23.2 it stayed greyed even right after Sync DBT. It is clickable while nothing else was done after the sync, undoes only the sync, and Ctrl+Y redoes it.
- No saved-data change.

### 0.23.2 (2026-11-18)
- Apply: if an Apply fails partway (an error, not a plan problem), its changes are undone, so the avatar is never left half-built. Apply All / Apply Menu stop at the toggle that failed and undo the whole batch, with one dialog that says nothing was changed.
- Ctrl+Z after Apply also brings back the toggle's clips and the shared Vector defaults clip.
- The Apply plan warns when it changes the creator's own FX, Parameters or Menu (not TT_ copies).
- Undo DBT is now one normal Undo (Ctrl+Y redoes it). It is enabled only while Sync DBT is the newest Undo step, so it never undoes other work; the tooltip says why it is greyed.
- No saved-data change.

### 0.23.1 (2026-11-17)
- Settings: the Avatar field refuses a prefab file from the Project window ("Not an Avatar"). Before, the tool could then change the prefab file itself. Choose the avatar in the scene.
- New shared check for Component Tweak (an object is in an open scene).
- No saved-data change.

### 0.23.0 (2026-11-17)
- '++' Materials window: Set all is now two boxes, Off / On (Min / Max on a Slider card), written to every property by one "Set all" button. The "Off = now" / "On = now" buttons are gone and the slider uses the free room of the row.
- Import Menu window: switching the avatar or the Avatar Data while it is open reads the list again. Before, Import could put the old avatar's cards into the new one and remove the old avatar's VRCFury / MA components.
- Choice cards: "Close gaps" and removing an option mark the presets that use the card as "Apply again", so the preset does not keep setting an old number. Editing a per-option value redraws the card (status dot, "n not applied"); a color drag is one Undo step.
- Trash "Clean selected" scans again when you click it and leaves alone what became used since the scan. Clean also keeps a leftover's clip that a card still uses, and counts PhysBone / Contact parameters as used.
- Console "Fix" of an undefined menu parameter refuses the creator's original files and anything over the 256-bit sync budget.
- Menus: a renamed, re-iconed or moved empty menu shows "not applied" and Apply All updates its menu control; dragging a menu marks its presets too.
- Make TT copies: only one window at a time, and it refuses when the avatar's files changed while it was open.
- Take over (imported cards): a smoothing / AAP chain removes only its own link, not another creator effect on the same menu parameter; a shared creator layer stays while it drives a value no card covers.
- Animation tab "Open": saving in Prefab Mode or Apply Overrides no longer empties the prefab's Animator controller.
- Pickers: Esc closes the menu picker and the property picker (also after a click inside); the preset pickers save into the right preset after Ctrl+Z; '++' pickers follow rows added or removed while they are open; Enter in a Materials number field no longer adds and closes; tooltips on the picker buttons; the Add clip and Make TT copies windows close after a script reload instead of staying empty.
- A DBT layer state from an old version ("DBT") gets today's name on the next DBT Apply. Old unused code removed.
- Saved data: the unused field "toggleType" is no longer saved (it was never read). Old Avatar Data loads as before; nothing needs re-applying.

### 0.22.0 (2026-11-17)
- New: Settings tab "Blink setup". It replaces the creator's blinking layer in your TT_ FX copy with a "Blink" card (menu toggle, parameter TT_Blink), so blinking can be switched on and off from the menu. Pick the blink .anim and the menu place; with no creator blink layer it builds a new one. The eyes reopen when you switch it off, and gesture faces and the creator's other layers are not touched. It refuses (and changes nothing) on a gesture-driven blink, the descriptor's built-in blink, or when two creator layers qualify (you pick one). One Undo step; if the avatar has no TT_ copies yet it makes them first.
- Convert: an older hand-made "Blink Anim" card can be converted to the Blink setup (keeps the loop).
- Remove on the Blink card puts the creator's layer, parameter and its place back.
- The Blink layer goes after layers that write the same eyelid shape (for example a headpat layer), so those layers do not overwrite the blink.
- Apply All, Sync DBT, Undo DBT and Refresh now redraw the open tab. Before, on the Parameters, FX Layers, Check and Settings tabs the view and the "n not applied" status stayed old until you switched tabs (the data was applied).
- No saved-data change.

### 0.21.1 (2026-11-17)
- Menus tab, material rows: the renderer field is narrower and shows only the renderer name (no type icon), so the property name has more room.
- Bool card: Preview shows the Default state (Default on = On look, Default off = Off look) and follows the Default box while it runs. Before, it showed the state that differs from Default.
- Choice card: a material row with a problem shows its "!" under the "x".
- Refresh also checks the warnings again in the Tree Menu and Animation tabs.
- Extras: "Remove all" no longer removes the On/Off curve of a component row (for example a PhysBone row). Before, it counted that curve as an extra.
- No saved-data change.

### 0.21.0 (2026-11-17)
- Menus tab, material rows: the tick column and the "n ticked" line are gone; the slider row uses the whole row width.
- Advanced (Radial and Bool cards): a "<->" button next to Preview swaps On and Off of every row of the card (one Undo step; Default stays).
- A material row with an Animated / Renamed problem now shows its own "!" left of its "x" (tooltip = the text for that row; click opens the card like the card's "!").
- The renderer field of a material row shows only the renderer name (the type is no longer written in the field).
- New "Refresh" button left of Apply All: reads the shaders again and checks the list again. It applies nothing.
- No saved-data change.

### 0.20.3 (2026-11-16)
- Removing an FX layer (card remove, take over, rules, Clean, or the FX Layers trash button) now also handles VRChat Animator Layer Controls in the avatar's other controllers (Action, Gesture, ...): in TT_ copies they follow the layer; a creator's original is never changed and a Console warning says which control to check by hand.
- FX Layers trash button: refuses a layer that a layer control in another controller drives, and its dialog lists the original controllers that will point one layer off.
- No saved-data change.

### 0.20.2 (2026-11-16)
- FX Layers tab: an old option layer of an imported Choice card counts as a creator layer once the card is applied (Apply never touches it again), so Set all WD, Swap clips and the trash button can change it. Before the card is applied it stays a Toggle Tweak layer, and the trash dialog says Apply would remove it.
- Internal cleanup: unused migration code removed (no change for users).
- No saved-data change.

### 0.20.1 (2026-11-16)
- Fixed (from 0.20.0): after Sync DBT cleared a leftover DBT mark, the card no longer counted as on the avatar: removing it left its parameter and menu button, and Apply took its own parameter for an external one. The card now stays "on the avatar" and shows "Apply again".
- The DBT chips, the Settings DBT list, the Check tab and the Parameters tab follow the same rules as Apply and Sync DBT: a card whose DBT entry is gone shows as "Gone" (not "In DBT"), a card a hand-made layer reads keeps its own layer without a "Sync" hint, and the Sync DBT tooltip lists the marks it would clear.
- Picking an avatar never moves another avatar's Avatar Data to it (the data of an avatar in a scene that is not open stays its own).
- Removing an FX layer (card remove, take over, rules, Clean, TT copies) keeps VRChat Animator Layer Controls pointing at the right layer.
- Merge controller renames a source's 'TT DBT', 'TT Vector Defaults' and 'TT_Rule_' layers, so Toggle Tweak never adopts or deletes them.
- Card, menu and Tree Menu dots are green only when Apply All would not take the card ("Apply again" cards are orange).
- Add clip: plans again before it writes, shows a failure, and refuses value 0 of a Choice card that keeps the last look.
- Make TT copies only works for the avatar the window was opened for. "Select old backups" knows every backup kind (swap clips, merge, take over, ...).
- Texts: the Check tab Write Defaults line no longer counts the DBT layer and says Toggle Tweak layers follow the avatar's majority.
- No saved-data change.

### 0.20.0 (2026-11-16)
- Apply All and Sync DBT no longer lock up when a card still counts as "in the DBT" but its DBT entry is gone (for example after the 'TT DBT' layer was deleted by hand). Apply treats such a card like a new one: it goes back into the DBT, or gets its own FX layer when something keeps it out (a preset, a rule); its old DBT Float parameter becomes a Bool / Int again when no other layer uses it as a Float.
- Sync DBT clears these leftover DBT marks (new list in the confirm window: "Marked as DBT, but the DBT entry is gone").
- A card whose parameter a hand-made FX layer reads as a Bool (or an Int with Equals) now gets its own FX layer instead of a type error; the DBT list and the FX Layers tab no longer suggest the DBT for it.
- FX Layers tab: preset layers, rule layers and 'TT Vector Defaults' are shown as "TT preset / rule" (they were "Creator / other"). "Set all WD on / off" leaves them alone, and their trash button is greyed.
- Check tab: Sync budget also lists type mismatches, synced parameters nothing uses and parameters only the animator has; a new "FX layers" section lists layers that mix Write Defaults, on and off layers in one FX and flagged layers, with "Open FX Layers".
- No saved-data change.

### 0.19.0 (2026-11-16)
- New Parameters tab: every expression parameter with owner, type, default, Saved, Synced and sync cost, a memory bar with the bits per owner (now / after Apply All), search, sort, group by menu and owner chips. Works read only without Avatar Data.
- Edit Saved / Synced (a Toggle Tweak card row changes every card with that parameter and the asset in one Undo step), Default / Type / Remove for other rows. Only TT_ copies are written; the first edit offers "Make TT copies".
- Hints: a synced parameter that no layer or menu control uses ("Unsync", "Unsync all hinted") and an animator / Expression Parameters type mismatch. Bulk Saved / Synced on / off for ticked rows.
- Animator only: parameters a layer uses but the Expression Parameters lack, with "Add" / "Add all" (refused over 256 bits). The idea comes from AV3 Manager (VRLabs, MIT); the code is new.
- Not used: a parameter that no layer of any controller, no menu control and no PhysBone / Contact Receiver names gets a yellow dot. "Remove unused (N)" under the memory chips removes all of them in one Undo step (dialog with the count, the bits freed and the first names); the x on a row also lists the layers that use the parameter. "Unsync all hinted" is now "Unsync unused (N)". OSC and VRCFury cannot be seen, so the dialogs warn.
- The Parameters tab follows the Toggle Tweak style: Memory box with one chip row, filter row, bulk bar only while rows are ticked, even row cells, grouped headers.
- Check tab: "Open Parameters" link on the Sync budget.
- Every Parameters tab row has the red trash button of the Menus tab: a Toggle Tweak card or DBT row removes its card (same dialog and Undo as the Menus tab), a preset row its preset, an Other row the parameter. VRChat built-in and VRCFury / Modular Avatar rows show it greyed with the reason. It replaces the small x.
- New FX Layers tab: one row per layer of the FX controller with owner (Toggle Tweak card, DBT, creator), weight, state count, Write Defaults (on / off / mixed; mixed is grey when VRCFury can fix it at upload), flags and the parameters it reads (a chip jumps to the Parameters tab). Search, owner chips, a Flagged chip and sort. Base, Additive, Gesture, Action and Sitting can be picked and are only listed. Works read only without Avatar Data.
- "Open in Animator" opens the controller (and the layer, when Unity allows it) in the Animator window; "Open Clean" on flagged rows.
- Write Defaults: a state list per layer with warnings (mixed, no motion, direct blend trees) and "Set all WD on / off" for the creator layers of the TT_ FX copy. Toggle Tweak layers and the DBT layer keep their own Write Defaults.
- Swap clips: replace a clip with another one in the states and blend trees of a creator layer of the TT_ FX copy.
- Merge controller: copy the layers, states, blend trees, behaviours and parameters of another controller into the TT_ FX copy. A clashing name gets a suffix (or a name you type) everywhere it is used; VRChat built-in parameters keep their name. Each new parameter can go to the Expression Parameters, synced or not; the merge is refused over 256 sync bits.
- Every FX write changes only TT_ copies, saves a copy of the controller in the Trash folder first and is one Undo step.
- The ideas of Write Defaults, Swap clips and Merge controller come from AV3 Manager (VRLabs, MIT); the code is new.
- Every FX Layers row has the red trash button: a Toggle Tweak card layer removes its card, a creator layer (or an old option layer of an imported Choice card) is removed from the TT_ FX copy (copy of the controller in the Trash folder first, one Undo step). Layers synced to a later layer and VRChat Animator Layer Controls in the FX keep pointing at the right layer; a layer that another layer syncs to, or that a layer control in the FX drives, is refused. The combined DBT layer shows it greyed.
- Parameters and FX Layers columns are centered and line up with their titles (the header now leaves room for the scrollbar).
- Animation tab: "Add clip..." on each toggle, and drop a clip on a toggle row, a clip row, a Radial step or a Choice option. A small dialog shows what happens first: rows added, rows replaced (same object and property), targets not on the avatar skipped. Curves with no row are kept as clip extras in the card's own Toggle Tweak clip (never in a creator, shared or package clip; a card that was never applied asks for Apply first). With Write Defaults off the other state clip gets the avatar's value, so the extra reverts. One Undo step.
- "Open" on a clip row now opens the clip in Unity's Animation window on the avatar, so scrubbing the time line moves the avatar. While it is open, Toggle Tweak puts a temporary controller (in memory, never saved) on the avatar's Animator; it is removed on a tab change, scene save, Play mode, script reload or when the window closes.
- Fixed: after Apply All on the Animation tab the action bar kept "n not applied" until a tab change.
- The window keeps one open tab instead of three switches. A layout saved by an older version opens on Menus once.

### 0.18.7 (2026-11-15)
- Changed: the Sync DBT confirm window is short. It shows the notes first, then one line per top menu folder with its toggle count (for example "_wear: 21 toggles in 10 folders") and one line for the new folders ("Create 21 folders in 'TT DBT'") instead of one line per toggle and per folder. Long lists show their first 6 lines. The full list is written to the Unity Console. What Sync DBT changes is the same as before.
- No saved-data change.

### 0.18.6 (2026-11-15)
- New theme color OkText (green text on the window and boxes; dark green in the light Editor theme, bright green as before in the dark theme). Used for the Rules report title and the Import "Found:" line, and by Component Tweak.
- Not looked at on screen in the light theme until the check noted in the plan.
- No saved-data change.

### 0.18.5 (2026-11-15)
- New theme colors NoteText (yellow note text, dark amber in the light Editor theme) and ChipBg (chip background, light grey in the light theme), used by Component Tweak 0.9.0. Dark theme unchanged.
- Internal: the Settings section helper moved to ToggleTweakUi so Component Tweak can use it. No visible change.
- No saved-data change.

### 0.18.4 (2026-11-15)
- Changed: shorter tooltips and help texts (Toggle Tweak windows: Settings, Menus, Import, Trash, Sync and more). No behavior change. No behavior change.
- Not looked at on screen: whether the shorter texts fit in every window (tests and text checks only).
- No saved-data change.

### 0.18.3 (2026-11-15)
- Fix: after switching the avatar in Settings to one that keeps the same Avatar Data, the bar under the tabs still showed the old avatar's name.
- New theme color WarningText (orange warning text, darker in the light Editor theme), used by Component Tweak 0.8.5.
- No saved-data change.

### 0.18.2 (2026-11-15)
- Fix: data made for an avatar while its scene was not saved yet was taken over by the next avatar picked once the scene was saved (the saved scene gives the avatar a new id). The avatar is now found again by the unchanged part of its id, so its data stays its own and is updated to the new id when that avatar is picked. Component Tweak uses the same lookup.
- No saved-data change.

### 0.18.1 (2026-11-15)
- Choice cards: the options list shows two options per line (half the height).
- Choice cards: a Material property row whose property is an On / Off switch (a Toggle in the shader, a Poiyomi UDIM discard tile, a ThryMultiFloatButtons entry) shows a check box per option (ticked = 1) instead of a number field.
- Light Editor theme: in Choice rows with a value per option, the property name chip and the type icon box are light with dark text (they were dark blocks). The dark theme looks as before.
- Fix: with two avatars in an unsaved scene, picking the second avatar kept the first avatar's data (and Make TT copies wrote into the first avatar's Duplicates folder). The avatar of an unsaved scene is now found again by its id, so each avatar keeps its own data. Component Tweak uses the same lookup.
- No saved-data change.

### 0.18.0 (2026-11-15)
- Choice cards: each option value in a row (name + field or check box) sits in its own outlined box, so it is clear which value belongs to which option.
- Preview: while a card's Scene preview runs, the action rows it shows get a green side bar and tint (Radial: Blend Shape and Material property rows; Bool: the rows of the shown state; Choice: the row used for the shown option). It goes away when the preview stops. A row that ends Off in the preview (object hidden, component off, Off value used, Blend Shape or Material value 0) is grey instead of green, and each lit row has a tag that says what it does there: ON / OFF, the value (Radial: follows the slider), the color, the material or the x, y, z.
- Light Editor theme: header, tabs, boxes, text and icons now follow the theme (the dark theme looks as before).
- Light Editor theme, second pass: the grey "+" buttons show their icon, drop-down pickers (menu, toggle) and list bands (DBT, Materials, pickers, Trash) follow the theme, the DBT off chip and the Advanced button are readable. Other dark-only chips (value chips in Choice rows) are still dark.
- Action bar under the tabs on every tab: avatar (click selects it, Change... opens Settings), not-applied count, Sync DBT while DBT is out of date, Apply All.
- Tab "Console" is now "Check". On first run the tab bar shows, only Settings is enabled and the others say why they are greyed.
- Menus: Collapse all / Expand all moved to the title row (like Tree Menu and Animation).
- Settings: Setup, Avatar files, Import, DBT, Materials and Trash are sections with the same look and buttons.
- Help texts name the real buttons (Apply, Apply All in the bar).
- No saved-data change.

### 0.17.2 (2026-11-15)
- Internal cleanup, no change for the user: one shared transform path helper (5 copies removed), one shared colored note box (Materials and multi-pick windows), small buttons built by shared helpers.
- Component Tweak now reuses the shared transform path helper (it needs this version once it is released with that change).
- No saved-data change.

### 0.17.1 (2026-11-14)
- Menus tab: the Collapse all / Expand all buttons sit at the start of the search row, left of Search.
- No saved-data change.

### 0.17.0 (2026-11-14)
- Apply All / Apply Menu: a card that changed after its last Apply (orange dot in the Animation tab, "Apply again"), or
  whose clip file is missing, is applied again. Before, Apply All said "Nothing to Apply" while the dot was orange.
  The card status shows "Apply again" for it.
- Choice cards: options show in list order everywhere (options line, Default dropdown, value columns); drag an option by its grip to reorder (data only, values stay).
- Choice cards: new 'Close gaps' button renumbers options 0, 1, 3, 4 to 0, 1, 2, 3 (asks first, one Undo; clip files are renamed and Undo does not bring the file names back).
- Toggle / row cells: the check box sits before its name; columns line up.
- Clip extras: red 'Remove all (n)' per card and 'Remove extras (n)' in the Menus header (asks first, one Undo).
- Toggles and sub-menus can be mixed in any order (drag beside a sub-menu); Menus tab, Tree Menu, Apply and Import all follow that order. An upgraded avatar keeps today's order.
- Materials ++ window: Int and On / Off properties are listed; Off / On values, 'Off = now' / 'On = now', 'Set all'. Card number rows get tick boxes with 'Set Off / Set On' for the ticked rows.
- Animated mark found under the locked material name too (a property was reported as not marked although it was).
- Fix: after 'Close gaps' a new option no longer takes over the clip file another option still holds (two options played one clip).

### 0.16.3 (2026-11-12)
- No change in what the tool does: clearer file names and a short header comment in every script (GUIDs kept).
- Adds a package test folder (`Tests/Editor`), used only when a project lists this package in `testables`.
- No saved-data change.

### 0.16.2 (2026-11-11)
- Import Menu: main-menu controls kept as is (for example a creator's hand-sign menu) now go into the new TT_ main menu,
  at the creator's place. Before, they were missing there.
- Exclusive groups with Write Defaults OFF: the 'Off (other on)' state is built too, so every partner shows (before, a
  later partner's Off could hide an earlier one's On).
- The window finds its avatar again after the scene is reloaded.
- Code merged into shared helpers (Tree / Animation tabs, multi-add pickers, style helpers): no change in what the tool
  does, about 390 lines less.

### 0.16.1 (2026-11-11)
- Import Menu: a control whose parameter the creator's layers use in a way Toggle Tweak can't read (face, ear or hand-sign
  systems) is kept as is in the menu copy instead of becoming an empty card or preset. It keeps working.
- Choice cards: new 'Keeps' option on value 0 (writes nothing, so with Write Defaults OFF the last option's look stays).
  Import turns it on when the creator's value-0 state is empty and Write Defaults is OFF. Old cards are unchanged.

### 0.16.0 (2026-11-11)
- Code merged into shared helpers, no change in what the tool does: the avatar / FX / menu checks, Undo groups and their
  failure text, menu chain steps, adding layers, the action log store, avatar detection, and the window header, tab bar,
  tab area and help box (now shared with Component Tweak). About 300 lines less.
- Component Tweak 0.2.6 needs this version.

### 0.15.3 (2026-11-11)
- Apply All: the last card of an Exclusive group no longer takes the "Off (other on)" state away from the other cards
  (a card counts as applied while it is being applied). Run Apply All once more on avatars applied with 0.15.1-0.15.2.

### 0.15.2 (2026-11-11)
- Remove: the Exclusive partners of a removed card get their "Off (other on)" state rebuilt without it (no transition
  left testing the removed parameter).

### 0.15.1 (2026-11-11)
- Exclusive toggles from one creator layer (base state + one state per Bool, like Snezha's eye type, theme, skin type) work:
  while a partner is on, a card's layer plays its Off clip without the shared properties ("Off (other on)"), so the
  partner's On wins in any layer order. Write Defaults ON. Re-apply the cards of such rules.
- "Use renamed name" offers "Remove row" when another row of the card already uses the renamed name.
- "Unlock, mark, lock" clears the materials' Undo, so a later Undo (or a test run) cannot half-revert it.
- Fit budget: Shadow, Booba and Booty 4 bits.

### 0.15.0 (2026-11-11)
- Locked Poiyomi materials: "Unlock, mark, lock" fix for rows whose property is not marked (Animated) or uses the renamed name
  (Renamed). Uses Poiyomi's own lock/unlock; "All N" fixes every such row with one lock per material.
- Sync budget: cards whose clip does the work are counted; note when VRCFury may compress at upload; "Fit budget..." in the
  Console proposes fewer bits (Hue 4, Sat/Brightness 3, fixed Choice widths to Auto) and applies them on confirm.
- Cards: Choice cards remember a fixed bit width when removed; "Per-option rows" button for old-style Choice rows; long cards
  show 6 rows and "Show N more"; long Clip extras fold; cards whose clip does the work show a note.
- Import Menu warns when a creator's Int layer has values without a menu button (its layer is kept, both run).
- Fixes: Settings shows the FX / Parameters / Menu fields again; the Make TT copies dialog lists gesture layers with VRChat names
  under Gestures.

### 0.14.0 (2026-11-11)
- Make TT copies: one button (Settings, and in Import Menu) replaces the three Duplicate buttons. Full copies of FX and
  Parameters in the creator's layer order; the FX base layer (layer 0), VRChat and gesture layers are always kept. Choices:
  face tracking, creator layers (off = clean copy). Warning + "Use creator's files" for old copies without a base layer.
- Toggle Tweak never imports, takes over or cleans the base layer, gesture or face tracking (VRCFT) layers and parameters.
- Import Menu reads actions from the avatar's prefab when the descriptor uses empty TT_ copies; reads Bool toggles from layers
  shared by several Bools (and adds an Exclusive rule for them), Motion Time trees of one clip, and the end value of clips that
  play once. Curves that change over time (dissolves) stay in the clip. Choice options without a curve use the scene value when
  the creator uses Write Defaults ON.
- Import Menu: one card per parameter and one menu per menu file (second buttons and links stay in the menu copy); old sub-menu
  references on Toggle buttons are cleared in the copy.
- Choice cards: optional menu button for value 0 (new saved field, off for old data); Import keeps a creator's value-0 button.
- Apply: an imported card owns its parameter in a TT_ copy; a creator layer shared by several toggles is removed once all of them
  are applied.

### 0.13.0 (2026-11-10)
- Choice cards can join the combined DBT (one 1D tree per card, each option's clip at its value). Sync DBT moves them in and back.
- Orange "Sync DBT" button next to Apply All while the DBT is out of date.
- Radials with middle steps (N-step radials), Transform rows (position, rotation, scale), and Choice rows with one value per option.
- Card layout: the row type is an icon button, "+" buttons show icon and name, Choice option button next to the x, Transform values
  as X / Y / Z fields, per-option rows look like the other rows, thin lines between rows.
- Clip extras: curves with the same value in every state show as one line.
- Import Menu: another avatar's main menu is read as the main menu (no extra sub-menu level).
- Removing a Radial card remembers its bit width; importing it again uses that width instead of 8.
- Avatar Data keeps its avatar after Play mode (also while leaving Play mode).
- Data version 2 (merges Choice rows of the same property, backup in Trash first).

### 0.12.1 (2026-11-10)
Window header shows the package version (0.12.1).

### 0.12.0 (2026-11-09)
First package version (moved from Assets/Sildar/ToggleTweak; script GUIDs unchanged).

## Component Tweak history

### Unreleased
- Code comments only: comments that name a plan file now say when it was deleted or never kept. Nothing changes in the window. No saved-data change.
- Fix: Shapes tab, a search or Filter no longer throws an error when a listed mesh was removed from the avatar (its shapes are left out until the list refreshes). No saved-data change.

### 0.28.1 (2026-12-03)
- Bottom bar: renaming the avatar in the Hierarchy now shows the new name right away on every tab (the Copy and Settings tabs kept the old one until a rescan). No saved-data change.
- Needs Toggle Tweak 0.46.0.

### 0.28.0 (2026-12-03)
- Colliders tab: a switch [Body colliders | Balance] under the stats shows one part at a time, so Balance is no longer at the bottom of a long scroll (Body colliders opens first). The Balance header shows how many suggestions the avatar has ("nothing to drop" when none), and Apply all suggestions only appears when there is one. The PhysBone and Collider dropdowns mark entries with "N to drop". Counts read right for 1 ("1 check"), and the By collider Remove button no longer says "(-0 checks)". No saved-data change.
- Needs Toggle Tweak 0.46.0.

### 0.27.0 (2026-12-02)
- Organize: more names sort by themselves (Hair: "pony", "yura"; Accessories: "headphone", "glasses"; Clothes: "bow"), and a PhysBone that is still Unsorted joins the group of the nearest PhysBone above it.
- Detect Avatar: with several avatars in the scene and none selected, it picks the one that has Toggle Tweak data; the window's first open does the same. With none or several such avatars it still says "several avatars".
- Bounds: the Skinned Mesh Renderer card starts folded on the first open of a session.
- Shapes: the hint at the bottom is one line now; the rest is in tooltips.
- Fix: after leaving Play mode the window scans again by itself. Before, it kept "Paused in Play mode", Back to bones stayed greyed out and Clean could say "Nothing to clean" until you pressed Rescan.
- Colliders, Make body colliders: the dialog now names every rank that changes, for example "Collision check rank: Poor -> Very Poor (worse)", not only the collider rank. No saved-data change.
- Avatar tab: when CT's own count differs from the SDK, the line is now grey and says the numbers shown are the SDK's (it was an orange warning with nothing to fix).
- Clean, Overlapping PhysBones: when both PhysBones sit on the same object (same row name), the row now says "remove the 2nd PhysBone on this object".
- Make body colliders dialog: counts the new collider entries and, separately, the PhysBones that get them. It used to say "55 PhysBone lists" on an avatar with 40 PhysBones.
- Needs Toggle Tweak 0.46.0 (released together with Toggle Tweak 0.48.0). No saved-data change.

### 0.26.0 (2026-12-02)
- Shapes [Blendshapes | Transform] and Colliders Balance [By PhysBone | By collider] switches now use Toggle Tweak's shared view switch; they look and work the same.
- No saved-data change. Needs Toggle Tweak 0.46.0.

### 0.25.0 (2026-12-01)
- New: Shapes tab, Transform view. A switch [Blendshapes | Transform] at the top of the Shapes tab. Transform lists the bones you changed from the avatar prefab (and bones with a Modular Avatar Scale Adjuster) in a fold per body region, with a reset arrow per row and Reset to prefab (one Ctrl+Z). Save... writes the bone values to a text file (`<avatar>-transforms.json`); Load... shows "now -> after" with a check per bone and per value, a "not found" list, and Apply sets them in one Ctrl+Z.
- New: Transfer... copies the avatar's bone changes onto an outfit or hair armature (for example Armature.1) of the same avatar. Pick the armature, tick Scale (as change) / Position / Rotation, see each bone now -> after, Apply in one Ctrl+Z. Bones are matched by path, then by bone name (also with a prefix or suffix such as Hoodie_Chest). Modular Avatar merges its own outfit armatures and follows the avatar's bones, so for those the review says Transfer is not needed.
- Copy tab: the Transforms group has a line pointing to Shapes > Transform > Transfer... for outfits on the same avatar.
- Saved data: new field for the open Shapes view, with a safe default; older Avatar Data loads unchanged, nothing to re-apply.
- Needs Toggle Tweak 0.45.1.

### 0.24.0 (2026-12-01)
- New: a Shapes tab. Every blendshape of the avatar's meshes in one list (face mesh first, then name groups), with a slider per shape that changes the weight in the scene, search, a Filter (All, Hide 0, Animated by FX, Limited, Pinned, Changed since load), notes for FX clips and Limit shapes limits, right-click Pin, a back-to-prefab arrow and Reset all to 0 (one Ctrl+Z). Save... writes the weights of every shape to a text file (visemes "vrc." are never saved). Load... reads a file and shows what it would change as "now -> after" rows with a check per shape, plus a "not found" list for meshes or shapes the avatar does not have; Apply sets the checked ones in one Ctrl+Z. Shapes are matched by mesh path and shape name (a mesh whose path changed is matched by its name when it is the only one). Nothing is saved in the data asset.
- New: Shapes tab Compare. Tick Compare next to the Avatar row, pick a 2nd Avatar (drop field or Select from Scene): every shape row shows the 2nd avatar's weight ("2nd: 40") and a row that differs is tinted orange, each mesh line says how many differ, and a "Differs from 2nd" filter keeps only those. An arrow on a differing row sets the first avatar's shape to the 2nd avatar's weight; "Set differing to 2nd" in the bottom bar does it for every row the search and filter list now, in one Ctrl+Z. The 2nd avatar is never changed. Meshes and shapes only one avatar has are listed in an "Only on one avatar" fold. Save... and Load... are off while Compare is ticked. Nothing is saved in the data asset.
- Copy tab: it has its own Avatar row (drop field and Select from Scene) and works with no data asset; Copy and Shapes never read or write the data asset.
- Saved data: new window fields for the Shapes tab (Compare tick, 2nd Avatar) and the Copy tab's own Avatar, with safe defaults; older Avatar Data loads unchanged, nothing to re-apply.
- Needs Toggle Tweak 0.44.0.

### 0.23.0 (2026-11-30)
- The "Avatar" tab is now called "Find" (same icon, same content). No saved-data change.
- Clean tab: Clean no longer leaves empty objects behind. A CT folder it empties goes, with each folder above it that is now empty, up to "CT PhysBones" / "CT Colliders" (no second Clean needed). An object of the avatar left with nothing but its Transform goes too, with its parents left empty the same way, unless something still uses it: an animation, a body bone or the armature, a PhysBone that moves it, or another component that points at it (the report then says "empty object kept" and why). Each row says ahead what happens to the object. One Ctrl+Z undoes it all. No saved-data change.
- Clean tab: counts of 1 read right. The Clean dialog says "1 unused collider, 1 PhysBone that moves no mesh" (was "1 unused colliders, 1 physbones ..."), and the row savings and group note say "-1 collision check". No saved-data change.
- Needs Toggle Tweak 0.42.0.

### 0.22.0 (2026-11-30)
- New: an Update button in the window header when GitHub has a newer Component Tweak release than the installed one (projects that use the GitHub URL; never for a local folder). One click asks first (Update / Cancel / What's new); if Toggle Tweak is also older, it is updated in the same step. No saved-data change.
- Clean tab: new Ask rule "PhysBones that move no mesh". It lists PhysBones whose bones carry no mesh weights (often left over from a removed outfit or hair); rows start unticked, so you pick the ones to remove. Clean removes the PhysBone (the bones stay) and the colliders only that PhysBone used; colliders another PhysBone uses stay. A row is kept (orange) when its Parameter is read by the animator, when something sits on the bones (a mesh, particles, a contact, a constraint) or a constraint follows them. One Ctrl+Z undoes it. No saved-data change.
- Needs Toggle Tweak 0.41.0.

### 0.21.0 (2026-11-29)
- Copy tab: new Blendshapes group under Transforms. Tick "Weights" to list, mesh by mesh, the blendshapes whose weight differs between the two avatars (same mesh path, same shape name) with From (now) -> To (after copy); untick the ones to leave out. Only the weights change, never the mesh, materials or bones; add-ons are left alone. Part of the one Copy step (Ctrl+Z undoes it). Saved data: new window fields for the Blendshapes group (Weights tick, unticked shapes, fold), with safe defaults; older Avatar Data loads unchanged, nothing to re-apply.
- Copy tab, Transforms: with Scale ticked, the avatar root's own scale is listed too (a "Root" row at the top) and copied; its position and rotation never are. When it is copied, Adjust scale is not used, so copied sizes are not scaled twice. No saved-data change.
- Avatar tab: PhysBone and collider rows say "1 check" instead of "1 checks" (Checks column and the left / right tooltip). No saved-data change.
- Needs Toggle Tweak 0.40.3.

### 0.20.1 (2026-11-29)
- Avatar tab: the tooltip of a left / right collider row says "1 user" instead of "1 users" for a side with one PhysBone. No saved-data change.
- Internal cleanup, nothing changes in the window: the avatar scan's own count (colliders, PhysBone chains, checks) and the Clean tab's list are split into short named steps (same numbers, same rows in the same order). No saved-data change.
- Needs Toggle Tweak 0.40.3.

### 0.20.0 (2026-11-28)
- Internal cleanup, nothing changes in the window: the body fit measure (Make body colliders) and the Add Body Colliders section are split into short named steps (same numbers, same rows in the same order). No saved-data change.
- Body map: the ears on the front mannequin are cat-head ears (a wide base and a sharp tip, the outer edge running up from the side of the head) instead of rounded ones. No saved-data change.
- MangoJelly Butt counts as an add-on: its PhysBones under "Physbones" (Gravity Driver, Jelly Actuator) show in its own add-on section and are kept safe from Clean and Set like any other add-on (before, they were listed as the avatar's own). No saved-data change.
- Needs Toggle Tweak 0.40.2.

### 0.19.3 (2026-11-28)
- Your choices (group choices, groups, body part picks) are saved to disk the moment you make them, not only when the window closes, so an editor crash no longer loses them. No saved-data change.
- Scan, body map: the Extras check boxes sit left of the name, like every pick list (before, the name came first). No saved-data change.
- The package now asks for Toggle Tweak 0.40.0 or newer (it said 0.31.0): Component Tweak 0.19.2 already needs 0.40.0, so a project with an older Toggle Tweak gets a clear version message instead of compile errors. No saved-data change.
- Internal cleanup, nothing changes in the window: Clean's chain rules (Overlapping PhysBones, End bones, Tiny tips) are three named methods instead of one long one, and the End bones / Tiny tips rules and the collision-checks estimate have tests. No saved-data change.
- Internal cleanup, nothing changes in the window: the body part catalog of Make body colliders has its own file (`BodyFitParts.cs`, moved unchanged) and the tree row is built in two named parts (header, data). No saved-data change.
- Needs Toggle Tweak 0.40.0.

### 0.19.2 (2026-11-28)
- Fold arrows and the Collapse All / Expand All pair have the new flat look (no grey square, bigger triangle, light blue under the mouse); the pair sits closer together. No saved-data change.
- Internal cleanup, nothing changes in the window: Colliders > Balance builds the note and "checks" text of its rows in one place for both views, and an unused tick helper is gone. No saved-data change.
- Needs Toggle Tweak 0.40.0.

### 0.19.1 (2026-11-28)
- Colliders, Balance By collider: the tooltips say "drop" like By PhysBone ("Suggested to drop.", "Dropped from this list.", "Drop it only from the chains that can't reach it."); before they said "remove". The buttons and dialogs still say Remove.
- Internal cleanup, no change for the user: the Add Body Colliders chain list code has its own file, and Clean finds each kind of finding in its own step (same list, same order). No saved-data change.
- Needs Toggle Tweak 0.39.1.

### 0.19.0 (2026-11-27)
- Colliders, Add Body Colliders: the "Body mesh" line numbers a same-named mesh like the menu ("Body (2)"), so you can see which of the two is measured.
- Clean: the group note and each row's saving now say "collision checks" instead of "checks" ("3 checked  ·  -40 collision checks"), so the count no longer reads like checked rows. A row with other savings shows the collision checks on a second line, so the action text next to it keeps its room (before, it shrank to one word per line).
- Colliders: PhysBone Balance and Collider Balance are one "Balance" group (was "Suggestions") with a By PhysBone / By collider switch; only the picked view shows. Apply all suggestions stays on its header. By collider now also shows "After" in the stat boxes.
- Colliders, Balance: the "Missing (...): Add N to the list" row is gone. It added colliders with its own reach rule next to a group about dropping them; Add Body Colliders' chain list is the one place that adds body colliders to chains.
- Avatar: the top no longer repeats what the list shows. The "N colliders on clone bones double the avatar's colliders" line per add-on is gone (the "Double" badge and the add-on's "N doubled" note stay), and so is the "N empty collider slots" line (the PhysBone's checks tooltip and Clean still list them).
- Copy: "Copy GameObjects", "Remove old" and "Adjust scale" are one Options bar under the type lists (after Other components) and apply to every checked type; the type rows no longer fold. The old per-type choices are not carried over: the three boxes start off once.
- No saved-data change (the Copy options are window state, not avatar data).
- Needs Toggle Tweak 0.39.0.

### 0.18.1 (2026-11-27)
- Copy: a prefab Revert / Apply on the source avatar now refreshes the open Copy tab right away (before, only switching tabs did).
- Copy, Add-ons: a second add-on with the same name under the same parent (never copied) now shows a greyed, empty box with a tooltip; unchecking it no longer unchecks the first one. The group box counts only the add-ons Copy can make.
- Colliders, Add Body Colliders: a mesh picked in the "Body mesh" menu stays that mesh even when a sibling has the same name (the menu numbers them "(2)", "(3)"). Before, the first same-named mesh was measured.
- Undo / Redo of a Component Tweak action no longer writes a line in the Unity Console; the window notice and the Recent actions line stay.
- No saved-data change.
- Needs Toggle Tweak 0.38.0.

### 0.18.0 (2026-11-27)
- Copy: the "All types" check box is gone. The list always shows the physics types and the constraints the source avatar has. Saved data: its unused field is dropped; older Avatar Data loads unchanged, nothing to re-apply.
- Avatar: the bottom bar buttons "Move" / "Move back" are now "Organize" / "Back to bones" (their dialogs, Recent actions line and Undo name too).
- Colliders, Body Colliders: the parts bar button "Auto" is now "Reachable parts" (the mesh picker's "Auto" stays).
- Settings: the "Clean history" section is now "Change history"; its tooltip lists what it keeps (Clean, Balance, Apply all suggestions, Make body colliders).
- Settings: the status line at the top of Setup is gone (the fields below show the avatar and data asset). Detect Avatar's "no avatar" / "several avatars" message now shows as a short window notice.
- No saved-data change.
- Settings, Skinned Mesh Renderer card: now a plain list of the mesh names, indented under their group (click a name to select it; its tooltip shows the current Bounds). The per-mesh Center / Extent fields are gone; "Anchor Override" and "Set all Bounds" stay in the card header for quick setup. No saved-data change.
- Text changes only: check boxes are now "checked" / "unchecked" everywhere, not "ticked" / "unticked" (Clean, Colliders, Copy counts, tooltips and messages). No saved-data change.
- Needs Toggle Tweak 0.38.0.

### 0.17.1 (2026-11-26)
- "No avatar chosen yet" (Avatar, Clean, Colliders, Copy) and Copy's "Choose the avatar to copy from" are now a grey line, not a blue info box; the "Change..." button stays under it.
- Avatar > Groups "+ Add group" has a tooltip.
- Colours are unchanged (they now have names in the code).
- No saved-data change.
- Needs Toggle Tweak 0.36.0.

### 0.17.0 (2026-11-26)
- Pick lists line up the same way in every tab: each nested row moves one box width right, so a child's box sits under its group's name (Clean rules and add-ons, Colliders Body Colliders and Collider helper, Copy Transforms).
- Clean: "Uncheck all" is gone (the Main Body / Add-ons and group boxes uncheck); "Check all safe" stays.
- Copy: Collapse All / Expand All buttons on the line above the list fold or open every type's options, the Transforms list and its regions.
- Colliders, Body Colliders: the Chains table is now a region row (Head, Torso, Boobs, Butt, Arms, Legs, Floor, each with "on / can") and a pick list for the chosen region: group boxes [x] / [ ] / [-] set every PhysBone of a keyword group that can use the region; add-on chains show a greyed box. Make gives the same colliders as the old table for the same choices.
- No saved-data change.
- Needs Toggle Tweak 0.36.0.

### 0.16.0 (2026-11-26)
- Avatar, Body map: every body part and count badge has a dark outline so it stands out, and the map grows with the window (up to 1.6x) to fill the space next to the "Off the map" panel. On the back figure the wings sit in front of the arms, and the tail starts above the butt.
- Every Component Tweak dialog has the title "Component Tweak"; the first sentence of each message says what it is about.
- Settings "Anchor Override" and "Set all Bounds", and in Avatar > Groups "x" (remove a group) and "Reset choices", now ask first and say how many renderers, meshes or group choices change. Cancel changes nothing; Ctrl+Z still undoes it.
- No saved-data change.
- Needs Toggle Tweak 0.35.0.

### 0.15.0 (2026-11-26)
- Body zones: the Merge Armature settings reader is closed after use (it was left for the garbage collector).
- Safety checks fail closed: one Modular Avatar / VRCFury component or animator layer that can not be read no longer hides the ones after it, and while the avatar's animations could not be read, Clean, Organize and Copy keep (block) every row that depends on them instead of calling it safe. The note says why.
- A VRC Avatar Parameter Driver (or another state behaviour) that reads a PhysBone's parameter counts as a reader, so Clean no longer offers to clear that parameter.
- Colliders, Missing colliders: never offers a Global collider, one a toggle / animation / add-on switches, or one that is out of reach even with the arm / leg moving.
- Colliders: "Add N to the list" and Collider Balance Remove end body Edit Mode first, so the slider moves and the list change are two Undo steps.
- Settings, Bounds: Center / Extent commit on Enter or when you leave the field, so one typed value is one Undo step.
- Clean: the Main Body / Add-ons and group boxes (and their "n of m" counts) only work on green rows; yellow rows are checked one by one. A box with only yellow rows is greyed and says so.
- The window no longer rescans the avatar when you edit a material, texture or shader (a material slider).
- Copy: the list follows edits on the "Copy from" avatar while the tab is open, and Copy always reads the source again first, so it never copies from an old list. Picking another source ticks all its add-ons and transforms again.
- Copy, add-ons: two add-on prefabs with the same name side by side on the source are no longer both copied: the first one is, the second is skipped ("skipped, same name on the source").
- Avatar, Move back: when nothing can move because every organized item has no bone to go back to, a message now says so (the click did nothing before).
- Colliders, Add Body Colliders: clicking a row whose object was just deleted no longer throws an error.
- The start hint says add-ons stay unchanged unless you turn on their Edit box (it said they are never changed).
- No saved-data change.
- Needs Toggle Tweak 0.34.0.

### 0.14.4 (2026-11-25)
- Body zones and keyword groups: a keyword now matches by word (a short one such as "tail" or "ear" must be a whole word, a longer one the start of a word), so "Swing" is no longer Wings, "Shirt_Button" no longer a body part. Run-together all-caps names such as HAIRTAIL are not split.
- Needs Toggle Tweak 0.33.2.
- No saved-data change.

### 0.14.3 (2026-11-25)
- Colliders, adding colliders to a PhysBone: a slot whose collider was deleted ("Missing") is now filled first, instead of the new collider going on the end and the Missing slot staying.
- No saved-data change.
- Needs Toggle Tweak 0.33.0.

### 0.14.2 (2026-11-25)
- Colliders, Add Body Colliders: the "Same left and right" and "Ignore shrink blendshapes" check boxes now sit right next to their text.
- No saved-data change.
- Needs Toggle Tweak 0.32.3.

### 0.14.1 (2026-11-25)
- Colliders: a bone that is the humanoid bone itself is no longer mistaken for a child zone, and a collider you kept is no longer reported as replaced.
- Copy tab: the add-on step stays on when the source has add-ons, its group box is greyed when it has nothing to copy, and "Check all / Uncheck all" are removed from Copy types and Transforms.
- Indents, region header boxes and stale texts follow the shared pick row numbers; the Make button tooltip says why it is disabled.
- No saved-data change.
- Needs Toggle Tweak 0.32.1.

### 0.14.0 (2026-11-25)
- Colliders, Chains table: every region column (Head ... Floor) has a box in its header that checks that region on all PhysBones you can edit ([x] all, [-] some, [ ] none). Add-ons are never changed.
- Copy tab: "Copy property overrides" and the Transforms Position / Rotation / Scale settings sit in an "Options" bar under their list.
- Avatar tab, PhysBones tree: rows use the shared pick row (same look, indents from the shared step).
- Copy tab: the VRC Avatar Descriptor row shows an orange "asks first" tag.
- Needs Toggle Tweak 0.32.0.
- No saved-data change.

### 0.13.0 (2026-11-24)
- Part boxes are real group boxes: they only show their children ([x] all, [ ] none, [-] some) and are never an own on / off switch. A click on [ ] or [-] checks all, on [x] unchecks all.
- Copy tab, Add-ons: the group box follows the add-on ticks. Unticking it unticks every add-on (the old "part off" switch is gone); "Copy property overrides" is greyed while no add-on is ticked.
- Clean tab: "Main Body" and "Add-ons" bars have a box after the fold arrow that checks every row of the part. A click on the box does not fold the bar; it is greyed when nothing in the part can be checked.
- Update note: an avatar that had Add-ons switched off but still had add-ons ticked copies them again (the ticks were kept).
- Needs Toggle Tweak 0.31.0.
- Saved data: the Copy tab's "add-ons off" flag is no longer saved (an old value is ignored).

### 0.12.3 (2026-11-24)
- Check boxes: the text sits left of its box ("Text [x]"): the Avatar tab rows and section headers, the add-on Edit switch, the Clean rows and groups, the Colliders lists and the Copy tab (the box follows the name).
- Fold arrows and Collapse All / Expand All have no tooltip anymore.
- Pick lists: Clean, Collider users, Copy, Colliders and the PhysBones tree use the shared pick row, so every box is 18 px and lines up under its group's name. A group box shows [x] / [ ] / [-]; a click on [-] checks all.
- Avatar tab: the "n PhysBones checked" line keeps its place (empty while nothing is checked), so the first tick no longer pushes the list down and the next click hits the right row.
- Avatar tab section headers: the tick-all box and the add-on Edit switch sit right after the title (they were far right, Edit next to the scrollbar); the grey note stays at the right edge.
- Copy tab: the type, option and add-on names have a fixed column, so their boxes line up; long names end in "...".
- Unticked boxes on the dark group and section bars have a brighter border.
- Avatar tab, Body map: new generic art-mannequin figures (no male / female look): tapered arms and legs split at the joints by even gaps, a smooth three-piece torso, an egg-shaped head without a face, bigger feathered wings and straight horns. Same parts, names, colors, badges, filter and side panel; the Boob shapes sit a little higher.
- Body map: drawn at its real size (240 x 174 px, same height as before) instead of scaled down, so lines, badge numbers and the hover tip are sharp. On the light theme a hovered part goes darker (it went white and vanished).
- Body map: Boobs, Butt and Wings have a thin dark edge, so they stay apart from the chest, hip and back under them when both have the same cost color. The neck is a little taller (the head sits a bit higher).
- Needs Toggle Tweak 0.31.0.
- No saved-data change.

### 0.12.2 (2026-11-24)
- Buttons sit next to what they act on (same rule as Toggle Tweak): Detect Avatar beside the Avatar field in Settings, Anchor Override and Set all Bounds right after the Skinned Mesh Renderer title, Groups... right after the Organize line on the Avatar tab.
- Needs Toggle Tweak 0.23.1.
- No saved-data change.

### 0.12.1 (2026-11-21)
- Settings: Anchor Override and Bounds are now one card, "Skinned Mesh Renderer", with Unity's own icon. Its header has the Anchor Override and Set all Bounds buttons, and the list of meshes below. The mesh count is in the title's tooltip. Detect Avatar stays under Setup.
- Needs Toggle Tweak 0.23.1.
- No saved-data change.

### 0.12.0 (2026-11-21)
- New layout: no title row in the tabs. The main action of each work tab (Avatar: Move and Move back, Clean; Colliders: Copy; Copy tab: Copy) is in one bar under the tab's list, aligned right. In Settings the avatar buttons sit right under Setup, and the log sections (recent actions, Clean history) fold, folded at first.
- Colliders: the Suggestions group (PhysBone Balance and Collider Balance) has "Apply all suggestions" on its header.
- Body colliders: Make shows "Up to date" when the collider already matches. When only the PhysBone lists changed the button says "Update N" and keeps the existing collider.
- Needs Toggle Tweak 0.23.1.
- No saved-data change.

### 0.11.5 (2026-11-18)
- Body map: ears, elf ears and horns are also found by the name of a parent object, not only by the bone's own name. A cat-ear PhysBone with a random name, like BLCKCATL1_2 under CatEars_Root, now shows on Ear L / Ear R instead of Hair. Whole words only, so "Pearl", "Heart" and "Earring" don't count.
- Avatar tab, Show menu: the entry is now "Left and right on one row". With a slash in the name Unity turned it into a "Left" submenu.
- No saved-data change.
- Needs Toggle Tweak 0.23.1.

### 0.11.4 (2026-11-18)
- Avatar tab, Organize: Groups..., Move back and Move are now on the Organize line, right above the list and next to its summary. They are no longer in the bar at the top. A button that works on a list now sits with that list.
- Colliders, Add Body Colliders: Auto, Preview and "Make N colliders" are on one line directly above the part list. The mesh row keeps only the measured meshes and Choose....
- Clean and Copy: Check all / Uncheck all (and All types in Copy) are on the line above their list. The Clean and Copy buttons stay in the bar at the top.
- Settings: the button that moves an older data asset into the CT folder is now "Move asset" (it used to name a different folder than the one it moves to).
- No saved-data change.
- Needs Toggle Tweak 0.23.1.

### 0.11.3 (2026-11-18)
- Avatar tab, Organize: the "Apply" button is now "Move" (it sits next to "Move back"). The confirm dialog, the footer hint and the row tooltip use the same word.
- Check all / Uncheck all (Clean, Copy, Copy transforms), Use suggestions / Keep all (PhysBone Balance, Collider Balance) and the tick boxes of Add Body Colliders now share one code path, so they look and behave the same in every tab. The two "Keep all" buttons got a tooltip.
- No saved-data change.
- Needs Toggle Tweak 0.23.1.

### 0.11.2 (2026-11-17)
- Organize: when two colliders share one object, both new objects keep its body part pick (one collider that stays keeps it too). Move back: the dialog says which items stay because their Root Transform is empty.
- Colliders, PhysBone Balance: "After" counts colliders in the list that have no row (EditorOnly, outside the avatar) as kept.
- Add Body Colliders: left / right pairs are matched by name (Leg_L with Leg_R) even when the order differs per side; dragging an Edit Mode slider no longer rebuilds the panel mid-drag.
- Left / right names: only whole words count ("Upright", "Bright" are not sides).
- Copy: the avatar's own model as a child prefab, parts of the avatar's prefab and FBX models are no longer treated as add-ons. Copy transforms no longer errors after an object was deleted.
- Settings, Set all bounds: uses the checks of the avatar in the field, not of an older scan of another avatar.
- No saved-data change.
- Needs Toggle Tweak 0.23.1.

### 0.11.1 (2026-11-17)
- Settings: the Avatar field refuses a prefab file from the Project window ("Not an Avatar"). Before, Anchor Override and Set all bounds could change the prefab file itself.
- Organize, Move back: PhysBones and colliders you switched off (or tagged EditorOnly) inside the CT folders stay where they are; on their bone they would run. The dialog says how many stay.
- Organize, Apply: stops (and changes nothing) when a CT folder it would use is switched off or EditorOnly; new components there would not run or would leave the upload.
- Colliders (PhysBone Balance, Apply all suggestions): a collider "inside" another one is no longer suggested when the outer one can be switched off by a toggle, an animation or an add-on.
- Add Body Colliders, Edit Mode: ends before Make, Balance or Apply all suggestions, and on a tab switch or window close, so the slider changes stay one Undo step of their own.
- Clean: the hidden Allow Grab / Allow Pose rules and the hidden collider rules are gone (the Set menu and the Colliders tab do these); the Clean scan is faster. Old unused code removed.
- No saved-data change.
- Needs Toggle Tweak 0.23.1.

### 0.11.0 (2026-11-17)
- Settings tab: new "Anchor Override" button left of Detect Avatar. It sets the Anchor Override of every Mesh Renderer and Skinned Mesh Renderer of the avatar (add-ons too) to the Hips bone. Ctrl+Z undoes it.
- On a rig that is not humanoid, the Hips bone is the one named "Hips" or "Hip" closest to the avatar root. When every renderer already uses it, the log says so.
- No saved-data change.
- Needs Toggle Tweak 0.21.1.

### 0.10.0 (2026-11-16)
- Colliders tab: "Body colliders" is now "Add Body Colliders". New parts Boob L/R and Butt L/R: one collider on the Boob_L / Boob_R / Butt_L / Butt_R bones, so it moves with them; a PhysBone never gets a collider on its own bones. They sit inside Torso (Chest, Boobs, Spine, Hips, Butt) and have their own Boobs / Butt columns in the chains table.
- Better fits: head, boobs and butt now sit inside the body (fitted to the curve of the skin, not centred on it); neck, shoulders, spine and hips are capsules instead of small spheres.
- Hand placement per part: "Edit Mode" on a part row opens X / Y / Z Offset (cm), Size, Height and Direction (up-down, left-right, front-back); Lock keeps it, Reset goes back. Edits are saved with the avatar and kept when it is measured again. The global Size slider is gone.
- Make again replaces the collider an earlier Make made for that part, also after a hand edit (never two).
- PhysBone / Collider Balance: the entries of each add-on are in their own submenu, the avatar's own first.
- Clean tab: two parts when there are add-on findings: "Main Body" (the avatar and its colliders) and "Add-ons" with one group per add-on.
- Settings tab: new "Bounds" section with the Center / Extent of every Skinned Mesh Renderer (add-ons too), and "Set all" (Center 0, Extent 1 for every mesh). Ctrl+Z undoes every change.
- Saved data: a new list for the hand placements; older data loads as before.
- Needs Toggle Tweak 0.20.1.

### 0.9.2 (2026-11-16)
- Picking an avatar never moves another avatar's data asset to it (the data of an avatar in a scene that is not open stays its own).
- Organize / Move back: an organized PhysBone or collider that a toggle, an animation or another tool uses is not moved to another group and stays when you press Move back (the dialog says how many stay).
- Clean: a duplicate collider is not merged into one that is switched on and off; overlapping PhysBones are only removed or skipped when the one that stays always runs; the preview counts a collider listed twice once, like Clean does (no false "the preview said" warning).
- Body-part picks of colliders follow them through Organize and Move back.
- Needs Toggle Tweak 0.20.1 (release Toggle Tweak first).
- No saved-data change.

### 0.9.1 (2026-11-15)
- Light Editor theme: green result text (Clean "Nothing to clean.", Scan values and ranks, Copy and Organize messages) is readable on the grey window. Dots, bars and fills keep their color. The dark theme looks as before.
- Needs Toggle Tweak 0.18.6 (release Toggle Tweak first).
- No saved-data change.

### 0.9.0 (2026-11-15)
- Changed: the window follows Toggle Tweak's layout: tab bar and action bar (avatar, Change..., scan state) on every tab, Settings in sections, title rows with the main buttons in the action bar (Clean, Copy, Organize Move back / Apply), first run shows the tabs greyed.
- Light Editor theme: chips, badges, the bone icon and all yellow notes (Inspector locked, collider helper missing bones, Body colliders warnings, Copy "n of m ticked", Medium rank) are readable on the grey window. Dots and fills keep their color. The dark theme looks as before.
- Checked by hand on a copy of an avatar (dark and light theme, every tab; Organize Apply / Move back / Clean with Ctrl+Z; Collapse all / Expand all; Groups). Not checked: Play mode (Apply / Move back disabled) and Apply all suggestions on an avatar that has suggestions. Green result text is pale in the light theme.
- Needs Toggle Tweak 0.18.5 (release Toggle Tweak first).
- No saved-data change.

### 0.8.7 (2026-11-15)
- Changed: shorter tooltips and help texts (Colliders, Copy and Scan tabs). No behavior change. No behavior change.
- Not looked at on screen: whether the shorter texts fit in every window.
- Needs Toggle Tweak 0.18.3.
- No saved-data change.

### 0.8.6 (2026-11-15)
- Light Editor theme: every orange warning text is a darker orange, readable on the grey window (Copy tab "blocked: ..." lines, Body colliders and Clean notes, collider helper notes, Avatar tab "Poor" rank and the clone-bone collider warning). Status dots and badges keep their color. The dark theme looks as before.
- Needs Toggle Tweak 0.18.3.
- No saved-data change.

### 0.8.5 (2026-11-15)
- Copy tab, Add-ons: a long add-on name is cut with "..." instead of running under the "skipped, already on ..." text on the right; that text is a darker orange in the light Editor theme (readable on the grey window).
- Needs Toggle Tweak 0.18.3 (its new WarningText color; release Toggle Tweak first).
- No saved-data change.

### 0.8.4 (2026-11-15)
- Copy tab, Transforms list: the header text follows the Editor theme (readable in the light theme).
- Needs Toggle Tweak 0.18.0.
- No saved-data change.

### 0.8.3 (2026-11-15)
- Internal cleanup, no change for the user: the transform path helper is shared with Toggle Tweak (3 private copies removed).
- Needs Toggle Tweak 0.17.2.
- No saved-data change.

### 0.8.2 (2026-11-14)
- Copy tab: group headers show a green bar when something in the group is ticked, and the counts are coloured (none / some / all).
  Transforms list shows From (now) and To (after copy) values with P / R / S badges; only the changed axis is yellow (rotation 360 = 0).
  Blocked rows show their reason in orange. "Adjust scale" is disabled when both avatars have the same size.
- Copy tab, Transforms list: laid out as a table. One Object / From (now) / To (after copy) header above all groups, values in
  fixed columns next to the name (From -> To), every other row striped, Check all / Uncheck all on the "Objects that differ" line.
- Clean tab: findings are grouped by origin (add-on name, Avatar, Colliders) with a group tick; new Ask rule "Parameter nothing reads"
  (clears a PhysBone Parameter that no animator layer or expression parameter reads; never for add-on PhysBones, and not offered when
  the avatar's animations could not be read). Avatar and Clean tabs show a blue "Param" badge with a tooltip listing the 5 parameters.
- Copy tab, Transforms list: a group's count shows "n of m ticked, k blocked" (blocked objects can't be ticked, so they are no longer
  counted in m), and objects left out because two objects with the same name sit side by side are counted in a note.
- Copy tab, "Copy from": picking a child object uses its avatar root; a prefab file is refused.
- PhysBone / Collider Balance dropdown: two entries with the same name both show (the second gets "(2)") and either can be picked.
- Make body colliders: a floor plane on the avatar root is found whatever its name, so Make, Move back, Make gives one floor.
- Toggle Tweak actions are recognised by type name, so the "used by Toggle Tweak" note stays right across Toggle Tweak versions.
- Needs Toggle Tweak 0.16.2. No saved-data change.


### 0.8.1 (2026-11-14)
- Copy tab, Transforms: no longer needs a component to be copied. Every object that exists on both avatars (same path) and
  differs in the ticked Position / Rotation / Scale is listed under "Objects that differ"; untick the ones to leave out
  (Check all / Uncheck all). Add-ons, the avatar root and objects an animation or constraint moves are never listed as changeable.
- Copy tab, Other components: the group tick now shows a mixed state when only the VRC Avatar Descriptor is ticked, and
  unticking the group clears the Descriptor too.
- Copy tab: the number next to each type no longer counts the components inside the source's add-ons (they come with the add-on),
  so PhysBones, contacts, constraints and VRCFury show only what is copied by path.
- Copy tab, Transforms list: grouped by body region (Hip, Spine, Chest, Head, Arms, Legs, Other) with a foldout and a tick for each
  group, and "n of m ticked" at the right. The region comes from the source's humanoid bones, or from the bone names without one.
- Copy tab: the counts, the last-copy result and the add-on from/to notes now sit at the right edge of each row.
- Clean avatar without a VRC Avatar Descriptor: picking it (or Detect Avatar with it selected) no longer stops at "Not an Avatar".
  A dialog offers "Add empty Descriptor" (Ctrl+Z undoes it), "Use without one" (then copy a Descriptor from another avatar in the Copy
  tab) or Cancel. The Copy tab shows a note with an "Add empty Descriptor" button while the avatar has none.
  The Avatar field always offers this for a scene object; Detect Avatar only for a selected object that has an Animator or a skinned
  mesh (not a camera or a light). A prefab asset still needs to be dragged into the scene first.
- Needs Toggle Tweak 0.16.2. No saved-data change.

### 0.8.0 (2026-11-14)
- Copy tab, three new groups. Add-on prefabs: the prefabs of the source avatar (GogoLoco, SPS, a prop...) are made again on
  the target from the same prefab, with their property overrides (tick to turn off). One tick for all, one per add-on. A prefab
  already on the target with the same name is skipped and listed, never replaced.
- Add-ons also list UNPACKED add-ons: a direct child of the source avatar with a VRCFury or Modular Avatar component and no prefab
  (SPS, Penetration Contact System...). It is copied as a whole subtree, in the same list (group renamed "Add-ons", marked
  "(unpacked)"), links inside it re-pointed to the target. The same name on the target is skipped, never replaced. "Copy property
  overrides" only applies to prefab add-ons. Behaviour change: with the Add-ons tick on, components inside an unpacked add-on
  (also the VRCFury on SPS itself) no longer copy by path, also when that add-on is unticked or skipped.
- Copy tab from / to: a line "Copy from X -> to Y" above the add-on list, each add-on row says where it lands ("new under Y" or
  "skipped, already on Y"), the report and the Copied message name the target, and the Settings log reads "from X to Y: ...".
- Other components: any other script on the source (VRC Avatar Descriptor, Modular Avatar, VRCFury, Avatar Optimizer...) can be
  ticked, all off at first. The Descriptor is never ticked by the group tick and asks first, naming what it replaces.
- Transforms: Position / Rotation / Scale (off at first) copy the local values onto the objects that got a component. Not the
  avatar root, not add-on objects, not objects an animation or constraint moves (listed in the report).
- One Ctrl+Z still undoes the whole Copy. Needs Toggle Tweak 0.16.2. No saved-data change.

### 0.7.0 (2026-11-13)
- New "Copy" tab: copy PhysBones, PhysBone Colliders, Contact Receivers / Senders and the Unity and VRChat constraints
  from another avatar in the scene onto the avatar of the window. Each component goes to the object with the same path.
  Choose the source (field or "Select from Scene"), tick the types (Common = physics + the constraints the source has,
  All types = the whole list), press Copy. One Ctrl+Z undoes the whole Copy.
- Per type: "Copy GameObjects" (make missing objects), "Remove old" (remove the target's extra components of that type on
  the objects that got a copy), "Adjust scale" (sizes times the avatars' scale ratio; may not work correctly).
- Links inside the copied components (PhysBone root, ignore list and colliders, constraint sources, contact root) point at
  the same-path objects of the target avatar; a link without a partner is cleared and the report says so.
- Never changed: add-ons (Modular Avatar / VRCFury), and components that a Toggle Tweak toggle or an animation controls.
- Needs Toggle Tweak 0.16.2.
- No saved-data change.

### 0.6.1 (2026-11-12)
- Add-on section header: the note is short and always whole ("Clothes · +179 bones · 6 doubled", "edited" when Edit is on); the full text is in its tooltip. Before, a narrow window cut it off.
- Needs Toggle Tweak 0.16.2.
- No saved-data change.

### 0.6.0 (2026-11-12)
- Avatar tab, Modular Avatar outfits: each add-on section says what it adds (for example "+181 bones into Armature")
  and how many of its colliders are doubled.
- An outfit collider on a bone that merges into an avatar bone that already has a collider gets an orange "Double"
  badge (the tooltip names the avatar collider), and an orange line under the stats lists them per outfit.
- A yellow line warns when a Modular Avatar component on the avatar's own objects (its Armature or body mesh) makes the
  avatar's own PhysBones read only.
- New "Edit" switch on each add-on section header (off by default = read only): when on, Clean, Set and Body colliders
  can change that add-on's PhysBones and colliders, on the scene's copy (prefab overrides, never the source prefab).
  Organize never moves add-on components. One Ctrl+Z step; renaming the add-on object turns it off.
- Saved data: new list `editedAddons` in the Component Tweak data asset (empty by default; older assets load unchanged).
  Needs Toggle Tweak 0.16.2.

### 0.5.0 (2026-11-12)
- Avatar tab: left / right twins are one row (`Sleeve_L/R`), with summed numbers and an L/R chip; the tooltip lists both
  sides. Ticks, the group menu and 'Set body part' change both. Show > 'Left/right on one row' turns it off (on by
  default). Works in every section, add-ons too (read only rows stay read only).
- Avatar tab: the Colliders section is split by body part (Head / Torso / Arms / Legs / Off-map) when the avatar has 8
  or more colliders and a Humanoid rig. Each part starts open and shows its checks; twins pair up inside a part.
- No saved-data change. Needs Toggle Tweak 0.16.2.

### 0.4.0 (2026-11-12)
- New on the Colliders tab: **Body colliders**. It measures the body mesh as it looks now and fits one sphere or capsule
  per body part (head, neck, chest, upper chest, spine, hips, shoulders, arms, hands, legs, feet). Body mesh: Auto or
  Choose (one or more meshes); Size 70 - 130 %; Same left and right. Humanoid avatars only.
- 'Make N colliders' creates them under "CT Colliders" as "COL <part>" and uses them instead of the old colliders on the
  checked parts, as one Ctrl+Z step with a Clean history report. An old collider is replaced when it is the same body
  shape; another shape (breast, butt, skirt collider) is kept unless you check it; blocked ones (toggle, animation,
  add-on, Global) always stay. Old colliders no PhysBone lists any more are removed. Contacts are never touched.
- Auto checks only the parts a PhysBone can reach and use (skirt, tail -> hips, legs, feet; breasts -> arms; sleeves ->
  hands; hair -> head, shoulders, chest); those PhysBones get the new collider. A part no PhysBone uses is not made.
- Parts and old colliders are grouped by region (Head / Torso / Arms / Legs) with a tick for the whole region; a left /
  right pair is one row.
- Chains table: which PhysBones get the new colliders, one tick per chain and region, by keyword group (folded at first),
  with the change in collision checks. Add-on PhysBones are shown greyed and never changed.
- Floor: an optional part and its own column in the chains table, never checked by default. Make adds one plane
  "COL Floor" at the avatar's feet to the checked PhysBones; a floor plane already named "COL Floor" is used again.
- 'Ignore shrink blendshapes' (shown only when some are on): measures the full body under the clothes. The avatar is not
  changed.
- Preview shows it in the Scene view: new green, replaced red, kept grey. The Make dialog shows the stats and the
  collider rank now -> after.
- Avatar tab: big groups get sub-groups on their own (by parent bone, else by name), folded at first; a search or filter
  opens them.
- Clean: the Allow Grabbing / Allow Posing rules are gone (the Set menu does it). Body map: parts with only colliders can
  be clicked; an empty list says why.
- Shorter texts and tooltips everywhere.
- Needs Toggle Tweak 0.16.2.

### 0.3.0 (2026-11-11)
- New window layout: Avatar | Clean | Colliders ... Settings. The Organize and Console tabs are gone (their parts moved).
- Avatar tab (Scan + Organize in one): one list grouped by Organize group (then add-ons, then colliders). Each row: tick,
  Organize dot (green moves / blue done / orange blocked), name, numbers, badges, group popup. Groups... / Move back /
  Apply on the Organize line. Section tick-all boxes; Check menu (All shown, None, Same settings); Show menu (add-ons,
  only TT / off / unused / shared).
- Badges cut to three: Off, TT, Add-on (colliders: Unused, TT, Add-on). Allow Grab / Pose / Is Animated are in the name
  tooltip.
- Set menu: turn Allow Grabbing, Allow Posing or Reset When Disabled on or off for the checked PhysBones (one Ctrl+Z).
- Body map: smaller, with a bigger head, ears and wings; it filters the list now (click a part or an off-the-map chip:
  Clothes, Accessories, Add-ons, Other) and is coloured by collision checks. Set body part is in the row's right-click menu.
- A click on a name shows the object in the Hierarchy and the Inspector.
- Clean: Ask rules first (open), Safe rules folded with what they save, rules that found nothing on one grey line.
  Buttons and Collapse / Expand All on one row under the stat boxes.
- Colliders tab: 'Collider helper' is now PhysBone Balance and 'Collider users' Collider Balance. New 'Apply all
  suggestions' removes every suggested collider from every list at once (one Ctrl+Z); chains a toggle or animation
  switches are left for PhysBone Balance. The unreachable / redundant collider rules left Clean.
- Settings holds the recent actions and the Clean history. One Rescan button in the header. The heatmap is removed.
- Needs Toggle Tweak 0.16.2.

### 0.2.7 (2026-11-11)
- Collider helper: 'Mirror to <twin>' opens the left/right twin with the same choices; 'Missing (legs / arms / chest, in
  reach)' offers the avatar's own colliders a skirt, breast or long-hair chain doesn't list (one per body bone); two
  near-identical colliders: the copy is suggested; a note when a toggle switches the chain or collider.
- Clean tab: new 'Collider users' section (pick a collider, see every PhysBone using it, remove it where it can't reach).
- Clean rule 'Empty or repeated collider slots' also removes a collider listed twice in one list.
- Body map: Modular Avatar Merge Armature body add-ons are placed by the bone they merge into.
- Needs Toggle Tweak 0.16.2.

### 0.2.6 (2026-11-11)
- Uses Toggle Tweak's shared code (needs Toggle Tweak 0.16.0): action log store, Undo groups, avatar detection, data file
  name, Toggle Tweak data lookup, and the window header, tab bar, tab area and help box. No change in what the tool does.

### 0.2.5 (2026-11-11)
- Collider helper and Clean: chains or colliders scaled to 0 (hairstyles hidden by a toggle) are not judged; the helper
  says so. Before, every body collider looked out of reach for them.
- Arm and leg colliders (and chains on a limb) count as anywhere within the limb's length of the shoulder / hip, not
  only where they are in this pose: a hand collider near the hair is kept.
- Clean stat boxes show the PC rank ("Poor -> Medium"); the collider helper shows the avatar's collision checks and
  rank after its drops.

### 0.2.4 (2026-11-11)
- Body map: add-on PhysBones named like an extra (wings, horns, tail, ears) show on it; wings sit on the back; the front
  head shows the hair; earrings are accessories, not ears.
- Body map colliders: the position comes from the collider's Root Transform (left / right were swapped for some), and a
  middle item named only "Chest" counts on the chest, not on both breasts.

### 0.2.3 (2026-11-10)
- Narrow window: the stat boxes show as 2 x 2; empty collider slot warnings are one line (the list is in its tooltip).
- Body map Extras checkboxes sit right after their names.
- Avatar Data keeps its avatar after Play mode (also while leaving Play mode).

### 0.2.2 (2026-11-10)
Package author set to Sildar.

### 0.2.1 (2026-11-10)
Window header shows the package version (0.2.1).

### 0.2.0 (2026-11-09)
First package version (moved from Assets/Sildar/ComponentTweak; script GUIDs unchanged).

## Texture Extractor history

### Unreleased
- Internal cleanup, nothing changes in the window: the Update button colour is a named style colour (`GreenButton`, same green as before). No saved-data change.

### 0.16.0 (2026-12-11)
- New: Sync works for lilToon materials. Pick a lilToon source and the Sync tab shows the same three sections (Color & Normals, Shading, Outlines) with lilToon's own groups (Shadow, Rim Shade, Backlight, MatCap, Rim light, Emission, ...); targets must be lilToon too (a Poiyomi or other-shader target gets an orange dot and is skipped: "Skipped: 1 other shader"). The source warning now reads "not a Poiyomi or lilToon material"; lilToon Multi is not supported yet. The find button (copy a name for Poiyomi's Search box) shows for Poiyomi sources only. Outlines copy to any lilToon target, but only an outline shader variant draws them. Clicked on lilToon test materials: Shadow copied, one Ctrl+Z took it back. No saved-data change.

### 0.15.1 (2026-12-02)
- Avatars with locked Poiyomi materials: Sync starts on the first unlocked Poiyomi material, and when every Poiyomi material in the list is locked it says so in one box ("All 15 Poiyomi materials here are locked. Unlock them in Poiyomi to use Sync"); with a locked source the sections say "source locked" (before: "not in this shader", which was wrong). Extract shows one note above the cards ("15 locked materials (orange dot): ...") instead of the same warning box on every locked card. Cleaner says "locked material(s) skipped" once, in its box (the line after Scan no longer repeats it; the Log keeps it). No saved-data change.
- Mask from Mesh: a renderer with several materials starts with the first material ticked only (all ticked made masks white where layouts overlap); the Mask "Avatar" field starts with the Add section's avatar; Create shows the progress bar from 2048 px. Extract: a card whose material has unused slots says so ("clean them in Cleaner first, or the copy keeps them"). Split / Pack: the Max Size note says which size to raise it to. No saved-data change.
- No saved-data change.

### 0.15.0 (2026-11-30)
- New: an Update button in the window header when GitHub has a newer Texture Extractor release than the installed one (projects that use the GitHub URL; never for a local folder). One click asks first (Update / Cancel / What's new), then Package Manager installs the new tag. Checked once a day, silent when offline. No saved-data change.
- Internal cleanup, nothing changes in the window: the identical-texture scan (Use one file for all) and the Sync tab's shader section reader are split into short named steps (same groups, same sections). No saved-data change.

### 0.14.1 (2026-11-29)
- Cleaner: after Scan the bar shows the counts in full ("2 unused, 0 missing, 2 identical"); before, a long message next to them repeated the same counts and cut them off. The message now only adds what is new (locked materials skipped, identical scan cancelled); the Log keeps the full line. No saved-data change.

### 0.14.0 (2026-11-28)
- Sync tab: Collapse all / Expand all are the same small triangle pair as in Toggle Tweak and Component Tweak (icons instead of text; the tooltips keep the names). No saved-data change.
- Select vertices window: the Scene brush Size and Falloff sliders show only while "Paint in Scene" is on, and the hint fits one line. "Paint on texture" is a check box like "Paint in Scene". Texts: 28 long tooltips are now one short sentence. No saved-data change.
- Internal cleanup, nothing changes in the window: the long Mask UV window build, the Extract Add section build, the Copy / Move run and the duplicate merge are split into short named steps (same elements, same order, same Undo step, same saves); two test-only pick-row helpers are gone and two comments are corrected. No saved-data change.
- Cleaner: after Scan the bar also shows the identical-textures count ("2 unused, 1 missing, 3 identical"). No saved-data change.
- Copy / Move: when something fails, the message line says "See the Console for what failed." and no extra dialog pops up. No saved-data change.
- Extract "Into output folder": the help box is one short sentence per mode (plus the undo warning for Move); the details stay in the confirm dialog. No saved-data change.

### 0.13.2 (2026-11-28)
- Fold arrows have the new flat look: no grey square, a bigger triangle (right = folded, down = open) that turns light blue under the mouse. No saved-data change.
- Internal cleanup, nothing changes in the window: Mask > Selection has one triangle finder (an unused second one is gone). No saved-data change.
- Internal cleanup, nothing changes in the window: the long Copy / Move run is split into short named steps (same report lines, same files, same Undo step). No saved-data change.

### 0.13.1 (2026-11-28)
- Material Cleaner: one button for one job. The header "Rescan" is gone from this tab; "Scan" now reads all materials again first, then fills the three sections (what Rescan did there). Rescan stays on Extract and Sync.
- The Material Cleaner "Scan" tooltip and its Log line now name identical textures too (Scan always filled all three sections). The README no longer names the removed "Region" tool or the old Source / Action boxes.
- No saved-data change.

### 0.13.0 (2026-11-27)
- The Materials tab is gone: its list sits in the Add section above Extract, Cleaner and Sync, as one row: "N materials" (a fold that opens the list, with show and remove per material; it starts closed and scrolls after about 8 rows), Add Selected and a new Clear (takes every material out of the list; no file is touched). A window that was on the Materials tab opens on Extract after the update; the other tabs stay as they were (saved tab number: new field, the old ones are read once).
- Extract: the option under Copy / Move is now two fixed boxes, one per mode: Copy shows "Assign the copied textures to the material slots", Move shows "Copy shared textures instead of moving them". Each keeps its own saved choice (the saved keys are unchanged, so no choice flips).
- Material Cleaner: the Scan note counts locked materials and other `Hidden/` shader materials apart, so a `Hidden/` material that is not locked is no longer called locked.
- Extract and Mask: one Output folder row on both tabs (path, "..." to pick, "Clear"). Extract empty = a folder next to each material, Mask empty = next to the texture. Extract's folder field is no longer a drag-and-drop field: pick the folder with "...". A folder made outside Unity (not imported yet) is kept on both tabs; Assets itself is refused.
- Extract Copy / Move is faster: all files are copied or moved in one asset batch, then the slots are set (a 20-card Copy test: next to the materials 5.5 s -> 2.9 s, into an output folder 8.6 s -> 4.3 s). Material files are still moved / copied one by one. Results, names ("Body 1.png") and Ctrl+Z are as before. No saved-data change.
- Add Selected adds the picked materials sorted by name like the Project window (Mat2 before Mat10), not in the order they were clicked. No saved-data change.
- Faster, nothing looks different: the Sync tab works out its preview once when it opens (was four times); the UV select window queues one redraw at a time while you brush; the Mask tab's small preview pictures are freed when you open another tab. No saved-data change.

### 0.12.0 (2026-11-27)
- UV select window: the "Region" tool is gone; Box with "Whole islands" picks the island under a click (or the islands a box touches), the same island Region took. Mask texts no longer name Region.
- Extract: "Select all" and "Select none" are one "Select all" box ([x] / [ ] / [-]); each material card has a box left of its name instead of "All" / "None". A row box click updates both at once. No saved-data change.
- Header "Rescan" shows only on the tabs that read the material list (not on Mask and Log). On Material Cleaner it now runs the full Scan, so Identical textures is filled too instead of being cleared.
- Material Cleaner: the grey paragraphs under Unused references and Identical textures are gone; their text is in the section titles' tooltips.
- Sync: the "Show textures" group is now "Textures". The find button (copies the name for Poiyomi's Search) has a copy icon instead of the magnifier, and is gone on the "General" and "Textures" groups, which Poiyomi's Search can not find.
- Mask, Adjust Texture: "Bake again" is now "Replace this file", and it shows only for a file made by Bake (hidden for a plain texture). The Mask tab's tooltip names all three cards.
- Old code for greyed-out tabs removed (every tab was already open). No saved-data change.
- Text changes only: check boxes are now "checked" / "unchecked" everywhere, not "ticked" / "unticked" (Sync, Mask, UV select; the Sync help line says "look at the preview"). No saved-data change.

### 0.11.1 (2026-11-26)
- Material Cleaner: "Nothing found yet. Press Scan." and the other empty messages are now a grey line like on Materials and Sync, not a blue info box. The Materials list's "No materials yet." line sits a little more to the right, like the others. Colours are unchanged. No saved-data change.

### 0.11.0 (2026-11-26)
- Sync: the section's "None" button is gone (its box unticks the whole section); "Plain values" and the find buttons now sit right after the names, the count stays at the right edge. Group and value rows line up from the list level.
- Material Cleaner: the ping of an issue card and the "Merge" of an identical-files group sit right after their names.
- Extract: a texture row reads box, "Shared" dot, preview, name (the dot was at the end of the row).
- No saved-data change.

### 0.10.2 (2026-11-26)
- Material Cleaner > Identical textures: the per-group button is now "Merge" (was "Use one file for all"), its dialog button "Merge", and the Log line "Merge identical textures", so one action has one name. No saved-data change.
- Mask from textures: a smaller texture is sampled from the centre of each output pixel. When the sizes are not a whole ratio (for example 4 wide into 6 wide) a value can move by one source pixel against masks made before; whole ratios give the same result.
- The action log, the saved window state and the saved mask paint now write a warning to the Console when they can not be read or written (they still start empty), instead of failing silently.
- Icon size slider: the fold, ping and "x" icons keep their size; only the material icons change.
- The "x" on an Extract card and the "x" in the Materials list now do the same thing (scans reset, the Add field that held the material is emptied).
- Merge identical textures re-scans the Missing list when it was scanned; the "Bake again" dialog has the tool title.
- Mask, From mesh: swapping the mesh on the same renderer resets the ticked materials and bone picks; a bone deleted in the scene shows "(deleted bone)" instead of throwing.
- Mask, Paint in Scene: when the tool turns Paint off (source or mesh changed), the UV window's Paint box unticks too.

### 0.10.1 (2026-11-25)
- Copy to folder: a file with the same bytes is reused only when it also imports the same way (texture type, sRGB, alpha); otherwise a copy is made.
- Remove unused / Clear missing check each slot again right before they touch it; a slot that is used or loaded now is skipped and listed in the report.
- Sync skips a material that was destroyed after the plan was built; the others still get their values.
- Mask from textures: a new mask file whose import setup fails is removed instead of staying as an sRGB compressed file.

### 0.10.0 (2026-11-25)
- Sync tab: the targets are grouped by mesh. An avatar added on the Materials tab keeps the mesh of each material; one group per mesh, "Other materials" last (materials added on their own or from a folder). A group box ticks or unticks its whole mesh ([x] / [ ] / [-]); a material on two meshes shows in both with one shared tick.
- Sync tab: Collapse all / Expand all and the search sit on the Targets bar, a "Select all" box under it (replaces All / None). Locked materials show an orange dot ("Locked shader."), a greyed row and box, and group / Select all ticks skip them.
- Sync tab: with fewer than two materials the tab says "Add a material." (grey text, no help box); a search with no hit says "No match.". The skipped part of the summary line is orange, its reasons in the tooltip.
- The window session (kept through a script reload) also keeps each material's meshes and the group folds. No saved-data change on disk.

### 0.9.0 (2026-11-25)
- New: RGBA Maker Split / Pack and Adjust Texture warn when a source is imported compressed or as a normal map (its values are not the file's), with a "Read uncompressed" switch that reads the PNG / JPG file itself. Import settings are not changed.
- Mask from Mesh: the painted layer is kept per UV channel and survives script reloads and Play mode for the session; painting honours Invert; the island weights option is removed.
- Distance weights are cached (Create reuses Measure); the UV window caches edge pairs until the selection or mesh changes; "Find identical" is removed from Cleaner.
- No saved-data change (the paint layer only gained a UV channel field).

### 0.8.6 (2026-11-25)
- Extract tab: the texture rows use the shared pick row with a preview (box, preview, text). Same look and positions; the box of an ignored texture is hidden but keeps its place.
- Mask > Mesh: "Include children" / "Invert" sit under an "Options" bar, apart from the bone pick list.
- Sync tab: section, group and value rows use the shared pick row (same indents).
- No saved-data change.

### 0.8.5 (2026-11-24)
- Sync tab: the section box is a real group box. It shows [x] / [ ] / [-] from the properties ticked under it; a click on [ ] or [-] ticks every copyable property of the section, on [x] unticks them. The old "section off" switch and its "off" text are gone (nothing ticked says "nothing ticked").
- A Sync session kept across a restart of the editor no longer remembers sections that were switched off: their ticked properties are copied.
- No saved-data change (the window session lives only until the editor closes).

### 0.8.4 (2026-11-24)
- No saved-data change.

### 0.8.3 (2026-11-24)
- Check boxes: the text sits left of its box ("Text [x]"): the Copy / Move option, the Extract texture rows and the Sync targets, sections, groups and properties (the box follows the name).
- Fold arrows have no tooltip anymore.
- Pick lists: Sync, Extract and the Mask bones use the shared pick row, so every box is 18 px and lines up under its group's name. The Mask bones list has the box first, then the bone name.
- Sync: the section and group boxes are greyed until a target that can get values is ticked (hover: "Tick a target first."); before, they seemed to do nothing. A locked target's box is greyed with "Locked: unlock it in Poiyomi to sync it."
- Sync: a section's box keeps its place when its count text changes ("off", "3 of 9 differ in the targets").
- Unticked boxes on the dark section bars have a brighter border.
- No saved-data change.

### 0.8.2 (2026-11-24)
- The window tab always reads "Texture Extractor" (it showed "TextureExtractorWindow" when the window was restored from the layout or opened another way).
- No saved-data change.

### 0.8.1 (2026-11-24)
- Buttons sit next to what they act on (same rule as Toggle Tweak and Component Tweak): the ping button right after the material name in the Materials list and on Sync targets, All / None / ping right after the material name on Extract cards, and the Cleaner section buttons right after their titles. Status dots, counts, notes and the remove button stay at the right edge.
- No saved-data change.

### 0.8.0 (2026-11-23)
- Window tabs renamed and ordered: Materials, Extract, Cleaner, Sync, Mask | Log (were Materials, Texture Scan, Material Cleaner, MatSync, Mask | Log). The open tab is kept between sessions, also from an older session.
- Mask tab: the From mesh card is in titled blocks (Mesh, White where, Edges, Preview, Save); Output folder is one row at the top of the tab. The UV select window toolbar is in blocks (View, Tool, Brush, Selection).
- Sync tab: four sections (Source, Targets with search and All / None, Sections to copy, Preview with the change count, folded at first).
- Cleaner tab: the three sections share one shape (title with found count, short line, own buttons). Scan also finds identical textures; Find identical rescans only that section.
- Code split into smaller files (From mesh, UV select window). No behavior change.
- Mask tab: the Assign to material card is removed (put a saved mask into a material slot in the material's Inspector).
- UV select window: the Scene paint controls are a titled block "Scene brush" like the other blocks; the vertex count is redrawn right after Ctrl+Z.
- Fix: with the Mask from Mesh renderer (or its avatar) deleted in the scene, every Ctrl+Z in the editor threw an error from the Texture Extractor window; the card now reads the renderer list again.
- Fix: UV select window, Paint on texture: Ctrl+Z of "Clear painted" brings the painted pixels back (it emptied the layer), and every stroke and every Clear is its own Undo step. The window redraws after Ctrl+Z, also after a script reload.
- Mask tab, From mesh, "White where": two new sources. Axis gradient: white fades along X / Y / Z (world or the mesh's own axis) from a From to a To position in cm (From above To runs it the other way), Linear or Smooth. Curvature: white on convex edges, concave creases or both, with a Strength slider (measured on the mesh itself; UV seams do not split it). Both work with Facing, Soften on mesh, "To selection" and the live preview like Bones, Blend shape and Distance.
- Materials tab: the drop box always shows its text (it was empty until something was dragged over the window) and sits centred in its card.
- No saved-data change.

### 0.7.1 (2026-11-23)
- Mask tab, Output folder: after you pick a folder the old warning is replaced by "Output folder: <folder>." (Clear says "next to the texture"). A folder you made in Explorer is imported at once instead of being refused. The chosen folder is kept between Unity sessions (it resets when the folder is gone).
- No saved-data change.

### 0.7.0 (2026-11-22)
- New Mask tab: makes grayscale mask textures for an avatar mesh and splits / packs RGBA masks. Every file is a new PNG (grayscale masks are saved linear and uncompressed); nothing is overwritten.
- RGBA Maker card with two modes picked at its top. Pack ("R, G, B, A -> RGBA"): one column per output channel (texture, the channel taken from it, Invert, preview), then a preview of the packed picture, the file name and Pack. Split ("RGBA -> R, G, B, A"): the texture and its preview, then one grayscale file per ticked channel, Invert and Split.
- Colored R, G, B, A icons on every channel (RGBA Maker, Levels). Columns share the card width; previews are larger.
- Every Mask card has its own buttons at its bottom right (Pack / Split, Bake again / Bake, Preview / Create mask, Assign); the Mask tab has no bottom bar. All labeled rows of the tab start their fields on one line.
- Assign: the Slot list shows the shader's plain names (Poiyomi's "--{...}" metadata is cut off). The default material follows the From mesh renderer until you set one by hand.
- From mesh: the Scene view brush stops when you leave the Mask tab or fold the card. The picked renderer stays picked when renderers are added or removed; a deleted one or a swapped mesh is read again before Preview / Create mask. After a script compile the mesh is read again. A long brush stroke saves the selection once, at the end. A changed setting clears the old preview. Create mask at 4096 / 8192 shows a progress bar.
- Levels: Bake again keeps the import settings you gave the baked file (only its recipe and a too-small Max Size change). Bake again is greyed out with the reason when the original file is gone.
- Output folder: a folder next to Assets (for example AssetsBackup) is refused when you pick it.
- Unity's object picker: each click on another texture now changes the field (before, only the first pick took).
- Levels: black point, midpoint, white point, output min / max and Invert per channel, with a before / after preview. Bake writes a new file; Bake again starts from the original file, not the baked one.
- From mesh: pick a renderer, its submeshes and a UV channel, then where the mask is white: a vertex selection (UV select window), bone weights, a blend shape or distance from another mesh. Edge Soft / Hard, Soften on the mesh (no seams at UV cuts), threshold, Invert, padding and blur, resolution up to 8192. Preview, then Create mask.
- Selection: the UV select window shows the material's texture under the UV wire (pick another texture, Opacity, Show mask draws the finished mask) with the selection filled in red. Tools: Brush (size, Falloff for partial amounts), Box, Border (the outline of an island) and Region (a whole UV island); Replace / Add / Remove buttons for Box, Border and Region; the right mouse button deselects. Whole islands, Grow / Shrink, Invert, Clear. It has the material and the UV channel to work on, and a "Paint in Scene" row (the Scene view brush: Add / Remove, size, falloff; one Ctrl+Z per stroke).
- Mirror (Off / X / Y / Z) in the UV select window: every change of the selection is repeated on the mirror partner vertex across the plane of the mesh, also for the Scene brush, in the same Ctrl+Z step. A note shows how many vertices have a partner.
- From mesh: Bones, Blend shape and Distance have "To selection" and "Add to selection": the vertices that source makes white become the selection, to fix with the brush. The "UV islands" source and its list are gone (use Region or Whole islands in the UV select window); Selection is the default source. Settings that change the mask now clear the old preview.
- Assign to material: puts a mask into a texture slot of a material (slots with "mask" in the name come first). One Ctrl+Z undoes it. A material inside a model file, a read-only package or a built-in material is refused with the reason.
- Every Mask card folds (RGBA Maker, Levels, From mesh, Assign); the tab keeps its scroll position.
- No saved-data change.

### 0.6.0 (2026-11-21)
- Layout like Component Tweak: no title row in the tabs; the main action of each tab (Add Selected, Copy / Move, Scan and Remove unused, Apply) is in a bar under the list, aligned right. Select all / none and Clear log sit at the left of the list's own row. Every tab is open, also with an empty list.
- Add card: it is the header of every tab except Log. It has no title and no Clear button. The drop box shows its text only while you drag, and accepts materials, folders and avatars. The Material / Folder / Avatar rows show only when filled. Setting one back to None, deleting the asset, or pressing the x on a list row takes its materials out of the list. The material list is a striped list.
- The Sync tab is now MatSync. Source and targets are one card: the source row is its header (with a fold arrow), then Targets with the search bar and All / None above the list. The "source -> n targets" line is gone.
- MatSync, sections to copy: one checkbox per group replaces its All / None buttons. A dot on every value, group and section row compares the source with the ticked targets, ticked or not: orange = differs, green = the same (applied), grey = cannot compare, dark = switched off in the source. Group rows are a darker band, value rows alternate two greys. A magnifier on every row selects the source material and copies the name, to paste into Poiyomi's own Search box.
- MatSync copies the source's Poiyomi Animated / Renamed marks to the targets (shown as A / RA in Poiyomi's gold at the right of the row). A mark the target has but the source lacks is never removed.
- No saved-data change.

### 0.5.4 (2026-11-18)
- Material Cleaner: Missing References is now a section of this tab (no separate tab). One Scan finds unused and missing references; Clear missing is in its section bar.
- Remove unused, Clear missing and Copy / Move are each one Ctrl+Z (copied or moved files stay; Undo restores the material slots).
- Sync: the tab builds one plan per change (faster with many targets).
- No saved-data change.

### 0.5.3 (2026-11-17)
- The material list stays through a script compile and Play mode: ticked textures, folded cards, the open tab and the Sync choices (source, targets, search, ticked properties) come back. Closing the window still empties it.
- Remove unused, Clear missing and "assign the copies" skip materials that cannot be saved (inside a model or package, or locked by version control) and say how many were skipped, instead of reporting a false success.
- Every action saves only the materials it changed. Before, other unsaved work in the project was saved too.
- Sync: Apply asks once, with the numbers of the preview.
- Copy / Move show a progress bar.
- Texture Scan: a card's fold, All or None button rebuilds only that card.
- Identical textures: the Log names the files that are no longer used; the full paths are in the Unity Console.
- Code clean-up (the Output folder code split into steps, shared helpers). No behavior change.
- No saved-data change.

### 0.5.2 (2026-11-17)
- Material Cleaner: a material with a missing or broken shader (pink) is skipped and counted. Before, every texture of it was listed as unused and Remove unused emptied it. Generated "Hidden/" shaders and Poiyomi-locked materials are skipped too (one lock check on every tab).
- Missing References: a texture whose file is still there (it only failed to load) is not listed, so Clear missing cannot drop it.
- Copy / Move next to the material: materials inside a model (FBX) are skipped (extract them first). The materials are read again before Copy / Move, so a slot you changed since the scan keeps your texture. Copy run again reuses the identical file instead of making "Tex 1.png".
- Output folder: the Assets folder itself is refused. Copy "Materials and textures" after a "Materials only" copy now copies the textures of that copy. Folder names never end with a dot.
- Identical textures: the list is dropped after every change (Copy / Move, Clean, Sync, Ctrl+Z, Rescan), so "Use one file for all" never works from an old list; Ctrl+Z no longer reads all files again. User data and AssetBundle names no longer make copies look different. Files are read once until they change.
- Sync: keywords follow Int values too, and a target with the right value but a wrong keyword is fixed. Keywords come from the target shader's own settings (other Poiyomi versions). Plain [Toggle] properties set their keyword. The source's "animated" mark is added to the target (never removed).
- Window: Rescan also reads the Cleaner and Missing results again and clears the old result line; a closed help box stays closed until Unity restarts; picking the same material or folder again after removing its card adds it.
- No saved-data change (the unused saved-tab setting is no longer read).

### 0.5.1 (2026-11-15)
- Light Editor theme: green message lines (unused removed, missing cleared, Extract and Duplicates results, Sync applied) are readable on the grey window. The dark theme looks as before.
- No saved-data change.

### 0.5.0 (2026-11-15)
- Changed (look): new window layout like Toggle Tweak. The material list is now the first tab, "Materials"; the other tabs are greyed until it has materials. One action bar under the tabs on every tab shows what is picked, the last message, and the main action on the right (Copy / Move, Scan, Remove unused, Clear missing, Apply, Add Selected). The "Console" tab is now "Log".
- Changed: the window follows the light theme (text, boxes, tab bar and icons are readable on a light window).
- Changed: shorter help texts that match the button names.
- No saved-data change (the saved tab keeps its meaning).

### 0.4.8 (2026-11-15)
- Changed: shorter tooltips and help texts (Extract, Duplicates and Sync tabs). No behavior change. No behavior change.
- Not looked at on screen: whether the shorter texts fit in every window.
- No saved-data change.

### 0.4.7 (2026-11-15)
- Fix (Sync): check boxes declared as ThryToggle(_) (Poiyomi rim light feather toggles) no longer set a shader keyword named "_".
- No saved-data change.

### 0.4.6 (2026-11-15)
- Fix (Sync): the shader keyword is now right for drop-down values with spaces (for example Lighting Mode "Multilayer Math") and for check boxes declared as ThryToggle(KEYWORD, true).
- Fix (Copy): a texture used in more than one slot of a material is now put on the copy in every slot.
- Fix: "Remove unused" and "Clear missing" scan again before their dialog, so a slot that became used after Scan is not removed; with nothing left they say so instead of showing an empty dialog.
- Fix (Sync): materials that do not use Poiyomi are left out of the targets and counted as "not Poiyomi" in the skips.
- No saved-data change.

### 0.4.5 (2026-11-13)
- Fix: collapsing the "General" group of a section also collapsed the whole section (both used the same saved fold key).

### 0.4.4 (2026-11-13)
- Fix: pressing "Plain values" or a group's "All" in a section whose tick box is off now switches the section on (before, nothing seemed to happen).

### 0.4.3 (2026-11-13)
- Fix: "Plain values" skipped the whole Matcap and CubeMap look, because every `_Matcap...` / `_CubeMap...` value was taken for a companion of the texture. A texture's companions now come from the list Poiyomi stores with it.
- Sync now protects the avatar's own masks, AO and packed maps: values of textures with a mask layout or packer drawer, mask channels / UV / pan / levels and AO strengths are never ticked by "Plain values" or "All". They show a yellow "protected" tag and can still be ticked by hand.
- "Plain values" now also ticks the Matcap 0-3 and CubeMap images (the look). Other textures stay unticked.
- The summary warns when copied values go into a group that is switched off in the targets (for example Matcap 2): "Switched off in the targets: ...". Tick the group's Enable row if you want it turned on.
- No saved-data change.

### 0.4.2 (2026-11-13)
- Sync: nothing is ticked at the start any more. Each section has "Plain values" and "None" buttons; each group has "All" and "None".
- Sync preview: each row shows its group before the property name; the preview list is taller.
- Fix: the Sync sections could stay greyed after a recompile, because an empty list was remembered while the Poiyomi shader was still loading. They are read again until they are found.
- No saved-data change.

### 0.4.1 (2026-11-13)
- Fix: Sync tab sections (Color & Normals, Shading, Outlines) could stay greyed with "not in this shader" after picking a new source material, even though the shader has them. They now read again whenever the source changes.
- No saved-data change.

### 0.4.0 (2026-11-13)
- New Sync tab: copy the values of whole Poiyomi sections (Color & Normals, Shading, Outlines) from one source material to many target materials. Pick the source and the targets from the Source box list, tick the sections and single properties, check the preview (old -> new, grouped by material), press Apply. One Ctrl+Z undoes it; the Console tab logs it.
- Sync does not copy textures, masks or the section on/off switches unless you tick them (they are unticked at the start), so body and face keep their own. Texture scale and offset travel with a ticked texture.
- Locked (optimized) Poiyomi materials are skipped as targets and cannot be a source. Poiyomi Animated / Renamed marks (material tags) are not copied. Different Poiyomi major versions get a warning dot.
- The Console tab is now the 5th tab, and the window is at least 640 px wide so the tabs fit on one row.
- No saved-data change.

### 0.3.0 (2026-11-13)
- New "Add Avatar" row in the Source box: adds every material used by an avatar (scene object or prefab).
- New "Output folder" in the Action box: Move or Copy every material of the list into one folder, with its textures in a subfolder named after the material and shared textures in `shared textures`. Copy leaves the originals untouched.
- Output folder: choose Materials and textures / Materials only / Textures only. Running again into the same folder skips what is already there (no "Name 1.mat" duplicates). The confirm dialog warns about locked Poiyomi materials.
- The first tab is now called Texture Scan.
- The Material Cleaner tab has two sections, each with its own title bar and buttons: Unused references (Scan, Remove unused) and Identical textures (Find identical, Merge all).
- Material Cleaner: new "Find identical textures". Finds texture files with exactly the same bytes (different names / GUIDs) among the materials in the list, and "Use one file for all" (or "Merge all") points every slot to one keeper file you choose. Files with different import settings are listed apart and never merged. Ctrl+Z reverts it. No file is deleted; the Console tab lists the files no longer used by the list.
- No saved-data change.

### 0.2.0 (2026-11-12)
- The menu is now Tools > Sildar > Texture Extractor, like Toggle Tweak and Component Tweak (was Tools > Texture Extractor).
- Fix: in a low window the source box was squeezed and drew over the tab title; it now keeps its height and the card list scrolls.
- The window is rebuilt in the look of Toggle Tweak / Component Tweak (UI Toolkit): header, tab bar, cards, colored status dots, tooltips on every button, closable help box.
- New Console tab: recent actions of this Unity session (scan, copy, move, clean), with a Clear log button.
- Rescan moved to the header. Select all / none, icon size and the selected count are on the Texture Extractor tab.
- Copy with "assign the copies to the slots" now asks first. The clean-up dialogs say that Ctrl+Z reverts it.
- Fix: after Ctrl+Z / Ctrl+Y the Material Cleaner, Missing References and texture cards update at once (they showed the old result until Scan).
- Fix: with "Copy shared textures" off, a texture shared by several materials now moves to the folder of the FIRST material, as the help text said (it ended in the last one before).
- The code is split into scan, transfer and window parts, with 22 automatic tests (the project must list this package in `testables`).
- No dependency on Toggle Tweak: the style helpers are copies (see STYLE.md).

### 0.1.0 (2026-11-12)
- First package version. Moved from a loose script in a project (`Assets/Editor/TextureExtractorWindow.cs`); same script GUID.
- Namespace is now `Sildar.TextureExtractor`.
