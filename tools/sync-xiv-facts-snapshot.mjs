#!/usr/bin/env node
/**
 * Synchronizes offline FFXIV game facts snapshot (config/game-facts-snapshot.json)
 * from AEAssist4.Jobs (via tools/dump-job-model.cs --all) and XIVAPI v2.
 *
 * Usage:
 *   node tools/sync-xiv-facts-snapshot.mjs [--out <path>] [--check] [--from-cache <dir>] [--verbose]
 */

import fs from "node:fs";
import path from "node:path";
import { execFileSync } from "node:child_process";

const XIVAPI_BASE = "https://v2.xivapi.com/api";
const ACTION_FIELDS =
  "Name,ClassJob.Abbreviation,ClassJobCategory.Name,ClassJobLevel,ActionProcStatus.Status,IsPvP,Cast100ms,Recast100ms,EffectRange";
const STATUS_FIELDS = "Name,ClassJobCategory.Name,MaxStacks";
const PROC_STATUS_FIELDS = "Status.Name,Status.ClassJobCategory.Name,Status.MaxStacks";

const STATUS_SCAN_MIN = 3640;
const STATUS_SCAN_MAX = 4700;
const SYNTHETIC_STATUS_THRESHOLD = 90000;
const BATCH_SIZE = 80;
const CONCURRENCY = 4;

// Combat job abbreviations used to filter job-specific 7.x statuses during range scan.
const COMBAT_JOB_TOKENS = new Set([
  "PLD", "GLA", "WAR", "MRD", "DRK", "GNB",
  "WHM", "CNJ", "SCH", "ACN", "AST", "SGE",
  "MNK", "PGL", "DRG", "LNC", "NIN", "ROG", "SAM", "RPR", "VPR",
  "BRD", "ARC", "MCH", "DNC",
  "BLM", "THM", "SMN", "RDM", "PCT", "BLU", "BST",
  "Disciples of War", "Disciples of Magic", "Disciples of War or Magic",
]);

function parseArgs(argv) {
  const opts = {
    out: "config/game-facts-snapshot.json",
    check: false,
    fromCache: null,
    verbose: false,
  };

  for (let i = 0; i < argv.length; i++) {
    const a = argv[i];
    if (a === "--out") {
      opts.out = argv[++i];
      if (!opts.out) fail("--out requires a file path.");
    } else if (a === "--check") {
      opts.check = true;
    } else if (a === "--from-cache") {
      opts.fromCache = argv[++i];
      if (!opts.fromCache) fail("--from-cache requires a directory path.");
    } else if (a === "--verbose" || a === "-v") {
      opts.verbose = true;
    } else if (a === "--help" || a === "-h") {
      console.log(
        "Usage: node tools/sync-xiv-facts-snapshot.mjs [--out <path>] [--check] [--from-cache <dir>] [--verbose]"
      );
      process.exit(0);
    } else {
      fail(`Unknown argument: ${a}`);
    }
  }

  return opts;
}

function fail(message) {
  console.error(`error: ${message}`);
  process.exit(2);
}

function stripBom(text) {
  return text.charCodeAt(0) === 0xfeff ? text.slice(1) : text;
}

function dumpAllJobModels() {
  const stdout = execFileSync(
    "dotnet",
    ["run", "tools/dump-job-model.cs", "--", "--all", "--level", "100"],
    {
      encoding: "utf8",
      maxBuffer: 64 * 1024 * 1024,
      stdio: ["ignore", "pipe", "pipe"],
    }
  );
  const cleaned = stripBom(stdout);
  const start = cleaned.search(/^\s*\[/m);
  if (start < 0) {
    throw new Error(`Failed to locate JSON array in dump-job-model.cs output:\n${cleaned.slice(0, 500)}`);
  }
  const parsed = JSON.parse(cleaned.slice(start));
  if (!Array.isArray(parsed) || parsed.length === 0) {
    throw new Error("dump-job-model.cs --all returned empty or non-array payload.");
  }
  return parsed;
}

function collectConditionRefs(cond, actionIds, statusIds) {
  if (!cond || typeof cond !== "object") return;
  const kind = cond.kind;
  const sid = Number(cond.statusId ?? 0);
  const val = Number(cond.value ?? 0);
  if (kind === "ComboAfter") {
    if (sid > 0) actionIds.add(sid);
  } else if (kind === "OwnsAnyStatus") {
    if (sid > 0) statusIds.add(sid);
    if (val > 0) statusIds.add(val);
  } else if (sid > 0) {
    statusIds.add(sid);
  }
}

function collectJobReferences(jobs) {
  const actionIds = new Set();
  const statusIds = new Set();

  const addAction = (id) => {
    const n = Number(id ?? 0);
    if (Number.isInteger(n) && n > 0) actionIds.add(n);
  };
  const addStatus = (id) => {
    const n = Number(id ?? 0);
    if (Number.isInteger(n) && n > 0) statusIds.add(n);
  };

  for (const job of jobs) {
    for (const entry of job.catalog ?? []) {
      if (entry.kind === "Item" || entry.kind === "Potion" || entry.kind === "Virtual") continue;
      addAction(entry.canonicalId);
      addAction(entry.aoeReplacementId);
    }

    for (const spec of job.actions ?? []) {
      if (spec.kind !== "Item" && spec.kind !== "Potion") {
        addAction(spec.actionId);
        addAction(spec.canonicalId);
        addAction(spec.replacementInto);
        addAction(spec.comboFromActionId);
        addAction(spec.reducedRecastActionId);
      }

      for (const cond of spec.preconditions ?? []) {
        collectConditionRefs(cond, actionIds, statusIds);
      }
      for (const app of spec.appliedStatuses ?? []) {
        addStatus(app.statusId);
        collectConditionRefs(app.condition, actionIds, statusIds);
      }
      for (const cs of spec.consumedStatuses ?? []) {
        addStatus(cs);
      }
      addStatus(spec.consumedStatusStack);
      addStatus(spec.instantCastStatus);
      addStatus(spec.freeResourceStatus);
      addStatus(spec.guaranteedCriticalDirectHitStatus);
      addStatus(spec.guaranteedCriticalHitStatus);
    }

    if (job.potion?.appliedStatuses) {
      for (const app of job.potion.appliedStatuses) {
        addStatus(app.statusId);
        collectConditionRefs(app.condition, actionIds, statusIds);
      }
    }

    for (const dm of job.damageModifiers ?? []) {
      addStatus(dm.statusId);
      collectConditionRefs(dm.condition, actionIds, statusIds);
    }
    for (const rm of job.rateModifiers ?? []) {
      collectConditionRefs(rm.condition, actionIds, statusIds);
    }
    for (const gr of job.gaugeRules ?? []) {
      collectConditionRefs(gr.condition, actionIds, statusIds);
    }
    for (const ps of job.potencyScalings ?? []) {
      addAction(ps.actionId);
      for (const tier of ps.tiers ?? []) collectConditionRefs(tier.condition, actionIds, statusIds);
    }
    for (const lps of job.linearPotencyScalings ?? []) {
      addAction(lps.actionId);
    }
    for (const hs of job.hitScalings ?? []) {
      addAction(hs.actionId);
      for (const tier of hs.tiers ?? []) collectConditionRefs(tier.condition, actionIds, statusIds);
    }
    for (const ac of job.actionConsts ?? []) {
      addAction(ac.id);
    }
    for (const sc of job.statusConsts ?? []) {
      addStatus(sc.id);
    }
  }

  return { actionIds, statusIds };
}

async function fetchJsonWithRetry(url, retries = 4) {
  let lastErr;
  for (let attempt = 0; attempt <= retries; attempt++) {
    try {
      const res = await fetch(url, {
        headers: { Accept: "application/json", "User-Agent": "AEAssist4-GameFactsSync/1.0" },
      });
      if (res.status === 429 || res.status >= 500) {
        const delayMs = 500 * Math.pow(2, attempt);
        await new Promise((r) => setTimeout(r, delayMs));
        lastErr = new Error(`HTTP ${res.status} for ${url}`);
        continue;
      }
      if (!res.ok) {
        const body = await res.text().catch(() => "");
        throw new Error(`HTTP ${res.status} for ${url}: ${body.slice(0, 200)}`);
      }
      return await res.json();
    } catch (err) {
      lastErr = err;
      if (attempt < retries) {
        await new Promise((r) => setTimeout(r, 400 * (attempt + 1)));
      }
    }
  }
  throw lastErr;
}

async function runPool(items, concurrency, fn) {
  const results = new Array(items.length);
  let nextIdx = 0;
  async function worker() {
    while (true) {
      const idx = nextIdx++;
      if (idx >= items.length) return;
      results[idx] = await fn(items[idx], idx);
    }
  }
  await Promise.all(Array.from({ length: Math.min(concurrency, items.length) }, () => worker()));
  return results;
}

function chunk(arr, size) {
  const out = [];
  for (let i = 0; i < arr.length; i += size) {
    out.push(arr.slice(i, i + size));
  }
  return out;
}

function parseActionFields(fields) {
  const procStatusNode = fields?.ActionProcStatus?.fields?.Status;
  const procStatusId = Number(procStatusNode?.value ?? procStatusNode?.row_id ?? 0) || 0;
  return {
    name: String(fields?.Name ?? ""),
    classJob: String(fields?.ClassJob?.fields?.Abbreviation ?? ""),
    classJobCategory: String(fields?.ClassJobCategory?.fields?.Name ?? ""),
    level: Number(fields?.ClassJobLevel ?? 0) || 0,
    isPvP: Boolean(fields?.IsPvP),
    procStatusId,
    castMs: (Number(fields?.Cast100ms ?? 0) || 0) * 100,
    recastMs: (Number(fields?.Recast100ms ?? 0) || 0) * 100,
    effectRange: Number(fields?.EffectRange ?? 0) || 0,
  };
}

function parseStatusFields(fields) {
  return {
    name: String(fields?.Name ?? ""),
    classJobCategory: String(fields?.ClassJobCategory?.fields?.Name ?? ""),
    maxStacks: Number(fields?.MaxStacks ?? 0) || 0,
  };
}

function tryLoadJson(filePath) {
  if (!fs.existsSync(filePath)) return null;
  return JSON.parse(stripBom(fs.readFileSync(filePath, "utf8")));
}

function loadCache(cacheDir) {
  const actionsById = new Map();
  const statusesById = new Map();
  const procStatusSheetIds = new Set();

  if (!cacheDir || !fs.existsSync(cacheDir)) {
    return { actionsById, statusesById, procStatusSheetIds, hasFullProcActions: false };
  }

  for (const fileName of ["full-xiv-actions.json", "xivapi-actions.json"]) {
    const data = tryLoadJson(path.join(cacheDir, fileName));
    if (data && typeof data === "object" && !Array.isArray(data)) {
      for (const [k, fields] of Object.entries(data)) {
        const id = Number(k);
        if (id > 0 && !actionsById.has(id)) {
          actionsById.set(id, parseActionFields(fields));
        }
      }
    }
  }

  for (const fileName of ["xivapi-statuses.json", "full-xiv-statuses.json", "xivapi-all-proc-status-details.json"]) {
    const data = tryLoadJson(path.join(cacheDir, fileName));
    if (data && typeof data === "object" && !Array.isArray(data)) {
      for (const [k, fields] of Object.entries(data)) {
        const id = Number(k);
        if (id > 0 && !statusesById.has(id)) {
          statusesById.set(id, parseStatusFields(fields));
        }
      }
    }
  }

  const procSheet = tryLoadJson(path.join(cacheDir, "xivapi-proc-statuses.json"));
  if (procSheet && typeof procSheet === "object" && !Array.isArray(procSheet)) {
    for (const entry of Object.values(procSheet)) {
      const st = entry?.Status;
      const sid = Number(st?.value ?? st?.row_id ?? 0);
      if (sid > 0) {
        procStatusSheetIds.add(sid);
        if (!statusesById.has(sid) && st?.fields) {
          statusesById.set(sid, parseStatusFields(st.fields));
        }
      }
    }
  }

  const range7x = tryLoadJson(path.join(cacheDir, "xivapi-7x-job-statuses.json"));
  if (Array.isArray(range7x)) {
    for (const item of range7x) {
      const id = Number(item?.id ?? 0);
      if (id > 0 && !statusesById.has(id)) {
        statusesById.set(id, {
          name: String(item.name ?? ""),
          classJobCategory: String(item.cat ?? ""),
          maxStacks: Number(item.maxStacks ?? 0) || 0,
        });
      }
    }
  }

  return {
    actionsById,
    statusesById,
    procStatusSheetIds,
    hasFullProcActions: false,
  };
}

async function fetchBatchWith404Split(sheet, fields, batch, onRow, state) {
  const url = `${XIVAPI_BASE}/sheet/${sheet}?rows=${batch.join(",")}&fields=${encodeURIComponent(fields)}`;
  try {
    const data = await fetchJsonWithRetry(url);
    if (data.schema && !state.xivapiSchema) state.xivapiSchema = data.schema;
    for (const row of data.rows ?? []) {
      onRow(row);
    }
  } catch (err) {
    if (!String(err?.message ?? "").includes("HTTP 404")) {
      throw err;
    }
    if (batch.length === 1) {
      console.warn(`warn: XIVAPI ${sheet}/${batch[0]} not found (404); skipping.`);
      return;
    }
    const mid = Math.floor(batch.length / 2);
    await fetchBatchWith404Split(sheet, fields, batch.slice(0, mid), onRow, state);
    await fetchBatchWith404Split(sheet, fields, batch.slice(mid), onRow, state);
  }
}

async function fetchActionRows(ids, actionsById, state) {
  const missing = [...ids].filter((id) => !actionsById.has(id)).sort((a, b) => a - b);
  if (missing.length === 0) return;

  const batches = chunk(missing, BATCH_SIZE);
  await runPool(batches, CONCURRENCY, async (batch) => {
    await fetchBatchWith404Split(
      "Action",
      ACTION_FIELDS,
      batch,
      (row) => actionsById.set(row.row_id, parseActionFields(row.fields)),
      state
    );
  });
}

async function fetchStatusRows(ids, statusesById, state) {
  const missing = [...ids].filter((id) => !statusesById.has(id)).sort((a, b) => a - b);
  if (missing.length === 0) return;

  const batches = chunk(missing, BATCH_SIZE);
  await runPool(batches, CONCURRENCY, async (batch) => {
    await fetchBatchWith404Split(
      "Status",
      STATUS_FIELDS,
      batch,
      (row) => statusesById.set(row.row_id, parseStatusFields(row.fields)),
      state
    );
  });
}

async function fetchAllActionProcStatusSheet(procStatusSheetIds, statusesById, state) {
  let after = 0;
  while (true) {
    const url = `${XIVAPI_BASE}/sheet/ActionProcStatus?limit=500&after=${after}&fields=${encodeURIComponent(PROC_STATUS_FIELDS)}`;
    const data = await fetchJsonWithRetry(url);
    if (data.schema && !state.xivapiSchema) state.xivapiSchema = data.schema;
    const rows = data.rows ?? [];
    if (rows.length === 0) break;
    for (const row of rows) {
      const st = row.fields?.Status;
      const sid = Number(st?.value ?? st?.row_id ?? 0);
      if (sid > 0) {
        procStatusSheetIds.add(sid);
        if (st?.fields) {
          statusesById.set(sid, parseStatusFields(st.fields));
        }
      }
      after = row.row_id;
    }
    if (rows.length < 500) break;
  }
}

async function fetchAllActionsWithProcStatus(allProcActionsById, state) {
  let cursor = null;
  while (true) {
    const url = cursor
      ? `${XIVAPI_BASE}/search?cursor=${encodeURIComponent(cursor)}&fields=${encodeURIComponent(ACTION_FIELDS)}`
      : `${XIVAPI_BASE}/search?sheets=Action&query=${encodeURIComponent("ActionProcStatus>0")}&limit=500&fields=${encodeURIComponent(ACTION_FIELDS)}`;
    const data = await fetchJsonWithRetry(url);
    if (data.schema && !state.xivapiSchema) state.xivapiSchema = data.schema;
    const results = data.results ?? [];
    for (const item of results) {
      if (item.row_id > 0) {
        allProcActionsById.set(item.row_id, parseActionFields(item.fields));
      }
    }
    if (!data.next || results.length === 0) break;
    cursor = data.next;
  }
}

async function scan7xStatuses(statusesById, scanned7xIds, state) {
  let after = STATUS_SCAN_MIN - 1;
  while (after < STATUS_SCAN_MAX) {
    const url = `${XIVAPI_BASE}/sheet/Status?limit=500&after=${after}&fields=${encodeURIComponent(STATUS_FIELDS)}`;
    const data = await fetchJsonWithRetry(url);
    if (data.schema && !state.xivapiSchema) state.xivapiSchema = data.schema;
    const rows = data.rows ?? [];
    if (rows.length === 0) break;
    for (const row of rows) {
      if (row.row_id > STATUS_SCAN_MAX) {
        after = STATUS_SCAN_MAX + 1;
        break;
      }
      if (row.row_id >= STATUS_SCAN_MIN) {
        scanned7xIds.add(row.row_id);
        statusesById.set(row.row_id, parseStatusFields(row.fields));
      }
      after = row.row_id;
    }
    if (rows.length < 500) break;
  }
}

function isCombatJobCategory(category) {
  if (!category || category === "All Classes") return false;
  if (COMBAT_JOB_TOKENS.has(category)) return true;
  const parts = category.split(/\s+/);
  return parts.length > 0 && parts.every((p) => COMBAT_JOB_TOKENS.has(p));
}

function normalizeProcFamilyName(name) {
  return String(name ?? "")
    .trim()
    .replace(/\s+Ready$/i, "");
}

function sortNumericKeyedObject(entries) {
  const out = {};
  const sorted = [...entries].sort((a, b) => a[0] - b[0]);
  for (const [id, value] of sorted) {
    out[String(id)] = value;
  }
  return out;
}

function sortLexKeyedObject(entries) {
  const out = {};
  const sorted = [...entries].sort((a, b) => (a[0] < b[0] ? -1 : a[0] > b[0] ? 1 : 0));
  for (const [key, value] of sorted) {
    out[key] = value;
  }
  return out;
}

function validateSnapshot(snap) {
  const errors = [];
  if (!snap || typeof snap !== "object") {
    return ["Snapshot root must be a JSON object."];
  }
  if (snap.schemaVersion !== 1) {
    errors.push(`Expected schemaVersion === 1, got ${snap.schemaVersion}`);
  }
  if (typeof snap.xivapiSchema !== "string" || snap.xivapiSchema.length === 0) {
    errors.push("xivapiSchema must be a non-empty string.");
  }
  for (const key of ["actions", "statuses", "pveProcStatusFamilies", "procStatusToActions"]) {
    if (!snap[key] || typeof snap[key] !== "object" || Array.isArray(snap[key])) {
      errors.push(`Missing or invalid object property: ${key}`);
    }
  }
  if (Object.keys(snap.actions ?? {}).length < 500) {
    errors.push(`Unexpectedly small actions table: ${Object.keys(snap.actions ?? {}).length}`);
  }
  if (Object.keys(snap.statuses ?? {}).length < 300) {
    errors.push(`Unexpectedly small statuses table: ${Object.keys(snap.statuses ?? {}).length}`);
  }
  return errors;
}

async function buildSnapshot(opts) {
  const jobs = dumpAllJobModels();
  const { actionIds: jobActionIds, statusIds: jobStatusIds } = collectJobReferences(jobs);

  const state = { xivapiSchema: "" };
  const cache = loadCache(opts.fromCache);
  const actionsById = cache.actionsById;
  const statusesById = cache.statusesById;
  const procStatusSheetIds = cache.procStatusSheetIds;
  const allProcActionsById = new Map();
  const scanned7xIds = new Set();

  if (opts.fromCache) {
    // Seed allProcActionsById from cached actions if present, and still fetch missing live.
    for (const [id, act] of actionsById.entries()) {
      if (act.procStatusId > 0) allProcActionsById.set(id, act);
    }
    for (const id of statusesById.keys()) {
      if (id >= STATUS_SCAN_MIN && id <= STATUS_SCAN_MAX) scanned7xIds.add(id);
    }
  }

  // Always fetch any missing referenced job actions.
  await fetchActionRows(jobActionIds, actionsById, state);

  // Fetch full ActionProcStatus sheet & all Actions with ActionProcStatus > 0 (unless cache already populated them).
  if (!opts.fromCache || procStatusSheetIds.size === 0) {
    await fetchAllActionProcStatusSheet(procStatusSheetIds, statusesById, state);
  }
  if (!opts.fromCache || allProcActionsById.size === 0) {
    await fetchAllActionsWithProcStatus(allProcActionsById, state);
  }
  if (!opts.fromCache || scanned7xIds.size === 0) {
    await scan7xStatuses(statusesById, scanned7xIds, state);
  }

  // Merge proc actions into actionsById? Keep actionsById focused on:
  //   1) all job-referenced actions
  //   2) all PvE actions with ActionProcStatus > 0 that belong to a combat job (so procStatusToActions always resolves)
  const snapshotActionIds = new Set(jobActionIds);
  for (const [id, act] of allProcActionsById.entries()) {
    if (!actionsById.has(id)) actionsById.set(id, act);
    if (!act.isPvP && act.name && (isCombatJobCategory(act.classJobCategory) || COMBAT_JOB_TOKENS.has(act.classJob))) {
      snapshotActionIds.add(id);
    }
  }

  // Build PvE vs PvP action maps per proc status across ALL game actions with ActionProcStatus > 0.
  const pveActionsByProcStatus = new Map();
  const pvpActionsByProcStatus = new Map();
  const pveCategoryByProcStatus = new Map();

  const isPlayerPveJobAction = (act) =>
    Boolean(act && !act.isPvP && act.name && (isCombatJobCategory(act.classJobCategory) || COMBAT_JOB_TOKENS.has(act.classJob)));

  const recordProcAction = (id, act) => {
    if (!act || act.procStatusId <= 0 || !act.name) return;
    if (act.isPvP) {
      if (!pvpActionsByProcStatus.has(act.procStatusId)) pvpActionsByProcStatus.set(act.procStatusId, new Set());
      pvpActionsByProcStatus.get(act.procStatusId).add(id);
    } else if (isPlayerPveJobAction(act)) {
      if (!pveActionsByProcStatus.has(act.procStatusId)) pveActionsByProcStatus.set(act.procStatusId, new Set());
      pveActionsByProcStatus.get(act.procStatusId).add(id);
      if (act.classJobCategory && act.classJobCategory !== "All Classes") {
        if (!pveCategoryByProcStatus.has(act.procStatusId)) {
          pveCategoryByProcStatus.set(act.procStatusId, act.classJobCategory);
        }
      } else if (act.classJob) {
        if (!pveCategoryByProcStatus.has(act.procStatusId)) {
          pveCategoryByProcStatus.set(act.procStatusId, act.classJob);
        }
      }
    }
  };

  for (const [id, act] of allProcActionsById.entries()) {
    recordProcAction(id, act);
  }
  // Also include job actions' procStatusId if not already covered.
  for (const id of jobActionIds) {
    recordProcAction(id, actionsById.get(id));
  }

  // Collect all real (non-synthetic) status IDs to fetch details for:
  //   - all jobStatusIds (< SYNTHETIC_STATUS_THRESHOLD)
  //   - all procStatusId referenced by snapshotActionIds or ActionProcStatus
  const neededStatusIds = new Set();
  for (const id of jobStatusIds) {
    if (id > 0 && id < SYNTHETIC_STATUS_THRESHOLD) neededStatusIds.add(id);
  }
  for (const id of procStatusSheetIds) neededStatusIds.add(id);
  for (const id of pveActionsByProcStatus.keys()) neededStatusIds.add(id);
  for (const id of pvpActionsByProcStatus.keys()) neededStatusIds.add(id);
  for (const id of snapshotActionIds) {
    const act = actionsById.get(id);
    if (act?.procStatusId > 0) neededStatusIds.add(act.procStatusId);
  }

  await fetchStatusRows(neededStatusIds, statusesById, state);

  // Names of all job-referenced or PvE proc statuses (to include same-name 7.x statuses).
  const interestingNames = new Set();
  for (const sid of neededStatusIds) {
    const st = statusesById.get(sid);
    if (st?.name) {
      interestingNames.add(st.name);
      interestingNames.add(normalizeProcFamilyName(st.name));
    }
  }

  // Include combat-job 7.x statuses and same-name 7.x statuses in snapshot.statuses.
  const snapshotStatusIds = new Set(neededStatusIds);
  for (const sid of scanned7xIds) {
    const st = statusesById.get(sid);
    if (!st || !st.name) continue;
    if (
      isCombatJobCategory(st.classJobCategory) ||
      interestingNames.has(st.name) ||
      interestingNames.has(normalizeProcFamilyName(st.name))
    ) {
      snapshotStatusIds.add(sid);
    }
  }

  // Classify status isPvP:
  // A status is PvP if it is referenced ONLY by PvP actions (pvpActions > 0 && pveActions == 0).
  const isStatusPvP = (sid) => {
    const hasPve = (pveActionsByProcStatus.get(sid)?.size ?? 0) > 0;
    const hasPvp = (pvpActionsByProcStatus.get(sid)?.size ?? 0) > 0;
    return hasPvp && !hasPve;
  };

  // Build pveProcStatusFamilies strictly from PvE actions (IsPvP === false) that have ActionProcStatus.Status > 0.
  // Group by (effectiveClassJobCategory, normalizeProcFamilyName(status.name)).
  const familyMap = new Map();
  for (const [sid, pveActs] of pveActionsByProcStatus.entries()) {
    if (pveActs.size === 0) continue;
    const st = statusesById.get(sid);
    if (!st || !st.name) continue;
    const category =
      st.classJobCategory && st.classJobCategory !== "All Classes"
        ? st.classJobCategory
        : pveCategoryByProcStatus.get(sid) || st.classJobCategory || "All Classes";
    const normName = normalizeProcFamilyName(st.name);
    const key = `${category}|${normName}`;
    if (!familyMap.has(key)) familyMap.set(key, new Set());
    familyMap.get(key).add(sid);
  }

  const pveProcStatusFamiliesEntries = [];
  for (const [key, idSet] of familyMap.entries()) {
    if (idSet.size >= 2) {
      pveProcStatusFamiliesEntries.push([key, [...idSet].sort((a, b) => a - b)]);
    }
  }

  // Build procStatusToActions (only PvE actions).
  const procStatusToActionsEntries = [];
  for (const [sid, actSet] of pveActionsByProcStatus.entries()) {
    if (actSet.size > 0) {
      procStatusToActionsEntries.push([sid, [...actSet].sort((a, b) => a - b)]);
    }
  }

  // Build actions & statuses output maps.
  const actionEntries = [];
  for (const id of snapshotActionIds) {
    const act = actionsById.get(id);
    if (act) actionEntries.push([id, act]);
  }

  const statusEntries = [];
  for (const id of snapshotStatusIds) {
    const st = statusesById.get(id);
    if (st) {
      statusEntries.push([
        id,
        {
          name: st.name,
          classJobCategory: st.classJobCategory,
          maxStacks: st.maxStacks,
          isPvP: isStatusPvP(id),
        },
      ]);
    }
  }

  const snapshot = {
    schemaVersion: 1,
    xivapiSchema: state.xivapiSchema || "exdschema@2:cached",
    actions: sortNumericKeyedObject(actionEntries),
    statuses: sortNumericKeyedObject(statusEntries),
    pveProcStatusFamilies: sortLexKeyedObject(pveProcStatusFamiliesEntries),
    procStatusToActions: sortNumericKeyedObject(procStatusToActionsEntries),
  };

  return { snapshot, jobCount: jobs.length, jobActionCount: jobActionIds.size, jobStatusCount: jobStatusIds.size };
}

async function main() {
  const opts = parseArgs(process.argv.slice(2));
  const { snapshot, jobCount, jobActionCount, jobStatusCount } = await buildSnapshot(opts);

  const validationErrors = validateSnapshot(snapshot);
  if (validationErrors.length > 0) {
    console.error("Snapshot validation failed:");
    for (const err of validationErrors) console.error(`  - ${err}`);
    process.exit(1);
  }

  const serialized = `${JSON.stringify(snapshot, null, 2)}\n`;
  const outPath = path.resolve(opts.out);

  if (opts.verbose) {
    console.log("pveProcStatusFamilies:");
    for (const [k, ids] of Object.entries(snapshot.pveProcStatusFamilies)) {
      console.log(`  ${k}: [${ids.join(", ")}]`);
    }
  }

  if (opts.check) {
    if (!fs.existsSync(outPath)) {
      console.error(`error: snapshot file not found: ${outPath}`);
      process.exit(1);
    }
    const existingText = stripBom(fs.readFileSync(outPath, "utf8"));
    let existingObj;
    try {
      existingObj = JSON.parse(existingText);
    } catch (err) {
      console.error(`error: invalid JSON in ${outPath}: ${err.message}`);
      process.exit(1);
    }
    const existingErrors = validateSnapshot(existingObj);
    if (existingErrors.length > 0) {
      console.error("Existing snapshot schema validation failed:");
      for (const err of existingErrors) console.error(`  - ${err}`);
      process.exit(1);
    }
    if (existingText.replace(/\r\n/g, "\n") !== serialized) {
      console.error(
        `error: ${opts.out} is out of date with live XIVAPI / AEAssist4.Jobs facts. Run: node tools/sync-xiv-facts-snapshot.mjs`
      );
      process.exit(1);
    }
    console.log(
      `[OK] ${opts.out} matches fresh facts (jobs=${jobCount}, actions=${Object.keys(snapshot.actions).length}, statuses=${Object.keys(snapshot.statuses).length}, families=${Object.keys(snapshot.pveProcStatusFamilies).length}).`
    );
    return;
  }

  fs.mkdirSync(path.dirname(outPath), { recursive: true });
  fs.writeFileSync(outPath, serialized, "utf8");
  console.log(
    `Wrote ${opts.out}: schema=${snapshot.xivapiSchema}, jobs=${jobCount}, jobActions=${jobActionCount}, jobStatuses=${jobStatusCount}, actions=${Object.keys(snapshot.actions).length}, statuses=${Object.keys(snapshot.statuses).length}, pveProcStatusFamilies=${Object.keys(snapshot.pveProcStatusFamilies).length}, procStatusToActions=${Object.keys(snapshot.procStatusToActions).length}`
  );
}

main().catch((err) => {
  console.error(err);
  process.exit(1);
});
