#!/usr/bin/env bash
set -euo pipefail

PROJECT="src/NickSpaghetti.Migrations"
VERSIONS_DIR="${PROJECT}/sql/versions"
BASE_REF="${BASE_REF:-}"

echo "[1/4] Checking for pending EF Core model changes..."
mise exec -- dotnet tool restore >/dev/null
mise exec -- dotnet ef migrations has-pending-model-changes --no-build --project "$PROJECT"

echo "[2/4] Verifying generated SQL and manifest.txt are in sync..."
./scripts/generate-migrations.sh >/dev/null
if ! git diff --exit-code -- "${PROJECT}/sql/" >/dev/null 2>&1; then
  echo "ERROR: ${PROJECT}/sql/ is out of sync with EF Core migrations. Run 'make migrate-script' and commit the result." >&2
  git diff --stat -- "${PROJECT}/sql/" >&2
  exit 1
fi
if [ -n "$(git ls-files --others --exclude-standard -- "${PROJECT}/sql/")" ]; then
  echo "ERROR: Untracked migration SQL files detected. Run 'make migrate-script' and commit all generated files." >&2
  git ls-files --others --exclude-standard -- "${PROJECT}/sql/" >&2
  exit 1
fi

echo "[3/4] Checking append-only migration history..."
if [ -n "$BASE_REF" ] && git show "${BASE_REF}:${VERSIONS_DIR}/manifest.txt" >/dev/null 2>&1; then
  mapfile -t BASE_MIGS < <(git show "${BASE_REF}:${VERSIONS_DIR}/manifest.txt" | sed '/^[[:space:]]*$/d')
  mapfile -t HEAD_MIGS < <(sed '/^[[:space:]]*$/d' "${VERSIONS_DIR}/manifest.txt")

  if [ "${#HEAD_MIGS[@]}" -lt "${#BASE_MIGS[@]}" ]; then
    echo "ERROR: Migrations were removed relative to ${BASE_REF}." >&2
    exit 1
  fi

  for i in "${!BASE_MIGS[@]}"; do
    base_id="${BASE_MIGS[$i]}"
    head_id="${HEAD_MIGS[$i]}"
    if [ "$base_id" != "$head_id" ]; then
      echo "ERROR: Migration order diverged at index ${i}: ${BASE_REF} has '${base_id}', PR has '${head_id}'. Migrations must be append-only." >&2
      exit 1
    fi
    if ! diff -u <(git show "${BASE_REF}:${VERSIONS_DIR}/${base_id}.sql") "${VERSIONS_DIR}/${base_id}.sql" >/dev/null; then
      echo "ERROR: Historical migration '${base_id}.sql' was modified after merging to ${BASE_REF}. Create a new forward migration instead." >&2
      exit 1
    fi
  done
  echo "  Append-only check passed (${#BASE_MIGS[@]} base migrations intact, ${#HEAD_MIGS[@]} total)."
else
  echo "  No base manifest at '${BASE_REF:-<none>}'; skipping prefix diff."
fi

echo "[4/4] Verifying sequential apply and idempotency on clean SQLite..."
python3 - "${VERSIONS_DIR}" <<'PY'
import pathlib, sqlite3, sys

vdir = pathlib.Path(sys.argv[1])
manifest = [l.strip() for l in (vdir / "manifest.txt").read_text(encoding="utf-8").splitlines() if l.strip()]
if not manifest:
    raise SystemExit("ERROR: manifest.txt is empty")

if manifest != sorted(manifest):
    raise SystemExit(f"ERROR: manifest.txt is not strictly ordered by timestamp: {manifest}")

if len(manifest) != len(set(manifest)):
    raise SystemExit("ERROR: duplicate migration IDs in manifest.txt")

conn = sqlite3.connect(":memory:")
conn.isolation_level = None
conn.execute('CREATE TABLE IF NOT EXISTS "__EFMigrationsHistory" ("MigrationId" TEXT NOT NULL PRIMARY KEY, "ProductVersion" TEXT NOT NULL)')

for run in (1, 2):
    applied = {r[0] for r in conn.execute('SELECT "MigrationId" FROM "__EFMigrationsHistory"').fetchall()}
    applied_now = 0
    for mig in manifest:
        sql_path = vdir / f"{mig}.sql"
        if not sql_path.is_file():
            raise SystemExit(f"ERROR: missing migration file {sql_path}")
        if mig in applied:
            continue
        conn.executescript(sql_path.read_text(encoding="utf-8-sig"))
        applied_now += 1
    expected = len(manifest) if run == 1 else 0
    if applied_now != expected:
        raise SystemExit(f"ERROR: run {run} applied {applied_now} migrations, expected {expected}")

print(f"  Sequential apply + idempotency passed ({len(manifest)} migrations).")
PY
