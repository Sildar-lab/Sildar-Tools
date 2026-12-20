using System;
using System.Collections.Generic;
using Sildar.ToggleTweak.Editor;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using VRC.Dynamics;

namespace Sildar.ComponentTweak.Editor
{
    // Colliders tab: the two views of Balance. By PhysBone (the collider helper, M4c): pick one PhysBone, see which of its colliders
    // the chain can reach, untick the ones to drop, and remove them from its list in one Undo step; the Scene view shows the
    // reach and the colliders. By collider: pick one collider and remove it from the lists of the chains that can't reach it.
    public partial class ComponentTweakWindow
    {

        // The PhysBone the helper shows, by bone path (window field, not data).
        [SerializeField] private string helperBonePath = "";
        // The same PhysBone by component: two PhysBones can share a bone path or a name. Lost on a reload, then the path is used.
        [NonSerialized] private VRCPhysBoneBase helperBone;
        // The Scene view drawing of the helper is on. Off every time the window opens (it can lag).
        [NonSerialized] private bool helperShowScene;

        [NonSerialized] private ChainAnalysis helperAnalysis;
        // The last analysis and what it was for: a checkbox click only redraws, it does not analyze the chain again.
        [NonSerialized] private ChainAnalysis helperCached;
        [NonSerialized] private ScanResult helperCachedScan;
        [NonSerialized] private VRCPhysBoneBase helperCachedFor;
        [NonSerialized] private readonly HashSet<VRCPhysBoneColliderBase> helperDrop = new HashSet<VRCPhysBoneColliderBase>();
        // The PhysBone the drop set was filled for: a new PhysBone (or a scan after Apply) starts from the suggestions again.
        [NonSerialized] private VRCPhysBoneBase helperDropFor;

        // The PhysBone a dropdown shows: the picked component, else the first with the saved bone path, else the first of the list.
        internal static PhysBoneInfo PickPhysBone(List<PhysBoneInfo> list, VRCPhysBoneBase picked, string bonePath)
        {
            PhysBoneInfo found = picked != null ? list.Find(p => p.component == picked) : null;
            return found ?? list.Find(p => p.bonePath == bonePath) ?? (list.Count > 0 ? list[0] : null);
        }

        // Adds a dropdown label. A label that is already in the list gets a number at its end ("(2)", "(3)"), so every entry
        // can be picked (the dropdown finds the picked entry by its text). Not spaces: the open menu leaves out an entry
        // that differs from another one only by spaces at its end (seen with real clicks, 2026-11-14).
        internal static void AddUniqueLabel(List<string> labels, string label)
        {
            string unique = label;
            for (int n = 2; labels.Contains(unique); n++)
                unique = label + "  (" + n + ")";
            labels.Add(unique);
        }

        // Dropdown entries of an add-on go into one submenu per add-on ("add-on/entry"); the avatar's own come first, at the top
        // level (dcain, 2026-11-16). A '/' in a name would open a submenu, so it shows as a division slash.
        internal static string AddonMenuLabel(string addon, string label)
        {
            label = label.Replace('/', '\u2215');
            return string.IsNullOrEmpty(addon) ? label : addon.Replace('/', '\u2215') + "/" + label;
        }

        // The field shows the picked entry without its add-on submenu.
        internal static void ShowEntryOnly(PopupField<string> picker)
        {
            picker.formatSelectedValueCallback = v =>
            {
                int i = v != null ? v.IndexOf('/') : -1;
                return i >= 0 ? v.Substring(i + 1) : v;
            };
        }

        // A Balance dropdown entry: "Hair_L  (3 colliders, 12 checks)", plus "  · 2 to drop" when Apply all suggestions would drop
        // some of its entries (an add-on's never: it is skipped there).
        internal static string PickerLabel(string name, string counts, int toDrop)
        {
            return name + "  (" + counts + ")" + (toDrop > 0 ? "  · " + toDrop + " to drop" : "");
        }

        // The avatar's own first, then the add-ons by name; inside each, the most checks first.
        internal static int ByAddonThenChecks(string addonA, int checksA, string addonB, int checksB)
        {
            bool ownA = string.IsNullOrEmpty(addonA), ownB = string.IsNullOrEmpty(addonB);
            if (ownA != ownB)
                return ownA ? -1 : 1;
            int byName = string.CompareOrdinal(addonA ?? "", addonB ?? "");
            return byName != 0 ? byName : checksB.CompareTo(checksA);
        }

        // Balance, By PhysBone: the picker, its colliders and the buttons (the group header is in FillCollidersBody).
        private void AddColliderHelper(VisualElement body)
        {
            helperAnalysis = null;
            if (scan == null)
            {
                SceneView.RepaintAll();
                return;
            }

            var withColliders = scan.physBones.FindAll(p => p.component != null && p.colliders > 0);
            withColliders.Sort((a, b) => ByAddonThenChecks(a.addonName, a.checks, b.addonName, b.checks));
            if (withColliders.Count == 0)
            {
                body.Add(ToggleTweakUi.MakeLabel("No PhysBone uses colliders.", ToggleTweakStyle.Grey, marginTop: 2));
                SceneView.RepaintAll();
                return;
            }

            PhysBoneInfo chosen = PickPhysBone(withColliders, helperBone, helperBonePath);
            helperBone = chosen.component;
            helperBonePath = chosen.bonePath;
            var labels = new List<string>();
            foreach (PhysBoneInfo p in withColliders)
                AddUniqueLabel(labels, AddonMenuLabel(p.addonName, PickerLabel(p.DisplayName, CleanFinder.Count(p.colliders, "collider", "colliders") + ", " +
                    CleanFinder.Count(p.checks, "check", "checks"), allSuggestions.FindAll(f => f.pb == p.component).Count)));
            var picker = new PopupField<string>("PhysBone", labels, withColliders.IndexOf(chosen));
            ShowEntryOnly(picker);
            picker.tooltip = "PhysBones that use colliders, most collision checks first. An add-on's PhysBones are in its own submenu.";
            picker.style.marginTop = 4;
            picker.RegisterValueChangedCallback(evt =>
            {
                int i = labels.IndexOf(evt.newValue);
                if (i >= 0)
                {
                    helperBone = withColliders[i].component;
                    helperBonePath = withColliders[i].bonePath;
                    FillCollidersBody();
                }
            });
            body.Add(picker);

            if (helperCached == null || helperCachedScan != scan || helperCachedFor != chosen.component)
            {
                helperCached = ColliderHelper.Analyze(scan, chosen);
                helperCachedScan = scan;
                helperCachedFor = chosen.component;
            }
            ChainAnalysis a = helperCached;
            helperAnalysis = a;
            if (helperDropFor != chosen.component)
            {
                helperDrop.Clear();
                foreach (ChainCollider row in a.colliders)
                    if (row.suggestDrop)
                        helperDrop.Add(row.info.component);
                helperDropFor = chosen.component;
            }
            helperDrop.RemoveWhere(c => c == null || !a.colliders.Exists(r => r.info.component == c));

            // After = the checks of the kept rows (each row already counts its filled slots, so a collider listed twice counts twice).
            // List entries without a row (EditorOnly, outside the avatar) always stay (audit COL-3).
            int keptChecks = a.otherChecks;
            foreach (ChainCollider row in a.colliders)
                if (!helperDrop.Contains(row.info.component))
                    keptChecks += row.checks;
            Label info = ToggleTweakUi.MakeLabel(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "Reach {0:0.00} m   ·   Checks {1} -> {2}", a.reach, chosen.checks, keptChecks), ToggleTweakStyle.Grey, marginTop: 2);
            info.tooltip = "Reach = how far the chain can swing (length x (1 + Max Stretch) + radius, +10 %).";
            body.Add(info);
            // The whole avatar: collision checks and PC rank after this PhysBone's drops.
            int avatarNow = StatsOf(scan)[3], avatarAfter = avatarNow - (chosen.checks - keptChecks);
            VRC.SDKBase.Validation.Performance.PerformanceRating rankNow = AvatarScanner.RankFor(3, avatarNow), rankAfter = AvatarScanner.RankFor(3, avatarAfter);
            string rankText = rankNow == VRC.SDKBase.Validation.Performance.PerformanceRating.None ? ""
                : rankNow == rankAfter ? " (" + AvatarScanner.RankName(rankNow) + ")"
                : " (" + AvatarScanner.RankName(rankNow) + " -> " + AvatarScanner.RankName(rankAfter) + ")";
            Label whole = ToggleTweakUi.MakeLabel("Avatar collision checks " + (avatarAfter == avatarNow ? avatarNow.ToString() : avatarNow + " -> " + avatarAfter) + rankText,
                                                  rankNow != rankAfter ? RankColor(rankAfter) : ToggleTweakStyle.Grey, marginTop: 1);
            whole.tooltip = "The whole avatar's checks and PC rank, without the unchecked colliders.";
            body.Add(whole);
            if (a.hidden != null)
                body.Add(ToggleTweakUi.MakeLabel("This chain is " + a.hidden + ", so its reach is unknown. Switch it on and look again.",
                                                 ToggleTweakStyle.WarningText, wrap: true, marginTop: 2));

            foreach (ChainCollider row in a.colliders)
                body.Add(MakeHelperRow(row, a.reach));

            string blocked = SafetyChecks.AddonBlocker(chosen.addonLabel, chosen.isAddon);
            var buttons = new VisualElement();
            buttons.style.flexDirection = FlexDirection.Row;
            buttons.style.flexWrap = Wrap.Wrap;
            buttons.style.marginTop = 4;
            AddUseSuggestionsKeepAll(buttons, "Drop only the colliders out of reach or inside another one.", () =>
            {
                helperDropFor = null;
                FillCollidersBody();
            }, "Keep every collider in this PhysBone's list.", () =>
            {
                helperDrop.Clear();
                FillCollidersBody();
            });
            // The shared Preview button (play / stop icon, green when on), like TT's Preview buttons.
            Button preview = ToggleTweakUi.MakePreviewButton();
            preview.style.marginLeft = 4;
            preview.tooltip = "Show in the Scene view: reach yellow, kept green, dropped red.";
            preview.clicked += () =>
            {
                helperShowScene = !helperShowScene;
                SceneView.RepaintAll();
                FillCollidersBody();
            };
            ToggleTweakUi.StylePreviewButton(preview, helperShowScene);
            buttons.Add(preview);
            Button remove = ToggleTweakUi.MakeRedTrashButton("Remove " + helperDrop.Count + " from the list",
                blocked ?? "Remove the unchecked colliders from this PhysBone's list. The colliders stay.",
                () => ApplyColliderHelper(chosen), 4f);
            remove.SetEnabled(helperDrop.Count > 0 && blocked == null && !EditorApplication.isPlayingOrWillChangePlaymode);
            buttons.Add(remove);
            // Left / right twin (Skirt_L <-> Skirt_R): open it with the mirrored choices, to check and remove there too.
            string twinName = ColliderHelper.MirrorName(chosen.DisplayName);
            PhysBoneInfo twin = twinName == null ? null : withColliders.Find(p => p != chosen && p.DisplayName == twinName);
            if (twin != null)
            {
                List<VRCPhysBoneColliderBase> mirrored = ColliderHelper.MirrorDrops(helperDrop, twin);
                Button mirror = ToggleTweakUi.MakeSmallButton("Mirror to " + twin.DisplayName,
                    "Open " + twin.DisplayName + " with the same choices (sides swapped): " +
                    CleanFinder.Count(mirrored.Count, "collider", "colliders") + " unchecked there.",
                    () =>
                    {
                        helperBone = twin.component;
                        helperBonePath = twin.bonePath;
                        helperDrop.Clear();
                        helperDrop.UnionWith(mirrored);
                        helperDropFor = twin.component;
                        FillCollidersBody();
                    }, 4f);
                mirror.SetEnabled(helperDrop.Count > 0);
                buttons.Add(mirror);
            }
            body.Add(buttons);
            if (blocked != null)
                body.Add(ToggleTweakUi.MakeLabel(blocked, ToggleTweakStyle.WarningText, wrap: true, marginTop: 2));
            // (Adding colliders to a chain is Body colliders' job, its chain cells; CT 7.)
            // (No color legend: the Preview button's tooltip says what the Scene view colors mean.)
            SceneView.RepaintAll();
        }

        private VisualElement MakeHelperRow(ChainCollider row, float reach)
        {
            VRCPhysBoneColliderBase c = row.info.component;
            bool dropped = helperDrop.Contains(c);
            Label name = ToggleTweakUi.MakeLabel(row.info.DisplayName + (row.suggestDrop ? "  *" : ""), dropped ? ToggleTweakStyle.Red : (Color?)null);
            name.style.width = 150;
            name.style.minWidth = 60;
            name.style.flexShrink = 1;
            name.style.overflow = Overflow.Hidden;
            name.style.textOverflow = TextOverflow.Ellipsis;
            name.tooltip = row.info.objectPath + (row.suggestDrop ? "\n* Suggested to drop." : "");
            name.RegisterCallback<ClickEvent>(evt => ShowObject(c));
            // Pick list (STYLE.md): box, dot, name.
            ToggleTweakUi.PickRow pick = MakeNamedPickRow(0, !dropped, ToggleTweakUi.MakeStatusDot(dropped ? ToggleTweakStyle.Red : ToggleTweakStyle.Green,
                dropped ? "Dropped from the list." : "Kept in the list."), name, "collider");
            VisualElement line = pick.Root;
            line.style.marginLeft = ToggleTweakUi.ActionIndent; // where this list starts; the level gives the indent
            Toggle keep = pick.Box;
            keep.tooltip = "Checked = keep. Unchecked = drop.";
            keep.RegisterValueChangedCallback(evt =>
            {
                if (evt.newValue) helperDrop.Remove(c);
                else helperDrop.Add(c);
                FillCollidersBody();
            });

            AddNoteAndChecks(line, row, reach, dropped);
            return line;
        }

        // The end of a Balance row (By PhysBone and By collider): the reach note (grey, wraps) and the collision checks
        // ("-N checks" when the collider is dropped).
        private static void AddNoteAndChecks(VisualElement line, ChainCollider row, float reach, bool dropped)
        {
            Label note = ToggleTweakUi.MakeLabel(row.Note(reach), ToggleTweakStyle.Grey);
            note.style.flexGrow = 1;
            note.style.flexShrink = 1;
            note.style.minWidth = 40;
            note.style.marginLeft = 6;
            note.style.whiteSpace = WhiteSpace.Normal;
            line.Add(note);

            Label checks = ToggleTweakUi.MakeLabel((dropped ? "-" : "") + CleanFinder.Count(row.checks, "check", "checks"), ToggleTweakStyle.LightGrey);
            checks.style.flexShrink = 0;
            checks.style.marginLeft = 6;
            checks.style.marginRight = 4;
            checks.tooltip = "Collision checks this collider costs in this PhysBone.";
            line.Add(checks);
        }

        // Tests only: answers the confirm dialogs of this file instead of EditorUtility.DisplayDialog. Null in normal use.
        internal static Func<string, bool> confirmHook;

        private static bool Confirm(string text, string ok)
        {
            return confirmHook != null ? confirmHook(text) : EditorUtility.DisplayDialog(DialogTitle, text, ok, "Cancel");
        }

        private void ApplyColliderHelper(PhysBoneInfo pb)
        {
            if (pb == null || pb.component == null || helperDrop.Count == 0 || EditorApplication.isPlayingOrWillChangePlaymode)
                return;
            EndBodyEditIfOpen();
            var names = new List<string>();
            foreach (VRCPhysBoneColliderBase c in helperDrop)
                if (c != null)
                    names.Add(c.name);
            if (!EditorUtility.DisplayDialog(DialogTitle,
                "Remove " + CleanFinder.Count(names.Count, "collider", "colliders") + " from " + pb.DisplayName + "'s list?\n" + string.Join(", ", names.ToArray()) +
                "\n\nThe colliders stay. Ctrl+Z undoes it." + PrefabNote(), "Remove", "Cancel"))
                return;
            int[] before = StatsOf(scan);
            string summary = "Balance: " + pb.DisplayName + ", " + CleanFinder.Count(names.Count, "collider", "colliders") +
                " removed from the list (" + string.Join(", ", names.ToArray()) + ")";
            int removed = ColliderHelper.Apply(pb.component, new List<VRCPhysBoneColliderBase>(helperDrop), projectData, summary);
            helperDropFor = null;
            RunScan(false);
            string change = StatsChange(before, scan != null ? StatsOf(scan) : before);
            if (removed > 0)
                NoteStatsInLastReport(change);
            ActionLog.Add("Balance", summary + "; " + change, ActionLevel.Ok);
            collidersMessage = null;
            FillCollidersBody();
        }

        // ------------------------------------------------------------ Balance, By collider (reverse view)

        [NonSerialized] private VRCPhysBoneColliderBase usersCollider;
        // The PhysBones the collider is dropped from (by component: two can share a bone path), and the collider the set was filled for.
        [NonSerialized] private readonly HashSet<VRCPhysBoneBase> usersDrop = new HashSet<VRCPhysBoneBase>();
        [NonSerialized] private VRCPhysBoneColliderBase usersDropFor;

        // Colliders tab: pick one collider, see every PhysBone that lists it (reach, gap, checks), and remove it from the lists
        // where the chain can't reach it. Same math as the collider helper.
        private void AddColliderUsers(VisualElement body)
        {
            if (scan == null)
                return;

            var used = scan.colliders.FindAll(c => c.component != null && c.users.Count > 0);
            used.Sort((a, b) => ByAddonThenChecks(a.addonName, a.checksAdded, b.addonName, b.checksAdded));
            if (used.Count == 0)
            {
                body.Add(ToggleTweakUi.MakeLabel("No PhysBone uses a collider.", ToggleTweakStyle.Grey, marginTop: 2));
                return;
            }
            ColliderInfo chosen = used.Find(c => c.component == usersCollider) ?? used[0];
            usersCollider = chosen.component;
            var labels = new List<string>();
            foreach (ColliderInfo c in used)
            {
                AddUniqueLabel(labels, AddonMenuLabel(c.addonName, PickerLabel(c.DisplayName, CleanFinder.Count(c.users.Count, "PhysBone", "PhysBones") + ", " +
                    CleanFinder.Count(c.checksAdded, "check", "checks"), allSuggestions.FindAll(f => f.collider == c.component).Count)));
            }
            var picker = new PopupField<string>("Collider", labels, used.IndexOf(chosen));
            ShowEntryOnly(picker);
            picker.tooltip = "Colliders that PhysBones use, most collision checks first. An add-on's colliders are in its own submenu.";
            picker.style.marginTop = 4;
            picker.RegisterValueChangedCallback(evt =>
            {
                int i = labels.IndexOf(evt.newValue);
                if (i >= 0)
                {
                    usersCollider = used[i].component;
                    FillCollidersBody();
                }
            });
            body.Add(picker);

            // One helper analysis per PhysBone that lists the collider.
            var rows = new List<KeyValuePair<PhysBoneInfo, ChainCollider>>();
            var reachOf = new Dictionary<PhysBoneInfo, float>();
            foreach (PhysBoneInfo pb in chosen.users)
            {
                ChainAnalysis a = ColliderHelper.Analyze(scan, pb);
                ChainCollider row = a.colliders.Find(r => r.info.component == chosen.component);
                if (row == null)
                    continue;
                rows.Add(new KeyValuePair<PhysBoneInfo, ChainCollider>(pb, row));
                reachOf[pb] = a.reach;
            }
            if (usersDropFor != chosen.component)
            {
                usersDrop.Clear();
                foreach (KeyValuePair<PhysBoneInfo, ChainCollider> r in rows)
                    if (r.Value.suggestDrop && SafetyChecks.AddonBlocker(r.Key.addonLabel, r.Key.isAddon) == null)
                        usersDrop.Add(r.Key.component);
                usersDropFor = chosen.component;
            }

            int saved = 0;
            foreach (KeyValuePair<PhysBoneInfo, ChainCollider> r in rows)
            {
                PhysBoneInfo pb = r.Key;
                ChainCollider row = r.Value;
                bool dropped = usersDrop.Contains(pb.component);
                if (dropped)
                    saved += row.checks;
                string blocked = SafetyChecks.AddonBlocker(pb.addonLabel, pb.isAddon);
                Label name = ToggleTweakUi.MakeLabel(pb.DisplayName + (row.suggestDrop ? "  *" : ""), dropped ? ToggleTweakStyle.Red : (Color?)null);
                name.style.width = 150;
                name.style.minWidth = 60;
                name.style.flexShrink = 1;
                name.style.overflow = Overflow.Hidden;
                name.style.textOverflow = TextOverflow.Ellipsis;
                name.tooltip = pb.bonePath + (row.suggestDrop ? "\n* Suggested to drop." : "");
                name.RegisterCallback<ClickEvent>(evt => ShowObject(pb.component));
                // Pick list (STYLE.md): box, dot, name.
                ToggleTweakUi.PickRow pick = MakeNamedPickRow(0, !dropped, ToggleTweakUi.MakeStatusDot(dropped ? ToggleTweakStyle.Red : ToggleTweakStyle.Green,
                    dropped ? "Dropped from this list." : "Kept in this list."), name, "bone");
                VisualElement line = pick.Root;
                line.style.marginLeft = ToggleTweakUi.ActionIndent; // where this list starts; the level gives the indent
                Toggle keep = pick.Box;
                keep.tooltip = blocked ?? "Checked = stays in this PhysBone's list.";
                keep.SetEnabled(blocked == null);
                keep.RegisterValueChangedCallback(evt =>
                {
                    if (evt.newValue) usersDrop.Remove(pb.component);
                    else usersDrop.Add(pb.component);
                    FillCollidersBody();
                });
                AddNoteAndChecks(line, row, reachOf[pb], dropped);
                body.Add(line);
            }

            var buttons = new VisualElement();
            buttons.style.flexDirection = FlexDirection.Row;
            buttons.style.flexWrap = Wrap.Wrap;
            buttons.style.marginTop = 4;
            AddUseSuggestionsKeepAll(buttons, "Drop it only from the chains that can't reach it.", () =>
            {
                usersDropFor = null;
                FillCollidersBody();
            }, "Keep this collider in every PhysBone's list.", () =>
            {
                usersDrop.Clear();
                FillCollidersBody();
            });
            Button remove = ToggleTweakUi.MakeRedTrashButton("Remove from " + CleanFinder.Count(usersDrop.Count, "list", "lists") +
                (saved > 0 ? " (-" + CleanFinder.Count(saved, "check", "checks") + ")" : ""),
                "Remove " + chosen.DisplayName + " from the unchecked PhysBones' lists. The collider stays.",
                () => ApplyColliderUsers(chosen, rows), 4f);
            remove.SetEnabled(usersDrop.Count > 0 && !EditorApplication.isPlayingOrWillChangePlaymode);
            buttons.Add(remove);
            body.Add(buttons);
        }

        internal void ApplyColliderUsers(ColliderInfo collider, List<KeyValuePair<PhysBoneInfo, ChainCollider>> rows)
        {
            if (collider == null || collider.component == null || usersDrop.Count == 0 || EditorApplication.isPlayingOrWillChangePlaymode)
                return;
            EndBodyEditIfOpen();
            var pbs = new List<VRCPhysBoneBase>();
            var names = new List<string>();
            foreach (KeyValuePair<PhysBoneInfo, ChainCollider> r in rows)
                if (r.Key.component != null && usersDrop.Contains(r.Key.component) && SafetyChecks.AddonBlocker(r.Key.addonLabel, r.Key.isAddon) == null)
                {
                    pbs.Add(r.Key.component);
                    names.Add(r.Key.DisplayName);
                }
            if (pbs.Count == 0 || !Confirm(
                "Remove " + collider.DisplayName + " from the lists of " + CleanFinder.Count(pbs.Count, "PhysBone", "PhysBones") + "?\n" +
                string.Join(", ", names.ToArray()) + "\n\nThe collider stays. Ctrl+Z undoes it." + PrefabNote(), "Remove"))
                return;
            int[] before = StatsOf(scan);
            string summary = "Balance: " + collider.DisplayName + " removed from " + CleanFinder.Count(pbs.Count, "list", "lists") +
                " (" + string.Join(", ", names.ToArray()) + ")";
            int removed = ColliderHelper.RemoveFromLists(collider.component, pbs, projectData, summary);
            usersDropFor = null;
            helperDropFor = null;
            RunScan(false);
            string change = StatsChange(before, scan != null ? StatsOf(scan) : before);
            if (removed > 0)
                NoteStatsInLastReport(change);
            ActionLog.Add("Balance", summary + "; " + change, ActionLevel.Ok);
            collidersMessage = null;
            FillCollidersBody();
        }

        // Scene view: the reach of the chosen chain and its colliders, while the Colliders tab shows the helper.
        private void OnHelperSceneGui(SceneView view)
        {
            // Drawing only (no handles to click): skip layout, mouse and key events.
            if (Event.current.type != EventType.Repaint || currentTab != "colliders")
                return;
            // Only the open view of the tab draws: Body colliders' shapes, or Balance's reach.
            if (!collidersBalanceView)
            {
                DrawBodyPreview();
                return;
            }
            if (!helperShowScene || helperAnalysis == null || balanceByCollider || cleanFolded.Contains(BalanceFoldKey))
                return;
            ColliderHelper.Draw(helperAnalysis, helperDrop);
        }
    }
}
