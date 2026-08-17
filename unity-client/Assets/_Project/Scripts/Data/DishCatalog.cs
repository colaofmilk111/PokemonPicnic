using System.Collections.Generic;
using UnityEngine;

namespace PokemonPicnic.Data
{
    /// <summary>一道菜的最小信息。P2 用于顾客点单；P4 再补食材/食谱/烹饪。</summary>
    public class Dish
    {
        public string id;
        public string displayName;
        public int tier; // 1=生存充饥 …
    }

    /// <summary>菜品静态注册表。P2 初始菜单 = 「生存充饥」10 道（来自 docs/food-recipes.md）。</summary>
    public static class DishCatalog
    {
        public static readonly Dish[] All =
        {
            new() { id = "boiled_egg",        displayName = "极简水煮蛋",   tier = 1 },
            new() { id = "lettuce_salad",     displayName = "清爽生菜沙拉", tier = 1 },
            new() { id = "butter_potato",     displayName = "黄油烤土豆",   tier = 1 },
            new() { id = "jam_toast",         displayName = "果酱吐司",     tier = 1 },
            new() { id = "salt_noodle",       displayName = "盐水煮面",     tier = 1 },
            new() { id = "pan_fried_bacon",   displayName = "香煎培根",     tier = 1 },
            new() { id = "apple_slice",       displayName = "苹果切片",     tier = 1 },
            new() { id = "yogurt_cup",        displayName = "原味酸奶杯",   tier = 1 },
            new() { id = "butter_corn",       displayName = "黄油玉米",     tier = 1 },
            new() { id = "salt_grilled_meat", displayName = "粗盐烤肉",     tier = 1 },
            new() { id = "classic_sandwich",  displayName = "经典三明治",   tier = 2 },
            new() { id = "tomato_egg",        displayName = "番茄炒蛋",     tier = 2 },
            new() { id = "bacon_mash",        displayName = "培根土豆泥",   tier = 2 },
            new() { id = "veggie_macaroni",   displayName = "蔬菜通心粉",   tier = 2 },
            new() { id = "egg_sandwich",      displayName = "煎蛋三明治",   tier = 2 },
            new() { id = "avocado_toast",     displayName = "牛油果吐司",   tier = 2 },
            new() { id = "mushroom_soup",     displayName = "奶油蘑菇汤",   tier = 2 },
            new() { id = "spicy_sausage_noodle", displayName = "辣味香肠面", tier = 2 },
            new() { id = "fruit_yogurt_bowl", displayName = "水果酸奶碗",   tier = 2 },
            new() { id = "cheese_baked_potato", displayName = "芝士焗土豆", tier = 2 },
            new() { id = "caesar_salad",      displayName = "凯撒沙拉",     tier = 3 },
            new() { id = "meat_sauce_pasta",  displayName = "肉酱意面",     tier = 3 },
            new() { id = "smoked_salmon_toast", displayName = "烟熏三文鱼贝果", tier = 3 },
            new() { id = "curry_cutlet_rice", displayName = "咖喱肉排饭",   tier = 3 },
            new() { id = "hamburg_steak_set", displayName = "汉堡排定食",   tier = 3 },
            new() { id = "spanish_potato_omelet", displayName = "西班牙土豆饼", tier = 3 },
            new() { id = "crab_fried_rice",   displayName = "鲜虾蟹棒炒饭", tier = 3 },
            new() { id = "thai_cucumber_salad", displayName = "泰式青木瓜沙拉", tier = 3 },
            new() { id = "cream_bacon_pasta", displayName = "奶油培根意面", tier = 3 },
            new() { id = "double_cheese_burger", displayName = "双层芝士汉堡", tier = 3 },
            new() { id = "simple_wellington", displayName = "惠灵顿牛排",   tier = 4 },
            new() { id = "seafood_chowder",   displayName = "海鲜浓汤",     tier = 4 },
            new() { id = "beef_curry_udon",   displayName = "牛肉咖喱乌冬", tier = 4 },
            new() { id = "onion_soup",        displayName = "法式洋葱汤",   tier = 4 },
            new() { id = "bacon_leek_roll",   displayName = "烟熏培根芦笋卷", tier = 4 },
            new() { id = "mexican_taco_toast", displayName = "墨西哥塔可",  tier = 4 },
            new() { id = "oyakodon",          displayName = "日式亲子丼",   tier = 4 },
            new() { id = "toast_lasagna",     displayName = "意式肉酱千层面", tier = 4 },
            new() { id = "smoked_platter",    displayName = "烟熏拼盘",     tier = 4 },
            new() { id = "luxury_instant_noodle", displayName = "满汉全席泡面", tier = 4 },
            new() { id = "five_flavor_steak", displayName = "五味神户牛排", tier = 5 },
            new() { id = "hell_spicy_hotpot", displayName = "地狱辣味火锅", tier = 5 },
            new() { id = "bittersweet_stew",  displayName = "苦尽甘来炖菜", tier = 5 },
            new() { id = "ultimate_curry_rice", displayName = "究极咖喱饭", tier = 5 },
            new() { id = "savory_cream_cake", displayName = "鲜鲜奶油蛋糕", tier = 5 },
            new() { id = "life_salad",        displayName = "酸甜苦辣人生沙拉", tier = 5 },
            new() { id = "pink_pasta",        displayName = "超级粉红意面", tier = 5 },
            new() { id = "five_element_soup", displayName = "五行蔬菜汤",   tier = 5 },
            new() { id = "dark_fried_rice",   displayName = "黑暗料理炒饭", tier = 5 },
            new() { id = "ultimate_feast",    displayName = "终极满汉全席", tier = 5 },
        };

        public static Dish Find(string id)
        {
            foreach (var dish in All)
                if (dish.id == id) return dish;
            return null;
        }

        public static int TierOf(string id)
        {
            var dish = Find(id);
            return dish != null ? dish.tier : 99;
        }

        public static float EstimatedValueMultiplier(string id)
        {
            int tier = Mathf.Clamp(TierOf(id), 1, 5);
            float value = 1f + (tier - 1) * 0.1f;
            string tags = TagsText(id);
            if (tags.Contains("premium")) value += 0.08f;
            if (tags.Contains("spicy") || tags.Contains("seafood")) value += 0.04f;
            if (tags.Contains("meat") || tags.Contains("hearty")) value += 0.02f;
            return Mathf.Clamp(value, 1f, 1.6f);
        }

        public static int NeutralTargetCoins(string id, int recipeCost)
        {
            int tier = Mathf.Clamp(TierOf(id), 1, 5);
            float[] rates = { 0f, 0.30f, 0.40f, 0.55f, 0.70f, 0.90f };
            int[] fees = { 0, 1, 3, 6, 12, 30 };
            const float neutralQuality = 0.625f;
            int profit = Mathf.Max(1, Mathf.CeilToInt((Mathf.Max(0, recipeCost) * rates[tier] + fees[tier]) * neutralQuality));
            return Mathf.Max(0, recipeCost) + profit;
        }

        public static string TagsText(string id)
        {
            var tags = new List<string>();
            string value = id ?? "";
            AddIf(tags, value.Contains("toast") || value.Contains("noodle") || value.Contains("pasta") || value.Contains("rice") || value.Contains("sandwich"), "grain");
            AddIf(tags, value.Contains("bacon") || value.Contains("meat") || value.Contains("steak") || value.Contains("burger") || value.Contains("sausage") || value.Contains("cutlet"), "meat");
            AddIf(tags, value.Contains("salad") || value.Contains("lettuce") || value.Contains("veggie") || value.Contains("potato") || value.Contains("corn") || value.Contains("mushroom") || value.Contains("onion") || value.Contains("leek"), "vegetable");
            AddIf(tags, value.Contains("apple") || value.Contains("fruit") || value.Contains("yogurt") || value.Contains("berry"), "fruit");
            AddIf(tags, value.Contains("cream") || value.Contains("cheese") || value.Contains("yogurt"), "dairy");
            AddIf(tags, value.Contains("spicy") || value.Contains("curry") || value.Contains("taco") || value.Contains("hotpot") || value.Contains("dark"), "spicy");
            AddIf(tags, value.Contains("salmon") || value.Contains("crab") || value.Contains("seafood") || value.Contains("chowder"), "seafood");
            AddIf(tags, value.Contains("ultimate") || value.Contains("five") || value.Contains("luxury") || TierOf(id) >= 4, "premium");
            AddIf(tags, tags.Count == 0 || TierOf(id) <= 1, "simple");
            return string.Join("/", tags);
        }

        private static void AddIf(List<string> tags, bool condition, string tag)
        {
            if (condition && !tags.Contains(tag)) tags.Add(tag);
        }

        /// <summary>从指定阶段池里随机挑 count 道不重复的菜（顾客点单用）。[0]最想 …</summary>
        public static List<Dish> PickRandom(int count, int tier = 1)
        {
            var pool = new List<Dish>();
            foreach (var d in All) if (d.tier == tier) pool.Add(d);
            for (int i = pool.Count - 1; i > 0; i--)
            {
                int j = Random.Range(0, i + 1);
                (pool[i], pool[j]) = (pool[j], pool[i]);
            }
            if (count > pool.Count) count = pool.Count;
            return pool.GetRange(0, count);
        }
    }
}
