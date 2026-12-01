#!/usr/bin/env bash
set -euo pipefail

PROJECT="src/NickSpaghetti.Migrations"
OUT_DIR="${PROJECT}/sql"
VERSIONS_DIR="${OUT_DIR}/versions"

mkdir -p "$VERSIONS_DIR"
rm -f "${VERSIONS_DIR}"/*.sql "${VERSIONS_DIR}/manifest.txt"

# 1. Generate full combined script (used by local dev / perf / E2E fresh containers)
mise exec -- dotnet ef migrations script --project "$PROJECT" -o "${OUT_DIR}/migrations.sql"

# 2. Generate one atomic SQL file per migration + ordered manifest.txt (zero-regex prod runner)
mapfile -t MIGRATIONS < <(
  mise exec -- dotnet ef migrations list --no-build --project "$PROJECT" --prefix-output \
    | awk '/^data:[[:space:]]+/ { sub(/^data:[[:space:]]+/, ""); gsub(/[[:space:]]+\(Pending\)$/, ""); print }'
)

prev="0"
for mig in "${MIGRATIONS[@]}"; do
  [ -z "$mig" ] && continue
  echo "$mig" >> "${VERSIONS_DIR}/manifest.txt"
  mise exec -- dotnet ef migrations script "$prev" "$mig" --no-build --project "$PROJECT" -o "${VERSIONS_DIR}/${mig}.sql"
  prev="$mig"
done

echo "Generated ${#MIGRATIONS[@]} per-migration SQL files in ${VERSIONS_DIR}/"
