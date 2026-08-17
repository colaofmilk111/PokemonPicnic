# Windows 测试版部署

> 最后验证：2026-07-15。当前公网测试地址为 `https://picnic.example.com`。

本文记录当前已经跑通的 Windows 测试服部署方式：Docker Desktop 运行 MySQL、Redis、FastAPI 和 Caddy；Caddy 托管 Unity WebGL 并反向代理 `/api`；樱花 FRP 使用 HTTPS 隧道和 Proxy Protocol v2 暴露公网入口。

## 1. 部署结构

```text
浏览器
  -> https://picnic.example.com:443
  -> 樱花 FRP HTTPS 隧道（Proxy Protocol v2）
  -> Windows 127.0.0.1:8443
  -> Docker Caddy :443
       -> /api/*  -> FastAPI :8000
       -> 其他路径 -> /srv（web-host）

FastAPI -> MySQL :3306
        -> Redis :6379
```

宿主机端口全部只绑定 `127.0.0.1`：

| 服务 | 宿主机端口 | 用途 |
|---|---:|---|
| MySQL | `3307`（可配置） | 本机管理和排障 |
| Redis | `6379` | 验证码、risk ticket、限流等短期状态 |
| FastAPI | `8000` | 本机 API 排障 |
| Caddy HTTP | `8080` | 本地 WebGL 预览 |
| Caddy HTTPS | `8443` | 樱花 FRP HTTPS 隧道目标 |

不要把 MySQL、Redis 或 FastAPI 直接暴露到公网。

## 2. 环境要求

- Windows 11 64 位，开启 WSL2 和虚拟化。
- Docker Desktop 使用 Linux containers，并设置为登录后启动。
- Git。
- Unity `2022.3.62f2c1`（中国版）及 WebGL Build Support；不要用 Unity 6 升级项目。
- 樱花 FRP 客户端安装在 Windows 本机。隧道目标是 Windows 的 `127.0.0.1:8443`，不需要安装到 WSL。

Caddy 已由 `docker-compose.yml` 启动，无需在 Windows 另装 Caddy。

## 3. 拉取代码

```powershell
git clone https://gitee.com/colaofmilk/PokemonPicnic.git C:\PokemonPicnic
cd C:\PokemonPicnic
git switch main
git pull --ff-only origin main
git status --short
```

更新现有测试服前先备份数据库，并确认工作区没有未保存改动。

## 4. 配置环境变量

创建 Docker Compose 使用的根目录 `.env`：

```powershell
Copy-Item .env.example .env
notepad .env
```

至少替换所有密码和 JWT 密钥：

```dotenv
MYSQL_ROOT_PASSWORD=replace-with-long-root-password
MYSQL_USER=picnic
MYSQL_HOST_PORT=3307
MYSQL_PASSWORD=replace-with-long-db-password
REDIS_PASSWORD=replace-with-long-redis-password
JWT_SECRET=replace-with-at-least-32-random-bytes
WEB_CONCURRENCY=4
FORWARDED_ALLOW_IPS=127.0.0.1,172.16.0.0/12
WEB_HOST_PORT=8080
WEB_HTTPS_HOST_PORT=8443
CORS_ORIGINS=https://picnic.example.com,http://localhost:8080,http://127.0.0.1:8080
BUSINESS_RULES_VERSION=p5-5g-3
```

创建 FastAPI 配置：

```powershell
Copy-Item server\.env.example server\.env
notepad server\.env
```

公网测试服至少确认：

```dotenv
DEBUG=false
MAIL_DEV_MODE=false

SMTP_HOST=smtpdm.aliyun.com
SMTP_PORT=465
SMTP_USERNAME=noreply@picnic.example.com
SMTP_PASSWORD=<阿里云邮件推送 SMTP 密码>
SMTP_FROM=noreply@picnic.example.com
SMTP_USE_SSL=true
SMTP_USE_TLS=false

TRUSTED_PROXY_IPS=127.0.0.1/32,::1/128,172.16.0.0/12
ALIYUN_CAPTCHA_ENABLED=true
ALIYUN_CAPTCHA_SCENE_ID=replace-with-scene-id
ALIYUN_CAPTCHA_PREFIX=replace-with-prefix
ALIYUN_CAPTCHA_ACCESS_KEY_ID=<专用 RAM 用户 AccessKey ID>
ALIYUN_CAPTCHA_ACCESS_KEY_SECRET=<专用 RAM 用户 AccessKey Secret>
```

要求：

- SMTP 密码是阿里云邮件推送中为发信地址设置的 SMTP 密码，不是阿里云登录密码。
- 验证码使用最小权限 RAM 用户，不使用主账号 AccessKey。
- 阿里云验证码场景允许域名 `picnic.example.com`。
- `.env` 和 `server/.env` 已被 Git 忽略；禁止提交或发到聊天中。

## 5. 构建 Unity WebGL

仓库已经提供 `PokemonPicnic.Editor.WebGLBuild.Build`：

- 构建场景：`unity-client/Assets/test2.unity`
- Product Name：`PokemonPicnic`
- 压缩：Gzip
- Decompression Fallback：开启
- 发布目录：`web-host/Build`
- WebGL API：同域 `/api/v1`
- 中文字体：`Assets/Resources/Fonts/NotoSansSC-VF.ttf`

在 Unity 菜单选择：

```text
PokemonPicnic -> Build WebGL
```

也可以批处理构建：

```powershell
& '<Unity安装目录>\Unity.exe' `
  -batchmode -quit `
  -projectPath 'C:\PokemonPicnic\unity-client' `
  -executeMethod PokemonPicnic.Editor.WebGLBuild.Build `
  -logFile 'C:\PokemonPicnic\unity-webgl-build.log'
```

成功后应存在：

```text
web-host/Build/PokemonPicnic.loader.js
web-host/Build/PokemonPicnic.data.unityweb
web-host/Build/PokemonPicnic.framework.js.unityweb
web-host/Build/PokemonPicnic.wasm.unityweb
```

不要直接双击 `index.html`；WebGL 必须通过 HTTP/HTTPS 访问。

## 6. 启动 Docker 服务

```powershell
cd C:\PokemonPicnic
docker compose config --quiet
docker compose up -d --build
docker compose ps
```

本地检查：

```powershell
curl.exe http://127.0.0.1:8000/health
curl.exe -I http://127.0.0.1:8080/
docker compose logs --tail 200 server web
```

容器启动时会自动运行 `alembic upgrade head`。Caddy 证书保存在 `caddy-data` volume，不会因普通容器重建丢失。

## 7. DNS 与樱花 FRP

### DNS

给公网域名设置 CNAME，目标必须是当前樱花节点显示的节点域名。当前已验证配置为：

```text
picnic.example.com CNAME frp-provider.example.com
```

如果更换樱花节点，必须同步更新 CNAME；不要继续指向旧节点域名。删除或解除其他隧道对同一自定义域名的占用。

### HTTPS 隧道

`PokemonPicnic` 隧道配置：

```text
类型：HTTPS
自定义域名：picnic.example.com
本地地址：127.0.0.1
本地端口：8443
Proxy Protocol：v2
```

HTTPS 隧道透传 TLS，因此目标必须是 Caddy 的 HTTPS 端口 `8443`，不能指向 HTTP 端口 `8080`。

只开启 FRP 的 Proxy Protocol v2 不够。仓库 `Caddyfile` 已在 `:443` 监听器启用 `proxy_protocol`，并只信任 Docker 私网来源。请求链路为：

```text
FRP PPv2 源 IP
  -> Caddy 解析 PPv2
  -> Caddy 写入 X-Forwarded-For
  -> Uvicorn 信任 Docker 代理网段
  -> FastAPI 获取玩家真实公网 IP
```

如果 FRP 开启 PPv2 但 Caddy 未配置解析，公网 TLS 会报 `Unexpected EOF`。如果 Caddy 已解析而 FRP 未发送 PPv2，也可能导致握手失败；两端必须一致。

## 8. HTTPS 与真实 IP 验证

DNS 生效且隧道在线后，Caddy 会通过 TLS-ALPN-01 自动申请和续期 Let’s Encrypt 证书：

```powershell
curl.exe -I https://picnic.example.com/
docker compose logs --tail 200 web
```

日志出现以下信息表示证书成功：

```text
certificate obtained successfully
```

创建一次验证码会话，然后查看后端日志：

```powershell
docker compose logs --since 2m server
```

Uvicorn 请求日志应显示玩家公网 IP，例如：

```text
115.194.7.22:0 - "POST /api/v1/auth/captcha/session HTTP/1.1" 200 OK
```

如果仍显示 `172.18.0.1`，说明 PPv2 未被正确解析或传递。不要仅依赖客户端传入的 `X-Forwarded-For`，否则会允许伪造 IP 绕过限流。

当前只配置 HTTPS 隧道时，`http://picnic.example.com` 不保证可用；对外统一使用 `https://picnic.example.com`。需要 HTTP 自动跳转时，应另建 HTTP 隧道指向 `127.0.0.1:8080`。

## 9. 邮件与滑块验证码验收

完整注册流程：

1. 打开 `https://picnic.example.com`。
2. 进入注册，填写用户名、邮箱和密码。
3. 点击发送验证码。
4. 完成阿里云滑动验证。
5. 在邮箱中取得 6 位验证码并完成注册。

后端日志应依次出现：

```text
POST /api/v1/auth/captcha/session 200
POST /api/v1/auth/captcha/verify 200
POST /api/v1/auth/send-code 200
POST /api/v1/auth/register 201
```

`send-code 200` 且用户收到邮件，表示 SMTP 配置有效；`register 201` 且数据库存在账号，表示验证码、risk ticket、邮件和注册链路全部完成。

继续用两台设备验证单账号登录：先在设备 A 登录，再在设备 B 登录同一账号。设备 A 应在最长约 10 秒内返回登录页；后端日志中设备 A 随后的 `/auth/session` 或游戏接口应返回 `401`，设备 B 保持 `200`。密码找回成功后，所有此前登录的设备也应重新登录。

WebGL 每次构建会生成 `web-host/build-version.json` 内容指纹，`loader.js` 将该版本追加到 Unity 四个构建资源 URL，并禁用 Unity IndexedDB 旧资源复用。Caddy 对入口与 `/Build/*` 返回 `Cache-Control: no-store`，避免手机 Safari 在连续发布后混用旧 `.data` 与新 `.wasm/framework`。若设备曾在此机制部署前打开过测试服，首次更新后需在 Safari 中清除一次该站点数据或关闭旧标签页后重新打开。

## 10. 备份、更新与回滚

备份 MySQL：

```powershell
docker compose exec -T mysql sh -c 'exec mysqldump -uroot -p"$MYSQL_ROOT_PASSWORD" pokemon_picnic' > backup.sql
```

更新测试服：

```powershell
cd C:\PokemonPicnic
git pull --ff-only origin main
docker compose config --quiet
docker compose up -d --build
docker compose ps
docker compose logs --tail 200 server web
```

代码回滚使用已确认的 Git 提交重新构建。数据库迁移只使用 Alembic 明确支持的 downgrade；不要删除 Docker volume 回滚玩家数据。

## 11. 运行注意事项

- Docker Desktop、MSL/樱花 FRP 客户端必须持续运行。
- Windows 进入睡眠会让测试服离线；测试期间关闭自动睡眠和网卡节能。
- Clash TUN 可与测试服同时使用，但 DNS、代理或网络切换后需要重新验证 FRP 在线状态。
- MySQL、Redis、FastAPI、Caddy 均配置 `restart: unless-stopped`，Docker Desktop 启动后会自动恢复。
- 定期检查 `docker compose ps`、磁盘空间、Caddy 证书日志和 FastAPI 持续 4xx/5xx。
- 首轮公网测试至少覆盖两个不同网络、PC/手机各一次、注册/登录/找回密码和完整营业日。
