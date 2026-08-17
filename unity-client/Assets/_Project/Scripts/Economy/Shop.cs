using System.Collections.Generic;
using System.Threading.Tasks;
using PokemonPicnic.Core;
using PokemonPicnic.Online;

namespace PokemonPicnic.Economy
{
    /// <summary>商店：买卖走服务端权威（P4）。成功后用返回值更新本地 Wallet/背包。</summary>
    public class Shop : UnityEngine.MonoBehaviour
    {
        public async Task<bool> BuyIngredientAsync(string ingredient, int qty)
        {
            int stateVersion = GameManager.Instance != null ? GameManager.Instance.StateVersion : 0;
            var r = await ApiClient.Instance.BuyIngredientAsync(ingredient, qty);
            if (GameManager.Instance == null || !GameManager.Instance.IsStateVersionCurrent(stateVersion)) return false;
            if (r == null) return false;
            GameManager.Instance.Wallet.Set(r.coins);
            GameManager.Instance.Ingredients.FromDict(r.ingredients);
            return true;
        }

        public async Task<bool> BuyDishAsync(string dishId, int qty)
        {
            int stateVersion = GameManager.Instance != null ? GameManager.Instance.StateVersion : 0;
            var r = await ApiClient.Instance.BuyDishAsync(dishId, qty);
            if (GameManager.Instance == null || !GameManager.Instance.IsStateVersionCurrent(stateVersion)) return false;
            if (r == null) return false;
            GameManager.Instance.Wallet.Set(r.coins);
            GameManager.Instance.Ingredients.FromDict(r.ingredients);
            return true;
        }

        public async Task<bool> BuyIngredientsAsync(Dictionary<string, int> ingredients)
        {
            int stateVersion = GameManager.Instance != null ? GameManager.Instance.StateVersion : 0;
            var r = await ApiClient.Instance.BuyIngredientsAsync(ingredients);
            if (GameManager.Instance == null || !GameManager.Instance.IsStateVersionCurrent(stateVersion)) return false;
            if (r == null) return false;
            GameManager.Instance.Wallet.Set(r.coins);
            GameManager.Instance.Ingredients.FromDict(r.ingredients);
            return true;
        }

        public async Task<bool> CookDishAsync(string dishId)
        {
            int stateVersion = GameManager.Instance != null ? GameManager.Instance.StateVersion : 0;
            var r = await ApiClient.Instance.CookDishAsync(dishId);
            if (GameManager.Instance == null || !GameManager.Instance.IsStateVersionCurrent(stateVersion)) return false;
            if (r == null) return false;
            GameManager.Instance.Ingredients.FromDict(r.ingredients);
            return true;
        }

        public async Task<SellResult> SellBerriesAsync(string berry, int qty)
        {
            int stateVersion = GameManager.Instance != null ? GameManager.Instance.StateVersion : 0;
            var r = await ApiClient.Instance.SellBerriesAsync(berry, qty);
            if (GameManager.Instance == null || !GameManager.Instance.IsStateVersionCurrent(stateVersion)) return null;
            if (r == null) return null;
            GameManager.Instance.Wallet.Set(r.coins);
            GameManager.Instance.Berries.FromDict(r.berries);
            return r;
        }

        public async Task<SellIngredientResult> SellIngredientAsync(string ingredient, int qty)
        {
            int stateVersion = GameManager.Instance != null ? GameManager.Instance.StateVersion : 0;
            var r = await ApiClient.Instance.SellIngredientAsync(ingredient, qty);
            if (GameManager.Instance == null || !GameManager.Instance.IsStateVersionCurrent(stateVersion)) return null;
            if (r == null) return null;
            GameManager.Instance.Wallet.Set(r.coins);
            GameManager.Instance.Ingredients.FromDict(r.ingredients);
            return r;
        }
    }
}
