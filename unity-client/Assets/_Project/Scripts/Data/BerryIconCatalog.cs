using System.Collections.Generic;
using UnityEngine;

namespace PokemonPicnic.Data
{
    public static class BerryIconCatalog
    {
        private const string ResourceFolder = "Berries/";
        private const string FilePrefix = "berry_";
        private static readonly Dictionary<string, Sprite> Cache = new();

        public static Sprite Get(string berryKey)
        {
            if (string.IsNullOrWhiteSpace(berryKey)) return null;
            berryKey = berryKey.Trim();
            if (Cache.TryGetValue(berryKey, out var cached)) return cached;

            var sprite = Resources.Load<Sprite>(ResourcePath(berryKey));
            if (sprite != null) Cache[berryKey] = sprite;
            return sprite;
        }

        public static string ResourcePath(string berryKey)
        {
            return ResourceFolder + FilePrefix + (berryKey ?? string.Empty).Trim();
        }

        public static void ClearCache()
        {
            Cache.Clear();
        }
    }
}
