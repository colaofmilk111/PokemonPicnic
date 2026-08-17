using System;
using UnityEditor;
using UnityEngine;

namespace PokemonPicnic.Editor
{
    /// <summary>Applies deterministic UI import settings to fetched ingredient sprites.</summary>
    public sealed class IngredientSpriteImporter : AssetPostprocessor
    {
        public const string AssetRoot = "Assets/Resources/Ingredients/";

        private void OnPreprocessTexture()
        {
            if (!IsIngredientSprite(assetPath)) return;

            var importer = (TextureImporter)assetImporter;
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spritePixelsPerUnit = 32f;
            importer.mipmapEnabled = false;
            importer.sRGBTexture = true;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.alphaIsTransparency = true;
            importer.wrapMode = TextureWrapMode.Clamp;

            // The source icons are rendered art at mixed resolutions, not pixel art.
            // Bilinear filtering keeps them clean when inventory/shop UI scales them down.
            importer.filterMode = FilterMode.Bilinear;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.crunchedCompression = false;
            importer.npotScale = TextureImporterNPOTScale.None;

            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.spriteMeshType = SpriteMeshType.FullRect;
            importer.SetTextureSettings(settings);
        }

        [MenuItem("PokemonPicnic/Art/Reimport Ingredient Sprites")]
        public static void ReimportAll()
        {
            string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { AssetRoot.TrimEnd('/') });
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (IsIngredientSprite(path))
                    AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            }

            Debug.Log($"[Ingredient Art] Reimported {guids.Length} ingredient sprite candidates.");
        }

        private static bool IsIngredientSprite(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            return path.StartsWith(AssetRoot, StringComparison.Ordinal)
                   && path.EndsWith(".png", StringComparison.OrdinalIgnoreCase)
                   && path.Substring(AssetRoot.Length).StartsWith(
                       "ingredient_", StringComparison.Ordinal);
        }
    }
}
