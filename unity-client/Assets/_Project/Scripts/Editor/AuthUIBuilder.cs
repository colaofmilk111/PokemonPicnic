using PokemonPicnic.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace PokemonPicnic.Editor
{
    /// <summary>
    /// 一键生成 登录/注册/找回密码 界面：菜单 PokemonPicnic → Create Auth UI。
    /// 自动建好 Canvas/EventSystem、三个面板、输入框、按钮、状态文字，
    /// 并把所有元素接线到 AuthUI 组件。生成后只需确保场景里有 ApiClient 即可运行。
    /// </summary>
    public static class AuthUIBuilder
    {
        private const string MenuPath = "PokemonPicnic/Create Auth UI";

        [MenuItem(MenuPath)]
        public static void Build()
        {
            if (Object.FindObjectOfType<AuthUI>() != null)
            {
                if (!EditorUtility.DisplayDialog(
                        "已存在 AuthUI",
                        "场景里已有一个 AuthUI，是否再生成一个新的？（旧的需手动删除）",
                        "继续生成", "取消"))
                    return;
            }

            var res = GetStandardResources();
            var font = GetDefaultFont();

            var canvas = FindOrCreateCanvas();
            EnsureEventSystem();

            // ===== AuthUI 根对象（全屏，承载组件与所有面板）=====
            var root = new GameObject("AuthUI", typeof(RectTransform), typeof(Image));
            root.transform.SetParent(canvas.transform, false);
            Stretch(root.GetComponent<RectTransform>());
            root.GetComponent<Image>().color = UiDefaults.AppBackgroundColor;
            root.GetComponent<Image>().raycastTarget = false;
            var authUi = root.AddComponent<AuthUI>();

            // 共享状态文字（置底，常驻可见）
            authUi.statusText = CreateText(root.transform, "StatusText", "", font, 18, TextAnchor.LowerCenter);
            var statusRt = authUi.statusText.GetComponent<RectTransform>();
            statusRt.anchorMin = new Vector2(0f, 0.05f);
            statusRt.anchorMax = new Vector2(1f, 0.12f);
            statusRt.anchoredPosition = Vector2.zero;
            statusRt.sizeDelta = Vector2.zero;
            authUi.statusText.color = UiDefaults.SecondaryTextColor;

            // ===== 登录面板 =====
            authUi.loginPanel = CreatePanel(root.transform, "LoginPanel", res, font, "登录");
            authUi.loginUserField = CreateInputField(authUi.loginPanel.transform, "LoginUserField", "用户名或邮箱", res, font);

            authUi.loginPasswordField = CreateInputField(authUi.loginPanel.transform, "LoginPasswordField", "密码", res, font);
            authUi.loginPasswordField.contentType = InputField.ContentType.Password;
            authUi.loginButton = CreateButton(authUi.loginPanel.transform, "LoginButton", "登 录", res, font);
            UiDefaults.StyleButton(authUi.loginButton, primary: true);
            authUi.goToRegisterButton = CreateButton(authUi.loginPanel.transform, "GoToRegisterButton", "去注册", res, font);
            authUi.goToForgotButton = CreateButton(authUi.loginPanel.transform, "GoToForgotButton", "忘记密码", res, font);

            // ===== 注册面板 =====
            authUi.registerPanel = CreatePanel(root.transform, "RegisterPanel", res, font, "注册");
            authUi.regUserField = CreateInputField(authUi.registerPanel.transform, "RegUserField", "用户名", res, font);
            authUi.regEmailField = CreateInputField(authUi.registerPanel.transform, "RegEmailField", "邮箱", res, font);
            authUi.regPasswordField = CreateInputField(authUi.registerPanel.transform, "RegPasswordField", "密码（≥6位）", res, font);
            authUi.regPasswordField.contentType = InputField.ContentType.Password;
            authUi.regCodeField = CreateInputField(authUi.registerPanel.transform, "RegCodeField", "6位验证码", res, font);
            authUi.regCodeField.characterLimit = 6;
            authUi.regCodeField.contentType = InputField.ContentType.IntegerNumber;
            authUi.sendCodeRegisterButton = CreateButton(authUi.registerPanel.transform, "SendCodeRegisterButton", "发送验证码", res, font);
            authUi.registerButton = CreateButton(authUi.registerPanel.transform, "RegisterButton", "注 册", res, font);
            UiDefaults.StyleButton(authUi.registerButton, primary: true);
            authUi.backFromRegisterButton = CreateButton(authUi.registerPanel.transform, "BackFromRegisterButton", "返回登录", res, font);

            // ===== 找回密码面板 =====
            authUi.forgotPanel = CreatePanel(root.transform, "ForgotPanel", res, font, "找回密码");
            authUi.forgotEmailField = CreateInputField(authUi.forgotPanel.transform, "ForgotEmailField", "用户名或邮箱", res, font);

            authUi.forgotCodeField = CreateInputField(authUi.forgotPanel.transform, "ForgotCodeField", "6位验证码", res, font);
            authUi.forgotCodeField.characterLimit = 6;
            authUi.forgotCodeField.contentType = InputField.ContentType.IntegerNumber;
            authUi.forgotNewPasswordField = CreateInputField(authUi.forgotPanel.transform, "ForgotNewPasswordField", "新密码（≥6位）", res, font);
            authUi.forgotNewPasswordField.contentType = InputField.ContentType.Password;
            authUi.sendCodeForgotButton = CreateButton(authUi.forgotPanel.transform, "SendCodeForgotButton", "发送验证码", res, font);
            authUi.resetPasswordButton = CreateButton(authUi.forgotPanel.transform, "ResetPasswordButton", "重置密码", res, font);
            UiDefaults.StyleButton(authUi.resetPasswordButton, primary: true);
            authUi.backFromForgotButton = CreateButton(authUi.forgotPanel.transform, "BackFromForgotButton", "返回登录", res, font);

            // ===== 右上角「退出登录」顶栏（挂在 Canvas 下，独立于 AuthUI 根；登录后才显示）=====
            var topBar = DefaultControls.CreateButton(res);
            topBar.name = "TopBar";
            topBar.transform.SetParent(canvas.transform, false);
            var tbRt = topBar.GetComponent<RectTransform>();
            tbRt.anchorMin = new Vector2(1f, 1f);
            tbRt.anchorMax = new Vector2(1f, 1f);
            tbRt.pivot = new Vector2(1f, 1f);
            tbRt.anchoredPosition = new Vector2(-20f, -20f);
            tbRt.sizeDelta = new Vector2(170f, 50f);
            var tbText = topBar.GetComponentInChildren<Text>();
            if (tbText != null) { tbText.text = "退出登录"; tbText.font = font; tbText.fontSize = 20; }
            var logout = topBar.AddComponent<LogoutController>();
            logout.logoutButton = topBar.GetComponent<Button>();
            UiDefaults.StyleButton(logout.logoutButton);
            logout.authUiRoot = root;
            authUi.topBar = topBar;
            topBar.SetActive(false); // 登录前隐藏，登录成功由 AuthUI.OnAuthOk 显示

            // 初始只显示登录面板
            authUi.registerPanel.SetActive(false);
            authUi.forgotPanel.SetActive(false);

            Undo.RegisterCreatedObjectUndo(root, "Create Auth UI");
            Selection.activeGameObject = root;
            EditorGUIUtility.PingObject(root);

            Debug.Log("[AuthUIBuilder] 已生成登录/注册/找回界面并完成接线。" +
                      "请确认场景里有 ApiClient（BaseUrl=http://127.0.0.1:8000/api/v1）和 GameManager。");
        }

        // ===== 资源/基础 =====

        private static DefaultControls.Resources GetStandardResources()
        {
            return UiDefaults.CreateDefaultControlsResources();
        }

        private static Font GetDefaultFont()
        {
            return UiDefaults.GetDefaultFont();
        }

        private static Canvas FindOrCreateCanvas()
        {
            var canvas = Object.FindObjectOfType<Canvas>();
            if (canvas != null) return canvas;

            var go = new GameObject("Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280, 720);
            scaler.matchWidthOrHeight = 0.5f;
            return canvas;
        }

        private static void EnsureEventSystem()
        {
            if (Object.FindObjectOfType<EventSystem>() != null) return;
            var go = new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
        }

        // ===== 元素工厂 =====

        private static GameObject CreatePanel(Transform parent, string name, DefaultControls.Resources res, Font font, string title)
        {
            var go = DefaultControls.CreatePanel(res);
            go.name = name;
            go.transform.SetParent(parent, false);
            UiDefaults.StylePanel(go);

            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(440f, 0f);
            rt.anchoredPosition = new Vector2(0f, 20f);

            // 垂直堆叠 + 按内容自适应高度
            var vlg = go.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 10f;
            vlg.padding = new RectOffset(16, 16, 16, 16);
            vlg.childAlignment = TextAnchor.UpperCenter;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            var csf = go.AddComponent<ContentSizeFitter>();
            csf.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            // 标题
            var titleText = CreateText(go.transform, "Title", title, font, 26, TextAnchor.MiddleCenter);
            var le = titleText.gameObject.AddComponent<LayoutElement>();
            le.minHeight = 40f;

            return go;
        }

        private static InputField CreateInputField(Transform parent, string name, string placeholder, DefaultControls.Resources res, Font font)
        {
            var go = DefaultControls.CreateInputField(res);
            go.name = name;
            go.transform.SetParent(parent, false);

            var input = go.GetComponent<InputField>();
            UiDefaults.StyleInputField(input);
            if (input.placeholder is Text pt)
            {
                pt.text = placeholder;
                pt.font = font;
                pt.color = UiDefaults.MutedTextColor;
                pt.fontSize = 18;
            }
            if (input.textComponent != null)
            {
                input.textComponent.font = font;
                input.textComponent.fontSize = 18;
                input.textComponent.color = UiDefaults.PrimaryTextColor;
            }
            AddMinHeight(go, 42f);
            return input;
        }

        private static Button CreateButton(Transform parent, string name, string label, DefaultControls.Resources res, Font font)
        {
            var go = DefaultControls.CreateButton(res);
            go.name = name;
            go.transform.SetParent(parent, false);
            UiDefaults.StyleButton(go.GetComponent<Button>());

            var txt = go.GetComponentInChildren<Text>();
            if (txt != null)
            {
                txt.text = label;
                txt.font = font;
                txt.fontSize = 20;
            }
            AddMinHeight(go, 40f);
            return go.GetComponent<Button>();
        }

        private static Text CreateText(Transform parent, string name, string content, Font font, int size, TextAnchor anchor)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            var t = go.GetComponent<Text>();
            t.text = content;
            t.font = font;
            t.fontSize = size;
            t.alignment = anchor;
            t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            UiDefaults.StyleText(t);
            return t;
        }

        private static void AddMinHeight(GameObject go, float h)
        {
            var le = go.GetComponent<LayoutElement>();
            if (le == null) le = go.AddComponent<LayoutElement>();
            le.minHeight = h;
        }

        private static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }
    }
}
