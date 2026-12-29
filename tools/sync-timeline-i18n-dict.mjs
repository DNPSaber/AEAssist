#!/usr/bin/env node
/**
 * Synchronizes the bilingual (zh-CN + en) FFXIV game dictionary for Timeline Studio & Host UI:
 *   data/packs/_official/global/i18n/game-dict.json
 *
 * Sources:
 *   - EN: XIVAPI v2 (https://v2.xivapi.com/api) + config/game-facts-snapshot.json
 *   - zh-CN: ffxiv-datamining-cn (The Waking Sands official CN client CSVs) + pack timeline encounters + Cafemaker fallback
 *
 * Usage:
 *   node tools/sync-timeline-i18n-dict.mjs [--out <path>] [--check] [--verbose]
 */

import fs from "node:fs";
import path from "node:path";
import { createHash } from "node:crypto";

const XIVAPI_BASE = "https://v2.xivapi.com/api";
const CN_CSV_BASE = "https://raw.githubusercontent.com/thewakingsands/ffxiv-datamining-cn/master";
const CAFEMAKER_BASE = "https://cafemaker.wakingsands.com";

const BATCH_SIZE = 80;
const CONCURRENCY = 4;

const DEFAULT_OUT = "data/packs/_official/global/i18n/game-dict.json";
const PACK_INDEX_PATH = "data/packs/_official/pack.json";
const ENCOUNTERS_DIR = "data/packs/_official/duties";
const GAME_FACTS_PATH = "config/game-facts-snapshot.json";
const JOB_PROFILES_DIR = "acr/config/job-profiles";
const JOBS_SRC_DIR = "src/AEAssist4.Jobs";
const BARD_ACTIONS_PATH = "acr/src/AEAssist.ACR.BardAI/BardActions.cs";

// All 23 AEAssist4.Jobs jobs mapped to ACR ID, ClassJob RowId (JobId), and Role.
const JOB_SPECS = [
  { acrId: "ai.pld", jobId: 19, role: "Tank", fallbackEn: "Paladin", fallbackZh: "骑士" },
  { acrId: "ai.mnk", jobId: 20, role: "Melee", fallbackEn: "Monk", fallbackZh: "武僧" },
  { acrId: "ai.war", jobId: 21, role: "Tank", fallbackEn: "Warrior", fallbackZh: "战士" },
  { acrId: "ai.drg", jobId: 22, role: "Melee", fallbackEn: "Dragoon", fallbackZh: "龙骑士" },
  { acrId: "ai.bard", jobId: 23, role: "Ranged", fallbackEn: "Bard", fallbackZh: "吟游诗人" },
  { acrId: "ai.whm", jobId: 24, role: "Healer", fallbackEn: "White Mage", fallbackZh: "白魔法师" },
  { acrId: "ai.blm", jobId: 25, role: "Caster", fallbackEn: "Black Mage", fallbackZh: "黑魔法师" },
  { acrId: "ai.smn", jobId: 27, role: "Caster", fallbackEn: "Summoner", fallbackZh: "召唤师" },
  { acrId: "ai.sch", jobId: 28, role: "Healer", fallbackEn: "Scholar", fallbackZh: "学者" },
  { acrId: "ai.nin", jobId: 30, role: "Melee", fallbackEn: "Ninja", fallbackZh: "忍者" },
  { acrId: "ai.mch", jobId: 31, role: "Ranged", fallbackEn: "Machinist", fallbackZh: "机工士" },
  { acrId: "ai.drk", jobId: 32, role: "Tank", fallbackEn: "Dark Knight", fallbackZh: "暗黑骑士" },
  { acrId: "ai.ast", jobId: 33, role: "Healer", fallbackEn: "Astrologian", fallbackZh: "占星术士" },
  { acrId: "ai.sam", jobId: 34, role: "Melee", fallbackEn: "Samurai", fallbackZh: "武士" },
  { acrId: "ai.rdm", jobId: 35, role: "Caster", fallbackEn: "Red Mage", fallbackZh: "赤魔法师" },
  { acrId: "ai.blu", jobId: 36, role: "Caster", fallbackEn: "Blue Mage", fallbackZh: "青魔法师" },
  { acrId: "ai.gnb", jobId: 37, role: "Tank", fallbackEn: "Gunbreaker", fallbackZh: "绝枪战士" },
  { acrId: "ai.dnc", jobId: 38, role: "Ranged", fallbackEn: "Dancer", fallbackZh: "舞者" },
  { acrId: "ai.rpr", jobId: 39, role: "Melee", fallbackEn: "Reaper", fallbackZh: "钐镰客" },
  { acrId: "ai.sge", jobId: 40, role: "Healer", fallbackEn: "Sage", fallbackZh: "贤者" },
  { acrId: "ai.vpr", jobId: 41, role: "Melee", fallbackEn: "Viper", fallbackZh: "蝰蛇剑士" },
  { acrId: "ai.pct", jobId: 42, role: "Caster", fallbackEn: "Pictomancer", fallbackZh: "绘灵法师" },
  { acrId: "ai.bst", jobId: 43, role: "Melee", fallbackEn: "Beastmaster", fallbackZh: "驯兽师" },
];

const ROLES_DICT = {
  Tank: { "zh-CN": "防护职业", en: "Tank" },
  Healer: { "zh-CN": "治疗职业", en: "Healer" },
  Melee: { "zh-CN": "近战进攻职业", en: "Melee DPS" },
  Ranged: { "zh-CN": "远程物理进攻职业", en: "Physical Ranged DPS" },
  Caster: { "zh-CN": "远程魔法进攻职业", en: "Magical Ranged DPS" },
};

// Known encounter TerritoryType -> ContentFinderCondition overrides when omitted in encounter JSON.
const TERRITORY_TO_CONTENT_OVERRIDES = new Map([
  [777, 539], // uwu: The Weapon's Refrain (Ultimate)
]);

// Game-sheet actions whose Lumina Name is empty ("") or leaks raw Japanese ("攻撃") in EN/CN sheets.
const ACTION_NAME_OVERRIDES = new Map([
  [11148, { "zh-CN": "狂暴开始", en: "Enrage Start", force: false }], // UWU P9 enrage sequence start
  [11154, { "zh-CN": "狂暴点名", en: "Enrage Target", force: false }], // UWU P9 per-player enrage kill
  [32223, { "zh-CN": "闪光风", en: "Flash Gale", force: false }], // TOP P7 Alpha Omega Flash Gale follow-up (sibling of 32222)
  [40176, { "zh-CN": "攻击", en: "Attack", force: true }], // FRU auto-attack (SE EN/CN sheet leaks Japanese "攻撃")
  [40177, { "zh-CN": "攻击", en: "Attack", force: true }], // FRU auto-attack (SE EN/CN sheet leaks Japanese "攻撃")
  [40178, { "zh-CN": "攻击", en: "Attack", force: true }], // FRU auto-attack (SE EN/CN sheet leaks Japanese "攻撃")
]);

const CJK_RE = /[\u4e00-\u9fff]/;

function parseArgs(argv) {
  const opts = {
    out: DEFAULT_OUT,
    check: false,
    verbose: false,
  };
  for (let i = 0; i < argv.length; i++) {
    const a = argv[i];
    if (a === "--out") {
      opts.out = argv[++i];
      if (!opts.out) fail("--out requires a file path.");
    } else if (a === "--check") {
      opts.check = true;
    } else if (a === "--verbose" || a === "-v") {
      opts.verbose = true;
    } else if (a === "--help" || a === "-h") {
      console.log("Usage: node tools/sync-timeline-i18n-dict.mjs [--out <path>] [--check] [--verbose]");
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

function readJson(filePath) {
  return JSON.parse(stripBom(fs.readFileSync(filePath, "utf8")));
}

function walkFiles(dir, predicate, out = []) {
  if (!fs.existsSync(dir)) return out;
  for (const entry of fs.readdirSync(dir, { withFileTypes: true })) {
    const full = path.join(dir, entry.name);
    if (entry.isDirectory()) {
      walkFiles(full, predicate, out);
    } else if (predicate(full)) {
      out.push(full);
    }
  }
  return out;
}

function hasCjk(text) {
  return typeof text === "string" && CJK_RE.test(text);
}

function isPlaceholderName(text) {
  if (!text || typeof text !== "string") return true;
  const trimmed = text.trim();
  if (!trimmed) return true;
  return trimmed.startsWith("_rsv_") || trimmed.startsWith("unknown_");
}

function normalizeEnTitleCase(name) {
  if (!name) return "";
  const trimmed = name.trim();
  if (!trimmed) return "";
  // Capitalize leading lowercase article like "the Weapon's Refrain (Ultimate)".
  if (/^the\s+/i.test(trimmed) && trimmed[0] === "t") {
    return "T" + trimmed.slice(1);
  }
  return trimmed;
}

function titleCaseJobName(name) {
  if (!name) return "";
  return name
    .trim()
    .split(/\s+/)
    .map((w) => (w.length > 0 ? w[0].toUpperCase() + w.slice(1) : w))
    .join(" ");
}

// Parse RFC-4180 CSV line into array of fields.
function parseCsvLine(line) {
  const fields = [];
  let cur = "";
  let inQuotes = false;
  for (let i = 0; i < line.length; i++) {
    const ch = line[i];
    if (inQuotes) {
      if (ch === '"') {
        if (i + 1 < line.length && line[i + 1] === '"') {
          cur += '"';
          i++;
        } else {
          inQuotes = false;
        }
      } else {
        cur += ch;
      }
    } else {
      if (ch === '"') {
        inQuotes = true;
      } else if (ch === ",") {
        fields.push(cur);
        cur = "";
      } else {
        cur += ch;
      }
    }
  }
  fields.push(cur);
  return fields;
}

// Parse SaintCoinach/Lumina CSV export:
// Row 0: column indices (key,0,1,2,...)
// Row 1: column names (#,Name,...)
// Row 2: column types (int32,str,...)
// Row 3+: data rows
function parseSaintCoinachCsv(csvText, columnNames) {
  const lines = stripBom(csvText).split(/\r?\n/);
  if (lines.length < 4) return new Map();
  const header = parseCsvLine(lines[1]);
  const colIndices = new Map();
  for (const name of columnNames) {
    const idx = header.indexOf(name);
    if (idx >= 0) colIndices.set(name, idx);
  }

  const rows = new Map();
  for (let i = 3; i < lines.length; i++) {
    const line = lines[i];
    if (!line) continue;
    const fields = parseCsvLine(line);
    const id = Number.parseInt(fields[0], 10);
    if (!Number.isFinite(id) || id < 0) continue;
    const obj = {};
    for (const [name, idx] of colIndices) {
      obj[name] = fields[idx] ?? "";
    }
    rows.set(id, obj);
  }
  return rows;
}

async function fetchWithRetry(url, expectJson = true, retries = 4) {
  let lastErr;
  for (let attempt = 0; attempt <= retries; attempt++) {
    try {
      const res = await fetch(url, {
        headers: {
          Accept: expectJson ? "application/json" : "text/plain,*/*",
          "User-Agent": "AEAssist4-TimelineI18nSync/1.0",
        },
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
      return expectJson ? await res.json() : await res.text();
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

async function fetchXivapiBatchWith404Split(sheet, fields, batch, onRow) {
  const url = `${XIVAPI_BASE}/sheet/${sheet}?rows=${batch.join(",")}&fields=${encodeURIComponent(fields)}`;
  try {
    const data = await fetchWithRetry(url, true);
    for (const row of data.rows ?? []) {
      onRow(row);
    }
  } catch (err) {
    if (!String(err?.message ?? "").includes("HTTP 404")) {
      throw err;
    }
    if (batch.length === 1) {
      return;
    }
    const mid = Math.floor(batch.length / 2);
    await fetchXivapiBatchWith404Split(sheet, fields, batch.slice(0, mid), onRow);
    await fetchXivapiBatchWith404Split(sheet, fields, batch.slice(mid), onRow);
  }
}

async function tryFetchCafemakerActionZh(actionId) {
  try {
    const url = `${CAFEMAKER_BASE}/Action/${actionId}?columns=ID,Name`;
    const data = await fetchWithRetry(url, true, 1);
    const name = typeof data?.Name === "string" ? data.Name.trim() : "";
    return name && !isPlaceholderName(name) ? name : "";
  } catch {
    return "";
  }
}

function collectBaselineData() {
  const encounterFiles = walkFiles(ENCOUNTERS_DIR, (f) => f.replace(/\\/g, "/").endsWith("/timeline/encounter.json")).sort();
  const territoryIds = new Set();
  const contentIds = new Set();
  const territoryToContent = new Map();
  const encounterZhByTerritory = new Map();
  const encounterZhByContent = new Map();
  const bossActionIds = new Set();
  const bossActionSeedName = new Map(); // id -> name from encounter JSON
  const targetsByDataId = new Map(); // dataId -> { dataId, bnpcNameId, seedName }

  for (const file of encounterFiles) {
    const doc = readJson(file);
    const tid = Number(doc.territoryId ?? 0);
    let cid = Number(doc.contentId ?? 0);
    if (tid > 0 && cid <= 0 && TERRITORY_TO_CONTENT_OVERRIDES.has(tid)) {
      cid = TERRITORY_TO_CONTENT_OVERRIDES.get(tid);
    }
    const title = typeof doc.title === "string" ? doc.title.trim() : "";

    if (tid > 0) {
      territoryIds.add(tid);
      if (cid > 0) territoryToContent.set(tid, cid);
      if (hasCjk(title)) encounterZhByTerritory.set(tid, title);
    }
    if (cid > 0) {
      contentIds.add(cid);
      if (hasCjk(title)) encounterZhByContent.set(cid, title);
    }

    const sched = doc.schedule ?? {};
    for (const t of sched.targets ?? []) {
      const dataId = Number(t.dataId ?? 0);
      if (dataId > 0 && !targetsByDataId.has(dataId)) {
        targetsByDataId.set(dataId, {
          dataId,
          bnpcNameId: Number(t.bnpcNameId ?? 0) || null,
          seedName: typeof t.name === "string" ? t.name.trim() : "",
        });
      }
    }

    const allEvents = [];
    if (Array.isArray(sched.events)) allEvents.push(...sched.events);
    if (Array.isArray(sched.phaseGraph?.phases)) {
      for (const ph of sched.phaseGraph.phases) {
        if (Array.isArray(ph.events)) allEvents.push(...ph.events);
      }
    }

    for (const ev of allEvents) {
      const aid = Number(ev.actionId ?? 0);
      if (aid <= 0) continue;
      bossActionIds.add(aid);
      const evName = typeof ev.name === "string" ? ev.name.trim() : "";
      if (evName && (!bossActionSeedName.has(aid) || (!hasCjk(bossActionSeedName.get(aid)) && hasCjk(evName)))) {
        bossActionSeedName.set(aid, evName);
      }
    }
  }

  return {
    encounterCount: encounterFiles.length,
    territoryIds,
    contentIds,
    territoryToContent,
    encounterZhByTerritory,
    encounterZhByContent,
    bossActionIds,
    bossActionSeedName,
    targetsByDataId,
  };
}

function collectPlayerActionIds() {
  const playerActionIds = new Set();
  const snapshotEnByActionId = new Map();

  if (fs.existsSync(GAME_FACTS_PATH)) {
    const snap = readJson(GAME_FACTS_PATH);
    for (const [k, v] of Object.entries(snap.actions ?? {})) {
      const id = Number.parseInt(k, 10);
      if (id > 0) {
        playerActionIds.add(id);
        if (typeof v?.name === "string" && v.name.trim()) {
          snapshotEnByActionId.set(id, v.name.trim());
        }
      }
    }
  }

  // Also scan AEAssist4.Jobs/*Actions.cs + BardActions.cs so any CanonicalId missing from snapshot is included.
  const csFiles = walkFiles(JOBS_SRC_DIR, (f) => f.endsWith(".cs"));
  if (fs.existsSync(BARD_ACTIONS_PATH)) csFiles.push(BARD_ACTIONS_PATH);

  const consts = new Map();
  for (const f of csFiles) {
    const text = fs.readFileSync(f, "utf8");
    const cls = path.basename(f, ".cs");
    for (const m of text.matchAll(/const\s+uint\s+(\w+)\s*=\s*(\d+)/g)) {
      const val = Number.parseInt(m[2], 10);
      consts.set(`${cls}.${m[1]}`, val);
      consts.set(m[1], val);
    }
  }

  const actionFiles = csFiles.filter((f) => f.endsWith("Actions.cs"));
  for (const f of actionFiles) {
    const text = fs.readFileSync(f, "utf8");
    for (const m of text.matchAll(
      /(?:Gcd|Ogcd|Item|Potion|Virtual|ActionCatalogEntry|ActionDef|Def)\s*\([^;\r\n]*?"([a-z0-9-]+)"[^;\r\n]*?,\s*(?:ActionKind\.\w+\s*,\s*)?([A-Za-z0-9_.]+)/g
    )) {
      const token = m[2];
      let id = 0;
      if (/^\d+$/.test(token)) id = Number.parseInt(token, 10);
      else if (consts.has(token)) id = consts.get(token);
      if (id > 0) playerActionIds.add(id);
    }
  }

  return { playerActionIds, snapshotEnByActionId };
}

function sortNumericObject(map) {
  const out = {};
  for (const id of [...map.keys()].sort((a, b) => a - b)) {
    out[String(id)] = map.get(id);
  }
  return out;
}

function sortStringObject(map) {
  const out = {};
  for (const key of [...map.keys()].sort((a, b) => (a < b ? -1 : a > b ? 1 : 0))) {
    out[key] = map.get(key);
  }
  return out;
}

async function resolveTargetPair(target, cnBnpcRows, cnBnpcIdBySingular) {
  let enName = "";
  let zhName = "";
  let bnpcNameId = target.bnpcNameId;
  const seed = target.seedName;

  if (bnpcNameId && bnpcNameId > 0) {
    const cnRow = cnBnpcRows.get(bnpcNameId);
    if (cnRow?.Singular) zhName = cnRow.Singular.trim();
    const xiv = await fetchWithRetry(`${XIVAPI_BASE}/sheet/BNpcName/${bnpcNameId}?fields=Singular`, true);
    if (xiv?.fields?.Singular) enName = normalizeEnTitleCase(String(xiv.fields.Singular));
  } else if (hasCjk(seed)) {
    zhName = seed;
    const matchedId = cnBnpcIdBySingular.get(seed);
    if (matchedId) {
      bnpcNameId = matchedId;
      const xiv = await fetchWithRetry(`${XIVAPI_BASE}/sheet/BNpcName/${matchedId}?fields=Singular`, true);
      if (xiv?.fields?.Singular) enName = normalizeEnTitleCase(String(xiv.fields.Singular));
    }
  } else if (seed) {
    enName = seed;
    const searchUrl = `${XIVAPI_BASE}/search?sheets=BNpcName&query=${encodeURIComponent(`Singular="${seed}"`)}&fields=Singular`;
    let res = await fetchWithRetry(searchUrl, true);
    let results = res?.results ?? [];
    if (results.length === 0) {
      const fuzzyUrl = `${XIVAPI_BASE}/search?sheets=BNpcName&query=${encodeURIComponent(`Singular~"${seed}"`)}&fields=Singular`;
      res = await fetchWithRetry(fuzzyUrl, true);
      results = res?.results ?? [];
    }
    const exact =
      results.find((r) => String(r.fields?.Singular ?? "").toLowerCase() === seed.toLowerCase()) ?? results[0];
    if (exact?.row_id) {
      bnpcNameId = exact.row_id;
      const cnRow = cnBnpcRows.get(exact.row_id);
      if (cnRow?.Singular) zhName = cnRow.Singular.trim();
    }
  }

  return {
    bnpcNameId: bnpcNameId ?? null,
    zh: zhName || seed,
    en: enName || seed,
    hasZh: Boolean(zhName),
    hasEn: Boolean(enName),
  };
}

async function main() {
  const opts = parseArgs(process.argv.slice(2));
  const log = (...a) => {
    if (opts.verbose) console.log(...a);
  };

  console.log("Collecting IDs from pack timeline encounters, game-facts-snapshot.json, and AEAssist4.Jobs...");
  const baseline = collectBaselineData();
  const { playerActionIds, snapshotEnByActionId } = collectPlayerActionIds();
  const allActionIds = new Set([...baseline.bossActionIds, ...playerActionIds]);

  console.log(
    `Collected: encounters=${baseline.encounterCount}, territories=${baseline.territoryIds.size}, contents=${baseline.contentIds.size}, ` +
      `bossActions=${baseline.bossActionIds.size}, playerActions=${playerActionIds.size}, totalUniqueActions=${allActionIds.size}, ` +
      `targets=${baseline.targetsByDataId.size}, jobs=${JOB_SPECS.length}`
  );

  // 1. Download CN CSV sheets in parallel from thewakingsands/ffxiv-datamining-cn.
  console.log("Fetching official zh-CN CSV sheets from ffxiv-datamining-cn...");
  const [cnActionCsv, cnJobCsv, cnCfcCsv, cnTerritoryCsv, cnBnpcCsv] = await Promise.all([
    fetchWithRetry(`${CN_CSV_BASE}/Action.csv`, false),
    fetchWithRetry(`${CN_CSV_BASE}/ClassJob.csv`, false),
    fetchWithRetry(`${CN_CSV_BASE}/ContentFinderCondition.csv`, false),
    fetchWithRetry(`${CN_CSV_BASE}/TerritoryType.csv`, false),
    fetchWithRetry(`${CN_CSV_BASE}/BNpcName.csv`, false),
  ]);

  const cnActionRows = parseSaintCoinachCsv(cnActionCsv, ["Name"]);
  const cnJobRows = parseSaintCoinachCsv(cnJobCsv, ["Name", "Abbreviation"]);
  const cnCfcRows = parseSaintCoinachCsv(cnCfcCsv, ["Name", "TerritoryType"]);
  const cnTerritoryRows = parseSaintCoinachCsv(cnTerritoryCsv, ["ContentFinderCondition"]);
  const cnBnpcRows = parseSaintCoinachCsv(cnBnpcCsv, ["Singular"]);

  const cnBnpcIdBySingular = new Map();
  for (const [id, row] of cnBnpcRows) {
    const s = (row.Singular ?? "").trim();
    if (s && !cnBnpcIdBySingular.has(s)) cnBnpcIdBySingular.set(s, id);
  }

  // Link any territory -> contentId discovered from CN TerritoryType sheet.
  for (const tid of baseline.territoryIds) {
    if (!baseline.territoryToContent.has(tid)) {
      const cfcId = Number.parseInt(cnTerritoryRows.get(tid)?.ContentFinderCondition ?? "0", 10);
      if (cfcId > 0) {
        baseline.territoryToContent.set(tid, cfcId);
        baseline.contentIds.add(cfcId);
      }
    }
  }

  // 2. Fetch official EN sheets from XIVAPI v2.
  console.log("Fetching official en sheets from XIVAPI v2...");
  const xivActionEn = new Map();
  const actionBatches = chunk([...allActionIds].sort((a, b) => a - b), BATCH_SIZE);
  await runPool(actionBatches, CONCURRENCY, async (batch) => {
    await fetchXivapiBatchWith404Split("Action", "Name", batch, (row) => {
      const n = typeof row.fields?.Name === "string" ? row.fields.Name.trim() : "";
      if (n) xivActionEn.set(row.row_id, n);
    });
  });

  const xivCfcEn = new Map();
  const cfcIdsSorted = [...baseline.contentIds].sort((a, b) => a - b);
  if (cfcIdsSorted.length > 0) {
    await fetchXivapiBatchWith404Split("ContentFinderCondition", "Name", cfcIdsSorted, (row) => {
      const n = typeof row.fields?.Name === "string" ? normalizeEnTitleCase(row.fields.Name) : "";
      if (n) xivCfcEn.set(row.row_id, n);
    });
  }

  const xivTerritoryEn = new Map();
  const tidSorted = [...baseline.territoryIds].sort((a, b) => a - b);
  if (tidSorted.length > 0) {
    await fetchXivapiBatchWith404Split(
      "TerritoryType",
      "ContentFinderCondition.Name,PlaceName.Name",
      tidSorted,
      (row) => {
        const cfcNode = row.fields?.ContentFinderCondition;
        const cfcId = Number(cfcNode?.row_id ?? cfcNode?.value ?? 0);
        const cfcName = typeof cfcNode?.fields?.Name === "string" ? normalizeEnTitleCase(cfcNode.fields.Name) : "";
        const placeName = typeof row.fields?.PlaceName?.fields?.Name === "string" ? normalizeEnTitleCase(row.fields.PlaceName.fields.Name) : "";
        if (cfcId > 0 && !baseline.territoryToContent.has(row.row_id)) {
          baseline.territoryToContent.set(row.row_id, cfcId);
          baseline.contentIds.add(cfcId);
        }
        if (cfcId > 0 && cfcName && !xivCfcEn.has(cfcId)) {
          xivCfcEn.set(cfcId, cfcName);
        }
        const resolved = cfcName || placeName;
        if (resolved) xivTerritoryEn.set(row.row_id, resolved);
      }
    );
  }

  const xivJobEn = new Map();
  await fetchXivapiBatchWith404Split(
    "ClassJob",
    "Name,Abbreviation",
    JOB_SPECS.map((j) => j.jobId),
    (row) => {
      const n = typeof row.fields?.Name === "string" ? titleCaseJobName(row.fields.Name) : "";
      if (n) xivJobEn.set(row.row_id, n);
    }
  );

  // 3. Build actions map.
  const actionsMap = new Map();
  const missingActionZh = [];
  const missingActionEn = [];
  let cafemakerAttempted = false;
  let cafemakerDown = false;

  for (const id of [...allActionIds].sort((a, b) => a - b)) {
    const csvZh = (cnActionRows.get(id)?.Name ?? "").trim();
    const seed = baseline.bossActionSeedName.get(id) ?? "";
    let zh = !isPlaceholderName(csvZh) ? csvZh : hasCjk(seed) ? seed : "";
    let en = xivActionEn.get(id) ?? snapshotEnByActionId.get(id) ?? "";
    if (isPlaceholderName(en)) en = "";

    // Special case: auto-attack actions (e.g., 48039) have empty Name in Action sheet; FFLogs names them "攻击" / "Attack".
    if (!en && zh === "攻击") {
      en = "Attack";
    }
    if (!zh && en === "Attack") {
      zh = "攻击";
    }

    const actionOverride = ACTION_NAME_OVERRIDES.get(id);
    if (actionOverride) {
      if (actionOverride.force || !zh) zh = actionOverride["zh-CN"];
      if (actionOverride.force || !en) en = actionOverride.en;
    }

    if (!zh && !cafemakerDown) {
      cafemakerAttempted = true;
      const fallbackZh = await tryFetchCafemakerActionZh(id);
      if (fallbackZh) {
        zh = fallbackZh;
      } else {
        cafemakerDown = true;
        log("Cafemaker unavailable; skipping further Cafemaker retries.");
      }
    }

    if (!zh) missingActionZh.push({ id, seed, en });
    if (!en) missingActionEn.push({ id, seed, zh });

    if (zh || en) {
      const entry = {};
      if (zh) entry["zh-CN"] = zh;
      if (en) entry.en = en;
      actionsMap.set(id, entry);
    }
  }

  // 4. Build territories & contents maps.
  const territoriesMap = new Map();
  const contentsMap = new Map();

  for (const tid of tidSorted) {
    const cid = baseline.territoryToContent.get(tid) ?? 0;
    const csvZh = cid > 0 ? (cnCfcRows.get(cid)?.Name ?? "").trim() : "";
    const zh = baseline.encounterZhByTerritory.get(tid) || csvZh;
    const en = xivTerritoryEn.get(tid) || (cid > 0 ? xivCfcEn.get(cid) ?? "" : "");
    const entry = {};
    if (zh) entry["zh-CN"] = zh;
    if (en) entry.en = en;
    territoriesMap.set(tid, entry);
  }

  for (const cid of [...baseline.contentIds].sort((a, b) => a - b)) {
    const csvZh = (cnCfcRows.get(cid)?.Name ?? "").trim();
    const zh = baseline.encounterZhByContent.get(cid) || csvZh;
    const en = xivCfcEn.get(cid) ?? "";
    const entry = {};
    if (zh) entry["zh-CN"] = zh;
    if (en) entry.en = en;
    contentsMap.set(cid, entry);
  }

  // 5. Build jobs map.
  const jobsMap = new Map();
  for (const spec of JOB_SPECS) {
    const csvZh = (cnJobRows.get(spec.jobId)?.Name ?? "").trim();
    const zh = csvZh || spec.fallbackZh;
    const en = xivJobEn.get(spec.jobId) || spec.fallbackEn;
    jobsMap.set(spec.acrId, {
      jobId: spec.jobId,
      role: spec.role,
      "zh-CN": zh,
      en,
    });
  }

  // 6. Build targets map.
  console.log("Resolving 13 encounter targets via BNpcName...");
  const targetsMap = new Map();
  const targetFallbacks = [];
  const targetList = [...baseline.targetsByDataId.values()].sort((a, b) => a.dataId - b.dataId);
  for (const t of targetList) {
    const resolved = await resolveTargetPair(t, cnBnpcRows, cnBnpcIdBySingular);
    if (!resolved.hasZh || !resolved.hasEn) {
      targetFallbacks.push({ dataId: t.dataId, seed: t.seedName, resolved });
    }
    const entry = {};
    if (resolved.zh) entry["zh-CN"] = resolved.zh;
    if (resolved.en) entry.en = resolved.en;
    targetsMap.set(t.dataId, entry);
  }

  // 7. Assemble final deterministic document.
  const existingDoc = fs.existsSync(opts.out) ? readJson(opts.out) : null;
  const generatedAt = new Date().toISOString();
  const outputDoc = {
    schemaVersion: 1,
    generatedAt,
    actions: sortNumericObject(actionsMap),
    territories: sortNumericObject(territoriesMap),
    contents: sortNumericObject(contentsMap),
    jobs: sortStringObject(jobsMap),
    roles: ROLES_DICT,
    targets: sortNumericObject(targetsMap),
  };

  // Stats report
  const bossZhCount = [...baseline.bossActionIds].filter((id) => Boolean(actionsMap.get(id)?.["zh-CN"])).length;
  const bossEnCount = [...baseline.bossActionIds].filter((id) => Boolean(actionsMap.get(id)?.en)).length;
  const playerZhCount = [...playerActionIds].filter((id) => Boolean(actionsMap.get(id)?.["zh-CN"])).length;
  const playerEnCount = [...playerActionIds].filter((id) => Boolean(actionsMap.get(id)?.en)).length;
  const terrZhCount = [...territoriesMap.values()].filter((v) => Boolean(v["zh-CN"])).length;
  const terrEnCount = [...territoriesMap.values()].filter((v) => Boolean(v.en)).length;
  const contZhCount = [...contentsMap.values()].filter((v) => Boolean(v["zh-CN"])).length;
  const contEnCount = [...contentsMap.values()].filter((v) => Boolean(v.en)).length;
  const targZhCount = [...targetsMap.values()].filter((v) => hasCjk(v["zh-CN"])).length;
  const targEnCount = [...targetsMap.values()].filter((v) => Boolean(v.en) && !hasCjk(v.en)).length;

  console.log("=== Coverage Summary ===");
  console.log(`Boss actions (${baseline.bossActionIds.size}): zh-CN=${bossZhCount}, en=${bossEnCount}`);
  console.log(`Player actions (${playerActionIds.size}): zh-CN=${playerZhCount}, en=${playerEnCount}`);
  console.log(`Total actions (${actionsMap.size}/${allActionIds.size}): missingZh=${missingActionZh.length}, missingEn=${missingActionEn.length}`);
  console.log(`Territories (${territoriesMap.size}): zh-CN=${terrZhCount}, en=${terrEnCount}`);
  console.log(`Contents (${contentsMap.size}): zh-CN=${contZhCount}, en=${contEnCount}`);
  console.log(`Jobs (${jobsMap.size}): zh-CN=${jobsMap.size}, en=${jobsMap.size}`);
  console.log(`Targets (${targetsMap.size}): zh-CN(cjk)=${targZhCount}, en(non-cjk)=${targEnCount}`);

  if (missingActionZh.length > 0) {
    console.log("Missing zh-CN actions:", JSON.stringify(missingActionZh.slice(0, 30)));
  }
  if (missingActionEn.length > 0) {
    console.log("Missing en actions:", JSON.stringify(missingActionEn.slice(0, 30)));
  }
  if (targetFallbacks.length > 0) {
    console.log("Target fallbacks:", JSON.stringify(targetFallbacks));
  }
  if (cafemakerAttempted && cafemakerDown) {
    console.log("Note: Cafemaker was unreachable during fallback check.");
  }

  if (opts.check) {
    if (!existingDoc) {
      fail(`--check failed: ${opts.out} does not exist.`);
    }
    const stripTs = (d) => ({ ...d, generatedAt: "" });
    const a = JSON.stringify(stripTs(existingDoc));
    const b = JSON.stringify(stripTs(outputDoc));
    if (a !== b) {
      fail(`--check failed: ${opts.out} is out of date. Run node tools/sync-timeline-i18n-dict.mjs to update.`);
    }
    assertPackIndexTracksDictionary(opts.out);
    console.log(`OK: ${opts.out} is up to date.`);
    return;
  }

  fs.mkdirSync(path.dirname(opts.out), { recursive: true });
  const serialized = JSON.stringify(outputDoc, null, 2) + "\n";
  fs.writeFileSync(opts.out, serialized, "utf8");
  assertPackIndexTracksDictionary(opts.out);
  console.log(`Wrote ${opts.out} (${Buffer.byteLength(serialized, "utf8")} bytes).`);
}

// The official content-pack index embeds the game-dict SHA-256. After regenerating the dictionary the
// index must be regenerated too; otherwise packaging/validation would ship a stale index. Custom --out
// targets are left untouched so auxiliary dictionaries can still be generated offline.
function assertPackIndexTracksDictionary(outPath) {
  if (path.resolve(outPath) !== path.resolve(DEFAULT_OUT)) return;
  if (!fs.existsSync(PACK_INDEX_PATH)) return;
  const index = JSON.parse(fs.readFileSync(PACK_INDEX_PATH, "utf8"));
  const entry = (index.static || []).find((item) => item.role === "static" && item.variant === "timeline/game-dict");
  if (!entry || entry.root !== "bundle" || entry.path !== "global/i18n/game-dict.json") {
    fail(`Content pack index ${PACK_INDEX_PATH} has no bundle static entry 'timeline/game-dict' -> 'global/i18n/game-dict.json'. Regenerate it with DutyDataGen index --pack data/packs/_official.`);
  }
  const actual = createHash("sha256").update(fs.readFileSync(outPath)).digest("hex");
  if (String(entry.sha256) !== actual) {
    fail(`Content pack index ${PACK_INDEX_PATH} is stale for 'timeline/game-dict' (pack=${entry.sha256}, file=${actual}). Regenerate it with DutyDataGen index --pack data/packs/_official.`);
  }
}

main().catch((err) => {
  console.error(err);
  process.exit(1);
});
