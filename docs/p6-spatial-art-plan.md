# P6 空间化与美术实施计划

> 状态：实施前基线。本文是 P6-2 至 P6-5 的唯一详细执行计划；其他文档只保留阶段摘要并链接到本文。

## 1. 结论与阶段顺序

当前应优先完成员工和厨房的空间化，而不是立即建设餐布自由摆放。现有固定 22 座布局、顾客空间 Presenter、员工任务逻辑和 151 种宝可梦四向素材已经能支撑一个完整、可验收的营业演出；自由摆放会同时引入容量来源、碰撞、通道、寻路、布局存档和服务端校验，若与员工空间化一起实现，难以区分表现问题与经营协议问题。

P6 后续固定顺序如下：

| 阶段 | 目标 | 数据/协议影响 |
|---|---|---|
| P6-2 | 员工、厨房工位与最小任务路线空间化 | 不改数据库和 HTTP 协议；只投影现有经营状态 |
| P6-3 | 固定餐厅场景正式美术 | 不改容量和布局语义；替换 P6Placeholder |
| P6-4 | 餐布自由摆放、通道、寻路与布局持久化 | 需要独立设计布局存档、容量规则和服务端校验 |
| P6-5 | 正式日夜、灯光与环境氛围 | 不改经济；以已稳定的正式场景为基础 |

P6-2 完成标准不是“角色在画面里出现”，而是厨师、服务生、顾客状态、员工任务面板和营业结果在正常营业、恢复、回滚、切档及登出后始终一致。

## 2. 当前基础

### 2.1 已具备的空间基础

- `RestaurantWorldRoot` 已与 UGUI 分离，并由 `GameFlow.gameWorldRoot` 和 `GameRoot` 一起执行登录门禁。
- `IsometricGrid` 统一使用 64×32 等距瓦片、PPU=32；每格对应 2×1 世界单位，动态对象按世界 Y 值计算遮挡顺序。
- `ResponsiveOrthographicCamera` 会按布局边界、UI inset、安全区和分辨率框定场景。
- `RestaurantLayout` 固定提供 22 个餐位：0–4 为初始吧台，5–12 为扩展餐区 A，13–21 为扩展餐区 B。
- 每个 `SeatAnchorDefinition` 已包含 `GridPosition`、`ApproachGridPosition` 和 `SortingOrderBase`。服务生可以直接使用餐位接近点，无需为 P6-2 修改餐位编号。
- `RestaurantWorldPresenter` 当前幂等生成 `Environment`、`Seats`、`Customers`，按 `Customer` 对象身份绑定顾客 View，并响应 `OnLocalStateReset`、`OnBusinessRuntimeReset`。
- 顾客支持等待、制作、待送餐、送餐、就餐、已支付待清理和清理状态；支付后的具体树果会保留到 `CustomerManager.Satisfy` 真正释放餐位。

### 2.2 已具备的员工逻辑

- `KitchenManager` 已实现厨师制作、服务生送餐、顾客就餐、服务生收果清理的完整闭环。
- 员工通过稳定的 `PlayerPokemonDto.id` 分配；同一只员工同一时刻只执行一个任务，多名厨师和服务生可以并发。
- `WorkerTaskSnapshot` 已提供员工、职责、动作、餐位、菜品和剩余时间的基础信息；`OnKitchenChanged` 会在任务开始、结束、失败和重置时通知观察者。
- `GameManager.OnLocalStateReset` 负责登出或切档清场；`OnBusinessRuntimeReset` 负责断线恢复或 chunk 拒绝后的营业现场回滚。
- chunk 已精确上报制作员工、送餐员工和清理员工。服务端按照营业开始时冻结的 `active_roster`、职责、效率和时间窗口进行权威校验。

### 2.3 已具备的美术资源

- 已有 151 种普通和 151 种闪光移动素材，共 302 张 256×256 PNG sprite sheet。
- 每张 sheet 是 4×4 网格，每帧 64×64；方向顺序为下、左、右、上，每个方向 4 帧。
- 现有导入和场景构建器已经能将这些素材切片为 PPU=32、Point、Compression=None、Mip Maps 关闭的运行时帧。
- 这些角色素材目前用于顾客，P6-2 必须复用到员工；不为厨师和服务生复制另一套 151 种角色本体。
- 当前地板、吧台、座位、入口、餐区和状态图标位于 `Assets/_Project/Art/Environment/P6Placeholder/`，属于功能验证稿，不应作为 P6-3 正式美术标准。

## 3. P6-2 范围

### 3.1 P6-2a：员工可见与固定工位

目标是让所有登场员工稳定出现在场景中，不改变任何营业耗时。

- 新增 `RestaurantStaffPresenter`，只读取 `GameManager.P5State.pokemon` 和 `KitchenManager`，不持有经济数据。
- 新增运行时 `Staff` 根，与 `Customers` 同级；员工对象按 `PlayerPokemonDto.id` 建立字典，不按数组下标绑定。
- 只显示 `is_active=true` 的伙伴。员工职责、species、闪光状态或登场阵容变化时幂等增删和刷新。
- 新增 `StaffActorView`，复用现有 `SpeciesWorldSprite` 四向动画、缩放和等距排序规则。
- 厨师默认位于自己的厨房工位；服务生默认位于自己的待机点。职责内按 `pokemon.id` 升序稳定分配锚点，服务端返回数组顺序变化不得导致员工换位。
- 员工默认不显示常驻姓名，使用 16×16 职责图标区分厨师和服务生；选中或调试时才显示个体信息，避免 Master 阶段 15 名员工与 22 名顾客同时出现时遮挡。
- 缺少 species 素材时使用统一角色 fallback，不能因此跳过员工或中断 Presenter。

### 3.2 P6-2b：任务状态与最小路线

目标是把已经发生的经营任务表现出来，空间动画不参与任务判定。

- 厨师接到 `PendingCook` 或 `Cooking` 后移动到其固定灶台/备菜工位并播放制作状态。
- 服务生接到 `Delivering` 后，从服务待机点经过出餐台和对应餐区 Hub，移动到目标餐位的 `ApproachWorldPosition`；移动时显示托盘与菜品道具。
- 服务生接到 `Clearing` 后，移动到同一餐位接近点，显示树果篮和清理 VFX；任务结束后返回稳定待机点。
- `Settling` 是同步等待表现，不新增第二次送餐或清理动作。
- 自动厨房任务不伪装成员工任务；P6-2 可以只显示现有状态图标，自动厨房实体设备留到独立后续工作。
- `OnKitchenChanged` 负责触发任务重对账；View 的逐帧移动和动画只更新表现，不反向调用 `StartDeliver`、`StartClear`、`Satisfy` 或任何 API。

### 3.3 P6-2c：恢复、并发与成品收口

- 补齐断线恢复、营业恢复、chunk 拒绝回滚、closing、切档、登出和重新登录路径。
- 支持最多 15 名登场员工、22 名顾客及多个并发任务；任何员工只有一个角色对象和一个当前表现任务。
- 处理电系瞬间制作、超梦加速、低体力效率和高倍速造成的极短任务。任务时间短于完整行走时间时压缩或跳过中间路点，不允许空间表现延迟经营完成。
- 完成绩效与可读性调整：员工、顾客、道具、状态图标和环境在所有移动过程中保持稳定排序；员工姓名、职责图标和顾客状态不得互相遮挡。
- 通过正式的 P6-2 第一批员工/厨房素材替换相应占位图，但固定场景的大规模环境换皮留到 P6-3。

## 4. 运行时接口设计

### 4.1 任务快照

`WorkerTaskSnapshot.action` 当前是中文展示文本，空间 Presenter 不得依赖它判断行为。新增稳定枚举：

```csharp
public enum StaffTaskKind
{
    Idle,
    PendingCook,
    Cooking,
    Delivering,
    Clearing,
    Settling,
}
```

`WorkerTaskSnapshot` 至少增加：

- `StaffTaskKind kind`
- `Customer targetCustomer`，仅作同一运行时内的稳定目标引用
- `string customerId`，优先使用 `BusinessCustomerId`，其次 `VisitId`
- `float totalSeconds`
- `float remainingSeconds`
- `long revision` 或等价的稳定任务版本

保留 `action` 和 `Summary()` 供现有伙伴面板展示。新增 `IReadOnlyList<WorkerTaskSnapshot> GetActiveWorkerTasks()`，避免 Presenter 对每个伙伴重复扫描全部任务列表；现有 `GetWorkerTask(int pokemonId)` 保持兼容。

任务版本只在真正开始新任务时递增。`OnKitchenChanged`、`OnStateChanged` 或 UI 刷新重复触发时，如果 `(workerId, revision)` 未变化，View 不得重启路径和动画。

### 4.2 角色素材共享

将顾客 Presenter 内部的 species 映射抽成共享的 `PokemonWorldVisualCatalog`：

- 持有 `List<SpeciesWorldSprite>` 和大小写不敏感的 species 查找表。
- 提供 `ResolveIdleSprite`、`ResolveWalkFrame` 和 fallback。
- `RestaurantWorldPresenter` 与 `RestaurantStaffPresenter` 引用同一份 catalog，避免把 302 张 sheet 的帧引用在场景中序列化两次。
- `RestaurantWorldSceneBuilder` 在 Editor 中收集并写入 catalog；Runtime 不使用 `AssetDatabase`。

### 4.3 员工 Presenter 与 View

建议新增文件：

- `Scripts/World/RestaurantStaffPresenter.cs`
- `Scripts/World/StaffActorView.cs`
- `Scripts/World/PokemonWorldVisualCatalog.cs`
- `Scripts/World/RestaurantRouteGraph.cs`

`RestaurantStaffPresenter` 订阅：

- `GameManager.OnStateChanged`
- `GameManager.OnLocalStateReset`
- `GameManager.OnBusinessRuntimeReset`
- `KitchenManager.OnKitchenChanged`

职责分工：

| 类型 | 负责 | 不负责 |
|---|---|---|
| `KitchenManager` | 员工分配、计时、顾客状态、chunk 结果 | 世界位置、路径、动画 |
| `RestaurantStaffPresenter` | 员工集合和任务到 View 的幂等映射 | 经济、计时完成、服务端请求 |
| `StaffActorView` | 路径补间、方向帧、道具、VFX、排序 | 修改任务或顾客模型 |
| `RestaurantRouteGraph` | 固定锚点之间的表现路径 | 碰撞、容量、服务耗时 |

### 4.4 布局锚点

`RestaurantLayout` 增加可序列化的员工和路线配置：

- `StaffSpawn`
- `ChefStation[0..14]`
- `WaiterIdle[0..14]`
- `KitchenPass`
- `BarHub`
- `ExpansionAHub`
- `ExpansionBHub`
- 路线节点与无向边

厨师和服务生锚点均准备 15 个，以覆盖 Master 最大登场数下的极端职责分配。实际只激活当前职责需要的锚点；若资产配置缺少锚点，使用确定性扇形 fallback 并打印一次警告，不能把多名员工叠在原点。

`RestaurantLayout.Validate()` 增加以下检查：

- 同类员工锚点索引唯一且连续。
- 所有员工锚点和路线节点位于布局边界内。
- `KitchenPass` 与三个区域 Hub 连通。
- 22 个餐位的 `ApproachGridPosition` 均可从对应 Hub 到达。
- 路线节点和餐位接近点不得落在明确标记的静态阻挡格上。

## 5. 最小路线规则

P6-2 使用固定小型路线图，不使用 NavMesh，也不从像素透明度推断碰撞。

```text
厨师：StaffSpawn -> ChefStation[n]

送餐：WaiterIdle[n]
      -> KitchenPass
      -> BarHub / ExpansionAHub / ExpansionBHub
      -> Seat.Approach
      -> WaiterIdle[n]

清理：WaiterIdle[n]
      -> 对应区域 Hub
      -> Seat.Approach
      -> KitchenPass（交付树果）
      -> WaiterIdle[n]
```

路线节点数量很少，可使用确定性广度优先或 Dijkstra。相同起点和终点必须返回相同路径；相同距离时按节点 ID 排序，避免不同平台选择不同路线。

当前基础送餐和清理逻辑可能只有约 2 秒，远端餐位的真实行走时间可能更长。P6-2 采用以下硬规则：

1. 经营计时开始即表示任务已经开始，路径不能成为前置条件。
2. View 把到达目标的移动控制在首次观察到的剩余时间的 60%–75% 内。
3. 剩余时间不足 0.25 秒时直接到目标点播放一次完成反馈。
4. 任务已完成、目标消失或发生回滚时立即取消旧协程，并按新状态寻路或回待机点。
5. 不因画面追赶任务而修改 `delivery_started_game_hour`、`clear_started_game_hour` 或 chunk 记录。

真正让路径长度影响吞吐量属于 P6-4 的经济和服务端协议设计，不在 P6-2 内暗改。

## 6. 恢复、回滚与切档

### 6.1 本地状态重置

收到 `OnLocalStateReset` 时必须同步完成：

- 停止全部员工移动和 VFX 协程。
- 销毁 `Staff` 下所有角色、托盘、菜品和树果篮对象。
- 清空员工字典、任务 revision 缓存和路线缓存。
- 不在同一帧读取已经清空的旧 `P5State`。

切档流程完成新 token 和 `ApplyRemoteState` 后，Presenter 从新存档的 `PlayerPokemonDto.id` 集合重建。旧存档员工即使 species 相同，也不得复用旧对象身份。

### 6.2 营业运行时回滚

收到 `OnBusinessRuntimeReset` 时立即清除所有员工任务演出；下一帧等待 `CustomerManager` 和 `KitchenManager` 完成自身恢复，再执行一次完整 Reconcile。重复恢复事件不得生成重复员工或重复任务道具。

员工位置和动画进度不写入 PlayerPrefs、数据库或营业 snapshot。恢复后的可信信息是当前阵容、当前 `KitchenManager` 任务和重建后的顾客状态；无法恢复的中间动作直接回到待机表现。

### 6.3 服务端边界

- 本阶段不新增数据库字段、迁移或 HTTP 接口。
- `/game/business/*`、snapshot、chunk 和结算继续是经营权威。
- 空间 Presenter 不重新选择员工；它只显示 `KitchenManager` 已经选中的 `workerId`。
- 空间 Presenter 不根据距离延后任务，也不重新计算体力、职责适性或服务容量。
- `active_roster` snapshot 当前不包含闪光字段，但 `/me` 的 `PlayerPokemonDto` 已包含；员工外观从当前 P5 状态读取即可。若未来要做服务端营业录像，再另行扩充只读 replay 协议。

## 7. 美术素材交付

### 7.0 统一视觉与光影口径

- 运行时场景保持 2:1 等距视角，不使用透视收缩；64×32 地砖和现有 64×64 角色帧是硬尺度基准，不能单独放大某一类素材再靠 Unity 缩放补救。
- 正式方向是明亮、清爽的户外野餐餐厅：草地、木质吧台、织物餐区和厨房器具应形成不同材质与色相，避免整屏只剩单一绿色或棕色。
- 所有 P6-2/P6-3 素材统一使用左上方主光。允许在物体本体内画 1–3 像素接触暗部，但不要烘焙跨格长投影、全屏环境色或夜间蓝色；开灯、投影和昼夜色调统一留给 P6-5。
- `art_direction_restaurant_day.png` 是全幅、不透明的构图参考；其余运行时 PNG 必须透明背景、保持规定画布且禁止自动裁边。
- 单张家具默认通过地面接触点参与 Y 排序。只有角色路线确实会穿过家具轮廓时才拆成 `<name>_back.png` 和 `<name>_front.png`：两层必须使用相同画布和 Pivot，`back` 位于角色后，`front` 只保留需要遮住角色的前沿。首批样张不额外要求拆层，是否拆层由 Unity 合成截图决定。

### 7.1 无需重新提供的素材

以下内容已经具备或应由代码复用，不需要为 P6-2 重做：

- 151 种普通和 151 种闪光的 256×256 四向移动 sheet。
- 厨师和服务生的独立宝可梦本体；职责通过图标、工位和手持道具表达。
- 现有 63 种食材图标和 10 种树果图标。
- 顾客支付后使用的具体树果图标加载逻辑。
- 64×32、PPU=32 的等距网格规范、22 个餐位编号和现有餐位接近点。
- P6-1 的登录门禁、相机取景、顾客 Presenter 和运行时重建路径。

不要把角色 sheet 改成每个职责一份，也不要在角色本体上永久绘制帽子、围裙或托盘；同一个个体可以在非营业期切换职责，职责标识必须可组合。

### 7.2 P0：员工 MVP 必需素材

P6-2a 可以先使用代码占位图开发，不以美术到位作为开工门禁。第 7.4 节的样张通过后，再完成以下 6 张 P0 运行时 PNG：

| 文件名 | 尺寸 | 锚点 | 用途 |
|---|---:|---:|---|
| `ui_role_chef.png` | 16×16 | 中心 | 厨师职责徽标 |
| `ui_role_waiter.png` | 16×16 | 中心 | 服务生职责徽标 |
| `station_stove.png` | 64×96 | `(32,16)` | 厨师灶台/热加工工位 |
| `station_prep.png` | 64×96 | `(32,16)` | 厨师备菜工位 |
| `station_pass.png` | 64×96 | `(32,16)` | 出餐台，服务生取餐起点 |
| `station_berry_crate.png` | 64×96 | `(32,16)` | 服务生交付树果与清理物的区域 |

这里的锚点使用源图片像素坐标，`(32,16)` 表示物体脚点位于画布底部向上 16 像素的中线。画布必须透明，脚点附近需与 64×32 地面菱形接触；不要绘制不可拆分的大面积地板，以便 P6-3 替换地面时继续使用。

### 7.3 P1：任务可读性素材

P0 通过后再提供：

| 素材 | 规格 | 说明 |
|---|---|---|
| 四向托盘 | 每方向 32×32 | `prop_tray_down/left/right/up.png`，与员工方向同步，不画宝可梦本体 |
| 通用菜品 | 32×24 | `prop_dish_generic.png`，第一版不要求每道菜独立世界图 |
| 树果篮 | 32×24 | `prop_berry_basket.png`，表示收果/清理携带物，不替代具体树果图标 |
| 蒸汽 VFX | 每帧 32×32，4 帧 | `vfx_steam_sheet.png`，建议横向 128×32 |
| 清理 VFX | 每帧 32×32，4 帧 | `vfx_clean_sheet.png`，建议横向 128×32 |
| 完成 VFX | 每帧 32×32，4 帧 | `vfx_complete_sheet.png`，建议横向 128×32 |

所有像素素材统一 PNG 透明硬边、PPU=32、Point、Compression=None、Mip Maps 关闭。VFX 不包含文字，单次播放后隐藏，不循环制造持续遮挡。

任务素材的装配规则固定如下：

- `down / left / right / up` 都指屏幕方向，并与现有宝可梦移动表的四行定义一致；四向道具分别导出，不在 Unity 中镜像，以免光向和像素轮廓反转。
- 四张托盘均使用 32×32 画布，携带 Pivot 固定为 `(16,16)`，菜品放置点固定为 `(16,21)`，坐标原点为画布左下角。托盘图内不要画爪、翅膀或宝可梦身体；运行时按方向和角色体型移动整个托盘。
- 三张 VFX sheet 固定为 128×32、横向 4 帧、从左到右播放，单帧 32×32、中心 Pivot、8 FPS、总时长 0.5 秒。蒸汽挂在工位上方，清理挂在餐位接近点，完成反馈挂在任务目标上方；sortingOrder 由运行时代码设置在目标角色/家具之上，不在图片里预留大面积透明高度。

### 7.4 七张样张门禁

在批量绘制完整 P0、P1 和正式环境前，先验收以下 7 张样张；该清单与 `art-spec.md` 和 Unity `Art/README.md` 保持一致：

- 构图参考稿放入仓库 `docs/art-references/p6/`。
- 其余 6 张运行时候选图放入 `unity-client/Assets/_Project/Art/Environment/P6Candidates/StaffMVP/`。
- 两个目录均已预建；候选图不会自动替换当前 `P6Placeholder`，验收通过后再由场景更新器显式接线。

1. `art_direction_restaurant_day.png`：1280×720 白天餐厅构图参考，不导入为运行时 Sprite。
2. `tile_grass_01.png`：64×32 无缝等距地砖。
3. `bar_counter_middle.png`：64×96 单格吧台中段，接触点 `(32,16)`。
4. `station_stove.png`：64×96 厨师工位，接触点 `(32,16)`。
5. `ui_role_chef.png`：16×16 厨师职责徽标。
6. `prop_tray_right.png`：32×32 向右托盘道具。
7. `food_boiled_egg.png`：32×32 第一张菜品样稿。

样张通过后的资产规则：

| 样张 | 通过后最终位置 | 是否计入后续数量 |
|---|---|---|
| `art_direction_restaurant_day.png` | 保留在 `docs/art-references/p6/` | 只作构图基准，不是运行时资产 |
| `tile_grass_01.png` | `unity-client/Assets/_Project/Art/Tiles/` | 计入 P6-3 地面 5 张中的第 1 张 |
| `bar_counter_middle.png` | `unity-client/Assets/_Project/Art/Environment/` | 计入 P6-3 吧台 3 张中的中段 |
| `station_stove.png` | `unity-client/Assets/_Project/Art/Environment/` | 计入 P6-2 P0 的 4 个工位之一 |
| `ui_role_chef.png` | `unity-client/Assets/_Project/Art/UI/` | 计入 P6-2 P0 的 2 个职责徽标之一 |
| `prop_tray_right.png` | `unity-client/Assets/_Project/Art/Environment/` | 计入 P6-2 P1 四向托盘中的右向版本 |
| `food_boiled_egg.png` | `unity-client/Assets/_Project/Art/Food/` | 计入 P6-3 首批 10 道菜中的第 1 张 |

验收通过的样张直接成为正式素材，不重复绘制、不保留第二份同名 PNG。你只需要把首稿放入候选目录；接线时由工程侧在 Unity Project 窗口或通过 `AssetDatabase.MoveAsset` 移到最终目录并保留 `.meta`，避免引用 GUID 变化。

样张验收内容：

- 轮廓、色板和明暗方向与现有宝可梦像素角色协调。
- 地砖连续铺设 5×5 时无裂缝；吧台和灶台使用相同视角、基线和体量，放在 64×32 地面上不漂浮。
- 工位能被角色从前后正确遮挡，脚点不因透明留白产生排序错觉。
- 16×16 徽标在 1280×720 与手机横屏下仍可辨认，但不会遮住角色脸部。
- 托盘放到现有最小和最大体型角色旁都可读，不要求与爪/翅膀逐像素贴合。
- 菜品放在托盘、餐位和 UI 32×32 槽位中均可辨认，且与构图参考的色板和左上方光源一致。
- Unity 实机截图通过后再扩展另三个托盘方向和 VFX，避免批量返工。

### 7.5 P6-3 正式环境第二批

第二批环境素材应在 P6-2 的 Lv1、Master 和手机截图确认构图后再定稿。下表是**数量和命名预案，不是当前生产订单**；现在不要批量绘制。P6-3 开工前由工程侧先导出带网格、接触点、餐位和安全区的 Lv1/Master overlay，再把每张图的最终画布、占格和拆层写成冻结 manifest。

| 类别 | 文件与数量 | 规格 |
|---|---|---|
| 地面 | `tile_grass_01..03`、`tile_kitchen_01..02`，共 5 张 | 每张 64×32，中心 Pivot，无缝铺设 |
| 吧台 | `bar_counter_left/middle/right`，共 3 张 | 每张 64×96，接触点 `(32,16)` |
| 吧凳 | `bar_stool.png`，1 张 | 32×48，接触点 `(16,8)` |
| 固定扩展餐区 | `cloth_expansion_a.png`、`cloth_expansion_b.png`，共 2 张 | 每张暂定 192×96，中心 Pivot；仅对应当前固定布局，最终边界以 overlay 为准 |
| 坐垫 | `seat_cushion_a_<direction>.png`、`seat_cushion_b_<direction>.png`，共 8 张 | 每张 32×24，中心 Pivot；direction 为屏幕方向 `down/left/right/up` |
| 入口 | `environment_entrance.png`，1 张 | 64×96，接触点 `(32,16)` |
| 功能装饰 | 暂定 `prop_storage_shelf.png`、`prop_ingredient_crate.png`、`prop_recycle_bin.png`、`prop_restaurant_sign.png`，共 4 张 | 64×48 至 96×160；最终画布与接触点在 overlay 后冻结；灯具发光和开关态留 P6-5 |
| 状态图标 | `status_waiting/cooking/serving/eating/paid/clearing.png`，共 6 张 | 每张 16×16，中心 Pivot |
| 兜底表现 | `customer_fallback.png`、`shiny_marker.png`、`berry_pile.png`，共 3 张 | 依次 48×48、16×16、32×24，中心 Pivot；替换剩余 P6Placeholder 兜底图 |
| Tier 1 菜品 | `food_<dish_id>.png`，首批 10 张 | 每张 32×32，中心 Pivot |

前景遮挡物与背景装饰必须分层，不把墙、地板、工位和装饰合并为一张不可重排的大图。可旋转的竖直家具需要分别绘制两个等距轴向版本，不能直接旋转 PNG。

P6-3 只替换固定布局美术，不改变座位数量、餐区索引、路线节点或经营容量。可购买餐布的 `1×1 / 1×2 / 2×1 / 3×3` 版本、旋转稿、边缘组合和装饰批量稿等到 P6-4 数据结构定稿后再绘制；灯具亮态、光晕、跨格阴影和夜间调色等到 P6-5 再制作。

## 8. 非目标

P6-2 明确不做：

- 餐布购买、价格、库存、旋转、自由摆放和布局持久化。
- 根据玩家摆放动态生成餐位容量。
- NavMesh、连续碰撞、员工和顾客互相避让。
- 将行走距离计入制作、送餐或清理时间。
- 为 151 种宝可梦制作独立厨师、服务生或持物动作表。
- 自动厨房实体设备和飞行外送角色演出。
- 每一道菜的世界空间成品图。
- 正式墙体拆建、天气、阴影系统、动态灯光和完整夜景。
- 修改员工推荐、职责效率、体力消耗、顾客经济或 chunk 协议。

## 9. 测试计划

### 9.1 EditMode

- 员工锚点索引唯一、连续、在布局边界内，并分别覆盖 15 名厨师和 15 名服务生的极端配置。
- 路线节点 ID 唯一，`KitchenPass` 和三个区域 Hub 连通。
- 22 个 `Seat.ApproachGridPosition` 都有确定性路线。
- 相同职责成员无论 API 数组顺序如何，都按 `pokemon.id` 得到相同锚点。
- `StaffTaskKind` 映射不依赖 `action` 中文字符串。
- 相同 `(workerId, revision)` 的重复快照不会重启表现任务。
- species 普通、闪光、缺图 fallback 的解析正确。
- 路径移动过程中等距 sortingOrder 随位置更新。
- 场景构建器重复运行不产生第二个 `Staff` 根、第二个 Presenter 或重复 catalog 数据。

### 9.2 PlayMode

- 登录前世界隐藏；登录后 `Staff`、`Customers` 与环境一起显示。
- 只生成登场员工，退出阵容的员工被删除；重复状态事件不重复生成。
- 厨师任务显示在正确工位，服务生送餐和清理到达正确餐位接近点。
- 多名厨师和服务生并发时，每个 `pokemon.id` 只有一个 View，任务目标不串座。
- 普通和闪光员工使用正确移动帧；移动方向变化时切换正确帧行。
- 任务结束、目标顾客离开或任务失败时，道具和 VFX 被清除，员工返回待机点。
- 瞬间制作和不足 0.25 秒的任务不会卡住角色或延迟逻辑。
- `OnLocalStateReset` 当帧清空所有员工、道具和协程。
- `OnBusinessRuntimeReset` 当帧清空，下一帧只按恢复后的状态幂等重建。
- 切换到相同 species 但不同 `pokemon.id` 的存档时不复用旧对象。
- chunk 拒绝回滚后没有旧顾客目标、旧托盘、旧树果篮或旧路线协程。

### 9.3 手动验收

- Lv1：至少一名厨师、一名服务生，完整观察制作、送餐、就餐、收果和清位。
- Master：15 名登场员工加最高 22 名顾客，确认角色可辨认、帧率稳定、无大面积标签重叠。
- 覆盖 1×、2×、3×速度，电系瞬间制作、超梦加速、超能力快速服务、自动厨房与 closing。
- 覆盖 1280×720、960×600、常见手机横屏和竖屏；场景非空，厨房和三个餐区均在可用视口内。
- 覆盖营业中断恢复、关闭重开、chunk 拒绝恢复、切档和登出。
- 使用浏览器 WebGL 截图和画布像素检查确认世界不是空白，素材引用未丢失，移动对象没有长期越界。

## 10. 提交拆分与门禁

### 提交 1：P6-2a 员工地基

- `PokemonWorldVisualCatalog`
- 员工和路线锚点数据
- `RestaurantStaffPresenter`、`StaffActorView` 静态待机
- 场景构建器幂等接线
- 锚点、catalog、Roster 映射 EditMode 测试

门禁：员工数量、职责、普通/闪光表现和登出清理正确；不要求任务移动。

### 提交 2：P6-2b 任务演出

- 稳定 `StaffTaskKind` 与任务 revision
- `GetActiveWorkerTasks()`
- 固定路线图、方向动画、托盘/菜品/树果篮/VFX
- 制作、送餐、清理和极短任务测试

门禁：完整营业流程与右侧顾客面板、伙伴任务文本一致，表现不改变 chunk 内容。

### 提交 3：P6-2c 恢复与美术收口

- 本地重置、营业回滚和切档幂等恢复
- 最大员工/顾客并发、排序和多分辨率调整
- P0/P1 素材正式接线
- PlayMode 回归、Runtime/Editor 编译、WebGL 构建和文档摘要更新

门禁：无跨存档员工对象、无回滚残留、无持续异常、WebGL 无缺图或旧资源混用。

P6-2 三个提交全部通过后才开始 P6-3 固定场景正式美术。P6-3 构图稳定后再为 P6-4 设计餐布规格、容量、价格、旋转、通道、寻路和布局存档；P6-5 最后接正式日夜，避免在仍会变化的场景结构上重复制作灯光资源。
