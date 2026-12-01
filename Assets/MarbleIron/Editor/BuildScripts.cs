using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace MarbleIron.Editor
{
    /// <summary>
    /// Player builds from the menu or batch mode, e.g.
    /// Unity.exe -batchmode -quit -projectPath . -executeMethod MarbleIron.Editor.BuildScripts.BuildAndroid -logFile build.log
    /// Batch mode exits with code 1 when the build fails. Output goes to Builds/ (git-ignored).
    /// </summary>
    public static class BuildScripts
    {
        [MenuItem("Marble & Iron/Build/Android APK (development)")]
        public static void BuildAndroid()
        {
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Android, BuildTarget.Android))
            {
                Fail("Android Build Support is not installed for this editor. Add it in Unity Hub → Installs → Add modules.");
                return;
            }
            EditorUserBuildSettings.buildAppBundle = false;
            Build(BuildTarget.Android, "Builds/Android/MarbleIron.apk");
        }

        [MenuItem("Marble & Iron/Build/Windows (development)")]
        public static void BuildWindows() => Build(BuildTarget.StandaloneWindows64, "Builds/Windows/MarbleIron.exe");

        private static void Build(BuildTarget target, string output)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            if (scenes.Length == 0) { Fail("No scenes in Build Settings. Run Marble & Iron → Setup first."); return; }
            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = output,
                target = target,
                options = BuildOptions.Development,
            });
            var s = report.summary;
            Debug.Log($"Marble & Iron build {target}: {s.result}, {s.totalSize / (1024 * 1024)} MB, {s.totalTime.TotalSeconds:F0} s, {s.totalErrors} errors → {output}");
            if (s.result != BuildResult.Succeeded) Fail("Build failed: " + s.result);
        }

        private static void Fail(string message)
        {
            Debug.LogError(message);
            if (Application.isBatchMode) EditorApplication.Exit(1);
        }
    }
}
