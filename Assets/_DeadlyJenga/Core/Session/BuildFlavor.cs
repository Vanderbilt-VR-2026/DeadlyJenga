using UnityEngine;

namespace DeadlyJenga.Core
{
    // One switch for "is this a developer build?".
    // Editor and Development Builds: true. Release APK: false.
    // In the editor, DeadlyJenga > Preview Release Build turns it off to see what players see.
    public static class BuildFlavor
    {
        public const string PreviewReleaseKey = "DeadlyJenga.PreviewReleaseBuild";

        public static bool Developer
        {
            get
            {
#if UNITY_EDITOR
                if (UnityEditor.EditorPrefs.GetBool(PreviewReleaseKey, false)) return false;
#endif
#if DJ_FORCE_DEVELOPER
                return true;
#else
                return Debug.isDebugBuild;
#endif
            }
        }

        public static bool Release => !Developer;

        // Release builds skip info logs. Warnings and errors still show.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ApplyLogFilter()
        {
            if (!Application.isEditor && Release) Debug.unityLogger.filterLogType = LogType.Warning;
        }
    }
}
