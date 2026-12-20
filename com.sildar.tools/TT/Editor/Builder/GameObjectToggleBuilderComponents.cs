using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Sildar.ToggleTweak.Editor
{
    // Component actions: turn one component on or off with its "enabled" property (m_Enabled),
    // or a Particle System with its emission (EmissionModule.enabled).
    internal static partial class GameObjectToggleBuilder
    {
        private static readonly Dictionary<string, Type> componentTypes = new Dictionary<string, Type>();

        // The type for a full type name, from any loaded assembly (null when not found).
        public static Type FindComponentType(string fullName)
        {
            if (string.IsNullOrEmpty(fullName))
                return null;
            if (componentTypes.TryGetValue(fullName, out Type cached) && cached != null)
                return cached;
            Type found = null;
            foreach (System.Reflection.Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                found = assembly.GetType(fullName);
                if (found != null)
                    break;
            }
            componentTypes[fullName] = found;
            return found;
        }

        // Components that can be turned on and off. Avatar system components are left out on purpose:
        // turning them off would break the avatar. VRCFury (VF.*) and Modular Avatar (nadena.dev.modular_avatar.*)
        // components are left out too: they only work at build time, so a toggle for them does nothing in game.
        public static bool CanToggleComponent(Component component)
        {
            if (component == null || component is Transform || component is Animator)
                return false;
            string ns = component.GetType().Namespace ?? "";
            string name = component.GetType().Name;
            if (name == "VRCAvatarDescriptor" || name == "PipelineManager" || ns.StartsWith("VRC.Core", StringComparison.Ordinal))
                return false;
            if (ns == "VF" || ns.StartsWith("VF.", StringComparison.Ordinal) || ns.StartsWith("nadena.dev.modular_avatar", StringComparison.Ordinal))
                return false;
            return component is Behaviour || component is Renderer || component is Collider || component is ParticleSystem;
        }

        public static List<Component> ToggleableComponents(GameObject target)
        {
            return target == null
                ? new List<Component>()
                : target.GetComponents<Component>().Where(CanToggleComponent).ToList();
        }

        // Short name for the UI: "VRCPhysBone", "Light", "ParticleSystem".
        public static string ComponentLabel(string fullName)
        {
            if (string.IsNullOrEmpty(fullName))
                return "(none)";
            int dot = fullName.LastIndexOf('.');
            return dot >= 0 ? fullName.Substring(dot + 1) : fullName;
        }
    }
}
