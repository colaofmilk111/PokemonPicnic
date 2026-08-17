using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using PokemonPicnic.Core;
using PokemonPicnic.Data;
using PokemonPicnic.Online;

namespace PokemonPicnic.Gameplay
{
    /// <summary>
    /// 顾客到访总控（P2）：营业期(Business)内按节奏生成顾客占座，耐心倒计时，超时离开。
    /// 通过接线引用 DayCycle（都在 GameRoot 下，登录后一起激活，避免单例自动创建重复实例）。
    /// P3 接「员工出餐」后顾客可被满足。
    /// </summary>
    public class CustomerManager : MonoBehaviour
    {
        [SerializeField] private DayCycle dayCycle;
        [SerializeField] private int seatCount = 5;
        [SerializeField] private float minSpawnInterval = 5.5f;
        [SerializeField] private float maxSpawnInterval = 8f;
        [SerializeField] private float patienceSeconds = 24f;
        [SerializeField] private int minWants = 1;
        [SerializeField] private int maxWants = 3;
        [SerializeField] private int dishTier = 1; // 顾客从哪个阶段菜品池点单（1=生存充饥）

        private readonly List<Customer> _customers = new();
        private readonly List<Customer> _recruitableCustomers = new();
        private readonly List<bool> _seatTaken = new();
        private readonly HashSet<string> _spawnedBusinessCustomerIds = new();
        private bool _running;
        private bool _spawning;
        private bool _loadingRecruitable;

        public IReadOnlyList<Customer> Customers => _customers;
        public IReadOnlyList<Customer> RecruitableCustomers => _recruitableCustomers;
        public int SeatCount => _seatTaken.Count > 0 ? _seatTaken.Count : seatCount;
        public bool IsRunning => _running;

        /// <summary>顾客增/减时触发（耐心每帧变化不触发，由 UI 自行轮询）。</summary>
        public event System.Action OnCustomersChanged;

        private void Awake()
        {
            EnsureSeatCapacity(seatCount);
        }

        private void OnEnable()
        {
            if (dayCycle != null) dayCycle.OnPhaseChanged += OnPhase;
            if (GameManager.Instance != null)
            {
                GameManager.Instance.OnStateChanged += ApplyRestaurantProgress;
                GameManager.Instance.OnLocalStateReset += ResetRuntimeState;
                GameManager.Instance.OnBusinessRuntimeReset += ResetBusinessRuntimeState;
            }
            ApplyRestaurantProgress();
            // 若激活时已在营业期（如重连），立即启动
            if (dayCycle != null && dayCycle.IsBusiness) OnPhase(DayCycle.Phase.Business);
        }

        private void OnDisable()
        {
            if (dayCycle != null) dayCycle.OnPhaseChanged -= OnPhase;
            if (GameManager.Instance != null)
            {
                GameManager.Instance.OnStateChanged -= ApplyRestaurantProgress;
                GameManager.Instance.OnLocalStateReset -= ResetRuntimeState;
                GameManager.Instance.OnBusinessRuntimeReset -= ResetBusinessRuntimeState;
            }
            _running = false;
        }

        private void OnPhase(DayCycle.Phase p)
        {
            _running = p == DayCycle.Phase.Business;
            if (!_running)
            {
                _spawnedBusinessCustomerIds.Clear();
                return;
            }
            if (GameManager.Instance != null && GameManager.Instance.IsBusinessBatchActive)
                TrySpawnDueBusinessCustomers();
            else
                StartCoroutine(SpawnLoop());
        }

        private IEnumerator SpawnLoop()
        {
            while (_running)
            {
                if (GameManager.Instance != null && GameManager.Instance.IsBusinessBatchActive) yield break;
                yield return new WaitForSeconds(CurrentSpawnIntervalSeconds() * CurrentIntervalMultiplier());
                if (!_running || (dayCycle != null && dayCycle.IsClosing)) break; // 收尾期不再接新客
                TrySpawn();
            }
        }

        private async void TrySpawn()
        {
            if (_spawning) return;
            var gm = GameManager.Instance;
            int stateVersion = gm != null ? gm.StateVersion : 0;
            ApplyRestaurantProgress();
            int seat = FindFreeSeat();
            if (seat < 0) return; // 满座，本次不来
            int n = Random.Range(minWants, maxWants + 1);
            Customer c = null;
            _spawning = true;
            float effectivePatienceSeconds = EffectivePatienceSeconds();
            bool useRealtimeCustomerApi = ApiClient.Instance != null
                                          && ApiClient.Instance.IsLoggedIn
                                          && !(gm != null && gm.IsBusinessBatchActive);
            if (useRealtimeCustomerApi)
            {
                int unlockedTier = gm?.UnlockedDishTier ?? dishTier;
                int requestTier = PickRequestDishTier(unlockedTier);
                var visit = await ApiClient.Instance.SpawnCustomerAsync(n, requestTier);
                if (!IsCurrentState(stateVersion)) { _spawning = false; return; }
                if (visit != null)
                {
                    var wants = new List<Dish>();
                    foreach (var w in visit.wants)
                    {
                        var catalogDish = DishCatalog.Find(w.dish_id);
                        wants.Add(new Dish
                        {
                            id = w.dish_id,
                            displayName = w.display_name,
                            tier = catalogDish != null ? catalogDish.tier : requestTier
                        });
                    }
                    c = new Customer(
                        wants,
                        visit.patience_seconds > 0f ? visit.patience_seconds : effectivePatienceSeconds,
                        visit.id,
                        visit.species_id,
                        visit.species != null ? visit.species.name_cn : visit.species_id,
                        visit.is_shiny,
                        SpeciesTypes(visit.species));
                    float freezeSeconds = visit.patience_freeze_seconds > 0f
                        ? visit.patience_freeze_seconds
                        : CurrentPatienceFreezeSeconds();
                    float ratingPatience = visit.rating_patience_seconds > 0f
                        ? visit.rating_patience_seconds
                        : Mathf.Max(1f, c.MaxPatience - freezeSeconds);
                    c.ConfigurePatienceForRating(ratingPatience, freezeSeconds);
                    c.FreezePatienceRemaining = freezeSeconds;
                    c.SetRatingThresholds(visit.rating_green_threshold, visit.rating_yellow_threshold);
                }
                else
                {
                    Debug.LogWarning($"[CustomerManager] 服务端生成顾客失败：{ApiClient.Instance.LastErrorDetail}");
                }
            }
            if (!IsCurrentState(stateVersion)) { _spawning = false; return; }
            _spawning = false;
            if (c == null)
            {
                if (useRealtimeCustomerApi)
                    return;
                if (gm != null && gm.IsBusinessBatchActive)
                    return;
                int unlockedTier = GameManager.Instance?.UnlockedDishTier ?? dishTier;
                var wants = DishCatalog.PickRandom(n, tier: PickRequestDishTier(unlockedTier));
                c = new Customer(
                    wants,
                    effectivePatienceSeconds,
                    speciesId: null,
                    speciesName: null,
                    isShiny: false,
                    speciesTypes: null);
            }
            if (c.PatienceFreezeSeconds <= 0f)
            {
                float freezeSeconds = CurrentPatienceFreezeSeconds();
                c.ConfigurePatienceForRating(c.RatingPatienceSeconds > 0f ? c.RatingPatienceSeconds : c.MaxPatience, freezeSeconds);
                c.FreezePatienceRemaining = freezeSeconds;
            }
            c.SeatIndex = seat;
            _seatTaken[seat] = true;
            _customers.Add(c);
            OnCustomersChanged?.Invoke();
            Debug.Log($"[CustomerManager] {c.DisplayName} 入座 #{seat}，想吃：{c.WantsText()}");
        }

        private void TrySpawnDueBusinessCustomers()
        {
            var gm = GameManager.Instance;
            if (gm == null || !gm.IsBusinessBatchActive || dayCycle == null) return;
            var timeline = gm.BusinessCustomerTimeline;
            if (timeline == null || timeline.Length == 0) return;

            ApplyRestaurantProgress();
            float currentHour = dayCycle.CurrentHour;
            bool changed = false;
            foreach (var e in timeline)
            {
                if (e == null || string.IsNullOrEmpty(e.customer_id)) continue;
                if (!string.IsNullOrEmpty(e.status) && e.status != "pending") continue;
                if (_spawnedBusinessCustomerIds.Contains(e.customer_id)) continue;
                if (e.arrival_game_hour > currentHour + 0.001f) continue;

                float totalPatience = Mathf.Max(1f, e.patience_seconds);
                float rawFreezeSeconds = e.patience_freeze_seconds > 0f
                    ? e.patience_freeze_seconds
                    : Mathf.Max(0f, gm.CurrentBusinessSession?.snapshot?.bond_modifiers?.patience_freeze_seconds ?? 0f);
                float freezeSeconds = Mathf.Clamp(rawFreezeSeconds, 0f, totalPatience);
                float ratingPatience = e.rating_patience_seconds > 0f
                    ? e.rating_patience_seconds
                    : Mathf.Max(1f, totalPatience - freezeSeconds);
                float elapsedGameSeconds = Mathf.Max(0f, currentHour - e.arrival_game_hour) * 30f;
                float freezeRemaining = Mathf.Max(0f, freezeSeconds - elapsedGameSeconds);
                float ratingElapsed = Mathf.Max(0f, elapsedGameSeconds - freezeSeconds);
                float remainingPatience = ratingPatience - ratingElapsed;
                bool hasRecoveredCookedDish = !string.IsNullOrEmpty(e.cooked_dish_id);
                bool fairyPreventsExpire = gm.BondModifiers != null && gm.BondModifiers.prevent_patience_expire;
                if (dayCycle.IsClosing && !hasRecoveredCookedDish) continue;
                var wants = WantsFromBusinessEvent(e);
                bool fairyCanRetain = fairyPreventsExpire && HasCraftableWantedDish(gm, wants);
                if (remainingPatience <= 0f && !hasRecoveredCookedDish && !fairyCanRetain)
                {
                    if (gm.RecordBusinessCustomerExpired(e.customer_id, currentHour))
                    {
                        _spawnedBusinessCustomerIds.Add(e.customer_id);
                        changed = true;
                    }
                    continue;
                }

                int seat = FindFreeSeat();
                if (seat < 0) break;

                if (wants.Count == 0)
                {
                    if (gm.RecordBusinessCustomerExpired(e.customer_id, currentHour))
                    {
                        _spawnedBusinessCustomerIds.Add(e.customer_id);
                        changed = true;
                    }
                    continue;
                }

                var c = new Customer(
                    wants,
                    ratingPatience,
                    speciesId: e.species_id,
                    speciesName: e.species != null ? e.species.name_cn : e.species_id,
                    isShiny: e.is_shiny,
                    speciesTypes: SpeciesTypes(e.species));
                c.ConfigurePatienceForRating(ratingPatience, freezeSeconds);
                c.SetRatingThresholds(e.rating_green_threshold, e.rating_yellow_threshold);
                c.BusinessCustomerId = e.customer_id;
                c.ArrivalGameHour = e.arrival_game_hour;
                c.Patience = hasRecoveredCookedDish ? Mathf.Max(1f, remainingPatience) : remainingPatience;
                if (fairyCanRetain && c.Patience <= 0f)
                {
                    c.Patience = 0f;
                    c.FairyPatienceHeld = true;
                }
                c.FreezePatienceRemaining = hasRecoveredCookedDish ? 0f : freezeRemaining;
                c.SeatIndex = seat;
                ApplyRecoveredCookedState(c, e, gm.BondModifiers, currentHour);
                _seatTaken[seat] = true;
                _spawnedBusinessCustomerIds.Add(e.customer_id);
                _customers.Add(c);
                changed = true;
                Debug.Log($"[CustomerManager] {c.DisplayName} 按服务端时间线入座 #{seat}，想吃：{c.WantsText()}");
            }
            if (changed) OnCustomersChanged?.Invoke();
        }

        private static List<Dish> WantsFromBusinessEvent(BusinessCustomerEventDto e)
        {
            var wants = new List<Dish>();
            if (e?.wants == null) return wants;
            foreach (var w in e.wants)
            {
                if (w == null || string.IsNullOrEmpty(w.dish_id)) continue;
                var catalogDish = DishCatalog.Find(w.dish_id);
                wants.Add(new Dish
                {
                    id = w.dish_id,
                    displayName = string.IsNullOrEmpty(w.display_name) ? w.dish_id : w.display_name,
                    tier = catalogDish != null ? catalogDish.tier : 1
                });
            }
            return wants;
        }

        private static void ApplyRecoveredCookedState(
            Customer customer,
            BusinessCustomerEventDto e,
            BondModifiersDto modifiers,
            float currentGameHour)
        {
            if (customer == null || e == null || string.IsNullOrEmpty(e.cooked_dish_id)) return;
            var dish = customer.Wants.Find(item => item.id == e.cooked_dish_id);
            customer.PreparedDishId = e.cooked_dish_id;
            customer.PreparedDishName = dish != null ? dish.displayName : e.cooked_dish_id;
            customer.ElectricInstantCookApplied = e.instant_cook_applied;
            customer.CookSource = string.IsNullOrEmpty(e.cook_source) ? "staff" : e.cook_source;
            customer.AutoKitchenSlotIndex = e.auto_slot_index ?? -1;
            customer.MewtwoCookBoostApplied = e.mewtwo_cook_boost_applied;
            customer.MewtwoServeBoostApplied = e.mewtwo_serve_boost_applied;
            customer.MewtwoClearBoostApplied = e.mewtwo_clear_boost_applied;
            customer.DeliveryStartedGameHour = e.delivery_started_game_hour ?? -1f;
            customer.ClearStartedGameHour = e.clear_started_game_hour ?? -1f;

            if (AutoKitchenTiming.TryGetRecoveredWindow(e, modifiers, out var cookWindow))
            {
                customer.CookStartedGameHour = cookWindow.StartGameHour;
                customer.CookExpectedEndGameHour = cookWindow.EndGameHour;
                if (cookWindow.RemainingSeconds(currentGameHour) > 0f)
                {
                    customer.ServiceState = CustomerServiceState.Cooking;
                    customer.BeingServed = true;
                    return;
                }
            }

            customer.ServiceState = CustomerServiceState.ReadyToServe;
            customer.BeingServed = true;
        }

        private int FindFreeSeat()
        {
            for (int i = 0; i < _seatTaken.Count; i++) if (!_seatTaken[i]) return i;
            return -1;
        }

        private void ApplyRestaurantProgress()
        {
            var gm = GameManager.Instance;
            var progress = gm?.P5State?.restaurant_progress;
            if (progress != null)
                EnsureSeatCapacity(progress.seat_capacity + Mathf.Max(0, gm?.BondModifiers?.seat_capacity_bonus ?? 0));
        }

        private void EnsureSeatCapacity(int desired)
        {
            int target = Mathf.Max(1, desired);
            while (_seatTaken.Count < target) _seatTaken.Add(false);
            while (_seatTaken.Count > target && !_seatTaken[_seatTaken.Count - 1])
                _seatTaken.RemoveAt(_seatTaken.Count - 1);
            seatCount = _seatTaken.Count;
        }

        private float CurrentIntervalMultiplier()
        {
            var gm = GameManager.Instance;
            float multiplier = gm?.P5State?.restaurant_progress?.customer_interval_multiplier ?? 1f;
            multiplier *= gm?.BondModifiers?.customer_interval_multiplier ?? 1f;
            return Mathf.Max(0.1f, multiplier);
        }

        private float CurrentSpawnIntervalSeconds()
        {
            if (dayCycle == null) return Random.Range(minSpawnInterval, maxSpawnInterval);
            float hour = dayCycle.CurrentHour;
            Vector2 window;
            if (hour >= 8f && hour < 10f) window = new Vector2(5.5f, 8f);
            else if (hour >= 10f && hour < 11.5f) window = new Vector2(7f, 10f);
            else if (hour >= 11.5f && hour < 13.5f) window = new Vector2(2.8f, 4.4f);
            else if (hour >= 13.5f && hour < 17f) window = new Vector2(8f, 12f);
            else if (hour >= 17f && hour < 19.5f) window = new Vector2(3f, 5f);
            else if (hour >= 19.5f && hour < 20f) window = new Vector2(5f, 8f);
            else if (hour >= 20f && hour < (GameManager.Instance?.BusinessEndGameHour ?? 20f)) window = new Vector2(5.5f, 8f);
            else window = new Vector2(minSpawnInterval, maxSpawnInterval);
            return Random.Range(window.x, window.y);
        }

        private float EffectivePatienceSeconds()
        {
            float multiplier = GameManager.Instance?.BondModifiers?.patience_multiplier ?? 1f;
            return patienceSeconds * Mathf.Max(0.1f, multiplier);
        }

        private float CurrentPatienceFreezeSeconds()
        {
            return Mathf.Max(0f, GameManager.Instance?.BondModifiers?.patience_freeze_seconds ?? 0f);
        }

        private int PickRequestDishTier(int unlockedTier)
        {
            int maxTier = Mathf.Clamp(unlockedTier, 1, 5);
            if (dishTier > 1) return Mathf.Clamp(dishTier, 1, maxTier);
            return Random.Range(1, maxTier + 1);
        }

        private void Update()
        {
            var gm = GameManager.Instance;
            if (_running && gm != null && gm.IsBusinessBatchActive && gm.BusinessSyncShouldPause) return;
            if (_running && gm != null && gm.IsBusinessBatchActive)
                TrySpawnDueBusinessCustomers();
            // 营业收尾：20:00 后不再接客，等店内顾客全部离开 → 正式打烊
            if (_running && dayCycle != null && dayCycle.IsClosing && _customers.Count == 0)
            {
                dayCycle.EndBusinessDay();
                return;
            }
            if (!_running || _customers.Count == 0) return;
            bool changed = false;
            for (int i = _customers.Count - 1; i >= 0; i--)
            {
                var c = _customers[i];
                if (c.BeingServed) continue;
                if (c.ServiceState != CustomerServiceState.Waiting && c.ServiceState != CustomerServiceState.Cooking) continue;
                if (c.FreezePatienceRemaining > 0f)
                {
                    c.FreezePatienceRemaining = Mathf.Max(0f, c.FreezePatienceRemaining - Time.deltaTime);
                    if (c.FreezePatienceRemaining <= 0f) changed = true;
                    continue;
                }
                c.Patience -= Time.deltaTime;
                if (c.Patience <= 0f)
                {
                    bool fairyPreventsExpire = gm?.BondModifiers?.prevent_patience_expire == true;
                    bool closing = dayCycle != null && dayCycle.IsClosing;
                    bool cookingDuringClosing = closing && c.ServiceState == CustomerServiceState.Cooking;
                    bool hasCraftableOrder = c.ServiceState == CustomerServiceState.Cooking
                                             || HasCraftableWantedDish(gm, c.Wants);
                    if (fairyPreventsExpire && hasCraftableOrder && (!closing || cookingDuringClosing))
                    {
                        c.Patience = 0f;
                        if (!c.FairyPatienceHeld)
                        {
                            c.FairyPatienceHeld = true;
                            changed = true;
                        }
                        continue;
                    }
                    if (c.SeatIndex >= 0 && c.SeatIndex < _seatTaken.Count) _seatTaken[c.SeatIndex] = false;
                    _customers.RemoveAt(i);
                    NotifyCustomerExpired(c);
                    changed = true;
                    if (fairyPreventsExpire && !hasCraftableOrder)
                        Debug.Log($"[CustomerManager] 食材不足，妖精羁绊无法留客 (座位 #{c.SeatIndex})");
                    else if (closing && fairyPreventsExpire)
                        Debug.Log($"[CustomerManager] 妖精留客在收尾阶段离店 (座位 #{c.SeatIndex})");
                    else
                        Debug.Log($"[CustomerManager] 顾客等不及离开 (座位 #{c.SeatIndex})");
                }
            }
            if (changed) OnCustomersChanged?.Invoke();
        }

        private static bool HasCraftableWantedDish(GameManager gm, IReadOnlyList<Dish> wants)
        {
            if (gm == null || wants == null) return false;
            foreach (var dish in wants)
            {
                if (dish == null || string.IsNullOrEmpty(dish.id)) continue;
                var need = RecipeBook.IngredientsOf(dish.id);
                if (need == null) continue;
                bool affordable = true;
                foreach (var item in need)
                {
                    if (!gm.Ingredients.HasEnough(item.Key, item.Value))
                    {
                        affordable = false;
                        break;
                    }
                }
                if (affordable) return true;
            }
            return false;
        }

        /// <summary>服务生收取树果并清理餐位后调用：顾客离席，腾出座位。</summary>
        public void Satisfy(Customer c)
        {
            if (c == null || !_customers.Contains(c)) return;
            if (c.SeatIndex >= 0 && c.SeatIndex < _seatTaken.Count) _seatTaken[c.SeatIndex] = false;
            _customers.Remove(c);
            if (c.CanRecruit) AddOrReplaceRecruitable(c);
            OnCustomersChanged?.Invoke();
        }

        public void NotifyCustomerChanged()
        {
            OnCustomersChanged?.Invoke();
        }

        public void RemoveRecruitable(Customer c)
        {
            if (c == null) return;
            if (!string.IsNullOrEmpty(c.VisitId))
            {
                RemoveRecruitable(c.VisitId);
                return;
            }
            if (_recruitableCustomers.Remove(c)) OnCustomersChanged?.Invoke();
        }

        public void RemoveRecruitable(string visitId)
        {
            if (string.IsNullOrEmpty(visitId)) return;
            bool removed = false;
            for (int i = _recruitableCustomers.Count - 1; i >= 0; i--)
            {
                if (_recruitableCustomers[i]?.VisitId != visitId) continue;
                _recruitableCustomers.RemoveAt(i);
                removed = true;
            }
            if (removed) OnCustomersChanged?.Invoke();
        }

        public async System.Threading.Tasks.Task RefreshRecruitableFromServer()
        {
            if (_loadingRecruitable || ApiClient.Instance == null || !ApiClient.Instance.IsLoggedIn) return;
            int stateVersion = GameManager.Instance != null ? GameManager.Instance.StateVersion : 0;
            _loadingRecruitable = true;
            var result = await ApiClient.Instance.GetRecruitableCustomersAsync();
            _loadingRecruitable = false;
            if (!IsCurrentState(stateVersion)) return;
            if (result?.visits == null) return;

            _recruitableCustomers.Clear();
            foreach (var visit in result.visits)
            {
                var wants = new List<Dish>();
                foreach (var w in visit.wants)
                    wants.Add(new Dish { id = w.dish_id, displayName = w.display_name, tier = dishTier });
                AddOrReplaceRecruitable(new Customer(
                    wants,
                    visit.id,
                    visit.species_id,
                    visit.species != null ? visit.species.name_cn : visit.species_id,
                    visit.is_shiny,
                    canRecruit: true,
                    speciesTypes: SpeciesTypes(visit.species)));
            }
            OnCustomersChanged?.Invoke();
        }

        private void ResetRuntimeState()
        {
            StopAllCoroutines();
            _running = false;
            _spawning = false;
            _loadingRecruitable = false;
            _customers.Clear();
            _recruitableCustomers.Clear();
            _spawnedBusinessCustomerIds.Clear();
            for (int i = 0; i < _seatTaken.Count; i++) _seatTaken[i] = false;
            OnCustomersChanged?.Invoke();
            Debug.Log("[CustomerManager] 已清空上一玩家顾客现场");
        }

        private void ResetBusinessRuntimeState()
        {
            StopAllCoroutines();
            _spawning = false;
            _customers.Clear();
            _spawnedBusinessCustomerIds.Clear();
            for (int i = 0; i < _seatTaken.Count; i++) _seatTaken[i] = false;
            _running = dayCycle != null && dayCycle.IsBusiness;
            if (_running)
            {
                if (GameManager.Instance != null && GameManager.Instance.IsBusinessBatchActive)
                    TrySpawnDueBusinessCustomers();
                else
                    StartCoroutine(SpawnLoop());
            }
            OnCustomersChanged?.Invoke();
            Debug.Log("[CustomerManager] 已恢复到营业会话最后确认点");
        }

        private static bool IsCurrentState(int stateVersion)
        {
            var gm = GameManager.Instance;
            return gm == null || gm.StateVersion == stateVersion;
        }

        private Customer FindRecruitable(string visitId)
        {
            foreach (var c in _recruitableCustomers)
                if (c.VisitId == visitId) return c;
            return null;
        }

        private void AddOrReplaceRecruitable(Customer candidate)
        {
            if (candidate == null) return;
            for (int i = _recruitableCustomers.Count - 1; i >= 0; i--)
            {
                var existing = _recruitableCustomers[i];
                bool sameVisit = !string.IsNullOrEmpty(candidate.VisitId) && existing.VisitId == candidate.VisitId;
                bool sameSpecies = !string.IsNullOrEmpty(candidate.SpeciesId) && existing.SpeciesId == candidate.SpeciesId;
                if (!sameVisit && !sameSpecies) continue;
                if (sameSpecies && existing.IsShiny && !candidate.IsShiny) return;
                _recruitableCustomers.RemoveAt(i);
            }
            _recruitableCustomers.Add(candidate);
        }

        private static string[] SpeciesTypes(PokemonSpeciesDto species)
        {
            if (species == null) return null;
            if (species.types != null && species.types.Length > 0) return species.types;
            var result = new List<string>();
            if (!string.IsNullOrEmpty(species.type1)) result.Add(species.type1);
            if (!string.IsNullOrEmpty(species.type2)) result.Add(species.type2);
            return result.Count > 0 ? result.ToArray() : null;
        }

        private async void NotifyCustomerExpired(Customer c)
        {
            if (c == null) return;
            if (c.BeingServed || !string.IsNullOrEmpty(c.PreparedDishId)) return;
            if (c.ServiceState != CustomerServiceState.Waiting && c.ServiceState != CustomerServiceState.Cooking) return;
            if (GameManager.Instance != null && GameManager.Instance.IsBusinessBatchActive)
            {
                if (!string.IsNullOrEmpty(c.BusinessCustomerId) && !c.BatchResultRecorded)
                {
                    c.BatchResultRecorded = GameManager.Instance.RecordBusinessCustomerExpired(
                        c.BusinessCustomerId,
                        dayCycle != null ? dayCycle.CurrentHour : GameManager.Instance.CurrentGameHour);
                }
                return;
            }
            if (string.IsNullOrEmpty(c.VisitId)) return;
            if (ApiClient.Instance == null || !ApiClient.Instance.IsLoggedIn) return;
            await ApiClient.Instance.AbandonCustomerAsync(c.VisitId, "expired");
        }
    }
}
