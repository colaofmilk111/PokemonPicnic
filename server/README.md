# PokemonPicnic 后端（FastAPI）

提供：玩家认证、经营进度同步、经济（贩卖树果/购买食材）、宝可梦招募、租赁（出租/租赁）、排行榜（含 SSE 推送）。

## 本地运行（不用 Docker）

```bash
cd server
python3 -m venv .venv && source .venv/bin/activate
pip install -r requirements.txt
cp .env.example .env            # 修改 DATABASE_URL 指向你的 MySQL

# 初始化数据库（需先创建 pokemon_picnic 库 / 或由 root 自动建）
alembic upgrade head

# 前台开发启动
bash dev_run.sh

# 或：清理旧进程后后台重启，并自动探测 /openapi.json
bash restart_backend.sh
```

打开 http://localhost:8000/docs 查看 Swagger。

## 用 Docker

在仓库根目录：

```bash
cp .env.example .env
cp server/.env.example server/.env
docker compose up -d --build
```

根 `.env` 保存 Docker/MySQL/Redis/JWT/CORS/宿主机端口配置，`server/.env` 保存 FastAPI、SMTP 与验证码配置；两者都被 Git 忽略。Compose 会同时启动 MySQL 8、Redis、后端与 Caddy，并自动执行迁移。Caddy 在 `8080` 提供本地 HTTP 预览，在 `8443` 为樱花 FRP HTTPS 隧道提供 TLS 入口。

公网部署、Proxy Protocol v2 和真实玩家 IP 配置见 `docs/windows-test-deployment.md`。

## 关键目录

```
app/
├── main.py        FastAPI 入口（CORS、路由挂载、健康检查）
├── config.py      配置（pydantic-settings，读 .env）
├── database.py    SQLAlchemy engine / Session / Base
├── models/        ORM 模型
├── schemas/       Pydantic DTO（与 Unity 共享契约）
├── api/           路由（薄层）
├── services/      业务逻辑
└── core/          安全(JWT/密码) + 依赖注入
alembic/           数据库迁移
```

## 契约

接口字段与前端共享，见仓库 `docs/api-contract.md`。
