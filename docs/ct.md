<p align="center"><img src="images/sildar-logo.png" alt="Sildar Tools logo" width="72"></p>

# Component Tweak guide

[Home](../README.md) · [User guide](user-guide.md) · [**Toggle Tweak**](tt.md) · **Component Tweak** · [**Texture Extractor**](te.md)

**Component Tweak** shows what the PhysBones and colliders of your avatar cost, with the VRChat SDK's own numbers, and helps you make them cheaper. It also adds body colliders, copies components from another avatar, and edits blend shapes and bones.

Open it from **Tools > Sildar > Component Tweak**.

> [!NOTE]
> **Ctrl+Z undoes every change to the avatar.** The **Recent actions** list in the Settings tab shows what **Component Tweak** did.

<a id="contents"></a>

## <img src="images/icons/list.svg" width="22" height="22" alt=""> Contents

- [Start here: the Settings tab](#start-here-the-settings-tab)
- [The tabs at a glance](#the-tabs-at-a-glance)
- [Quick start](#quick-start)
- How to:
  [Make PhysBones cheaper](#make-physbones-cheaper) ·
  [Add body colliders](#add-body-colliders) ·
  [Copy PhysBones from another avatar](#copy-physbones-from-another-avatar) ·
  [Move bone changes onto an outfit](#move-bone-changes-onto-an-outfit) ·
  [Tidy the PhysBones into groups](#tidy-the-physbones-into-groups)
- Every tab:
  [The bar above the tabs](#the-bar-above-the-tabs) ·
  [Find](#find) ·
  [Clean](#clean) ·
  [Colliders](#colliders) ·
  [Copy](#copy) ·
  [Shapes](#shapes) ·
  [Settings](#settings)
- [Things to know](#things-to-know)
- [Messages you may see](#messages-you-may-see)

<a id="start-here-the-settings-tab"></a>

## <img src="images/icons/settings.svg" width="22" height="22" alt=""> Start here: the Settings tab

**Component Tweak** needs two things before it can scan. You set them in the **Settings** tab, once per avatar.

1. Open **Tools > Sildar > Component Tweak** and go to the **Settings** tab.
2. Press **Detect avatar**. It uses the selected avatar, or the only one in the scene. The **Avatar** field shows the object with the VRC Avatar Descriptor.
3. Press **New**, then **Create**. This makes the data files of this avatar, one for **Component Tweak** and one for **Toggle Tweak**. **Component Tweak** keeps its settings for this avatar in its file, like your group picks and add-on choices. The **Colliders** tab stays locked until it exists.
4. Go to the **Find** tab. The four costs at the top fill in. Press **Rescan** in the header after you change a pose or a blend shape.

![Settings tab](images/ct-settings.png)

<!-- marks -->
1. **Detect avatar**
2. **New**: makes the data files of this avatar
3. **Move asset**
4. **Anchor Override**
5. **Set all Bounds**
6. **Recent actions**

<a id="the-tabs-at-a-glance"></a>

## <img src="images/icons/layout-grid.svg" width="22" height="22" alt=""> The tabs at a glance

| Tab | What you do there |
|---|---|
| <span style="white-space:nowrap"><img src="images/icons/scan-search.svg" width="16" height="16" alt=""> **Find**</span> | See every PhysBone and collider and what it costs. Edit many at once. Sort them into groups. |
| <span style="white-space:nowrap"><img src="images/icons/sparkles.svg" width="16" height="16" alt=""> **Clean**</span> | Remove what the avatar does not need. Set mesh bounds. |
| <span style="white-space:nowrap"><img src="images/icons/circle-dot.svg" width="16" height="16" alt=""> **Colliders**</span> | Add body colliders. Drop colliders a PhysBone cannot reach. |
| <span style="white-space:nowrap"><img src="images/icons/copy.svg" width="16" height="16" alt=""> **Copy**</span> | Copy PhysBones, contacts and add-ons from another avatar. |
| <span style="white-space:nowrap"><img src="images/icons/shapes.svg" width="16" height="16" alt=""> **Shapes**</span> | Edit blend shapes and bones. Move bone changes onto an outfit. |
| <span style="white-space:nowrap"><img src="images/icons/settings.svg" width="16" height="16" alt=""> **Settings**</span> | Pick the avatar and its data files. See what **Component Tweak** did. |

<a id="quick-start"></a>

## <img src="images/icons/rocket.svg" width="22" height="22" alt=""> Quick start

1. Do the [Settings setup](#start-here-the-settings-tab) above: **Detect avatar** and **New**.
2. Open the **Find** tab and read the four costs at the top: PhysBones, affected transforms, colliders and collision checks.
3. Open the **Clean** tab and press **Check all safe**.
4. Press **Clean (n)**.
5. Look at the numbers again.

---

# <img src="images/icons/book-open.svg" width="22" height="22" alt=""> How to

<a id="make-physbones-cheaper"></a>

## <img src="images/icons/trending-down.svg" width="22" height="22" alt=""> Make PhysBones cheaper

1. Open the **Find** tab and note the four numbers and their ranks (like **Very Poor** or **Good**).

   ![Find tab](images/ct-find.png)

2. Open the **Clean** tab. Each row says what Clean will do, like "remove (object off, nothing turns it on)" or "stop 4 tips swinging".
   - **Green** rows are safe.
   - **Yellow** rows need a look first. Hover a row to see why.
   - **Orange** rows are blocked, because something uses them.
3. Press **Check all safe**. It checks every green row. Check the yellow rows you agree with by hand.
4. Press **Clean (n)**. One Ctrl+Z undoes all of it.
5. Open the **Colliders** tab, switch to **Balance**, and press **Apply all suggestions**. This drops colliders a PhysBone cannot reach.
6. Go back to **Find** and look at the numbers again.

> [!TIP]
> Press **Rescan** in the header after you change a pose or a blend shape, so the numbers are up to date.

<a id="add-body-colliders"></a>

## <img src="images/icons/shield.svg" width="22" height="22" alt=""> Add body colliders

Body colliders stop hair, skirts and tails from going through the body. **Component Tweak** measures the body mesh and makes one collider per body part. This needs a Humanoid rig.

1. Open the **Colliders** tab and pick **Body colliders**.
2. Check the **Body mesh**. **Auto** finds the body and face for you. **Choose...** lets you pick it yourself.
3. Press **Reachable parts**. It checks only the body parts a PhysBone can reach, for example hips and legs for a skirt, or head and shoulders for hair.
4. Press **Preview** and look in the Scene view: new colliders are green, colliders it replaces are red, and kept ones are grey.
5. Press **Make n colliders**. When nothing has changed, the button reads **Up to date**.

![Colliders tab](images/ct-colliders.png)

To fix one collider by hand, press **Edit mode** on its part and move, resize or turn it in the Scene view. The part then shows **Edited**.

<a id="copy-physbones-from-another-avatar"></a>

## <img src="images/icons/copy.svg" width="22" height="22" alt=""> Copy PhysBones from another avatar

Useful when you have an old version of your avatar with PhysBones you set up, and a new version without them. Components go to the object with the same path.

1. Open the **Copy** tab.
2. **Avatar** is the avatar you copy **onto**. **Copy from** is the avatar you copy **from**. Nothing on that one changes. **Select from scene** uses the selected object.
3. Check what to copy under **Physics**: PhysBones, PhysBone Colliders, Contact Receivers, Contact Senders.
4. Under **Add-ons**, check the add-on prefabs you want to bring over. They are made again on the new avatar.
5. Press **Copy**. Ctrl+Z undoes it. **Report** lists what was copied.

![Copy tab](images/ct-copy.png)

> [!NOTE]
> If the avatar you copy onto has no VRC Avatar Descriptor, the tab says so. Check **VRC Avatar Descriptor** under **Other components** to copy it, or press **Add empty Descriptor**.

<a id="move-bone-changes-onto-an-outfit"></a>

## <img src="images/icons/scale-3d.svg" width="22" height="22" alt=""> Move bone changes onto an outfit

When you change the body (for example the size of the hips or chest) with the bones, an outfit on the same avatar does not follow by itself. **Transfer** copies your bone changes onto the outfit's bones.

1. Open the **Shapes** tab and pick **Transform**. **Changed** shows the bones that differ from the avatar prefab.
2. Press **Transfer...**
3. **From** is the avatar's own armature. **To** is the root of the outfit's armature. **Select from scene** uses the selected object.
4. Check the bones to set. **Matched** shows bones found by name, **Not found** shows the rest.
5. Press **Apply**. Ctrl+Z undoes it.

> [!NOTE]
> Modular Avatar merges an outfit armature by itself and drops the outfit bone's own scale. For the build, use **Match Scale Adjusters** on the Merge Armature component. The review window reminds you.

<a id="tidy-the-physbones-into-groups"></a>

## <img src="images/icons/folder-tree.svg" width="22" height="22" alt=""> Tidy the PhysBones into groups

**Organize** puts PhysBones and colliders under two objects, sorted into groups like Hair, Body or Clothes, so the Hierarchy is easy to read.

1. In the **Find** tab, check the rows to move.
2. Pick a group for a row in its drop-down, or let **Component Tweak** pick by the bone name.
3. Press **Organize**. Green rows move, blue rows are done, orange rows are blocked.
4. **Back to bones** puts everything back on its bones.

**Groups...** opens the group list, where you can rename groups and edit their keywords. The first keyword that matches the bone name wins. No match means **Unsorted**.

---

# <img src="images/icons/layers.svg" width="22" height="22" alt=""> Every tab

<a id="the-bar-above-the-tabs"></a>

## <img src="images/icons/panel-top.svg" width="22" height="22" alt=""> The bar above the tabs

- **?** opens this guide, and **Report** opens a bug report form. See [the window header](user-guide.md#the-window-header).
- **Rescan** (the circle arrows) scans the avatar again.
- **Avatar** shows the avatar in use. **Change...** takes you to the Settings tab. The green line at the right counts PhysBones and colliders.
- The four tiles show **PhysBones**, **Affected transforms**, **Colliders** and **Collision checks**, each with its rank. The numbers come from the VRChat SDK. When **Component Tweak**'s own count differs, a note says so.
- In Play mode the scan waits: the bar shows **Paused in Play mode**.
- The help box under the tabs explains the tab you are on. Close it with its **x**, and bring it back with **Show help**.

<a id="find"></a>

## <img src="images/icons/scan-search.svg" width="22" height="22" alt=""> Find

Every PhysBone and collider of the avatar, and what each one costs.

![Find tab](images/ct-find.png)

<!-- marks -->
1. The four costs, with their ranks
2. **Body map**: click a part to filter
3. **Off the map** and **Extras**
4. **Show**, **Check** and **Set**
5. Organize status and **Groups...**
6. Row badges: **Off**, **TT**

### Body map

Click a body part to show only its PhysBones and colliders. The number on a part is how many PhysBones it has, and the colour shows the collision checks. **Off the map** holds clothes, accessories and add-ons. **Extras** shows animal ears, elf ears or a tail as their own part. Click the part again to show everything.

### The list

- Each row shows the transforms the PhysBone moves (**tr**), its collision checks, and badges: **Off** (turned off), **TT** (in a **Toggle Tweak** toggle), **L/R** (a left and right pair on one row).
- **Search** filters the rows.
- **Show** filters the list: add-ons, only in a TT toggle, only off, only unused colliders, only shared colliders.
- **Check** checks rows so you can edit them together, for example **Same settings as checked**.
- **Set** turns grab, pose or reset on or off for the checked PhysBones.
- **Organize**, **Back to bones** and **Groups...**: see [Tidy the PhysBones into groups](#tidy-the-physbones-into-groups).

### Add-ons

PhysBones and colliders from Modular Avatar and VRCFury add-ons are read only at first. Turn on **Edit** in an add-on's section to let Clean, Set and body colliders change it, on this scene's copy only. Organize never moves add-ons.

<a id="clean"></a>

## <img src="images/icons/sparkles.svg" width="22" height="22" alt=""> Clean

Removes what the avatar does not need.

![Clean tab](images/ct-clean.png)

<!-- marks -->
1. **Check all safe**
2. Checks the green rows of a group
3. What Clean will do with this row
4. Rows that must stay
5. Add-on groups
6. **Clean (n)**

- The rows come in groups: the main body first, then each add-on. Each group has a check box for its green rows.
- **Check all safe** checks every green row. Yellow rows you check by hand.
- **Clean (n)** removes the checked rows. One Ctrl+Z undoes all of it. "n of m checked" shows how many are checked.
- What Clean looks for: PhysBones that are off and never turned on, end bones that can be an Endpoint, tiny tips that do not need to swing, PhysBones that move no mesh, unused colliders, empty or repeated collider slots, and broken references.
- A **Param** badge means the PhysBone has a parameter.
- The **stay** fold, like "5 stay", lists rows that must stay because something uses them.
- **Nothing to clean.** means nothing was found.

### Bounds and Anchor Override

In the **Settings** tab, the **Skinned Mesh Renderer** card has two buttons for all meshes of the avatar:

- **Set all Bounds** gives every skinned mesh the same bounds: Center (0, 0, 0), Extent (1, 1, 1).
- **Anchor Override** sets the Anchor Override of every mesh to the Hips bone, so the lighting is the same on all of them.

<a id="colliders"></a>

## <img src="images/icons/circle-dot.svg" width="22" height="22" alt=""> Colliders

Two parts: **Body colliders** and **Balance**.

![Colliders tab](images/ct-colliders.png)

<!-- marks -->
1. **Body colliders** / **Balance**
2. **Body mesh** and **Choose...**
3. **Reachable parts**
4. **Preview**
5. **Make n colliders**
6. **Edit mode**
7. **Chains**, by body region

### Body colliders

See [Add body colliders](#add-body-colliders) for the steps.

- Each body part has a check box (checked = it gets a collider), **Edit mode**, and the PhysBones that use it.
- **Same left and right** keeps both sides the same.
- **Old colliders on these parts** lists colliders that will be replaced. **Not made** lists parts no PhysBone uses.
- **Chains** shows which PhysBones get the new colliders, by body region. An add-on's chains are never changed.
- In **Edit mode**: **Placement (cm)** moves the collider (X outward, Y up, Z forward), the orientation drop-down turns a capsule, **Lock** keeps your change, and **Reset** goes back to the measured shape.

### Balance

Shows which colliders each PhysBone needs and which it can drop.

- Switch between **By PhysBone** and **By collider**.
- **Avatar collision checks** shows the whole avatar's checks and rank.
- **Reach** is how far a chain can swing. The Scene view shows it: reach yellow, kept green, dropped red.
- In each list, checked means keep and unchecked means drop. **Mirror to** gives the other side the same choices.
- **Use suggestions** drops the suggested colliders of one PhysBone. **Keep all** keeps them all.
- **Apply all suggestions** removes every suggested collider from the PhysBones' lists. The colliders stay on the avatar. Chains in a **Toggle Tweak** toggle are never included.

<a id="copy"></a>

## <img src="images/icons/copy.svg" width="22" height="22" alt=""> Copy

See [Copy PhysBones from another avatar](#copy-physbones-from-another-avatar) for the steps.

![Copy tab](images/ct-copy.png)

<!-- marks -->
1. **Avatar**: the one you copy onto
2. **Copy from**
3. **Add empty Descriptor**
4. **Physics**
5. **Options**
6. **Add-ons**
7. **Copy**

- **Physics**: PhysBones, PhysBone Colliders, Contact Receivers and Contact Senders, with how many each avatar has.
- **Other components**: the VRC Avatar Descriptor (it asks first) and VRCFury components.
- **Options**:
  - **Copy GameObjects** makes the objects that are missing on this avatar, so the components have a place.
  - **Remove old** removes components of the checked types that this avatar has on those objects and the source does not. Add-ons and animated ones stay. The Copy dialog lists what goes.
  - **Adjust scale** changes the sizes when one avatar is bigger than the other.
- **Add-ons**: add-on prefabs are made again on the new avatar from the same prefab. Unpacked add-ons are copied as a whole. **Copy property overrides** keeps the changes you made to the prefab.
- **Transforms** and **Blendshapes**: copy positions, rotations, scales and blend shape weights too.
- Objects that an animation or constraint moves cannot be copied. Two objects with the same name side by side are not listed. A blocked row says why.

<a id="shapes"></a>

## <img src="images/icons/shapes.svg" width="22" height="22" alt=""> Shapes

Every blend shape of the avatar's meshes, face first. A slider changes the weight in the scene.

![Shapes tab](images/ct-shapes.png)

<!-- marks -->
1. **Blendshapes** / **Transform**
2. **Compare** with a 2nd avatar
3. Search
4. Reads the meshes again
5. **Load...** and **Save...**
6. **Reset all to 0**

### Blendshapes

- Search by mesh and shape name. **Hide 0** shows only shapes above 0. The refresh button reads the meshes again.
- A star marks a favourite. Right-click a shape to pin it to the top.
- **Reset all to 0** sets every listed shape to 0. The arrow next to a slider goes back to the prefab's value.
- **Save...** writes the weights to a file, and **Load...** reads one and shows what it would change. Nothing changes until you press **Apply**. Visemes are left out.

### Compare with a 2nd avatar

Turn on **Compare** and pick a 2nd avatar. Nothing on it changes.

- **Shapes that differ** lists the shapes with a different weight. A button on a row copies the 2nd avatar's weight.
- **Set differing to 2nd** copies all the differing weights at once.
- **Only on one avatar** lists meshes or shapes that only one of them has.

### Transform

The bones of the avatar.

- **Changed** shows bones that differ from the avatar prefab, or that have a Modular Avatar Scale Adjuster. **All bones** shows every bone.
- Each row shows position, rotation and scale, with the prefab's value next to it. The arrow puts a bone back.
- A PhysBone on a bone is marked, because scaling that bone changes how it moves.
- **Reset to prefab** puts every changed bone back. **Save** and **Load** keep bone changes in a file.
- **Transfer...**: see [Move bone changes onto an outfit](#move-bone-changes-onto-an-outfit).

<a id="settings"></a>

## <img src="images/icons/settings.svg" width="22" height="22" alt=""> Settings

The setup steps are in [Start here: the Settings tab](#start-here-the-settings-tab).

- **Detect avatar** uses the selected avatar, or the only one in the scene. **Avatar** is the object with the VRC Avatar Descriptor.
- **Setup** is the same section as in **Toggle Tweak**, and both windows always show the same avatar: pick another one in one window, and the other follows.
- **Component Tweak** is the file with this tool's settings for this avatar. **New** makes the data files that are missing, never a second one. **Move asset** moves the file to the **Component Tweak** folder, and links stay.
- **Apply with VRC build** and **Duplicate avatar...** are explained in the [Toggle Tweak guide](tt.md#setup).
- **Skinned Mesh Renderer**: **Anchor Override** and **Set all Bounds**. See [Bounds and Anchor Override](#bounds-and-anchor-override).
- **Recent actions** lists what **Component Tweak** did in this Unity session: time, action and result.

---

<a id="things-to-know"></a>

## <img src="images/icons/lightbulb.svg" width="22" height="22" alt=""> Things to know

- **Add-ons are read only at first.** Turn on **Edit** in an add-on's section to change it. Organize never moves add-ons.
- **Animations count.** When an animation turns a PhysBone or object on, Clean keeps it. If the animations cannot be read, Clean keeps those rows and says so.
- **Numbers.** The tiles show the VRChat SDK's numbers. The "after" numbers come from **Component Tweak**'s own count, so they can differ a little.
- **Avatar Optimizer.** When AAO Trace and Optimize is on, a note says so: it can lower the numbers again at upload.

<a id="messages-you-may-see"></a>

## <img src="images/icons/message-square.svg" width="22" height="22" alt=""> Messages you may see

| Message | What it means |
|---|---|
| Not scanned | Press **Rescan**. |
| Paused in Play mode | The scan runs again when you leave Play mode. |
| Not Humanoid: body colliders need the Humanoid rig. | Set the avatar's rig to Humanoid to use body colliders. |
| The Inspector is locked or closed. | A click on a row cannot select its object. Unlock the Inspector. |
| No PhysBone uses colliders. | There is nothing to balance. |
| Old colliders on these parts: none. | Nothing will be replaced. |
| An animation preview or Gesture Manager is driving the weights | Stop the preview to see the sliders work. |
| The 2nd Avatar is the same as the first: pick another one. | Compare needs two different avatars. |
| This avatar has no prefab to compare with | Bones cannot be compared without the prefab. Only Scale Adjusters show as changed. |

[Back to the top](#component-tweak-guide)
