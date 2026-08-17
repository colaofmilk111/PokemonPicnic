using UnityEngine;
using UnityEngine.UI;
using PokemonPicnic.Core;
using PokemonPicnic.Data;

namespace PokemonPicnic.UI
{
    /// <summary>背包：食材 / 树果 双 tab，点 tab 切换。全屏背景点外关闭。OnStateChanged 刷新。</summary>
    public class InventoryPanel : MonoBehaviour
    {
        [SerializeField] private Transform gridContent;
        [SerializeField] private Button tabIngredients;
        [SerializeField] private Button tabBerries;

        private Font _font;
        private int _tab; // 0=食材, 1=树果
        private const float ItemIconSize = 28f;

        private void Awake()
        {
            _font = UiDefaults.GetDefaultFont();
            UiDefaults.StyleBackdrop(gameObject);
            var inner = transform.Find("InvInner");
            if (inner != null) UiDefaults.StylePanel(inner.gameObject);
            UiDefaults.ApplyThemeToHierarchy(transform);
            var backdrop = GetComponent<Button>();
            if (backdrop != null) backdrop.onClick.AddListener(() => gameObject.SetActive(false));
            if (tabIngredients != null) tabIngredients.onClick.AddListener(() => SwitchTab(0));
            if (tabBerries != null) tabBerries.onClick.AddListener(() => SwitchTab(1));
        }

        private void OnEnable()
        {
            _tab = 0;
            if (GameManager.Instance != null) GameManager.Instance.OnStateChanged += Refresh;
            Refresh();
            HighlightTab();
        }

        private void OnDisable()
        {
            if (GameManager.Instance != null) GameManager.Instance.OnStateChanged -= Refresh;
        }

        private void SwitchTab(int t)
        {
            _tab = t;
            Refresh();
            HighlightTab();
        }

        private void HighlightTab()
        {
            UiDefaults.StyleTabButton(tabIngredients, _tab == 0);
            UiDefaults.StyleTabButton(tabBerries, _tab == 1);
        }

        private void Refresh()
        {
            if (gridContent == null) return;
            for (int i = gridContent.childCount - 1; i >= 0; i--) Destroy(gridContent.GetChild(i).gameObject);
            var gm = GameManager.Instance;
            if (gm == null) return;
            var entries = _tab == 0 ? gm.Ingredients.entries : gm.DisplayBerryEntries;
            bool hasEntries = false;
            foreach (var e in entries)
            {
                if (!ShouldDisplayEntry(_tab, e.count)) continue;
                hasEntries = true;
                var go = new GameObject(e.key, typeof(RectTransform), typeof(Image));
                go.transform.SetParent(gridContent, false);
                UiDefaults.StyleCard(go);
                var textObject = new GameObject("Text", typeof(RectTransform), typeof(Text));
                textObject.transform.SetParent(go.transform, false);
                var textRt = textObject.GetComponent<RectTransform>();
                textRt.anchorMin = Vector2.zero;
                textRt.anchorMax = Vector2.one;
                textRt.offsetMin = new Vector2(6f, 2f);
                textRt.offsetMax = new Vector2(-6f, -2f);
                var tx = textObject.GetComponent<Text>();
                tx.text = $"{e.key} ×{e.count}";
                tx.font = _font; tx.fontSize = 14; tx.alignment = TextAnchor.MiddleCenter;
                tx.color = UiDefaults.PrimaryTextColor;
                tx.raycastTarget = false;
                AddItemIcon(go.transform, tx, e.key, _tab);
            }
            if (!hasEntries)
            {
                var empty = new GameObject("Empty", typeof(RectTransform), typeof(Text));
                empty.transform.SetParent(gridContent, false);
                var text = empty.GetComponent<Text>();
                text.text = _tab == 0 ? "暂无食材" : "暂无树果";
                text.font = _font;
                text.fontSize = 14;
                text.color = UiDefaults.SecondaryTextColor;
                text.alignment = TextAnchor.MiddleCenter;
                text.raycastTarget = false;
            }
        }

        private static bool ShouldDisplayEntry(int tab, int count)
        {
            return tab != 0 || count > 0;
        }

        private static void AddItemIcon(Transform parent, Text label, string itemKey, int tab)
        {
            var iconObject = new GameObject("ItemIcon", typeof(RectTransform), typeof(Image));
            iconObject.transform.SetParent(parent, false);
            var icon = iconObject.GetComponent<Image>();
            icon.sprite = ResolveItemIcon(tab, itemKey);
            icon.enabled = icon.sprite != null;
            icon.preserveAspect = true;
            icon.raycastTarget = false;

            var iconRect = iconObject.GetComponent<RectTransform>();
            iconRect.anchorMin = new Vector2(0f, 0.5f);
            iconRect.anchorMax = new Vector2(0f, 0.5f);
            iconRect.pivot = new Vector2(0.5f, 0.5f);
            iconRect.sizeDelta = new Vector2(ItemIconSize, ItemIconSize);
            iconRect.anchoredPosition = new Vector2(6f + ItemIconSize * 0.5f, 0f);

            if (label == null) return;
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 10;
            label.resizeTextMaxSize = label.fontSize;
            var offset = label.rectTransform.offsetMin;
            offset.x = Mathf.Max(offset.x, 10f + ItemIconSize);
            label.rectTransform.offsetMin = offset;
        }

        private static Sprite ResolveItemIcon(int tab, string itemKey)
        {
            return tab == 0
                ? IngredientIconCatalog.Get(itemKey)
                : BerryIconCatalog.Get(itemKey);
        }
    }
}
