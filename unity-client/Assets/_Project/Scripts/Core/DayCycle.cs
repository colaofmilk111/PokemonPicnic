using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using PokemonPicnic.Data;
using PokemonPicnic.Online;
using PokemonPicnic.UI;

namespace PokemonPicnic.Core
{
    /// <summary>
    /// 一日循环（P1）。
    /// 流程：Ready(晨,准备营业) → [开始营业] → Business(08:00-20:00, 时间推进,1h=30s)
    ///       → 20:00 Closed(打烊,夜,冻结) → [睡觉吧] → Sleeping(夜→日动画) → Ready …
    /// 营业期由员工自动经营（后续阶段）；玩家在打烊/准备阶段做经营决策。
    /// 提供 OnPhaseChanged/OnHourChanged 事件，供后续系统挂钩（顾客仅 Business 刷新、食材仅白天可买 等）。
    /// 视觉：全屏 Image 遮罩做日夜色调占位（真·光影/天空盒后续在编辑器配）。
    /// </summary>
    public class DayCycle : MonoBehaviour
    {
        public enum Phase { Ready, Business, Closed, Sleeping }

        [Header("时间")]
        [Tooltip("1 游戏小时 = 多少现实秒")]
        [SerializeField] private float secondsPerGameHour = 30f;
        [SerializeField] private float businessStartHour = 8f;
        [SerializeField] private float businessEndHour = 20f;
        [Tooltip("夜→日 过渡时长（秒）")]
        [SerializeField] private float sleepTransitionSeconds = 2f;

        [Header("UI（构建器接线，可空）")]
        [SerializeField] private Text clockText;            // "08:00"
        [SerializeField] private Text phaseText;            // 营业中 / 已打烊 / 准备营业
        [SerializeField] private Text dayText;              // 第 1 天
        [SerializeField] private Button sleepButton;        // 睡觉吧
        [SerializeField] private Button startBusinessButton; // 开始营业
        [SerializeField] private Button buyIngredientButton; // 休息阶段买食材（P4 第一片）
        [SerializeField] private Button sellBerriesButton;   // 休息阶段卖树果（P4 第二片）
        [SerializeField] private Button speedButton;         // 营业期倍速 1x/2x/3x
        [SerializeField] private GameObject shopRoot;        // 食材商店面板（休息期由「商店」按钮切换）
        [SerializeField] private Image dayNightOverlay;     // 全屏日夜遮罩

        [Header("开店检查")]
        [SerializeField] private int minCraftableDishesBeforeBusiness = 10;

        public Phase CurrentPhase { get; private set; } = Phase.Ready;
        public float CurrentHour { get; private set; } = 8f;
        public int Day { get; private set; } = 1;
        public bool IsBusiness => CurrentPhase == Phase.Business;
        public bool IsClosing { get; private set; } // 营业收尾中(20:00后不再接客，等顾客清空再打烊)
        private int _speedLevel = 1; // 营业期倍速档
        private bool _restoredFromSession;
        private bool _startingBusiness;
        private bool _endingBusiness;
        private float _closingOvertimeGameHours;
        private Font _font;
        private DefaultControls.Resources _uiResources;
        private GameObject _businessConfirmDialog;
        private GameObject _berrySaleDialog;

        public event System.Action<Phase> OnPhaseChanged;
        public event System.Action<float> OnHourChanged;

        private void Awake()
        {
            _font = UiDefaults.GetDefaultFont();
            _uiResources = UiDefaults.CreateDefaultControlsResources();
            EnsureClockFrame();
            UiDefaults.ApplyThemeToHierarchy(transform);
            UiDefaults.StyleButton(startBusinessButton, primary: true);
            UiDefaults.StyleButton(sleepButton, primary: true);
        }

        private void EnsureClockFrame()
        {
            var frame = transform.Find("DayHeaderPanel");
            if (frame == null)
            {
                var go = new GameObject("DayHeaderPanel", typeof(RectTransform), typeof(Image));
                go.transform.SetParent(transform, false);
                go.transform.SetAsFirstSibling();
                frame = go.transform;
            }
            var image = frame.GetComponent<Image>();
            image.color = UiDefaults.PanelColor;
            image.raycastTarget = false;
            var rt = frame as RectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = new Vector2(0f, -8f);
            rt.sizeDelta = new Vector2(320f, 102f);
        }

        private void OnEnable() { if (GameManager.Instance != null) GameManager.Instance.RegisterDayCycle(this); }
        private void OnDisable()
        {
            CloseBusinessConfirmDialog();
            CloseBerrySaleDialog();
            if (GameManager.Instance != null) GameManager.Instance.RegisterDayCycle(null);
        }

        private void Start()
        {
            if (sleepButton) sleepButton.onClick.AddListener(OnSleepClicked);
            if (startBusinessButton) startBusinessButton.onClick.AddListener(OnStartBusinessClicked);
            if (buyIngredientButton) buyIngredientButton.onClick.AddListener(OnBuyIngredients);
            if (sellBerriesButton) sellBerriesButton.onClick.AddListener(OnSellBerries);
            if (speedButton) speedButton.onClick.AddListener(OnSpeedClicked);
            // 有上次会话存档则恢复（天数/阶段/时刻）；若 OnEnable 已恢复过，不再覆盖回 Ready。
            if (GameManager.Instance != null && GameManager.Instance.HasPendingSession)
                GameManager.Instance.ApplyPendingSession(this);
            else if (!_restoredFromSession)
                SetPhase(Phase.Ready);
        }

        /// <summary>从存档恢复：设置 天数/时钟/收尾标记，并切到对应阶段。</summary>
        public void Restore(int day, Phase phase, float hour, bool isClosing)
        {
            _restoredFromSession = true;
            Day = day;
            CurrentHour = Mathf.Clamp(hour, 0f, 24f);
            IsClosing = isClosing;
            _closingOvertimeGameHours = 0f;
            _speedLevel = 1; // 恢复时常速，避免残留倍速
            SetPhase(phase);
        }

        /// <summary>切换用户/登出时重置到初始（第1天 准备营业 08:00）。</summary>
        public void ResetToInitial()
        {
            CloseBusinessConfirmDialog();
            CloseBerrySaleDialog();
            _restoredFromSession = false;
            Day = 1;
            CurrentHour = businessStartHour;
            IsClosing = false;
            _closingOvertimeGameHours = 0f;
            _speedLevel = 1;
            SetPhase(Phase.Ready);
        }

        private void Update()
        {
            if (CurrentPhase != Phase.Business) return;
            var gm = GameManager.Instance;
            if (gm != null && gm.BusinessSyncShouldPause)
            {
                Time.timeScale = 0f;
                gm.TickBusinessSession(Mathf.Clamp(CurrentHour, 0f, 24f), _speedLevel);
                RefreshClock();
                RefreshOverlay();
                return;
            }
            if (Time.timeScale <= 0f) Time.timeScale = _speedLevel;

            float advancedHour = CurrentHour + Time.deltaTime / secondsPerGameHour;
            if (advancedHour > 24f)
                _closingOvertimeGameHours += advancedHour - Mathf.Max(24f, CurrentHour);
            CurrentHour = Mathf.Min(24f, advancedHour);
            // 到营业结束时间：进入「收尾」——不再生成新客，时间最多推进到 24:00，
            // 等店内顾客全部离开后由 CustomerManager 调 EndBusinessDay 正式打烊。
            float effectiveBusinessEndHour = gm != null ? gm.BusinessEndGameHour : businessEndHour;
            if (!IsClosing && CurrentHour >= effectiveBusinessEndHour)
                IsClosing = true;
            gm?.TickBusinessSession(Mathf.Clamp(CurrentHour, 0f, 24f), _speedLevel);
            RefreshClock();
            RefreshOverlay();
            OnHourChanged?.Invoke(CurrentHour);
        }

        // ===== 按钮回调 =====

        public void OnStartBusinessClicked()
        {
            TryStartBusinessWithChecks(requireZeroStaminaConfirm: true);
        }

        private void TryStartBusinessWithChecks(bool requireZeroStaminaConfirm)
        {
            if (CurrentPhase != Phase.Ready || _startingBusiness) return;
            var gm = GameManager.Instance;
            if (gm != null && gm.UseBatchBusinessMode && !gm.HasRequiredBusinessStaff(out var staffError))
            {
                Toast.Show(staffError);
                return;
            }
            if (requireZeroStaminaConfirm && gm != null && gm.HasZeroStaminaActivePokemon(out var staminaWarning))
            {
                ShowZeroStaminaConfirmDialog(staminaWarning);
                return;
            }
            int craftable = TotalCraftableUnlockedDishes();
            if (craftable <= 0)
            {
                Toast.Show("当前库存无法制作任何已解锁菜品，请先前往商店补充食材");
                return;
            }
            if (minCraftableDishesBeforeBusiness > 0 && craftable < minCraftableDishesBeforeBusiness)
            {
                ShowBusinessConfirmDialog(craftable);
                return;
            }
            StartBusinessNow();
        }

        private async void StartBusinessNow()
        {
            if (_startingBusiness || CurrentPhase != Phase.Ready) return;
            CloseBusinessConfirmDialog();
            CloseBerrySaleDialog();
            _startingBusiness = true;
            if (startBusinessButton) startBusinessButton.interactable = false;
            var gm = GameManager.Instance;
            if (gm != null && gm.UseBatchBusinessMode)
            {
                bool ok = await gm.StartBusinessSession(Day, businessStartHour, _speedLevel);
                _startingBusiness = false;
                if (startBusinessButton) startBusinessButton.interactable = true;
                if (!ok) return;
            }
            else
            {
                _startingBusiness = false;
                if (startBusinessButton) startBusinessButton.interactable = true;
            }

            CurrentHour = gm != null && gm.IsBusinessBatchActive
                ? Mathf.Max(businessStartHour, gm.BusinessLastConfirmedGameHour)
                : businessStartHour;
            _closingOvertimeGameHours = 0f;
            IsClosing = CurrentHour >= (gm != null ? gm.BusinessEndGameHour : businessEndHour);
            SetPhase(Phase.Business);
        }

        /// <summary>营业收尾完成：店内顾客清空后由 CustomerManager 调用，正式打烊。</summary>
        public async void EndBusinessDay()
        {
            if (_endingBusiness) return;
            var gm = GameManager.Instance;
            if (gm != null && gm.IsBusinessBatchActive)
            {
                _endingBusiness = true;
                bool ok = await gm.FinishBusinessSession(CurrentHour);
                _endingBusiness = false;
                if (!ok) return;
            }
            IsClosing = false;
            SetPhase(Phase.Closed);
        }

        public void OnSleepClicked()
        {
            CloseBerrySaleDialog();
            StartCoroutine(SleepRoutine());
        }

        public void OnBuyIngredients()
        {
            CloseBusinessConfirmDialog();
            CloseBerrySaleDialog();
            if (shopRoot) shopRoot.SetActive(!shopRoot.activeSelf);
        }

        public async void OnSellBerries()
        {
            var gm = GameManager.Instance;
            if (gm == null) return;
            if (!gm.CanSellBerries)
            {
                Toast.Show("准备营业或打烊后才能卖树果");
                return;
            }
            if (!gm.HasSellableBerries) { Toast.Show("没有树果可卖"); return; }
            var sale = await gm.SellAllBerries();
            if (sale != null && sale.lines.Count > 0)
            {
                ShowBerrySaleDialog(sale);
                Debug.Log($"[DayCycle] 卖树果完成：{sale.lines.Count} 种，共 {sale.TotalQty} 颗，收入 {sale.TotalEarned} 币，完整完成={sale.completed}");
            }
            else
            {
                string error = sale != null && !string.IsNullOrEmpty(sale.error)
                    ? sale.error
                    : ApiClient.Instance != null ? ApiClient.Instance.LastErrorOr("卖树果失败") : "卖树果失败";
                Toast.Show(error);
            }
        }

        private void ShowBerrySaleDialog(BerrySaleSummary sale)
        {
            CloseBerrySaleDialog();
            var parent = transform.parent != null ? transform.parent : transform;
            _berrySaleDialog = new GameObject("BerrySaleResultDialog", typeof(RectTransform), typeof(Image));
            _berrySaleDialog.transform.SetParent(parent, false);
            _berrySaleDialog.transform.SetAsLastSibling();
            var overlayRt = _berrySaleDialog.GetComponent<RectTransform>();
            overlayRt.anchorMin = Vector2.zero;
            overlayRt.anchorMax = Vector2.one;
            overlayRt.offsetMin = Vector2.zero;
            overlayRt.offsetMax = Vector2.zero;
            UiDefaults.StyleBackdrop(_berrySaleDialog);
            _berrySaleDialog.AddComponent<ClickAbsorber>();

            var panel = DefaultControls.CreatePanel(_uiResources);
            panel.name = "BerrySaleResultPanel";
            panel.transform.SetParent(_berrySaleDialog.transform, false);
            UiDefaults.StylePanel(panel);
            var panelRt = panel.GetComponent<RectTransform>();
            panelRt.anchorMin = panelRt.anchorMax = new Vector2(0.5f, 0.5f);
            panelRt.pivot = new Vector2(0.5f, 0.5f);
            panelRt.sizeDelta = new Vector2(
                Mathf.Clamp(Screen.width - 32f, 300f, 620f),
                Mathf.Clamp(Screen.height - 48f, 320f, 520f));
            panelRt.anchoredPosition = Vector2.zero;
            panel.AddComponent<ClickAbsorber>();
            var layout = panel.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 10f;
            layout.padding = new RectOffset(18, 18, 16, 16);
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            MakeDialogText(panel.transform, sale.completed ? "树果出售完成" : "树果部分出售", 22, 34f);
            MakeDialogText(
                panel.transform,
                $"共 {sale.lines.Count} 种、{sale.TotalQty} 颗　获得 {sale.TotalEarned} 币\n金币 {sale.coinsBefore} → {sale.coinsAfter}",
                17,
                58f);

            var header = MakeBerrySaleLine(panel.transform, "成交明细", true);
            header.GetComponent<LayoutElement>().preferredHeight = 28f;

            var scrollObject = DefaultControls.CreateScrollView(_uiResources);
            scrollObject.name = "BerrySaleDetails";
            scrollObject.transform.SetParent(panel.transform, false);
            var scrollElement = scrollObject.AddComponent<LayoutElement>();
            scrollElement.preferredHeight = 260f;
            scrollElement.flexibleHeight = 1f;
            var scroll = scrollObject.GetComponent<ScrollRect>();
            UiDefaults.StyleScrollRect(scroll);
            scroll.horizontal = false;
            scroll.vertical = true;
            if (scroll.horizontalScrollbar != null)
            {
                scroll.horizontalScrollbar.gameObject.SetActive(false);
                scroll.horizontalScrollbar = null;
            }
            var content = scroll.content;
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.sizeDelta = Vector2.zero;
            var contentLayout = content.gameObject.AddComponent<VerticalLayoutGroup>();
            contentLayout.spacing = 4f;
            contentLayout.padding = new RectOffset(4, 4, 4, 4);
            contentLayout.childControlWidth = true;
            contentLayout.childControlHeight = true;
            contentLayout.childForceExpandWidth = true;
            contentLayout.childForceExpandHeight = false;
            var fitter = content.gameObject.AddComponent<ContentSizeFitter>();
            fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
            fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            for (int i = 0; i < sale.lines.Count; i++)
            {
                var line = sale.lines[i];
                MakeBerrySaleLine(
                    content,
                    $"{line.berry} ×{line.qty}　{line.unitPrice} 币/颗　+{line.earnedCoins} 币",
                    i % 2 == 0,
                    line.berry);
            }

            if (!sale.completed && !string.IsNullOrEmpty(sale.error))
            {
                var errorText = MakeDialogText(panel.transform, $"未完成原因：{sale.error}", 15, 46f);
                errorText.color = UiDefaults.DangerColor;
                errorText.alignment = TextAnchor.MiddleLeft;
            }

            var confirmButton = MakeDialogButton(panel.transform, "确认");
            UiDefaults.StyleButton(confirmButton, primary: true);
            confirmButton.onClick.AddListener(CloseBerrySaleDialog);
        }

        private GameObject MakeBerrySaleLine(Transform parent, string text, bool alternate, string berry = null)
        {
            var row = new GameObject("SaleLine", typeof(RectTransform), typeof(Image));
            row.transform.SetParent(parent, false);
            UiDefaults.StyleCard(row, alternate);
            var rowElement = row.AddComponent<LayoutElement>();
            rowElement.preferredHeight = 36f;
            Sprite berrySprite = BerryIconCatalog.Get(berry);
            if (berrySprite != null)
            {
                var iconObject = new GameObject("BerryIcon", typeof(RectTransform), typeof(Image));
                iconObject.transform.SetParent(row.transform, false);
                var icon = iconObject.GetComponent<Image>();
                icon.sprite = berrySprite;
                icon.preserveAspect = true;
                icon.raycastTarget = false;
                var iconRt = iconObject.GetComponent<RectTransform>();
                iconRt.anchorMin = iconRt.anchorMax = new Vector2(0f, 0.5f);
                iconRt.pivot = new Vector2(0.5f, 0.5f);
                iconRt.sizeDelta = new Vector2(28f, 28f);
                iconRt.anchoredPosition = new Vector2(22f, 0f);
            }
            var labelObject = new GameObject("Text", typeof(RectTransform), typeof(Text));
            labelObject.transform.SetParent(row.transform, false);
            var labelRt = labelObject.GetComponent<RectTransform>();
            labelRt.anchorMin = Vector2.zero;
            labelRt.anchorMax = Vector2.one;
            labelRt.offsetMin = new Vector2(berrySprite != null ? 42f : 12f, 2f);
            labelRt.offsetMax = new Vector2(-12f, -2f);
            var label = labelObject.GetComponent<Text>();
            label.text = text;
            label.font = _font;
            label.fontSize = 15;
            label.color = UiDefaults.PrimaryTextColor;
            label.alignment = TextAnchor.MiddleLeft;
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Truncate;
            label.raycastTarget = false;
            return row;
        }

        public void OnSpeedClicked()
        {
            _speedLevel = _speedLevel >= 3 ? 1 : _speedLevel + 1; // 1→2→3→1
            if (CurrentPhase == Phase.Business)
            {
                GameManager.Instance?.RecordBusinessSpeedChange(_speedLevel);
                Time.timeScale = GameManager.Instance != null && GameManager.Instance.BusinessSyncShouldPause ? 0f : _speedLevel;
            }
            RefreshSpeedLabel();
            Toast.Show($"倍速 {_speedLevel}x");
            Debug.Log($"[DayCycle] 倍速 → {_speedLevel}x");
        }

        private void RefreshSpeedLabel()
        {
            if (speedButton == null) return;
            var label = speedButton.GetComponentInChildren<Text>();
            if (label != null) label.text = $"{_speedLevel}x";
        }

        private IEnumerator SleepRoutine()
        {
            SetPhase(Phase.Sleeping);
            float t = 0f;
            while (t < sleepTransitionSeconds)
            {
                t += Time.deltaTime;
                SetDaylight(t / sleepTransitionSeconds); // 夜(0) → 日(1)
                yield return null;
            }
            Day += 1;
            CurrentHour = businessStartHour; // 睡觉后回到早上营业开始时间
            _closingOvertimeGameHours = 0f;
            SetPhase(Phase.Ready);
        }

        // ===== 阶段切换 =====

        private void SetPhase(Phase p)
        {
            CurrentPhase = p;
            if (p != Phase.Ready) CloseBusinessConfirmDialog();
            Time.timeScale = (p == Phase.Business)
                ? (GameManager.Instance != null && GameManager.Instance.BusinessSyncShouldPause ? 0f : _speedLevel)
                : 1f; // 营业期按倍速，其余常速
            RefreshAll();
            OnPhaseChanged?.Invoke(p);
            Debug.Log($"[DayCycle] 第{Day}天 → {p}  时间 {FormatHour(CurrentHour)}" + (p == Phase.Business ? $"  倍速 {_speedLevel}x" : ""));
        }

        // ===== 刷新 UI =====

        private void RefreshAll()
        {
            RefreshClock(); RefreshPhase(); RefreshDay(); RefreshButtons(); RefreshOverlay(); RefreshSpeedLabel();
        }

        private void RefreshClock()
        {
            if (!clockText) return;
            bool afterMidnight = CurrentHour >= 24f - 0.0001f;
            float displayHour = CurrentHour + (afterMidnight ? _closingOvertimeGameHours : 0f);
            clockText.text = afterMidnight ? $"次日 {FormatHour(displayHour)}" : FormatHour(displayHour);
        }

        private void RefreshPhase()
        {
            if (phaseText) phaseText.text = CurrentPhase switch
            {
                Phase.Business => IsClosing ? "收尾中(不再接客)" : "营业中",
                Phase.Closed => "已打烊（夜）",
                Phase.Sleeping => "睡觉中…",
                _ => "准备营业（晨）",
            };
        }

        private void RefreshDay() { if (dayText) dayText.text = $"第 {Day} 天"; }

        private void RefreshButtons()
        {
            if (sleepButton) sleepButton.gameObject.SetActive(CurrentPhase == Phase.Closed);
            if (startBusinessButton) startBusinessButton.gameObject.SetActive(CurrentPhase == Phase.Ready);
            // 买食材：休息阶段(打烊/准备营业)可买；营业/睡觉中不可
            if (buyIngredientButton)
                buyIngredientButton.gameObject.SetActive(CurrentPhase == Phase.Closed || CurrentPhase == Phase.Ready);
            if (sellBerriesButton)
                sellBerriesButton.gameObject.SetActive(CurrentPhase == Phase.Closed || CurrentPhase == Phase.Ready);
            // 离开休息阶段时自动关闭商店
            if (shopRoot && CurrentPhase != Phase.Closed && CurrentPhase != Phase.Ready)
                shopRoot.SetActive(false);
            // 倍速按钮：仅营业期显示
            if (speedButton)
                speedButton.gameObject.SetActive(CurrentPhase == Phase.Business);
        }

        // Sleeping 期间由协程控制遮罩，不在此覆盖
        private void RefreshOverlay()
        {
            if (CurrentPhase == Phase.Sleeping || dayNightOverlay == null) return;
            float daylight = CurrentPhase switch
            {
                Phase.Business => DaylightFactor(CurrentHour),
                Phase.Closed => 0f,   // 全夜
                Phase.Ready => 0.85f, // 晨，略暗
                _ => 0f,
            };
            SetDaylight(daylight);
        }

        // 营业窗口内的亮度：8-12 渐亮、12-16 最亮、16-20 渐暗。返回 0..1（1=最亮白天）
        private static float DaylightFactor(float hour)
        {
            if (hour <= 12f) return Mathf.Lerp(0.4f, 1f, Mathf.InverseLerp(8f, 12f, hour));
            if (hour <= 16f) return 1f;
            if (hour <= 20f) return Mathf.Lerp(1f, 0.3f, Mathf.InverseLerp(16f, 20f, hour));
            return Mathf.Lerp(0.3f, 0f, Mathf.InverseLerp(20f, 24f, hour));
        }

        // daylight: 0=夜(深蓝 alpha 高) 1=日(透明)
        private void SetDaylight(float daylight)
        {
            if (dayNightOverlay == null) return;
            var c = dayNightOverlay.color;
            c.a = Mathf.Lerp(0.6f, 0f, Mathf.Clamp01(daylight));
            dayNightOverlay.color = c;
        }

        private int TotalCraftableUnlockedDishes()
        {
            var gm = GameManager.Instance;
            if (gm == null) return 0;
            int maxTier = gm.UnlockedDishTier;
            int total = 0;
            foreach (var dish in DishCatalog.All)
            {
                if (dish == null || dish.tier > maxTier) continue;
                total += RecipeBook.CraftableCount(dish.id, ingredient => gm.Ingredients.Get(ingredient));
            }
            return total;
        }

        private void ShowBusinessConfirmDialog(int craftable)
        {
            CloseBusinessConfirmDialog();
            var parent = transform.parent != null ? transform.parent : transform;
            _businessConfirmDialog = new GameObject("BusinessConfirmDialog", typeof(RectTransform), typeof(Image));
            _businessConfirmDialog.transform.SetParent(parent, false);
            _businessConfirmDialog.transform.SetAsLastSibling();
            var overlayRt = _businessConfirmDialog.GetComponent<RectTransform>();
            overlayRt.anchorMin = Vector2.zero;
            overlayRt.anchorMax = Vector2.one;
            overlayRt.offsetMin = Vector2.zero;
            overlayRt.offsetMax = Vector2.zero;
            UiDefaults.StyleBackdrop(_businessConfirmDialog);
            _businessConfirmDialog.AddComponent<ClickAbsorber>();

            var panel = DefaultControls.CreatePanel(_uiResources);
            panel.name = "ConfirmPanel";
            panel.transform.SetParent(_businessConfirmDialog.transform, false);
            UiDefaults.StylePanel(panel);
            var panelRt = panel.GetComponent<RectTransform>();
            panelRt.anchorMin = panelRt.anchorMax = new Vector2(0.5f, 0.5f);
            panelRt.pivot = new Vector2(0.5f, 0.5f);
            panelRt.sizeDelta = new Vector2(380f, 220f);
            panelRt.anchoredPosition = Vector2.zero;
            panel.AddComponent<ClickAbsorber>();
            var layout = panel.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 10f;
            layout.padding = new RectOffset(14, 14, 14, 14);
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            MakeDialogText(panel.transform, "库存不足", 20, 30f);
            MakeDialogText(
                panel.transform,
                $"当前库存约可制作 {craftable} 道菜，少于 {minCraftableDishesBeforeBusiness} 道，是否继续营业？",
                16,
                62f);

            var row = new GameObject("Buttons", typeof(RectTransform));
            row.transform.SetParent(panel.transform, false);
            var rowLayout = row.AddComponent<HorizontalLayoutGroup>();
            rowLayout.spacing = 8f;
            rowLayout.childControlWidth = true;
            rowLayout.childControlHeight = true;
            rowLayout.childForceExpandWidth = true;
            rowLayout.childForceExpandHeight = false;
            rowLayout.childAlignment = TextAnchor.MiddleCenter;
            var rowElement = row.AddComponent<LayoutElement>();
            rowElement.preferredHeight = 40f;

            var continueButton = MakeDialogButton(row.transform, "继续");
            var buyButton = MakeDialogButton(row.transform, "去买食材");
            var cancelButton = MakeDialogButton(row.transform, "取消");
            UiDefaults.StyleButton(continueButton, primary: true);
            continueButton.onClick.AddListener(StartBusinessNow);
            buyButton.onClick.AddListener(OpenShopFromBusinessConfirm);
            cancelButton.onClick.AddListener(CloseBusinessConfirmDialog);
        }

        private void ShowZeroStaminaConfirmDialog(string message)
        {
            CloseBusinessConfirmDialog();
            var parent = transform.parent != null ? transform.parent : transform;
            _businessConfirmDialog = new GameObject("BusinessConfirmDialog", typeof(RectTransform), typeof(Image));
            _businessConfirmDialog.transform.SetParent(parent, false);
            _businessConfirmDialog.transform.SetAsLastSibling();
            var overlayRt = _businessConfirmDialog.GetComponent<RectTransform>();
            overlayRt.anchorMin = Vector2.zero;
            overlayRt.anchorMax = Vector2.one;
            overlayRt.offsetMin = Vector2.zero;
            overlayRt.offsetMax = Vector2.zero;
            UiDefaults.StyleBackdrop(_businessConfirmDialog);
            _businessConfirmDialog.AddComponent<ClickAbsorber>();

            var panel = DefaultControls.CreatePanel(_uiResources);
            panel.name = "ConfirmPanel";
            panel.transform.SetParent(_businessConfirmDialog.transform, false);
            UiDefaults.StylePanel(panel);
            var panelRt = panel.GetComponent<RectTransform>();
            panelRt.anchorMin = panelRt.anchorMax = new Vector2(0.5f, 0.5f);
            panelRt.pivot = new Vector2(0.5f, 0.5f);
            panelRt.sizeDelta = new Vector2(400f, 220f);
            panelRt.anchoredPosition = Vector2.zero;
            panel.AddComponent<ClickAbsorber>();
            var layout = panel.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 10f;
            layout.padding = new RectOffset(14, 14, 14, 14);
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            MakeDialogText(panel.transform, "体力不足", 20, 30f);
            MakeDialogText(panel.transform, message, 16, 72f);

            var row = new GameObject("Buttons", typeof(RectTransform));
            row.transform.SetParent(panel.transform, false);
            var rowLayout = row.AddComponent<HorizontalLayoutGroup>();
            rowLayout.spacing = 8f;
            rowLayout.childControlWidth = true;
            rowLayout.childControlHeight = true;
            rowLayout.childForceExpandWidth = true;
            rowLayout.childForceExpandHeight = false;
            rowLayout.childAlignment = TextAnchor.MiddleCenter;
            var rowElement = row.AddComponent<LayoutElement>();
            rowElement.preferredHeight = 40f;

            var continueButton = MakeDialogButton(row.transform, "确认开店");
            var cancelButton = MakeDialogButton(row.transform, "取消");
            UiDefaults.StyleButton(continueButton, primary: true);
            continueButton.onClick.AddListener(() =>
            {
                CloseBusinessConfirmDialog();
                TryStartBusinessWithChecks(requireZeroStaminaConfirm: false);
            });
            cancelButton.onClick.AddListener(CloseBusinessConfirmDialog);
        }

        private void OpenShopFromBusinessConfirm()
        {
            CloseBusinessConfirmDialog();
            if (shopRoot == null) return;
            shopRoot.SetActive(true);
            shopRoot.transform.SetAsLastSibling();
        }

        private void CloseBusinessConfirmDialog()
        {
            if (_businessConfirmDialog == null) return;
            Destroy(_businessConfirmDialog);
            _businessConfirmDialog = null;
        }

        private void CloseBerrySaleDialog()
        {
            if (_berrySaleDialog == null) return;
            Destroy(_berrySaleDialog);
            _berrySaleDialog = null;
        }

        private Text MakeDialogText(Transform parent, string text, int size, float height)
        {
            var go = new GameObject("Text", typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var label = go.GetComponent<Text>();
            label.text = text;
            label.font = _font;
            label.fontSize = size;
            label.color = UiDefaults.PrimaryTextColor;
            label.alignment = TextAnchor.MiddleCenter;
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Truncate;
            label.raycastTarget = false;
            var layout = go.AddComponent<LayoutElement>();
            layout.preferredHeight = height;
            return label;
        }

        private Button MakeDialogButton(Transform parent, string label)
        {
            var go = DefaultControls.CreateButton(_uiResources);
            go.transform.SetParent(parent, false);
            var button = go.GetComponent<Button>();
            UiDefaults.StyleButton(button);
            var text = go.GetComponentInChildren<Text>();
            if (text != null)
            {
                text.text = label;
                text.font = _font;
                text.fontSize = 15;
            }
            var layout = go.AddComponent<LayoutElement>();
            layout.preferredHeight = 36f;
            layout.minWidth = 96f;
            return button;
        }

        private static string FormatHour(float h)
        {
            int hh = Mathf.FloorToInt(h) % 24;
            int mm = Mathf.FloorToInt((h - Mathf.Floor(h)) * 60f);
            return $"{hh:00}:{mm:00}";
        }
    }
}
