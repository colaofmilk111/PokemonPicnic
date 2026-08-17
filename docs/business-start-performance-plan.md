# P5-5h-2a-perf 开店快照性能收口

## 背景

P5-5 批量营业在 `/game/business/start` 同步生成整天 `snapshot.customer_timeline`，用于 Unity 本地演出、断线恢复、chunk 权威校验和审计。P5-5h-2a 接入虫/岩石等羁绊后，顾客刷新权重继续依赖餐厅进度、stage 权重、登场伙伴同进化链加权、登场伙伴属性加权和羁绊 modifier。

性能问题来自实现层重复计算：生成每位顾客时都会重新构建完整候选池权重，并反复计算 species 进化链和登场伙伴分组。Master 全图鉴测试账号在本地曾出现 `_build_snapshot` 5-13 秒级耗时，接近 Unity 开店 30 秒超时线。

## 实现记录

- `pokemon_progress.build_spawn_picker` 统一构建顾客刷新候选池和权重，旧实时 `/customers/spawn` 与批量营业开店共用同一套权重 helper。
- `_generate_customer_timeline` 在循环前一次性构建当天 species picker；每位顾客只复用 `pool + weights` 进行随机选择。
- species 进化链和属性读取增加进程内只读缓存，避免一次开店内重复遍历 151 species 图鉴。
- 不改变公开 API、不新增数据库迁移、不改变 `stage_weights`、传说/幻兽入池、羁绊 modifier、点单偏好或 `snapshot` 结构。

## 验收结果

本地冷进程 profile：

| 账号 | 进度 | 顾客池 | 时间线顾客数 | `_build_snapshot` |
|---|---:|---:|---:|---:|
| `test` | Lv4 / 图鉴 13 | 45 | 66 | 0.0358s |
| `irida` | Lv7 / 图鉴 36 | 102 | 60 | 0.0307s |
| `colaofmilk` | Master / 图鉴 151 | 151 | 68 | 0.0732s |

后续如果公网或 WebGL 环境仍感知开店慢，优先评估 `snapshot.customer_timeline` 瘦身或分段下发；本阶段先保留一次性生成全天权威时间线的架构。
