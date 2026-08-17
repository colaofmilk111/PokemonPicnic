# PokemonPicnic —— Unity 客户端

2D 像素风、俯视斜 45° 模拟经营游戏（导出 WebGL 作为前端）。

## 首次接入

1. 用 **Unity Hub + Unity 2022.3.62f2c1** 打开 `unity-client/`；项目使用 Universal 2D (URP 2D)。
2. 安装 JSON 依赖（联网层依赖它解析树果/食材等字典结构）：
   `Window → Package Manager → + → Add package from name`，输入：
   ```
   com.unity.nuget.newtonsoft-json
   ```
   > 已在 `PokemonPicnic.Runtime.asmdef` 的 `precompiledReferences` 声明 `Newtonsoft.Json.dll`。
3. 按 [../../docs/unity-setup.md](../../docs/unity-setup.md) 搭建场景、挂载脚本、创建 ScriptableObject 配置。
4. 后端地址在 `ApiClient`（Systems 对象上）的 `BaseUrl` 字段配置。

## 脚本结构

```
Assets/_Project/Scripts/
├── Core/        GameManager / GameClock / Singleton
├── Grid/        IsometricGrid（斜 45° 坐标转换与排序）
├── Data/        ScriptableObject：宝可梦/食谱/食材定义
├── Pokemon/     宝可梦实体与生成
├── Cooking/     烹饪台
├── Picnic/      野餐点与野餐结算
├── Economy/     Wallet / Inventory / Shop
├── Network/     UnityHttpClient（UnityWebRequest 异步封装）
├── Online/      ApiClient / RentalService / LeaderboardService / Dtos
└── UI/          GameUI 入口
```

## 像素美术约定

- Sprite 导入：`Filter Mode = Point`、`Compression = None`。
- 使用 URP 2D 自带的 Pixel Perfect Camera。
