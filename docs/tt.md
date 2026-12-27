<p align="center"><img src="images/sildar-logo.png" alt="Sildar Tools logo" width="72"></p>

# Toggle Tweak guide

[Home](../README.md) · [User guide](user-guide.md) · **Toggle Tweak** · [**Component Tweak**](ct.md) · [**Texture Extractor**](te.md)

**Toggle Tweak** builds toggles, outfit choices, sliders, presets and menus into your avatar. You make the menu card by card and press **Apply**. **Toggle Tweak** then writes the animations, the Expression Parameters and the Expressions Menu for you, so you never have to open the Animator.

Open it from **Tools > Sildar > Toggle Tweak**.

The heart of the tool is the **Menus** tab: that is where you make your toggles. Start with [Make your first toggle](#make-your-first-toggle). The other tabs help you check and tidy what you made.

> [!NOTE]
> **Your creator's files never change.** **Toggle Tweak** makes `TT_` copies of the avatar's FX controller, Expression Parameters and Menu, and works only on those. You can switch back to the originals at any time.

<a id="contents"></a>

## <img src="images/icons/list.svg" width="22" height="22" alt=""> Contents

- [Start here: the Settings tab](#start-here-the-settings-tab)
- [The tabs at a glance](#the-tabs-at-a-glance)
- [Quick start](#quick-start)
- How to:
  [Make your first toggle](#make-your-first-toggle) ·
  [More things a toggle can do](#more-things-a-toggle-can-do) ·
  [Outfit colours with a Choice card](#outfit-colours-with-a-choice-card) ·
  [Take over a creator's menu](#take-over-a-creators-menu) ·
  [Make menu icons](#make-menu-icons) ·
  [Set up blink and reactions](#set-up-blink-and-reactions) ·
  [Make something react by itself](#make-something-react-by-itself) ·
  [Fit the sync budget](#fit-the-sync-budget) ·
  [Fix flashing or vanishing clothes](#fix-flashing-or-vanishing-clothes) ·
  [Clean up unused files](#clean-up-unused-files)
- Every tab:
  [The bar above the tabs](#the-bar-above-the-tabs) ·
  [Menus](#menus) ·
  [Tree Menu](#tree-menu) ·
  [Parameters](#parameters) ·
  [FX Layers](#fx-layers) ·
  [Check](#check) ·
  [Settings](#settings)
- [Things to know](#things-to-know)
- [Messages you may see](#messages-you-may-see)

<a id="start-here-the-settings-tab"></a>

## <img src="images/icons/settings.svg" width="22" height="22" alt=""> Start here: the Settings tab

**Toggle Tweak** needs three things before it can build anything. You set them in the **Settings** tab, once per avatar.

1. Open **Tools > Sildar > Toggle Tweak** and go to the **Settings** tab.
2. Press **Detect avatar**. It uses the avatar selected in the Hierarchy, or the one in the open scene. You can also drag the avatar into the **Avatar** field. All other tabs work on this avatar.
3. Press **New**, then **Create**. This makes the data files of this avatar, one for **Toggle Tweak** and one for **Component Tweak**. The folder of the **Toggle Tweak** file is where every file it makes for this avatar goes: clips, menus, icons. Without it, the Parameters tab is read only.
4. Press **Make TT copies** in the **Avatar files** card, then **Make copies** in the window that opens. The avatar now uses `TT_` copies of its FX controller, Expression Parameters and Menu, so the creator's files never change. Until you do this, the FX Layers tab is read only. If the avatar has no FX controller, parameters or menu at all, press **Make new files** (shown only then): it makes new, empty `TT_` files for the empty fields. The avatar then stops using VRChat's default files for them.
5. Optional: leave **Apply with VRC build** checked, so everything is applied when you upload.

![Settings tab](images/tt-settings.png)

<!-- marks -->
1. **Detect avatar**
2. **New**: makes the data files of this avatar
3. **Make TT copies**
4. **Import Menu...**
5. **Clean up**
6. **Combined DBT** and **Sync DBT**
7. **Apply with VRC build**

Your avatar came with a menu from its creator? After these steps, see [Take over a creator's menu](#take-over-a-creators-menu).

<a id="the-tabs-at-a-glance"></a>

## <img src="images/icons/layout-grid.svg" width="22" height="22" alt=""> The tabs at a glance

| Tab | What you do there |
|---|---|
| <span style="white-space:nowrap"><img src="images/icons/list.svg" width="16" height="16" alt=""> **Menus**</span> | Build the menu: toggles, Choice cards, Radials, Puppets, Reactions, Presets, Rules and sub-menus. |
| <span style="white-space:nowrap"><img src="images/icons/list-tree.svg" width="16" height="16" alt=""> **Tree Menu**</span> | See the menu as VRChat will show it, and what still needs **Apply**. |
| <span style="white-space:nowrap"><img src="images/icons/variable.svg" width="16" height="16" alt=""> **Parameters**</span> | See every expression parameter and the sync budget. Remove what is not used. |
| <span style="white-space:nowrap"><img src="images/icons/layers.svg" width="16" height="16" alt=""> **FX Layers**</span> | See every layer of the FX controller. Fix Write Defaults. Limit blend shapes. |
| <span style="white-space:nowrap"><img src="images/icons/clipboard-check.svg" width="16" height="16" alt=""> **Check**</span> | Find problems before you upload. |
| <span style="white-space:nowrap"><img src="images/icons/settings.svg" width="16" height="16" alt=""> **Settings**</span> | Pick the avatar, make the `TT_` copies, import a creator's menu, clean up. |

<a id="quick-start"></a>

## <img src="images/icons/rocket.svg" width="22" height="22" alt=""> Quick start

1. Do the [Settings setup](#start-here-the-settings-tab) above: **Detect avatar**, **New**, **Make TT copies**.
2. Go to the **Menus** tab, press **+** and pick **Toggle**.
3. Press **+ GameObject** and pick an object.
4. Press **Apply** on the card.
5. Open the **Check** tab before you upload.

The next part explains each step in more detail.

---

# <img src="images/icons/book-open.svg" width="22" height="22" alt=""> How to

<a id="make-your-first-toggle"></a>

## <img src="images/icons/toggle-right.svg" width="22" height="22" alt=""> Make your first toggle

A toggle is one menu button that turns something on and off, like a jacket.

First do the [Settings setup](#start-here-the-settings-tab), once per avatar.

**Make the toggle**

1. Open the **Menus** tab. The top bar is the root of the avatar menu.
2. Press **+** and pick **Toggle**. A new card appears.
3. Type a name, for example "Jacket".
4. Press **+ GameObject** and pick the jacket object. Choose **Show when on**.
5. Check **Default** if the jacket should be on when the avatar loads.
6. Drag the slider on the card to preview the toggle in the Scene view. Nothing is saved yet.
7. Press **Apply** on the card.

**Check it**

1. Open the **Tree Menu** tab. The dot next to "Jacket" is green: it is applied. An orange dot means it still needs **Apply**.
2. Open the **Check** tab and read the list. Fix any error before you upload.

> [!TIP]
> Ctrl+Z undoes an Apply. To apply everything at once, press **Apply all** in the bar above the tabs.

<a id="more-things-a-toggle-can-do"></a>

## <img src="images/icons/sliders-horizontal.svg" width="22" height="22" alt=""> More things a toggle can do

One toggle card can change many things at once. Each change is one **row** on the card, and every row has an **Off** value and an **On** value.

- **One button for a whole outfit:** press **+ GameObject** once for each piece. All pieces turn on and off together.
- **Swap one piece for another:** add two GameObject rows, one with **Show when on** and one with **Hide when on**.
- **Change a body shape:** press **+ BlendShape**, pick the shape, and set its Off and On values (0 to 100).
- **Change a colour or an effect:** press **+ Material** and pick a property of the material, like a colour, an emission strength or a dissolve.
- **Change the material:** press **+ Material swap** and pick the material for On.
- **Move, turn or scale something:** press **+ Transform**.
- **Many toggles at once:** select the objects in the Hierarchy, press the list button next to **+**, press **Use selection**, then **Add**. You get one toggle per object.
- **Fade instead of a jump:** open **Advanced** and set **Lerp (s)**, the seconds the change takes.

Drag the slider on the card to see the result in the Scene view before you press **Apply**.

<a id="outfit-colours-with-a-choice-card"></a>

## <img src="images/icons/palette.svg" width="22" height="22" alt=""> Outfit colours with a Choice card

A Choice card is one menu control with several options, and one option is on at a time. It is good for outfit colours, hair styles or shoes.

1. In the **Menus** tab, press **+** and pick **Toggle**, then set the card's **Type** to **Choice (Int)**.
2. Press **+ Option** for each colour, and give each option a name, like "Red", "Blue", "Black". Option 0 is the default.
3. Press **+ Material swap** and pick the renderer and the material slot of the outfit.
4. In the row, pick a material for each option. The option names are the column headings.
5. Choose how the options show in the menu:
   - **sub-menu** checked: the options open in their own sub-menu. This uses one button of the menu.
   - **sub-menu** unchecked: each option gets its own button. This uses one button per option.
6. Press **Apply**.

> [!NOTE]
> Option 0 can **write nothing**: then the avatar keeps its normal look for that option. Check **Writes nothing** only if you want that.

<a id="take-over-a-creators-menu"></a>

## <img src="images/icons/file-input.svg" width="22" height="22" alt=""> Take over a creator's menu

Many avatars come with a menu made by the creator. **Toggle Tweak** can read it and turn it into cards that you can edit.

1. Do the [Settings setup](#start-here-the-settings-tab) first, with **Make TT copies**.
2. In the **Settings** tab, press **Import Menu...**
3. Press **Avatar menu**, or drop a menu file anywhere on the window.
4. Read the list. Each row shows what happens to it:
   - **New**: it becomes a card.
   - **Warnings**: look at it first. Hover the row for the reason.
   - **No actions**: **Toggle Tweak** found nothing it can show as rows.
   - **In Toggle Tweak** and **Kept**: already there, or kept as it is.
5. Leave **Duplicate the menu assets** checked. Then the import works on copies of the menu files, and the originals stay untouched.
6. Press the **Import ...** button at the bottom.
7. Look at the new cards in the **Menus** tab and press **Apply all**.

At the end, the window also lists the toggles that VRCFury and Modular Avatar add. Toggles of outfits and add-ons are greyed out: **Toggle Tweak** never imports them, and they keep working through VRCFury or Modular Avatar. Your avatar's own VRCFury or Modular Avatar toggles are not checked at first. Check one only if you want it as a card. Its component is then removed from the avatar, because those tools do not skip a disabled component. If the toggle also does something a card cannot do, the question before the import names it. Ctrl+Z brings the component back.

<a id="make-menu-icons"></a>

## <img src="images/icons/camera.svg" width="22" height="22" alt=""> Make menu icons

The **Icon Maker** takes a photo of your avatar and makes a menu icon from it.

1. Make sure the avatar has its **Toggle Tweak** data (see [Start here](#start-here-the-settings-tab)). The icons are saved there.
2. In the **Menus** tab, press the camera button next to a card's icon field.
3. In the Icon Maker, pick what the photo shows:
   - **Kind**: **Part** shows the parts as they are. **Setting** shows the toggle switched on, or a slider at one value. Use it for effects like UV Tile Discard. **Range** shows two values in one picture.
   - **Focus**, **Pose**, **Angle**, **Light** and **Isolate** set up the shot.
   - **Parts (n of m)** picks which parts of the avatar show.
4. Turn the camera by dragging in the preview, move it with the middle mouse button, and zoom with the wheel.
5. Under **Layers**, change the photo (brightness, outline, shape, shadow) and add layers with **Add layer**: a frame, a symbol, text, a badge and more.
6. Look at the small **64 px** picture. That is how big the icon is in the VRChat menu.
7. Press **Save to <card>**. **Off copy** also saves a copy with a red slash, for the off state.

![Icon Maker](images/tt-icon-maker.png)

<!-- marks -->
1. The shot: Kind, Pose, Light, Source, Focus, Angle, Isolate
2. **Preset** and **Save preset**
3. The preview: drag to turn the camera
4. **Parts**: what the photo shows
5. **Add layer**
6. The **64 px** picture: the size in the VRChat menu
7. **Off copy**
8. **Save to** the card

**Many icons at once:** the camera button in the search bar of the Menus tab opens **Icon batch**. **Make missing** makes an icon for every card with an empty icon field. **Remake all** makes again every icon that the Icon Maker made. **Restyle pictures** gives the pictures that you or the creator put in icon fields the look of a preset. A picture you put there yourself is never changed.

> [!TIP]
> Found a look you like? Press **Save preset** and give it a name. Then pick it with **Preset** for the next icons, so they all match.

<a id="set-up-blink-and-reactions"></a>

## <img src="images/icons/eye.svg" width="22" height="22" alt=""> Set up blink and reactions

**Eyes setup** replaces the creator's blink with a **Blink** toggle, and makes the eyelids close when someone pats your head or pokes your eyes.

1. In the **Menus** tab, press **+** and pick **Eyes setup...**
2. **Blink:** pick the blink animation (**Toggle Tweak** fills it in when it finds the creator's blink layer) and where the Blink control goes in the menu. Press **Build**.
3. **Reset blink on gestures:** check the hand gestures that should reset the blink, so the eyes never stay stuck half closed. Press **Update**.
4. **Reactions:** these need contact receivers on the avatar. For **Headpat**, **Poke left eye**, **Poke right eye** and **Both eyes poked**, pick the **Receiver** and the **Animation**. **Create** makes the animation from blend shapes (**+ Shape**). **Preview** shows it in the Scene view.
5. **Eyes change on gestures:** check the gestures whose own eyes should win over pats and pokes.
6. Press **Build**, or **Update** when the reactions already exist.

![Eyes setup](images/tt-eyes-setup.png)

<!-- marks -->
1. **Reset blink on gestures**
2. **Update** the blink
3. The **Receiver** of the headpat
4. **Animation**: Create, and **Preview**
5. **+ Shape**
6. **Eyes change on gestures**
7. **Update** the reactions

One switch in the menu turns all reactions off. The original animations are never changed: **Toggle Tweak** makes `TT_` copies when it needs to change one.

<a id="make-something-react-by-itself"></a>

## <img src="images/icons/eye.svg" width="22" height="22" alt=""> Make something react by itself

A **Reaction** card moves by itself: the further the tongue is pulled, the wider the eyes; a loud voice shows a mouth shape.

1. In the **Menus** tab, press **+** and pick **Reaction**. Give it a name.
2. **Driven by:** pick **PhysBone**, **Contact** or **VRChat**, then the object and the value. **Contact** needs a contact receiver with a parameter on the avatar.
3. Add the rows, the same ones as on a toggle (**+ BlendShape**, **+ GameObject** and the rest).
4. **Moves:** **Follows the value** (half pulled = half the effect) or **Switches on and off** (all at once).
5. **Range:** the value where the effect starts and where it is full. For a switch: **On at** and **Off at**.
6. Press **Apply**.

To see the real numbers, enter Play mode and open the card: **Now** is the value at this moment, **Highest** is the biggest one so far.

- A card that follows a value can change blend shapes, numbers and colours. Object, component and material swap rows are marked **Not used**; pick **Switches on and off** for those.
- A yes/no value (grabbed, posed, AFK) always switches.
- A yellow note on the card says when it can never react (**Allow Grabbing** or **Allow Posing** is off on the PhysBone), or when only you see it (the contact is **Local Only** and its parameter is not synced).
- Nothing is synced for the value itself. Each player's computer works out PhysBone and contact values, so others may see a slightly different strength.

<a id="fit-the-sync-budget"></a>

## <img src="images/icons/gauge.svg" width="22" height="22" alt=""> Fit the sync budget

VRChat allows 256 sync bits per avatar. When you go over, the avatar cannot be uploaded.

1. Open the **Parameters** tab. The bar at the top shows the bits in use.
2. Look at the line **n not used: m bits**. These parameters are not used by any layer, menu, PhysBone or contact.
3. Press **Unsync unused (n)** to stop syncing them, or **Remove unused (n)** to remove them. **Toggle Tweak** never removes its own parameters.
4. Open the **Check** tab. Under **Sync budget**, **Fit budget** shows cards that could sync with fewer bits.

`VRCFaceBlendH` and `VRCFaceBlendV` are two old face parameters from VRChat's default setup (8 bits each). They are in the list when the avatar has its own FX controller and nothing uses them. Without an own FX controller they stay, because VRChat's default one reads them. A parameter that a VRCFury Full Controller brings or reads is never in the list.

> [!WARNING]
> OSC apps, VRCFury and other build tools can use a parameter that this check cannot see. Read the dialog before you remove anything. Ctrl+Z brings the parameters back.

<a id="fix-flashing-or-vanishing-clothes"></a>

## <img src="images/icons/zap.svg" width="22" height="22" alt=""> Fix flashing or vanishing clothes

When an outfit flashes, or a piece vanishes for a moment when you load in, the cause is often **mixed Write Defaults**: some layers have it on, and some off.

1. Open the **FX Layers** tab. The line **Write Defaults** shows how many layers are on, off and mixed.
2. Press **Set all WD on** (or **Set all WD off**, if the creator built the avatar that way). It asks first.
3. Open the **Check** tab and look at **FX layers** again.

**Toggle Tweak**'s own layers follow the avatar, so you do not have to change them by hand.

<a id="clean-up-unused-files"></a>

## <img src="images/icons/recycle.svg" width="22" height="22" alt=""> Clean up unused files

After a lot of changes, some clips, menus and icons are not used by anything any more.

1. In the **Settings** tab, press **Clean up**.
2. Press **Scan**. The window lists files, parameters and layers that nothing uses.
3. Check what to remove and press **Clean selected (n)**.

The files go to the **Trash** folder, and **Restore** brings them back. Ctrl+Z does not undo moved files: see [What Ctrl+Z does not undo](user-guide.md#what-ctrlz-does-not-undo). Nothing is checked or changed until you press **Clean selected**.

- **This avatar** lists what belongs to the avatar you have open. **Other or unknown** lists what another avatar may still use, for example your Quest version, and pictures the Icon Maker did not make. Look at each one before you check it.
- Check a folder of the **Trash folder** group to send it to your computer's Recycle Bin. A folder with files that are still used (this can happen after Ctrl+Z) stays: press **Restore** on it.

![Clean up window](images/tt-clean-up.png)

<!-- marks -->
1. **Scan again**
2. **Show Trash folder**
3. **Show** and **Restore** a file from the Trash
4. Files that nothing uses
5. **Show**: selects the file in the Project window
6. **Clean selected (n)**

---

# <img src="images/icons/layers.svg" width="22" height="22" alt=""> Every tab

<a id="the-bar-above-the-tabs"></a>

## <img src="images/icons/panel-top.svg" width="22" height="22" alt=""> The bar above the tabs

![Window header and bar](images/header-help.png)

<!-- marks -->
1. **?** opens the guide
2. **Report** opens a bug report form

- **?** opens this guide, and **Report** opens a bug report form. See [the window header](user-guide.md#the-window-header).
- **Avatar** shows the avatar in use. **Change...** takes you to the Settings tab.
- The orange count, like "4 not applied", is how many cards still need **Apply**. "All applied" means everything is on the avatar.
- **Apply all** applies every toggle, preset and rule that is not applied yet, in one Undo step. **Reapply all** applies everything again (the clips are made again). It asks first.
- **Sync DBT** shows when the combined Direct Blend Tree is out of date. Press it to bring it up to date.
- At the bottom, **Validation** lists setup problems. Click it to see them. **Find object** looks for an object with the same name. **Show material** selects a locked material whose property must be marked Animated or Renamed.
- The help box under the tabs explains the tab you are on. Close it with its **x**, and bring it back with **? Show help**.

<a id="menus"></a>

## <img src="images/icons/list.svg" width="22" height="22" alt=""> Menus

This is where you build. Every card is one button of the avatar menu.

![Menus tab](images/tt-menus.png)

<!-- marks -->
1. **+** adds a card: Toggle, Preset, Reaction, Menu or Eyes setup
2. Adds many cards at once
3. Search the cards
4. **Apply** this menu or card
5. Buttons used in this menu (8 at most)
6. Icon Maker for this card

### Menu cards (sub-menus)

A card with a folder icon is a **Menu**: a sub-menu of the Expressions Menu.

- The name field and **Rename** set its name. The pop-up under it is the menu it sits in.
- **Slots 5 / 8** shows how many of the 8 buttons of that menu are used. VRChat allows 8 per menu. With more, Apply adds a "More" page. When that page gets empty, the next Apply takes it away.
- **Apply** applies the menu and the cards inside it.
- **+** adds one card inside it: a **Toggle**, a **Preset**, a **Reaction** or a **Menu**. **Eyes setup...** is only in the **+** of the top bar. The list button next to it adds many cards at once (see [Add many](#add-many)).
- The red trash button takes the menu and everything inside it off the avatar and out of the list. The files stay. It asks first.
- Drag a card by its dotted handle to move it. Drop it on the top bar to put it in the root menu.
- Above the cards: **Search** filters them, the arrows fold or open them all, and the drop-down limits the list.

### Toggle cards

A toggle card has a name, the menu it sits in, an **icon** field, a **Default** check box (checked = on when the avatar loads), **Apply** and the trash button. Under it are its rows, added with these buttons:

| Button | What the row changes |
|---|---|
| **+ GameObject** | Shows or hides an object. Pick **Show when on** or **Hide when on**. |
| **+ BlendShape** | Sets a blend shape. Type its name, or pick it with **...** |
| **+ Material** | Changes a number, range or colour property of a material. Pick it with **...**, or use the **Eyedropper** and change the property in the Material inspector. |
| **+ Material swap** | Replaces the material in one slot of a renderer. **Off** is the material that is there now. |
| **+ Component** | Turns a component on or off. A Particle System is switched through its emission. |
| **+ Transform** | Changes the position, rotation or scale of an object. **Animation window:** records it from Unity's Animation window. |

- Each row has an **Off** and an **On** value. **Not used** means the row does nothing in that state. Remove a row with its **x**.
- A long card shows the first rows. **Show n more rows** opens the rest.
- The slider ("Move to preview in the Scene view") shows the card on the avatar without applying: 0 is Off, 1 is On. The two-arrows button swaps the On and Off values of every row.
- **Advanced** shows the card's settings:
  - **Parameter**: the parameter name, made by Apply.
  - **Saved**: VRChat keeps the value when you change avatar or world.
  - **Synced**: other players see the change. It costs **Sync bits**.
  - **Type** and **Default**.
  - **Lerp (s)**: the seconds it takes to move to a new value. 0 is at once.
- **Also in the clip (n)** lists changes inside an imported clip that no row shows. They are kept and keep working. **Make row** turns one into a row.

### Reaction cards

A reaction card has a name, an icon, **Apply** and the trash button, the rows of a toggle card, and these lines. Until something is picked under **Driven by**, only that line shows.

| Line | What it does |
|---|---|
| **Driven by** | The value that moves the card. A PhysBone without a parameter name gets one at Apply. |
| **Moves** | **Follows the value** or **Switches on and off**. |
| **Range** | **0% at** and **100% at**, or **On at** and **Off at**. A range may go down, for example falling. **Turning** counts the same to the left and to the right. |
| **Loses to** | An FX layer that should win over this card. **Nothing** means the card wins. |
| **Menu** | **Menu switch** adds a button that turns the reaction on and off. It costs 1 sync bit; without it the card costs nothing. |
| **Pause** | **While face tracking is on** stops the reaction then. |
| **Only while** | The card runs only while one other parameter of the FX is on, off, above or below a number. |

### Choice cards

A Choice card is one menu control with several options, and one is on at a time. Each option has a number, a name and an icon. Each row holds one value per option.

- **+ Option** adds an option. **Close gaps** numbers the options again without gaps (1, 3, 5 become 1, 2, 3). It asks first.
- **Bits** is the sync cost of the card.
- **sub-menu** checked: the options open in their own sub-menu. Unchecked: each option is a button in the card's menu, one button per option.
- Option 0 is the default. **Writes nothing** on option 0: with Write Defaults off the last look stays, with it on the scene values come back.
- **Per-option rows** turns old On / Off rows into rows with one value per option.
- The chip "On for: ..." on a row shows for which options the row is On. Click it to change.

### Radials and Puppets

Make a toggle card and set its **Type** to **Radial (Float)** or **Puppet (Float)**.

- A **Radial** is a slider from 0 to 1 in the menu. Its rows have a value at each point, and a Radial can have several points. The **Default** is the start value.
- A **Puppet** is a 2-axis or 4-axis menu control. Pick **Axes**. Rows hold a value per position (Center, Up, Right, Down, Left). **Preview** shows it on the avatar: drag in the pad.

Press **Apply** before you preview a card that depends on other cards. If something is missing, the card lists it, and **Show** takes you there.

### Presets

A **Preset** is one menu button that sets several cards at once, for example "Casual outfit".

- **+ Row** adds a card and the value to set. **Default** puts the row at that card's default.
- **Turn off menus** (**Choose menus...**) also turns off every on/off toggle in the chosen menus that has no row in the preset.
- The card shows **Applied** or **Not applied**. Apply it again after a change.
- A preset cannot set a Puppet, and two rows cannot use the same card.

### Rules

Rules link on/off toggles. **Rules (n)** lists them, and **Apply rules** writes them.

- **Exclusive**: only one of the toggles is on at a time.
- **Link**: turning A on turns the others on.
- **Requires**: the others work only while A is on.

Add a toggle to a rule with its **+**, take one out with its **x**, and remove the rule with the trash button. **+R** on a toggle in the Tree Menu starts a rule with that toggle.

### Add many

The list button next to **+** opens a picker. Check objects (**All**, **None**, **Use selection** takes what is selected in the Hierarchy) and press **Add**. You get one row or card per checked object, in one Undo step.

**Add material properties** opens the Materials window: check materials, add properties with **+ Property**, set **Off** and **On** (**Set all** gives them all the same values), and press **Add**. You get one toggle per renderer and property, or one row per renderer, depending on where you opened it.

### Eyes setup and Icon Maker

See [Set up blink and reactions](#set-up-blink-and-reactions) and [Make menu icons](#make-menu-icons).

<a id="tree-menu"></a>

## <img src="images/icons/list-tree.svg" width="22" height="22" alt=""> Tree Menu

The avatar menu as VRChat will show it. Hover an orange item's name to see what is wrong.

![Tree Menu tab with numbered parts](images/tt-tree-menu-numbered.png)

1. **Type chip:** **B** on/off toggle, **I** Choice card, **F** Radial or Puppet, **P** Preset.
2. **Apply dot:** green = applied, orange = press **Apply**.
3. **+R:** starts a [rule](#rules) with this toggle.
4. **DBT chip:** the toggle is in the combined Direct Blend Tree. An orange chip means it is out of date: press **Sync DBT**.
5. **Slots:** how many of the 8 buttons this menu uses.
6. **Magnifier:** shows the menu file in the Project window, or the toggle's first object in the Hierarchy.
7. **Trash:** removes the menu and everything in it from the avatar and the list. The files stay.
8. **Grey ?:** the card has its own FX layer. Hover it to see why.

More on this tab:

- "4 outside" counts controls that are in the avatar menu but not made by **Toggle Tweak**.
- **Search** filters the tree. **Show Hidden** also lists the controls of menu files **Toggle Tweak** does not own (read only), and every VRCFury and Modular Avatar toggle.
- Drag a line by its dotted handle to move it.

### The Clips view

Turn on **Clips** at the end of the search bar. The tree then lists the animation clips each card makes. Orange means a clip or its target is missing: apply again.

![Clips view](images/tt-animation.png)

<!-- marks -->
1. **Clips** switch
2. **Add clip...**
3. **Go to toggle**
4. The Add clip window: **Clip** and **Goes to**
5. **Add**

**Add clip...** adds your own animation to a card. Pick the **Clip** and where it plays (**Goes to**), then press **Add**. Your clip is never changed.

<a id="parameters"></a>

## <img src="images/icons/variable.svg" width="22" height="22" alt=""> Parameters

Every expression parameter, with its owner, type, default, saved, synced and sync cost.

![Parameters tab](images/tt-parameters.png)

<!-- marks -->
1. Parameters and sync bits in use
2. Owner chips: click to hide their rows
3. Search
4. Sort, and **Group by menu**
5. **Open inspector**
6. Removes one parameter

- The bar shows **Parameters (n)** and the sync bits in use. Click an owner chip to hide its rows. **Search**, sort and **Group by menu** help you find a parameter.
- Columns: **Name**, **Owner**, **Type**, **Default**, **Saved**, **Synced**, **Bits**. Changing a type can break layers that read the parameter, so it asks first.
- Check rows to change **Saved** and **Synced** for many at once. **Unsync** stops syncing one parameter.
- **n not used: m bits**, **Unsync unused (n)** and **Remove unused (n)**: see [Fit the sync budget](#fit-the-sync-budget).
- **Animator only (n)** lists parameters that a layer uses but the Expression Parameters do not have, so VRChat cannot sync or save them. **Add** adds one, **Add all** adds every one.
- **Open inspector** opens the Expression Parameters file in its own Inspector.


<a id="fx-layers"></a>

## <img src="images/icons/layers.svg" width="22" height="22" alt=""> FX Layers

Every layer of the FX controller, with its owner, weight, states and Write Defaults.

![FX Layers tab](images/tt-fx-layers.png)

<!-- marks -->
1. The playable layer to list
2. **Open in Animator**
3. **Merge controller**
4. **Limit shapes**
5. **Set all WD on** / **Set all WD off**
6. Owner chips: click to hide their rows
7. **Animator**: opens this layer

- The drop-down at the top picks which playable layer to list. Only FX is **Toggle Tweak**'s. The others are read only.
- Each row shows the **Layer**, its owner, the **Card** that made it (click to open it in Menus), and **WD on**, **WD off** or **WD mixed**. **Animator** opens the layer in Unity's Animator.
- **Set all WD on** / **Set all WD off** change every creator layer in the `TT_` copy. Additive layers stay on, because they need it. Open a layer for **This layer WD on** / **This layer WD off**.
- **Limit shapes** gives blend shapes a maximum. Pick the **Mesh**, set the maximum per shape and press **Apply**. Clips that go over it get a `TT_` copy with the shape scaled down. **Undo limits** removes the limits. One mesh per Apply.
- **Merge controller** copies the layers of another controller into the `TT_` copy. It shows the sync budget before and after.
- **Swap clips** replaces the clips of a layer's states.
- **Clean up** opens the [Clean up window](#clean-up-unused-files).
- Layers that Modular Avatar adds at build are listed apart. **Toggle Tweak** does not change them.

<a id="check"></a>

## <img src="images/icons/clipboard-check.svg" width="22" height="22" alt=""> Check

Run this tab before every upload. **Check again** runs it again, and **Copy report** copies every line as text.

![Check tab](images/tt-check.png)

<!-- marks -->
1. **Check again**
2. **Copy report**
3. Errors and warnings at a glance
4. **Sync budget**
5. **Show**: goes to the card
6. A fix button (here **Fill from FX**)

- **Validation**: setup problems. Click a line to go there. Many lines have a fix button.
- **Sync budget**, **PC and Quest**, **All Toggles**, **Combined DBT**: the sync bits in use against the maximum. **Fit budget** offers fewer bits for some cards.
- **Menus**: a menu has more controls than VRChat allows, or the same control is more than once on a page. **Select** shows the menu file.
- **FX layers**: the Write Defaults of the layers, and a warning when they are mixed. It also lists a parameter that animations wait for but nothing on the avatar sets (no menu control, contact, PhysBone, driver or clip), with how many states may never run. It is information only: an OSC app can still set it. It also names a later layer that writes the same value as a card and so wins over it.
- **PC and Quest**: shown when another version of the avatar is in the open scenes (named in the SDK's Per-Platform Overrides, or with the same Blueprint ID) and its parameter list differs. It also says when two avatars have the same Blueprint ID and neither names the other: fine for a PC and Quest pair, but a copy (Ctrl+D) would replace the first avatar when you upload it. It also names a Reaction card that does nothing on another avatar with the same FX, because the PhysBone there has no parameter name or another one.
- **Avatar files**: which files the avatar uses, and whether they are `TT_` copies.
- **Leftovers**: what the Clean up window would remove.
- **Recent actions (n)**: what **Toggle Tweak** did in this Unity session. **Show** takes you there.

<a id="settings"></a>

## <img src="images/icons/settings.svg" width="22" height="22" alt=""> Settings

The setup steps are in [Start here: the Settings tab](#start-here-the-settings-tab).

### Setup

This section is the same in **Toggle Tweak** and **Component Tweak**, and both windows always show the same avatar: pick another one in one window, and the other follows.

- **Detect avatar** uses the avatar selected in the Hierarchy, or the one in the open scene. The **Avatar** field holds it.
- **Toggle Tweak** and **Component Tweak** hold the data file of each tool for this avatar. **New** makes the files that are missing, never a second one. Every file **Toggle Tweak** makes goes into the folder of its data file. **Move to <folder>** moves that folder to the standard place, and links stay. A warning here says when another avatar in the open scenes uses the same files: a toggle you make then changes both. **Duplicate avatar...** is the way out.
- **Apply with VRC build**: **Toggle Tweak** applies everything before the VRChat SDK builds the avatar. A problem stops the build.
- **Duplicate avatar...** makes a new version of the avatar with its own files. See below.

### Duplicate an avatar

Use this for a second version of your avatar, like a summer or a winter one. A copy made with Unity's Ctrl+D still uses the files of the first avatar, so a toggle you change on one changes the other too.

1. Press **Duplicate avatar...** in the **Setup** section.
2. Type a **Name**. The window shows what the new avatar gets of its own and what stays shared.
3. Press **Duplicate**. The new avatar stands beside the first one, and both windows switch to it.
4. Read the report. **Links to other avatars** should be 0. **Show** selects the new avatar.

- **Its own:** the cards, FX controller, Expression Parameters, menus, the clips and icons **Toggle Tweak** made, and the **Component Tweak** settings.
- **Shared:** materials, textures, and an empty menu that an add-on puts its buttons in. That menu goes into `Assets/Sildar/TT/Shared`, and **Toggle Tweak** takes no cards in it.
- **Upload:** the new avatar has no Blueprint ID, so VRChat gets it as a new avatar. Its Per-Platform Overrides are empty.
- **Add-ons** made with Modular Avatar or VRCFury come along unchanged. If one puts its buttons in a menu that has buttons of its own, the window names it and stops before it makes anything.
- **Ctrl+Z** removes the new avatar (press it twice after **Show**). Its files stay (its folder in `Assets/Sildar/TT` and its **Component Tweak** data file in `Assets/Sildar/CT`), so the name stays used.

### Avatar files

The FX controller, Expression Parameters and Menu of the avatar.

- **Make TT copies** makes the `TT_` copies and switches the avatar to them. The base layer, gestures and face tracking stay as they are.
- **Use creator's files** puts the original files back on the avatar.
- Pick a file in a field to switch the avatar to it.

### Tools

**Import Menu...** opens the [Import Menu](#import-menu) window, and **Clean up** opens the [Clean up](#clean-up-unused-files) window.

### DBT

**Combined DBT** puts the toggles and Radials that can share one FX layer into the "TT DBT" layer when you apply. This makes fewer layers. It does not lower sync bits. It is off at first. **Sync DBT** moves cards that are already applied. Choice cards, cards used by rules or presets, and cards that change the same thing as another card keep their own layers.

### Import Menu

![Import Menu window](images/tt-import-menu.png)

<!-- marks -->
1. The menu to import
2. **Avatar menu**: use the avatar's own menu
3. What happens to each row: New, Warnings, No actions, In Toggle Tweak, Kept
4. VRCFury and Modular Avatar toggles: outfit and add-on toggles are greyed out; the avatar's own are imported only if you check them

Pick a menu with **Menu** or **Avatar menu**, or drop one anywhere on the window. **Rescan** reads it again. See [Take over a creator's menu](#take-over-a-creators-menu) for the steps.

- A slider made with Motion Time imports every key position as a point of the Radial.
- Toggles of outfits and add-on prefabs are greyed out and never imported. They keep working through VRCFury or Modular Avatar.

### Shader templates

The Unity menu **Tools > Sildar > Shader Templates [TT]** opens the shader templates. **Toggle Tweak** puts its shader marks on a `TT_` copy of a material, never on the creator's.

---

<a id="things-to-know"></a>

## <img src="images/icons/lightbulb.svg" width="22" height="22" alt=""> Things to know

- **Apply and Preview.** The slider on a card only previews. The avatar changes when you press **Apply**. Ctrl+Z undoes an Apply.
- **Write Defaults.** Mixed Write Defaults make clothes flash. See [Fix flashing or vanishing clothes](#fix-flashing-or-vanishing-clothes).
- **Choice option 0.** It is the default, and it can **write nothing**. Then what you see depends on Write Defaults.
- **Menu buttons.** VRChat allows 8 buttons per menu. A Choice card without a sub-menu uses one button per option.
- **Sync bits.** Each synced card costs bits. 256 is the limit for one avatar.
- **Read only.** The FX Layers tab can only change a `TT_` copy. Make the copies first.
- **Locked materials.** On a locked (optimized) Poiyomi material, only properties marked **A** (Animated) or **RA** (Renamed) can move. The rest is fixed, also when a clip changes it. Mark the property in the shader inspector before you lock the material. The Validation bar tells you which one, and **Unlock, mark, lock** does it for you.

<a id="messages-you-may-see"></a>

## <img src="images/icons/message-square.svg" width="22" height="22" alt=""> Messages you may see

| Message | What it means |
|---|---|
| No avatar assigned. Select an avatar and click Detect avatar. | Go to the Settings tab and pick the avatar. |
| Read only: no Toggle Tweak data for this avatar. | Press **New** in Settings. |
| Read only here: this controller is not a TT_ copy. | Press **Make TT copies** in Settings. |
| Read only: **Toggle Tweak** only works on FX. | The drop-down in FX Layers shows another playable layer. |
| DBT is out of date. | Press **Sync DBT**. |
| Preview needs these toggles to be applied first | Apply the listed cards, then preview. |
| Two rows use the same toggle. Remove one. | A preset has the same card twice. |
| Sub-menu exists. Press Apply to remove it. The menu file stays. | You unchecked **sub-menu** on a Choice card. Apply to finish. |
| (made when applied) | The parameter does not exist until you press Apply. |
| Pick what drives the card. | A Reaction card with nothing under **Driven by**. |
| '...' is not on the avatar anymore. | The object a Reaction card reads is gone or renamed. Pick it again. |
| Action 1: a card that follows a value cannot ... | Remove that row, or pick **Switches on and off** under **Moves**. |
| Added at build (VRCFury / Modular Avatar) | Those tools add this when the avatar is built. **Toggle Tweak** lists it but does not change it. |
| Make the Toggle Tweak data first: there is no folder to save the icons in. | Press **New** in Settings. |

[Back to the top](#toggle-tweak-guide)
