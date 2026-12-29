#!/usr/bin/env python3
"""Aggregate FFLogs v2-cache tank-swap and defensive timing evidence per encounter phase & event.

Usage:
  python acr/config/timelines/tools/analyze_pos_evidence.py --slug m9s
  python acr/config/timelines/tools/analyze_pos_evidence.py --all
"""
from __future__ import annotations

import argparse
import glob
import json
import os
import statistics
import sys
from collections import defaultdict
from pathlib import Path
from typing import Any

REPO_ROOT = Path(__file__).resolve().parents[4]
DUTIES_DIR = REPO_ROOT / "data" / "packs" / "_official" / "duties"
GAME_DICT_PATH = REPO_ROOT / "data" / "packs" / "_official" / "global" / "i18n" / "game-dict.json"
V2_CACHE_DIR = REPO_ROOT / "artifacts" / "timeline-gen" / "v2-cache"
UWU_CACHE_DIR = REPO_ROOT / "artifacts" / "timeline-gen" / "uwu-v2" / "cache"
OUT_DIR = REPO_ROOT / "artifacts" / "pos-evidence"

PROVOKE_ID = 7533
SHIRK_ID = 7537

DEFENSIVE_CATEGORIES: dict[str, tuple[set[int], int]] = {
    # (ability_ids, lookback_ms_before_impact)
    "Reprisal": ({7535}, 14500),
    "Feint": ({7549}, 14500),
    "Addle": ({7560}, 14500),
    "Ranged 90s": ({7405, 16889, 16012}, 14500),
    "Tank Party 90s": ({3540, 7385, 7388, 16471, 16160}, 14500),
    "Healer Party": (
        {16536, 25862, 7433, 188, 25868, 16538, 16545, 37014, 3613, 16559, 25874, 24298, 24310, 24311, 37035},
        14500,
    ),
    "Tank Personal": (
        {
            7531, 17, 36920, 3542, 25746, 22, 7382, 27,
            44, 36923, 3551, 25751, 16464, 40,
            3636, 36927, 3634, 7393, 25754,
            16140, 16148, 36935, 16161, 25758, 16151,
        },
        12000,
    ),
    "Tank Invuln": ({30, 43, 3638, 16152}, 9000),
    "Anti-KB": ({7548, 7559}, 6000),
}

ALL_DEFENSIVE_IDS: set[int] = set()
for _ids, _ in DEFENSIVE_CATEGORIES.values():
    ALL_DEFENSIVE_IDS |= _ids
TRACKED_PLAYER_CAST_IDS: set[int] = ALL_DEFENSIVE_IDS | {PROVOKE_ID, SHIRK_ID}


def ability_id_of(ev: dict[str, Any]) -> int | None:
    aid = ev.get("abilityGameID")
    if aid is not None:
        try:
            return int(aid)
        except (TypeError, ValueError):
            pass
    ab = ev.get("ability")
    if isinstance(ab, dict) and ab.get("guid") is not None:
        try:
            return int(ab["guid"])
        except (TypeError, ValueError):
            return None
    return None


def find_encounters() -> dict[str, Path]:
    result: dict[str, Path] = {}
    for p in sorted(DUTIES_DIR.glob("*/timeline/encounter.json")):
        slug = p.parents[1].name
        result[slug] = p
    return result


def cache_files_for_slug(slug: str) -> list[Path]:
    if slug == "uwu":
        return sorted(UWU_CACHE_DIR.glob("*.json"))
    if slug == "m12s":
        files = sorted((V2_CACHE_DIR / "m12s").glob("*.json"))
        p2_dir = V2_CACHE_DIR / "m12s-p2"
        if p2_dir.is_dir():
            files.extend(sorted(p2_dir.glob("*.json")))
        return files
    d = V2_CACHE_DIR / slug
    if not d.is_dir() and slug == "dsw2":
        d = V2_CACHE_DIR / "dsr"
    if not d.is_dir():
        return []
    return sorted(d.glob("*.json"))


def load_game_dict() -> dict[str, dict[str, str]]:
    if not GAME_DICT_PATH.is_file():
        return {}
    data = json.loads(GAME_DICT_PATH.read_text(encoding="utf-8"))
    return data.get("actions", {})


def median_or_none(values: list[float | int]) -> float | None:
    if not values:
        return None
    return round(float(statistics.median(values)), 1)


def dedup_and_extract(log_path: Path) -> dict[str, Any]:
    raw = json.loads(log_path.read_text(encoding="utf-8"))
    start_time = int(raw.get("startTime") or 0)
    actors = raw.get("actors") or []
    player_ids: set[int] = set()
    actor_job: dict[int, str] = {}
    for a in actors:
        if a.get("type") == "Player":
            aid = a.get("id")
            if aid is not None:
                player_ids.add(int(aid))
                actor_job[int(aid)] = str(a.get("subType") or "Unknown")

    seen: set[tuple[Any, ...]] = set()
    boss_casts: list[tuple[int, int]] = []  # (rel_ms, action_id) from begincast/cast by non-players
    boss_cast_starts: list[tuple[int, int]] = []  # (rel_ms, action_id) from begincast (fallback cast)
    boss_begincast_aids: set[int] = set()
    player_casts: list[tuple[int, int, int]] = []  # (rel_ms, source_id, action_id)
    damages_by_aid: dict[int, list[tuple[int, int]]] = defaultdict(list)  # aid -> [(rel_ms, target_id)]

    for ev in raw.get("events") or []:
        etype = ev.get("type")
        if etype not in ("cast", "begincast", "damage"):
            continue
        aid = ability_id_of(ev)
        if aid is None:
            continue
        ts = ev.get("timestamp")
        if ts is None:
            continue
        src = ev.get("sourceID")
        tgt = ev.get("targetID")
        pkt = ev.get("packetID")
        key = (etype, ts, src, tgt, aid, pkt)
        if key in seen:
            continue
        seen.add(key)

        rel_ms = int(ts) - start_time
        is_player_src = src is not None and int(src) in player_ids

        if etype == "begincast" and not is_player_src:
            boss_begincast_aids.add(aid)
            boss_cast_starts.append((rel_ms, aid))
            boss_casts.append((rel_ms, aid))
        elif etype == "cast":
            if is_player_src:
                if aid in TRACKED_PLAYER_CAST_IDS:
                    player_casts.append((rel_ms, int(src), aid))
            else:
                boss_casts.append((rel_ms, aid))
        elif etype == "damage" and not is_player_src and tgt is not None and int(tgt) in player_ids:
            damages_by_aid[aid].append((rel_ms, int(tgt)))

    # Prefer begincast timestamps when an action has begincast; otherwise fall back to cast.
    boss_start_events: list[tuple[int, int]] = list(boss_cast_starts)
    for rel_ms, aid in boss_casts:
        if aid not in boss_begincast_aids:
            boss_start_events.append((rel_ms, aid))
    boss_start_events.sort()
    player_casts.sort()
    for aid in damages_by_aid:
        damages_by_aid[aid].sort()

    return {
        "file": log_path.name,
        "report": str(raw.get("reportCode") or ""),
        "fightId": raw.get("fightId"),
        "kill": bool(raw.get("kill", False)),
        "isP2Part": "m12s-p2" in str(log_path).replace("\\", "/"),
        "durationMs": int(raw.get("endTime") or start_time) - start_time,
        "bossStarts": boss_start_events,
        "bossCasts": sorted(boss_casts),
        "playerCasts": player_casts,
        "damagesByAid": damages_by_aid,
        "actorJob": actor_job,
    }


def locate_phase_windows(phases: list[dict[str, Any]], log_data: dict[str, Any]) -> dict[str, tuple[int, int]]:
    """Estimate (phase_start_ms, phase_end_ms) in a single log for each encounter phase."""
    boss_starts: list[tuple[int, int]] = log_data["bossStarts"]
    boss_casts: list[tuple[int, int]] = log_data["bossCasts"]
    by_aid_starts: dict[int, list[int]] = defaultdict(list)
    by_aid_all: dict[int, list[int]] = defaultdict(list)
    for t, a in boss_starts:
        by_aid_starts[a].append(t)
    for t, a in boss_casts:
        by_aid_all[a].append(t)

    windows: dict[str, tuple[int, int]] = {}
    cursor = 0

    for idx, phase in enumerate(phases):
        pid = phase["id"]
        # For m12s-p2 split logs, skip phases with no transition/event hits cleanly.
        events = phase.get("events") or []
        syncs = phase.get("syncPoints") or []
        dur = int(phase.get("expectedDurationMs") or 60000)

        # Build candidate (offsetMs, actionId) anchors from phase events & syncPoints.
        anchors: list[tuple[int, int]] = []
        for ev in events:
            aid = ev.get("actionId")
            off = ev.get("offsetMs")
            if aid and off is not None:
                anchors.append((int(off), int(aid)))
        for sp in syncs:
            trig = sp.get("trigger") or {}
            aid = trig.get("actionId")
            off = sp.get("expectedOffsetMs")
            if aid and off is not None:
                anchors.append((int(off), int(aid)))

        if not anchors:
            continue

        # Vote for phase_start = obs_ts - offsetMs using earliest matching occurrences >= cursor - 5000.
        votes: list[int] = []
        search_min = max(0, cursor - 5000) if idx > 0 else 0
        # For transitions entering this phase from previous phase, check transition trigger if available.
        if idx > 0:
            prev_phase = phases[idx - 1]
            trans_candidates: list[int] = []
            for tr in prev_phase.get("transitions") or []:
                if tr.get("targetPhaseId") != pid:
                    continue
                trig = tr.get("trigger") or {}
                aid = trig.get("actionId")
                entry_off = int(tr.get("entryOffsetMs") or 0)
                if not aid:
                    continue
                for ts in by_aid_all.get(int(aid), []):
                    if ts >= search_min:
                        trans_candidates.append(ts - entry_off)
                        break
            if trans_candidates:
                votes.append(min(trans_candidates))

        anchor_votes: list[int] = []
        for off, aid in sorted(anchors)[:10]:
            obs_list = by_aid_starts.get(aid) or by_aid_all.get(aid) or []
            for ts in obs_list:
                if ts + 2000 >= search_min and ts - off >= max(-3000, cursor - 10000):
                    anchor_votes.append(ts - off)
                    break

        all_votes = sorted(anchor_votes) if anchor_votes else sorted(votes)
        if not all_votes:
            continue

        # Cluster votes within 6000ms and pick the largest cluster (tie-break earliest).
        best_cluster: list[int] = []
        for v in all_votes:
            cluster = [x for x in all_votes if abs(x - v) <= 6000]
            if len(cluster) > len(best_cluster):
                best_cluster = cluster
        if len(best_cluster) < 1:
            continue
        # If this is an m12s-p2 log and only 1 anchor hit with negative start, skip.
        est_start = int(statistics.median(best_cluster))
        if est_start < -5000:
            continue
        # Require at least 2 anchor hits for m12s-p2 logs so p1 doesn't falsely match.
        if log_data["isP2Part"] and len(best_cluster) < 2 and idx == 0:
            continue

        est_end = est_start + dur + 15000
        if idx == 0 and not log_data["isP2Part"] and abs(est_start) <= 8000:
            est_start = 0
        windows[pid] = (est_start, est_end)
        cursor = max(cursor, est_start + 5000)

    return windows


def find_event_observation(
    log_data: dict[str, Any],
    phase_start: int,
    ev: dict[str, Any],
) -> tuple[int, int] | None:
    """Return (cast_ts, impact_ts) in log relative ms, or None if not observed."""
    aid = ev.get("actionId")
    if not aid:
        return None
    aid = int(aid)
    expected_cast = phase_start + int(ev.get("offsetMs") or 0)
    impact_off = int(ev.get("impactOffsetMs") or ev.get("castMs") or 0)
    expected_impact = expected_cast + impact_off

    best_cast: int | None = None
    best_diff = 10_000  # +-10s tolerance
    for ts, a in log_data["bossStarts"]:
        if a != aid:
            continue
        diff = abs(ts - expected_cast)
        if diff < best_diff:
            best_diff = diff
            best_cast = ts

    if best_cast is not None:
        return (best_cast, best_cast + impact_off)

    # Fallback: check cast list or damage list
    for ts, a in log_data["bossCasts"]:
        if a != aid:
            continue
        diff = abs(ts - expected_impact)
        if diff < best_diff:
            best_diff = diff
            best_cast = ts - impact_off

    if best_cast is not None:
        return (best_cast, best_cast + impact_off)

    dmg_list = log_data["damagesByAid"].get(aid) or []
    for ts, _ in dmg_list:
        diff = abs(ts - expected_impact)
        if diff < best_diff:
            best_diff = diff
            return (ts - impact_off, ts)

    return None


def analyze_slug(slug: str, enc_path: Path, actions_dict: dict[str, dict[str, str]]) -> dict[str, Any]:
    enc = json.loads(enc_path.read_text(encoding="utf-8"))
    phases = ((enc.get("schedule") or {}).get("phaseGraph") or {}).get("phases") or []
    cache_files = cache_files_for_slug(slug)
    logs = [dedup_and_extract(p) for p in cache_files]

    phase_reports: list[dict[str, Any]] = []
    phase_windows_by_log = [locate_phase_windows(phases, ld) for ld in logs]

    for phase in phases:
        pid = phase["id"]
        phase_logs = [
            (ld, pw[pid]) for ld, pw in zip(logs, phase_windows_by_log) if pid in pw
        ]
        ev_reports: list[dict[str, Any]] = []

        for ev in phase.get("events") or []:
            eid = ev.get("id")
            aid = int(ev.get("actionId") or 0)
            ev_name_zh = (ev.get("nameI18n") or {}).get("zh-CN") or (actions_dict.get(str(aid)) or {}).get("zh-CN") or ev.get("name") or ""
            ev_name_en = (ev.get("nameI18n") or {}).get("en") or (actions_dict.get(str(aid)) or {}).get("en") or ""

            hit_counts: list[int] = []
            matched_logs = 0
            provoke_hits = 0
            shirk_hits = 0
            paired_hits = 0
            provoke_from_cast: list[int] = []
            provoke_from_impact: list[int] = []
            shirk_from_cast: list[int] = []
            shirk_from_impact: list[int] = []

            cat_hits: dict[str, int] = {k: 0 for k in DEFENSIVE_CATEGORIES}
            cat_leads: dict[str, list[int]] = {k: [] for k in DEFENSIVE_CATEGORIES}

            for ld, (pstart, _pend) in phase_logs:
                obs = find_event_observation(ld, pstart, ev)
                if obs is None:
                    continue
                matched_logs += 1
                cast_ts, impact_ts = obs

                # Hit count in [impact_ts - 1500, impact_ts + 2000]
                targets = {
                    tgt for ts, tgt in ld["damagesByAid"].get(aid, [])
                    if impact_ts - 1500 <= ts <= impact_ts + 2000
                }
                if targets:
                    hit_counts.append(len(targets))

                # Tank swap window [-4500ms, +8500ms] around cast_ts / impact_ts
                swap_lo = min(cast_ts, impact_ts) - 4500
                swap_hi = max(cast_ts, impact_ts) + 8500
                provs = [(ts, src) for ts, src, a in ld["playerCasts"] if a == PROVOKE_ID and swap_lo <= ts <= swap_hi]
                shirks = [(ts, src) for ts, src, a in ld["playerCasts"] if a == SHIRK_ID and swap_lo <= ts <= swap_hi]
                if provs:
                    provoke_hits += 1
                    pts = provs[0][0]
                    provoke_from_cast.append(pts - cast_ts)
                    provoke_from_impact.append(pts - impact_ts)
                if shirks:
                    shirk_hits += 1
                    sts = shirks[0][0]
                    shirk_from_cast.append(sts - cast_ts)
                    shirk_from_impact.append(sts - impact_ts)
                if provs and shirks:
                    if any(psrc != ssrc for _, psrc in provs for _, ssrc in shirks):
                        paired_hits += 1

                # Defensive usage per category (at most 1 hit per log, earliest in window closest before impact)
                for cname, (cids, lookback) in DEFENSIVE_CATEGORIES.items():
                    win_lo = min(cast_ts, impact_ts - lookback) - 500
                    win_hi = impact_ts + 1000
                    hits = [ts for ts, _, a in ld["playerCasts"] if a in cids and win_lo <= ts <= win_hi]
                    if hits:
                        cat_hits[cname] += 1
                        # Choose hit with smallest positive lead (or closest to impact)
                        pre_hits = [ts for ts in hits if ts <= impact_ts]
                        chosen = max(pre_hits) if pre_hits else hits[0]
                        cat_leads[cname].append(impact_ts - chosen)

            denom = matched_logs if matched_logs > 0 else 1
            def_summary = {
                cname: {
                    "count": cat_hits[cname],
                    "rate": round(cat_hits[cname] / denom, 3) if matched_logs else 0.0,
                    "medianLeadMs": median_or_none(cat_leads[cname]),
                }
                for cname in DEFENSIVE_CATEGORIES
            }
            ev_reports.append(
                {
                    "eventId": eid,
                    "actionId": aid,
                    "nameZh": ev_name_zh,
                    "nameEn": ev_name_en,
                    "offsetMs": ev.get("offsetMs"),
                    "castMs": ev.get("castMs"),
                    "impactOffsetMs": ev.get("impactOffsetMs"),
                    "kind": ev.get("kind"),
                    "damageType": ev.get("damageType"),
                    "severity": ev.get("severity"),
                    "tags": ev.get("tags") or [],
                    "matchedLogs": matched_logs,
                    "totalPhaseLogs": len(phase_logs),
                    "medianHitCount": median_or_none(hit_counts),
                    "tankSwap": {
                        "provokeCount": provoke_hits,
                        "provokeRate": round(provoke_hits / denom, 3) if matched_logs else 0.0,
                        "shirkCount": shirk_hits,
                        "shirkRate": round(shirk_hits / denom, 3) if matched_logs else 0.0,
                        "pairedCount": paired_hits,
                        "pairedRate": round(paired_hits / denom, 3) if matched_logs else 0.0,
                        "provokeMedianFromCastMs": median_or_none(provoke_from_cast),
                        "provokeMedianFromImpactMs": median_or_none(provoke_from_impact),
                        "shirkMedianFromCastMs": median_or_none(shirk_from_cast),
                        "shirkMedianFromImpactMs": median_or_none(shirk_from_impact),
                    },
                    "defensives": def_summary,
                }
            )

        phase_reports.append(
            {
                "phaseId": pid,
                "phaseName": phase.get("name") or pid,
                "expectedDurationMs": phase.get("expectedDurationMs"),
                "matchedPhaseLogs": len(phase_logs),
                "events": ev_reports,
            }
        )

    return {
        "slug": slug,
        "encounterTitle": enc.get("title") or slug,
        "totalLogs": len(logs),
        "logFiles": [ld["file"] for ld in logs],
        "phases": phase_reports,
    }


def render_markdown(report: dict[str, Any]) -> str:
    lines: list[str] = [
        f"# Pos Evidence: {report['slug']} ({report['encounterTitle']})",
        "",
        f"- Total v2-cache logs: `{report['totalLogs']}`",
        "",
    ]
    for phase in report["phases"]:
        lines.append(f"## Phase `{phase['phaseId']}` — {phase['phaseName']} (logs={phase['matchedPhaseLogs']})")
        lines.append("")
        lines.append(
            "| Event | Aid | Name | Off | Kind / Dmg / Sev | Hits | Swap (P/S/Pair) | P@Cast/Imp | S@Cast/Imp | Defensives (rate @ leadMs) |"
        )
        lines.append("|---|---:|---|---:|---|---:|---|---|---|---|")
        for ev in phase["events"]:
            ts = ev["tankSwap"]
            name = ev["nameZh"] or ev["nameEn"]
            kds = f"{ev['kind']}/{ev['damageType']}/{ev['severity']}"
            hits = "-" if ev["medianHitCount"] is None else f"{ev['medianHitCount']:.0f}"
            swap_s = f"{ts['provokeRate']*100:.0f}%/{ts['shirkRate']*100:.0f}%/{ts['pairedRate']*100:.0f}%"
            p_cast = "-" if ts["provokeMedianFromCastMs"] is None else ts["provokeMedianFromCastMs"]
            p_imp = "-" if ts["provokeMedianFromImpactMs"] is None else ts["provokeMedianFromImpactMs"]
            s_cast = "-" if ts["shirkMedianFromCastMs"] is None else ts["shirkMedianFromCastMs"]
            s_imp = "-" if ts["shirkMedianFromImpactMs"] is None else ts["shirkMedianFromImpactMs"]
            p_off = f"{p_cast}/{p_imp}"
            s_off = f"{s_cast}/{s_imp}"
            defs = []
            for cname, d in ev["defensives"].items():
                if d["rate"] >= 0.1:
                    lead = "-" if d["medianLeadMs"] is None else f"{d['medianLeadMs']:.0f}ms"
                    defs.append(f"{cname}:{d['rate']*100:.0f}%@{lead}")
            def_s = ", ".join(defs) if defs else "-"
            lines.append(
                f"| `{ev['eventId']}` | {ev['actionId']} | {name} | {ev['offsetMs']} | {kds} | {hits} | {swap_s} | {p_off} | {s_off} | {def_s} |"
            )
        lines.append("")
    return "\n".join(lines)


def main() -> int:
    parser = argparse.ArgumentParser(description="Analyze FFLogs v2-cache defensive & tank-swap evidence.")
    group = parser.add_mutually_exclusive_group(required=True)
    group.add_argument("--slug", help="Encounter slug (e.g., m9s, uwu)")
    group.add_argument("--all", action="store_true", help="Analyze all baseline encounters")
    args = parser.parse_args()

    encounters = find_encounters()
    actions_dict = load_game_dict()
    OUT_DIR.mkdir(parents=True, exist_ok=True)

    slugs = sorted(encounters.keys()) if args.all else [args.slug]
    for slug in slugs:
        if slug not in encounters:
            print(f"error: unknown slug '{slug}'", file=sys.stderr)
            return 2
        report = analyze_slug(slug, encounters[slug], actions_dict)
        json_path = OUT_DIR / f"{slug}.evidence.json"
        md_path = OUT_DIR / f"{slug}.evidence.md"
        json_path.write_text(json.dumps(report, ensure_ascii=False, indent=2), encoding="utf-8")
        md_path.write_text(render_markdown(report), encoding="utf-8")
        ev_total = sum(len(p["events"]) for p in report["phases"])
        print(f"OK {slug}: logs={report['totalLogs']}, phases={len(report['phases'])}, events={ev_total} -> {md_path.relative_to(REPO_ROOT)}")

    return 0


if __name__ == "__main__":
    raise SystemExit(main())
