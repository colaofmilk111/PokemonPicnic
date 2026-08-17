/* eslint-disable */
/**
 * PokemonPicnic —— Unity WebGL 加载与自适应驱动
 *
 * 使用前：把 Unity 的 WebGL 构建产物（含 Build/、TemplateData/）放到本目录。
 *   构建时 Player Settings -> "Publishing Settings" 默认产物名即 BUILD_NAME。
 *
 * Unity 2022.3 的 WebGL 导出会生成一个 <BUILD_NAME>.loader.js，它提供全局 createUnityInstance。
 * 我们动态加载它，再把 canvas 交给 Unity，并做响应式缩放。
 */

// ====== 配置：按你的 Unity 项目名/产物路径修改 ======
const CONFIG = {
  buildName: "PokemonPicnic",                 // Unity Player Settings 中的 Product Name
  buildDir: "Build",                          // 构建产物目录（相对本文件）
  artifactSuffix: ".unityweb",                // Gzip + Decompression Fallback；未压缩构建改为 ""
  canvasId: "unity-canvas",
  // 是否在加载完成后隐藏地址栏/请求全屏（移动端体验）
  autoFullscreenOnMobile: true,
};

// =================================================
const canvas = document.getElementById(CONFIG.canvasId);
const gameContainer = document.getElementById("game-container");
const loadingScreen = document.getElementById("loading-screen");
const progressBar = document.getElementById("progress-bar");
const progressText = document.getElementById("progress-text");
const fullscreenBtn = document.getElementById("fullscreen-btn");

let canvasResizeFrame = 0;

function syncCanvasRenderSize() {
  canvasResizeFrame = 0;
  const rect = canvas.getBoundingClientRect();
  const dpr = Math.max(1, window.devicePixelRatio || 1);
  const width = Math.max(1, Math.round(rect.width * dpr));
  const height = Math.max(1, Math.round(rect.height * dpr));
  if (canvas.width !== width) canvas.width = width;
  if (canvas.height !== height) canvas.height = height;
}

function scheduleCanvasRenderSizeSync() {
  if (canvasResizeFrame) cancelAnimationFrame(canvasResizeFrame);
  canvasResizeFrame = requestAnimationFrame(() => {
    canvasResizeFrame = requestAnimationFrame(syncCanvasRenderSize);
  });
}

window.addEventListener("resize", scheduleCanvasRenderSizeSync, { passive: true });
window.addEventListener("orientationchange", scheduleCanvasRenderSizeSync, { passive: true });
if (typeof ResizeObserver !== "undefined" && gameContainer) {
  new ResizeObserver(scheduleCanvasRenderSizeSync).observe(gameContainer);
}
syncCanvasRenderSize();

function setProgress(p) {
  const pct = Math.round(p * 100);
  if (progressBar) progressBar.style.width = pct + "%";
  if (progressText) progressText.textContent = "载入中… " + pct + "%";
}

function hideLoading() {
  if (loadingScreen) loadingScreen.classList.add("hidden");
}

/** 动态加载 Unity loader 脚本。 */
function loadUnityLoader(src) {
  return new Promise((resolve, reject) => {
    const s = document.createElement("script");
    s.src = src;
    s.onload = resolve;
    s.onerror = () => reject(new Error("无法加载 Unity loader: " + src));
    document.body.appendChild(s);
  });
}

async function loadBuildVersion() {
  try {
    const response = await fetch("build-version.json", { cache: "no-store" });
    if (!response.ok) throw new Error(`HTTP ${response.status}`);
    const payload = await response.json();
    if (payload && payload.version) return String(payload.version);
  } catch (err) {
    console.warn("无法读取 WebGL 构建版本，将禁用本次资源缓存。", err);
  }
  return Date.now().toString(36);
}

function versionedAsset(url, buildVersion) {
  const separator = url.includes("?") ? "&" : "?";
  return `${url}${separator}v=${encodeURIComponent(buildVersion)}`;
}

async function bootstrap() {
  const name = CONFIG.buildName;
  const dir = CONFIG.buildDir;
  const buildVersion = await loadBuildVersion();
  const loaderUrl = versionedAsset(`${dir}/${name}.loader.js`, buildVersion);

  try {
    await loadUnityLoader(loaderUrl);
  } catch (err) {
    if (progressText) {
      progressText.textContent =
        "未找到 Unity 构建。请先把 WebGL 产物放入 " + dir + "/（见 README）。";
    }
    console.error(err);
    return;
  }

  if (typeof createUnityInstance !== "function") {
    console.error("createUnityInstance 未定义，请检查 loader 路径。");
    return;
  }

  createUnityInstance(
    canvas,
    {
      dataUrl: versionedAsset(`${dir}/${name}.data${CONFIG.artifactSuffix}`, buildVersion),
      frameworkUrl: versionedAsset(`${dir}/${name}.framework.js${CONFIG.artifactSuffix}`, buildVersion),
      codeUrl: versionedAsset(`${dir}/${name}.wasm${CONFIG.artifactSuffix}`, buildVersion),
      streamingAssetsUrl: "StreamingAssets",
      companyName: "PokemonPicnic",
      productName: name,
      productVersion: buildVersion,
      cacheControl: () => "no-store",
      // CSS 与渲染缓冲区由上面的 resize/orientationchange 同步统一管理。
      matchWebGLToCanvasSize: false,
      devicePixelRatio: 1,
    },
    (progress) => setProgress(progress)
  )
    .then((unityInstance) => {
      // 暴露给全局，便于 JS<->Unity 互调（如 SSE EventSource 桥接）
      window.unityInstance = unityInstance;
      scheduleCanvasRenderSizeSync();
      hideLoading();
      if (CONFIG.autoFullscreenOnMobile && isMobile()) {
        tryRequestFullscreen();
      }
    })
    .catch((message) => {
      console.error("Unity 启动失败：", message);
      if (progressText) progressText.textContent = "启动失败：" + message;
    });
}

function isMobile() {
  return /Android|iPhone|iPad|iPod|Mobile/i.test(navigator.userAgent);
}

function tryRequestFullscreen() {
  const el = document.documentElement;
  const fn = el.requestFullscreen || el.webkitRequestFullscreen;
  if (fn) fn.call(el).catch(() => {});
}

// 全屏按钮
if (fullscreenBtn) {
  fullscreenBtn.addEventListener("click", () => {
    if (document.fullscreenElement) {
      document.exitFullscreen?.();
    } else {
      tryRequestFullscreen();
    }
  });
}

// 阻止移动端双指缩放/上下拖动造成意外行为
document.addEventListener(
  "touchmove",
  (e) => e.preventDefault(),
  { passive: false }
);

bootstrap();
