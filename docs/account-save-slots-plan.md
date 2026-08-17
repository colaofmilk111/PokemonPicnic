# P5-5m 账号存档档位实现

> 实现状态：后端迁移、双 scope token、档位 API、排行榜隔离和 Unity `SaveSlotPanel` 已落地；等待真机/多端验收。

## 背景

当前后端的 `players` 表同时承担“账号身份”和“游戏存档”两种职责：

- 账号身份字段：`username`、`email`、`password_hash`、`permissions`。
- 存档字段：`coins`、`berries`、`ingredients`、`session_state`、`secret_spice_purchase_state`。
- P5 相关数据、营业 session/chunk、顾客票据和排行榜都通过 `player_id` 挂到 `players.id`。
- JWT 的 `sub` 当前直接是 `player.id`，所有游戏 API 都把当前 token 解析为当前存档。

因此 P5-5m 已拆出账号层，让 `players` 保持“具体存档”的语义，从而避免改动经营、宝可梦、图鉴和 chunk 的 `player_id` 权威链路。

## 目标规则

- 每个账号默认拥有 1 个存档：`slot_index=1`，作为主档位。
- 任一存档图鉴登记数达到 `146` 后，账号可创建第二个存档。
- 第二个存档是全新开局：初始金币、空库存、空图鉴，首次加载时补御三家。
- 登录后如账号有多个未删除存档，Unity 显示存档选择界面；只有一个存档时可自动进入。
- 任一存档图鉴登记数达到 `146` 后，可设为主档位。
- 主档位不可删除；副档位只允许软删除。
- 如果副档位被设为主档位，原主档位自动变为副档位，之后允许软删除。

## 推荐数据模型

新增账号表 `accounts`：

- `id`
- `username`
- `email`
- `password_hash`
- `permissions`
- `login_session_id`
- `selected_player_id`
- `created_at`

改造 `players` 为存档表：

- 保留 `id` 作为存档 id，继续被现有 P5/经营/经济表引用。
- 新增 `account_id`、`slot_index`、`slot_name`、`is_main`、`deleted_at`。
- `slot_index` 是该存档在账号下的稳定序号，用来记录“这是该账号第几个存档”。第一档固定为 `1`，第二档固定为 `2`；软删除后不复用已删除档位的序号，第一版最多同时存在两个未删除档位。
- `deleted_at` 是软删除标记；删除副档只设置该字段并在普通查询中隐藏，不物理删除玩家资产、宝可梦、图鉴、营业 session/chunk 或审计历史。
- `username/email/password_hash/permissions` 迁移到 `accounts` 后，`players` 上旧字段可先保留兼容，后续再清理。

迁移策略：

- 每个现有 `players` 行创建一个对应 `accounts` 行。
- 原 `players.id` 不变，作为该账号的 `slot_index=1` 主档位。
- 原用户名、邮箱、密码、权限复制到 `accounts`。
- 老 token 兼容期内仍可解析为原主档位；正式切换后 JWT 区分账号 token 与存档 token。

## API 与登录流程

第一版已实现两段式认证：

1. `/auth/login` 校验账号密码并轮换账号 `sid`；单档兼容旧扁平响应并自动进入，多档只返回账号 token 与档位列表。
2. `/auth/save-slots` 返回当前账号的存档列表、是否可创建第二档、主档位 id。
3. `/auth/save-slots/select` 选择一个存档，返回当前游戏 API 使用的存档 token 与 `PlayerOut`。
4. `/auth/save-slots/create` 在任一存档图鉴达到 146 后创建第二档。
5. `/auth/save-slots/set-main` 将达到 146 的存档设为主档位。
6. `/auth/save-slots/delete` 软删除非主、非当前副档位；主档位拒绝删除。

账号 token 使用 `scope=account`；存档 token 使用 `scope=save` 并携带 `aid`。两者共享 Account `sid`，因此再次登录或重置密码会使旧两类 token 全量失效。

为降低一次性改动风险，可以保留 `/game/me` 语义不变：它仍返回“当前存档”的 `PlayerOut`。登录后选档成功拿到存档 token 以后，现有游戏 API 不需要知道账号层。

## Unity 流程

- `AuthUI` 登录成功后，如果只有一个存档，可自动 select 并进入游戏。
- 如果有两个存档，显示运行时构建的 `SaveSlotPanel`：
  - 展示主/副标记、图鉴登记数、餐厅等级、金币、游戏天数、最近更新时间。
  - 可点击进入某个存档。
  - 达到 146 的存档显示“设为主档位”。
  - 副档位显示删除按钮，删除前二次确认；确认后仅软删除并从列表隐藏。
- 选档或切档时必须清理本地运行时：
  - 调用现有切号重置路径，清空顾客、厨房、乐观树果、pending chunk、营业日志、伙伴面板缓存。
  - `PlayerPrefs` 需要区分账号 token 与当前存档 token；当前 `pp_jwt` 可在兼容期内继续表示存档 token。

## 风险与边界

- 难度：中高。主要风险在账号/存档迁移、JWT 兼容、Unity 登录流程和删除副档的数据清理。
- 不建议在 P5-5h 羁绊 V2 前插入；它会打断当前经营数值主线，并引入登录/选档联调噪音。
- 推荐位置：**P5-5g-3 最终经济调平和 Windows 测试版部署完成后，P6 正式空间化之前**。
- 删除副档必须是软删除：`deleted_at` 标记后隐藏，不物理删除 P5/营业/chunk 历史，避免误删与审计断链。
- 排行榜第一版按存档参与；展示名可用账号名 + 档位标记，后续再决定是否按账号合并。

## 验收点

- 老账号迁移后能无感继续进入原主档位。
- 图鉴未达 146 时不能创建第二档，也不能把该档设为主档位。
- 图鉴达到 146 后可创建第二档；第二档是全新开局且御三家正常补发。
- 两个档位登录后可以选择进入，切档不会串库存、宝可梦、图鉴、营业 session 或本地 pending chunk。
- 主档位删除返回明确错误；副档位软删除后不再出现在选择界面，数据库历史仍保留，且原 `slot_index` 不复用。
- 将副档设为主档后，原主档成为副档，允许软删除。
- 营业中不能切档或删除当前档；需要先退出/完成恢复，避免 pending chunk 丢失。
