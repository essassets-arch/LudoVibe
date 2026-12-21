using System;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace LudoVibe.Editor
{
    /// <summary>
    /// Applies Ludo Vibe Phase 11 Android Store Identity, explicit Target API 36 (35+),
    /// R8 release minification, tapjacking protection, and external upload keystore binding
    /// (path + alias only; passwords are NEVER persisted in ProjectSettings or Git).
    /// </summary>
    public static class LudoVibeReleaseConfigTool
    {
        public const string FinalPackageId = "com.emperorsmartsolutions.ludora";
        public const string FinalCompanyName = "Emperor Smart Solutions";
        public const string FinalProductName = "LUDORA";
        public const int TargetAndroidApi = 36; // Explicit API 36 (Android 16), satisfies Google Play 35+ floor & Unity 6000.6 SDK
        public const string UploadKeystorePath = "C:/Users/SYSTEM3/.ess-keystores/ludovibe-upload.keystore";
        public const string UploadKeyAlias = "ludovibe_upload";

        [MenuItem("Ludo Vibe/Release/Apply Android Store Identity & Release Settings")]
        public static string ApplyAndroidStoreIdentityAndSettings()
        {
            PlayerSettings.companyName = FinalCompanyName;
            PlayerSettings.productName = FinalProductName;

            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, FinalPackageId);
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Standalone, FinalPackageId);

            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel26;
            PlayerSettings.Android.targetSdkVersion = (AndroidSdkVersions)TargetAndroidApi;

            // Security & Size Hardening
            PlayerSettings.Android.minifyRelease = true;
            PlayerSettings.Android.minifyDebug = false;
            PlayerSettings.Android.filterTouchesWhenObscured = true;

            // External Upload Keystore path & alias (NEVER persist passwords into ProjectSettings.asset!)
            PlayerSettings.Android.useCustomKeystore = true;
            PlayerSettings.Android.keystoreName = UploadKeystorePath;
            PlayerSettings.Android.keyaliasName = UploadKeyAlias;

            // Ensure SpriteAtlas V2 packing is active
            EditorSettings.spritePackerMode = SpritePackerMode.SpriteAtlasV2;

            ApplyAppIcon();

            AssetDatabase.SaveAssets();

            string summary =
                $"Package(Android)={PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android)}, " +
                $"Package(Standalone)={PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Standalone)}, " +
                $"Company={PlayerSettings.companyName}, " +
                $"MinSdk={(int)PlayerSettings.Android.minSdkVersion}, " +
                $"TargetSdk={(int)PlayerSettings.Android.targetSdkVersion}, " +
                $"MinifyRelease={PlayerSettings.Android.minifyRelease}, " +
                $"FilterObscured={PlayerSettings.Android.filterTouchesWhenObscured}, " +
                $"Arch={PlayerSettings.Android.targetArchitectures}, " +
                $"UseCustomKeystore={PlayerSettings.Android.useCustomKeystore}, " +
                $"SpritePacker={EditorSettings.spritePackerMode}";
            Debug.Log($"[LudoVibe.ReleaseConfig] Applied: {summary}");
            return summary;
        }

        public const string AppIconAssetPath = "Assets/Settings/LudoVibeAppIcon_512.png";

        public static void ApplyAppIcon()
        {
            AssetDatabase.ImportAsset(AppIconAssetPath, ImportAssetOptions.ForceSynchronousImport);
            var ti = AssetImporter.GetAtPath(AppIconAssetPath) as TextureImporter;
            if (ti != null)
            {
                bool dirty = false;
                if (ti.textureType != TextureImporterType.Default) { ti.textureType = TextureImporterType.Default; dirty = true; }
                if (ti.mipmapEnabled) { ti.mipmapEnabled = false; dirty = true; }
                if (ti.npotScale != TextureImporterNPOTScale.None) { ti.npotScale = TextureImporterNPOTScale.None; dirty = true; }
                if (dirty) ti.SaveAndReimport();
            }

            var iconTex = AssetDatabase.LoadAssetAtPath<Texture2D>(AppIconAssetPath);
            if (iconTex == null)
            {
                Debug.LogWarning($"[LudoVibe.ReleaseConfig] App icon not found at {AppIconAssetPath}");
                return;
            }

            // Set Default icon (shared across Standalone, Android legacy, and adaptive fallback)
            PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { iconTex }, IconKind.Any);

            // Also bind Android Legacy/Round icon slots cleanly
            int[] androidSizes = PlayerSettings.GetIconSizes(NamedBuildTarget.Android, IconKind.Application);
            if (androidSizes != null && androidSizes.Length > 0)
            {
                var icons = new Texture2D[androidSizes.Length];
                for (int i = 0; i < icons.Length; i++) icons[i] = iconTex;
                PlayerSettings.SetIcons(NamedBuildTarget.Android, icons, IconKind.Application);
            }

            AssetDatabase.SaveAssets();
            Debug.Log($"[LudoVibe.ReleaseConfig] Bound 512x512 App Icon from {AppIconAssetPath}");
        }

        public static void ApplyAppIconCli()
        {
            ApplyAppIcon();
        }

        public static void ApplyAllLudoraReleaseSettingsCli()
        {
            ApplyAndroidStoreIdentityAndSettings();
            LudoArtBaker.BakeHeroLogoOnly();
            LudoVibeSpriteAtlasPrebuild.GenerateAndVerifyAllAtlases();
            AssetDatabase.SaveAssets();
        }
    }
}
