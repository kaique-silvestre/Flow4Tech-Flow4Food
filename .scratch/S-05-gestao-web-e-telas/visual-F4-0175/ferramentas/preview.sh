#!/usr/bin/env bash
# Usage: preview.sh build|start|stop   (production bundle of the current checkout, served on 127.0.0.1:4399, API proxied to 127.0.0.1:18080)
set -euo pipefail
S="$(cd "$(dirname "$0")" && pwd)"
export F4V_OUT="${F4V_OUT:-${TMPDIR:-/tmp}/f4visual}"
F4V_OUT="${F4V_OUT%/}"
mkdir -p "$F4V_OUT/seed-out"
cd "$S/../../../../frontend/app"
case "${1:-start}" in
  build) pnpm exec vite build --outDir "$F4V_OUT/dist" --emptyOutDir ;;
  start) # a server left on the port would be captured in silence instead of this build
         if lsof -t -nP -iTCP:4399 -sTCP:LISTEN >/dev/null; then echo "port 4399 is busy: stop that server first" >&2; exit 1; fi
         API_URL=http://127.0.0.1:18080 python3 -I -c 'import subprocess,sys; s=sys.argv[1]; p=subprocess.Popen(["pnpm","exec","vite","preview","--outDir",s+"/dist","--host","127.0.0.1","--port","4399","--strictPort"],stdout=open(s+"/preview.log","w"),stderr=subprocess.STDOUT,stdin=subprocess.DEVNULL,start_new_session=True); open(s+"/preview.pid","w").write(str(p.pid))' "$F4V_OUT" ;;
  stop)  kill -- -"$(cat "$F4V_OUT/preview.pid")" 2>/dev/null || true; pkill -f "preview --outDir $F4V_OUT/dist" || true
         for _ in $(seq 50); do lsof -t -nP -iTCP:4399 -sTCP:LISTEN >/dev/null || break; /bin/sleep 0.2; done ;;
esac
