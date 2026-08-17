using PokemonPicnic.Core;
using PokemonPicnic.Online;
using UnityEngine;
using UnityEngine.UI;

namespace PokemonPicnic.UI
{
    /// <summary>
    /// 右上角「退出登录」按钮控制器（独立于 AuthUI 根对象，登录后常驻）。
    /// 点击：清除本地 token、重置 GameManager 本地状态、重新显示登录界面。
    /// </summary>
    public class LogoutController : MonoBehaviour
    {
        [Tooltip("登录界面根对象（AuthUI 所在对象），登出后重新显示它")]
        public GameObject authUiRoot;
        public Button logoutButton;
        private SaveSlotPanel _saveSlotPanel;

        private void Start()
        {
            if (logoutButton != null)
                logoutButton.onClick.AddListener(OnLogout);
            EnsureSaveSlotButton();
        }

        private void EnsureSaveSlotButton()
        {
            var canvas = GetComponentInParent<Canvas>();
            if (canvas == null) return;
            var auth = authUiRoot != null ? authUiRoot.GetComponent<AuthUI>() : null;
            _saveSlotPanel = SaveSlotPanel.Ensure(canvas.transform, auth);

            var existing = canvas.transform.Find("SaveSlotTopBarButton");
            var go = existing != null
                ? existing.gameObject
                : DefaultControls.CreateButton(UiDefaults.CreateDefaultControlsResources());
            go.name = "SaveSlotTopBarButton";
            go.transform.SetParent(canvas.transform, false);
            var rect = go.GetComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(1f, 1f);
            rect.anchoredPosition = new Vector2(-200f, -20f);
            rect.sizeDelta = new Vector2(160f, 50f);
            var text = go.GetComponentInChildren<Text>();
            if (text != null)
            {
                text.text = "存档";
                text.font = UiDefaults.GetDefaultFont();
                text.fontSize = 18;
            }
            var button = go.GetComponent<Button>();
            button.onClick.RemoveAllListeners();
            button.onClick.AddListener(_saveSlotPanel.OpenManagement);
            UiDefaults.StyleButton(button);
            _saveSlotPanel.AttachTopBarButton(button);
        }

        public async void OnLogout()
        {
            if (logoutButton != null) logoutButton.interactable = false;
            if (GameManager.Instance != null)
            {
                bool flushed = await GameManager.Instance.FlushBeforeLeavingGame();
                if (!flushed)
                {
                    Toast.Show("营业数据仍在同步，请稍后再退出");
                    if (logoutButton != null) logoutButton.interactable = true;
                    return;
                }
            }
            ApiClient.Instance?.Logout();
            _saveSlotPanel?.HidePanel();
            if (GameManager.Instance != null) GameManager.Instance.ResetLocalState();
            if (authUiRoot != null)
            {
                authUiRoot.SetActive(true);
                var auth = authUiRoot.GetComponent<AuthUI>();
                if (auth != null) auth.ReturnToLogin();
            }
            // 通知流程状态机：回到登录界面（隐藏游戏内容）
            if (GameFlow.Instance != null) GameFlow.Instance.ExitToAuth();
            if (logoutButton != null) logoutButton.interactable = true;
        }
    }
}
