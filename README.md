<p align="center">
  <img src="docs/images/sildar-logo.png" alt="Sildar Tools logo" width="128">
</p>

<h1 align="center">Sildar Tools</h1>

<p align="center">
  Free Unity editor tools for VRChat avatars.<br>
  Build toggles and menus, clean up PhysBones, and tidy your textures, without opening the Animator.
</p>

<p align="center">
  <img src="https://img.shields.io/badge/Unity-2022.3-black?logo=unity" alt="Unity 2022.3">
  <img src="https://img.shields.io/badge/VRChat%20Avatars%20SDK-3.10%2B-1f6feb" alt="VRChat Avatars SDK 3.10 or newer">
  <img src="https://img.shields.io/badge/license-MIT-green" alt="MIT licence">
</p>

<p align="center">
  <a href="#install"><b>Install</b></a> ·
  <a href="docs/user-guide.md"><b>Start here</b></a> ·
  <a href="https://github.com/Sildar-lab/Sildar-Tools/releases/latest"><b>PDF guides</b></a> ·
  <a href="#report-a-problem-or-an-idea"><b>Report a problem</b></a>
</p>

---

Sildar Tools is one Unity package with three tools. They open from the Unity menu **Tools > Sildar**.

| Tool | What it does for you | Guide |
|---|---|---|
| <span style="white-space:nowrap"><img src="docs/images/icons/toggle-right.svg" width="16" height="16" alt=""> **Toggle Tweak**</span> | Builds toggles, outfit choices, sliders, presets and menus into your avatar | [Read](docs/tt.md) · [PDF](https://github.com/Sildar-lab/Sildar-Tools/releases/latest/download/Toggle-Tweak-Guide.pdf) |
| <span style="white-space:nowrap"><img src="docs/images/icons/bone.svg" width="16" height="16" alt=""> **Component Tweak**</span> | Shows what your PhysBones and colliders cost, and cleans them up | [Read](docs/ct.md) · [PDF](https://github.com/Sildar-lab/Sildar-Tools/releases/latest/download/Component-Tweak-Guide.pdf) |
| <span style="white-space:nowrap"><img src="docs/images/icons/brush.svg" width="16" height="16" alt=""> **Texture Extractor**</span> | Makes masks from the mesh, puts textures in tidy folders, cleans slots, syncs settings | [Read](docs/te.md) · [PDF](https://github.com/Sildar-lab/Sildar-Tools/releases/latest/download/Texture-Extractor-Guide.pdf) |

New here? Read the [user guide](docs/user-guide.md) first ([PDF](https://github.com/Sildar-lab/Sildar-Tools/releases/latest/download/Sildar-Tools-User-Guide.pdf)). It covers install, the first steps and which tool to open for which job.

<a id="why-sildar-tools"></a>

## <img src="docs/images/icons/zap.svg" width="22" height="22" alt=""> Why Sildar Tools

- **No wait when you press Play.** **Toggle Tweak** writes the animations, parameters and menu into your avatar when you press **Apply**. Build tools like VRCFury and Modular Avatar make their changes each time you enter Play mode or upload. Sildar Tools has no such step, so Play mode starts like on any avatar.
- **What you see is what you upload.** The layers and menus are real files in your project. You can open them in the Animator or the menu editor at any time. Forgot to press **Apply**? **Toggle Tweak** applies the rest when you upload (you can switch this off).
- **Nothing extra to install.** You only need the VRChat Avatars SDK, which every avatar project already has.
- **Works next to VRCFury and Modular Avatar.** **Toggle Tweak** never changes the toggles of outfits and add-ons, so they keep working as usual.

<a id="toggle-tweak"></a>

## <img src="docs/images/icons/toggle-right.svg" width="22" height="22" alt=""> Toggle Tweak

<p align="center"><img src="docs/images/tt-demo.gif" alt="Toggle Tweak: adding a toggle, applying it and previewing it on the avatar" width="720"></p>

Make toggles in the **Menus** tab, card by card, and press **Apply**. **Toggle Tweak** writes the animations, parameters and Expressions Menu for you. No Animator, no layers to wire by hand.

- **One card = one menu button.** Show or hide objects, set blend shapes, change materials, move bones.
- **Preview on the avatar** with a slider before you apply.
- **Choice cards, Radials, Puppets and Presets**, for outfit colours, sliders and one-click looks.
- **Reaction cards** move by themselves when someone pulls a tongue, touches the avatar or talks.
- **Your creator's files stay as they are.** **Toggle Tweak** works on `TT_` copies.
- **Import a creator's menu** and keep editing it as cards.
- **Icon Maker** makes menu icons from a photo of your avatar.
- **Check tab** finds problems before you upload.

[Read the **Toggle Tweak** guide](docs/tt.md)

<a id="component-tweak"></a>

## <img src="docs/images/icons/bone.svg" width="22" height="22" alt=""> Component Tweak

<!-- demo GIF later: <p align="center"><img src="docs/images/ct-demo.gif" alt="Component Tweak: cleaning safe PhysBones and seeing the rank get better" width="720"></p> -->

See what your PhysBones and colliders cost, with the VRChat SDK's own numbers, and make them cheaper.

- **Clean** removes what the avatar does not need. Green rows are safe.
- **Body colliders** adds one collider per body part, measured from the body mesh.
- **Copy** brings PhysBones and contacts over from another avatar.
- **Shapes** edits blend shapes and bones, and moves bone changes onto an outfit.

[Read the **Component Tweak** guide](docs/ct.md)

<a id="texture-extractor"></a>

## <img src="docs/images/icons/brush.svg" width="22" height="22" alt=""> Texture Extractor

<!-- demo GIF later: <p align="center"><img src="docs/images/te-demo.gif" alt="Texture Extractor: making a mask from the mesh" width="720"></p> -->

Make mask textures straight from your mesh with **Mask from Mesh**, in the **Mask** tab. Paint on the UV layout or on the avatar itself, and the mask fits the mesh exactly.

- **White where** you choose: painted vertices, bones, a blend shape, the distance to another mesh, a direction, or the curves of the mesh.
- **Soft or hard edges**, with padding so you see no seams.
- **RGBA Maker** packs four masks into one texture.
- Also: **Extract** puts textures in tidy folders, **Cleaner** clears unused slots, **Sync** copies Poiyomi or lilToon settings between materials.

[Read the **Texture Extractor** guide](docs/te.md)

<a id="your-files-are-safe"></a>

## <img src="docs/images/icons/shield-check.svg" width="22" height="22" alt=""> Your files are safe

- Almost every change is one **Ctrl+Z** step. The few exceptions, like **Move** in **Texture Extractor**, are listed in the [user guide](docs/user-guide.md#what-ctrlz-does-not-undo).
- **Toggle Tweak** never changes the creator's FX controller, Expression Parameters or Menu. It makes `TT_` copies and works on those.
- Files that a tool cleans up go to a **Trash** folder in your project. Nothing is deleted.

<a id="install"></a>

## <img src="docs/images/icons/package-plus.svg" width="22" height="22" alt=""> Install

You need a Unity 2022.3 VRChat avatar project with the VRChat Avatars SDK 3.10 or newer and [Git for Windows](https://git-scm.com).

1. In Unity, open **Window > Package Manager**.
2. Click **+** at the top left, then **Add package from git URL...**
3. Paste this line and click **Add**. It installs the newest version, and your project stays on that version until you [update](#update):

   ```
   https://github.com/Sildar-lab/Sildar-Tools.git?path=/com.sildar.tools#st-0.3.1
   ```

   Release notes and the PDF guides of the latest update are on the [latest release](https://github.com/Sildar-lab/Sildar-Tools/releases/latest) page.

4. Open the tools from **Tools > Sildar**.

Step by step, other ways to install, and fixes for common errors: [user guide](docs/user-guide.md#install).

<a id="update"></a>

## <img src="docs/images/icons/refresh-cw.svg" width="22" height="22" alt=""> Update

When a newer version is out, a green **Update** button shows in the tool window's header. Click it, and Unity installs the new version for you. You can also change the tag at the end of the install line. Old tags are never removed, so you can always go back.

<a id="help-inside-the-tools"></a>

## <img src="docs/images/icons/mouse-pointer-click.svg" width="22" height="22" alt=""> Help inside the tools

Every tool window has a **?** button in its header. It opens that tool's guide here on GitHub, for the version you have installed.

<p align="center"><img src="docs/images/header-help.png" alt="Tool window header with the ? and Report buttons" width="720"></p>

<a id="report-a-problem-or-an-idea"></a>

## <img src="docs/images/icons/bug.svg" width="22" height="22" alt=""> Report a problem or an idea

Click **Report** in a tool window's header, or open the **Issues** tab here and click **New issue**. Pick **Bug report** or **Suggestion**.

<a id="credits"></a>

## <img src="docs/images/icons/heart.svg" width="22" height="22" alt=""> Credits

- Lucide Contributors
- Cole Bemis (Feather)

Their licences are in [THIRD-PARTY-NOTICES.md](com.sildar.tools/THIRD-PARTY-NOTICES.md), and for the icons in these guides in [docs/images/icons/LICENSE](docs/images/icons/LICENSE).

<a id="licence"></a>

## <img src="docs/images/icons/scale.svg" width="22" height="22" alt=""> Licence

The tools are under the MIT licence: see [LICENSE](LICENSE). You can use them on any avatar, free or sold. If you publish an avatar made with the tools, it would be kind to write "Sildar Tools by Sildar-lab" in its credits.

The name "Sildar Tools" and the Sildar logo are not covered by the MIT licence: see [BRANDING.md](BRANDING.md).
