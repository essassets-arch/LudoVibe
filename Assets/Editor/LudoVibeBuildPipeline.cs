using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace LudoVibe.Editor
{
    /// <summary>
    /// Controlled Phase 10 / Phase 11 build helpers for Ludo Vibe Development players (Windows x64 &amp; Android APK)
    /// and Release script-compilation verification (confirming OnlineDiagnosticsOverlay strips cleanly in Release).
    /// </summary>
    public static class LudoVibeBuildPipeline
    {
        private static readonly string[] BuildScenes = { "Assets/Scenes/Main.unity" };

        public static string BuildWindowsDevelopment()
        {
            string outDir = Path.GetFullPath("Builds/Windows/LUDORA-Dev");
            Directory.CreateDirectory(outDir);
            string exePath = Path.Combine(outDir, "LUDORA.exe");

            var opts = new BuildPlayerOptions
            {
                scenes = BuildScenes,
                locationPathName = exePath,
                target = BuildTarget.StandaloneWindows64,
                targetGroup = BuildTargetGroup.Standalone,
                options = BuildOptions.Development
            };

            BuildReport report = BuildPipeline.BuildPlayer(opts);
            return FormatReport("Windows x64 Development", exePath, report);
        }

        public static string VerifyWindowsReleaseBuildClean()
        {
            string outDir = Path.GetFullPath("Builds/Windows/LUDORA-Release");
            Directory.CreateDirectory(outDir);
            string exePath = Path.Combine(outDir, "LUDORA.exe");

            var opts = new BuildPlayerOptions
            {
                scenes = BuildScenes,
                locationPathName = exePath,
                target = BuildTarget.StandaloneWindows64,
                targetGroup = BuildTargetGroup.Standalone,
                options = BuildOptions.None
            };

            BuildReport report = BuildPipeline.BuildPlayer(opts);
            return FormatReport("Windows x64 Release", exePath, report);
        }

        public static void BuildWindowsDevAndReleaseCli()
        {
            string dev = BuildWindowsDevelopment();
            string rel = VerifyWindowsReleaseBuildClean();
            Debug.Log($"[LudoVibe.Build.CLI] WINDOWS_SUCCESS: {dev} | {rel}");
        }

        public static string BuildAndroidDevelopmentApk()
        {
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Android, BuildTarget.Android))
                throw new InvalidOperationException("Android Build Support module is not installed for this Unity Editor.");

            string outDir = Path.GetFullPath("Builds/Android");
            Directory.CreateDirectory(outDir);
            string apkPath = Path.Combine(outDir, "LUDORA-Dev.apk");

            bool prevCustomKeystore = PlayerSettings.Android.useCustomKeystore;
            bool prevBuildAab = EditorUserBuildSettings.buildAppBundle;
            try
            {
                // Development APK uses Unity's standard debug keystore (matches LudoVibe Android (Debug) OAuth client)
                PlayerSettings.Android.useCustomKeystore = false;
                EditorUserBuildSettings.buildAppBundle = false;

                var opts = new BuildPlayerOptions
                {
                    scenes = BuildScenes,
                    locationPathName = apkPath,
                    target = BuildTarget.Android,
                    targetGroup = BuildTargetGroup.Android,
                    options = BuildOptions.Development
                };

                BuildReport report = BuildPipeline.BuildPlayer(opts);
                return FormatReport("Android Development APK", apkPath, report);
            }
            finally
            {
                PlayerSettings.Android.useCustomKeystore = prevCustomKeystore;
                EditorUserBuildSettings.buildAppBundle = prevBuildAab;
                AssetDatabase.SaveAssets();
            }
        }

        public static void BuildAndroidDevelopmentApkCli()
        {
            string summary = BuildAndroidDevelopmentApk();
            Debug.Log($"[LudoVibe.Build.CLI] SUCCESS: {summary}");
        }

        public static string BuildAndroidReleaseAab()
        {
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Android, BuildTarget.Android))
                throw new InvalidOperationException("Android Build Support module is not installed for this Unity Editor.");

            string storePass = Environment.GetEnvironmentVariable("LUDOVIBE_KEYSTORE_PASS");
            string keyPass = Environment.GetEnvironmentVariable("LUDOVIBE_KEY_PASS");
            if (string.IsNullOrEmpty(storePass) || string.IsNullOrEmpty(keyPass))
                throw new InvalidOperationException("LUDOVIBE_KEYSTORE_PASS and LUDOVIBE_KEY_PASS environment variables are required for signed Release AAB.");

            string outDir = Path.GetFullPath("Builds/Android");
            Directory.CreateDirectory(outDir);
            string ver = string.IsNullOrWhiteSpace(PlayerSettings.bundleVersion) ? "1.0.0" : PlayerSettings.bundleVersion.Trim();
            int vc = PlayerSettings.Android.bundleVersionCode;
            string aabPath = Path.Combine(outDir, $"LUDORA_v{ver}_vc{vc}.aab");

            bool prevCustomKeystore = PlayerSettings.Android.useCustomKeystore;
            bool prevBuildAab = EditorUserBuildSettings.buildAppBundle;
            try
            {
                PlayerSettings.Android.useCustomKeystore = true;
                PlayerSettings.Android.keystoreName = LudoVibeReleaseConfigTool.UploadKeystorePath;
                PlayerSettings.Android.keyaliasName = LudoVibeReleaseConfigTool.UploadKeyAlias;
                PlayerSettings.Android.keystorePass = storePass;
                PlayerSettings.Android.keyaliasPass = keyPass;
                EditorUserBuildSettings.buildAppBundle = true;

                var opts = new BuildPlayerOptions
                {
                    scenes = BuildScenes,
                    locationPathName = aabPath,
                    target = BuildTarget.Android,
                    targetGroup = BuildTargetGroup.Android,
                    options = BuildOptions.None
                };

                BuildReport report = BuildPipeline.BuildPlayer(opts);
                return FormatReport("Android Signed Release AAB", aabPath, report);
            }
            finally
            {
                // Never persist keystore passwords
                PlayerSettings.Android.keystorePass = string.Empty;
                PlayerSettings.Android.keyaliasPass = string.Empty;
                PlayerSettings.Android.useCustomKeystore = prevCustomKeystore;
                EditorUserBuildSettings.buildAppBundle = prevBuildAab;
                AssetDatabase.SaveAssets();
            }
        }

        public static void BuildAndroidReleaseAabCli()
        {
            string summary = BuildAndroidReleaseAab();
            Debug.Log($"[LudoVibe.Build.CLI] SUCCESS: {summary}");
        }

        private static string FormatReport(string label, string outputPath, BuildReport report)
        {
            var s = report.summary;
            string line =
                $"[{label}] Result={s.result}, Errors={s.totalErrors}, Warnings={s.totalWarnings}, " +
                $"SizeBytes={s.totalSize}, TimeSec={s.totalTime.TotalSeconds:F1}, Output={outputPath}";
            Debug.Log($"[LudoVibe.Build] {line}");
            if (s.result != BuildResult.Succeeded)
                throw new InvalidOperationException($"Build failed: {line}");
            return line;
        }
    }
}
