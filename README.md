# PokemonPicnic 🧺🍓

> 作品集展示项目：Unity WebGL + FastAPI + MySQL + Redis 的全栈模拟经营游戏。

PokemonPicnic 是一款从 0 到 1 构建的 2D 等距视角餐厅经营游戏。玩家招募与培养伙伴，在休息期安排员工、采购食材和调整经营策略；营业期由厨师与服务生自动完成制作、送餐、结算和清理，服务端负责权威经济、存档、鉴权与弱联机能力。

> 本项目由我主导产品定义、架构取舍、实现验收和发布判断，并使用 AI 参与需求拆解、技术调研、编码、测试和文档协作。它不是“大模型 API 演示”，重点是展示如何约束 AI 持续交付一个具有真实业务复杂度的跨端产品。

## 作品集导览

面试时建议按以下顺序阅读：

1. [开发路线图](docs/roadmap.md)：从玩法原型到服务端权威经营会话、存档档位和 P6 等距场景的演进。
2. [架构与数据流](docs/architecture.md)：Unity、Web 宿主、FastAPI、MySQL、Redis 之间的职责边界。
3. [API 契约](docs/api-contract.md)：前后端共享的认证、存档、经营和结算协议。
4. [营业会话实现](server/app/services/business_session.py)：幂等 chunk、断线恢复、并发锁和权威结算。
5. [Unity 世界表现层](unity-client/Assets/_Project/Scripts/World)：等距网格、响应式相机、固定餐区与顾客演出。
6. [测试与验证脚本](server/tests)：存档、经济、数据兼容与迁移回归。

## 我在项目中解决的问题

- **完整经营闭环**：招募、图鉴、菜谱、采购、库存、自动制作、送餐、评价、收益与成长相互影响。
- **服务端权威结算**：客户端只上报营业分段结果；服务端用开店快照、顾客时间线、库存和员工能力重新校验。
- **可靠的弱联网体验**：营业 chunk 支持幂等重放、校验和、断线暂停、恢复与异常审计，避免重复收益。
- **多账号与多存档隔离**：账号令牌与存档令牌分离，支持稳定档位、软删除、切档和旧数据迁移。
- **并发与风控**：MySQL 行锁保护结算，Redis 承载验证码、限流和登录失败状态，支持多 worker 部署。
- **跨端产品交付**：Unity WebGL、响应式 Web 宿主、FastAPI、Docker Compose、Caddy 与 HTTPS 部署形成完整链路。
- **AI 协作治理**：通过路线图、共享契约、项目事实文档、生成数据校验和自动化测试减少 AI 输出漂移。

## 技术架构

```mermaid
flowchart LR
    U["Unity WebGL 客户端"] -->|REST / JSON| A["FastAPI API"]
    W["响应式 Web 宿主"] --> U
    A --> S["领域服务与权威结算"]
    S --> M["MySQL 8\n玩家 / 存档 / 资产 / 营业会话"]
    S --> R["Redis\n验证码 / 限流 / 登录风险状态"]
    A -.排行榜增强.-> E["SSE"]
    C["Caddy / Docker Compose"] --> W
    C --> A
```

| 层 | 技术 | 主要职责 |
|---|---|---|
| 游戏客户端 | Unity 2022.3、C#、URP 2D、UGUI | 等距世界、经营演出、交互与本地状态 |
| Web 宿主 | HTML、CSS、JavaScript | WebGL 加载、响应式布局、缓存版本控制 |
| 后端 | Python、FastAPI、SQLAlchemy、Alembic | 鉴权、存档、经济、经营结算与弱联机 |
| 数据 | MySQL 8、Redis | 权威持久化与短期风控状态 |
| 交付 | Docker Compose、Caddy | 服务编排、静态资源、反向代理和 HTTPS |

## 当前完成度

| 模块 | 状态 |
|---|---|
| 登录、邮箱验证码、风控与单设备会话 | 已完成 |
| 账号多存档、迁移与切档隔离 | 已完成 |
| 服务端权威经营会话与断线恢复 | 已完成 |
| 食材、菜谱、库存、评价和经济闭环 | 已完成 |
| 招募、进化、体力、图鉴与羁绊系统 | 已完成 |
| P6-1 等距餐厅、响应式相机和顾客占座演出 | 已完成 |
| 员工与厨房空间化、正式美术、自由摆放与寻路 | 继续开发 |
| 租赁 CDK 与排行榜完整产品闭环 | 后续阶段 |

当前展示基线来自开发分支 `codex/p6-1-isometric-restaurant`。公开仓库采用独立展示历史，不包含私有开发分支、本地配置和原始提交历史。

## 目录结构

```text
PokemonPicnic/
├── unity-client/   Unity 游戏客户端、EditMode/PlayMode 测试
├── server/         FastAPI、SQLAlchemy、Alembic 与后端测试
├── web-host/       WebGL 响应式宿主与版本加载逻辑
├── docs/           产品、架构、玩法、数据与发布文档
├── tools/          素材清单与一致性校验工具
├── Caddyfile
└── docker-compose.yml
```

## 本地运行

### 后端与基础设施

```bash
cp .env.example .env
cp server/.env.example server/.env
# 把占位符替换为本地开发配置
docker compose up -d --build
```

后端默认提供 `/health` 与 `/docs`。真实密码、SMTP 凭据、验证码 AccessKey 和部署配置只允许保存在被 Git 忽略的 `.env` 中。

### Unity 客户端

使用 Unity Hub + Unity `2022.3.62f2c1` 打开 `unity-client/`。受版权限制的宝可梦与 Wiki 临时图片、以及包含这些资源的 WebGL 构建产物没有进入本公开仓库；详情见 [公开展示素材说明](docs/PORTFOLIO-ASSETS.md)。

这意味着公开仓库适合代码、架构和测试审阅，但不能直接生成与私有开发环境完全相同的可玩画面。

## 验证

```bash
cd server
python -m compileall app
python -m unittest discover -s tests -v
python scripts/business_bond_h4_check.py
python scripts/business_chunk_jitter_check.py
python scripts/economy_balance_check.py --check
python scripts/generate_pokemon_summary.py --check
```

Unity 侧包含 EditMode 与 PlayMode 测试；最终画面、输入、安全区和 WebGL 行为仍以 Unity Editor 与目标浏览器验收为准。

## 安全与公开边界

- 公开快照只从 Git 已跟踪文件生成，本地 `.env`、数据库、缓存和编辑器目录不会被复制。
- 当前树与独立展示历史均执行敏感信息扫描。
- 真实域名、邮箱、验证码场景标识和基础设施端点已替换成 `example.com` 占位符。
- 本仓库不包含开源许可证，仅用于作品集代码审阅；未经许可不得复制或再发布代码和素材。

## 商标与同人声明

这是非商业同人学习项目，与 Nintendo、Game Freak、Creatures 或 The Pokémon Company 无关联，也未获得其认可。Pokémon 相关名称和角色权利归各自权利人所有。公开仓库不提供来自游戏或 Wiki 的受限图片资源。
