#!/usr/bin/env bash
# 批量生成 7.4+ 高难副本轴草稿；失败重试，输出到 artifacts/timeline-gen/drafts。
# 用法：gen-encounters.sh <worker-tag> <slug...>
# 每个 worker 使用独立 TSV，避免并发互相覆盖。
set -u
cd "$(dirname "$0")/../../../.." || exit 1
CLI=Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll
CACHE=artifacts/timeline-gen/cache
FIGHTS=acr/config/timelines/fights.tsv
[ -f "$FIGHTS" ] || FIGHTS=artifacts/timeline-gen/fights.tsv
LUMINA=artifacts/timeline-gen/lumina.json
DRAFTS=artifacts/timeline-gen/drafts
mkdir -p "$DRAFTS"

TAG="$1"
shift
printf '%s\n' "$@" > "artifacts/timeline-gen/selected-${TAG}.txt"
awk -F'\t' 'NR==FNR{keep[$1]=1; next} ($1 in keep)' "artifacts/timeline-gen/selected-${TAG}.txt" "$FIGHTS" > "artifacts/timeline-gen/cur-${TAG}.tsv"

while IFS=$'\t' read -r slug enc terr title zone patch cfc; do
  out="$DRAFTS/$slug.encounter.json"
  if [ -s "$out" ]; then echo "SKIP $slug (exists)"; continue; fi
  ok=0
  for attempt in 1 2 3; do
    echo "GEN $slug attempt=$attempt"
    if dotnet "$CLI" generate-encounter \
        --encounter "$enc" --realm global \
        --credentials config/local/fflogs.json \
        --cache-dir "$CACHE" \
        --id "$slug" --title "$title" --territory-id "$terr" \
        --lumina-json "$LUMINA" \
        --out "$out" 2>&1 | tail -2; then
      [ -s "$out" ] && ok=1 && break
    fi
    sleep 8
  done
  [ "$ok" = 1 ] || echo "FAIL $slug"
done < "artifacts/timeline-gen/cur-${TAG}.tsv"
echo "DONE ${TAG}"
