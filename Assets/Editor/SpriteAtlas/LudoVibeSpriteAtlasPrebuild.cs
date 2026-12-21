// [UNITY-SKILL:SPRITEATLAS]
// [TYPE:PREBUILD]
// Built-in SpriteAtlas V2 prebuild pipeline for Ludo Vibe (includeInBuild = true).
// Automatically updates Gameplay and UI V2 atlases before every Unity build with Android ASTC overrides.

using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.U2D;
using UnityEngine;
using UnityEngine.U2D;
using Object = UnityEngine.Object;

namespace LudoVibe.Editor
{
    public sealed class LudoVibeSpriteAtlasPrebuild : IPreprocessBuildWithReport
    {
        public const string ArtFolder = "Assets/Resources/Art/LudoVibe";
        public const string AtlasFolder = "Assets/Atlases";
        public const string GameplayAtlasPath = "Assets/Atlases/LudoVibe_Gameplay.spriteatlasv2";
        public const string UiAtlasPath = "Assets/Atlases/LudoVibe_UI.spriteatlasv2";

        public int callbackOrder => 0;

        public void OnPreprocessBuild(BuildReport report)
        {
            Debug.Log($"[LudoVibe.SpriteAtlas] Running V2 SpriteAtlas prebuild for target={report.summary.platform}...");
            GenerateAndVerifyAllAtlases();
        }

        public static string GenerateAndVerifyAllAtlases()
        {
            // Ensure Sprite Packer V2 is enabled and read back to confirm
            EditorSettings.spritePackerMode = SpritePackerMode.SpriteAtlasV2;
            var activeMode = EditorSettings.spritePackerMode;
            if (activeMode != SpritePackerMode.SpriteAtlasV2)
                throw new InvalidOperationException($"Expected SpritePackerMode.SpriteAtlasV2, got {activeMode}");

            Directory.CreateDirectory(AtlasFolder);

            string[] guids = AssetDatabase.FindAssets("t:Sprite", new[] { ArtFolder });
            var gameplaySprites = new List<Object>(160);
            var uiSprites = new List<Object>(128);

            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                if (!IsValidProjectSprite(path)) continue;

                // Skip repeating Default textures (e.g. tile_pattern) — only pack Sprite assets
                var ti = AssetImporter.GetAtPath(path) as TextureImporter;
                if (ti == null || ti.textureType != TextureImporterType.Sprite) continue;

                var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                if (sprite == null) continue;

                if (IsGameplaySprite(sprite.name))
                    gameplaySprites.Add(sprite);
                else
                    uiSprites.Add(sprite);
            }

            CreateOrUpdateV2Atlas(GameplayAtlasPath, gameplaySprites.ToArray(), TextureImporterFormat.ASTC_4x4, includeInBuild: true);
            CreateOrUpdateV2Atlas(UiAtlasPath, uiSprites.ToArray(), TextureImporterFormat.ASTC_6x6, includeInBuild: true);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            // Pack and verify both atlases
            var gpAtlas = AssetDatabase.LoadAssetAtPath<SpriteAtlas>(GameplayAtlasPath);
            var uiAtlas = AssetDatabase.LoadAssetAtPath<SpriteAtlas>(UiAtlasPath);
            var packList = new List<SpriteAtlas>();
            if (gpAtlas != null) packList.Add(gpAtlas);
            if (uiAtlas != null) packList.Add(uiAtlas);

            if (packList.Count > 0)
            {
                try
                {
                    SpriteAtlasUtility.PackAtlases(packList.ToArray(), EditorUserBuildSettings.activeBuildTarget);
                }
                finally
                {
                    SpriteAtlasUtility.CleanupAtlasPacking();
                }
            }

            Sprite sampleGp = gameplaySprites.Count > 0 ? gameplaySprites[0] as Sprite : null;
            Sprite sampleUi = uiSprites.Count > 0 ? uiSprites[0] as Sprite : null;

            int gpCount = gpAtlas != null ? gpAtlas.spriteCount : 0;
            int uiCount = uiAtlas != null ? uiAtlas.spriteCount : 0;
            bool gpBind = gpAtlas != null && sampleGp != null && gpAtlas.CanBindTo(sampleGp);
            bool uiBind = uiAtlas != null && sampleUi != null && uiAtlas.CanBindTo(sampleUi);

            string summary =
                $"PackerMode={EditorSettings.spritePackerMode}, " +
                $"GameplayAtlas(sprites={gpCount}, input={gameplaySprites.Count}, canBind={gpBind}), " +
                $"UiAtlas(sprites={uiCount}, input={uiSprites.Count}, canBind={uiBind})";
            Debug.Log($"[LudoVibe.SpriteAtlas] Verified: {summary}");
            return summary;
        }

        private static bool IsValidProjectSprite(string assetPath)
        {
            return !string.IsNullOrEmpty(assetPath) &&
                   assetPath.StartsWith("Assets/", StringComparison.Ordinal) &&
                   !assetPath.Contains("/Packages/");
        }

        private static bool IsGameplaySprite(string spriteName)
        {
            if (string.IsNullOrEmpty(spriteName)) return false;
            return spriteName.StartsWith("tok_", StringComparison.Ordinal) ||
                   spriteName.StartsWith("dice_", StringComparison.Ordinal) ||
                   spriteName.StartsWith("av_", StringComparison.Ordinal) ||
                   spriteName.StartsWith("emoji_", StringComparison.Ordinal) ||
                   spriteName.StartsWith("icon_star", StringComparison.Ordinal) ||
                   spriteName.StartsWith("icon_crown", StringComparison.Ordinal) ||
                   spriteName.StartsWith("turn_ring", StringComparison.Ordinal) ||
                   spriteName.StartsWith("center_finish", StringComparison.Ordinal) ||
                   spriteName.StartsWith("snake_board", StringComparison.Ordinal);
        }

        private static void CreateOrUpdateV2Atlas(string atlasPath, Object[] sprites, TextureImporterFormat androidFormat, bool includeInBuild)
        {
            if (sprites == null || sprites.Length == 0)
            {
                Debug.LogWarning($"[LudoVibe.SpriteAtlas] No sprites collected for {atlasPath}");
                return;
            }

            SpriteAtlasAsset atlasAsset;
            if (File.Exists(atlasPath))
            {
                atlasAsset = SpriteAtlasAsset.Load(atlasPath);
                var runtimeView = AssetDatabase.LoadAssetAtPath<SpriteAtlas>(atlasPath);
                if (runtimeView != null)
                {
                    Object[] existing = runtimeView.GetPackables();
                    if (existing != null && existing.Length > 0)
                        atlasAsset.Remove(existing);
                }
            }
            else
            {
                atlasAsset = new SpriteAtlasAsset();
            }

            atlasAsset.Add(sprites);
            SpriteAtlasAsset.Save(atlasAsset, atlasPath);
            AssetDatabase.ImportAsset(atlasPath, ImportAssetOptions.ForceSynchronousImport);

            var importer = AssetImporter.GetAtPath(atlasPath) as SpriteAtlasImporter;
            if (importer == null)
                throw new InvalidOperationException($"Failed to load SpriteAtlasImporter for {atlasPath}");

            var texSettings = importer.textureSettings;
            texSettings.filterMode = FilterMode.Bilinear;
            texSettings.generateMipMaps = false;
            texSettings.sRGB = true;
            texSettings.readable = false;
            importer.textureSettings = texSettings;

            // UI and 9-sliced sprites must disable rotation & tight packing to prevent slicing/orientation artifacts
            var packSettings = importer.packingSettings;
            packSettings.padding = 4;
            packSettings.enableRotation = false;
            packSettings.enableTightPacking = false;
            packSettings.enableAlphaDilation = true;
            importer.packingSettings = packSettings;

            importer.SetPlatformSettings(new TextureImporterPlatformSettings
            {
                name = "Android",
                overridden = true,
                maxTextureSize = 2048,
                format = androidFormat,
                compressionQuality = 50,
                textureCompression = TextureImporterCompression.Compressed
            });

            importer.includeInBuild = includeInBuild;
            importer.SaveAndReimport();
        }
    }
}
