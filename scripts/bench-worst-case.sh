#!/usr/bin/env bash
set -euo pipefail

IMAGE="${PERF_IMAGE:-ghcr.io/nickspaghetti/nick-spagetti-dev:local}"
SUFFIX="$(date +%s)-$$"
NET="bench-net-${SUFFIX}"
SQLD="bench-sqld-${SUFFIX}"
WEB="bench-web-${SUFFIX}"

cleanup() {
  docker rm -f "$WEB" "$SQLD" >/dev/null 2>&1 || true
  docker network rm "$NET" >/dev/null 2>&1 || true
}
trap cleanup EXIT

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

# Apply migrations and seed worst-case 180-post (~5.8 MB Markdown) + 18-project catalog
python3 - "$SQLD_PORT" <<'PY'
import json, pathlib, sys, urllib.request

port = sys.argv[1]
url = f"http://127.0.0.1:{port}/v2/pipeline"

def exec_batch(stmts):
    reqs = [{"type": "execute", "stmt": {"sql": s}} for s in stmts]
    reqs.append({"type": "close"})
    data = json.dumps({"requests": reqs}).encode("utf-8")
    req = urllib.request.Request(url, data=data, headers={"Content-Type": "application/json"})
    with urllib.request.urlopen(req, timeout=30) as resp:
        body = json.loads(resp.read().decode("utf-8"))
        for r in body.get("results", []):
            if r.get("type") == "error":
                raise RuntimeError(r)

sql_text = pathlib.Path("src/NickSpaghetti.Migrations/sql/migrations.sql").read_text(encoding="utf-8-sig")
mig_stmts = []
buf = []
for line in sql_text.splitlines():
    stripped = line.strip()
    if not stripped or stripped.startswith("--"):
        continue
    buf.append(line)
    if stripped.endswith(";"):
        stmt = "\n".join(buf).strip().rstrip(";")
        if stmt and stmt.upper() not in ("BEGIN TRANSACTION", "COMMIT"):
            mig_stmts.append(stmt)
        buf = []
exec_batch(mig_stmts)

# ~32 KB Markdown body per post => ~5.8 MB total across 180 posts
chunk = "# Section\n\nLorem ipsum dolor sit amet, consectetur adipiscing elit. Sed do eiusmod tempor incididunt.\n\n"
body_md = (chunk * 320).replace("'", "''")

post_stmts = []
for i in range(1, 181):
    ts = f"2026-11-{(i % 28) + 1:02d}T12:00:00Z"
    cat = "devlog" if i % 2 == 0 else "blog"
    post_stmts.append(
        f"INSERT INTO posts (id, slug, title, summary, body_markdown, category, published_at, created_at, updated_at, is_published, is_deleted) "
        f"VALUES ('wcpost{i:06d}', 'worst-case-post-{i:03d}', 'Worst Case Post {i}', 'Summary for worst case post {i}', '{body_md}', '{cat}', '{ts}', '{ts}', '{ts}', 1, 0)"
    )
for start in range(0, len(post_stmts), 30):
    exec_batch(post_stmts[start:start+30])

proj_stmts = []
for i in range(1, 19):
    cat = "repo" if i % 2 == 0 else "beastcoast"
    proj_stmts.append(
        f"INSERT INTO projects (id, slug, name, tagline, description_markdown, repo_url, category, tech_tags_json, featured_order, created_at, updated_at, is_published, is_deleted) "
        f"VALUES ('wcproj{i:06d}', 'worst-case-proj-{i:02d}', 'Worst Case Project {i}', 'Tagline {i}', '{body_md}', 'https://github.com/NickSpaghetti/nick-spagetti-dev', '{cat}', '[\"C# 15\"]', {i}, '2026-11-30T00:00:00Z', '2026-11-30T00:00:00Z', 1, 0)"
    )
exec_batch(proj_stmts)
print(f"Seeded 180 posts ({len(body_md) * 180:,} bytes Markdown) + 18 projects.")
PY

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

WEB_PID="$(docker inspect --format '{{.State.Pid}}' "$WEB")"

python3 - "$WEB_PORT" "$WEB_PID" <<'PY'
import concurrent.futures, math, pathlib, sys, time, urllib.request

port = sys.argv[1]
pid = int(sys.argv[2])
base = f"http://127.0.0.1:{port}"
routes = [
    "/",
    "/devlogs",
    "/posts/worst-case-post-001",
    "/devlogs?q=Lorem",
    "/projects",
    "/rss.xml",
    "/sitemap.xml",
    "/api/posts",
]

def read_vmhwm_mib():
    try:
        for line in pathlib.Path(f"/proc/{pid}/status").read_text().splitlines():
            if line.startswith("VmHWM:"):
                kb = int(line.split()[1])
                return kb / 1024.0
    except OSError:
        return None
    return None

def read_cpu_usec():
    try:
        cg = pathlib.Path(f"/proc/{pid}/cgroup").read_text().strip().splitlines()[-1].split(":")[-1]
        stat_path = pathlib.Path("/sys/fs/cgroup") / cg.lstrip("/") / "cpu.stat"
        for line in stat_path.read_text().splitlines():
            if line.startswith("usage_usec"):
                return int(line.split()[1])
    except OSError:
        return None
    return None

def fetch(url):
    t0 = time.perf_counter()
    with urllib.request.urlopen(url, timeout=15) as r:
        data = r.read()
        status = r.status
    return status, len(data), (time.perf_counter() - t0) * 1000.0

print(f"{'Route':<30} {'Bytes':>8} {'p95 (ms)':>10} {'VmHWM (MiB)':>13} {'Avg vCPU':>10}")
print("-" * 76)

max_hwm = 0.0
max_p95 = 0.0
for route in routes:
    url = base + route
    # Warmup
    status, size, _ = fetch(url)
    assert status == 200, f"{route} returned {status}"

    cpu0 = read_cpu_usec()
    t_start = time.perf_counter()
    latencies = []
    with concurrent.futures.ThreadPoolExecutor(max_workers=4) as ex:
        futs = [ex.submit(fetch, url) for _ in range(32)]
        for f in futs:
            st, sz, ms = f.result()
            assert st == 200, f"{route} returned {st}"
            size = sz
            latencies.append(ms)
    elapsed = time.perf_counter() - t_start
    cpu1 = read_cpu_usec()
    hwm = read_vmhwm_mib()

    latencies.sort()
    p95 = latencies[math.ceil(len(latencies) * 0.95) - 1]
    vcpu = ((cpu1 - cpu0) / 1_000_000.0 / elapsed) if (cpu0 is not None and cpu1 is not None and elapsed > 0) else float("nan")
    hwm_str = f"{hwm:.2f}" if hwm is not None else "n/a"
    vcpu_str = f"{vcpu:.4f}" if not math.isnan(vcpu) else "n/a"
    if hwm is not None:
        max_hwm = max(max_hwm, hwm)
    max_p95 = max(max_p95, p95)
    print(f"{route:<30} {size:>8} {p95:>10.2f} {hwm_str:>13} {vcpu_str:>10}")

if max_hwm <= 0.0:
    print("FAIL: Could not read /proc/<pid>/status VmHWM sample!", file=sys.stderr)
    sys.exit(1)
if max_hwm > 128.0:
    print(f"FAIL: Peak VmHWM {max_hwm:.2f} MiB exceeded 128.0 MiB gate!", file=sys.stderr)
    sys.exit(1)
print(f"\nPASS: Worst-case 180-post (~5.8 MB Markdown) peak VmHWM = {max_hwm:.2f} MiB (<= 128.0 MiB gate), worst p95 = {max_p95:.2f} ms.")
PY
