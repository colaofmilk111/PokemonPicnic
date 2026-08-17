# 美术素材规范（art-spec）

> 目标：按此规范产出的素材，拖进 `Assets/_Project/Art/` 后能「设好导入就直接用」，像素对齐、等距网格、排序都不错位。
> P6 运行时素材的画布尺寸、网格和 PPU 是**硬约束**，不能单独放大/缩小；只有不导入 Unity 的构图参考稿可按展示需要缩放。
> 本文的像素尺寸和 Point 过滤规则面向原创素材。当前从 52Poké 获取的临时食材/树果图标属于明确列出的运行时例外，不应反向作为原创稿交付规范。
> P6 空间化的实施顺序、完整素材批次和验收边界见 [P6 空间化与美术推进计划](p6-spatial-art-plan.md)。

## 一、通用规则（每张图都要遵守）

| 项 | 规定 |
|----|------|
| 格式 | **PNG**（无损、带 Alpha 透明通道）。**禁止 JPG**（有损、不支持透明） |
| 颜色 | RGB 8-bit/通道。建议固定调色板（如 32–64 色）保证风格统一 |
| 像素硬边 | 边缘**无抗锯齿、无半透明描边**；内部可做像素级 AA，但**外轮廓必须锐利** |
| 像素对齐 | 绘制时关闭画布亚像素/抗锯齿，所有像素整数对齐 |
| PPU | **全游戏统一 = 32**（Pixels Per Unit，1 个 Unity 单位 = 32 像素） |
| 源文件 | `.aseprite` / `.psd` 自行存档（不入 Art 目录），Art 里只放导出的 PNG |
| 透明背景 | 除主体外区域全透明（PNG alpha） |

## 二、核心尺寸（@ PPU=32）

| 类别 | 文件夹 | 像素尺寸 | 等于多少单位 | 说明 |
|------|--------|----------|--------------|------|
| 等距瓦片 | `Tiles/` | **64 × 32** | 2 × 1 | 2:1 菱形，菱形内切于画布、四角透明 |
| 宝可梦四向移动表 | `Pokemon/` | **256 × 256** | 每帧 2 × 2 | 当前 151 种普通/闪光资源均为 4×4、单帧 64×64 |
| 宝可梦（可选静态图） | `Pokemon/` | **32 × 48** | 1 × 1.5 | 仅作缺少移动表时的兼容回退，不是当前角色主格式 |
| 食物立绘 | `Food/` | **32 × 32** | 1 × 1 | 每道菜一张，统一尺寸 |
| 食材图标 | `Ingredients/` | **16 × 16**（或 32×32） | 0.5 × 0.5 | UI 用，统一 |
| 树果图标 | `Berries/` | **16 × 16** | 0.5 × 0.5 | 未来原创像素稿，UI 用，统一 |
| UI 图标 | `UI/` | **32×32 / 64×64** | — | 按用途 |
| 背景 | `Environment/` | **1280×720**（或 2×） | — | 屏幕分辨率倍数 |
| 特效 | `VFX/` | 序列帧 sheet | — | 见动画规范 |

## 三、等距瓦片专项（`Tiles/`）

- **2:1 等距菱形**：画布 64×32，菱形顶点在 (32,0)/(64,16)/(32,32)/(0,16)，四角透明。
- 整张瓦片像素必须与 64×32 网格严格对齐（相邻瓦片无缝拼接）。
- 命名 `tile_<name>.png`（如 `tile_grass.png`、`tile_stone.png`）。
- 我会把 `IsometricGrid` 的格宽/高调成 2×1 单位来匹配，并用 sortingOrder 按位置排序。

## 四、宝可梦专项（`Pokemon/`）

- 当前兼容格式是 `001_0.png` 至 `151_0.png`（普通）和 `001s_0.png` 至 `151s_0.png`（闪光），合计 **302 张**；不要批量重命名、裁边或重新居中这些已接线资源。
- 每张移动表固定为 **256×256**，4 列 × 4 行，单帧 **64×64**。从上到下的方向行固定为 **下、左、右、上**，每行从左到右为 4 个移动帧。
- 每帧固定使用中心 Pivot `(0.5, 0.5)`；当前角色脚底落点由运行时位置偏移和缩放统一处理，不能只修改个别 sheet 的 Pivot。
- 导入设置固定为 Sprite Multiple、PPU=32、Point、Clamp、Compression=None、关闭 Mip Maps、Full Rect。场景更新器会按上述网格切出 16 帧并以 9 FPS 播放移动动画。
- 厨师和服务生直接复用同一套普通/闪光移动表，通过职责徽标、道具和通用 VFX 表达工作状态。**不要再制作 151 套厨师本体、151 套服务生本体、围裙或帽子版本。**
- 可选静态回退图仍支持 `poke_<四位 species_id>.png` 或 `<四位 species_id>.png`（如 `poke_0025.png`、`0025.png`），推荐画布 32×48；已有完整移动表的 species 不需要补静态图。

## 五、食物 / 食材 / 树果 / UI

- **食物**：32×32，`food_<id>.png`，id 对应 [DishCatalog](../unity-client/Assets/_Project/Scripts/Data/DishCatalog.cs)（如 `food_boiled_egg.png`）。
- **食材**：16×16，`ingredient_<key>.png`。
- **树果**：未来原创像素稿为 16×16，放入 `Assets/_Project/Art/Berries/`，命名为 `berry_<key>.png`。当前运行时使用的 52Poké 临时图标另见第八节，不要在两个目录放置同名资源。
- **UI 图标**：币/按钮/面板背景，`ui_<name>.png`，图标 32×32 或 64×64。
- 同类尺寸**严格一致**（所有食物都 32×32、所有食材都 16×16），否则背包/商店排版会乱。

## 六、动画 sprite sheet 规范

- **等宽帧网格**：每帧同尺寸，N 列 × M 行，整图尺寸 = 帧宽×列 × 帧高×行。
- 宝可梦移动表沿用第四节的现有兼容命名和 256×256 固定网格；其他新动画命名 `<base>_sheet.png`（如 `vfx_steam_sheet.png`）。
- 第一行第一列 = 默认/静止帧。
- 我负责切片（Sprite Mode = Multiple）+ 创建 Animation。

## 七、命名规范

- 全小写、`snake_case`、前缀对齐类别：`poke_` / `food_` / `ingredient_` / `berry_` / `tile_` / `bar_` / `cloth_` / `bg_` / `ui_` / `vfx_`。
- id 与代码一致（食物对 DishCatalog 的 id）。
- 普通美术文件不用空格、中文或特殊符号，使用下划线分隔。
- 运行时食材和树果图标是例外：`ingredient_<游戏键>.png` 与 `berry_<树果键>.png` 必须保留目录中的中文数据键，以便 `Resources.Load` 与服务端库存键精确对应，不能自行翻译或改写。

## 八、导入设置（你拖进来后我统一批量做）

- Texture Type：**Sprite (2D and UI)**
- Sprite Mode：**Single**（单图）或 **Multiple**（sheet，我切片）
- **Pixels Per Unit = 32**
- **Filter Mode = Point (no filter)**
- **Compression = None**
- Advanced：Generate Physics Shape 按需；Mip Maps 一般关闭（像素风不需要）

> 当前宝可梦移动表已经跑通，不需要再提供角色样本。新的员工/环境美术先按第十节的 7 张样张完成尺度、Pivot 和遮挡验收，再批量制作。

### 52Poké 临时树果图标例外

- 当前背包、顾客结算和树果售卖界面从 `Assets/Resources/Berries/` 加载 `berry_<树果键>.png`；`Assets/_Project/Art/Berries/` 只保留给未来原创像素替换稿。
- 当前 10 张图统一取自 52Poké Wiki 的《宝可梦 朱／紫》背包原图，源文件为 160×160。它们是非像素渲染 UI 图标，不要求缩放成原创规范中的 16×16。
- `BerrySpriteImporter` 将这些资源设置为 Sprite Single、PPU 32、Bilinear、Clamp、关闭 Mip Maps、保留 Alpha 且不压缩。Bilinear 是缩小显示时的特例，原创像素稿仍使用 Point。
- 必须通过仓库根目录的 `python3 tools/fetch_berry_sprites.py` 获取；可用 `python3 tools/fetch_berry_sprites.py --verify-local` 做离线校验。不要手工保存 Wiki 页面缩略图。
- 来源、Wiki SHA-1 与授权边界记录在 `docs/third-party-assets/52poke-berry-sprites.json` 和 `docs/third-party-assets.md`。这些文件是宝可梦系列游戏图像，不是项目原创或开源素材；免费同人用途也不等于取得再发布或商用授权，发布时必须保留来源声明并重新评估使用风险。

## 九、P6-1 临时空间素材

- `Assets/_Project/Art/Environment/P6Placeholder/` 是代码生成的临时像素资源，只用于验证布局、遮挡、状态和多分辨率取景。
- `RestaurantPlaceholderAssetGenerator` 会在资源缺失时生成 PNG，并统一设置 PPU=32、Point、Compression=None、关闭 Mip Maps；显式菜单可重建整套占位资源。
- 当前宝可梦空间角色优先使用第四节的 `001_0.png` / `001s_0.png` 移动表；可选静态回退图使用 `poke_<四位 species_id>.png` 或 `<四位 species_id>.png`。没有对应图时才回退到通用顾客标记，Runtime 不使用 `AssetDatabase`。
- 替换地板、吧台、座位或状态图标不应修改 `RestaurantLayout` 的逻辑索引；正式自由摆放会在 P6-4 使用新的布局存档模型。

## 十、P6 员工 MVP 候选素材与样张

- 员工 MVP 候选运行时素材统一放在 `Assets/_Project/Art/Environment/P6Candidates/StaffMVP/`；白天构图参考稿放在 `docs/art-references/p6/`，不要作为运行时 Sprite 导入。
- 竖直家具的“地面接触点”坐标以下表所写的**左下角为原点**；交付 PNG 时保持完整透明画布，不要自动裁切。平面瓦片、UI、道具和食物使用中心 Pivot。
- 第一轮只交付并验收下列 7 张样张，全部通过后再按 [P6 空间化与美术推进计划](p6-spatial-art-plan.md) 扩展员工 MVP 和正式环境第二批。

| 样张 | 候选位置 | 画布 | Pivot / 用途 |
|------|----------|------|--------------|
| `art_direction_restaurant_day.png` | `docs/art-references/p6/` | 1280×720 | 非运行时构图参考，表现五座吧台、入口和厨房关系 |
| `tile_grass_01.png` | `Environment/P6Candidates/StaffMVP/` | 64×32 | 中心 `(0.5,0.5)`；2:1 等距无缝地砖 |
| `bar_counter_middle.png` | 同上 | 64×96 | 接触点 `(32,16)`，Unity Pivot `(0.5,0.1667)` |
| `station_stove.png` | 同上 | 64×96 | 接触点 `(32,16)`，Unity Pivot `(0.5,0.1667)` |
| `ui_role_chef.png` | 同上 | 16×16 | 中心 `(0.5,0.5)`；员工头顶职责徽标 |
| `prop_tray_right.png` | 同上 | 32×32 | 携带点 `(16,16)`，菜品点 `(16,21)`；验证服务生道具锚点 |
| `food_boiled_egg.png` | 同上 | 32×32 | 中心 `(0.5,0.5)`；验证托盘、餐位和 UI 共用尺度 |

- 样张验收至少同时摆放妙蛙种子、杰尼龟和卡比兽，检查地砖无缝、角色位于家具前后时的排序、脚底落点、托盘位置以及 1280×720、960×600、手机横屏下的辨识度。
- 运行时素材统一左上方主光，只画物体内部和脚点附近的短接触暗部；不要烘焙跨格长阴影、夜间蓝色或灯光光晕，这些属于 P6-5。
- 通过的样张直接计入后续批次数量；工程侧会保留 `.meta` 并移动到 `Tiles/`、`Environment/`、`UI/` 或 `Food/` 的最终分类目录，不保留同名候选副本。
- 正式环境候选图统一放在 `Assets/_Project/Art/Environment/P6Candidates/`。**仅把文件放入候选目录不会自动替换**当前 `P6Placeholder`，必须在样张通过后由场景更新器显式接线。
- 不要把正式候选图直接覆盖进 `P6Placeholder/`，也不要把 `PokemonPicnic → P6 → Generate Placeholder Art` 当作正式素材导入步骤；该菜单会重新生成占位资源，并会覆盖任何误放在占位目录中的同名手工图。候选目录中的文件不会被该生成器使用。
- 员工空间化 MVP 复用现有 302 张移动表。除上述职责徽标、工位、托盘/收果道具和通用 VFX 外，不需要制作 151 套员工角色或员工专用四向动画。
