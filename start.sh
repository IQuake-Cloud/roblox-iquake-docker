#!/bin/sh
set -u

echo "[BOOT] Container start"
echo "[BOOT] Current directory: $(pwd)"
echo "[BOOT] Checking worker files"
ls -la /app/worker || true

if [ ! -f /app/worker/KyoshinPrivateWorker.dll ]; then
  echo "[BOOT][ERROR] /app/worker/KyoshinPrivateWorker.dll not found"
  echo "[BOOT] Files under /app:"
  find /app -maxdepth 3 -type f -print 2>/dev/null || true
  exit 1
fi

echo "[BOOT] Starting .NET worker"
dotnet /app/worker/KyoshinPrivateWorker.dll &
WORKER_PID=$!
echo "[BOOT] .NET worker PID=$WORKER_PID"

# Wait up to 30 seconds for the private worker's health endpoint.
i=0
while [ "$i" -lt 30 ]; do
  if ! kill -0 "$WORKER_PID" 2>/dev/null; then
    echo "[BOOT][ERROR] .NET worker exited during startup"
    wait "$WORKER_PID"
    WORKER_EXIT=$?
    echo "[BOOT][ERROR] .NET worker exit code=$WORKER_EXIT"
    exit "$WORKER_EXIT"
  fi

  if curl -fsS http://127.0.0.1:3100/health >/dev/null 2>&1; then
    echo "[BOOT] .NET worker health check passed"
    break
  fi

  i=$((i + 1))
  sleep 1
done

if [ "$i" -ge 30 ]; then
  echo "[BOOT][ERROR] .NET worker did not become healthy within 30 seconds"
  kill "$WORKER_PID" 2>/dev/null || true
  wait "$WORKER_PID" || true
  exit 1
fi

echo "[BOOT] Starting Node.js server"
node /app/server.js &
NODE_PID=$!
echo "[BOOT] Node.js PID=$NODE_PID"

shutdown() {
  echo "[BOOT] Shutting down"
  kill "$NODE_PID" "$WORKER_PID" 2>/dev/null || true
}
trap shutdown INT TERM EXIT

wait "$NODE_PID"
NODE_EXIT=$?
echo "[BOOT] Node.js exited with code=$NODE_EXIT"
exit "$NODE_EXIT"
