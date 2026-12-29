#!/usr/bin/env bash
# 再生成 acr/config/timelines 下的副本轴与职业对策轴。
# 前置：仓库根执行；config/local/fflogs.json（FFLogs OAuth）；artifacts/timeline-gen/lumina.json
#      （由 `lumina-export` 生成的国服游戏数据导出，缺失时只能保留 FFLogs 英文技能名）。
set -euo pipefail
cd "$(dirname "$0")/../../../.."

ROOT=$(pwd)
CLI=Output/Tools/Timeline.Validator/AEAssist4.Timeline.Validator.dll
TOOLS=acr/config/timelines/tools
AUTHOR=acr/config/timelines
PACK_DUTIES=data/packs/_official/duties
GEN=artifacts/timeline-gen
CAP=Output/Release/TimelineSkills/capabilities

echo "== 1/7 副本草稿（并行 3 路） =="
bash "$TOOLS/gen-encounters.sh" A m9s m10s m11s ex74 &
bash "$TOOLS/gen-encounters.sh" B m12s ex75 fru dmad &
bash "$TOOLS/gen-encounters.sh" C ucob uwu tea dsw2 top &
wait

echo "== 2/7 后处理（普攻剔除/去重/中文名/证据） =="
for f in "$GEN"/drafts/*.encounter.json; do
  slug=$(basename "$f" .encounter.json)
  python "$TOOLS/finalize.py" "$GEN/final/$slug.encounter.json" "$AUTHOR/fights.json" "$GEN/lumina.json" "$slug" "$f"
done

echo "== 3/7 应用校时点覆盖 =="
for f in "$GEN"/final/*.encounter.json; do
  python "$TOOLS/apply-sync-overrides.py" --encounter "$f"
done
echo "== 4/7 校验副本轴 L1/L2 =="
for f in "$GEN"/final/*.encounter.json; do
  dotnet "$CLI" validate --level=L2 --encounter "$f" || { echo "FAIL $f"; exit 1; }
done

echo "== 5/7 归档副本轴 =="
python "$TOOLS/stage.py"

echo "== 6/7 职业对策轴（8 职业） =="
python "$TOOLS/genjobs.py" "$GEN"/final/*.encounter.json

echo "== 7/7 攻略来源回填 + 全量复检 =="
python "$TOOLS/apply_guides.py"
for enc in "$PACK_DUTIES"/*/timeline/encounter.json; do
  slug=$(basename "$(dirname "$(dirname "$enc")")")
  for job in "$PACK_DUTIES/$slug/timeline/jobs"/*/"$slug".job.json; do
    dotnet "$CLI" validate --level=L3 --encounter "$enc" --job "$job" --capabilities "$CAP" >/dev/null || { echo "FAIL $job"; exit 1; }
  done
done
python "$TOOLS/apply-sync-overrides.py" --check
echo "ALL DONE"
