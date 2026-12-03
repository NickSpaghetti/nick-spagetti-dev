#!/usr/bin/env bash
set -euo pipefail

IMAGE="${PERF_IMAGE:-ghcr.io/nickspaghetti/nick-spagetti-dev:local}"
SUFFIX="$(date +%s)-$$"
NET="lh-net-${SUFFIX}"
SQLD="lh-sqld-${SUFFIX}"
WEB="lh-web-${SUFFIX}"
TMP_DIR="$(mktemp -d)"
REPORT="${TMP_DIR}/lighthouse-${SUFFIX}.json"

LH_CHROME_PID=""
cleanup() {
  if [ -n "$LH_CHROME_PID" ]; then
    kill "$LH_CHROME_PID" >/dev/null 2>&1 || true
  fi
  docker rm -f "$WEB" "$SQLD" >/dev/null 2>&1 || true
  docker network rm "$NET" >/dev/null 2>&1 || true
  rm -rf "$TMP_DIR"
}
trap cleanup EXIT

CHROME_BIN="${CHROME_PATH:-$(command -v chromium || command -v google-chrome-stable || command -v chromium-browser || true)}"
if [ -z "$CHROME_BIN" ]; then
  echo "No Chromium/Chrome binary found. Set CHROME_PATH." >&2
  exit 1
fi

docker network create "$NET" >/dev/null

docker run -d --rm \
  --name "$SQLD" \
  --network "$NET" \
  -e SQLD_NODE=primary \
  -p 127.0.0.1::8080 \
  ghcr.io/tursodatabase/libsql-server:latest >/dev/null

SQLD_PORT="$(docker port "$SQLD" 8080/tcp | head -n1 | awk -F: '{print $NF}')"
for _ in $(seq 1 40); do
  if curl -fsS "http://127.0.0.1:${SQLD_PORT}/health" >/dev/null 2>&1; then
    break
  fi
  sleep 0.25
done

# Apply minimal schema + seed row via Hrana HTTP
curl -fsS -X POST "http://127.0.0.1:${SQLD_PORT}/v2/pipeline" \
  -H "Content-Type: application/json" \
  -d '{
    "requests": [
      {"type":"execute","stmt":{"sql":"CREATE TABLE IF NOT EXISTS posts (id TEXT PRIMARY KEY, slug TEXT UNIQUE NOT NULL, title TEXT NOT NULL, summary TEXT NOT NULL, body_markdown TEXT NOT NULL, category TEXT NOT NULL, cover_image_url TEXT NULL, published_at TEXT NULL, created_at TEXT NOT NULL, updated_at TEXT NOT NULL, is_published INTEGER NOT NULL, is_deleted INTEGER NOT NULL DEFAULT 0, deleted_at TEXT NULL)"}},
      {"type":"execute","stmt":{"sql":"CREATE TABLE IF NOT EXISTS projects (id TEXT PRIMARY KEY, slug TEXT UNIQUE NOT NULL, name TEXT NOT NULL, tagline TEXT NOT NULL, description_markdown TEXT NOT NULL, repo_url TEXT NULL, live_url TEXT NULL, category TEXT NOT NULL, tech_tags_json TEXT NOT NULL, featured_order INTEGER NOT NULL, cover_image_url TEXT NULL, created_at TEXT NOT NULL, updated_at TEXT NOT NULL, is_published INTEGER NOT NULL, is_deleted INTEGER NOT NULL DEFAULT 0, deleted_at TEXT NULL)"}},
      {"type":"execute","stmt":{"sql":"INSERT INTO posts (id, slug, title, summary, body_markdown, category, published_at, created_at, updated_at, is_published, is_deleted) VALUES (\u0027lhpost000001\u0027, \u0027hello-beastcoast\u0027, \u0027Building on .NET 11 Native AOT\u0027, \u0027Devlog summary.\u0027, \u0027# Hello\u0027, \u0027devlog\u0027, \u00272026-11-30T00:00:00Z\u0027, \u00272026-11-30T00:00:00Z\u0027, \u00272026-11-30T00:00:00Z\u0027, 1, 0)"}},
      {"type":"execute","stmt":{"sql":"INSERT INTO projects (id, slug, name, tagline, description_markdown, repo_url, category, tech_tags_json, featured_order, created_at, updated_at, is_published, is_deleted) VALUES (\u0027lhproj000001\u0027, \u0027nick-spagetti-dev\u0027, \u0027nick-spagetti-dev\u0027, \u0027Portfolio and BeastCoast devlog.\u0027, \u0027Desc\u0027, \u0027https://github.com/NickSpaghetti/nick-spagetti-dev\u0027, \u0027software\u0027, \u0027[\"C# 15\",\"HTMX 4\"]\u0027, 1, \u00272026-11-30T00:00:00Z\u0027, \u00272026-11-30T00:00:00Z\u0027, 1, 0)"}},
      {"type":"close"}
    ]
  }' >/dev/null

docker run -d --rm \
  --name "$WEB" \
  --network "$NET" \
  --cpus=0.25 \
  --memory=512m \
  --memory-swap=512m \
  -e ASPNETCORE_ENVIRONMENT=Production \
  -e "TURSO_DATABASE_URL=http://${SQLD}:8080" \
  -p 127.0.0.1::8080 \
  "$IMAGE" >/dev/null

WEB_PORT="$(docker port "$WEB" 8080/tcp | head -n1 | awk -F: '{print $NF}')"
for _ in $(seq 1 40); do
  if curl -fsS "http://127.0.0.1:${WEB_PORT}/healthz" >/dev/null 2>&1; then
    break
  fi
  sleep 0.25
done

# Warm up the container + DB connection pool before measuring
curl -fsS "http://127.0.0.1:${WEB_PORT}/" >/dev/null
sleep 0.5

# Launch one explicit headless Chromium with a known CDP port and --disable-dev-shm-usage
# to eliminate chrome-launcher's flaky dynamic-port polling on shared CI runners.
LH_DEBUG_PORT="$((9300 + (RANDOM % 400)))"
"$CHROME_BIN" \
  --headless=new \
  --no-sandbox \
  --no-first-run \
  --no-default-browser-check \
  --disable-gpu \
  --disable-dev-shm-usage \
  --disable-extensions \
  --remote-debugging-address=127.0.0.1 \
  --remote-debugging-port="$LH_DEBUG_PORT" \
  --user-data-dir="${TMP_DIR}/lh-chrome" \
  about:blank >"${TMP_DIR}/chrome.log" 2>&1 &
LH_CHROME_PID=$!

for _ in $(seq 1 120); do
  if curl -fsS "http://127.0.0.1:${LH_DEBUG_PORT}/json/version" >/dev/null 2>&1; then
    break
  fi
  sleep 0.25
done
if ! curl -fsS "http://127.0.0.1:${LH_DEBUG_PORT}/json/version" >/dev/null; then
  echo "Headless Chrome failed to open CDP port ${LH_DEBUG_PORT}. Log:" >&2
  cat "${TMP_DIR}/chrome.log" >&2 || true
  exit 1
fi

# Take the median of 3 Lighthouse runs to eliminate single-run shared-runner CPU spikes
# while still strictly enforcing all performance/TBT/LCP gates.
PERFS=(); A11YS=(); BPS=(); SEOS=(); LCPS=(); CLSS=(); TBTS=()
for run in 1 2 3; do
  RUN_REPORT="${REPORT%.json}-run${run}.json"
  npx --yes lighthouse "http://127.0.0.1:${WEB_PORT}/" \
    --port="$LH_DEBUG_PORT" \
    --output=json \
    --output-path="$RUN_REPORT" \
    --quiet
  PERFS+=("$(jq -r '(.categories.performance.score * 100) | round' "$RUN_REPORT")")
  A11YS+=("$(jq -r '(.categories.accessibility.score * 100) | round' "$RUN_REPORT")")
  BPS+=("$(jq -r '(.categories["best-practices"].score * 100) | round' "$RUN_REPORT")")
  SEOS+=("$(jq -r '(.categories.seo.score * 100) | round' "$RUN_REPORT")")
  LCPS+=("$(jq -r '.audits["largest-contentful-paint"].numericValue | round' "$RUN_REPORT")")
  CLSS+=("$(jq -r '.audits["cumulative-layout-shift"].numericValue' "$RUN_REPORT")")
  TBTS+=("$(jq -r '.audits["total-blocking-time"].numericValue | round' "$RUN_REPORT")")
  rm -f "$RUN_REPORT"
done

kill "$LH_CHROME_PID" >/dev/null 2>&1 || true
LH_CHROME_PID=""

median3() { printf '%s\n' "$1" "$2" "$3" | sort -g | sed -n '2p'; }

PERF="$(median3 "${PERFS[@]}")"
A11Y="$(median3 "${A11YS[@]}")"
BP="$(median3 "${BPS[@]}")"
SEO="$(median3 "${SEOS[@]}")"
LCP="$(median3 "${LCPS[@]}")"
CLS="$(median3 "${CLSS[@]}")"
TBT="$(median3 "${TBTS[@]}")"

echo "Lighthouse Results (median of 3 runs, prod Native AOT container):"
echo "  Performance    : ${PERF} (gate >= 95)"
echo "  Accessibility  : ${A11Y} (gate >= 95)"
echo "  Best Practices : ${BP} (gate >= 95)"
echo "  SEO            : ${SEO} (gate >= 95)"
echo "  LCP            : ${LCP} ms (gate <= 1500 ms)"
echo "  CLS            : ${CLS} (gate <= 0.05)"
echo "  TBT            : ${TBT} ms (gate <= 50 ms)"

FAILED=0
[ "$PERF" -ge 95 ] || { echo "FAIL: Performance ${PERF} < 95" >&2; FAILED=1; }
[ "$A11Y" -ge 95 ] || { echo "FAIL: Accessibility ${A11Y} < 95" >&2; FAILED=1; }
[ "$BP" -ge 95 ] || { echo "FAIL: Best Practices ${BP} < 95" >&2; FAILED=1; }
[ "$SEO" -ge 95 ] || { echo "FAIL: SEO ${SEO} < 95" >&2; FAILED=1; }
[ "$LCP" -le 1500 ] || { echo "FAIL: LCP ${LCP} ms > 1500 ms" >&2; FAILED=1; }
awk -v cls="$CLS" 'BEGIN { exit !(cls <= 0.05) }' || { echo "FAIL: CLS ${CLS} > 0.05" >&2; FAILED=1; }
[ "$TBT" -le 50 ] || { echo "FAIL: TBT ${TBT} ms > 50 ms" >&2; FAILED=1; }

# Browser JS Heap & DOM node gate via Chromium CDP (<= 5 MB JSHeapUsed, <= 1500 DOM nodes)
TMP_DIR="$TMP_DIR" CHROME_BIN="$CHROME_BIN" WEB_PORT="$WEB_PORT" node - <<'NODE' || FAILED=1
const { spawn } = require('child_process');

async function checkRoute(port, path) {
  const dbgPort = 9240 + Math.floor(Math.random() * 400);
  const userDataDir = `${process.env.TMP_DIR}/cdp-gate-${process.pid}-${dbgPort}`;
  const proc = spawn(process.env.CHROME_BIN, [
    '--headless=new', '--no-sandbox', '--disable-gpu', '--disable-dev-shm-usage', '--disable-extensions',
    `--remote-debugging-port=${dbgPort}`, `--user-data-dir=${userDataDir}`,
    `http://127.0.0.1:${port}${path}`
  ], { stdio: 'ignore' });

  try {
    let page = null;
    for (let i = 0; i < 40; i++) {
      await new Promise(r => setTimeout(r, 150));
      try {
        const targets = await (await fetch(`http://127.0.0.1:${dbgPort}/json`)).json();
        page = targets.find(t => t.type === 'page' && t.url.includes(`:${port}`));
        if (page) break;
      } catch {}
    }
    if (!page) throw new Error(`CDP target not found for ${path}`);

    const ws = new WebSocket(page.webSocketDebuggerUrl);
    await new Promise(r => ws.addEventListener('open', r));
    await new Promise(r => setTimeout(r, 800));
    const send = (method, params = {}) => new Promise(resolve => {
      const id = Math.floor(Math.random() * 1e6);
      const onMsg = e => {
        const msg = JSON.parse(e.data);
        if (msg.id === id) { ws.removeEventListener('message', onMsg); resolve(msg.result); }
      };
      ws.addEventListener('message', onMsg);
      ws.send(JSON.stringify({ id, method, params }));
    });

    await send('Performance.enable');
    const { metrics } = await send('Performance.getMetrics');
    const heapMb = (metrics.find(m => m.name === 'JSHeapUsedSize')?.value ?? 0) / (1024 * 1024);
    const nodes = metrics.find(m => m.name === 'Nodes')?.value ?? 0;
    ws.close();

    console.log(`  CDP ${path.padEnd(10)} : JSHeapUsed=${heapMb.toFixed(2)} MB (<= 5.0 MB), DOMNodes=${nodes} (<= 1500)`);
    if (heapMb > 5.0) throw new Error(`${path}: JSHeapUsed ${heapMb.toFixed(2)} MB > 5.0 MB`);
    if (nodes > 1500) throw new Error(`${path}: DOMNodes ${nodes} > 1500`);
  } finally {
    proc.kill();
    await new Promise(r => setTimeout(r, 200));
  }
}

(async () => {
  console.log('Browser Memory & DOM Gates:');
  for (const path of ['/', '/projects', '/devlogs']) {
    await checkRoute(process.env.WEB_PORT, path);
  }
})().catch(err => { console.error('FAIL:', err.message); process.exit(1); });
NODE

exit "$FAILED"
