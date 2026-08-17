# 美术素材分类（Assets/_Project/Art）

把素材按类别放进对应文件夹。**命名尽量和代码 id 对上**，方便我接线时自动匹配。

完整 P6 实施批次、员工空间化边界和正式环境清单见 [P6 空间化与美术推进计划](../../../../docs/p6-spatial-art-plan.md)，通用像素与导入细则见 [美术素材规范](../../../../docs/art-spec.md)。

| 文件夹 | 放什么 | 命名建议 |
|--------|--------|----------|
| `Pokemon/` | 宝可梦四向移动表及可选静态回退图 | 当前移动表 `001_0.png` / 闪光 `001s_0.png`；静态回退 `poke_0001.png` 或 `0001.png` |
| `Food/` | 食物立绘，每道菜一张（10 道起） | `food_<id>.png`（如 `food_boiled_egg.png`，id 见 `DishCatalog`） |
| `Ingredients/` | 原创或待接线的食材图标 | `ingredient_<key>.png` |
| `Berries/` | 未来原创或待接线的树果像素图标 | `berry_<key>.png` |
| `Tiles/` | 地板 / 瓦片图（等距瓦片用） | `tile_*.png` |
| `Environment/` | 吧台 / 餐布 / 装饰 / 背景 | `bar_*`、`cloth_*`、`bg_*` |
| `Environment/P6Candidates/StaffMVP/` | 尚未接线的 P6 员工/环境样张和候选图 | 见下方“P6 候选素材” |
| `UI/` | 界面图标（币 / 按钮 / 面板背景） | `ui_*` |
| `VFX/` | 特效 | `vfx_*` |

> 音效素材放 `Assets/_Project/Audio/`（如需细分 BGM/SFX 再说）。

## DishCatalog 的 10 道菜 id（命名 food_*.png 时对上）

| id | 菜名 |
|----|------|
| `boiled_egg` | 极简水煮蛋 |
| `lettuce_salad` | 清爽生菜沙拉 |
| `butter_potato` | 黄油烤土豆 |
| `jam_toast` | 果酱吐司 |
| `salt_noodle` | 盐水煮面 |
| `pan_fried_bacon` | 香煎培根 |
| `apple_slice` | 苹果切片 |
| `yogurt_cup` | 原味酸奶杯 |
| `butter_corn` | 黄油玉米 |
| `salt_grilled_meat` | 粗盐烤肉 |

## 导入规范（你拖进来后，我统一批量设置）

- **透明 PNG**，像素**硬边**（不要抗锯齿/半透明边缘）。
- 全游戏**固定 PPU（Pixels Per Unit）= 32**，移动、摆放和排序都按它对齐。
- 导入设置：**Filter Mode = Point (no filter)**、**Compression = None**。
- **尺寸成系列**（同规格的宝可梦、同尺寸的食物图）。
- 动画用 **sprite sheet**（一张图多帧）或序列帧，放对应类别文件夹。

## 当前宝可梦移动表

- `Pokemon/` 已有 `151` 张普通 `001_0.png` 至 `151_0.png`，以及 `151` 张闪光 `001s_0.png` 至 `151s_0.png`，共 `302` 张；不要批量重命名、裁边或重新居中。
- 每张固定 `256×256`、4 列 × 4 行、单帧 `64×64`。方向行从上到下为**下、左、右、上**，每方向从左到右 4 帧。
- 每帧中心 Pivot `(0.5,0.5)`，导入固定为 Sprite Multiple、PPU=32、Point、Clamp、Compression=None、Mip Maps Off、Full Rect。
- 顾客、厨师和服务生共用这些移动表。员工职责通过徽标、道具和 VFX 表现，**不需要再制作 151 套厨师/服务生本体或员工专用四向动画**。

## P6 员工 MVP 的 7 张样张

运行时候选图放入 `Environment/P6Candidates/StaffMVP/`；构图参考稿放入仓库 `docs/art-references/p6/`。竖直家具接触点以下方画布左下角为原点，不能自动裁切透明画布。

| 文件 | 画布 | Pivot / 接触点 |
|------|------|----------------|
| `art_direction_restaurant_day.png` | 1280×720 | 仅放 `docs/art-references/p6/`，不作为运行时 Sprite |
| `tile_grass_01.png` | 64×32 | 中心 `(0.5,0.5)` |
| `bar_counter_middle.png` | 64×96 | 接触点 `(32,16)`，Pivot `(0.5,0.1667)` |
| `station_stove.png` | 64×96 | 接触点 `(32,16)`，Pivot `(0.5,0.1667)` |
| `ui_role_chef.png` | 16×16 | 中心 `(0.5,0.5)` |
| `prop_tray_right.png` | 32×32 | 携带点 `(16,16)`，菜品点 `(16,21)` |
| `food_boiled_egg.png` | 32×32 | 中心 `(0.5,0.5)` |

通过的样张直接计入 P6-2/P6-3 后续数量，不需要重画。工程侧会保留 `.meta`，把地砖移到 `Tiles/`、吧台/工位/托盘移到 `Environment/`、职责图标移到 `UI/`、菜品移到 `Food/`；不要自行复制出第二份同名 PNG。四向名称表示屏幕方向，不能依靠 Unity 镜像。所有运行时素材统一左上方主光，禁止烘焙跨格长阴影和夜间色调。

`Environment/P6Candidates/` 只是候选目录，放入文件**不会自动替换** `Environment/P6Placeholder/`。样张验收后需要显式接线；不要把正式图放进 `P6Placeholder/`，也不要执行 `PokemonPicnic → P6 → Generate Placeholder Art` 来导入正式图，该菜单会重新生成并覆盖占位目录中的同名文件。

## 运行时食材图标

当前商店、背包、预购单和回收界面从 `Assets/Resources/Ingredients/` 读取食材图标，运行时路径为 `Ingredients/ingredient_<游戏键>`。52Poké 临时食材素材应通过仓库根目录的 `tools/fetch_ingredient_sprites.py` 获取，不要手工保存网页缩略图；映射、来源清单、授权边界和更新方式见 `docs/third-party-assets.md`。

这些来源图是尺寸不一的非像素渲染图，由 `IngredientSpriteImporter` 自动设置为 Sprite Single、Bilinear、Clamp、关闭 Mip Maps、保留 Alpha 且不压缩。`Art/Ingredients/` 继续保留给未来原创替换稿，不与运行时 Resources 目录放置两份同名文件。

## 运行时树果图标

当前背包、顾客结算和树果售卖界面从 `Assets/Resources/Berries/` 读取树果图标，运行时路径为 `Berries/berry_<树果键>`。这里的 `<树果键>` 必须使用 `BerryCatalog` 和服务端库存中的中文数据键，不能翻译、简写或改成其他命名；数据键资源是“普通文件不用中文”规则的明确例外。

当前临时素材统一取自 52Poké Wiki 的《宝可梦 朱／紫》160×160 背包原图，应通过仓库根目录的 `tools/fetch_berry_sprites.py` 获取，不要手工保存网页缩略图。使用 `python3 tools/fetch_berry_sprites.py --verify-local` 可以离线校验 10 张 PNG，完整映射、来源清单和更新方式见仓库中的 `docs/third-party-assets.md`。

`BerrySpriteImporter` 会自动把这些非像素渲染图设置为 Sprite Single、PPU 32、Bilinear、Clamp、关闭 Mip Maps、保留 Alpha 且不压缩。160×160 与 Bilinear 只适用于当前 Wiki 临时资源；未来放入 `Art/Berries/` 的原创 16×16 像素稿仍按 Point 导入，并在接线时替换运行时资源，不要在两个目录长期保留同名图。

52Poké 页面中的图像属于宝可梦系列游戏素材，不是本项目原创、开源或可商用资源。免费同人用途不等于取得再发布授权；提交或分发时必须保留 `docs/third-party-assets/52poke-berry-sprites.json` 来源清单，并按 `docs/third-party-assets.md` 中的版权边界重新评估发布风险。
