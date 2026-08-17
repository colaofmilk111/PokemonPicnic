#!/usr/bin/env bash
# 本地开发启动脚本。配置从 server/.env 读取（pydantic-settings 自动加载）。
# 首次使用：cp .env.example .env，然后按需修改 DATABASE_URL（MySQL 或 SQLite）。
# 用法: cd server && bash dev_run.sh
set -e
cd "$(dirname "$0")"

if [ ! -f .env ]; then
  echo "[dev_run] ⚠️ 未找到 .env，将使用 config.py 默认配置。建议: cp .env.example .env"
else
  echo "[dev_run] 读取 .env"
fi

.venv/bin/python -m app.bootstrap
exec .venv/bin/uvicorn app.main:app --reload --host 127.0.0.1 --port 8000
