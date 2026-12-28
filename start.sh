#!/bin/sh
set -u

cd /app
echo "[BOOT] Container start: $(date -Iseconds)"
echo "[BOOT] Worker directory:"
ls -la /app/worker || true

WORKER_DLL=/app/worker/KyoshinPrivateWorker.dll
if [ ! -f "$WORKER_DLL" ]; then
  echo "[BOOT][FATAL] Worker DLL missing: $WORKER_DLL"
  exit 1
fi

echo "[BOOT] Launching .NET worker"
dotnet "$WORKER_DLL" &
WORKER_PID=$!
echo "[BOOT] Worker PID=$WORKER_PID"

cleanup() {
  echo "[BOOT] Stopping processes"
  [ -n "${NODE_PID:-}" ] && kill "$NODE_PID" 2>/dev/null || true
  kill "$WORKER_PID" 2>/dev/null || true
}
trap cleanup INT TERM EXIT

n=0
while [ "$n" -lt 45 ]; do
  if ! kill -0 "$WORKER_PID" 2>/dev/null; then
    echo "[BOOT][FATAL] .NET worker stopped before health check"
    wait "$WORKER_PID"
    code=$?
    echo "[BOOT][FATAL] .NET exit code=$code"
    exit 1
  fi
  if curl -fsS http://127.0.0.1:3100/health >/dev/null 2>&1; then
    echo "[BOOT] Worker health check OK"
    break
  fi
  n=$((n + 1))
  sleep 1
done

if [ "$n" -ge 45 ]; then
  echo "[BOOT][FATAL] Worker health check timed out"
  exit 1
fi

echo "[BOOT] Launching Node.js server"
node /app/server.js &
NODE_PID=$!
wait "$NODE_PID"
code=$?
echo "[BOOT] Node.js exit code=$code"
exit "$code"
