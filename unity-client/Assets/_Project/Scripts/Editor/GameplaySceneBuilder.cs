using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using PokemonPicnic.Core;
using PokemonPicnic.Gameplay;
using PokemonPicnic.Online;
using PokemonPicnic.UI;

namespace PokemonPicnic.Editor
{
    /// <summary>
    /// 一键搭建「游戏主界面」地基（P0 门禁 + P1 一日循环）：
    /// GameRoot（由 GameFlow 门禁）内含 日夜遮罩 + HUD(币/食材/食物/树果/状态) + 一日循环(时钟/阶段/天 + 睡觉吧/开始营业)。
    /// 旧的「手动买/做/喂/卖」玩法已移除（与「管理向」设定不符）；餐位/顾客/员工管线在后续阶段接入。
    /// 菜单：PokemonPicnic → Create Gameplay Scene。
    /// </summary>
    public static class GameplaySceneBuilder
    {
        private const string MenuPath = "PokemonPicnic/Create Gameplay Scene";

        [MenuItem(MenuPath)]
        public static void Build()
        {
            var res = GetStandardResources();
            var font = GetDefaultFont();
            var canvas = FindOrCreateCanvas();
            EnsureEventSystem();

            // 游戏内容根（GameFlow 门禁对象：未登录整体隐藏）
            var gameRoot = new GameObject("GameRoot", typeof(RectTransform));
            gameRoot.transform.SetParent(canvas.transform, false);
            var grRt = gameRoot.GetComponent<RectTransform>();
            grRt.anchorMin = Vector2.zero; grRt.anchorMax = Vector2.one;
            grRt.offsetMin = Vector2.zero; grRt.offsetMax = Vector2.zero;

            // 日夜遮罩（GameRoot 第一个子物体 = 最底；占位，真光影后续配）
            var overlay = DefaultControls.CreateImage(res);
            overlay.name = "DayNightOverlay";
            overlay.transform.SetParent(gameRoot.transform, false);
            overlay.transform.SetAsFirstSibling();
            var ovRt = overlay.GetComponent<RectTransform>();
            ovRt.anchorMin = Vector2.zero; ovRt.anchorMax = Vector2.one;
            ovRt.offsetMin = Vector2.zero; ovRt.offsetMax = Vector2.zero;
            var ovImg = overlay.GetComponent<Image>();
            ovImg.color = new Color(0.04f, 0.06f, 0.18f, 0f);
            ovImg.raycastTarget = false;

            // HUD（左上：币/食材/食物/树果；左下：状态）
            var hud = new GameObject("HUD", typeof(RectTransform));
            hud.transform.SetParent(gameRoot.transform, false);
            Stretch(hud.GetComponent<RectTransform>());
            var gameUi = hud.AddComponent<GameUI>();
            var hudInfoPanel = new GameObject("HudInfoPanel", typeof(RectTransform), typeof(Image));
            hudInfoPanel.transform.SetParent(hud.transform, false);
            var hudInfoRt = hudInfoPanel.GetComponent<RectTransform>();
            hudInfoRt.anchorMin = hudInfoRt.anchorMax = new Vector2(0f, 1f);
            hudInfoRt.pivot = new Vector2(0f, 1f);
            hudInfoRt.anchoredPosition = new Vector2(8f, -8f);
            hudInfoRt.sizeDelta = new Vector2(468f, 224f);
            UiDefaults.StylePanel(hudInfoPanel);
            hudInfoPanel.GetComponent<Image>().raycastTarget = false;
            var coins = CreateText(hud.transform, "CoinsText", "💰 0", font, 26, TextAnchor.UpperLeft);
            var invBtn = MakeBtn(hud.transform, "背包", res, font);
            var pokemonBtn = MakeBtn(hud.transform, "伙伴", res, font);
            var serviceStats = CreateText(hud.transform, "ServiceStatsText", "", font, 15, TextAnchor.UpperLeft);
            AnchorTopLeft(coins.GetComponent<RectTransform>(), new Vector2(10, -10));
            AnchorTopLeft(invBtn.GetComponent<RectTransform>(), new Vector2(10, -50));
            AnchorTopLeft(pokemonBtn.GetComponent<RectTransform>(), new Vector2(10, -90));
            var statsRt = serviceStats.GetComponent<RectTransform>();
            statsRt.anchorMin = statsRt.anchorMax = new Vector2(0f, 1f);
            statsRt.pivot = new Vector2(0f, 1f);
            statsRt.anchoredPosition = new Vector2(10f, -136f);
            statsRt.sizeDelta = new Vector2(420f, 112f);

            // 一日循环（顶部 时钟/阶段/天 + 居中 睡觉吧/开始营业）
            var dayObj = new GameObject("DayCycle", typeof(RectTransform));
            dayObj.transform.SetParent(gameRoot.transform, false);
            Stretch(dayObj.GetComponent<RectTransform>());
            var dayCycle = dayObj.AddComponent<DayCycle>();
            var dayHeaderPanel = new GameObject("DayHeaderPanel", typeof(RectTransform), typeof(Image));
            dayHeaderPanel.transform.SetParent(dayObj.transform, false);
            var dayHeaderRt = dayHeaderPanel.GetComponent<RectTransform>();
            dayHeaderRt.anchorMin = dayHeaderRt.anchorMax = new Vector2(0.5f, 1f);
            dayHeaderRt.pivot = new Vector2(0.5f, 1f);
            dayHeaderRt.anchoredPosition = new Vector2(0f, -8f);
            dayHeaderRt.sizeDelta = new Vector2(320f, 102f);
            UiDefaults.StylePanel(dayHeaderPanel);
            dayHeaderPanel.GetComponent<Image>().raycastTarget = false;
            var clock = CreateText(dayObj.transform, "ClockText", "08:00", font, 28, TextAnchor.UpperCenter);
            var phaseTxt = CreateText(dayObj.transform, "PhaseText", "准备营业", font, 20, TextAnchor.UpperCenter);
            var dayTxt = CreateText(dayObj.transform, "DayText", "第 1 天", font, 18, TextAnchor.UpperCenter);
            AnchorTopCenter(clock.GetComponent<RectTransform>(), -10f);
            AnchorTopCenter(phaseTxt.GetComponent<RectTransform>(), -46f);
            AnchorTopCenter(dayTxt.GetComponent<RectTransform>(), -72f);
            var sleepBtn = MakeBtn(dayObj.transform, "睡觉吧", res, font);
            var startBtn = MakeBtn(dayObj.transform, "开始营业", res, font);
            var buyBtn = MakeBtn(dayObj.transform, "商店", res, font);
            var sellBtn = MakeBtn(dayObj.transform, "卖树果", res, font);
            var speedBtn = MakeBtn(dayObj.transform, "1x", res, font);
            AnchorCenter(sleepBtn.GetComponent<RectTransform>(), 0f);
            AnchorCenter(startBtn.GetComponent<RectTransform>(), 0f);
            AnchorCenter(speedBtn.GetComponent<RectTransform>(), 0f);
            AnchorCenter(buyBtn.GetComponent<RectTransform>(), -80f);
            AnchorCenter(sellBtn.GetComponent<RectTransform>(), -150f);

            // 顾客面板（右侧固定窗口；空间吧台视觉留 P6）
            var custPanel = DefaultControls.CreatePanel(res);
            custPanel.name = "CustomerPanel";
            custPanel.transform.SetParent(gameRoot.transform, false);
            UiDefaults.StylePanel(custPanel);
            AnchorRight(custPanel.GetComponent<RectTransform>());
            var cpVlg = custPanel.AddComponent<VerticalLayoutGroup>();
            cpVlg.spacing = 6f; cpVlg.padding = new RectOffset(8, 8, 8, 8);
            cpVlg.childControlWidth = true; cpVlg.childControlHeight = true;
            cpVlg.childForceExpandWidth = true; cpVlg.childForceExpandHeight = false;
            var customerTitle = CreateText(custPanel.transform, "Title", "顾客", font, 20, TextAnchor.UpperLeft);
            var titleLayout = customerTitle.gameObject.AddComponent<LayoutElement>();
            titleLayout.minHeight = 28f;
            titleLayout.preferredHeight = 28f;
            var cardsContainer = CreateScrollList(custPanel.transform);
            var customerPanel = custPanel.AddComponent<CustomerPanel>();
            SetField(customerPanel, "cardContainer", cardsContainer);

            // 食材商店：全屏半透明背景(点外关闭) + 居中面板 + 两列滚轮
            var shopRootObj = DefaultControls.CreateImage(res);
            shopRootObj.name = "ShopPanel";
            shopRootObj.transform.SetParent(gameRoot.transform, false);
            Stretch(shopRootObj.GetComponent<RectTransform>());
            UiDefaults.StyleBackdrop(shopRootObj);
            var shopBackdropBtn = shopRootObj.AddComponent<Button>();
            shopBackdropBtn.transition = Selectable.Transition.None;
            // 居中面板
            var shopInner = DefaultControls.CreatePanel(res);
            shopInner.name = "ShopInner";
            shopInner.transform.SetParent(shopRootObj.transform, false);
            UiDefaults.StylePanel(shopInner);
            var siRt = shopInner.GetComponent<RectTransform>();
            siRt.anchorMin = siRt.anchorMax = new Vector2(0.5f, 0.5f);
            siRt.pivot = new Vector2(0.5f, 0.5f);
            siRt.sizeDelta = new Vector2(380f, 500f);
            siRt.anchoredPosition = Vector2.zero;
            var siVlg = shopInner.AddComponent<VerticalLayoutGroup>();
            siVlg.spacing = 6f; siVlg.padding = new RectOffset(10, 10, 10, 10);
            siVlg.childControlWidth = true; siVlg.childControlHeight = true;
            siVlg.childForceExpandWidth = true; siVlg.childForceExpandHeight = false;
            // 点击吸收：防止面板内的点击冒泡到全屏背景 Button 导致误关
            shopInner.AddComponent<PokemonPicnic.UI.ClickAbsorber>();
            CreateText(shopInner.transform, "ShopTitle", "食材商店", font, 22, TextAnchor.UpperCenter);
            // Tab 栏：按食材 / 按菜品
            var shopTabRow = new GameObject("ShopTabBar", typeof(RectTransform));
            shopTabRow.transform.SetParent(shopInner.transform, false);
            var stHlg = shopTabRow.AddComponent<HorizontalLayoutGroup>();
            stHlg.spacing = 6f;
            stHlg.childAlignment = TextAnchor.MiddleCenter;
            stHlg.childControlWidth = true;
            stHlg.childControlHeight = false;
            stHlg.childForceExpandWidth = true;
            stHlg.childForceExpandHeight = false;
            var shopTabLayout = shopTabRow.AddComponent<LayoutElement>();
            shopTabLayout.minHeight = 36f;
            shopTabLayout.preferredHeight = 36f;
            shopTabLayout.flexibleHeight = 0f;
            var tabByDish = MakeBtn(shopTabRow.transform, "按菜品", res, font);
            var tabByIng = MakeBtn(shopTabRow.transform, "按食材", res, font);
            var tabRecycleIng = MakeBtn(shopTabRow.transform, "食材回收", res, font);
            tabRecycleIng.gameObject.name = "TabRecycleIngredient";
            var preorderBtn = MakeBtn(shopInner.transform, "预购单 (0)", res, font);
            preorderBtn.gameObject.name = "PreorderButton";
            var preorderLayout = preorderBtn.gameObject.AddComponent<LayoutElement>();
            preorderLayout.minHeight = 34f;
            preorderLayout.preferredHeight = 34f;
            preorderLayout.flexibleHeight = 0f;
            var shopFilterBar = new GameObject("ShopFilterBar", typeof(RectTransform));
            shopFilterBar.transform.SetParent(shopInner.transform, false);
            var shopGrid = CreateScrollGrid(shopInner.transform, 170f, 108f, 6f, 6f);
            var shopPanelComp = shopRootObj.AddComponent<ShopPanel>();
            SetField(shopPanelComp, "gridContent", shopGrid);
            SetField(shopPanelComp, "filterRoot", shopFilterBar.transform);
            SetField(shopPanelComp, "tabByDish", tabByDish);
            SetField(shopPanelComp, "tabByIngredient", tabByIng);
            SetField(shopPanelComp, "tabRecycleIngredient", tabRecycleIng);
            SetField(shopPanelComp, "preorderButton", preorderBtn);
            shopBackdropBtn.onClick.AddListener(() => shopRootObj.SetActive(false));
            shopRootObj.SetActive(false);

            // 背包面板（全屏背景+居中面板+两列滚轮，初始隐藏，由「背包」按钮切换）
            var invRootObj = DefaultControls.CreateImage(res);
            invRootObj.name = "InventoryPanel";
            invRootObj.transform.SetParent(gameRoot.transform, false);
            Stretch(invRootObj.GetComponent<RectTransform>());
            UiDefaults.StyleBackdrop(invRootObj);
            var invBackdropBtn = invRootObj.AddComponent<Button>();
            invBackdropBtn.transition = Selectable.Transition.None;
            var invInner = DefaultControls.CreatePanel(res);
            invInner.name = "InvInner";
            invInner.transform.SetParent(invRootObj.transform, false);
            UiDefaults.StylePanel(invInner);
            var iiRt = invInner.GetComponent<RectTransform>();
            iiRt.anchorMin = iiRt.anchorMax = new Vector2(0.5f, 0.5f);
            iiRt.pivot = new Vector2(0.5f, 0.5f);
            iiRt.sizeDelta = new Vector2(340f, 480f);
            iiRt.anchoredPosition = Vector2.zero;
            var iiVlg = invInner.AddComponent<VerticalLayoutGroup>();
            iiVlg.spacing = 6f; iiVlg.padding = new RectOffset(10, 10, 10, 10);
            iiVlg.childControlWidth = true; iiVlg.childControlHeight = true;
            iiVlg.childForceExpandWidth = true; iiVlg.childForceExpandHeight = false;
            // 点击吸收
            invInner.AddComponent<PokemonPicnic.UI.ClickAbsorber>();
            CreateText(invInner.transform, "InvTitle", "背包", font, 22, TextAnchor.UpperCenter);
            // Tab 栏
            var tabRow = new GameObject("TabBar", typeof(RectTransform));
            tabRow.transform.SetParent(invInner.transform, false);
            var tabHlg = tabRow.AddComponent<HorizontalLayoutGroup>();
            tabHlg.spacing = 6f; tabHlg.childControlWidth = true; tabHlg.childForceExpandWidth = true;
            var tabIng = MakeBtn(tabRow.transform, "食材", res, font);
            var tabBer = MakeBtn(tabRow.transform, "树果", res, font);
            var invGrid = CreateScrollGrid(invInner.transform, 140f, 30f, 4f, 3f);
            var invPanel = invRootObj.AddComponent<InventoryPanel>();
            SetField(invPanel, "gridContent", invGrid);
            SetField(invPanel, "tabIngredients", tabIng);
            SetField(invPanel, "tabBerries", tabBer);
            invRootObj.SetActive(false);

            // 伙伴面板（P5：闪光/招募/进化）
            var pokemonRootObj = DefaultControls.CreateImage(res);
            pokemonRootObj.name = "PokemonPanel";
            pokemonRootObj.transform.SetParent(gameRoot.transform, false);
            Stretch(pokemonRootObj.GetComponent<RectTransform>());
            UiDefaults.StyleBackdrop(pokemonRootObj);
            var pokemonBackdropBtn = pokemonRootObj.AddComponent<Button>();
            pokemonBackdropBtn.transition = Selectable.Transition.None;
            var pokemonInner = DefaultControls.CreatePanel(res);
            pokemonInner.name = "PokemonInner";
            pokemonInner.transform.SetParent(pokemonRootObj.transform, false);
            UiDefaults.StylePanel(pokemonInner);
            var piRt = pokemonInner.GetComponent<RectTransform>();
            piRt.anchorMin = piRt.anchorMax = new Vector2(0.5f, 0.5f);
            piRt.pivot = new Vector2(0.5f, 0.5f);
            piRt.sizeDelta = new Vector2(1040f, 680f);
            piRt.anchoredPosition = Vector2.zero;
            var piVlg = pokemonInner.AddComponent<VerticalLayoutGroup>();
            piVlg.spacing = 6f; piVlg.padding = new RectOffset(10, 10, 10, 10);
            piVlg.childControlWidth = true; piVlg.childControlHeight = true;
            piVlg.childForceExpandWidth = true; piVlg.childForceExpandHeight = false;
            pokemonInner.AddComponent<PokemonPicnic.UI.ClickAbsorber>();
            CreateText(pokemonInner.transform, "PokemonTitle", "伙伴", font, 22, TextAnchor.UpperCenter);
            var pokemonGrid = CreateScrollList(pokemonInner.transform);
            var pokemonPanel = pokemonRootObj.AddComponent<PokemonPanel>();
            SetField(pokemonPanel, "content", pokemonGrid);
            pokemonBackdropBtn.onClick.AddListener(() => pokemonRootObj.SetActive(false));
            pokemonRootObj.SetActive(false);

            // 系统：管理器 + 流程状态机
            var gm = FindOrCreate<GameManager>();
            var shopObj = new GameObject("Shop");
            var shop = shopObj.AddComponent<PokemonPicnic.Economy.Shop>();
            SetField(gm, "shop", shop);
            var cmObj = new GameObject("CustomerManager");
            cmObj.transform.SetParent(gameRoot.transform, false);
            var customerManager = cmObj.AddComponent<CustomerManager>();
            SetField(customerManager, "dayCycle", dayCycle);
            SetField(pokemonPanel, "customerManager", customerManager);
            var kObj = new GameObject("KitchenManager");
            kObj.transform.SetParent(gameRoot.transform, false);
            var kitchenManager = kObj.AddComponent<KitchenManager>();
            if (Object.FindObjectOfType<ApiClient>() == null)
                new GameObject("ApiClient").AddComponent<ApiClient>();
            var flow = FindOrCreate<GameFlow>();
            var authInScene = Object.FindObjectOfType<AuthUI>();
            SetField(flow, "authRoot", authInScene != null ? authInScene.gameObject : null);
            SetField(flow, "gameRoot", gameRoot);
            RestaurantWorldSceneBuilder.BuildOrUpdate(gameRoot, flow, customerManager, dayCycle);
            gameRoot.SetActive(false); // 未登录隐藏所有游戏内容

            // 接线 GameUI（纯 HUD）
            SetField(gameUi, "coinsText", coins);
            SetField(gameUi, "inventoryButton", invBtn);
            SetField(gameUi, "inventoryRoot", invRootObj);
            SetField(gameUi, "pokemonButton", pokemonBtn);
            SetField(gameUi, "pokemonRoot", pokemonRootObj);
            SetField(gameUi, "serviceStatsText", serviceStats);
            SetField(gameUi, "customerManager", customerManager);
            SetField(gameUi, "kitchenManager", kitchenManager);

            // 接线 DayCycle
            SetField(dayCycle, "clockText", clock);
            SetField(dayCycle, "phaseText", phaseTxt);
            SetField(dayCycle, "dayText", dayTxt);
            SetField(dayCycle, "sleepButton", sleepBtn);
            SetField(dayCycle, "startBusinessButton", startBtn);
            SetField(dayCycle, "buyIngredientButton", buyBtn);
            SetField(dayCycle, "sellBerriesButton", sellBtn);
            SetField(dayCycle, "speedButton", speedBtn);
            SetField(dayCycle, "shopRoot", shopRootObj);
            SetField(dayCycle, "dayNightOverlay", ovImg);

            // 接线 CustomerPanel
            SetField(customerPanel, "customerManager", customerManager);
            SetField(customerPanel, "kitchenManager", kitchenManager);
            SetField(customerPanel, "cardContainer", cardsContainer);

            // 接线 KitchenManager
            SetField(kitchenManager, "customerManager", customerManager);
            SetField(pokemonPanel, "kitchenManager", kitchenManager);

            // Toast（全局提示，置顶）
            var toastObj = new GameObject("Toast", typeof(RectTransform));
            toastObj.transform.SetParent(canvas.transform, false);
            var tRt = toastObj.GetComponent<RectTransform>();
            tRt.anchorMin = tRt.anchorMax = new Vector2(0.5f, 1f);
            tRt.pivot = new Vector2(0.5f, 1f);
            tRt.anchoredPosition = new Vector2(0f, -120f);
            tRt.sizeDelta = new Vector2(600f, 44f);
            var tBg = toastObj.AddComponent<Image>();
            tBg.color = UiDefaults.ToastColor;
            var tTextObj = new GameObject("Text", typeof(RectTransform), typeof(Text));
            tTextObj.transform.SetParent(toastObj.transform, false);
            var tTxt = tTextObj.GetComponent<Text>();
            tTxt.font = font; tTxt.fontSize = 16; tTxt.alignment = TextAnchor.MiddleCenter; tTxt.color = UiDefaults.InverseTextColor;
            var tTxtRt = tTextObj.GetComponent<RectTransform>();
            tTxtRt.anchorMin = Vector2.zero; tTxtRt.anchorMax = Vector2.one;
            tTxtRt.offsetMin = tTxtRt.offsetMax = Vector2.zero;
            toastObj.AddComponent<Toast>();
            toastObj.transform.SetAsLastSibling();

            Undo.RegisterCreatedObjectUndo(gameRoot, "Create Gameplay Scene");
            Selection.activeGameObject = gameRoot;
            EditorGUIUtility.PingObject(gameRoot);
            Debug.Log("[GameplaySceneBuilder] 已搭建游戏主界面地基（日夜遮罩 + HUD + 一日循环 + 门禁）。" +
                      "确保场景里有登录界面(AuthUI)与 ApiClient。");
        }

        // ===== 工具 =====

        private static T FindOrCreate<T>() where T : Component
        {
            var found = Object.FindObjectOfType<T>();
            return found != null ? found : new GameObject(typeof(T).Name).AddComponent<T>();
        }

        private static void SetField(Object comp, string field, Object value)
        {
            var so = new SerializedObject(comp);
            var p = so.FindProperty(field);
            if (p != null) { p.objectReferenceValue = value; so.ApplyModifiedPropertiesWithoutUndo(); }
        }

        private static DefaultControls.Resources GetStandardResources() =>
            UiDefaults.CreateDefaultControlsResources();

        private static Font GetDefaultFont() =>
            UiDefaults.GetDefaultFont();

        private static Canvas FindOrCreateCanvas()
        {
            var canvas = Object.FindObjectOfType<Canvas>();
            if (canvas != null) return canvas;
            var go = new GameObject("Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var s = go.GetComponent<CanvasScaler>();
            s.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            s.referenceResolution = new Vector2(1280, 720);
            return canvas;
        }

        private static void EnsureEventSystem()
        {
            if (Object.FindObjectOfType<EventSystem>() != null) return;
            new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
        }

        private static Text CreateText(Transform parent, string name, string content, Font font, int size, TextAnchor anchor)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var t = go.GetComponent<Text>();
            t.text = content; t.font = font; t.fontSize = size; t.alignment = anchor; t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiDefaults.StyleText(t);
            return t;
        }

        private static Button MakeBtn(Transform parent, string label, DefaultControls.Resources res, Font font)
        {
            var go = DefaultControls.CreateButton(res);
            go.name = label; go.transform.SetParent(parent, false);
            var txt = go.GetComponentInChildren<Text>();
            if (txt != null) { txt.text = label; txt.font = font; txt.fontSize = 16; }
            var button = go.GetComponent<Button>();
            UiDefaults.StyleButton(button);
            return button;
        }

        private static void AnchorTopLeft(RectTransform rt, Vector2 pos)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = new Vector2(360, 40);
        }

        private static void AnchorBottomLeft(RectTransform rt, float y, float w = 600f, float h = 30f)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 0f);
            rt.pivot = new Vector2(0f, 0f);
            rt.anchoredPosition = new Vector2(10f, y);
            rt.sizeDelta = new Vector2(w, h);
        }

        private static void AnchorTopCenter(RectTransform rt, float y, float w = 300f, float h = 36f)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = new Vector2(0f, y);
            rt.sizeDelta = new Vector2(w, h);
        }

        private static void AnchorCenter(RectTransform rt, float y, float w = 240f, float h = 56f)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = new Vector2(0f, y);
            rt.sizeDelta = new Vector2(w, h);
        }

        /// <summary>把 RectTransform 拉伸铺满父物体（UI 容器根必用，否则子物体锚点会挤在中央小矩形里）。</summary>
        private static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        /// <summary>右侧居中锚定（顾客面板用，宽高固定，内容滚动）。</summary>
        private static void AnchorRight(RectTransform rt, float w = 280f, float h = 500f)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(1f, 0.5f);
            rt.pivot = new Vector2(1f, 0.5f);
            rt.anchoredPosition = new Vector2(-10f, 0f);
            rt.sizeDelta = new Vector2(w, h);
        }

        /// <summary>创建纵向滚动列表，返回 Content 的 Transform。</summary>
        private static Transform CreateScrollList(Transform parent)
        {
            var scroll = new GameObject("Scroll", typeof(RectTransform), typeof(ScrollRect), typeof(Image), typeof(LayoutElement));
            scroll.transform.SetParent(parent, false);
            var sr = scroll.GetComponent<ScrollRect>();
            sr.horizontal = false;
            sr.vertical = true;
            sr.movementType = ScrollRect.MovementType.Clamped;
            var scrollLayout = scroll.GetComponent<LayoutElement>();
            scrollLayout.flexibleWidth = 1f;
            scrollLayout.flexibleHeight = 1f;
            scroll.GetComponent<Image>().color = UiDefaults.ScrollColor;

            var viewport = new GameObject("Viewport", typeof(RectTransform), typeof(Image), typeof(Mask));
            viewport.transform.SetParent(scroll.transform, false);
            var viewportRt = viewport.GetComponent<RectTransform>();
            Stretch(viewportRt);
            viewport.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.01f);
            viewport.GetComponent<Mask>().showMaskGraphic = false;
            sr.viewport = viewportRt;

            var content = new GameObject("Cards", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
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
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            content.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            sr.content = contentRt;
            return content.transform;
        }

        /// <summary>左侧锚定（背包面板用）。</summary>
        private static void AnchorLeft(RectTransform rt, float w = 260f, float h = 400f)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 0.5f);
            rt.pivot = new Vector2(0f, 0.5f);
            rt.anchoredPosition = new Vector2(10f, 0f);
            rt.sizeDelta = new Vector2(w, h);
        }

        /// <summary>创建 ScrollRect + Viewport(Mask) + Content(GridLayoutGroup 两列 + 自适应高度)。返回 Content 的 Transform。</summary>
        private static Transform CreateScrollGrid(Transform parent, float cellW, float cellH, float sx, float sy)
        {
            var scroll = new GameObject("Scroll", typeof(RectTransform), typeof(ScrollRect), typeof(Image));
            scroll.transform.SetParent(parent, false);
            var sr = scroll.GetComponent<ScrollRect>();
            sr.horizontal = false; sr.vertical = true;
            var sLe = scroll.AddComponent<LayoutElement>(); sLe.flexibleWidth = 1; sLe.flexibleHeight = 1;
            scroll.GetComponent<Image>().color = UiDefaults.ScrollColor;

            var vp = new GameObject("Viewport", typeof(RectTransform), typeof(Image), typeof(Mask));
            vp.transform.SetParent(scroll.transform, false);
            var vpRt = vp.GetComponent<RectTransform>();
            vpRt.anchorMin = Vector2.zero; vpRt.anchorMax = Vector2.one;
            vpRt.offsetMin = vpRt.offsetMax = Vector2.zero;
            vp.GetComponent<Image>().color = new Color(1, 1, 1, 0.01f);
            vp.GetComponent<Mask>().showMaskGraphic = false;
            sr.viewport = vpRt;

            var content = new GameObject("Content", typeof(RectTransform), typeof(GridLayoutGroup), typeof(ContentSizeFitter));
            content.transform.SetParent(vp.transform, false);
            var cRt = content.GetComponent<RectTransform>();
            cRt.anchorMin = new Vector2(0, 1); cRt.anchorMax = Vector2.one; cRt.pivot = new Vector2(0.5f, 1);
            var glg = content.GetComponent<GridLayoutGroup>();
            glg.cellSize = new Vector2(cellW, cellH); glg.spacing = new Vector2(sx, sy);
            glg.childAlignment = TextAnchor.UpperCenter;
            var csf = content.GetComponent<ContentSizeFitter>(); csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            sr.content = cRt;
            return content.transform;
        }
    }
}
