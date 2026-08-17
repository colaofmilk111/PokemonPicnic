FROM python:3.12-slim

ENV PYTHONUNBUFFERED=1 \
    PYTHONDONTWRITEBYTECODE=1 \
    PIP_NO_CACHE_DIR=1

WORKDIR /app

# 系统依赖（PyMySQL 纯 Python，但 cryptography 构建可能需要）
RUN apt-get update && apt-get install -y --no-install-recommends \
    build-essential libffi-dev \
    && rm -rf /var/lib/apt/lists/*

COPY requirements.txt .
RUN pip install --upgrade pip && pip install -r requirements.txt

COPY . .

# entrypoint：等待 DB 就绪后执行迁移，再启动服务
COPY <<'EOF' /app/entrypoint.sh
#!/bin/sh
set -e
echo "[entrypoint] waiting for database..."
# 简单等待逻辑：重试 alembic 升级
for i in $(seq 1 30); do
  if alembic upgrade head; then
    break
  fi
  echo "[entrypoint] db not ready, retry in 2s ($i/30)"
  sleep 2
done
echo "[entrypoint] starting uvicorn..."
exec uvicorn app.main:app --host 0.0.0.0 --port 8000 \
  --workers "${WEB_CONCURRENCY:-1}" \
  --proxy-headers \
  --forwarded-allow-ips "${FORWARDED_ALLOW_IPS:-127.0.0.1,172.16.0.0/12}"
EOF
RUN sed -i 's/\r$//' /app/entrypoint.sh && chmod +x /app/entrypoint.sh

EXPOSE 8000
CMD ["/app/entrypoint.sh"]
