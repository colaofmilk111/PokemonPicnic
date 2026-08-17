using System;

namespace PokemonPicnic.Economy
{
    /// <summary>宝可梦币钱包。值的权威在服务端，本地为乐观副本。</summary>
    [Serializable]
    public class Wallet
    {
        public int coins;

        public event Action<int> OnChanged;

        public Wallet(int initial = 0) => coins = initial;

        public void Set(int value)
        {
            coins = Mathf_Max(0, value);
            OnChanged?.Invoke(coins);
        }

        public bool TrySpend(int amount)
        {
            if (amount < 0 || coins < amount) return false;
            coins -= amount;
            OnChanged?.Invoke(coins);
            return true;
        }

        public void Add(int amount)
        {
            if (amount <= 0) return;
            coins += amount;
            OnChanged?.Invoke(coins);
        }

        // 避免引入 UnityEngine 依赖时手写 Max
        private static int Mathf_Max(int a, int b) => a > b ? a : b;
    }
}
