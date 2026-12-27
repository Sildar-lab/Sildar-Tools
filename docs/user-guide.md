<p align="center"><img src="images/sildar-logo.png" alt="Sildar Tools logo" width="72"></p>

# Sildar Tools: start here

[Home](../README.md) · **User guide** · [**Toggle Tweak**](tt.md) · [**Component Tweak**](ct.md) · [**Texture Extractor**](te.md)

This page is for everyone who is new to Sildar Tools. It explains how to install the tools, which tool to open for which job, and the few ideas that all three tools share. Each tool also has its own guide with every tab and button.

> [!NOTE]
> The pictures in these guides were taken on a test avatar. The windows can look a little different in newer versions.

<a id="contents"></a>

## <img src="images/icons/list.svg" width="22" height="22" alt=""> Contents

- [The three tools](#the-three-tools)
- [What you need](#what-you-need)
- [Install](#install)
- [Which tool for which job](#which-tool-for-which-job)
- [Your files are safe](#your-files-are-safe)
- [The window header](#the-window-header)
- [Update](#update)
- [Common problems](#common-problems)
- [Report a problem or an idea](#report-a-problem-or-an-idea)
- [Words used in the guides](#words-used-in-the-guides)

<a id="the-three-tools"></a>

## <img src="images/icons/package.svg" width="22" height="22" alt=""> The three tools

| Tool | Use it to | Open it from |
|---|---|---|
| <span style="white-space:nowrap"><img src="images/icons/toggle-right.svg" width="16" height="16" alt=""> **Toggle Tweak**</span> | build toggles, outfit choices, sliders, presets and menus into your avatar | **Tools > Sildar > Toggle Tweak** |
| <span style="white-space:nowrap"><img src="images/icons/bone.svg" width="16" height="16" alt=""> **Component Tweak**</span> | see what PhysBones and colliders cost, clean them up, add body colliders, copy components from another avatar | **Tools > Sildar > Component Tweak** |
| <span style="white-space:nowrap"><img src="images/icons/brush.svg" width="16" height="16" alt=""> **Texture Extractor**</span> | make masks from the mesh, put textures in tidy folders, clean texture slots, sync material settings | **Tools > Sildar > Texture Extractor** |

The three tools are one package. You install it once and get all three.

<a id="what-you-need"></a>

## <img src="images/icons/circle-check.svg" width="22" height="22" alt=""> What you need

- A Unity **2022.3** project for VRChat avatars.
- The **VRChat Avatars SDK 3.10 or newer** in that project. All three tools need it.
- **Git for Windows**, from [git-scm.com](https://git-scm.com). Unity uses Git to download the package. After you install Git, close and open Unity Hub and Unity again.

<a id="install"></a>

## <img src="images/icons/package-plus.svg" width="22" height="22" alt=""> Install

<a id="the-easy-way-package-manager"></a>

### <img src="images/icons/mouse-pointer-click.svg" width="22" height="22" alt=""> The easy way: Package Manager

1. Open your avatar project in Unity.
2. Open **Window > Package Manager**.
3. Click **+** at the top left and pick **Add package from git URL...**
4. Paste this line and click **Add**. It installs the newest version, and your project stays on that version until you [update](#update):

   ```
   https://github.com/Sildar-lab/Sildar-Tools.git?path=/com.sildar.tools#st-0.5.1
   ```

5. Wait until Unity has downloaded the package. It shows as **Sildar Tools** in the Package Manager list.
6. Open **Tools > Sildar > Toggle Tweak** to check that it works. The window header shows the version.
7. Set up your avatar in the **Settings** tab of **Toggle Tweak** and **Component Tweak**. Both tools need it before they work: see [Toggle Tweak setup](tt.md#start-here-the-settings-tab) and [Component Tweak setup](ct.md#start-here-the-settings-tab). **Texture Extractor** needs no setup.

> [!TIP]
> Release notes and the PDF guides of the latest update are on the [latest release](https://github.com/Sildar-lab/Sildar-Tools/releases/latest) page. To stay on an older version, change the part after `#` to a tag from the [Releases](https://github.com/Sildar-lab/Sildar-Tools/releases) page.

<a id="the-other-way-edit-the-manifest"></a>

### <img src="images/icons/file-code.svg" width="22" height="22" alt=""> The other way: edit the manifest

1. Close Unity, or leave it open.
2. Open the file `Packages/manifest.json` of your project in a text editor.
3. Add this line right after `"dependencies": {`. It ends with a comma, so it goes before the lines that are already there. Like the line above, it installs the newest version.

   ```
   "com.sildar.tools": "https://github.com/Sildar-lab/Sildar-Tools.git?path=/com.sildar.tools#st-0.5.1",
   ```

4. Save the file and go back to Unity. Unity downloads the package.

Nothing is copied into your `Assets` folder. The package lives under **Packages** in the Project window.

<a id="which-tool-for-which-job"></a>

## <img src="images/icons/signpost.svg" width="22" height="22" alt=""> Which tool for which job

| I want to... | Open | Go to |
|---|---|---|
| Make my first toggle | <span style="white-space:nowrap"><img src="images/icons/toggle-right.svg" width="16" height="16" alt=""> **Toggle Tweak**</span> | [Make your first toggle](tt.md#make-your-first-toggle) |
| Let people pick an outfit colour from a menu | <span style="white-space:nowrap"><img src="images/icons/toggle-right.svg" width="16" height="16" alt=""> **Toggle Tweak**</span> | [Outfit colours with a Choice card](tt.md#outfit-colours-with-a-choice-card) |
| Edit a menu my avatar came with | <span style="white-space:nowrap"><img src="images/icons/toggle-right.svg" width="16" height="16" alt=""> **Toggle Tweak**</span> | [Take over a creator's menu](tt.md#take-over-a-creators-menu) |
| Make something react to a pull, a touch or a voice | <span style="white-space:nowrap"><img src="images/icons/toggle-right.svg" width="16" height="16" alt=""> **Toggle Tweak**</span> | [Make something react by itself](tt.md#make-something-react-by-itself) |
| Make menu icons | <span style="white-space:nowrap"><img src="images/icons/toggle-right.svg" width="16" height="16" alt=""> **Toggle Tweak**</span> | [Make menu icons](tt.md#make-menu-icons) |
| Fix "too many synced parameters" | <span style="white-space:nowrap"><img src="images/icons/toggle-right.svg" width="16" height="16" alt=""> **Toggle Tweak**</span> | [Fit the sync budget](tt.md#fit-the-sync-budget) |
| Fix clothes that flash or vanish | <span style="white-space:nowrap"><img src="images/icons/toggle-right.svg" width="16" height="16" alt=""> **Toggle Tweak**</span> | [Fix flashing or vanishing clothes](tt.md#fix-flashing-or-vanishing-clothes) |
| Lower my PhysBone rank | <span style="white-space:nowrap"><img src="images/icons/bone.svg" width="16" height="16" alt=""> **Component Tweak**</span> | [Make PhysBones cheaper](ct.md#make-physbones-cheaper) |
| Make hair and skirts stop going through the body | <span style="white-space:nowrap"><img src="images/icons/bone.svg" width="16" height="16" alt=""> **Component Tweak**</span> | [Add body colliders](ct.md#add-body-colliders) |
| Bring PhysBones from my old avatar version | <span style="white-space:nowrap"><img src="images/icons/bone.svg" width="16" height="16" alt=""> **Component Tweak**</span> | [Copy PhysBones from another avatar](ct.md#copy-physbones-from-another-avatar) |
| Fit an outfit to the body shape I changed | <span style="white-space:nowrap"><img src="images/icons/bone.svg" width="16" height="16" alt=""> **Component Tweak**</span> | [Move bone changes onto an outfit](ct.md#move-bone-changes-onto-an-outfit) |
| Put the textures of my materials in one tidy place | <span style="white-space:nowrap"><img src="images/icons/brush.svg" width="16" height="16" alt=""> **Texture Extractor**</span> | [Tidy the textures of an avatar](te.md#tidy-the-textures-of-an-avatar) |
| Give several materials the same Poiyomi look | <span style="white-space:nowrap"><img src="images/icons/brush.svg" width="16" height="16" alt=""> **Texture Extractor**</span> | [Copy settings between materials](te.md#copy-settings-between-materials) |
| Make a mask for one part of the mesh | <span style="white-space:nowrap"><img src="images/icons/brush.svg" width="16" height="16" alt=""> **Texture Extractor**</span> | [Make a mask from the mesh](te.md#make-a-mask-from-the-mesh) |

<a id="your-files-are-safe"></a>

## <img src="images/icons/shield-check.svg" width="22" height="22" alt=""> Your files are safe

All three tools are made so that you can try things without fear.

- **Ctrl+Z undoes it.** Almost every change a tool makes to your avatar or materials is one Undo step. The few exceptions are [listed below](#what-ctrlz-does-not-undo).
- **Toggle Tweak works on copies.** It makes `TT_` copies of your avatar's FX controller, Expression Parameters and Menu, and changes only those. The files your avatar came with never change. You can switch back to them at any time.
- **An avatar without these files can start too.** **Make new files** (Settings and Check) fills only the empty ones with new, empty `TT_` files. The avatar then stops using VRChat's default files for them.
- **Nothing is deleted.** When **Toggle Tweak** cleans up unused files, they go to a **Trash** folder in your project, and you can restore them. **Texture Extractor**'s Cleaner never deletes a texture file.
- **Each tool keeps its own data.** **Toggle Tweak** and **Component Tweak** each keep a data file per avatar. **New** in the Settings tab of either tool makes both, once per avatar, before you start.
- **Toggle Tweak makes `Assets/Sildar/TT/Templates` by itself.** It holds the shader templates. You only need it in version control if you edited a file in it.

<a id="what-ctrlz-does-not-undo"></a>

### What Ctrl+Z does not undo

Unity's Undo does not cover files that are moved or overwritten.

| Tool | What you do | How to get back |
|---|---|---|
| **Texture Extractor** | **Move** textures in the Extract tab | There is no way back in the tool. Use **Copy**, or make a backup first. |
| **Texture Extractor** | **Replace this file** in the Mask tab | The old result is gone. Use **Bake** to make a new file instead. |
| **Texture Extractor** | **Copy** textures, or make a mask | The new files stay in your project. Delete them by hand if you do not want them. |
| **Toggle Tweak** | **Clean up** files | Press **Restore** in the Trash list. |
| **Toggle Tweak** | **Clean up** unused objects inside the FX controller | A copy of the controller is saved in the **Trash** folder first. Move it back. |
| **Toggle Tweak** | **Apply** after a "More" page got empty | Ctrl+Z brings the button back and it works. The page file stays in the **Trash** folder until you press **Restore**. |
| **Toggle Tweak** | Make an icon for a card you removed and made again | The new picture replaces the old one. If you undo the removal, the old card shows the new picture: make its icon again. |
| **Toggle Tweak** | Import a menu again | A menu copy with the same name is overwritten. The creator's menu is not changed. |
| **Toggle Tweak** | Let a Validation fix unlock a material and lock it again | The look does not change. You can unlock the material in its shader inspector. |
| **Toggle Tweak** | Move the Toggle Tweak data to the standard folder | Links stay. Move the folder back in the Project window. |
| **Toggle Tweak** | **Duplicate avatar...** | Ctrl+Z removes the new avatar, but its files stay. If you do not want them, delete its folder in `Assets/Sildar/TT` and its Component Tweak data file in `Assets/Sildar/CT` in the Project window. |

> [!TIP]
> Use version control or a backup of your project anyway. It is the best way to keep your work safe.

<a id="the-window-header"></a>

## <img src="images/icons/panel-top.svg" width="22" height="22" alt=""> The window header

Every tool window has the same header.

![Tool window header](images/header-help.png)

<!-- marks -->
1. **?** opens the guide
2. **Report** opens a bug report form

- The **logo**, the tool's **name** and the installed **version**.
- **?** opens this tool's guide on GitHub, for the version you have installed.
- **Report** opens a bug report form on GitHub. It fills in the tool, the version and your Unity and SDK versions. Nothing is sent until you submit the form yourself.
- A green **Update** button shows when a newer version is out.
- Under the tabs, a **help box** explains the tab you are on. Close it with its **x**, and bring it back with **Show help**.

<a id="update"></a>

## <img src="images/icons/refresh-cw.svg" width="22" height="22" alt=""> Update

- **The easy way:** when GitHub has a newer version, a green **Update** button shows in the tool window's header (the tools check once a day). Click it, and Unity installs the new version.
- **Check now:** use **Tools > Sildar > Check for updates**.
- **By hand:** in `Packages/manifest.json`, change the tag at the end of the line to the newer tag, and go back to Unity.

To go back to an older version, put the older tag back. Old tags are never removed.

<a id="common-problems"></a>

## <img src="images/icons/wrench.svg" width="22" height="22" alt=""> Common problems

| What you see | What to do |
|---|---|
| Unity says **"No 'git' executable was found"** | Install Git for Windows, then close and open Unity Hub and Unity again. |
| Errors that **`VRC.SDK3`** or **`com.vrchat.avatars`** cannot be found | The project has no VRChat Avatars SDK, or an older one than 3.10. Add or update it in the VRChat Creator Companion, then open the project again. |
| Errors about **duplicate scripts, assemblies or GUIDs** | Another copy of the tools is in your `Assets` folder. Remove that copy (back it up first). Keep your avatar data folders. |
| The **new version does not show** | Check that the tag in `manifest.json` exists on the [Releases](https://github.com/Sildar-lab/Sildar-Tools/releases) page, then close and open the project. |
| The **?** button opens a page that is not found | Your version may be older than these guides. Update the tools, or open the guides from the [front page](../README.md). |

<a id="report-a-problem-or-an-idea"></a>

## <img src="images/icons/bug.svg" width="22" height="22" alt=""> Report a problem or an idea

Click **Report** in a tool window's header, or open the **Issues** tab on GitHub and click **New issue**. Pick **Bug report** or **Suggestion**.

For a bug, these help a lot:

- the tool and its version (from the window header),
- your Unity and VRChat SDK versions,
- what you did, and what happened,
- the error from the Console (right-click it and pick **Copy**),
- a screenshot, if it helps.

<a id="words-used-in-the-guides"></a>

## <img src="images/icons/book-a.svg" width="22" height="22" alt=""> Words used in the guides

| Word | Meaning |
|---|---|
| **Apply** | Writes what you built in **Toggle Tweak** onto the avatar. Until you press it, nothing on the avatar changes. |
| **Card** | One button of your avatar menu in **Toggle Tweak**: a toggle, a Choice, a Radial, a Puppet, a Preset or a sub-menu. |
| **Choice card** | One menu control with several options, where one option is on at a time, like outfit colours. |
| **Collision checks** | How much work VRChat does to test PhysBones against colliders. Fewer is better. |
| **Data files** | One file per tool and avatar. **Toggle Tweak** keeps your cards in it, and its folder holds every file it makes for the avatar. **Component Tweak** keeps its settings in it. |
| **DBT (Direct Blend Tree)** | A way to put many simple toggles into one animator layer. **Toggle Tweak** can do it for you. It is off by default. |
| **FX controller** | The animator of your avatar that plays toggles and other effects. |
| **Mask** | A black and white texture that tells a shader where an effect shows. |
| **PhysBone** | The VRChat component that makes hair, tails and clothes move. |
| **Reach** | How far a PhysBone chain can swing. Colliders outside its reach do nothing for it. |
| **Row** | One thing a card changes, like showing an object or setting a blend shape. |
| **Sync bits** | The space each synced parameter uses. VRChat allows 256 bits for one avatar. |
| **`TT_` copies** | The copies of the FX controller, Expression Parameters and Menu that **Toggle Tweak** works on. |
| **UV island** | One connected piece of the mesh's UV layout. |
| **Write Defaults (WD)** | An animator setting. When some layers have it on and some off, clothes can flash or vanish. |

[Back to the top](#sildar-tools-start-here)
