using System;
using System.Collections.Generic;

namespace PokemonPicnic.Economy
{
    /// <summary>通用计数背包（树果/食材共用）。以 key 计数，可与后端字典互转。</summary>
    [Serializable]
    public class Inventory
    {
        [Serializable]
        public struct Entry { public string key; public int count; }

        public List<Entry> entries = new();

        public event Action OnChanged;

        [NonSerialized] private Func<string, string> _keyNormalizer;

        public void SetKeyNormalizer(Func<string, string> keyNormalizer)
        {
            _keyNormalizer = keyNormalizer;
            NormalizeExistingEntries();
        }

        public int Get(string key)
        {
            key = NormalizeKey(key);
            int total = 0;
            foreach (var e in entries)
                if (NormalizeKey(e.key) == key) total += e.count;
            return total;
        }

        public bool HasEnough(string key, int amount) => Get(key) >= amount;

        public void Add(string key, int amount)
        {
            if (amount <= 0) return;
            key = NormalizeKey(key);
            int i = IndexOf(key);
            if (i < 0) entries.Add(new Entry { key = key, count = amount });
            else entries[i] = new Entry { key = key, count = entries[i].count + amount };
            OnChanged?.Invoke();
        }

        public bool Remove(string key, int amount)
        {
            key = NormalizeKey(key);
            if (!HasEnough(key, amount)) return false;
            int i = IndexOf(key);
            entries[i] = new Entry { key = key, count = entries[i].count - amount };
            OnChanged?.Invoke();
            return true;
        }

        private int IndexOf(string key)
        {
            key = NormalizeKey(key);
            for (int i = 0; i < entries.Count; i++)
                if (NormalizeKey(entries[i].key) == key) return i;
            return -1;
        }

        /// <summary>转成后端使用的字典结构。</summary>
        public Dictionary<string, int> ToDict()
        {
            var d = new Dictionary<string, int>();
            foreach (var e in entries)
            {
                string key = NormalizeKey(e.key);
                d[key] = d.TryGetValue(key, out int current) ? current + e.count : e.count;
            }
            return d;
        }

        public void FromDict(Dictionary<string, int> d)
        {
            entries.Clear();
            if (d != null)
            {
                foreach (var kv in d) AddOrMergeEntry(NormalizeKey(kv.Key), kv.Value);
            }
            OnChanged?.Invoke();
        }

        private string NormalizeKey(string key) => _keyNormalizer != null ? _keyNormalizer(key) : key;

        private void NormalizeExistingEntries()
        {
            if (entries == null)
            {
                entries = new List<Entry>();
                return;
            }

            var existing = new List<Entry>(entries);
            entries.Clear();
            foreach (var entry in existing) AddOrMergeEntry(NormalizeKey(entry.key), entry.count);
            OnChanged?.Invoke();
        }

        private void AddOrMergeEntry(string key, int count)
        {
            int index = IndexOf(key);
            if (index < 0) entries.Add(new Entry { key = key, count = count });
            else entries[index] = new Entry { key = key, count = entries[index].count + count };
        }

        /// <summary>清空全部条目。</summary>
        public void Clear()
        {
            entries.Clear();
            OnChanged?.Invoke();
        }
    }
}
