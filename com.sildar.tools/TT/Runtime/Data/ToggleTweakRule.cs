using System;
using System.Collections.Generic;
using UnityEngine;

namespace Sildar.ToggleTweak
{
    // Saved rules between cards (Exclusive and the other rule types): ToggleRule, ToggleRuleType.

    // New values are only added at the end, so saved data keeps its meaning.
    public enum ToggleRuleType
    {
        // A group of 2 or more toggles: only one is on at a time.
        Exclusive,
        // toggleIds[0] = A (source). When A turns on, the other toggles turn on too.
        Link,
        // toggleIds[0] = A (the required toggle). The other toggles only work while A is on.
        Requires
    }

    // A rule between Bool toggles. Toggles are referenced by their ID, so a rename or a move never breaks a rule.
    // Stage 1: the rule is only data (it is not applied to the avatar).
    [Serializable]
    public class ToggleRule
    {
        [SerializeField] private string id;
        public string Id => id;

        public ToggleRuleType type = ToggleRuleType.Exclusive;
        public List<string> toggleIds = new List<string>();
        // Parallel to toggleIds: the option value of a Choice card in that slot. -1, a missing entry or a Bool slot = none.
        // Old data has no list, so every slot reads as "none".
        public List<int> slotOptions = new List<int>();

        // The option value of slot i, or -1 when the slot has none.
        public int OptionAt(int i)
        {
            return slotOptions != null && i >= 0 && i < slotOptions.Count ? slotOptions[i] : -1;
        }

        public void EnsureId()
        {
            if (string.IsNullOrEmpty(id))
                id = Guid.NewGuid().ToString("N");
        }
    }
}
