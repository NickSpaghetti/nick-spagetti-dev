#!/usr/bin/env bash
set -euo pipefail

IMAGE="${PERF_IMAGE:-ghcr.io/nickspaghetti/nick-spagetti-dev:local}"
SPECMATIC_IMAGE="${SPECMATIC_IMAGE:-specmatic/specmatic:2.56.1}"
SUFFIX="$(date +%s)-$$"
NET="contract-net-${SUFFIX}"
SQLD="contract-sqld-${SUFFIX}"
WEB="contract-web-${SUFFIX}"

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

# Bootstrap schema + seed rows via Hrana HTTP
curl -fsS -X POST "http://127.0.0.1:${SQLD_PORT}/v2/pipeline" \
  -H "Content-Type: application/json" \
  -d '{
    "requests": [
      {"type":"execute","stmt":{"sql":"CREATE TABLE IF NOT EXISTS posts (id TEXT PRIMARY KEY, slug TEXT UNIQUE NOT NULL, title TEXT NOT NULL, summary TEXT NOT NULL, body_markdown TEXT NOT NULL, category TEXT NOT NULL, cover_image_url TEXT NULL, published_at TEXT NULL, created_at TEXT NOT NULL, updated_at TEXT NOT NULL, is_published INTEGER NOT NULL, is_deleted INTEGER NOT NULL DEFAULT 0, deleted_at TEXT NULL)"}},
      {"type":"execute","stmt":{"sql":"CREATE TABLE IF NOT EXISTS projects (id TEXT PRIMARY KEY, slug TEXT UNIQUE NOT NULL, name TEXT NOT NULL, tagline TEXT NOT NULL, description_markdown TEXT NOT NULL, repo_url TEXT NULL, live_url TEXT NULL, category TEXT NOT NULL, tech_tags_json TEXT NOT NULL, featured_order INTEGER NOT NULL, cover_image_url TEXT NULL, created_at TEXT NOT NULL, updated_at TEXT NOT NULL, is_published INTEGER NOT NULL, is_deleted INTEGER NOT NULL DEFAULT 0, deleted_at TEXT NULL)"}},
      {"type":"execute","stmt":{"sql":"INSERT INTO posts (id, slug, title, summary, body_markdown, category, published_at, created_at, updated_at, is_published, is_deleted) VALUES (\u0027ctpost000001\u0027, \u0027contract-post\u0027, \u0027Contract Post\u0027, \u0027Summary\u0027, \u0027# Hi\u0027, \u0027devlog\u0027, \u00272026-11-30T00:00:00Z\u0027, \u00272026-11-30T00:00:00Z\u0027, \u00272026-11-30T00:00:00Z\u0027, 1, 0)"}},
      {"type":"execute","stmt":{"sql":"INSERT INTO projects (id, slug, name, tagline, description_markdown, repo_url, category, tech_tags_json, featured_order, created_at, updated_at, is_published, is_deleted) VALUES (\u0027ctproj000001\u0027, \u0027contract-proj\u0027, \u0027Contract Project\u0027, \u0027Tagline\u0027, \u0027Desc\u0027, \u0027https://github.com/NickSpaghetti/nick-spagetti-dev\u0027, \u0027repo\u0027, \u0027[\"C# 15\"]\u0027, 1, \u00272026-11-30T00:00:00Z\u0027, \u00272026-11-30T00:00:00Z\u0027, 1, 0)"}},
      {"type":"close"}
    ]
  }' >/dev/null

docker run -d --rm \
  --name "$WEB" \
  --network "$NET" \
  --cpus=0.25 \
  --memory=512m \
  -e ASPNETCORE_ENVIRONMENT=Production \
  -e "TURSO_DATABASE_URL=http://${SQLD}:8080" \
  -e "ADMIN_API_TOKEN=contract-test-secret" \
  -p 127.0.0.1::8080 \
  "$IMAGE" >/dev/null

WEB_PORT="$(docker port "$WEB" 8080/tcp | head -n1 | awk -F: '{print $NF}')"
for _ in $(seq 1 40); do
  if curl -fsS "http://127.0.0.1:${WEB_PORT}/healthz" >/dev/null 2>&1; then
    break
  fi
  sleep 0.25
done

# Verify OpenAPI spec is NOT exposed in production
OPENAPI_STATUS="$(curl -s -o /dev/null -w '%{http_code}' "http://127.0.0.1:${WEB_PORT}/openapi/v1.json")"
if [ "$OPENAPI_STATUS" != "404" ]; then
  echo "FAIL: /openapi/v1.json returned ${OPENAPI_STATUS} in Production (must be 404)" >&2
  exit 1
fi

# Run Specmatic contract tests inside the isolated Docker network
docker run --rm \
  --network "$NET" \
  -v "$(pwd)/contracts:/contracts:ro" \
  "$SPECMATIC_IMAGE" test /contracts/openapi.json \
  --testBaseURL="http://${WEB}:8080"
