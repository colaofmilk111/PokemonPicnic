using System.Collections.Generic;
using UnityEngine;

namespace PokemonPicnic.Data
{
    public static class IngredientIconCatalog
    {
        private const string ResourceFolder = "Ingredients/";
        private const string FilePrefix = "ingredient_";
        private static readonly Dictionary<string, Sprite> Cache = new();

        public static Sprite Get(string ingredientKey)
        {
            if (string.IsNullOrWhiteSpace(ingredientKey)) return null;
            ingredientKey = IngredientCatalog.NormalizeKey(ingredientKey);
            if (Cache.TryGetValue(ingredientKey, out var cached)) return cached;

            var sprite = Resources.Load<Sprite>(ResourcePath(ingredientKey));
            if (sprite != null) Cache[ingredientKey] = sprite;
            return sprite;
        }

        public static string ResourcePath(string ingredientKey)
        {
            return ResourceFolder + FilePrefix + IngredientCatalog.NormalizeKey(ingredientKey);
        }

        public static void ClearCache()
        {
            Cache.Clear();
        }
    }
}
