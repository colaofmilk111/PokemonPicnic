# API 契约（前后端共享）

> Base URL（本地）：`http://127.0.0.1:8000`
> 鉴权：`/game/*` 使用存档 token（`scope=save`）；`/auth/save-slots/*` 使用账号 token（`scope=account`）。
> 内容类型：`application/json`

字段命名采用 **snake_case**。Unity 端 `ApiClient` 在序列化时统一映射。

---

## 1. 认证 `/auth`

注册与找回密码均需先完成**安全验证**并获取**邮箱验证码**（6 位数字，5 分钟有效，单次使用，错误 5 次失效）。`ALIYUN_CAPTCHA_ENABLED=false` 时本地开发可跳过安全验证。

### POST `/auth/captcha/session`
创建一次安全验证会话。注册/找回发码前必须调用；登录只在后端返回 `428` 后调用。
```jsonc
// register req
{ "email": "trainer@example.com", "purpose": "register", "username": "trainer01" }
// reset req（邮箱或用户名二选一）
{ "purpose": "reset", "username": "trainer01" }
// login req（把登录输入框内容整体当作 username 传入）
{ "purpose": "login", "username": "trainer01 或 trainer@example.com" }
// resp 200
{ "enabled": true, "session_id": "captcha-session", "verify_url": "http://127.0.0.1:8000/api/v1/auth/captcha/page?session_id=...", "expires_in_seconds": 300 }
```
> `enabled=false` 表示当前环境未启用阿里云拼图验证码，客户端可直接继续业务请求。

### GET `/auth/captcha/page`
浏览器承载的阿里云 Web/H5 拼图验证码页面。WebGL 用 iframe 打开；Unity Editor 用外部浏览器打开。

### POST `/auth/captcha/verify`
验证码页面完成拼图后提交阿里云前端返回的 `captchaVerifyParam`，后端调用阿里云服务端校验并签发一次性 `risk_ticket`。
```jsonc
// req
{ "captcha_session_id": "captcha-session", "captcha_verify_param": "{...}" }
// resp 200
{ "ok": true, "risk_ticket": "risk-ticket" }
```

### GET `/auth/captcha/session/{session_id}`
Unity Editor 轮询外部浏览器验证结果。
```jsonc
// resp 200
{ "status": "pending | verified | expired | mismatch", "risk_ticket": null }
```
> `risk_ticket` 绑定 `purpose + identifier + ip + user_agent`，默认 5 分钟有效，且只能消费一次。
> 多 worker 部署时，验证码 session、`risk_ticket`、发码限流和登录失败计数由 Redis 共享；客户端接口不变。Redis 不保存玩家资产或营业结算结果。

### POST `/auth/send-code`
发送验证码到邮箱（`purpose`: `register` 或 `reset`）。找回密码时可传邮箱或用户名，后端会发送到该账号绑定邮箱。
```jsonc
// register req
{ "email": "trainer@example.com", "purpose": "register", "username": "trainer01", "risk_ticket": "risk-ticket" }
// reset req（邮箱或用户名二选一）
{ "purpose": "reset", "username": "trainer01", "risk_ticket": "risk-ticket" }
// resp 200
{ "ok": true, "detail": "验证码已发送，5 分钟内有效", "dev_code": null }
```
> `username` 在 `register` 时用于发码前唯一性校验；在 `reset` 时可作为找回账号标识，后端会发到该用户名绑定邮箱。
> `purpose=reset` 时邮件会提示该邮箱绑定的用户名，方便玩家找回账号名。
> 启用阿里云验证码后，缺少或复用 `risk_ticket` 会返回 `428/400`，不会进入发送验证码冷却。
> 前置拦截：register → 邮箱已注册 `409 该邮箱已注册` / 用户名已占用 `409 用户名已被占用`；reset → 邮箱未注册 `404 该邮箱未注册`。
> 开发模式（`MAIL_DEV_MODE=true`）下 `dev_code` 会带回验证码便于联调；真发邮件时为 `null`。
> 同邮箱+用途有发送冷却（默认 60s，dev 可调），频繁请求返回 `429`。

### POST `/auth/register`
用验证码注册，账号与邮箱绑定（**一个邮箱只能注册一个账号**）。
```jsonc
// req
{ "username": "trainer01", "email": "trainer@example.com", "password": "******", "code": "705526" }
// resp 201  （PlayerWithToken：PlayerOut + 令牌）
{ "id": 1, "username": "trainer01", "email": "trainer@example.com",
  "coins": 300, "berries": {}, "ingredients": {},
  "p5": {
    "species_affection": [],
    "pokemon": [
      { "id": 1, "species_id": "0001", "is_shiny": false, "evolution_affection_current": 0, "evolution_affection_cap": 318, "is_active": true, "species": { "...": "PokemonSpeciesOut" } }
    ],
    "pokedex": { "registered_count": 3, "total_species": 151, "is_complete": false, "shiny_denominator": 4096, "registered_species_ids": ["0001", "0004", "0007"] }
  },
  "created_at": "2026-06-15T...", "access_token": "save-jwt", "account_token": "account-jwt",
  "save_slots": [{ "id": 1, "slot_index": 1, "slot_name": "存档 1", "is_main": true, "pokedex_count": 3, "restaurant_level": 1, "coins": 300, "game_day": 1, "updated_at": "2026-07-15T..." }],
  "requires_slot_selection": false, "token_type": "bearer" }
```
> 验证码无效/过期 → `400`；用户名已占用 → `409`；邮箱已注册 → `409`。

### POST `/auth/login`
用户名或邮箱 + 密码登录（`username` 字段可填用户名或邮箱）。
```jsonc
// req
{ "username": "trainer01 或 trainer@example.com", "password": "******", "risk_ticket": null }
// 单档 resp 200：保持 PlayerWithToken 扁平字段，并额外返回账号 token 与档位摘要
{ "id": 1, "username": "trainer01", "coins": 300, "access_token": "save-jwt",
  "account_token": "account-jwt", "save_slots": [{ "id": 1, "slot_index": 1, "slot_name": "存档 1", "is_main": true, "pokedex_count": 3, "restaurant_level": 1, "coins": 300, "game_day": 1, "updated_at": "2026-07-15T..." }],
  "requires_slot_selection": false }
// 多档 resp 200：不签发存档 token，客户端必须先选档
{ "account_token": "account-jwt", "save_slots": ["..."], "requires_slot_selection": true, "token_type": "bearer" }
```
> 正常登录不强制拼图；同一 IP + 登录标识连续失败达到阈值后返回 `428 登录失败次数较多，请先完成安全验证`。客户端完成 `purpose=login` 的安全验证后带 `risk_ticket` 重试登录。
> 每次成功登录都会轮换账号 `sid`，旧账号 token、存档 token 与旧格式 token 同时失效。无 `scope` 的迁移前旧 token 仅兼容原始首档。

### P5-5m 账号存档档位

以下接口都要求账号 token，详见 [account-save-slots-plan.md](account-save-slots-plan.md)：

- `GET /auth/save-slots`：返回账号下全部未删除档位摘要。
- `POST /auth/save-slots/select`，请求 `{ "slot_id": 2 }`：返回存档 token、账号 token、`PlayerOut` 和最新档位列表。
- `POST /auth/save-slots/create`：任一未删除档图鉴达到 146 后创建新档；最多两个未删除档。
- `POST /auth/save-slots/set-main`，请求 `{ "slot_id": 2 }`：目标档自身达到 146 后设为主档。
- `POST /auth/save-slots/delete`，请求 `{ "slot_id": 2 }`：软删除非主、非当前档；不物理删除业务历史。

所有档位操作在账号任一档存在 `active/closing` 营业会话时返回 `400`。档位系统不改变 `/game/*` 业务语义：它们只接受存档 token。`slot_index` 永不复用，因此软删除“存档 2”后再创建会得到“存档 3”。

### POST `/auth/reset-password`
忘记密码时，通过邮箱验证码重置；请求中可提供 `email` 或 `username` 二选一。
```jsonc
// req
{ "username": "trainer01", "code": "101544", "new_password": "******" }
// resp 200
{ "ok": true, "detail": "密码已重置，请使用新密码登录" }
```
> 邮箱未注册 → `404`；验证码无效 → `400`。
> 重置密码会轮换账号 `sid`，使该账号的全部账号/存档/旧格式 token 失效。

---

## 2. 玩家状态与经济 `/game`

> `/game/sync` 仅存会话存档(day/phase/hour/isClosing)；经济(币/树果/食材)由 `/buy-ingredient`、`/buy-ingredients`、`/buy-dish`、`/cook-dish`、`/sell-ingredient`、`/sell-berries`、`/earn-berries` 等动作接口服务端权威维护。`berries`/`ingredients` 为 `{key: count}` 字典。

### GET `/game/me`
返回当前玩家完整状态。
```jsonc
{ "id": 1, "username": "trainer01", "email": "trainer@example.com", "coins": 300,
  "berries": {}, "ingredients": {}, "session_state": null,
  "capabilities": { "can_view_business_debug": false },
  "p5": {
    "species_affection": [],
    "pokemon": [
      { "id": 1, "species_id": "0001", "is_shiny": false, "evolution_affection_current": 0, "evolution_affection_cap": 318, "is_active": true, "staff_role": "chef", "stamina": 180.0, "max_stamina": 180.0, "recommended_staff_role": "chef", "chef_score": 165.8, "waiter_score": 117.6, "chef_efficiency": 0.9763, "waiter_efficiency": 0.896, "species": { "...": "PokemonSpeciesOut" } },
      { "id": 2, "species_id": "0004", "is_shiny": false, "evolution_affection_current": 0, "evolution_affection_cap": 319, "is_active": true, "staff_role": "chef", "stamina": 173.0, "max_stamina": 173.0, "recommended_staff_role": "chef", "chef_score": 175.4, "waiter_score": 140.0, "chef_efficiency": 0.9923, "waiter_efficiency": 0.9333, "species": { "...": "PokemonSpeciesOut" } },
      { "id": 3, "species_id": "0007", "is_shiny": false, "evolution_affection_current": 0, "evolution_affection_cap": 314, "is_active": true, "staff_role": "waiter", "stamina": 179.0, "max_stamina": 179.0, "recommended_staff_role": "waiter", "chef_score": 129.8, "waiter_score": 145.6, "chef_efficiency": 0.9163, "waiter_efficiency": 0.9427, "species": { "...": "PokemonSpeciesOut" } }
    ],
    "pokedex": { "registered_count": 3, "total_species": 151, "is_complete": false, "shiny_denominator": 4096, "registered_species_ids": ["0001", "0004", "0007"] },
    "restaurant_progress": {
      "level": 1, "level_name": "Lv1",
      "registered_species_count": 3, "total_species": 151,
      "next_level_species_required": 5,
      "max_dish_tier": 1,
      "unlocked_species_count": 10,
      "seat_capacity": 5,
      "active_roster_limit": 3,
      "area_name": "吧台 5 位",
      "legendary_unlocked_types": [],
      "legendary_unlocked_species_ids": [],
      "secret_spice_daily_limit": 3,
      "secret_spice_purchases_today": {}
    },
    "active_bonds": [
      {
        "type": "火",
        "name": "熊熊火爆",
        "count": 2,
        "level": 1,
        "max_level": 4,
        "thresholds": [2, 3, 5, 8],
        "count_basis": "evolution_chain",
        "virtual_sources": [],
        "effect_status": "active",
        "effect_summary": "当前实装：做菜时长 ×0.9；V2目标：菜品制作时长 x0.9 / x0.8 / x0.7 / x0.5"
      }
    ],
    "bond_choices": { "ditto_type": null, "mew_bonus_type": null },
    "bond_modifiers": {
      "patience_multiplier": 1.0,
      "cook_time_multiplier": 1.0,
      "serve_time_multiplier": 1.0,
      "clear_time_multiplier": 1.0,
      "berry_multiplier": 1.0,
      "instant_cook_chance": 0.0,
      "ingredient_refund_chance": 0.0,
      "stamina_cost_multiplier": 1.0,
      "psychic_serve_seconds": 0.0,
      "psychic_clear_seconds": 0.0,
      "psychic_stamina_multiplier": 1.0,
      "patience_freeze_seconds": 0.0,
      "customer_interval_multiplier": 1.0,
      "advanced_customer_weight_multiplier": 1.0,
      "advanced_customer_weight_bonus": 0.0,
      "daily_berry_bonus_rate": 0.0,
      "delivery_interval_game_hours": 0.0,
      "prevent_patience_expire": false,
      "flat_berry_tip": 0,
      "evening_berry_multiplier": 1.0,
      "seat_capacity_bonus": 0,
      "business_end_game_hour": 20.0,
      "auto_kitchen_slots": 0,
      "auto_kitchen_base_cook_seconds": 0.0,
      "articuno_best_rating": false,
      "zapdos_cook_time_multiplier": 1.0,
      "moltres_berry_multiplier": 1.0,
      "mewtwo_stamina_threshold": 0.0,
      "mewtwo_task_time_multiplier": 1.0
    }
  },
  "created_at": "2026-06-15T..." }
```
> `GET /game/me` 会给没有 P5 个体的老账号补发御三家，并登记图鉴。
> `capabilities.can_view_business_debug` 由 `players.permissions.business_debug` 派生；普通玩家默认为 `false`。
> `p5.restaurant_progress` 不存独立经验，由图鉴已登记 species 数实时派生；招募新 species 和进化登记新 species 会提升进度，同 species 再次登记不会提升等级。
> P5-4e 后，登场上限与逻辑餐位也由 `restaurant_progress` 派生：Lv1 为 3 只/5 位，之后每升 1 级 +1/+1，Master 为 15 只/17 位。P5-5l 后，Master 由 146 种非 stage=4 图鉴达成；完整 151 图鉴仍用于全图鉴闪光等目标。
> P5-5h-1 后，`active_bonds` 按不同进化链统计并返回 `count_basis=evolution_chain`、当前计数、等级、最高等级、阈值、虚拟来源和效果状态。`bond_choices` 是存档级百变怪/梦幻选择状态；开店 snapshot 会固化当时 `active_bonds` 与 `bond_modifiers`。P5-5h-2a/2b/3/4 已接入全部初代 151 可触发属性的逻辑效果。急冻鸟/闪电鸟/火焰鸟/超梦只按精确登场 species 生效，百变怪和梦幻选择不能复制。

### POST `/game/bonds/choices`
休息期调整百变怪/梦幻特殊羁绊选择，返回刷新后的 `PlayerP5State`。营业 `active/closing` 中返回 `400`。
```jsonc
// req
{ "ditto_type": "火", "mew_bonus_type": "草" }
// resp 200
{ "...": "PlayerP5State" }
```
> `ditto_type` 为空表示百变怪不使用虚拟属性；`mew_bonus_type` 为空表示梦幻不提供等级提升。百变怪未登场时选择会保存但不生效；梦幻未登场时等级提升同样不生效。

### POST `/game/sync`
存会话存档（P4 起不再覆盖经济）。
```jsonc
// req
{ "session_state": { "day": 3, "phase": "Business", "hour": 15.5, "isClosing": false } }
// resp 200
{ "ok": true }
```

### 批量营业会话 `/game/business/*`（P5-5a 主线）
P5-5a 后，正式在线营业主线从“每个顾客实时 spawn/cook/settle”迁移为“服务端营业会话 + Unity 本地表现 + chunk 权威结算”。旧 `/customers/spawn`、`/cook-dish`、`/customers/settle` 仍保留作调试/过渡。

关键规则：

- `start` 时服务端锁定玩家阵容、职责、餐厅进度、库存、羁绊、顾客池、规则版本、随机种子和最大倍速，并在 `snapshot.customer_timeline` 生成整天权威顾客时间线。
- P5-5h-2a-perf 后，`start` 仍同步返回完整 `BusinessSession`，但服务端会在生成时间线前预计算当天顾客 species picker，并缓存进化链/属性读取；这只优化开店性能，不新增协议字段，也不改变刷新概率规则。
- `start` 会拒绝当前库存 0 道可制作已解锁菜品；Unity 本地预检为 0 时直接 Toast 并阻止请求，1-9 道时才允许玩家通过二次确认继续。阵容始终要求至少 1 名服务生，并要求“至少 1 名厨师或钢系自动厨房槽”。P5-5k 后，登场个体体力为 0 或低于/等于 5% 不再拒绝开店，但会在 `warnings` 中提示且营业效率为 1/2。Unity 点击“开始营业”前会对体力为 0 的登场个体弹二次确认；玩家确认后才继续开店，取消则停留在准备营业。
- `snapshot.bond_modifiers.business_end_game_hour` 是该营业日唯一结束时间来源。默认 20:00；幽灵羁绊改为 21:00 / 22:00 / 24:00。顾客时间线、飞行外送、chunk closing、finish 和重连均读取该值；已有 active session 保留旧 snapshot 规则。
- 幽灵 Lv3 到达 24:00 后，允许 `from_game_hour=to_game_hour=24.0` 的终点结算 chunk，用于提交在午夜后依次完成的制作/送餐/清理结果。该特例只允许营业结束时间为 24:00 且 payload 非空的会话；chunk_index、checksum、幂等和顾客合法性校验保持不变。
- Unity 可在午夜后以“次日 00:xx”继续显示本地收尾用时；该显示值不进入 API，顾客事件、终点 chunk 和 finish 仍统一使用权威时间 `24.0`。
- `seat_capacity_bonus` 只增加逻辑餐位；`auto_kitchen_slots` 是逻辑自动槽，不新增场景设备。自动厨房优先接单，不消耗员工体力，仍需正常校验库存和服务生。
- `chunk` 以游戏内时间为权威，客户端提交 1x/2x/3x 倍速分段；倍速只加快游戏时间推进，不提高单位游戏时间收益。
- P5-5i 后，`chunk_seconds` 目标值从 30 秒改为 10 秒。Unity 应继续读取 `BusinessStartResult.session.chunk_seconds`，并在本地加入初始随机偏移和常规抖动；抖动只影响提交时机，不新增协议字段，也不改变 `speed_segments` 的时间校验。
- `chunk` 不允许客户端自造顾客；客户端只能回传时间线中真实出现的 `customer_id` 的服务或离开结果。
- P5-5a 稳定版中，`cooked_dishes` 表示本段已开始制作的菜，服务端在这里扣食材；`served_customers` 表示顾客完成送餐、就餐、收果清理后的结算，服务端在这里加树果和喜爱度，不再重复扣同一份菜的食材。顾客在 `Waiting/Cooking` 阶段仍会消耗耐心；如果制作中耐心耗尽，允许同顾客同时上报 `cooked_dishes + expired_customers`，服务端扣除已投入食材并把顾客标记为 `expired`，不给树果或喜爱度。菜品做完进入 `ReadyToServe` 之后，后续误带的 `expired_customers` 会被服务端忽略并写入 audit warning，不作为普通玩家 chunk 的确定性拒绝。
- `status=pending` 但 `cooked_dish_id` 已存在表示顾客尚未最终结算，但服务端已经确认过制作扣料；同顾客同菜品的重复 `cooked_dishes` 会被幂等忽略，不再次扣料，换菜品仍会拒绝。若已 served 顾客又重放同菜品 `served_customers`，服务端也会幂等忽略，不再次给树果或喜爱度。
- 服务端只落库已确认 chunk 的收益、食材消耗、招募喜爱度和进化喜爱度；断线/关闭游戏后未确认段丢弃。
- Unity 正常“退出登录”和桌面独立窗口关闭会先尝试提交 pending/final chunk；若进程强杀、断电、Unity Editor 直接 Stop Play 或平台不允许等待异步请求，则仍只恢复最后已确认 chunk。
- 批量营业 active/closing 时，普通 `/game/sync` 的 `session_state` 不能覆盖 business session 的权威时间；客户端恢复时必须先查 `/game/business/current`，active/closing business session 优先于普通 Business 存档。
- 每个 chunk 必须连续：`chunk_index` 递增、`from_game_hour` 等于上一段确认时间、`previous_server_checksum` 匹配服务端 checksum。
- `session_id + chunk_index` 是幂等键。重复提交已确认 chunk 时，服务端先比较完整请求；完整请求不同但 cooked/served/expired 结算内容等价时仍幂等返回，不重复扣食材、加树果或加喜爱度。P5-5j 后客户端 raw `speed_score` 不参与已确认 chunk 重放的 suspicious 判定；服务端会按顾客做好时剩余耐心比例重算权威速度分。只有顾客集合、菜品、服务/离开类型或事件时间超过 0.02 游戏小时容忍度时，才标记 `suspicious` 并返回 `409`。若已确认空 chunk 后又补交非空内容，服务端返回 `409` 要求恢复，但不把会话标记为 `suspicious`。
- active/closing 营业期间，库存、树果、招募喜爱度、进化喜爱度的唯一权威变更入口是 `/game/business/chunk`。买食材、按菜补货、卖树果、旧实时做菜、旧实时顾客 spawn/settle/abandon、旧得果、阵容调整、招募、进化都会被后端拒绝。
- 会话状态：`active / closing / finished / interrupted / expired / suspicious`。
- 多 worker 部署下，business session/chunk 仍以 MySQL 为权威存储。营业会话写路径按 `players -> player_business_sessions` 顺序使用 MySQL 行锁；Redis 只可作为后续快速防重辅助，不作为最终结算锁。
- 若 MySQL 死锁或锁等待超时，服务端返回 `503 营业同步繁忙，请重试`；客户端应保留当前 pending chunk 并重试，不要按确定性拒绝恢复现场。
- P5-5e-2 验收后，并发提交的允许结果为：相同 chunk 幂等 `200`、不同结算内容 `409 suspicious`、空/非空边界冲突 `409` 可恢复、锁繁忙 `503`、checksum 落后的 finish/chunk `400` 后可用 `/business/current` 恢复；不允许出现 `500` 或重复资产变化。
- `GET /game/business/current` 只检查玩家最新一条营业会话；若最新会话已 `finished`，返回 `session=null`，不会跳过 finished 去恢复更早的 `suspicious/interrupted/expired` 历史会话。
- `GET /game/business/log/current` 返回玩家最新一条营业会话的已确认公开日志，包括 finished 会话。Unity 本地日志缓存缺失时可按 accepted chunk 重建当日概览、顾客结算、顾客离开和树果收益类羁绊来源；该读取不恢复营业运行现场，也不改变库存或会话状态。
- P5-5g-3 后，`snapshot.dish_economy.settlement_model=cost_profit_v2`。快照固化树果卖价、评价系数参数、阶段利润加成、利润倍率上限，以及每道菜的 `tier/recipe_cost_coins/base_profit_rate/tier_service_fee_coins`。旧 active session 缺少该模型标记时继续使用旧 `value_multiplier` 与 `berry_quantity_multiplier` 结算。
- V2 顾客支付先返还菜品名义配方成本，再计算阶级基础利润；同链、通用树果倍率、今日畅销、多样性、顾客阶段、龙和火焰鸟只按 `(倍率-1)` 累加放大利润，利润总倍率最高 `3.5`，不重复放大成本。招募喜爱度和进化喜爱度继续使用原独立倍率。
- `chunk.customer_settlements` 返回每位顾客的 `recipe_cost_coins/quality_factor/base_profit_coins/profit_bonus_rate/target_gross_coins/paid_coin_value/estimated_profit_coins`，供营业日志解释成本、目标支付、树果折价和预计利润。
- P5-5h-3 后，`snapshot.delivery_orders` 固化飞行外送订单时间线，chunk 或 finish 跨过触发时间时由服务端自动发放树果，不需要客户端上报。妖精羁绊会阻止顾客因耐心耗尽离开，并在 Lv2/Lv3 给 flat 树果小费；龙羁绊会让 18:00 及之后 served 顾客的利润倍率生效；草羁绊只在 finish 按当日已确认顾客订单利润发放一次日结奖励，不重复计算成本返还或飞行外送。`BusinessChunkSummary.bond_bonus_berries` 记录外送/草等羁绊额外树果，`delivery_orders_completed` 记录本段确认外送数。
- P5-5j 后，`snapshot.customer_timeline` 每位顾客包含 `patience_seconds`、`rating_patience_seconds`、`patience_freeze_seconds`、`rating_green_threshold`、`rating_yellow_threshold`。`patience_seconds` 用于离开/超时，`rating_patience_seconds` 用于速度评价百分比；冰系 `patience_freeze_seconds` 消耗完前评价视为 100%。`served_customers.speed_score` 保留为客户端乐观/兼容字段，权威树果和喜爱度按服务端重算速度分结算。
- P5-5k 后，`snapshot.active_roster` 内部快照包含每个登场个体的 `stamina/max_stamina`。P5-5h-2b 后，`player_pokemon.stamina/max_stamina` 与 DTO 输出支持两位小数，`active_roster` 还会包含 `effective_types` 用于固化百变怪属性选择等营业内有效属性。`finish`、超时中断或新开店前收尾会幂等结算体力：登场固定消耗；`cooked_dishes.worker_id` 扣具体厨师制作体力；`served_customers.worker_id` 扣送餐服务生体力，`served_customers.clear_worker_id` 扣清理服务生体力；旧数据缺员工字段时才按职责组均摊；格斗羁绊会降低登场/制作/送餐/清理体力消耗，超能力羁绊会降低超能力有效属性员工的登场/制作/送餐/清理全部体力消耗；未登场个体每日恢复 `ceil(max_stamina / 3)`。
- `finish` 会把已到达但尚未 served/expired 的 pending 时间线顾客标记为 `expired`，不产生树果或喜爱度。
- P5-5c 后，每个 accepted chunk 会在 `player_business_chunks.server_summary._audit` 保存内部审计信息，并在 `_audit.simulation` 记录离散模拟器结果；P5-5h-2a/2b/3 后 `_audit.bond_modifiers`、`_audit.simulation.bond_modifiers` 和 `_audit.bond_effects` 会记录本段使用的已接入羁绊 modifier、确定性电/毒命中、体力倍率、超能力员工效果、飞行外送、妖精小费和龙晚间倍率摘要。普通 `400` 拒绝会在 `player_business_sessions.server_state._last_rejected_chunk_audit` 保存最近一次拒绝上下文和 simulation 拒绝原因；finish 会写入 `_finish_audit`，草日结和 finish 补发外送会写入 `_finish_audit.bond_effects`。这些字段不属于公开 Unity DTO，不要求客户端读取。
- chunk 提交现在先由服务端离散模拟器按顾客时间线、厨师/服务生职责、库存、餐位和流程耗时校验 `cooked_dishes / served_customers / expired_customers` 是否可能发生，再执行权威资产结算。已确认同顾客同菜品 cooked/served 重放仍然幂等；制作中离开会作为合法 expired 收口，制作完成后的 expired 脏上报会被忽略并写入 warning。厨师/服务生/餐位的峰值并发属于服务端从时间线反推的 audit 信号，其中餐位峰值不能区分“到店但满座等待”和“已经入座”，因此超出容量只写入 `_audit.simulation.warnings`，不作为普通玩家 chunk 的确定性拒绝。

#### POST `/game/business/start`
创建营业会话。
```jsonc
// req
{ "day": 3, "start_game_hour": 8.0 }
// resp 200
{
  "session": {
    "session_id": "uuid",
    "status": "active",
    "day": 3,
    "rules_version": "p5-5g-3",
    "seed": 123456,
    "chunk_seconds": 10,
    "max_speed": 3,
    "start_game_hour": 8.0,
    "last_confirmed_game_hour": 8.0,
    "last_confirmed_chunk": -1,
    "checksum": "sha256...",
    "snapshot": {
      "customer_timeline": [
        {
          "customer_id": "c0001",
          "arrival_game_hour": 8.2142,
          "patience_seconds": 19.4,
          "rating_patience_seconds": 19.4,
          "patience_freeze_seconds": 0.0,
          "rating_green_threshold": 0.565,
          "rating_yellow_threshold": 0.27,
          "species_id": "0021",
          "species": { "...": "PokemonSpeciesOut" },
          "is_shiny": false,
          "wants": [
            { "dish_id": "boiled_egg", "display_name": "极简水煮蛋", "preference_rank": 0, "preference_score": 5 }
          ],
          "status": "pending"
        }
      ],
      "scoring": {
        "berry_quantity_multiplier": 0.25,
        "recruit_affection_gain_multiplier": 3.0,
        "evolution_affection_gain_multiplier": 0.1,
        "same_chain_bonus_multiplier": 1.3
      },
      "dish_economy": {
        "version": "p5-5g-v2",
        "settlement_model": "cost_profit_v2",
        "berry_sell_prices": { "橙橙果": 2, "苹野果": 4, "木子果": 6, "文柚果": 8 },
        "quality_score_min": 2,
        "quality_score_max": 10,
        "quality_factor_min": 0.125,
        "max_profit_multiplier": 3.5,
        "customer_stage_profit_bonus": { "0": 0.0, "1": 0.05, "2": 0.10, "4": 0.25 },
        "dish_modifiers": {
          "boiled_egg": { "tier": 1, "recipe_cost_coins": 6, "base_profit_rate": 0.30, "tier_service_fee_coins": 1 }
        }
      }
    },
    "last_summary": { "served_customers": 0 }
  },
  "warnings": []
}
```

#### POST `/game/business/chunk`
提交一段营业数据。`speed_segments.real_seconds` 之和需接近 `real_elapsed_seconds`；`sum(real_seconds × speed) / 30` 需匹配游戏小时推进。
```jsonc
// req
{
  "session_id": "uuid",
  "chunk_index": 0,
  "from_game_hour": 8.0,
  "to_game_hour": 10.0,
  "real_elapsed_seconds": 30.0,
  "speed_segments": [
    { "real_seconds": 15.0, "speed": 1 },
    { "real_seconds": 15.0, "speed": 3 }
  ],
  "previous_server_checksum": "sha256...",
  "client_summary": { "game_hours": 2.0 },
  "cooked_dishes": [
    { "customer_id": "c0001", "dish_id": "boiled_egg", "cooked_game_hour": 8.20, "worker_id": 12, "cook_source": "staff", "auto_slot_index": null }
  ],
  "served_customers": [
    { "customer_id": "c0001", "dish_id": "boiled_egg", "served_game_hour": 8.62, "speed_score": 5, "worker_id": 15, "clear_worker_id": 16, "delivery_started_game_hour": 8.30, "clear_started_game_hour": 8.55 }
  ],
  "expired_customers": [
    { "customer_id": "c0002", "expired_game_hour": 8.94 }
  ]
}
// resp 200
{
  "session": {
    "session_id": "uuid",
    "status": "finished",
    "day": 3,
    "start_game_hour": 8.0,
    "last_confirmed_game_hour": 20.0,
    "last_confirmed_chunk": 17
  },
  "server_summary": {
    "served_customers": 4,
    "dishes_cooked": 4,
    "berries_earned": { "橙橙果": 7 },
    "ingredients_spent": { "吐司面包": 2 },
    "recruit_affection_gain": 120,
    "evolution_affection_gain": 4,
    "game_hours": 2.0,
    "delivery_orders_completed": 1,
    "bond_bonus_berries": { "橙橙果": 1 },
    "note": "arrivals=..."
  },
  "ingredients": { "...": 1 },
  "berries": { "橙橙果": 7 },
  "pokedex": { "...": "PokedexProgressOut" },
  "restaurant_progress": { "...": "RestaurantProgressOut" },
  "updated_pokemon": [],
  "customer_settlements": [
    {
      "customer_id": "c0001",
      "species_id": "0021",
      "species_name": "烈雀",
      "is_shiny": false,
      "dish_id": "boiled_egg",
      "berry": "橙橙果",
      "berry_qty": 5,
      "speed_score": 5,
      "remaining_patience_ratio": 0.84,
      "rating_green_threshold": 0.565,
      "rating_yellow_threshold": 0.27,
      "preference_score": 5,
      "base_score": 10,
      "same_chain_bonus_applied": false,
      "same_chain_bonus_multiplier": 1.0,
      "berry_multiplier": 1.0,
      "dish_value_multiplier": 1.0,
      "daily_special_bonus_multiplier": 1.0,
      "diversity_bonus_multiplier": 1.0,
      "final_berry_multiplier": 1.0,
      "daily_special_hit": false,
      "new_dish_today": false,
      "instant_cook_applied": false,
      "ingredient_refund_applied": false,
      "cook_source": "staff",
      "auto_slot_index": null,
      "articuno_best_rating_applied": false,
      "articuno_bonus_berries": 0,
      "articuno_recruit_affection_bonus": 0,
      "articuno_evolution_affection_bonus": 0,
      "zapdos_cook_multiplier": 1.0,
      "moltres_berry_multiplier": 1.0,
      "moltres_bonus_berries": 0,
      "mewtwo_cook_boost_applied": false,
      "mewtwo_serve_boost_applied": false,
      "mewtwo_clear_boost_applied": false,
      "fairy_tip_berries": 0,
      "dragon_evening_multiplier": 1.0,
      "dragon_evening_bonus_applied": false,
      "recipe_cost_coins": 6,
      "quality_factor": 1.0,
      "base_profit_coins": 3,
      "profit_bonus_rate": 0.0,
      "target_gross_coins": 9,
      "paid_coin_value": 10,
      "estimated_profit_coins": 4,
      "recruit_affection_gain": 30,
      "recruit_affection_current": 90,
      "recruit_affection_cap": 262,
      "can_recruit": false,
      "recruitable_visit_id": null,
      "recruitable_visit_created": false,
      "evolution_affection_gain": 1,
      "evolution_updated_pokemon_ids": [1, 2, 3]
    }
  ]
}
```
> 幂等行为：若客户端因网络抖动重复提交完全相同的 `session_id + chunk_index`，响应仍为 `200`，`detail` 通常为 `chunk already accepted`，不会再次结算。若完整请求不同但 `cooked_dishes`、`served_customers`、`expired_customers` 的结算内容等价，也会幂等返回；`client_summary`、`real_elapsed_seconds`、`speed_segments`、客户端 raw `speed_score` 不参与已确认 chunk 的 suspicious 判定。只有顾客集合、菜品、服务/离开类型或事件时间超过 0.02 游戏小时容忍度时，才返回 `409 营业段重复提交内容不一致` 并标记 suspicious。已确认空 chunk 后补交非空内容只返回可恢复 `409`，不标记 suspicious。checksum、chunk_index 和时间连续性仍是首次提交校验，不属于已确认 chunk 重放的差异判定。
> 顾客级结算明细会存入已确认 chunk 的 `server_summary._customer_settlements` 扩展字段。重复提交同一 chunk 时，服务端从该字段恢复相同明细返回，不重复结算。
> `cook_source=auto` 时必须提供有效的 `auto_slot_index`；旧客户端缺失时默认 `staff`。`delivery_started_game_hour` / `clear_started_game_hour` 为可选兼容字段，缺失时服务端按已有流程时长推断。自动槽并发、有效餐位、营业结束时间和传说效果命中会写入 `_audit`。

#### GET `/game/business/current`
重连后恢复当前营业会话。若会话超时，服务端会标记为 `interrupted`，只保留最后已确认 chunk。
```jsonc
// resp 200
{ "session": { "...": "BusinessSessionOut" }, "expired": false, "detail": "" }
```

#### GET `/game/business/log/current`
读取当前玩家最新一条营业会话的公开日志。普通玩家可调用；即使最新会话已经 `finished`，仍返回该会话和所有 accepted chunk。
```jsonc
// resp 200
{
  "session": { "...": "BusinessSessionOut" },
  "chunks": [
    {
      "chunk_index": 3,
      "from_game_hour": 11.5,
      "to_game_hour": 12.5,
      "server_summary": { "served_customers": 4, "dishes_cooked": 4 },
      "customer_settlements": [{ "customer_id": "c0012", "berry": "橙橙果", "berry_qty": 3 }],
      "expired_customers": [{ "customer_id": "c0013", "expired_game_hour": 12.1 }],
      "created_at": "2026-07-13T10:00:00Z"
    }
  ],
  "final_summary": { "served_customers": 28, "berries_earned": { "橙橙果": 64 } },
  "detail": "营业日志已从服务端恢复"
}
```
> 该接口只返回营业日志重建需要的公开摘要。顾客离开记录还会按会话最终快照过滤，只返回服务端权威状态确实为 `expired` 的上报。`_audit`、checksum、拒绝审计和其他调试字段不会下发；读取不会改变资产、库存、营业会话状态或超时状态。

#### GET `/game/business/debug/current`
只读营业调试摘要。需要当前玩家 `permissions.business_debug=true`；普通账号返回 `403`。
```jsonc
// resp 200
{
  "session": { "...": "BusinessSessionOut" },
  "session_checksum_preview": "12345678...abcdef",
  "latest_chunk": {
    "chunk_index": 3,
    "from_game_hour": 11.5,
    "to_game_hour": 12.5,
    "status": "accepted",
    "checksum_preview": "87654321...fedcba",
    "previous_checksum_preview": "12345678...abcdef",
    "server_summary": { "served_customers": 4, "dishes_cooked": 4 },
    "audit": { "simulation": { "...": "内部审计摘要" } }
  },
  "last_rejected_chunk_audit": null,
  "finish_audit": null,
  "detail": "ok"
}
```
> 该接口不会改变资产、库存、营业会话状态或超时状态，只用于 Unity 调试页手动刷新。

#### POST `/game/business/finish`
结束营业会话，返回最终库存、树果、P5 状态和整日汇总。
```jsonc
// req
{ "session_id": "uuid", "final_game_hour": 20.4, "previous_server_checksum": "sha256..." }
// resp 200
{ "session": { "status": "finished" }, "final_summary": { "...": "BusinessChunkSummary" }, "p5": { "...": "PlayerP5State" }, "stamina_audit": { "charged": [ { "pokemon_id": 12, "cook_count": 8, "delivery_count": 3, "clear_count": 4, "cost": 31.0 } ] } }
```
> `finish` 支持幂等重复调用。会话已 `finished` 且 `previous_server_checksum` 与服务端当前 checksum 匹配时，直接返回最终状态；checksum 不匹配返回 `400`。
> 客户端应将 `final_game_hour` 限制在 `0-24`。为兼容幽灵羁绊在 `24:00` 后完成本地收尾的旧客户端，服务端会接受超过 `24` 的值，但权威结算时间统一归一化为 `24:00`，且不会早于最后确认 chunk。

### 营业期旧接口隔离

批量营业会话处于 `active` 或 `closing` 时，下列接口不允许绕过 UI 调用：`/game/buy-ingredient`、`/game/buy-ingredients`、`/game/buy-dish`、`/game/cook-dish`、`/game/sell-ingredient`、`/game/sell-berries`、`/game/earn-berries`、`/game/customers/spawn`、`/game/customers/abandon`、`/game/customers/settle`、`/game/roster`、`/game/bonds/choices`、`/game/recruit`、`/game/evolve`。这些接口返回 `400` 和对应中文原因；会话超时后服务端会先标记为 `interrupted`，再允许非营业操作。

### POST `/game/buy-ingredient`
按食材单价真实扣币加料（服务端权威）。
```jsonc
// req
{ "ingredient": "水煮蛋", "qty": 2 }
// resp 200
{ "coins": 294, "ingredients": { "水煮蛋": 2 } }
```
> 未解锁 tier / 币不足 → `400`。`秘传：咸味料`、`秘传：甜味料`、`秘传：酸味料`、`秘传：辣味料`、`秘传：苦味料`仅 Master 后可买，60 金币/个，每种按游戏内天数每日限购 3 个；未达到 Master 或超限会返回 `400` 与中文原因。

### POST `/game/buy-ingredients`
原子购买预购单中的任意食材组合。服务端先校验全部食材、限购额度和总价，再一次性扣币加料。
```jsonc
// req
{ "ingredients": { "水煮蛋": 2, "盐": 1, "美味之水": 3 } }
// resp 200
{ "coins": 285, "ingredients": { "水煮蛋": 2, "盐": 1, "美味之水": 3 } }
```
> 预购单为空、任一数量不大于 0、食材未解锁、秘传调味料超限或余额不足 → `400`，整单不会部分提交。

### POST `/game/buy-dish`
按菜品一次性购买该菜所需全部食材（服务端原子事务）。
```jsonc
// req
{ "dish_id": "jam_toast", "qty": 2 }
// resp 200
{ "coins": 288, "ingredients": { "吐司面包": 2, "莓果酱": 2 } }
```
> 未解锁 tier / 未知菜品 / 余额不足 / 不可购买食材 → `400`，不会部分提交。按菜购买 T5 秘传菜时，会按配方累计消耗秘传调味料每日限购额度。

### POST `/game/cook-dish`
开始做菜时由服务端校验并扣除食材，返回权威食材库存。
```jsonc
// req
{ "dish_id": "jam_toast" }
// resp 200
{ "ingredients": { "吐司面包": 1, "莓果酱": 1 } }
```
> 未解锁 tier / 未知菜品 / 食材不足 → `400`。

### POST `/game/sell-berries`
按树果种类卖价计（服务端权威）。
```jsonc
// req
{ "berry": "橙橙果", "qty": 5 }
// resp 200
{ "coins": 310, "berries": { "橙橙果": 0 }, "berry": "橙橙果", "qty": 5, "unit_price": 2, "earned_coins": 10 }
```
> 未知树果 → `400`；树果不足 → `400`。
> Unity 只允许卖出服务端确认库存中数量大于 0 且有卖价的树果；没有可卖树果时直接 Toast“没有树果可卖”，不会把待确认乐观树果当成可卖库存。
> Unity 批量卖出完整成功或部分成功后，会用结算弹窗汇总展示每种树果的数量、服务端权威单价和收入，以及总颗数、总收入、卖出前后金币；若逐种卖出中途失败，弹窗会明确展示已成功成交的部分和未完成原因。没有任何成交的失败继续使用 Toast。

### POST `/game/sell-ingredient`
食材商店按统一买入价原价回收玩家当前存档背包中的食材。
```jsonc
// req
{ "ingredient": "盐", "qty": 2 }
// resp 200
{ "coins": 306, "ingredients": { "盐": 1 }, "ingredient": "盐", "qty": 2, "unit_price": 3, "earned_coins": 6 }
```
> 数量不大于 0、未知/无价食材或库存不足 → `400`，金币和库存都不会修改。秘传调味料也按原价回收；回收不会回退当日购买计数。

### POST `/game/earn-berries`
顾客完成结算后得果。P4 临时接口只允许服务端认可的结算树果，且单次 `qty` 必须为 1；后续会升级为完整订单/顾客服务端状态机。
```jsonc
// req
{ "berry": "橙橙果", "qty": 1 }
// resp 200
{ "berries": { "橙橙果": 1 } }
```
> 非结算树果或 `qty != 1` → `400`。

### POST `/game/customers/spawn`
P5 顾客刷新。服务端生成顾客票据，决定 species、是否闪光、想吃菜品。
默认顾客池由 `p5.restaurant_progress` 中的图鉴登记数决定：Lv1 只开放早期基础 10 只，后续逐步扩张基础/一阶/二阶池；stage=4 传说/幻之默认不进入普通营业随机池。P5-5l 后，Master 玩家会按 `legendary_unlocked_types` 与 `legendary_unlocked_species_ids` 追加已解锁 stage=4：单属性传说需要该属性非 stage=4 图鉴完成，双属性传说需要两个属性都完成。传 `species_stage` 时仅用于调试/指定阶段池，会绕过普通进度池。候选池内先按 `game_rules.json.customers.stage_weights` 计算基础权重，默认阶段越高权重越低：基础 `100`、一阶 `25`、二阶 `8`、传说/幻之 `1`。
候选权重 = 阶段基础权重 + 登场伙伴奖励。同进化链候选按“候选阶段 - 登场伙伴阶段”读取 `active_chain_stage_weight_bonus`；默认同阶段 `+3`，后一阶 `+2`，后两阶 `+1`，前一阶 `+1`，前两阶 `+0`。同属性候选每匹配 1 条登场进化链追加 `active_type_weight_bonus`，默认 `+1`，属性奖励不设封顶。同一进化链重复登场只加权一次；同链取最高阶段差加成，同属性最多加一次。同链加权和同属性加权可以叠加。stage=4 为保持稀有，基础权重仍低，但同样会吃同进化链和同属性登场加权。
点单 tier 会被餐厅已解锁 `max_dish_tier` 与全局 `customers.max_dish_tier` 共同限制。服务端会读取玩家当前食材库存，选择一个至少包含可制作菜品的点单 tier，并保证返回的 `wants` 中至少有 1 道菜此刻可制作；若当前库存没有任何已解锁、可普通点单且可制作的菜品，返回 `400`，Unity 不生成新顾客。T5 菜谱依赖秘传调味料，Master 前不会进入普通点单；Master 后若库存可制作，可进入顾客 wants 与营业 daily specials。
```jsonc
// req（可省略；dish_tier 省略时按餐厅当前解锁 tier）
{ "want_count": 3, "dish_tier": 2, "species_stage": null }
// resp 200
{
  "id": "visit-uuid",
  "species_id": "0001",
  "species": { "...": "PokemonSpeciesOut" },
  "is_shiny": false,
  "wants": [
    { "dish_id": "jam_toast", "display_name": "果酱吐司", "preference_rank": 0, "preference_score": 5 }
  ],
  "status": "waiting",
  "created_at": "2026-06-30T..."
}
```

### GET `/game/customers/recruitable`
返回已结算、当前喜爱度已满、但尚未招募的顾客票据；用于 Unity 重启后恢复“可招募顾客”面板。
```jsonc
// resp 200
{ "visits": [ { "...": "CustomerVisitOut" } ] }
```

### POST `/game/customers/abandon`
标记等待中的顾客离开，避免本地超时后服务端残留 `waiting` 票据。
```jsonc
// req
{ "visit_id": "visit-uuid", "reason": "expired" } // abandoned | expired
// resp 200
{ "visit": { "...": "CustomerVisitOut", "status": "expired" } }
```

### POST `/game/customers/settle`
P5 顾客结算。服务端按顾客 species、出餐速度、菜品偏好结算树果、招募喜爱度与个体进化喜爱度。当前实装公式：

- `base_affection_gain = speed_score + preference_score`，其中 `speed_score` 只能是 `5/3/1`，偏好分目前是 `5/3/2`。旧实时 `/customers/settle` 仍使用客户端传入速度分；批量营业 `/business/chunk` 会按服务端时间线和耐心阈值重算权威速度分。
- `affection_gain` 表示招募喜爱度增长，使用 `recruit_affection_gain_multiplier`；若登场伙伴中存在同进化链成员，默认再乘 `1.3`。
- `evolution_affection_gain` 表示本次个体进化喜爱度基准增长，使用 `evolution_affection_gain_multiplier`；拥有个体成长再套用登场同 species、登场不同 species、后台同 species 倍率。
- `berry_qty` 使用当前 `cost_profit_v2`：按菜品名义成本、阶级利润率与服务费、评价系数和利润类加成计算目标支付价值，再按对应树果卖价向上换算数量。旧 realtime 接口没有每日畅销/多样性状态，但仍使用成本感知基础结算；同链加成只放大利润。
- `rating = base_affection_gain / rating_denominator × 100`，默认分母为 `10`。
- 拥有个体成长：登场同 species、登场不同 species、后台同 species 的倍率均来自 `game_rules.json.scoring`；后台不同 species 不增长。
- `can_recruit_visit` 表示本次结算后的这个顾客是否可招募；P5-5k 后同 species 可重复招募，只看 species 喜爱度和票据状态，不再因已拥有普通个体而拦截。
- 每个 `visit_id` 只能成功结算一次，重复结算返回 `400`。
```jsonc
// req
{ "visit_id": "visit-uuid", "dish_id": "jam_toast", "speed_score": 5 }
// resp 200
{
  "berries": { "橙橙果": 13 },
  "berry": "橙橙果",
  "berry_qty": 13,
  "base_affection_gain": 10,
  "affection_gain": 39,
  "evolution_affection_gain": 1,
  "rating": 100,
  "same_chain_bonus_applied": true,
  "same_chain_bonus_multiplier": 1.3,
  "can_recruit_visit": false,
  "recruit_affection": { "species_id": "0001", "current_affection": 39, "affection_cap": 318, "can_recruit": false },
  "updated_pokemon": [],
  "pokedex": { "registered_count": 3, "total_species": 151, "is_complete": false, "shiny_denominator": 4096, "registered_species_ids": ["0001", "0004", "0007"] },
  "restaurant_progress": { "...": "RestaurantProgressOut" }
}
```

### POST `/game/roster`
休息期/伙伴面板切换登场伙伴与员工职责。后端只允许 `session_state.phase` 为 `Ready` 或 `Closed` 时调整；营业中或睡觉中返回 `400`。当前后端校验数量、归属和职责枚举；允许 0 只登场，方便把低体力伙伴全部放回后台休息；开店时要求至少 1 名服务生，并要求至少 1 名厨师或有效钢系自动厨房槽。最多数量由 `restaurant_progress.active_roster_limit` 决定。职责只接受 `chef`、`waiter`，第一版不做永久职业锁。P5-5k 后 roster 仍绑定具体 `player_pokemon.id`，同 species 多个个体可轮换。
```jsonc
// req
{ "active_pokemon_ids": [1, 2, 3], "staff_roles": { "1": "waiter", "2": "chef", "3": "waiter" } }
// 只调整登场列表时 staff_roles 可省略、传 {}，旧客户端传 null 也兼容
{ "active_pokemon_ids": [1, 2, 3], "staff_roles": {} }
// resp 200
{ "pokemon": [ { "...": "PlayerPokemonOut", "is_active": true, "staff_role": "chef", "stamina": 62.5, "max_stamina": 180.0 } ] }
```

### POST `/game/recruit`
招募已结算顾客。P5-5k 后同 species 可重复招募；招募成功只清空该 species 的招募喜爱度，图鉴和餐厅等级只在首次登记该 species 时推进。若该顾客为闪光，创建出的个体也为闪光。新个体初始 `stamina=max_stamina`，体力上限由 species HP 派生。
```jsonc
// req
{ "visit_id": "visit-uuid" }
// resp 200
{
  "pokemon": { "id": 12, "species_id": "0001", "is_shiny": false, "evolution_affection_current": 0, "evolution_affection_cap": 318, "is_active": false, "staff_role": "chef", "stamina": 180.0, "max_stamina": 180.0, "recommended_staff_role": "chef", "species": { "...": "PokemonSpeciesOut" } },
  "recruit_affection": { "species_id": "0001", "current_affection": 0, "affection_cap": 318, "can_recruit": false },
  "pokedex": { "...": "PokedexProgressOut" },
  "restaurant_progress": { "...": "RestaurantProgressOut" }
}
```
> 招募要求该 species 的招募喜爱度达到该 species 的 `base_stat_total`；招募后不会清空同进化链其他 species 的招募喜爱度。同 species 重复招募不会重复登记图鉴。

### POST `/game/evolve`
手动进化指定个体。进化不消耗当前进化喜爱度，只累加目标下一阶段 species 的种族值总和到上限。
```jsonc
// req
{ "pokemon_id": 12, "target_species_id": "0002" }
// resp 200
{
  "pokemon": { "id": 12, "species_id": "0002", "is_shiny": false, "evolution_affection_current": 318, "evolution_affection_cap": 723, "is_active": false, "species": { "...": "PokemonSpeciesOut" } },
  "pokedex": { "...": "PokedexProgressOut" },
  "restaurant_progress": { "...": "RestaurantProgressOut" }
}
```
> 分支进化必须显式传目标 species。闪光状态进化后保留，进化也会登记图鉴。伊布分支进化额外要求：该伊布个体必须登场，且目标形态对应属性的登场伙伴数量必须严格大于当前登场总数的一半。

---

## 3. 图鉴 `/pokemon`

### GET `/pokemon/species`
返回 151 只关都宝可梦 species catalog（静态图鉴数据）。支持可选过滤：

| 参数 | 说明 |
|------|------|
| `type` | 按属性过滤，匹配 `type1` 或 `type2` |
| `stage` | 按阶段过滤：`0` 基础 / `1` 一阶进化 / `2` 二阶进化 / `4` 传说/幻之宝可梦 |
| `q` | 按 `id` / `name_en` / `name_cn` 模糊搜索 |

```jsonc
// resp 200
[
  {
    "id": "0133",
    "name_en": "Eevee",
    "name_cn": "伊布",
    "type1": "一般",
    "type2": null,
    "types": ["一般"],
    "hp": 55,
    "attack": 55,
    "defense": 50,
    "special_attack": 45,
    "special_defense": 65,
    "speed": 55,
    "serving_speed": 55,
    "base_stat_total": 325,
    "affection_max": 325,
    "affection_full_days_min": 1,
    "affection_full_days_max": 2,
    "max_stamina": 192,
    "daily_stamina_recovery": 64,
    "rating_green_threshold": 0.5575,
    "rating_yellow_threshold": 0.265,
    "patience_seconds": 21.67,
    "chef_score": 130,
    "waiter_score": 134,
    "chef_efficiency": 0.9167,
    "waiter_efficiency": 0.9233,
    "recommended_staff_role": "waiter",
    "stage": 0,
    "p_stage_id": null,
    "n_stage_ids": ["0134", "0135", "0136"],
    "is_special": false,
    "recruitment_action": "recruit",
    "recruitment_requires_species_id": null
  }
]
```

> P5-5 图鉴 UI 使用该接口缓存 151 条目录。伙伴窗口中的“未解锁/已解锁/已招募”状态不由本接口决定：`已解锁` 表示该 species 曾经成功增加过招募喜爱度，`已招募` 表示该 species 已经进入 `pokedex.registered_species_ids`，也就是曾经拥有过、招募过或进化到过；当前仍拥有的个体数量单独显示。未解锁条目在 Unity 中只显示编号和 `???`。

### GET `/pokemon/species/{id}`
按图鉴编号查询单只宝可梦。`id` 可传 `1` / `001` / `0001`，后端统一为 4 位图鉴号。

```jsonc
// GET /pokemon/species/0001
// resp 200
{
  "id": "0001",
  "name_en": "Bulbasaur",
  "name_cn": "妙蛙种子",
  "type1": "草",
  "type2": "毒",
  "types": ["草", "毒"],
  "hp": 45,
  "attack": 49,
  "defense": 49,
  "special_attack": 65,
  "special_defense": 65,
  "speed": 45,
  "serving_speed": 45,
  "base_stat_total": 318,
  "affection_max": 318,
  "affection_full_days_min": 1,
  "affection_full_days_max": 2,
  "stage": 0,
  "p_stage_id": null,
  "n_stage_ids": ["0002"],
  "is_special": false,
  "recruitment_action": "recruit",
  "recruitment_requires_species_id": null
}
```

> `n_stage_ids` 永远是数组，因为伊布等宝可梦存在分支进化。`stage=4` 表示传说/幻之宝可梦，`is_special=true`。
> `hp/attack/defense/special_attack/special_defense/speed` 来自 `docs/初代151宝可梦种族值表.xlsx`；`base_stat_total` 为六维总和，`affection_max = base_stat_total`。
> 最高满意度目标：stage 0 为 1-2 天满喜爱度，stage 1 为 2-3 天，stage 2 为 3-4 天，stage 4 为 4-5 天。
> `recruitment_action`: `recruit`=可直接招募，`evolve`=满喜爱度后用于上一阶段进化，`special_recruit`=传说/幻之特殊招募。
> 不存在的图鉴编号 → `404`。

## 4. P5 闪光配置

闪光判定由服务端读取 `server/app/balance/game_rules.json`：
```json
{
  "shiny": {
    "base_denominator": 4096,
    "completed_pokedex_denominator": 2048
  }
}
```
当玩家图鉴登记数达到 151 时，顾客刷新闪光分母从 `base_denominator` 切换到 `completed_pokedex_denominator`。
图鉴完成按“曾登记过 151 个 species”判断，不要求当前背包同时拥有 151 种；招募和进化都会登记图鉴。

---

## 5. 排行榜 `/leaderboard`

### GET `/leaderboard?metric=coins&limit=20`
```jsonc
[ { "rank": 1, "username": "trainer02", "value": 9999 } ]
```

### GET `/leaderboard/stream`（SSE，可选）
服务端推送实时排名变化，`Content-Type: text/event-stream`：
```
event: update
data: {"rank":1,"username":"trainer02","value":10001}
```
> Unity WebGL 下用 `UnityWebRequest` + `DownloadHandlerAssetBundle`/自定义流式读取，或经 JS 插件桥接 `EventSource`。

---

## 错误响应
统一返回：
```jsonc
{ "detail": "Insufficient coins" }
```
HTTP 状态码：`400`（业务校验失败）、`401`（未鉴权）、`404`（不存在）、`422`（参数错误）。
