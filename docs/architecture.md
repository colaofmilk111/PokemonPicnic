# 架构与数据流

## 总体拓扑

```
┌──────────────────────────────────────────────────────────────┐
│  浏览器（PC / 手机 / 平板）                                     │
│  ┌────────────────────────────────────────────────────────┐  │
│  │  web-host/index.html  （响应式容器：全屏、触控、自适应）    │  │
│  │  ┌──────────────────────────────────────────────────┐  │  │
│  │  │  Unity WebGL 构建（游戏本体）                       │  │  │
│  │  │  - 俯视斜 45° 渲染（URP 2D）                       │  │  │
│  │  │  - 经营玩法 / UI                                   │  │  │
│  │  │  - Online/ApiClient ──┐                           │  │  │
│  │  └────────────────────────┼─────────────────────────┘  │  │
│  └───────────────────────────┼────────────────────────────┘  │
└──────────────────────────────┼───────────────────────────────┘
                               │  HTTP (REST + SSE) + JSON
                               ▼
┌──────────────────────────────────────────────────────────────┐
│  FastAPI 后端（server/）                                        │
│  ┌──────────┐  ┌──────────┐  ┌──────────┐  ┌──────────────┐ │
│  │ /auth    │  │ /game    │  │ /rental  │  │ /leaderboard │ │
│  │ 注册登录 │  │ 进度同步 │  │ 出租/租赁 │  │ 排行榜(SSE)   │ │
│  └────┬─────┘  └────┬─────┘  └────┬─────┘  └──────┬───────┘ │
│       │            │             │               │          │
│       └────────────┴─────────────┴───────────────┘          │
│                       services / models                      │
└───────────────────────────────┬──────────────────────────────┘
                                ▼
                       ┌─────────────────┐
                       │   MySQL 8       │
                       │ players / pokemon│
                       │ rentals / ranks  │
                       └─────────────────┘
```

## 通信约定

- **REST**：所有写操作（登录、招募、烹饪同步、贩卖、购买、上架出租、发起租赁）。无状态，使用 JWT Bearer 鉴权。
- **SSE（Server-Sent Events）**：排行榜实时推送 `/leaderboard/stream`；Unity 端用 `UnityWebRequest` + 流式读取或 JS 桥接。SSE 是可选增强，弱联机场景下也可用轮询替代。
- **数据契约**：前后端共享同一套字段命名，见 [api-contract.md](api-contract.md)。后端用 Pydantic `schemas/` 定义，Unity 用 `Data/` 下的 `[Serializable]` 类镜像。

## 视角说明（俯视斜 45°）

游戏从**左下看向右上**。Unity 内部用 **2D 等距/斜 45° 坐标系**：64×32 像素瓦片在 PPU=32 下对应 2×1 世界单位，逻辑坐标 `(gridX, gridY)` 经 `IsometricGrid.WorldToGrid / GridToWorld` 与世界坐标互转。屏幕位置越低的物体使用越高 `sortingOrder`，确保前景覆盖后景。

P6-1 将玩法画面拆成独立 `RestaurantWorldRoot` 与 Screen Space Overlay UGUI。`ResponsiveOrthographicCamera` 按共享 `RestaurantLayout`、分辨率、安全区和 UI inset 框定世界；`GameFlow` 在 Auth/InGame 切换时同时控制世界根和 UI 根。`RestaurantWorldPresenter` 只把 `CustomerManager` 的容量、座位和顾客状态投影到场景，不参与经济或营业结算。

当前运行时世界只有以下三个生成根；它们在进入游戏后幂等创建，场景文件不保存数百个生成对象：

```text
RestaurantWorldRoot
├── Environment
├── Seats
└── Customers
```

这意味着 P6-1 **没有**员工角色、员工根、厨房工位、自动厨房设备、碰撞或寻路。现有 151 普通 + 151 闪光四向移动 sheet 也只由 `CustomerActorView` 使用。`SeatAnchorDefinition` 已保存接近点作为后续地基，但当前顾客仍在入口与座位之间做直线补间。

P6-2 计划新增员工与厨房的表现层：它会读取现有登场个体和 `KitchenManager.WorkerTaskSnapshot`，把厨师/服务生及其制作、送餐、清理状态投影到固定锚点。该层仍是可重建的客户端演出，不修改服务端权威任务时长、经济、chunk 协议或存档；自由摆放、通道、寻路和布局持久化明确留到 P6-4。完整分期见 [P6 空间化与美术推进计划](p6-spatial-art-plan.md)。

## 模块职责

### Unity 客户端 `unity-client/Assets/_Project/Scripts/`
| 目录 | 职责 |
|------|------|
| `Core/` | `GameManager`（在线状态与营业运行时）、`DayCycle`（日循环）、`GameFlow`（登录/游戏门禁）、`Singleton` |
| `Grid/` | `IsometricGrid` 斜 45° 坐标转换 |
| `World/` | `RestaurantLayout`、响应式正交相机、固定餐区与顾客空间演出 |
| `Gameplay/` | `CustomerManager` 顾客运行时、`KitchenManager` 员工任务与自动出餐管线、自动厨房计时 |
| `Data/` | 菜品、食谱、食材、树果及运行时图标 Catalog |
| `Economy/` | `Wallet`（币）、`Inventory`（树果/食材）、`Shop`（买卖） |
| `Network/` | `UnityHttpClient`（UnityWebRequest 封装，WebGL 友好） |
| `Online/` | `ApiClient`、认证/存档与营业协议 DTO、租赁和排行榜服务 |
| `UI/` | UGUI 界面、经营状态和玩家操作入口 |

### 后端 `server/app/`
| 目录 | 职责 |
|------|------|
| `models/` | SQLAlchemy ORM（Player / PokemonInstance / RentalListing / LeaderboardEntry） |
| `schemas/` | Pydantic DTO（与 Unity 共享契约） |
| `api/` | 路由层（薄，参数校验 + 调用 service） |
| `services/` | 业务逻辑（经济结算、租赁撮合） |
| `core/` | 安全（JWT/密码）、依赖注入（当前玩家） |

## 鉴权

JWT（HS256）。登录返回 `access_token`，Unity 存于 `PlayerPrefs`（WebGL 下为浏览器 localStorage）。后续请求带 `Authorization: Bearer <token>`。

## 部署形态

- **本地开发**：`docker compose up` 起 MySQL + 后端；Unity 编辑器内运行；`web-host` 用静态服务器。
- **对外联机测试**：把后端/前端部署到内网或云主机，CORS 与 `ApiClient.BaseUrl` 改为对应地址即可。
