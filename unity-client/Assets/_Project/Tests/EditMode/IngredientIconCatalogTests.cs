using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using PokemonPicnic.Data;
using PokemonPicnic.Economy;
using PokemonPicnic.UI;
using UnityEditor;
using UnityEngine;

namespace PokemonPicnic.Tests.EditMode
{
    public class IngredientIconCatalogTests
    {
        [Test]
        public void ResourcePathUsesStableIngredientKeyConvention()
        {
            Assert.AreEqual("Ingredients/ingredient_秘传：咸味料", IngredientIconCatalog.ResourcePath("秘传：咸味料"));
            Assert.AreEqual("Ingredients/ingredient_秘传：咸味料", IngredientIconCatalog.ResourcePath("秘传：咸味"));
        }

        [TestCase("袋装蘑菇", "袋装蕈菇")]
        [TestCase("辣椒", "小辣椒")]
        [TestCase("酸味调料", "醋")]
        [TestCase("秘传：咸味", "秘传：咸味料")]
        [TestCase("秘传：甜味", "秘传：甜味料")]
        [TestCase("秘传：酸味", "秘传：酸味料")]
        [TestCase("秘传：辣味", "秘传：辣味料")]
        [TestCase("秘传：苦味", "秘传：苦味料")]
        [TestCase("水", "美味之水")]
        public void LegacyIngredientNamesNormalizeToWikiNames(string legacy, string canonical)
        {
            Assert.AreEqual(canonical, IngredientCatalog.NormalizeKey(legacy));
            Assert.AreEqual(IngredientCatalog.PriceOf(canonical), IngredientCatalog.PriceOf(legacy));
            Assert.AreEqual(IngredientCatalog.TierOf(canonical), IngredientCatalog.TierOf(legacy));
        }

        [Test]
        public void IngredientInventoryMergesLegacyAndWikiKeys()
        {
            var inventory = new Inventory();
            inventory.SetKeyNormalizer(IngredientCatalog.NormalizeKey);
            inventory.FromDict(new Dictionary<string, int>
            {
                { "袋装蘑菇", 2 },
                { "袋装蕈菇", 3 },
                { "水", 1 },
                { "美味之水", 4 },
            });

            Assert.AreEqual(2, inventory.entries.Count);
            Assert.AreEqual(5, inventory.Get("袋装蕈菇"));
            Assert.AreEqual(5, inventory.Get("袋装蘑菇"));
            Assert.AreEqual(5, inventory.Get("美味之水"));
            CollectionAssert.AreEquivalent(
                new[] { "袋装蕈菇", "美味之水" },
                inventory.ToDict().Keys);

            var berries = new Inventory();
            berries.FromDict(new Dictionary<string, int>
            {
                { "水", 1 },
                { "美味之水", 4 },
            });
            Assert.AreEqual(2, berries.entries.Count, "未设置食材归一化器的树果背包不应改名或合并键");
            Assert.AreEqual(1, berries.Get("水"));
            Assert.AreEqual(4, berries.Get("美味之水"));
        }

        [Test]
        public void CatalogAndRecipesOnlyExposeWikiIngredientNames()
        {
            foreach (var ingredient in IngredientCatalog.Buyable)
            {
                Assert.AreEqual(ingredient, IngredientCatalog.NormalizeKey(ingredient), $"目录仍含旧食材键: {ingredient}");
                Assert.IsTrue(IngredientCatalog.Prices.ContainsKey(ingredient), $"食材缺少价格: {ingredient}");
                Assert.IsTrue(IngredientCatalog.Tiers.ContainsKey(ingredient), $"食材缺少阶级: {ingredient}");
            }

            foreach (var recipe in RecipeBook.Recipes)
            {
                foreach (var ingredient in recipe.Value.Keys)
                {
                    Assert.AreEqual(
                        ingredient,
                        IngredientCatalog.NormalizeKey(ingredient),
                        $"食谱 {recipe.Key} 仍含旧食材键: {ingredient}");
                    Assert.IsTrue(IngredientCatalog.Prices.ContainsKey(ingredient), $"食谱 {recipe.Key} 使用未知食材: {ingredient}");
                }
            }
        }

        [Test]
        public void InventoryPanelHidesOnlyNonPositiveIngredientCounts()
        {
            var method = typeof(InventoryPanel).GetMethod("ShouldDisplayEntry", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.IsNotNull(method);
            Assert.IsFalse((bool)method.Invoke(null, new object[] { 0, 0 }));
            Assert.IsFalse((bool)method.Invoke(null, new object[] { 0, -1 }));
            Assert.IsTrue((bool)method.Invoke(null, new object[] { 0, 1 }));
            Assert.IsTrue((bool)method.Invoke(null, new object[] { 1, 0 }), "树果零数量展示规则不应随食材一起改变");
        }

        [Test]
        public void EveryBuyableIngredientHasSpriteResource()
        {
            IngredientIconCatalog.ClearCache();
            foreach (var ingredient in IngredientCatalog.Buyable)
            {
                var assetPath = $"Assets/Resources/{IngredientIconCatalog.ResourcePath(ingredient)}.png";
                Assert.IsNotNull(
                    AssetDatabase.LoadAssetAtPath<Sprite>(assetPath),
                    $"食材图标缺失或未按 Sprite 导入: {assetPath}");
                Assert.IsNotNull(
                    IngredientIconCatalog.Get(ingredient),
                    $"运行时无法加载食材图标: {IngredientIconCatalog.ResourcePath(ingredient)}");
            }
        }
    }
}
