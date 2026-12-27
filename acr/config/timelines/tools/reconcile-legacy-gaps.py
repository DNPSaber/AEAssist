#!/usr/bin/env python3
"""Read-only evidence inventory for legacy encounter-trigger gaps.

This intentionally does not infer phase placement or edit encounter documents.
A legacy trigger can be branch-specific, targetability-gated, or inherited from
its parent node; aggregate cast offsets alone are insufficient to create a
fixed timeline event. The output preserves report/fight provenance for review.
"""
import hashlib
import json
from pathlib import Path

ROOT = Path(__file__).resolve().parents[4]
ANALYSIS = ROOT / "artifacts/timeline-gen/analysis"
BASE = ROOT / "data/packs/_official/timeline/encounters"
OUT = ROOT / "artifacts/strategy/legacy-gap-evidence.json"

GAPS = {
    "m9s": (1321, BASE / "savage/m9s.encounter.json", {45952}),
    "m10s": (1323, BASE / "savage/m10s.encounter.json", {46557, 46560, 46588, 46589}),
    "m11s": (1325, BASE / "savage/m11s.encounter.json", {46114, 46115, 46157, 46170}),
    # Territory 1327 corresponds to the second FFLogs segment; this inventory
    # is not merged into the full M12S phase graph without phase-boundary review.
    "m12s-p2": (1327, BASE / "savage/m12s.encounter.json", {46363, 46382, 46383, 46389, 46392}),
    "dmad": (1363, BASE / "ultimate/dmad.encounter.json", {47822, 47870, 49742, 50718}),
}


def sha256(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def main():
    entries = []
    for slug, (territory, baseline_path, action_ids) in GAPS.items():
        analysis_path = ANALYSIS / f"{slug}.analysis.json"
        analysis = json.loads(analysis_path.read_text(encoding="utf-8"))
        baseline = json.loads(baseline_path.read_text(encoding="utf-8"))
        fights = analysis.get("fights", [])
        baseline_events = [
            event
            for phase in baseline["schedule"]["phaseGraph"]["phases"]
            for event in phase.get("events", [])
        ]
        rows = []
        for action_id in sorted(action_ids):
            matching = [event for event in analysis.get("events", []) if event.get("actionId") == action_id]
            observations = []
            for event in matching:
                offsets = event.get("offsetsMs") or []
                for index, offset in enumerate(offsets):
                    if offset is None:
                        continue
                    fight = fights[index] if index < len(fights) else {}
                    observations.append({
                        "occurrence": event.get("occurrence"),
                        "offsetMs": offset,
                        "reportCode": fight.get("reportCode"),
                        "fightId": fight.get("fightId"),
                        "bucket": fight.get("bucket"),
                    })
            rows.append({
                "actionId": action_id,
                "name": next((event.get("name") for event in matching if event.get("name")), None),
                "analysisEventCount": len(matching),
                "fightsWithCast": len({(item["reportCode"], item["fightId"]) for item in observations}),
                "occurrenceCount": len(observations),
                "castMetadata": [
                    {key: event.get(key) for key in ("occurrence", "castMs", "impactOffsetMs", "kind", "damageType", "severity")}
                    for event in matching
                ],
                "observations": observations,
                "baselineMatches": [
                    {"phaseId": phase["id"], "eventId": event.get("id"), "offsetMs": event.get("offsetMs"), "actionId": event.get("actionId")}
                    for phase in baseline["schedule"]["phaseGraph"]["phases"]
                    for event in phase.get("events", [])
                    if event.get("actionId") == action_id
                ],
                "disposition": "unreviewed",
                "reviewNote": "Do not insert from this inventory alone: resolve legacy tree path/conditions and phase ownership first.",
            })
        entries.append({
            "encounter": slug,
            "territoryId": territory,
            "baselineId": baseline.get("id"),
            "analysisSource": str(analysis_path.relative_to(ROOT)).replace("\\", "/"),
            "analysisSha256": sha256(analysis_path),
            "baselineSource": str(baseline_path.relative_to(ROOT)).replace("\\", "/"),
            "baselineSha256": sha256(baseline_path),
            "fightOrder": [
                {"index": index, "reportCode": fight.get("reportCode"), "fightId": fight.get("fightId"), "bucket": fight.get("bucket")}
                for index, fight in enumerate(fights)
            ],
            "actions": rows,
        })

    OUT.parent.mkdir(parents=True, exist_ok=True)
    OUT.write_text(json.dumps({
        "schemaVersion": 1,
        "mode": "read-only-evidence-inventory",
        "limitations": [
            "No encounter file is written or modified.",
            "Aggregate analysis offsets do not identify targetability branches or inherited trigger-tree conditions.",
            "Phase ownership and whether two IDs are mutually exclusive require separate evidence review.",
        ],
        "entries": entries,
    }, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(f"wrote read-only evidence inventory: encounters={len(entries)} actions={sum(len(e['actions']) for e in entries)} output={OUT.relative_to(ROOT)}")


if __name__ == "__main__":
    main()
