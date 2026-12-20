#if UNITY_EDITOR
using System;
using System.Reflection;
using UnityEngine;

namespace Sildar.TextureExtractor
{
    // Sets the shader keywords of a lilToon Multi material by calling lilToon's own lilMaterialUtils.SetupMultiMaterial (by
    // reflection, so TE needs no lilToon reference). Multi turns its features on with keywords: copied values alone do not.
    internal static class LilToonMultiSetup
    {
        // True when lilToon's method ran. False when lilToon or the method is missing (renamed in an update) or it threw.
        internal static bool Run(Material material)
        {
            if (material == null) return false;
            MethodInfo method = Find();
            if (method == null) return false;
            try
            {
                method.Invoke(null, new object[] { material });
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        // True when lilToon's SetupMultiMaterial is in the project.
        internal static bool IsAvailable() { return Find() != null; }

        private static MethodInfo Find()
        {
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type type = assembly.GetType("lilToon.lilMaterialUtils");
                if (type == null) continue;
                MethodInfo method = type.GetMethod("SetupMultiMaterial", BindingFlags.Public | BindingFlags.Static, null,
                    new[] { typeof(Material) }, null);
                if (method != null) return method;
            }
            return null;
        }
    }
}
#endif
