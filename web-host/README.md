# Web 宿主（加载 Unity WebGL）

负责把 Unity 导出的 WebGL 构建以**响应式**方式加载，适配 PC / 手机 / 平板。

## 文件

| 文件 | 作用 |
|------|------|
| `index.html` | 页面骨架：canvas + 加载条 + 全屏按钮，含移动端 viewport |
| `styles.css` | 等比缩放、像素风渲染、安全区适配 |
| `loader.js` | 动态加载 Unity 的 `*.loader.js`，调用 `createUnityInstance`，驱动进度与全屏 |

## 接入 Unity 构建

1. 在 Unity 2022.3 里选择 `PokemonPicnic → Build WebGL`。编辑器脚本会使用 `Assets/test2.unity` 构建 Gzip + Decompression Fallback 版本，并自动发布到本目录；也可以手动使用 `File → Build Settings → WebGL → Build`。
2. 把导出的内容放入本目录，使其结构为：
   ```
   web-host/
   ├── index.html
   ├── styles.css
   ├── loader.js
   └── Build/
       ├── PokemonPicnic.loader.js
       ├── PokemonPicnic.data.unityweb
       ├── PokemonPicnic.framework.js.unityweb
       └── PokemonPicnic.wasm.unityweb
   ```
   > 上述名称对应 Gzip + Decompression Fallback。若你的产物名不同，修改 `loader.js` 顶部 `CONFIG.buildName`；若使用未压缩构建，把 `CONFIG.artifactSuffix` 改为空字符串。

## 本地预览

```bash
cd web-host
python3 -m http.server 8080        # 或 npx serve .
# 浏览器打开 http://localhost:8080
```

使用仓库根目录的 Docker Compose 时，Caddy 已挂载该目录，可直接访问 `http://127.0.0.1:8080`。公网 HTTPS、樱花 FRP 和 Proxy Protocol v2 配置见 `docs/windows-test-deployment.md`。

## 多端适配要点

- **PC**：canvas 居中、`object-fit: contain` 保持比例。
- **手机/平板**：viewport 禁止缩放，`touch-action: none` 把触摸交给 Unity；点击进入可请求全屏。
- **像素风**：canvas `image-rendering: pixelated` 关闭平滑。
- **安全区**：全屏按钮使用 `env(safe-area-inset-*)` 避开刘海/圆角。

## JS ↔ Unity 互调（用于 SSE 等增强）

`loader.js` 把 `window.unityInstance` 暴露出来。可用：

- JS → Unity：`unityInstance.SendMessage(gameObject, method, value)`
- Unity → JS：在 Unity 中用 `.jslib` 插件 `ExternalCall` / `mergeInto` 暴露函数。

例如实时排行榜 SSE：在浏览器用 `EventSource` 订阅 `/leaderboard/stream`，收到数据后 `SendMessage("LeaderboardService", "OnSseUpdate", json)` 推回 Unity。
