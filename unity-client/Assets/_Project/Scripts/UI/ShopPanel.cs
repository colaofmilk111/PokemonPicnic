using UnityEngine;
using UnityEngine.UI;
using System.Collections;
using System.Collections.Generic;
using PokemonPicnic.Core;
using PokemonPicnic.Data;
using PokemonPicnic.Online;

namespace PokemonPicnic.UI
{
    /// <summary>食材商店：按菜品购买、按食材购买、按原价回收背包食材。</summary>
    public class ShopPanel : MonoBehaviour
    {
        [SerializeField] private Transform gridContent;
        [SerializeField] private Transform filterRoot;
        [SerializeField] private Button tabByDish;
        [SerializeField] private Button tabByIngredient;
        [SerializeField] private Button tabRecycleIngredient;
        [SerializeField] private Button preorderButton;

        private Font _font;
        private DefaultControls.Resources _res;
        private Transform _runtimeFilterRoot;
        private bool _built;
        private bool _fullRebuildScheduled;
        private GameObject _dialog;
        private int _tab; // 0=按菜品, 1=按食材, 2=食材回收
        private string _dishSearch = "";
        private int _dishTierFilter;
        private string _dishTagFilter = "";
        private string _ingredientSearch = "";
        private int _ingredientTierFilter;
        private string _recycleSearch = "";
        private int _recycleTierFilter;
        private readonly Dictionary<string, int> _preorderItems = new Dictionary<string, int>();
        private const float DishCellWidth = 170f;
        private const float DishCellHeight = 108f;
        private const float IngredientCellHeight = 38f;
        private const float IngredientIconSize = 28f;
        private const float TabBarHeight = 36f;
        private static readonly Color ItemTextColor = UiDefaults.PrimaryTextColor;
        private static readonly string[] DishTagOrder =
        {
            "simple", "grain", "meat", "vegetable", "fruit", "dairy",
            "spicy", "seafood", "hearty", "fresh", "premium"
        };

        private void Awake()
        {
            _font = UiDefaults.GetDefaultFont();
            _res = UiDefaults.CreateDefaultControlsResources();
            UiDefaults.StyleBackdrop(gameObject);
            var inner = transform.Find("ShopInner");
            if (inner != null)
            {
                UiDefaults.StylePanel(inner.gameObject);
                ConfigurePanelLayout(inner);
                EnsureRecycleTab(inner);
                EnsurePreorderButton(inner);
            }
            UiDefaults.ApplyThemeToHierarchy(transform);
            var backdrop = GetComponent<Button>();
            if (backdrop != null) backdrop.onClick.AddListener(() => gameObject.SetActive(false));
            if (tabByDish != null) tabByDish.onClick.AddListener(() => SwitchTab(0));
            if (tabByIngredient != null) tabByIngredient.onClick.AddListener(() => SwitchTab(1));
            if (tabRecycleIngredient != null) tabRecycleIngredient.onClick.AddListener(() => SwitchTab(2));
            if (preorderButton != null) preorderButton.onClick.AddListener(ShowPreorderDialog);
            UpdatePreorderButton();
        }

        private void EnsureRecycleTab(Transform inner)
        {
            var tabRow = FindTabRow(inner);
            if (tabRow == null) return;
            if (tabRecycleIngredient == null)
            {
                var existing = tabRow.Find("TabRecycleIngredient");
                tabRecycleIngredient = existing != null ? existing.GetComponent<Button>() : null;
            }
            if (tabRecycleIngredient == null)
            {
                tabRecycleIngredient = MakeBtn(tabRow, "食材回收");
                tabRecycleIngredient.gameObject.name = "TabRecycleIngredient";
            }
        }

        private void ConfigurePanelLayout(Transform inner)
        {
            var panelLayout = inner.GetComponent<VerticalLayoutGroup>();
            if (panelLayout != null)
            {
                panelLayout.childAlignment = TextAnchor.UpperCenter;
                panelLayout.childForceExpandHeight = false;
            }

            var tabRow = FindTabRow(inner);
            if (tabRow == null) return;

            var tabLayout = tabRow.GetComponent<HorizontalLayoutGroup>();
            if (tabLayout != null)
            {
                tabLayout.childAlignment = TextAnchor.MiddleCenter;
                tabLayout.childControlHeight = false;
                tabLayout.childForceExpandHeight = false;
            }

            var tabSize = tabRow.GetComponent<LayoutElement>() ?? tabRow.gameObject.AddComponent<LayoutElement>();
            tabSize.minHeight = TabBarHeight;
            tabSize.preferredHeight = TabBarHeight;
            tabSize.flexibleHeight = 0f;
        }

        private void EnsurePreorderButton(Transform inner)
        {
            if (preorderButton == null)
            {
                var existing = inner.Find("PreorderButton");
                preorderButton = existing != null ? existing.GetComponent<Button>() : null;
            }
            if (preorderButton == null)
            {
                preorderButton = MakeBtn(inner, "预购单 (0)");
                preorderButton.gameObject.name = "PreorderButton";
            }

            var size = preorderButton.GetComponent<LayoutElement>() ?? preorderButton.gameObject.AddComponent<LayoutElement>();
            size.minHeight = 34f;
            size.preferredHeight = 34f;
            size.flexibleHeight = 0f;

            var tabRow = FindTabRow(inner);
            if (tabRow != null && preorderButton.transform.parent == inner)
                preorderButton.transform.SetSiblingIndex(tabRow.GetSiblingIndex() + 1);
        }

        private void OnEnable()
        {
            _tab = 0;
            RebuildGrid();
            ResetGridScrollPosition();
            if (GameManager.Instance != null)
            {
                GameManager.Instance.OnStateChanged += RebuildGrid;
                GameManager.Instance.OnLocalStateReset += ResetRuntimeState;
            }
            HighlightTab();
        }

        private void OnDisable()
        {
            if (GameManager.Instance != null)
            {
                GameManager.Instance.OnStateChanged -= RebuildGrid;
                GameManager.Instance.OnLocalStateReset -= ResetRuntimeState;
            }
            CloseDialog();
        }

        private void RebuildGrid() { _built = false; BuildGrid(); }

        private void ScheduleFullRebuildGrid()
        {
            if (!isActiveAndEnabled)
            {
                RebuildGrid();
                return;
            }
            if (_fullRebuildScheduled) return;
            _fullRebuildScheduled = true;
            StartCoroutine(FullRebuildNextFrame());
        }

        private IEnumerator FullRebuildNextFrame()
        {
            yield return null;
            _fullRebuildScheduled = false;
            RebuildGrid();
        }

        private void SwitchTab(int t)
        {
            _tab = t;
            CloseDialog();
            RebuildGrid();
            ResetGridScrollPosition();
            HighlightTab();
        }

        private void ResetGridScrollPosition()
        {
            if (gridContent == null) return;
            var viewport = gridContent.parent;
            var scroll = viewport != null ? viewport.parent?.GetComponent<ScrollRect>() : null;
            if (scroll != null)
            {
                scroll.StopMovement();
                scroll.verticalNormalizedPosition = 1f;
            }

            var contentRect = gridContent as RectTransform;
            if (contentRect != null)
            {
                var position = contentRect.anchoredPosition;
                position.y = 0f;
                contentRect.anchoredPosition = position;
            }
        }

        private void HighlightTab()
        {
            SetTabColor(tabByDish, _tab == 0);
            SetTabColor(tabByIngredient, _tab == 1);
            SetTabColor(tabRecycleIngredient, _tab == 2);
            if (preorderButton != null) preorderButton.gameObject.SetActive(_tab != 2);
        }

        private void SetTabColor(Button btn, bool selected)
        {
            UiDefaults.StyleTabButton(btn, selected);
        }

        private void BuildGrid()
        {
            if (_built || gridContent == null) return;
            ConfigureGridForCurrentTab();
            var gm = GameManager.Instance;
            int unlockedTier = gm != null ? gm.UnlockedDishTier : 1;
            ClampFilterTiers(unlockedTier);
            BuildFilterBar(unlockedTier);
            BuildGridItems(unlockedTier);
            UiDefaults.ApplyThemeToHierarchy(transform);
            HighlightTab();
            UpdatePreorderButton();
            _built = true;
        }

        private void RebuildGridItemsOnly()
        {
            if (gridContent == null) return;
            ConfigureGridForCurrentTab();
            int unlockedTier = GameManager.Instance != null ? GameManager.Instance.UnlockedDishTier : 1;
            ClampFilterTiers(unlockedTier);
            BuildGridItems(unlockedTier);
        }

        private void BuildGridItems(int unlockedTier)
        {
            for (int i = gridContent.childCount - 1; i >= 0; i--) DestroyImmediate(gridContent.GetChild(i).gameObject);
            var gm = GameManager.Instance;
            bool allowSecret = gm != null && gm.SecretSpiceUnlocked;
            int added = 0;
            if (_tab == 0) // 按菜品
            {
                foreach (var dish in DishCatalog.All)
                {
                    if (dish.tier > unlockedTier || !RecipeBook.CanBuyBundle(dish.id, unlockedTier, allowSecret)) continue;
                    if (!MatchesDishFilter(dish)) continue;
                    int price = RecipeBook.RealCost(dish.id);
                    int craftable = gm != null ? RecipeBook.CraftableCount(dish.id, k => gm.Ingredients.Get(k)) : 0;
                    // 容器面板（显示菜名+价+食材明细+可制作数）。面板自身可点（加 Button）。
                    var go = DefaultControls.CreatePanel(_res);
                    go.transform.SetParent(gridContent, false);
                    ApplyGridItemSize(go, DishCellHeight);
                    UiDefaults.StyleCard(go);
                    var bg = go.GetComponent<Image>();
                    var vlg = go.AddComponent<VerticalLayoutGroup>();
                    vlg.spacing = 2f; vlg.padding = new RectOffset(6, 6, 5, 5);
                    vlg.childControlWidth = true; vlg.childControlHeight = true;
                    vlg.childForceExpandWidth = true; vlg.childForceExpandHeight = false;
                    MakeTxt(go.transform, $"{dish.displayName}  {price}币/份", 13, 20f, TextAnchor.MiddleCenter, true);
                    var ings = RecipeBook.IngredientsOf(dish.id);
                    var parts = new System.Collections.Generic.List<string>();
                    foreach (var kv in ings) parts.Add($"{kv.Key}×{kv.Value}");
                    MakeTxt(go.transform, "需: " + string.Join("  ", parts), 10, 22f, TextAnchor.MiddleCenter, true);
                    int neutralTarget = DishCatalog.NeutralTargetCoins(dish.id, price);
                    MakeTxt(go.transform, $"标签: {DishCatalog.TagsText(dish.id)}  中性评价目标≈{neutralTarget}币", 10, 26f, TextAnchor.MiddleCenter, true);
                    MakeTxt(go.transform, $"可制作: {craftable} 份", 10, 18f, TextAnchor.MiddleCenter, true);
                    // 面板自身作为按钮（CreatePanel 的 Image 接收点击；文字 raycastTarget=false 不干扰）
                    var btn = go.AddComponent<Button>();
                    if (bg != null) btn.targetGraphic = bg;
                    UiDefaults.StyleButton(btn);
                    var captured = dish;
                    btn.onClick.AddListener(() => ShowQuantityDialog(captured.id, price, isDish: true, displayName: captured.displayName));
                    added++;
                }
                if (added == 0)
                    MakeEmptyCard(HasActiveDishFilter()
                        ? "没有匹配的菜品\n调整筛选或清空搜索"
                        : "暂无可购买菜品\n提升餐厅等级或检查菜谱配置");
            }
            else if (_tab == 1) // 按食材
            {
                foreach (var name in IngredientCatalog.Buyable)
                {
                    if (!IngredientCatalog.IsUnlocked(name, unlockedTier, allowSecret)) continue;
                    if (!MatchesIngredientFilter(name)) continue;
                    int price = IngredientCatalog.PriceOf(name);
                    int owned = gm != null ? gm.Ingredients.Get(name) : 0;
                    var go = DefaultControls.CreateButton(_res);
                    go.transform.SetParent(gridContent, false);
                    ApplyGridItemSize(go, IngredientCellHeight);
                    var txt = go.GetComponentInChildren<Text>();
                    if (txt)
                    {
                        string limit = SecretSpiceLimitText(name, gm);
                        txt.text = $"{name} {price}币 (已有:{owned}){limit}";
                        txt.font = _font; txt.fontSize = 13; txt.color = ItemTextColor;
                    }
                    AddIngredientButtonIcon(go, name);
                    var captured = name;
                    var button = go.GetComponent<Button>();
                    UiDefaults.StyleButton(button);
                    button.onClick.AddListener(() => ShowQuantityDialog(captured, price, isDish: false));
                    added++;
                }
                if (added == 0)
                    MakeEmptyCard(HasActiveIngredientFilter() ? "没有匹配的食材" : "暂无可购买食材");
            }
            else // 食材回收
            {
                foreach (var name in IngredientCatalog.Buyable)
                {
                    int owned = gm != null ? gm.Ingredients.Get(name) : 0;
                    int price = IngredientCatalog.PriceOf(name);
                    if (owned <= 0 || price <= 0 || !MatchesRecycleFilter(name)) continue;
                    var go = DefaultControls.CreateButton(_res);
                    go.transform.SetParent(gridContent, false);
                    ApplyGridItemSize(go, IngredientCellHeight);
                    var txt = go.GetComponentInChildren<Text>();
                    if (txt)
                    {
                        txt.text = $"{name}  原价 {price}币/个  持有:{owned}";
                        txt.font = _font;
                        txt.fontSize = 13;
                        txt.color = ItemTextColor;
                    }
                    AddIngredientButtonIcon(go, name);
                    var captured = name;
                    var button = go.GetComponent<Button>();
                    UiDefaults.StyleButton(button);
                    button.onClick.AddListener(() => ShowRecycleQuantityDialog(captured, price, owned));
                    added++;
                }
                if (added == 0)
                    MakeEmptyCard(HasActiveRecycleFilter() ? "没有匹配的可回收食材" : "背包中暂无可回收食材");
            }
        }

        private void BuildFilterBar(int unlockedTier)
        {
            var root = EnsureFilterRoot();
            if (root == null) return;
            for (int i = root.childCount - 1; i >= 0; i--) DestroyImmediate(root.GetChild(i).gameObject);

            var layout = root.GetComponent<VerticalLayoutGroup>() ?? root.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 4f;
            layout.padding = new RectOffset(0, 0, 0, 0);
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            layout.childAlignment = TextAnchor.UpperCenter;

            var le = root.GetComponent<LayoutElement>() ?? root.gameObject.AddComponent<LayoutElement>();
            le.minHeight = _tab == 0 ? 70f : 34f;
            le.preferredHeight = le.minHeight;
            le.flexibleHeight = 0f;

            if (_tab == 0) BuildDishFilterBar(root, unlockedTier);
            else if (_tab == 1) BuildIngredientFilterBar(root, unlockedTier);
            else BuildRecycleFilterBar(root);
        }

        private Transform EnsureFilterRoot()
        {
            if (gridContent == null) return null;
            var viewport = gridContent.parent;
            var scroll = viewport != null ? viewport.parent : null;
            var parent = scroll != null ? scroll.parent : null;
            if (parent == null) return null;

            var parentLayout = parent.GetComponent<VerticalLayoutGroup>();
            if (parentLayout != null)
            {
                parentLayout.childAlignment = TextAnchor.UpperCenter;
                parentLayout.childForceExpandHeight = false;
            }

            if (filterRoot != null && filterRoot.parent == parent)
            {
                _runtimeFilterRoot = filterRoot;
            }
            else if (_runtimeFilterRoot == null || _runtimeFilterRoot.parent != parent)
            {
                var existing = parent.Find("ShopFilterBar");
                if (existing != null)
                {
                    _runtimeFilterRoot = existing;
                }
                else
                {
                    var go = new GameObject("ShopFilterBar", typeof(RectTransform));
                    go.transform.SetParent(parent, false);
                    _runtimeFilterRoot = go.transform;
                }
            }

            var tabRow = FindTabRow(parent);
            int filterIndex;
            if (preorderButton != null && preorderButton.transform.parent == parent)
                filterIndex = preorderButton.transform.GetSiblingIndex() + 1;
            else if (tabRow != null && tabRow.parent == parent)
                filterIndex = tabRow.GetSiblingIndex() + 1;
            else
                filterIndex = Mathf.Max(0, scroll.GetSiblingIndex());
            _runtimeFilterRoot.SetSiblingIndex(filterIndex);
            if (scroll != null) scroll.SetSiblingIndex(_runtimeFilterRoot.GetSiblingIndex() + 1);
            return _runtimeFilterRoot;
        }

        private Transform FindTabRow(Transform parent)
        {
            var tabRow = tabByDish != null ? tabByDish.transform.parent : null;
            if (tabRow == null && tabByIngredient != null) tabRow = tabByIngredient.transform.parent;
            if (tabRow == null && tabRecycleIngredient != null) tabRow = tabRecycleIngredient.transform.parent;
            if (tabRow == null && parent != null) tabRow = parent.Find("ShopTabBar");
            return tabRow;
        }

        private void BuildDishFilterBar(Transform root, int unlockedTier)
        {
            var searchRow = CreateHRow(root);
            var searchLayout = searchRow.GetComponent<LayoutElement>() ?? searchRow.AddComponent<LayoutElement>();
            searchLayout.preferredHeight = 32f;
            MakeSearchInput(searchRow.transform, _dishSearch, "搜索菜品 / 食材 / 标签", value =>
            {
                _dishSearch = value;
            }, RebuildGridItemsOnly);
            if (HasActiveDishFilter()) MakeFilterButton(searchRow.transform, "清除", ClearDishFilters, 62f);

            var filterRow = CreateHRow(root);
            var filterLayout = filterRow.GetComponent<LayoutElement>() ?? filterRow.AddComponent<LayoutElement>();
            filterLayout.preferredHeight = 32f;

            var tierOptions = BuildTierOptions("全部阶级", unlockedTier);
            MakeDropdown(filterRow.transform, tierOptions, Mathf.Clamp(_dishTierFilter, 0, tierOptions.Count - 1), index =>
            {
                _dishTierFilter = index;
                ScheduleFullRebuildGrid();
            }, 94f);

            var tags = AvailableDishTags(unlockedTier);
            if (!string.IsNullOrEmpty(_dishTagFilter) && !tags.Contains(_dishTagFilter)) _dishTagFilter = "";
            var tagOptions = new List<string> { "全部标签/品类" };
            foreach (var tag in tags) tagOptions.Add(TagDisplayName(tag));
            MakeDropdown(filterRow.transform, tagOptions, TagIndex(tags, _dishTagFilter), index =>
            {
                _dishTagFilter = index <= 0 ? "" : tags[index - 1];
                RebuildGridItemsOnly();
            });
        }

        private void BuildIngredientFilterBar(Transform root, int unlockedTier)
        {
            var row = CreateHRow(root);
            var rowLayout = row.GetComponent<LayoutElement>() ?? row.AddComponent<LayoutElement>();
            rowLayout.preferredHeight = 32f;

            MakeSearchInput(row.transform, _ingredientSearch, "搜索食材", value =>
            {
                _ingredientSearch = value;
            }, RebuildGridItemsOnly);

            var tierOptions = BuildTierOptions("全部阶级", unlockedTier);
            MakeDropdown(row.transform, tierOptions, Mathf.Clamp(_ingredientTierFilter, 0, tierOptions.Count - 1), index =>
            {
                _ingredientTierFilter = index;
                RebuildGridItemsOnly();
            }, 94f);

            if (HasActiveIngredientFilter()) MakeFilterButton(row.transform, "清除", ClearIngredientFilters, 62f);
        }

        private void BuildRecycleFilterBar(Transform root)
        {
            var row = CreateHRow(root);
            var rowLayout = row.GetComponent<LayoutElement>() ?? row.AddComponent<LayoutElement>();
            rowLayout.preferredHeight = 32f;

            MakeSearchInput(row.transform, _recycleSearch, "搜索背包食材", value =>
            {
                _recycleSearch = value;
            }, RebuildGridItemsOnly);

            var tierOptions = BuildTierOptions("全部阶级", 5);
            MakeDropdown(row.transform, tierOptions, Mathf.Clamp(_recycleTierFilter, 0, tierOptions.Count - 1), index =>
            {
                _recycleTierFilter = index;
                RebuildGridItemsOnly();
            }, 94f);

            if (HasActiveRecycleFilter()) MakeFilterButton(row.transform, "清除", ClearRecycleFilters, 62f);
        }

        private InputField MakeSearchInput(Transform parent, string value, string placeholderText, System.Action<string> onChanged, UnityEngine.Events.UnityAction onApply)
        {
            var inputGo = DefaultControls.CreateInputField(_res);
            inputGo.transform.SetParent(parent, false);
            var le = inputGo.AddComponent<LayoutElement>();
            le.preferredHeight = 32f;
            le.minHeight = 32f;
            le.flexibleWidth = 1f;
            var input = inputGo.GetComponent<InputField>();
            UiDefaults.StyleInputField(input);
            input.text = value ?? "";
            input.contentType = InputField.ContentType.Standard;
            if (input.textComponent != null)
            {
                input.textComponent.font = _font;
                input.textComponent.fontSize = 13;
                input.textComponent.color = ItemTextColor;
                input.textComponent.alignment = TextAnchor.MiddleLeft;
            }
            if (input.placeholder is Text placeholder)
            {
                placeholder.text = placeholderText;
                placeholder.font = _font;
                placeholder.fontSize = 13;
                placeholder.color = UiDefaults.MutedTextColor;
            }
            input.onValueChanged.AddListener(raw => onChanged((raw ?? "").Trim()));
            input.onEndEdit.AddListener(_ => onApply());
            return input;
        }

        private Dropdown MakeDropdown(Transform parent, List<string> options, int selectedIndex, System.Action<int> onChanged, float preferredWidth = -1f)
        {
            var dropdownGo = DefaultControls.CreateDropdown(_res);
            dropdownGo.transform.SetParent(parent, false);
            var le = dropdownGo.AddComponent<LayoutElement>();
            le.preferredHeight = 32f;
            le.minHeight = 32f;
            if (preferredWidth > 0f)
            {
                le.preferredWidth = preferredWidth;
                le.minWidth = preferredWidth;
                le.flexibleWidth = 0f;
            }
            else
            {
                le.flexibleWidth = 1f;
            }
            var dropdown = dropdownGo.GetComponent<Dropdown>();
            UiDefaults.StyleDropdown(dropdown);
            dropdown.ClearOptions();
            var data = new List<Dropdown.OptionData>();
            foreach (var option in options) data.Add(new Dropdown.OptionData(option));
            dropdown.AddOptions(data);
            dropdown.value = Mathf.Clamp(selectedIndex, 0, Mathf.Max(0, options.Count - 1));
            dropdown.RefreshShownValue();
            StyleControlText(dropdown.captionText, 12, TextAnchor.MiddleCenter);
            StyleControlText(dropdown.itemText, 12, TextAnchor.MiddleLeft);
            dropdown.onValueChanged.AddListener(index => onChanged(index));
            return dropdown;
        }

        private Button MakeFilterButton(Transform parent, string label, UnityEngine.Events.UnityAction onClick, float preferredWidth)
        {
            var go = DefaultControls.CreateButton(_res);
            go.transform.SetParent(parent, false);
            var le = go.AddComponent<LayoutElement>();
            le.preferredWidth = preferredWidth;
            le.minWidth = preferredWidth;
            le.preferredHeight = 32f;
            le.minHeight = 32f;
            le.flexibleWidth = 0f;
            var text = go.GetComponentInChildren<Text>();
            StyleControlText(text, 13, TextAnchor.MiddleCenter);
            if (text != null) text.text = label;
            var btn = go.GetComponent<Button>();
            UiDefaults.StyleButton(btn);
            btn.onClick.AddListener(onClick);
            return btn;
        }

        private void StyleControlText(Text text, int size, TextAnchor alignment)
        {
            if (text == null) return;
            text.font = _font;
            text.fontSize = size;
            text.color = ItemTextColor;
            text.alignment = alignment;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
        }

        private void ClearDishFilters()
        {
            _dishSearch = "";
            _dishTierFilter = 0;
            _dishTagFilter = "";
            ScheduleFullRebuildGrid();
        }

        private void ClearIngredientFilters()
        {
            _ingredientSearch = "";
            _ingredientTierFilter = 0;
            ScheduleFullRebuildGrid();
        }

        private void ClearRecycleFilters()
        {
            _recycleSearch = "";
            _recycleTierFilter = 0;
            ScheduleFullRebuildGrid();
        }

        private void ClampFilterTiers(int unlockedTier)
        {
            int max = Mathf.Clamp(unlockedTier, 1, 5);
            if (_dishTierFilter > max) _dishTierFilter = 0;
            if (_ingredientTierFilter > max) _ingredientTierFilter = 0;
            if (_recycleTierFilter > 5) _recycleTierFilter = 0;
        }

        private List<string> BuildTierOptions(string firstLabel, int unlockedTier)
        {
            var options = new List<string> { firstLabel };
            int max = Mathf.Clamp(unlockedTier, 1, 5);
            for (int i = 1; i <= max; i++) options.Add($"T{i}");
            return options;
        }

        private List<string> AvailableDishTags(int unlockedTier)
        {
            bool allowSecret = GameManager.Instance != null && GameManager.Instance.SecretSpiceUnlocked;
            var present = new HashSet<string>();
            foreach (var dish in DishCatalog.All)
            {
                if (dish.tier > unlockedTier || !RecipeBook.CanBuyBundle(dish.id, unlockedTier, allowSecret)) continue;
                foreach (var tag in SplitTags(DishCatalog.TagsText(dish.id))) present.Add(tag);
            }

            var ordered = new List<string>();
            foreach (var tag in DishTagOrder)
                if (present.Contains(tag)) ordered.Add(tag);
            foreach (var tag in present)
                if (!ordered.Contains(tag)) ordered.Add(tag);
            return ordered;
        }

        private bool MatchesDishFilter(Dish dish)
        {
            if (dish == null) return false;
            if (_dishTierFilter > 0 && dish.tier != _dishTierFilter) return false;
            string tags = DishCatalog.TagsText(dish.id);
            if (!string.IsNullOrEmpty(_dishTagFilter) && !HasTag(tags, _dishTagFilter)) return false;
            if (string.IsNullOrWhiteSpace(_dishSearch)) return true;
            if (ContainsSearch(dish.displayName, _dishSearch) ||
                ContainsSearch(dish.id, _dishSearch) ||
                ContainsSearch(tags, _dishSearch) ||
                ContainsSearch($"T{dish.tier}", _dishSearch) ||
                ContainsSearch($"阶级{dish.tier}", _dishSearch))
                return true;

            var ingredients = RecipeBook.IngredientsOf(dish.id);
            if (ingredients != null)
            {
                foreach (var kv in ingredients)
                    if (ContainsSearch(kv.Key, _dishSearch)) return true;
            }
            return false;
        }

        private bool MatchesIngredientFilter(string name)
        {
            if (_ingredientTierFilter > 0 && IngredientCatalog.TierOf(name) != _ingredientTierFilter) return false;
            if (string.IsNullOrWhiteSpace(_ingredientSearch)) return true;
            int tier = IngredientCatalog.TierOf(name);
            int price = IngredientCatalog.PriceOf(name);
            return ContainsSearch(name, _ingredientSearch) ||
                   ContainsSearch($"T{tier}", _ingredientSearch) ||
                   ContainsSearch($"阶级{tier}", _ingredientSearch) ||
                   ContainsSearch($"{price}", _ingredientSearch);
        }

        private bool MatchesRecycleFilter(string name)
        {
            if (_recycleTierFilter > 0 && IngredientCatalog.TierOf(name) != _recycleTierFilter) return false;
            if (string.IsNullOrWhiteSpace(_recycleSearch)) return true;
            int tier = IngredientCatalog.TierOf(name);
            int price = IngredientCatalog.PriceOf(name);
            return ContainsSearch(name, _recycleSearch) ||
                   ContainsSearch($"T{tier}", _recycleSearch) ||
                   ContainsSearch($"阶级{tier}", _recycleSearch) ||
                   ContainsSearch($"{price}", _recycleSearch);
        }

        private static string SecretSpiceLimitText(string ingredient, GameManager gm)
        {
            if (!IngredientCatalog.IsSecretSpice(ingredient) || gm?.P5State?.restaurant_progress == null)
                return "";
            var progress = gm.P5State.restaurant_progress;
            int limit = progress.secret_spice_daily_limit;
            int used = 0;
            var purchases = progress.secret_spice_purchases_today;
            if (purchases != null && purchases.TryGetValue(ingredient, out int count)) used = count;
            return $" 今日:{used}/{limit}";
        }

        private bool HasActiveDishFilter()
        {
            return !string.IsNullOrWhiteSpace(_dishSearch) || _dishTierFilter > 0 || !string.IsNullOrEmpty(_dishTagFilter);
        }

        private bool HasActiveIngredientFilter()
        {
            return !string.IsNullOrWhiteSpace(_ingredientSearch) || _ingredientTierFilter > 0;
        }

        private bool HasActiveRecycleFilter()
        {
            return !string.IsNullOrWhiteSpace(_recycleSearch) || _recycleTierFilter > 0;
        }

        private static bool ContainsSearch(string value, string search)
        {
            return !string.IsNullOrEmpty(value) &&
                   !string.IsNullOrEmpty(search) &&
                   value.IndexOf(search, System.StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool HasTag(string tagsText, string selectedTag)
        {
            foreach (var tag in SplitTags(tagsText))
                if (tag == selectedTag) return true;
            return false;
        }

        private static IEnumerable<string> SplitTags(string tagsText)
        {
            if (string.IsNullOrEmpty(tagsText)) yield break;
            var parts = tagsText.Split('/');
            foreach (var raw in parts)
            {
                var tag = (raw ?? "").Trim();
                if (!string.IsNullOrEmpty(tag)) yield return tag;
            }
        }

        private static int TagIndex(List<string> tags, string selected)
        {
            if (string.IsNullOrEmpty(selected)) return 0;
            for (int i = 0; i < tags.Count; i++)
                if (tags[i] == selected) return i + 1;
            return 0;
        }

        private static string TagDisplayName(string tag)
        {
            switch (tag)
            {
                case "simple": return "基础 simple";
                case "grain": return "主食 grain";
                case "meat": return "肉类 meat";
                case "vegetable": return "蔬菜 vegetable";
                case "fruit": return "水果 fruit";
                case "dairy": return "乳制 dairy";
                case "spicy": return "辛辣 spicy";
                case "seafood": return "海鲜 seafood";
                case "hearty": return "饱腹 hearty";
                case "fresh": return "清爽 fresh";
                case "premium": return "高级 premium";
                default: return tag;
            }
        }

        private void ConfigureGridForCurrentTab()
        {
            var grid = gridContent != null ? gridContent.GetComponent<GridLayoutGroup>() : null;
            if (grid == null) return;
            float currentWidth = grid.cellSize.x > 1f ? grid.cellSize.x : DishCellWidth;
            float width = _tab == 0 ? Mathf.Max(currentWidth, DishCellWidth) : currentWidth;
            float height = _tab == 0 ? DishCellHeight : IngredientCellHeight;
            grid.cellSize = new Vector2(width, height);
            grid.spacing = _tab == 0 ? new Vector2(6f, 6f) : new Vector2(4f, 3f);
            grid.childAlignment = TextAnchor.UpperCenter;
        }

        private void ApplyGridItemSize(GameObject go, float height)
        {
            if (go == null) return;
            var le = go.GetComponent<LayoutElement>() ?? go.AddComponent<LayoutElement>();
            le.minHeight = height;
            le.preferredHeight = height;
        }

        private void MakeEmptyCard(string message)
        {
            var go = DefaultControls.CreatePanel(_res);
            go.transform.SetParent(gridContent, false);
            ApplyGridItemSize(go, _tab == 0 ? DishCellHeight : IngredientCellHeight);
            UiDefaults.StyleCard(go);
            var vlg = go.AddComponent<VerticalLayoutGroup>();
            vlg.padding = new RectOffset(6, 6, 6, 6);
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = true;
            MakeTxt(go.transform, message, 12, _tab == 0 ? 70f : 24f, TextAnchor.MiddleCenter, false);
        }

        // ===== 预购单 =====

        private void UpdatePreorderButton()
        {
            if (preorderButton == null) return;
            long unitCount = PreorderUnitCount();
            long total = PreorderTotalCost();
            var label = preorderButton.GetComponentInChildren<Text>();
            if (label != null)
            {
                label.text = _preorderItems.Count == 0
                    ? "预购单 (0)"
                    : $"预购单 ({_preorderItems.Count}种 / {unitCount}件 / {total}币)";
                label.font = _font;
                label.fontSize = 14;
            }
            UiDefaults.StyleButton(preorderButton, primary: _preorderItems.Count > 0);
        }

        private long PreorderUnitCount()
        {
            long total = 0;
            foreach (var item in _preorderItems) total += item.Value;
            return total;
        }

        private long PreorderTotalCost()
        {
            long total = 0;
            foreach (var item in _preorderItems)
                total += (long)IngredientCatalog.PriceOf(item.Key) * item.Value;
            return total;
        }

        private bool TryAddToPreorder(string key, int qty, bool isDish, out string error)
        {
            error = null;
            if (qty <= 0)
            {
                error = "数量必须大于 0";
                return false;
            }

            var additions = new Dictionary<string, int>();
            if (isDish)
            {
                var ingredients = RecipeBook.IngredientsOf(key);
                if (ingredients == null)
                {
                    error = "菜谱不存在";
                    return false;
                }
                foreach (var item in ingredients) additions[item.Key] = item.Value * qty;
            }
            else
            {
                additions[key] = qty;
            }

            var gm = GameManager.Instance;
            foreach (var item in additions)
            {
                if (IngredientCatalog.PriceOf(item.Key) <= 0 ||
                    (gm != null && !IngredientCatalog.IsUnlocked(item.Key, gm.UnlockedDishTier, gm.SecretSpiceUnlocked)))
                {
                    error = $"{item.Key}当前不可购买";
                    return false;
                }

                int current = _preorderItems.TryGetValue(item.Key, out int value) ? value : 0;
                if ((long)current + item.Value > int.MaxValue)
                {
                    error = $"{item.Key}数量过大";
                    return false;
                }

                if (!IngredientCatalog.IsSecretSpice(item.Key)) continue;
                var progress = gm?.P5State?.restaurant_progress;
                if (progress == null) continue;
                int used = 0;
                var purchases = progress.secret_spice_purchases_today;
                if (purchases != null && purchases.TryGetValue(item.Key, out int count)) used = count;
                if (used + current + item.Value > progress.secret_spice_daily_limit)
                {
                    error = $"{item.Key}超过今日限购";
                    return false;
                }
            }

            foreach (var item in additions)
            {
                int current = _preorderItems.TryGetValue(item.Key, out int value) ? value : 0;
                _preorderItems[item.Key] = current + item.Value;
            }
            UpdatePreorderButton();
            return true;
        }

        private List<string> OrderedPreorderKeys()
        {
            var keys = new List<string>(_preorderItems.Keys);
            keys.Sort((left, right) =>
            {
                int tierCompare = IngredientCatalog.TierOf(left).CompareTo(IngredientCatalog.TierOf(right));
                return tierCompare != 0 ? tierCompare : string.CompareOrdinal(left, right);
            });
            return keys;
        }

        private void ShowPreorderDialog()
        {
            CloseDialog();
            var content = CreateDialogPanel("预购单", 360f, 440f);
            if (_preorderItems.Count == 0)
            {
                MakeTxt(content, "预购单还是空的\n从菜品或食材列表中选择商品加入", 14, 280f);
                var closeRow = CreateHRow(content);
                var closeButton = MakeBtn(closeRow.transform, "关闭");
                closeButton.onClick.AddListener(CloseDialog);
                return;
            }

            long unitCount = PreorderUnitCount();
            long total = PreorderTotalCost();
            int coins = GameManager.Instance != null ? GameManager.Instance.Wallet.coins : 0;
            MakeTxt(content, $"{_preorderItems.Count} 种食材 / {unitCount} 件 / 合计 {total} 币", 14, 28f);

            var list = CreatePreorderScroll(content);
            foreach (var ingredient in OrderedPreorderKeys())
            {
                int qty = _preorderItems[ingredient];
                long subtotal = (long)IngredientCatalog.PriceOf(ingredient) * qty;
                var deleteButton = CreatePreorderRow(list, ingredient, qty, subtotal);
                var captured = ingredient;
                deleteButton.onClick.AddListener(() =>
                {
                    _preorderItems.Remove(captured);
                    UpdatePreorderButton();
                    ShowPreorderDialog();
                });
            }

            string balanceText = total <= coins
                ? $"当前 {coins} 币，购买后剩余 {coins - total} 币"
                : $"当前 {coins} 币，还差 {total - coins} 币";
            MakeTxt(content, balanceText, 13, 26f);

            var actionRow = CreateHRow(content);
            var closeBtn = MakeBtn(actionRow.transform, "关闭");
            var clearBtn = MakeBtn(actionRow.transform, "清空");
            var buyBtn = MakeBtn(actionRow.transform, "一键购买");
            UiDefaults.StyleButton(clearBtn, danger: true);
            UiDefaults.StyleButton(buyBtn, primary: true);
            closeBtn.onClick.AddListener(CloseDialog);
            clearBtn.onClick.AddListener(() =>
            {
                _preorderItems.Clear();
                UpdatePreorderButton();
                ShowPreorderDialog();
            });
            buyBtn.interactable = total > 0 && total <= coins;
            buyBtn.onClick.AddListener(async () =>
            {
                var gm = GameManager.Instance;
                if (gm == null) return;
                buyBtn.interactable = false;
                var order = new Dictionary<string, int>(_preorderItems);
                bool ok = await gm.BuyIngredients(order);
                if (ok)
                {
                    RebuildGrid();
                    ShowPreorderDialog();
                    Toast.Show($"预购单购买成功（-{total}币）");
                    Debug.Log($"[Shop] 预购单购买成功：{order.Count}种 / {unitCount}件 / {total}币");
                }
                else
                {
                    if (buyBtn != null) buyBtn.interactable = true;
                    Toast.Show(ApiClient.Instance != null ? ApiClient.Instance.LastErrorOr("预购单购买失败") : "预购单购买失败");
                }
            });
        }

        // ===== 弹窗：数量选择 =====

        private void ShowQuantityDialog(string key, int price, bool isDish, string displayName = null)
        {
            CloseDialog();
            var gm = GameManager.Instance;
            int coins = gm != null ? gm.Wallet.coins : 0;
            int max = Mathf.Max(1, coins / Mathf.Max(1, price));
            string title = isDish ? $"购买 {displayName} ({price}币/份)" : $"购买 {key} ({price}币/个)";

            var content = CreateDialogPanel(title, 360, 270);
            MakeTxt(content, $"可用 {coins} 币  /  最多 {max} {(isDish ? "份" : "个")}", 14);
            // 输入框
            var inputGo = DefaultControls.CreateInputField(_res);
            inputGo.transform.SetParent(content, false);
            var input = inputGo.GetComponent<InputField>();
            UiDefaults.StyleInputField(input);
            input.contentType = InputField.ContentType.IntegerNumber;
            input.text = "1";
            var it = inputGo.GetComponentInChildren<Text>();
            if (it) { it.font = _font; it.fontSize = 22; }
            if (input.placeholder is Text ph) { ph.text = "输入数量"; ph.font = _font; ph.fontSize = 16; }
            var ile = inputGo.AddComponent<LayoutElement>(); ile.preferredHeight = 40f;
            // 进度条
            var sliderGo = DefaultControls.CreateSlider(_res);
            sliderGo.transform.SetParent(content, false);
            var slider = sliderGo.GetComponent<Slider>();
            UiDefaults.StyleSlider(slider);
            slider.minValue = 1; slider.maxValue = max; slider.wholeNumbers = true; slider.value = 1;
            var sle = sliderGo.AddComponent<LayoutElement>(); sle.preferredHeight = 30f;
            // 合计
            var totalTxt = MakeTxt(content, $"{price}币", 16);

            bool syncing = false;
            input.onValueChanged.AddListener(val =>
            {
                if (syncing) return;
                int q;
                if (!int.TryParse(val, out q) || q < 1)
                { Toast.Show("至少购买 1 个"); syncing = true; input.text = "1"; q = 1; syncing = false; }
                else if (q > max)
                { Toast.Show($"最多买 {max} 个（币不够）"); syncing = true; input.text = max.ToString(); q = max; syncing = false; }
                syncing = true; slider.value = q; syncing = false;
                totalTxt.text = $"{q * price}币";
            });
            slider.onValueChanged.AddListener(v =>
            {
                if (syncing) return;
                int q = Mathf.RoundToInt(v);
                syncing = true; input.text = q.ToString(); syncing = false;
                totalTxt.text = $"{q * price}币";
            });
            // 按钮
            var btnRow = CreateHRow(content);
            var cancelBtn = MakeBtn(btnRow.transform, "取消");
            var preorderBtn = MakeBtn(btnRow.transform, "加入预购单");
            var confirmBtn = MakeBtn(btnRow.transform, "立即购买");
            SetButtonTextSize(cancelBtn, 14);
            SetButtonTextSize(preorderBtn, 14);
            SetButtonTextSize(confirmBtn, 14);
            UiDefaults.StyleButton(preorderBtn, primary: true);
            UiDefaults.StyleButton(confirmBtn, primary: true);
            cancelBtn.onClick.AddListener(CloseDialog);
            preorderBtn.onClick.AddListener(() =>
            {
                int qty = int.TryParse(input.text, out int q) ? Mathf.Clamp(q, 1, max) : 1;
                if (TryAddToPreorder(key, qty, isDish, out string error))
                {
                    string label = isDish ? (displayName ?? key) : key;
                    CloseDialog();
                    Toast.Show(isDish
                        ? $"已将 {qty} 份{label}所需食材加入预购单"
                        : $"已将 {label} ×{qty} 加入预购单");
                }
                else
                {
                    Toast.Show(error ?? "加入预购单失败");
                }
            });
            confirmBtn.onClick.AddListener(() =>
            {
                int qty = int.TryParse(input.text, out int q) ? Mathf.Clamp(q, 1, max) : 1;
                ShowConfirmDialog(key, price, qty, isDish, displayName);
            });
        }

        private void ShowRecycleQuantityDialog(string ingredient, int price, int owned)
        {
            CloseDialog();
            int max = Mathf.Max(1, owned);
            var content = CreateDialogPanel($"回收 {ingredient}", 360f, 250f);
            MakeTxt(content, $"原价 {price}币/个  /  当前持有 {owned} 个", 14);

            var inputGo = DefaultControls.CreateInputField(_res);
            inputGo.transform.SetParent(content, false);
            var input = inputGo.GetComponent<InputField>();
            UiDefaults.StyleInputField(input);
            input.contentType = InputField.ContentType.IntegerNumber;
            input.text = "1";
            var inputText = inputGo.GetComponentInChildren<Text>();
            if (inputText) { inputText.font = _font; inputText.fontSize = 22; }
            if (input.placeholder is Text placeholder) { placeholder.text = "输入数量"; placeholder.font = _font; placeholder.fontSize = 16; }
            inputGo.AddComponent<LayoutElement>().preferredHeight = 40f;

            var sliderGo = DefaultControls.CreateSlider(_res);
            sliderGo.transform.SetParent(content, false);
            var slider = sliderGo.GetComponent<Slider>();
            UiDefaults.StyleSlider(slider);
            slider.minValue = 1;
            slider.maxValue = max;
            slider.wholeNumbers = true;
            slider.value = 1;
            sliderGo.AddComponent<LayoutElement>().preferredHeight = 30f;

            var total = MakeTxt(content, $"可获得 {price} 币", 16);
            bool syncing = false;
            input.onValueChanged.AddListener(value =>
            {
                if (syncing) return;
                int qty;
                if (!int.TryParse(value, out qty) || qty < 1)
                {
                    syncing = true;
                    input.text = "1";
                    qty = 1;
                    syncing = false;
                }
                else if (qty > max)
                {
                    Toast.Show($"最多回收 {max} 个");
                    syncing = true;
                    input.text = max.ToString();
                    qty = max;
                    syncing = false;
                }
                syncing = true;
                slider.value = qty;
                syncing = false;
                total.text = $"可获得 {qty * price} 币";
            });
            slider.onValueChanged.AddListener(value =>
            {
                if (syncing) return;
                int qty = Mathf.RoundToInt(value);
                syncing = true;
                input.text = qty.ToString();
                syncing = false;
                total.text = $"可获得 {qty * price} 币";
            });

            var buttons = CreateHRow(content);
            var cancel = MakeBtn(buttons.transform, "取消");
            var confirm = MakeBtn(buttons.transform, "回收");
            UiDefaults.StyleButton(confirm, primary: true);
            cancel.onClick.AddListener(CloseDialog);
            confirm.onClick.AddListener(() =>
            {
                int qty = int.TryParse(input.text, out int parsed) ? Mathf.Clamp(parsed, 1, max) : 1;
                ShowRecycleConfirmDialog(ingredient, price, qty);
            });
        }

        private void ShowRecycleConfirmDialog(string ingredient, int price, int qty)
        {
            CloseDialog();
            var content = CreateDialogPanel("确认回收", 320f, 190f);
            MakeTxt(content, $"确认回收 {ingredient} ×{qty}？\n将获得 {qty * price} 币", 16);
            var buttons = CreateHRow(content);
            var cancel = MakeBtn(buttons.transform, "取消");
            var confirm = MakeBtn(buttons.transform, "确认回收");
            UiDefaults.StyleButton(confirm, primary: true);
            cancel.onClick.AddListener(CloseDialog);
            confirm.onClick.AddListener(async () =>
            {
                confirm.interactable = false;
                var gm = GameManager.Instance;
                bool ok = gm != null && await gm.SellIngredient(ingredient, qty);
                if (ok)
                    Toast.Show($"已回收 {ingredient} ×{qty}（+{qty * price}币）");
                else
                    Toast.Show(ApiClient.Instance != null ? ApiClient.Instance.LastErrorOr("食材回收失败") : "食材回收失败");
                CloseDialog();
                RebuildGrid();
            });
        }

        // ===== 弹窗：二次确认 =====

        private void ShowConfirmDialog(string key, int price, int qty, bool isDish, string displayName)
        {
            CloseDialog();
            string label = isDish ? (displayName ?? key) : key;
            var content = CreateDialogPanel("确认购买", 300, 180);
            MakeTxt(content, $"确认购买 {qty}{(isDish ? "份" : "个")}×{label}？\n合计 {qty * price} 币", 16);
            var btnRow = CreateHRow(content);
            var cancelBtn = MakeBtn(btnRow.transform, "取消");
            var okBtn = MakeBtn(btnRow.transform, "确认购买");
            UiDefaults.StyleButton(okBtn, primary: true);
            cancelBtn.onClick.AddListener(CloseDialog);
            okBtn.onClick.AddListener(async () =>
            {
                var gm = GameManager.Instance;
                if (gm != null)
                {
                    bool ok = isDish ? await gm.BuyByDish(key, qty) : await gm.BuyIngredient(key, qty);
                    if (ok) { Toast.Show($"购买成功！{label} ×{qty}（-{qty * price}币）"); Debug.Log($"[Shop] 购买 {label}×{qty}"); }
                    else Toast.Show(ApiClient.Instance != null ? ApiClient.Instance.LastErrorOr("购买失败") : "购买失败");
                }
                CloseDialog();
                RebuildGrid();
            });
        }

        private void CloseDialog()
        {
            if (_dialog != null) { Destroy(_dialog); _dialog = null; }
        }

        private void ResetRuntimeState()
        {
            CloseDialog();
            _preorderItems.Clear();
            UpdatePreorderButton();
            RebuildGrid();
        }

        // ===== 运行时 UI 工厂 =====

        private Transform CreateDialogPanel(string title, float w, float h)
        {
            // 全屏拦截层 + 点击吸收（防止冒泡到商店背景 Button）
            _dialog = new GameObject("DialogOverlay", typeof(RectTransform), typeof(Image));
            _dialog.transform.SetParent(transform, false);
            var oRt = _dialog.GetComponent<RectTransform>();
            oRt.anchorMin = Vector2.zero; oRt.anchorMax = Vector2.one;
            oRt.offsetMin = oRt.offsetMax = Vector2.zero;
            UiDefaults.StyleBackdrop(_dialog);
            _dialog.AddComponent<ClickAbsorber>();

            // 居中面板 + 点击吸收
            var panel = DefaultControls.CreatePanel(_res);
            panel.transform.SetParent(_dialog.transform, false);
            UiDefaults.StylePanel(panel);
            var rt = panel.GetComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(w, h);
            rt.anchoredPosition = Vector2.zero;
            panel.AddComponent<ClickAbsorber>();
            var vlg = panel.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 8f; vlg.padding = new RectOffset(12, 12, 12, 12);
            vlg.childControlWidth = true; vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true; vlg.childForceExpandHeight = false;
            MakeTxt(panel.transform, title, 18);
            return panel.transform;
        }

        private Transform CreatePreorderScroll(Transform parent)
        {
            var scrollGo = new GameObject("PreorderScroll", typeof(RectTransform), typeof(Image), typeof(ScrollRect), typeof(LayoutElement));
            scrollGo.transform.SetParent(parent, false);
            scrollGo.GetComponent<Image>().color = UiDefaults.ScrollColor;
            var scrollSize = scrollGo.GetComponent<LayoutElement>();
            scrollSize.minHeight = 210f;
            scrollSize.preferredHeight = 250f;
            scrollSize.flexibleHeight = 1f;

            var scroll = scrollGo.GetComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;

            var viewport = new GameObject("Viewport", typeof(RectTransform), typeof(Image), typeof(Mask));
            viewport.transform.SetParent(scrollGo.transform, false);
            var viewportRect = viewport.GetComponent<RectTransform>();
            viewportRect.anchorMin = Vector2.zero;
            viewportRect.anchorMax = Vector2.one;
            viewportRect.offsetMin = Vector2.zero;
            viewportRect.offsetMax = Vector2.zero;
            viewport.GetComponent<Image>().color = new Color(1f, 1f, 1f, 0.01f);
            viewport.GetComponent<Mask>().showMaskGraphic = false;
            scroll.viewport = viewportRect;

            var content = new GameObject("Items", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter));
            content.transform.SetParent(viewport.transform, false);
            var contentRect = content.GetComponent<RectTransform>();
            contentRect.anchorMin = new Vector2(0f, 1f);
            contentRect.anchorMax = Vector2.one;
            contentRect.pivot = new Vector2(0.5f, 1f);
            contentRect.offsetMin = Vector2.zero;
            contentRect.offsetMax = Vector2.zero;
            var layout = content.GetComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(4, 4, 4, 4);
            layout.spacing = 4f;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            content.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll.content = contentRect;
            return content.transform;
        }

        private Button CreatePreorderRow(Transform parent, string ingredient, int qty, long subtotal)
        {
            var row = DefaultControls.CreatePanel(_res);
            row.transform.SetParent(parent, false);
            UiDefaults.StyleCard(row);
            var rowSize = row.AddComponent<LayoutElement>();
            rowSize.minHeight = 42f;
            rowSize.preferredHeight = 42f;

            var layout = row.AddComponent<HorizontalLayoutGroup>();
            layout.padding = new RectOffset(8, 6, 4, 4);
            layout.spacing = 6f;
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;

            MakeIngredientIcon(row.transform, ingredient, IngredientIconSize);

            var name = MakeTxt(row.transform, $"{ingredient} ×{qty}", 13, 32f, TextAnchor.MiddleLeft, true);
            var nameSize = name.GetComponent<LayoutElement>();
            nameSize.minWidth = 130f;
            nameSize.preferredWidth = 160f;
            nameSize.flexibleWidth = 1f;

            var price = MakeTxt(row.transform, $"{subtotal}币", 12, 32f, TextAnchor.MiddleRight, true);
            var priceSize = price.GetComponent<LayoutElement>();
            priceSize.minWidth = 58f;
            priceSize.preferredWidth = 64f;
            priceSize.flexibleWidth = 0f;

            var deleteButton = MakeBtn(row.transform, "删除");
            var deleteSize = deleteButton.GetComponent<LayoutElement>();
            deleteSize.minWidth = 52f;
            deleteSize.preferredWidth = 52f;
            deleteSize.minHeight = 30f;
            deleteSize.preferredHeight = 30f;
            deleteSize.flexibleWidth = 0f;
            SetButtonTextSize(deleteButton, 13);
            UiDefaults.StyleButton(deleteButton, danger: true);
            return deleteButton;
        }

        private void AddIngredientButtonIcon(GameObject buttonObject, string ingredient)
        {
            if (buttonObject == null) return;

            var iconObject = new GameObject("IngredientIcon", typeof(RectTransform), typeof(Image));
            iconObject.transform.SetParent(buttonObject.transform, false);
            var icon = iconObject.GetComponent<Image>();
            icon.sprite = IngredientIconCatalog.Get(ingredient);
            icon.enabled = icon.sprite != null;
            icon.preserveAspect = true;
            icon.raycastTarget = false;

            var iconRect = iconObject.GetComponent<RectTransform>();
            iconRect.anchorMin = new Vector2(0f, 0.5f);
            iconRect.anchorMax = new Vector2(0f, 0.5f);
            iconRect.pivot = new Vector2(0.5f, 0.5f);
            iconRect.sizeDelta = new Vector2(IngredientIconSize, IngredientIconSize);
            iconRect.anchoredPosition = new Vector2(6f + IngredientIconSize * 0.5f, 0f);

            var label = buttonObject.GetComponentInChildren<Text>();
            var labelRect = label != null ? label.rectTransform : null;
            if (labelRect != null)
            {
                label.resizeTextForBestFit = true;
                label.resizeTextMinSize = 9;
                label.resizeTextMaxSize = label.fontSize;
                var offset = labelRect.offsetMin;
                offset.x = Mathf.Max(offset.x, 10f + IngredientIconSize);
                labelRect.offsetMin = offset;
            }
        }

        private static Image MakeIngredientIcon(Transform parent, string ingredient, float size)
        {
            var iconObject = new GameObject("IngredientIcon", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            iconObject.transform.SetParent(parent, false);
            var icon = iconObject.GetComponent<Image>();
            icon.sprite = IngredientIconCatalog.Get(ingredient);
            icon.enabled = icon.sprite != null;
            icon.preserveAspect = true;
            icon.raycastTarget = false;

            var layout = iconObject.GetComponent<LayoutElement>();
            layout.minWidth = size;
            layout.preferredWidth = size;
            layout.flexibleWidth = 0f;
            layout.minHeight = size;
            layout.preferredHeight = size;
            layout.flexibleHeight = 0f;
            return icon;
        }

        private GameObject CreateHRow(Transform parent)
        {
            var go = new GameObject("Row", typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var hlg = go.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 6f; hlg.childControlWidth = true; hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true; hlg.childForceExpandHeight = false;
            hlg.childAlignment = TextAnchor.MiddleCenter;
            return go;
        }

        private Button MakeBtn(Transform parent, string label)
        {
            var go = DefaultControls.CreateButton(_res);
            go.transform.SetParent(parent, false);
            var button = go.GetComponent<Button>();
            UiDefaults.StyleButton(button);
            var t = go.GetComponentInChildren<Text>();
            if (t) { t.text = label; t.font = _font; t.fontSize = 16; }
            var le = go.AddComponent<LayoutElement>(); le.preferredHeight = 34f;
            return button;
        }

        private void SetButtonTextSize(Button button, int size)
        {
            if (button == null) return;
            var text = button.GetComponentInChildren<Text>();
            if (text != null) text.fontSize = size;
        }

        private Text MakeTxt(Transform parent, string s, int size = 16, float preferredHeight = -1f, TextAnchor alignment = TextAnchor.MiddleCenter, bool truncate = false)
        {
            var go = new GameObject("t", typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var t = go.GetComponent<Text>();
            t.text = s; t.font = _font; t.fontSize = size; t.alignment = alignment;
            t.color = ItemTextColor;
            t.raycastTarget = false; t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = truncate ? VerticalWrapMode.Truncate : VerticalWrapMode.Overflow;
            var le = go.AddComponent<LayoutElement>(); le.preferredHeight = preferredHeight > 0f ? preferredHeight : size + 8f;
            return t;
        }
    }
}
