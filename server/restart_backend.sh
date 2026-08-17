#!/usr/bin/env bash
# Restart the local FastAPI backend and verify it is ready.
#
# Usage:
#   cd server && bash restart_backend.sh
#   cd server && bash restart_backend.sh --no-reload
#   cd server && bash restart_backend.sh --stop
#   cd server && bash restart_backend.sh --status

set -euo pipefail

cd "$(dirname "$0")"

HOST="127.0.0.1"
PORT="8000"
RELOAD="1"
RUN_BOOTSTRAP="1"
ACTION="restart"
TIMEOUT_SECONDS="25"

while [ "$#" -gt 0 ]; do
  case "$1" in
    --host)
      HOST="${2:-}"
      shift 2
      ;;
    --port)
      PORT="${2:-}"
      shift 2
      ;;
    --reload)
      RELOAD="1"
      shift
      ;;
    --no-reload)
      RELOAD="0"
      shift
      ;;
    --no-bootstrap)
      RUN_BOOTSTRAP="0"
      shift
      ;;
    --timeout)
      TIMEOUT_SECONDS="${2:-}"
      shift 2
      ;;
    --stop)
      ACTION="stop"
      shift
      ;;
    --status)
      ACTION="status"
      shift
      ;;
    -h|--help)
      sed -n '2,10p' "$0"
      exit 0
      ;;
    *)
      echo "[restart_backend] Unknown argument: $1" >&2
      exit 2
      ;;
  esac
done

SERVER_DIR="$(pwd)"
RUNTIME_DIR="$SERVER_DIR/.runtime"
PID_FILE="$RUNTIME_DIR/backend.pid"
LOG_FILE="$RUNTIME_DIR/backend.log"
APP_MODULE="app.main:app"

mkdir -p "$RUNTIME_DIR"

command_for_pid() {
  ps -p "$1" -o command= 2>/dev/null || true
}

pid_is_project_backend() {
  local pid="$1"
  local cmd
  cmd="$(command_for_pid "$pid")"
  case "$cmd" in
    *"$SERVER_DIR"*"dev_run.sh"*|*"$SERVER_DIR"*".venv/bin/uvicorn $APP_MODULE"*|*"uvicorn $APP_MODULE"*)
      return 0
      ;;
    *)
      return 1
      ;;
  esac
}

kill_pid_gracefully() {
  local pid="$1"
  if ! kill -0 "$pid" 2>/dev/null; then
    return 0
  fi
  echo "[restart_backend] stopping pid $pid"
  kill "$pid" 2>/dev/null || true
}

collect_backend_pids() {
  local pid cmd

  if [ -f "$PID_FILE" ]; then
    pid="$(cat "$PID_FILE" 2>/dev/null || true)"
    if [ -n "$pid" ] && kill -0 "$pid" 2>/dev/null; then
      echo "$pid"
    fi
  fi

  if command -v pgrep >/dev/null 2>&1; then
    pgrep -f "$SERVER_DIR.*dev_run.sh" 2>/dev/null || true
    pgrep -f "$SERVER_DIR/.venv/bin/uvicorn $APP_MODULE" 2>/dev/null || true
    pgrep -f "uvicorn $APP_MODULE .*--port $PORT" 2>/dev/null || true
  fi

  if command -v lsof >/dev/null 2>&1; then
    for pid in $(lsof -tiTCP:"$PORT" -sTCP:LISTEN 2>/dev/null || true); do
      if pid_is_project_backend "$pid"; then
        echo "$pid"
      fi
    done
  fi
}

stop_backend() {
  local pids unique pid cmd
  pids="$(collect_backend_pids | awk '!seen[$0]++')"
  if [ -z "$pids" ]; then
    echo "[restart_backend] no matching backend process found"
    rm -f "$PID_FILE"
    return 0
  fi

  for pid in $pids; do
    kill_pid_gracefully "$pid"
  done

  sleep 1

  unique="$(collect_backend_pids | awk '!seen[$0]++')"
  for pid in $unique; do
    if kill -0 "$pid" 2>/dev/null; then
      cmd="$(command_for_pid "$pid")"
      echo "[restart_backend] force stopping pid $pid :: $cmd"
      kill -9 "$pid" 2>/dev/null || true
    fi
  done

  rm -f "$PID_FILE"
}

status_backend() {
  local code
  if command -v curl >/dev/null 2>&1; then
    code="$(curl -sS -o /dev/null -w '%{http_code}' "http://$HOST:$PORT/openapi.json" 2>/dev/null || true)"
    if [ "$code" = "200" ]; then
      echo "[restart_backend] running: http://$HOST:$PORT"
      return 0
    fi
  fi
  echo "[restart_backend] not ready on http://$HOST:$PORT"
  return 1
}

start_backend() {
  local cmd pid code deadline

  if [ "$RUN_BOOTSTRAP" = "1" ]; then
    echo "[restart_backend] bootstrap"
    .venv/bin/python -m app.bootstrap
  fi

  cmd=(.venv/bin/uvicorn "$APP_MODULE" --host "$HOST" --port "$PORT")
  if [ "$RELOAD" = "1" ]; then
    cmd+=(--reload)
  fi

  echo "[restart_backend] starting ${cmd[*]}"
  {
    echo ""
    echo "===== $(date '+%Y-%m-%d %H:%M:%S') restart_backend ====="
    echo "[restart_backend] ${cmd[*]}"
  } >> "$LOG_FILE"

  nohup "${cmd[@]}" >> "$LOG_FILE" 2>&1 &
  pid="$!"
  echo "$pid" > "$PID_FILE"
  echo "[restart_backend] pid $pid, log $LOG_FILE"

  deadline=$((SECONDS + TIMEOUT_SECONDS))
  while [ "$SECONDS" -le "$deadline" ]; do
    if ! kill -0 "$pid" 2>/dev/null; then
      echo "[restart_backend] backend process exited early" >&2
      tail -n 80 "$LOG_FILE" >&2 || true
      exit 1
    fi
    if command -v curl >/dev/null 2>&1; then
      code="$(curl -sS -o /dev/null -w '%{http_code}' "http://$HOST:$PORT/openapi.json" 2>/dev/null || true)"
      if [ "$code" = "200" ]; then
        echo "[restart_backend] ready: http://$HOST:$PORT"
        return 0
      fi
    elif command -v lsof >/dev/null 2>&1 && lsof -nP -iTCP:"$PORT" -sTCP:LISTEN >/dev/null 2>&1; then
      echo "[restart_backend] listening: http://$HOST:$PORT"
      return 0
    fi
    sleep 1
  done

  echo "[restart_backend] backend did not become ready in ${TIMEOUT_SECONDS}s" >&2
  tail -n 80 "$LOG_FILE" >&2 || true
  exit 1
}

case "$ACTION" in
  stop)
    stop_backend
    ;;
  status)
    status_backend
    ;;
  restart)
    stop_backend
    start_backend
    ;;
esac
