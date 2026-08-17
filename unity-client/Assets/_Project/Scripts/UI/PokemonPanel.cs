using PokemonPicnic.Core;
using PokemonPicnic.Gameplay;
using PokemonPicnic.Online;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PokemonPicnic.UI
{
    /// <summary>P5 Pokemon panel: owned Pokemon, recruit candidates, and manual evolution.</summary>
    public class PokemonPanel : MonoBehaviour
    {
        [SerializeField] private Transform content;
        [SerializeField] private CustomerManager customerManager;
        [SerializeField] private KitchenManager kitchenManager;

        private const float BusinessRuntimeRefreshSeconds = 1f;
        private const float LowStaminaRestRatio = 0.05f;
        private static readonly Color PrimaryTextColor = UiDefaults.PrimaryTextColor;
        private static readonly Color SecondaryTextColor = UiDefaults.SecondaryTextColor;
        private Font _font;
        private DefaultControls.Resources _res;
        private bool _refreshingRemote;
        private bool _recruitingCustomers;
        private bool _refreshPending;
        private int _tab; // 0=登场伙伴, 1=未登场伙伴, 2=可招募伙伴, 3=餐厅信息, 4=图鉴
        private string _filterName = "";
        private string _filterTypeA = "";
        private string _filterTypeB = "";
        private string _selectedSpeciesId = "";
        private string _selectedPokedexSpeciesId = "";
        private PokemonSpeciesDto[] _speciesCatalog;
        private bool _loadingSpeciesCatalog;
        private string _speciesCatalogError = "";
        private float _nextRuntimeRefresh;
        private float _pendingRefreshAt;
        private Transform _renderParent;
        private Transform _cardGrid;
        private Transform _cardRow;
        private int _cardsInRow;
        private Transform _headerHost;
        private Transform _headerRenderRoot;
        private Transform _bodyRenderRoot;
        private ScrollRect _scrollRect;
        private LayoutElement _headerHostLayout;
        private readonly GameObject[] _headerPages = new GameObject[5];
        private readonly GameObject[] _bodyPages = new GameObject[5];
        private readonly bool[] _tabDirty = { true, true, true, true, true };
        private readonly float[] _tabScrollPositions = { 1f, 1f, 1f, 1f, 1f };

        private static readonly string[] PokemonTypes =
        {
            "\u4e00\u822c", "\u706b", "\u6c34", "\u7535", "\u8349", "\u51b0", "\u683c\u6597", "\u6bd2", "\u5730\u9762",
            "\u98de\u884c", "\u8d85\u80fd\u529b", "\u866b", "\u5ca9\u77f3", "\u5e7d\u7075", "\u9f99", "\u6076", "\u94a2", "\u5996\u7cbe"
        };
        private static readonly string[] BondChoiceTypes =
        {
            "\u4e00\u822c", "\u706b", "\u6c34", "\u7535", "\u8349", "\u51b0", "\u683c\u6597", "\u6bd2", "\u5730\u9762",
            "\u98de\u884c", "\u8d85\u80fd\u529b", "\u866b", "\u5ca9\u77f3", "\u5e7d\u7075", "\u9f99", "\u94a2", "\u5996\u7cbe"
        };

        public void Configure(Transform contentRoot, CustomerManager manager)
        {
            content = contentRoot;
            customerManager = manager;
            kitchenManager = FindObjectOfType<KitchenManager>();
            EnsureContentListLayout();
            EnsureFixedHeaderLayout();
            ResizePanel();
        }

        private void Awake()
        {
            _font = UiDefaults.GetDefaultFont();
            _res = UiDefaults.CreateDefaultControlsResources();
            UiDefaults.StyleBackdrop(gameObject);
            var inner = transform.Find("PokemonInner");
            if (inner != null) UiDefaults.StylePanel(inner.gameObject);
            UiDefaults.ApplyThemeToHierarchy(transform);
            EnsureContentListLayout();
            EnsureFixedHeaderLayout();
            ResizePanel();
            var backdrop = GetComponent<Button>();
            if (backdrop != null) backdrop.onClick.AddListener(() => gameObject.SetActive(false));
        }

        private void OnEnable()
        {
            EnsureContentListLayout();
            EnsureFixedHeaderLayout();
            ResizePanel();
            if (GameManager.Instance != null)
            {
                GameManager.Instance.OnStateChanged += Refresh;
                GameManager.Instance.OnLocalStateReset += ResetRuntimeState;
            }
            if (kitchenManager == null) kitchenManager = FindObjectOfType<KitchenManager>();
            if (customerManager != null) customerManager.OnCustomersChanged += RefreshFromCustomers;
            if (kitchenManager != null) kitchenManager.OnKitchenChanged += RefreshFromKitchen;
            ForceRefresh();
            var gm = GameManager.Instance;
            if (gm == null || gm.CanEditRoster)
                _ = RefreshRemoteThenLocal();
        }

        private void OnDisable()
        {
            if (GameManager.Instance != null)
            {
                GameManager.Instance.OnStateChanged -= Refresh;
                GameManager.Instance.OnLocalStateReset -= ResetRuntimeState;
            }
            if (customerManager != null) customerManager.OnCustomersChanged -= RefreshFromCustomers;
            if (kitchenManager != null) kitchenManager.OnKitchenChanged -= RefreshFromKitchen;
            _refreshPending = false;
            _pendingRefreshAt = 0f;
        }

        private void Update()
        {
            if (_refreshPending && Time.unscaledTime >= _pendingRefreshAt && !ShouldDeferRefresh()) ForceRefresh();
            if (_tab == 3 && Time.unscaledTime >= _nextRuntimeRefresh && !ShouldDeferRefresh())
            {
                _nextRuntimeRefresh = Time.unscaledTime + 1f;
                ForceRefresh();
            }
        }

        private void Refresh()
        {
            if (ShouldThrottleBusinessRefresh())
            {
                if (IsBusinessRuntimeTab())
                    ScheduleRefresh(BusinessRuntimeRefreshSeconds);
                return;
            }
            if (ShouldDeferRefresh())
            {
                _refreshPending = true;
                return;
            }
            ForceRefresh();
        }

        private void RefreshFromCustomers()
        {
            if (_tab != 0 && _tab != 2 && _tab != 3) return;
            ScheduleRuntimeRefresh();
        }

        private void RefreshFromKitchen()
        {
            if (_tab != 0 && _tab != 3) return;
            ScheduleRuntimeRefresh();
        }

        private void ScheduleRuntimeRefresh()
        {
            var gm = GameManager.Instance;
            bool businessActive = gm != null && !gm.CanEditRoster;
            ScheduleRefresh(businessActive ? BusinessRuntimeRefreshSeconds : 0f);
        }

        private void ScheduleRefresh(float delaySeconds)
        {
            if (delaySeconds <= 0f && !ShouldDeferRefresh())
            {
                ForceRefresh();
                return;
            }
            _refreshPending = true;
            float due = Time.unscaledTime + Mathf.Max(0.05f, delaySeconds);
            if (_pendingRefreshAt <= 0f || due < _pendingRefreshAt)
                _pendingRefreshAt = due;
        }

        private void ForceRefresh()
        {
            var eventSystem = EventSystem.current;
            if (eventSystem != null && eventSystem.alreadySelecting)
            {
                _refreshPending = true;
                float due = Time.unscaledTime + 0.05f;
                if (_pendingRefreshAt <= 0f || due < _pendingRefreshAt)
                    _pendingRefreshAt = due;
                return;
            }
            _refreshPending = false;
            _pendingRefreshAt = 0f;
            if (content == null) return;
            _renderParent = null;
            _cardGrid = null;
            _cardRow = null;
            _cardsInRow = 0;
            var gm = GameManager.Instance;
            if (gm == null) return;
            StoreCurrentScrollPosition();
            MarkAllTabPagesDirty();
            ShowTabPage(gm, _tab, true);
        }

        private void SwitchTab(int tab)
        {
            if (tab < 0 || tab >= _tabDirty.Length || tab == _tab) return;
            StoreCurrentScrollPosition();
            _tab = tab;
            _refreshPending = false;
            _pendingRefreshAt = 0f;
            var gm = GameManager.Instance;
            if (gm == null) return;
            ShowTabPage(gm, tab, _tabDirty[tab] || _headerPages[tab] == null || _bodyPages[tab] == null);
        }

        private void ShowTabPage(GameManager gm, int tab, bool rebuild)
        {
            EnsureFixedHeaderLayout();
            if (content == null || _headerHost == null || gm == null) return;
            SetFixedHeaderHeight(tab);
            if (rebuild) DestroyTabPage(tab);
            bool builtPage = false;
            if (_headerPages[tab] == null || _bodyPages[tab] == null)
            {
                _headerPages[tab] = CreatePageRoot(_headerHost, $"PokemonHeaderTab{tab}").gameObject;
                _bodyPages[tab] = CreatePageRoot(content, $"PokemonBodyTab{tab}").gameObject;
                _headerPages[tab].SetActive(false);
                _bodyPages[tab].SetActive(false);
                _headerRenderRoot = _headerPages[tab].transform;
                _bodyRenderRoot = _bodyPages[tab].transform;
                _renderParent = null;
                _cardGrid = null;
                _cardRow = null;
                _cardsInRow = 0;
                MakeTabRow();
                RenderTabBody(gm, tab);
                _tabDirty[tab] = false;
                builtPage = true;
            }
            SetActiveTabPages(tab);
            _headerRenderRoot = _headerPages[tab].transform;
            _bodyRenderRoot = _bodyPages[tab].transform;
            if (builtPage) Canvas.ForceUpdateCanvases();
            if (_scrollRect != null)
                _scrollRect.verticalNormalizedPosition = Mathf.Clamp01(_tabScrollPositions[tab]);
        }

        private void RenderTabBody(GameManager gm, int tab)
        {
            switch (tab)
            {
                case 1:
                    RenderOwnedPokemon(gm, activeOnly: false);
                    break;
                case 2:
                    RenderRecruitable(gm);
                    break;
                case 3:
                    RenderRestaurantInfo(gm);
                    break;
                case 4:
                    RenderPokedex(gm);
                    break;
                default:
                    RenderOwnedPokemon(gm, activeOnly: true);
                    break;
            }
        }

        private void SetActiveTabPages(int activeTab)
        {
            for (int i = 0; i < _headerPages.Length; i++)
            {
                if (_headerPages[i] != null) _headerPages[i].SetActive(i == activeTab);
                if (_bodyPages[i] != null) _bodyPages[i].SetActive(i == activeTab);
            }
        }

        private void DestroyTabPage(int tab)
        {
            if (tab < 0 || tab >= _tabDirty.Length) return;
            ClearSelectionInside(_headerPages[tab]);
            ClearSelectionInside(_bodyPages[tab]);
            if (_headerPages[tab] != null)
            {
                _headerPages[tab].SetActive(false);
                Destroy(_headerPages[tab]);
                _headerPages[tab] = null;
            }
            if (_bodyPages[tab] != null)
            {
                _bodyPages[tab].SetActive(false);
                Destroy(_bodyPages[tab]);
                _bodyPages[tab] = null;
            }
        }

        private static void ClearSelectionInside(GameObject root)
        {
            if (root == null) return;
            var eventSystem = EventSystem.current;
            var selected = eventSystem != null ? eventSystem.currentSelectedGameObject : null;
            if (selected != null && selected.transform.IsChildOf(root.transform))
                eventSystem.SetSelectedGameObject(null);
        }

        private void MarkAllTabPagesDirty()
        {
            for (int i = 0; i < _tabDirty.Length; i++) _tabDirty[i] = true;
        }

        private void StoreCurrentScrollPosition()
        {
            if (_scrollRect != null && _tab >= 0 && _tab < _tabScrollPositions.Length)
                _tabScrollPositions[_tab] = _scrollRect.verticalNormalizedPosition;
        }

        private void RenderRestaurantInfo(GameManager gm)
        {
            MakeText($"\u56fe\u9274 {gm.P5State?.pokedex?.registered_count ?? 0}/{gm.P5State?.pokedex?.total_species ?? 151}  \u95ea\u5149 1/{gm.P5State?.pokedex?.shiny_denominator ?? 4096}", 15);
            var progress = gm.P5State?.restaurant_progress;
            if (progress != null)
            {
                string next = progress.next_level_species_required.HasValue
                    ? $"\u4e0b\u4e00\u7ea7 {progress.next_level_species_required.Value} \u79cd"
                    : "\u5df2\u6ee1\u7ea7";
                MakeText($"\u9910\u5385 {progress.level_name}  \u79cd\u7c7b {progress.registered_species_count}/{progress.total_species}  {next}", 15);
                MakeText($"\u89e3\u9501 T{progress.max_dish_tier}  \u987e\u5ba2\u6c60 {progress.unlocked_species_count} \u79cd", 13);
                int seatBonus = Mathf.Max(0, gm.BondModifiers?.seat_capacity_bonus ?? 0);
                int effectiveSeats = progress.seat_capacity + seatBonus;
                string seatText = seatBonus > 0
                    ? $"容量 {progress.seat_capacity}+{seatBonus}={effectiveSeats} 位"
                    : $"容量 {effectiveSeats} 位";
                MakeText($"{seatText}  登场上限 {progress.active_roster_limit}  顾客间隔 ×{progress.customer_interval_multiplier:0.##}", 13);
                var modifiers = gm.BondModifiers;
                if (modifiers != null)
                {
                    string autoKitchen = modifiers.auto_kitchen_slots > 0 && kitchenManager != null
                        ? $"自动厨房 {kitchenManager.AutoKitchenBusySlots}/{modifiers.auto_kitchen_slots} 忙碌"
                        : $"自动厨房 {modifiers.auto_kitchen_slots} 槽";
                    MakeText($"营业结束 {FormatBusinessHour(modifiers.business_end_game_hour)}  {autoKitchen}", 13);
                    RenderSpecialBondEffects(modifiers);
                }
                RenderLateGameProgress(progress);
                if (progress.secret_spice_event_unlocked)
                    MakeText($"秘传调味料 今日限购 {progress.secret_spice_daily_limit}/种  已购 {SecretSpicePurchaseText(progress.secret_spice_purchases_today)}", 12);
            }
            else
            {
                MakeText("\u9910\u5385\u8fdb\u5ea6\u6682\u65e0", 13);
            }
            var bonds = gm.P5State?.active_bonds;
            if (bonds != null && bonds.Length > 0)
            {
                MakeText("\u5f53\u524d\u7f81\u7eca", 15);
                foreach (var bond in bonds)
                    RenderBondLine(bond);
            }
            RenderBondChoices(gm);
            if (customerManager != null)
            {
                int waiting = CountCustomerState(CustomerServiceState.Waiting);
                int cooking = CountCustomerState(CustomerServiceState.Cooking);
                int ready = CountCustomerState(CustomerServiceState.ReadyToServe);
                int eating = CountCustomerState(CustomerServiceState.Eating);
                int paid = CountCustomerState(CustomerServiceState.PaidWaitingClear);
                MakeText($"营业现场 等待 {waiting} / 制作 {cooking} / 待送餐 {ready} / 就餐 {eating} / 待清理 {paid}", 13);
                if (kitchenManager != null && !string.IsNullOrEmpty(kitchenManager.CurrentBottleneckText))
                    MakeText($"当前瓶颈：{kitchenManager.CurrentBottleneckText}", 13);
            }
        }

        private void RenderBondLine(ActiveBondDto bond)
        {
            if (bond == null) return;
            int maxLevel = bond.max_level > 0 ? bond.max_level : 3;
            string thresholds = FormatIntArray(bond.thresholds, "-");
            string basis = CountBasisText(bond.count_basis);
            string sources = bond.virtual_sources != null && bond.virtual_sources.Length > 0
                ? $"  来源 {string.Join("/", bond.virtual_sources)}"
                : "";
            MakeText($"{bond.name} Lv{bond.level}/{maxLevel}  {bond.type}×{bond.count}  阈值 {thresholds}  {basis}{sources}", 12);
            string effect = PlayerFacingBondEffect(bond.effect_summary);
            if (!string.IsNullOrEmpty(effect))
                MakeText($"  {effect}", 12);
        }

        private void RenderBondChoices(GameManager gm)
        {
            var state = gm?.P5State;
            var choices = state?.bond_choices;
            string dittoType = choices?.ditto_type;
            string mewType = choices?.mew_bonus_type;
            bool dittoUnlocked = IsSpeciesUnlocked(state, "0132");
            bool mewUnlocked = IsSpeciesUnlocked(state, "0151");
            bool hasDitto = HasActiveSpecies(state?.pokemon, "0132");
            bool hasMew = HasActiveSpecies(state?.pokemon, "0151");
            if (!dittoUnlocked && !mewUnlocked) return;

            MakeText("特殊羁绊选择", 15);
            if (dittoUnlocked)
            {
                if (hasDitto && gm.CanEditRoster)
                    MakeBondChoiceDropdown("百变怪", dittoType, value => { _ = ApplyBondChoices(value, mewType); });
                else
                    MakeText($"百变怪：{ChoiceText(dittoType)}{(hasDitto ? "（营业中不可调整）" : "（未登场，未生效）")}", 12);
            }

            if (mewUnlocked)
            {
                if (hasMew && gm.CanEditRoster)
                    MakeBondChoiceDropdown("梦幻", mewType, value => { _ = ApplyBondChoices(dittoType, value); });
                else
                    MakeText($"梦幻：{ChoiceText(mewType)}{(hasMew ? "（营业中不可调整）" : "（未登场，未生效）")}", 12);
            }
        }

        private void RenderSpecialBondEffects(BondModifiersDto modifiers)
        {
            if (modifiers == null) return;
            var effects = new List<string>();
            if (modifiers.articuno_best_rating) effects.Add("急冻鸟：顾客评价固定好评");
            if (modifiers.zapdos_cook_time_multiplier < 0.999f) effects.Add($"闪电鸟：制作时长 ×{modifiers.zapdos_cook_time_multiplier:0.##}");
            if (modifiers.moltres_berry_multiplier > 1.001f) effects.Add($"火焰鸟：顾客订单利润 ×{modifiers.moltres_berry_multiplier:0.##}");
            if (modifiers.mewtwo_stamina_threshold > 0f)
                effects.Add($"超梦：全员体力低于 {modifiers.mewtwo_stamina_threshold * 100f:0}% 时员工任务 ×{modifiers.mewtwo_task_time_multiplier:0.##}");
            if (effects.Count <= 0) return;
            MakeText("传说专属羁绊", 15);
            foreach (var effect in effects) MakeText(effect, 12);
        }

        private static string FormatBusinessHour(float hour)
        {
            int totalMinutes = Mathf.Clamp(Mathf.RoundToInt(hour * 60f), 0, 24 * 60);
            return $"{totalMinutes / 60:00}:{totalMinutes % 60:00}";
        }

        private void RenderLateGameProgress(RestaurantProgressDto progress)
        {
            if (progress == null) return;
            var opened = new List<string>();
            if (progress.legendary_event_unlocked) opened.Add("传说顾客");
            if (progress.secret_spice_event_unlocked) opened.Add("秘传调味料");
            if (progress.legendary_dish_unlocked) opened.Add("秘传料理");
            if (opened.Count > 0)
                MakeText($"已开放 {string.Join(" / ", opened)}", 13);

            int unlockedTypes = ArrayCount(progress.legendary_unlocked_types);
            int unlockedSpecies = ArrayCount(progress.legendary_unlocked_species_ids);
            if (unlockedTypes > 0 || unlockedSpecies > 0)
                MakeText($"完成属性 {FormatArray(progress.legendary_unlocked_types, "暂无")}  已解锁传说 {unlockedSpecies} 种", 12);
        }

        private static string PlayerFacingBondEffect(string summary)
        {
            if (string.IsNullOrEmpty(summary)) return "";
            string text = summary.Trim();
            const string currentPrefix = "当前实装：";
            int start = text.IndexOf(currentPrefix, System.StringComparison.Ordinal);
            if (start >= 0)
            {
                start += currentPrefix.Length;
                int end = text.IndexOf("；", start, System.StringComparison.Ordinal);
                string current = (end >= 0 ? text.Substring(start, end - start) : text.Substring(start)).Trim();
                return string.IsNullOrEmpty(current) ? "" : $"效果 {current}";
            }
            if (text.StartsWith("已触发，效果后续接入", System.StringComparison.Ordinal))
                return "";
            if (text.IndexOf("V2目标", System.StringComparison.Ordinal) >= 0)
                return "";
            return text;
        }

        private void RenderRecruitable(GameManager gm)
        {
            MakeFilters();
            bool hasRecruit = false;
            var visible = new List<Customer>();
            if (customerManager != null)
            {
                foreach (var c in customerManager.RecruitableCustomers)
                {
                    hasRecruit = true;
                    if (!MatchesNameFilter(c.DisplayName, c.SpeciesName, c.SpeciesId)) continue;
                    if (!MatchesTypeFilter(c.SpeciesTypes)) continue;
                    visible.Add(c);
                }
                MakeRecruitableHeader(gm, visible);
                if (visible.Count > 0)
                {
                    BeginCardGrid();
                }
                foreach (var c in visible)
                {
                    BeginCard();
                    string types = TypesText(c.SpeciesTypes);
                    var recruitButton = MakeButton($"{c.DisplayName}  \u62db\u52df", async () =>
                    {
                        if (_recruitingCustomers) return;
                        _recruitingCustomers = true;
                        ForceRefresh();
                        try
                        {
                            bool ok = await gm.RecruitCustomer(c.VisitId);
                            if (ok) customerManager.RemoveRecruitable(c.VisitId);
                        }
                        finally
                        {
                            _recruitingCustomers = false;
                            ForceRefresh();
                        }
                    });
                    recruitButton.interactable = !_recruitingCustomers;
                    MakeText($"\u5c5e\u6027 {types}  \u60f3\u5403 {c.WantsText()}", 12);
                    EndCard();
                }
                EndCardGrid();
            }
            else
            {
                MakeRecruitableHeader(gm, visible);
            }
            if (!hasRecruit) MakeText("\u6682\u65e0", 13);
            else if (visible.Count <= 0) MakeText("\u5f53\u524d\u7b5b\u9009\u4e0b\u6682\u65e0", 13);
        }

        private void RenderOwnedPokemon(GameManager gm, bool activeOnly)
        {
            MakeFilters();
            bool canEditRoster = gm.CanEditRoster;
            var owned = gm.P5State != null ? gm.P5State.pokemon : null;
            int bulkReplacementCount = activeOnly && canEditRoster ? PlanBulkReplacements(owned).Count : 0;
            int lowStaminaRestCount = activeOnly && canEditRoster ? CountLowStaminaActivePokemon(owned) : 0;
            MakeOwnedHeader(activeOnly, bulkReplacementCount, lowStaminaRestCount);
            if (!canEditRoster) MakeText("\u8425\u4e1a\u671f\u95f4\u4e0d\u53ef\u8c03\u6574\u767b\u573a\u4f19\u4f34", 13);
            if (owned == null || owned.Length == 0)
            {
                MakeText("\u6682\u65e0", 13);
                return;
            }
            bool hasAny = false;
            foreach (var p in owned)
            {
                if (!MatchesNameFilter(p.species?.name_cn, p.species?.name_en, p.species_id)) continue;
                if (!MatchesTypeFilter(PokemonTypesOf(p.species))) continue;
                if (p.is_active == activeOnly)
                    hasAny = true;
            }
            if (!hasAny)
            {
                MakeText("\u6682\u65e0", 13);
                return;
            }
            if (activeOnly)
            {
                var activePokemon = new List<PlayerPokemonDto>();
                foreach (var p in owned)
                {
                    if (!p.is_active) continue;
                    if (!MatchesNameFilter(p.species?.name_cn, p.species?.name_en, p.species_id)) continue;
                    if (!MatchesTypeFilter(PokemonTypesOf(p.species))) continue;
                    activePokemon.Add(p);
                }
                activePokemon.Sort((a, b) =>
                {
                    int role = string.CompareOrdinal(EffectiveRole(a), EffectiveRole(b));
                    return role != 0 ? role : a.id.CompareTo(b.id);
                });
                BeginCardGrid();
                foreach (var p in activePokemon)
                {
                    BeginCard();
                    RenderPokemonIndividual(gm, owned, p, canEditRoster, showTask: true, indent: "");
                    EndCard();
                }
                EndCardGrid();
                return;
            }
            var speciesIds = new List<string>();
            foreach (var p in owned)
            {
                if (p.is_active != activeOnly) continue;
                if (!MatchesNameFilter(p.species?.name_cn, p.species?.name_en, p.species_id)) continue;
                if (!MatchesTypeFilter(PokemonTypesOf(p.species))) continue;
                if (!speciesIds.Contains(p.species_id)) speciesIds.Add(p.species_id);
            }
            BeginCardGrid();
            foreach (var speciesId in speciesIds)
            {
                var group = PokemonOfSpecies(owned, speciesId, activeOnly: false);
                if (group.Count == 0) continue;
                BeginCard();
                var allSpeciesPokemon = PokemonOfSpecies(owned, speciesId);
                var sample = group[0];
                int activeCount = 0;
                float highestStamina = gm.DisplayStaminaForPokemon(sample);
                float maxStamina = Mathf.Max(1f, sample.max_stamina);
                bool hasShiny = false;
                foreach (var item in allSpeciesPokemon)
                {
                    if (item.is_active) activeCount++;
                    if (item.is_shiny) hasShiny = true;
                }
                foreach (var item in group)
                {
                    float displayStamina = gm.DisplayStaminaForPokemon(item);
                    if (displayStamina > highestStamina)
                    {
                        highestStamina = displayStamina;
                        maxStamina = Mathf.Max(1f, item.max_stamina);
                    }
                }
                string selected = _selectedSpeciesId == speciesId ? "\u25be" : "\u25b8";
                string types = TypesText(PokemonTypesOf(sample.species));
                string shiny = hasShiny ? "  含闪光" : "";
                MakeText($"{selected} {sample.species?.name_cn ?? speciesId}  {types}  拥有 {allSpeciesPokemon.Count}  后台 {group.Count}  登场 {activeCount}  后台最高体力 {FormatStamina(highestStamina)}/{FormatStamina(maxStamina)}{shiny}", 14);
                MakeText($"推荐 {RoleName(sample.recommended_staff_role)}  厨师 {sample.chef_score:0.#}({sample.chef_efficiency:0.##}x) / 服务生 {sample.waiter_score:0.#}({sample.waiter_efficiency:0.##}x)", 12);
                string capturedSpeciesId = speciesId;
                MakeButton(_selectedSpeciesId == speciesId ? "\u6536\u8d77\u4e2a\u4f53" : "\u67e5\u770b\u4e2a\u4f53", () =>
                {
                    _selectedSpeciesId = _selectedSpeciesId == capturedSpeciesId ? "" : capturedSpeciesId;
                    ForceRefresh();
                });
                if (_selectedSpeciesId == speciesId)
                    RenderSpeciesIndividuals(gm, owned, group, canEditRoster);
                EndCard();
            }
            EndCardGrid();
        }

        private void RenderPokedex(GameManager gm)
        {
            MakeFilters();
            MakeHeaderText("\u56fe\u9274", 18);
            EnsureSpeciesCatalogLoaded();
            if (_loadingSpeciesCatalog)
            {
                MakeText("\u6b63\u5728\u52a0\u8f7d\u56fe\u9274\u76ee\u5f55...", 13);
                return;
            }
            if (!string.IsNullOrEmpty(_speciesCatalogError))
            {
                MakeText(_speciesCatalogError, 13);
                MakeButton("\u91cd\u65b0\u52a0\u8f7d\u56fe\u9274\u76ee\u5f55", () =>
                {
                    _speciesCatalogError = "";
                    _ = LoadSpeciesCatalogThenRefresh();
                    ForceRefresh();
                });
                return;
            }
            if (_speciesCatalog == null || _speciesCatalog.Length == 0)
            {
                MakeText("\u56fe\u9274\u76ee\u5f55\u6682\u65e0", 13);
                return;
            }

            var owned = gm.P5State != null ? gm.P5State.pokemon : null;
            var ownedCounts = BuildOwnedSpeciesCounts(owned);
            var shinyCounts = BuildOwnedSpeciesShinyCounts(owned);
            var affectionSpecies = BuildAffectionSpeciesSet(gm.P5State);
            var recruitedSpecies = BuildRegisteredSpeciesSet(gm.P5State);
            int recruitedSpeciesCount = 0;
            int unlockedOnlyCount = 0;
            int lockedCount = 0;
            var visible = new List<PokemonSpeciesDto>();
            foreach (var species in _speciesCatalog)
            {
                if (species == null || string.IsNullOrEmpty(species.id)) continue;
                bool recruited = recruitedSpecies.Contains(species.id) || ownedCounts.ContainsKey(species.id);
                bool unlocked = recruited || affectionSpecies.Contains(species.id);
                if (recruited) recruitedSpeciesCount++;
                else if (unlocked) unlockedOnlyCount++;
                else lockedCount++;
                if (!MatchesPokedexFilter(species, unlocked)) continue;
                visible.Add(species);
            }

            MakeText($"已招募 {recruitedSpeciesCount}  已解锁 {unlockedOnlyCount}  未解锁 {lockedCount}", 13);
            if (visible.Count == 0)
            {
                MakeText("\u5f53\u524d\u7b5b\u9009\u4e0b\u6682\u65e0", 13);
                return;
            }

            foreach (var species in visible)
            {
                bool recruited = recruitedSpecies.Contains(species.id) || ownedCounts.ContainsKey(species.id);
                bool unlocked = recruited || affectionSpecies.Contains(species.id);
                string dexId = DisplayDexId(species.id);
                string name = unlocked ? species.name_cn : "???";
                string types = unlocked ? TypesText(PokemonTypesOf(species)) : "?";
                string status = recruited ? "\u5df2\u62db\u52df" : (unlocked ? "\u5df2\u89e3\u9501" : "\u672a\u89e3\u9501");
                if (recruited)
                {
                    string selected = _selectedPokedexSpeciesId == species.id ? "\u25be" : "\u25b8";
                    string capturedId = species.id;
                    ownedCounts.TryGetValue(species.id, out var ownedCount);
                    MakeButton($"{selected} #{dexId} {name}  {types}  [{status}]  当前拥有 {ownedCount}", () =>
                    {
                        _selectedPokedexSpeciesId = _selectedPokedexSpeciesId == capturedId ? "" : capturedId;
                        ForceRefresh();
                    });
                    if (_selectedPokedexSpeciesId == species.id)
                    {
                        shinyCounts.TryGetValue(species.id, out var shinyCount);
                        RenderPokedexDetail(species, ownedCount, shinyCount);
                    }
                }
                else
                {
                    MakeText($"#{dexId} {name}  {types}  [{status}]", 13);
                }
            }
        }

        private void RenderPokedexDetail(PokemonSpeciesDto species, int ownedCount, int shinyCount)
        {
            string dexId = DisplayDexId(species.id);
            string types = TypesText(PokemonTypesOf(species));
            int maxStamina = species.max_stamina > 0 ? species.max_stamina : 70;
            int dailyRecovery = species.daily_stamina_recovery > 0 ? species.daily_stamina_recovery : Mathf.CeilToInt(maxStamina / 3f);
            float patience = species.patience_seconds > 0f ? species.patience_seconds : 24f;
            float green = species.rating_green_threshold > 0f ? species.rating_green_threshold : 0.5f;
            float yellow = species.rating_yellow_threshold > 0f ? species.rating_yellow_threshold : 0.2f;
            string shiny = shinyCount > 0 ? $"  闪光 {shinyCount}" : "";
            MakeText($"  #{dexId} {species.name_cn} / {species.name_en}", 15);
            MakeText($"  属性 {types}  阶段 {StageText(species.stage)}  当前拥有 {ownedCount}{shiny}", 12);
            MakeText($"  种族值 HP {species.hp} / 攻击 {species.attack} / 防御 {species.defense} / 特攻 {species.special_attack} / 特防 {species.special_defense} / 速度 {species.speed} / 合计 {species.base_stat_total}", 12);
            MakeText($"  体力上限 {maxStamina}  后台每日恢复 {dailyRecovery}", 12);
            MakeText($"  推荐职责 {RoleName(species.recommended_staff_role)}  厨师适性 {species.chef_score:0.#}({species.chef_efficiency:0.##}x)  服务生适性 {species.waiter_score:0.#}({species.waiter_efficiency:0.##}x)", 12);
            MakeText($"  作为顾客：耐心 {patience:0.#}秒  好评≥{green * 100f:0.#}%  中评≥{yellow * 100f:0.#}%", 12);
            MakeText($"  行动参考速度 {species.speed}；实际营业速度还会受职责、体力和羁绊影响", 12);
        }

        private void EnsureSpeciesCatalogLoaded()
        {
            if (_speciesCatalog != null || _loadingSpeciesCatalog) return;
            _ = LoadSpeciesCatalogThenRefresh();
        }

        private async System.Threading.Tasks.Task LoadSpeciesCatalogThenRefresh()
        {
            if (_loadingSpeciesCatalog) return;
            var api = ApiClient.Instance;
            if (api == null)
            {
                _speciesCatalogError = "\u65e0\u6cd5\u8fde\u63a5\u56fe\u9274\u670d\u52a1";
                return;
            }
            _loadingSpeciesCatalog = true;
            _speciesCatalogError = "";
            var species = await api.GetPokemonSpeciesAsync();
            _loadingSpeciesCatalog = false;
            if (species == null || species.Length == 0)
            {
                _speciesCatalogError = api.LastErrorOr("\u56fe\u9274\u76ee\u5f55\u52a0\u8f7d\u5931\u8d25");
            }
            else
            {
                System.Array.Sort(species, (a, b) => string.CompareOrdinal(a?.id, b?.id));
                _speciesCatalog = species;
            }
            if (isActiveAndEnabled && _tab == 4) ForceRefresh();
        }

        private bool MatchesPokedexFilter(PokemonSpeciesDto species, bool unlocked)
        {
            if (!MatchesTypeFilter(PokemonTypesOf(species))) return false;
            if (string.IsNullOrEmpty(_filterName)) return true;
            string dexId = DisplayDexId(species.id);
            if (unlocked) return MatchesNameFilter(species.name_cn, species.name_en, species.id, dexId, $"#{dexId}");
            return MatchesNameFilter(species.id, dexId, $"#{dexId}");
        }

        private static Dictionary<string, int> BuildOwnedSpeciesCounts(PlayerPokemonDto[] owned)
        {
            var result = new Dictionary<string, int>();
            if (owned == null) return result;
            foreach (var p in owned)
            {
                if (p == null || string.IsNullOrEmpty(p.species_id)) continue;
                result[p.species_id] = result.TryGetValue(p.species_id, out var count) ? count + 1 : 1;
            }
            return result;
        }

        private static Dictionary<string, int> BuildOwnedSpeciesShinyCounts(PlayerPokemonDto[] owned)
        {
            var result = new Dictionary<string, int>();
            if (owned == null) return result;
            foreach (var p in owned)
            {
                if (p == null || !p.is_shiny || string.IsNullOrEmpty(p.species_id)) continue;
                result[p.species_id] = result.TryGetValue(p.species_id, out var count) ? count + 1 : 1;
            }
            return result;
        }

        private static HashSet<string> BuildAffectionSpeciesSet(PlayerP5State state)
        {
            var result = new HashSet<string>();
            var rows = state?.species_affection;
            if (rows == null) return result;
            foreach (var row in rows)
            {
                if (row == null || string.IsNullOrEmpty(row.species_id)) continue;
                result.Add(row.species_id);
            }
            return result;
        }

        private static HashSet<string> BuildRegisteredSpeciesSet(PlayerP5State state)
        {
            var result = new HashSet<string>();
            var ids = state?.pokedex?.registered_species_ids;
            if (ids == null) return result;
            foreach (var id in ids)
            {
                if (string.IsNullOrEmpty(id)) continue;
                result.Add(id);
            }
            return result;
        }

        private static string DisplayDexId(string speciesId)
        {
            if (int.TryParse(speciesId, out var value)) return value.ToString("000");
            return string.IsNullOrEmpty(speciesId) ? "???" : speciesId;
        }

        private static string StageText(int stage)
        {
            switch (stage)
            {
                case 0: return "\u57fa\u7840";
                case 1: return "\u4e00\u9636";
                case 2: return "\u4e8c\u9636";
                case 4: return "\u4f20\u8bf4/\u5e7b\u4e4b";
                default: return stage.ToString();
            }
        }

        private static string FormatArray(string[] values, string fallback)
        {
            if (values == null || values.Length <= 0) return fallback;
            return string.Join("/", values);
        }

        private static int ArrayCount<T>(T[] values) => values != null ? values.Length : 0;

        private static string SecretSpicePurchaseText(Dictionary<string, int> purchases)
        {
            if (purchases == null || purchases.Count <= 0) return "0";
            int total = 0;
            foreach (var kv in purchases) total += Mathf.Max(0, kv.Value);
            return total.ToString();
        }

        private static string FormatIntArray(int[] values, string fallback)
        {
            if (values == null || values.Length <= 0) return fallback;
            var parts = new string[values.Length];
            for (int i = 0; i < values.Length; i++) parts[i] = values[i].ToString();
            return string.Join("/", parts);
        }

        private static string CountBasisText(string countBasis)
        {
            return countBasis == "evolution_chain" ? "按进化链计数" : "按登场数量计数";
        }

        private static string ChoiceText(string value)
        {
            return string.IsNullOrEmpty(value) ? "未选择" : value;
        }

        private static bool HasActiveSpecies(PlayerPokemonDto[] owned, string speciesId)
        {
            if (owned == null || string.IsNullOrEmpty(speciesId)) return false;
            foreach (var p in owned)
                if (p != null && p.is_active && p.species_id == speciesId) return true;
            return false;
        }

        private static bool IsSpeciesUnlocked(PlayerP5State state, string speciesId)
        {
            if (state == null || string.IsNullOrEmpty(speciesId)) return false;
            var owned = state.pokemon;
            if (owned != null)
            {
                foreach (var p in owned)
                    if (p != null && p.species_id == speciesId) return true;
            }
            var affection = state.species_affection;
            if (affection != null)
            {
                foreach (var row in affection)
                    if (row != null && row.species_id == speciesId) return true;
            }
            var registered = state.pokedex?.registered_species_ids;
            if (registered != null)
            {
                foreach (var id in registered)
                    if (id == speciesId) return true;
            }
            return false;
        }

        private void MakeOwnedHeader(bool activeOnly, int bulkReplacementCount, int lowStaminaRestCount)
        {
            if (!activeOnly || (bulkReplacementCount <= 0 && lowStaminaRestCount <= 0))
            {
                MakeHeaderText(activeOnly ? "\u767b\u573a\u4f19\u4f34" : "\u672a\u767b\u573a\u4f19\u4f34", 18);
                return;
            }

            var row = new GameObject("OwnedPokemonHeader", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            row.transform.SetParent(HeaderParent(), false);
            var layout = row.GetComponent<HorizontalLayoutGroup>();
            layout.spacing = 8f;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = true;
            var rowLayout = row.GetComponent<LayoutElement>();
            rowLayout.preferredHeight = 36f;

            var titleGo = new GameObject("Title", typeof(RectTransform), typeof(Text), typeof(LayoutElement));
            titleGo.transform.SetParent(row.transform, false);
            var title = titleGo.GetComponent<Text>();
            title.text = "\u767b\u573a\u4f19\u4f34";
            title.font = _font;
            title.fontSize = 18;
            title.color = PrimaryTextColor;
            title.alignment = TextAnchor.MiddleLeft;
            title.raycastTarget = false;
            title.horizontalOverflow = HorizontalWrapMode.Wrap;
            var titleLayout = titleGo.GetComponent<LayoutElement>();
            titleLayout.flexibleWidth = 1f;
            titleLayout.preferredHeight = 36f;

            if (lowStaminaRestCount > 0)
            {
                var restButton = MakeHeaderButton(row.transform, $"一键休息({lowStaminaRestCount})", 132f);
                restButton.onClick.AddListener(async () =>
                {
                    await RestLowStaminaActivePokemon();
                    ForceRefresh();
                });
            }

            if (bulkReplacementCount > 0)
            {
                var shiftButton = MakeHeaderButton(row.transform, $"整体一键换班({bulkReplacementCount})", 170f);
                shiftButton.onClick.AddListener(async () =>
                {
                    await ReplaceAllBetterPokemon();
                    ForceRefresh();
                });
            }
        }

        private void MakeRecruitableHeader(GameManager gm, List<Customer> visible)
        {
            var row = new GameObject("RecruitableHeader", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            row.transform.SetParent(HeaderParent(), false);
            var layout = row.GetComponent<HorizontalLayoutGroup>();
            layout.spacing = 8f;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = true;
            var rowElement = row.GetComponent<LayoutElement>();
            rowElement.minHeight = 36f;
            rowElement.preferredHeight = 36f;

            var titleGo = new GameObject("Title", typeof(RectTransform), typeof(Text), typeof(LayoutElement));
            titleGo.transform.SetParent(row.transform, false);
            var title = titleGo.GetComponent<Text>();
            title.text = "\u53ef\u62db\u52df\u4f19\u4f34";
            title.font = _font;
            title.fontSize = 18;
            title.color = PrimaryTextColor;
            title.alignment = TextAnchor.MiddleLeft;
            title.raycastTarget = false;
            var titleElement = titleGo.GetComponent<LayoutElement>();
            titleElement.flexibleWidth = 1f;
            titleElement.preferredHeight = 36f;

            if (visible == null || visible.Count <= 0) return;
            var candidates = new List<Customer>(visible);
            var button = MakeHeaderButton(row.transform, $"一键招募当前筛选（{candidates.Count}）", 220f);
            button.interactable = !_recruitingCustomers;
            button.onClick.AddListener(async () =>
            {
                if (_recruitingCustomers) return;
                _recruitingCustomers = true;
                ForceRefresh();
                try
                {
                    await RecruitVisibleCustomers(gm, candidates);
                }
                finally
                {
                    _recruitingCustomers = false;
                    ForceRefresh();
                }
            });
        }

        private Button MakeHeaderButton(Transform parent, string label, float width)
        {
            var button = DefaultControls.CreateButton(_res);
            button.transform.SetParent(parent, false);
            var text = button.GetComponentInChildren<Text>();
            if (text != null)
            {
                text.text = label;
                text.font = _font;
                text.fontSize = 13;
                text.color = PrimaryTextColor;
                text.horizontalOverflow = HorizontalWrapMode.Wrap;
            }
            var buttonLayout = button.AddComponent<LayoutElement>();
            buttonLayout.preferredWidth = width;
            buttonLayout.preferredHeight = 34f;
            var result = button.GetComponent<Button>();
            UiDefaults.StyleButton(result);
            return result;
        }

        private void RenderSpeciesIndividuals(GameManager gm, PlayerPokemonDto[] owned, List<PlayerPokemonDto> group, bool canEditRoster)
        {
            foreach (var p in group)
                RenderPokemonIndividual(gm, owned, p, canEditRoster, showTask: false, indent: "  ");
        }

        private void RenderPokemonIndividual(GameManager gm, PlayerPokemonDto[] owned, PlayerPokemonDto p, bool canEditRoster, bool showTask, string indent)
        {
            string name = $"{(p.is_shiny ? "\u95ea\u5149 " : "")}{p.species?.name_cn ?? p.species_id}";
            string active = p.is_active ? "\u767b\u573a" : "\u540e\u53f0";
            string role = RoleName(p.staff_role);
            string types = TypesText(PokemonTypesOf(p.species));
            float displayStamina = gm != null ? gm.DisplayStaminaForPokemon(p) : p.stamina;
            string staminaText = $"{FormatStamina(displayStamina)}/{FormatStamina(p.max_stamina)}";
            MakeText($"{indent}#{p.id} {name}  {types}  [{active}/{role}]  体力 {staminaText}  进化 {p.evolution_affection_current}/{p.evolution_affection_cap}", 13);
            if (showTask && p.is_active && kitchenManager != null)
                MakeText($"{indent}任务 {kitchenManager.WorkerTaskText(p.id, EffectiveRole(p))}", 12);
            if (canEditRoster)
            {
                int capturedId = p.id;
                MakeButton(p.is_active ? "\u653e\u56de\u540e\u53f0" : "\u8bbe\u4e3a\u767b\u573a", async () =>
                {
                    await ToggleActive(capturedId, !p.is_active);
                    ForceRefresh();
                });
                if (p.staff_role != "chef") MakeButton("\u8bbe\u4e3a\u53a8\u5e08", async () => { await SetStaffRole(capturedId, "chef"); ForceRefresh(); });
                if (p.staff_role != "waiter") MakeButton("\u8bbe\u4e3a\u670d\u52a1\u751f", async () => { await SetStaffRole(capturedId, "waiter"); ForceRefresh(); });
                if (p.is_active)
                {
                    var replacement = BestInactiveReplacement(owned, p);
                    if (replacement != null)
                    {
                        int fromId = p.id;
                        int toId = replacement.id;
                        string replacementRole = EffectiveRole(p);
                        MakeButton($"一键换班：#{toId} {FormatStamina(replacement.stamina)}/{FormatStamina(replacement.max_stamina)}", async () =>
                        {
                            await ReplaceActivePokemon(fromId, toId, replacementRole);
                            ForceRefresh();
                        });
                    }
                }
            }
            if (canEditRoster && p.available_evolutions != null && p.available_evolutions.Length > 0 && p.evolution_affection_current >= p.evolution_affection_cap)
            {
                foreach (var target in p.available_evolutions)
                {
                    if (!CanEvolveByClientRule(owned, p, target, out var blockedReason))
                    {
                        MakeText($"{target.name_cn}：{blockedReason}", 12);
                        continue;
                    }
                    string capturedTarget = target.id;
                    int capturedId = p.id;
                    MakeButton($"\u8fdb\u5316\u5230 {target.name_cn}", async () =>
                    {
                        await gm.EvolvePokemon(capturedId, capturedTarget);
                        ForceRefresh();
                    });
                }
            }
        }

        private async System.Threading.Tasks.Task RefreshRemoteThenLocal()
        {
            if (_refreshingRemote) return;
            var gm = GameManager.Instance;
            if (gm == null || ApiClient.Instance == null || !ApiClient.Instance.IsLoggedIn) return;
            if (!gm.CanEditRoster)
            {
                Refresh();
                return;
            }
            int stateVersion = gm.StateVersion;
            _refreshingRemote = true;
            await gm.RefreshRemoteState();
            if (!gm.IsStateVersionCurrent(stateVersion)) { _refreshingRemote = false; return; }
            await gm.RefreshRecruitableCustomers(customerManager);
            if (!gm.IsStateVersionCurrent(stateVersion)) { _refreshingRemote = false; return; }
            _refreshingRemote = false;
            Refresh();
        }

        private void ResetRuntimeState()
        {
            _refreshingRemote = false;
            _recruitingCustomers = false;
            _refreshPending = false;
            ForceRefresh();
        }

        private async System.Threading.Tasks.Task RecruitVisibleCustomers(GameManager gm, List<Customer> candidates)
        {
            if (gm == null || candidates == null || customerManager == null) return;
            await customerManager.RefreshRecruitableFromServer();
            var liveVisitIds = new HashSet<string>();
            foreach (var customer in customerManager.RecruitableCustomers)
            {
                if (customer != null && !string.IsNullOrEmpty(customer.VisitId))
                    liveVisitIds.Add(customer.VisitId);
            }
            var ordered = new List<Customer>(candidates);
            ordered.Sort((a, b) =>
            {
                int shiny = b.IsShiny.CompareTo(a.IsShiny);
                if (shiny != 0) return shiny;
                return string.CompareOrdinal(a.SpeciesId, b.SpeciesId);
            });
            int recruited = 0;
            foreach (var c in ordered)
            {
                if (c == null || string.IsNullOrEmpty(c.VisitId) || !liveVisitIds.Contains(c.VisitId)) continue;
                bool ok = await gm.RecruitCustomer(c.VisitId, refreshState: false, showSuccessToast: false);
                if (!ok) continue;
                recruited++;
                liveVisitIds.Remove(c.VisitId);
                customerManager.RemoveRecruitable(c.VisitId);
            }
            await gm.RefreshRemoteState();
            await customerManager.RefreshRecruitableFromServer();
            if (recruited > 0) Toast.Show($"一键招募完成：{recruited} 只伙伴加入餐厅");
        }

        private static bool CanEvolveByClientRule(
            PlayerPokemonDto[] owned,
            PlayerPokemonDto pokemon,
            PokemonSpeciesDto target,
            out string reason)
        {
            reason = "";
            if (pokemon == null || target == null) return false;
            if (pokemon.species_id != "0133") return true;
            string targetType = target.type1;
            if (string.IsNullOrEmpty(targetType))
            {
                reason = "缺少目标属性";
                return false;
            }
            if (!pokemon.is_active)
            {
                reason = "伊布需要登场";
                return false;
            }
            int activeCount = 0;
            int matchingTypeCount = 0;
            if (owned != null)
            {
                foreach (var p in owned)
                {
                    if (p == null || !p.is_active) continue;
                    activeCount++;
                    if (HasType(PokemonTypesOf(p.species), targetType))
                        matchingTypeCount++;
                }
            }
            if (matchingTypeCount * 2 <= activeCount)
            {
                reason = $"{targetType}属性登场伙伴需超过半数（当前 {matchingTypeCount}/{activeCount}）";
                return false;
            }
            return true;
        }

        private static List<PlayerPokemonDto> PokemonOfSpecies(PlayerPokemonDto[] owned, string speciesId, bool? activeOnly = null)
        {
            var result = new List<PlayerPokemonDto>();
            if (owned == null) return result;
            foreach (var p in owned)
            {
                if (p == null || p.species_id != speciesId) continue;
                if (activeOnly.HasValue && p.is_active != activeOnly.Value) continue;
                result.Add(p);
            }
            result.Sort((a, b) =>
            {
                int active = b.is_active.CompareTo(a.is_active);
                if (active != 0) return active;
                int stamina = b.stamina.CompareTo(a.stamina);
                return stamina != 0 ? stamina : a.id.CompareTo(b.id);
            });
            return result;
        }

        private static PlayerPokemonDto BestInactiveReplacement(PlayerPokemonDto[] owned, PlayerPokemonDto activePokemon)
        {
            return BestInactiveReplacement(owned, activePokemon, null);
        }

        private static PlayerPokemonDto BestInactiveReplacement(PlayerPokemonDto[] owned, PlayerPokemonDto activePokemon, HashSet<int> usedReplacementIds)
        {
            if (owned == null || activePokemon == null || !activePokemon.is_active) return null;
            PlayerPokemonDto best = null;
            foreach (var p in owned)
            {
                if (p == null || p.is_active || p.species_id != activePokemon.species_id) continue;
                if (usedReplacementIds != null && usedReplacementIds.Contains(p.id)) continue;
                if (p.stamina <= activePokemon.stamina) continue;
                if (best == null || p.stamina > best.stamina || (p.stamina == best.stamina && p.id < best.id))
                    best = p;
            }
            return best;
        }

        private static Dictionary<int, PlayerPokemonDto> PlanBulkReplacements(PlayerPokemonDto[] owned)
        {
            var result = new Dictionary<int, PlayerPokemonDto>();
            if (owned == null) return result;
            var activePokemon = new List<PlayerPokemonDto>();
            foreach (var p in owned)
            {
                if (p != null && p.is_active) activePokemon.Add(p);
            }
            activePokemon.Sort((a, b) =>
            {
                int stamina = b.stamina.CompareTo(a.stamina);
                return stamina != 0 ? stamina : a.id.CompareTo(b.id);
            });
            var usedReplacementIds = new HashSet<int>();
            foreach (var active in activePokemon)
            {
                var replacement = BestInactiveReplacement(owned, active, usedReplacementIds);
                if (replacement == null) continue;
                result[active.id] = replacement;
                usedReplacementIds.Add(replacement.id);
            }
            return result;
        }

        private static int CountLowStaminaActivePokemon(PlayerPokemonDto[] owned)
        {
            if (owned == null) return 0;
            int count = 0;
            foreach (var p in owned)
                if (IsLowStaminaActivePokemon(p)) count++;
            return count;
        }

        private static bool IsLowStaminaActivePokemon(PlayerPokemonDto pokemon)
        {
            if (pokemon == null || !pokemon.is_active) return false;
            float maxStamina = Mathf.Max(1f, pokemon.max_stamina);
            float stamina = Mathf.Max(0f, pokemon.stamina);
            return stamina <= 0f || stamina / maxStamina <= LowStaminaRestRatio;
        }

        private async System.Threading.Tasks.Task ReplaceActivePokemon(int fromId, int toId, string role)
        {
            var gm = GameManager.Instance;
            var owned = gm?.P5State?.pokemon;
            if (gm == null || owned == null) return;
            var ids = new List<int>();
            foreach (var p in owned)
            {
                if (!p.is_active) continue;
                ids.Add(p.id == fromId ? toId : p.id);
            }
            var roles = new Dictionary<string, string>();
            if (!string.IsNullOrEmpty(role)) roles[toId.ToString()] = role;
            await gm.UpdateRoster(ids.ToArray(), roles);
        }

        private async System.Threading.Tasks.Task ReplaceAllBetterPokemon()
        {
            var gm = GameManager.Instance;
            var owned = gm?.P5State?.pokemon;
            if (gm == null || owned == null) return;
            var replacements = PlanBulkReplacements(owned);
            if (replacements.Count <= 0) return;
            var ids = new List<int>();
            var roles = new Dictionary<string, string>();
            foreach (var p in owned)
            {
                if (!p.is_active) continue;
                if (replacements.TryGetValue(p.id, out var replacement))
                {
                    ids.Add(replacement.id);
                    string role = EffectiveRole(p);
                    if (!string.IsNullOrEmpty(role)) roles[replacement.id.ToString()] = role;
                }
                else
                {
                    ids.Add(p.id);
                }
            }
            await gm.UpdateRoster(ids.ToArray(), roles);
        }

        private async System.Threading.Tasks.Task RestLowStaminaActivePokemon()
        {
            var gm = GameManager.Instance;
            var owned = gm?.P5State?.pokemon;
            if (gm == null || owned == null) return;
            var ids = new List<int>();
            foreach (var p in owned)
            {
                if (p == null || !p.is_active || IsLowStaminaActivePokemon(p)) continue;
                ids.Add(p.id);
            }
            await gm.UpdateRoster(ids.ToArray());
        }

        private async System.Threading.Tasks.Task ToggleActive(int pokemonId, bool makeActive)
        {
            var gm = GameManager.Instance;
            var owned = gm?.P5State?.pokemon;
            if (gm == null || owned == null) return;
            var ids = new List<int>();
            foreach (var p in owned)
            {
                bool active = p.is_active;
                if (p.id == pokemonId) active = makeActive;
                if (active) ids.Add(p.id);
            }
            await gm.UpdateRoster(ids.ToArray());
        }

        private async System.Threading.Tasks.Task SetStaffRole(int pokemonId, string role)
        {
            var gm = GameManager.Instance;
            if (gm == null) return;
            await gm.UpdateStaffRole(pokemonId, role);
        }

        private static string RoleName(string role)
        {
            switch (role)
            {
                case "chef": return "\u53a8\u5e08";
                case "waiter": return "\u670d\u52a1\u751f";
                default: return "\u672a\u8bbe\u7f6e";
            }
        }

        private static string FormatStamina(float value)
        {
            float rounded = Mathf.Round(Mathf.Max(0f, value) * 100f) / 100f;
            return Mathf.Abs(rounded - Mathf.Round(rounded)) < 0.005f
                ? Mathf.RoundToInt(rounded).ToString()
                : rounded.ToString("0.##");
        }

        private static string EffectiveRole(PlayerPokemonDto pokemon)
        {
            if (pokemon == null) return "";
            if (pokemon.staff_role == "chef" || pokemon.staff_role == "waiter") return pokemon.staff_role;
            return pokemon.recommended_staff_role;
        }

        private Text MakeText(string text, int size)
        {
            return MakeTextAt(CurrentRenderParent(), text, size);
        }

        private Text MakeHeaderText(string text, int size)
        {
            return MakeTextAt(HeaderParent(), text, size);
        }

        private Text MakeTextAt(Transform parent, string text, int size)
        {
            var go = new GameObject("Text", typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var t = go.GetComponent<Text>();
            t.text = text;
            t.font = _font;
            t.fontSize = size;
            t.color = PrimaryTextColor;
            t.alignment = TextAnchor.MiddleLeft;
            t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            var le = go.AddComponent<LayoutElement>();
            if (_renderParent != null && parent == _renderParent)
                le.minHeight = size * 1.8f;
            else
                le.preferredHeight = size * 2f;
            return t;
        }

        private Button MakeButton(string label, UnityEngine.Events.UnityAction onClick)
        {
            return MakeButtonAt(CurrentRenderParent(), label, onClick, _renderParent != null ? 42f : 34f);
        }

        private Button MakeHeaderButton(string label, UnityEngine.Events.UnityAction onClick)
        {
            return MakeButtonAt(HeaderParent(), label, onClick, 34f);
        }

        private Button MakeButtonAt(Transform parent, string label, UnityEngine.Events.UnityAction onClick, float height)
        {
            var go = DefaultControls.CreateButton(_res);
            go.transform.SetParent(parent, false);
            var t = go.GetComponentInChildren<Text>();
            if (t != null)
            {
                t.text = label;
                t.font = _font;
                t.fontSize = 14;
                t.color = PrimaryTextColor;
            }
            var le = go.AddComponent<LayoutElement>();
            le.preferredHeight = height;
            var button = go.GetComponent<Button>();
            UiDefaults.StyleButton(button);
            button.onClick.AddListener(onClick);
            return button;
        }

        private Transform CurrentRenderParent()
        {
            return _renderParent != null ? _renderParent : BodyParent();
        }

        private Transform HeaderParent()
        {
            return _headerRenderRoot != null ? _headerRenderRoot : _headerHost;
        }

        private Transform BodyParent()
        {
            return _bodyRenderRoot != null ? _bodyRenderRoot : content;
        }

        private void BeginCardGrid()
        {
            if (_cardGrid != null) return;
            var grid = new GameObject("PokemonCardGrid", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
            grid.transform.SetParent(BodyParent(), false);
            var layout = grid.GetComponent<VerticalLayoutGroup>();
            layout.spacing = 10f;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            var element = grid.GetComponent<LayoutElement>();
            element.flexibleWidth = 1f;
            _cardGrid = grid.transform;
            _cardRow = null;
            _cardsInRow = 0;
        }

        private void BeginCard()
        {
            if (_cardGrid == null) BeginCardGrid();
            if (_cardRow == null || _cardsInRow >= 3)
            {
                var row = new GameObject("PokemonCardRow", typeof(RectTransform), typeof(HorizontalLayoutGroup));
                row.transform.SetParent(_cardGrid, false);
                var rowLayout = row.GetComponent<HorizontalLayoutGroup>();
                rowLayout.spacing = 10f;
                rowLayout.childControlWidth = true;
                rowLayout.childControlHeight = true;
                rowLayout.childForceExpandWidth = true;
                rowLayout.childForceExpandHeight = true;
                _cardRow = row.transform;
                _cardsInRow = 0;
            }

            var card = new GameObject("PokemonCard", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup), typeof(LayoutElement));
            card.transform.SetParent(_cardRow, false);
            UiDefaults.StyleCard(card);
            var cardLayout = card.GetComponent<VerticalLayoutGroup>();
            cardLayout.padding = new RectOffset(10, 10, 9, 9);
            cardLayout.spacing = 5f;
            cardLayout.childControlWidth = true;
            cardLayout.childControlHeight = true;
            cardLayout.childForceExpandWidth = true;
            cardLayout.childForceExpandHeight = false;
            var cardElement = card.GetComponent<LayoutElement>();
            cardElement.minWidth = 0f;
            cardElement.preferredWidth = 0f;
            cardElement.flexibleWidth = 1f;
            _renderParent = card.transform;
            _cardsInRow++;
        }

        private void EndCard()
        {
            _renderParent = null;
        }

        private void EndCardGrid()
        {
            if (_cardGrid == null) return;
            if (_cardRow != null && _cardsInRow > 0 && _cardsInRow < 3)
            {
                for (int i = _cardsInRow; i < 3; i++)
                {
                    var spacer = new GameObject("CardSpacer", typeof(RectTransform), typeof(LayoutElement));
                    spacer.transform.SetParent(_cardRow, false);
                    var spacerElement = spacer.GetComponent<LayoutElement>();
                    spacerElement.minWidth = 0f;
                    spacerElement.preferredWidth = 0f;
                    spacerElement.flexibleWidth = 1f;
                }
            }
            _renderParent = null;
            _cardGrid = null;
            _cardRow = null;
            _cardsInRow = 0;
        }

        private void EnsureContentListLayout()
        {
            if (content == null) return;
            _scrollRect = content.GetComponentInParent<ScrollRect>();
            if (_scrollRect != null) UiDefaults.StyleScrollRect(_scrollRect);
            if (content.GetComponent<VerticalLayoutGroup>() != null) return;
            var scroll = content.GetComponentInParent<ScrollRect>();
            Transform parent = scroll != null && scroll.viewport != null ? scroll.viewport : content.parent;
            if (parent == null) return;

            var previous = content.gameObject;
            var replacement = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            replacement.transform.SetParent(parent, false);
            var rect = replacement.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 1f);
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            var layout = replacement.GetComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(2, 2, 2, 2);
            layout.spacing = 8f;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            replacement.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            content = replacement.transform;
            if (scroll != null)
            {
                scroll.content = rect;
                _scrollRect = scroll;
                UiDefaults.StyleScrollRect(scroll);
            }
            previous.SetActive(false);
            Destroy(previous);
        }

        private void EnsureFixedHeaderLayout()
        {
            if (content == null) return;
            if (_scrollRect == null) _scrollRect = content.GetComponentInParent<ScrollRect>();
            if (_headerHost != null) return;
            Transform parent = _scrollRect != null ? _scrollRect.transform.parent : null;
            if (parent == null) return;
            var existing = parent.Find("PokemonFixedHeader");
            if (existing != null)
            {
                _headerHost = existing;
                _headerHostLayout = existing.GetComponent<LayoutElement>();
                if (_headerHostLayout != null) _headerHostLayout.flexibleHeight = 0f;
                return;
            }

            var host = new GameObject("PokemonFixedHeader", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
            host.transform.SetParent(parent, false);
            host.transform.SetSiblingIndex(_scrollRect.transform.GetSiblingIndex());
            var layout = host.GetComponent<VerticalLayoutGroup>();
            layout.spacing = 8f;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            var element = host.GetComponent<LayoutElement>();
            element.flexibleWidth = 1f;
            element.flexibleHeight = 0f;
            _headerHostLayout = element;
            _headerHost = host.transform;
        }

        private void SetFixedHeaderHeight(int tab)
        {
            if (_headerHostLayout == null && _headerHost != null)
                _headerHostLayout = _headerHost.GetComponent<LayoutElement>();
            if (_headerHostLayout == null) return;
            float height = tab == 3 ? 40f : 130f;
            _headerHostLayout.minHeight = height;
            _headerHostLayout.preferredHeight = height;
            _headerHostLayout.flexibleHeight = 0f;
        }

        private static Transform CreatePageRoot(Transform parent, string name)
        {
            var page = new GameObject(name, typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
            page.transform.SetParent(parent, false);
            var layout = page.GetComponent<VerticalLayoutGroup>();
            layout.spacing = 8f;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            var element = page.GetComponent<LayoutElement>();
            element.flexibleWidth = 1f;
            element.flexibleHeight = 0f;
            return page.transform;
        }

        private void ResizePanel()
        {
            var inner = transform.Find("PokemonInner") as RectTransform;
            if (inner == null) return;
            float width = 1040f;
            float height = 680f;
            var canvas = GetComponentInParent<Canvas>();
            var canvasRect = canvas != null ? canvas.GetComponent<RectTransform>() : null;
            if (canvasRect != null && canvasRect.rect.width > 0f && canvasRect.rect.height > 0f)
            {
                width = Mathf.Min(width, Mathf.Max(280f, canvasRect.rect.width - 48f));
                height = Mathf.Min(height, Mathf.Max(280f, canvasRect.rect.height - 48f));
            }
            inner.sizeDelta = new Vector2(width, height);
            var background = inner.GetComponent<Image>();
            if (background != null) background.color = UiDefaults.PanelColor;
            var title = inner.Find("PokemonTitle")?.GetComponent<Text>();
            if (title != null) title.color = PrimaryTextColor;
        }

        private void MakeTabRow()
        {
            var row = new GameObject("PokemonTabs", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            row.transform.SetParent(HeaderParent(), false);
            var layout = row.GetComponent<HorizontalLayoutGroup>();
            layout.spacing = 6f;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = true;
            var rowElement = row.GetComponent<LayoutElement>();
            rowElement.minHeight = 40f;
            rowElement.preferredHeight = 40f;
            MakeTabButton(row.transform, "\u767b\u573a\u4f19\u4f34", 0);
            MakeTabButton(row.transform, "\u672a\u767b\u573a\u4f19\u4f34", 1);
            MakeTabButton(row.transform, "\u53ef\u62db\u52df", 2);
            MakeTabButton(row.transform, "\u9910\u5385\u4fe1\u606f", 3);
            MakeTabButton(row.transform, "\u56fe\u9274", 4);
        }

        private void MakeTabButton(Transform parent, string label, int tab)
        {
            var go = DefaultControls.CreateButton(_res);
            go.transform.SetParent(parent, false);
            var element = go.AddComponent<LayoutElement>();
            element.minHeight = 38f;
            element.preferredHeight = 38f;
            element.flexibleWidth = 1f;
            var button = go.GetComponent<Button>();
            UiDefaults.StyleTabButton(button, _tab == tab);
            var t = go.GetComponentInChildren<Text>();
            if (t != null)
            {
                t.text = label;
                t.font = _font;
                t.fontSize = 13;
                t.color = _tab == tab ? PrimaryTextColor : SecondaryTextColor;
                t.horizontalOverflow = HorizontalWrapMode.Wrap;
            }
            button.onClick.AddListener(() =>
            {
                SwitchTab(tab);
            });
        }

        private void MakeFilters()
        {
            var toolbar = new GameObject("PokemonFilters", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            toolbar.transform.SetParent(HeaderParent(), false);
            var toolbarLayout = toolbar.GetComponent<HorizontalLayoutGroup>();
            toolbarLayout.spacing = 8f;
            toolbarLayout.childControlWidth = true;
            toolbarLayout.childControlHeight = true;
            toolbarLayout.childForceExpandWidth = false;
            toolbarLayout.childForceExpandHeight = true;
            var toolbarElement = toolbar.GetComponent<LayoutElement>();
            toolbarElement.minHeight = 38f;
            toolbarElement.preferredHeight = 38f;

            MakeNameFilter(toolbar.transform);
            MakeTypeDropdown(toolbar.transform, "\u5c5e\u60271", _filterTypeA, value =>
            {
                _filterTypeA = value;
                ForceRefresh();
            });
            MakeTypeDropdown(toolbar.transform, "\u5c5e\u60272", _filterTypeB, value =>
            {
                _filterTypeB = value;
                ForceRefresh();
            });
            if (!string.IsNullOrEmpty(_filterName) || !string.IsNullOrEmpty(_filterTypeA) || !string.IsNullOrEmpty(_filterTypeB))
            {
                MakeToolbarButton(toolbar.transform, "\u6e05\u9664\u7b5b\u9009", 110f, () =>
                {
                    _filterName = "";
                    _filterTypeA = "";
                    _filterTypeB = "";
                    ForceRefresh();
                });
            }
        }

        private void MakeNameFilter(Transform parent)
        {
            var inputGo = DefaultControls.CreateInputField(_res);
            inputGo.transform.SetParent(parent, false);
            var background = inputGo.GetComponent<Image>();
            if (background != null) background.color = UiDefaults.FieldColor;
            var input = inputGo.GetComponent<InputField>();
            UiDefaults.StyleInputField(input);
            input.text = _filterName;
            input.contentType = InputField.ContentType.Standard;
            var text = input.textComponent;
            if (text != null)
            {
                text.font = _font;
                text.fontSize = 13;
                text.color = PrimaryTextColor;
            }
            if (input.placeholder is Text placeholder)
            {
                placeholder.text = "\u6309\u540d\u79f0\u6216ID\u7b5b\u9009";
                placeholder.font = _font;
                placeholder.fontSize = 13;
                placeholder.color = UiDefaults.MutedTextColor;
            }
            input.onValueChanged.AddListener(value =>
            {
                _filterName = (value ?? "").Trim();
                MarkAllTabPagesDirty();
                _refreshPending = true;
            });
            var layout = inputGo.AddComponent<LayoutElement>();
            layout.preferredWidth = 330f;
            layout.preferredHeight = 34f;
        }

        private void MakeTypeDropdown(Transform parent, string label, string selected, System.Action<string> onChanged)
        {
            var row = new GameObject(label, typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            row.transform.SetParent(parent, false);
            var layout = row.GetComponent<HorizontalLayoutGroup>();
            layout.spacing = 6f;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = true;
            var rowElement = row.GetComponent<LayoutElement>();
            rowElement.preferredWidth = 200f;
            rowElement.preferredHeight = 34f;

            var labelGo = new GameObject("Label", typeof(RectTransform), typeof(Text));
            labelGo.transform.SetParent(row.transform, false);
            var labelText = labelGo.GetComponent<Text>();
            labelText.text = label;
            labelText.font = _font;
            labelText.fontSize = 13;
            labelText.color = PrimaryTextColor;
            labelText.alignment = TextAnchor.MiddleLeft;
            labelText.raycastTarget = false;
            var labelLayout = labelGo.AddComponent<LayoutElement>();
            labelLayout.preferredWidth = 54f;

            var dropdownGo = DefaultControls.CreateDropdown(_res);
            dropdownGo.transform.SetParent(row.transform, false);
            var dropdownBackground = dropdownGo.GetComponent<Image>();
            if (dropdownBackground != null) dropdownBackground.color = UiDefaults.FieldColor;
            var dropdownLayout = dropdownGo.AddComponent<LayoutElement>();
            dropdownLayout.flexibleWidth = 1f;
            var dropdown = dropdownGo.GetComponent<Dropdown>();
            UiDefaults.StyleDropdown(dropdown);
            dropdown.ClearOptions();
            var options = new List<Dropdown.OptionData> { new Dropdown.OptionData("\u5168\u90e8") };
            foreach (var type in PokemonTypes) options.Add(new Dropdown.OptionData(type));
            dropdown.AddOptions(options);
            dropdown.value = TypeIndex(selected);
            dropdown.RefreshShownValue();
            var caption = dropdown.captionText;
            if (caption != null)
            {
                caption.font = _font;
                caption.fontSize = 13;
                caption.color = PrimaryTextColor;
            }
            var itemLabel = dropdown.itemText;
            if (itemLabel != null)
            {
                itemLabel.font = _font;
                itemLabel.fontSize = 13;
                itemLabel.color = PrimaryTextColor;
            }
            dropdown.onValueChanged.AddListener(index => onChanged(index <= 0 ? "" : PokemonTypes[index - 1]));
        }

        private void MakeToolbarButton(Transform parent, string label, float width, UnityEngine.Events.UnityAction onClick)
        {
            var go = DefaultControls.CreateButton(_res);
            go.transform.SetParent(parent, false);
            var button = go.GetComponent<Button>();
            UiDefaults.StyleButton(button);
            var text = go.GetComponentInChildren<Text>();
            if (text != null)
            {
                text.text = label;
                text.font = _font;
                text.fontSize = 13;
                text.color = PrimaryTextColor;
            }
            var element = go.AddComponent<LayoutElement>();
            element.preferredWidth = width;
            element.preferredHeight = 34f;
            button.onClick.AddListener(onClick);
        }

        private void MakeBondChoiceDropdown(string label, string selected, System.Action<string> onChanged)
        {
            var row = new GameObject(label, typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            row.transform.SetParent(BodyParent(), false);
            var layout = row.GetComponent<HorizontalLayoutGroup>();
            layout.spacing = 6f;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = true;
            var rowElement = row.GetComponent<LayoutElement>();
            rowElement.minHeight = 36f;
            rowElement.preferredHeight = 36f;
            rowElement.flexibleHeight = 0f;

            var labelGo = new GameObject("Label", typeof(RectTransform), typeof(Text));
            labelGo.transform.SetParent(row.transform, false);
            var labelText = labelGo.GetComponent<Text>();
            labelText.text = label;
            labelText.font = _font;
            labelText.fontSize = 13;
            labelText.color = PrimaryTextColor;
            labelText.alignment = TextAnchor.MiddleLeft;
            labelText.raycastTarget = false;
            var labelLayout = labelGo.AddComponent<LayoutElement>();
            labelLayout.preferredWidth = 120f;

            var dropdownGo = DefaultControls.CreateDropdown(_res);
            dropdownGo.transform.SetParent(row.transform, false);
            var dropdownBackground = dropdownGo.GetComponent<Image>();
            if (dropdownBackground != null) dropdownBackground.color = UiDefaults.FieldColor;
            var dropdownLayout = dropdownGo.AddComponent<LayoutElement>();
            dropdownLayout.minWidth = 220f;
            dropdownLayout.preferredWidth = 280f;
            dropdownLayout.preferredHeight = 34f;
            dropdownLayout.flexibleWidth = 0f;
            var dropdown = dropdownGo.GetComponent<Dropdown>();
            UiDefaults.StyleDropdown(dropdown);
            dropdown.ClearOptions();
            var options = new List<Dropdown.OptionData> { new Dropdown.OptionData("不使用") };
            foreach (var type in BondChoiceTypes) options.Add(new Dropdown.OptionData(type));
            dropdown.AddOptions(options);
            dropdown.value = BondChoiceIndex(selected);
            dropdown.RefreshShownValue();
            var caption = dropdown.captionText;
            if (caption != null)
            {
                caption.font = _font;
                caption.fontSize = 13;
                caption.color = PrimaryTextColor;
            }
            var itemLabel = dropdown.itemText;
            if (itemLabel != null)
            {
                itemLabel.font = _font;
                itemLabel.fontSize = 13;
                itemLabel.color = PrimaryTextColor;
            }
            dropdown.onValueChanged.AddListener(index => onChanged(index <= 0 ? "" : BondChoiceTypes[index - 1]));
        }

        private static int TypeIndex(string type)
        {
            if (string.IsNullOrEmpty(type)) return 0;
            for (int i = 0; i < PokemonTypes.Length; i++)
                if (PokemonTypes[i] == type) return i + 1;
            return 0;
        }

        private static int BondChoiceIndex(string type)
        {
            if (string.IsNullOrEmpty(type)) return 0;
            for (int i = 0; i < BondChoiceTypes.Length; i++)
                if (BondChoiceTypes[i] == type) return i + 1;
            return 0;
        }

        private async System.Threading.Tasks.Task ApplyBondChoices(string dittoType, string mewBonusType)
        {
            var gm = GameManager.Instance;
            if (gm == null) return;
            bool ok = await gm.UpdateBondChoices(dittoType, mewBonusType);
            if (ok && isActiveAndEnabled) ForceRefresh();
        }

        private bool MatchesTypeFilter(string[] types)
        {
            string a = _filterTypeA;
            string b = _filterTypeB;
            if (string.IsNullOrEmpty(a) && string.IsNullOrEmpty(b)) return true;
            if (types == null || types.Length == 0) return false;
            if (!string.IsNullOrEmpty(a) && !HasType(types, a)) return false;
            if (!string.IsNullOrEmpty(b) && b != a && !HasType(types, b)) return false;
            return true;
        }

        private bool MatchesNameFilter(params string[] values)
        {
            if (string.IsNullOrEmpty(_filterName)) return true;
            foreach (var value in values)
            {
                if (string.IsNullOrEmpty(value)) continue;
                if (value.IndexOf(_filterName, System.StringComparison.OrdinalIgnoreCase) >= 0) return true;
            }
            return false;
        }

        private static bool HasType(string[] types, string type)
        {
            if (string.IsNullOrEmpty(type) || types == null) return false;
            foreach (var value in types)
                if (value == type) return true;
            return false;
        }

        private static string[] PokemonTypesOf(PokemonSpeciesDto species)
        {
            if (species == null) return null;
            if (species.types != null && species.types.Length > 0) return species.types;
            var result = new List<string>();
            if (!string.IsNullOrEmpty(species.type1)) result.Add(species.type1);
            if (!string.IsNullOrEmpty(species.type2)) result.Add(species.type2);
            return result.Count > 0 ? result.ToArray() : null;
        }

        private static string TypesText(string[] types)
        {
            return types == null || types.Length == 0 ? "-" : string.Join("/", types);
        }

        private int CountCustomerState(CustomerServiceState state)
        {
            if (customerManager == null) return 0;
            int count = 0;
            foreach (var c in customerManager.Customers)
                if (c.ServiceState == state) count++;
            return count;
        }

        private bool ShouldDeferRefresh()
        {
            return HasFocusedInput() || HasOpenDropdownList();
        }

        private static bool ShouldThrottleBusinessRefresh()
        {
            var gm = GameManager.Instance;
            return gm != null && !gm.CanEditRoster;
        }

        private bool IsBusinessRuntimeTab()
        {
            return _tab == 0 || _tab == 2 || _tab == 3;
        }

        private bool HasFocusedInput()
        {
            if (content == null) return false;
            var inputs = content.GetComponentsInChildren<InputField>(true);
            foreach (var input in inputs)
                if (input != null && input.isFocused) return true;
            return false;
        }

        private bool HasOpenDropdownList()
        {
            if (content == null) return false;
            var transforms = content.GetComponentsInChildren<Transform>(true);
            foreach (var item in transforms)
                if (item != null && item.gameObject.activeInHierarchy && item.name == "Dropdown List") return true;
            return false;
        }
    }
}
