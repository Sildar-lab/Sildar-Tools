using System.Collections.Generic;
using UnityEngine;

namespace Sildar.ToggleTweak.Editor
{
    // tt-menu-fixes P2: the "<->" button. Swaps the On and Off value of action rows (number, color, mode, transform,
    // material). Pure data, no Undo and no UI. The Default of the card is never touched.
    internal static class RowValueSwap
    {
        // True when the row has an On / Off pair that can be swapped. A Choice row with its own value per option has none.
        internal static bool CanSwap(ToggleAction action)
        {
            return action != null && !action.HasOptionValues;
        }

        // Swaps the On and Off value of one row. Returns false when the row has nothing to swap.
        internal static bool Swap(ToggleAction action)
        {
            if (!CanSwap(action))
                return false;

            switch (action.actionType)
            {
                case ToggleActionType.BlendShape:
                    Exchange(ref action.onValue, ref action.offValue);
                    return true;
                case ToggleActionType.MaterialProperty:
                    if (action.isColor)
                        Exchange(ref action.onColor, ref action.offColor);
                    else
                        Exchange(ref action.onValue, ref action.offValue);
                    return true;
                case ToggleActionType.MaterialSwap:
                    Exchange(ref action.onMaterial, ref action.offMaterial);
                    return true;
                case ToggleActionType.Transform:
                    Exchange(ref action.onVector, ref action.offVector);
                    return true;
                default:
                    // GameObject and Component: the mode ("On when on" / "Off when on") is the only On / Off value.
                    action.activeWhenOn = !action.activeWhenOn;
                    return true;
            }
        }

        // Swaps every row of a card. Returns how many rows were swapped.
        internal static int SwapAll(IList<ToggleAction> actions)
        {
            int count = 0;
            if (actions == null)
                return count;
            for (int i = 0; i < actions.Count; i++)
                if (Swap(actions[i]))
                    count++;
            return count;
        }

        private static void Exchange<T>(ref T a, ref T b)
        {
            T temp = a;
            a = b;
            b = temp;
        }
    }
}
