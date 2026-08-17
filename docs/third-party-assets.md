# 第三方素材来源

## 52Poké 食材贴图

本项目是免费、非商业的宝可梦同人游戏。当前食材图标取自 52Poké Wiki 的以下页面，用于开发和同人版本：

- [食材](https://wiki.52poke.com/wiki/%E9%A3%9F%E6%9D%90)
- [野餐道具](https://wiki.52poke.com/wiki/%E9%87%8E%E9%A4%90%E9%81%93%E5%85%B7)

图像本身来自宝可梦系列游戏，相关权利归原权利人所有。52Poké 对百科原创内容采用的许可不应理解为对游戏图像的再发布授权；其 `i-Fairuse-game` 标记也只说明 Wiki 页面自身的使用主张。不得将这些文件视为原创、开源或可商用素材。若项目的发布性质发生变化，应重新评估并优先替换成取得明确授权的图标。

### 可复现获取

在仓库根目录执行：

```bash
python3 tools/fetch_ingredient_sprites.py
```

脚本内置 `IngredientCatalog.Buyable` 全部 63 项的精确映射，通过 MediaWiki API 的 `imageinfo` 查询原始 PNG URL，不读取页面缩略图。下载前会验证 API MIME、PNG 头、尺寸和透明信息；所有文件全部通过后才写入：

```text
unity-client/Assets/Resources/Ingredients/ingredient_<游戏键>.png
```

同时会生成 `docs/third-party-assets/52poke-ingredient-sprites.json`，逐项记录游戏键、百科名称、File 标题、原图 URL、文件页、Wiki SHA-1、尺寸和获取时间。提交或分发贴图时必须同时保留该来源清单。

所有对外食材键均采用 52Poké Wiki 名称。[美味之水](https://wiki.52poke.com/wiki/%E7%BE%8E%E5%91%B3%E4%B9%8B%E6%B0%B4)在原作中是回复道具，并非“食材”或“野餐道具”页面中的条目；本项目将它重新解释为烹饪材料，因此来源清单仍以 `mapping_kind: semantic_substitute` 单独标出这种语义借用。

常用离线检查：

```bash
# 检查 63 项映射是否仍与 IngredientCatalog 完全一致
python3 tools/fetch_ingredient_sprites.py --list

# 不访问网络，检查本地 63 张 PNG 的格式、尺寸和透明信息
python3 tools/fetch_ingredient_sprites.py --verify-local
```

已有文件默认不会被覆盖。确认更新上游版本时使用 `--overwrite`，并审查新生成清单中的来源 URL、SHA-1 和尺寸变化。

### Unity 导入

`IngredientSpriteImporter` 会自动把上述目录中的 `ingredient_*.png` 设置为：

- Sprite (2D and UI)，Single
- Mip Maps 关闭，Alpha From Input / Is Transparency 开启
- Wrap Mode Clamp，Compression None
- PPU 32，Sprite Mesh Full Rect
- Filter Mode Bilinear

这里使用 Bilinear 而不是餐厅像素素材使用的 Point。52Poké 原图是尺寸不一的游戏渲染图标，商店和背包中经常缩放到较小的固定槽位；Bilinear 在缩小时能减少锯齿和闪烁。若未来替换成统一像素网格的原创图标，再把该目录改为 Point。

## 52Poké 树果贴图

背包、顾客结算与树果售卖使用的 10 种树果图标取自 52Poké Wiki 的[树果](https://wiki.52poke.com/wiki/%E6%A0%91%E6%9E%9C)页面。素材权利与使用边界和上面的食材贴图相同：这些是宝可梦系列游戏图像，不得视为原创、开源或可商用素材。

项目统一选择《宝可梦 朱／紫》的 160×160 背包原图。在仓库根目录执行：

```bash
python3 tools/fetch_berry_sprites.py
```

脚本内置 `BerryCatalog.Prices` 全部 10 项的精确映射，通过 MediaWiki API 的 `imageinfo` 获取原始 PNG。下载会验证 API 与 HTTP MIME、PNG 头、160×160 尺寸、透明信息和 Wiki SHA-1，全部通过后才替换本地文件：

```text
unity-client/Assets/Resources/Berries/berry_<树果键>.png
```

来源清单生成在 `docs/third-party-assets/52poke-berry-sprites.json`，记录每张图的百科名称、File 标题、原图 URL、文件页、Wiki SHA-1、尺寸和获取时间。提交或分发贴图时必须同时保留该清单。

常用离线检查：

```bash
# 检查映射是否仍与 BerryCatalog.Prices 完全一致
python3 tools/fetch_berry_sprites.py --list

# 不访问网络，验证本地 10 张 PNG
python3 tools/fetch_berry_sprites.py --verify-local
```

已有文件默认不会被覆盖。需要更新上游素材时使用 `--overwrite`，并审查来源 URL、SHA-1 和尺寸变化。

### Unity 导入

`BerrySpriteImporter` 会自动把上述目录中的 `berry_*.png` 设置为：

- Sprite (2D and UI)，Single
- Mip Maps 关闭，Alpha From Input / Is Transparency 开启
- Wrap Mode Clamp，Compression None
- PPU 32，Sprite Mesh Full Rect
- Filter Mode Bilinear

这些 160×160 图标是非像素渲染的临时游戏素材，Bilinear 用于缩小显示时保持边缘清晰。未来改用统一像素网格的原创树果图标时，应把替代资源改为 Point，并继续保留本节的第三方来源记录，直到 Wiki 素材彻底从发布包移除。
