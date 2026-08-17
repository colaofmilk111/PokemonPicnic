# Unity 登录/注册界面搭建（AuthUI）

> 控制器脚本：[AuthUI.cs](../unity-client/Assets/_Project/Scripts/UI/AuthUI.cs)
> 它已经写好全部逻辑（阿里云拼图安全验证 / 发码 / 验证 / 注册 / 登录 / 找回 / 冷却 / 自动登录），你只需在编辑器里**搭出 UI 并把元素拖进 Inspector 字段**。
> 前置：后端运行中（`http://127.0.0.1:8000`），`ApiClient.BaseUrl = http://127.0.0.1:8000/api/v1`。

## ⚡ 一键生成（推荐）

用编辑器菜单脚本 [AuthUIBuilder.cs](../unity-client/Assets/_Project/Scripts/Editor/AuthUIBuilder.cs) 自动生成整套界面并接线：

1. 打开场景（如 `Main`）。
2. 顶部菜单：**PokemonPicnic → Create Auth UI**。
3. 自动创建：`Canvas` + `EventSystem` + `AuthUI` 对象（含登录/注册/找回三个面板、所有输入框/按钮、状态文字），并已把字段全部接到 `AuthUI`。
4. 在场景里放一个空对象挂 `ApiClient`（Inspector 设 `BaseUrl = http://127.0.0.1:8000/api/v1`）和 `GameManager`，即可 Play 测试。

> 想改样式/位置/字体：生成后选中 `AuthUI` 对象，在 Hierarchy 里直接调整子物体即可，接线不会被破坏。
> 下面的手动搭建步骤仅作备选/原理参考。

## 0. 依赖确认

- 使用 **legacy UI**（`UnityEngine.UI.InputField` / `Text` / `Button`），**无需 TextMeshPro**（ugui 已随工程安装）。
- 右键 UI → *Input Field* 创建的就是 legacy 输入框。
- WebGL 构建会使用 `Assets/_Project/Plugins/WebGL/PokemonPicnicCaptcha.jslib` 在页面内弹出验证码 iframe。
- Unity Editor 不引入 WebView 插件，发码前会自动打开外部浏览器完成阿里云拼图，并在 Unity 内轮询结果。

## 1. 建画布与事件系统

层级里如果没有 `EventSystem`，右键 UI 创建时会自动带上。确保场景有：
```
Canvas            (Canvas Scaler → Scale With Screen Size)
EventSystem
```

## 2. 建三个面板（Canvas 下）

每个面板是一个带 Image/Panel 背景的空 GameObject，里面放输入框、按钮、文字。三块**叠在同一位置**，靠 `SetActive` 切换显隐。

```
Canvas
├─ LoginPanel
│   ├─ (Text) 标题“登录”
│   ├─ LoginUserField        Input Field（用户名）
│   ├─ LoginPasswordField    Input Field（密码，ContentType=Password）
│   ├─ LoginButton           Button“登录”
│   ├─ GoToRegisterButton    Button“去注册”
│   ├─ GoToForgotButton      Button“忘记密码”
│   └─ StatusText            Text（放最底下，用于显示提示/错误）
├─ RegisterPanel
│   ├─ RegUserField          用户名
│   ├─ RegEmailField         邮箱
│   ├─ RegPasswordField      密码
│   ├─ RegCodeField          验证码（Character Limit=6）
│   ├─ SendCodeRegisterButton Button“发送验证码”
│   ├─ RegisterButton         Button“注册”
│   └─ BackFromRegisterButton Button“返回”
├─ ForgotPanel
│   ├─ ForgotEmailField       邮箱
│   ├─ ForgotCodeField        验证码
│   ├─ ForgotNewPasswordField 新密码
│   ├─ SendCodeForgotButton   Button“发送验证码”
│   ├─ ResetPasswordButton    Button“重置密码”
│   └─ BackFromForgotButton   Button“返回”
└─ (AuthUIObject)            空对象，挂 AuthUI 脚本
```

> StatusText 只需一个；三个面板共用（或各自一个，但只 assign 给字段一次——建议放在 Canvas 下、面板之外，常驻可见）。

## 3. 挂载 AuthUI 并接线

在 `AuthUIObject`（或 Canvas）上 **Add Component → PokemonPicnic.UI → AuthUI**，然后按字段拖入：

**面板**
- Login Panel → `LoginPanel`
- Register Panel → `RegisterPanel`
- Forgot Panel → `ForgotPanel`

**登录**
- Login User Field → `LoginUserField`
- Login Password Field → `LoginPasswordField`
- Login Button → `LoginButton`
- Go To Register Button → `GoToRegisterButton`
- Go To Forgot Button → `GoToForgotButton`

**注册**
- Reg User/Email/Password/Code Field → `RegUserField` / `RegEmailField` / `RegPasswordField` / `RegCodeField`
- Send Code Register Button → `SendCodeRegisterButton`
- Register Button → `RegisterButton`
- Back From Register Button → `BackFromRegisterButton`

**找回密码**
- Forgot Email/Code/New Password Field → `ForgotEmailField` / `ForgotCodeField` / `ForgotNewPasswordField`
- Send Code Forgot Button → `SendCodeForgotButton`
- Reset Password Button → `ResetPasswordButton`
- Back From Forgot Button → `BackFromForgotButton`

**状态/事件**
- Status Text → `StatusText`
- Code Cooldown Seconds → `60`（需与后端 `.env` 的 `CODE_SEND_COOLDOWN_SECONDS` 一致；当前测试值是 `5`，可临时填 `5`）
- On Authenticated →（可选）点 `+`，拖入 AuthUIObject 或游戏主控，调用「隐藏登录界面 / 加载主场景」的方法。默认 AuthUI 已会 `gameObject.SetActive(false)` 隐藏自身。

## 4. 确保 ApiClient 在场景中

`ApiClient` 是单例，首次访问会自动创建；但建议在场景里放一个空对象挂上 `ApiClient`，在 Inspector 设 `BaseUrl = http://127.0.0.1:8000/api/v1`。同理 `GameManager` 也挂上（用于登录后同步币/背包）。

## 5. 运行测试

1. 启动后端：`cd server && bash dev_run.sh`（确认 `MAIL_DEV_MODE`，dev 模式验证码会回显）。
2. Unity Play：
   - **注册**：填用户名/邮箱/密码 → 点「发送验证码」→ 完成拼图 → 填邮箱验证码 → 「注册」。dev 模式下 StatusText 会直接显示邮箱验证码。
   - **登录**：用刚注册的用户名+密码；连续失败达到阈值后会要求拼图并自动重试一次。
   - **找回**：填用户名或邮箱 → 完成拼图发码 → 填新密码 → 重置 → 用新密码登录。
3. 登录成功后：`GameManager` 自动同步玩家状态，`OnAuthenticated` 触发，登录界面隐藏，进入游戏。
4. 双设备登录：设备 A 登录后，再让设备 B 登录同一账号。设备 A 会在下一次受保护请求、窗口重新获得焦点或最长约 10 秒内回到登录页，并显示“账号已在其他设备登录，请重新登录”。

## 6. 常见问题

- **编译报错**：本工程不依赖 TMP；AuthUI 用的是 legacy `InputField`/`Text`（右键 UI→Input Field 创建的就是）。若误拖入 TMP 输入框会类型不符，删掉换 legacy 即可。
- **点了按钮无反应**：检查 `EventSystem` 是否存在、Canvas 有 `Graphic Raycaster`、按钮字段是否已拖入。
- **请求 CORS 报错（WebGL）**：把页面来源加入后端 `.env` 的 `CORS_ORIGINS`；编辑器运行不受影响。
- **dev_code 为空**：后端 `MAIL_DEV_MODE=false`（真发邮件），去邮箱看验证码；想本地快测就改回 `true`。
- **拼图未弹出**：确认后端 `.env` 的 `ALIYUN_CAPTCHA_ENABLED=true`、`ALIYUN_CAPTCHA_SCENE_ID`、`ALIYUN_CAPTCHA_PREFIX`、`ALIYUN_CAPTCHA_ACCESS_KEY_ID/SECRET` 已配置；未启用时客户端会直接跳过安全验证。
- **同账号两台设备都还能操作**：确认数据库已升级到 `0010_player_login_session`，并检查设备上的页面是否已刷新到包含 `/auth/session` 心跳的最新 WebGL 构建。服务端即使没有心跳也会拒绝旧设备的所有受保护请求。
