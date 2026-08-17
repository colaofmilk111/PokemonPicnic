using System.Collections.Generic;

namespace PokemonPicnic.Data
{
    /// <summary>食材买入价（按 档次+使用次数 定价，来自 docs/食材.xlsx + 食谱.xlsx）。秘传:* Master 后开放。</summary>
    public static class IngredientCatalog
    {
        private static readonly Dictionary<string, string> LegacyAliases = new()
        {
            { "袋装蘑菇", "袋装蕈菇" },
            { "辣椒", "小辣椒" },
            { "酸味调料", "醋" },
            { "秘传：咸味", "秘传：咸味料" },
            { "秘传：甜味", "秘传：甜味料" },
            { "秘传：酸味", "秘传：酸味料" },
            { "秘传：辣味", "秘传：辣味料" },
            { "秘传：苦味", "秘传：苦味料" },
            { "水", "美味之水" },
        };

        public static readonly Dictionary<string, int> Prices = new()
        {
            { "即食咖喱", 8 },
            { "即食肉排", 4 },
            { "即食面", 5 },
            { "吐司面包", 4 },
            { "土豆沙拉", 4 },
            { "奇异果片", 4 },
            { "奶油芝士", 7 },
            { "小黄瓜片", 7 },
            { "巴哈罐头", 18 },
            { "橄榄油", 2 },
            { "毛崖蟹棒", 7 },
            { "美味之水", 2 },
            { "水煮蛋", 3 },
            { "汉堡排", 7 },
            { "洋葱片", 5 },
            { "火腿片", 4 },
            { "烘蛋", 6 },
            { "烟熏尾巴", 11 },
            { "烟熏鱼片", 8 },
            { "煎培根", 3 },
            { "煎辣香肠", 5 },
            { "牛油果", 4 },
            { "特选苹果", 2 },
            { "生菜", 3 },
            { "番茄片", 5 },
            { "番茄酱", 5 },
            { "盐", 3 },
            { "米饭", 9 },
            { "粗枝大葱", 8 },
            { "粗绞肉香肠", 8 },
            { "红洋葱", 11 },
            { "细骨", 11 },
            { "胡椒", 3 },
            { "芝士片", 5 },
            { "花生酱", 7 },
            { "苹果片", 17 },
            { "草莓片", 4 },
            { "莓果酱", 2 },
            { "蛋黄酱", 4 },
            { "袋装土豆", 3 },
            { "袋装果实", 2 },
            { "袋装蔬菜", 6 },
            { "袋装蕈菇", 4 },
            { "豆子罐头", 2 },
            { "超极粉", 17 },
            { "秘传：咸味料", 60 },
            { "秘传：甜味料", 60 },
            { "秘传：酸味料", 60 },
            { "秘传：辣味料", 60 },
            { "秘传：苦味料", 60 },
            { "小辣椒", 7 },
            { "辣酱", 4 },
            { "通心粉", 5 },
            { "醋", 7 },
            { "酸奶", 2 },
            { "酸黄瓜片", 8 },
            { "面条", 2 },
            { "饱伯罐头", 17 },
            { "香蕉片", 4 },
            { "鲜奶油", 4 },
            { "鲜鲜奶油", 4 },
            { "黄油", 3 },
            { "黄芥末酱", 8 },
        };

        public static readonly Dictionary<string, int> Tiers = new()
        {
            { "吐司面包", 1 }, { "即食肉排", 1 }, { "鲜鲜奶油", 1 }, { "煎培根", 1 }, { "袋装土豆", 1 }, { "盐", 1 },
            { "生菜", 1 }, { "胡椒", 1 }, { "水煮蛋", 1 }, { "黄油", 1 }, { "橄榄油", 1 }, { "酸奶", 1 },
            { "特选苹果", 1 }, { "莓果酱", 1 }, { "豆子罐头", 1 }, { "袋装果实", 1 }, { "面条", 1 }, { "美味之水", 1 },
            { "烘蛋", 2 }, { "袋装蔬菜", 2 }, { "芝士片", 2 }, { "番茄酱", 2 }, { "通心粉", 2 }, { "即食面", 2 },
            { "煎辣香肠", 2 }, { "番茄片", 2 }, { "洋葱片", 2 }, { "袋装蕈菇", 2 }, { "草莓片", 2 }, { "香蕉片", 2 },
            { "奇异果片", 2 }, { "蛋黄酱", 2 }, { "辣酱", 2 }, { "鲜奶油", 2 }, { "火腿片", 2 }, { "牛油果", 2 }, { "土豆沙拉", 2 },
            { "米饭", 3 }, { "粗绞肉香肠", 3 }, { "即食咖喱", 3 }, { "粗枝大葱", 3 }, { "烟熏鱼片", 3 },
            { "酸黄瓜片", 3 }, { "黄芥末酱", 3 }, { "汉堡排", 3 }, { "毛崖蟹棒", 3 }, { "小辣椒", 3 },
            { "奶油芝士", 3 }, { "小黄瓜片", 3 }, { "醋", 3 }, { "花生酱", 3 },
            { "细骨", 4 }, { "烟熏尾巴", 4 }, { "红洋葱", 4 },
            { "巴哈罐头", 5 }, { "饱伯罐头", 5 }, { "苹果片", 5 }, { "超极粉", 5 },
            { "秘传：咸味料", 5 }, { "秘传：甜味料", 5 }, { "秘传：酸味料", 5 }, { "秘传：辣味料", 5 }, { "秘传：苦味料", 5 },
        };

        public static readonly string[] Buyable = new[]
        {
            "吐司面包", "即食肉排", "鲜鲜奶油", "煎培根", "袋装土豆", "盐",
            "生菜", "胡椒", "水煮蛋", "黄油", "橄榄油", "酸奶",
            "特选苹果", "莓果酱", "豆子罐头", "袋装果实", "面条", "美味之水",
            "烘蛋", "袋装蔬菜", "芝士片", "番茄酱", "通心粉", "即食面",
            "煎辣香肠", "番茄片", "洋葱片", "袋装蕈菇", "草莓片", "香蕉片",
            "奇异果片", "蛋黄酱", "辣酱", "鲜奶油", "火腿片", "牛油果", "土豆沙拉",
            "米饭", "粗绞肉香肠", "即食咖喱", "粗枝大葱", "烟熏鱼片",
            "酸黄瓜片", "黄芥末酱", "汉堡排", "毛崖蟹棒", "小辣椒",
            "奶油芝士", "小黄瓜片", "醋", "花生酱",
            "细骨", "烟熏尾巴", "红洋葱",
            "巴哈罐头", "饱伯罐头", "苹果片", "超极粉",
            "秘传：咸味料", "秘传：甜味料", "秘传：酸味料", "秘传：辣味料", "秘传：苦味料",
        };

        public static string NormalizeKey(string key)
            => key != null && LegacyAliases.TryGetValue(key, out var canonical) ? canonical : key;

        public static Dictionary<string, int> NormalizeCounts(IDictionary<string, int> counts)
        {
            var result = new Dictionary<string, int>();
            if (counts == null) return result;
            foreach (var item in counts)
            {
                string key = NormalizeKey(item.Key);
                result[key] = result.TryGetValue(key, out int current) ? current + item.Value : item.Value;
            }
            return result;
        }

        public static int PriceOf(string key)
        {
            key = NormalizeKey(key);
            return key != null && Prices.TryGetValue(key, out var p) ? p : 0;
        }

        public static bool IsSecretSpice(string key)
        {
            key = NormalizeKey(key);
            return key != null && key.StartsWith("秘传：");
        }

        public static bool CanBuy(string key, bool allowSecret = false)
        {
            key = NormalizeKey(key);
            return key != null && Prices.ContainsKey(key) && (allowSecret || !IsSecretSpice(key));
        }

        public static int TierOf(string key)
        {
            key = NormalizeKey(key);
            return key != null && Tiers.TryGetValue(key, out var tier) ? tier : 99;
        }

        public static bool IsUnlocked(string key, int maxTier, bool allowSecret = false)
            => CanBuy(key, allowSecret) && TierOf(key) <= maxTier;
    }
}
