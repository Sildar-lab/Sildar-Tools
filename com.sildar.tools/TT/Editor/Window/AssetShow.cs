using UnityEditor;

namespace Sildar.ToggleTweak.Editor
{
    // One way to show an asset in the Project window: ping it, and select it unless select is false.
    internal static class AssetShow
    {
        public static void Show(UnityEngine.Object asset, bool select = true)
        {
            if (asset == null)
                return;
            if (select)
                Selection.activeObject = asset;
            EditorGUIUtility.PingObject(asset);
        }
    }
}
