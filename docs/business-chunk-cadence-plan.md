# P5-5i Chunk 同步节奏与随机抖动实现记录

> 更新时间：2026-07-05。本阶段把批量营业 chunk 从 30 秒目标间隔调整为 10 秒目标间隔，并加入随机抖动，目标是提升恢复体验、降低退出损失，同时避免高并发玩家同秒提交造成尖峰。

## 阶段位置

放在 **P5-5i** 最合适。该阶段已经完成；后续主线已演进为先补顾客难度/体力/传说入口，经济基线观察通过后做羁绊 V2，最后做最终经济调平。

当时执行顺序为：

1. P5-5g 菜品经济与偏好首版手测收口。
2. **P5-5i Chunk 10 秒同步与随机抖动。**
3. P5-5h 羁绊 V2。
4. P6 空间化与更长期生产部署压测。

原因：

- 它属于 P5-5 批量营业架构收口，不属于菜品经济或羁绊玩法。
- P5-5c/P5-5e 已经有离散模拟器、幂等、MySQL 行锁和多 worker 验收，具备缩短 chunk 间隔的基础。
- 羁绊 V2 会继续增加结算变量，先把同步节奏和并发尖峰处理好更稳。

## 目标

- 服务端 `BUSINESS_CHUNK_TARGET_REAL_SECONDS` 默认从 `30` 改为 `10`。
- Unity 按服务端返回的 `chunk_seconds` 调度提交，不在客户端写死 10 秒。
- 每个会话加入初始随机偏移，避免玩家开店后同一时间提交第一个 chunk。
- 每次普通定时 chunk 加随机抖动，避免 2000 人场景下每 10 秒形成固定尖峰。
- 退出、20:00 后收尾仍允许立即 flush，不被抖动延迟。

## 推荐规则

### 服务端

- `.env.example` 中 `BUSINESS_CHUNK_TARGET_REAL_SECONDS` 示例值为 `10`。
- `BusinessStartResult.session.chunk_seconds` 对新营业会话返回 `10`。
- 服务端不需要接收新的 jitter 字段；仍只校验客户端提交的 `from_game_hour`、`to_game_hour`、`real_elapsed_seconds` 和 `speed_segments`。
- 服务端继续以游戏内时间为权威，随机抖动只影响“什么时候提交”，不影响“这一段推进了多少游戏时间”。

### Unity

- 基础目标间隔：读取 `_businessSession.chunk_seconds`，预期为 10 秒。
- 初始偏移：开店后第一次定时 chunk 延后 `0-10s` 的随机值；如果正在退出/打烊，则可立即提交。
- 常规抖动：每次成功提交后，下次定时提交间隔为 `chunk_seconds + random(-2s, +2s)`，并限制最低 6 秒。
- pending 前提：只有存在 cooked/served/expired 待确认结果时，才会在到达 due time 后提交；没有 pending 结果不会提交空 chunk。
- 异常恢复：网络失败仍暂停本地时间并重试同一 pending chunk；确定性拒绝仍恢复到最后确认点。
- finish 前 flush：实际打烊、退出登录、桌面窗口关闭前继续立即 flush final chunk，不等待抖动。

## 负载影响

相对 30 秒 chunk，10 秒 chunk 的平均请求量约为 3 倍。

| 同时营业人数 | 30 秒平均 chunk QPS | 10 秒平均 chunk QPS |
|---:|---:|---:|
| 500 | 17 | 50 |
| 1000 | 33 | 100 |
| 2000 | 67 | 200 |
| 5000 | 167 | 500 |

带宽也会随 chunk 频率接近 3 倍增长。若 2000 人同时营业，运行时 API 上行建议从原本约 `100-200 Mbps` 提高到 `200-300 Mbps` 更稳。WebGL 首次下载仍应走 CDN 或对象存储，不应由 API 服务器硬扛。

随机抖动的作用是削峰，不是降平均 QPS。它可以把“每 10 秒一次的大尖峰”摊平为较稳定的请求流。

## 实现清单

- 后端配置：
  - `server/app/config.py` 默认值已改为 `business_chunk_target_real_seconds=10`。
  - `server/.env.example` 已改为 `BUSINESS_CHUNK_TARGET_REAL_SECONDS=10`。
  - 本地 `server/.env` 已同步 `BUSINESS_CHUNK_TARGET_REAL_SECONDS=10`，但不提交。

- Unity 调度：
  - `GameManager` 增加本地下一次提交 due time。
  - 开店/start session 成功后生成初始随机偏移。
  - 每次 chunk 成功后重新生成 `chunk_seconds ± 2s` 的下次目标。
  - final/退出 flush 继续走立即提交路径；普通 pending 结果按随机 due time 定时提交。
  - 确认倍速切换只影响 `speed_segments` 和游戏时间推进，不影响抖动随机本身。

- 文档：
  - `docs/api-contract.md` 说明 `chunk_seconds` 目标值变为 10 秒，客户端可加本地抖动。
  - `docs/project-skill.md` 记录 P5-5i 规则和排查重点。
  - `docs/roadmap.md` 当时记录 P5-5i、羁绊 V2、版本验收和 P5-5g-3 最终经济调平均已完成，并把 Windows 测试版部署、P5-5m 与 P6/P7 列为后续；该句仅保留历史语境，当前主线以 `roadmap.md` 为准。
  - `server/scripts/business_chunk_jitter_check.py` 提供 2000 客户端提交分布模拟。

## 测试计划

- 单客户端：
  - 开店后 `session.chunk_seconds` 返回 10。
  - 正常营业一天，chunk 间隔大致在 8-12 秒附近波动。
  - 有 pending 结果时按随机 due time 同步；没有 pending 结果时不提交空 chunk。
  - 20:00 后 final chunk 不等待抖动。
  - 退出登录/桌面关闭前仍会 flush pending/final chunk。
  - 多次切倍速后 chunk 时间校验仍通过。

- 并发：
  - 运行 `./.venv/bin/python scripts/business_chunk_jitter_check.py --clients 2000`，模拟 2000 个客户端的提交时间分布。
  - 验证带抖动的提交不会集中在同一秒。
  - 单 worker、2 workers、4 workers 下跑已有 P5-5e-2 并发用例，确认幂等、409、503 行为不变。

- 回归：
  - `./.venv/bin/python -m compileall app scripts/business_concurrency_check.py`
  - `./.venv/bin/alembic upgrade head`
  - `git diff --check`
  - Unity Editor 手测完整营业日、20:00 后收尾、退出重进恢复。

## 验收标准

- 玩家体感：未确认收益最多通常只滞后约 10 秒，普通退出/打烊损失显著变小。
- 服务端：2000 人估算平均约 200 chunk QPS，随机抖动后不会出现固定 10 秒尖峰。
- 数据安全：chunk 幂等、checksum、MySQL 行锁、离散模拟器校验规则不变。
- 兼容性：旧客户端若读取 `chunk_seconds`，无需协议字段变更；不读取该字段的旧客户端仍可能按 30 秒提交，但服务端可以接受。
