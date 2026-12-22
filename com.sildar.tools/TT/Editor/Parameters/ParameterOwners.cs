using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Sildar.ToggleTweak.Editor
{
    // Who owns an expression parameter (Parameters tab): a Toggle Tweak card, a preset, the shared DBT, VRChat itself,
    // VRCFury / Modular Avatar at build time, or nobody known (Other). Read only; the project may be null.
    internal enum ParameterOwner
    {
        TtCard,
        TtPreset,
        Dbt,
        BuiltIn,
        BuildTime,
        Other
    }

    internal static class ParameterOwners
    {
        public static string Label(ParameterOwner owner)
        {
            switch (owner)
            {
                case ParameterOwner.TtCard: return "TT card";
                case ParameterOwner.TtPreset: return "TT preset";
                case ParameterOwner.Dbt: return "DBT";
                case ParameterOwner.BuiltIn: return "VRChat built-in";
                case ParameterOwner.BuildTime: return "VRCFury / MA";
                default: return "Other";
            }
        }

        // Parameter names that VRCFury / Modular Avatar add or declare when the avatar is built. Empty for a null avatar.
        public static HashSet<string> BuildTimeNames(GameObject avatar)
        {
            var names = new HashSet<string>();
            if (avatar == null)
                return names;
            foreach (ExternalToggle t in ExternalToggles.Find(avatar))
                if (t != null && !string.IsNullOrEmpty(t.parameter))
                    names.Add(t.parameter);
            foreach (KeyValuePair<string, Component> pair in ExternalToggles.MaParameterNames(avatar))
                names.Add(pair.Key);
            foreach (string n in MaBuildParts.ParameterNames(avatar))
                names.Add(n);
            names.UnionWith(ExternalToggles.FullControllerParameterNames(avatar));
            return names;
        }

        // The first card that uses this parameter name (null when none or no project).
        public static ToggleConfiguration CardOf(ToggleTweakProjectData project, string name)
        {
            if (project == null || project.toggles == null || string.IsNullOrEmpty(name))
                return null;
            return project.toggles.FirstOrDefault(t => t != null &&
                (t.parameterName == name || GameObjectToggleBuilder.OwnedParameterNames(t).Contains(name)));
        }

        public static PresetConfiguration PresetOf(ToggleTweakProjectData project, string name)
        {
            if (project == null || project.presets == null || string.IsNullOrEmpty(name))
                return null;
            return project.presets.FirstOrDefault(p => p != null && p.parameterName == name);
        }

        // Order: VRChat built-in, card (DBT card or own layer), preset, build-time name, Other. The two face names of the
        // default FX are not owned by VRChat (IsUnusedDefault): they get their real owner, so an unused one can be removed.
        public static ParameterOwner OwnerOf(ToggleTweakProjectData project, string name, ISet<string> buildTimeNames,
                                             UnityEditor.Animations.AnimatorController fx = null)
        {
            if (MenuParameterCheck.IsBuiltIn(name) && !MenuParameterCheck.IsUnusedDefault(name))
                return ParameterOwner.BuiltIn;
            ToggleConfiguration card = CardOf(project, name);
            if (card != null)
                return GameObjectToggleBuilder.IsReallyInDbt(card, fx) ? ParameterOwner.Dbt : ParameterOwner.TtCard;
            if (PresetOf(project, name) != null)
                return ParameterOwner.TtPreset;
            if (buildTimeNames != null && buildTimeNames.Contains(name))
                return ParameterOwner.BuildTime;
            return ParameterOwner.Other;
        }
    }
}
