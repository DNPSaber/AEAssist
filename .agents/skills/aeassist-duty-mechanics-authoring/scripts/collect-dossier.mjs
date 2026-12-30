#!/usr/bin/env node
/**
 * collect-dossier.mjs — Single-duty evidence collector for AEAssist4 normal duty mechanics authoring.
 * Zero hardcoded credentials: pass --credentials <json> or set FFLOGS_CLIENT_ID / FFLOGS_CLIENT_SECRET.
 */
import fs from 'node:fs';
import path from 'node:path';
import { spawnSync } from 'node:child_process';

const DEFAULT_OUT_DIR = 'artifacts/dossiers';
const DEFAULT_DATA_DIR = 'data/packs/_official';
const DEFAULT_LUMINA_DLL = 'artifacts/bin/DutyDataGen.Lumina/AEAssist4.DutyDataGen.Lumina.dll';
const TOKEN_URL = 'https://www.fflogs.com/oauth/token';

const AUTO_DETECT_GAME_PATHS = [
  'G:\\FF14国服\\最终幻想XIV',
  'D:\\FF14国服\\最终幻想XIV',
  'E:\\FF14国服\\最终幻想XIV',
  'F:\\FF14国服\\最终幻想XIV',
  'C:\\FF14国服\\最终幻想XIV',
  'D:\\FF14',
  'C:\\Program Files (x86)\\SquareEnix\\FINAL FANTASY XIV - A Realm Reborn',
];

// Mirrors src/AEAssist4/Modules/Mechanics/AutoHazardSensor.cs & AutoHazardSensor.Geometry.cs
const NON_HAZARD_HEADMARKERS = new Set([136, 225]);
const UNIVERSAL_CIRCLE_STACK_MARKERS = new Set([62, 93, 100, 161, 305, 316, 317, 318, 542, 543, 545, 590, 608, 659]);
const UNIVERSAL_LINE_STACK_MARKERS = new Set([525, 527, 568, 719]);
const AUTO_CAST_TYPES = new Set([2, 3, 4, 5, 7, 8, 10, 11, 12, 13, 14]);
const TOWER_TRAP_OMEN_IDS = new Set([558, 638, 639, 640]);
const TOWER_TRAP_OMEN_REGEX = /(?:trap|tower)/i;

function parseArgs(argv) {
  const opts = {
    duty: null,
    credentials: null,
    gameDir: null,
    fflogsReport: null,
    fight: null,
    combatLog: null,
    queryNames: [],
    idMin: null,
    idMax: null,
    outDir: DEFAULT_OUT_DIR,
    dataDir: DEFAULT_DATA_DIR,
    luminaDll: DEFAULT_LUMINA_DLL,
    fflogsRealm: 'cn',
    maxFights: 2,
  };
  for (let i = 2; i < argv.length; i++) {
    const a = argv[i];
    const next = () => {
      if (i + 1 >= argv.length) throw new Error(`Missing value for ${a}`);
      return argv[++i];
    };
    switch (a) {
      case '--duty': opts.duty = next(); break;
      case '--credentials': opts.credentials = next(); break;
      case '--game-dir':
      case '--game': opts.gameDir = next(); break;
      case '--fflogs-report': opts.fflogsReport = next(); break;
      case '--fight': opts.fight = Number.parseInt(next(), 10); break;
      case '--combat-log': opts.combatLog = next(); break;
      case '--query-names':
        opts.queryNames.push(...next().split(',').map(s => s.trim()).filter(Boolean));
        break;
      case '--id-min': opts.idMin = Number.parseInt(next(), 10); break;
      case '--id-max': opts.idMax = Number.parseInt(next(), 10); break;
      case '--out-dir': opts.outDir = next(); break;
      case '--data': opts.dataDir = next(); break;
      case '--lumina-dll': opts.luminaDll = next(); break;
      case '--fflogs-realm': opts.fflogsRealm = next().toLowerCase(); break;
      case '--max-fights': opts.maxFights = Math.max(1, Number.parseInt(next(), 10) || 2); break;
      case '--help':
      case '-h':
        printHelp();
        process.exit(0);
        break;
      default:
        throw new Error(`Unknown option: ${a}`);
    }
  }
  if (!opts.duty) throw new Error('Required option: --duty <dutyKey>');
  if (opts.idMin !== null && !Number.isFinite(opts.idMin)) throw new Error('Invalid --id-min');
  if (opts.idMax !== null && !Number.isFinite(opts.idMax)) throw new Error('Invalid --id-max');
  if (opts.fight !== null && !Number.isFinite(opts.fight)) throw new Error('Invalid --fight');
  return opts;
}

function printHelp() {
  console.log(`Usage: node collect-dossier.mjs --duty <dutyKey> [options]
Options:
  --credentials <path>     FFLogs v2 client credentials JSON (or set FFLOGS_CLIENT_ID/FFLOGS_CLIENT_SECRET)
  --game-dir <path>        FFXIV client directory (auto-detected if omitted)
  --fflogs-report <code>   Explicit FFLogs report code override
  --fight <id>             Explicit FFLogs fight ID (with --fflogs-report)
  --combat-log <path>      Local combat-log-v1 .jsonl file
  --query-names "n1,n2"    CN action names for Lumina reverse lookup
  --id-min <n>             Minimum ActionId for Lumina range lookup
  --id-max <n>             Maximum ActionId for Lumina range lookup
  --out-dir <dir>          Output directory (default: ${DEFAULT_OUT_DIR})
  --data <dir>             Pack data root (default: ${DEFAULT_DATA_DIR})
  --fflogs-realm <cn|global> Default: cn
  --max-fights <n>         Max FFLogs kill samples (default: 2)`);
}

function hasSqpack(dir) {
  return dir && (fs.existsSync(path.join(dir, 'sqpack')) || fs.existsSync(path.join(dir, 'game', 'sqpack')));
}

function resolveGameDir(explicit) {
  if (explicit) {
    if (!hasSqpack(explicit)) throw new Error(`sqpack not found under --game-dir: ${explicit}`);
    return explicit;
  }
  const envDir = process.env.FFXIV_GAME_DIR;
  if (envDir && hasSqpack(envDir)) return envDir;
  for (const p of AUTO_DETECT_GAME_PATHS) {
    if (hasSqpack(p)) return p;
  }
  return null;
}

function runLumina(dllPath, args) {
  const res = spawnSync('dotnet', [dllPath, ...args], {
    encoding: 'utf8',
    maxBuffer: 32 * 1024 * 1024,
  });
  if (res.status !== 0) {
    throw new Error(`DutyDataGen.Lumina (${args[0]}) exited ${res.status}: ${(res.stderr || res.stdout || '').trim().slice(0, 400)}`);
  }
  return res.stdout;
}

function normName(s) {
  return String(s || '')
    .toLowerCase()
    .replace(/[\s:'"’`\-–—:：·・()（）.,!?！？]/g, '');
}

// ---------- Step 1: Metadata & static script scan ----------
function loadDutyMetadata(dataDir, dutyKey) {
  const metaPath = path.join(dataDir, 'global', 'duties', 'metadata.json');
  const doc = JSON.parse(fs.readFileSync(metaPath, 'utf8'));
  const entry = (doc.duties || []).find(d => String(d.dutyKey).toLowerCase() === dutyKey.toLowerCase());
  if (!entry) throw new Error(`Duty '${dutyKey}' not found in ${metaPath}`);
  return entry;
}

function scanExistingScripts(dataDir, dutyKey) {
  const scriptsDir = path.join(dataDir, 'duties', dutyKey, 'scripts');
  const result = {
    scriptsDir,
    exists: fs.existsSync(scriptsDir),
    files: [],
    totalLines: 0,
    baseTemplates: [],
    componentsUsed: [],
    actionIds: [],
    iconIds: [],
    tetherIds: [],
    mapEffects: [],
    statusIds: [],
    hasUnbounded: false,
  };
  if (!result.exists) return result;

  const files = fs.readdirSync(scriptsDir).filter(f => f.endsWith('.cs')).sort();
  const baseSet = new Set();
  const compSet = new Set();
  const actSet = new Set();
  const iconSet = new Set();
  const tetherSet = new Set();
  const statusSet = new Set();
  const mapEffectList = [];
  const mapEffectSeen = new Set();

  const addNum = (set, raw) => {
    const n = raw.startsWith('0x') || raw.startsWith('0X') ? Number.parseInt(raw.slice(2), 16) : Number.parseInt(raw, 10);
    if (Number.isFinite(n) && n > 0 && n < 200000) set.add(n);
  };

  for (const f of files) {
    const full = path.join(scriptsDir, f);
    const text = fs.readFileSync(full, 'utf8');
    const lines = text.split(/\r?\n/).length;
    result.totalLines += lines;
    result.files.push({ file: f, lines });
    if (text.includes('.Unbounded(')) result.hasUnbounded = true;

    for (const m of text.matchAll(/:\s*(EncounterModule|MultiBossEncounterScript|EcsEncounterModule|IEncounterScript)\b/g)) {
      baseSet.add(m[1]);
    }
    for (const m of text.matchAll(/\bnew\s+([A-Z]\w*Component|ArenaObstacleTracker|Cleave|Knockback|ForcedMarch|Towers|Voidzone|Gaze|Chains)\s*\(/g)) {
      compSet.add(m[1]);
    }
    // Action IDs from common patterns
    for (const m of text.matchAll(/\b(?:actionId|castActionId|repeatActionId|resolveActionId|clearActionId|clearOnEventCastActionId|dropActionId)\s*:\s*(0x[0-9a-fA-F]+|\d+)u?\b/g)) {
      addNum(actSet, m[1]);
    }
    for (const m of text.matchAll(/\bb\.(?:Action|SimpleAoe|CombatHint)\s*\([^;\n]*?\b(0x[0-9a-fA-F]+|\d+)u\b/g)) {
      addNum(actSet, m[1]);
    }
    for (const m of text.matchAll(/\bnew\s+(?:SimpleAoeComponent|CleaveComponent|Cleave|SpreadFromCastComponent|StackWithCastComponent|LineOfSightAoeComponent|KnockbackComponent|Knockback|TowerComponent|Towers)\s*\(\s*this\s*,\s*(0x[0-9a-fA-F]+|\d+)u?\b/g)) {
      addNum(actSet, m[1]);
    }
    // LineStackComponent(this, iconId, resolveActionId, ...)
    for (const m of text.matchAll(/\bnew\s+LineStackComponent\s*\(\s*this\s*,\s*(0x[0-9a-fA-F]+|\d+)u?\s*,\s*(0x[0-9a-fA-F]+|\d+)u?\b/g)) {
      addNum(iconSet, m[1]);
      addNum(actSet, m[2]);
    }
    for (const m of text.matchAll(/\bnew\s+(?:SpreadFromIconComponent|StackWithIconComponent|StackTogetherComponent|BaitAwayComponent|SharedTankbusterComponent)\s*\(\s*this\s*,\s*(0x[0-9a-fA-F]+|\d+)u?\b/g)) {
      addNum(iconSet, m[1]);
    }
    for (const m of text.matchAll(/\b(?:iconId|headmarkerId|suppressHeadmarkerId)\s*:\s*(0x[0-9a-fA-F]+|\d+)u?\b/g)) {
      addNum(iconSet, m[1]);
    }
    for (const m of text.matchAll(/\bb\.Icon\s*\(\s*(0x[0-9a-fA-F]+|\d+)u?\b/g)) {
      addNum(iconSet, m[1]);
    }
    for (const m of text.matchAll(/\bRegisterOwnedActionId\s*\(\s*(0x[0-9a-fA-F]+|\d+)u?\s*\)/g)) {
      addNum(actSet, m[1]);
    }
    for (const m of text.matchAll(/\bRegisterOwnedHeadmarkerId\s*\(\s*(0x[0-9a-fA-F]+|\d+)u?\s*\)/g)) {
      addNum(iconSet, m[1]);
    }
    for (const m of text.matchAll(/\bRegisterOwnedTetherId\s*\(\s*(0x[0-9a-fA-F]+|\d+)u?\s*\)/g)) {
      addNum(tetherSet, m[1]);
    }
    for (const m of text.matchAll(/\b(?:tetherId|tetherID)\s*:\s*(0x[0-9a-fA-F]+|\d+)u?\b/g)) {
      addNum(tetherSet, m[1]);
    }
    for (const m of text.matchAll(/\b(?:statusId|statusID)\s*:\s*(0x[0-9a-fA-F]+|\d+)u?\b/g)) {
      addNum(statusSet, m[1]);
    }
    for (const m of text.matchAll(/\bb\.(?:Status|StayMoveStatus)\s*\(\s*(0x[0-9a-fA-F]+|\d+)u?\b/g)) {
      addNum(statusSet, m[1]);
    }
    for (const m of text.matchAll(/\bb\.MapEffect\s*\(\s*(0x[0-9a-fA-F]+|\d+)u?\s*,\s*(0x[0-9a-fA-F]+|\d+)u?\b/g)) {
      const idx = m[1].startsWith('0x') || m[1].startsWith('0X') ? Number.parseInt(m[1].slice(2), 16) : Number.parseInt(m[1], 10);
      const st = m[2].startsWith('0x') || m[2].startsWith('0X') ? Number.parseInt(m[2].slice(2), 16) : Number.parseInt(m[2], 10);
      const key = `${idx}:0x${st.toString(16).toUpperCase()}`;
      if (!mapEffectSeen.has(key)) {
        mapEffectSeen.add(key);
        mapEffectList.push({ index: idx, stateHex: `0x${st.toString(16).toUpperCase()}`, file: f });
      }
    }
    // Enum AID/IconID/TetherID/SID numeric assignments (common in BMR/hand-authored files)
    let currentEnum = null;
    for (const line of text.split(/\r?\n/)) {
      const em = line.match(/\benum\s+(AID|IconID|TetherID|SID)\b/);
      if (em) { currentEnum = em[1]; continue; }
      if (currentEnum && line.includes('}')) { currentEnum = null; continue; }
      if (currentEnum) {
        const vm = line.match(/=\s*(0x[0-9a-fA-F]+|\d+)u?\s*[,\/]/);
        if (vm) {
          if (currentEnum === 'AID') addNum(actSet, vm[1]);
          else if (currentEnum === 'IconID') addNum(iconSet, vm[1]);
          else if (currentEnum === 'TetherID') addNum(tetherSet, vm[1]);
          else if (currentEnum === 'SID') addNum(statusSet, vm[1]);
        }
      }
    }
  }

  result.baseTemplates = [...baseSet].sort();
  result.componentsUsed = [...compSet].sort();
  result.actionIds = [...actSet].sort((a, b) => a - b);
  result.iconIds = [...iconSet].sort((a, b) => a - b);
  result.tetherIds = [...tetherSet].sort((a, b) => a - b);
  result.statusIds = [...statusSet].sort((a, b) => a - b);
  result.mapEffects = mapEffectList;
  return result;
}

// ---------- Step 3a: FFLogs v2 API ----------
function loadFflogsCredentials(credPath) {
  let id = process.env.FFLOGS_CLIENT_ID || '';
  let secret = process.env.FFLOGS_CLIENT_SECRET || '';
  if (credPath) {
    const raw = JSON.parse(fs.readFileSync(credPath, 'utf8'));
    id = raw.clientId || raw.ClientId || id;
    secret = raw.clientSecret || raw.ClientSecret || secret;
  }
  if (!id || !secret) return null;
  return { id, secret };
}

async function getFflogsToken(creds) {
  const basic = Buffer.from(`${creds.id}:${creds.secret}`).toString('base64');
  const res = await fetch(TOKEN_URL, {
    method: 'POST',
    headers: {
      Authorization: `Basic ${basic}`,
      'Content-Type': 'application/x-www-form-urlencoded',
    },
    body: 'grant_type=client_credentials',
  });
  if (!res.ok) throw new Error(`FFLogs OAuth failed: HTTP ${res.status}`);
  const json = await res.json();
  if (!json.access_token) throw new Error('FFLogs OAuth returned no access_token');
  return json.access_token;
}

async function fflogsGql(apiUrl, token, query, variables = {}) {
  const res = await fetch(apiUrl, {
    method: 'POST',
    headers: {
      Authorization: `Bearer ${token}`,
      'Content-Type': 'application/json',
    },
    body: JSON.stringify({ query, variables }),
  });
  if (!res.ok) throw new Error(`FFLogs GraphQL HTTP ${res.status}`);
  const json = await res.json();
  if (json.errors?.length) {
    throw new Error(`FFLogs GraphQL error: ${json.errors.map(e => e.message).join('; ')}`);
  }
  return json.data;
}

function findMatchingFflogsEncounter(expansions, meta) {
  const isNormalRaid = meta.contentType === 'Raid' && meta.partySize === 8 && !meta.isHighEnd;
  const isDungeon = meta.contentType === 'Dungeon' && meta.partySize === 4 && !meta.isHighEnd;
  if (!isNormalRaid && !isDungeon) {
    return { status: 'NOT_INDEXED_BY_FFLOGS', reason: `ContentType=${meta.contentType}, PartySize=${meta.partySize}, IsHighEnd=${meta.isHighEnd} has no dedicated normal ranked zone in FFLogs.` };
  }

  const candidateNames = [
    meta.name,
    meta.localizedNames?.en,
    meta.localizedNames?.zh,
  ].filter(Boolean).map(normName);

  // Also extract boss/short name from Raid names (e.g., "AAC Light-heavyweight M1" -> match zone + tier index)
  let best = null;
  for (const exp of expansions || []) {
    for (const z of exp.zones || []) {
      const zName = String(z.name || '');
      const diffs = z.difficulties || [];
      if (isDungeon) {
        if (!/Dungeons \(Endgame\)/i.test(zName)) continue;
        const diff10 = diffs.find(d => d.id === 10);
        if (!diff10) continue;
        for (const enc of z.encounters || []) {
          if (candidateNames.includes(normName(enc.name))) {
            best = { exp: exp.name, zoneId: z.id, zoneName: zName, encounterId: enc.id, encounterName: enc.name, difficulty: 10 };
            break;
          }
        }
      } else if (isNormalRaid) {
        if (/Ultimate|Alliance|Chaotic|Delubrum|Forked|Deep|Trial|Dungeon/i.test(zName)) continue;
        if (/Savage/i.test(zName)) continue;
        const diff100 = diffs.find(d => d.id === 100);
        if (!diff100) continue;
        const isStoryZone = /\(Story\)/i.test(zName);
        const encs = z.encounters || [];
        // Try exact encounter name match first
        for (const enc of encs) {
          if (candidateNames.includes(normName(enc.name))) {
            best = { exp: exp.name, zoneId: z.id, zoneName: zName, encounterId: enc.id, encounterName: enc.name, difficulty: 100 };
            break;
          }
        }
        // Try tier+index match for M1..M12, P1..P12, E1..E12, O1..O12, A1..A12
        if (!best && encs.length > 0) {
          const dkMatch = String(meta.dutyKey).match(/^([a-z])0?(\d+)n?/i);
          const nameIdxMatch = String(meta.name || '').match(/\b([MPREAO])(\d+)\b/i);
          const tierMatch = (meta.name || '').toLowerCase();
          const zNorm = normName(zName.replace(/\(Story\)/i, ''));
          const tierNameMatches =
            (tierMatch.includes('light-heavyweight') && zNorm.includes('lightheavyweight')) ||
            (tierMatch.includes('cruiserweight') && zNorm.includes('cruiserweight')) ||
            (tierMatch.includes('heavyweight') && !tierMatch.includes('light') && zNorm === 'aacheavyweight') ||
            (tierMatch.includes('asphodelos') && zNorm.includes('asphodelos')) ||
            (tierMatch.includes('abyssos') && zNorm.includes('abyssos')) ||
            (tierMatch.includes('anabaseios') && zNorm.includes('anabaseios')) ||
            (tierMatch.includes("eden's gate") && zNorm.includes('edensgate')) ||
            (tierMatch.includes("eden's verse") && zNorm.includes('edensverse')) ||
            (tierMatch.includes("eden's promise") && zNorm.includes('edenspromise')) ||
            (tierMatch.includes('deltascape') && zNorm.includes('deltascape') && isStoryZone) ||
            (tierMatch.includes('sigmascape') && zNorm.includes('sigmascape') && isStoryZone) ||
            (tierMatch.includes('alphascape') && zNorm.includes('alphascape') && isStoryZone) ||
            (tierMatch.includes('gordias') && zNorm.includes('gordias') && isStoryZone) ||
            (tierMatch.includes('midas') && zNorm.includes('midas') && isStoryZone) ||
            (tierMatch.includes('creator') && zNorm.includes('creator') && isStoryZone);
          if (tierNameMatches) {
            const num = nameIdxMatch ? Number.parseInt(nameIdxMatch[2], 10) : (dkMatch ? Number.parseInt(dkMatch[2], 10) : 0);
            const floorIdx = num > 0 ? ((num - 1) % 4) : -1;
            if (floorIdx >= 0 && floorIdx < encs.length) {
              const enc = encs[floorIdx];
              best = { exp: exp.name, zoneId: z.id, zoneName: zName, encounterId: enc.id, encounterName: enc.name, difficulty: 100 };
            }
          }
        }
      }
      if (best) break;
    }
    if (best) break;
  }

  if (!best) {
    return { status: 'NOT_INDEXED_BY_FFLOGS', reason: `No matching FFLogs Zone/Encounter found for '${meta.name}' (${meta.dutyKey}). Likely a leveling dungeon or unindexed encounter.` };
  }
  return { status: 'INDEXED', match: best };
}

async function fetchFflogsFightData(apiUrl, token, reportCode, fightId, expectedEnc, expectedDiff) {
  const metaQ = `query($code: String!) {
    reportData {
      report(code: $code) {
        title
        fights(translate: false) { id encounterID difficulty name kill startTime endTime }
        masterData(translate: false) {
          actors { id gameID name type subType }
          abilities { gameID name type }
        }
      }
    }
  }`;
  const mData = await fflogsGql(apiUrl, token, metaQ, { code: reportCode });
  const rep = mData?.reportData?.report;
  if (!rep) throw new Error(`FFLogs report '${reportCode}' not found or private.`);

  const fights = rep.fights || [];
  let fight = null;
  if (fightId !== null) {
    fight = fights.find(f => f.id === fightId);
  } else {
    fight = fights.find(f =>
      f.encounterID === expectedEnc &&
      (expectedDiff === null || f.difficulty === expectedDiff) &&
      f.kill === true &&
      (f.endTime - f.startTime) >= 45000
    );
  }
  if (!fight) throw new Error(`No matching fight found in report '${reportCode}'.`);

  const allActors = rep.masterData?.actors || [];
  const actorById = new Map(allActors.map(a => [a.id, a]));
  const npcActors = allActors.filter(a => a.type === 'NPC' && a.gameID > 0 && a.id > 0);
  const npcIds = new Set(npcActors.map(a => a.id));

  // Paginated fetch for enemy casts/begincasts + statuses + headmarkers + tethers + targetability
  const evQ = `query($code: String!, $fightID: Int!, $s: Float!, $e: Float!, $expr: String!) {
    reportData {
      report(code: $code) {
        events(fightIDs: [$fightID], startTime: $s, endTime: $e, limit: 5000, includeResources: true, useAbilityIDs: false, filterExpression: $expr) {
          data
          nextPageTimestamp
        }
      }
    }
  }`;

  const fetchFiltered = async (expr, maxPages = 6) => {
    const out = [];
    let cursor = fight.startTime;
    let pages = 0;
    while (cursor < fight.endTime && pages < maxPages) {
      const res = await fflogsGql(apiUrl, token, evQ, {
        code: reportCode,
        fightID: fight.id,
        s: cursor,
        e: fight.endTime,
        expr,
      });
      const evBlock = res?.reportData?.report?.events;
      const arr = evBlock?.data || [];
      out.push(...arr);
      const next = evBlock?.nextPageTimestamp;
      if (next == null || next <= cursor || arr.length === 0) break;
      cursor = next;
      pages++;
    }
    return out;
  };

  const [npcCastEvents, statusEvents, markerEvents, tetherEvents, targetEvents] = await Promise.all([
    fetchFiltered("source.type = 'NPC' and (type = 'begincast' or type = 'cast')", 6),
    fetchFiltered("source.type = 'NPC' and (type = 'applybuff' or type = 'applydebuff')", 4),
    fetchFiltered("type = 'headmarker'", 3),
    fetchFiltered("type = 'tether'", 3),
    fetchFiltered("type = 'targetabilityupdate'", 2),
  ]);

  const actionStats = new Map();
  const statusStats = new Map();
  const markerStats = new Map();
  const tetherStats = new Map();
  let minX = Infinity, maxX = -Infinity, minZ = Infinity, maxZ = -Infinity;

  const trackCoord = (resObj) => {
    if (!resObj || typeof resObj.x !== 'number' || typeof resObj.y !== 'number') return;
    const x = resObj.x / 100;
    const z = resObj.y / 100;
    if (!Number.isFinite(x) || !Number.isFinite(z)) return;
    if (x < minX) minX = x;
    if (x > maxX) maxX = x;
    if (z < minZ) minZ = z;
    if (z > maxZ) maxZ = z;
  };

  const relSec = (ts) => Math.round(((ts - fight.startTime) / 1000) * 10) / 10;

  for (const ev of npcCastEvents) {
    const aid = ev.ability?.guid ?? ev.abilityGameID ?? 0;
    if (aid <= 0) continue;
    const src = actorById.get(ev.sourceID);
    let rec = actionStats.get(aid);
    if (!rec) {
      rec = {
        actionId: aid,
        fflogsName: ev.ability?.name || ev.abilityName || '',
        beginCastCount: 0,
        castCount: 0,
        durationsMs: [],
        firstSec: relSec(ev.timestamp),
        sourceGameIds: new Set(),
      };
      actionStats.set(aid, rec);
    }
    if (ev.type === 'begincast') {
      rec.beginCastCount++;
      if (typeof ev.duration === 'number' && ev.duration > 0 && rec.durationsMs.length < 5) {
        rec.durationsMs.push(ev.duration);
      }
    } else if (ev.type === 'cast') {
      rec.castCount++;
    }
    if (src?.gameID) rec.sourceGameIds.add(src.gameID);
    trackCoord(ev.sourceResources);
    trackCoord(ev.targetResources);
  }

  for (const ev of statusEvents) {
    const rawId = ev.ability?.guid ?? ev.abilityGameID ?? 0;
    const sid = rawId >= 1000000 ? rawId - 1000000 : rawId;
    if (sid <= 0) continue;
    let rec = statusStats.get(sid);
    if (!rec) {
      rec = {
        statusId: sid,
        fflogsName: ev.ability?.name || ev.abilityName || '',
        applyCount: 0,
        firstSec: relSec(ev.timestamp),
        type: ev.type,
      };
      statusStats.set(sid, rec);
    }
    rec.applyCount++;
  }

  for (const ev of markerEvents) {
    const mid = ev.markerID ?? ev.markerId ?? 0;
    if (mid <= 0) continue;
    let rec = markerStats.get(mid);
    if (!rec) {
      rec = { markerId: mid, hex: `0x${mid.toString(16).toUpperCase().padStart(4, '0')}`, count: 0, firstSec: relSec(ev.timestamp), sampleSourceType: '' };
      markerStats.set(mid, rec);
    }
    rec.count++;
    if (!rec.sampleSourceType) {
      const a = actorById.get(ev.sourceID);
      rec.sampleSourceType = a ? `${a.type}/${a.subType || ''}` : String(ev.sourceID);
    }
  }

  for (const ev of tetherEvents) {
    const tid = ev.tetherID ?? ev.tetherId ?? 0;
    if (tid <= 0) continue;
    let rec = tetherStats.get(tid);
    if (!rec) {
      rec = { tetherId: tid, hex: `0x${tid.toString(16).toUpperCase().padStart(4, '0')}`, count: 0, firstSec: relSec(ev.timestamp), samplePair: '' };
      tetherStats.set(tid, rec);
    }
    rec.count++;
    if (!rec.samplePair) {
      const sa = actorById.get(ev.sourceID);
      const ta = actorById.get(ev.targetID);
      rec.samplePair = `${sa?.type || '?'}(${sa?.gameID || 0})->${ta?.type || '?'}(${ta?.gameID || 0})`;
    }
  }

  const envelope = Number.isFinite(minX)
    ? {
        minX: Math.round(minX * 100) / 100,
        maxX: Math.round(maxX * 100) / 100,
        minZ: Math.round(minZ * 100) / 100,
        maxZ: Math.round(maxZ * 100) / 100,
        centerX: Math.round(((minX + maxX) / 2) * 100) / 100,
        centerZ: Math.round(((minZ + maxZ) / 2) * 100) / 100,
        halfWidthX: Math.round(((maxX - minX) / 2) * 100) / 100,
        halfLengthZ: Math.round(((maxZ - minZ) / 2) * 100) / 100,
      }
    : null;

  return {
    reportCode,
    fightId: fight.id,
    fightName: fight.name,
    encounterID: fight.encounterID,
    difficulty: fight.difficulty,
    kill: fight.kill,
    durationSec: Math.round((fight.endTime - fight.startTime) / 1000),
    npcActors: npcActors.slice(0, 60).map(a => ({ id: a.id, gameId: a.gameID, name: a.name, subType: a.subType })),
    actions: [...actionStats.values()].map(r => ({ ...r, sourceGameIds: [...r.sourceGameIds].sort((a, b) => a - b) })),
    statuses: [...statusStats.values()],
    headmarkers: [...markerStats.values()],
    tethers: [...tetherStats.values()],
    targetabilityUpdateCount: targetEvents.length,
    coordinateEnvelope: envelope,
    npcActorCount: npcIds.size,
  };
}

async function collectFflogs(opts, meta) {
  const creds = loadFflogsCredentials(opts.credentials);
  if (!creds) {
    return { status: 'SKIPPED_NO_CREDENTIALS', reason: 'No FFLogs credentials supplied (--credentials or env).', fights: [] };
  }
  const apiUrl = opts.fflogsRealm === 'global'
    ? 'https://www.fflogs.com/api/v2/client'
    : 'https://cn.fflogs.com/api/v2/client';
  const token = await getFflogsToken(creds);

  if (opts.fflogsReport) {
    const f = await fetchFflogsFightData(apiUrl, token, opts.fflogsReport, opts.fight, null, null);
    return { status: 'FETCHED_EXPLICIT', apiUrl, match: null, fights: [f] };
  }

  // Always inspect Global zone/encounter names for deterministic English matching
  const zQ = `query { worldData { expansions { id name zones { id name difficulties { id name } encounters { id name } } } } }`;
  const zData = await fflogsGql('https://www.fflogs.com/api/v2/client', token, zQ);
  const resolved = findMatchingFflogsEncounter(zData?.worldData?.expansions, meta);
  if (resolved.status !== 'INDEXED') {
    return { status: resolved.status, reason: resolved.reason, fights: [] };
  }

  const m = resolved.match;
  // Prefer characterRankings top kills (strictly filtered to exact encounterID + difficulty + kill)
  const rQ = `query($encID: Int!, $diff: Int!) {
    worldData {
      encounter(id: $encID) {
        name
        characterRankings(difficulty: $diff, page: 1)
      }
    }
  }`;
  const seen = new Set();
  // Try characterRankings first, then fall back to recent zone reports (skipping archived reports!).
  const fetchCandidate = async (code, fid) => {
    try {
      const f = await fetchFflogsFightData(apiUrl, token, code, fid, m.encounterId, m.difficulty);
      return { ok: true, fight: f };
    } catch (err) {
      const isArchived = /archived/i.test(err.message);
      return { ok: false, isArchived, error: err.message, reportCode: code, fightId: fid };
    }
  };

  const fights = [];
  const errors = [];
  const collectFromList = async (candidates) => {
    for (const p of candidates) {
      if (fights.length >= opts.maxFights) break;
      const key = `${p.code}#${p.fightId}`;
      if (seen.has(key)) continue;
      seen.add(key);
      const r = await fetchCandidate(p.code, p.fightId);
      if (r.ok) fights.push(r.fight);
      else errors.push({ reportCode: r.reportCode, fightId: r.fightId, error: r.error, archived: r.isArchived });
    }
  };

  try {
    const rData = await fflogsGql(apiUrl, token, rQ, { encID: m.encounterId, diff: m.difficulty });
    const rankings = rData?.worldData?.encounter?.characterRankings?.rankings || [];
    const rankedPicks = rankings
      .filter(rk => rk?.report?.code && typeof rk?.report?.fightID === 'number')
      .slice(0, Math.max(opts.maxFights * 3, 6))
      .map(rk => ({ code: rk.report.code, fightId: rk.report.fightID }));
    await collectFromList(rankedPicks);
  } catch {
    // Fall back to recent zone reports below
  }

  if (fights.length < opts.maxFights) {
    const repQ = `query($zoneID: Int!) {
      reportData {
        reports(zoneID: $zoneID, limit: 50) {
          data {
            code
            fights(translate: false) { id encounterID difficulty kill startTime endTime }
          }
        }
      }
    }`;
    const repData = await fflogsGql(apiUrl, token, repQ, { zoneID: m.zoneId });
    const recentPicks = [];
    for (const rep of repData?.reportData?.reports?.data || []) {
      for (const f of rep.fights || []) {
        if (f.encounterID !== m.encounterId || f.difficulty !== m.difficulty || !f.kill) continue;
        if ((f.endTime - f.startTime) < 45000) continue;
        recentPicks.push({ code: rep.code, fightId: f.id });
      }
    }
    await collectFromList(recentPicks);
  }

  const archivedCount = errors.filter(e => e.archived).length;
  return {
    status: fights.length > 0 ? 'FETCHED_LIVE' : (archivedCount > 0 ? 'ONLY_ARCHIVED_REPORTS' : 'NO_RECENT_KILL_REPORTS'),
    apiUrl,
    match: m,
    fights,
    skippedErrors: errors.slice(0, 10),
  };
}

// ---------- Step 3b: Optional local combat-log-v1 JSONL ----------
function collectCombatLog(filePath) {
  if (!filePath || !fs.existsSync(filePath)) return null;
  const text = fs.readFileSync(filePath, 'utf8');
  const lines = text.split(/\r?\n/).filter(Boolean);
  const actions = new Set();
  const statuses = new Set();
  const headmarkers = new Set();
  const tethers = new Set();
  const mapEffects = new Set();
  const npcYells = [];
  for (const line of lines) {
    let obj;
    try { obj = JSON.parse(line); } catch { continue; }
    const kind = String(obj.type || obj.kind || obj.event || '').toLowerCase();
    const aid = obj.actionId ?? obj.abilityId ?? obj.ability?.guid ?? 0;
    if (aid > 0 && (kind.includes('cast') || kind.includes('action'))) actions.add(aid);
    const sid = obj.statusId ?? 0;
    if (sid > 0 && kind.includes('status')) statuses.add(sid);
    const mid = obj.iconId ?? obj.markerId ?? obj.headmarkerId ?? 0;
    if (mid > 0 && (kind.includes('icon') || kind.includes('headmarker'))) headmarkers.add(mid);
    const tid = obj.tetherId ?? 0;
    if (tid > 0 && kind.includes('tether')) tethers.add(tid);
    if (kind.includes('mapeffect') && obj.index !== undefined && obj.state !== undefined) {
      mapEffects.add(`${obj.index}:0x${Number(obj.state).toString(16).toUpperCase()}`);
    }
    if (kind.includes('yell') && obj.text && npcYells.length < 20) npcYells.push(String(obj.text));
  }
  return {
    path: filePath,
    lineCount: lines.length,
    actionIds: [...actions].sort((a, b) => a - b),
    statusIds: [...statuses].sort((a, b) => a - b),
    headmarkerIds: [...headmarkers].sort((a, b) => a - b),
    tetherIds: [...tethers].sort((a, b) => a - b),
    mapEffects: [...mapEffects],
    npcYells,
  };
}

// ---------- Step 5: AutoHazardSensor classifier ----------
function classifyAction(row, inScriptSet, observedStats) {
  if (inScriptSet.has(row.actionId)) {
    return { status: 'ALREADY_IN_SCRIPT', reasons: ['Referenced in existing duty script'] };
  }
  const reasons = [];
  if (row.isAutoGaze) {
    return { status: 'AUTO_SENSED_LIKELY', reasons: ['VFX==25 auto-gaze (not in 27503/33626)'] };
  }
  const ct = row.castType;
  const er = row.effectRange;
  const xa = row.xAxisModifier;
  const oid = row.omenId;
  const omenPath = String(row.omenPath || '');
  const hasOmen = oid !== 0 || Boolean(omenPath);
  const castSec = row.castSec || 0;

  // Trap/tower omens (including 638/639/640 hori_*trap_o1v) must never be assumed avoidable circles.
  const isTowerOrTrapOmen = TOWER_TRAP_OMEN_IDS.has(oid) || TOWER_TRAP_OMEN_REGEX.test(omenPath);
  if (isTowerOrTrapOmen) {
    reasons.push(`Tower/trap omen detected (omen=${oid}:${omenPath || 'none'}): verify if 1/2/3-player soak tower rather than avoidable circle`);
  }

  if (observedStats && observedStats.beginCastCount === 0 && observedStats.castCount > 0 && castSec === 0) {
    reasons.push('Instant/no-begincast event (AutoHazardSensor only sees active casts)');
  }
  if (!AUTO_CAST_TYPES.has(ct)) {
    reasons.push(`CastType=${ct} not in AutoHazardSensor allow-list`);
  }
  if (ct === 8) {
    if (!((xa > 0 && xa * 0.5 <= 15) || (er > 0.5 && er <= 44))) {
      reasons.push(`CastType=8 geometry outside auto threshold (er=${er}, xAxis=${xa})`);
    }
  } else if (er <= 0.5) {
    reasons.push(`EffectRange=${er} <= 0.5`);
  }

  if (ct === 2 || ct === 5 || ct === 7) {
    if (er >= 50) reasons.push(`Circle EffectRange=${er} >= 50 (raidwide/full-arena cap)`);
    if (oid === 27 || oid === 487 || oid === 558 || oid === 638 || oid === 639 || oid === 640) {
      reasons.push(`OmenId=${oid} suppressed by AutoHazardSensor (decay/soak tower — author explicit component if soak/proximity needed)`);
    }
    if (oid === 181 && er >= 30) reasons.push(`OmenId=181 with EffectRange=${er} >= 30 suppressed`);
    if ((ct === 2 || ct === 5) && !hasOmen && !row.targetArea && er >= 30) {
      reasons.push(`No-Omen circle EffectRange=${er} >= 30 dropped`);
    }
  } else if (ct === 4 || ct === 11 || ct === 12) {
    if (er > 44 && !(hasOmen && xa > 0 && xa * 0.5 <= 15)) {
      reasons.push(`Long line EffectRange=${er} > 44 without Omen/valid width (xAxis=${xa})`);
    }
    if (!hasOmen && er > 0.5 && ct === 12) {
      reasons.push('No-Omen CastType=12 rect: verify orientation/bidirectional');
    }
  } else if (ct === 3 || ct === 13 || ct === 10) {
    if (er > 100) reasons.push(`EffectRange=${er} > 100`);
    if (!hasOmen && ct === 13) reasons.push('No-Omen CastType=13 cone: verify angle & hitbox');
    if (ct === 10 && !hasOmen) reasons.push('No-Omen donut: verify inner radius (fallback min(0.45*r, 5))');
  }

  if (reasons.length === 0) {
    return { status: 'AUTO_SENSED_LIKELY', reasons: [`CastType=${ct}, er=${er}, xAxis=${xa}, omen=${oid || 'none'}`] };
  }
  return { status: 'NEEDS_SCRIPT_REVIEW', reasons };
}

function classifyHeadmarker(markerId, inScriptIcons) {
  if (inScriptIcons.has(markerId)) return 'ALREADY_IN_SCRIPT';
  if (NON_HAZARD_HEADMARKERS.has(markerId)) return 'AUTO_IGNORED_NON_HAZARD';
  if (UNIVERSAL_CIRCLE_STACK_MARKERS.has(markerId)) return 'AUTO_UNIVERSAL_CIRCLE_STACK';
  if (UNIVERSAL_LINE_STACK_MARKERS.has(markerId)) return 'AUTO_UNIVERSAL_LINE_STACK';
  return 'NEEDS_SCRIPT_REVIEW';
}

function buildMarkdown(dossier) {
  const lines = [];
  const m = dossier.metadata;
  lines.push(`# Dossier: \`${m.dutyKey}\` — ${m.zhName || m.name}`);
  lines.push('');
  lines.push(`- **Territory / CFC**: \`T${m.territoryId} / C${m.contentFinderConditionId}\` ｜ **Type**: ${m.contentType} (${m.partySize}p, highEnd=${m.isHighEnd}) ｜ **Expansion**: ${m.expansion || '?'}`);
  lines.push(`- **English / Primary Actor**: \`${m.name}\` ｜ \`primaryActorOid=${m.primaryActorOid ?? 'none'}\``);
  lines.push(`- **Generated**: ${dossier.generatedAt}`);
  lines.push('');

  lines.push('## 1. 现有脚本静态扫描');
  const s = dossier.existingScript;
  lines.push(`- 文件数：${s.files.length}（总行数 ${s.totalLines}），基类：\`${s.baseTemplates.join(', ') || 'none'}\`，\`Unbounded()\`: ${s.hasUnbounded}`);
  lines.push(`- 已引用 ActionId (${s.actionIds.length})：\`${s.actionIds.slice(0, 30).join(', ')}${s.actionIds.length > 30 ? ' ...' : ''}\``);
  lines.push(`- 已引用 IconId (${s.iconIds.length})：\`${s.iconIds.join(', ') || 'none'}\` ｜ TetherId (${s.tetherIds.length})：\`${s.tetherIds.join(', ') || 'none'}\` ｜ MapEffect (${s.mapEffects.length})：\`${s.mapEffects.map(x => `${x.index}:${x.stateHex}`).join(', ') || 'none'}\``);
  lines.push(`- 组件：\`${s.componentsUsed.join(', ') || 'none'}\``);
  lines.push('');

  lines.push('## 2. Lumina 场地先验（`HeuristicPrior`）');
  const p = dossier.deathwallPrior?.recommendedPrior;
  if (p) {
    lines.push(`- 形状：\`${p.shape}\` 中心：\`(${p.centerX}, ${p.centerZ})\` 尺寸：\`hw=${p.halfWidthYalms ?? '-'}, hl=${p.halfLengthYalms ?? '-'}, r=${p.radiusYalms ?? '-'}\` env=\`${p.mapRangeEnvelopeRadiusYalms ?? '-'}\``);
    lines.push(`- 置信度：\`${p.confidence}\`（来源：\`${p.evidenceSource}\`，须以回放/实录覆核）`);
  } else {
    lines.push(`- 未获取（${dossier.deathwallPrior?.error || '无本地客户端'}）`);
  }
  lines.push('');

  lines.push('## 3. 战斗实录证据（FFLogs v2 / combat-log-v1）');
  lines.push(`- FFLogs 状态：\`${dossier.fflogs.status}\`${dossier.fflogs.reason ? ` — ${dossier.fflogs.reason}` : ''}`);
  if (dossier.fflogs.match) {
    const fm = dossier.fflogs.match;
    lines.push(`- 匹配：\`Zone ${fm.zoneId} (${fm.zoneName}) / Enc ${fm.encounterId} (${fm.encounterName}) / diff=${fm.difficulty}\``);
  }
  for (const f of dossier.fflogs.fights || []) {
    if (f.error) {
      lines.push(`- 报告 \`${f.reportCode}#${f.fightId}\` 拉取失败：${f.error}`);
      continue;
    }
    const env = f.coordinateEnvelope
      ? `center=(${f.coordinateEnvelope.centerX},${f.coordinateEnvelope.centerZ}) hw=${f.coordinateEnvelope.halfWidthX} hl=${f.coordinateEnvelope.halfLengthZ}`
      : 'none';
    lines.push(`- 样本 \`${f.reportCode}#${f.fightId}\` (${f.fightName}, ${f.durationSec}s, kill=${f.kill}): actions=${f.actions.length}, statuses=${f.statuses.length}, headmarkers=${f.headmarkers.length}, tethers=${f.tethers.length}, 坐标包络=${env}`);
  }
  if (dossier.fflogs.skippedErrors?.length) {
    lines.push(`- 跳过不可读报告 ${dossier.fflogs.skippedErrors.length} 条（其中 archived=${dossier.fflogs.skippedErrors.filter(e => e.archived).length}）`);
  }
  if (dossier.combatLog) {
    lines.push(`- 本地 combat-log-v1: \`${dossier.combatLog.path}\` (${dossier.combatLog.lineCount} 行) actions=${dossier.combatLog.actionIds.length} icons=${dossier.combatLog.headmarkerIds.length} tethers=${dossier.combatLog.tetherIds.length} mapEffects=${dossier.combatLog.mapEffects.length}`);
  }
  lines.push('');

  if (dossier.headmarkers.length > 0) {
    lines.push('### 头标（Headmarkers）');
    lines.push('| MarkerId | Hex | 次数 | 分类 |');
    lines.push('|---|---|---|---|');
    for (const h of dossier.headmarkers) {
      lines.push(`| ${h.markerId} | \`${h.hex}\` | ${h.count} | \`${h.classification}\` |`);
    }
    lines.push('');
  }
  if (dossier.tethers.length > 0) {
    lines.push('### 连线（Tethers）');
    lines.push('| TetherId | Hex | 次数 | 样本对 |');
    lines.push('|---|---|---|---|');
    for (const t of dossier.tethers) {
      lines.push(`| ${t.tetherId} | \`${t.hex}\` | ${t.count} | \`${t.samplePair}\` |`);
    }
    lines.push('');
  }

  lines.push('## 4. Action 全表（Lumina 几何 + `AutoHazardSensor` 预分类）');
  const counts = { ALREADY_IN_SCRIPT: 0, AUTO_SENSED_LIKELY: 0, NEEDS_SCRIPT_REVIEW: 0 };
  const towerTrapItems = [];
  for (const a of dossier.actions) {
    counts[a.classification] = (counts[a.classification] || 0) + 1;
    if (a.classification === 'NEEDS_SCRIPT_REVIEW' && a.reasons.some(r => r.startsWith('Tower/trap omen detected'))) {
      towerTrapItems.push(`${a.actionId}(${a.omenId}:${a.omenPath || ''})`);
    }
  }
  lines.push(`- 合计 ${dossier.actions.length} 条：\`ALREADY_IN_SCRIPT=${counts.ALREADY_IN_SCRIPT}\` ｜ \`AUTO_SENSED_LIKELY=${counts.AUTO_SENSED_LIKELY}\` ｜ \`NEEDS_SCRIPT_REVIEW=${counts.NEEDS_SCRIPT_REVIEW}\``);
  if (towerTrapItems.length > 0) {
    lines.push(`- **踩塔/陷阱 Omen 复核提示 (${towerTrapItems.length})**：\`${towerTrapItems.join(', ')}\`（可能是 1/2/3 人踩塔，切勿默认当避让圆）`);
  }
  lines.push('');
  lines.push('| ID | 中文名 | Cast(s) | CT | ER | XA | Omen | 实录(bg/c) | 分类 | 备注 |');
  lines.push('|---|---|---|---|---|---|---|---|---|---|');
  for (const a of dossier.actions.slice(0, 180)) {
    const obs = a.observed ? `${a.observed.beginCastCount}/${a.observed.castCount}` : '-';
    const omen = a.omenId ? `${a.omenId}:${a.omenPath || ''}` : '0';
    lines.push(`| ${a.actionId} | ${a.nameZh || a.observed?.fflogsName || ''} | ${a.castSec} | ${a.castType} | ${a.effectRange} | ${a.xAxisModifier} | ${omen} | ${obs} | \`${a.classification}\` | ${a.reasons.join('; ')} |`);
  }
  if (dossier.actions.length > 180) {
    lines.push(`\n> 仅显示前 180 条，完整 ${dossier.actions.length} 条见同名 \`.dossier.json\`。`);
  }
  lines.push('');

  if (dossier.statuses.length > 0) {
    lines.push('## 5. Status 表');
    lines.push('| ID | 中文名 | 可驱散 | 描述 |');
    lines.push('|---|---|---|---|');
    for (const st of dossier.statuses.slice(0, 80)) {
      lines.push(`| ${st.statusId} | ${st.nameZh || '(隐藏/空)'} | ${st.canDispel} | ${(st.descriptionZh || '').slice(0, 80)} |`);
    }
    lines.push('');
  }

  return lines.join('\n') + '\n';
}

async function main() {
  const opts = parseArgs(process.argv);
  const outDir = path.resolve(opts.outDir);
  fs.mkdirSync(outDir, { recursive: true });
  const tmpDir = path.join(outDir, '_tmp', opts.duty);
  fs.mkdirSync(tmpDir, { recursive: true });

  const meta = loadDutyMetadata(opts.dataDir, opts.duty);
  const existingScript = scanExistingScripts(opts.dataDir, meta.dutyKey);
  const gameDir = resolveGameDir(opts.gameDir);

  // Step 2: Deathwall prior
  let deathwallPrior = null;
  if (gameDir && fs.existsSync(opts.luminaDll)) {
    const priorOut = path.join(tmpDir, 'prior.json');
    try {
      runLumina(opts.luminaDll, [
        'extract-deathwall-prior',
        '--game', gameDir,
        '--territory', String(meta.territoryId),
        '--data', opts.dataDir,
        '--out', priorOut,
      ]);
      deathwallPrior = JSON.parse(fs.readFileSync(priorOut, 'utf8'));
    } catch (err) {
      deathwallPrior = { error: err.message };
    }
  } else {
    deathwallPrior = { error: gameDir ? `Missing Lumina DLL: ${opts.luminaDll}` : 'No FFXIV client sqpack found' };
  }

  // Step 3: Combat log & FFLogs
  const combatLog = collectCombatLog(opts.combatLog);
  const fflogs = await collectFflogs(opts, meta);

  // Aggregate observed IDs
  const actionObsMap = new Map();
  const statusObsMap = new Map();
  const markerAgg = new Map();
  const tetherAgg = new Map();

  for (const f of fflogs.fights || []) {
    if (f.error) continue;
    for (const a of f.actions || []) {
      const prev = actionObsMap.get(a.actionId);
      if (!prev) actionObsMap.set(a.actionId, { ...a });
      else {
        prev.beginCastCount += a.beginCastCount;
        prev.castCount += a.castCount;
        prev.sourceGameIds = [...new Set([...prev.sourceGameIds, ...a.sourceGameIds])].sort((x, y) => x - y);
      }
    }
    for (const s of f.statuses || []) {
      const prev = statusObsMap.get(s.statusId);
      if (!prev) statusObsMap.set(s.statusId, { ...s });
      else prev.applyCount += s.applyCount;
    }
    for (const h of f.headmarkers || []) {
      const prev = markerAgg.get(h.markerId);
      if (!prev) markerAgg.set(h.markerId, { ...h });
      else prev.count += h.count;
    }
    for (const t of f.tethers || []) {
      const prev = tetherAgg.get(t.tetherId);
      if (!prev) tetherAgg.set(t.tetherId, { ...t });
      else prev.count += t.count;
    }
  }

  const allActionIds = new Set([
    ...existingScript.actionIds,
    ...actionObsMap.keys(),
    ...(combatLog?.actionIds || []),
  ]);
  const allStatusIds = new Set([
    ...existingScript.statusIds,
    ...statusObsMap.keys(),
    ...(combatLog?.statusIds || []),
  ]);
  const inScriptIcons = new Set(existingScript.iconIds);
  for (const mid of combatLog?.headmarkerIds || []) {
    if (!markerAgg.has(mid)) markerAgg.set(mid, { markerId: mid, hex: `0x${mid.toString(16).toUpperCase().padStart(4, '0')}`, count: 1, firstSec: 0, sampleSourceType: 'combat-log-v1' });
  }
  for (const tid of combatLog?.tetherIds || []) {
    if (!tetherAgg.has(tid)) tetherAgg.set(tid, { tetherId: tid, hex: `0x${tid.toString(16).toUpperCase().padStart(4, '0')}`, count: 1, firstSec: 0, samplePair: 'combat-log-v1' });
  }

  // Step 4: Lumina dump-actions & dump-statuses
  let luminaActions = [];
  let luminaStatuses = [];
  const hasActionFilter = allActionIds.size > 0 || opts.queryNames.length > 0 || opts.idMin !== null || opts.idMax !== null;
  if (gameDir && fs.existsSync(opts.luminaDll) && hasActionFilter) {
    const idsFile = path.join(tmpDir, 'action-ids.txt');
    fs.writeFileSync(idsFile, [...allActionIds].sort((a, b) => a - b).join(','));
    const actOut = path.join(tmpDir, 'actions.json');
    const args = ['dump-actions', '--game-dir', gameDir, '--out', actOut];
    if (allActionIds.size > 0) args.push('--ids-file', idsFile);
    if (opts.queryNames.length > 0) args.push('--name-contains', opts.queryNames.join(','));
    if (opts.idMin !== null) args.push('--id-min', String(opts.idMin));
    if (opts.idMax !== null) args.push('--id-max', String(opts.idMax));
    runLumina(opts.luminaDll, args);
    luminaActions = JSON.parse(fs.readFileSync(actOut, 'utf8')).rows || [];
  }
  if (gameDir && fs.existsSync(opts.luminaDll) && allStatusIds.size > 0) {
    const stIdsFile = path.join(tmpDir, 'status-ids.txt');
    fs.writeFileSync(stIdsFile, [...allStatusIds].sort((a, b) => a - b).join(','));
    const stOut = path.join(tmpDir, 'statuses.json');
    runLumina(opts.luminaDll, ['dump-statuses', '--game-dir', gameDir, '--ids-file', stIdsFile, '--out', stOut]);
    luminaStatuses = JSON.parse(fs.readFileSync(stOut, 'utf8')).rows || [];
  }

  // Step 5: Classify actions & headmarkers
  const inScriptActions = new Set(existingScript.actionIds);
  const actionsEnriched = luminaActions.map(row => {
    const obs = actionObsMap.get(row.actionId) || null;
    const cls = classifyAction(row, inScriptActions, obs);
    return { ...row, observed: obs, classification: cls.status, reasons: cls.reasons };
  });
  // Keep any FFLogs-only actions that weren't in Lumina rows
  const luminaActIds = new Set(luminaActions.map(a => a.actionId));
  for (const [aid, obs] of actionObsMap.entries()) {
    if (!luminaActIds.has(aid)) {
      actionsEnriched.push({
        actionId: aid,
        nameZh: obs.fflogsName,
        cast100ms: 0,
        castSec: 0,
        castType: 0,
        effectRange: 0,
        xAxisModifier: 0,
        omenId: 0,
        omenPath: '',
        targetArea: false,
        actionCategory: 0,
        vfxId: 0,
        isAutoGaze: false,
        isPlayerAction: false,
        observed: obs,
        classification: inScriptActions.has(aid) ? 'ALREADY_IN_SCRIPT' : 'NEEDS_SCRIPT_REVIEW',
        reasons: ['Missing from Lumina dump'],
      });
    }
  }
  actionsEnriched.sort((a, b) => a.actionId - b.actionId);

  const headmarkers = [...markerAgg.values()]
    .map(h => ({ ...h, classification: classifyHeadmarker(h.markerId, inScriptIcons) }))
    .sort((a, b) => a.markerId - b.markerId);
  const tethers = [...tetherAgg.values()].sort((a, b) => a.tetherId - b.tetherId);

  const dossier = {
    schemaVersion: 1,
    generatedAt: new Date().toISOString(),
    metadata: {
      dutyKey: meta.dutyKey,
      territoryId: meta.territoryId,
      contentFinderConditionId: meta.contentFinderConditionId,
      name: meta.name,
      zhName: meta.localizedNames?.zh || '',
      enName: meta.localizedNames?.en || meta.name,
      contentType: meta.contentType,
      partySize: meta.partySize,
      isHighEnd: meta.isHighEnd,
      expansion: meta.expansion || null,
      primaryActorOid: meta.primaryActorOid ?? null,
      defaultArena: meta.defaultArena ?? null,
    },
    existingScript,
    deathwallPrior,
    fflogs,
    combatLog,
    headmarkers,
    tethers,
    actions: actionsEnriched,
    statuses: luminaStatuses,
  };

  // Cleanup temp directory
  fs.rmSync(tmpDir, { recursive: true, force: true });

  const jsonPath = path.join(outDir, `${meta.dutyKey}.dossier.json`);
  const mdPath = path.join(outDir, `${meta.dutyKey}.dossier.md`);
  fs.writeFileSync(jsonPath, JSON.stringify(dossier, null, 2) + '\n', 'utf8');
  fs.writeFileSync(mdPath, buildMarkdown(dossier), 'utf8');

  console.log(`[collect-dossier] ${meta.dutyKey}: fflogs=${fflogs.status} fights=${(fflogs.fights || []).length} actions=${actionsEnriched.length} statuses=${luminaStatuses.length} headmarkers=${headmarkers.length} tethers=${tethers.length}`);
  console.log(`[collect-dossier] Wrote ${jsonPath}`);
  console.log(`[collect-dossier] Wrote ${mdPath}`);
}

main().catch(err => {
  console.error(`[collect-dossier] ERROR: ${err.message}`);
  process.exit(1);
});
