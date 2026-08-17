using System.Collections.Generic;
using System.Text;
using Newtonsoft.Json;
using PokemonPicnic.Core;
using PokemonPicnic.Online;
using UnityEngine;
using UnityEngine.UI;

namespace PokemonPicnic.UI
{
    /// <summary>营业日志与调试面板。普通玩家看经营结果，有权限账号可手动拉取服务端审计摘要。</summary>
    public class BusinessLogPanel : MonoBehaviour
    {
        private const float MinimumRefreshInterval = 0.35f;

        [SerializeField] private Transform content;
        [SerializeField] private Transform tabsRoot;

        private Font _font;
        private DefaultControls.Resources _res;
        private int _tab;
        private bool _debugLoading;
        private bool _refreshingPlayerState;
        private bool _refreshPending;
        private bool _tabsBuilt;
        private bool _tabsIncludeDebug;
        private float _nextRefreshAt;
        private string _debugError = "";
        private BusinessDebugCurrentResult _debugSnapshot;
        private ScrollRect _scrollRect;
        private readonly Dictionary<int, Button> _tabButtons = new();
        private readonly float[] _tabScrollPositions = { 1f, 1f, 1f, 1f };

        public void Configure(Transform contentRoot, Transform tabRoot = null)
        {
            bool tabsChanged = tabsRoot != tabRoot;
            content = contentRoot;
            tabsRoot = tabRoot;
            _scrollRect = content != null ? content.GetComponentInParent<ScrollRect>() : null;
            if (tabsChanged) ResetTabs();
            if (isActiveAndEnabled) RefreshNow();
        }

        private void Awake()
        {
            _font = UiDefaults.GetDefaultFont();
            _res = UiDefaults.CreateDefaultControlsResources();
            UiDefaults.StyleBackdrop(gameObject);
            var inner = transform.Find("BusinessLogInner");
            if (inner != null) UiDefaults.StylePanel(inner.gameObject);
            UiDefaults.ApplyThemeToHierarchy(transform);
            var backdrop = GetComponent<Button>();
            if (backdrop != null) backdrop.onClick.AddListener(() => gameObject.SetActive(false));
        }

        private void OnEnable()
        {
            if (GameManager.Instance != null)
            {
                GameManager.Instance.OnStateChanged += Refresh;
                GameManager.Instance.OnLocalStateReset += ResetPanel;
            }
            RefreshNow();
            _ = RefreshPlayerStateThenRefresh();
        }

        private void OnDisable()
        {
            if (GameManager.Instance != null)
            {
                GameManager.Instance.OnStateChanged -= Refresh;
                GameManager.Instance.OnLocalStateReset -= ResetPanel;
            }
            _refreshingPlayerState = false;
            _refreshPending = false;
        }

        private async System.Threading.Tasks.Task RefreshPlayerStateThenRefresh()
        {
            var gm = GameManager.Instance;
            if (gm == null || _refreshingPlayerState || ApiClient.Instance == null || !ApiClient.Instance.IsLoggedIn) return;
            int stateVersion = gm.StateVersion;
            _refreshingPlayerState = true;
            await gm.RefreshRemoteState();
            _refreshingPlayerState = false;
            if (!isActiveAndEnabled || !gm.IsStateVersionCurrent(stateVersion)) return;
            Refresh();
        }

        private void ResetPanel()
        {
            _tab = 0;
            _debugSnapshot = null;
            _debugError = "";
            _debugLoading = false;
            for (int i = 0; i < _tabScrollPositions.Length; i++) _tabScrollPositions[i] = 1f;
            RefreshNow(false);
        }

        private void Refresh()
        {
            if (!isActiveAndEnabled) return;
            if (Time.unscaledTime + 0.001f >= _nextRefreshAt)
            {
                RefreshNow();
                return;
            }
            _refreshPending = true;
        }

        private void Update()
        {
            if (_refreshPending && Time.unscaledTime + 0.001f >= _nextRefreshAt)
                RefreshNow();
        }

        private void RefreshNow(bool storeScrollPosition = true)
        {
            if (content == null) return;
            var gm = GameManager.Instance;
            if (gm == null) return;
            _refreshPending = false;
            _nextRefreshAt = Time.unscaledTime + MinimumRefreshInterval;
            if (_scrollRect == null) _scrollRect = content.GetComponentInParent<ScrollRect>();
            if (storeScrollPosition) StoreCurrentScrollPosition();
            if (_tab == 3 && !gm.CanViewBusinessDebug) _tab = 0;

            ClearChildren(content);
            EnsureTabRow(gm.CanViewBusinessDebug);
            if (gm.CanViewBusinessDebug)
                MakeText("调试权限：已开启", 12, TextAnchor.UpperLeft, 24f);
            switch (_tab)
            {
                case 1: RenderCustomerDetails(gm); break;
                case 2: RenderSync(gm); break;
                case 3: RenderDebug(gm); break;
                default: RenderOverview(gm); break;
            }
            Canvas.ForceUpdateCanvases();
            if (_scrollRect != null && _tab >= 0 && _tab < _tabScrollPositions.Length)
                _scrollRect.verticalNormalizedPosition = Mathf.Clamp01(_tabScrollPositions[_tab]);
        }

        private void EnsureTabRow(bool showDebug)
        {
            if (tabsRoot == null)
            {
                MakeTabRow(showDebug);
                return;
            }
            int expectedCount = showDebug ? 4 : 3;
            if (!_tabsBuilt || _tabsIncludeDebug != showDebug || tabsRoot.childCount != expectedCount)
            {
                ClearChildren(tabsRoot);
                _tabButtons.Clear();
                MakeTabRow(showDebug);
                _tabsBuilt = true;
                _tabsIncludeDebug = showDebug;
            }
            RefreshTabStyles();
        }

        private void ResetTabs()
        {
            _tabsBuilt = false;
            _tabsIncludeDebug = false;
            _tabButtons.Clear();
        }

        private static void ClearChildren(Transform root)
        {
            if (root == null) return;
            for (int i = root.childCount - 1; i >= 0; i--)
            {
                var child = root.GetChild(i).gameObject;
                child.SetActive(false);
                Destroy(child);
            }
        }

        private void StoreCurrentScrollPosition()
        {
            if (_scrollRect != null && _tab >= 0 && _tab < _tabScrollPositions.Length)
                _tabScrollPositions[_tab] = _scrollRect.verticalNormalizedPosition;
        }

        private void SwitchTab(int tab)
        {
            if (tab == _tab) return;
            StoreCurrentScrollPosition();
            _tab = tab;
            RefreshNow(false);
        }

        private void RefreshTabStyles()
        {
            foreach (var pair in _tabButtons)
                UiDefaults.StyleTabButton(pair.Value, pair.Key == _tab);
        }

        private void MakeTabRow(bool showDebug)
        {
            Transform parent;
            HorizontalLayoutGroup layout;
            LayoutElement le;
            if (tabsRoot != null)
            {
                parent = tabsRoot;
                layout = tabsRoot.GetComponent<HorizontalLayoutGroup>();
                if (layout == null) layout = tabsRoot.gameObject.AddComponent<HorizontalLayoutGroup>();
                le = tabsRoot.GetComponent<LayoutElement>();
                if (le == null) le = tabsRoot.gameObject.AddComponent<LayoutElement>();
            }
            else
            {
                var row = new GameObject("Tabs", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
                row.transform.SetParent(content, false);
                parent = row.transform;
                layout = row.GetComponent<HorizontalLayoutGroup>();
                le = row.GetComponent<LayoutElement>();
            }
            layout.spacing = 8f;
            layout.childControlWidth = true;
            layout.childForceExpandWidth = false;
            layout.childControlHeight = true;
            layout.childForceExpandHeight = true;
            le.minHeight = 38f;
            le.preferredHeight = 38f;
            MakeTabButton(parent, "概览", 0);
            MakeTabButton(parent, "顾客明细", 1);
            MakeTabButton(parent, "同步", 2);
            if (showDebug) MakeTabButton(parent, "调试", 3);
        }

        private void MakeTabButton(Transform parent, string label, int tab)
        {
            var button = DefaultControls.CreateButton(ResourcesForUi());
            button.name = $"Tab_{label}";
            button.transform.SetParent(parent, false);
            var rt = button.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(tab == 1 ? 118f : 92f, 32f);
            var le = button.GetComponent<LayoutElement>();
            if (le == null) le = button.gameObject.AddComponent<LayoutElement>();
            le.minWidth = tab == 1 ? 118f : 92f;
            le.preferredWidth = tab == 1 ? 118f : 92f;
            le.minHeight = 32f;
            le.preferredHeight = 32f;
            var buttonComponent = button.GetComponent<Button>();
            UiDefaults.StyleTabButton(buttonComponent, _tab == tab);
            _tabButtons[tab] = buttonComponent;
            var text = button.GetComponentInChildren<Text>();
            if (text != null)
            {
                text.text = label;
                text.font = FontForUi();
                text.fontSize = 14;
                text.horizontalOverflow = HorizontalWrapMode.Overflow;
                text.verticalOverflow = VerticalWrapMode.Truncate;
            }
            buttonComponent.onClick.AddListener(() => SwitchTab(tab));
        }

        private void RenderOverview(GameManager gm)
        {
            var report = gm.DailyBusinessReport;
            MakeText("当日经营概览", 19, TextAnchor.UpperLeft, 30f);
            MakeText(
                $"已服务 {report.servedCustomers} 位  离开 {report.expiredCustomers} 位  制作 {report.cookedDishes} 道\n" +
                $"树果折价 +{report.berryValue} 币  食材成本 -{report.ingredientCost} 币  净收益估算 {report.EstimatedNetCoins} 币\n" +
                $"招募喜爱度 +{report.recruitAffectionGain}  进化喜爱度 +{report.evolutionAffectionGain}",
                14,
                TextAnchor.UpperLeft,
                78f);
            MakeText(
                $"今日畅销：{FormatDailySpecials(gm.CurrentBusinessSession?.snapshot?.daily_specials)}\n" +
                $"菜品多样性：{report.UniqueDishCount} 种  畅销命中 {report.dailySpecialHits} 次  新菜奖励 {report.newDishBonusHits} 次  多样性奖励 {report.diversityBonusHits} 次\n" +
                $"外送订单：{report.deliveryOrdersCompleted} 笔  羁绊奖励：{FormatBondSourceMap(report.bondBonusBerriesBySource)}",
                13,
                TextAnchor.UpperLeft,
                76f);
            MakeText($"菜品销量：{FormatMap(report.dishSales, true)}", 13, TextAnchor.UpperLeft, 52f);
            MakeText($"树果收入：{FormatMap(report.berriesEarned, false)}", 13, TextAnchor.UpperLeft, 52f);
            MakeText($"食材消耗：{FormatMap(report.ingredientsSpent, false)}", 13, TextAnchor.UpperLeft, 52f);
            MakeText($"待确认树果展示：{gm.PendingOptimisticBerryTotal} 个", 13, TextAnchor.UpperLeft, 28f);
        }

        private void RenderCustomerDetails(GameManager gm)
        {
            MakeText("顾客结算明细", 19, TextAnchor.UpperLeft, 30f);
            var items = gm.BusinessSettlementLogs;
            if (items == null || items.Count == 0)
            {
                MakeText("暂无已确认顾客结算。", 14, TextAnchor.UpperLeft, 32f);
                return;
            }
            for (int i = items.Count - 1; i >= 0; i--)
            {
                var item = items[i];
                string shiny = item.isShiny ? "闪光 " : "";
                string chain = item.sameChainBonusApplied ? " 同链加成" : "";
                string market = $"{(item.dailySpecialHit ? " 畅销" : "")}{(item.newDishToday ? " 新菜" : "")}";
                string bondEffects = FormatSettlementEffects(item);
                string economy = item.recipeCostCoins > 0
                    ? $"成本{item.recipeCostCoins}币 评价系数{item.qualityFactor:0.###} 基础利润{item.baseProfitCoins}币 利润加成+{item.profitBonusRate * 100f:0.#}%\n" +
                      $"目标{item.targetGrossCoins}币 实付折价{item.paidCoinValue}币 预计利润{item.estimatedProfitCoins:+#;-#;0}币\n"
                    : $"偏好{item.preferenceScore} 菜品×{item.dishValueMultiplier:0.##} 畅销×{item.dailySpecialBonusMultiplier:0.##} 多样×{item.diversityBonusMultiplier:0.##}\n";
                string multiplierLabel = item.recipeCostCoins > 0 ? "利润倍率" : "最终";
                MakeText(
                    $"{FormatHour(item.gameHour)}  {shiny}{item.speciesName}  {GameManager.DishName(item.dishId)}\n" +
                    $"支付 {item.berry}×{item.berryQty}  速度{item.speedScore} 剩余耐心{item.remainingPatienceRatio * 100f:0}% / 好评线{item.ratingGreenThreshold * 100f:0}% / 中评线{item.ratingYellowThreshold * 100f:0}%\n" +
                    economy +
                    $"{multiplierLabel}×{item.finalBerryMultiplier:0.##} 羁绊×{item.berryMultiplier:0.##}{chain}{market}{bondEffects}\n" +
                    $"招募 +{item.recruitAffectionGain} ({item.recruitAffectionCurrent}/{item.recruitAffectionCap})  进化 +{item.evolutionAffectionGain}",
                    13,
                    TextAnchor.UpperLeft,
                    116f);
            }
        }

        private void RenderSync(GameManager gm)
        {
            MakeText("营业同步状态", 19, TextAnchor.UpperLeft, 30f);
            var session = gm.CurrentBusinessSession;
            var pending = gm.PendingBusinessChunk;
            MakeText(string.IsNullOrEmpty(gm.BusinessSyncStatus) ? "同步：暂无" : $"同步：{gm.BusinessSyncStatus}", 14, TextAnchor.UpperLeft, 38f);
            if (session != null)
            {
                MakeText(
                    $"会话 {ShortId(session.session_id)}  状态 {session.status}\n" +
                    $"已确认 chunk {session.last_confirmed_chunk}  时间 {FormatHour(session.last_confirmed_game_hour)}  规则 {session.rules_version}",
                    13,
                    TextAnchor.UpperLeft,
                    58f);
            }
            else
            {
                MakeText("当前没有进行中的批量营业会话。", 13, TextAnchor.UpperLeft, 32f);
            }
            if (pending != null)
            {
                MakeText(
                    $"待提交 chunk {pending.chunk_index}  {FormatHour(pending.from_game_hour)} → {FormatHour(pending.to_game_hour)}\n" +
                    $"制作 {pending.cooked_dishes?.Length ?? 0}  服务 {pending.served_customers?.Length ?? 0}  离开 {pending.expired_customers?.Length ?? 0}  重试 {gm.BusinessChunkRetryCount}",
                    13,
                    TextAnchor.UpperLeft,
                    58f);
            }
            MakeText($"待确认树果展示：{gm.PendingOptimisticBerryTotal} 个", 13, TextAnchor.UpperLeft, 28f);
            RenderRecentLogs(gm);
        }

        private void RenderRecentLogs(GameManager gm)
        {
            MakeText("最近日志", 16, TextAnchor.UpperLeft, 28f);
            var logs = gm.BusinessLogEntries;
            if (logs == null || logs.Count == 0)
            {
                MakeText("暂无日志。", 13, TextAnchor.UpperLeft, 28f);
                return;
            }
            int count = 0;
            for (int i = logs.Count - 1; i >= 0 && count < 20; i--, count++)
            {
                var item = logs[i];
                MakeText($"{FormatHour(item.gameHour)} [{item.category}] {(item.confirmed ? "已确认" : "待确认")}  {item.message}", 12, TextAnchor.UpperLeft, 28f);
            }
        }

        private void RenderDebug(GameManager gm)
        {
            MakeText("营业调试", 19, TextAnchor.UpperLeft, 30f);
            MakeButton(_debugLoading ? "刷新中..." : "刷新服务端审计", async () => await RefreshDebug(gm), !_debugLoading);
            if (!string.IsNullOrEmpty(_debugError))
                MakeText($"调试接口失败：{_debugError}", 13, TextAnchor.UpperLeft, 38f);
            if (_debugSnapshot == null)
            {
                MakeText("尚未读取服务端调试摘要。", 13, TextAnchor.UpperLeft, 32f);
                return;
            }

            var session = _debugSnapshot.session;
            if (session != null)
            {
                MakeText(
                    $"会话 {ShortId(session.session_id)}  状态 {session.status}  checksum {_debugSnapshot.session_checksum_preview}\n" +
                    $"最后确认 chunk {session.last_confirmed_chunk}  时间 {FormatHour(session.last_confirmed_game_hour)}  异常 {session.anomaly_reason ?? "-"}",
                    12,
                    TextAnchor.UpperLeft,
                    58f);
            }
            if (_debugSnapshot.latest_chunk != null)
            {
                var chunk = _debugSnapshot.latest_chunk;
                MakeText(
                    $"最近 chunk {chunk.chunk_index}  {FormatHour(chunk.from_game_hour)} → {FormatHour(chunk.to_game_hour)}  {chunk.status}\n" +
                    $"checksum {chunk.previous_checksum_preview} → {chunk.checksum_preview}  异常 {chunk.anomaly_reason ?? "-"}",
                    12,
                    TextAnchor.UpperLeft,
                    58f);
                MakeText($"summary\n{JsonBlock(chunk.server_summary)}", 11, TextAnchor.UpperLeft, 112f);
                MakeText($"audit\n{JsonBlock(chunk.audit)}", 11, TextAnchor.UpperLeft, 180f);
            }
            if (_debugSnapshot.last_rejected_chunk_audit != null)
                MakeText($"最近拒绝\n{JsonBlock(_debugSnapshot.last_rejected_chunk_audit)}", 11, TextAnchor.UpperLeft, 180f);
            if (_debugSnapshot.finish_audit != null)
                MakeText($"打烊审计\n{JsonBlock(_debugSnapshot.finish_audit)}", 11, TextAnchor.UpperLeft, 140f);
        }

        private async System.Threading.Tasks.Task RefreshDebug(GameManager gm)
        {
            if (gm == null || _debugLoading) return;
            _debugLoading = true;
            _debugError = "";
            Refresh();
            _debugSnapshot = await gm.FetchBusinessDebugSnapshot();
            _debugLoading = false;
            if (_debugSnapshot == null)
                _debugError = ApiClient.Instance != null ? ApiClient.Instance.LastErrorDetail : "无法连接服务器";
            Refresh();
        }

        private Button MakeButton(string label, UnityEngine.Events.UnityAction action, bool interactable = true)
        {
            var go = DefaultControls.CreateButton(ResourcesForUi());
            go.name = $"Button_{label}";
            go.transform.SetParent(content, false);
            var le = go.AddComponent<LayoutElement>();
            le.preferredHeight = 32f;
            var button = go.GetComponent<Button>();
            UiDefaults.StyleButton(button);
            button.interactable = interactable;
            if (action != null) button.onClick.AddListener(action);
            var text = go.GetComponentInChildren<Text>();
            if (text != null)
            {
                text.text = label;
                text.font = FontForUi();
                text.fontSize = 14;
            }
            return button;
        }

        private Text MakeText(string text, int size, TextAnchor alignment, float preferredHeight)
        {
            var go = new GameObject("Text", typeof(RectTransform), typeof(Text), typeof(LayoutElement));
            go.transform.SetParent(content, false);
            var t = go.GetComponent<Text>();
            t.text = text;
            t.font = FontForUi();
            t.fontSize = size;
            t.alignment = alignment;
            t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            UiDefaults.StyleText(t, secondary: size <= 12);
            var le = go.GetComponent<LayoutElement>();
            le.preferredHeight = preferredHeight;
            return t;
        }

        private static string FormatMap(Dictionary<string, int> map, bool dishNames)
        {
            if (map == null || map.Count == 0) return "-";
            var sb = new StringBuilder();
            foreach (var kv in map)
            {
                if (sb.Length > 0) sb.Append("  ");
                sb.Append(dishNames ? GameManager.DishName(kv.Key) : kv.Key).Append('×').Append(kv.Value);
            }
            return sb.ToString();
        }

        private static string FormatBondSourceMap(Dictionary<string, Dictionary<string, int>> map)
        {
            if (map == null || map.Count == 0) return "-";
            var sb = new StringBuilder();
            AppendBondSource(sb, map, "grass", "草");
            AppendBondSource(sb, map, "dragon", "龙");
            AppendBondSource(sb, map, "fairy", "妖精");
            AppendBondSource(sb, map, "flying", "飞行");
            AppendBondSource(sb, map, "articuno", "急冻鸟");
            AppendBondSource(sb, map, "moltres", "火焰鸟");
            foreach (var kv in map)
            {
                if (kv.Key == "grass" || kv.Key == "dragon" || kv.Key == "fairy" || kv.Key == "flying"
                    || kv.Key == "articuno" || kv.Key == "moltres") continue;
                AppendBondSource(sb, map, kv.Key, kv.Key);
            }
            return sb.Length > 0 ? sb.ToString() : "-";
        }

        private static string FormatSettlementEffects(BusinessSettlementLogEntry item)
        {
            if (item == null) return "";
            var effects = new List<string>();
            if (item.cookSource == "auto") effects.Add($"自动厨房#{item.autoSlotIndex + 1}");
            if (item.instantCookApplied) effects.Add("电系瞬间出餐");
            if (item.ingredientRefundApplied) effects.Add("毒系食材回收");
            if (item.articunoBestRatingApplied)
            {
                var bonuses = new List<string>();
                if (item.articunoBonusBerries > 0) bonuses.Add($"树果+{item.articunoBonusBerries}");
                if (item.articunoRecruitAffectionBonus > 0) bonuses.Add($"招募喜爱度+{item.articunoRecruitAffectionBonus}");
                if (item.articunoEvolutionAffectionBonus > 0) bonuses.Add($"进化喜爱度+{item.articunoEvolutionAffectionBonus}");
                effects.Add(bonuses.Count > 0 ? $"急冻鸟好评({string.Join("/", bonuses)})" : "急冻鸟好评");
            }
            if (item.zapdosCookMultiplier > 0f && item.zapdosCookMultiplier < 0.999f)
                effects.Add($"闪电鸟制作×{item.zapdosCookMultiplier:0.##}");
            if (item.moltresBonusBerries > 0)
                effects.Add($"火焰鸟利润×{item.moltresBerryMultiplier:0.##}(+{item.moltresBonusBerries})");
            var mewtwoTasks = new List<string>();
            if (item.mewtwoCookBoostApplied) mewtwoTasks.Add("制作");
            if (item.mewtwoServeBoostApplied) mewtwoTasks.Add("送餐");
            if (item.mewtwoClearBoostApplied) mewtwoTasks.Add("清理");
            if (mewtwoTasks.Count > 0) effects.Add($"超梦加速{string.Join("/", mewtwoTasks)}");
            if (item.dragonEveningBonusApplied)
                effects.Add($"龙系利润×{item.dragonEveningMultiplier:0.##}(+{item.dragonEveningBonusBerries})");
            if (item.fairyTipBerries > 0) effects.Add($"妖精小费+{item.fairyTipBerries}");
            return effects.Count > 0 ? $" {string.Join(" ", effects)}" : "";
        }

        private static void AppendBondSource(StringBuilder sb, Dictionary<string, Dictionary<string, int>> map, string key, string label)
        {
            if (map == null || !map.TryGetValue(key, out var bonus) || bonus == null || bonus.Count == 0) return;
            string text = FormatMap(bonus, false);
            if (text == "-") return;
            if (sb.Length > 0) sb.Append("  ");
            sb.Append(label).Append(':').Append(text);
        }

        private static string FormatDailySpecials(BusinessDailySpecialDto[] specials)
        {
            if (specials == null || specials.Length == 0) return "-";
            var sb = new StringBuilder();
            foreach (var special in specials)
            {
                if (special == null) continue;
                if (sb.Length > 0) sb.Append("  ");
                string name = !string.IsNullOrEmpty(special.display_name) ? special.display_name : GameManager.DishName(special.dish_id);
                sb.Append(name).Append('×').Append(special.bonus_multiplier.ToString("0.##"));
            }
            return sb.Length > 0 ? sb.ToString() : "-";
        }

        private static string JsonBlock(Dictionary<string, object> value)
        {
            if (value == null || value.Count == 0) return "-";
            try { return JsonConvert.SerializeObject(value, Formatting.Indented); }
            catch { return value.ToString(); }
        }

        private static string FormatHour(float hour)
        {
            int h = Mathf.FloorToInt(hour);
            int m = Mathf.Clamp(Mathf.RoundToInt((hour - h) * 60f), 0, 59);
            return $"{h:00}:{m:00}";
        }

        private static string ShortId(string value)
        {
            if (string.IsNullOrEmpty(value) || value.Length <= 8) return value ?? "-";
            return value.Substring(0, 8);
        }

        private Font FontForUi()
        {
            if (_font == null) _font = UiDefaults.GetDefaultFont();
            return _font;
        }

        private DefaultControls.Resources ResourcesForUi()
        {
            if (_res.standard != null) return _res;
            _res = UiDefaults.CreateDefaultControlsResources();
            return _res;
        }
    }
}
