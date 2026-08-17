using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;
using PokemonPicnic.Core;
using PokemonPicnic.Data;
using PokemonPicnic.Economy;
using PokemonPicnic.Online;

namespace PokemonPicnic.Gameplay
{
    /// <summary>
    /// 员工服务管线：厨师制作 -> 服务生送餐结算 -> 服务生收果清位。
    /// 第一版不做实体移动，用职责和忙闲状态表达吞吐瓶颈。
    /// </summary>
    public class KitchenManager : MonoBehaviour
    {
        [SerializeField] private CustomerManager customerManager;
        [SerializeField] private float cookSeconds = 5f;
        [SerializeField] private float serveSeconds = 2f;
        [SerializeField] private float clearSeconds = 2f;
        [SerializeField] private float minEatingSeconds = 8f;
        [SerializeField] private float maxEatingSeconds = 14f;
        private const float LowStaminaRatio = 0.05f;
        private const float LowStaminaEfficiency = 0.5f;

        private enum ServiceJobType { Deliver, Clear }

        public class WorkerTaskSnapshot
        {
            public int workerId;
            public string role;
            public string action;
            public string customerName;
            public int seatIndex = -1;
            public string dishName;
            public float remainingSeconds;
            public bool isSettling;

            public string Summary()
            {
                string seat = seatIndex >= 0 ? $"座#{seatIndex}" : "无座位";
                string target = string.IsNullOrEmpty(customerName) ? seat : $"{seat} {customerName}";
                string dish = string.IsNullOrEmpty(dishName) ? "" : $" {dishName}";
                string timer = remainingSeconds > 0f ? $" {Mathf.CeilToInt(remainingSeconds)}s" : "";
                return $"{KitchenManager.RoleName(role)} {action}{dish} -> {target}{timer}";
            }
        }

        private class PendingCookJob
        {
            public Customer customer;
            public Dish dish;
            public int workerId;
            public string cookSource;
            public int autoSlotIndex = -1;
        }

        private class CookJob
        {
            public Customer customer;
            public string dishId;
            public string dishName;
            public int workerId;
            public float timer;
            public string cookSource;
            public int autoSlotIndex = -1;
            public bool mewtwoBoostApplied;
        }

        private class ServiceJobState
        {
            public Customer customer;
            public string dishId;
            public int workerId;
            public ServiceJobType type;
            public float timer;
            public bool settling;
            public float startedGameHour = -1f;
            public bool mewtwoBoostApplied;
        }

        private class EatingJob
        {
            public Customer customer;
            public string dishId;
            public int workerId;
            public float timer;
            public bool settling;
        }

        private readonly List<CookJob> _cookJobs = new();
        private readonly List<ServiceJobState> _serviceJobs = new();
        private readonly List<PendingCookJob> _pendingCookJobs = new();
        private readonly List<EatingJob> _eatingJobs = new();
        private readonly Dictionary<int, int> _workerTaskCounts = new();
        private readonly Dictionary<int, float> _autoSlotSafeEndGameHours = new();
        private string _autoKitchenSessionId;
        private float _nextBottleneckLog;
        private string _lastBottleneckMessage = "";
        private float _lastBottleneckExpiresAt;

        public event System.Action OnKitchenChanged;
        public string CurrentBottleneckText => Time.time <= _lastBottleneckExpiresAt ? _lastBottleneckMessage : "";
        public int ActiveTaskCount => _pendingCookJobs.Count + _cookJobs.Count + _serviceJobs.Count;
        public int AutoKitchenTotalSlots => Mathf.Max(0, GameManager.Instance?.BondModifiers?.auto_kitchen_slots ?? 0);
        public int AutoKitchenBusySlots
        {
            get
            {
                int count = 0;
                for (int slot = 0; slot < AutoKitchenTotalSlots; slot++)
                    if (IsAutoSlotBusy(slot)) count++;
                return count;
            }
        }

        private void OnEnable()
        {
            // P4 起食材只来自服务端购买/扣减；不再本地播种免费库存。
            if (GameManager.Instance != null)
            {
                GameManager.Instance.OnLocalStateReset += ResetRuntimeState;
                GameManager.Instance.OnBusinessRuntimeReset += ResetRuntimeState;
            }
        }

        private void OnDisable()
        {
            if (GameManager.Instance != null)
            {
                GameManager.Instance.OnLocalStateReset -= ResetRuntimeState;
                GameManager.Instance.OnBusinessRuntimeReset -= ResetRuntimeState;
            }
        }

        private void Update()
        {
            var gm = GameManager.Instance;
            if (gm == null || customerManager == null) return;
            SyncAutoKitchenSession(gm);
            if (gm.BusinessSyncShouldPause) return;

            ReconcileRecoveredAutoCookJobs(gm);
            TickCookJobs();
            TickServiceJobs(gm);
            TickEatingJobs(gm);
            TryStartServiceJobs(gm);
            TryStartCookJobs(gm);
        }

        private void TickCookJobs()
        {
            for (int i = _cookJobs.Count - 1; i >= 0; i--)
            {
                var job = _cookJobs[i];
                job.timer -= Time.deltaTime;
                if (job.timer > 0f) continue;
                _cookJobs.RemoveAt(i);
                FinishCook(job);
            }
        }

        private void TickServiceJobs(GameManager gm)
        {
            for (int i = _serviceJobs.Count - 1; i >= 0; i--)
            {
                var job = _serviceJobs[i];
                job.timer -= Time.deltaTime;
                if (job.timer > 0f) continue;

                _serviceJobs.RemoveAt(i);
                if (job.type == ServiceJobType.Deliver)
                {
                    StartEating(job);
                }
                else
                {
                    FinishClear(job);
                }
            }
        }

        private void TickEatingJobs(GameManager gm)
        {
            for (int i = _eatingJobs.Count - 1; i >= 0; i--)
            {
                var job = _eatingJobs[i];
                if (job.settling) continue;
                job.timer -= Time.deltaTime;
                if (job.customer != null)
                    job.customer.EatingSecondsRemaining = Mathf.Max(0f, job.timer);
                if (job.timer > 0f) continue;

                job.settling = true;
                FinishEating(gm, job);
            }
        }

        private void TryStartCookJobs(GameManager gm)
        {
            if (gm != null && gm.IsBusinessBatchActive && !AutoKitchenTiming.CanStartAtGameHour(gm.CurrentGameHour))
            {
                if (HasWaitingCustomer())
                    LogBottleneck("[Kitchen] 已到 24:00，不再开始新制作");
                return;
            }

            for (int slot = 0; slot < Mathf.Max(0, gm?.BondModifiers?.auto_kitchen_slots ?? 0); slot++)
            {
                if (IsAutoSlotBusy(slot)) continue;
                if (!TryFindNextCookOrder(gm, out var autoCustomer, out var autoDish)) break;
                StartCookAsync(gm, autoCustomer, autoDish, 0, "auto", slot);
            }

            while (true)
            {
                int workerId = AssignWorker(gm, "chef");
                if (workerId < 0)
                {
                    if (HasCraftableWaitingOrder(gm))
                        LogBottleneck("[Kitchen] 有可制作订单，但没有空闲厨师");
                    return;
                }

                if (!TryFindNextCookOrder(gm, out var customer, out var dish))
                {
                    if (HasWaitingCustomer())
                        LogBottleneck(WaitingOrderBlockReason(gm));
                    return;
                }

                StartCookAsync(gm, customer, dish, workerId, "staff", -1);
            }
        }

        private async void StartCookAsync(
            GameManager gm,
            Customer customer,
            Dish dish,
            int workerId,
            string cookSource,
            int autoSlotIndex)
        {
            if (customer == null || dish == null) return;
            int stateVersion = gm.StateVersion;
            bool isAuto = cookSource == "auto";
            float cookStartGameHour = gm.CurrentGameHour;
            if (isAuto && gm.IsBusinessBatchActive)
            {
                cookStartGameHour = AutoKitchenTiming.NextStartGameHour(
                    cookStartGameHour,
                    AutoSlotSafeEndGameHour(autoSlotIndex));
            }
            if (gm.IsBusinessBatchActive && !AutoKitchenTiming.CanStartAtGameHour(cookStartGameHour))
            {
                LogBottleneck("[Kitchen] 自动厨房上一任务已跨过 24:00，不再开始新制作");
                return;
            }

            customer.ServiceState = CustomerServiceState.Cooking;
            customer.BeingServed = false;
            customerManager.NotifyCustomerChanged();
            bool mewtwoBoost = !isAuto && gm.MewtwoTaskBoostActive();
            float duration = AdjustedCookSeconds(gm, workerId, isAuto, mewtwoBoost);
            var pendingJob = new PendingCookJob
            {
                customer = customer,
                dish = dish,
                workerId = workerId,
                cookSource = isAuto ? "auto" : "staff",
                autoSlotIndex = isAuto ? autoSlotIndex : -1,
            };
            _pendingCookJobs.Add(pendingJob);
            NotifyKitchenChanged();

            bool ok = gm.IsBusinessBatchActive
                ? gm.ReserveBusinessDishIngredients(
                    dish.id,
                    customer.BusinessCustomerId,
                    cookStartGameHour,
                    workerId,
                    isAuto ? "auto" : "staff",
                    autoSlotIndex)
                : await gm.CookDish(dish.id);
            _pendingCookJobs.Remove(pendingJob);
            NotifyKitchenChanged();
            if (!IsCurrentState(stateVersion)) return;
            if (!ok)
            {
                customer.BeingServed = false;
                customer.ServiceState = CustomerServiceState.Waiting;
                customerManager.NotifyCustomerChanged();
                LogBottleneck("[Kitchen] 做菜扣料失败，可能是并行制作导致食材不足");
                return;
            }
            if (!IsCustomerPresent(customer))
            {
                Debug.Log($"[Kitchen] {(isAuto ? $"自动厨房#{autoSlotIndex + 1}" : $"厨师#{workerId}")} 做菜期间顾客已离开，{dish.displayName} 作废");
                return;
            }

            if (!isAuto) IncrementWorkerTaskCount(workerId);
            bool instant = ElectricInstantCookApplies(gm, customer, dish);
            customer.ElectricInstantCookApplied = instant;
            customer.CookSource = isAuto ? "auto" : "staff";
            customer.AutoKitchenSlotIndex = isAuto ? autoSlotIndex : -1;
            customer.MewtwoCookBoostApplied = mewtwoBoost;
            customer.CookStartedGameHour = cookStartGameHour;
            customer.CookExpectedEndGameHour = AutoKitchenTiming.SafeEndGameHour(
                cookStartGameHour,
                instant ? 0f : duration);
            if (isAuto && gm.IsBusinessBatchActive)
                SetAutoSlotSafeEndGameHour(autoSlotIndex, customer.CookExpectedEndGameHour);
            float cookTimer = instant
                ? 0f
                : isAuto && gm.IsBusinessBatchActive
                    ? AutoKitchenTiming.RemainingSeconds(customer.CookExpectedEndGameHour, gm.CurrentGameHour)
                    : duration;
            var job = new CookJob
            {
                customer = customer,
                dishId = dish.id,
                dishName = dish.displayName,
                workerId = workerId,
                timer = cookTimer,
                cookSource = isAuto ? "auto" : "staff",
                autoSlotIndex = isAuto ? autoSlotIndex : -1,
                mewtwoBoostApplied = mewtwoBoost,
            };
            string cookLabel = isAuto ? $"自动厨房#{autoSlotIndex + 1}" : $"厨师#{workerId}";
            if (instant)
            {
                Debug.Log($"[Kitchen] 电系羁绊触发，{cookLabel} 瞬间完成 {dish.displayName}（座#{customer.SeatIndex}）");
                FinishCook(job);
            }
            else
            {
                _cookJobs.Add(job);
                Debug.Log($"[Kitchen] {cookLabel} 开始烹饪 {dish.displayName}（座#{customer.SeatIndex}，{cookTimer:0.##}秒）");
                NotifyKitchenChanged();
            }
        }

        private void TryStartServiceJobs(GameManager gm)
        {
            while (true)
            {
                int workerId = AssignWorker(gm, "waiter");
                if (workerId < 0)
                {
                    if (HasCustomerState(CustomerServiceState.PaidWaitingClear))
                        LogBottleneck("[Kitchen] 有餐位待清理，但没有空闲服务生");
                    else if (HasCustomerState(CustomerServiceState.ReadyToServe))
                        LogBottleneck("[Kitchen] 有完成的菜待送餐，但没有空闲服务生");
                    return;
                }

                var clearTarget = FindCustomerByState(CustomerServiceState.PaidWaitingClear);
                if (clearTarget != null)
                {
                    StartClear(gm, clearTarget, workerId);
                    continue;
                }

                var deliverTarget = FindCustomerByState(CustomerServiceState.ReadyToServe);
                if (deliverTarget != null)
                {
                    StartDeliver(gm, deliverTarget, workerId);
                    continue;
                }

                return;
            }
        }

        private void StartDeliver(GameManager gm, Customer customer, int workerId)
        {
            bool mewtwoBoost = gm.MewtwoTaskBoostActive();
            float duration = AdjustedServeSeconds(gm, workerId, mewtwoBoost);
            gm.ReserveOptimisticBusinessServiceStamina(workerId);
            IncrementWorkerTaskCount(workerId);
            var job = new ServiceJobState
            {
                customer = customer,
                dishId = customer.PreparedDishId,
                workerId = workerId,
                type = ServiceJobType.Deliver,
                timer = duration,
                startedGameHour = gm.CurrentGameHour,
                mewtwoBoostApplied = mewtwoBoost,
            };
            _serviceJobs.Add(job);
            customer.ServiceState = CustomerServiceState.Serving;
            customer.DeliveryStartedGameHour = job.startedGameHour;
            customer.MewtwoServeBoostApplied = mewtwoBoost;
            Debug.Log($"[Kitchen] 服务生#{workerId} 开始送餐 {customer.PreparedDishName}（座#{customer.SeatIndex}）");
            customerManager.NotifyCustomerChanged();
            NotifyKitchenChanged();
        }

        private void StartClear(GameManager gm, Customer customer, int workerId)
        {
            bool mewtwoBoost = gm.MewtwoTaskBoostActive();
            float duration = AdjustedClearSeconds(gm, workerId, mewtwoBoost);
            gm.ReserveOptimisticBusinessServiceStamina(workerId);
            IncrementWorkerTaskCount(workerId);
            var job = new ServiceJobState
            {
                customer = customer,
                workerId = workerId,
                type = ServiceJobType.Clear,
                timer = duration,
                startedGameHour = gm.CurrentGameHour,
                mewtwoBoostApplied = mewtwoBoost,
            };
            _serviceJobs.Add(job);
            customer.ServiceState = CustomerServiceState.Clearing;
            customer.ClearStartedGameHour = job.startedGameHour;
            customer.MewtwoClearBoostApplied = mewtwoBoost;
            Debug.Log($"[Kitchen] 服务生#{workerId} 开始收取树果并清理座#{customer.SeatIndex}");
            customerManager.NotifyCustomerChanged();
            NotifyKitchenChanged();
        }

        private void FinishCook(CookJob job)
        {
            var c = job.customer;
            if (c == null) return;
            if (!IsCustomerPresent(c))
            {
                string missingLabel = job.cookSource == "auto" ? $"自动厨房#{job.autoSlotIndex + 1}" : $"厨师#{job.workerId}";
                Debug.Log($"[Kitchen] {missingLabel} 完成的菜无人接收，订单作废");
                return;
            }
            var dish = c.Wants.Find(d => d.id == job.dishId);
            c.PreparedDishId = job.dishId;
            c.PreparedDishName = dish != null ? dish.displayName : job.dishId;
            c.ServiceState = CustomerServiceState.ReadyToServe;
            c.BeingServed = true;
            string cookLabel = job.cookSource == "auto" ? $"自动厨房#{job.autoSlotIndex + 1}" : $"厨师#{job.workerId}";
            Debug.Log($"[Kitchen] {cookLabel} 完成 {c.PreparedDishName}（座#{c.SeatIndex}），等待服务生送餐");
            customerManager.NotifyCustomerChanged();
            NotifyKitchenChanged();
        }

        private void StartEating(ServiceJobState job)
        {
            var c = job.customer;
            if (c == null) return;
            if (!IsCustomerPresent(c))
            {
                Debug.Log($"[Kitchen] 服务生#{job.workerId} 送达时顾客已离开，订单作废");
                return;
            }

            float duration = Random.Range(minEatingSeconds, maxEatingSeconds);
            c.ServiceState = CustomerServiceState.Eating;
            c.BeingServed = true;
            c.DeliveryWorkerId = job.workerId;
            c.EatingSecondsRemaining = duration;
            _eatingJobs.Add(new EatingJob
            {
                customer = c,
                dishId = job.dishId,
                workerId = job.workerId,
                timer = duration,
            });
            Debug.Log($"[Kitchen] 服务生#{job.workerId} 完成送餐 {c.PreparedDishName}（座#{c.SeatIndex}），顾客开始就餐 {duration:0.##}秒");
            customerManager.NotifyCustomerChanged();
            NotifyKitchenChanged();
        }

        private async void FinishEating(GameManager gm, EatingJob job)
        {
            int stateVersion = gm.StateVersion;
            var c = job.customer;
            string dishId = job.dishId;
            if (c == null)
            {
                _eatingJobs.Remove(job);
                NotifyKitchenChanged();
                return;
            }
            if (!IsCustomerPresent(c))
            {
                _eatingJobs.Remove(job);
                NotifyKitchenChanged();
                return;
            }

            var dish = c.Wants.Find(d => d.id == dishId);
            int speedScore = ScoreSpeed(c);
            if (gm.IsBusinessBatchActive)
            {
                c.EatingSecondsRemaining = 0f;
                c.CanRecruit = false;
                c.PendingBerry = "待确认树果";
                c.PendingBerryQty = 1;
                c.ServiceState = CustomerServiceState.PaidWaitingClear;
                c.BeingServed = true;
                _eatingJobs.Remove(job);
                Debug.Log($"[Kitchen] {c.DisplayName} 吃完 {dish?.displayName}，等待服务生收果清理后提交 chunk");
                customerManager.NotifyCustomerChanged();
                NotifyKitchenChanged();
                return;
            }

            var result = await gm.SettleCustomer(c.VisitId, dishId, speedScore);
            if (!IsCurrentState(stateVersion)) return;
            c.EatingSecondsRemaining = 0f;
            if (result != null)
            {
                c.CanRecruit = result.can_recruit_visit;
                c.PendingBerry = result.berry;
                c.PendingBerryQty = result.berry_qty;
                c.ServiceState = CustomerServiceState.PaidWaitingClear;
                string bonus = result.same_chain_bonus_applied ? $"，同链加成 ×{result.same_chain_bonus_multiplier:0.0}" : "";
                Debug.Log($"[Kitchen] {c.DisplayName} 吃完 {dish?.displayName}，餐位留下 {result.berry}×{result.berry_qty}，招募喜爱度 +{result.affection_gain}，进化基准 +{result.evolution_affection_gain}，评价 {result.rating}%{bonus}");
                LogPokemonGrowth(result.updated_pokemon);
            }
            else
            {
                if (ApiClient.Instance != null && ApiClient.Instance.IsLoggedIn)
                {
                    Debug.LogWarning($"[Kitchen] {c.DisplayName} 结算失败，本次不会增加树果或喜爱度：{ApiClient.Instance.LastErrorDetail}");
                    c.ServiceState = CustomerServiceState.ReadyToServe;
                    c.BeingServed = true;
                    _eatingJobs.Remove(job);
                    customerManager.NotifyCustomerChanged();
                    NotifyKitchenChanged();
                    return;
                }

                string berry = BerryCatalog.SettlementBerries[Random.Range(0, BerryCatalog.SettlementBerries.Length)];
                c.PendingBerry = berry;
                c.PendingBerryQty = 1;
                c.ServiceState = CustomerServiceState.PaidWaitingClear;
                Debug.Log($"[Kitchen] 顾客吃完 {dish?.displayName}，离线兜底付 {berry}，不增加喜爱度");
                gm.EarnBerries(berry, 1);
            }
            c.BeingServed = true;
            _eatingJobs.Remove(job);
            customerManager.NotifyCustomerChanged();
            NotifyKitchenChanged();
        }

        private void FinishClear(ServiceJobState job)
        {
            var c = job.customer;
            if (c == null) return;
            var gm = GameManager.Instance;
            if (gm != null && gm.IsBusinessBatchActive && !string.IsNullOrEmpty(c.BusinessCustomerId) && !c.BatchResultRecorded)
            {
                string estimatedBerry = "";
                int estimatedQty = 0;
                int speedScore = ScoreSpeed(c);
                if (!gm.RecordBusinessCustomerServed(
                        c.BusinessCustomerId,
                        c.PreparedDishId,
                        gm.CurrentGameHour,
                        speedScore,
                        c.DeliveryWorkerId,
                        job.workerId,
                        c.DeliveryStartedGameHour,
                        job.startedGameHour,
                        out estimatedBerry,
                        out estimatedQty))
                {
                    job.settling = false;
                    c.ServiceState = CustomerServiceState.PaidWaitingClear;
                    c.BeingServed = true;
                    Debug.LogWarning($"[Kitchen] {c.DisplayName} 清理完成但本地结算暂不可提交，等待下一帧重试");
                    customerManager.NotifyCustomerChanged();
                    NotifyKitchenChanged();
                    return;
                }
                c.BatchResultRecorded = true;
                c.PendingBerry = string.IsNullOrEmpty(estimatedBerry) ? c.PendingBerry : estimatedBerry;
                c.PendingBerryQty = Mathf.Max(1, estimatedQty);
            }
            Debug.Log($"[Kitchen] 服务生#{job.workerId} 收取 {c.PendingBerry}×{c.PendingBerryQty}，清理座#{c.SeatIndex}");
            customerManager.Satisfy(c);
            NotifyKitchenChanged();
        }

        private bool TryFindNextCookOrder(GameManager gm, out Customer customer, out Dish dish)
        {
            foreach (var c in customerManager.Customers)
            {
                if (c.ServiceState != CustomerServiceState.Waiting) continue;
                foreach (var wanted in c.Wants)
                {
                    var need = RecipeBook.IngredientsOf(wanted.id);
                    if (need == null) continue;
                    if (!CanAfford(gm.Ingredients, need)) continue;
                    customer = c;
                    dish = wanted;
                    return true;
                }
            }
            customer = null;
            dish = null;
            return false;
        }

        private Customer FindCustomerByState(CustomerServiceState state)
        {
            foreach (var c in customerManager.Customers)
                if (c.ServiceState == state) return c;
            return null;
        }

        private bool HasCustomerState(CustomerServiceState state)
        {
            return FindCustomerByState(state) != null;
        }

        private bool HasWaitingCustomer()
        {
            foreach (var c in customerManager.Customers)
                if (c.ServiceState == CustomerServiceState.Waiting) return true;
            return false;
        }

        private bool IsCustomerPresent(Customer customer)
        {
            foreach (var c in customerManager.Customers)
                if (ReferenceEquals(c, customer)) return true;
            return false;
        }

        private void ResetRuntimeState()
        {
            _cookJobs.Clear();
            _serviceJobs.Clear();
            _pendingCookJobs.Clear();
            _eatingJobs.Clear();
            _workerTaskCounts.Clear();
            _autoSlotSafeEndGameHours.Clear();
            _autoKitchenSessionId = null;
            _lastBottleneckMessage = "";
            _lastBottleneckExpiresAt = 0f;
            Debug.Log("[Kitchen] 已清空上一玩家厨房任务");
            NotifyKitchenChanged();
        }

        private static bool IsCurrentState(int stateVersion)
        {
            var gm = GameManager.Instance;
            return gm == null || gm.StateVersion == stateVersion;
        }

        private bool HasCraftableWaitingOrder(GameManager gm)
        {
            return TryFindNextCookOrder(gm, out _, out _);
        }

        private string WaitingOrderBlockReason(GameManager gm)
        {
            foreach (var c in customerManager.Customers)
            {
                if (c.ServiceState != CustomerServiceState.Waiting) continue;
                foreach (var wanted in c.Wants)
                {
                    var need = RecipeBook.IngredientsOf(wanted.id);
                    if (need == null) continue;
                    var missing = MissingIngredients(gm.Ingredients, need);
                    if (missing.Count > 0)
                        return $"[Kitchen] 食材不足：座#{c.SeatIndex} {c.DisplayName} 想吃 {wanted.displayName}，缺 {string.Join("、", missing)}";
                }
            }
            return "[Kitchen] 有顾客等待，但当前没有可制作菜品";
        }

        private static List<string> MissingIngredients(Inventory have, Dictionary<string, int> need)
        {
            var result = new List<string>();
            foreach (var kv in need)
            {
                int owned = have.Get(kv.Key);
                if (owned < kv.Value) result.Add($"{kv.Key}×{kv.Value - owned}");
            }
            return result;
        }

        private static void LogPokemonGrowth(PlayerPokemonDto[] updated)
        {
            if (updated == null || updated.Length == 0)
            {
                Debug.Log("[Kitchen] 本次没有伙伴获得进化喜爱度");
                return;
            }
            var parts = new List<string>();
            foreach (var p in updated)
            {
                string name = p.species != null ? p.species.name_cn : p.species_id;
                parts.Add($"#{p.id} {name} {p.evolution_affection_current}/{p.evolution_affection_cap}");
            }
            Debug.Log($"[Kitchen] 伙伴喜爱度更新：{string.Join("；", parts)}");
        }

        private static int ScoreSpeed(Customer c)
        {
            if (c == null || c.MaxPatience <= 0f) return 5;
            if (GameManager.Instance?.BondModifiers?.articuno_best_rating == true) return 5;
            float remaining = Mathf.Clamp01(c.RatingPatienceRatio);
            float green = c.RatingGreenThreshold > 0f ? Mathf.Clamp01(c.RatingGreenThreshold) : 0.5f;
            float yellow = c.RatingYellowThreshold > 0f ? Mathf.Clamp01(c.RatingYellowThreshold) : 0.2f;
            if (yellow > green) yellow = green;
            if (remaining >= green) return 5;
            if (remaining >= yellow) return 3;
            return 1;
        }

        private static bool CanAfford(Inventory have, Dictionary<string, int> need)
        {
            foreach (var kv in need)
                if (!have.HasEnough(kv.Key, kv.Value)) return false;
            return true;
        }

        private int AssignWorker(GameManager gm, string role)
        {
            var workers = gm?.P5State?.pokemon;
            if (workers == null) return -1;
            int bestId = -1;
            float bestRatio = -1f;
            float bestRoleEfficiency = -1f;
            int bestTaskCount = int.MaxValue;
            bool bestHealthy = false;
            foreach (var p in workers)
            {
                if (!p.is_active) continue;
                if (IsWorkerBusy(p.id)) continue;
                if (!CanDoRole(p, role)) continue;
                float ratio = ProjectedStaminaRatio(gm, p);
                bool healthy = ratio > LowStaminaRatio;
                float roleEfficiency = RoleEfficiency(p, role);
                int taskCount = WorkerTaskCount(p.id);
                bool better = bestId < 0
                    || (healthy && !bestHealthy)
                    || (healthy == bestHealthy && ratio > bestRatio + 0.0001f)
                    || (healthy == bestHealthy && Mathf.Abs(ratio - bestRatio) <= 0.0001f && roleEfficiency > bestRoleEfficiency + 0.0001f)
                    || (healthy == bestHealthy && Mathf.Abs(ratio - bestRatio) <= 0.0001f && Mathf.Abs(roleEfficiency - bestRoleEfficiency) <= 0.0001f && taskCount < bestTaskCount)
                    || (healthy == bestHealthy && Mathf.Abs(ratio - bestRatio) <= 0.0001f && Mathf.Abs(roleEfficiency - bestRoleEfficiency) <= 0.0001f && taskCount == bestTaskCount && p.id < bestId);
                if (better)
                {
                    bestId = p.id;
                    bestRatio = ratio;
                    bestHealthy = healthy;
                    bestRoleEfficiency = roleEfficiency;
                    bestTaskCount = taskCount;
                }
            }
            return bestId;
        }

        private bool IsWorkerBusy(int pokemonId)
        {
            foreach (var job in _pendingCookJobs)
                if (job.workerId == pokemonId) return true;
            foreach (var job in _cookJobs)
                if (job.workerId == pokemonId) return true;
            foreach (var job in _serviceJobs)
                if (job.workerId == pokemonId) return true;
            return false;
        }

        private bool IsAutoSlotBusy(int slotIndex)
        {
            foreach (var job in _pendingCookJobs)
                if (job.cookSource == "auto" && job.autoSlotIndex == slotIndex) return true;
            foreach (var job in _cookJobs)
                if (job.cookSource == "auto" && job.autoSlotIndex == slotIndex) return true;
            return false;
        }

        private void ReconcileRecoveredAutoCookJobs(GameManager gm)
        {
            if (gm == null || customerManager == null || !gm.IsBusinessBatchActive) return;
            ReconcileRecoveredAutoCookJobsAt(gm.CurrentGameHour);
        }

        private void ReconcileRecoveredAutoCookJobsAt(float currentGameHour)
        {
            if (customerManager == null) return;
            bool restoredAny = false;
            foreach (var customer in customerManager.Customers)
            {
                if (customer == null || customer.CookSource != "auto") continue;
                if (customer.AutoKitchenSlotIndex < 0 || customer.CookExpectedEndGameHour < 0f) continue;

                SetAutoSlotSafeEndGameHour(customer.AutoKitchenSlotIndex, customer.CookExpectedEndGameHour);
                if (customer.ServiceState != CustomerServiceState.Cooking || HasCookJob(customer)) continue;

                float remainingSeconds = AutoKitchenTiming.RemainingSeconds(
                    customer.CookExpectedEndGameHour,
                    currentGameHour);
                var job = new CookJob
                {
                    customer = customer,
                    dishId = customer.PreparedDishId,
                    dishName = customer.PreparedDishName,
                    workerId = 0,
                    timer = remainingSeconds,
                    cookSource = "auto",
                    autoSlotIndex = customer.AutoKitchenSlotIndex,
                };
                if (remainingSeconds <= 0f)
                {
                    FinishCook(job);
                    continue;
                }

                _cookJobs.Add(job);
                restoredAny = true;
                Debug.Log(
                    $"[Kitchen] 已恢复自动厨房#{customer.AutoKitchenSlotIndex + 1}制作 {customer.PreparedDishName}" +
                    $"（座#{customer.SeatIndex}，剩余 {remainingSeconds:0.##}秒）");
            }
            if (restoredAny) NotifyKitchenChanged();
        }

        private bool HasCookJob(Customer customer)
        {
            foreach (var job in _pendingCookJobs)
                if (ReferenceEquals(job.customer, customer)) return true;
            foreach (var job in _cookJobs)
                if (ReferenceEquals(job.customer, customer)) return true;
            return false;
        }

        private float AutoSlotSafeEndGameHour(int slotIndex)
        {
            return _autoSlotSafeEndGameHours.TryGetValue(slotIndex, out float value) ? value : -1f;
        }

        private void SetAutoSlotSafeEndGameHour(int slotIndex, float safeEndGameHour)
        {
            if (slotIndex < 0 || safeEndGameHour < 0f) return;
            if (!_autoSlotSafeEndGameHours.TryGetValue(slotIndex, out float current) || safeEndGameHour > current)
                _autoSlotSafeEndGameHours[slotIndex] = safeEndGameHour;
        }

        private void SyncAutoKitchenSession(GameManager gm)
        {
            string sessionId = gm != null && gm.IsBusinessBatchActive
                ? gm.CurrentBusinessSession?.session_id
                : null;
            if (string.Equals(_autoKitchenSessionId, sessionId, System.StringComparison.Ordinal)) return;
            _autoKitchenSessionId = sessionId;
            _autoSlotSafeEndGameHours.Clear();
        }

        private static bool CanDoRole(PlayerPokemonDto pokemon, string taskRole)
        {
            string staffRole = pokemon.staff_role;
            if (staffRole != "chef" && staffRole != "waiter")
                staffRole = pokemon.recommended_staff_role;
            return staffRole == taskRole;
        }

        public WorkerTaskSnapshot GetWorkerTask(int pokemonId)
        {
            foreach (var job in _pendingCookJobs)
                if (job.workerId == pokemonId)
                    return Snapshot(job.workerId, "chef", "扣料中", job.customer, job.dish?.displayName, 0f);
            foreach (var job in _cookJobs)
                if (job.workerId == pokemonId)
                    return Snapshot(job.workerId, "chef", "制作中", job.customer, job.dishName, job.timer);
            foreach (var job in _serviceJobs)
            {
                if (job.workerId != pokemonId) continue;
                string action = job.type == ServiceJobType.Deliver
                    ? (job.settling ? "结算中" : "送餐中")
                    : "清理中";
                string role = "waiter";
                string dish = job.type == ServiceJobType.Deliver ? job.customer?.PreparedDishName : "";
                return Snapshot(job.workerId, role, action, job.customer, dish, job.settling ? 0f : job.timer, job.settling);
            }
            return null;
        }

        public int CountWorkersByRole(GameManager gm, string role)
        {
            int count = 0;
            var workers = gm?.P5State?.pokemon;
            if (workers == null) return 0;
            foreach (var p in workers)
            {
                if (!p.is_active) continue;
                if (CanDoRole(p, role)) count++;
            }
            return count;
        }

        public int CountIdleWorkersByRole(GameManager gm, string role)
        {
            int count = 0;
            var workers = gm?.P5State?.pokemon;
            if (workers == null) return 0;
            foreach (var p in workers)
            {
                if (!p.is_active) continue;
                if (!CanDoRole(p, role)) continue;
                if (IsWorkerBusy(p.id)) continue;
                count++;
            }
            return count;
        }

        public string WorkerTaskText(int pokemonId, string fallbackRole)
        {
            var task = GetWorkerTask(pokemonId);
            if (task != null) return task.Summary();
            return $"{RoleName(fallbackRole)} 空闲";
        }

        private float AdjustedCookSeconds(GameManager gm, int workerId, bool isAuto, bool mewtwoBoost)
        {
            if (isAuto)
                return AutoKitchenTiming.DurationSeconds(gm.BondModifiers, instantCookApplied: false);

            float baseSeconds = cookSeconds;
            float multiplier = Mathf.Max(0f, gm.BondModifiers.cook_time_multiplier)
                               * Mathf.Max(0f, gm.BondModifiers.zapdos_cook_time_multiplier);
            if (!isAuto && mewtwoBoost)
                multiplier *= Mathf.Max(0f, gm.BondModifiers.mewtwo_task_time_multiplier);
            float efficiency = WorkerEfficiency(gm, workerId);
            return Mathf.Max(0.05f, baseSeconds * multiplier / efficiency);
        }

        private float AdjustedServeSeconds(GameManager gm, int workerId, bool mewtwoBoost)
        {
            float baseSeconds = serveSeconds;
            if (WorkerHasType(gm, workerId, "超能力") && gm.BondModifiers.psychic_serve_seconds > 0f)
                baseSeconds = Mathf.Min(baseSeconds, gm.BondModifiers.psychic_serve_seconds);
            float multiplier = Mathf.Max(0f, gm.BondModifiers.serve_time_multiplier);
            if (mewtwoBoost) multiplier *= Mathf.Max(0f, gm.BondModifiers.mewtwo_task_time_multiplier);
            return Mathf.Max(0.05f, baseSeconds * multiplier / WorkerEfficiency(gm, workerId));
        }

        private float AdjustedClearSeconds(GameManager gm, int workerId, bool mewtwoBoost)
        {
            float baseSeconds = clearSeconds;
            if (WorkerHasType(gm, workerId, "超能力") && gm.BondModifiers.psychic_clear_seconds > 0f)
                baseSeconds = Mathf.Min(baseSeconds, gm.BondModifiers.psychic_clear_seconds);
            float multiplier = Mathf.Max(0f, gm.BondModifiers.clear_time_multiplier);
            if (mewtwoBoost) multiplier *= Mathf.Max(0f, gm.BondModifiers.mewtwo_task_time_multiplier);
            return Mathf.Max(0.05f, baseSeconds * multiplier / WorkerEfficiency(gm, workerId));
        }

        private static bool ElectricInstantCookApplies(GameManager gm, Customer customer, Dish dish)
        {
            float chance = Mathf.Clamp01(gm?.BondModifiers?.instant_cook_chance ?? 0f);
            if (chance <= 0f) return false;
            if (gm != null && gm.IsBusinessBatchActive && gm.CurrentBusinessSession != null && customer != null && dish != null)
            {
                return DeterministicBondChanceHit(
                    gm.CurrentBusinessSession.session_id,
                    customer.BusinessCustomerId,
                    dish.id,
                    "electric_instant_cook",
                    chance);
            }
            return Random.value < chance;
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

        private static float WorkerEfficiency(GameManager gm, int workerId)
        {
            var workers = gm?.P5State?.pokemon;
            if (workers == null) return 1f;
            foreach (var p in workers)
            {
                if (p.id != workerId) continue;
                string role = p.staff_role == "chef" || p.staff_role == "waiter"
                    ? p.staff_role
                    : p.recommended_staff_role;
                float staminaEfficiency = ProjectedStaminaRatio(gm, p) <= LowStaminaRatio
                    ? LowStaminaEfficiency
                    : 1f;
                return RoleEfficiency(p, role) * staminaEfficiency;
            }
            return 1f;
        }

        private static float RoleEfficiency(PlayerPokemonDto pokemon, string role)
        {
            if (pokemon == null) return 1f;
            float value = role == "chef" ? pokemon.chef_efficiency : pokemon.waiter_efficiency;
            return value > 0f ? Mathf.Clamp(value, 0.8f, 1.2f) : 1f;
        }

        private static float ProjectedStaminaRatio(GameManager gm, PlayerPokemonDto pokemon)
        {
            if (pokemon == null || pokemon.max_stamina <= 0f) return 1f;
            float stamina = gm != null ? gm.DisplayStaminaForPokemon(pokemon) : pokemon.stamina;
            return Mathf.Clamp01(stamina / pokemon.max_stamina);
        }

        private int WorkerTaskCount(int pokemonId)
        {
            return _workerTaskCounts.TryGetValue(pokemonId, out int count) ? count : 0;
        }

        private void IncrementWorkerTaskCount(int pokemonId)
        {
            if (pokemonId <= 0) return;
            _workerTaskCounts[pokemonId] = WorkerTaskCount(pokemonId) + 1;
        }

        private static bool WorkerHasType(GameManager gm, int workerId, string typeName)
        {
            var workers = gm?.P5State?.pokemon;
            if (workers == null || string.IsNullOrEmpty(typeName)) return false;
            foreach (var p in workers)
            {
                if (p == null || p.id != workerId || p.species == null) continue;
                if ((p.species_id == "0132" || p.species.id == "0132") && gm?.P5State?.bond_choices?.ditto_type == typeName)
                    return true;
                if (p.species.types != null)
                {
                    foreach (var type in p.species.types)
                        if (type == typeName) return true;
                }
                return p.species.type1 == typeName || p.species.type2 == typeName;
            }
            return false;
        }

        private static bool IsLowStamina(PlayerPokemonDto pokemon)
        {
            return pokemon != null && (pokemon.stamina <= 0 || StaminaRatio(pokemon) <= LowStaminaRatio);
        }

        private static float StaminaRatio(PlayerPokemonDto pokemon)
        {
            if (pokemon == null || pokemon.max_stamina <= 0) return 1f;
            return Mathf.Clamp01((float)pokemon.stamina / pokemon.max_stamina);
        }

        private void LogBottleneck(string message)
        {
            if (Time.time < _nextBottleneckLog) return;
            _nextBottleneckLog = Time.time + 5f;
            _lastBottleneckMessage = message.StartsWith("[Kitchen] ") ? message.Substring(10) : message;
            _lastBottleneckExpiresAt = Time.time + 6f;
            Debug.Log(message);
            NotifyKitchenChanged();
        }

        private static WorkerTaskSnapshot Snapshot(int workerId, string role, string action, Customer customer, string dishName, float timer, bool settling = false)
        {
            return new WorkerTaskSnapshot
            {
                workerId = workerId,
                role = role,
                action = action,
                customerName = customer?.DisplayName,
                seatIndex = customer != null ? customer.SeatIndex : -1,
                dishName = dishName,
                remainingSeconds = Mathf.Max(0f, timer),
                isSettling = settling,
            };
        }

        private static string RoleName(string role)
        {
            switch (role)
            {
                case "chef": return "厨师";
                case "waiter": return "服务生";
                default: return "员工";
            }
        }

        private void RemovePendingCookJob(int workerId)
        {
            for (int i = _pendingCookJobs.Count - 1; i >= 0; i--)
                if (_pendingCookJobs[i].workerId == workerId)
                    _pendingCookJobs.RemoveAt(i);
        }

        private void NotifyKitchenChanged()
        {
            OnKitchenChanged?.Invoke();
        }
    }
}
