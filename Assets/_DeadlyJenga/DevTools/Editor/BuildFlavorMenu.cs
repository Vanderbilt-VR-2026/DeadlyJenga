using DeadlyJenga.Core;
using UnityEditor;

namespace DeadlyJenga.DevTools.Editor
{
    // Lets you see the game the way a release APK shows it, without building.
    static class BuildFlavorMenu
    {
        const string MenuPath = "DeadlyJenga/Preview Release Build";

        [MenuItem(MenuPath, false, 1)]
        static void Toggle()
        {
            bool on = !EditorPrefs.GetBool(BuildFlavor.PreviewReleaseKey, false);
            EditorPrefs.SetBool(BuildFlavor.PreviewReleaseKey, on);
        }

        [MenuItem(MenuPath, true)]
        static bool ToggleCheck()
        {
            Menu.SetChecked(MenuPath, EditorPrefs.GetBool(BuildFlavor.PreviewReleaseKey, false));
            return true;
        }
    }
}
