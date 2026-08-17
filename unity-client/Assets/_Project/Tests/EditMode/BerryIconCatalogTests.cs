using System.Reflection;
using NUnit.Framework;
using PokemonPicnic.Data;
using PokemonPicnic.UI;
using UnityEditor;
using UnityEngine;

namespace PokemonPicnic.Tests.EditMode
{
    public sealed class BerryIconCatalogTests
    {
        [Test]
        public void ResourcePathUsesStableBerryKeyConvention()
        {
            Assert.That(BerryIconCatalog.ResourcePath(" 橙橙果 "), Is.EqualTo("Berries/berry_橙橙果"));
        }

        [Test]
        public void EverySupportedBerryHasImportedSpriteResource()
        {
            Assert.That(BerryCatalog.Prices, Has.Count.EqualTo(10));
            BerryIconCatalog.ClearCache();
            foreach (string berry in BerryCatalog.Prices.Keys)
            {
                string assetPath = $"Assets/Resources/{BerryIconCatalog.ResourcePath(berry)}.png";
                Assert.That(
                    AssetDatabase.LoadAssetAtPath<Sprite>(assetPath),
                    Is.Not.Null,
                    $"树果图标缺失或未按 Sprite 导入: {assetPath}");
                Assert.That(
                    BerryIconCatalog.Get(berry),
                    Is.Not.Null,
                    $"运行时无法加载树果图标: {BerryIconCatalog.ResourcePath(berry)}");

                var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
                Assert.That(importer, Is.Not.Null, assetPath);
                Assert.That(importer.textureType, Is.EqualTo(TextureImporterType.Sprite), assetPath);
                Assert.That(importer.spriteImportMode, Is.EqualTo(SpriteImportMode.Single), assetPath);
                Assert.That(importer.spritePixelsPerUnit, Is.EqualTo(32f), assetPath);
                Assert.That(importer.mipmapEnabled, Is.False, assetPath);
                Assert.That(importer.sRGBTexture, Is.True, assetPath);
                Assert.That(importer.alphaIsTransparency, Is.True, assetPath);
                Assert.That(importer.wrapMode, Is.EqualTo(TextureWrapMode.Clamp), assetPath);
                Assert.That(importer.filterMode, Is.EqualTo(FilterMode.Bilinear), assetPath);
                Assert.That(importer.textureCompression, Is.EqualTo(TextureImporterCompression.Uncompressed), assetPath);
                Assert.That(importer.crunchedCompression, Is.False, assetPath);
                Assert.That(importer.npotScale, Is.EqualTo(TextureImporterNPOTScale.None), assetPath);
                var settings = new TextureImporterSettings();
                importer.ReadTextureSettings(settings);
                Assert.That(settings.spriteMeshType, Is.EqualTo(SpriteMeshType.FullRect), assetPath);
            }
        }

        [Test]
        public void InventoryPanelResolvesIconsForBothTabsThroughSharedHelper()
        {
            MethodInfo method = typeof(InventoryPanel).GetMethod(
                "ResolveItemIcon",
                BindingFlags.NonPublic | BindingFlags.Static);
            Assert.That(method, Is.Not.Null);

            Assert.That(
                method.Invoke(null, new object[] { 0, "吐司面包" }),
                Is.SameAs(IngredientIconCatalog.Get("吐司面包")));
            Assert.That(
                method.Invoke(null, new object[] { 1, "橙橙果" }),
                Is.SameAs(BerryIconCatalog.Get("橙橙果")));
        }
    }
}
