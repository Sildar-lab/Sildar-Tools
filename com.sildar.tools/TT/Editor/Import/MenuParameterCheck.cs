using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using VRC.SDK3.Avatars.ScriptableObjects;

namespace Sildar.ToggleTweak.Editor
{
    // Undefined menu parameters (the VRChat upload warning "uses a parameter that is not defined"): Check finds the
    // menu controls whose parameter is missing from the Expression Parameters, ApplyFix adds it or clears the name.

    internal enum MenuParameterFix
    {
        None,
        AddBool,
        AddInt,
        AddFloat,
        Clear
    }

    // A menu control that uses a parameter name which is not defined in the Expression Parameters.
    // VRChat shows this as the upload warning "VRCExpressionsMenu uses a parameter that is not defined".
    internal class MenuParameterIssue
    {
        public VRCExpressionsMenu menu;
        public VRCExpressionsMenu.Control control;
        public string parameter;
        // -1 = control.parameter, otherwise the index in control.subParameters.
        public int subIndex = -1;
        public MenuParameterFix fix;
        public string text;

        public string FixLabel
        {
            get
            {
                switch (fix)
                {
                    case MenuParameterFix.AddBool: return "Add Bool parameter";
                    case MenuParameterFix.AddInt: return "Add Int parameter";
                    case MenuParameterFix.AddFloat: return "Add Float parameter";
                    case MenuParameterFix.Clear: return "Clear name";
                    default: return null;
                }
            }
        }
    }

    internal static class MenuParameterCheck
    {
        // Parameters that VRChat sets itself (creators.vrchat.com/avatars/animator-parameters). They need no Expression
        // Parameter. The one list: ControllerMerge uses it too.
        private static readonly HashSet<string> SetByVrchat = new HashSet<string>
        {
            "IsLocal", "Viseme", "Voice", "GestureLeft", "GestureRight", "GestureLeftWeight", "GestureRightWeight",
            "AngularY", "VelocityX", "VelocityY", "VelocityZ", "VelocityMagnitude", "Upright", "Grounded", "Seated",
            "AFK", "TrackingType", "VRMode", "MuteSelf", "InStation", "Earmuffs", "IsOnFriendsList", "AvatarVersion",
            "ScaleModified", "ScaleFactor", "ScaleFactorInverse", "EyeHeightAsMeters", "EyeHeightAsPercent",
            "IsAnimatorEnabled", "PreviewMode", "UserEyeTracking", "UserFaceTracking"
        };

        // Names of VRChat's default controllers and menu, built-in too. VRChat does not set them.
        private static readonly HashSet<string> VrchatDefaults = new HashSet<string>
        {
            "VisemeLevel", "VRCEmote", "VRCFaceBlendH", "VRCFaceBlendV"
        };

        // The two face names of the default FX. Nothing sets them and most avatars with an own FX do not read them, so the
        // Parameters tab and Clean treat them like any other parameter (ParameterOwners, ParameterHints.UnusedNames).
        internal static bool IsUnusedDefault(string name)
        {
            return name == "VRCFaceBlendH" || name == "VRCFaceBlendV";
        }

        public static bool IsSetByVrchat(string name)
        {
            return !string.IsNullOrEmpty(name) && SetByVrchat.Contains(name);
        }

        public static bool IsBuiltIn(string name)
        {
            return IsSetByVrchat(name) || (!string.IsNullOrEmpty(name) && VrchatDefaults.Contains(name));
        }

        public static List<MenuParameterIssue> Check(VRCExpressionsMenu root, VRCExpressionParameters parameters)
        {
            var issues = new List<MenuParameterIssue>();
            if (root == null || parameters == null)
                return issues;

            var defined = new HashSet<string>();
            if (parameters.parameters != null)
                foreach (VRCExpressionParameters.Parameter p in parameters.parameters)
                    if (p != null && !string.IsNullOrEmpty(p.name))
                        defined.Add(p.name);

            var menus = new List<VRCExpressionsMenu>();
            Collect(root, menus, new HashSet<VRCExpressionsMenu>());

            // Highest value used with each parameter name, to guess the type.
            var maxValue = new Dictionary<string, float>();
            foreach (VRCExpressionsMenu menu in menus)
                foreach (VRCExpressionsMenu.Control control in Controls(menu))
                {
                    string name = control.parameter != null ? control.parameter.name : null;
                    if (string.IsNullOrEmpty(name))
                        continue;
                    maxValue.TryGetValue(name, out float current);
                    maxValue[name] = Mathf.Max(current, control.value);
                }

            foreach (VRCExpressionsMenu menu in menus)
            {
                foreach (VRCExpressionsMenu.Control control in Controls(menu))
                {
                    bool puppet = control.type == VRCExpressionsMenu.Control.ControlType.RadialPuppet ||
                                  control.type == VRCExpressionsMenu.Control.ControlType.TwoAxisPuppet ||
                                  control.type == VRCExpressionsMenu.Control.ControlType.FourAxisPuppet;
                    bool valueControl = control.type == VRCExpressionsMenu.Control.ControlType.Toggle ||
                                        control.type == VRCExpressionsMenu.Control.ControlType.Button;

                    string main = control.parameter != null ? control.parameter.name : null;
                    if (IsMissing(main, defined))
                    {
                        MenuParameterFix fix = MenuParameterFix.None;
                        if (valueControl)
                            fix = GuessFix(maxValue.TryGetValue(main, out float max) ? max : control.value);

                        issues.Add(new MenuParameterIssue
                        {
                            menu = menu, control = control, parameter = main, subIndex = -1, fix = fix,
                            text = Describe(menu, control, main) + (fix == MenuParameterFix.None
                                ? " Set the right parameter by hand."
                                : "")
                        });
                    }

                    if (control.subParameters == null)
                        continue;

                    for (int i = 0; i < control.subParameters.Length; i++)
                    {
                        string sub = control.subParameters[i] != null ? control.subParameters[i].name : null;
                        if (!IsMissing(sub, defined))
                            continue;

                        issues.Add(new MenuParameterIssue
                        {
                            menu = menu, control = control, parameter = sub, subIndex = i,
                            // A puppet needs its Float parameters. Other controls do not use sub-parameters at all:
                            // the name is left over from an earlier control type, so it can be cleared.
                            fix = puppet ? MenuParameterFix.AddFloat : MenuParameterFix.Clear,
                            text = Describe(menu, control, sub) + (puppet ? "" : " This control type does not use a parameter. The name is left over from an old type.")
                        });
                    }
                }
            }

            return issues;
        }

        // Why the fix may not run, or null (audit TAB-2): the creator's original files are never changed (as on the
        // Parameters tab: make TT copies first), and an added parameter must fit the sync budget.
        public static string FixRefusal(VRCExpressionParameters parameters, MenuParameterIssue issue)
        {
            if (issue == null || issue.fix == MenuParameterFix.None)
                return "Nothing to fix.";
            if (issue.fix == MenuParameterFix.Clear)
                return issue.menu == null ? "The menu is gone."
                    : AvatarCopies.IsTtCopy(issue.menu) ? null
                    : "The menu '" + issue.menu.name + "' is the creator's original. Make TT copies first (Settings tab).";

            string refusal = ParameterEdit.AssetRefusal(parameters);
            if (refusal != null)
                return refusal;
            if (parameters.parameters != null && parameters.parameters.Any(p => p != null && p.name == issue.parameter))
                return null; // already there: nothing is added
            int cost = issue.fix == MenuParameterFix.AddBool ? 1 : 8;
            int total = parameters.CalcTotalCost() + cost;
            int max = VRCExpressionParameters.MAX_PARAMETER_COST;
            return total > max ? "That would use " + total + " of " + max + " sync bits. Free some first (Parameters tab)." : null;
        }

        public static bool ApplyFix(VRCExpressionParameters parameters, MenuParameterIssue issue)
        {
            if (FixRefusal(parameters, issue) != null)
                return false;

            if (issue.fix == MenuParameterFix.Clear)
            {
                Undo.RecordObject(issue.menu, "Clear menu parameter");
                if (issue.subIndex < 0)
                {
                    if (issue.control.parameter != null)
                        issue.control.parameter.name = "";
                }
                else if (issue.control.subParameters != null && issue.subIndex < issue.control.subParameters.Length &&
                         issue.control.subParameters[issue.subIndex] != null)
                {
                    issue.control.subParameters[issue.subIndex].name = "";
                }

                EditorUtility.SetDirty(issue.menu);
                AssetDatabase.SaveAssets();
                return true;
            }

            if (parameters == null)
                return false;

            // Another fix may have added it already.
            if (parameters.parameters != null &&
                parameters.parameters.Any(p => p != null && p.name == issue.parameter))
                return true;

            VRCExpressionParameters.ValueType type =
                issue.fix == MenuParameterFix.AddBool ? VRCExpressionParameters.ValueType.Bool :
                issue.fix == MenuParameterFix.AddInt ? VRCExpressionParameters.ValueType.Int :
                VRCExpressionParameters.ValueType.Float;

            Undo.RecordObject(parameters, "Toggle Tweak: Add expression parameter");
            var list = parameters.parameters != null
                ? parameters.parameters.ToList()
                : new List<VRCExpressionParameters.Parameter>();
            list.Add(new VRCExpressionParameters.Parameter
            {
                name = issue.parameter,
                valueType = type,
                defaultValue = 0f,
                saved = true,
                networkSynced = true
            });
            parameters.parameters = list.ToArray();
            EditorUtility.SetDirty(parameters);
            AssetDatabase.SaveAssets();
            return true;
        }

        private static MenuParameterFix GuessFix(float maxValue)
        {
            if (maxValue <= 1f)
                return MenuParameterFix.AddBool;
            if (Mathf.Approximately(maxValue, Mathf.Round(maxValue)) && maxValue <= 255f)
                return MenuParameterFix.AddInt;
            return MenuParameterFix.AddFloat;
        }

        private static bool IsMissing(string name, HashSet<string> defined)
        {
            return !string.IsNullOrEmpty(name) && !defined.Contains(name) && !IsBuiltIn(name);
        }

        private static string Describe(VRCExpressionsMenu menu, VRCExpressionsMenu.Control control, string parameter)
        {
            return "Menu control '" + control.name + "' (in '" + menu.name + "') uses the parameter '" + parameter +
                   "', which is not defined in the Expression Parameters.";
        }

        private static IEnumerable<VRCExpressionsMenu.Control> Controls(VRCExpressionsMenu menu)
        {
            if (menu.controls == null)
                yield break;
            foreach (VRCExpressionsMenu.Control control in menu.controls)
                if (control != null)
                    yield return control;
        }

        private static void Collect(VRCExpressionsMenu menu, List<VRCExpressionsMenu> list, HashSet<VRCExpressionsMenu> seen)
        {
            if (menu == null || !seen.Add(menu))
                return;

            list.Add(menu);
            foreach (VRCExpressionsMenu.Control control in Controls(menu))
                if (control.type == VRCExpressionsMenu.Control.ControlType.SubMenu)
                    Collect(control.subMenu, list, seen);
        }
    }
}
