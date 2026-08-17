using System.Collections.Generic;

namespace PokemonPicnic.Data
{
    /// <summary>
    /// 食谱（dish id → 所需食材及数量）。食材 key 用中文名，与 docs/food-recipes.md 一致。
    /// P3 先收录 tier-1「生存充饥」10 道；P4 按阶段补全 50 道 + 食材买入价。
    /// </summary>
    public static class RecipeBook
    {
        public static readonly Dictionary<string, Dictionary<string, int>> Recipes = new()
        {
            { "boiled_egg",        new() { { "水煮蛋", 1 }, { "盐", 1 } } },
            { "lettuce_salad",     new() { { "生菜", 1 }, { "橄榄油", 1 } } },
            { "butter_potato",     new() { { "袋装土豆", 1 }, { "黄油", 1 } } },
            { "jam_toast",         new() { { "吐司面包", 1 }, { "莓果酱", 1 } } },
            { "salt_noodle",       new() { { "面条", 1 }, { "盐", 1 }, { "美味之水", 1 } } },
            { "pan_fried_bacon",   new() { { "煎培根", 1 }, { "胡椒", 1 } } },
            { "apple_slice",       new() { { "特选苹果", 1 }, { "鲜鲜奶油", 1 } } },
            { "yogurt_cup",        new() { { "酸奶", 1 }, { "袋装果实", 1 } } },
            { "butter_corn",       new() { { "豆子罐头", 1 }, { "黄油", 1 } } },
            { "salt_grilled_meat", new() { { "即食肉排", 1 }, { "盐", 1 } } },
            { "classic_sandwich",  new() { { "吐司面包", 1 }, { "生菜", 1 }, { "火腿片", 1 }, { "蛋黄酱", 1 } } },
            { "tomato_egg",        new() { { "烘蛋", 1 }, { "番茄片", 1 }, { "盐", 1 } } },
            { "bacon_mash",        new() { { "土豆沙拉", 1 }, { "煎培根", 1 }, { "鲜奶油", 1 } } },
            { "veggie_macaroni",   new() { { "通心粉", 1 }, { "袋装蔬菜", 1 }, { "番茄酱", 1 } } },
            { "egg_sandwich",      new() { { "吐司面包", 1 }, { "烘蛋", 1 }, { "芝士片", 1 } } },
            { "avocado_toast",     new() { { "吐司面包", 1 }, { "牛油果", 1 }, { "盐", 1 }, { "胡椒", 1 } } },
            { "mushroom_soup",     new() { { "袋装蕈菇", 1 }, { "鲜鲜奶油", 1 }, { "洋葱片", 1 } } },
            { "spicy_sausage_noodle", new() { { "即食面", 1 }, { "煎辣香肠", 1 }, { "辣酱", 1 } } },
            { "fruit_yogurt_bowl", new() { { "酸奶", 1 }, { "香蕉片", 1 }, { "草莓片", 1 }, { "奇异果片", 1 } } },
            { "cheese_baked_potato", new() { { "袋装土豆", 1 }, { "芝士片", 1 }, { "黄油", 1 } } },
            { "caesar_salad",      new() { { "生菜", 1 }, { "煎培根", 1 }, { "烘蛋", 1 }, { "吐司面包", 1 } } },
            { "meat_sauce_pasta",  new() { { "通心粉", 1 }, { "粗绞肉香肠", 1 }, { "番茄酱", 1 }, { "洋葱片", 1 } } },
            { "smoked_salmon_toast", new() { { "吐司面包", 1 }, { "烟熏鱼片", 1 }, { "奶油芝士", 1 }, { "酸黄瓜片", 1 } } },
            { "curry_cutlet_rice", new() { { "即食咖喱", 1 }, { "米饭", 1 }, { "即食肉排", 1 } } },
            { "hamburg_steak_set", new() { { "汉堡排", 1 }, { "米饭", 1 }, { "袋装蔬菜", 1 }, { "黄芥末酱", 1 } } },
            { "spanish_potato_omelet", new() { { "袋装土豆", 1 }, { "烘蛋", 1 }, { "洋葱片", 1 }, { "橄榄油", 1 } } },
            { "crab_fried_rice",   new() { { "米饭", 1 }, { "毛崖蟹棒", 1 }, { "烘蛋", 1 }, { "粗枝大葱", 1 } } },
            { "thai_cucumber_salad", new() { { "小黄瓜片", 1 }, { "花生酱", 1 }, { "小辣椒", 1 }, { "醋", 1 } } },
            { "cream_bacon_pasta", new() { { "通心粉", 1 }, { "煎培根", 1 }, { "鲜鲜奶油", 1 }, { "胡椒", 1 } } },
            { "double_cheese_burger", new() { { "汉堡排", 1 }, { "吐司面包", 1 }, { "芝士片", 1 }, { "番茄片", 1 } } },
            { "simple_wellington", new() { { "即食肉排", 1 }, { "吐司面包", 1 }, { "袋装蕈菇", 1 }, { "黄芥末酱", 1 } } },
            { "seafood_chowder",   new() { { "烟熏鱼片", 1 }, { "毛崖蟹棒", 1 }, { "袋装蔬菜", 1 }, { "鲜鲜奶油", 1 } } },
            { "beef_curry_udon",   new() { { "即食咖喱", 1 }, { "即食面", 1 }, { "粗绞肉香肠", 1 }, { "水煮蛋", 1 } } },
            { "onion_soup",        new() { { "红洋葱", 1 }, { "吐司面包", 1 }, { "芝士片", 1 }, { "细骨", 1 } } },
            { "bacon_leek_roll",   new() { { "煎培根", 1 }, { "粗枝大葱", 1 }, { "黄芥末酱", 1 } } },
            { "mexican_taco_toast", new() { { "吐司面包", 1 }, { "粗绞肉香肠", 1 }, { "番茄片", 1 }, { "小辣椒", 1 } } },
            { "oyakodon",          new() { { "米饭", 1 }, { "烘蛋", 1 }, { "粗枝大葱", 1 }, { "即食肉排", 1 } } },
            { "toast_lasagna",     new() { { "吐司面包", 1 }, { "粗绞肉香肠", 1 }, { "番茄酱", 1 }, { "鲜鲜奶油", 1 } } },
            { "smoked_platter",    new() { { "烟熏尾巴", 1 }, { "烟熏鱼片", 1 }, { "酸黄瓜片", 1 }, { "粗枝大葱", 1 } } },
            { "luxury_instant_noodle", new() { { "即食面", 1 }, { "即食肉排", 1 }, { "水煮蛋", 1 }, { "煎辣香肠", 1 } } },
            { "five_flavor_steak", new() { { "即食肉排", 1 }, { "秘传：咸味料", 1 }, { "秘传：甜味料", 1 }, { "秘传：酸味料", 1 } } },
            { "hell_spicy_hotpot", new() { { "粗绞肉香肠", 1 }, { "煎辣香肠", 1 }, { "袋装蔬菜", 1 }, { "秘传：辣味料", 1 } } },
            { "bittersweet_stew",  new() { { "袋装土豆", 1 }, { "袋装蔬菜", 1 }, { "巴哈罐头", 1 }, { "秘传：苦味料", 1 }, { "秘传：甜味料", 1 } } },
            { "ultimate_curry_rice", new() { { "即食咖喱", 1 }, { "米饭", 1 }, { "巴哈罐头", 1 }, { "饱伯罐头", 1 }, { "秘传：咸味料", 1 } } },
            { "savory_cream_cake", new() { { "吐司面包", 1 }, { "鲜鲜奶油", 1 }, { "芝士片", 1 }, { "秘传：咸味料", 1 } } },
            { "life_salad",        new() { { "生菜", 1 }, { "苹果片", 1 }, { "酸黄瓜片", 1 }, { "秘传：苦味料", 1 }, { "秘传：辣味料", 1 } } },
            { "pink_pasta",        new() { { "通心粉", 1 }, { "鲜鲜奶油", 1 }, { "番茄酱", 1 }, { "超极粉", 1 }, { "秘传：酸味料", 1 } } },
            { "five_element_soup", new() { { "袋装蔬菜", 1 }, { "袋装土豆", 1 }, { "细骨", 1 }, { "秘传：甜味料", 1 }, { "秘传：咸味料", 1 } } },
            { "dark_fried_rice",   new() { { "米饭", 1 }, { "香蕉片", 1 }, { "草莓片", 1 }, { "秘传：苦味料", 1 }, { "秘传：辣味料", 1 } } },
            { "ultimate_feast",    new() { { "巴哈罐头", 1 }, { "饱伯罐头", 1 }, { "即食肉排", 1 }, { "即食咖喱", 1 }, { "秘传：辣味料", 1 }, { "秘传：咸味料", 1 } } },
        };

        /// <summary>某道菜需要的食材（null=未知菜）。</summary>
        public static Dictionary<string, int> IngredientsOf(string dishId) =>
            Recipes.TryGetValue(dishId, out var r) ? r : null;

        public static bool Has(string dishId) => Recipes.ContainsKey(dishId);

        public static bool HasSecretIngredient(string dishId)
        {
            var need = IngredientsOf(dishId);
            if (need == null) return false;
            foreach (var kv in need)
                if (kv.Key != null && kv.Key.StartsWith("秘传：")) return true;
            return false;
        }

        public static bool CanBuyBundle(string dishId, int maxTier, bool allowSecret = false)
        {
            var need = IngredientsOf(dishId);
            if (need == null || DishCatalog.TierOf(dishId) > maxTier) return false;
            foreach (var kv in need)
                if (!IngredientCatalog.IsUnlocked(kv.Key, maxTier, allowSecret)) return false;
            return true;
        }

        /// <summary>一道菜的成本 = 所需食材数 × 食材单价（tier-1 食材单价 3 币）。</summary>
        public static int Cost(string dishId, int unitPrice = 3)
        {
            var need = IngredientsOf(dishId);
            if (need == null) return 0;
            int sum = 0;
            foreach (var kv in need) sum += kv.Value * unitPrice;
            return sum;
        }

        /// <summary>真实成本：按各食材实际单价(IngredientCatalog)求和。与后端按食材分别扣币一致。</summary>
        public static int RealCost(string dishId)
        {
            var need = IngredientsOf(dishId);
            if (need == null) return 0;
            int sum = 0;
            foreach (var kv in need) sum += kv.Value * IngredientCatalog.PriceOf(kv.Key);
            return sum;
        }

        /// <summary>按已有食材计算最多能制作几份该菜（取各食材 floor(已有/需要) 的最小值）。need=null→0。</summary>
        public static int CraftableCount(string dishId, System.Func<string, int> getOwned)
        {
            var need = IngredientsOf(dishId);
            if (need == null || need.Count == 0) return 0;
            int min = int.MaxValue;
            foreach (var kv in need)
            {
                if (kv.Value <= 0) continue;
                int have = getOwned(kv.Key);
                int can = have / kv.Value;
                if (can < min) min = can;
            }
            return min == int.MaxValue ? 0 : min;
        }
    }
}
