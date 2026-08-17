using System.Collections.Generic;

namespace PokemonPicnic.Data
{
    /// <summary>
    /// 树果卖价（经营平衡版）+ 顾客结账用的树果。
    /// P5 按顾客进化阶段决定支付树果品种。
    /// </summary>
    public static class BerryCatalog
    {
        public static readonly Dictionary<string, int> Prices = new()
        {
            { "橙橙果", 2 },
            { "苹野果", 4 },
            { "樱子果", 5 }, { "零余果", 5 }, { "桃桃果", 5 }, { "莓莓果", 5 }, { "利木果", 5 }, { "柿仔果", 5 },
            { "木子果", 6 },
            { "文柚果", 8 },
        };

        /// <summary>顾客结账暂定用的两种（各 50% 随机；P5 按进化阶段决定）。</summary>
        public static readonly string[] SettlementBerries = { "橙橙果", "苹野果" };

        /// <summary>树果卖价；未知返回 0。</summary>
        public static int PriceOf(string key) => Prices.TryGetValue(key, out var p) ? p : 0;
    }
}
