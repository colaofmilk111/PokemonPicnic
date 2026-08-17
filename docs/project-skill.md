# PokemonPicnic 项目技能文件

> **一页掌握项目全貌**——架构、进度、约定、如何运行、下一步。任何新会话从此文件快速进入。
> 最后更新：2026-07-17。当前主线：P5-5m 和 P6-1 已实现，正在推进 P6-2 员工与厨房空间化；存档档位、公网稳定性和经济数据继续作为并行回归，不再作为 P6 前置门禁。

---

## 一、项目概述

2D 像素风俯视斜 45° 模拟经营。三小只在森林开餐厅，为到访的宝可梦做食物、提供野餐，赚树果换币、买食材，循环经营。弱联机（租赁/排行榜）。

| 层 | 技术栈 |
|----|--------|
| 游戏前端 | Unity 2022.3.62f2c1（中国版），URP 2D，导出 WebGL |
| 后端 | Python FastAPI + MySQL 8（权威数据）+ Redis（验证码/限流短期状态，本地 Docker 或直连） |
| Web 宿主 | 原生 HTML/CSS/JS（响应式加载 Unity WebGL） |
| 仓库 | https://gitee.com/colaofmilk/PokemonPicnic |

## 二、目录结构

```
PokemonPicnic/
├── server/          FastAPI 后端（Python）
│   ├── app/
│   │   ├── api/         路由(auth/game/leaderboard)
│   │   ├── models/      ORM(player/email_code/leaderboard)
│   │   ├── schemas/     Pydantic DTO(player/economy/common/leaderboard)
│   │   ├── services/    业务(economy 买卖校验/email 验证码/pokemon_progress)
│   │   ├── balance/     平衡配置(game_rules.json，含闪光概率)
│   │   ├── core/        (deps 依赖注入/security JWT)
│   │   ├── config.py    配置(从 .env 读)
│   │   ├── database.py  SQLAlchemy 引擎/会话
│   │   └── main.py      FastAPI 入口
│   ├── .env             本地配置（gitignore，含 MySQL/SMTP/Gitee Token）
│   ├── requirements.txt
│   ├── dev_run.sh       本地前台启动脚本
│   └── restart_backend.sh 本地后端重启脚本（清进程、bootstrap、启动、探活）
├── unity-client/    Unity 项目（URP 2D）
│   └── Assets/_Project/
│       ├── Scripts/
│       │   ├── Core/        GameManager/DayCycle/GameFlow/Singleton
│       │   ├── Data/        静态数据(DishCatalog/RecipeBook/IngredientCatalog/BerryCatalog)
│       │   ├── Economy/     Wallet/Inventory/Shop
│       │   ├── Gameplay/    Customer/CustomerManager/KitchenManager
│       │   ├── Network/     UnityHttpClient
│       │   ├── Online/      ApiClient/Dtos/LeaderboardService
│       │   ├── UI/          AuthUI/GameUI/ShopPanel/InventoryPanel/CustomerPanel/Toast/ClickAbsorber/LogoutController
│       │   ├── Editor/      AuthUIBuilder/GameplaySceneBuilder/DevTools
│       │   ├── Grid/        IsometricGrid(等距坐标转换，P6用)
│       │   └── PokemonPicnic.Runtime.asmdef
│       ├── Art/         美术素材(Pokemon/Food/Ingredients/Berries/Tiles/Environment/UI/VFX)
│       ├── ScriptableObjects/
│       └── Scenes/
├── web-host/        响应式 HTML 容器（加载 Unity WebGL）
├── docs/            所有文档
│   ├── game-design.md       游戏玩法设定（背景/机制/公式/员工/一日循环）
│   ├── roadmap.md           开发路线图(P0-P7 + 图鉴 + 羁绊)
│   ├── food-recipes.md      50道菜+63种食材+定价
│   ├── pokemon-data.md      151只宝可梦(18属性/进化链/速度/阶段)
│   ├── pokemon-species-summary.md  当前运行时宝可梦总表(生成文件)
│   ├── pokemon-species-summary.csv 当前运行时宝可梦总表CSV(生成文件)
│   ├── berry-data.md        10种树果+卖价
│   ├── ingredient-prices.md 63种食材定价表
│   ├── economy-model.md     经济模型(成本/利润率/定价公式)
│   ├── pokemon-dish-affinity.md 151只宝可梦菜品偏好快照(P5-5g)
│   ├── business-start-performance-plan.md 开店快照性能收口(P5-5h-2a-perf)
│   ├── art-spec.md          美术规范(PPU=32/等距瓦片64×32/命名)
│   ├── api-contract.md      前后端 REST 契约
│   ├── architecture.md      架构与数据流
│   └── unity-setup.md       Unity 项目搭建步骤
├── docker-compose.yml   MySQL + FastAPI 一键启动
└── .gitignore
```

## 三、后端 API 契约

Base URL: `http://127.0.0.1:8000/api/v1`

| 方法 | 路径 | 说明 | 鉴权 |
|------|------|------|------|
| POST | `/auth/captcha/session` | 创建阿里云拼图验证码会话 | 否 |
| GET | `/auth/captcha/page` | Web/H5 拼图验证码承载页 | 否 |
| POST | `/auth/captcha/verify` | 服务端校验阿里云验证码并签发 risk_ticket | 否 |
| GET | `/auth/captcha/session/{id}` | Unity Editor 轮询验证码结果 | 否 |
| POST | `/auth/send-code` | 发验证码(register/reset)，启用风控时需 risk_ticket | 否 |
| POST | `/auth/register` | 注册(邮箱+验证码+用户名) | 否 |
| POST | `/auth/login` | 登录(用户名+密码) | 否 |
| POST | `/auth/reset-password` | 找回密码(邮箱+验证码) | 否 |
| GET | `/auth/save-slots` | 获取未删除档位摘要 | 账号 token |
| POST | `/auth/save-slots/select` | 选择档位并签发存档 token | 账号 token |
| POST | `/auth/save-slots/create` | 创建全新档位 | 账号 token |
| POST | `/auth/save-slots/set-main` | 设置主档 | 账号 token |
| POST | `/auth/save-slots/delete` | 软删除非主、非当前副档 | 账号 token |
| GET | `/game/me` | 当前玩家完整状态 | 是 |
| POST | `/game/sync` | 存会话存档(防时间倒退) | 是 |
| POST | `/game/business/start` | 创建批量营业会话，锁定阵容/库存/规则快照 | 是 |
| POST | `/game/business/chunk` | 提交一段营业 chunk，服务端校验倍速分段和 checksum 并权威结算 | 是 |
| GET | `/game/business/current` | 重连恢复当前营业会话或获取超时状态 | 是 |
| POST | `/game/business/finish` | 结束营业会话，返回最终库存/树果/P5 状态 | 是 |
| POST | `/game/buy-ingredient` | 买食材(服务端权威扣币加料) | 是 |
| POST | `/game/buy-ingredients` | 原子购买预购单中的食材组合 | 是 |
| POST | `/game/buy-dish` | 按菜品原子购买所需食材 | 是 |
| POST | `/game/cook-dish` | 做菜扣食材(服务端权威) | 是 |
| POST | `/game/sell-berries` | 卖树果(服务端权威计价) | 是 |
| POST | `/game/sell-ingredient` | 按原始买入价回收背包食材 | 是 |
| POST | `/game/earn-berries` | 得果(服务端只增) | 是 |
| POST | `/game/customers/spawn` | P5 服务端生成顾客票据(species/闪光/点单) | 是 |
| GET | `/game/customers/recruitable` | 恢复已结算且可招募顾客 | 是 |
| POST | `/game/customers/abandon` | 标记等待顾客离开/超时 | 是 |
| POST | `/game/customers/settle` | P5 顾客结算(树果/招募喜爱度/个体喜爱度) | 是 |
| POST | `/game/roster` | 切换登场伙伴阵容/职责 | 是 |
| POST | `/game/recruit` | 招募已结算顾客；同 species 可重复招募 | 是 |
| POST | `/game/evolve` | 手动进化指定宝可梦个体 | 是 |
| GET | `/pokemon/species` | 151只宝可梦图鉴列表(type/stage/q过滤) | 否 |
| GET | `/pokemon/species/{id}` | 单只宝可梦图鉴条目 | 否 |
| GET | `/leaderboard` | 排行榜 | 否 |

## 四、数据库表（MySQL）

| 表 | 说明 |
|----|------|
| `players` | id/username(唯一)/email(唯一)/password_hash/coins/berries(JSON)/ingredients(JSON)/session_state(JSON)/created_at |
| `email_codes` | 邮箱验证码(sha256存储/5分钟过期/自动清理) |
| `leaderboard_entries` | 排行榜(P7用) |
| `player_species_affection` | 招募喜爱度：player × species，招募后只清该 species |
| `player_pokemon` | 玩家拥有的宝可梦个体；同 species 可重复拥有；含 is_shiny、进化喜爱度、is_active、staff_role、stamina/max_stamina（两位小数） |
| `player_pokedex_species` | 曾登记过的 species；用于图鉴进度和全图鉴闪光倍率 |
| `player_customer_visits` | 服务端顾客票据；保存 species、is_shiny、点单、状态 |
| `player_business_sessions` | P5-5a 批量营业会话；保存快照、规则版本、seed、last_confirmed_game_hour、checksum、状态 |
| `player_business_chunks` | P5-5a 已确认营业段；保存倍速分段、客户端摘要、服务端摘要、checksum 链 |

## 五、Unity 关键脚本职责

### Core
| 脚本 | 职责 |
|------|------|
| `GameManager` | 单例。持有 Wallet/berries/ingredients；启动拉取服务端状态；定时存会话；买卖走服务端权威；P5-5a 维护批量营业 session/chunk/checksum/倍速分段/失败重试，并缓存待提交的顾客服务/离开结果 |
| `DayCycle` | 一日循环状态机(Ready→Business→Closed→Sleeping→Ready)；时间推进(1h=30s)；倍速(Time.timeScale)；软打烊(20:00后不接新客，等清空)；开始营业前体力 0 与库存不足二次确认；P5-5a 开店先 start session，营业中 tick chunk，打烊 finish session |
| `GameFlow` | Auth↔InGame 门禁(控制 authRoot/gameRoot 显隐) |
| `Singleton<T>` | 轻量单例基类 |

### Data（静态注册表）
| 脚本 | 内容 |
|------|------|
| `DishCatalog` | 50道菜(id/displayName/tier)，按餐厅进度解锁 |
| `RecipeBook` | 50道菜食材表 + RealCost(实际单价和) + CraftableCount(已有食材可做几份) |
| `IngredientCatalog` | 63种食材买入价(按档次+使用次数定价) + tier 解锁元数据 |
| `BerryCatalog` | 10种树果经营平衡卖价 + 顾客结账树果展示 |

### Gameplay
| 脚本 | 职责 |
|------|------|
| `Customer` | 顾客数据(想吃菜品/耐心/座位/服务端 visit_id/business_customer_id/species/is_shiny/可招募/服务状态/待收树果) |
| `CustomerManager` | 营业期到访/占座/耐心倒计时/超时离开；旧实时模式在线时拿服务端票据；P5-5a 批量模式只按 `snapshot.customer_timeline` 生成服务端指定顾客，不打 `/customers/spawn` |
| `KitchenManager` | 员工服务闭环(厨师制作→待送餐→服务生送餐→就餐→待清理→收果清位)；旧实时模式送餐后 settle；P5-5a 批量模式本地预扣食材，清理完成后把 served/expired 顾客结果交给 chunk 权威确认 |

### Online
| 脚本 | 职责 |
|------|------|
| `ApiClient` | REST 客户端(UnityWebRequest封装)；JWT 持久化(PlayerPrefs)；LastErrorDetail/LastStatusCode 透传后端错误 |
| `Dtos` | 前后端 DTO 镜像(snake_case)；含 SessionState、P5 顾客/个体/图鉴 DTO、P5-5a BusinessSession/Chunk DTO |

### UI
| 脚本 | 职责 |
|------|------|
| `AuthUI` | 登录/注册/找回三面板(legacy InputField)；发码前阿里云拼图验证码；登录失败风险触发拼图；唯一性前置校验 |
| `ShopPanel` | 食材商店(按菜品/按食材购买/食材回收三 tab)；购买按已解锁 tier 过滤，回收只列背包内有库存且有价格的食材并按原价结算；点项弹数量弹窗与二次确认 |
| `InventoryPanel` | 背包(食材/树果双tab)；两列滚轮；OnStateChanged 自动刷新 |
| `CustomerPanel` | 右侧顾客列表(餐号/座位/想吃菜/耐心/服务状态/就餐倒计时/待清理树果)；运行时动态卡片 |
| `PokemonPanel` | P5 伙伴面板：按登场伙伴/未登场伙伴/可招募伙伴/餐厅信息/图鉴分 tab 展示；登场页直接展示个体，支持单个/整体一键换班和低体力一键休息，未登场页按 species 分组；图鉴 tab 缓存 151 条 species 目录，按“未解锁/已解锁/已招募”展示，未解锁只显示编号和 `???`，已招募 species 可查看详情；支持筛选、职责切换、招募、进化、查看员工当前任务 |
| `Toast` | 全局提示(blocksRaycasts=false 不挡点击)；2.5s 淡出 |
| `ClickAbsorber` | 吞点击防冒泡(IPointerClickHandler 空实现) |
| `BusinessLogPanel` | 营业概览/顾客明细/同步/调试；Tab 固定复用，营业状态事件合并刷新并保留各页滚动位置；可从服务端恢复当日已确认日志 |
| `GameUI` | 固定 HUD 信息面板(金币 + 背包/伙伴/营业日志入口 + 营业统计/瓶颈提示)；不再保留无内容的左下状态条 |
| `UiDefaults` | 全局 UGUI 主题颜色与 Button/InputField/Dropdown/ScrollRect/Slider 样式 helper；运行时面板和场景生成器共用 |

### Editor（菜单脚本，编辑模式运行）
| 脚本 | 菜单 | 作用 |
|------|------|------|
| `AuthUIBuilder` | PokemonPicnic → Create Auth UI | 一键生成登录/注册/找回界面 + TopBar + 全接线 |
| `GameplaySceneBuilder` | PokemonPicnic → Create Gameplay Scene | 一键生成 GameRoot(日夜/HUD/DayCycle/商店/背包/顾客/管理器/Toast) + 全接线 |
| `DevTools` | PokemonPicnic → Clear Saved Login | 清 PlayerPrefs 中的 token |

## 六、编辑器菜单一览

| 菜单项 | 作用 |
|--------|------|
| PokemonPicnic → Create Auth UI | 生成登录界面 |
| PokemonPicnic → Create Gameplay Scene | 生成游戏主界面(含全部 UI + 管理器) |
| PokemonPicnic → Clear Saved Login (PlayerPrefs) | 清登录 token |
| PokemonPicnic → Clear ALL PlayerPrefs | 清全部本地缓存 |

## 七、经济模型

```
收入：P5 顾客结算按 species 阶段给树果品种，数量 = (出餐速度分 + 偏好分) × balance 倍率
成本：食材按单价买(按餐厅 tier 解锁)，菜成本=食材实际单价之和
补货：按食材/按菜品两种购买方式，均走服务端权威
```

- 食材定价：档次基础价(T1=2/T2=4/T3=7/T4=11/T5=17) + 使用次数加成(≤2→0, 3-5→+1, 6+→+2)
- P4 旧 `earn-berries` 仍保留作兼容/离线兜底；正式在线顾客应走 `/game/customers/settle`
- P5 树果数量、喜爱度增长、同链加成、伙伴成长倍率已迁入 `server/app/balance/game_rules.json`
- 详见 `docs/economy-model.md`

## 八、存档机制

| 数据 | 何时存 | 防作弊 |
|------|--------|--------|
| 币 | 买/卖/按菜品购买时实时 | 服务端校验余额并权威扣加 |
| 食材 | 买入/做菜时实时 | 服务端校验余额/库存，做菜扣料不经 `/sync` |
| 树果 | 得果时实时 | 服务端只增(earn-berries) |
| 会话(天/阶段/时刻) | 定时30s + 阶段切换 + 登出/退出 | 服务端禁止时间倒退 |
| P5 顾客/招募/进化(旧实时) | spawn/settle/recruit/evolve 动作实时 | 服务端生成票据与判定闪光，客户端只展示结果 |
| P5-5a 批量营业 | start 时锁快照并生成整天顾客时间线；每段 chunk 回传 served/expired 结果并确认后落库；finish 返回最终状态 | checksum 链 + 倍速分段校验；未确认 chunk 不落库，断线只恢复最后确认时间 |

- 切用户不串档：OnAuthOk 先 ResetLocalState 再 ApplyRemoteState + 立即 Restore
- `_sessionReady` 标志防恢复前误覆盖

## 九、如何运行

### 后端
```bash
cd server
cp .env.example .env   # 按需改
bash dev_run.sh         # 启动(读取 .env)
bash restart_backend.sh # 重启到后台并自动探测 /openapi.json
# http://127.0.0.1:8000/docs
```

### Unity
1. Unity Hub 打开 unity-client（版本 2022.3.62f2c1）
2. PokemonPicnic → Create Auth UI
3. PokemonPicnic → Create Gameplay Scene
4. 检查 ApiClient BaseUrl = http://127.0.0.1:8000/api/v1
5. Play

### 场景层级（重跑构建器后应为）
```
Canvas
├─ AuthUI (登录/注册/找回)
├─ TopBar (退出登录)
└─ GameRoot (未登录隐藏)
    ├─ DayNightOverlay
    ├─ HUD (💰 + 背包按钮)
    ├─ DayCycle (时钟/阶段/天 + 按钮)
    ├─ CustomerPanel (右侧)
    ├─ ShopPanel (模态，初始隐藏)
    ├─ InventoryPanel (模态，初始隐藏)
    ├─ CustomerManager
    └─ KitchenManager
GameManager / GameFlow / ApiClient / Shop (场景根级)
EventSystem / Main Camera
```

## 十、开发进度

| 阶段 | 状态 | 内容 |
|------|------|------|
| 地基 | ✅ 提交 | 登录/注册/找回(邮箱验证码+阿里云 SMTP 真发信)、MySQL |
| P0 | ✅ 提交 | 登录门禁(GameFlow) |
| P1 | ✅ 提交 | 一日循环(营业/打烊/睡觉/倍速/软打烊) |
| P2 | ✅ 提交 | 顾客到访+餐位(占座/等待/离开) |
| P3 | ✅ 提交 | 出餐管线(自动烹饪→满足→得果→腾座) |
| P4初 | ✅ 提交 | 树果/食材数据+定价、商店面板、背包、Toast |
| P4完整 | ✅ 提交 | 服务端权威买卖/做菜扣料、earn-berries 限制、防倒退、按菜品购买、三 Tab 食材商店、切用户不串档 |
| **图鉴层** | ✅ 提交 | 后端 species catalog + API（151只，stage=4 为传说/幻之宝可梦） |
| **P5-0** | ✅ 提交 | 种族值接入 species catalog；喜爱度上限/目标天数参数 |
| **P5-1** | ✅ 提交 | 闪光概率配置、服务端顾客票据、招募、个体进化喜爱度、伙伴面板最小接入、御三家初始个体 |
| **P5-1 调试收口** | ✅ 提交 | 在线模式禁止本地假顾客；结算失败不再伪装得果；每餐成长日志；状态整包刷新后通知 UI |
| **P5-2** | ✅ 提交 | 伙伴编排/登场切换接口与 UI、伙伴详情、可招募顾客恢复、超时票据清理 |
| **P5-3 初** | ✅ 提交 | 树果/喜爱度倍率配置、评价结算、同链员工 ×1.3 加成、初期顾客池限制 |
| **P5-3 收口** | ✅ 提交 | 收集驱动餐厅等级、顾客池/菜谱/食材/容量/登场上限解锁、更多菜品 tier 结算 |
| **P5-4a** | ✅ 提交 | 厨师/服务生职责、非营业期切换、制作→送餐→结算→收果清位最小闭环 |
| **P5-4b** | ✅ 提交 | 推荐职责、并行厨师/服务生任务、属性羁绊 V1、Master 传说/秘传入口 |
| **P5-4b 联调收口** | ✅ 提交 | 切号本地运行状态隔离、伙伴面板 tab/属性/名称筛选、开店库存不足二次确认、`/game/roster` 兼容 `staff_roles=null` |
| **认证风控** | ✅ 提交 | 邮箱验证码前置阿里云 Web/H5 拼图验证；Unity Editor 外部浏览器验证；登录连续失败后要求 `risk_ticket` |
| **P5-4c** | ✅ 提交 | 经营可读性：顾客状态细化、HUD 营业统计、员工任务展示、厨房/服务瓶颈提示 |
| **P5-4d** | ✅ 本地已实现 | 经营节奏与经济压力：树果收益降档、早餐/午餐/晚餐客流波峰、做菜/送餐/清理变慢、就餐占座 |
| **P5-4e** | ✅ 本地已实现 | 餐厅每升 1 级登场上限 +1，餐位同步扩容为“登场上限 +2”，Master 为 15 只登场/17 位 |
| **P5-5a** | ✅ 本地已实现 | 批量营业会话协议：后端 session/chunk/finish/current + 整天权威顾客时间线 + Unity 按时间线演出、倍速分段、chunk 同步、失败暂停重试；已补 chunk/finish 幂等、营业期旧接口隔离、确定性拒绝后恢复 |
| **P5-5d** | ✅ 本地已实现 | Redis 接入验证码 session、risk_ticket、发码限流、登录失败计数；Docker Compose 增加 Redis；服务端支持 `WEB_CONCURRENCY` 多 worker 参数 |
| **P5-5e-1** | ✅ 本地已实现 | Business chunk 事务保护：按 player→session 顺序加 MySQL 行锁，锁内检查/写入 chunk；重复提交幂等，锁繁忙返回 503 供客户端重试 |
| **P5-5e-hotfix** | ✅ 本地已实现 | 批量营业稳定性收口：修复 `suspicious` 误报；重复 cooked/served 同菜品幂等；恢复 cooked 中间态；同步暂停冻结顾客/厨房；`current` 不再恢复旧异常会话 |
| **P5-5b** | ✅ 本地已实现 | 顾客级结算回包、乐观树果公式配置化、打烊清理 pending 顾客、开店后端兜底拒绝 |
| **P5-5e-2** | ✅ 本地已验收 | 多 worker 并发压测：相同 chunk 并发、不同内容并发、chunk 与 finish 并发、业务写入与营业期隔离并发；单 worker/2 workers/4 workers 已通过 |
| **P5-5c-1** | ✅ 本地已实现 | chunk 审计日志、普通拒绝审计、打烊 finish 审计、不同结算内容重放的具体差异摘要 |
| **P5-5c-2** | ✅ 本地已实现 | 服务端离散经营模拟器替换粗粒度产能校验；按时间线/职责/餐位/库存验证 cooked/served/expired，并写入 `_audit.simulation` |
| **P5-5c-3** | ✅ 本地已实现 | 稳定性收口：20:00 后 closing chunk 结算、business session 优先恢复、退出登录/桌面关窗前 flush、Unity 旧 UI/Skin 资源报错清理 |
| **P5-5f** | ✅ 已提交 | 经营调试/可观测 UI：普通玩家营业日志/结算明细/日结汇总/同步状态；本地缓存缺失时可从 `/game/business/log/current` 按服务端 accepted chunk 恢复；`permissions.business_debug=true` 账号额外查看 chunk/audit/拒绝原因 |
| **P5-5g** | ✅ 已提交 | 菜品经济与偏好：混合生成宝可梦爱吃菜品、菜品收益倍率、每日畅销菜、多样性正向奖励、营业日志展示奖励来源 |
| **P5-5i** | ✅ 已提交 | Chunk 同步节奏优化：目标间隔从 30 秒改为 10 秒，Unity 加初始随机偏移和常规抖动，降低恢复/退出损失并摊平并发提交尖峰 |
| **P5-5j** | ✅ 已提交 | 顾客耐心与评价公式：耐心总额受 `max(防御, 特防)` 影响，评价阈值受 `max(攻击, 特攻)` 影响；批量营业由服务端按做好时剩余耐心重算权威 `speed_score` |
| **P5-5k** | ✅ 已提交 | 同 species 重复招募与体力：个体体力上限受 HP 种族值影响，营业/制作/服务消耗体力，伙伴窗口登场页展示个体、未登场页按 species 分组，支持单个/整体一键换班和低体力一键休息；图鉴 tab 展示 151 species 三态与详情 |
| **P5-5l** | ✅ 已提交 | 传说/幻兽刷新池与秘传调味料：stage=4 默认不入池；Master 后按属性图鉴完成度解锁，双属性需两个属性都完成；五种秘传调味料 60 金币/个、每种每日限购 3 个 |
| **P5-5g-2** | ✅ 手测通过 | 经济基线复盘：当前收益体感可接受，先不做大规模调参；最终经济定稿仍放到羁绊 V2 后 |
| **P5-5h-1** | ✅ 已提交 | 羁绊 V2 计数/选择/展示：按不同进化链统计属性计数，各属性使用独立最高等级；`active_bonds` 展示计数口径、阈值、最高等级、百变怪虚拟计数和梦幻等级提升来源 |
| **P5-5h-2a** | ✅ 已提交 | 羁绊 V2 低风险稳定数值效果：一般耐心、火制作、水送餐/清理、冰冻结、虫到店间隔倍率、岩石阶段2/传说权重已按 V2 等级接入，并写入 chunk audit |
| **P5-5h-2a-perf** | ✅ 已提交 | 开店快照性能收口：批量营业生成全天 `customer_timeline` 前预计算 species picker，缓存进化链/属性读取；Master 全图鉴测试账号 `_build_snapshot` 已从秒级降到 0.1 秒内 |
| **P5-5h-2b** | ✅ 已提交 | 羁绊 V2 剩余稳定效果：电/毒确定性随机、格斗体力倍率、超能力限定员工送餐/清理与全部体力减免已接入，并写入 chunk audit |
| **P5-5h-3** | ✅ 已提交 | 羁绊 V2 收益与事件效果：草 finish 按订单利润日结、飞行外送订单、妖精留客/小费、龙 18:00 后利润倍率已接入，并写入 chunk/finish audit 与营业日志 |
| **P5-5h-4** | ✅ 已验收 | 地面逻辑餐位、幽灵 21/22/24 点营业、钢 2/3/5 自动厨房槽、急冻鸟/闪电鸟/火焰鸟/超梦专属效果已接入；午夜终点 chunk、收尾时间显示和恢复边界已收口；正式空间素材留 P6 |
| **测试版稳定性验收** | ✅ 当前版本通过 | 完整营业日、长营业日、断线恢复、自动厨房、传说叠加及近期 UI/结算修复已完成当前轮验收 |
| **P5-5g-3** | ✅ 当前版本完成 | 最终经济调平：新营业会话使用成本感知利润结算，降低树果卖价与秘传价格，重调等级客流、顾客耐心和职责适性，并加入 200 seed 自动经济检查；旧 active session 保留旧快照规则 |
| **测试版 UI/交互收口** | ✅ 当前版本完成 | 所有主要 UGUI 统一到伙伴页灰蓝主题；HUD/订单/商店/背包/登录/弹窗/Toast 与场景生成器共用主题；营业日志 Tab 不再随状态刷新重建；一键招募增加本地锁和服务端并发保护；0 道可制作菜品在客户端直接阻止开店 |
| **Windows 测试版部署** | ✅ 首轮公网发布完成 | Unity WebGL、MySQL/Redis/FastAPI/Caddy 已由 Docker Compose 部署；`picnic.example.com` 经樱花 FRP HTTPS + Proxy Protocol v2 对外提供服务；Let’s Encrypt、阿里云 SMTP/滑块验证码、注册链路和真实玩家 IP 已验证 |
| **P5-5m** | ✅ 已实现，持续回归 | 账号/存档拆分、双 scope token、146 门槛、稳定 `slot_index`、主档/当前档删除门禁与 Unity `SaveSlotPanel` |
| **P6-1** | ✅ 已实现 | 独立世界根、64×32 等距网格、固定五座吧台、5–22 位映射、顾客占座演出和响应式正交相机 |
| **P6-2** | ▶ 当前主线 | 员工与厨房空间化：复用现有宝可梦移动素材，投影厨师/服务生、固定工位和任务；钢系自动厨房先保证状态可读，不承诺实体设备，也不改变后端权威时长和经济 |
| **P6-3** | ⬜ 待做 | 固定场景正式美术：地板、吧台、座位、入口、厨房设备、职责道具、状态图标、菜品和基础 VFX |
| **P6-4** | ⬜ 待做 | 餐布自由摆放、旋转/重叠/通道校验、寻路和布局持久化 |
| **P6-5** | ⬜ 待做 | 正式环境光、阴影、灯具、昼夜素材及幽灵延长营业的午夜表现 |
| **P7** | ⬜ 待做 | 弱联机(租赁CDK/排行榜，后端接口部分已备) |
| **副线** | ⬜ 可并行 | 存档/公网/经济持续回归、正式美术样稿验收、WebGL 导出和多端适配 |

## 十一、关键约定

- **Unity 脚本**：namespace `PokemonPicnic.{模块}`；asmdef = `PokemonPicnic.Runtime`
- **前后端字段**：snake_case；DTO 镜像；ApiClient 序列化按字段名
- **后端**：路由薄(校验+调service)；service 厚(业务逻辑)；model = SQLAlchemy ORM
- **存档**：服务端权威；客户端只发动作(买/卖/顾客结算/招募/进化)，不直接覆盖经济或稀有结果
- **单账号登录**：`players.login_session_id` 保存当前有效登录会话，JWT 使用 `sid` 绑定它。每次注册登录或再次登录都会替换该值，旧设备的受保护请求立即返回 `401 账号已在其他设备登录`；Unity 每 10 秒及窗口重新获得焦点时调用 `/auth/session`，收到任意受保护接口的 `401` 后清除本地 token、运行时状态并退回登录页。找回密码成功也会撤销此前签发的令牌
- **存档档位实现**：P5-5m 已用 `accounts` 承载 `username/email/password_hash/permissions/login_session_id`，`players` 保持具体存档语义。`slot_index` 软删除后不复用；任一存档图鉴登记 146 后可创建新档，目标档自身达到 146 才可设主；主档和当前档不可删除，副档只软删除。详见 `docs/account-save-slots-plan.md`
- **闪光**：顾客刷新时服务端判定；默认 1/4096，全图鉴后 1/2048，配置在 `server/app/balance/game_rules.json`
- **餐厅进度**：不存独立经验，由 `player_pokedex_species` 的已登记 species 数实时派生；招募新 species 和进化登记新 species 会推进等级，同 species 不重复推进
- **伙伴窗口图鉴**：Unity 图鉴 tab 从 `/pokemon/species` 缓存 151 条目录，再结合玩家状态推导三态。`未解锁` = 没有喜爱度记录且未登记；`已解锁` = `player_species_affection` 中存在该 species，表示曾经成功增加过招募喜爱度；`已招募` = species 已进入 `pokedex.registered_species_ids`，表示曾拥有过、招募过或进化到过。当前仍拥有的个体数量单独展示，不决定“已招募”状态。已招募条目可展开详情，展示基础种族值、体力上限、每日恢复、厨师/服务生适性、推荐职责、顾客耐心和评价阈值
- **顾客刷新**：species 由服务端生成；普通池来自餐厅进度，Lv1 从 `customers.initial_species_ids` 早期10只开始扩张，stage=4 传说/幻之默认不进普通营业池。P5-5l 后，Master 玩家集齐对应属性的非 stage=4 图鉴后，相关 stage=4 才加入低权重刷新池；双属性 stage=4 必须两个属性都完成。候选权重 = 阶段基础权重 + 登场伙伴奖励；stage=4 保留低基础权重，同时吃登场伙伴的同进化链阶段差加权与同属性加权。重复登场同一进化链只加权一次：同链取最高阶段差加成，同属性每条进化链最多 +1；同链和同属性可以叠加。P5-5h-2a-perf 后，开店生成全天时间线前会预计算当天 species picker 并缓存进化链/属性读取，避免后期账号每位顾客重复计算完整权重
- **菜谱/食材解锁**：`restaurant_progress.max_dish_tier` 控制购买食材、按菜补货、做菜和顾客点单；顾客点单会读取服务端权威食材库存，保证每位新顾客至少有 1 道当前可制作的想吃菜。Master 后开放五种秘传调味料购买，T5 秘传菜才会进入可购买/可点单范围
- **喜爱度与重复招募**：P5-5k 后，player × species 招募进度满后允许同 species 重复招募；招募成功清空该 species 招募喜爱度，但图鉴/餐厅等级只按 species 首次登记推进。批量营业生成招募票据时，同 species 同闪光状态仍最多保留一个未处理票据，避免弹窗堆积；Unity 可招募页支持按当前筛选一键批量招募，并在批处理期间锁定按钮、按稳定 visit id 移除成功票据；服务端对 visit/喜爱度行加锁，避免并发重复创建个体
- **P5 成长**：每位顾客成功 settle 一次就增长一次，不按天限制。登场/后台倍率由 `game_rules.json.scoring` 控制
- **伙伴编排与进化**：`/game/roster` 仅允许准备营业/打烊阶段更新 `player_pokemon.is_active` 与 `staff_role`；伙伴进化也只允许准备营业/打烊阶段执行，营业中前端隐藏按钮且后端拒绝 `/game/evolve`。阵容编辑允许 0 只登场，方便把低体力伙伴全部放回后台休息；开店时要求至少 1 名服务生，并要求至少 1 名厨师或有效钢系自动厨房槽。最多数量由餐厅等级的 `active_roster_limit` 决定。当前 Lv1 为 3 只，之后每级 +1，Master 为 15 只。职责取值只允许 `chef`、`waiter`。伊布分支进化额外要求伊布个体登场，且目标形态对应属性的登场伙伴数严格超过当前登场总数一半
- **员工服务闭环**：Unity 侧用逻辑状态表达 `Waiting/Cooking/ReadyToServe/Serving/Eating/PaidWaitingClear/Clearing`；只有厨师能开始制作，只有服务生能送餐/收果。多名厨师/服务生可并行处理任务，每只宝可梦同一时间只执行一个任务；餐位在顾客就餐和服务生清理期间一直占用
- **P6-1 等距营业场景**：`RestaurantWorldRoot` 位于 UGUI Canvas 外，由 `GameFlow.gameWorldRoot` 与游戏 UI 同步门禁；`DefaultRestaurantLayout.asset` 固定提供 22 个锚点（吧台 0–4、扩展 A 5–12、扩展 B 13–21），`RestaurantWorldPresenter` 直接镜像 `CustomerManager.SeatCount` 和 `Customer` 对象，不计算容量。顾客按对象身份绑定视图，支付后继续占座并显示树果，只有 `Satisfy` 清位后离场；`OnLocalStateReset`/`OnBusinessRuntimeReset` 会清空并在下一帧幂等重建，防止切档或回滚残留。当前生成根只有 `Environment/Seats/Customers`，没有员工、厨房设备或寻路；302 张宝可梦移动 sheet 当前仅用于顾客
- **经营节奏**：基础耗时为做菜 5s、送餐 2s、就餐 8-14s、清理 2s。P5-5j 后每位顾客耐心由 species `max(防御, 特防)` 与阶段修正决定，评价绿/黄阈值由 `max(攻击, 特攻)` 修正；批量营业服务端按顾客做好时的剩余耐心比例重算权威 `speed_score`。顾客刷新按游戏内时间分早餐/午餐/晚餐高峰，餐厅等级和虫系羁绊的顾客到店间隔倍率直接叠乘；虫 Lv4 为 `x0.5`，表示在基础间隔上减半
- **经营可读性**：HUD 显示等待/制作/待送餐/送餐/就餐/待清理数量、厨师/服务生忙闲和当前瓶颈；伙伴面板登场页显示每只宝可梦当前任务与剩余时间；食材不足会提示具体缺料。玩家主动操作失败时（开店、购买、售卖、招募、进化、调整阵容）应优先 Toast 后端 `detail` 中的可读原因；chunk/checksum/audit/simulation 等同步内部原因不直接原文弹给普通玩家，保留在营业日志/调试页并用“已恢复到上次确认点”等玩家友好提示承接。营业日志的 Tab 固定复用，连续状态事件以最小 0.35 秒间隔合并刷新并保留各 Tab 滚动位置。批量卖树果成功或部分成功使用结算弹窗展示每种数量、服务端权威单价、收入和金币变化；完全失败继续 Toast 原因
- **批量营业 P5-5a**：正式在线主线启用 `BUSINESS_BATCH_MODE_ENABLED=true`。Unity 开店先调 `/game/business/start`，营业中按 `chunk_seconds` 提交 `/game/business/chunk`，打烊调 `/game/business/finish`。`start` 会在 `snapshot.customer_timeline` 中生成整天权威顾客：到店时间、species、闪光、想吃菜都由服务端决定。Unity 只按这条时间线生成顾客并回传 cooked/served/expired 结果；服务端在 `cooked_dishes` 扣食材，在 `served_customers` 结算树果、招募喜爱度和进化喜爱度。旧实时接口保留作 debug/过渡
- **P5-5i chunk 节奏**：`BUSINESS_CHUNK_TARGET_REAL_SECONDS` 已从 30 改为 10。Unity 继续读取服务端返回的 `chunk_seconds`，开店后给首个定时 chunk 加 `0-10s` 初始随机偏移，每次成功提交后用 `chunk_seconds ±2s` 左右的常规抖动安排下一次提交；没有 pending 结果不提交空 chunk，20:00 后 final chunk、退出登录/桌面窗口关闭前 flush 不等待抖动。抖动只削峰，不参与服务端游戏时间计算。20:00 后或退出前的本地 pending chunk 会存入 PlayerPrefs，下次恢复同一 session 时优先补交，避免正常关闭窗口导致未确认收尾结果丢失
- **P6 主线**：P5-5j/k/l、P5-5h、P5-5g-3、P5-5m 和 P6-1 均已落地。当前 P6-2 只在固定布局上增加员工、厨房锚点和任务演出；P6-3 再替换固定场景正式美术，P6-4 才做自由摆放/通道/寻路/持久化，P6-5 完成正式日夜。详细范围、素材清单和验收口径见 [P6 空间化与美术推进计划](p6-spatial-art-plan.md)
- **体力系统**：`player_pokemon` 有 `stamina/max_stamina/stamina_last_recovery_day`，`stamina/max_stamina` 为两位小数；体力上限公式为 `clamp(round(180 + (hp - 45) * 1.2), 120, 320)`。体力为 0 或低于/等于 5% 的登场个体可以开店，但 `start` 会返回 warning，且营业效率降低为 1/2。Unity 点击“开始营业”时，如果存在体力为 0 的登场个体，会先弹二次确认；确认后才继续原有库存确认/开店，取消则停留在准备营业。营业 finish/超时收尾时幂等结算体力：登场固定 -8；新 chunk 会在 `cooked_dishes.worker_id` 上报厨师、`served_customers.worker_id` 上报送餐服务生、`served_customers.clear_worker_id` 上报清理服务生；厨师每道 -2，送餐和清理各 -1，旧数据缺员工字段时才按职责组均摊。P5-5h-2b 后，格斗羁绊会乘到登场/制作/送餐/清理体力消耗，超能力羁绊减免超能力有效属性员工的登场/制作/送餐/清理全部体力，百变怪选择超能力时也吃该减免，最终保留两位小数。未登场个体每日恢复 `ceil(max_stamina / 3)`。Unity 伙伴页营业中按同一规则显示本地预估体力，打烊后由服务端真实状态校准。伙伴窗口登场页直接展示个体和当前任务，未登场页按 species 分组并可展开后台个体；已登场个体可单独一键换班为同 species 更高体力后台个体，登场页标题行支持整体一键换班，也支持把体力低于/等于 5% 的登场个体一键休息到后台
- **传说/秘传入口**：stage=4 默认不进普通池；Master 后才计算属性图鉴完成度。单属性 stage=4 需要该属性非 stage=4 图鉴完成，双属性 stage=4 需要两个属性都完成。`秘传：咸味料`、`秘传：甜味料`、`秘传：酸味料`、`秘传：辣味料`、`秘传：苦味料`在 Master 后可买，60 金币/个，每种按游戏内天数每日限购 3 个
- **批量营业中间态**：`customer_timeline` 中 `status=pending` 只表示顾客尚未最终 served/expired，不等于完全未处理；若 `cooked_dish_id` 已存在，说明服务端已经确认扣料并开始制作。Unity 恢复时如果顾客仍在制作中，可继续消耗耐心；如果已经做完，则还原为待送餐/已备餐状态，不能再次制作。`Waiting/Cooking` 阶段耐心耗尽可上报 expired；服务端会保留已投入食材消耗并把顾客标记为 expired。`ReadyToServe` 之后误带的 expired 会被忽略并写入 audit warning；同顾客同菜品重复 cooked 会幂等忽略，已 served 顾客同菜品重复 served 也会幂等忽略，不再次给树果或喜爱度
- **chunk 幂等**：`session_id + chunk_index` 是幂等键。同一 chunk 重复提交且完整请求一致时直接返回已确认结果；若完整请求不同但 cooked/served/expired 结算内容等价，也幂等返回，不重复扣料/加果/加喜爱度。P5-5j 后客户端 raw `speed_score` 只作展示/兼容，重放判定不再把它作为 suspicious 差异；只有顾客集合、菜品、服务/离开类型或事件时间超过 0.02 游戏小时容忍度时，才标记 `suspicious` 并返回 `409`。若已确认空 chunk 后又补交非空内容，视为客户端边界恢复冲突，返回 `409` 让 Unity 回到最后确认点，但不污染会话为 `suspicious`。`client_summary`、`real_elapsed_seconds`、`speed_segments` 不参与已确认 chunk 的 suspicious 判定
- **chunk 并发锁**：P5-5e 后，`/game/business/start`、`/game/business/chunk`、`/game/business/finish` 等写路径统一按 `players -> player_business_sessions` 顺序使用 MySQL `SELECT ... FOR UPDATE` 行锁，chunk 回读也使用锁定读。多 worker 同时提交同一 chunk 时，一个事务先结算，其他事务在锁内回读已确认 chunk 并幂等返回；不同非空结算内容重放稳定返回 `409 suspicious`，空/非空边界冲突返回可恢复 `409`；死锁或锁等待超时返回 `503 营业同步繁忙，请重试`，Unity 会保留 pending chunk 并继续重试
- **营业期接口隔离**：active/closing 批量营业期间，后端拒绝买食材、按菜补货、卖树果、旧实时做菜、旧实时顾客 spawn/settle/abandon、旧得果、阵容调整、招募和进化。营业期唯一会改变库存、树果、招募喜爱度、进化喜爱度的权威入口是 `/game/business/chunk`
- **打烊 final chunk**：Unity 只在存在 cooked/served/expired 待确认结果时提交 chunk，不再为了推进时间提交空 chunk，避免 20:00 或退出边界出现“空段先确认、后续结果补交同一段”的误判。如果结束时间后店内仍有顾客在就餐、待清理或超时离开，实际打烊前 `FinishBusinessSession` 会 flush 含结果的最终 chunk，确认收尾阶段结果后才调用 `/game/business/finish`。幽灵 Lv3 在 `24:00` 后使用 `from=to=24` 的非空终点 chunk 继续结算，Unity 仅把本地收尾用时显示为“次日 00:xx”；服务端权威时间固定为 `24.0`，旧客户端传入大于 24 的 finish 时间也会归一化为 24
- **退出/恢复边界**：登录恢复时 active/closing 的 `/game/business/current` 优先于普通 `session_state`，避免普通 Business/20:00 存档抢先触发打烊。营业期 `SyncToServer()` 不上传普通会话存档，防止覆盖 chunk 权威状态。正常“退出登录”和桌面独立窗口关闭会先 flush pending/final chunk；Unity Editor Stop Play、进程强杀或断电只能保留已确认 chunk，未确认本地表现会丢弃
- **P5-5g-3 结算反馈**：`/game/business/chunk` 回包包含 `customer_settlements`，逐位顾客返回实际树果、名义配方成本、评价系数、基础利润、利润加成率、目标支付价值、树果折价、预计利润、招募/进化喜爱度和可招募票据；同一 chunk 幂等重放会恢复同一批明细，不重复结算
- **P5-5g-3 菜品经济**：新开店 snapshot 的 `dish_economy.settlement_model=cost_profit_v2`。树果先覆盖名义配方成本，再按 T1-T5 阶级利润率与服务费、评价系数计算基础利润；同链、通用树果、顾客阶段、今日畅销、多样性、龙和火焰鸟只按增量放大利润，利润倍率封顶 `3.5`。树果卖价为 `2/4/5/6/8` 档，五种秘传调味料为 60 金币。旧 active session 保留旧倍率快照。151 只偏好快照仍见 `docs/pokemon-dish-affinity.md`
- **P5-5c-1 审计**：accepted chunk 会在 `player_business_chunks.server_summary._audit` 写入服务端看到的本段时间、厨师/服务生产能、餐位窗口、到店顾客、上报 cooked/served/expired、幂等跳过数量和实际结算结果。普通 `400` 拒绝会在 `player_business_sessions.server_state._last_rejected_chunk_audit` 记录最近一次拒绝上下文；finish 会在 `_finish_audit` 记录打烊时清理的 pending 顾客数。审计字段只用于排查，不作为 Unity 公开协议
- **P5-5c-2 离散模拟器**：chunk 结算前会按服务端时间线、登场职责、羁绊倍率、库存、餐位和流程耗时验证本段上报是否可能发生。`cooked_dishes` 表示开始制作并扣料；`served_customers` 表示送餐、就餐、收果清理全部完成，必须满足已制作或本段可合理补制作、最短做菜+送餐+就餐+清理时长。厨师/服务生/餐位峰值属于推断型 audit 信号；餐位峰值不能区分“到店但满座等待”和“已经入座”，因此超过容量只写 `_audit.simulation.warnings`，不再让正常 chunk 回退。制作中离开是合法 expired，会保留扣料并标记顾客离开；制作完成后的 expired 脏上报只写 warning 并忽略。模拟器结果写入 `_audit.simulation`；若因确定性错误拒绝，最近一次拒绝上下文写入 `_last_rejected_chunk_audit.simulation`
- **P5-5f 经营可观测**：`players.permissions` 可配置 `{"business_debug": true}`；`/game/me` 返回 `capabilities.can_view_business_debug`。普通玩家可打开 Unity HUD 的“营业日志”查看当日概览、顾客结算明细、同步状态和最近日志；日志先按玩家 ID 使用本地缓存，缓存缺失时调用 `GET /game/business/log/current`，从最新会话的 accepted chunk 恢复顾客结算、离开记录、日汇总以及草/飞行/妖精/龙的额外树果来源。恢复只重建可观测信息，不修改库存和营业运行状态。有权限账号额外显示“调试”页，手动请求 `GET /game/business/debug/current` 查看最近 session/chunk 的 audit、rejected audit 和 finish audit；普通日志接口不会暴露这些内部字段
- **乐观树果展示**：批量营业中 Unity 优先按 `snapshot.dish_economy` 的成本利润 V2 公式预估树果；旧 active session 才回退到 `snapshot.scoring.berry_quantity_multiplier`。真实 `GameManager.Berries` 仍只保存服务端确认库存。卖树果只读取确认库存，且仅允许 Ready/Closed 阶段；若确认库存没有可卖树果，Unity 直接 Toast。chunk 成功、打烊、重连或切号会清空待确认展示并以服务端库存覆盖
- **开店兜底与打烊清理**：`/game/business/start` 会拒绝当前库存 0 道可制作已解锁菜品；当前登场阵容必须至少有 1 名服务生，并有至少 1 名厨师或有效钢系自动厨房槽，否则拒绝开店。Unity 点击“开始营业”前也会做同样的本地校验并 Toast 提示。妖精留客只阻止正式营业期间且至少一道想吃菜当前可制作的耐心离店；顾客想吃的菜全部缺料或进入 closing 后，耐心归零且未完成的订单允许离店，避免困住缺料订单或阻塞打烊。`/game/business/finish` 会把已到达但未服务/未离开的 pending 时间线顾客标记为 expired，不产生收益或喜爱度
- **倍速校验**：chunk 上传 `speed_segments`，服务端按 `sum(real_seconds × speed)` 计算游戏时间推进；同一 chunk 可多次切换 1x/2x/3x。Unity 提交前会按本段实际游戏小时归一化分段，避免卡帧或请求阻塞导致 `Time.deltaTime` 与未缩放现实时间不一致。倍速只影响游戏时间速度，不提高单位游戏时间收益
- **断线与拒绝恢复**：服务端只承认已确认 chunk。Unity chunk 提交网络失败时暂停本地营业时间并重试同一请求；若服务端明确返回 `400/409/422`，客户端会调用 `/game/business/current` 回到最后确认段，清空本地 pending chunk、served/expired、乐观树果、顾客和厨房现场；超过超时配置会标记 interrupted/expired，不给离线收益
- **当前营业会话选择**：`/game/business/current` 只恢复玩家最新一条 business session；若最新会话已 `finished`，返回空，不会跳过 finished 去恢复更早的 `suspicious/interrupted/expired` 旧会话。Unity 收到空 current 时会清掉本地 `_businessSession` 与顾客/厨房运行时，避免历史异常状态卡在 UI
- **同步暂停冻结**：`BusinessSyncShouldPause=true` 时不仅 DayCycle 停止推进时间，`CustomerManager` 和 `KitchenManager` 也必须停止生成顾客、扣耐心、开始制作、送餐和记录 served/expired/cooked，避免 pending chunk 已构建后又追加本地事件，造成“时间不在当前营业段内”“顾客已经开始过制作”等确定性回退
- **羁绊 V2 当前实现**：详见 `docs/羁绊.md`。计数按不同进化链去重；百变怪提供选择属性虚拟计数，梦幻提供超能力计数和一个羁绊等级提升。全部初代 151 可触发属性均已接入。P5-5g-3 后，龙和火焰鸟作为利润增量来源，不重复放大配方成本；草按确认订单利润日结；妖精小费和飞行外送仍是独立纯收益。所有效果使用开店 snapshot，并进入 chunk/finish audit 和营业日志恢复
- **在线顾客**：旧实时模式下 Unity 登录后必须从 `/game/customers/spawn` 拿到 visit_id；批量营业模式下顾客没有旧 `visit_id`，但有 `business_customer_id`。招募/成长由 chunk 对真实时间线顾客权威结算生成；闪光可招募票据只会来自实际出现并被服务的闪光顾客
- **切号隔离**：登出、切用户或被其他设备顶下线会增加 `GameManager.StateVersion` 并触发 `OnLocalStateReset`；顾客、厨房、商店、伙伴面板会清空旧玩家运行时状态，异步返回也会按 state version 丢弃，避免 A 玩家营业现场写到 B 玩家
- **开店保底**：点击“开始营业”时，Unity 先检查登场个体体力；若存在体力为 0 的宝可梦，弹“确认开店 / 取消”，确认后继续后续检查。随后统计已解锁菜谱在当前本地食材库存下约可制作份数；少于 10 道时弹“继续 / 去买食材 / 取消”，继续才进入营业，去买食材会打开商店
- **UI**：legacy UGUI(Text/InputField/Button)；不用 TMP；伙伴页灰蓝主题是当前统一视觉基线。颜色、文字层级、按钮、输入框、下拉框、滚动区、卡片和 Toast 统一走 `UiDefaults`；构建器用 DefaultControls 创建后立即应用同一主题
- **UI 默认资源**：Unity 2022 不保证旧内置 `UI/Skin/*.psd` 存在。动态 UI 使用 `UiDefaults.CreateDefaultControlsResources()`，不要再直接 `Resources.GetBuiltinResource<Sprite>("UI/Skin/...")`，避免 Console 刷红
- **美术**：PPU=32；等距瓦片 64×32(2:1)；PNG 透明硬边；Filter=Point/Compression=None。现有 P6 环境仍是功能占位图，正式替换顺序与交付尺寸见 [P6 空间化与美术推进计划](p6-spatial-art-plan.md)
- **数据库**：MySQL 8；连接串/密码见本地 `server/.env`（绝不提交）
- **Redis / 多 worker**：Redis 只保存验证码 session、一次性 `risk_ticket`、发码限流、登录失败计数等短期状态，不保存玩家资产。玩家币、食材、树果、宝可梦、图鉴和 business session/chunk 仍以 MySQL 为唯一权威。生产多 worker 前必须配置 `REDIS_URL`；`REDIS_REQUIRED_FOR_RISK_CONTROL=true` 时 Redis 不可用会返回明确 503
- **邮箱**：阿里云邮件推送 SMTP 配置见本地 `server/.env`；正式发信用 `MAIL_DEV_MODE=false`
- **验证码风控**：阿里云验证码 2.0 配置见本地 `server/.env`；SceneId/Prefix 会出现在前端承载页中，不视为密钥，AccessKey ID/Secret 绝不提交。`/auth/send-code` 启用后必须带一次性 `risk_ticket`；登录只在连续失败后触发拼图。多 worker 下这些状态由 Redis 共享，避免外部浏览器验证码或登录失败计数落到不同 worker 时失效
- **公网部署**：当前由 Docker Caddy 托管 WebGL 并代理 `/api`，樱花 FRP HTTPS 隧道指向宿主机 `127.0.0.1:8443`。FRP 与 Caddy 同时启用 Proxy Protocol v2，Caddy 再把真实 IP 传给 Uvicorn；FastAPI 8000、MySQL、Redis 和 Caddy 宿主机端口均只绑定本机回环地址
- **WebGL 发布缓存**：`WebGLBuild.Build` 复制产物后按内容生成 `web-host/build-version.json`；外层 `loader.js` 给 Unity loader/data/framework/wasm URL 追加同一版本，并把 Unity `productVersion` 与缓存策略切到该版本/`no-store`。Caddy 对入口、加载器、版本文件和 `/Build/*` 同样返回 `no-store`，避免 iOS Safari 或 UnityCache 在连续发布时混用不同构建文件
- **Gitee**：推送令牌仅保存在本地 `.env` 或凭据管理器，文档与提交中只写占位符

## 十二、数据文件位置

| 文件 | 内容 |
|------|------|
| `docs/食谱.xlsx` | 50道菜(5阶段×10) + 食材使用 |
| `docs/食材.xlsx` | 63种食材(id/英文名/中文名/使用次数) |
| `docs/树果.xlsx` | 10种树果(id/英文名/中文名/卖价) |
| `docs/宝可梦基础属性.xlsx` | 151只(id/英文名/中文名/属性1/属性2/速度/阶段/进化链；stage=4 为传说/幻之宝可梦) |
| `docs/初代151宝可梦种族值表.xlsx` | 151只六维种族值(HP/攻击/防御/特攻/特防/速度/总和)，用于喜爱度上限 |
| `docs/pokemon-species-summary.md` / `.csv` | 当前实际运行时宝可梦总表：species、种族值、喜爱度、支付树果、员工推荐、体力上限、P5-5j 耐心/评价阈值、菜品偏好；由 `server/scripts/generate_pokemon_summary.py` 生成，不手工编辑 |
| `docs/pokemon-dish-affinity.md` | P5-5g 菜品偏好快照：属性/阶段规则、手工覆盖和 151 只推荐菜例 |
| `docs/account-save-slots-plan.md` | P5-5m 账号/存档拆分实现：图鉴 146 门槛、稳定 `slot_index`、双 token、迁移、切档与软删除边界 |
| `server/.env` | DATABASE_URL/JWT_SECRET/CORS/SMTP/MAIL_DEV_MODE/ALIYUN_CAPTCHA_* |

## 十三、P5 当前实现细节与排查提示

- 新账号或老账号首次 `GET /game/me` 时，后端会通过 `ensure_starters` 补发御三家：妙蛙种子/小火龙/杰尼龟，均 `is_active=true`，并登记图鉴。
- 餐厅等级由 `restaurant_progress.build_restaurant_progress` 按图鉴登记 species 数实时计算；`registered_species_count` 是顾客池、菜谱/食材 tier、座位容量、登场上限和顾客间隔倍率的主锚点。
- P5-4e 容量曲线最初只做逻辑容量；P6-1 已完成固定餐位空间映射，员工/厨房演出留 P6-2，正式场景美术留 P6-3，自由餐布与动线留 P6-4。

| 餐厅等级 | 登记种类 | 登场上限 | 逻辑餐位 |
|---:|---:|---:|---:|
| Lv1 | 3 | 3 | 5 |
| Lv2 | 5 | 4 | 6 |
| Lv3 | 8 | 5 | 7 |
| Lv4 | 12 | 6 | 8 |
| Lv5 | 18 | 7 | 9 |
| Lv6 | 25 | 8 | 10 |
| Lv7 | 35 | 9 | 11 |
| Lv8 | 48 | 10 | 12 |
| Lv9 | 64 | 11 | 13 |
| Lv10 | 84 | 12 | 14 |
| Lv11 | 108 | 13 | 15 |
| Lv12 | 132 | 14 | 16 |
| Master | 146(非 stage=4) | 15 | 17 |
- 旧实时顾客刷新由 `pokemon_progress.spawn_customer` 创建 `player_customer_visits`；闪光在这里判定，Unity 不自行决定稀有结果。普通池读餐厅进度，传说/幻之只在 Master 且对应属性图鉴完成后入池；`species_stage` 只作为调试指定阶段。刷新权重 = 阶段基础权重 + 登场伙伴奖励；同进化链默认按阶段差 `-2:+0/-1:+1/0:+3/+1:+2/+2:+1`，同属性每条登场进化链默认 `+1`。同一进化链重复登场不重复叠加；同链和同属性可以叠加。stage=4 保持低基础权重，但同样吃同进化链和同属性登场加权。
- 若改动宝可梦 catalog、员工推荐公式、P5-5j 顾客难度、菜品偏好或支付树果规则，必须运行 `cd server && ./.venv/bin/python scripts/generate_pokemon_summary.py` 刷新 `docs/pokemon-species-summary.md` 与 `.csv`，避免总表与实际运行数据脱节。
- 点单由服务端库存感知：`spawn_customer` 会选择一个至少存在当前可制作菜品的 tier，并让 `wants` 至少包含 1 道当前可制作菜。若玩家库存没有任何可制作的已解锁点单菜品，spawn 返回 `400`，Unity 不生成新顾客。
- 后端 `economy` 会校验购买/做菜的已解锁 tier；Unity `ShopPanel` 和 `GameManager` 也会先做本地过滤。Master 前 T5 秘传菜谱不进入普通顾客点单；Master 后五种秘传调味料可以买入并受每日限购约束，T5 秘传菜可按库存进入点单。
- 顾客喜爱度基础仍是 `base_gain = speed_score + preference_score`；批量营业由服务端按耐心阈值重算权威 `speed_score`。新营业会话的树果使用 `cost_profit_v2`，按配方成本、阶级利润、评价系数和利润加成换算；`berry_quantity_multiplier` 只为旧 active session 兼容保留。招募与进化喜爱度继续读取各自独立倍率。
- 同链员工加成：登场伙伴中存在顾客同进化链成员时，默认结算 ×1.3。
- 员工职责保存在 `player_pokemon.staff_role`，由伙伴面板在非营业期切换；营业期后端会拒绝 `/game/roster` 更新。后端会返回推荐职责和厨师/服务生分数；旧空值或 `flex` 会按推荐职责归一。`KitchenManager` 会按职责寻找空闲登场伙伴，厨师不足会卡在等待/制作前，服务生不足会卡在待送餐或已支付待清理。
- `/game/roster` 的 `staff_roles` 可以省略、传 `{}` 或旧客户端传 `null`；服务端都会按“不更新职责”处理。Unity 新请求默认发空字典，避免 FastAPI 422。
- 顾客服务状态由 `Customer.ServiceState` 驱动：等待中、制作中、待送餐、送餐中、就餐中、已支付待清理、清理中。服务生送餐后顾客先就餐占座；旧实时模式就餐结束触发服务端 settle，P5-5a 批量模式就餐结束只进入本地待清理，服务生清理完成后才记录 `served_customers` 并由 chunk 权威结算。`CustomerManager.Satisfy` 表示服务生完成收果清位，而不是厨房做完后立即腾座。
- P5-5a 入口在 `server/app/services/business_session.py` 与 `server/app/models/business_session.py`。`player_business_sessions.snapshot` 锁定开店时阵容/库存/进度/羁绊，并保存 `customer_timeline`；`player_business_chunks` 记录每段倍速分段、客户端上报的 cooked/served/expired 顾客结果、请求快照和 checksum。服务端不相信客户端自造顾客，只接受时间线中已到达、未处理、菜品匹配且库存足够的制作/服务结果。同一 `session_id + chunk_index` 重复提交时只用会影响资产/成长的结算内容判定是否 suspicious，避免网络重试时辅助时间字段漂移导致误报。
- Unity 批量模式默认开启：`GameManager.useBatchBusinessMode=true`。`BusinessSyncStatus` 会显示在 HUD；chunk 提交失败时 `BusinessSyncShouldPause=true`，DayCycle 把 `Time.timeScale` 置 0 并重试同一请求，避免未确认收益继续扩大。
- 个体喜爱度增长在 `_add_owned_pokemon_affection`，倍率从 `game_rules.json.scoring` 读取。
- Unity Console 中每次成功 P5 结算应出现：`招募喜爱度 +...`、`进化基准 +...`、`评价 ...%` 与 `伙伴喜爱度更新：...`。若出现“结算失败/离线兜底/缺少服务端票据”，该餐不会增加 P5 喜爱度。
- 本地测试库若残留旧 `waiting` 顾客票据，可由 Unity 超时触发 `/customers/abandon` 标记为 `expired`；已结算可招募票据可通过 `/customers/recruitable` 恢复到伙伴面板。
- 真实邮箱发送依赖 `server/.env` 中阿里云邮件推送 SMTP 与 `MAIL_DEV_MODE=false`；不要把 SMTP 密码提交到仓库。
- 阿里云拼图验证码第一版走 `Web/H5 + 拼图验证 + 正式` 场景：WebGL 在页面内 iframe 打开，Unity Editor 通过外部浏览器打开并轮询 session；发码取消/超时不会进入验证码按钮冷却。

## 十四、下一次会话优先事项

1. P6-2 员工与厨房空间化：在固定布局中加入员工根、厨师/服务生固定锚点、普通厨房工位占位和任务演出；复用当前 302 张移动 sheet，先保持移动为表现层，不改变权威任务时长，钢系自动厨房实体另行排期。
2. P6-3 固定场景正式美术：按 [P6 空间化与美术推进计划](p6-spatial-art-plan.md) 的优先级验收样稿并替换环境、厨房、职责道具、菜品、状态图标和基础 VFX。
3. P6-4/P6-5：先定稿餐布容量、价格、解锁、旋转、通道和持久化，再做自由摆放与寻路；稳定后完成正式日夜视觉。
4. 并行回归：继续覆盖 Windows 公网稳定性、P5-5m 双端/双档隔离、P6-1 5/22 位映射与多分辨率，以及真实营业经济数据观察。
5. P7 与后续内容：推进常客/个体值深化、租赁 CDK、排行榜闭环等内容。

P5-5j/k/l 优先级原则：

1. 先顾客难度，再伙伴个体，再后期目标。耐心/评价会影响所有收益和成长统计，必须先稳定。
2. 体力系统先做“可解释、可替换”，不急着加入个体值/性格/疲劳深层随机。
3. 传说/秘传只做后期入口和经济回收口，不让 stage=4 过早扰动普通营业池。
4. 羁绊 V2 H-4 只交付逻辑功能，没有提前建设完整空间场景；正式美术和路径表现留 P6。
5. 最终经济调平已完成首版，Windows 测试版发布后只按真实数据做小幅修正，不主动重构收益公式。
6. 账号存档档位会改登录/token/UI 和数据迁移，固定放在最终经济调平与 Windows 部署之后，避免影响首轮部署和经济定稿。

## 十五、常用验证命令

```bash
cd /Users/colaofmilk/TraeProjects/PokemonPicnic/server
./.venv/bin/python -m compileall app
./.venv/bin/python scripts/business_bond_h4_check.py
./.venv/bin/python scripts/economy_balance_check.py --check
./.venv/bin/python scripts/generate_pokemon_summary.py --check
curl http://127.0.0.1:8000/health
```

P5-5e-2 并发验收：
```bash
cd /Users/colaofmilk/TraeProjects/PokemonPicnic/server
./.venv/bin/python scripts/business_concurrency_check.py --base-url http://127.0.0.1:8000/api/v1 --workers 8
./.venv/bin/uvicorn app.main:app --host 127.0.0.1 --port 8001 --workers 2
./.venv/bin/python scripts/business_concurrency_check.py --base-url http://127.0.0.1:8001/api/v1 --workers 8
./.venv/bin/uvicorn app.main:app --host 127.0.0.1 --port 8001 --workers 4
./.venv/bin/python scripts/business_concurrency_check.py --base-url http://127.0.0.1:8001/api/v1 --workers 8
```

```bash
cd /Users/colaofmilk/TraeProjects/PokemonPicnic
git diff --check
```

Unity 最终仍以 Editor 重新编译和 PlayMode 手测为准。本机已有 Bee response file 时，可用 Unity 自带 Roslyn 对 `PokemonPicnic.Runtime.rsp` 和 `PokemonPicnic.Editor.rsp` 做快速编译检查。
