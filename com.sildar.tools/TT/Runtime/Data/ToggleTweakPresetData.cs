using System;
using System.Collections.Generic;
using UnityEngine;

namespace Sildar.ToggleTweak
{
    // One row of a preset: a toggle, radial or Choice card of the project and the value the preset sets.
    // The target is stored by the ID of the toggle, so renaming the toggle does not break the preset.
    [Serializable]
    public class PresetRow
    {
        // ID of the target ToggleConfiguration.
        public string targetToggleId = "";

        // Toggle (Bool): true = On, false = Off.
        public bool boolValue = true;

        // Radial (Float): 0 to 1.
        public float floatValue = 1f;

        // Choice (Int): the option value (0 = default state).
        public int choiceValue = 0;
    }

    // A preset: one menu Button that sets several toggles, radials and Choice cards at once.
    // Apply makes one Bool trigger parameter (not synced), one FX layer with a state that has a
    // VRC Avatar Parameter Driver, and one Button control in the menu.
    [Serializable]
    public class PresetConfiguration
    {
        [SerializeField] private string id;

        public string Id { get { return id; } }

        public void EnsureId()
        {
            if (string.IsNullOrEmpty(id))
                id = Guid.NewGuid().ToString("N");
        }

        // Name of the menu button.
        public string presetName = "New Preset";

        // Icon of the menu button (optional).
        public Texture2D icon;

        // ID of the group (menu) that holds the button. Empty = the root menu.
        public string groupId = "";

        // What the preset sets, in order.
        public List<PresetRow> rows = new List<PresetRow>();

        // "Turn off Menu(s)": the preset also turns off every On/Off toggle in these menus (and the menus
        // inside them) that has no row. Sliders and Choice cards are not changed.
        public bool turnOffRest = false;
        public List<string> turnOffGroupIds = new List<string>();

        // Written by Apply: the toggles that 'Turn off Menu(s)' turned off. When this list no longer
        // matches (a toggle was added, moved or applied later), the preset needs Apply again.
        public List<string> appliedTurnOffIds = new List<string>();

        // Written by Apply: the trigger parameter and the FX layer of this preset.
        public string parameterName = "";
        public string layerName = "";
        public bool applied = false;
        // True when an applied preset was only moved (menu, order) after its last Apply: Apply changes the menu assets only.
        public bool menuMoved = false;

        // Apply would change something: never applied, or moved after its Apply.
        public bool NeedsApply { get { return !applied || menuMoved; } }

        // Window only: the details of this preset are hidden.
        public bool collapsed = false;
    }
}
