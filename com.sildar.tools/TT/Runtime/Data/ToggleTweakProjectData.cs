using System.Collections.Generic;
using UnityEngine;
using VRC.SDK3.Avatars.ScriptableObjects;

namespace Sildar.ToggleTweak
{
    // The Avatar Data asset: one avatar's cards, menus, presets and settings. This class must stay in a file with the
    // same name (ToggleTweakProjectData.cs).
    // Unity links a ScriptableObject asset to its script by file name. If the names
    // differ, saved assets lose their script reference.
    [CreateAssetMenu(
        fileName = "ToggleTweakProject",
        menuName = "Sildar/Toggle Tweak/Project Data",
        order = 1)]
    public class ToggleTweakProjectData : ScriptableObject
    {
        // Persistent identifier of the avatar root in its scene (GlobalObjectId string).
        public string avatarGlobalId = "";

        // Root folder for generated assets, for example "Assets/ToggleTweak Test".
        public string assetRoot = "";

        public List<ToggleConfiguration> toggles = new List<ToggleConfiguration>();
        public List<ToggleGroup> groups = new List<ToggleGroup>();

        // Presets: menu buttons that set several toggles, radials and Choice cards at once.
        public List<PresetConfiguration> presets = new List<PresetConfiguration>();

        // The order of toggles, radials, Choice cards and presets together (their IDs). Items that are not in
        // the list come after the listed ones: toggles first, then presets. Empty = toggles first, then presets.
        public List<string> itemOrder = new List<string>();

        public long ToggleRank(ToggleConfiguration toggle)
        {
            return ItemRank(toggle.Id, false, toggles.IndexOf(toggle));
        }

        public long PresetRank(PresetConfiguration preset)
        {
            return ItemRank(preset.Id, true, presets.IndexOf(preset));
        }

        private long ItemRank(string id, bool isPreset, int listIndex)
        {
            int at = itemOrder != null && !string.IsNullOrEmpty(id) ? itemOrder.IndexOf(id) : -1;
            if (at >= 0)
                return at;
            int listed = itemOrder != null ? itemOrder.Count : 0;
            return listed + (isPreset ? 100000 : 0) + listIndex;
        }

        // Extra pages ("More" pages) of the root menu, in order. Page 1 is the avatar's own root menu.
        public List<VRCExpressionsMenu> rootOverflowPages = new List<VRCExpressionsMenu>();

        // Main-menu controls kept as is by Import, with their place among Toggle Tweak's entries. Old data: empty (they stay
        // where they are).
        public List<KeptRootControl> keptRootControls = new List<KeptRootControl>();

        // Optional mode: plain on/off toggles share ONE FX layer with one Direct Blend Tree ("TT DBT")
        // instead of one layer each. Off by default. It does not reduce the synced bits.
        public bool combinedDbt = false;

        // Rules between Bool toggles (Exclusive, Link, Requires). Stage 1: data only, not applied to the avatar.
        // Old assets without this field load as an empty list. Keep this field at the end.
        public List<ToggleRule> rules = new List<ToggleRule>();
        // Signature of the rule layers written by the last Apply rules. Only used for the status dot of the Rules section.
        public string appliedRulesSignature = "";

        // Version of this data (redesign plan Stage 1, dcain 2026-11-10). 0 = made before versions existed.
        // EnsureIds upgrades older data step by step up to CurrentDataVersion. Keep this field at the end.
        public int dataVersion = 0;
        // 1 = EnsureIds (runtime). 2 = GameObjectToggleBuilder.UpgradeData in the editor (Choice rows with a value per option).
        // 3 = the shared order of sub-menus and items per menu (sharedOrder), made by the same upgrade.
        public const int CurrentDataVersion = 3;

        // Bit widths of Radial parameters, kept after their card is removed, so a re-import gets them back instead of 8
        // (dcain 2026-11-10: the budget went from 266 to 517 after deleting and re-importing). Keep this field at the end.
        public List<RememberedBitWidth> rememberedBitWidths = new List<RememberedBitWidth>();

        // The order of everything inside each menu, sub-menus and items mixed (tt-menu-polish P8, data version 3). One entry
        // per menu ("" = root menu, else the group ID); ids = group IDs (sub-menus) and toggle / preset IDs. A Choice card is
        // one id (its sub-menu sits where the card is). The "-->" overflow groups are not listed: they always stay last.
        // Empty list = data before version 3. Keep this field at the end.
        public List<MenuOrderEntry> sharedOrder = new List<MenuOrderEntry>();

        // The ordered ids of a menu ("" = root menu), or null when the menu has no entry yet.
        public List<string> SharedOrderOf(string menuId)
        {
            menuId = menuId ?? "";
            if (sharedOrder == null)
                return null;
            MenuOrderEntry entry = sharedOrder.Find(e => e != null && (e.menuId ?? "") == menuId);
            return entry != null ? entry.ids : null;
        }

        // Called before a card is removed: remembers the bit width of a Radial (8, the default, removes the entry) or of a
        // Choice card with a fixed width (Auto, 0, removes the entry).
        public void RememberBitWidth(ToggleConfiguration toggle)
        {
            if (toggle == null || string.IsNullOrEmpty(toggle.parameterName) ||
                (toggle.kind != ToggleKind.Slider && toggle.kind != ToggleKind.Choice))
                return;
            if (rememberedBitWidths == null)
                rememberedBitWidths = new List<RememberedBitWidth>();
            rememberedBitWidths.RemoveAll(r => r == null || r.parameterName == toggle.parameterName);
            int bits = toggle.kind == ToggleKind.Slider ? toggle.sliderBitWidth : toggle.choiceBitWidth;
            bool isDefault = toggle.kind == ToggleKind.Slider ? bits == 8 : bits == 0;
            if (!isDefault)
                rememberedBitWidths.Add(new RememberedBitWidth { parameterName = toggle.parameterName, bits = bits });
        }

        // The remembered bit width of this parameter, or 0 when there is none.
        public int RememberedBitWidthOf(string parameterName)
        {
            if (rememberedBitWidths == null || string.IsNullOrEmpty(parameterName))
                return 0;
            RememberedBitWidth found = rememberedBitWidths.Find(r => r != null && r.parameterName == parameterName);
            return found != null ? found.bits : 0;
        }

        // Makes sure every toggle and group has an ID and upgrades old toggle data.
        // Returns true if anything changed, so the caller can mark the asset dirty.
        public bool EnsureIds()
        {
            bool changed = false;

            foreach (ToggleConfiguration toggle in toggles)
            {
                if (toggle == null) continue;

                if (string.IsNullOrEmpty(toggle.Id)) changed = true;
                toggle.EnsureId();

                if (toggle.MigrateLegacy()) changed = true;
            }

            foreach (ToggleGroup group in groups)
            {
                if (group == null) continue;

                if (string.IsNullOrEmpty(group.Id)) changed = true;
                group.EnsureId();

                // Data from older versions has no parent or page lists.
                if (group.parentGroupId == null) { group.parentGroupId = ""; changed = true; }
                if (group.overflowPages == null) { group.overflowPages = new List<VRCExpressionsMenu>(); changed = true; }
            }

            if (rootOverflowPages == null) { rootOverflowPages = new List<VRCExpressionsMenu>(); changed = true; }
            if (itemOrder == null) { itemOrder = new List<string>(); changed = true; }

            // Data from older versions has no presets.
            if (presets == null) { presets = new List<PresetConfiguration>(); changed = true; }
            foreach (PresetConfiguration preset in presets)
            {
                if (preset == null) continue;

                if (string.IsNullOrEmpty(preset.Id)) changed = true;
                preset.EnsureId();
                if (preset.rows == null) { preset.rows = new List<PresetRow>(); changed = true; }
                if (preset.groupId == null) { preset.groupId = ""; changed = true; }
            }

            // Data from older versions has no rules (the list stays empty and nothing is rewritten).
            if (rules == null) rules = new List<ToggleRule>();
            foreach (ToggleRule rule in rules)
            {
                if (rule == null) continue;

                if (string.IsNullOrEmpty(rule.Id)) changed = true;
                rule.EnsureId();
                if (rule.toggleIds == null) rule.toggleIds = new List<string>();
            }

            if (rememberedBitWidths == null) rememberedBitWidths = new List<RememberedBitWidth>();
            if (sharedOrder == null) sharedOrder = new List<MenuOrderEntry>();

            // Version upgrades, one step at a time. 0 -> 1: nothing to convert (the version field itself is new).
            if (dataVersion < 1) { dataVersion = 1; changed = true; }

            return changed;
        }
    }

    [System.Serializable]
    public class MenuOrderEntry
    {
        public string menuId = "";
        public List<string> ids = new List<string>();
    }

    [System.Serializable]
    public class RememberedBitWidth
    {
        public string parameterName = "";
        public int bits = 8;
    }
}
