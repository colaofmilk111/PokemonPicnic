using System;
using PokemonPicnic.Core;
using PokemonPicnic.Online;
using UnityEngine;
using UnityEngine.UI;

namespace PokemonPicnic.UI
{
    public class SaveSlotPanel : MonoBehaviour
    {
        private const int UnlockRequirement = 146;
        private AuthUI _authUi;
        private Transform _slotContainer;
        private Text _title;
        private Text _status;
        private Button _createButton;
        private Button _closeButton;
        private Button _topBarButton;
        private SaveSlotSummaryDto[] _slots = Array.Empty<SaveSlotSummaryDto>();
        private bool _selectionMode;
        private bool _busy;
        private int _confirmDeleteId;

        public static SaveSlotPanel Ensure(Transform canvas, AuthUI authUi)
        {
            var existing = FindObjectOfType<SaveSlotPanel>(true);
            if (existing != null)
            {
                existing._authUi = authUi ?? existing._authUi;
                return existing;
            }

            var root = new GameObject("SaveSlotPanel", typeof(RectTransform), typeof(Image), typeof(Button));
            root.transform.SetParent(canvas, false);
            Stretch(root.GetComponent<RectTransform>());
            root.GetComponent<Image>().color = UiDefaults.BackdropColor;
            var panel = root.AddComponent<SaveSlotPanel>();
            panel._authUi = authUi;
            panel.Build();
            root.SetActive(false);
            return panel;
        }

        public void AttachTopBarButton(Button button)
        {
            _topBarButton = button;
            RefreshTopBarLabel();
        }

        public void SetTopBarVisible(bool visible)
        {
            if (_topBarButton != null) _topBarButton.gameObject.SetActive(visible);
        }

        public void SetKnownSlots(SaveSlotSummaryDto[] slots)
        {
            _slots = slots ?? Array.Empty<SaveSlotSummaryDto>();
            RefreshTopBarLabel();
        }

        public async void OpenManagement()
        {
            var api = ApiClient.Instance;
            if (api == null || !api.HasAccountToken)
            {
                Toast.Show("当前登录缺少账号凭证，请退出后重新登录再管理存档");
                return;
            }
            _selectionMode = false;
            _confirmDeleteId = 0;
            transform.SetAsLastSibling();
            gameObject.SetActive(true);
            SetStatus("正在读取存档…");
            var result = await api.GetSaveSlotsAsync();
            if (result == null)
            {
                SetStatus(api.LastErrorOr("读取存档失败"));
                return;
            }
            SetKnownSlots(result.save_slots);
            Render();
        }

        public void OpenSelection(SaveSlotSummaryDto[] slots)
        {
            _selectionMode = true;
            _confirmDeleteId = 0;
            SetKnownSlots(slots);
            transform.SetAsLastSibling();
            gameObject.SetActive(true);
            Render();
        }

        public void HidePanel()
        {
            _busy = false;
            _confirmDeleteId = 0;
            gameObject.SetActive(false);
        }

        private void Build()
        {
            var backdrop = GetComponent<Button>();
            backdrop.transition = Selectable.Transition.None;
            backdrop.onClick.AddListener(() =>
            {
                if (!_selectionMode && !_busy) HidePanel();
            });

            var resources = UiDefaults.CreateDefaultControlsResources();
            var inner = DefaultControls.CreatePanel(resources);
            inner.name = "SaveSlotInner";
            inner.transform.SetParent(transform, false);
            var innerRect = inner.GetComponent<RectTransform>();
            innerRect.anchorMin = innerRect.anchorMax = new Vector2(0.5f, 0.5f);
            innerRect.pivot = new Vector2(0.5f, 0.5f);
            innerRect.sizeDelta = new Vector2(660f, 540f);
            UiDefaults.StylePanel(inner);
            inner.AddComponent<ClickAbsorber>();
            var layout = inner.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(18, 18, 16, 16);
            layout.spacing = 10f;
            layout.childAlignment = TextAnchor.UpperCenter;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            _title = MakeText(inner.transform, "存档", 24, 38f, TextAnchor.MiddleCenter);
            _status = MakeText(inner.transform, "", 14, 30f, TextAnchor.MiddleCenter, true);

            var slots = new GameObject("Slots", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement));
            slots.transform.SetParent(inner.transform, false);
            var slotsLayout = slots.GetComponent<VerticalLayoutGroup>();
            slotsLayout.spacing = 8f;
            slotsLayout.childControlWidth = true;
            slotsLayout.childControlHeight = true;
            slotsLayout.childForceExpandWidth = true;
            slotsLayout.childForceExpandHeight = false;
            var slotsSize = slots.GetComponent<LayoutElement>();
            slotsSize.preferredHeight = 350f;
            slotsSize.flexibleHeight = 1f;
            _slotContainer = slots.transform;

            var footer = MakeRow(inner.transform, 42f);
            _createButton = MakeButton(footer.transform, "创建新存档", primary: true);
            _createButton.onClick.AddListener(CreateSlot);
            _closeButton = MakeButton(footer.transform, "关闭");
            _closeButton.onClick.AddListener(CloseOrReturn);
        }

        private void Render()
        {
            if (_slotContainer == null) return;
            for (int i = _slotContainer.childCount - 1; i >= 0; i--)
            {
                _slotContainer.GetChild(i).gameObject.SetActive(false);
                Destroy(_slotContainer.GetChild(i).gameObject);
            }

            bool canManage = CanManageNow(out string blockedReason);
            _title.text = _selectionMode ? "选择存档" : "存档管理";
            _closeButton.GetComponentInChildren<Text>().text = _selectionMode ? "返回登录" : "关闭";
            foreach (var slot in _slots) CreateSlotCard(slot, canManage);

            bool unlocked = false;
            foreach (var slot in _slots)
                unlocked |= slot.pokedex_count >= UnlockRequirement;
            _createButton.gameObject.SetActive(!_selectionMode);
            _createButton.interactable = !_busy && canManage && _slots.Length < 2 && unlocked;
            var createLabel = _createButton.GetComponentInChildren<Text>();
            if (createLabel != null)
            {
                if (_slots.Length >= 2) createLabel.text = "已达两个存档上限";
                else if (!unlocked) createLabel.text = $"图鉴 {UnlockRequirement} 后解锁副档";
                else createLabel.text = "创建新存档";
            }
            SetStatus(canManage ? "" : blockedReason);
            RefreshTopBarLabel();
        }

        private void CreateSlotCard(SaveSlotSummaryDto slot, bool canManage)
        {
            var card = new GameObject($"Slot{slot.slot_index}", typeof(RectTransform), typeof(Image), typeof(VerticalLayoutGroup), typeof(LayoutElement));
            card.transform.SetParent(_slotContainer, false);
            UiDefaults.StyleCard(card, slot.slot_index % 2 == 0);
            var size = card.GetComponent<LayoutElement>();
            size.minHeight = 142f;
            size.preferredHeight = 142f;
            var layout = card.GetComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(12, 12, 8, 8);
            layout.spacing = 5f;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            string main = slot.is_main ? "  [主档]" : "";
            MakeText(card.transform, $"{slot.slot_name}{main}", 18, 28f, TextAnchor.MiddleLeft);
            string updated = slot.updated_at == default
                ? "--"
                : slot.updated_at.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
            MakeText(
                card.transform,
                $"图鉴 {slot.pokedex_count}  |  餐厅 Lv.{slot.restaurant_level}  |  {slot.coins} 金币  |  第 {slot.game_day} 天\n更新于 {updated}",
                13,
                48f,
                TextAnchor.MiddleLeft,
                true);

            var row = MakeRow(card.transform, 36f);
            int currentId = GameManager.Instance != null ? GameManager.Instance.CurrentPlayerId : 0;
            var enter = MakeButton(row.transform, currentId == slot.id ? "当前存档" : "进入", primary: currentId != slot.id);
            enter.interactable = !_busy && canManage && currentId != slot.id;
            enter.onClick.AddListener(() => EnterSlot(slot));

            if (!_selectionMode && !slot.is_main)
            {
                var setMain = MakeButton(row.transform, "设为主档");
                setMain.interactable = !_busy && canManage && slot.pokedex_count >= UnlockRequirement;
                setMain.onClick.AddListener(() => SetMain(slot));

                bool confirming = _confirmDeleteId == slot.id;
                var delete = MakeButton(row.transform, confirming ? "确认删除" : "删除", danger: true);
                delete.interactable = !_busy && canManage && currentId != slot.id;
                delete.onClick.AddListener(() => DeleteSlot(slot));
            }
        }

        private async void EnterSlot(SaveSlotSummaryDto slot)
        {
            if (_busy) return;
            if (!CanManageNow(out string reason))
            {
                if (!string.IsNullOrEmpty(reason)) Toast.Show(reason);
                return;
            }

            var api = ApiClient.Instance;
            var gm = GameManager.Instance;
            if (api == null || !api.HasAccountToken)
            {
                Toast.Show("请重新登录后选择存档");
                return;
            }

            _busy = true;
            Render();
            SetStatus("正在切换存档…");
            if (gm != null && gm.CurrentPlayerId > 0)
            {
                bool flushed = await gm.FlushBeforeLeavingGame();
                if (!flushed)
                {
                    _busy = false;
                    Render();
                    SetStatus("营业数据仍在同步，暂时不能切换存档");
                    return;
                }
            }

            var result = await api.SelectSaveSlotAsync(slot.id);
            if (result == null)
            {
                _busy = false;
                Render();
                SetStatus(api.LastErrorOr("切换存档失败"));
                return;
            }

            gm?.ResetLocalState();
            api.SetSelectedSaveTokens(result.access_token, result.account_token);
            gm?.ApplyRemoteState(result);
            SetKnownSlots(result.save_slots);
            _busy = false;
            HidePanel();
            if (_selectionMode)
                _authUi?.CompleteSaveSlotSelection(result, true);
            Toast.Show($"已进入 {slot.slot_name}");
        }

        private async void CreateSlot()
        {
            if (_busy) return;
            if (!CanManageNow(out string reason))
            {
                if (!string.IsNullOrEmpty(reason)) Toast.Show(reason);
                return;
            }
            _busy = true;
            Render();
            SetStatus("正在创建新存档…");
            var result = await ApiClient.Instance.CreateSaveSlotAsync();
            _busy = false;
            if (result == null)
            {
                Render();
                SetStatus(ApiClient.Instance.LastErrorOr("创建存档失败"));
                return;
            }
            SetKnownSlots(result.save_slots);
            Render();
            Toast.Show("新存档已创建");
        }

        private async void SetMain(SaveSlotSummaryDto slot)
        {
            if (_busy) return;
            if (!CanManageNow(out string reason))
            {
                if (!string.IsNullOrEmpty(reason)) Toast.Show(reason);
                return;
            }
            _busy = true;
            Render();
            var result = await ApiClient.Instance.SetMainSaveSlotAsync(slot.id);
            _busy = false;
            if (result == null)
            {
                Render();
                SetStatus(ApiClient.Instance.LastErrorOr("设置主档失败"));
                return;
            }
            SetKnownSlots(result.save_slots);
            Render();
            Toast.Show($"{slot.slot_name} 已设为主档");
        }

        private async void DeleteSlot(SaveSlotSummaryDto slot)
        {
            if (_confirmDeleteId != slot.id)
            {
                _confirmDeleteId = slot.id;
                Render();
                SetStatus($"再次点击“确认删除”将软删除 {slot.slot_name}");
                return;
            }
            if (_busy) return;
            if (!CanManageNow(out string reason))
            {
                if (!string.IsNullOrEmpty(reason)) Toast.Show(reason);
                return;
            }
            _busy = true;
            var result = await ApiClient.Instance.DeleteSaveSlotAsync(slot.id);
            _busy = false;
            _confirmDeleteId = 0;
            if (result == null)
            {
                Render();
                SetStatus(ApiClient.Instance.LastErrorOr("删除存档失败"));
                return;
            }
            SetKnownSlots(result.save_slots);
            Render();
            Toast.Show($"{slot.slot_name} 已删除");
        }

        private bool CanManageNow(out string reason)
        {
            reason = "";
            var gm = GameManager.Instance;
            if (gm == null) return true;
            if (gm.IsBusinessBatchActive || !gm.CanEditRoster)
            {
                reason = "营业期间不能选择或管理存档";
                return false;
            }
            return true;
        }

        private void CloseOrReturn()
        {
            if (_busy) return;
            if (!_selectionMode)
            {
                HidePanel();
                return;
            }
            ApiClient.Instance?.Logout();
            HidePanel();
            _authUi?.ReturnToLogin("请选择账号重新登录");
        }

        private void RefreshTopBarLabel()
        {
            if (_topBarButton == null) return;
            string label = "存档";
            int currentId = GameManager.Instance != null ? GameManager.Instance.CurrentPlayerId : 0;
            foreach (var slot in _slots)
            {
                if (slot.id == currentId)
                {
                    label = slot.slot_name;
                    break;
                }
            }
            var text = _topBarButton.GetComponentInChildren<Text>();
            if (text != null) text.text = label;
        }

        private void SetStatus(string value)
        {
            if (_status != null) _status.text = value ?? "";
        }

        private static GameObject MakeRow(Transform parent, float height)
        {
            var row = new GameObject("Actions", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
            row.transform.SetParent(parent, false);
            var layout = row.GetComponent<HorizontalLayoutGroup>();
            layout.spacing = 8f;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = true;
            row.GetComponent<LayoutElement>().preferredHeight = height;
            return row;
        }

        private static Button MakeButton(Transform parent, string label, bool primary = false, bool danger = false)
        {
            var go = DefaultControls.CreateButton(UiDefaults.CreateDefaultControlsResources());
            go.transform.SetParent(parent, false);
            var text = go.GetComponentInChildren<Text>();
            if (text != null)
            {
                text.text = label;
                text.font = UiDefaults.GetDefaultFont();
                text.fontSize = 14;
            }
            var button = go.GetComponent<Button>();
            UiDefaults.StyleButton(button, primary: primary, danger: danger);
            return button;
        }

        private static Text MakeText(
            Transform parent,
            string value,
            int fontSize,
            float height,
            TextAnchor alignment,
            bool secondary = false)
        {
            var go = new GameObject("Text", typeof(RectTransform), typeof(Text), typeof(LayoutElement));
            go.transform.SetParent(parent, false);
            var text = go.GetComponent<Text>();
            text.text = value;
            text.font = UiDefaults.GetDefaultFont();
            text.fontSize = fontSize;
            text.alignment = alignment;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Truncate;
            UiDefaults.StyleText(text, secondary: secondary);
            go.GetComponent<LayoutElement>().preferredHeight = height;
            return text;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }
    }
}
