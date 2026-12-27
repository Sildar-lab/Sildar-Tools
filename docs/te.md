<p align="center"><img src="images/sildar-logo.png" alt="Sildar Tools logo" width="72"></p>

# Texture Extractor guide

[Home](../README.md) · [User guide](user-guide.md) · [**Toggle Tweak**](tt.md) · [**Component Tweak**](ct.md) · **Texture Extractor**

**Texture Extractor** works on materials and textures. Its main feature is **Mask from Mesh** in the **Mask** tab: it draws a mask texture straight from your mesh, so it fits exactly. It also copies the textures of your materials into tidy folders, cleans texture slots, and copies shader settings from one material to others. It does not need the VRChat SDK.

Open it from **Tools > Sildar > Texture Extractor**. To start, see [Make a mask from the mesh](#make-a-mask-from-the-mesh).

> [!NOTE]
> **Ctrl+Z undoes changes to materials, not to files.** **Move** and **Replace this file** cannot be undone. Use **Copy** and **Bake**, or make a backup first.

<a id="contents"></a>

## <img src="images/icons/list.svg" width="22" height="22" alt=""> Contents

- [The tabs at a glance](#the-tabs-at-a-glance)
- [Quick start](#quick-start)
- How to:
  [Make a mask from the mesh](#make-a-mask-from-the-mesh) ·
  [Tidy the textures of an avatar](#tidy-the-textures-of-an-avatar) ·
  [Copy settings between materials](#copy-settings-between-materials) ·
  [Pack four masks into one texture](#pack-four-masks-into-one-texture)
- Every tab:
  [The material list](#the-material-list) ·
  [Extract](#extract) ·
  [Cleaner](#cleaner) ·
  [Sync](#sync) ·
  [Mask](#mask) ·
  [Log](#log)
- [Things to know](#things-to-know)
- [Messages you may see](#messages-you-may-see)

<a id="the-tabs-at-a-glance"></a>

## <img src="images/icons/layout-grid.svg" width="22" height="22" alt=""> The tabs at a glance

| Tab | What you do there |
|---|---|
| <span style="white-space:nowrap"><img src="images/icons/folder-output.svg" width="16" height="16" alt=""> **Extract**</span> | Copy or move the textures of your materials into a folder next to each material. |
| <span style="white-space:nowrap"><img src="images/icons/brush-cleaning.svg" width="16" height="16" alt=""> **Cleaner**</span> | Clear texture slots the shader does not use, clear missing ones, merge identical files. |
| <span style="white-space:nowrap"><img src="images/icons/refresh-cw.svg" width="16" height="16" alt=""> **Sync**</span> | Copy Poiyomi or lilToon settings from one material to others. |
| <span style="white-space:nowrap"><img src="images/icons/grid-3x3.svg" width="16" height="16" alt=""> **Mask**</span> | Make masks from the mesh, adjust a mask, pack or split channels. |
| <span style="white-space:nowrap"><img src="images/icons/scroll-text.svg" width="16" height="16" alt=""> **Log**</span> | See what you did in this Unity session. |

<a id="quick-start"></a>

## <img src="images/icons/rocket.svg" width="22" height="22" alt=""> Quick start

1. Open **Tools > Sildar > Texture Extractor** and go to the **Mask** tab.
2. Set the **Output folder**, then open the **Mask from Mesh** card and pick your avatar and its mesh.
3. Set **White where** to **Selection** and press **Select vertices**. Paint the part that should be white.
4. Check the preview, or press **Show in Scene** to see the mask on the avatar.
5. Type a **File name** and press **Create mask**.

---

# <img src="images/icons/book-open.svg" width="22" height="22" alt=""> How to

<a id="make-a-mask-from-the-mesh"></a>

## <img src="images/icons/brush.svg" width="22" height="22" alt=""> Make a mask from the mesh

A mask is a black and white texture that tells a shader where an effect shows. **Mask from Mesh** draws it from the mesh's UV layout, so it fits the mesh exactly.

1. Open the **Mask** tab and set the **Output folder** (a folder inside Assets).
2. Open the **Mask from Mesh** card and pick the **Avatar** and the renderer. Check its **Materials**.
3. Pick where the mask is white with **White where**. For your own pick, choose **Selection** and press **Select vertices**.
4. In the **Select vertices** window, paint over the parts you want white:
   - **Brush** paints, **Box** drags a box, **Border** picks the outline of an island.
   - Left click selects, right click deselects, the wheel zooms, the middle button moves the view.
   - **Scene** lets you paint on the avatar in the Scene view. **Projected** paints through to every surface under the brush, not only the nearest one.
   - **Grow**, **Shrink** and **Invert** change the selection.
5. Look at the preview. **Show in Scene** shows the mask on the avatar.
6. Type a **File name** and press **Create mask**. It is saved as a new PNG.

![Select vertices window](images/te-mask-select-vertices.png)

<!-- marks -->
1. **Brush**, **Box**, **Border**
2. **Replace**, **Add**, **Remove**
3. **Islands**, **Mirror**, **Scene**, **Projected**
4. **Paint pixels**
5. **Texture** and **Opacity**
6. **Tiles X** and **Y**
7. **Grow**, **Shrink**, **Invert**, **Clear**

> [!TIP]
> Is the UV layout spread over several tiles? Set **Tiles X** and **Y** in the Select vertices window to see the tile grid behind the wire.

**Change a mask you made before**

1. In the **Mask from Mesh** card, pick the mask in **Made mask** (under **File name**). The card gets back every setting it was made with, also your picked vertices and painted pixels.
2. Change what you want.
3. Press **Replace this file**. The file keeps its place, its import settings and every material that uses it. **Create mask** saves a new file instead.

Other choices for **White where**:

- **Bones**: white where the picked bones move the mesh. **Include children** also counts the bones below (pick Head to get hair and ears).
- **Blend shape**: white where a blend shape moves the mesh.
- **Distance**: white next to another mesh, fading with distance.
- **Axis gradient**: white fades in along a direction, for example from the hips to the head.
- **Curvature**: white on edges that stick out, or creases that go in.

<a id="tidy-the-textures-of-an-avatar"></a>

## <img src="images/icons/folder-open.svg" width="22" height="22" alt=""> Tidy the textures of an avatar

Avatars often use textures from many folders. This puts a copy of each texture next to its material, so your project is easy to move and back up.

1. Drag the avatar into the drop box at the top. All materials of its renderers are added to the list.
2. **Clean first.** Open the **Cleaner** tab and press **Scan**.
   - **Remove unused** clears the texture slots the shader does not use. Without this, the copy would carry those textures along.
   - **Clear missing** empties slots whose texture is gone.
   - Ctrl+Z undoes both. No texture file is deleted.
3. Open the **Extract** tab.
4. Pick **Copy**. The originals stay where they are.
5. Check the textures to take. **Select all** checks every texture.
6. Read the **Target:** line under each material. It says where the files go.
7. Press **Copy selected textures**.

![Extract tab](images/te-extract.png)

> [!WARNING]
> **Move** moves the files instead of copying them, and Ctrl+Z cannot undo it. Use it only with a backup or version control.

<a id="copy-settings-between-materials"></a>

## <img src="images/icons/refresh-cw.svg" width="22" height="22" alt=""> Copy settings between materials

Give several materials the same look, for example the same shading and outlines, by copying the values of whole sections from one material.

1. Add the materials to the list at the top.
2. Open the **Sync** tab.
3. Pick the **Source**: the material whose values you copy.
4. Check the **Targets**. **Select all** checks them all. Locked (optimized) materials cannot be changed and are greyed out.
5. Under **Sections to copy**, check what to copy, for example **Shading** or **Outlines**. **Plain values** checks the plain values of a section. Nothing is checked at the start.
6. Open **Preview** to see what would change.
7. Press **Apply**. One Ctrl+Z undoes all of it.

![Sync tab](images/te-sync.png)

Sync reads Poiyomi and lilToon materials. Values of masks, AO and packed maps are protected: check them by hand if you want to copy them.

<a id="pack-four-masks-into-one-texture"></a>

## <img src="images/icons/blend.svg" width="22" height="22" alt=""> Pack four masks into one texture

Many shaders read four masks from one texture: one in each channel (R, G, B, A). **RGBA Maker** builds that texture.

1. In the **Mask** tab, open the **RGBA Maker** card and pick **Pack**.
2. For each channel (**R**, **G**, **B**, **A**), pick the texture and the channel to take from it. **Invert** flips it.
3. Type the **File name** and press **Pack**.

**Split** does the opposite: it saves the channels of one texture as separate grayscale files.

---

# <img src="images/icons/layers.svg" width="22" height="22" alt=""> Every tab

<a id="the-material-list"></a>

## <img src="images/icons/list.svg" width="22" height="22" alt=""> The material list

The list at the top is what every tab works on. Nothing in the list changes a file: removing a material only takes it out of the list.

- Drag materials, folders or an avatar into the box. A folder adds every material inside it. An avatar adds every material its renderers use.
- **Add selected** adds what is selected in the Project window. **Clear** empties the list.
- Open the list to see each material. A button shows it in the Project window, another takes it out of the list.
- **Rescan** (the circle arrows in the header) reads all materials again.
- **?** opens this guide, and **Report** opens a bug report form. See [the window header](user-guide.md#the-window-header).

<a id="extract"></a>

## <img src="images/icons/folder-output.svg" width="22" height="22" alt=""> Extract

Copies or moves textures into a folder next to each material. See [Tidy the textures of an avatar](#tidy-the-textures-of-an-avatar) for the steps.

![Extract tab](images/te-extract.png)

<!-- marks -->
1. The drop box
2. **Add selected** and **Clear**
3. **Select all**
4. **Icon size**
5. A material: its slots and **Target**
6. **Copy** or **Move**
7. **Output folder**
8. **Copy / Move selected textures**

- Each material shows its texture slots. Check a material to check all its textures, or check textures one by one.
- **Icon size** makes the texture pictures smaller or bigger.
- A texture used by two or more materials in the list is **shared**. **Copy shared textures instead of moving them** gives each material its own copy.
- **Ignored**: built-in, package and embedded textures are never copied or moved.
- **Folders to skip**: textures in these folders are never copied or moved. Add a folder with **+ Add...**, and remove one with its **x**. The list is saved on your computer.

**Output folder.** Empty means a folder next to each material. When you pick a folder, everything goes there, and you choose what goes in it:

- **Materials and textures**: the materials and their selected textures.
- **Materials only**: only the materials. The textures are not touched.
- **Textures only**: only the selected textures. The materials stay.

Running it again skips what is already there.

<a id="cleaner"></a>

## <img src="images/icons/brush-cleaning.svg" width="22" height="22" alt=""> Cleaner

One **Scan** fills three sections. Each title shows how many it found.

![Cleaner tab](images/te-cleaner.png)

<!-- marks -->
1. **Clear missing**
2. **Merge all**
3. **Merge** one group
4. **Keep**: the file all slots will use
5. Unused references
6. **Scan**

- **Unused references**: slots the shader does not use. **Remove unused** clears them.
- **Missing references**: slots whose texture is gone. **Clear missing** empties them.
- **Identical textures**: groups of files with the same content. **Keep** picks the file that all slots of the group will use. **Merge** does one group, **Merge all** does every group.
- Files with the same content but different import settings are not merged, because the look could change.
- Ctrl+Z undoes every Cleaner change, and no texture file is deleted.

<a id="sync"></a>

## <img src="images/icons/refresh-cw.svg" width="22" height="22" alt=""> Sync

Copies the values of whole sections from one material to others. See [Copy settings between materials](#copy-settings-between-materials) for the steps.

![Sync tab](images/te-sync.png)

<!-- marks -->
1. **Source**
2. **Targets** and **Select all**
3. A locked material: skipped
4. **Sections to copy**, with **Plain values**
5. **Preview**
6. **Apply**

- **Source** is the material you copy from. **Targets** are grouped, with a search field and **Select all**.
- Each section has **Plain values** and its own check boxes for single values.
- An **A** or **RA** badge after a value is the Animated mark in the source. Apply copies the mark too.
- **Find** copies a property name, to paste into the search box of the shader's inspector.
- "not in this shader" means the target's shader does not have that section. A different Poiyomi version shows a warning.
- Locked (optimized) materials are skipped.

<a id="mask"></a>

## <img src="images/icons/grid-3x3.svg" width="22" height="22" alt=""> Mask

Makes new mask files. Only **Replace this file** overwrites one. Set the **Output folder** first. When it is empty, files are saved next to the source.

![Mask tab](images/te-mask.png)

<!-- marks -->
1. **Output folder**
2. The **Mask from Mesh** card
3. **Adjust Texture** levels
4. **Bake**
5. **Pack** / **Split**
6. **Pack**

The three cards, top to bottom:

### Mask from Mesh

See [Make a mask from the mesh](#make-a-mask-from-the-mesh) for the steps. The options:

- **Soft** makes smooth edges. **Hard** cuts to black and white.
- **UV channel**: the UV set (UV0 is the usual one).
- **Resolution**: the size of the picture. 8192 needs about 1 GB of memory.
- **Padding** spreads the edge of each island outward, so you see no seams.
- **UV blur** and **Soften on mesh** smooth the mask.
- **Invert** flips black and white. **UV lines over the mask** draws the UV layout over it.
- **Start a selection from this** turns the current mask into a vertex selection that you can fix by hand.
- **Made mask** loads the settings of a mask this card made. When its avatar is not found (for example, its scene is not open), pick the avatar in the card and the rest loads.
- **Replace this file** draws the mask again into the file in **Made mask**. It asks the first time for each file, and also when the file was changed in another program, when the card shows another mesh, or when hand work in the picture would be lost. Ctrl+Z cannot undo it.

### Adjust Texture

Changes the levels of a mask, one channel at a time: **Black point**, **Midpoint**, **White point**, **Output min**, **Output max**.

- **Invert** flips the result. **Show adjusted** switches the preview between the result and the original. **Reset** goes back to no change.
- **Bake** saves the result as a new file.
- **Replace this file** saves the result over a file that Bake made before. Ctrl+Z cannot undo it.

### RGBA Maker

**Pack** builds one texture from up to four. **Split** saves the channels of one texture as separate files. See [Pack four masks into one texture](#pack-four-masks-into-one-texture). **Read uncompressed** reads the original file, not the compressed one Unity imported.

<a id="log"></a>

## <img src="images/icons/scroll-text.svg" width="22" height="22" alt=""> Log

The last actions of this Unity session, newest first. **Clear log** empties it.

![Log tab](images/te-log.png)

<!-- marks -->
1. **Clear log**
2. The actions, newest first

---

<a id="things-to-know"></a>

## <img src="images/icons/lightbulb.svg" width="22" height="22" alt=""> Things to know

- **Clean before you copy.** Slots the shader does not use still point at the original files. The Cleaner clears them, so the copy does not carry them along.
- **Move and Replace this file have no Undo.** Copy and Bake are the safe choices.
- **Locked materials.** Locked (optimized) Poiyomi materials cannot be changed by Sync. Unlock them first.
- **Masks use the pose.** **Distance** and the Scene brush work on the avatar as it is posed now.
- **A mask made again can look different.** **Distance**, a world axis and **Facing** depend on the pose of the avatar and where it stands. If it moved, the same settings draw another picture.
- **Settings travel with the mask.** They are in the mask's `.meta` file, with the names of your avatar, mesh and bones. Share the PNG without its `.meta` file if you do not want that.
- **Old masks.** A mask made before this feature has no settings in it, so it cannot be loaded or replaced.
- **Big masks.** 8192 px needs about 1 GB of memory and takes a while.

<a id="messages-you-may-see"></a>

## <img src="images/icons/message-square.svg" width="22" height="22" alt=""> Messages you may see

| Message | What it means |
|---|---|
| No texture assets found. | The materials in the list have no textures to copy. |
| clean them in Cleaner first, or the copy keeps them. | A material still has slots the shader does not use. |
| Nothing found. | The Cleaner found nothing in that section. |
| Check the target materials to see what would change. | In Sync, check at least one target. |
| nothing checked | In Sync, no value of that section is checked. |
| This mesh has no blend shapes. | Pick another source for **White where**. |
| Not made by this card (or by an older version), so it can not be replaced. | The picture in **Made mask** has no saved settings. Use **Create mask** to make a new file. |
| Its avatar or mesh was not found. | Open the scene of the avatar, or pick the avatar in the card. |
| The card does not have its painted pixels: Replace this file would remove them from the picture. | The mask was made with hand work that could not be loaded. Use **Create mask** to keep the old file. |
| The mesh changed (...), so the picked vertices were left out. | The mesh has another number of vertices now. Pick the vertices again before you replace the file. |
| ... too big to keep as settings | The mask is saved, but its picked vertices and painted pixels are over 500 KB, so they will not come back when you load it. |
| No actions yet. | The Log is empty in this Unity session. |

[Back to the top](#texture-extractor-guide)
