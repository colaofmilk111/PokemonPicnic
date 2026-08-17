# Unity 项目搭建步骤

> ⚠️ Unity 的 `.unity`（场景）、`.prefab`、`.asset`、`ProjectSettings/*`、`Packages/manifest.json` 等文件由 Unity 编辑器生成与管理，**不能手工创建**。本文是把你已有的 `unity-client/Assets/_Project/Scripts/` 脚本接入到一个全新 Unity 项目的操作指南。

## 0. 环境要求

- **Unity Hub** + **Unity 2022.3.62f2c1**（当前项目锁定版本，不要直接升级到 Unity 6）
- 安装时勾选 **WebGL Build Support**（导出网页前端必需）

## 1. 创建项目

1. Unity Hub → New Project → 模板选 **`Universal 2D (URP 2D)`**。
2. 项目名 `PokemonPicnic`，位置指向**本仓库外**的临时目录（稍后把脚本拷进来），或直接在 `unity-client/` 下创建并把项目根设为 `unity-client`。
3. 推荐做法：把 Unity 项目根直接建在 `unity-client/`，这样 `Assets/_Project/Scripts/` 已就位。

## 2. 接入已有脚本

仓库已提供 `unity-client/Assets/_Project/Scripts/` 下的核心 C# 脚本。如果 Unity 项目是新建在 `unity-client/`，Unity 会自动识别；否则把 `Assets/_Project` 整个目录拷进项目的 `Assets/`。

确认 `Assets/_Project/Scripts/PokemonPicnic.Runtime.asmdef` 存在——它把所有运行时脚本归入一个程序集。

## 3. 配置视角（俯视斜 45°）

游戏从左下看向右上，推荐两种实现（任选其一）：

- **方案 A（推荐，简单）**：正交相机稍微旋转/或用 2D Tilemap + 自定义等距规则瓦片，物体按 `transform.position` 的 `x+y` 设为 `sortingOrder`。
- **方案 B**：纯等距瓦片（Isometric Tilemap），坐标用 `IsometricGrid.WorldToGrid/GridToWorld` 转换。

排序核心脚本：`Grid/IsometricGrid.cs` 提供 `GetSortOrder(Vector3 worldPos)`。

## 4. 场景搭建（手动）

新建场景 `Assets/_Project/Scenes/Main.unity`，层级建议：

```
Main Camera (Orthographic, URP 2D)
─ Grid                    # Tilemap 地形
─ World
│  ├─ PicnicSpots         # 野餐点容器
│  ├─ CookingStations     # 烹饪台容器
│  └─ Pokemon             # 宝可梦实体容器
─ Canvas                  # UGUI（商店/背包/烹饪面板）
─ Systems                 # 空对象挂载各 Manager
   ├─ GameManager         # 挂 GameManager.cs
   ├─ GameClock           # 挂 GameClock.cs
   ├─ ApiClient           # 挂 ApiClient.cs（设置 BaseUrl）
   ├─ PicnicManager
   ├─ Shop
   └─ GameUI
```

把对应 `.cs` 拖到空 GameObject 上即可（脚本均为 `MonoBehaviour` / `ScriptableObject`）。

## 5. 创建 ScriptableObject 配置

在 `Assets/_Project/ScriptableObjects/` 右键：
- `Create/PokemonPicnic/Pokemon Def` → 填 species、口味偏好、产出树果、Sprite。
- `Create/PokemonPicnic/Ingredient Def` → 名称、买价。
- `Create/PokemonPicnic/Recipe Def` → 输入食材列表、输出食物、满足口味。

把配置资产引用拖到 `GameManager`/`PicnicManager` 的检视面板字段上。

## 6. 像素美术设置

- Sprite 导入：`Filter Mode = Point (no filter)`，`Compression = None`。
- `Camera` → `Pixel Perfect Camera`（URP 2D 附带）按你的像素分辨率（如 320×180 参考，按素材定）配置。
- 多分辨率：导出 WebGL 时勾选可缩画布，再由 `web-host/` 的 CSS 自适应（见 web-host/README.md）。

## 7. 联机配置

`ApiClient` 挂载对象上设置：
- `BaseUrl`：本地 `http://127.0.0.1:8000`；部署后改为后端地址。
- WebGL 构建会通过浏览器 fetch 发请求，**后端必须配置 CORS**（已默认开启，见 `server/app/config.py` 的 `CORS_ORIGINS`）。

## 8. 导出 WebGL

1. `File → Build Profiles → 添加 WebGL`。
2. Player Settings：
   - `Resolution and Presentation`：可勾选 `Run In Background`。
   - `Compression Format`：Brotli/Gzip（按服务器支持）。
3. Build → 输出到 `web-host/Build/`（覆盖产物目录）。
4. 之后用 `web-host/` 的静态页面加载（见仓库 README）。

## 9. 常见问题

- **脚本未出现菜单项**：确认 `.asmdef` 已编译（Console 无报错）。
- **WebGL 请求 CORS 报错**：把页面来源地址加入后端 `CORS_ORIGINS`。
- **手机端触控不灵**：检查 `web-host/loader.js` 的 viewport 与 canvas 缩放。
