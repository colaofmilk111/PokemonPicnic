# PokemonPicnic 项目

2D 像素风宝可梦野餐模拟经营。Unity 2022.3.62f2c1 + FastAPI + MySQL。

## 快速进入

**完整项目状态、架构、脚本职责、API 契约、进度、约定 → 读 [`docs/project-skill.md`](docs/project-skill.md)**

## 常用命令

```bash
# 启动后端
cd server && bash dev_run.sh

# 提交 Gitee（令牌已在 .env）
git add -A && git commit -m "描述" && git push

# 重启后端（杀掉旧 uvicorn 全树）
# Claude 用: pkill -f "app.main:app"
```

## 关键约定

- 后端路由薄、service 厚；服务端权威经济（客户端只发动作）
- Unity legacy UGUI（不用 TMP）；asmdef = PokemonPicnic.Runtime
- 美术 PPU=32，等距瓦片 64×32
- 切用户必须 ResetLocalState 再 ApplyRemoteState（防串档）
- 会话同步防时间倒退（后端 /sync 校验 day/hour 只增不减）
- .env 含真实本地凭据（数据库/SMTP/Gitee Token 等），**绝不提交；文档只写占位符**
```
