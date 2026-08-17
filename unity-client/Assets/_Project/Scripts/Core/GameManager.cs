using System;
using System.Collections;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using UnityEngine;
using PokemonPicnic.Data;
using PokemonPicnic.Economy;
using PokemonPicnic.Online;
using PokemonPicnic.UI;

namespace PokemonPicnic.Core
{
    public class BusinessLogEntry
    {
        public int day;
        public float gameHour;
        public string category;
        public string message;
        public bool confirmed;
    }

    public class BusinessSettlementLogEntry
    {
        public int day;
        public float gameHour;
        public string customerId;
        public string speciesName;
        public bool isShiny;
        public string dishId;
        public string berry;
        public int berryQty;
        public int speedScore;
        public float remainingPatienceRatio;
        public float ratingGreenThreshold;
        public float ratingYellowThreshold;
        public int preferenceScore;
        public bool sameChainBonusApplied;
        public float berryMultiplier;
        public float dishValueMultiplier;
        public float dailySpecialBonusMultiplier;
        public float diversityBonusMultiplier;
        public float finalBerryMultiplier;
        public bool dailySpecialHit;
        public bool newDishToday;
        public bool instantCookApplied;
        public bool ingredientRefundApplied;
        public string cookSource;
        public int autoSlotIndex = -1;
        public bool articunoBestRatingApplied;
        public int articunoBonusBerries;
        public int articunoRecruitAffectionBonus;
        public int articunoEvolutionAffectionBonus;
        public float zapdosCookMultiplier;
        public float moltresBerryMultiplier;
        public int moltresBonusBerries;
        public bool mewtwoCookBoostApplied;
        public bool mewtwoServeBoostApplied;
        public bool mewtwoClearBoostApplied;
        public int fairyTipBerries;
        public float dragonEveningMultiplier;
        public bool dragonEveningBonusApplied;
        public int dragonEveningBonusBerries;
        public int recipeCostCoins;
        public float qualityFactor = 1f;
        public int baseProfitCoins;
        public float profitBonusRate;
        public int targetGrossCoins;
        public int paidCoinValue;
        public int estimatedProfitCoins;
        public int recruitAffectionGain;
        public int recruitAffectionCurrent;
        public int recruitAffectionCap;
        public int evolutionAffectionGain;
    }

    public class BusinessDailyReport
    {
        public int servedCustomers;
        public int expiredCustomers;
        public int cookedDishes;
        public int berryValue;
        public int ingredientCost;
        public int recruitAffectionGain;
        public int evolutionAffectionGain;
        public int dailySpecialHits;
        public int newDishBonusHits;
        public int diversityBonusHits;
        public int deliveryOrdersCompleted;
        public readonly Dictionary<string, int> dishSales = new();
        public readonly Dictionary<string, int> berriesEarned = new();
        public readonly Dictionary<string, int> ingredientsSpent = new();
        public readonly Dictionary<string, int> bondBonusBerries = new();
        public readonly Dictionary<string, Dictionary<string, int>> bondBonusBerriesBySource = new();

        public int EstimatedNetCoins => berryValue - ingredientCost;
        public int UniqueDishCount => dishSales.Count;

        public void Clear()
        {
            servedCustomers = 0;
            expiredCustomers = 0;
            cookedDishes = 0;
            berryValue = 0;
            ingredientCost = 0;
            recruitAffectionGain = 0;
            evolutionAffectionGain = 0;
            dailySpecialHits = 0;
            newDishBonusHits = 0;
            diversityBonusHits = 0;
            deliveryOrdersCompleted = 0;
            dishSales.Clear();
            berriesEarned.Clear();
            ingredientsSpent.Clear();
            bondBonusBerries.Clear();
            bondBonusBerriesBySource.Clear();
        }
    }

    public class BusinessDailyReportSnapshot
    {
        public int servedCustomers;
        public int expiredCustomers;
        public int cookedDishes;
        public int berryValue;
        public int ingredientCost;
        public int recruitAffectionGain;
        public int evolutionAffectionGain;
        public int dailySpecialHits;
        public int newDishBonusHits;
        public int diversityBonusHits;
        public int deliveryOrdersCompleted;
        public Dictionary<string, int> dishSales = new();
        public Dictionary<string, int> berriesEarned = new();
        public Dictionary<string, int> ingredientsSpent = new();
        public Dictionary<string, int> bondBonusBerries = new();
        public Dictionary<string, Dictionary<string, int>> bondBonusBerriesBySource = new();
    }

    public class BusinessObservabilityCache
    {
        public string session_id;
        public int day;
        public List<BusinessLogEntry> logs = new();
        public List<BusinessSettlementLogEntry> settlements = new();
        public BusinessDailyReportSnapshot report = new();
    }

    public class BerrySaleLine
    {
        public string berry;
        public int qty;
        public int unitPrice;
        public int earnedCoins;
    }

    public class BerrySaleSummary
    {
        public bool completed;
        public int coinsBefore;
        public int coinsAfter;
        public string error;
        public readonly List<BerrySaleLine> lines = new();

        public int TotalQty
        {
            get
            {
                int total = 0;
                foreach (var line in lines) total += Mathf.Max(0, line.qty);
                return total;
            }
        }

        public int TotalEarned
        {
            get
            {
                int total = 0;
                foreach (var line in lines) total += Mathf.Max(0, line.earnedCoins);
                return total;
            }
        }
    }

    /// <summary>
    /// 游戏总控：持有玩家经济状态（Wallet / 树果 / 食材背包），
    /// 负责启动时从服务端拉取状态、定期回写会话，并作为各系统的中枢被引用。
    /// P4：买/卖经 Shop 走服务端权威，本地为副本。
    /// </summary>
    public class GameManager : Singleton<GameManager>
    {
        [SerializeField] private Wallet wallet = new Wallet(300);
        [SerializeField] private Inventory berries = new Inventory();
        [SerializeField] private Inventory ingredients = new Inventory();
        [SerializeField] private Shop shop;
        [SerializeField] private float autoSyncInterval = 30f;
        [SerializeField] private bool useBatchBusinessMode = true;
        [SerializeField] private float businessChunkRetrySeconds = 5f;

        private SessionState _pendingSession; // 登录拉取的会话存档，待 DayCycle 激活后恢复
        private DayCycle _dayCycle;           // DayCycle 注册自身，用于存/读会话
        private bool _sessionReady;           // 会话已恢复完成，允许 sync 写回（防恢复前误覆盖真实存档）
        private bool _deferPendingBusinessSession; // Business 存档先等 /business/current，避免普通存档抢先打烊
        private PlayerP5State _p5State;
        private bool _applyingRemoteState;
        private int _stateVersion;
        private static readonly BondModifiersDto _defaultBondModifiers = new BondModifiersDto();
        private const float DefaultBusinessEndHour = 20f;
        private const float DefaultBusinessChunkTargetSeconds = 10f;
        private const float BusinessChunkJitterSeconds = 2f;
        private const float BusinessChunkMinimumDelaySeconds = 6f;
        private const float BusinessChunkEventToleranceHours = 0.02f;
        private const string PendingBusinessChunkPrefKey = "pp_business_pending_chunk_v1";
        private const string LegacyBusinessObservabilityPrefKey = "pp_business_observability_v1";
        private const string BusinessObservabilityPrefKeyPrefix = "pp_business_observability_v2_player_";
        private int _currentPlayerId;
        private const float BusinessActiveStaminaCost = 8f;
        private const float BusinessCookStaminaCost = 2f;
        private const float BusinessServiceStaminaCost = 1f;

        private BusinessSessionDto _businessSession;
        private BusinessChunkRequest _pendingBusinessChunk;
        private const int MaxBusinessLogEntries = 100;
        private readonly List<BusinessLogEntry> _businessLogEntries = new();
        private readonly List<BusinessSettlementLogEntry> _businessSettlementLogs = new();
        private readonly BusinessDailyReport _businessDailyReport = new();
        private string _businessObservabilitySessionId;
        private readonly List<BusinessSpeedSegmentDto> _businessSpeedSegments = new();
        private readonly List<BusinessDishCookResultDto> _pendingCookedDishes = new();
        private readonly List<BusinessCustomerServiceResultDto> _pendingServedCustomers = new();
        private readonly List<BusinessCustomerExpiredResultDto> _pendingExpiredCustomers = new();
        private readonly HashSet<string> _pendingBusinessCustomerIds = new();
        private readonly HashSet<string> _pendingBusinessCookCustomerIds = new();
        private readonly Dictionary<string, int> _optimisticBerries = new();
        private readonly Dictionary<int, float> _optimisticStaminaCosts = new();
        private float _businessChunkStartRealTime;
        private float _businessChunkStartGameHour = 8f;
        private float _businessNextChunkDueRealTime;
        private float _businessSegmentStartRealTime;
        private int _businessSegmentSpeed = 1;
        private bool _businessSubmittingChunk;
        private bool _businessFinishing;
        private bool _businessSyncInterrupted;
        private bool _pendingBusinessChunkRestoredFromDisk;
        private int _businessChunkRetryCount;
#if !UNITY_EDITOR
        private bool _quitFlushInProgress;
        private bool _allowQuitAfterBusinessFlush;
#endif
        private float _lastBusinessRetryTime;
        private static readonly BusinessScoringSnapshotDto _defaultBusinessScoring = new BusinessScoringSnapshotDto();

        private class PersistedBusinessChunk
        {
            public string session_id;
            public string checksum;
            public int chunk_index;
            public float saved_game_hour;
            public long saved_unix_ms;
            public BusinessChunkRequest chunk;
        }

        public Wallet Wallet => wallet;
        public Inventory Berries => berries;
        public Inventory Ingredients => ingredients;
        public Shop Shop => shop;
        public PlayerP5State P5State => _p5State;
        public BondModifiersDto BondModifiers => IsBusinessSessionActive(_businessSession)
            ? _businessSession?.snapshot?.bond_modifiers ?? _p5State?.bond_modifiers ?? _defaultBondModifiers
            : _p5State?.bond_modifiers ?? _defaultBondModifiers;
        public int StateVersion => _stateVersion;
        public int CurrentPlayerId => _currentPlayerId;
        public bool IsStateVersionCurrent(int version) => _stateVersion == version;
        public int UnlockedDishTier => Mathf.Clamp(_p5State?.restaurant_progress?.max_dish_tier ?? 1, 1, 5);
        public bool SecretSpiceUnlocked => _p5State?.restaurant_progress != null
                                           && _p5State.restaurant_progress.secret_spice_event_unlocked;
        public bool BatchBusinessModeEnabled => useBatchBusinessMode;
        public bool UseBatchBusinessMode => useBatchBusinessMode && ApiClient.Instance != null && ApiClient.Instance.IsLoggedIn;
        public bool IsBusinessBatchActive => UseBatchBusinessMode && IsBusinessSessionActive(_businessSession);
        public bool BusinessSyncShouldPause => IsBusinessBatchActive && (_businessSubmittingChunk || _pendingBusinessChunk != null || _businessFinishing || _businessSyncInterrupted);
        public float BusinessLastConfirmedGameHour => _businessSession != null ? _businessSession.last_confirmed_game_hour : 8f;
        public float BusinessEndGameHour => Mathf.Clamp(
            _businessSession?.snapshot?.bond_modifiers?.business_end_game_hour ?? DefaultBusinessEndHour,
            DefaultBusinessEndHour,
            24f);
        public float CurrentGameHour => _dayCycle != null ? Mathf.Clamp(_dayCycle.CurrentHour, 0f, 24f) : BusinessLastConfirmedGameHour;
        public BusinessCustomerEventDto[] BusinessCustomerTimeline => _businessSession?.snapshot?.customer_timeline;
        public BusinessSessionDto CurrentBusinessSession => _businessSession;
        public BusinessChunkRequest PendingBusinessChunk => _pendingBusinessChunk;
        public IReadOnlyList<BusinessLogEntry> BusinessLogEntries => _businessLogEntries;
        public IReadOnlyList<BusinessSettlementLogEntry> BusinessSettlementLogs => _businessSettlementLogs;
        public BusinessDailyReport DailyBusinessReport => _businessDailyReport;
        public List<Inventory.Entry> DisplayBerryEntries => BuildDisplayBerryEntries();
        public string BusinessSyncStatus { get; private set; } = "";
        public bool CanViewBusinessDebug { get; private set; }
        public int BusinessChunkRetryCount => _businessChunkRetryCount;
        public int PendingOptimisticBerryTotal
        {
            get
            {
                int total = 0;
                foreach (var kv in _optimisticBerries) total += kv.Value;
                return total;
            }
        }
        public bool CanEditRoster => _dayCycle == null
                                     || _dayCycle.CurrentPhase == DayCycle.Phase.Ready
                                     || _dayCycle.CurrentPhase == DayCycle.Phase.Closed;
        public bool CanSellBerries => _dayCycle == null
                                      || _dayCycle.CurrentPhase == DayCycle.Phase.Ready
                                      || _dayCycle.CurrentPhase == DayCycle.Phase.Closed;
        public bool HasSellableBerries
        {
            get
            {
                foreach (var e in berries.entries)
                {
                    if (e.count > 0 && BerryCatalog.PriceOf(e.key) > 0) return true;
                }
                return false;
            }
        }

        public bool HasRequiredBusinessStaff(out string message)
        {
            message = "";
            if (_p5State?.pokemon == null || _p5State.pokemon.Length == 0) return true;

            bool hasChef = false;
            bool hasWaiter = false;
            foreach (var pokemon in _p5State.pokemon)
            {
                if (pokemon == null || !pokemon.is_active) continue;
                if (string.Equals(pokemon.staff_role, "chef", StringComparison.OrdinalIgnoreCase))
                    hasChef = true;
                if (string.Equals(pokemon.staff_role, "waiter", StringComparison.OrdinalIgnoreCase))
                    hasWaiter = true;
            }

            bool hasAutoKitchen = Mathf.Max(0, BondModifiers?.auto_kitchen_slots ?? 0) > 0;
            if ((hasChef || hasAutoKitchen) && hasWaiter) return true;
            if (!hasChef && !hasAutoKitchen && !hasWaiter) message = "当前阵容缺少厨师和服务生，不能开店";
            else if (!hasChef && !hasAutoKitchen) message = "当前阵容至少需要 1 名厨师宝可梦或自动厨房才能开店";
            else message = "当前阵容至少需要 1 名服务生宝可梦才能开店";
            return false;
        }

        public bool HasZeroStaminaActivePokemon(out string message)
        {
            message = "";
            if (_p5State?.pokemon == null || _p5State.pokemon.Length == 0) return false;

            var names = new List<string>();
            foreach (var pokemon in _p5State.pokemon)
            {
                if (pokemon == null || !pokemon.is_active || pokemon.stamina > 0f) continue;
                string name = pokemon.species?.name_cn ?? pokemon.species_id ?? "宝可梦";
                names.Add($"{name}#{pokemon.id}");
            }

            if (names.Count == 0) return false;
            int shown = Math.Min(names.Count, 5);
            string list = string.Join("、", names.GetRange(0, shown));
            if (names.Count > shown) list += $" 等 {names.Count} 只";
            message = $"{list} 体力为 0，营业效率会降低为 1/2。是否仍然开始营业？";
            return true;
        }

        /// <summary>任何经济状态变化时触发，供 UI 刷新。</summary>
        public event Action OnStateChanged;
        /// <summary>切用户/登出时触发，供顾客、厨房等运行时系统清掉旧玩家现场。</summary>
        public event Action OnLocalStateReset;
        /// <summary>批量营业回滚到服务端确认点时触发，只清空顾客/厨房运行时演出。</summary>
        public event Action OnBusinessRuntimeReset;

        protected override void Awake()
        {
            base.Awake();
            ingredients.SetKeyNormalizer(IngredientCatalog.NormalizeKey);
            // 窗口失焦（切到别的程序）时游戏继续运行，不暂停
            Application.runInBackground = true;
#if !UNITY_EDITOR
            Application.wantsToQuit += HandleWantsToQuit;
#endif
            // 兜底：若平台不允许拦截退出，只能尽力发起一次同步，不能保证完成。
            Application.quitting += HandleApplicationQuitting;
            wallet.OnChanged += _ => NotifyStateChanged();
            berries.OnChanged += () => NotifyStateChanged();
            ingredients.OnChanged += () => NotifyStateChanged();
        }

        private void HandleApplicationQuitting()
        {
            PersistCurrentBusinessProgress(CurrentGameHour);
            _ = FlushBeforeLeavingGame();
        }

        private void Start()
        {
            StartCoroutine(Bootstrap());
        }

        private async void OnEnable()
        {
            if (ApiClient.Instance != null && ApiClient.Instance.IsLoggedIn)
            {
                await RefreshRemoteState();
            }
        }

        private IEnumerator Bootstrap()
        {
            if (ApiClient.Instance != null && ApiClient.Instance.IsLoggedIn)
            {
                int stateVersion = _stateVersion;
                var task = ApiClient.Instance.GetMeAsync();
                yield return new WaitUntil(() => task.IsCompleted);
                if (!IsStateVersionCurrent(stateVersion)) yield break;
                if (task.Result != null) ApplyRemoteState(task.Result);
            }
            if (autoSyncInterval > 0f)
                StartCoroutine(SyncLoop());
        }

        private IEnumerator SyncLoop()
        {
            var wait = new WaitForSeconds(autoSyncInterval);
            while (true)
            {
                yield return wait;
                SyncToServer();
            }
        }

        /// <summary>野餐结算入口：顾客付树果（P4 服务端权威，只增）。得果后即时存会话，防关窗口时间倒流刷钱。</summary>
        public async void EarnBerries(string key, int amount)
        {
            if (amount <= 0 || shop == null) return;
            int stateVersion = _stateVersion;
            try
            {
                var r = await ApiClient.Instance.EarnBerriesAsync(key, amount);
                if (!IsStateVersionCurrent(stateVersion)) return;
                if (r != null) berries.FromDict(r.berries); // 用服务端权威值校正
                SyncToServer(); // 即时存会话(天/阶段/时刻)，与经济同快照
            }
            catch { Debug.LogWarning("[GameManager] 得果失败：服务端未记录本次树果"); }
        }

        public void ApplyRemoteState(PlayerDto dto)
        {
            if (dto == null) return;
            _currentPlayerId = Mathf.Max(0, dto.id);
            _applyingRemoteState = true;
            try
            {
                wallet.Set(dto.coins);
                if (dto.berries != null) berries.FromDict(dto.berries);
                if (dto.ingredients != null) ingredients.FromDict(dto.ingredients);
                _p5State = dto.p5;
                CanViewBusinessDebug = dto.capabilities != null && dto.capabilities.can_view_business_debug;
                _pendingSession = dto.session_state; // 会话存档，待 DayCycle 激活后恢复
                _deferPendingBusinessSession = IsBusinessSessionState(_pendingSession);
                // 若 DayCycle 已注册，立即恢复（切换用户/重连时 DayCycle.Start 已跑过，不会自动 Restore）
                if (_dayCycle != null && !_deferPendingBusinessSession) ApplyPendingSession(_dayCycle);
            }
            finally
            {
                _applyingRemoteState = false;
            }
            OnStateChanged?.Invoke();
            // 便于联调查看：Console 会打印同步结果（币/树果/食材）
            Debug.Log($"[GameManager] 同步玩家状态 → 用户={dto.username} 币={wallet.coins} " +
                      $"树果种类={berries.entries.Count} 食材种类={ingredients.entries.Count} " +
                      $"调试权限={(CanViewBusinessDebug ? "开" : "关")}" +
                      (dto.session_state != null ? "  含会话存档" : ""));
            RefreshBusinessSessionFromServer();
        }

        /// <summary>登出/切用户时重置本地状态（币/树果/食材清零 + DayCycle 回初始 + 清待恢复会话）。</summary>
        public void ResetLocalState()
        {
            _stateVersion++;
            _applyingRemoteState = true;
            try
            {
                wallet.Set(0);
                berries.Clear();
                ingredients.Clear();
                _p5State = null;
                CanViewBusinessDebug = false;
                _pendingSession = null;
                _deferPendingBusinessSession = false;
                _sessionReady = false; // 重置期间禁止 sync 写回会话
                ClearPersistedPendingBusinessChunk();
                ClearBusinessSession();
                ClearBusinessObservability();
                _currentPlayerId = 0;
                if (_dayCycle != null) _dayCycle.ResetToInitial();
            }
            finally
            {
                _applyingRemoteState = false;
            }
            OnLocalStateReset?.Invoke();
            OnStateChanged?.Invoke();
            Debug.Log("[GameManager] 本地状态已重置（登出/切用户）");
        }

        /// <summary>单独购买某种食材 qty 份（P4 服务端权威）。成功后本地据返回更新。</summary>
        public async System.Threading.Tasks.Task<bool> BuyIngredient(string name, int qty = 1)
        {
            ApiClient.Instance?.ClearLastError();
            if (qty <= 0 || !IngredientCatalog.IsUnlocked(name, UnlockedDishTier, SecretSpiceUnlocked)) return false;
            if (shop == null) return false;
            bool ok = await shop.BuyIngredientAsync(name, qty);
            if (ok && IngredientCatalog.IsSecretSpice(name)) await RefreshRemoteState();
            return ok;
        }

        /// <summary>按菜品购买：买该菜品所有食材各 qty 份（服务端权威，整单原子提交）。</summary>
        public async System.Threading.Tasks.Task<bool> BuyByDish(string dishId, int qty)
        {
            ApiClient.Instance?.ClearLastError();
            var need = RecipeBook.IngredientsOf(dishId);
            if (need == null || qty <= 0 || shop == null) return false;
            if (!RecipeBook.CanBuyBundle(dishId, UnlockedDishTier, SecretSpiceUnlocked)) return false;
            bool ok = await shop.BuyDishAsync(dishId, qty);
            if (ok && RecipeBook.HasSecretIngredient(dishId)) await RefreshRemoteState();
            return ok;
        }

        /// <summary>原子购买预购单中的食材组合。整单失败时服务端不会扣币或加料。</summary>
        public async System.Threading.Tasks.Task<bool> BuyIngredients(Dictionary<string, int> ingredients)
        {
            ApiClient.Instance?.ClearLastError();
            if (ingredients == null || ingredients.Count == 0 || shop == null) return false;

            bool hasSecretSpice = false;
            var request = new Dictionary<string, int>();
            foreach (var item in ingredients)
            {
                if (item.Value <= 0 || !IngredientCatalog.IsUnlocked(item.Key, UnlockedDishTier, SecretSpiceUnlocked))
                    return false;
                request[item.Key] = item.Value;
                hasSecretSpice |= IngredientCatalog.IsSecretSpice(item.Key);
            }

            bool ok = await shop.BuyIngredientsAsync(request);
            if (ok && hasSecretSpice) await RefreshRemoteState();
            return ok;
        }

        /// <summary>按食材原始买入价回收背包库存。</summary>
        public async System.Threading.Tasks.Task<bool> SellIngredient(string name, int qty)
        {
            ApiClient.Instance?.ClearLastError();
            if (qty <= 0 || IngredientCatalog.PriceOf(name) <= 0 || ingredients.Get(name) < qty || shop == null)
                return false;
            return await shop.SellIngredientAsync(name, qty) != null;
        }

        /// <summary>服务端权威扣除做菜食材。成功后本地据返回更新。</summary>
        public async System.Threading.Tasks.Task<bool> CookDish(string dishId)
        {
            if (!RecipeBook.Has(dishId) || DishCatalog.TierOf(dishId) > UnlockedDishTier || shop == null) return false;
            return await shop.CookDishAsync(dishId);
        }

        /// <summary>P5 顾客结算：服务端按顾客 species、出餐速度、偏好档结算树果/喜爱度。</summary>
        public async System.Threading.Tasks.Task<SettleCustomerResult> SettleCustomer(string visitId, string dishId, int speedScore)
        {
            if (string.IsNullOrEmpty(visitId))
            {
                Debug.LogWarning("[GameManager] 顾客缺少服务端票据，无法结算树果和喜爱度");
                return null;
            }
            if (ApiClient.Instance == null || !ApiClient.Instance.IsLoggedIn) return null;
            int stateVersion = _stateVersion;
            var r = await ApiClient.Instance.SettleCustomerAsync(visitId, dishId, speedScore);
            if (!IsStateVersionCurrent(stateVersion)) return null;
            if (r == null)
            {
                Debug.LogWarning($"[GameManager] 顾客结算失败：{ApiClient.Instance.LastErrorDetail}");
                return null;
            }
            if (r.berries != null) berries.FromDict(r.berries);
            await RefreshRemoteState();
            SyncToServer();
            return r;
        }

        public async System.Threading.Tasks.Task<bool> StartBusinessSession(int day, float startGameHour, int currentSpeed)
        {
            if (!UseBatchBusinessMode) return true;
            if (IsBusinessBatchActive)
            {
                BeginBusinessChunkTracking(_businessSession.last_confirmed_game_hour, currentSpeed);
                return true;
            }

            int stateVersion = _stateVersion;
            ClearBusinessSession();
            ClearBusinessObservability();
            BusinessSyncStatus = "正在创建营业会话...";
            AddBusinessLog("同步", "正在创建营业会话", false);
            NotifyStateChanged();

            var result = await ApiClient.Instance.StartBusinessAsync(day, startGameHour);
            if (!IsStateVersionCurrent(stateVersion)) return false;
            if (result?.session == null)
            {
                string startError = ApiClient.Instance != null
                    ? ApiClient.Instance.LastErrorOr("开店同步失败")
                    : "开店同步失败";
                var current = await ApiClient.Instance.GetCurrentBusinessAsync();
                if (IsStateVersionCurrent(stateVersion) && IsBusinessSessionActive(current?.session))
                {
                    ApplyBusinessSession(current.session, currentSpeed, "已恢复进行中的营业会话");
                    return true;
                }
                BusinessSyncStatus = startError;
                AddBusinessLog("开店失败", startError, false, startGameHour);
                Toast.Show(startError);
                NotifyStateChanged();
                return false;
            }

            ApplyBusinessSession(result.session, currentSpeed, "营业同步已开始");
            AddBusinessLog("同步", $"营业会话已开始：第 {result.session.day} 天", true);
            ShowBusinessStartWarnings(result.warnings);
            return true;
        }

        private static void ShowBusinessStartWarnings(string[] warnings)
        {
            if (warnings == null || warnings.Length == 0) return;
            foreach (var warning in warnings)
            {
                if (!string.IsNullOrEmpty(warning))
                    Toast.Show(warning, 4f);
            }
        }

        public void TickBusinessSession(float currentGameHour, int currentSpeed)
        {
            if (!IsBusinessBatchActive || _businessFinishing) return;

            if (_pendingBusinessChunk != null)
            {
                if (!_businessSubmittingChunk && Time.unscaledTime - _lastBusinessRetryTime >= Mathf.Max(1f, businessChunkRetrySeconds))
                    _ = SendPendingBusinessChunk(currentSpeed);
                return;
            }

            if (_businessSubmittingChunk) return;

            float toHour = Mathf.Clamp(currentGameHour, 0f, 24f);
            bool terminalSettlementAtMidnight = BusinessEndGameHour >= 24f - 0.001f
                                                && toHour >= 24f - 0.001f;
            if (!terminalSettlementAtMidnight && toHour <= _businessChunkStartGameHour + 0.001f) return;

            bool hasPendingResults = HasPendingBusinessResults();
            if (!hasPendingResults) return;

            bool reachedEnd = toHour >= BusinessEndGameHour - 0.001f;
            if (!reachedEnd && Time.unscaledTime < _businessNextChunkDueRealTime) return;

            var nextChunk = BuildBusinessChunkRequest(toHour);
            if (!BusinessChunkHasPayloadResults(nextChunk)) return;
            _pendingBusinessChunk = nextChunk;
            _pendingBusinessChunkRestoredFromDisk = false;
            PersistPendingBusinessChunk(_pendingBusinessChunk);
            _ = SendPendingBusinessChunk(currentSpeed);
        }

        public bool RecordBusinessCustomerServed(
            string customerId,
            string dishId,
            float servedGameHour,
            int speedScore,
            int workerId,
            int clearWorkerId,
            float deliveryStartedGameHour,
            float clearStartedGameHour,
            out string berry,
            out int berryQty)
        {
            berry = "";
            berryQty = 0;
            if (!IsBusinessBatchActive || string.IsNullOrEmpty(customerId) || string.IsNullOrEmpty(dishId)) return false;
            if (BusinessSyncShouldPause) return false;
            if (_pendingBusinessCustomerIds.Contains(customerId)) return false;
            _pendingBusinessCustomerIds.Add(customerId);
            _pendingServedCustomers.Add(new BusinessCustomerServiceResultDto
            {
                customer_id = customerId,
                dish_id = dishId,
                served_game_hour = Mathf.Clamp(servedGameHour, 0f, 24f),
                speed_score = Mathf.Clamp(speedScore, 1, 5),
                worker_id = Mathf.Max(0, workerId),
                clear_worker_id = Mathf.Max(0, clearWorkerId),
                delivery_started_game_hour = deliveryStartedGameHour >= 0f ? Mathf.Clamp(deliveryStartedGameHour, 0f, 24f) : (float?)null,
                clear_started_game_hour = clearStartedGameHour >= 0f ? Mathf.Clamp(clearStartedGameHour, 0f, 24f) : (float?)null,
            });
            if (TryEstimateBusinessBerry(customerId, dishId, speedScore, servedGameHour, out berry, out berryQty))
                AddOptimisticBerry(berry, berryQty);
            AddBusinessLog("待确认", $"顾客 {customerId} 已服务 {dishId}，等待 chunk 确认", false, servedGameHour);
            PersistCurrentBusinessProgress(servedGameHour);
            NotifyStateChanged();
            return true;
        }

        public bool RecordBusinessCustomerExpired(string customerId, float expiredGameHour)
        {
            if (!IsBusinessBatchActive || string.IsNullOrEmpty(customerId)) return false;
            if (BusinessSyncShouldPause) return false;
            if (_pendingBusinessCustomerIds.Contains(customerId)) return false;
            _pendingBusinessCustomerIds.Add(customerId);
            _pendingExpiredCustomers.Add(new BusinessCustomerExpiredResultDto
            {
                customer_id = customerId,
                expired_game_hour = Mathf.Clamp(expiredGameHour, 0f, 24f),
            });
            _businessDailyReport.expiredCustomers++;
            AddBusinessLog("顾客离开", $"顾客 {customerId} 等待超时离开", false, expiredGameHour);
            PersistCurrentBusinessProgress(expiredGameHour);
            NotifyStateChanged();
            return true;
        }

        private bool TryEstimateBusinessBerry(string customerId, string dishId, int speedScore, float servedGameHour, out string berry, out int berryQty)
        {
            berry = "";
            berryQty = 0;
            var e = FindBusinessCustomerEvent(customerId);
            if (e == null || e.species == null) return false;

            int preferenceScore = 5;
            if (e.wants != null)
            {
                for (int i = 0; i < e.wants.Length; i++)
                {
                    var wanted = e.wants[i];
                    if (wanted == null || wanted.dish_id != dishId) continue;
                    preferenceScore = wanted.preference_score > 0 ? wanted.preference_score : PreferenceScoreByRank(i);
                    break;
                }
            }

            berry = BerryForSpeciesStage(e.species.stage);
            var scoring = _businessSession?.snapshot?.scoring ?? _defaultBusinessScoring;
            float chainMultiplier = HasActiveSameChain(e.species) ? Mathf.Max(1f, scoring.same_chain_bonus_multiplier) : 1f;
            float bondBerryMultiplier = Mathf.Max(0f, (_businessSession?.snapshot?.bond_modifiers ?? BondModifiers)?.berry_multiplier ?? 1f);
            float dishValueMultiplier = DishValueMultiplier(dishId);
            float dailySpecialMultiplier = IsDailySpecialDish(dishId)
                ? Mathf.Max(1f, _businessSession?.snapshot?.dish_economy?.daily_special_bonus_multiplier ?? 1f)
                : 1f;
            float diversityMultiplier = EstimateDiversityMultiplier(dishId);
            var bondModifiers = _businessSession?.snapshot?.bond_modifiers ?? BondModifiers;
            int effectiveSpeedScore = bondModifiers != null && bondModifiers.articuno_best_rating
                ? 5
                : Mathf.Clamp(speedScore, 1, 5);
            float dragonMultiplier = servedGameHour >= 18f
                ? Mathf.Max(1f, bondModifiers?.evening_berry_multiplier ?? 1f)
                : 1f;
            float moltresMultiplier = Mathf.Max(1f, bondModifiers?.moltres_berry_multiplier ?? 1f);
            var economySnapshot = _businessSession?.snapshot?.dish_economy;
            if (economySnapshot != null && economySnapshot.settlement_model == "cost_profit_v2")
            {
                BusinessDishModifierDto modifier = null;
                economySnapshot.dish_modifiers?.TryGetValue(dishId, out modifier);
                int recipeCost = modifier != null && modifier.recipe_cost_coins > 0
                    ? modifier.recipe_cost_coins
                    : RecipeBook.RealCost(dishId);
                float profitRate = modifier != null ? Mathf.Max(0f, modifier.base_profit_rate) : 0f;
                int serviceFee = modifier != null ? Mathf.Max(0, modifier.tier_service_fee_coins) : 0;
                int baseScore = effectiveSpeedScore + preferenceScore;
                int qualityMin = economySnapshot.quality_score_min;
                int qualityMax = Mathf.Max(qualityMin + 1, economySnapshot.quality_score_max);
                float quality = Mathf.Clamp(
                    (baseScore - qualityMin) / (float)(qualityMax - qualityMin),
                    Mathf.Max(0f, economySnapshot.quality_factor_min),
                    1f);
                int baseProfit = Mathf.Max(1, Mathf.CeilToInt((recipeCost * profitRate + serviceFee) * quality));
                float stageBonus = 0f;
                if (economySnapshot.customer_stage_profit_bonus != null)
                    economySnapshot.customer_stage_profit_bonus.TryGetValue(e.species.stage.ToString(), out stageBonus);
                float bonusRate = Mathf.Max(0f, chainMultiplier - 1f)
                                  + Mathf.Max(0f, bondBerryMultiplier - 1f)
                                  + Mathf.Max(0f, dailySpecialMultiplier - 1f)
                                  + Mathf.Max(0f, diversityMultiplier - 1f)
                                  + Mathf.Max(0f, dragonMultiplier - 1f)
                                  + Mathf.Max(0f, moltresMultiplier - 1f)
                                  + Mathf.Max(0f, stageBonus);
                float profitMultiplier = Mathf.Min(
                    Mathf.Max(1f, economySnapshot.max_profit_multiplier),
                    1f + bonusRate);
                int targetCoins = recipeCost + Mathf.CeilToInt(baseProfit * profitMultiplier);
                int berryPrice = BerryCatalog.PriceOf(berry);
                if (economySnapshot.berry_sell_prices != null
                    && economySnapshot.berry_sell_prices.TryGetValue(berry, out int snapshotPrice)
                    && snapshotPrice > 0)
                    berryPrice = snapshotPrice;
                berryQty = Mathf.Max(1, Mathf.CeilToInt(targetCoins / (float)Mathf.Max(1, berryPrice)))
                           + Mathf.Max(0, bondModifiers?.flat_berry_tip ?? 0);
            }
            else
            {
                float raw = (effectiveSpeedScore + preferenceScore)
                            * Mathf.Max(0f, scoring.berry_quantity_multiplier)
                            * chainMultiplier
                            * bondBerryMultiplier
                            * dishValueMultiplier
                            * dailySpecialMultiplier
                            * diversityMultiplier
                            * dragonMultiplier
                            * moltresMultiplier;
                berryQty = Mathf.Max(1, Mathf.CeilToInt(raw)) + Mathf.Max(0, bondModifiers?.flat_berry_tip ?? 0);
            }
            return !string.IsNullOrEmpty(berry);
        }

        private float DishValueMultiplier(string dishId)
        {
            var modifiers = _businessSession?.snapshot?.dish_economy?.dish_modifiers;
            if (modifiers != null && !string.IsNullOrEmpty(dishId) && modifiers.TryGetValue(dishId, out var modifier) && modifier != null)
                return Mathf.Max(0f, modifier.value_multiplier);
            return 1f;
        }

        private bool IsDailySpecialDish(string dishId)
        {
            var specials = _businessSession?.snapshot?.daily_specials;
            if (specials == null || string.IsNullOrEmpty(dishId)) return false;
            foreach (var special in specials)
                if (special != null && special.dish_id == dishId) return true;
            return false;
        }

        private float EstimateDiversityMultiplier(string dishId)
        {
            var economy = _businessSession?.snapshot?.dish_economy;
            if (economy == null) return 1f;
            bool isNewDish = !_businessDailyReport.dishSales.ContainsKey(dishId);
            int unique = _businessDailyReport.UniqueDishCount + (isNewDish ? 1 : 0);
            float multiplier = 1f;
            if (economy.diversity_bonus_steps != null)
            {
                foreach (var kv in economy.diversity_bonus_steps)
                {
                    if (!int.TryParse(kv.Key, out int threshold)) continue;
                    if (unique >= threshold) multiplier = Mathf.Max(multiplier, kv.Value);
                }
            }
            if (isNewDish) multiplier *= Mathf.Max(1f, economy.new_dish_bonus_multiplier);
            return Mathf.Max(1f, multiplier);
        }

        private BusinessCustomerEventDto FindBusinessCustomerEvent(string customerId)
        {
            var timeline = BusinessCustomerTimeline;
            if (timeline == null) return null;
            foreach (var e in timeline)
                if (e != null && e.customer_id == customerId) return e;
            return null;
        }

        private static int PreferenceScoreByRank(int rank)
        {
            switch (rank)
            {
                case 0: return 5;
                case 1: return 3;
                default: return 2;
            }
        }

        private static string BerryForSpeciesStage(int stage)
        {
            switch (stage)
            {
                case 1: return "苹野果";
                case 2: return "木子果";
                case 4: return "文柚果";
                default: return "橙橙果";
            }
        }

        private bool HasActiveSameChain(PokemonSpeciesDto target)
        {
            if (target == null || _p5State?.pokemon == null) return false;
            foreach (var pokemon in _p5State.pokemon)
            {
                if (pokemon == null || !pokemon.is_active) continue;
                if (SameEvolutionChain(pokemon.species_id, target)) return true;
            }
            return false;
        }

        private bool SameEvolutionChain(string speciesId, PokemonSpeciesDto target)
        {
            if (target == null || string.IsNullOrEmpty(speciesId)) return false;
            var chain = new HashSet<string>();
            CollectChainIds(target, chain);
            return chain.Contains(speciesId);
        }

        private void CollectChainIds(PokemonSpeciesDto species, HashSet<string> result)
        {
            if (species == null || string.IsNullOrEmpty(species.id) || result.Contains(species.id)) return;
            result.Add(species.id);
            if (!string.IsNullOrEmpty(species.p_stage_id))
                CollectChainIds(FindKnownSpecies(species.p_stage_id), result);
            if (species.n_stage_ids == null) return;
            foreach (var nextId in species.n_stage_ids)
                CollectChainIds(FindKnownSpecies(nextId), result);
        }

        private PokemonSpeciesDto FindKnownSpecies(string speciesId)
        {
            if (string.IsNullOrEmpty(speciesId)) return null;
            if (_p5State?.pokemon != null)
            {
                foreach (var pokemon in _p5State.pokemon)
                    if (pokemon?.species != null && pokemon.species.id == speciesId) return pokemon.species;
            }
            var timeline = BusinessCustomerTimeline;
            if (timeline != null)
            {
                foreach (var e in timeline)
                    if (e?.species != null && e.species.id == speciesId) return e.species;
            }
            var unlocked = _businessSession?.snapshot?.unlocked_species;
            if (unlocked != null)
            {
                foreach (var species in unlocked)
                    if (species != null && species.id == speciesId) return species;
            }
            return null;
        }

        private void AddOptimisticBerry(string berry, int qty)
        {
            if (string.IsNullOrEmpty(berry) || qty <= 0) return;
            _optimisticBerries[berry] = _optimisticBerries.TryGetValue(berry, out var current) ? current + qty : qty;
        }

        private List<Inventory.Entry> BuildDisplayBerryEntries()
        {
            var merged = new Dictionary<string, int>();
            foreach (var e in berries.entries)
                merged[e.key] = e.count;
            foreach (var kv in _optimisticBerries)
                merged[kv.Key] = (merged.TryGetValue(kv.Key, out var current) ? current : 0) + kv.Value;

            var result = new List<Inventory.Entry>();
            foreach (var kv in merged)
                if (kv.Value > 0) result.Add(new Inventory.Entry { key = kv.Key, count = kv.Value });
            return result;
        }

        public bool ReserveBusinessDishIngredients(
            string dishId,
            string businessCustomerId = null,
            float cookedGameHour = -1f,
            int workerId = 0,
            string cookSource = "staff",
            int autoSlotIndex = -1)
        {
            if (!IsBusinessBatchActive || string.IsNullOrEmpty(dishId)) return false;
            if (BusinessSyncShouldPause) return false;
            bool shouldRecordCook = !string.IsNullOrEmpty(businessCustomerId);
            if (shouldRecordCook && _pendingBusinessCookCustomerIds.Contains(businessCustomerId)) return false;
            if (shouldRecordCook)
            {
                var eventDto = FindBusinessCustomerEvent(businessCustomerId);
                if (!string.IsNullOrEmpty(eventDto?.cooked_dish_id))
                    return eventDto.cooked_dish_id == dishId;
            }
            var need = RecipeBook.IngredientsOf(dishId);
            if (need == null) return false;
            foreach (var kv in need)
                if (!ingredients.HasEnough(kv.Key, kv.Value)) return false;
            bool ingredientRefundApplied = shouldRecordCook && PoisonIngredientRefundApplies(businessCustomerId, dishId);
            if (!ingredientRefundApplied)
            {
                foreach (var kv in need)
                    ingredients.Remove(kv.Key, kv.Value);
            }
            if (shouldRecordCook)
            {
                _pendingBusinessCookCustomerIds.Add(businessCustomerId);
                _pendingCookedDishes.Add(new BusinessDishCookResultDto
                {
                    customer_id = businessCustomerId,
                    dish_id = dishId,
                    cooked_game_hour = Mathf.Clamp(cookedGameHour >= 0f ? cookedGameHour : CurrentGameHour, 0f, 24f),
                    worker_id = Mathf.Max(0, workerId),
                    cook_source = cookSource == "auto" ? "auto" : "staff",
                    auto_slot_index = cookSource == "auto" && autoSlotIndex >= 0 ? autoSlotIndex : (int?)null,
                });
                if (cookSource != "auto")
                    AddOptimisticStaminaCost(workerId, StaminaCostForPokemon(workerId, BusinessCookStaminaCost, "cook"));
                string savedIngredients = ingredientRefundApplied ? FormatIngredientCounts(need) : "";
                string refundText = ingredientRefundApplied ? $"，毒系回收命中：{savedIngredients}" : "";
                AddBusinessLog("制作", $"开始制作 {dishId}（顾客 {businessCustomerId}{refundText}）", false, cookedGameHour >= 0f ? cookedGameHour : CurrentGameHour);
                if (ingredientRefundApplied)
                    Toast.Show($"毒系回收：订单 {businessCustomerId} 节省 {savedIngredients}", 3f);
                PersistCurrentBusinessProgress(cookedGameHour >= 0f ? cookedGameHour : CurrentGameHour);
            }
            NotifyStateChanged();
            return true;
        }

        public void RecordBusinessSpeedChange(int newSpeed)
        {
            if (!IsBusinessBatchActive)
            {
                _businessSegmentSpeed = Mathf.Max(1, newSpeed);
                return;
            }

            if (_pendingBusinessChunk == null && !_businessSubmittingChunk && !_businessFinishing)
                AppendBusinessSpeedSegment(Time.unscaledTime);

            _businessSegmentSpeed = Mathf.Clamp(newSpeed, 1, Mathf.Max(1, _businessSession.max_speed));
            _businessSegmentStartRealTime = Time.unscaledTime;
            NotifyStateChanged();
        }

        public async System.Threading.Tasks.Task<bool> FinishBusinessSession(float finalGameHour)
        {
            if (!IsBusinessBatchActive) return true;

            if (_pendingBusinessChunk != null && !_businessSubmittingChunk)
                await SendPendingBusinessChunk(_businessSegmentSpeed);

            if (_pendingBusinessChunk == null && !_businessSubmittingChunk && ShouldSubmitFinalBusinessChunk(finalGameHour))
            {
                var finalChunk = BuildBusinessChunkRequest(Mathf.Min(24f, Mathf.Max(finalGameHour, _businessChunkStartGameHour + 0.001f)));
                if (BusinessChunkHasPayloadResults(finalChunk))
                {
                    _pendingBusinessChunk = finalChunk;
                    _pendingBusinessChunkRestoredFromDisk = false;
                    PersistPendingBusinessChunk(_pendingBusinessChunk);
                    await SendPendingBusinessChunk(_businessSegmentSpeed);
                }
            }

            if (_pendingBusinessChunk != null || _businessSubmittingChunk)
            {
                Toast.Show("营业数据仍在同步，稍后再打烊");
                return false;
            }

            int stateVersion = _stateVersion;
            _businessFinishing = true;
            _businessSyncInterrupted = false;
            BusinessSyncStatus = "正在同步打烊结算...";
            AddBusinessLog("打烊", "正在同步打烊结算", false, finalGameHour);
            NotifyStateChanged();

            float authoritativeFinalGameHour = Mathf.Clamp(
                Mathf.Max(finalGameHour, _businessSession.last_confirmed_game_hour),
                0f,
                24f);
            var result = await ApiClient.Instance.FinishBusinessAsync(
                _businessSession.session_id,
                authoritativeFinalGameHour,
                _businessSession.checksum);

            _businessFinishing = false;
            if (!IsStateVersionCurrent(stateVersion)) return false;
            if (result?.session == null)
            {
                _businessSyncInterrupted = true;
                BusinessSyncStatus = "打烊同步失败，等待重试";
                AddBusinessLog("打烊失败", string.IsNullOrEmpty(ApiClient.Instance.LastErrorDetail) ? BusinessSyncStatus : ApiClient.Instance.LastErrorDetail, false, finalGameHour);
                Toast.Show(string.IsNullOrEmpty(ApiClient.Instance.LastErrorDetail) ? "打烊同步失败" : ApiClient.Instance.LastErrorDetail);
                NotifyStateChanged();
                return false;
            }

            ApplyBusinessFinishResult(result);
            ClearPersistedPendingBusinessChunk();
            ClearBusinessSession();
            BusinessSyncStatus = "营业同步完成";
            AddBusinessLog("打烊", "营业数据已结算", true, finalGameHour);
            Toast.Show("营业数据已结算");
            NotifyStateChanged();
            return true;
        }

        private bool ShouldSubmitFinalBusinessChunk(float finalGameHour)
        {
            if (_businessSession == null) return false;
            if (!HasPendingBusinessResults()) return false;
            if (BusinessEndGameHour >= 24f - 0.001f && finalGameHour >= 24f - 0.001f)
                return true;
            return finalGameHour > _businessChunkStartGameHour + 0.001f;
        }

        private bool HasPendingBusinessResults()
        {
            return _pendingCookedDishes.Count > 0 || _pendingServedCustomers.Count > 0 || _pendingExpiredCustomers.Count > 0;
        }

        private void PersistCurrentBusinessProgress(float toGameHour)
        {
            if (!IsBusinessBatchActive || !HasPendingBusinessResults()) return;
            var chunk = _pendingBusinessChunk;
            if (chunk == null)
            {
                float safeToHour = Mathf.Min(24f, Mathf.Max(toGameHour, _businessChunkStartGameHour + 0.001f));
                chunk = BuildBusinessChunkRequest(safeToHour);
            }
            if (!BusinessChunkHasPayloadResults(chunk)) return;
            PersistPendingBusinessChunk(chunk);
        }

        private void PersistPendingBusinessChunk(BusinessChunkRequest chunk)
        {
            if (chunk == null || string.IsNullOrEmpty(chunk.session_id)) return;
            try
            {
                var stored = new PersistedBusinessChunk
                {
                    session_id = chunk.session_id,
                    checksum = chunk.previous_server_checksum,
                    chunk_index = chunk.chunk_index,
                    saved_game_hour = chunk.to_game_hour,
                    saved_unix_ms = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                    chunk = chunk,
                };
                PlayerPrefs.SetString(PendingBusinessChunkPrefKey, JsonConvert.SerializeObject(stored));
                PlayerPrefs.Save();
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[GameManager] 保存待同步营业段失败：{ex.Message}");
            }
        }

        private BusinessChunkRequest LoadPersistedPendingBusinessChunk(BusinessSessionDto session)
        {
            if (session == null || string.IsNullOrEmpty(session.session_id)) return null;
            string raw = PlayerPrefs.GetString(PendingBusinessChunkPrefKey, "");
            if (string.IsNullOrEmpty(raw)) return null;
            try
            {
                var stored = JsonConvert.DeserializeObject<PersistedBusinessChunk>(raw);
                var chunk = stored?.chunk;
                if (chunk == null || stored.session_id != session.session_id || chunk.session_id != session.session_id)
                {
                    ClearPersistedPendingBusinessChunk();
                    return null;
                }
                if (chunk.chunk_index <= session.last_confirmed_chunk)
                {
                    ClearPersistedPendingBusinessChunk();
                    return null;
                }
                if (chunk.chunk_index != session.last_confirmed_chunk + 1
                    || Mathf.Abs(chunk.from_game_hour - session.last_confirmed_game_hour) > 0.02f
                    || chunk.previous_server_checksum != session.checksum)
                {
                    ClearPersistedPendingBusinessChunk();
                    return null;
                }
                chunk.client_summary ??= new BusinessChunkSummaryDto();
                chunk.speed_segments ??= Array.Empty<BusinessSpeedSegmentDto>();
                chunk.cooked_dishes ??= Array.Empty<BusinessDishCookResultDto>();
                chunk.served_customers ??= Array.Empty<BusinessCustomerServiceResultDto>();
                chunk.expired_customers ??= Array.Empty<BusinessCustomerExpiredResultDto>();
                FilterBusinessChunkPayloadToRange(chunk);
                if (!BusinessChunkHasPayloadResults(chunk))
                {
                    ClearPersistedPendingBusinessChunk();
                    return null;
                }
                return chunk;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[GameManager] 读取待同步营业段失败，已清理：{ex.Message}");
                ClearPersistedPendingBusinessChunk();
                return null;
            }
        }

        private bool RestorePersistedPendingBusinessChunk(BusinessSessionDto session)
        {
            var chunk = LoadPersistedPendingBusinessChunk(session);
            if (chunk == null) return false;
            _pendingBusinessChunk = chunk;
            _pendingBusinessChunkRestoredFromDisk = true;
            _businessSubmittingChunk = false;
            _businessSyncInterrupted = false;
            _lastBusinessRetryTime = Time.unscaledTime - Mathf.Max(1f, businessChunkRetrySeconds);
            BusinessSyncStatus = $"发现上次未确认营业段，准备补同步 chunk {chunk.chunk_index}";
            AddBusinessLog("恢复", $"发现上次未确认营业段，准备补同步 chunk {chunk.chunk_index}", false, chunk.to_game_hour);
            Debug.Log($"[GameManager] 已恢复本地待同步营业段：session={chunk.session_id} chunk={chunk.chunk_index} {chunk.from_game_hour:0.00}->{chunk.to_game_hour:0.00}");
            return true;
        }

        private void ClearPersistedPendingBusinessChunk()
        {
            if (!PlayerPrefs.HasKey(PendingBusinessChunkPrefKey)) return;
            PlayerPrefs.DeleteKey(PendingBusinessChunkPrefKey);
            PlayerPrefs.Save();
        }

        public async System.Threading.Tasks.Task<bool> FlushBeforeLeavingGame()
        {
            if (!IsBusinessBatchActive)
            {
                SyncToServer();
                return true;
            }

            if (_pendingBusinessChunk != null && !_businessSubmittingChunk)
                await SendPendingBusinessChunk(_businessSegmentSpeed);

            if (_pendingBusinessChunk == null && !_businessSubmittingChunk && ShouldSubmitFinalBusinessChunk(CurrentGameHour))
            {
                var leavingChunk = BuildBusinessChunkRequest(Mathf.Min(24f, Mathf.Max(CurrentGameHour, _businessChunkStartGameHour + 0.001f)));
                if (BusinessChunkHasPayloadResults(leavingChunk))
                {
                    _pendingBusinessChunk = leavingChunk;
                    _pendingBusinessChunkRestoredFromDisk = false;
                    PersistPendingBusinessChunk(_pendingBusinessChunk);
                    await SendPendingBusinessChunk(_businessSegmentSpeed);
                }
            }

            bool ok = _pendingBusinessChunk == null && !_businessSubmittingChunk && !_businessSyncInterrupted;
            if (ok) SyncToServer();
            return ok;
        }

#if !UNITY_EDITOR
        private bool HandleWantsToQuit()
        {
            if (_allowQuitAfterBusinessFlush || !IsBusinessBatchActive) return true;
            if (_quitFlushInProgress) return false;
            _quitFlushInProgress = true;
            BusinessSyncStatus = "正在同步营业数据，稍后退出...";
            NotifyStateChanged();
            _ = FlushAndQuitAfterBusinessSync();
            return false;
        }

        private async System.Threading.Tasks.Task FlushAndQuitAfterBusinessSync()
        {
            bool ok = await FlushBeforeLeavingGame();
            _quitFlushInProgress = false;
            if (!ok)
            {
                BusinessSyncStatus = "营业数据同步失败，请稍后重试退出";
                NotifyStateChanged();
                return;
            }
            _allowQuitAfterBusinessFlush = true;
            Application.Quit();
        }
#endif

        private async void RefreshBusinessSessionFromServer()
        {
            if (!UseBatchBusinessMode) return;
            int stateVersion = _stateVersion;
            var result = await ApiClient.Instance.GetCurrentBusinessAsync();
            if (!IsStateVersionCurrent(stateVersion)) return;
            if (result == null)
            {
                if (_deferPendingBusinessSession)
                {
                    _businessSyncInterrupted = true;
                    BusinessSyncStatus = string.IsNullOrEmpty(ApiClient.Instance.LastErrorDetail)
                        ? "营业会话恢复失败，等待重试"
                        : $"营业会话恢复失败：{ApiClient.Instance.LastErrorDetail}";
                    NotifyStateChanged();
                }
                return;
            }

            if (result.session == null)
            {
                if (_businessSession != null)
                {
                    ClearBusinessSession();
                    OnBusinessRuntimeReset?.Invoke();
                    NotifyStateChanged();
                }
                _deferPendingBusinessSession = false;
                if (_pendingSession != null && _dayCycle != null)
                    ApplyPendingSession(_dayCycle);
                await RestoreBusinessObservabilityFromServer(stateVersion, null);
                return;
            }

            if (IsBusinessSessionActive(result.session))
            {
                _pendingSession = null;
                _deferPendingBusinessSession = false;
                _sessionReady = true;
                bool shouldRestoreRuntime = result.expired
                                            || _businessSyncInterrupted
                                            || _businessSession == null
                                            || _businessSession.session_id != result.session.session_id
                                            || _dayCycle == null
                                            || _dayCycle.CurrentPhase != DayCycle.Phase.Business;
                string status = result.expired ? "营业会话已超时，已恢复到最后确认段" : "营业会话已恢复";
                if (shouldRestoreRuntime)
                {
                    ApplyBusinessSession(result.session, 1, status);
                    RestoreDayCycleToBusinessSession(result.session);
                    OnBusinessRuntimeReset?.Invoke();
                }
                else
                {
                    _businessSession = result.session;
                    _businessSyncInterrupted = false;
                    RebuildOptimisticBusinessStaminaCosts(includePending: true);
                    BusinessSyncStatus = status;
                    NotifyStateChanged();
                }
                _businessSyncInterrupted = result.expired;
                if (result.expired && !string.IsNullOrEmpty(result.detail)) Toast.Show(result.detail);
            }
            else
            {
                _deferPendingBusinessSession = false;
                bool shouldRestoreObservability = _businessSession == null
                                                  || _businessSession.session_id != result.session.session_id;
                _businessSession = result.session;
                if (shouldRestoreObservability)
                    RestoreBusinessObservability(result.session);
                _optimisticStaminaCosts.Clear();
                if (_pendingSession != null && _dayCycle != null)
                    ApplyPendingSession(_dayCycle);
                BusinessSyncStatus = string.IsNullOrEmpty(result.detail) ? $"营业会话状态：{result.session.status}" : result.detail;
                _businessSyncInterrupted = result.expired || result.session.status == "suspicious";
                NotifyStateChanged();
            }
            if (_businessObservabilitySessionId != result.session.session_id)
                await RestoreBusinessObservabilityFromServer(stateVersion, result.session.session_id);
        }

        private BusinessChunkRequest BuildBusinessChunkRequest(float toGameHour)
        {
            float fromHour = _businessChunkStartGameHour;
            float gameHours = Mathf.Max(0f, toGameHour - fromHour);
            var segments = BusinessSegmentsSnapshotForGameDelta(Time.unscaledTime, gameHours);
            float realElapsed = 0f;
            foreach (var segment in segments) realElapsed += Mathf.Max(0f, segment.real_seconds);
            var cooked = PendingCookedDishesForChunk(fromHour, toGameHour);
            var served = PendingServedCustomersForChunk(fromHour, toGameHour);
            var expired = PendingExpiredCustomersForChunk(fromHour, toGameHour);
            return new BusinessChunkRequest
            {
                session_id = _businessSession.session_id,
                chunk_index = _businessSession.last_confirmed_chunk + 1,
                from_game_hour = fromHour,
                to_game_hour = toGameHour,
                real_elapsed_seconds = realElapsed,
                speed_segments = segments.ToArray(),
                previous_server_checksum = _businessSession.checksum,
                client_summary = new BusinessChunkSummaryDto
                {
                    served_customers = served.Length,
                    dishes_cooked = cooked.Length,
                    game_hours = gameHours,
                    berries_earned = new Dictionary<string, int>(),
                    ingredients_spent = new Dictionary<string, int>(),
                    bond_bonus_berries = new Dictionary<string, int>(),
                    bond_bonus_berries_by_source = new Dictionary<string, Dictionary<string, int>>(),
                    note = "unity visual summary pending"
                },
                cooked_dishes = cooked,
                served_customers = served,
                expired_customers = expired
            };
        }

        private BusinessDishCookResultDto[] PendingCookedDishesForChunk(float fromHour, float toHour)
        {
            var result = new List<BusinessDishCookResultDto>();
            foreach (var item in _pendingCookedDishes)
            {
                if (item == null) continue;
                if (IsBusinessEventInChunk(item.cooked_game_hour, fromHour, toHour))
                    result.Add(item);
            }
            return result.ToArray();
        }

        private BusinessCustomerServiceResultDto[] PendingServedCustomersForChunk(float fromHour, float toHour)
        {
            var result = new List<BusinessCustomerServiceResultDto>();
            foreach (var item in _pendingServedCustomers)
            {
                if (item == null) continue;
                if (IsBusinessEventInChunk(item.served_game_hour, fromHour, toHour))
                    result.Add(item);
            }
            return result.ToArray();
        }

        private BusinessCustomerExpiredResultDto[] PendingExpiredCustomersForChunk(float fromHour, float toHour)
        {
            var result = new List<BusinessCustomerExpiredResultDto>();
            foreach (var item in _pendingExpiredCustomers)
            {
                if (item == null) continue;
                if (HasPendingServedCustomer(item.customer_id)) continue;
                if (IsBusinessEventInChunk(item.expired_game_hour, fromHour, toHour))
                    result.Add(item);
            }
            return result.ToArray();
        }

        private bool HasPendingServedCustomer(string customerId)
        {
            if (string.IsNullOrEmpty(customerId)) return false;
            foreach (var item in _pendingServedCustomers)
                if (item != null && item.customer_id == customerId) return true;
            return false;
        }

        private static bool IsBusinessEventInChunk(float eventHour, float fromHour, float toHour)
        {
            return eventHour >= fromHour - BusinessChunkEventToleranceHours
                   && eventHour <= toHour + BusinessChunkEventToleranceHours;
        }

        private static bool BusinessChunkHasPayloadResults(BusinessChunkRequest chunk)
        {
            if (chunk == null) return false;
            return (chunk.cooked_dishes != null && chunk.cooked_dishes.Length > 0)
                   || (chunk.served_customers != null && chunk.served_customers.Length > 0)
                   || (chunk.expired_customers != null && chunk.expired_customers.Length > 0);
        }

        private static void FilterBusinessChunkPayloadToRange(BusinessChunkRequest chunk)
        {
            if (chunk == null) return;
            float fromHour = chunk.from_game_hour;
            float toHour = chunk.to_game_hour;

            var cooked = new List<BusinessDishCookResultDto>();
            foreach (var item in chunk.cooked_dishes ?? Array.Empty<BusinessDishCookResultDto>())
            {
                if (item != null && IsBusinessEventInChunk(item.cooked_game_hour, fromHour, toHour))
                    cooked.Add(item);
            }

            var served = new List<BusinessCustomerServiceResultDto>();
            foreach (var item in chunk.served_customers ?? Array.Empty<BusinessCustomerServiceResultDto>())
            {
                if (item != null && IsBusinessEventInChunk(item.served_game_hour, fromHour, toHour))
                    served.Add(item);
            }

            var expired = new List<BusinessCustomerExpiredResultDto>();
            var settledIds = new HashSet<string>();
            foreach (var item in served)
                if (!string.IsNullOrEmpty(item.customer_id)) settledIds.Add(item.customer_id);
            foreach (var item in chunk.expired_customers ?? Array.Empty<BusinessCustomerExpiredResultDto>())
            {
                if (item != null
                    && !settledIds.Contains(item.customer_id)
                    && IsBusinessEventInChunk(item.expired_game_hour, fromHour, toHour))
                    expired.Add(item);
            }

            chunk.cooked_dishes = cooked.ToArray();
            chunk.served_customers = served.ToArray();
            chunk.expired_customers = expired.ToArray();
            chunk.client_summary ??= new BusinessChunkSummaryDto();
            chunk.client_summary.dishes_cooked = chunk.cooked_dishes.Length;
            chunk.client_summary.served_customers = chunk.served_customers.Length;
        }

        private async System.Threading.Tasks.Task<bool> SendPendingBusinessChunk(int currentSpeed)
        {
            if (_pendingBusinessChunk == null || _businessSession == null) return true;
            if (_businessSubmittingChunk) return false;

            int stateVersion = _stateVersion;
            _businessSubmittingChunk = true;
            _businessSyncInterrupted = false;
            _lastBusinessRetryTime = Time.unscaledTime;
            BusinessSyncStatus = $"营业同步中：chunk {_pendingBusinessChunk.chunk_index}";
            NotifyStateChanged();

            var result = await ApiClient.Instance.SubmitBusinessChunkAsync(_pendingBusinessChunk);
            _businessSubmittingChunk = false;
            if (!IsStateVersionCurrent(stateVersion)) return false;

            if (result?.session == null)
            {
                _businessChunkRetryCount++;
                if (IsDeterministicBusinessChunkRejection(ApiClient.Instance != null ? ApiClient.Instance.LastStatusCode : 0))
                {
                    ClearPersistedPendingBusinessChunk();
                    AddBusinessLog("同步拒绝", string.IsNullOrEmpty(ApiClient.Instance.LastErrorDetail)
                        ? "chunk 被服务端拒绝，正在恢复"
                        : ApiClient.Instance.LastErrorDetail, false);
                    await RecoverBusinessSessionAfterRejectedChunk(currentSpeed);
                    return false;
                }
                _businessSyncInterrupted = true;
                BusinessSyncStatus = string.IsNullOrEmpty(ApiClient.Instance.LastErrorDetail)
                    ? "营业同步中断，等待重试"
                    : $"营业同步中断：{ApiClient.Instance.LastErrorDetail}";
                AddBusinessLog("同步失败", BusinessSyncStatus, false);
                Debug.LogWarning($"[GameManager] 批量营业 chunk 提交失败：{BusinessSyncStatus}");
                NotifyStateChanged();
                return false;
            }

            _businessChunkRetryCount = 0;
            bool restoredFromDisk = _pendingBusinessChunkRestoredFromDisk;
            var submittedChunk = _pendingBusinessChunk;
            ClearPersistedPendingBusinessChunk();
            _pendingBusinessChunk = null;
            _pendingBusinessChunkRestoredFromDisk = false;
            RemoveSubmittedBusinessPendingResults(submittedChunk);
            ApplyBusinessChunkResult(result);
            BeginBusinessChunkTracking(result.session.last_confirmed_game_hour, currentSpeed, initialDelay: false);
            if (restoredFromDisk)
                OnBusinessRuntimeReset?.Invoke();
            return true;
        }

        private void RemoveSubmittedBusinessPendingResults(BusinessChunkRequest submittedChunk)
        {
            if (submittedChunk == null)
            {
                RebuildBusinessPendingIndexes();
                return;
            }

            var cookedIds = new HashSet<string>();
            foreach (var item in submittedChunk.cooked_dishes ?? Array.Empty<BusinessDishCookResultDto>())
                if (!string.IsNullOrEmpty(item?.customer_id)) cookedIds.Add(item.customer_id);
            var servedIds = new HashSet<string>();
            foreach (var item in submittedChunk.served_customers ?? Array.Empty<BusinessCustomerServiceResultDto>())
                if (!string.IsNullOrEmpty(item?.customer_id)) servedIds.Add(item.customer_id);
            var expiredIds = new HashSet<string>();
            foreach (var item in submittedChunk.expired_customers ?? Array.Empty<BusinessCustomerExpiredResultDto>())
                if (!string.IsNullOrEmpty(item?.customer_id)) expiredIds.Add(item.customer_id);

            _pendingCookedDishes.RemoveAll(item => item == null || cookedIds.Contains(item.customer_id));
            _pendingServedCustomers.RemoveAll(item => item == null || servedIds.Contains(item.customer_id));
            _pendingExpiredCustomers.RemoveAll(item => item == null || expiredIds.Contains(item.customer_id));
            RebuildBusinessPendingIndexes();
        }

        private void RebuildBusinessPendingIndexes()
        {
            _pendingBusinessCustomerIds.Clear();
            foreach (var item in _pendingServedCustomers)
                if (!string.IsNullOrEmpty(item?.customer_id)) _pendingBusinessCustomerIds.Add(item.customer_id);
            foreach (var item in _pendingExpiredCustomers)
                if (!string.IsNullOrEmpty(item?.customer_id)) _pendingBusinessCustomerIds.Add(item.customer_id);

            _pendingBusinessCookCustomerIds.Clear();
            foreach (var item in _pendingCookedDishes)
                if (!string.IsNullOrEmpty(item?.customer_id)) _pendingBusinessCookCustomerIds.Add(item.customer_id);
        }

        private static bool IsDeterministicBusinessChunkRejection(int statusCode)
        {
            return statusCode == 400 || statusCode == 409 || statusCode == 422;
        }

        private async System.Threading.Tasks.Task RecoverBusinessSessionAfterRejectedChunk(int currentSpeed)
        {
            _pendingBusinessChunk = null;
            _pendingBusinessChunkRestoredFromDisk = false;
            _pendingCookedDishes.Clear();
            _pendingServedCustomers.Clear();
            _pendingExpiredCustomers.Clear();
            _pendingBusinessCustomerIds.Clear();
            _pendingBusinessCookCustomerIds.Clear();
            _optimisticBerries.Clear();
            ClearBusinessObservability();
            _businessSubmittingChunk = false;
            _businessSyncInterrupted = false;
            BusinessSyncStatus = "营业同步被服务端拒绝，正在恢复到最后确认点...";
            AddBusinessLog("恢复", "服务端拒绝当前营业段，已回到最后确认点", true);
            NotifyStateChanged();

            int stateVersion = _stateVersion;
            var current = ApiClient.Instance != null ? await ApiClient.Instance.GetCurrentBusinessAsync() : null;
            if (!IsStateVersionCurrent(stateVersion)) return;
            await RefreshRemoteState();
            if (!IsStateVersionCurrent(stateVersion)) return;

            if (IsBusinessSessionActive(current?.session))
            {
                _businessSession = current.session;
                RebuildOptimisticBusinessStaminaCosts(includePending: false);
                RestoreDayCycleToBusinessSession(current.session);
                BeginBusinessChunkTracking(current.session.last_confirmed_game_hour, currentSpeed);
                OnBusinessRuntimeReset?.Invoke();
                BusinessSyncStatus = "营业已恢复到最后确认点";
                Toast.Show("营业数据已恢复到上次确认点");
                NotifyStateChanged();
                return;
            }

            if (current?.session != null)
            {
                _businessSession = current.session;
                _optimisticStaminaCosts.Clear();
                OnBusinessRuntimeReset?.Invoke();
                BusinessSyncStatus = $"营业会话状态：{current.session.status}";
                Toast.Show("营业会话已停止，已恢复服务端确认状态");
                NotifyStateChanged();
                return;
            }

            ClearBusinessSession();
            OnBusinessRuntimeReset?.Invoke();
            BusinessSyncStatus = "营业会话已恢复为空";
            Toast.Show("营业会话已恢复到服务端状态");
            NotifyStateChanged();
        }

        private void RestoreDayCycleToBusinessSession(BusinessSessionDto session)
        {
            if (_dayCycle == null || session == null) return;
            _dayCycle.Restore(
                session.day,
                DayCycle.Phase.Business,
                session.last_confirmed_game_hour,
                session.last_confirmed_game_hour >= Mathf.Clamp(
                    session.snapshot?.bond_modifiers?.business_end_game_hour ?? DefaultBusinessEndHour,
                    DefaultBusinessEndHour,
                    24f) - 0.001f);
        }

        private void SyncDayCycleForwardToBusinessSession(BusinessSessionDto session)
        {
            if (_dayCycle == null || session == null || _dayCycle.CurrentPhase != DayCycle.Phase.Business) return;
            if (_dayCycle.CurrentHour + 0.02f >= session.last_confirmed_game_hour) return;
            RestoreDayCycleToBusinessSession(session);
        }

        private void ApplyBusinessSession(BusinessSessionDto session, int currentSpeed, string status)
        {
            _businessSession = session;
            RestoreBusinessObservability(session);
            _businessSyncInterrupted = false;
            _businessSubmittingChunk = false;
            _businessFinishing = false;
            _businessChunkRetryCount = 0;
            _pendingBusinessChunk = null;
            _pendingCookedDishes.Clear();
            _pendingServedCustomers.Clear();
            _pendingExpiredCustomers.Clear();
            _pendingBusinessCustomerIds.Clear();
            _pendingBusinessCookCustomerIds.Clear();
            _optimisticBerries.Clear();
            BusinessSyncStatus = status;
            AddBusinessLog("同步", status, true, session.last_confirmed_game_hour);
            string specials = FormatDailySpecials(session.snapshot?.daily_specials);
            if (!string.IsNullOrEmpty(specials))
                AddBusinessLog("今日畅销", specials, true, session.last_confirmed_game_hour);
            int deliveryCount = session.snapshot?.delivery_orders?.Length ?? 0;
            if (deliveryCount > 0)
                AddBusinessLog("外送订单", $"今日飞行外送 {deliveryCount} 笔", true, session.last_confirmed_game_hour);
            BeginBusinessChunkTracking(session.last_confirmed_game_hour, currentSpeed);
            RestorePersistedPendingBusinessChunk(session);
            RebuildOptimisticBusinessStaminaCosts(includePending: true);
            NotifyStateChanged();
        }

        private void ApplyBusinessChunkResult(BusinessChunkResult result)
        {
            float previousConfirmedHour = _businessSession != null
                ? _businessSession.last_confirmed_game_hour
                : result.session.last_confirmed_game_hour;
            _businessSession = result.session;
            RebuildOptimisticBusinessStaminaCosts(includePending: false);
            if (result.ingredients != null) ingredients.FromDict(result.ingredients);
            if (result.berries != null) berries.FromDict(result.berries);
            _optimisticBerries.Clear();
            PatchP5FromBusinessChunk(result.pokedex, result.restaurant_progress, result.updated_pokemon);
            ApplyBusinessChunkSummary(
                result.server_summary,
                result.customer_settlements != null && result.customer_settlements.Length > 0,
                previousConfirmedHour,
                result.session.last_confirmed_game_hour,
                result.session.snapshot?.delivery_orders);
            ApplyCustomerSettlementFeedback(result.customer_settlements);
            SyncDayCycleForwardToBusinessSession(result.session);
            var summary = result.server_summary;
            string served = summary != null ? $"服务 {summary.served_customers} 客" : "已确认";
            BusinessSyncStatus = $"{served}，同步到 {FormatGameHour(result.session.last_confirmed_game_hour)} 时";
            AddBusinessLog("同步", $"{served}，chunk {result.session.last_confirmed_chunk} 已确认", true, result.session.last_confirmed_game_hour);
            NotifyStateChanged();
        }

        private void ApplyBusinessChunkSummary(
            BusinessChunkSummaryDto summary,
            bool hasCustomerSettlements,
            float previousConfirmedHour,
            float currentConfirmedHour,
            BusinessDeliveryOrderDto[] deliveryOrders)
        {
            if (summary == null) return;
            _businessDailyReport.cookedDishes += Mathf.Max(0, summary.dishes_cooked);
            _businessDailyReport.deliveryOrdersCompleted += Mathf.Max(0, summary.delivery_orders_completed);
            AddIngredientCountMap(_businessDailyReport.ingredientsSpent, summary.ingredients_spent);
            if (summary.ingredients_spent != null)
            {
                foreach (var kv in summary.ingredients_spent)
                    _businessDailyReport.ingredientCost += Mathf.Max(0, kv.Value) * IngredientCatalog.PriceOf(kv.Key);
            }
            AddCountMap(_businessDailyReport.bondBonusBerries, summary.bond_bonus_berries);
            AddNestedCountMap(_businessDailyReport.bondBonusBerriesBySource, summary.bond_bonus_berries_by_source);

            if (!hasCustomerSettlements)
            {
                _businessDailyReport.servedCustomers += Mathf.Max(0, summary.served_customers);
                AddCountMap(_businessDailyReport.berriesEarned, summary.berries_earned);
                if (summary.berries_earned != null)
                {
                    foreach (var kv in summary.berries_earned)
                        _businessDailyReport.berryValue += Mathf.Max(0, kv.Value) * BerryCatalog.PriceOf(kv.Key);
                }
            }
            else if (summary.bond_bonus_berries != null)
            {
                AddCountMap(_businessDailyReport.berriesEarned, summary.bond_bonus_berries);
                foreach (var kv in summary.bond_bonus_berries)
                    _businessDailyReport.berryValue += Mathf.Max(0, kv.Value) * BerryCatalog.PriceOf(kv.Key);
            }

            if (summary.delivery_orders_completed > 0)
            {
                string bonusText = FormatIngredientCounts(summary.bond_bonus_berries);
                string orderIds = FormatDeliveryOrderIds(
                    DeliveryOrdersCompletedInWindow(deliveryOrders, previousConfirmedHour, currentConfirmedHour));
                string orderText = string.IsNullOrEmpty(orderIds) ? $"{summary.delivery_orders_completed} 笔" : orderIds;
                AddBusinessLog("外送订单", $"完成 {orderText}，获得 {bonusText}", true, BusinessLastConfirmedGameHour);
                Toast.Show($"飞行外送完成 {orderText}：{bonusText}", 3f);
            }
        }

        private void ApplyCustomerSettlementFeedback(BusinessCustomerSettlementResultDto[] settlements)
        {
            if (settlements == null || settlements.Length == 0) return;
            PatchRecruitAffectionFromSettlements(settlements);
            foreach (var item in settlements)
            {
                if (item == null) continue;
                AddCustomerSettlementToReport(item);
                string shiny = item.is_shiny ? "闪光 " : "";
                string market = item.daily_special_hit ? " 畅销命中" : "";
                if (item.new_dish_today) market += " 新菜";
                market += FormatSettlementEffects(item);
                Debug.Log(
                    $"[Business] 顾客结算 {item.customer_id} {shiny}{item.species_name}：{item.berry}×{item.berry_qty}，" +
                    $"招募喜爱度 +{item.recruit_affection_gain} ({item.recruit_affection_current}/{item.recruit_affection_cap})，" +
                    $"伙伴进化喜爱度 +{item.evolution_affection_gain}"
                );
                AddBusinessLog("顾客结算",
                    $"{shiny}{item.species_name} 吃了 {DishName(item.dish_id)}，速度{item.speed_score}，支付 {item.berry}×{item.berry_qty}" +
                    (item.paid_coin_value > 0 ? $"（折价{item.paid_coin_value}币，预计利润{item.estimated_profit_coins:+#;-#;0}币）" : "") + market,
                    true,
                    BusinessLastConfirmedGameHour);
                if (item.recruitable_visit_created)
                    Toast.Show($"{shiny}{item.species_name} 可以招募了");
            }
        }

        private void AddCustomerSettlementToReport(
            BusinessCustomerSettlementResultDto item,
            float confirmedGameHour = -1f,
            int confirmedDay = -1)
        {
            _businessDailyReport.servedCustomers++;
            AddCount(_businessDailyReport.dishSales, item.dish_id, 1);
            AddCount(_businessDailyReport.berriesEarned, item.berry, item.berry_qty);
            _businessDailyReport.berryValue += Mathf.Max(0, item.berry_qty) * BerryCatalog.PriceOf(item.berry);
            _businessDailyReport.recruitAffectionGain += Mathf.Max(0, item.recruit_affection_gain);
            _businessDailyReport.evolutionAffectionGain += Mathf.Max(0, item.evolution_affection_gain);
            if (item.daily_special_hit) _businessDailyReport.dailySpecialHits++;
            if (item.new_dish_today) _businessDailyReport.newDishBonusHits++;
            if (item.diversity_bonus_multiplier > 1.0001f) _businessDailyReport.diversityBonusHits++;
            if (item.dragon_evening_bonus_berries > 0)
            {
                AddCount(_businessDailyReport.bondBonusBerries, item.berry, item.dragon_evening_bonus_berries);
                AddNestedCount(_businessDailyReport.bondBonusBerriesBySource, "dragon", item.berry, item.dragon_evening_bonus_berries);
            }
            if (item.fairy_tip_berries > 0)
            {
                AddCount(_businessDailyReport.bondBonusBerries, item.berry, item.fairy_tip_berries);
                AddNestedCount(_businessDailyReport.bondBonusBerriesBySource, "fairy", item.berry, item.fairy_tip_berries);
            }
            if (item.articuno_bonus_berries > 0)
            {
                AddCount(_businessDailyReport.bondBonusBerries, item.berry, item.articuno_bonus_berries);
                AddNestedCount(_businessDailyReport.bondBonusBerriesBySource, "articuno", item.berry, item.articuno_bonus_berries);
            }
            if (item.moltres_bonus_berries > 0)
            {
                AddCount(_businessDailyReport.bondBonusBerries, item.berry, item.moltres_bonus_berries);
                AddNestedCount(_businessDailyReport.bondBonusBerriesBySource, "moltres", item.berry, item.moltres_bonus_berries);
            }

            _businessSettlementLogs.Add(new BusinessSettlementLogEntry
            {
                day = confirmedDay > 0
                    ? confirmedDay
                    : _dayCycle != null
                        ? _dayCycle.Day
                        : _businessSession?.day ?? 1,
                gameHour = confirmedGameHour >= 0f ? confirmedGameHour : BusinessLastConfirmedGameHour,
                customerId = item.customer_id,
                speciesName = item.species_name,
                isShiny = item.is_shiny,
                dishId = item.dish_id,
                berry = item.berry,
                berryQty = item.berry_qty,
                speedScore = item.speed_score,
                remainingPatienceRatio = item.remaining_patience_ratio,
                ratingGreenThreshold = item.rating_green_threshold,
                ratingYellowThreshold = item.rating_yellow_threshold,
                preferenceScore = item.preference_score,
                sameChainBonusApplied = item.same_chain_bonus_applied,
                berryMultiplier = item.berry_multiplier,
                dishValueMultiplier = item.dish_value_multiplier,
                dailySpecialBonusMultiplier = item.daily_special_bonus_multiplier,
                diversityBonusMultiplier = item.diversity_bonus_multiplier,
                finalBerryMultiplier = item.final_berry_multiplier,
                dailySpecialHit = item.daily_special_hit,
                newDishToday = item.new_dish_today,
                instantCookApplied = item.instant_cook_applied,
                ingredientRefundApplied = item.ingredient_refund_applied,
                cookSource = item.cook_source,
                autoSlotIndex = item.auto_slot_index ?? -1,
                articunoBestRatingApplied = item.articuno_best_rating_applied,
                articunoBonusBerries = item.articuno_bonus_berries,
                articunoRecruitAffectionBonus = item.articuno_recruit_affection_bonus,
                articunoEvolutionAffectionBonus = item.articuno_evolution_affection_bonus,
                zapdosCookMultiplier = item.zapdos_cook_multiplier,
                moltresBerryMultiplier = item.moltres_berry_multiplier,
                moltresBonusBerries = item.moltres_bonus_berries,
                mewtwoCookBoostApplied = item.mewtwo_cook_boost_applied,
                mewtwoServeBoostApplied = item.mewtwo_serve_boost_applied,
                mewtwoClearBoostApplied = item.mewtwo_clear_boost_applied,
                fairyTipBerries = item.fairy_tip_berries,
                dragonEveningMultiplier = item.dragon_evening_multiplier,
                dragonEveningBonusApplied = item.dragon_evening_bonus_applied,
                dragonEveningBonusBerries = item.dragon_evening_bonus_berries,
                recipeCostCoins = item.recipe_cost_coins,
                qualityFactor = item.quality_factor,
                baseProfitCoins = item.base_profit_coins,
                profitBonusRate = item.profit_bonus_rate,
                targetGrossCoins = item.target_gross_coins,
                paidCoinValue = item.paid_coin_value,
                estimatedProfitCoins = item.estimated_profit_coins,
                recruitAffectionGain = item.recruit_affection_gain,
                recruitAffectionCurrent = item.recruit_affection_current,
                recruitAffectionCap = item.recruit_affection_cap,
                evolutionAffectionGain = item.evolution_affection_gain,
            });
            TrimBusinessSettlementLogs();
        }

        private void PatchRecruitAffectionFromSettlements(BusinessCustomerSettlementResultDto[] settlements)
        {
            if (_p5State == null || settlements == null || settlements.Length == 0) return;
            var list = _p5State.species_affection != null
                ? new List<PlayerSpeciesAffectionDto>(_p5State.species_affection)
                : new List<PlayerSpeciesAffectionDto>();
            foreach (var item in settlements)
            {
                if (item == null || string.IsNullOrEmpty(item.species_id)) continue;
                int index = list.FindIndex(row => row != null && row.species_id == item.species_id);
                var affection = new PlayerSpeciesAffectionDto
                {
                    species_id = item.species_id,
                    current_affection = item.recruit_affection_current,
                    affection_cap = item.recruit_affection_cap,
                    can_recruit = item.can_recruit,
                };
                if (index >= 0) list[index] = affection;
                else list.Add(affection);
            }
            _p5State.species_affection = list.ToArray();
        }

        private void ApplyBusinessFinishResult(BusinessFinishResult result)
        {
            ApplyFinishBondBonusDelta(result?.final_summary);
            ApplyDragonFinishSummary();
            ApplyStaminaFinishAudit(result?.stamina_audit);
            if (result.ingredients != null) ingredients.FromDict(result.ingredients);
            if (result.berries != null) berries.FromDict(result.berries);
            _optimisticBerries.Clear();
            _optimisticStaminaCosts.Clear();
            _p5State = result.p5;
            if (_p5State == null)
                PatchP5FromBusinessChunk(result.pokedex, result.restaurant_progress, null);
            NotifyStateChanged();
        }

        private void ApplyStaminaFinishAudit(BusinessStaminaAuditDto audit)
        {
            if (audit?.charged == null) return;
            foreach (var item in audit.charged)
            {
                if (item == null) continue;
                string role = item.staff_role == "chef" ? "厨师" : "服务生";
                string tasks = item.staff_role == "chef"
                    ? $"制作{item.cook_count}"
                    : $"送餐{item.delivery_count}/清理{item.clear_count}";
                AddBusinessLog(
                    "员工体力",
                    $"{item.species_id}#{item.pokemon_id} {role} {tasks}，体力 -{item.cost:0.##}（{item.before:0.##}->{item.after:0.##}）",
                    true,
                    BusinessLastConfirmedGameHour);
            }
        }

        private void ApplyFinishBondBonusDelta(BusinessChunkSummaryDto finalSummary)
        {
            if (finalSummary == null) return;
            bool hasSource = finalSummary.bond_bonus_berries_by_source != null && finalSummary.bond_bonus_berries_by_source.Count > 0;
            if (hasSource)
            {
                ApplyFinishSourceBonusDelta(finalSummary.bond_bonus_berries_by_source, "grass", "草系羁绊日结", "草系羁绊日结");
                ApplyFinishSourceBonusDelta(finalSummary.bond_bonus_berries_by_source, "flying", "飞行外送收尾", "飞行外送收尾");
                return;
            }

            ApplyLegacyFinishBondBonusDelta(finalSummary.bond_bonus_berries);
        }

        private void ApplyFinishSourceBonusDelta(
            Dictionary<string, Dictionary<string, int>> finalBySource,
            string source,
            string category,
            string label)
        {
            if (finalBySource == null || string.IsNullOrEmpty(source) || !finalBySource.TryGetValue(source, out var finalSource))
                return;
            var currentBySource = _businessDailyReport.bondBonusBerriesBySource;
            currentBySource.TryGetValue(source, out var currentSource);
            var delta = SourceBonusDelta(finalSource, currentSource);
            if (delta.Count <= 0) return;
            AddBondBonusSourceToReport(source, delta, includeInBerryTotals: true);
            string text = FormatIngredientCounts(delta);
            AddBusinessLog(category, $"{label}额外获得 {text}", true, CurrentGameHour);
            Toast.Show($"{label}：{text}", 3f);
        }

        private void ApplyLegacyFinishBondBonusDelta(Dictionary<string, int> finalBondBonus)
        {
            if (finalBondBonus == null) return;
            var delta = SourceBonusDelta(finalBondBonus, _businessDailyReport.bondBonusBerries);
            if (delta.Count <= 0) return;
            AddBondBonusSourceToReport("unknown", delta, includeInBerryTotals: true);
            string text = FormatIngredientCounts(delta);
            AddBusinessLog("羁绊日结", $"羁绊结算奖励 {text}", true, CurrentGameHour);
            Toast.Show($"羁绊结算奖励：{text}", 3f);
        }

        private void ApplyDragonFinishSummary()
        {
            if (!_businessDailyReport.bondBonusBerriesBySource.TryGetValue("dragon", out var dragon) || dragon == null || dragon.Count <= 0)
                return;
            string text = FormatIngredientCounts(dragon);
            AddBusinessLog("龙系羁绊", $"龙系羁绊晚间加成额外获得 {text}", true, CurrentGameHour);
            Toast.Show($"龙系羁绊晚间加成：{text}", 3f);
        }

        private void PatchP5FromBusinessChunk(PokedexProgressDto pokedex, RestaurantProgressDto progress, PlayerPokemonDto[] updatedPokemon)
        {
            if (_p5State == null) return;
            if (pokedex != null) _p5State.pokedex = pokedex;
            if (progress != null) _p5State.restaurant_progress = progress;
            if (updatedPokemon == null || updatedPokemon.Length == 0 || _p5State.pokemon == null) return;

            var list = new List<PlayerPokemonDto>(_p5State.pokemon);
            foreach (var updated in updatedPokemon)
            {
                if (updated == null) continue;
                int index = list.FindIndex(item => item != null && item.id == updated.id);
                if (index >= 0) list[index] = updated;
                else list.Add(updated);
            }
            _p5State.pokemon = list.ToArray();
        }

        public float DisplayStaminaForPokemon(PlayerPokemonDto pokemon)
        {
            if (pokemon == null) return 0f;
            float stamina = Mathf.Max(0f, pokemon.stamina);
            if (_optimisticStaminaCosts.TryGetValue(pokemon.id, out float cost))
                stamina = Mathf.Max(0f, stamina - Mathf.Max(0f, cost));
            return RoundStamina(stamina);
        }

        public float OptimisticStaminaCostForPokemon(int pokemonId)
        {
            return _optimisticStaminaCosts.TryGetValue(pokemonId, out float cost) ? RoundStamina(Mathf.Max(0f, cost)) : 0f;
        }

        public bool HasOptimisticStaminaForPokemon(int pokemonId)
        {
            return OptimisticStaminaCostForPokemon(pokemonId) > 0.001f;
        }

        public void ReserveOptimisticBusinessServiceStamina(int pokemonId)
        {
            if (!IsBusinessBatchActive || pokemonId <= 0) return;
            AddOptimisticStaminaCost(
                pokemonId,
                StaminaCostForPokemon(pokemonId, BusinessServiceStaminaCost, "service"));
            NotifyStateChanged();
        }

        public bool MewtwoTaskBoostActive()
        {
            var modifiers = _businessSession?.snapshot?.bond_modifiers ?? BondModifiers;
            float threshold = Mathf.Clamp01(modifiers?.mewtwo_stamina_threshold ?? 0f);
            float multiplier = Mathf.Max(0f, modifiers?.mewtwo_task_time_multiplier ?? 1f);
            if (threshold <= 0f || multiplier >= 1f || _p5State?.pokemon == null) return false;
            bool hasActive = false;
            foreach (var pokemon in _p5State.pokemon)
            {
                if (pokemon == null || !pokemon.is_active) continue;
                hasActive = true;
                float maxStamina = Mathf.Max(1f, pokemon.max_stamina);
                if (DisplayStaminaForPokemon(pokemon) / maxStamina >= threshold)
                    return false;
            }
            return hasActive;
        }

        private void RebuildOptimisticBusinessStaminaCosts(bool includePending)
        {
            _optimisticStaminaCosts.Clear();
            if (_businessSession?.snapshot == null) return;

            var roster = _businessSession.snapshot.active_roster;
            if (roster != null)
            {
                foreach (var item in roster)
                {
                    if (TryDictInt(item, "id", out int pokemonId))
                        AddOptimisticStaminaCost(pokemonId, StaminaCostForPokemon(pokemonId, BusinessActiveStaminaCost, "active"));
                }
            }

            var timeline = _businessSession.snapshot.customer_timeline;
            if (timeline != null)
            {
                foreach (var e in timeline)
                {
                    if (e == null) continue;
                    if (!string.IsNullOrEmpty(e.cooked_dish_id) && e.cooked_worker_id.HasValue)
                        AddOptimisticStaminaCost(e.cooked_worker_id.Value, StaminaCostForPokemon(e.cooked_worker_id.Value, BusinessCookStaminaCost, "cook"));
                    if (!string.IsNullOrEmpty(e.served_dish_id))
                    {
                        if (e.served_worker_id.HasValue)
                            AddOptimisticStaminaCost(e.served_worker_id.Value, StaminaCostForPokemon(e.served_worker_id.Value, BusinessServiceStaminaCost, "service"));
                        if (e.clear_worker_id.HasValue)
                            AddOptimisticStaminaCost(e.clear_worker_id.Value, StaminaCostForPokemon(e.clear_worker_id.Value, BusinessServiceStaminaCost, "service"));
                    }
                }
            }

            if (!includePending) return;
            foreach (var item in _pendingCookedDishes)
                AddOptimisticStaminaCost(item.worker_id, StaminaCostForPokemon(item.worker_id, BusinessCookStaminaCost, "cook"));
            foreach (var item in _pendingServedCustomers)
            {
                AddOptimisticStaminaCost(item.worker_id, StaminaCostForPokemon(item.worker_id, BusinessServiceStaminaCost, "service"));
                AddOptimisticStaminaCost(item.clear_worker_id, StaminaCostForPokemon(item.clear_worker_id, BusinessServiceStaminaCost, "service"));
            }
        }

        private void AddOptimisticStaminaCost(int pokemonId, float cost)
        {
            if (pokemonId <= 0 || cost <= 0f) return;
            _optimisticStaminaCosts[pokemonId] = _optimisticStaminaCosts.TryGetValue(pokemonId, out float current)
                ? RoundStamina(current + cost)
                : RoundStamina(cost);
        }

        private float StaminaCostForPokemon(int pokemonId, float baseCost, string action)
        {
            if (pokemonId <= 0 || baseCost <= 0f) return 0f;
            var modifiers = _businessSession?.snapshot?.bond_modifiers ?? BondModifiers;
            float multiplier = Mathf.Max(0f, modifiers?.stamina_cost_multiplier ?? 1f);
            if (PokemonHasType(pokemonId, "超能力"))
                multiplier *= Mathf.Max(0f, modifiers?.psychic_stamina_multiplier ?? 1f);
            return RoundStamina(baseCost * multiplier);
        }

        private bool PokemonHasType(int pokemonId, string typeName)
        {
            if (pokemonId <= 0 || string.IsNullOrEmpty(typeName) || _p5State?.pokemon == null) return false;
            foreach (var pokemon in _p5State.pokemon)
            {
                if (pokemon == null || pokemon.id != pokemonId || pokemon.species == null) continue;
                if (IsDittoSelectedAsType(pokemon, typeName)) return true;
                var types = pokemon.species.types;
                if (types != null)
                {
                    foreach (var type in types)
                        if (type == typeName) return true;
                }
                if (pokemon.species.type1 == typeName || pokemon.species.type2 == typeName) return true;
            }
            return false;
        }

        private bool IsDittoSelectedAsType(PlayerPokemonDto pokemon, string typeName)
        {
            if (pokemon == null || string.IsNullOrEmpty(typeName)) return false;
            bool isDitto = pokemon.species_id == "0132" || pokemon.species?.id == "0132";
            return isDitto && _p5State?.bond_choices?.ditto_type == typeName;
        }

        private bool PoisonIngredientRefundApplies(string customerId, string dishId)
        {
            var modifiers = _businessSession?.snapshot?.bond_modifiers ?? BondModifiers;
            float chance = Mathf.Clamp01(modifiers?.ingredient_refund_chance ?? 0f);
            if (chance <= 0f || _businessSession == null) return false;
            return DeterministicBondChanceHit(
                _businessSession.session_id,
                customerId,
                dishId,
                "poison_ingredient_refund",
                chance);
        }

        private static bool DeterministicBondChanceHit(string sessionId, string customerId, string dishId, string effectKey, float chance)
        {
            if (string.IsNullOrEmpty(sessionId) || string.IsNullOrEmpty(customerId) || string.IsNullOrEmpty(dishId) || string.IsNullOrEmpty(effectKey))
                return false;
            string raw = $"{sessionId}:{customerId}:{dishId}:{effectKey}";
            using (var sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(raw));
                ulong value = 0UL;
                for (int i = 0; i < 8; i++)
                    value = (value << 8) | hash[i];
                double roll = value / 18446744073709551616.0;
                return roll < Mathf.Clamp01(chance);
            }
        }

        private static string FormatIngredientCounts(Dictionary<string, int> counts)
        {
            if (counts == null || counts.Count == 0) return "食材";
            var parts = new List<string>();
            foreach (var kv in counts)
            {
                if (string.IsNullOrEmpty(kv.Key) || kv.Value <= 0) continue;
                parts.Add($"{kv.Key}×{kv.Value}");
            }
            return parts.Count == 0 ? "食材" : string.Join("、", parts);
        }

        private static string FormatSettlementEffects(BusinessCustomerSettlementResultDto item)
        {
            if (item == null) return "";
            var effects = new List<string>();
            if (item.cook_source == "auto")
                effects.Add($"自动厨房#{(item.auto_slot_index ?? 0) + 1}");
            if (item.instant_cook_applied) effects.Add("电系瞬间出餐");
            if (item.ingredient_refund_applied) effects.Add("毒系食材回收");
            if (item.articuno_best_rating_applied)
            {
                var bonuses = new List<string>();
                if (item.articuno_bonus_berries > 0) bonuses.Add($"树果+{item.articuno_bonus_berries}");
                if (item.articuno_recruit_affection_bonus > 0) bonuses.Add($"招募喜爱度+{item.articuno_recruit_affection_bonus}");
                if (item.articuno_evolution_affection_bonus > 0) bonuses.Add($"进化喜爱度+{item.articuno_evolution_affection_bonus}");
                effects.Add(bonuses.Count > 0 ? $"急冻鸟好评({string.Join("/", bonuses)})" : "急冻鸟好评");
            }
            if (item.zapdos_cook_multiplier > 0f && item.zapdos_cook_multiplier < 0.999f)
                effects.Add($"闪电鸟制作×{item.zapdos_cook_multiplier:0.##}");
            if (item.moltres_bonus_berries > 0)
                effects.Add($"火焰鸟利润×{item.moltres_berry_multiplier:0.##}(+{item.moltres_bonus_berries})");
            var mewtwoTasks = new List<string>();
            if (item.mewtwo_cook_boost_applied) mewtwoTasks.Add("制作");
            if (item.mewtwo_serve_boost_applied) mewtwoTasks.Add("送餐");
            if (item.mewtwo_clear_boost_applied) mewtwoTasks.Add("清理");
            if (mewtwoTasks.Count > 0) effects.Add($"超梦加速{string.Join("/", mewtwoTasks)}");
            if (item.dragon_evening_bonus_applied)
                effects.Add($"龙系利润×{item.dragon_evening_multiplier:0.##}(+{item.dragon_evening_bonus_berries})");
            if (item.fairy_tip_berries > 0) effects.Add($"妖精小费+{item.fairy_tip_berries}");
            return effects.Count > 0 ? $" {string.Join(" ", effects)}" : "";
        }

        private static List<BusinessDeliveryOrderDto> DeliveryOrdersCompletedInWindow(
            BusinessDeliveryOrderDto[] orders,
            float fromHour,
            float toHour)
        {
            var result = new List<BusinessDeliveryOrderDto>();
            if (orders == null || orders.Length == 0) return result;
            foreach (var order in orders)
            {
                if (order == null || string.IsNullOrEmpty(order.order_id)) continue;
                if (order.trigger_game_hour <= fromHour + 0.001f) continue;
                if (order.trigger_game_hour > toHour + 0.001f) continue;
                result.Add(order);
            }
            result.Sort((a, b) => a.trigger_game_hour.CompareTo(b.trigger_game_hour));
            return result;
        }

        private static string FormatDeliveryOrderIds(List<BusinessDeliveryOrderDto> orders)
        {
            if (orders == null || orders.Count == 0) return "";
            var parts = new List<string>();
            foreach (var order in orders)
            {
                if (order == null || string.IsNullOrEmpty(order.order_id)) continue;
                parts.Add($"外送#{order.order_id}");
            }
            return string.Join("、", parts);
        }

        private static float RoundStamina(float value)
        {
            return Mathf.Round(Mathf.Max(0f, value) * 100f) / 100f;
        }

        private static bool TryDictInt(Dictionary<string, object> item, string key, out int value)
        {
            value = 0;
            if (item == null || string.IsNullOrEmpty(key) || !item.TryGetValue(key, out var raw) || raw == null)
                return false;
            try
            {
                value = Convert.ToInt32(raw);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private void BeginBusinessChunkTracking(float fromGameHour, int currentSpeed, bool initialDelay = true)
        {
            _businessSpeedSegments.Clear();
            _businessChunkStartGameHour = fromGameHour;
            _businessChunkStartRealTime = Time.unscaledTime;
            _businessSegmentStartRealTime = Time.unscaledTime;
            _businessSegmentSpeed = Mathf.Clamp(currentSpeed, 1, Mathf.Max(1, _businessSession?.max_speed ?? 3));
            ScheduleNextBusinessChunkDue(initialDelay);
        }

        private float BusinessChunkTargetSeconds()
        {
            return Mathf.Max(1f, _businessSession != null && _businessSession.chunk_seconds > 0
                ? _businessSession.chunk_seconds
                : DefaultBusinessChunkTargetSeconds);
        }

        private void ScheduleNextBusinessChunkDue(bool initialDelay)
        {
            float targetSeconds = BusinessChunkTargetSeconds();
            float delay = initialDelay
                ? UnityEngine.Random.Range(0f, targetSeconds)
                : targetSeconds + UnityEngine.Random.Range(-BusinessChunkJitterSeconds, BusinessChunkJitterSeconds);
            if (!initialDelay)
                delay = Mathf.Max(BusinessChunkMinimumDelaySeconds, delay);
            _businessNextChunkDueRealTime = Time.unscaledTime + Mathf.Max(0f, delay);
        }

        private void AppendBusinessSpeedSegment(float now)
        {
            float realSeconds = now - _businessSegmentStartRealTime;
            if (realSeconds > 0.05f)
                _businessSpeedSegments.Add(new BusinessSpeedSegmentDto { real_seconds = realSeconds, speed = _businessSegmentSpeed });
            _businessSegmentStartRealTime = now;
        }

        private List<BusinessSpeedSegmentDto> BusinessSegmentsSnapshot(float now)
        {
            var result = new List<BusinessSpeedSegmentDto>(_businessSpeedSegments);
            float realSeconds = now - _businessSegmentStartRealTime;
            if (realSeconds > 0.05f)
                result.Add(new BusinessSpeedSegmentDto { real_seconds = realSeconds, speed = _businessSegmentSpeed });
            if (result.Count == 0)
                result.Add(new BusinessSpeedSegmentDto { real_seconds = 0.1f, speed = Mathf.Max(1, _businessSegmentSpeed) });
            return result;
        }

        private List<BusinessSpeedSegmentDto> BusinessSegmentsSnapshotForGameDelta(float now, float gameHours)
        {
            var result = BusinessSegmentsSnapshot(now);
            float targetEquivalentSeconds = Mathf.Max(0.001f, gameHours * 30f);
            float currentEquivalentSeconds = 0f;
            foreach (var segment in result)
                currentEquivalentSeconds += Mathf.Max(0f, segment.real_seconds) * Mathf.Max(1, segment.speed);

            if (currentEquivalentSeconds <= 0.0001f)
            {
                int speed = Mathf.Max(1, _businessSegmentSpeed);
                return new List<BusinessSpeedSegmentDto>
                {
                    new BusinessSpeedSegmentDto { real_seconds = targetEquivalentSeconds / speed, speed = speed }
                };
            }

            float scale = targetEquivalentSeconds / currentEquivalentSeconds;
            for (int i = 0; i < result.Count; i++)
                result[i].real_seconds = Mathf.Max(0.001f, result[i].real_seconds * scale);
            return result;
        }

        private void ClearBusinessSession()
        {
            _businessSession = null;
            _pendingBusinessChunk = null;
            _businessSpeedSegments.Clear();
            _pendingCookedDishes.Clear();
            _pendingServedCustomers.Clear();
            _pendingExpiredCustomers.Clear();
            _pendingBusinessCustomerIds.Clear();
            _pendingBusinessCookCustomerIds.Clear();
            _optimisticBerries.Clear();
            _optimisticStaminaCosts.Clear();
            _businessSubmittingChunk = false;
            _businessFinishing = false;
            _businessSyncInterrupted = false;
            _pendingBusinessChunkRestoredFromDisk = false;
            _businessChunkRetryCount = 0;
            _businessNextChunkDueRealTime = 0f;
            BusinessSyncStatus = "";
        }

        private void ClearBusinessObservability()
        {
            _businessLogEntries.Clear();
            _businessSettlementLogs.Clear();
            _businessDailyReport.Clear();
            _businessObservabilitySessionId = null;
        }

        private string BusinessObservabilityPrefKey()
        {
            return _currentPlayerId > 0 ? $"{BusinessObservabilityPrefKeyPrefix}{_currentPlayerId}" : "";
        }

        private void RestoreBusinessObservability(BusinessSessionDto session)
        {
            ClearBusinessObservability();
            var cache = LoadBusinessObservabilityCache();
            if (cache == null || session == null || cache.session_id != session.session_id || cache.day != session.day)
                return;
            _businessObservabilitySessionId = session.session_id;
            if (cache.logs != null)
                _businessLogEntries.AddRange(cache.logs);
            if (cache.settlements != null)
                _businessSettlementLogs.AddRange(cache.settlements);
            ApplyBusinessDailyReportSnapshot(cache.report);
            BackfillSettlementBondBonuses();
            TrimBusinessLogEntries();
            TrimBusinessSettlementLogs();
            SaveBusinessObservability();
        }

        private async System.Threading.Tasks.Task RestoreBusinessObservabilityFromServer(int stateVersion, string expectedSessionId)
        {
            var api = ApiClient.Instance;
            if (api == null || !api.IsLoggedIn) return;
            var history = await api.GetCurrentBusinessLogAsync();
            if (!IsStateVersionCurrent(stateVersion) || history?.session == null) return;
            if (!string.IsNullOrEmpty(expectedSessionId) && history.session.session_id != expectedSessionId) return;

            ClearBusinessObservability();
            int expiredCount = 0;
            foreach (var chunk in history.chunks ?? Array.Empty<BusinessLogChunkDto>())
            {
                if (chunk == null) continue;
                foreach (var settlement in chunk.customer_settlements ?? Array.Empty<BusinessCustomerSettlementResultDto>())
                {
                    if (settlement == null) continue;
                    AddCustomerSettlementToReport(settlement, chunk.to_game_hour, history.session.day);
                    string shiny = settlement.is_shiny ? "闪光 " : "";
                    string effects = FormatSettlementEffects(settlement);
                    _businessLogEntries.Add(new BusinessLogEntry
                    {
                        day = history.session.day,
                        gameHour = chunk.to_game_hour,
                        category = "顾客结算",
                        message = $"{shiny}{settlement.species_name} 吃了 {DishName(settlement.dish_id)}，支付 {settlement.berry}×{settlement.berry_qty}{effects}",
                        confirmed = true,
                    });
                }
                foreach (var expired in chunk.expired_customers ?? Array.Empty<BusinessCustomerExpiredResultDto>())
                {
                    if (expired == null) continue;
                    expiredCount++;
                    _businessLogEntries.Add(new BusinessLogEntry
                    {
                        day = history.session.day,
                        gameHour = expired.expired_game_hour,
                        category = "顾客离开",
                        message = $"顾客 {expired.customer_id} 等待超时离开",
                        confirmed = true,
                    });
                }
            }

            var finalSummary = history.final_summary;
            if (finalSummary != null)
            {
                _businessDailyReport.servedCustomers = Mathf.Max(0, finalSummary.served_customers);
                _businessDailyReport.expiredCustomers = expiredCount;
                _businessDailyReport.cookedDishes = Mathf.Max(0, finalSummary.dishes_cooked);
                _businessDailyReport.recruitAffectionGain = Mathf.Max(0, finalSummary.recruit_affection_gain);
                _businessDailyReport.evolutionAffectionGain = Mathf.Max(0, finalSummary.evolution_affection_gain);
                _businessDailyReport.deliveryOrdersCompleted = Mathf.Max(0, finalSummary.delivery_orders_completed);
                _businessDailyReport.berriesEarned.Clear();
                AddCountMap(_businessDailyReport.berriesEarned, finalSummary.berries_earned);
                _businessDailyReport.berryValue = 0;
                foreach (var kv in _businessDailyReport.berriesEarned)
                    _businessDailyReport.berryValue += Mathf.Max(0, kv.Value) * BerryCatalog.PriceOf(kv.Key);
                _businessDailyReport.ingredientsSpent.Clear();
                AddIngredientCountMap(_businessDailyReport.ingredientsSpent, finalSummary.ingredients_spent);
                _businessDailyReport.ingredientCost = 0;
                foreach (var kv in _businessDailyReport.ingredientsSpent)
                    _businessDailyReport.ingredientCost += Mathf.Max(0, kv.Value) * IngredientCatalog.PriceOf(kv.Key);
                foreach (var sourceEntry in finalSummary.bond_bonus_berries_by_source ?? new Dictionary<string, Dictionary<string, int>>())
                {
                    _businessDailyReport.bondBonusBerriesBySource.TryGetValue(sourceEntry.Key, out var currentSource);
                    var delta = SourceBonusDelta(sourceEntry.Value, currentSource);
                    AddCountMap(_businessDailyReport.bondBonusBerries, delta);
                    foreach (var kv in delta)
                        AddNestedCount(_businessDailyReport.bondBonusBerriesBySource, sourceEntry.Key, kv.Key, kv.Value);
                }
            }

            _businessObservabilitySessionId = history.session.session_id;
            _businessLogEntries.Add(new BusinessLogEntry
            {
                day = history.session.day,
                gameHour = history.session.last_confirmed_game_hour,
                category = "恢复",
                message = "营业日志已从服务端恢复",
                confirmed = true,
            });
            TrimBusinessLogEntries();
            TrimBusinessSettlementLogs();
            SaveBusinessObservability(history.session.session_id, history.session.day);
            NotifyStateChanged();
        }

        private void BackfillSettlementBondBonuses()
        {
            if (_businessSettlementLogs.Count <= 0) return;
            var expectedBySource = new Dictionary<string, Dictionary<string, int>>();
            foreach (var item in _businessSettlementLogs)
            {
                if (item == null || string.IsNullOrEmpty(item.berry)) continue;
                AddExpectedBondBonus(expectedBySource, "dragon", item.berry, item.dragonEveningBonusBerries);
                AddExpectedBondBonus(expectedBySource, "fairy", item.berry, item.fairyTipBerries);
                AddExpectedBondBonus(expectedBySource, "articuno", item.berry, item.articunoBonusBerries);
                AddExpectedBondBonus(expectedBySource, "moltres", item.berry, item.moltresBonusBerries);
            }
            foreach (var sourceEntry in expectedBySource)
            {
                _businessDailyReport.bondBonusBerriesBySource.TryGetValue(sourceEntry.Key, out var currentSource);
                foreach (var kv in sourceEntry.Value)
                {
                    int current = currentSource != null && currentSource.TryGetValue(kv.Key, out var value) ? value : 0;
                    int missing = Mathf.Max(0, kv.Value - current);
                    if (missing <= 0) continue;
                    AddCount(_businessDailyReport.bondBonusBerries, kv.Key, missing);
                    AddNestedCount(_businessDailyReport.bondBonusBerriesBySource, sourceEntry.Key, kv.Key, missing);
                }
            }
        }

        private static void AddExpectedBondBonus(
            Dictionary<string, Dictionary<string, int>> target,
            string source,
            string berry,
            int quantity)
        {
            if (target == null || string.IsNullOrEmpty(source) || string.IsNullOrEmpty(berry) || quantity <= 0) return;
            if (!target.TryGetValue(source, out var sourceMap))
            {
                sourceMap = new Dictionary<string, int>();
                target[source] = sourceMap;
            }
            AddCount(sourceMap, berry, quantity);
        }

        private BusinessObservabilityCache LoadBusinessObservabilityCache()
        {
            string key = BusinessObservabilityPrefKey();
            string raw = string.IsNullOrEmpty(key) ? "" : PlayerPrefs.GetString(key, "");
            if (string.IsNullOrEmpty(raw))
                raw = PlayerPrefs.GetString(LegacyBusinessObservabilityPrefKey, "");
            if (string.IsNullOrEmpty(raw)) return null;
            try
            {
                return JsonConvert.DeserializeObject<BusinessObservabilityCache>(raw);
            }
            catch
            {
                return null;
            }
        }

        private void SaveBusinessObservability()
        {
            SaveBusinessObservability(_businessSession);
        }

        private void SaveBusinessObservability(BusinessSessionDto session)
        {
            if (session == null) return;
            SaveBusinessObservability(session.session_id, session.day);
        }

        private void SaveBusinessObservability(string sessionId, int day)
        {
            string key = BusinessObservabilityPrefKey();
            if (string.IsNullOrEmpty(key) || string.IsNullOrEmpty(sessionId)) return;
            var cache = new BusinessObservabilityCache
            {
                session_id = sessionId,
                day = day,
                logs = new List<BusinessLogEntry>(_businessLogEntries),
                settlements = new List<BusinessSettlementLogEntry>(_businessSettlementLogs),
                report = CaptureBusinessDailyReportSnapshot(),
            };
            PlayerPrefs.SetString(key, JsonConvert.SerializeObject(cache));
            if (PlayerPrefs.HasKey(LegacyBusinessObservabilityPrefKey))
                PlayerPrefs.DeleteKey(LegacyBusinessObservabilityPrefKey);
            PlayerPrefs.Save();
        }

        private BusinessDailyReportSnapshot CaptureBusinessDailyReportSnapshot()
        {
            return new BusinessDailyReportSnapshot
            {
                servedCustomers = _businessDailyReport.servedCustomers,
                expiredCustomers = _businessDailyReport.expiredCustomers,
                cookedDishes = _businessDailyReport.cookedDishes,
                berryValue = _businessDailyReport.berryValue,
                ingredientCost = _businessDailyReport.ingredientCost,
                recruitAffectionGain = _businessDailyReport.recruitAffectionGain,
                evolutionAffectionGain = _businessDailyReport.evolutionAffectionGain,
                dailySpecialHits = _businessDailyReport.dailySpecialHits,
                newDishBonusHits = _businessDailyReport.newDishBonusHits,
                diversityBonusHits = _businessDailyReport.diversityBonusHits,
                deliveryOrdersCompleted = _businessDailyReport.deliveryOrdersCompleted,
                dishSales = CopyCountMap(_businessDailyReport.dishSales),
                berriesEarned = CopyCountMap(_businessDailyReport.berriesEarned),
                ingredientsSpent = CopyCountMap(_businessDailyReport.ingredientsSpent),
                bondBonusBerries = CopyCountMap(_businessDailyReport.bondBonusBerries),
                bondBonusBerriesBySource = CopyNestedCountMap(_businessDailyReport.bondBonusBerriesBySource),
            };
        }

        private void ApplyBusinessDailyReportSnapshot(BusinessDailyReportSnapshot snapshot)
        {
            if (snapshot == null) return;
            _businessDailyReport.servedCustomers = snapshot.servedCustomers;
            _businessDailyReport.expiredCustomers = snapshot.expiredCustomers;
            _businessDailyReport.cookedDishes = snapshot.cookedDishes;
            _businessDailyReport.berryValue = snapshot.berryValue;
            _businessDailyReport.ingredientCost = snapshot.ingredientCost;
            _businessDailyReport.recruitAffectionGain = snapshot.recruitAffectionGain;
            _businessDailyReport.evolutionAffectionGain = snapshot.evolutionAffectionGain;
            _businessDailyReport.dailySpecialHits = snapshot.dailySpecialHits;
            _businessDailyReport.newDishBonusHits = snapshot.newDishBonusHits;
            _businessDailyReport.diversityBonusHits = snapshot.diversityBonusHits;
            _businessDailyReport.deliveryOrdersCompleted = snapshot.deliveryOrdersCompleted;
            _businessDailyReport.dishSales.Clear();
            AddCountMap(_businessDailyReport.dishSales, snapshot.dishSales);
            _businessDailyReport.berriesEarned.Clear();
            AddCountMap(_businessDailyReport.berriesEarned, snapshot.berriesEarned);
            _businessDailyReport.ingredientsSpent.Clear();
            AddIngredientCountMap(_businessDailyReport.ingredientsSpent, snapshot.ingredientsSpent);
            _businessDailyReport.bondBonusBerries.Clear();
            AddCountMap(_businessDailyReport.bondBonusBerries, snapshot.bondBonusBerries);
            _businessDailyReport.bondBonusBerriesBySource.Clear();
            AddNestedCountMap(_businessDailyReport.bondBonusBerriesBySource, snapshot.bondBonusBerriesBySource);
        }

        private void AddBusinessLog(string category, string message, bool confirmed, float gameHour = -1f)
        {
            if (string.IsNullOrEmpty(message)) return;
            _businessLogEntries.Add(new BusinessLogEntry
            {
                day = _dayCycle != null ? _dayCycle.Day : _businessSession?.day ?? 1,
                gameHour = gameHour >= 0f ? Mathf.Clamp(gameHour, 0f, 24f) : CurrentGameHour,
                category = category ?? "日志",
                message = message,
                confirmed = confirmed,
            });
            TrimBusinessLogEntries();
            SaveBusinessObservability();
        }

        private void TrimBusinessLogEntries()
        {
            while (_businessLogEntries.Count > MaxBusinessLogEntries)
                _businessLogEntries.RemoveAt(0);
        }

        private void TrimBusinessSettlementLogs()
        {
            while (_businessSettlementLogs.Count > MaxBusinessLogEntries)
                _businessSettlementLogs.RemoveAt(0);
        }

        private static void AddCountMap(Dictionary<string, int> target, Dictionary<string, int> source)
        {
            if (target == null || source == null) return;
            foreach (var kv in source)
                AddCount(target, kv.Key, kv.Value);
        }

        private static void AddIngredientCountMap(Dictionary<string, int> target, Dictionary<string, int> source)
        {
            if (target == null || source == null) return;
            foreach (var kv in source)
                AddCount(target, IngredientCatalog.NormalizeKey(kv.Key), kv.Value);
        }

        private static Dictionary<string, int> CopyCountMap(Dictionary<string, int> source)
        {
            var result = new Dictionary<string, int>();
            AddCountMap(result, source);
            return result;
        }

        private static Dictionary<string, Dictionary<string, int>> CopyNestedCountMap(Dictionary<string, Dictionary<string, int>> source)
        {
            var result = new Dictionary<string, Dictionary<string, int>>();
            AddNestedCountMap(result, source);
            return result;
        }

        private static void AddNestedCountMap(
            Dictionary<string, Dictionary<string, int>> target,
            Dictionary<string, Dictionary<string, int>> source)
        {
            if (target == null || source == null) return;
            foreach (var sourceEntry in source)
            {
                if (string.IsNullOrEmpty(sourceEntry.Key) || sourceEntry.Value == null) continue;
                foreach (var kv in sourceEntry.Value)
                    AddNestedCount(target, sourceEntry.Key, kv.Key, kv.Value);
            }
        }

        private static void AddNestedCount(
            Dictionary<string, Dictionary<string, int>> target,
            string source,
            string key,
            int qty)
        {
            if (target == null || string.IsNullOrEmpty(source) || string.IsNullOrEmpty(key) || qty <= 0) return;
            if (!target.TryGetValue(source, out var map) || map == null)
            {
                map = new Dictionary<string, int>();
                target[source] = map;
            }
            AddCount(map, key, qty);
        }

        private static Dictionary<string, int> SourceBonusDelta(Dictionary<string, int> finalSource, Dictionary<string, int> currentSource)
        {
            var delta = new Dictionary<string, int>();
            if (finalSource == null) return delta;
            foreach (var kv in finalSource)
            {
                int current = currentSource != null && currentSource.TryGetValue(kv.Key, out int value) ? value : 0;
                int add = Mathf.Max(0, kv.Value - current);
                if (add > 0) delta[kv.Key] = add;
            }
            return delta;
        }

        private void AddBondBonusSourceToReport(string source, Dictionary<string, int> bonus, bool includeInBerryTotals)
        {
            if (bonus == null || bonus.Count <= 0) return;
            AddCountMap(_businessDailyReport.bondBonusBerries, bonus);
            foreach (var kv in bonus)
            {
                AddNestedCount(_businessDailyReport.bondBonusBerriesBySource, source, kv.Key, kv.Value);
                if (!includeInBerryTotals) continue;
                AddCount(_businessDailyReport.berriesEarned, kv.Key, kv.Value);
                _businessDailyReport.berryValue += Mathf.Max(0, kv.Value) * BerryCatalog.PriceOf(kv.Key);
            }
        }

        private static void AddCount(Dictionary<string, int> target, string key, int qty)
        {
            if (target == null || string.IsNullOrEmpty(key) || qty <= 0) return;
            target[key] = target.TryGetValue(key, out var current) ? current + qty : qty;
        }

        public static string DishName(string dishId)
        {
            var dish = DishCatalog.Find(dishId);
            return dish != null ? dish.displayName : dishId;
        }

        private static string FormatDailySpecials(BusinessDailySpecialDto[] specials)
        {
            if (specials == null || specials.Length == 0) return "";
            var parts = new List<string>();
            foreach (var special in specials)
            {
                if (special == null) continue;
                string name = !string.IsNullOrEmpty(special.display_name) ? special.display_name : DishName(special.dish_id);
                parts.Add($"{name}×{special.bonus_multiplier:0.##}");
            }
            return parts.Count == 0 ? "" : string.Join("  ", parts);
        }

        private static string FormatGameHour(float hour)
        {
            float clamped = Mathf.Clamp(hour, 0f, 24f);
            int h = Mathf.FloorToInt(clamped);
            int m = Mathf.RoundToInt((clamped - h) * 60f);
            if (m >= 60)
            {
                h += 1;
                m = 0;
            }
            h = Mathf.Clamp(h, 0, 24);
            return $"{h:00}:{m:00}";
        }

        public async System.Threading.Tasks.Task<BusinessDebugCurrentResult> FetchBusinessDebugSnapshot()
        {
            if (!CanViewBusinessDebug || ApiClient.Instance == null || !ApiClient.Instance.IsLoggedIn) return null;
            return await ApiClient.Instance.GetCurrentBusinessDebugAsync();
        }

        private static bool IsBusinessSessionActive(BusinessSessionDto session)
        {
            return session != null && (session.status == "active" || session.status == "closing");
        }

        public async System.Threading.Tasks.Task<bool> RecruitCustomer(
            string visitId,
            bool refreshState = true,
            bool showSuccessToast = true)
        {
            if (string.IsNullOrEmpty(visitId) || ApiClient.Instance == null || !ApiClient.Instance.IsLoggedIn) return false;
            int stateVersion = _stateVersion;
            var r = await ApiClient.Instance.RecruitAsync(visitId);
            if (!IsStateVersionCurrent(stateVersion)) return false;
            if (r == null)
            {
                Toast.Show(ApiClient.Instance.LastErrorOr("招募失败"));
                return false;
            }
            if (refreshState) await RefreshRemoteState();
            if (showSuccessToast)
                Toast.Show($"{(r.pokemon != null && r.pokemon.is_shiny ? "闪光 " : "")}{r.pokemon?.species?.name_cn ?? "宝可梦"} 加入了餐厅");
            return true;
        }

        public async System.Threading.Tasks.Task<bool> EvolvePokemon(int pokemonId, string targetSpeciesId)
        {
            if (pokemonId <= 0 || string.IsNullOrEmpty(targetSpeciesId) || ApiClient.Instance == null || !ApiClient.Instance.IsLoggedIn) return false;
            if (!CanEditRoster)
            {
                Toast.Show("准备营业或打烊后才能进化伙伴");
                return false;
            }
            int stateVersion = _stateVersion;
            var r = await ApiClient.Instance.EvolveAsync(pokemonId, targetSpeciesId);
            if (!IsStateVersionCurrent(stateVersion)) return false;
            if (r == null)
            {
                Toast.Show(ApiClient.Instance.LastErrorOr("进化失败"));
                return false;
            }
            await RefreshRemoteState();
            Toast.Show($"进化为 {r.pokemon?.species?.name_cn ?? targetSpeciesId}");
            return true;
        }

        public async System.Threading.Tasks.Task<bool> UpdateRoster(int[] activePokemonIds, Dictionary<string, string> staffRoles = null)
        {
            if (activePokemonIds == null || ApiClient.Instance == null || !ApiClient.Instance.IsLoggedIn) return false;
            if (!CanEditRoster)
            {
                Toast.Show("准备营业或打烊后才能调整登场伙伴");
                return false;
            }
            int stateVersion = _stateVersion;
            var r = await ApiClient.Instance.UpdateRosterAsync(activePokemonIds, staffRoles);
            if (!IsStateVersionCurrent(stateVersion)) return false;
            if (r == null)
            {
                Toast.Show(ApiClient.Instance.LastErrorOr("登场伙伴更新失败"));
                return false;
            }
            await RefreshRemoteState();
            Toast.Show("登场伙伴已更新");
            return true;
        }

        public async System.Threading.Tasks.Task<bool> UpdateStaffRole(int pokemonId, string staffRole)
        {
            if (pokemonId <= 0 || string.IsNullOrEmpty(staffRole)) return false;
            if (staffRole != "chef" && staffRole != "waiter")
            {
                Toast.Show("员工职责只能设为厨师或服务生");
                return false;
            }
            var owned = _p5State?.pokemon;
            if (owned == null) return false;
            var ids = new List<int>();
            foreach (var p in owned)
                if (p.is_active) ids.Add(p.id);
            var roles = new Dictionary<string, string> { [pokemonId.ToString()] = staffRole };
            return await UpdateRoster(ids.ToArray(), roles);
        }

        public async System.Threading.Tasks.Task<bool> UpdateBondChoices(string dittoType, string mewBonusType)
        {
            if (ApiClient.Instance == null || !ApiClient.Instance.IsLoggedIn) return false;
            if (!CanEditRoster)
            {
                Toast.Show("营业期间不能调整羁绊选择");
                return false;
            }
            int stateVersion = _stateVersion;
            var state = await ApiClient.Instance.UpdateBondChoicesAsync(dittoType, mewBonusType);
            if (!IsStateVersionCurrent(stateVersion)) return false;
            if (state == null)
            {
                Toast.Show(ApiClient.Instance.LastErrorOr("羁绊选择更新失败"));
                return false;
            }
            _p5State = state;
            OnStateChanged?.Invoke();
            Toast.Show("羁绊选择已更新");
            return true;
        }

        public async System.Threading.Tasks.Task RefreshRecruitableCustomers(PokemonPicnic.Gameplay.CustomerManager customerManager)
        {
            if (customerManager == null || ApiClient.Instance == null || !ApiClient.Instance.IsLoggedIn) return;
            await customerManager.RefreshRecruitableFromServer();
        }

        public async System.Threading.Tasks.Task RefreshRemoteState()
        {
            if (ApiClient.Instance == null || !ApiClient.Instance.IsLoggedIn) return;
            int stateVersion = _stateVersion;
            var dto = await ApiClient.Instance.GetMeAsync();
            if (!IsStateVersionCurrent(stateVersion)) return;
            if (dto == null) return;
            _applyingRemoteState = true;
            try
            {
                wallet.Set(dto.coins);
                if (dto.berries != null) berries.FromDict(dto.berries);
                if (dto.ingredients != null) ingredients.FromDict(dto.ingredients);
                _p5State = dto.p5;
                CanViewBusinessDebug = dto.capabilities != null && dto.capabilities.can_view_business_debug;
            }
            finally
            {
                _applyingRemoteState = false;
            }
            OnStateChanged?.Invoke();
            Debug.Log($"[GameManager] 刷新玩家状态 → 调试权限={(CanViewBusinessDebug ? "开" : "关")}");
        }

        private void NotifyStateChanged()
        {
            if (!_applyingRemoteState) OnStateChanged?.Invoke();
        }

        /// <summary>卖掉某种树果 qty 枚（P4 服务端权威，按 BerryCatalog 卖价计）。</summary>
        public async System.Threading.Tasks.Task<bool> SellBerry(string name, int qty)
        {
            ApiClient.Instance?.ClearLastError();
            if (!CanSellBerries)
            {
                Toast.Show("准备营业或打烊后才能卖树果");
                return false;
            }
            if (qty <= 0 || shop == null) return false;
            if (berries.Get(name) <= 0 || BerryCatalog.PriceOf(name) <= 0)
            {
                Toast.Show("没有树果可卖");
                return false;
            }
            return await shop.SellBerriesAsync(name, qty) != null;
        }

        /// <summary>卖掉全部树果（P4 服务端权威）：逐种调用卖出接口并保留权威成交明细。</summary>
        public async System.Threading.Tasks.Task<BerrySaleSummary> SellAllBerries()
        {
            ApiClient.Instance?.ClearLastError();
            var summary = new BerrySaleSummary
            {
                coinsBefore = wallet.coins,
                coinsAfter = wallet.coins,
            };
            if (!CanSellBerries)
            {
                Toast.Show("准备营业或打烊后才能卖树果");
                summary.error = "当前阶段不能卖树果";
                return summary;
            }
            if (shop == null)
            {
                summary.error = "商店尚未准备完成";
                return summary;
            }
            var snapshot = new List<Inventory.Entry>(berries.entries);
            if (!HasSellableBerries)
            {
                Toast.Show("没有树果可卖");
                summary.error = "没有树果可卖";
                return summary;
            }
            foreach (var e in snapshot)
            {
                if (e.count <= 0) continue;
                if (BerryCatalog.PriceOf(e.key) <= 0) continue;
                var result = await shop.SellBerriesAsync(e.key, e.count);
                if (result == null)
                {
                    summary.error = ApiClient.Instance != null
                        ? ApiClient.Instance.LastErrorOr($"{e.key}卖出失败")
                        : $"{e.key}卖出失败";
                    summary.coinsAfter = wallet.coins;
                    return summary;
                }
                summary.lines.Add(new BerrySaleLine
                {
                    berry = string.IsNullOrEmpty(result.berry) ? e.key : result.berry,
                    qty = result.qty > 0 ? result.qty : e.count,
                    unitPrice = result.unit_price > 0 ? result.unit_price : BerryCatalog.PriceOf(e.key),
                    earnedCoins = result.earned_coins > 0
                        ? result.earned_coins
                        : Mathf.Max(0, result.coins - summary.coinsAfter),
                });
                summary.coinsAfter = result.coins;
            }
            summary.completed = true;
            summary.coinsAfter = wallet.coins;
            return summary;
        }

        /// <summary>把本地进度（经济+会话）上传到服务端。会话未恢复完成时不存会话，防误覆盖真实存档。</summary>
        public async void SyncToServer()
        {
            if (ApiClient.Instance == null || !ApiClient.Instance.IsLoggedIn) return;
            if (IsBusinessBatchActive || _deferPendingBusinessSession) return;
            var payload = new ProgressSync
            {
                session_state = _sessionReady ? GatherSession() : null,
            };
            await ApiClient.Instance.SyncProgressAsync(payload);
        }

        /// <summary>DayCycle 激活/失活时注册/注销自身，供存档读写。</summary>
        public void RegisterDayCycle(DayCycle dc)
        {
            if (_dayCycle != null) _dayCycle.OnPhaseChanged -= HandleDayPhaseChanged;
            _dayCycle = dc;
            if (_dayCycle != null) _dayCycle.OnPhaseChanged += HandleDayPhaseChanged;
            if (dc != null && IsBusinessSessionActive(_businessSession))
            {
                RestoreDayCycleToBusinessSession(_businessSession);
                _sessionReady = true;
            }
            else if (dc != null && !_deferPendingBusinessSession)
            {
                ApplyPendingSession(dc);
            }
            OnStateChanged?.Invoke();
        }

        public bool HasPendingSession => _pendingSession != null;
        public bool SessionReady => _sessionReady;

        /// <summary>DayCycle 启动时调用：若有待恢复的会话存档，恢复到上次的天数/阶段/时刻。</summary>
        public void ApplyPendingSession(DayCycle dc)
        {
            var s = _pendingSession;
            if (_deferPendingBusinessSession && IsBusinessSessionState(s)) return;
            _pendingSession = null;
            if (dc == null || s == null) { _sessionReady = true; return; } // 无存档也视为就绪(从初始开始)
            var phase = System.Enum.TryParse<DayCycle.Phase>(s.phase, out var p) ? p : DayCycle.Phase.Ready;
            dc.Restore(s.day, phase, s.hour, s.isClosing);
            _sessionReady = true;
            Debug.Log($"[GameManager] 恢复会话 → 第{s.day}天 {phase} {s.hour:0.0}时 收尾={s.isClosing}");
        }

        private static bool IsBusinessSessionState(SessionState state)
        {
            return state != null && string.Equals(state.phase, DayCycle.Phase.Business.ToString(), StringComparison.OrdinalIgnoreCase);
        }

        private SessionState GatherSession()
        {
            if (_dayCycle == null) return null;
            return new SessionState
            {
                day = _dayCycle.Day,
                phase = _dayCycle.CurrentPhase.ToString(),
                hour = _dayCycle.CurrentHour,
                isClosing = _dayCycle.IsClosing,
            };
        }

        private void HandleDayPhaseChanged(DayCycle.Phase phase)
        {
            OnStateChanged?.Invoke();
            SyncToServer();
        }
    }
}
