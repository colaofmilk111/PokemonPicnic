using System;
using UnityEditor;
using UnityEngine;

namespace PokemonPicnic.Editor
{
    /// <summary>Applies deterministic UI import settings to fetched berry sprites.</summary>
    public sealed class BerrySpriteImporter : AssetPostprocessor
    {
        public const string AssetRoot = "Assets/Resources/Berries/";

        private void OnPreprocessTexture()
        {
            if (!IsBerrySprite(assetPath)) return;

            var importer = (TextureImporter)assetImporter;
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spritePixelsPerUnit = 32f;
            importer.mipmapEnabled = false;
            importer.sRGBTexture = true;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.alphaIsTransparency = true;
            importer.wrapMode = TextureWrapMode.Clamp;

            // These Wiki item icons are rendered art, so bilinear filtering is clearer when scaled down.
            importer.filterMode = FilterMode.Bilinear;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.crunchedCompression = false;
            importer.npotScale = TextureImporterNPOTScale.None;

            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.spriteMeshType = SpriteMeshType.FullRect;
            importer.SetTextureSettings(settings);
        }

        [MenuItem("PokemonPicnic/Art/Reimport Berry Sprites")]
        public static void ReimportAll()
        {
            string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { AssetRoot.TrimEnd('/') });
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (IsBerrySprite(path))
                    AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            }

            Debug.Log($"[Berry Art] Reimported {guids.Length} berry sprite candidates.");
        }

        private static bool IsBerrySprite(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            return path.StartsWith(AssetRoot, StringComparison.Ordinal)
                   && path.EndsWith(".png", StringComparison.OrdinalIgnoreCase)
                   && path.Substring(AssetRoot.Length).StartsWith(
                       "berry_", StringComparison.Ordinal);
        }
    }
}
