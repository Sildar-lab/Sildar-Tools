using System.Collections.Generic;
using System.Linq;
using Sildar.ToggleTweak.Editor;
using UnityEngine;
using VRC.Dynamics;

namespace Sildar.ComponentTweak.Editor
{
    // Avatar tab: the ticked rows, the Check menu (All shown, None, Same settings), the section tick boxes, and the Set
    // menu (Allow Grabbing / Allow Posing / Reset When Disabled for the ticked PhysBones).
    // Only one type can be ticked at a time (PhysBones or colliders), so the Inspector can edit all ticked items together.
    // Read only: ticking changes only the window's tick set and Unity's selection, never the avatar.
    public partial class ComponentTweakWindow
    {
        // The ticked components. Always one type only: all PhysBones or all colliders.
        private readonly HashSet<Component> ticked = new HashSet<Component>();

        // True when the ticked components are colliders (false for PhysBones or nothing ticked).
        private bool TickedAreColliders()
        {
            foreach (Component c in ticked)
                return c is VRCPhysBoneColliderBase;
            return false;
        }

        // The type 'All shown' works on: the ticked type, else PhysBones (colliders when no PhysBone is shown).
        private bool ActiveTypeIsColliders()
        {
            if (ticked.Count > 0)
                return TickedAreColliders();
            return shownPhysBones.Count == 0 && shownColliders.Count > 0;
        }

        private static string SwitchMessage(bool colliders)
        {
            return "Switched to " + (colliders ? "Colliders" : "PhysBones") + ": one type at a time keeps the Inspector useful.";
        }

        // One row was ticked or unticked by hand (a pair row ticks or unticks both sides).
        private void SetTick(TreeItem item, bool on)
        {
            bool colliders = item.kind == KindColRow;
            List<Component> components = ComponentsOfItem(item);
            if (components.Count == 0)
            {
                // The component was deleted before the rescan: put the checkbox back in step.
                if (treeList != null)
                    treeList.RefreshItems();
                return;
            }

            // Ticking the other type clears the ticks first.
            bool switched = on && ticked.Count > 0 && TickedAreColliders() != colliders;
            if (switched)
                ticked.Clear();
            foreach (Component c in components)
                if (on)
                    ticked.Add(c);
                else
                    ticked.Remove(c);
            OnTicksChanged(switched ? SwitchMessage(colliders) : null);
        }

        // A section's tick box: tick all its shown rows, or untick them.
        private void TickSection(TreeItem header, bool on)
        {
            if (on)
                AddTicks(header.members, header.colliders);
            else
            {
                foreach (Component c in header.members)
                    ticked.Remove(c);
                OnTicksChanged(null);
            }
        }

        // The ticks become exactly these components.
        private void ReplaceTicks(List<Component> items, bool colliders)
        {
            bool switched = ticked.Count > 0 && TickedAreColliders() != colliders;
            ticked.Clear();
            foreach (Component c in items)
                if (c != null)
                    ticked.Add(c);
            OnTicksChanged(switched ? SwitchMessage(colliders) : null);
        }

        // These components are added to the ticks (the other type is cleared first).
        private void AddTicks(List<Component> items, bool colliders)
        {
            bool switched = ticked.Count > 0 && TickedAreColliders() != colliders;
            if (switched)
                ticked.Clear();
            foreach (Component c in items)
                if (c != null)
                    ticked.Add(c);
            OnTicksChanged(switched ? SwitchMessage(colliders) : null);
        }

        // Drops ticks of components that are gone or no longer in the scan.
        private int PruneTicks()
        {
            if (ticked.Count == 0)
                return 0;

            var alive = new HashSet<Component>();
            if (scan != null)
            {
                foreach (PhysBoneInfo pb in scan.physBones)
                    alive.Add(pb.component);
                foreach (ColliderInfo c in scan.colliders)
                    alive.Add(c.component);
            }

            var gone = new List<Component>();
            foreach (Component c in ticked)
                if (c == null || !alive.Contains(c))
                    gone.Add(c);
            foreach (Component c in gone)
                ticked.Remove(c);
            return gone.Count;
        }

        // ------------------------------------------------------------ the Check menu

        // Every row of the active type that the search, filters and body map show now.
        private void SelectShown()
        {
            if (scan == null)
                return;
            bool colliders = ActiveTypeIsColliders();
            var items = new List<Component>();
            if (colliders)
                foreach (ColliderInfo c in shownColliders)
                    items.Add(c.component);
            else
                foreach (PhysBoneInfo pb in shownPhysBones)
                    items.Add(pb.component);
            if (items.Count == 0)
            {
                ShowTreeMessage("Nothing is shown to check.");
                return;
            }
            ReplaceTicks(items, colliders);
        }

        private void SelectNone()
        {
            ticked.Clear();
            OnTicksChanged(null);
        }

        // ------------------------------------------------------------ the Set menu

        // Allow Grabbing / Allow Posing / Reset When Disabled, On or Off, for the checked PhysBones (add-ons are skipped).
        private void ShowSetMenu(Rect button)
        {
            var menu = new UnityEditor.GenericMenu();
            List<PhysBoneInfo> targets = TickedPhysBones();
            if (targets.Count == 0)
            {
                menu.AddDisabledItem(new GUIContent(TickedAreColliders() ? "Check PhysBones, not colliders" : "Check PhysBones first"));
                menu.DropDown(button);
                return;
            }
            foreach (PhysBoneSetting setting in new[] { PhysBoneSetting.AllowGrabbing, PhysBoneSetting.AllowPosing, PhysBoneSetting.ResetWhenDisabled })
                foreach (bool on in new[] { true, false })
                {
                    PhysBoneSetting s = setting;
                    bool value = on;
                    int already = targets.Count(p => PhysBoneSettings.Has(p.component, s, value));
                    string label = PhysBoneSettings.Title(s) + "/" + (on ? "On" : "Off") +
                                   (already > 0 ? "   (" + already + " of " + targets.Count + " already)" : "");
                    if (already == targets.Count)
                        menu.AddDisabledItem(new GUIContent(label));
                    else
                        menu.AddItem(new GUIContent(label), false, () => SetPhysBoneSetting(targets, s, value));
                }
            menu.DropDown(button);
        }

        // The checked PhysBones that Set may change (add-on parts stay as they are).
        private List<PhysBoneInfo> TickedPhysBones()
        {
            var list = new List<PhysBoneInfo>();
            if (scan == null || TickedAreColliders())
                return list;
            foreach (PhysBoneInfo pb in scan.physBones)
                if (pb.component != null && ticked.Contains(pb.component) && SafetyChecks.AddonBlocker(pb.addonLabel, pb.isAddon) == null)
                    list.Add(pb);
            return list;
        }

        private void SetPhysBoneSetting(List<PhysBoneInfo> targets, PhysBoneSetting setting, bool on)
        {
            if (UnityEditor.EditorApplication.isPlayingOrWillChangePlaymode)
                return;
            int skipped = 0;
            foreach (Component c in ticked)
                if (c is VRCPhysBoneBase && !targets.Exists(p => p.component == c))
                    skipped++;
            int changed = PhysBoneSettings.Apply(targets.Select(p => (VRCPhysBoneBase)p.component), setting, on);
            string text = PhysBoneSettings.Title(setting) + " " + (on ? "on" : "off") + ": " + changed + (changed == 1 ? " PhysBone" : " PhysBones") +
                          (skipped > 0 ? " (" + skipped + " add-on skipped)" : "");
            ActionLog.Add("Set", text, ActionLevel.Ok);
            RunScan(false);
            ShowTreeMessage(text + ". Ctrl+Z undoes it.");
        }

        // Same settings as the ticked rows. The keys are built once per scan.
        private void SelectSameSettings()
        {
            if (scan == null)
                return;
            if (ticked.Count == 0)
            {
                ShowTreeMessage("Check a row first. Same settings checks every row with equal settings.");
                return;
            }

            bool colliders = TickedAreColliders();
            var keys = new HashSet<string>();
            var items = new List<Component>();
            if (colliders)
            {
                foreach (ColliderInfo c in scan.colliders)
                    if (ticked.Contains(c.component))
                        keys.Add(SettingsKeys.ForCollider(c));
                foreach (ColliderInfo c in scan.colliders)
                    if (keys.Contains(SettingsKeys.ForCollider(c)))
                        items.Add(c.component);
            }
            else
            {
                foreach (PhysBoneInfo pb in scan.physBones)
                    if (ticked.Contains(pb.component))
                        keys.Add(SettingsKeys.ForPhysBone(pb));
                foreach (PhysBoneInfo pb in scan.physBones)
                    if (keys.Contains(SettingsKeys.ForPhysBone(pb)))
                        items.Add(pb.component);
            }
            ReplaceTicks(items, colliders);
        }
    }
}
