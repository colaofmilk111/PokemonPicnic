using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using PokemonPicnic.Gameplay;
using PokemonPicnic.Core;
using PokemonPicnic.Online;

namespace PokemonPicnic.UI
{
    /// <summary>
    /// 顾客列表面板（P2 渲染占位）：列出当前入座顾客的 座位/想吃菜/耐心。
    /// 通过接线引用 CustomerManager（都在 GameRoot 下，登录后一起激活）。
    /// 顾客增删时重建卡片；耐心每帧轮询刷新。空间吧台视觉留到 P6。
    /// </summary>
    public class CustomerPanel : MonoBehaviour
    {
        [SerializeField] private CustomerManager customerManager;
        [SerializeField] private KitchenManager kitchenManager;
        [Tooltip("卡片容器（带 VerticalLayoutGroup）")]
        [SerializeField] private Transform cardContainer;
        [SerializeField] private Vector2 panelSize = new Vector2(280f, 500f);

        private readonly List<GameObject> _cards = new();
        private readonly List<Text> _cardTexts = new();
        private Font _font;

        private void Awake()
        {
            _font = UiDefaults.GetDefaultFont();
            UiDefaults.StylePanel(gameObject);
            UiDefaults.ApplyThemeToHierarchy(transform);
            EnsureFixedScrollableLayout();
        }

        private void OnEnable()
        {
            if (kitchenManager == null) kitchenManager = FindObjectOfType<KitchenManager>();
            EnsureFixedScrollableLayout();
            if (customerManager != null) customerManager.OnCustomersChanged += Rebuild;
            if (kitchenManager != null) kitchenManager.OnKitchenChanged += Rebuild;
            if (GameManager.Instance != null) GameManager.Instance.OnStateChanged += Rebuild;
            Rebuild();
        }

        private void OnDisable()
        {
            if (customerManager != null) customerManager.OnCustomersChanged -= Rebuild;
            if (kitchenManager != null) kitchenManager.OnKitchenChanged -= Rebuild;
            if (GameManager.Instance != null) GameManager.Instance.OnStateChanged -= Rebuild;
        }

        private void Rebuild()
        {
            foreach (var c in _cards) if (c != null) Destroy(c);
            _cards.Clear();
            _cardTexts.Clear();
            if (customerManager == null) return;
            if (cardContainer == null) cardContainer = transform;
            foreach (var cust in customerManager.Customers) AddCard(false);
            foreach (var order in DeliveryOrdersToShow()) AddCard(true);
        }

        private void AddCard(bool delivery)
        {
            var card = MakeCard(delivery);
            _cards.Add(card);
            _cardTexts.Add(card != null ? card.GetComponentInChildren<Text>() : null);
        }

        private GameObject MakeCard(bool delivery)
        {
            var go = new GameObject(delivery ? "DeliveryCard" : "CustomerCard", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(cardContainer, false);
            UiDefaults.StyleCard(go, delivery);
            var textObject = new GameObject("Text", typeof(RectTransform), typeof(Text));
            textObject.transform.SetParent(go.transform, false);
            var textRt = textObject.GetComponent<RectTransform>();
            textRt.anchorMin = Vector2.zero;
            textRt.anchorMax = Vector2.one;
            textRt.offsetMin = new Vector2(10f, 8f);
            textRt.offsetMax = new Vector2(-10f, -8f);
            var t = textObject.GetComponent<Text>();
            t.font = _font; t.fontSize = 16; t.alignment = TextAnchor.UpperLeft;
            t.color = UiDefaults.PrimaryTextColor;
            t.raycastTarget = false; t.horizontalOverflow = HorizontalWrapMode.Wrap;
            var le = go.AddComponent<LayoutElement>(); le.preferredHeight = 150f;
            return go;
        }

        private void EnsureFixedScrollableLayout()
        {
            var root = transform as RectTransform;
            if (root == null) return;

            root.anchorMin = root.anchorMax = new Vector2(1f, 0.5f);
            root.pivot = new Vector2(1f, 0.5f);
            root.anchoredPosition = new Vector2(-10f, 0f);
            root.sizeDelta = panelSize;

            var fitter = GetComponent<ContentSizeFitter>();
            if (fitter != null)
            {
                fitter.enabled = false;
                Destroy(fitter);
            }

            var layout = GetComponent<VerticalLayoutGroup>() ?? gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(8, 8, 8, 8);
            layout.spacing = 6f;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            EnsureTitleHeight();
            UiDefaults.StylePanel(gameObject);
            foreach (var title in GetComponentsInChildren<Text>(true))
            {
                if (title.transform.parent == transform) UiDefaults.StyleText(title);
            }

            var scroll = GetComponentInChildren<ScrollRect>(true);
            if (scroll == null)
            {
                scroll = CreateScrollWindow();
            }
            ConfigureScroll(scroll);
            UiDefaults.StyleScrollRect(scroll);
        }

        private void EnsureTitleHeight()
        {
            foreach (Transform child in transform)
            {
                if (child == null || child.GetComponent<Text>() == null) continue;
                var le = child.GetComponent<LayoutElement>() ?? child.gameObject.AddComponent<LayoutElement>();
                le.minHeight = 28f;
                le.preferredHeight = 28f;
                le.flexibleHeight = 0f;
                return;
            }
        }

        private ScrollRect CreateScrollWindow()
        {
            var scrollObj = new GameObject("CustomerScroll", typeof(RectTransform), typeof(ScrollRect), typeof(Image), typeof(LayoutElement));
            scrollObj.transform.SetParent(transform, false);
            var scroll = scrollObj.GetComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.inertia = true;
            scrollObj.GetComponent<Image>().color = UiDefaults.ScrollColor;

            var viewport = new GameObject("Viewport", typeof(RectTransform), typeof(Image), typeof(Mask));
            viewport.transform.SetParent(scrollObj.transform, false);
            var viewportRt = viewport.GetComponent<RectTransform>();
            Stretch(viewportRt);
            viewport.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.01f);
            viewport.GetComponent<Mask>().showMaskGraphic = false;
            scroll.viewport = viewportRt;

            if (cardContainer == null)
            {
                var content = new GameObject("Cards", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
                content.transform.SetParent(viewport.transform, false);
                cardContainer = content.transform;
            }
            else
            {
                cardContainer.SetParent(viewport.transform, false);
            }

            scroll.content = cardContainer as RectTransform;
            return scroll;
        }

        private void ConfigureScroll(ScrollRect scroll)
        {
            if (scroll == null) return;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;

            var scrollRt = scroll.transform as RectTransform;
            if (scrollRt != null) Stretch(scrollRt);
            var le = scroll.GetComponent<LayoutElement>() ?? scroll.gameObject.AddComponent<LayoutElement>();
            le.flexibleWidth = 1f;
            le.flexibleHeight = 1f;

            if (scroll.viewport == null)
            {
                var viewport = new GameObject("Viewport", typeof(RectTransform), typeof(Image), typeof(Mask));
                viewport.transform.SetParent(scroll.transform, false);
                var viewportRt = viewport.GetComponent<RectTransform>();
                Stretch(viewportRt);
                viewport.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.01f);
                viewport.GetComponent<Mask>().showMaskGraphic = false;
                scroll.viewport = viewportRt;
            }

            if (cardContainer == null && scroll.content != null)
                cardContainer = scroll.content.transform;
            if (cardContainer == null)
            {
                var content = new GameObject("Cards", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
                content.transform.SetParent(scroll.viewport, false);
                cardContainer = content.transform;
            }
            else if (cardContainer.parent != scroll.viewport)
            {
                cardContainer.SetParent(scroll.viewport, false);
            }

            var contentRt = cardContainer as RectTransform;
            if (contentRt != null)
            {
                contentRt.anchorMin = new Vector2(0f, 1f);
                contentRt.anchorMax = new Vector2(1f, 1f);
                contentRt.pivot = new Vector2(0.5f, 1f);
                contentRt.anchoredPosition = Vector2.zero;
                contentRt.sizeDelta = new Vector2(0f, contentRt.sizeDelta.y);
                scroll.content = contentRt;
            }

            var cardsLayout = cardContainer.GetComponent<VerticalLayoutGroup>() ?? cardContainer.gameObject.AddComponent<VerticalLayoutGroup>();
            cardsLayout.spacing = 6f;
            cardsLayout.childControlWidth = true;
            cardsLayout.childControlHeight = true;
            cardsLayout.childForceExpandWidth = true;
            cardsLayout.childForceExpandHeight = false;

            var cardsFitter = cardContainer.GetComponent<ContentSizeFitter>() ?? cardContainer.gameObject.AddComponent<ContentSizeFitter>();
            cardsFitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            cardsFitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
        }

        private static void Stretch(RectTransform rt)
        {
            if (rt == null) return;
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        private void Update()
        {
            if (customerManager == null) return;
            var list = customerManager.Customers;
            for (int i = 0; i < _cards.Count && i < list.Count; i++)
            {
                if (_cards[i] == null) continue;
                var cust = list[i];
                int patience = Mathf.Max(0, Mathf.CeilToInt(cust.Patience));
                int patiencePct = Mathf.Clamp(Mathf.RoundToInt(cust.PatienceRatio * 100f), 0, 100);
                string urgent = cust.ServiceState == CustomerServiceState.Waiting && cust.Patience <= 5f && !cust.FairyPatienceHeld ? "  即将离开" : "";
                string prepared = string.IsNullOrEmpty(cust.PreparedDishName) ? "" : $"\n已备：{cust.PreparedDishName}";
                string electric = cust.ElectricInstantCookApplied ? "\n羁绊：电系瞬间出餐" : "";
                string autoKitchen = cust.CookSource == "auto"
                    ? $"\n制作：自动厨房 #{cust.AutoKitchenSlotIndex + 1}"
                    : "";
                string mewtwo = cust.MewtwoCookBoostApplied || cust.MewtwoServeBoostApplied || cust.MewtwoClearBoostApplied
                    ? "\n羁绊：超梦员工加速"
                    : "";
                string articuno = GameManager.Instance?.BondModifiers?.articuno_best_rating == true
                    ? "\n羁绊：急冻鸟保持好评"
                    : "";
                string fairy = cust.FairyPatienceHeld ? "\n羁绊：妖精留住顾客" : "";
                string eating = cust.ServiceState == CustomerServiceState.Eating ? $"\n就餐剩余：{Mathf.CeilToInt(cust.EatingSecondsRemaining)}s" : "";
                string paid = string.IsNullOrEmpty(cust.PendingBerry) ? "" : $"\n餐位树果：{cust.PendingBerry}×{cust.PendingBerryQty}";
                var cardText = i < _cardTexts.Count ? _cardTexts[i] : null;
                if (cardText != null) cardText.text =
                    $"餐号#{i + 1}  座#{cust.SeatIndex}  {cust.DisplayName}\n状态：{cust.StatusText()}{urgent}\n想吃：{cust.WantsText()}{prepared}{autoKitchen}{electric}{mewtwo}{articuno}{fairy}{eating}{paid}\n耐心：{patience}s / {patiencePct}%";
            }
            var orders = DeliveryOrdersToShow();
            for (int i = 0; i < orders.Count; i++)
            {
                int cardIndex = list.Count + i;
                if (cardIndex >= _cards.Count || _cards[cardIndex] == null) break;
                var order = orders[i];
                string status = DeliveryOrderStatus(order);
                var cardText = cardIndex < _cardTexts.Count ? _cardTexts[cardIndex] : null;
                if (cardText != null) cardText.text =
                    $"外送#{order.order_id}\n状态：{status}\n触发：{FormatHour(order.trigger_game_hour)}\n奖励：{order.berry}×{order.berry_qty}\n来源：{(string.IsNullOrEmpty(order.source_bond) ? "飞行羁绊" : order.source_bond)}";
            }
        }

        private static List<BusinessDeliveryOrderDto> DeliveryOrdersToShow()
        {
            var result = new List<BusinessDeliveryOrderDto>();
            var gm = GameManager.Instance;
            var orders = gm?.CurrentBusinessSession?.snapshot?.delivery_orders;
            if (orders == null || orders.Length == 0) return result;
            foreach (var order in orders)
            {
                if (order == null || string.IsNullOrEmpty(order.order_id)) continue;
                if (!ShouldShowDeliveryOrder(gm, order)) continue;
                result.Add(order);
            }
            result.Sort((a, b) => a.trigger_game_hour.CompareTo(b.trigger_game_hour));
            return result;
        }

        private static bool ShouldShowDeliveryOrder(GameManager gm, BusinessDeliveryOrderDto order)
        {
            if (gm == null || order == null) return false;
            if (gm.BusinessLastConfirmedGameHour + 0.001f >= order.trigger_game_hour) return false;
            return gm.CurrentGameHour + 0.001f >= order.trigger_game_hour;
        }

        private static string DeliveryOrderStatus(BusinessDeliveryOrderDto order)
        {
            var gm = GameManager.Instance;
            if (gm == null || order == null) return "预计";
            if (gm.BusinessLastConfirmedGameHour + 0.001f >= order.trigger_game_hour) return "已确认";
            if (gm.CurrentGameHour + 0.001f >= order.trigger_game_hour) return "等待同步";
            return "预计";
        }

        private static string FormatHour(float hour)
        {
            int h = Mathf.FloorToInt(hour);
            int m = Mathf.Clamp(Mathf.RoundToInt((hour - h) * 60f), 0, 59);
            return $"{h:00}:{m:00}";
        }
    }
}
