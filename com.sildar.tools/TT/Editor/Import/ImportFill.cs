using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Avatars.ScriptableObjects;

namespace Sildar.ToggleTweak.Editor
{
    // "Fill actions from FX": cards that have a parameter but no action rows (for example imported before Import with actions)
    // get their rows from the FX, the same way Import does (FxImportReader + ClipImport + MenuImporter.SetActionsFromDriver).
    internal static class ImportFill
    {
        public class Entry
        {
            public ToggleConfiguration toggle;
            public FxDriver driver;
            public bool inAvatarFx;
            public readonly List<ToggleAction> rows = new List<ToggleAction>();
            public readonly List<string> kept = new List<string>();
        }

        public class Plan
        {
            public readonly List<Entry> entries = new List<Entry>();
            public IEnumerable<Entry> Filled => entries.Where(e => e.driver != null && (e.rows.Count > 0 || e.kept.Count > 0));
        }

        // Read only: what would be filled.
        public static Plan Build(ToggleTweakProjectData project, GameObject avatar)
        {
            var plan = new Plan();
            if (project == null || avatar == null || project.toggles == null)
                return plan;

            List<AnimatorController> fxList = FxToRead(project, avatar, out AnimatorController own);
            foreach (ToggleConfiguration toggle in project.toggles)
            {
                if (toggle == null || string.IsNullOrEmpty(toggle.parameterName) || (toggle.actions != null && toggle.actions.Count > 0))
                    continue;
                ImportItemType type = toggle.kind == ToggleKind.Slider ? ImportItemType.Slider
                    : toggle.kind == ToggleKind.Choice ? ImportItemType.ChoiceCard
                    : toggle.kind == ToggleKind.Toggle ? ImportItemType.Toggle
                    : (ImportItemType)(-1);
                if ((int)type < 0)
                    continue;

                var entry = new Entry { toggle = toggle };
                plan.entries.Add(entry);
                foreach (AnimatorController fx in fxList)
                {
                    entry.driver = FxImportReader.Find(fx, toggle.parameterName, type, out _);
                    if (entry.driver == null)
                        continue;
                    entry.inAvatarFx = fx == own;
                    break;
                }
                if (entry.driver == null)
                    continue;
                if (type == ImportItemType.ChoiceCard)
                    entry.rows.AddRange(ClipImport.ChoiceRows(entry.driver.options, toggle.defaultChoice, avatar, entry.kept, entry.driver.writeDefaults));
                else
                    entry.rows.AddRange(ClipImport.Rows(entry.driver.on, entry.driver.off, avatar, entry.kept, type == ImportItemType.Slider));
            }
            return plan;
        }

        // Fills the cards of the plan (one Undo step for the data; the clip copies are new files).
        public static int Run(ToggleTweakProjectData project, Plan plan, GameObject avatar)
        {
            Undo.RecordObject(project, "Toggle Tweak: Fill actions from FX");
            int filled = 0;
            foreach (Entry e in plan.Filled)
            {
                MenuImporter.SetActionsFromDriver(project, e.toggle, e.driver, e.rows, e.inAvatarFx, e.toggle.toggleName, avatar);
                filled++;
            }
            EditorUtility.SetDirty(project);
            AssetDatabase.SaveAssets();
            return filled;
        }

        // The avatar's FX first, then the FX of other avatars in the scene whose menu holds a menu these cards were imported
        // from (after Duplicate the avatar's TT_ copy has no toggle layers; the original FX still has them).
        private static List<AnimatorController> FxToRead(ToggleTweakProjectData project, GameObject avatar, out AnimatorController own)
        {
            var list = new List<AnimatorController>();
            VRCAvatarDescriptor descriptor = AvatarDescriptorUtility.GetDescriptor(avatar);
            own = descriptor != null ? AvatarDescriptorUtility.GetFxController(descriptor, false) : null;
            if (own != null)
                list.Add(own);

            var sources = new HashSet<VRCExpressionsMenu>();
            foreach (ToggleGroup g in project.groups)
                if (g != null && g.importedFromMenu != null)
                    sources.Add(g.importedFromMenu);
            foreach (ToggleConfiguration t in project.toggles)
                if (t != null && t.importedFromMenu != null)
                    sources.Add(t.importedFromMenu);

            foreach (VRCAvatarDescriptor other in AvatarDescriptorUtility.SceneAvatars())
            {
                if (other == null || other.gameObject == avatar || !sources.Any(m => MenuImportScanner.MenuReaches(other.expressionsMenu, m, 0)))
                    continue;
                AnimatorController fx = AvatarDescriptorUtility.GetFxController(other, false);
                if (fx != null && !list.Contains(fx))
                    list.Add(fx);
            }

            // Then the avatar's prefab (the only copy of the avatar was duplicated in place).
            VRCAvatarDescriptor source = AvatarCopies.PrefabSourceDescriptor(avatar);
            if (source != null && sources.Any(m => MenuImportScanner.MenuReaches(source.expressionsMenu, m, 0)))
            {
                AnimatorController fx = AvatarDescriptorUtility.GetFxController(source, false);
                if (fx != null && !list.Contains(fx))
                    list.Add(fx);
            }
            return list;
        }
    }
}
