using System;
using System.Collections;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using PokemonPicnic.Core;
using PokemonPicnic.Online;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace PokemonPicnic.UI
{
    /// <summary>
    /// 登录 / 注册 / 找回密码 界面控制器。
    /// 三个面板（loginPanel / registerPanel / forgotPanel）相互切换，
    /// 调用 ApiClient 完成发码→验证→注册/登录/重置；成功后触发 OnAuthenticated。
    /// 使用 legacy UI（UnityEngine.UI.InputField / Text / Button），无需 TextMeshPro。
    /// 字段需在 Inspector 中把对应的 UI 元素拖进来（见 docs/unity-auth-ui.md）。
    /// </summary>
    public class AuthUI : MonoBehaviour
    {
        [Header("面板")]
        public GameObject loginPanel;
        public GameObject registerPanel;
        public GameObject forgotPanel;

        [Header("登录")]
        public InputField loginUserField;
        public InputField loginPasswordField;
        public Button loginButton;
        public Button goToRegisterButton;  // 去注册
        public Button goToForgotButton;    // 忘记密码

        [Header("注册")]
        public InputField regUserField;
        public InputField regEmailField;
        public InputField regPasswordField;
        public InputField regCodeField;
        public Button sendCodeRegisterButton;  // 发送注册验证码
        public Button registerButton;
        public Button backFromRegisterButton;

        [Header("找回密码")]
        public InputField forgotEmailField;
        public InputField forgotCodeField;
        public InputField forgotNewPasswordField;
        public Button sendCodeForgotButton;    // 发送重置验证码
        public Button resetPasswordButton;
        public Button backFromForgotButton;

        [Header("状态/事件")]
        public Text statusText;
        [Tooltip("发送验证码后的按钮冷却秒数，需与后端 .env 的 CODE_SEND_COOLDOWN_SECONDS 一致")]
        public float codeCooldownSeconds = 60f;
        [Tooltip("登录/注册成功后触发（可用于隐藏登录界面、加载主场景）")]
        public UnityEvent OnAuthenticated;

        [Header("游戏内 UI（可选）")]
        [Tooltip("右上角顶栏（含「退出登录」按钮）：登录后显示、登出后隐藏。由 AuthUIBuilder 自动接线。")]
        public GameObject topBar;

        private ApiClient _apiClient;
        private SaveSlotPanel _saveSlotPanel;

        private async void Start()
        {
            WireButtons();
            Show(loginPanel);

            // 已有有效 token 则自动登录，直接进入
            if (ApiClient.Instance != null && ApiClient.Instance.IsLoggedIn)
            {
                await BootstrapAuthenticated();
            }
            else if (ApiClient.Instance != null && ApiClient.Instance.HasAccountToken)
            {
                await BootstrapSaveSlotSelection();
            }
        }

#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")]
        private static extern void PP_StartCaptcha(string verifyUrl, string gameObjectName, string callbackMethod);
#endif

        private TaskCompletionSource<string> _captchaWebResult;

        private void Awake()
        {
            _apiClient = ApiClient.Instance;
            if (_apiClient != null)
                _apiClient.AuthenticationInvalidated += HandleAuthenticationInvalidated;

            var background = GetComponent<Image>();
            if (background == null) background = gameObject.AddComponent<Image>();
            background.color = UiDefaults.AppBackgroundColor;
            background.raycastTarget = false;
            if (loginPanel != null) UiDefaults.StylePanel(loginPanel);
            if (registerPanel != null) UiDefaults.StylePanel(registerPanel);
            if (forgotPanel != null) UiDefaults.StylePanel(forgotPanel);
            UiDefaults.ApplyThemeToHierarchy(transform);
            UiDefaults.StyleButton(loginButton, primary: true);
            UiDefaults.StyleButton(registerButton, primary: true);
            UiDefaults.StyleButton(resetPasswordButton, primary: true);
            if (topBar != null) UiDefaults.ApplyThemeToHierarchy(topBar.transform);
            UiDefaults.StyleText(statusText, secondary: true);
            var canvas = GetComponentInParent<Canvas>();
            if (canvas != null) _saveSlotPanel = SaveSlotPanel.Ensure(canvas.transform, this);
        }

        private void OnDestroy()
        {
            if (_apiClient != null)
                _apiClient.AuthenticationInvalidated -= HandleAuthenticationInvalidated;
        }

        private void HandleAuthenticationInvalidated(string message)
        {
            if (GameManager.Instance != null) GameManager.Instance.ResetLocalState();
            gameObject.SetActive(true);
            ReturnToLogin(string.IsNullOrEmpty(message) ? "登录已失效，请重新登录" : message);
            if (GameFlow.Instance != null) GameFlow.Instance.ExitToAuth();
        }

        private void WireButtons()
        {
            if (loginButton) loginButton.onClick.AddListener(async () => await DoLogin());
            if (registerButton) registerButton.onClick.AddListener(async () => await DoRegister());
            if (sendCodeRegisterButton)
                sendCodeRegisterButton.onClick.AddListener(async () => await DoSendCode(regEmailField, "register", sendCodeRegisterButton));
            if (resetPasswordButton) resetPasswordButton.onClick.AddListener(async () => await DoReset());
            if (sendCodeForgotButton)
                sendCodeForgotButton.onClick.AddListener(async () => await DoSendCode(forgotEmailField, "reset", sendCodeForgotButton));
            if (goToRegisterButton) goToRegisterButton.onClick.AddListener(() => Show(registerPanel));
            if (goToForgotButton) goToForgotButton.onClick.AddListener(() => Show(forgotPanel));
            if (backFromRegisterButton) backFromRegisterButton.onClick.AddListener(() => Show(loginPanel));
            if (backFromForgotButton) backFromForgotButton.onClick.AddListener(() => Show(loginPanel));
        }

        private async Task BootstrapAuthenticated()
        {
            var me = await ApiClient.Instance.GetMeAsync();
            if (me != null)
            {
                OnAuthOk(me);
                return;
            }
            // token 失效：清掉并回到登录
            string detail = ApiClient.Instance.LastErrorDetail;
            ApiClient.Instance.Logout();
            Show(loginPanel);
            SetStatus(string.IsNullOrEmpty(detail) ? "登录已过期，请重新登录" : detail);
        }

        private async Task BootstrapSaveSlotSelection()
        {
            var result = await ApiClient.Instance.GetSaveSlotsAsync();
            if (result?.save_slots != null && result.save_slots.Length > 0)
            {
                _saveSlotPanel?.OpenSelection(result.save_slots);
                SetStatus("请选择要进入的存档");
                return;
            }
            string detail = ApiClient.Instance.LastErrorDetail;
            ApiClient.Instance.Logout();
            Show(loginPanel);
            SetStatus(string.IsNullOrEmpty(detail) ? "登录已过期，请重新登录" : detail);
        }

        private void Show(GameObject panel)
        {
            if (loginPanel) loginPanel.SetActive(panel == loginPanel);
            if (registerPanel) registerPanel.SetActive(panel == registerPanel);
            if (forgotPanel) forgotPanel.SetActive(panel == forgotPanel);
            SetStatus("");
        }

        private void SetStatus(string msg)
        {
            if (statusText) statusText.text = msg;
        }

        private void ClearRegisterForm()
        {
            if (regUserField) regUserField.text = "";
            if (regEmailField) regEmailField.text = "";
            if (regPasswordField) regPasswordField.text = "";
            if (regCodeField) regCodeField.text = "";
        }

        /// <summary>拼接失败提示：带上后端返回的具体原因（如「用户名已被占用」）。</summary>
        private static string FailMessage(string prefix)
        {
            var d = ApiClient.Instance != null ? ApiClient.Instance.LastErrorDetail : "";
            return string.IsNullOrEmpty(d) ? prefix : $"{prefix}：{d}";
        }

        private static bool IsValidEmail(string s) =>
            !string.IsNullOrEmpty(s) && Regex.IsMatch(s, @"^[^@\s]+@[^@\s]+\.[^@\s]+$");

        // ===== 发送验证码 =====
        public async Task DoSendCode(InputField emailField, string purpose, Button button)
        {
            string email = emailField != null ? emailField.text.Trim() : "";
            if (purpose == "reset")
            {
                if (string.IsNullOrEmpty(email)) { SetStatus("请输入用户名或邮箱"); return; }
            }
            else if (!IsValidEmail(email)) { SetStatus("请输入正确的邮箱"); return; }

            // register 时一并带上用户名，让后端提前校验唯一（不通过就不发码、不发邮件）
            string username = null;
            if (purpose == "register")
            {
                username = regUserField != null ? regUserField.text.Trim() : "";
                if (username.Length < 3) { SetStatus("用户名至少 3 位"); return; }
            }
            else if (!IsValidEmail(email))
            {
                username = email;
                email = null;
            }

            string riskTicket = await RequestRiskTicket(purpose, email, username);
            if (riskTicket == null) return;

            SetStatus(purpose == "reset" && email == null ? $"正在发送验证码到账号 {username} 绑定邮箱 …" : $"正在发送验证码到 {email} …");
            var r = await ApiClient.Instance.SendCodeAsync(email, purpose, username, string.IsNullOrEmpty(riskTicket) ? null : riskTicket);
            if (r == null) { SetStatus(FailMessage("发送失败")); return; }

            SetStatus(string.IsNullOrEmpty(r.detail) ? "验证码已发送" : r.detail);
            // dev 模式：后端会把验证码带回，直接显示便于联调
            if (!string.IsNullOrEmpty(r.dev_code))
                SetStatus($"[DEV] 验证码：{r.dev_code}");

            StartCoroutine(Cooldown(button, codeCooldownSeconds));
        }

        private async Task<string> RequestRiskTicket(string purpose, string email, string username)
        {
            var api = ApiClient.Instance;
            if (api == null) { SetStatus("网络组件未初始化"); return null; }
            SetStatus("正在初始化安全验证…");
            var session = await api.CreateCaptchaSessionAsync(email, purpose, username);
            if (session == null) { SetStatus(FailMessage("安全验证初始化失败")); return null; }
            if (!session.enabled) return "";
            if (string.IsNullOrEmpty(session.session_id) || string.IsNullOrEmpty(session.verify_url))
            {
                SetStatus("安全验证配置不完整");
                return null;
            }

            int timeoutMs = Mathf.Max(30, session.expires_in_seconds) * 1000;
#if UNITY_WEBGL && !UNITY_EDITOR
            SetStatus("请完成安全验证…");
            _captchaWebResult = new TaskCompletionSource<string>();
            PP_StartCaptcha(session.verify_url, gameObject.name, nameof(OnCaptchaWebResult));
            var completed = await Task.WhenAny(_captchaWebResult.Task, Task.Delay(timeoutMs));
            if (completed != _captchaWebResult.Task)
            {
                SetStatus("安全验证超时，请重试");
                _captchaWebResult = null;
                return null;
            }
            string ticket = _captchaWebResult.Task.Result;
            _captchaWebResult = null;
            if (string.IsNullOrEmpty(ticket))
            {
                SetStatus("请先完成安全验证");
                return null;
            }
            return ticket;
#else
            SetStatus("已打开浏览器，请完成安全验证…");
            Application.OpenURL(session.verify_url);
            DateTime deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
            while (DateTime.UtcNow < deadline)
            {
                await Task.Delay(1000);
                var status = await api.GetCaptchaSessionStatusAsync(session.session_id);
                if (status == null) continue;
                if (status.status == "verified" && !string.IsNullOrEmpty(status.risk_ticket))
                    return status.risk_ticket;
                if (status.status == "expired")
                {
                    SetStatus("安全验证已过期，请重试");
                    return null;
                }
                if (status.status == "mismatch")
                {
                    SetStatus("安全验证环境不匹配，请重试");
                    return null;
                }
            }
            SetStatus("安全验证超时，请重试");
            return null;
#endif
        }

        public void OnCaptchaWebResult(string riskTicket)
        {
            _captchaWebResult?.TrySetResult(riskTicket);
        }

        // ===== 注册 =====
        public async Task DoRegister()
        {
            string u = regUserField.text.Trim();
            string e = regEmailField.text.Trim();
            string p = regPasswordField.text;
            string c = regCodeField.text.Trim();
            if (u.Length < 3) { SetStatus("用户名至少 3 位"); return; }
            if (!IsValidEmail(e)) { SetStatus("请输入正确的邮箱"); return; }
            if (p.Length < 6) { SetStatus("密码至少 6 位"); return; }
            if (c.Length != 6) { SetStatus("请输入 6 位验证码"); return; }

            SetStatus("注册中…");
            var t = await ApiClient.Instance.RegisterAsync(u, e, p, c);
            if (t == null) { SetStatus(FailMessage("注册失败")); return; }

            // 注册成功：清掉注册时自动写入的 token，回到登录页让玩家自己登录（不自动进游戏）
            ApiClient.Instance.Logout();
            ClearRegisterForm();
            Show(loginPanel);
            if (loginUserField) loginUserField.text = u; // 预填用户名
            SetStatus($"注册成功！请用 {u} 登录");
        }

        // ===== 登录 =====
        public async Task DoLogin()
        {
            string u = loginUserField.text.Trim();
            string p = loginPasswordField.text;
            if (u.Length < 3 || p.Length < 6) { SetStatus("请输入用户名/邮箱和密码"); return; }

            SetStatus("登录中…");
            var t = await ApiClient.Instance.LoginAsync(u, p);
            if (t == null && NeedsLoginRiskVerification())
            {
                string riskTicket = await RequestRiskTicket("login", null, u);
                if (riskTicket == null) return;
                SetStatus("登录中…");
                t = await ApiClient.Instance.LoginAsync(u, p, riskTicket);
            }
            if (t == null) { SetStatus(FailMessage("登录失败")); return; }
            if (t.requires_slot_selection)
            {
                SetStatus("请选择要进入的存档");
                _saveSlotPanel?.OpenSelection(t.save_slots);
                return;
            }
            SetStatus($"欢迎回来，{t.username}！");
            OnAuthOk(t);
        }

        private static bool NeedsLoginRiskVerification()
        {
            var api = ApiClient.Instance;
            if (api == null) return false;
            if (api.LastStatusCode == 428) return true;
            return !string.IsNullOrEmpty(api.LastErrorDetail) && api.LastErrorDetail.Contains("安全验证");
        }

        // ===== 找回密码 =====
        public async Task DoReset()
        {
            string e = forgotEmailField.text.Trim();
            string c = forgotCodeField.text.Trim();
            string np = forgotNewPasswordField.text;
            if (string.IsNullOrEmpty(e)) { SetStatus("请输入用户名或邮箱"); return; }
            if (c.Length != 6) { SetStatus("请输入 6 位验证码"); return; }
            if (np.Length < 6) { SetStatus("新密码至少 6 位"); return; }

            SetStatus("重置中…");
            var r = await ApiClient.Instance.ResetPasswordAsync(e, c, np);
            if (r == null) { SetStatus(FailMessage("重置失败")); return; }
            SetStatus(string.IsNullOrEmpty(r.detail) ? "密码已重置" : r.detail);
            Show(loginPanel);
        }

        /// <summary>认证成功：先清旧用户残留，再用新用户数据覆盖，触发事件，隐藏登录界面。</summary>
        private void OnAuthOk(PlayerDto me, bool stateAlreadyApplied = false)
        {
            if (!stateAlreadyApplied && GameManager.Instance != null)
            {
                GameManager.Instance.ResetLocalState(); // 清上一用户的本地状态(币/背包/DayCycle)
                GameManager.Instance.ApplyRemoteState(me); // 用新用户数据覆盖
            }
            _saveSlotPanel?.SetKnownSlots(ApiClient.Instance != null
                ? ApiClient.Instance.CachedSaveSlots
                : Array.Empty<SaveSlotSummaryDto>());
            if (topBar) topBar.SetActive(true);   // 显示右上角顶栏（含退出登录）
            _saveSlotPanel?.SetTopBarVisible(true);
            OnAuthenticated?.Invoke();
            gameObject.SetActive(false);
            // 通知流程状态机：进入游戏（隐藏登录、显示游戏主界面）
            if (GameFlow.Instance != null) GameFlow.Instance.EnterGame();
        }

        public void CompleteSaveSlotSelection(PlayerDto me, bool stateAlreadyApplied)
        {
            OnAuthOk(me, stateAlreadyApplied);
        }

        /// <summary>登出后回到登录页（清表单、隐藏顶栏）。供 LogoutController 调用。</summary>
        public void ReturnToLogin(string message = "已退出登录")
        {
            ClearRegisterForm();
            if (loginUserField) loginUserField.text = "";
            if (loginPasswordField) loginPasswordField.text = "";
            Show(loginPanel);
            if (topBar) topBar.SetActive(false);
            _saveSlotPanel?.SetTopBarVisible(false);
            _saveSlotPanel?.HidePanel();
            SetStatus(message);
        }

        private IEnumerator Cooldown(Button btn, float seconds)
        {
            if (btn == null) yield break;
            var label = btn.GetComponentInChildren<Text>();
            string origin = label != null ? label.text : "";
            btn.interactable = false;
            float t = seconds;
            while (t > 0f)
            {
                if (label != null) label.text = $"{Mathf.CeilToInt(t)}s 后重发";
                yield return new WaitForSeconds(1f);
                t -= 1f;
            }
            if (label != null) label.text = origin;
            btn.interactable = true;
        }
    }
}
