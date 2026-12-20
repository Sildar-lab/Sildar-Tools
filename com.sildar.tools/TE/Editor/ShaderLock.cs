#if UNITY_EDITOR
using System;
using System.Reflection;
using UnityEngine;

namespace Sildar.TextureExtractor
{
    // Is a material locked (optimized)? Poiyomi-only reflection. Not a copy of Toggle Tweak's ProfileShaderAdapter.IsLocked (that one is
    // driven by the shader profiles in JSON), and TE's assembly needs Core only, not Toggle Tweak.
    // Asks Poiyomi's own editor code (Thry.ThryEditor.ShaderOptimizer.IsMaterialLocked) when it is in the project,
    // and also treats the "Hidden/Locked" shader name as locked.
    internal static class ShaderLock
    {
        private static MethodInfo _method;
        private static bool _looked;

        internal static bool IsLocked(Material material)
        {
            if (material == null || material.shader == null) return false;
            if (TextureScanner.IsLocked(material)) return true;

            if (!_looked)
            {
                _looked = true;
                foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
                {
                    Type type = assembly.GetType("Thry.ThryEditor.ShaderOptimizer");
                    if (type == null) continue;
                    _method = type.GetMethod("IsMaterialLocked", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(Material) }, null);
                    break;
                }
            }

            if (_method == null) return false;
            try
            {
                return (bool)_method.Invoke(null, new object[] { material });
            }
            catch (Exception)
            {
                return false;
            }
        }
    }
}
#endif
