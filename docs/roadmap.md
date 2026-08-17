# 开发路线图（基于 docs/game-design.md 重排）

> 本路线图取代之前「玩家主动点买/做/喂」的最小闭环。设定里游戏是**管理模拟**：休息期经营、营业期由员工自动出餐/送餐。

## 一、设计要点（来自设定）

- **控制模型**：营业时间内玩家**不直接**做餐/送餐，由**员工宝可梦(厨师/服务生)自动**完成；玩家只做有限 UI 交互。玩家的决策权在**休息时间**（采购食材、排食谱、编排登场员工、布置餐位、招募/进化）。
- **一日循环**：现实 24h = 游戏 1 天；1 游戏小时 = 30 秒。默认营业 08:00-20:00；幽灵羁绊可延长到 21:00/22:00/24:00。到当日 snapshot 结束时间后打烊并维持黑夜，玩家点「睡觉吧」进入次日。休息期可编辑餐位/招募进化/编排员工；**仅白天**可买食材。
- **餐位**：开局「吧台」5 位（一阶段偏好）；可放「餐布」扩容（1×1=1 位 / 1×2 或 2×1=2 位 / 3×3≈8–9 位，需考虑进出顺序）；非一阶段偏好餐布。
- **顾客**：每次到访想 1–3 种食物（有最想→想→能的排序）；**刷新必含一种当前可制作**；等待超时离开；支付的树果落在餐位上，**服务生收取并清位**后才能接待下一位。
- **员工**：全员可厨师/服务生（擅长不同）；**只有服务生收树果**；登场员工中若有与顾客同进化链者，该顾客的喜爱度 ×1.3，成本利润 V2 中同链也作为利润增量来源。
- **喜爱度与个体**：招募与进化拆分。招募使用“玩家 × species”的喜爱度，满格后可重复招募同 species 个体，招募成功只清空该 species 的招募喜爱度，图鉴进度仍只按 species 首次登记推进。进化使用玩家拥有的每只宝可梦个体自身喜爱度，满格后玩家手动选择个体和目标下一阶段，进化不扣当前值，只累加新的上限。
- **闪光**：顾客刷新时由服务端判定，默认 1/4096，全图鉴后 1/2048；概率来自 `server/app/balance/game_rules.json`。若闪光顾客被招募，个体和后续进化保留闪光。
- **公式**：树果品种按顾客阶段决定；数量使用 `cost_profit_v2`，先覆盖菜品名义成本，再按阶级利润、评价系数和利润增量来源换算。招募喜爱度与个体进化喜爱度继续以出餐速度档 + 食物偏好档为基础并使用独立倍率。顾客耐心看 `max(防御, 特防)`，评价阈值看 `max(攻击, 特攻)`，阶段越高基础耐心越低。
- **常客/个体/体力**：同 species 可重复招募后，伙伴 UI 改为登场页直接展示个体、未登场页按 species 分组；每个个体有体力，体力上限受 HP 种族值影响，营业/制作/服务消耗体力，休息恢复。常客与个体值在体力系统稳定后继续扩展。
- **弱联机**：租赁（创建/兑换 CDK，见设定末尾 CDK 表）、排行榜。
- **开局**：赠送御三家（妙蛙种子/杰尼龟/小火龙）作为初始员工。

## 二、当前项目状态

- **旧玩法已移除**：早期的「手动买/做/喂/卖」面板闭环（`PicnicLoop` + 4 个操作按钮 + `SampleDataCreator` + 旧文档 `unity-gameplay-loop.md`）已整体删除——与「管理向」设定不符。`GameUI` 裁为纯 HUD，`GameplaySceneBuilder` 重写为「门禁 + 一日循环 + HUD」地基。
- **已落地核心闭环**：登录门禁、一日循环、服务端权威经济、食材购买/预购/原价回收、收集驱动餐厅进度、库存感知顾客点单、服务端顾客票据、闪光/招募/进化、厨师/服务生职责、并行制作/送餐/收果清位、伙伴面板 tab/筛选、属性羁绊 V1、经营状态可读性、客流波峰、就餐占座、随等级扩容的登场伙伴与餐位、批量营业会话协议 P5-5a。
- **当前架构收口**：P5-5a 至 P5-5h-4、P5-5g-3、测试版 UI、P5-5m 账号存档档位和 P6-1 等距营业场景地基均已落地。P6-1 已完成独立世界根、正交像素相机、5–22 位固定映射和顾客占座演出；当前主线进入 P6-2 员工与厨房空间化，自由摆放和正式日夜仍在后续阶段。
- **可复用**：后端(认证/邮箱/经济/DB)、ApiClient、AuthUI、GameManager 经济核心(钱包/树果/食材)、`Shop`/`Inventory`/`Wallet`、`IsometricGrid`、`RestaurantLayout`、`RestaurantWorldPresenter`、排行榜服务(P7 弱联机)。
- **已删除的旧模型**：`CookingStation`/`RecipeDef`(口味食谱)、`PokemonDef`/`PokemonEntity`/`PokemonSpawner`(口味顾客/野生宝可梦)、`PicnicManager`/`PicnicSpot`、`Flavor`/`FlavorUtil`(口味枚举)、`GameClock`。后续阶段按「员工/菜品/餐位」正确模型重建。
- **仍是占位或待建**：餐布自由摆放与布局存档、员工移动和路径表现、自动厨房设备、正式日夜美术、常客/个体值深化、传说特殊事件/特殊招募、租赁 CDK 和排行榜闭环。

## 三、阶段划分

| 阶段 | 内容 | 产出 |
|------|------|------|
| **P0 地基** | 登录门禁（修「未登录看到游戏内容」bug）+ 游戏状态机(AuthGate ↔ Main) + 设定/路线图入库 + 清理旧主动操作占位 | 状态机、门禁、文档 |
| **P1 一日循环** | 日夜(光影占位)、营业/休息状态、「开始营业」「睡觉吧」、时间推进(1h=30s)、08:00–20:00 营业窗口 | DayCycle、AppPhase |
| **P2 餐位 + 顾客** | 吧台 N 位、顾客到访(想吃的食物列表,刷新必含可制作)、占座、等待计时与离开 | Seat、Customer、Spawner |
| **P3 出餐管线(自动)** | 员工(厨师/服务生)分配与调度、自动 做餐→送餐→进食→树果落位→服务生收取→清位；出餐速度/吞吐上限 | StaffAI、KitchenPipeline、Order |
| **P4 经济真闭环** | 树果→卖→币→买食材(食材使用次数)；登场员工编排(休息期)；食谱/菜单设定 | Economy 闭环、StaffRoster、Menu |
| **P5-1 后端进度 + 伙伴最小 UI** | 闪光概率配置、服务端顾客票据、每餐结算、普通同 species 去重招募、个体进化喜爱度、御三家初始个体、伙伴面板最小接入 | game_rules、customer_visits、player_pokemon、PokemonPanel |
| **P5-2 伙伴编排 + UI 完善** | 休息期编辑登场员工、伙伴详情、招募/进化交互完善、成长反馈、后台/登场切换接口 | StaffRoster、Pokemon detail UI |
| **P5-3 公式平衡** | 树果数量迁入配置、评价结算、同链员工 ×1.3 加成、更多菜品 tier 结算 | Scoring/balance config |
| **P5-4a 员工职责闭环** | 厨师/服务生职责、非营业期切换、制作→送餐→结算→收果清位最小闭环 | StaffRole、KitchenPipeline |
| **P5-4b 并行服务 + 羁绊 V1** | 推荐职责、并行厨师/服务生任务、属性羁绊数值修正、Master 传说/秘传入口 | StaffRecommendation、BondModifiers |
| **P5-4b 联调收口** | 切号隔离、伙伴面板 tab/属性/名称筛选、库存不足开店确认、`/game/roster` 空职责兼容 | RuntimeReset、PokemonPanel filters、DayCycle guard |
| **P5-4c 经营可读性** | 顾客状态细化、HUD 营业统计、员工任务展示、厨房/服务瓶颈提示 | Customer state UI、WorkerTaskSnapshot |
| **P5-4d 节奏与经济压力** | 树果收益降档、早餐/午餐/晚餐客流波峰、做菜/送餐/清理变慢、就餐占座 | Rush windows、Eating state、Berry tuning |
| **P5-4e 扩容曲线** | 餐厅每升 1 级登场上限 +1，餐位同步为登场上限 +2，Master 15 只/17 位 | RestaurantProgress capacity |
| **P5-5a 批量营业会话与架构收口** | 服务端营业 session、开店生成整天权威顾客时间线、chunk 时间/倍速校验、断线恢复；Unity 按时间线演出并回传服务/离开结果；补 chunk/finish 幂等、营业期旧接口隔离、确定性拒绝恢复 | BusinessSession、BusinessChunk、customer_timeline、checksum、request_hash |
| **P5-5d Redis 与多 worker 基础设施** | Redis 保存验证码 session、risk_ticket、发码限流和登录失败计数；Docker Compose 增加 Redis；服务端支持 `WEB_CONCURRENCY`，生产只对外开放 Nginx 80/443 | RedisRiskStore、DockerComposeRedis、MultiWorkerRuntime |
| **P5-5e-1 chunk 事务锁** | `/game/business/chunk` 按 player→session 顺序加 MySQL 行锁后检查/写入；重复提交幂等，锁繁忙返回 503 重试 | SessionRowLock |
| **P5-5e-hotfix 批量营业稳定性收口** | 已确认 chunk 重放时只比较 cooked/served/expired 结算内容；忽略 client_summary、speed_segments；重复 cooked/served 同菜品幂等；恢复 cooked 中间态；同步暂停冻结运行时；current 不再恢复旧异常会话 | SettlementReplayFingerprint、RuntimeFreeze、CurrentSessionGuard |
| **P5-5b 结算反馈与一致性** | 顾客级结算回包、乐观树果公式配置化、finish 清理 pending 顾客、开店后端兜底拒绝 | CustomerSettlementFeedback、OptimisticScoringConfig、BusinessStartGuards |
| **P5-5e-2 并发压测** | 多 worker 下验证相同 chunk 并发、不同内容并发、chunk 与 finish 并发、营业期旧接口隔离并发；单 worker/2 workers/4 workers 已通过 | ChunkConcurrentTest |
| **P5-5c-1 服务端经营审计** | accepted chunk 写入 `_audit`，普通拒绝写入 `_last_rejected_chunk_audit`，finish 写入 `_finish_audit`，不同结算内容 replay 记录具体差异 | ChunkAudit、FinishAudit |
| **P5-5c-2 服务端离散模拟器** | 按顾客时间线、员工职责、库存和最短流程耗时验证 cooked/served/expired；厨师/服务生/餐位峰值作为 `_audit.simulation` 推断信号，餐位超峰只 warning 不回退 | BusinessSimulator、SimulationAudit |
| **P5-5c-3 稳定性收口** | 20:00 后 closing chunk 可继续结算；登录恢复时 business session 优先于普通 `session_state`；退出登录/桌面窗口关闭前尽量 flush pending/final chunk；清理 Unity 旧 `UI/Skin/*.psd` 控制台噪音 | ClosingChunkRecovery、BusinessSessionPriority、QuitFlush、UiDefaults |
| **P5-5f 经营调试/可观测 UI** | 普通玩家营业日志、chunk 同步状态、每位顾客结算明细、当日菜品/树果/食材/喜爱度汇总；有 `business_debug` 权限账号额外查看服务端 audit/拒绝原因 | BusinessLogPanel、BusinessDebugPermission、DailyBusinessReport |
| **P5-5g 菜品经济与偏好平衡** | 宝可梦爱吃菜品数据化、菜品收益率差异、每日畅销菜与菜品多样性正向加成；树果品种仍以顾客阶段为主 | SpeciesDishAffinity、DishMarginConfig、DailySpecials、MenuDiversity |
| **P5-5i Chunk 同步节奏优化** | 将批量营业 chunk 目标间隔从 30 秒改为 10 秒；Unity 加初始随机偏移和每段随机抖动，降低退出损失并摊平 2000 人并发提交尖峰 | ChunkCadenceJitter、TenSecondChunk |
| **P5-5j 顾客耐心与评价公式** | 已实现：顾客耐心总额受 `max(防御, 特防)` 影响，评价阈值受 `max(攻击, 特攻)` 影响；批量营业服务端重算权威 `speed_score` | SpeciesPatience、RatingThresholds |
| **P5-5k 重复招募与体力系统** | 已实现：同 species 可重复招募；个体体力上限受 HP 影响；营业固定消耗，制作/送餐/清理按 chunk 员工字段精确消耗体力；伙伴窗口登场页展示个体、未登场页按 species 分组，支持单个/整体一键换班和低体力一键休息；图鉴 tab 展示 151 species 的未解锁/已解锁/已招募状态和已招募详情 | PokemonStamina、SpeciesGroupedPokemonPanel、PokedexTab |
| **P5-5l 传说/秘传入口** | 已实现：stage=4 默认不入池；Master 后按对应属性非 stage=4 图鉴完成度解锁，双属性必须两个属性都完成；5 种秘传调味料 Master 后 60 金币/个、每种每日限购 3 个 | LegendaryUnlockPool、HerbaShop |
| **P5-5g-2 经济基线复盘** | 手测观察通过：当前收益体感可接受，先不做大规模经济调参；最终经济定稿仍放到羁绊 V2 后 | EconomyBaselineReview |
| **P5-5h-1 羁绊 V2 计数/选择/展示** | 已实现：计数改为按不同进化链去重，各属性使用独立最高等级；加入百变怪属性选择和梦幻等级提升；`active_bonds` 展示计数口径、阈值、最高等级、虚拟来源和效果状态 | BondTuningV2 |
| **P5-5h-2a 羁绊 V2 低风险稳定效果** | 已实现：一般耐心、火制作、水送餐/清理、冰冻结、虫到店间隔倍率、岩石阶段2/传说权重按 V2 等级生效；冰系冻结秒数不计入速度评价百分比，chunk audit 记录本段羁绊 modifier | BondEffectsV2a |
| **P5-5h-2a-perf 开店快照性能收口** | 已实现：生成全天 `customer_timeline` 前预计算顾客 species picker，缓存进化链/属性读取；不改协议、不改刷新概率，解决后期账号开店等待过久 | BusinessStartSnapshotPerf |
| **P5-5h-2b 羁绊 V2 剩余稳定效果** | 已实现：电/毒使用确定性随机，电系瞬间出餐、毒系食材回收进入 chunk 权威结算；格斗体力倍率和超能力限定员工送餐/清理/全部体力减免已接入，百变怪所选属性可作为有效属性参与员工效果，体力支持两位小数 | BondEffectsV2b |
| **P5-5h-3 羁绊 V2 收益与事件效果** | 已实现：草 finish 按订单利润日结、飞行外送订单、妖精留客/小费、龙 18:00 后利润倍率进入服务端权威结算、chunk/finish audit、右侧订单栏和营业日志 | BondEffectsV2c |
| **P5-5h-4 羁绊 V2 逻辑版收口** | 已实现并通过当前版本验收：地面逻辑餐位、幽灵 21/22/24 点营业、钢 2/3/5 自动厨房槽、急冻鸟/闪电鸟/火焰鸟/超梦专属效果；正式空间素材留 P6 | BondEffectsV2d、AutoKitchen、ExtendedBusinessHours、LegendaryBonds |
| **测试版稳定性验收** | 当前版本已通过；后续版本继续保留完整营业日、断线/关闭恢复、长营业日、自动厨房并发、传说叠加和多分辨率回归 | ReleaseCandidateChecklist |
| **P5-5g-3 最终经济调平** | 当前版本完成：成本感知利润结算、树果与秘传新价格、等级客流曲线、顾客耐心、职责适性、均衡员工调度和自动经济检查均已落地；旧 active session 保留旧快照规则 | FinalEconomyTuning |
| **测试版 UI/交互收口** | 当前版本完成：UGUI 统一伙伴页主题；HUD/商店/背包/订单/营业日志/登录/弹窗共用主题；营业日志固定 Tab 并合并刷新；一键招募并发与空库存开店提示收口 | ReleaseUiPolish |
| **Windows 测试版部署** | 首轮公网发布完成：Docker Compose 运行 MySQL/Redis/FastAPI/Caddy，Unity WebGL 通过樱花 FRP HTTPS + Proxy Protocol v2 对外开放；正式证书、阿里云 SMTP/滑块验证码、注册与真实玩家 IP 已验证，继续做稳定性观察 | WindowsTestDeployment |
| **P5-5m 账号存档档位** | ✅ 已实现：账号/存档拆分、稳定 `slot_index`、146 门槛、双 token、选档/切档、主档与软删除规则 | AccountSaveSlots |
| **P6-1 等距营业场景地基** | ✅ 已实现：独立世界根、64×32 等距网格、固定五座吧台、5–22 位扩展餐区映射、顾客状态演出和响应式正交相机 | RestaurantWorld、SeatAnchors、CustomerActor |
| **P6-2 员工与厨房空间化** | 在固定布局上投影厨师/服务生个体、职责和当前任务，加入固定员工/厨房锚点、普通厨房工位占位和可恢复的任务演出；钢系自动厨房只保证状态可读，不承诺实体设备，且第一版不改变后端经济与营业时长 | RestaurantStaffPresenter、StaffActor、KitchenAnchors |
| **P6-3 固定场景正式美术** | 在 P6-1/P6-2 固定布局上替换地板、吧台、座位、入口、厨房设备、状态图标与职责道具，补齐菜品和基础 VFX；不引入自由摆放 | RestaurantArtV1、StaffProps、DishVisuals |
| **P6-4 自由摆放、通道与持久化** | 定稿餐布容量/价格/解锁/旋转，加入布局编辑、重叠与通道校验、寻路和服务端布局存档 | LayoutEditor、Pathing、LayoutPersistence |
| **P6-5 正式日夜视觉** | 用正式环境光、阴影、灯具与昼夜素材替换全屏色调占位，并覆盖幽灵延长营业至午夜的完整表现 | DayNightVisual、Lighting、NightVFX |
| **P7 弱联机** | 租赁(CDK 创建/兑换,见设定表)、排行榜 | Rental CDK、Leaderboard（后端接口已部分就绪） |

P6 的当前边界、阶段依赖、素材交付清单与验收口径统一见 [P6 空间化与美术推进计划](p6-spatial-art-plan.md)。每个阶段我交付：**代码 + Unity 端构建器/配置 + 文档 + 联调说明**；你负责按素材清单提供美术、在编辑器微调（沿用登录界面那套协作模式）。

## 四、已确认与待决策

已确认：

1. 营业期为管理向自动经营，玩家不直接做菜/送餐。
2. 员工职责只保留厨师/服务生，不保留机动。
3. 开局御三家登场：妙蛙种子=厨师，小火龙=厨师，杰尼龟=服务生。
4. 餐厅进度由图鉴已登记 species 数派生，招募新 species 和进化登记新 species 推进等级。
5. 传说顾客和秘传调料入口统一要求 Master；当前 Master 由 146 种非 stage=4 图鉴达成，完整 151 图鉴仍用于全图鉴闪光分母等后续目标。
6. P5 阶段登场伙伴和餐位按餐厅等级逻辑扩容：Lv1 为 3 只/5 位，之后每级 +1/+1，Master 为 15 只/17 位；P6-1 已完成餐位固定映射，员工空间表现从 P6-2 开始，自由布局留 P6-4。
7. P5-5 批量营业期间，库存、树果、招募喜爱度和进化喜爱度的唯一权威变更入口是 `/game/business/chunk`；旧实时接口只保留 debug/过渡，并在 active/closing 营业中由后端拒绝。
8. Redis 只作为短期风控/限流共享状态，不保存玩家资产；玩家币、食材、树果、宝可梦、图鉴和 business session/chunk 仍以 MySQL 为唯一权威。
9. P5-5e 后，营业会话写路径使用 MySQL 行锁作为最终并发控制；Redis 不作为 chunk 结算锁。
10. 营业恢复时，`/game/business/current` 的 active/closing 会话优先于普通 `session_state`；营业期普通会话同步不能覆盖 chunk 权威状态。
11. 正常退出登录和桌面窗口关闭会尽量 flush pending/final chunk；客户端也会把本地 pending chunk 存入 PlayerPrefs，下次恢复同一 session 时优先补交。若 Unity Editor Stop Play、进程强杀或断电发生在 pending 落盘前，则只能保留服务端已确认 chunk。
12. P5-5f 调试能力按账号权限控制：`players.permissions.business_debug=true` 才能看到 Unity 调试页并访问 `/game/business/debug/current`；普通玩家只能看经营日志和日结信息。
13. P5-5g 已确认：宝可梦偏好采用“属性/阶段规则 + 少量 species 覆盖”的混合生成；每日畅销菜按当天顾客池/已解锁菜/库存可制作情况生成；多样性第一版只给正向奖励，不做同菜惩罚。当前 151 只偏好快照整理在 [pokemon-dish-affinity.md](pokemon-dish-affinity.md)，后续修改偏好规则时需要同步刷新。
14. P5-5i 已实现并验收：chunk 目标间隔改为 10 秒，客户端加初始随机偏移和 `±2s` 左右常规抖动；抖动只影响提交时机，不改变游戏时间推进和服务端权威校验。实现记录见 [business-chunk-cadence-plan.md](business-chunk-cadence-plan.md)。
15. P5-5j/k/l 顺序已确认：先做顾客耐心与评价公式，再做同 species 重复招募和个体体力，最后做传说/幻兽刷新池与秘传调味料；详细规划见 [p5-5jkl-growth-systems-plan.md](p5-5jkl-growth-systems-plan.md)。
16. 体力系统方向已确认：同 species 可重复招募，伙伴面板登场页直接展示个体并支持单个/整体一键换班和低体力一键休息，未登场页按 species 分组并可展开后台个体；图鉴 tab 展示 151 species，未解锁只显示编号和 `???`，已解锁表示曾增加过招募喜爱度，已招募表示曾拥有/招募/进化登记过；个体体力上限受 HP 种族值影响，营业/制作/送餐/清理消耗体力，动作可按 chunk 员工字段精确统计，休息按上限比例恢复。
17. 传说/幻兽方向已确认并落地：stage=4 默认不进普通池，Master 后玩家集齐对应属性的非 stage=4 宝可梦才加入刷新池；双属性 stage=4 需要两个属性都集齐。五种秘传调味料 Master 后开放购买，60 金币/个，每种按游戏内天数每日限购 3 个。
18. P5-5g-3 已把树果支付切到成本利润 V2：低评价仍回收名义成本，高阶菜提供更高绝对利润和利润率；利润类羁绊不重复放大成本。餐厅等级、虫系和幽灵共同决定客流，员工职责适性与预计体力共同决定任务速度和调度。
19. 羁绊 V2 逻辑版已落地：计数只算不同进化链的登场宝可梦属性；同一进化链对同一属性最多 +1，双属性同时计数，多分支进化按属性去重。各羁绊最高等级以 `docs/羁绊.md` 为准。H-2a/2b/3/4 已让全部初代 151 可触发属性生效；地面只增加逻辑餐位，钢使用逻辑自动槽，幽灵复用现有时间和夜色系统，四种传说专属只按精确 species 登场触发。H-2a-perf 已把开店顾客刷新权重改为预计算并缓存进化链/属性读取。
20. P5-5m 已实现：每个账号默认 1 个主档；`slot_index` 软删除后不复用；任一档图鉴 146 解锁新档，目标档自身 146 才可设主；主档和当前档不可删除；`accounts` 承载账号身份，`players` 保持具体存档语义。详见 [account-save-slots-plan.md](account-save-slots-plan.md)。
21. P6-1 已采用“先固定空间映射、后自由摆放”的拆分：服务端与 `CustomerManager.SeatCount` 继续决定 5–22 位有效容量，Unity 用一个共享 `RestaurantLayout` 映射到五座吧台和两个固定扩展餐区；不新增布局存档或经济规则。
22. P6-2 只把现有员工任务和厨房逻辑投影到固定场景，不让角色移动距离改变权威做菜/送餐/清理时长；P6-3 再替换正式美术，P6-4 才引入自由摆放、通道、寻路和布局存档，P6-5 最后完成正式日夜。详细边界见 [P6 空间化与美术推进计划](p6-spatial-art-plan.md)。

仍待决策：

1. P5-5j 顾客耐心具体系数已落首版：基础阶段耐心、种族值换算斜率、评价阈值上下限仍需要手测微调。
2. P5-5k 体力消耗与恢复数值已落首版：每日固定消耗、厨师/服务生动作消耗、休息恢复量需要结合营业日志继续调参。
3. P5-5h 羁绊 V2 测试重点：幽灵长营业日、钢自动厨房、火焰鸟/龙/草复合收益和超梦动态阈值是否需要调低。
4. Windows 测试版部署：首轮公网入口和 TLS 已完成；仍需完成 24 小时运行、异网/移动端、备份恢复、日志轮转和更新重启演练。
5. P5-5m 后续观察：真机切档、双端登录失效、软删除历史和并发操作的公网回归数据。
6. P6-4 餐布规则：3×3 最终容量、旋转、价格/解锁、重叠、通道和布局持久化仍需在自由摆放前定稿。
7. 常客/个体值：P5-5k 先做体力个体，常客标记、个体值、性格和租赁价值留后续深化。
8. 传说事件：传说宝可梦是特殊点单、特殊营业日，还是地图事件入口。

## 五、P0 已落地（登录门禁 + 游戏状态机）

新增 [GameFlow.cs](../unity-client/Assets/_Project/Scripts/Core/GameFlow.cs)（状态机：Auth↔InGame，管理 `authRoot`/`gameRoot`/`gameWorldRoot` 显隐）。AuthUI 登录成功 → `EnterGame`；LogoutController 登出 → `ExitToAuth`。UGUI 位于 `GameRoot`，P6 世界空间位于独立 `RestaurantWorldRoot`，两者由 GameFlow 统一门禁，初始隐藏。

### 历史构建说明

下面的“删除旧 UI 并执行 `Create Gameplay Scene`”只适用于 P0 早期迁移，**不要对当前 `test2.unity` 执行**。当前场景已经包含完整 UI 与 P6 配置；P6 世界确实缺失时只能使用幂等入口 `PokemonPicnic → P6 → Build or Update Restaurant World`，不能重建整套 Gameplay UI。

> 历史说明：早期「买/做/喂」按钮已被 P4/P5 的商店、员工自动出餐和批量营业管线替换。

## 六、P1 已落地（一日循环）

新增 [DayCycle.cs](../unity-client/Assets/_Project/Scripts/Core/DayCycle.cs)：状态机 `Ready(晨) → [开始营业] → Business(08:00–20:00, 1h=30s) → 20:00 Closed(打烊/夜) → [睡觉吧] → Sleeping(夜→日过渡) → Ready`，第 N 天计数。日夜用一个全屏 `DayNightOverlay`（深蓝 alpha）做色调占位，营业窗口内随小时渐亮/渐暗。暴露 `OnPhaseChanged`/`OnHourChanged` 事件，供后续阶段挂钩（顾客仅 Business 刷新、食材仅白天可买 等）。GameplaySceneBuilder 已把遮罩 + 时钟/阶段/天 + 睡觉吧/开始营业 按钮建到 GameRoot 下并接线。

### Unity 生效
1. 退出 Play，重编译（新增 `DayCycle`）。
2. 删除旧 GameRoot 下内容，重跑 **Create Auth UI** + **Create Gameplay Scene**。
3. Play 登录后：右上「第1天 / 准备营业」+ 居中「开始营业」→ 点进入营业 → 时钟从 08:00 走到 20:00（6 分钟现实时间）→ 自动打烊(夜) → 点「睡觉吧」过夜→日 → 回到准备营业，第2天。

> 历史说明：一日循环已接入服务端会话存档；P5-5a 后正式在线营业由 business session/chunk 维护权威进度。

## 七、P2 已落地（餐位 + 顾客到访）

需求侧完成：顾客在**营业期(`Business`)**内按节奏到访、占座（吧台 5 位）、想吃 1–3 道**具体菜品**（从「生存充饥」10 道里选，按 最想/想/能）、耐心倒计时、超时自行离开。

- 新增：[DishCatalog.cs](../unity-client/Assets/_Project/Scripts/Data/DishCatalog.cs)（生存充饥 10 道静态注册）、[Customer.cs](../unity-client/Assets/_Project/Scripts/Gameplay/Customer.cs)（点单/耐心）、[CustomerManager.cs](../unity-client/Assets/_Project/Scripts/Gameplay/CustomerManager.cs)（到访/占座/等待/离开，订阅 DayCycle）、[CustomerPanel.cs](../unity-client/Assets/_Project/Scripts/UI/CustomerPanel.cs)（顾客列表 UI）。
- CustomerManager/CustomerPanel **不用单例**，改用接线引用 DayCycle/CustomerManager（都在 GameRoot 下，登录后一起激活，避免单例在未激活时自动造重复实例）。
- P2 当时只渲染右侧「顾客列表」面板；P6-1 已补齐俯视斜 45° 固定餐位与顾客占座演出，员工和厨房空间演出仍留 P6-2。
- GameplaySceneBuilder 已把顾客面板 + CustomerManager 建到 GameRoot 下并接线。

### Unity 生效
1. 退出 Play → 重编译。
2. 删旧 GameRoot，重跑 **Create Auth UI** + **Create Gameplay Scene**。
3. Play 登录 → 「开始营业」→ 右侧「顾客」面板开始出现入座顾客（座号/想吃菜/耐心倒计时），超时离开。

## 八、P3 已落地（员工出餐管线）

供给侧完成，与 P2 顾客侧**闭合为核心循环**：营业期厨房自动为等待顾客烹饪「食材够且 ta 想吃」的菜（一次一份、3s 烹饪耗时）→ 出餐 → 顾客满足 → 得树果 → 腾座。当前 P5 规则为：等待中和制作中都会消耗耐心，菜做好进入待送餐后才暂停耐心。

> 历史说明：P3 是早期自动出餐原型。当前 P5-4/P5-5 已替换为厨师/服务生职责、并行任务、就餐占座、收果清位、批量营业 chunk 权威结算；基础耗时以 P5 配置为准。

- 新增：[RecipeBook.cs](../unity-client/Assets/_Project/Scripts/Data/RecipeBook.cs)（tier-1 十道菜的食材表，按 food-recipes.md）、[KitchenManager.cs](../unity-client/Assets/_Project/Scripts/Gameplay/KitchenManager.cs)（自动出餐管线 + 起始食材播种）。
- Customer 加 `BeingServed`，用于菜品做好后的待送餐/送餐/就餐/清理阶段暂停耐心；制作中不设置 `BeingServed`，仍会消耗耐心。
- 起始食材**播种**（P3 临时，每料×5）；真正「休息期买食材 / 卖树果」放 P4。
- P3 当时树果暂用通用 key `berry`；P5 已按阶段与成本利润公式细化。员工任务逻辑也已完成，但员工个体的场景角色与动作仍留 P6-2。
- GameplaySceneBuilder 已把 KitchenManager 建到 GameRoot 并接线 customerManager。

### Unity 测试
1. 退出 Play → 重编译 → 删旧 GameRoot → 重跑 **Create Gameplay Scene**。
2. Play → 登录 → 「开始营业」→ 右侧顾客入座 → Console 出现「开始烹饪…/出餐…→ 顾客满足 +1 berry」→ 左上 HUD 食材减少、树果增加、顾客被满足后离座。食材耗尽后新顾客等不到菜会超时离开。

P4 经营期经济已经完成并被 P5/P5-5 批量营业体系承接。

## 九、补充机制：151 宝可梦图鉴 + 属性羁绊

> 决策（已确认）：属性用**宝可梦官方 18 属性**（火/水/草/电/冰/格斗/毒/地面/飞行/超能/虫/岩/幽灵/钢/普通/恶/龙/妖精）；**羁绊只算员工阵容组合**（哪些属性/进化链同时登场），不算员工×顾客匹配。

**两块分别放在：**

| 块 | 放在哪 | 为什么 |
|----|--------|--------|
| **图鉴数据层（151 种）** | **P4 之后、P5 之前**（独立数据层） | P5 招募/进化必须靠种类+进化链；顾客身份/御三家也用。是数据地基，不挡 P3/P4 |
| **属性羁绊系统** | **P5-4b 已落地 V1** | 羁绊=员工阵容的属性组合联动；当前已实现可由现有系统承载的数值效果，空间/夜间/设备等效果留 P6/P7 |

**图鉴数据模型（建议）**：`Pokemon(id, 中文名, 类型[1-2], 进化上一阶段id, 下一阶段id, 阶段数, 基础数值...)`。
- 151 条量大，**先定结构 + 填一小批**（御三家及其进化 + 常见十几只 ≈ 20–30 只），随 P5/P6 逐步补到 151。
- 像食谱一样**表格驱动**：你给 `pokemon.xlsx`（列=id/名称/类型/进化链/阶段/数值），我生成数据模型，避免硬编码 151 条。

**羁绊 V1（已落地）**：按登场员工属性计数触发全局加成，例如火系缩短做菜时间、水/超能力缩短服务或清理时间、草系提高树果倍率、虫系影响客流、冰系提供初始耐心冻结。依赖空间、夜间、设备、疲劳或特殊事件的效果留到 P6/P7。

**羁绊 V2（P5-5h-1/H-2a/H-2b/H-3/H-4 逻辑版已落地）**：按不同进化链统计属性计数，同一进化链对同一属性最多 +1；双属性同时计数，伊布等多分支进化按属性去重。不同羁绊有自己的最高等级。百变怪提供玩家选择的虚拟属性计数，梦幻提供超能力计数并可提升一个羁绊等级。全部初代 151 可触发属性已进入服务端权威逻辑；正式空间素材留 P6。详见 [羁绊.md](羁绊.md)。

**修订后的阶段顺序**：
```
P3 出餐 → P4 经济 →【图鉴数据层:151宝可梦】→ P5-1~P5-5g 基础经营 → P5-5j 顾客难度 → P5-5k 重复招募/体力 → P5-5l 传说/秘传 → P5-5h-1/2/3/4 羁绊 V2 逻辑版 → P5-5g-3 最终经济调平 → 测试版 UI/交互收口 → Windows 公网测试服首轮发布 → P5-5m 账号存档档位 → P6-1 等距营业场景地基 →【当前：P6-2 员工与厨房空间化】→ P6-3 固定场景正式美术 → P6-4 自由摆放/通道/寻路/持久化 → P6-5 正式日夜 → P7 联机
```
