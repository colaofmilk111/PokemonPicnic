using UnityEngine;

namespace PokemonPicnic.Data
{
    [CreateAssetMenu(fileName = "Ingredient_", menuName = "PokemonPicnic/Ingredient Def")]
    public class IngredientDef : ScriptableObject
    {
        public string key = "";
        public string displayName = "米";
        public Sprite sprite;

        [Tooltip("商店购买单价（币）")]
        public int buyPrice = 5;
    }
}
