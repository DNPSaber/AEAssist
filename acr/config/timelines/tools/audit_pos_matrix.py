#!/usr/bin/env python3
"""Audit 21 baseline job timelines across 4 standard 8-player comps using parse-job projections.

Usage:
  python acr/config/timelines/tools/audit_pos_matrix.py --slug m9s
  python acr/config/timelines/tools/audit_pos_matrix.py --all
"""
from __future__ import annotations

import argparse
import concurrent.futures
import json
import subprocess
import sys
import tempfile
from collections import defaultdict
from pathlib import Path
from typing import Any

REPO_ROOT = Path(__file__).resolve().parents[4]
DUTIES_DIR = REPO_ROOT / "data" / "packs" / "_official" / "duties"
METADATA_PATH = REPO_ROOT / "data" / "packs" / "_official" / "global" / "duties" / "metadata.json"
PLANS_DIR = REPO_ROOT / "acr" / "config" / "timelines" / "plans"
VALIDATOR_DLL = REPO_ROOT / "Output" / "Tools" / "Timeline.Validator" / "AEAssist4.Timeline.Validator.dll"
ACR_DIR = REPO_ROOT / "Output" / "Release" / "ACR"
CAPS_DIR = REPO_ROOT / "Output" / "Release" / "TimelineSkills" / "capabilities"

JOB_TO_ACR: dict[str, str] = {
    "WAR": "ai.war",
    "PLD": "ai.pld",
    "DRK": "ai.drk",
    "GNB": "ai.gnb",
    "WHM": "ai.whm",
    "SCH": "ai.sch",
    "AST": "ai.ast",
    "SGE": "ai.sge",
    "SAM": "ai.sam",
    "DRG": "ai.drg",
    "MNK": "ai.mnk",
    "NIN": "ai.nin",
    "VPR": "ai.vpr",
    "RPR": "ai.rpr",
    "BRD": "ai.bard",
    "MCH": "ai.mch",
    "DNC": "ai.dnc",
    "BLM": "ai.blm",
    "PCT": "ai.pct",
    "RDM": "ai.rdm",
    "SMN": "ai.smn",
}

COMPS: dict[str, dict[str, str]] = {
    "A": {"MT": "WAR", "ST": "PLD", "H1": "WHM", "H2": "SCH", "D1": "SAM", "D2": "DRG", "D3": "BRD", "D4": "BLM"},
    "B": {"MT": "PLD", "ST": "GNB", "H1": "AST", "H2": "SGE", "D1": "MNK", "D2": "NIN", "D3": "MCH", "D4": "PCT"},
    "C": {"MT": "DRK", "ST": "WAR", "H1": "WHM", "H2": "SGE", "D1": "VPR", "D2": "RPR", "D3": "DNC", "D4": "RDM"},
    "D": {"MT": "GNB", "ST": "DRK", "H1": "AST", "H2": "SCH", "D1": "DRG", "D2": "SAM", "D3": "BRD", "D4": "SMN"},
}

NON_TANK_PERSONAL_MITS = {
    "mit.self.manaward",
    "mit.self.radiant_aegis",
    "mit.self.tengentsu",
    "mit.self.shade_shift",
    "mit.self.riddle_of_earth",
    "mit.self.arcane_crest",
    "mit.self.tempera_coat",
}

TANK_INVULN_CMDS = {
    "mit.self.hallowed_ground",
    "mit.self.holmgang",
    "mit.self.superbolide",
    "mit.self.living_dead",
}

EFFECTIVE_PARTY_MITS = {
    "mit.party.reprisal",
    "mit.party.feint",
    "mit.party.addle",
    "mit.party.troubadour",
    "mit.party.tactician",
    "mit.party.shield_samba",
    "mit.party.dismantle",
    "mit.party.magick_barrier",
    "mit.party.tempera_grassa",
    "mit.party.shake_it_off",
    "mit.party.divine_veil",
    "mit.party.passage_of_arms",
    "mit.party.dark_missionary",
    "mit.party.heart_of_light",
    "mit.party.temperance",
    "mit.party.liturgy",
    "mit.party.plenary",
    "mit.party.sacred_soil",
    "mit.party.expedient",
    "mit.party.fey_illumination",
    "mit.party.seraph",
    "mit.party.seraphism",
    "mit.party.collective_unconscious",
    "mit.party.neutral_sect",
    "mit.party.macrocosmos",
    "mit.party.kerachole",
    "mit.party.holos",
    "mit.party.panhaima",
    "mit.party.philosophia",
}


def load_duty_tiers() -> dict[str, str]:
    if not METADATA_PATH.is_file():
        return {}
    data = json.loads(METADATA_PATH.read_text(encoding="utf-8"))
    tiers: dict[str, str] = {}
    for item in data.get("duties") or []:
        key = str(item.get("dutyKey") or "").strip().lower()
        if not key:
            continue
        raw = str(item.get("bmrCategory") or item.get("contentType") or "").strip().lower()
        if raw in ("ultimate", "savage", "extreme"):
            tiers[key] = raw
    return tiers


def find_encounters() -> dict[str, tuple[str, Path]]:
    tiers = load_duty_tiers()
    result: dict[str, tuple[str, Path]] = {}
    for p in sorted(DUTIES_DIR.glob("*/timeline/encounter.json")):
        slug = p.parents[1].name
        tier = tiers.get(slug.lower(), "custom")
        result[slug] = (tier, p)
    return result


def watch_commands(watch: dict[str, Any]) -> list[str]:
    cmds: list[str] = []
    direct = watch.get("directCommand")
    if direct:
        cmds.append(str(direct))
    for ec in watch.get("extractedCommands") or []:
        if isinstance(ec, dict):
            cname = ec.get("commandName") or ec.get("command")
            if cname:
                cmds.append(str(cname))
        elif isinstance(ec, str):
            cmds.append(ec)
    return cmds


def watch_applies_to_pos(watch: dict[str, Any], pos: str) -> bool:
    allowed = watch.get("allowedPositions")
    if not allowed:
        return True
    return any(str(p).upper() == pos.upper() for p in allowed)


def watch_trigger_offset_ms(watch: dict[str, Any]) -> int:
    trig = watch.get("triggerOffsetMs")
    if trig is not None:
        return int(trig)
    ev_off = watch.get("eventOffsetMs")
    lead = watch.get("leadMs") or 0
    if ev_off is not None:
        return int(ev_off) - int(lead)
    return int(watch.get("offsetMs") or 0)


def load_optional_shirk_events(slug: str) -> set[tuple[str, str]]:
    """Return {(phaseId, eventId)} where pos-plan marks shirkOptional: true."""
    plan_path = PLANS_DIR / f"{slug}.pos-plan.json"
    if not plan_path.is_file() and slug == "dsw2":
        plan_path = PLANS_DIR / "dsr.pos-plan.json"
    if not plan_path.is_file():
        return set()
    data = json.loads(plan_path.read_text(encoding="utf-8"))
    optional: set[tuple[str, str]] = set()
    for swap in data.get("tankSwaps") or []:
        if swap.get("shirkOptional"):
            optional.add((str(swap.get("phaseId") or ""), str(swap.get("eventId") or "")))
    return optional


def run_parse_job(enc_path: Path, tier: str, slug: str, job: str, tmp_dir: Path) -> tuple[str, dict[str, Any] | None, str | None]:
    acr_id = JOB_TO_ACR[job]
    job_path = DUTIES_DIR / slug / "timeline" / "jobs" / acr_id / f"{slug}.job.json"
    if not job_path.is_file():
        return job, None, f"missing job file: {job_path}"
    out_path = tmp_dir / f"{slug}.{job}.plan.json"
    cmd = [
        "dotnet",
        str(VALIDATOR_DLL),
        "parse-job",
        "--encounter",
        str(enc_path),
        "--job",
        str(job_path),
        "--acr-dir",
        str(ACR_DIR),
        "--capabilities",
        str(CAPS_DIR),
        "--out",
        str(out_path),
    ]
    proc = subprocess.run(cmd, capture_output=True, text=True, cwd=str(REPO_ROOT), check=False)
    if not out_path.is_file():
        err = (proc.stderr or proc.stdout or "").strip()[:300]
        return job, None, f"parse-job failed (rc={proc.returncode}): {err}"
    try:
        doc = json.loads(out_path.read_text(encoding="utf-8"))
    except Exception as ex:
        return job, None, f"parse-job invalid json: {ex}"
    if not doc.get("projection"):
        diags = doc.get("diagnostics") or []
        return job, None, f"parse-job empty projection: {diags[:2]}"
    return job, doc["projection"], None


def audit_slug(slug: str, tier: str, enc_path: Path) -> tuple[list[str], dict[str, Any]]:
    enc = json.loads(enc_path.read_text(encoding="utf-8"))
    phases = ((enc.get("schedule") or {}).get("phaseGraph") or {}).get("phases") or []
    shirk_optional = load_optional_shirk_events(slug)

    # Index encounter events
    event_meta: dict[tuple[str, str], dict[str, Any]] = {}
    lethal_aoe_events: list[tuple[str, str, str]] = []
    pure_tb_events: set[tuple[str, str]] = set()
    for p in phases:
        pid = str(p["id"])
        for ev in p.get("events") or []:
            eid = str(ev.get("id") or "")
            key = (pid, eid)
            event_meta[key] = ev
            kind = str(ev.get("kind") or "")
            sev = str(ev.get("severity") or "")
            if sev == "Lethal" and kind in ("Raidwide", "MultiHit"):
                lethal_aoe_events.append((pid, eid, str(ev.get("name") or "")))
            if kind == "TankBuster":
                pure_tb_events.add(key)

    projections: dict[str, dict[str, Any]] = {}
    errors: list[str] = []
    with tempfile.TemporaryDirectory(prefix=f"ae-pos-audit-{slug}-") as td:
        tmp_dir = Path(td)
        with concurrent.futures.ThreadPoolExecutor(max_workers=6) as pool:
            futs = [pool.submit(run_parse_job, enc_path, tier, slug, job, tmp_dir) for job in JOB_TO_ACR]
            for fut in concurrent.futures.as_completed(futs):
                job, proj, err = fut.result()
                if err:
                    errors.append(f"[PARSE] {slug}/{job}: {err}")
                elif proj is not None:
                    projections[job] = proj

    # Index watches per job: (phaseId, eventId) -> list[watch]
    watches_by_job_event: dict[str, dict[tuple[str, str], list[dict[str, Any]]]] = {}
    for job, proj in projections.items():
        by_ev: dict[tuple[str, str], list[dict[str, Any]]] = defaultdict(list)
        for w in proj.get("mechanicWatches") or []:
            pid = str(w.get("phaseId") or "")
            eid = str(w.get("eventId") or "")
            by_ev[(pid, eid)].append(w)
        watches_by_job_event[job] = by_ev

    violations: dict[str, list[str]] = {
        "parse": errors,
        "dup_reprisal": [],
        "dup_feint": [],
        "swap_pairing": [],
        "nontank_mit_on_tb": [],
        "uncovered_lethal": [],
        "uncond_invuln": [],
    }

    # Check 4 & Check 6 across all 21 jobs
    for job, proj in sorted(projections.items()):
        for w in (proj.get("mechanicWatches") or []) + (proj.get("reactiveWatches") or []):
            cmds = watch_commands(w)
            is_cond = bool(w.get("isConditional"))
            pid = str(w.get("phaseId") or "")
            eid = str(w.get("eventId") or "")
            # Check 6: zero unconditional tank invuln
            direct = str(w.get("directCommand") or "")
            if direct in TANK_INVULN_CMDS and not is_cond:
                violations["uncond_invuln"].append(f"{slug}/{job} {pid}/{eid}: unconditional {direct}")
            elif not is_cond:
                for c in cmds:
                    if c in TANK_INVULN_CMDS:
                        violations["uncond_invuln"].append(f"{slug}/{job} {pid}/{eid}: unconditional {c}")
            # Check 4: non-tank personal mit on pure TankBuster
            if eid and (pid, eid) in pure_tb_events:
                for c in cmds:
                    if c in NON_TANK_PERSONAL_MITS:
                        violations["nontank_mit_on_tb"].append(f"{slug}/{job} {pid}/{eid}: {c} on TankBuster")

    # Checks 1, 2, 3, 5 across the 4 standard comps
    all_event_keys = sorted(event_meta.keys())
    for comp_name, roles in COMPS.items():
        # Check 1: MT + ST simultaneous Reprisal
        mt_job, st_job = roles["MT"], roles["ST"]
        for key in all_event_keys:
            pid, eid = key
            mt_rep = any(
                watch_applies_to_pos(w, "MT") and "mit.party.reprisal" in watch_commands(w)
                for w in watches_by_job_event.get(mt_job, {}).get(key, [])
            )
            st_rep = any(
                watch_applies_to_pos(w, "ST") and "mit.party.reprisal" in watch_commands(w)
                for w in watches_by_job_event.get(st_job, {}).get(key, [])
            )
            if mt_rep and st_rep:
                violations["dup_reprisal"].append(f"{slug} comp={comp_name} {pid}/{eid}: MT({mt_job})+ST({st_job}) both reprisal")

        # Check 2: D1 + D2 simultaneous Feint
        d1_job, d2_job = roles["D1"], roles["D2"]
        for key in all_event_keys:
            pid, eid = key
            d1_feint = any(
                watch_applies_to_pos(w, "D1") and "mit.party.feint" in watch_commands(w)
                for w in watches_by_job_event.get(d1_job, {}).get(key, [])
            )
            d2_feint = any(
                watch_applies_to_pos(w, "D2") and "mit.party.feint" in watch_commands(w)
                for w in watches_by_job_event.get(d2_job, {}).get(key, [])
            )
            if d1_feint and d2_feint:
                violations["dup_feint"].append(f"{slug} comp={comp_name} {pid}/{eid}: D1({d1_job})+D2({d2_job}) both feint")

        # Check 3: Tank-swap provoke paired with opposite tank shirk (provoke offset <= shirk offset)
        for key in all_event_keys:
            pid, eid = key
            provokes: list[tuple[str, str, int]] = []
            shirks: list[tuple[str, str, int]] = []
            for pos, tjob in (("MT", mt_job), ("ST", st_job)):
                for w in watches_by_job_event.get(tjob, {}).get(key, []):
                    if not watch_applies_to_pos(w, pos):
                        continue
                    cmds = watch_commands(w)
                    off = watch_trigger_offset_ms(w)
                    if "util.provoke" in cmds:
                        provokes.append((pos, tjob, off))
                    if "ShirkOtherTank" in cmds:
                        shirks.append((pos, tjob, off))
            for p_pos, p_job, p_off in provokes:
                if key in shirk_optional:
                    continue
                opp = [s for s in shirks if s[0] != p_pos]
                if not opp:
                    violations["swap_pairing"].append(
                        f"{slug} comp={comp_name} {pid}/{eid}: {p_pos}({p_job}) util.provoke@{p_off} missing opposite ShirkOtherTank"
                    )
                elif all(p_off > s[2] for s in opp):
                    s_desc = ",".join(f"{s[0]}@{s[2]}" for s in opp)
                    violations["swap_pairing"].append(
                        f"{slug} comp={comp_name} {pid}/{eid}: {p_pos}({p_job}) provoke@{p_off} > opposite shirk({s_desc})"
                    )

        # Check 5: Every Lethal Raidwide/MultiHit has >= 1 effective party mitigation
        for pid, eid, ename in lethal_aoe_events:
            key = (pid, eid)
            covered = False
            for pos, job in roles.items():
                for w in watches_by_job_event.get(job, {}).get(key, []):
                    if not watch_applies_to_pos(w, pos):
                        continue
                    if any(c in EFFECTIVE_PARTY_MITS for c in watch_commands(w)):
                        covered = True
                        break
                if covered:
                    break
            if not covered:
                violations["uncovered_lethal"].append(f"{slug} comp={comp_name} {pid}/{eid} ({ename}): no effective party mit")

    flat: list[str] = []
    for k, items in violations.items():
        for msg in items:
            flat.append(f"[{k}] {msg}")
    summary = {k: len(v) for k, v in violations.items()}
    summary["jobsParsed"] = len(projections)
    return flat, summary


def main() -> int:
    parser = argparse.ArgumentParser(description="Audit 21 job timelines across 4 standard 8-player comps.")
    group = parser.add_mutually_exclusive_group(required=True)
    group.add_argument("--slug", help="Encounter slug (e.g., m9s)")
    group.add_argument("--all", action="store_true", help="Audit all baseline encounters")
    args = parser.parse_args()

    encounters = find_encounters()
    slugs = sorted(encounters.keys()) if args.all else [args.slug]
    total_violations = 0

    for slug in slugs:
        if slug not in encounters:
            print(f"error: unknown slug '{slug}'", file=sys.stderr)
            return 2
        tier, enc_path = encounters[slug]
        flat, summary = audit_slug(slug, tier, enc_path)
        total_violations += len(flat)
        print(f"=== {slug} ({tier}) jobs={summary['jobsParsed']}/21 summary={json.dumps(summary)} ===")
        for line in flat[:40]:
            print("  " + line)
        if len(flat) > 40:
            print(f"  ... ({len(flat) - 40} more violations omitted)")

    return 1 if total_violations > 0 else 0


if __name__ == "__main__":
    raise SystemExit(main())
