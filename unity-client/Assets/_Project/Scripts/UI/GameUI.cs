using System.Collections.Generic;
using PokemonPicnic.Core;
using PokemonPicnic.Economy;
using PokemonPicnic.Gameplay;
using UnityEngine;
using UnityEngine.UI;

namespace PokemonPicnic.UI
{
    /// <summary>Main HUD: coins/status plus quick access to inventory and Pokemon panels.</summary>
    public class GameUI : MonoBehaviour
    {
        [Header("State")]
        [SerializeField] private Text coinsText;
        [SerializeField] private Text statusText;
        [SerializeField] private Text serviceStatsText;
        [SerializeField] private CustomerManager customerManager;
        [SerializeField] private KitchenManager kitchenManager;

        [Header("Inventory")]
        [SerializeField] private Button inventoryButton;
        [SerializeField] private GameObject inventoryRoot;

        [Header("Pokemon")]
        [SerializeField] private Button pokemonButton;
        [SerializeField] private GameObject pokemonRoot;

        [Header("Business Log")]
        [SerializeField] private Button businessLogButton;
        [SerializeField] private GameObject businessLogRoot;

        private bool _buttonsWired;
        private Font _font;
        private DefaultControls.Resources _res;
        private Image _hudBackground;

        private void OnEnable()
        {
            if (GameManager.Instance != null) GameManager.Instance.OnStateChanged += Refresh;
            if (customerManager == null) customerManager = FindObjectOfType<CustomerManager>();
            if (kitchenManager == null) kitchenManager = FindObjectOfType<KitchenManager>();
            if (customerManager != null) customerManager.OnCustomersChanged += Refresh;
            if (kitchenManager != null) kitchenManager.OnKitchenChanged += Refresh;
            EnsureServiceStatsUi();
            EnsurePokemonUi();
            EnsureBusinessLogUi();
            EnsureHudFrames();
            NormalizeHudLayout();
            UiDefaults.ApplyThemeToHierarchy(transform);
            WireButtons();
            Refresh();
        }

        private void OnDisable()
        {
            if (GameManager.Instance != null) GameManager.Instance.OnStateChanged -= Refresh;
            if (customerManager != null) customerManager.OnCustomersChanged -= Refresh;
            if (kitchenManager != null) kitchenManager.OnKitchenChanged -= Refresh;
            UnwireButtons();
        }

        private void Update()
        {
            RefreshServiceStats();
        }

        private void Refresh()
        {
            var gm = GameManager.Instance;
            if (gm == null) return;
            if (coinsText != null) coinsText.text = $"\u91d1\u5e01 {gm.Wallet.coins}";
            RefreshServiceStats();
        }

        public void SetStatus(string msg)
        {
            if (statusText != null) statusText.text = msg;
        }

        private void WireButtons()
        {
            if (_buttonsWired) return;
            if (inventoryButton != null) inventoryButton.onClick.AddListener(ToggleInventory);
            if (pokemonButton != null) pokemonButton.onClick.AddListener(TogglePokemon);
            if (businessLogButton != null) businessLogButton.onClick.AddListener(ToggleBusinessLog);
            _buttonsWired = true;
        }

        private void UnwireButtons()
        {
            if (!_buttonsWired) return;
            if (inventoryButton != null) inventoryButton.onClick.RemoveListener(ToggleInventory);
            if (pokemonButton != null) pokemonButton.onClick.RemoveListener(TogglePokemon);
            if (businessLogButton != null) businessLogButton.onClick.RemoveListener(ToggleBusinessLog);
            _buttonsWired = false;
        }

        private void ToggleInventory()
        {
            if (inventoryRoot != null) inventoryRoot.SetActive(!inventoryRoot.activeSelf);
        }

        private void TogglePokemon()
        {
            if (pokemonRoot != null) pokemonRoot.SetActive(!pokemonRoot.activeSelf);
        }

        private void ToggleBusinessLog()
        {
            if (businessLogRoot != null) businessLogRoot.SetActive(!businessLogRoot.activeSelf);
        }

        private void EnsurePokemonUi()
        {
            if (pokemonButton == null) pokemonButton = FindButtonByText(transform, "\u4f19\u4f34");
            if (pokemonButton == null) pokemonButton = CreateHudButton("PokemonButton", "\u4f19\u4f34", new Vector2(10f, -90f));

            var gameRoot = transform.parent as RectTransform;
            if (pokemonRoot == null && gameRoot != null)
            {
                var existing = gameRoot.Find("PokemonPanel");
                if (existing != null) pokemonRoot = existing.gameObject;
            }
            if (pokemonRoot == null && gameRoot != null)
            {
                pokemonRoot = CreatePokemonPanel(gameRoot);
            }
        }

        private void EnsureBusinessLogUi()
        {
            if (businessLogButton == null) businessLogButton = FindButtonByText(transform, "\u8425\u4e1a\u65e5\u5fd7");
            if (businessLogButton == null) businessLogButton = CreateHudButton("BusinessLogButton", "\u8425\u4e1a\u65e5\u5fd7", new Vector2(380f, -90f));

            var gameRoot = transform.parent as RectTransform;
            if (businessLogRoot == null && gameRoot != null)
            {
                var existing = gameRoot.Find("BusinessLogPanel");
                if (existing != null) businessLogRoot = existing.gameObject;
            }
            if (businessLogRoot == null && gameRoot != null)
                businessLogRoot = CreateBusinessLogPanel(gameRoot);
            else
                ConfigureBusinessLogPanel(businessLogRoot);
        }

        private void EnsureServiceStatsUi()
        {
            if (serviceStatsText != null) return;
            var existing = transform.Find("ServiceStatsText");
            if (existing != null) serviceStatsText = existing.GetComponent<Text>();
            if (serviceStatsText != null) return;
            serviceStatsText = CreateText(transform, "ServiceStatsText", "", 15, TextAnchor.UpperLeft);
            var rt = serviceStatsText.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(10f, -136f);
            rt.sizeDelta = new Vector2(460f, 132f);
        }

        private void RefreshServiceStats()
        {
            if (serviceStatsText == null) return;
            if (customerManager == null) customerManager = FindObjectOfType<CustomerManager>();
            if (kitchenManager == null) kitchenManager = FindObjectOfType<KitchenManager>();
            var gm = GameManager.Instance;
            if (gm == null || customerManager == null)
            {
                serviceStatsText.text = "";
                return;
            }

            int waiting = 0, cooking = 0, ready = 0, serving = 0, eating = 0, paid = 0, clearing = 0, urgent = 0;
            foreach (var c in customerManager.Customers)
            {
                switch (c.ServiceState)
                {
                    case CustomerServiceState.Waiting: waiting++; break;
                    case CustomerServiceState.Cooking: cooking++; break;
                    case CustomerServiceState.ReadyToServe: ready++; break;
                    case CustomerServiceState.Serving: serving++; break;
                    case CustomerServiceState.Eating: eating++; break;
                    case CustomerServiceState.PaidWaitingClear: paid++; break;
                    case CustomerServiceState.Clearing: clearing++; break;
                }
                if (c.ServiceState == CustomerServiceState.Waiting && c.Patience <= 5f) urgent++;
            }

            int chefTotal = kitchenManager != null ? kitchenManager.CountWorkersByRole(gm, "chef") : 0;
            int chefIdle = kitchenManager != null ? kitchenManager.CountIdleWorkersByRole(gm, "chef") : 0;
            int waiterTotal = kitchenManager != null ? kitchenManager.CountWorkersByRole(gm, "waiter") : 0;
            int waiterIdle = kitchenManager != null ? kitchenManager.CountIdleWorkersByRole(gm, "waiter") : 0;
            int autoTotal = kitchenManager != null ? kitchenManager.AutoKitchenTotalSlots : 0;
            int autoBusy = kitchenManager != null ? kitchenManager.AutoKitchenBusySlots : 0;
            string bottleneck = BuildHudBottleneck(waiting, ready, eating, paid, urgent, chefTotal, waiterTotal, autoTotal);
            string taskLine = kitchenManager != null && kitchenManager.ActiveTaskCount > 0 ? $"任务 {kitchenManager.ActiveTaskCount}" : "任务 0";
            string autoLine = autoTotal > 0 ? $"  自动厨房 {autoBusy}/{autoTotal} 忙碌" : "";
            string syncLine = !string.IsNullOrEmpty(gm.BusinessSyncStatus) ? $"\n同步：{gm.BusinessSyncStatus}" : "";
            serviceStatsText.text =
                $"经营：等{waiting} 制{cooking} 待送{ready} 送{serving} 吃{eating} 待清{paid} 清{clearing}\n" +
                $"员工：厨师 {chefIdle}/{chefTotal} 空闲  服务生 {waiterIdle}/{waiterTotal} 空闲  {taskLine}{autoLine}\n" +
                bottleneck +
                syncLine;
        }

        private string BuildHudBottleneck(int waiting, int ready, int eating, int paid, int urgent, int chefTotal, int waiterTotal, int autoKitchenTotal)
        {
            if (kitchenManager != null && !string.IsNullOrEmpty(kitchenManager.CurrentBottleneckText))
                return $"瓶颈：{kitchenManager.CurrentBottleneckText}";
            if (customerManager != null && customerManager.Customers.Count >= customerManager.SeatCount && (eating > 0 || paid > 0))
                return eating > 0 ? "瓶颈：顾客就餐占座，新顾客无法入座" : "瓶颈：餐位未清理，新顾客无法入座";
            if (waiting > 0 && chefTotal <= 0 && autoKitchenTotal <= 0)
                return "瓶颈：没有厨师或自动厨房";
            if ((ready > 0 || paid > 0) && waiterTotal <= 0)
                return "瓶颈：没有服务生";
            if (urgent > 0)
                return $"提醒：{urgent} 位顾客即将离开";
            return "瓶颈：暂无";
        }

        private static Button FindButtonByText(Transform root, string text)
        {
            foreach (var button in root.GetComponentsInChildren<Button>(true))
            {
                var label = button.GetComponentInChildren<Text>(true);
                if (label != null && label.text == text) return button;
            }
            return null;
        }

        private Button CreateHudButton(string name, string label, Vector2 anchoredPosition)
        {
            var go = DefaultControls.CreateButton(ResourcesForUi());
            go.name = name;
            go.transform.SetParent(transform, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = anchoredPosition;
            rt.sizeDelta = new Vector2(360f, 40f);
            var text = go.GetComponentInChildren<Text>();
            if (text != null)
            {
                text.text = label;
                text.font = FontForUi();
                text.fontSize = 22;
            }
            var button = go.GetComponent<Button>();
            UiDefaults.StyleButton(button);
            return button;
        }

        private void EnsureHudFrames()
        {
            var hudFrame = transform.Find("HudInfoPanel");
            if (hudFrame == null)
            {
                var go = new GameObject("HudInfoPanel", typeof(RectTransform), typeof(Image));
                go.transform.SetParent(transform, false);
                go.transform.SetAsFirstSibling();
                hudFrame = go.transform;
            }
            _hudBackground = hudFrame.GetComponent<Image>();
            _hudBackground.color = UiDefaults.PanelColor;
            _hudBackground.raycastTarget = false;
            var hudRt = hudFrame as RectTransform;
            hudRt.anchorMin = hudRt.anchorMax = new Vector2(0f, 1f);
            hudRt.pivot = new Vector2(0f, 1f);
            hudRt.anchoredPosition = new Vector2(8f, -8f);
            hudRt.sizeDelta = new Vector2(468f, 224f);

            var statusFrame = transform.Find("HudStatusPanel");
            if (statusFrame != null) statusFrame.gameObject.SetActive(false);
            if (statusText != null)
            {
                statusText.text = "";
                statusText.gameObject.SetActive(false);
            }
        }

        private void NormalizeHudLayout()
        {
            PlaceHudText(coinsText, new Vector2(16f, -14f), new Vector2(438f, 32f), 22);
            PlaceHudButton(inventoryButton, new Vector2(14f, -52f));
            PlaceHudButton(pokemonButton, new Vector2(132f, -52f));
            PlaceHudButton(businessLogButton, new Vector2(250f, -52f));
            PlaceHudText(serviceStatsText, new Vector2(16f, -96f), new Vector2(438f, 116f), 14);
        }

        private static void PlaceHudButton(Button button, Vector2 position)
        {
            if (button == null) return;
            var rt = button.transform as RectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = position;
            rt.sizeDelta = new Vector2(110f, 34f);
            var label = button.GetComponentInChildren<Text>();
            if (label != null) label.fontSize = 15;
            UiDefaults.StyleButton(button);
        }

        private static void PlaceHudText(Text text, Vector2 position, Vector2 size, int fontSize)
        {
            if (text == null) return;
            var rt = text.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = position;
            rt.sizeDelta = size;
            text.fontSize = fontSize;
            UiDefaults.StyleText(text);
        }

        private GameObject CreatePokemonPanel(Transform parent)
        {
            var root = DefaultControls.CreateImage(ResourcesForUi());
            root.name = "PokemonPanel";
            root.transform.SetParent(parent, false);
            Stretch(root.GetComponent<RectTransform>());
            UiDefaults.StyleBackdrop(root);
            var backdrop = root.AddComponent<Button>();
            backdrop.transition = Selectable.Transition.None;
            backdrop.onClick.AddListener(() => root.SetActive(false));

            var inner = DefaultControls.CreatePanel(ResourcesForUi());
            inner.name = "PokemonInner";
            inner.transform.SetParent(root.transform, false);
            UiDefaults.StylePanel(inner);
            var innerRt = inner.GetComponent<RectTransform>();
            innerRt.anchorMin = innerRt.anchorMax = new Vector2(0.5f, 0.5f);
            innerRt.pivot = new Vector2(0.5f, 0.5f);
            innerRt.sizeDelta = new Vector2(1040f, 680f);
            innerRt.anchoredPosition = Vector2.zero;

            var layout = inner.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 6f;
            layout.padding = new RectOffset(10, 10, 10, 10);
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            inner.AddComponent<ClickAbsorber>();

            CreateText(inner.transform, "PokemonTitle", "\u4f19\u4f34", 22, TextAnchor.UpperCenter);
            var content = CreateScrollList(inner.transform);
            var panel = root.AddComponent<PokemonPanel>();
            panel.Configure(content, FindObjectOfType<CustomerManager>());

            root.SetActive(false);
            return root;
        }

        private GameObject CreateBusinessLogPanel(Transform parent)
        {
            var root = DefaultControls.CreateImage(ResourcesForUi());
            root.name = "BusinessLogPanel";
            root.transform.SetParent(parent, false);
            Stretch(root.GetComponent<RectTransform>());
            UiDefaults.StyleBackdrop(root);
            var backdrop = root.AddComponent<Button>();
            backdrop.transition = Selectable.Transition.None;
            backdrop.onClick.AddListener(() => root.SetActive(false));

            var inner = DefaultControls.CreatePanel(ResourcesForUi());
            inner.name = "BusinessLogInner";
            inner.transform.SetParent(root.transform, false);
            UiDefaults.StylePanel(inner);
            var innerRt = inner.GetComponent<RectTransform>();
            innerRt.anchorMin = innerRt.anchorMax = new Vector2(0.5f, 0.5f);
            innerRt.pivot = new Vector2(0.5f, 0.5f);
            innerRt.sizeDelta = new Vector2(660f, 560f);
            innerRt.anchoredPosition = Vector2.zero;

            var layout = inner.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 6f;
            layout.padding = new RectOffset(10, 10, 10, 10);
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            inner.AddComponent<ClickAbsorber>();

            CreateText(inner.transform, "BusinessLogTitle", "\u8425\u4e1a\u65e5\u5fd7", 22, TextAnchor.UpperCenter);
            var tabs = CreateBusinessLogTabsRoot(inner.transform);
            var content = CreateScrollList(inner.transform);
            var panel = root.AddComponent<BusinessLogPanel>();
            panel.Configure(content, tabs);

            root.SetActive(false);
            return root;
        }

        private void ConfigureBusinessLogPanel(GameObject root)
        {
            if (root == null) return;
            var panel = root.GetComponent<BusinessLogPanel>();
            if (panel == null) panel = root.AddComponent<BusinessLogPanel>();

            Transform inner = root.transform.Find("BusinessLogInner");
            if (inner == null) inner = root.transform;

            Transform tabs = inner.Find("BusinessLogTabs");
            if (tabs == null)
            {
                tabs = CreateBusinessLogTabsRoot(inner);
                tabs.SetSiblingIndex(Mathf.Min(1, tabs.GetSiblingIndex()));
            }

            Transform content = null;
            var scrolls = root.GetComponentsInChildren<ScrollRect>(true);
            if (scrolls != null && scrolls.Length > 0 && scrolls[0].content != null)
                content = scrolls[0].content.transform;
            if (content == null)
                content = CreateScrollList(inner);

            panel.Configure(content, tabs);
        }

        private Transform CreateBusinessLogTabsRoot(Transform parent)
        {
            var tabs = new GameObject("BusinessLogTabs", typeof(RectTransform), typeof(LayoutElement));
            tabs.transform.SetParent(parent, false);
            var le = tabs.GetComponent<LayoutElement>();
            le.minHeight = 40f;
            le.preferredHeight = 40f;
            le.flexibleWidth = 1f;
            return tabs.transform;
        }

        private Transform CreateScrollGrid(Transform parent, float cellW, float cellH, float sx, float sy)
        {
            var scroll = new GameObject("Scroll", typeof(RectTransform), typeof(ScrollRect), typeof(Image));
            scroll.transform.SetParent(parent, false);
            var sr = scroll.GetComponent<ScrollRect>();
            sr.horizontal = false;
            sr.vertical = true;
            var scrollLayout = scroll.AddComponent<LayoutElement>();
            scrollLayout.flexibleWidth = 1;
            scrollLayout.flexibleHeight = 1;
            scroll.GetComponent<Image>().color = UiDefaults.ScrollColor;

            var viewport = new GameObject("Viewport", typeof(RectTransform), typeof(Image), typeof(Mask));
            viewport.transform.SetParent(scroll.transform, false);
            var viewportRt = viewport.GetComponent<RectTransform>();
            Stretch(viewportRt);
            viewport.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.01f);
            viewport.GetComponent<Mask>().showMaskGraphic = false;
            sr.viewport = viewportRt;

            var content = new GameObject("Content", typeof(RectTransform), typeof(GridLayoutGroup), typeof(ContentSizeFitter));
            content.transform.SetParent(viewport.transform, false);
            var contentRt = content.GetComponent<RectTransform>();
            contentRt.anchorMin = new Vector2(0f, 1f);
            contentRt.anchorMax = Vector2.one;
            contentRt.pivot = new Vector2(0.5f, 1f);
            var grid = content.GetComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(cellW, cellH);
            grid.spacing = new Vector2(sx, sy);
            grid.childAlignment = TextAnchor.UpperCenter;
            content.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            sr.content = contentRt;
            return content.transform;
        }

        private Transform CreateScrollList(Transform parent)
        {
            var scroll = new GameObject("Scroll", typeof(RectTransform), typeof(ScrollRect), typeof(Image));
            scroll.transform.SetParent(parent, false);
            var sr = scroll.GetComponent<ScrollRect>();
            sr.horizontal = false;
            sr.vertical = true;
            var scrollLayout = scroll.AddComponent<LayoutElement>();
            scrollLayout.flexibleWidth = 1;
            scrollLayout.flexibleHeight = 1;
            scroll.GetComponent<Image>().color = UiDefaults.ScrollColor;

            var viewport = new GameObject("Viewport", typeof(RectTransform), typeof(Image), typeof(Mask));
            viewport.transform.SetParent(scroll.transform, false);
            var viewportRt = viewport.GetComponent<RectTransform>();
            Stretch(viewportRt);
            viewport.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.01f);
            viewport.GetComponent<Mask>().showMaskGraphic = false;
            sr.viewport = viewportRt;

            var content = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            content.transform.SetParent(viewport.transform, false);
            var contentRt = content.GetComponent<RectTransform>();
            contentRt.anchorMin = new Vector2(0f, 1f);
            contentRt.anchorMax = Vector2.one;
            contentRt.pivot = new Vector2(0.5f, 1f);
            contentRt.offsetMin = Vector2.zero;
            contentRt.offsetMax = Vector2.zero;
            var layout = content.GetComponent<VerticalLayoutGroup>();
            layout.spacing = 6f;
            layout.childControlWidth = true;
            layout.childForceExpandWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandHeight = false;
            content.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            sr.content = contentRt;
            return content.transform;
        }

        private Text CreateText(Transform parent, string name, string text, int size, TextAnchor alignment)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var t = go.GetComponent<Text>();
            t.text = text;
            t.font = FontForUi();
            t.fontSize = size;
            t.alignment = alignment;
            t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiDefaults.StyleText(t);
            var layout = go.AddComponent<LayoutElement>();
            layout.minHeight = 40f;
            return t;
        }

        private static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        private Font FontForUi()
        {
            if (_font == null)
                _font = UiDefaults.GetDefaultFont();
            return _font;
        }

        private DefaultControls.Resources ResourcesForUi()
        {
            if (_res.standard != null) return _res;
            _res = UiDefaults.CreateDefaultControlsResources();
            return _res;
        }

        private static string Sum(Inventory inv) =>
            inv.entries.Count == 0 ? "-" : string.Join(" ", Each(inv));

        private static IEnumerable<string> Each(Inventory inv)
        {
            foreach (var e in inv.entries) yield return $"{e.key}x{e.count}";
        }
    }
}
