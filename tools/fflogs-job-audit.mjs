#!/usr/bin/env node
/**
 * Reusable FFLogs-to-Simulation job audit CLI.
 * Fetches Top-N FFLogs parses for a job & encounter, extracts per-skill
 * applied/removed statuses, target alignment, AoE hits, distances, displacement,
 * cast/recast timing, crit/DH, heal & MP deltas, and diffs against AEAssist4.Jobs.
 */

import fs from "node:fs";
import path from "node:path";
import { execFileSync } from "node:child_process";

const GENERIC_NON_JOB_ACTIONS = new Set([
  3, // Sprint
  7, // Attack (Auto-Attack)
  8, // Shot (Ranged Auto-Attack)
  197, 198, 199, 200, 201, 202, 203, 204, 205, 4238, 4239, 4240, 4241, 4242, 4243, 4244, 4245, 4246, 4247, 4248, 17105, 24858, // Limit Breaks
  32068, // Release Royal Guard (tank stance off toggle)
  18073, // Ending (Dancer closed position off toggle)
  27524, // Pneuma automatic heal sub-effect (canonical 24318)
  34682, // Star Prism automatic heal sub-effect (canonical 34681)
]);

const RUNTIME_ACTION_ALIASES = new Map([
  // Ninja Mudra / Ninjutsu override IDs
  [18805, 2259], [18806, 2261], [18807, 2263],
  [2267, 2260], [2271, 2260], [16491, 2260], [16492, 2260],
  // Dancer Standard/Technical Finish step variants
  [33218, 16004], [16191, 16003], [16192, 16003],
  [16193, 16004], [16194, 16004], [16195, 16004], [16196, 16004],
]);

// Statuses lost by damage/channel-break/peloton-combat rather than action consumption
const NON_ACTION_CONSUMED_STATUS_NOISE = new Set([
  1199, // Peloton
  1205, // Flamethrower channel
  1457, // Shake It Off shield
  2680, // Stem the Tide shield
  2678, // Bloodwhetting / short def expiry noise
  1218, // Divine Benison shield
  3903, // Divine Caress shield
  2709, // Liturgy of the Bell stack consumption
  1912, // Asylum aura
]);

const KNOWN_GENERIC_BUFFS = new Set([
  48, // Well Fed / 进食
  49, // Medicated / 强化药
  360, // Sprint / 疾跑
  368, // Weakness / 衰弱
  369, // Brink of Death / 濒死
  1141, // Transcendent / 复苏
]);

const STANDARD_JOBS = [
  "Paladin", "Warrior", "DarkKnight", "Gunbreaker",
  "WhiteMage", "Scholar", "Astrologian", "Sage",
  "Monk", "Dragoon", "Ninja", "Samurai", "Reaper", "Viper",
  "Bard", "Machinist", "Dancer",
  "BlackMage", "Summoner", "RedMage", "Pictomancer",
];

const JOB_NAME_TO_CODE = {
  paladin: "PLD", pld: "PLD",
  warrior: "WAR", war: "WAR",
  darkknight: "DRK", drk: "DRK",
  gunbreaker: "GNB", gnb: "GNB",
  whitemage: "WHM", whm: "WHM",
  scholar: "SCH", sch: "SCH",
  astrologian: "AST", ast: "AST",
  sage: "SGE", sge: "SGE",
  monk: "MNK", mnk: "MNK",
  dragoon: "DRG", drg: "DRG",
  ninja: "NIN", nin: "NIN",
  samurai: "SAM", sam: "SAM",
  reaper: "RPR", rpr: "RPR",
  viper: "VPR", vpr: "VPR",
  bard: "BRD", brd: "BRD",
  machinist: "MCH", mch: "MCH",
  dancer: "DNC", dnc: "DNC",
  blackmage: "BLM", blm: "BLM",
  summoner: "SMN", smn: "SMN",
  redmage: "RDM", rdm: "RDM",
  pictomancer: "PCT", pct: "PCT",
  bluemage: "BLU", blu: "BLU",
  beastmaster: "BST", bst: "BST",
};

const DEFAULT_GAME_SNAPSHOT_PATH = "config/game-facts-snapshot.json";

function resolveJobCode(model) {
  const candidates = [model?.job, model?.id];
  for (const c of candidates) {
    if (!c) continue;
    const key = String(c).toLowerCase().replace(/[^a-z]/g, "");
    if (JOB_NAME_TO_CODE[key]) return JOB_NAME_TO_CODE[key];
  }
  return null;
}

function loadGameFactsSnapshot(snapshotPath) {
  const target = snapshotPath || DEFAULT_GAME_SNAPSHOT_PATH;
  if (!fs.existsSync(target)) {
    return {
      loaded: false,
      path: target,
      schemaVersion: null,
      data: null,
      reason: "file_not_found",
    };
  }
  try {
    const raw = JSON.parse(fs.readFileSync(target, "utf8"));
    return {
      loaded: true,
      path: target,
      schemaVersion: raw?.schemaVersion ?? null,
      data: raw,
    };
  } catch (err) {
    return {
      loaded: false,
      path: target,
      schemaVersion: null,
      data: null,
      reason: `parse_error: ${err.message}`,
    };
  }
}

function matchesClassJob(classJobStr, jobCode) {
  if (!jobCode || !classJobStr) return true;
  const target = String(jobCode).toUpperCase();
  const tokens = String(classJobStr).toUpperCase().split(/[\s,;/|]+/).filter(Boolean);
  return tokens.includes(target);
}

function getProtectedProcActionsForStatus(statusId, jobCode, observedActionIds, snapshotData) {
  if (!snapshotData?.procStatusToActions) return [];
  const mappedIds = snapshotData.procStatusToActions[String(statusId)];
  if (!Array.isArray(mappedIds) || mappedIds.length === 0) return [];
  const actionsMap = snapshotData.actions || {};
  const result = [];
  for (const rawAid of mappedIds) {
    const aid = Number(rawAid);
    if (!Number.isFinite(aid)) continue;
    const meta = actionsMap[String(aid)];
    if (meta?.isPvP === true) continue;
    if (meta?.classJob && jobCode && !matchesClassJob(meta.classJob, jobCode)) continue;
    if (observedActionIds.has(aid)) continue;
    result.push({
      actionId: aid,
      name: meta?.name ?? `Action#${aid}`,
      classJob: meta?.classJob ?? jobCode ?? null,
      level: meta?.level ?? null,
      effectRange: meta?.effectRange ?? null,
    });
  }
  return result;
}

function parseArgs(argv) {
  const opts = {
    job: null,
    batch: null,
    allStandard: false,
    encounter: null,
    top: 3,
    realm: "cn",
    credentials: "config/local/fflogs.json",
    gameSnapshot: DEFAULT_GAME_SNAPSHOT_PATH,
    cacheDir: "artifacts/fflogs/job-audit",
    outDir: null,
    level: 100,
    force: false,
    concurrency: 4,
  };

  for (let i = 0; i < argv.length; i++) {
    const a = argv[i];
    if (a === "--job") opts.job = argv[++i];
    else if (a === "--batch") opts.batch = argv[++i];
    else if (a === "--all-standard") opts.allStandard = true;
    else if (a === "--encounter") opts.encounter = Number(argv[++i]);
    else if (a === "--top") opts.top = Number(argv[++i]);
    else if (a === "--realm") opts.realm = (argv[++i] || "cn").toLowerCase();
    else if (a === "--credentials") opts.credentials = argv[++i];
    else if (a === "--game-snapshot") opts.gameSnapshot = argv[++i];
    else if (a === "--cache-dir") opts.cacheDir = argv[++i];
    else if (a === "--out-dir") opts.outDir = argv[++i];
    else if (a === "--level") opts.level = Number(argv[++i]);
    else if (a === "--concurrency") opts.concurrency = Math.max(1, Math.min(4, Number(argv[++i]) || 4));
    else if (a === "--force") opts.force = true;
    else if (a === "--help" || a === "-h") {
      printUsage();
      process.exit(0);
    } else {
      console.error(`Unknown argument: ${a}`);
      printUsage();
      process.exit(2);
    }
  }

  if ((!opts.job && !opts.batch && !opts.allStandard) || !opts.encounter || Number.isNaN(opts.encounter)) {
    console.error("Error: (--job | --batch <csv> | --all-standard) and --encounter are required.");
    printUsage();
    process.exit(2);
  }
  return opts;
}

function printUsage() {
  console.log(`Usage:
  node tools/fflogs-job-audit.mjs (--job <JobName> | --batch <csv> | --all-standard) --encounter <id> [--top 3] [--realm cn|global] [--credentials <path>] [--game-snapshot <path>] [--cache-dir <dir>] [--out-dir <dir>] [--level 100] [--concurrency 4] [--force]`);
}

function resolveCredentials(credentialsPath) {
  if (process.env.FFLOGS_CLIENT_ID && process.env.FFLOGS_CLIENT_SECRET) {
    return {
      clientId: process.env.FFLOGS_CLIENT_ID,
      clientSecret: process.env.FFLOGS_CLIENT_SECRET,
      source: "env",
    };
  }
  if (credentialsPath && fs.existsSync(credentialsPath)) {
    const raw = JSON.parse(fs.readFileSync(credentialsPath, "utf8"));
    if (raw.clientId && raw.clientSecret) {
      return { clientId: raw.clientId, clientSecret: raw.clientSecret, source: credentialsPath };
    }
  }
  const localAppData = process.env.LOCALAPPDATA;
  if (localAppData) {
    const cliCfg = path.join(localAppData, "AEAssist4", "timeline-cli.json");
    if (fs.existsSync(cliCfg)) {
      const raw = JSON.parse(fs.readFileSync(cliCfg, "utf8"));
      if (raw.clientId && raw.clientSecret) {
        return { clientId: raw.clientId, clientSecret: raw.clientSecret, source: cliCfg };
      }
    }
  }
  throw new Error(
    "FFLogs credentials not found. Set FFLOGS_CLIENT_ID/FFLOGS_CLIENT_SECRET or provide config/local/fflogs.json."
  );
}

async function fetchAccessToken(creds) {
  const basic = Buffer.from(`${creds.clientId}:${creds.clientSecret}`).toString("base64");
  const res = await fetch("https://www.fflogs.com/oauth/token", {
    method: "POST",
    headers: {
      Authorization: `Basic ${basic}`,
      "Content-Type": "application/x-www-form-urlencoded",
    },
    body: "grant_type=client_credentials",
  });
  const text = await res.text();
  if (!res.ok) throw new Error(`OAuth token failed (${res.status}): ${text}`);
  const data = JSON.parse(text);
  if (!data.access_token) throw new Error("OAuth response missing access_token");
  return data.access_token;
}

async function gql(endpoint, token, query, variables = {}) {
  const res = await fetch(endpoint, {
    method: "POST",
    headers: {
      Authorization: `Bearer ${token}`,
      "Content-Type": "application/json",
    },
    body: JSON.stringify({ query, variables }),
  });
  const text = await res.text();
  if (!res.ok) throw new Error(`GraphQL HTTP ${res.status}: ${text.slice(0, 400)}`);
  const json = JSON.parse(text);
  if (json.errors?.length) throw new Error(`GraphQL error: ${JSON.stringify(json.errors)}`);
  return json.data;
}

function dumpJobModel(jobName, level) {
  const raw = execFileSync(
    "dotnet",
    ["run", "tools/dump-job-model.cs", "--", jobName, "--level", String(level)],
    { encoding: "utf8", maxBuffer: 32 * 1024 * 1024 }
  );
  const start = raw.indexOf("{");
  if (start < 0) throw new Error(`Failed to parse JSON from dump-job-model.cs:\n${raw}`);
  return JSON.parse(raw.slice(start));
}

function normalizeStatusId(abilityGameID) {
  if (abilityGameID == null) return 0;
  return abilityGameID >= 1_000_000 ? abilityGameID - 1_000_000 : abilityGameID;
}

function isPotionOrItemAction(actionId, abilityObj) {
  if (actionId >= 33_554_432) return true; // 0x02000000 item/potion cast encoding in FFLogs
  if (abilityObj?.type === "item") return true;
  const name = abilityObj?.name || "";
  return /gemdraught|tincture|potion|幻药|宝药|爆发药/i.test(name);
}

function percentile(sortedArr, p) {
  if (!sortedArr.length) return null;
  const idx = Math.min(sortedArr.length - 1, Math.max(0, Math.floor((sortedArr.length - 1) * p)));
  return sortedArr[idx];
}

function median(arr) {
  if (!arr.length) return null;
  const s = [...arr].sort((a, b) => a - b);
  const mid = Math.floor(s.length / 2);
  return s.length % 2 === 0 ? (s[mid - 1] + s[mid]) / 2 : s[mid];
}

function mode(arr) {
  if (!arr.length) return null;
  const counts = new Map();
  let best = arr[0];
  let bestCnt = 0;
  for (const v of arr) {
    const c = (counts.get(v) || 0) + 1;
    counts.set(v, c);
    if (c > bestCnt) {
      bestCnt = c;
      best = v;
    }
  }
  return best;
}

function round(v, digits = 2) {
  if (v == null || Number.isNaN(v)) return null;
  const f = 10 ** digits;
  return Math.round(v * f) / f;
}

async function fetchOrLoadTopParses(opts, specName) {
  const encCacheDir = path.join(opts.cacheDir, `${specName.toLowerCase()}-enc${opts.encounter}`);
  fs.mkdirSync(encCacheDir, { recursive: true });

  const endpoint = opts.realm === "global"
    ? "https://www.fflogs.com/api/v2/client"
    : "https://cn.fflogs.com/api/v2/client";

  const indexFile = path.join(encCacheDir, `rankings-top${opts.top}.json`);
  let selected = null;
  let encounterName = `Encounter ${opts.encounter}`;

  if (!opts.force && fs.existsSync(indexFile)) {
    const cachedIndex = JSON.parse(fs.readFileSync(indexFile, "utf8"));
    if (cachedIndex.realm === opts.realm && cachedIndex.rankings?.length >= opts.top) {
      selected = cachedIndex.rankings.slice(0, opts.top);
      encounterName = cachedIndex.encounterName || encounterName;
    }
  }

  let token = null;
  const getToken = async () => {
    if (!token) {
      const creds = resolveCredentials(opts.credentials);
      token = await fetchAccessToken(creds);
    }
    return token;
  };

  if (!selected) {
    const tok = await getToken();
    const rankQuery = `query($enc: Int!, $spec: String!) {
      worldData {
        encounter(id: $enc) {
          id
          name
          characterRankings(specName: $spec, metric: rdps, page: 1)
        }
      }
    }`;
    const data = await gql(endpoint, tok, rankQuery, { enc: opts.encounter, spec: specName });
    const enc = data.worldData.encounter;
    encounterName = enc.name || encounterName;
    const rawRows = enc.characterRankings?.rankings || [];
    const seen = new Set();
    selected = [];
    for (const r of rawRows) {
      const code = r.report?.code;
      const fightID = r.report?.fightID;
      if (!code || !fightID) continue;
      const key = `${code}:${fightID}`;
      if (seen.has(key)) continue;
      seen.add(key);
      selected.push({
        rank: selected.length + 1,
        playerName: r.name,
        amount: r.amount,
        durationMs: r.duration,
        reportCode: code,
        fightId: fightID,
      });
      if (selected.length >= opts.top) break;
    }
    if (!selected.length) {
      throw new Error(`No characterRankings found for ${specName} on encounter ${opts.encounter}.`);
    }
    fs.writeFileSync(
      indexFile,
      JSON.stringify({ encounterId: opts.encounter, encounterName, realm: opts.realm, specName, rankings: selected }, null, 2)
    );
  }

  const bundles = [];
  for (const item of selected) {
    const rawPath = path.join(encCacheDir, `raw-r${item.rank}-${item.reportCode}-f${item.fightId}.json`);
    if (!opts.force && fs.existsSync(rawPath)) {
      bundles.push(JSON.parse(fs.readFileSync(rawPath, "utf8")));
      continue;
    }

    const tok = await getToken();
    const metaQuery = `query($code: String!, $fid: Int!) {
      reportData {
        report(code: $code) {
          fights(fightIDs: [$fid]) { id startTime endTime encounterID name friendlyPlayers }
          masterData {
            actors { id gameID name type subType }
            abilities { gameID name type }
          }
        }
      }
    }`;
    const metaData = await gql(endpoint, tok, metaQuery, { code: item.reportCode, fid: item.fightId });
    const rep = metaData.reportData.report;
    const fight = rep.fights?.[0];
    if (!fight) throw new Error(`Fight ${item.fightId} not found in report ${item.reportCode}`);

    const actors = rep.masterData?.actors || [];
    const friendlySet = new Set(fight.friendlyPlayers || []);
    const jobActors = actors.filter((a) => a.type === "Player" && a.subType === specName);
    let targetActor =
      jobActors.find((a) => a.name === item.playerName && friendlySet.has(a.id)) ||
      jobActors.find((a) => a.name === item.playerName) ||
      jobActors.find((a) => friendlySet.has(a.id)) ||
      jobActors[0];

    if (!targetActor) {
      throw new Error(`Could not resolve actor for ${item.playerName} (${specName}) in ${item.reportCode}:${item.fightId}`);
    }

    const events = [];
    const dedup = new Set();
    const chunkMs = 120_000;
    const fetchStart = Math.max(0, fight.startTime - 15_000);
    const fetchEnd = fight.endTime + 2_000;

    const evQuery = `query($code: String!, $fid: Int!, $st: Float!, $et: Float!, $sid: Int!) {
      reportData {
        report(code: $code) {
          events(fightIDs: [$fid], startTime: $st, endTime: $et, sourceID: $sid, includeResources: true, limit: 10000) {
            data
            nextPageTimestamp
          }
        }
      }
    }`;

    for (let chunkStart = fetchStart; chunkStart < fetchEnd; chunkStart += chunkMs) {
      const chunkEnd = Math.min(chunkStart + chunkMs, fetchEnd);
      let cursor = chunkStart;
      while (cursor != null && cursor < chunkEnd) {
        const d = await gql(endpoint, tok, evQuery, {
          code: item.reportCode,
          fid: item.fightId,
          st: cursor,
          et: chunkEnd,
          sid: targetActor.id,
        });
        const evObj = d.reportData.report.events;
        for (const ev of evObj.data || []) {
          const k = `${ev.timestamp}|${ev.type}|${ev.sourceID ?? ""}|${ev.targetID ?? ""}|${ev.abilityGameID ?? ""}|${ev.packetID ?? ""}|${ev.amount ?? ""}|${ev.extraAbilityGameID ?? ""}`;
          if (dedup.has(k)) continue;
          dedup.add(k);
          events.push(ev);
        }
        cursor = typeof evObj.nextPageTimestamp === "number" ? evObj.nextPageTimestamp : null;
      }
    }

    events.sort((a, b) => a.timestamp - b.timestamp);
    const bundle = {
      rank: item.rank,
      rdps: item.amount,
      reportCode: item.reportCode,
      fightId: item.fightId,
      encounterId: fight.encounterID || opts.encounter,
      encounterName: encounterName || fight.name,
      fightStartTime: fight.startTime,
      fightEndTime: fight.endTime,
      durationMs: fight.endTime - fight.startTime,
      playerActor: targetActor,
      actors,
      abilities: rep.masterData?.abilities || [],
      events,
    };
    fs.writeFileSync(rawPath, JSON.stringify(bundle));
    bundles.push(bundle);
  }

  return { encounterName, bundles };
}

function analyzeBundles(bundles, model) {
  const perAction = new Map();
  const targetDistanceSamples = new Map(); // targetName -> { centerDistancesByMelee3y: [], casts: [] }
  const parseSummaries = [];

  const modelRangeById = new Map();
  for (const act of model.actions || []) {
    modelRangeById.set(act.actionId, act.rangeYalms);
    if (act.canonicalId) modelRangeById.set(act.canonicalId, act.rangeYalms);
  }

  const modelCatalogById = new Map((model.catalog || []).map((c) => [c.canonicalId, c]));
  const specByAnyId = new Map();
  for (const act of model.actions || []) {
    specByAnyId.set(act.actionId, act);
    if (act.canonicalId && !specByAnyId.has(act.canonicalId)) specByAnyId.set(act.canonicalId, act);
  }
  const getActionBucket = (actionId, abilityName) => {
    let b = perAction.get(actionId);
    if (!b) {
      b = {
        actionId,
        abilityName: abilityName || `Action#${actionId}`,
        castCount: 0,
        castDurationsMs: [],
        interCastIntervalsMs: [],
        targetKinds: { self: 0, hostile: 0, friendly: 0, environment: 0, multiAoe: 0, selfAura: 0 },
        hostileTargetNames: new Map(),
        friendlyTargetNames: new Map(),
        dmgTargetsPerCast: [],
        dmgHitTotal: 0,
        dmgCritCount: 0,
        dmgDhCount: 0,
        dmgCdhCount: 0,
        healTargetsPerCast: [],
        healCastCount: 0,
        mpDeltas: [],
        appliedStatuses: new Map(), // key: `${statusId}|${side}`
        removedStatuses: new Map(), // key: `${statusId}`
        activeAtCastStatuses: new Map(), // statusId -> count of casts while status active (>1000ms rem)
        distanceSamples: [], // { targetName, centerDist, castTimestamp }
        postDisplacementYalms: [],
        sampleRawAbilityObj: null,
      };
      perAction.set(actionId, b);
    } else if (!b.abilityName && abilityName) {
      b.abilityName = abilityName;
    }
    return b;
  };

  for (const bundle of bundles) {
    const playerId = bundle.playerActor.id;
    const actorById = new Map(bundle.actors.map((a) => [a.id, a]));
    const abilityById = new Map(bundle.abilities.map((a) => [a.gameID, a]));
    const events = bundle.events;

    const casts = [];
    const castByPacketId = new Map();
    const pendingBeginCast = new Map(); // abilityGameID -> timestamp
    const dmgByPacket = new Map();
    const healByPacket = new Map();
    const resourceTimeline = []; // { timestamp, x, y, mp }

    for (const ev of events) {
      if (ev.sourceID === playerId && ev.sourceResources) {
        resourceTimeline.push({
          timestamp: ev.timestamp,
          x: ev.sourceResources.x,
          y: ev.sourceResources.y,
          mp: ev.sourceResources.mp,
        });
      }
      if (ev.sourceID === playerId && ev.type === "begincast") {
        pendingBeginCast.set(ev.abilityGameID, ev.timestamp);
      } else if (ev.sourceID === playerId && ev.type === "cast") {
        const beginTs = pendingBeginCast.get(ev.abilityGameID);
        let measuredCastMs = null;
        if (beginTs != null && ev.timestamp >= beginTs && ev.timestamp - beginTs <= 10_000) {
          measuredCastMs = ev.timestamp - beginTs;
          pendingBeginCast.delete(ev.abilityGameID);
        }
        const castRec = { ev, measuredCastMs, dmgEvents: [], healEvents: [] };
        casts.push(castRec);
        if (ev.packetID != null) castByPacketId.set(ev.packetID, castRec);
      } else if (ev.sourceID === playerId && (ev.type === "calculateddamage" || ev.type === "damage")) {
        if (ev.packetID != null) {
          if (!dmgByPacket.has(ev.packetID)) dmgByPacket.set(ev.packetID, []);
          dmgByPacket.get(ev.packetID).push(ev);
        }
      } else if (ev.sourceID === playerId && (ev.type === "calculatedheal" || ev.type === "heal")) {
        if (ev.packetID != null) {
          if (!healByPacket.has(ev.packetID)) healByPacket.set(ev.packetID, []);
          healByPacket.get(ev.packetID).push(ev);
        }
      }
    }

    // Track last cast timestamp per action in this fight
    const lastCastTsByAction = new Map();
    let resIdx = 0;

    for (const castRec of casts) {
      const ev = castRec.ev;
      const ab = abilityById.get(ev.abilityGameID);
      const bucket = getActionBucket(ev.abilityGameID, ab?.name || `Action#${ev.abilityGameID}`);
      if (!bucket.sampleRawAbilityObj && ab) bucket.sampleRawAbilityObj = ab;
      bucket.castCount++;

      if (castRec.measuredCastMs != null) {
        bucket.castDurationsMs.push(castRec.measuredCastMs);
      }

      const prevTs = lastCastTsByAction.get(ev.abilityGameID);
      if (prevTs != null) {
        bucket.interCastIntervalsMs.push(ev.timestamp - prevTs);
      }
      lastCastTsByAction.set(ev.abilityGameID, ev.timestamp);

      // Damage / AoE / Crit / DH (prefer calculateddamage if present for packet, fallback to damage)
      const pktDmg = ev.packetID != null ? (dmgByPacket.get(ev.packetID) || []) : [];
      const calcDmg = pktDmg.filter((d) => d.type === "calculateddamage");
      const dmgSample = calcDmg.length > 0 ? calcDmg : pktDmg;
      const hitTargetCount = new Set(dmgSample.map((d) => d.targetID).filter((x) => x != null)).size;

      // Target classification
      const tid = ev.targetID;
      const targetActor = tid != null && tid !== -1 ? actorById.get(tid) : null;
      const catEntry = modelCatalogById.get(specByAnyId.get(ev.abilityGameID)?.canonicalId || ev.abilityGameID) || modelCatalogById.get(ev.abilityGameID);
      if (tid == null || tid === -1) {
        if (hitTargetCount >= 2) bucket.targetKinds.multiAoe++;
        else if (catEntry?.targetCompatibility === "Self") bucket.targetKinds.selfAura++;
        else bucket.targetKinds.environment++;
      } else if (tid === playerId) {
        bucket.targetKinds.self++;
      } else if (targetActor?.type === "Player") {
        bucket.targetKinds.friendly++;
        bucket.friendlyTargetNames.set(targetActor.name || `#${tid}`, (bucket.friendlyTargetNames.get(targetActor.name || `#${tid}`) || 0) + 1);
      } else {
        bucket.targetKinds.hostile++;
        const tName = targetActor?.name || `NPC#${tid}`;
        bucket.hostileTargetNames.set(tName, (bucket.hostileTargetNames.get(tName) || 0) + 1);
      }

      if (dmgSample.length > 0) {
        bucket.dmgTargetsPerCast.push(hitTargetCount);
        for (const d of dmgSample) {
          bucket.dmgHitTotal++;
          const isCrit = d.hitType === 2;
          const isDh = d.directHit === true;
          if (isCrit) bucket.dmgCritCount++;
          if (isDh) bucket.dmgDhCount++;
          if (isCrit && isDh) bucket.dmgCdhCount++;
        }
      }

      // Heal detection
      const pktHeal = ev.packetID != null ? (healByPacket.get(ev.packetID) || []) : [];
      const calcHeal = pktHeal.filter((h) => h.type === "calculatedheal");
      const healSample = calcHeal.length > 0 ? calcHeal : pktHeal;
      if (healSample.length > 0) {
        bucket.healCastCount++;
        const healTargets = new Set(healSample.map((h) => h.targetID).filter((x) => x != null));
        bucket.healTargetsPerCast.push(healTargets.size);
      }

      // Distance
      if (ev.sourceResources && ev.targetResources && tid !== playerId && tid != null && tid !== -1) {
        const dx = (ev.sourceResources.x - ev.targetResources.x) / 100;
        const dy = (ev.sourceResources.y - ev.targetResources.y) / 100;
        const centerDist = Math.hypot(dx, dy);
        const targetName = targetActor?.name || `NPC#${tid}`;
        bucket.distanceSamples.push({ targetName, centerDist, timestamp: ev.timestamp });

        const is3yMeleeRef = ev.abilityGameID === 7 || modelRangeById.get(ev.abilityGameID) === 3;
        if (is3yMeleeRef && targetActor?.type !== "Player") {
          let td = targetDistanceSamples.get(targetName);
          if (!td) {
            td = { melee3yCenterDists: [] };
            targetDistanceSamples.set(targetName, td);
          }
          td.melee3yCenterDists.push(centerDist);
        }
      }

      // Post-cast player displacement & MP delta (look ahead up to 1500ms in resourceTimeline)
      if (ev.sourceResources) {
        while (resIdx < resourceTimeline.length && resourceTimeline[resIdx].timestamp <= ev.timestamp) {
          resIdx++;
        }
        let maxMove = 0;
        let mpDeltaRecorded = false;
        for (let k = resIdx; k < resourceTimeline.length; k++) {
          const rt = resourceTimeline[k];
          if (rt.timestamp - ev.timestamp > 1500) break;
          const dist = Math.hypot((rt.x - ev.sourceResources.x) / 100, (rt.y - ev.sourceResources.y) / 100);
          if (dist > maxMove) maxMove = dist;
          if (!mpDeltaRecorded && rt.mp !== ev.sourceResources.mp && rt.timestamp - ev.timestamp <= 300) {
            bucket.mpDeltas.push(rt.mp - ev.sourceResources.mp);
            mpDeltaRecorded = true;
          }
        }
        bucket.postDisplacementYalms.push(maxMove);
      }
    }

    // Status tracking: walk full event stream chronologically
    // activeAuras key: `${targetId}|${statusId}` -> { appliedAt, duration, expectedExpiry, stacks }
    const activeAuras = new Map();
    const combatantInfo = events.find((e) => e.type === "combatantinfo" && e.sourceID === playerId);
    if (combatantInfo?.auras) {
      for (const aura of combatantInfo.auras) {
        const sid = normalizeStatusId(aura.ability);
        activeAuras.set(`${playerId}|${sid}`, {
          appliedAt: combatantInfo.timestamp,
          duration: null,
          expectedExpiry: null,
          stacks: aura.stacks || 1,
        });
      }
    }

    // Also track which non-auto casts happened while each self status was active (>1000ms rem)
    const nonAutoCasts = casts.filter((c) => c.ev.abilityGameID !== 7);

    const applyTypes = new Set(["applybuff", "refreshbuff", "applybuffstack", "applydebuff", "refreshdebuff", "applydebuffstack"]);
    const removeTypes = new Set(["removebuff", "removebuffstack", "removedebuff", "removedebuffstack"]);

    // Helper: track applied casts per packet/cast to avoid party-buff >100% inflation
    const statusCastsSeen = new Map(); // `${actionId}|${statusId}|${side}` -> Set of cast indices

    // Pointer into nonAutoCasts for activeAtCastStatuses
    let castPtr = 0;
    const recordActiveStatusesUpTo = (ts) => {
      while (castPtr < nonAutoCasts.length && nonAutoCasts[castPtr].ev.timestamp <= ts) {
        const c = nonAutoCasts[castPtr].ev;
        const b = perAction.get(c.abilityGameID);
        if (b) {
          for (const [key, aura] of activeAuras.entries()) {
            const [tStr, sidStr] = key.split("|");
            if (Number(tStr) !== playerId) continue;
            const rem = aura.expectedExpiry != null ? aura.expectedExpiry - c.timestamp : Infinity;
            if (rem > 1000) {
              const sid = Number(sidStr);
              b.activeAtCastStatuses.set(sid, (b.activeAtCastStatuses.get(sid) || 0) + 1);
            }
          }
        }
        castPtr++;
      }
    };

    for (const ev of events) {
      recordActiveStatusesUpTo(ev.timestamp);

      if (ev.sourceID === playerId && applyTypes.has(ev.type)) {
        const statusId = normalizeStatusId(ev.abilityGameID);
        const ab = abilityById.get(ev.abilityGameID);
        const statusName = ab?.name || `Status#${statusId}`;
        const targetActor = ev.targetID != null && ev.targetID !== -1 ? actorById.get(ev.targetID) : null;
        const side = ev.targetID === playerId
          ? "Self"
          : targetActor?.type === "Player"
            ? "Party"
            : "Target";

        // Update activeAuras
        const auraKey = `${ev.targetID}|${statusId}`;
        const dur = typeof ev.duration === "number" ? ev.duration : null;
        activeAuras.set(auraKey, {
          appliedAt: ev.timestamp,
          duration: dur,
          expectedExpiry: dur != null ? ev.timestamp + dur : null,
          stacks: ev.stack ?? 1,
        });

        // Link to cast: primary packetID, fallback extraAbilityGameID within [-100ms, +2500ms]
        let linkedCastIdx = -1;
        if (ev.packetID != null && castByPacketId.has(ev.packetID)) {
          const matchedCast = castByPacketId.get(ev.packetID);
          linkedCastIdx = casts.indexOf(matchedCast);
        } else if (ev.extraAbilityGameID != null) {
          let bestDist = Infinity;
          for (let i = 0; i < casts.length; i++) {
            const c = casts[i].ev;
            if (c.abilityGameID !== ev.extraAbilityGameID) continue;
            const dt = ev.timestamp - c.timestamp;
            if (dt >= -100 && dt <= 2500 && Math.abs(dt) < bestDist) {
              bestDist = Math.abs(dt);
              linkedCastIdx = i;
            }
          }
        }

        if (linkedCastIdx >= 0) {
          const linkedCast = casts[linkedCastIdx].ev;
          const b = perAction.get(linkedCast.abilityGameID);
          if (b) {
            const skKey = `${statusId}|${side}`;
            let sb = b.appliedStatuses.get(skKey);
            if (!sb) {
              sb = {
                statusId,
                rawAbilityId: ev.abilityGameID,
                statusName,
                side,
                distinctCastCount: 0,
                totalApplications: 0,
                durationsMs: [],
                stacks: [],
                landingDelaysMs: [],
                eventKinds: new Set(),
              };
              b.appliedStatuses.set(skKey, sb);
            }
            sb.totalApplications++;
            if (dur != null) sb.durationsMs.push(dur);
            sb.stacks.push(ev.stack ?? 1);
            sb.landingDelaysMs.push(ev.timestamp - linkedCast.timestamp);
            sb.eventKinds.add(ev.type);

            const seenKey = `${linkedCast.abilityGameID}|${skKey}`;
            if (!statusCastsSeen.has(seenKey)) statusCastsSeen.set(seenKey, new Set());
            const castSet = statusCastsSeen.get(seenKey);
            if (!castSet.has(linkedCastIdx)) {
              castSet.add(linkedCastIdx);
              sb.distinctCastCount++;
            }
          }
        }
      } else if (ev.sourceID === playerId && ev.targetID === playerId && removeTypes.has(ev.type)) {
        const targetActor = ev.targetID != null && ev.targetID !== -1 ? actorById.get(ev.targetID) : null;
        if (targetActor?.type === "Pet") continue;

        const statusId = normalizeStatusId(ev.abilityGameID);
        const ab = abilityById.get(ev.abilityGameID);
        const statusName = ab?.name || `Status#${statusId}`;
        const auraKey = `${ev.targetID}|${statusId}`;
        const prevAura = activeAuras.get(auraKey);
        const remainingMs = prevAura?.expectedExpiry != null ? prevAura.expectedExpiry - ev.timestamp : null;

        if (ev.type === "removebuff" || ev.type === "removedebuff") {
          activeAuras.delete(auraKey);
        }

        // Filter out natural expirations (remainingMs <= 800ms)
        if (remainingMs != null && remainingMs <= 800) continue;
        // Also ignore non-player-skill generic buffs if unknown expiry
        if (KNOWN_GENERIC_BUFFS.has(statusId)) continue;

        // Attribute early removal to nearest non-auto cast within [ev.timestamp - 1200, ev.timestamp + 100]
        let bestCast = null;
        let bestScore = Infinity;
        for (const cRec of nonAutoCasts) {
          const c = cRec.ev;
          const dt = ev.timestamp - c.timestamp;
          if (dt >= -100 && dt <= 1200) {
            // Prefer casts at or just before removal
            const score = dt >= 0 ? dt : Math.abs(dt) + 500;
            if (score < bestScore) {
              bestScore = score;
              bestCast = c;
            }
          }
        }

        if (bestCast) {
          const b = perAction.get(bestCast.abilityGameID);
          if (b) {
            let rb = b.removedStatuses.get(statusId);
            if (!rb) {
              rb = {
                statusId,
                rawAbilityId: ev.abilityGameID,
                statusName,
                earlyRemoveCount: 0,
                remainingMsList: [],
                delaysFromCastMs: [],
                eventKinds: new Set(),
              };
              b.removedStatuses.set(statusId, rb);
            }
            rb.earlyRemoveCount++;
            if (remainingMs != null) rb.remainingMsList.push(remainingMs);
            rb.delaysFromCastMs.push(ev.timestamp - bestCast.timestamp);
            rb.eventKinds.add(ev.type);
          }
        }
      }
    }
    recordActiveStatusesUpTo(Infinity);

    parseSummaries.push({
      rank: bundle.rank,
      playerName: bundle.playerActor.name,
      rdps: round(bundle.rdps, 1),
      reportCode: bundle.reportCode,
      fightId: bundle.fightId,
      durationSec: round(bundle.durationMs / 1000, 1),
      totalCasts: casts.length,
      nonAutoCasts: nonAutoCasts.length,
      totalEvents: events.length,
    });
  }

  // Calibrate hitbox per target name from 3y melee casts
  const targetHitboxes = new Map();
  for (const [targetName, td] of targetDistanceSamples.entries()) {
    const sorted = [...td.melee3yCenterDists].sort((a, b) => a - b);
    const p95Center = percentile(sorted, 0.95);
    const maxCenter = sorted[sorted.length - 1];
    // Use maxCenter - 3.0 (capped sensibly at P95 if outlier, or maxCenter)
    const estCombinedHitbox = Math.max(0.5, maxCenter - 3.0);
    targetHitboxes.set(targetName, {
      targetName,
      melee3ySamples: sorted.length,
      melee3yP50Center: round(percentile(sorted, 0.5)),
      melee3yP95Center: round(p95Center),
      melee3yMaxCenter: round(maxCenter),
      estCombinedHitbox: round(estCombinedHitbox),
    });
  }

  return { parseSummaries, perAction, targetHitboxes };
}

function compareWithModel(analysis, model, gameSnapshot = null) {
  const { perAction, targetHitboxes } = analysis;
  const specById = new Map();
  for (const spec of model.actions || []) {
    specById.set(spec.actionId, spec);
    if (spec.canonicalId && !specById.has(spec.canonicalId)) specById.set(spec.canonicalId, spec);
  }
  const catalogById = new Map((model.catalog || []).map((c) => [c.canonicalId, c]));
  const statusSym = model.symbols?.statuses || {};
  const actionSym = model.symbols?.actions || {};
  const jobCode = resolveJobCode(model);
  const snapshotData = gameSnapshot?.loaded ? gameSnapshot.data : null;

  // Precompute all observed action IDs and status IDs in the FFLogs sample so
  // game-facts snapshot guardrails can identify uncast PvE AoE/low-level proc chains.
  const observedActionIds = new Set();
  const observedStatusIds = new Set();
  for (const [aid, obs] of perAction.entries()) {
    observedActionIds.add(Number(aid));
    const aliased = RUNTIME_ACTION_ALIASES.get(aid);
    if (aliased != null) observedActionIds.add(Number(aliased));
    const spec = specById.get(aliased ?? aid) || specById.get(aid);
    if (spec) {
      observedActionIds.add(Number(spec.actionId));
      if (spec.canonicalId) observedActionIds.add(Number(spec.canonicalId));
    }
    for (const s of obs.appliedStatuses.values()) observedStatusIds.add(Number(s.statusId));
    for (const r of obs.removedStatuses.values()) observedStatusIds.add(Number(r.statusId));
  }

  const protectedProcStatusMap = new Map();
  const recordProtectedStatus = (statusId, protectedActions) => {
    const sid = Number(statusId);
    if (!Number.isFinite(sid) || !protectedActions.length) return;
    const statusMeta = snapshotData?.statuses?.[String(sid)];
    if (!protectedProcStatusMap.has(sid)) {
      protectedProcStatusMap.set(sid, {
        statusId: sid,
        statusName: statusMeta?.name ?? `Status#${sid}`,
        modelSymbols: statusSym[String(sid)] || [],
        tag: "PROTECTED_BY_GAME_SNAPSHOT",
        uncastPvEActions: protectedActions,
      });
    }
  };

  const statusLabel = (id) => {
    const syms = statusSym[String(id)];
    return syms?.length ? `${id} (${syms[0]})` : String(id);
  };

  const findings = [];
  const addFinding = (severity, category, actionId, actionName, summary, details = {}) => {
    findings.push({ severity, category, actionId, actionName, summary, ...details });
  };

  const observedActionReports = [];
  const observedSpecIds = new Set();

  for (const [actionId, obs] of [...perAction.entries()].sort((a, b) => b[1].castCount - a[1].castCount)) {
    const isGeneric = GENERIC_NON_JOB_ACTIONS.has(actionId);
    const isPotion = isPotionOrItemAction(actionId, obs.sampleRawAbilityObj);
    const aliasedId = RUNTIME_ACTION_ALIASES.get(actionId) ?? actionId;
    const spec = specById.get(aliasedId) || specById.get(actionId) || (isPotion ? model.potion : null);
    const cat = catalogById.get(spec?.canonicalId || aliasedId) || catalogById.get(aliasedId);
    if (spec) observedSpecIds.add(spec.actionId);

    // Distance summary (using calibrated hitbox when available)
    const edgeDistances = [];
    const centerDistances = [];
    const byTarget = new Map();
    for (const ds of obs.distanceSamples) {
      centerDistances.push(ds.centerDist);
      const hb = targetHitboxes.get(ds.targetName);
      const edge = hb ? Math.max(0, ds.centerDist - hb.estCombinedHitbox) : null;
      if (edge != null) edgeDistances.push(edge);
      if (!byTarget.has(ds.targetName)) byTarget.set(ds.targetName, { centers: [], edges: [] });
      byTarget.get(ds.targetName).centers.push(ds.centerDist);
      if (edge != null) byTarget.get(ds.targetName).edges.push(edge);
    }
    centerDistances.sort((a, b) => a - b);
    edgeDistances.sort((a, b) => a - b);
    const dispSorted = [...obs.postDisplacementYalms].sort((a, b) => a - b);

    const appliedList = [...obs.appliedStatuses.values()].map((s) => ({
      statusId: s.statusId,
      statusName: s.statusName,
      side: s.side,
      distinctCastCount: s.distinctCastCount,
      totalApplications: s.totalApplications,
      avgTargetsPerCast: round(s.totalApplications / s.distinctCastCount, 2),
      applyRate: round(s.distinctCastCount / obs.castCount, 3),
      durationModeMs: mode(s.durationsMs),
      durationMinMs: s.durationsMs.length ? Math.min(...s.durationsMs) : null,
      durationMaxMs: s.durationsMs.length ? Math.max(...s.durationsMs) : null,
      stackMax: s.stacks.length ? Math.max(...s.stacks) : 1,
      landingDelayMedianMs: round(median(s.landingDelaysMs), 0),
      eventKinds: [...s.eventKinds],
    }));

    const removedList = [...obs.removedStatuses.values()].map((r) => {
      const activeCount = obs.activeAtCastStatuses.get(r.statusId) || 0;
      return {
        statusId: r.statusId,
        statusName: r.statusName,
        earlyRemoveCount: r.earlyRemoveCount,
        activeAtCastCount: activeCount,
        consumeRateWhenActive: activeCount > 0 ? round(r.earlyRemoveCount / activeCount, 3) : null,
        avgRemainingMs: r.remainingMsList.length ? round(r.remainingMsList.reduce((a, b) => a + b, 0) / r.remainingMsList.length, 0) : null,
        delayMedianMs: round(median(r.delaysFromCastMs), 0),
        eventKinds: [...r.eventKinds],
      };
    });

    const dmgTargetsSorted = [...obs.dmgTargetsPerCast].sort((a, b) => a - b);
    const reportRow = {
      actionId,
      abilityName: obs.abilityName,
      isGeneric,
      isPotion,
      castCount: obs.castCount,
      matchedModelActionId: spec?.actionId ?? null,
      modelRangeYalms: spec?.rangeYalms ?? null,
      modelAoeRadiusYalms: spec?.aoeRadiusYalms ?? null,
      modelCastMs: spec?.castMs ?? null,
      modelRecastMs: spec?.recastMs ?? null,
      modelCharges: spec?.charges ?? null,
      modelTargetCompatibility: cat?.targetCompatibility ?? null,
      observedCastMsMedian: round(median(obs.castDurationsMs), 0),
      observedMinIntervalMs: obs.interCastIntervalsMs.length ? Math.min(...obs.interCastIntervalsMs) : null,
      targetKinds: obs.targetKinds,
      dmgHitCasts: obs.dmgTargetsPerCast.length,
      dmgTargetsMin: dmgTargetsSorted[0] ?? null,
      dmgTargetsAvg: obs.dmgTargetsPerCast.length ? round(obs.dmgTargetsPerCast.reduce((a, b) => a + b, 0) / obs.dmgTargetsPerCast.length, 2) : null,
      dmgTargetsMax: dmgTargetsSorted[dmgTargetsSorted.length - 1] ?? null,
      critRate: obs.dmgHitTotal > 0 ? round(obs.dmgCritCount / obs.dmgHitTotal, 3) : null,
      dhRate: obs.dmgHitTotal > 0 ? round(obs.dmgDhCount / obs.dmgHitTotal, 3) : null,
      cdhRate: obs.dmgHitTotal > 0 ? round(obs.dmgCdhCount / obs.dmgHitTotal, 3) : null,
      healCastCount: obs.healCastCount,
      mpDeltasSample: obs.mpDeltas.slice(0, 5),
      centerDistP50: round(percentile(centerDistances, 0.5)),
      centerDistMax: round(centerDistances[centerDistances.length - 1]),
      estEdgeDistP50: round(percentile(edgeDistances, 0.5)),
      estEdgeDistP95: round(percentile(edgeDistances, 0.95)),
      estEdgeDistMax: round(edgeDistances[edgeDistances.length - 1]),
      postDisplacementP50: round(percentile(dispSorted, 0.5)),
      postDisplacementMax: round(dispSorted[dispSorted.length - 1]),
      appliedStatuses: appliedList,
      removedStatuses: removedList,
    };
    observedActionReports.push(reportRow);

    if (isGeneric) continue;

    if (!spec) {
      addFinding(
        isPotion ? "P1" : "P0",
        "MISSING_ACTION",
        actionId,
        obs.abilityName,
        isPotion
          ? `实战使用了药水 (${obs.abilityName}, id=${actionId}, ${obs.castCount} 次)，但 JobWorld.Potion 为 null`
          : `实战使用了技能 ${obs.abilityName} (id=${actionId}, ${obs.castCount} 次)，但模拟动作表未声明`
      );
      continue;
    }

    // 1. Applied statuses diff
    const modelApplied = spec.appliedStatuses || [];
    for (const app of appliedList) {
      if (KNOWN_GENERIC_BUFFS.has(app.statusId)) continue;
      if (app.distinctCastCount < 2 && app.applyRate < 0.2) continue; // ignore noisy accidental attribution

      const matched = modelApplied.filter((m) => m.statusId === app.statusId);
      if (matched.length === 0) {
        addFinding(
          "P1",
          "MISSING_APPLIED_STATUS",
          actionId,
          obs.abilityName,
          `实战施加了状态 ${app.statusName} (${statusLabel(app.statusId)}, side=${app.side}, dur=${app.durationModeMs}ms, 覆盖率 ${(app.applyRate * 100).toFixed(0)}%)，但 spec.AppliedStatuses 未声明`,
          { observed: app }
        );
      } else {
        const m0 = matched[0];
        if (app.durationModeMs != null && Math.abs(m0.durationMs - app.durationModeMs) > 500) {
          addFinding(
            "P1",
            "STATUS_DURATION_MISMATCH",
            actionId,
            obs.abilityName,
            `状态 ${app.statusName} (${app.statusId}) 持续时间不一致: 实战=${app.durationModeMs}ms, 模型=${m0.durationMs}ms`,
            { observedMs: app.durationModeMs, modelMs: m0.durationMs }
          );
        }
        if (app.side === "Party" && m0.side === "Self") {
          addFinding(
            "P1",
            "STATUS_SIDE_MISMATCH",
            actionId,
            obs.abilityName,
            `状态 ${app.statusName} (${app.statusId}) 实战为小队范围施加 (平均 ${app.avgTargetsPerCast} 人/次)，但模型 Side=Self 且 AppliedStatuses 无队友覆盖`
          );
        } else if (app.side === "Target" && m0.side !== "Target") {
          addFinding(
            "P1",
            "STATUS_SIDE_MISMATCH",
            actionId,
            obs.abilityName,
            `状态 ${app.statusName} (${app.statusId}) 实战挂载在敌方目标上，但模型 Side=${m0.side}`
          );
        }
      }
    }

    for (const m of modelApplied) {
      if (obs.castCount >= 3 && !appliedList.some((a) => a.statusId === m.statusId)) {
        const protectedActions = getProtectedProcActionsForStatus(m.statusId, jobCode, observedActionIds, snapshotData);
        if (protectedActions.length > 0) {
          recordProtectedStatus(m.statusId, protectedActions);
          const actList = protectedActions.map((a) => `${a.name}(${a.actionId}${a.level ? `,Lv${a.level}` : ""})`).join(", ");
          addFinding(
            "INFO",
            "PROTECTED_BY_GAME_SNAPSHOT",
            actionId,
            obs.abilityName,
            `[PROTECTED_BY_GAME_SNAPSHOT] 模型声明施加状态 ${statusLabel(m.statusId)} 在本次 FFLogs 样本中未观测到，但它是未施放 PvE 技能 [${actList}] 的权威 ActionProcStatus，严禁删除或替换`,
            { originalCategory: "EXTRA_APPLIED_STATUS", statusId: m.statusId, protectedByGameSnapshot: true, protectedActions }
          );
        } else {
          addFinding(
            "P2",
            "EXTRA_APPLIED_STATUS",
            actionId,
            obs.abilityName,
            `模型声明施加状态 ${statusLabel(m.statusId)} (dur=${m.durationMs}ms)，但实战 ${obs.castCount} 次施法中未观测到`
          );
        }
      }
    }

    // 2. Removed / Consumed statuses diff
    const modelConsumedSet = new Set(spec.consumedStatuses || []);
    if (spec.consumedStatusStack) modelConsumedSet.add(spec.consumedStatusStack);
    if (spec.instantCastStatus) modelConsumedSet.add(spec.instantCastStatus);
    if (spec.freeResourceStatus) modelConsumedSet.add(spec.freeResourceStatus);

    for (const rem of removedList) {
      // Only flag high-confidence removals (>=2 occurrences or >=50% consumeRateWhenActive)
      if (rem.earlyRemoveCount < 2 && (rem.consumeRateWhenActive ?? 0) < 0.5) continue;
      if (!modelConsumedSet.has(rem.statusId)) {
        const isNoise = NON_ACTION_CONSUMED_STATUS_NOISE.has(rem.statusId);
        addFinding(
          isNoise ? "P2" : (model.hasSimulationHooks ? "P1" : "P0"),
          "MISSING_CONSUMED_STATUS",
          actionId,
          obs.abilityName,
          `实战提前消耗/移除了状态 ${rem.statusName} (${statusLabel(rem.statusId)}) ${rem.earlyRemoveCount} 次` +
            (rem.consumeRateWhenActive != null ? ` (在身时消耗率 ${(rem.consumeRateWhenActive * 100).toFixed(0)}%)` : "") +
            `，模型 ConsumedStatuses 未声明` +
            (model.hasSimulationHooks ? `（需核查 ${model.simulationHooksType} 钩子）` : ""),
          { checkHooks: model.hasSimulationHooks, observed: rem }
        );
      }
    }

    for (const cid of modelConsumedSet) {
      if (obs.castCount >= 3 && !removedList.some((r) => r.statusId === cid)) {
        // Distinguish: maybe the status was never active at cast time (like LifeSurge on an unused GCD or Swiftcast)
        const activeCnt = obs.activeAtCastStatuses.get(cid) || 0;
        if (activeCnt >= 2) {
          const protectedActions = getProtectedProcActionsForStatus(cid, jobCode, observedActionIds, snapshotData);
          if (protectedActions.length > 0) {
            recordProtectedStatus(cid, protectedActions);
            const actList = protectedActions.map((a) => `${a.name}(${a.actionId}${a.level ? `,Lv${a.level}` : ""})`).join(", ");
            addFinding(
              "INFO",
              "PROTECTED_BY_GAME_SNAPSHOT",
              actionId,
              obs.abilityName,
              `[PROTECTED_BY_GAME_SNAPSHOT] 模型声明消耗状态 ${statusLabel(cid)} 在本次样本中未观测到提前移除，但它是未施放 PvE 技能 [${actList}] 的权威 ActionProcStatus，严禁删除或替换`,
              { originalCategory: "UNOBSERVED_CONSUMED_STATUS", statusId: cid, protectedByGameSnapshot: true, protectedActions }
            );
          } else {
            addFinding(
              "P2",
              "UNOBSERVED_CONSUMED_STATUS",
              actionId,
              obs.abilityName,
              `模型声明消耗状态 ${statusLabel(cid)}，实战中有 ${activeCnt} 次在持有该状态时施放了此技能但未观测到提前移除`
            );
          }
        }
      }
    }

    // 3. Target & AoE diff
    if (cat) {
      const tc = cat.targetCompatibility;
      if (tc === "Self" && (obs.targetKinds.hostile > 0 || obs.targetKinds.friendly > 0)) {
        addFinding(
          "P1",
          "TARGET_COMPATIBILITY_MISMATCH",
          actionId,
          obs.abilityName,
          `Catalog TargetCompatibility=Self，但实战对敌/友目标施放 (hostile=${obs.targetKinds.hostile}, friendly=${obs.targetKinds.friendly})`
        );
      } else if (tc === "Hostile" && obs.targetKinds.self > 0 && obs.targetKinds.hostile === 0) {
        addFinding(
          "P1",
          "TARGET_COMPATIBILITY_MISMATCH",
          actionId,
          obs.abilityName,
          `Catalog TargetCompatibility=Hostile，但实战仅对自身施放 (${obs.targetKinds.self} 次)`
        );
      }
    }

    if (reportRow.dmgTargetsMax != null) {
      if (reportRow.dmgTargetsMax > 1 && spec.aoeRadiusYalms <= 0) {
        addFinding(
          "P1",
          "AOE_MISMATCH",
          actionId,
          obs.abilityName,
          `实战命中多目标 (最多 ${reportRow.dmgTargetsMax} 个, 平均 ${reportRow.dmgTargetsAvg})，但模型 aoeRadiusYalms=0`
        );
      } else if (reportRow.dmgTargetsMax === 1 && spec.aoeRadiusYalms > 0 && obs.dmgTargetsPerCast.length >= 5) {
        // Note: in a 2-target fight like M10S, if boss hitbox/distance separates them sometimes it's 1 target; only info/note
        addFinding(
          "P2",
          "AOE_SINGLE_TARGET_IN_SAMPLE",
          actionId,
          obs.abilityName,
          `模型声明 AoE (半径 ${spec.aoeRadiusYalms}y)，但当前样本 ${obs.dmgTargetsPerCast.length} 次命中均只打中 1 个目标（需确认是否为距离超出溅射半径）`
        );
      }
    }

    // 4. Distance & Displacement diff
    if (edgeDistances.length >= 3) {
      const edgeMax = edgeDistances[edgeDistances.length - 1];
      const edgeP95 = percentile(edgeDistances, 0.95);
      if (edgeMax > spec.rangeYalms + 0.8) {
        addFinding(
          "P1",
          "RANGE_UNDERESTIMATED",
          actionId,
          obs.abilityName,
          `实战估算目标圈外距离超限: max=${round(edgeMax)}y, P95=${round(edgeP95)}y > 模型 rangeYalms=${spec.rangeYalms}y`
        );
      } else if (spec.rangeYalms >= 15 && edgeMax <= 3.6 && obs.distanceSamples.length >= 10) {
        addFinding(
          "P2",
          "RANGE_SUSPECT_OVERESTIMATED",
          actionId,
          obs.abilityName,
          `模型声明射程 ${spec.rangeYalms}y，但实战 ${obs.distanceSamples.length} 次施法最大目标圈外距离仅 ${round(edgeMax)}y (P95=${round(edgeP95)}y)，可能为样本近战站位或近战 3y 技能误标远程`
        );
      }
    }

    const dispP50 = percentile(dispSorted, 0.5);
    const dispMax = dispSorted[dispSorted.length - 1];
    if (dispP50 != null && dispP50 >= 5.0 && obs.castCount >= 3) {
      addFinding(
        "P2",
        "UNMODELED_DISPLACEMENT",
        actionId,
        obs.abilityName,
        `施放后玩家中位位移 ${round(dispP50)}y (最大 ${round(dispMax)}y)，模拟世界未建模位移效果`
      );
    }

    // 5. Timing / Heal / Crit-DH
    if (obs.castDurationsMs.length >= 3) {
      const obsCastMed = median(obs.castDurationsMs);
      if (Math.abs(obsCastMed - spec.castMs) > 350) {
        addFinding(
          "P1",
          "TIMING_OR_CAST_MISMATCH",
          actionId,
          obs.abilityName,
          `咏唱时长差异: 实战中位 ${round(obsCastMed, 0)}ms, 模型 castMs=${spec.castMs}ms`
        );
      }
    } else if (obs.castDurationsMs.length === 0 && spec.castMs > 0 && obs.castCount >= 3) {
      addFinding(
        "P1",
        "TIMING_OR_CAST_MISMATCH",
        actionId,
        obs.abilityName,
        `模型声明读条 castMs=${spec.castMs}ms，但实战 ${obs.castCount} 次均为瞬发（无 begincast）`
      );
    }

    if (obs.healCastCount >= 2) {
      addFinding(
        "P2",
        "HEAL_OR_MP_UNMODELED",
        actionId,
        obs.abilityName,
        `实战产生 ${obs.healCastCount} 次治疗事件 (avg targets=${round(obs.healTargetsPerCast.reduce((a, b) => a + b, 0) / obs.healTargetsPerCast.length, 1)})，模拟世界未建模治疗量`
      );
    }

    if (obs.dmgHitTotal >= 5) {
      const cr = obs.dmgCritCount / obs.dmgHitTotal;
      const dhr = obs.dmgDhCount / obs.dmgHitTotal;
      if (cr === 1.0 && dhr === 1.0 && !spec.guaranteedCriticalDirectHit && !spec.guaranteedCriticalDirectHitStatus) {
        addFinding(
          "P1",
          "GUARANTEED_CRIT_DH_CHECK",
          actionId,
          obs.abilityName,
          `实战 ${obs.dmgHitTotal} 次命中 100% 暴击且 100% 直击，但模型未声明 GuaranteedCriticalDirectHit`
        );
      }
    }
  }

  // Cross-check all job-defined status IDs (including unobserved AoE/low-level proc statuses)
  // against config/game-facts-snapshot.json so single-target/max-level parses never trick authors
  // into deleting or replacing valid PvE ActionProcStatus IDs.
  if (snapshotData) {
    const modelDeclaredStatusIds = new Set();
    for (const sid of Object.keys(statusSym)) {
      const n = Number(sid);
      if (Number.isFinite(n) && n > 0) modelDeclaredStatusIds.add(n);
    }
    for (const act of model.actions || []) {
      for (const app of act.appliedStatuses || []) modelDeclaredStatusIds.add(Number(app.statusId));
      for (const cid of act.consumedStatuses || []) modelDeclaredStatusIds.add(Number(cid));
      if (act.consumedStatusStack) modelDeclaredStatusIds.add(Number(act.consumedStatusStack));
      if (act.instantCastStatus) modelDeclaredStatusIds.add(Number(act.instantCastStatus));
      if (act.freeResourceStatus) modelDeclaredStatusIds.add(Number(act.freeResourceStatus));
    }
    for (const sid of Object.keys(snapshotData.procStatusToActions || {})) {
      const n = Number(sid);
      if (Number.isFinite(n) && n > 0) modelDeclaredStatusIds.add(n);
    }

    for (const sid of [...modelDeclaredStatusIds].sort((a, b) => a - b)) {
      if (observedStatusIds.has(sid)) continue;
      const protectedActions = getProtectedProcActionsForStatus(sid, jobCode, observedActionIds, snapshotData);
      if (protectedActions.length > 0) {
        recordProtectedStatus(sid, protectedActions);
      }
    }
  }

  const protectedProcStatuses = [...protectedProcStatusMap.values()].sort((a, b) => a.statusId - b.statusId);
  const gameFactsSnapshotSummary = {
    loaded: Boolean(gameSnapshot?.loaded),
    path: gameSnapshot?.path ?? DEFAULT_GAME_SNAPSHOT_PATH,
    schemaVersion: gameSnapshot?.schemaVersion ?? null,
    reason: gameSnapshot?.reason ?? null,
    protectedProcStatusCount: protectedProcStatuses.length,
    protectedProcStatuses,
    reminder: gameSnapshot?.loaded
      ? `已加载 ${gameSnapshot.path}：共保护 ${protectedProcStatuses.length} 个未在本次 FFLogs 样本中出现的 PvE ActionProcStatus（如 AoE / 低级同步技能触发状态），切勿因样本未观测而误删或替换。`
      : `未加载 ${gameSnapshot?.path ?? DEFAULT_GAME_SNAPSHOT_PATH}（${gameSnapshot?.reason ?? "not_loaded"}）：无法自动校验未观测状态是否属于 AoE/低级同步技能的 PvE ActionProcStatus，切勿仅凭 FFLogs 未观测就删除或替换状态 ID。`,
  };

  const unexercisedModelActions = (model.actions || [])
    .filter((a) => !observedSpecIds.has(a.actionId))
    .map((a) => {
      const snapAct = snapshotData?.actions?.[String(a.actionId)] || snapshotData?.actions?.[String(a.canonicalId)];
      return {
        actionId: a.actionId,
        canonicalId: a.canonicalId,
        kind: a.kind,
        rangeYalms: a.rangeYalms,
        symbol: (actionSym[String(a.actionId)] || actionSym[String(a.canonicalId)] || [])[0] || `Action#${a.actionId}`,
        procStatusId: snapAct?.procStatusId ?? null,
      };
    });

  return {
    findings,
    observedActionReports,
    unexercisedModelActions,
    gameFactsSnapshot: gameFactsSnapshotSummary,
  };
}

function renderMarkdown(opts, model, encounterName, analysis, diff) {
  const lines = [];
  const snap = diff.gameFactsSnapshot;
  lines.push(`# ${model.job} (${model.id}) FFLogs 模拟一致性排查报告`);
  lines.push("");
  lines.push(`- **副本**: Encounter ${opts.encounter} (${encounterName}) | **区服**: \`${opts.realm}\` | **等级**: ${opts.level}`);
  lines.push(`- **模型信息**: \`${model.factsHash.slice(0, 12)}...\` | \`actions=${model.actions.length}\` | \`hasSimulationHooks=${model.hasSimulationHooks} (${model.simulationHooksType || "none"})\` | \`potion=${model.potion ? model.potion.actionId : "null"}\``);
  lines.push(`- **游戏事实快照**: \`${snap.path}\` (${snap.loaded ? `已加载, schemaVersion=${snap.schemaVersion ?? "?"}` : `未加载: ${snap.reason ?? "missing"}`}) | **受保护未观测 ActionProcStatus**: ${snap.protectedProcStatusCount} 个`);
  lines.push(`- **防误删提示**: ${snap.reminder}`);
  lines.push("");
  lines.push("## 1. 采样样本");
  lines.push("");
  lines.push("| Rank | 玩家 | rDPS | Report:Fight | 时长(s) | 总Cast | 非平ACast | 事件数 |");
  lines.push("|---:|---|---:|---|---:|---:|---:|---:|");
  for (const p of analysis.parseSummaries) {
    lines.push(`| ${p.rank} | ${p.playerName} | ${p.rdps} | \`${p.reportCode}:${p.fightId}\` | ${p.durationSec} | ${p.totalCasts} | ${p.nonAutoCasts} | ${p.totalEvents} |`);
  }
  lines.push("");

  lines.push("## 2. 目标圈校准（基于 3y 近战技能）");
  lines.push("");
  lines.push("| 目标名 | 3y样本数 | P50中心距(y) | P95中心距(y) | Max中心距(y) | 估算玩家+目标半径(y) |");
  lines.push("|---|---:|---:|---:|---:|---:|");
  for (const hb of analysis.targetHitboxes.values()) {
    lines.push(`| ${hb.targetName} | ${hb.melee3ySamples} | ${hb.melee3yP50Center} | ${hb.melee3yP95Center} | ${hb.melee3yMaxCenter} | ${hb.estCombinedHitbox} |`);
  }
  lines.push("");

  lines.push(`## 3. 自动比对发现 (${diff.findings.length} 条)`);
  lines.push("");
  lines.push("| 级别 | 类别 | 技能 | 说明 |");
  lines.push("|---|---|---|---|");
  for (const f of diff.findings) {
    lines.push(`| ${f.severity} | \`${f.category}\` | ${f.actionName} (${f.actionId}) | ${f.summary} |`);
  }
  lines.push("");

  lines.push("## 4. 实战技能观测全表（非平A/通用）");
  lines.push("");
  lines.push("| 技能 (ID) | 次数 | 目标分布 | 命中目标(min/avg/max) | 估算圈外距(P50/Max) | 声明射程 | 施法后位移(P50/Max) | 暴击/直击 | 施加状态 | 移除状态 |");
  lines.push("|---|---:|---|---|---|---|---|---|---|---|");
  for (const r of diff.observedActionReports.filter((x) => !x.isGeneric)) {
    const tStr = `H:${r.targetKinds.hostile}/S:${r.targetKinds.self}/F:${r.targetKinds.friendly}` +
      (r.targetKinds.multiAoe ? `/M:${r.targetKinds.multiAoe}` : "") +
      (r.targetKinds.selfAura ? `/A:${r.targetKinds.selfAura}` : "");
    const hitStr = r.dmgTargetsMax != null ? `${r.dmgTargetsMin}/${r.dmgTargetsAvg}/${r.dmgTargetsMax}` : "-";
    const distStr = r.estEdgeDistMax != null ? `${r.estEdgeDistP50}/${r.estEdgeDistMax}` : (r.centerDistMax != null ? `c:${r.centerDistP50}/${r.centerDistMax}` : "-");
    const dispStr = r.postDisplacementMax != null ? `${r.postDisplacementP50}/${r.postDisplacementMax}` : "-";
    const critStr = r.critRate != null ? `${(r.critRate * 100).toFixed(0)}%/${(r.dhRate * 100).toFixed(0)}%` : "-";
    const appStr = r.appliedStatuses.map((a) => `${a.statusName}(${a.statusId},${a.side},${a.durationModeMs ?? "?"}ms,${(a.applyRate * 100).toFixed(0)}%)`).join("; ") || "-";
    const remStr = r.removedStatuses.map((x) => `${x.statusName}(${x.statusId},n=${x.earlyRemoveCount})`).join("; ") || "-";
    lines.push(`| ${r.abilityName} (${r.actionId}) | ${r.castCount} | ${tStr} | ${hitStr} | ${distStr} | ${r.modelRangeYalms ?? "N/A"} | ${dispStr} | ${critStr} | ${appStr} | ${remStr} |`);
  }
  lines.push("");

  lines.push(`## 5. 模型中本次未触发的技能 (${diff.unexercisedModelActions.length} 个)`);
  lines.push("");
  for (const u of diff.unexercisedModelActions) {
    const procNote = u.procStatusId ? `, procStatusId=${u.procStatusId}` : "";
    lines.push(`- \`${u.symbol}\` (id=${u.actionId}, kind=${u.kind}, range=${u.rangeYalms}y${procNote})`);
  }
  lines.push("");

  lines.push(`## 6. 游戏事实快照保护清单 — PROTECTED_BY_GAME_SNAPSHOT (${snap.protectedProcStatusCount} 个)`);
  lines.push("");
  lines.push(`> ${snap.reminder}`);
  lines.push("");
  if (snap.protectedProcStatuses.length > 0) {
    lines.push("| 标签 | 状态 ID | 状态名 | 模型符号 | 依赖此状态的未施放 PvE 技能 |");
    lines.push("|---|---:|---|---|---|");
    for (const p of snap.protectedProcStatuses) {
      const syms = p.modelSymbols.length ? p.modelSymbols.join(", ") : "-";
      const acts = p.uncastPvEActions
        .map((a) => `${a.name} (${a.actionId}${a.level ? `, Lv${a.level}` : ""}${a.effectRange ? `, r=${a.effectRange}y` : ""})`)
        .join("; ");
      lines.push(`| \`${p.tag}\` | ${p.statusId} | ${p.statusName} | ${syms} | ${acts} |`);
    }
    lines.push("");
  }
  return lines.join("\n");
}

async function auditSingleJob(jobName, opts, gameSnapshot) {
  const model = dumpJobModel(jobName, opts.level);
  const specName = model.job;
  const outDir = opts.outDir && !opts.batch && !opts.allStandard
    ? opts.outDir
    : path.join(opts.cacheDir, `${specName.toLowerCase()}-enc${opts.encounter}`);
  fs.mkdirSync(outDir, { recursive: true });

  console.error(`[audit] Loaded model for ${model.job} (${model.actions.length} actions, hooks=${model.hasSimulationHooks})`);
  const { encounterName, bundles } = await fetchOrLoadTopParses(opts, specName);
  console.error(`[audit] Loaded ${bundles.length} FFLogs parses for ${model.job} enc=${opts.encounter} (${encounterName})`);

  const analysis = analyzeBundles(bundles, model);
  const diff = compareWithModel(analysis, model, gameSnapshot);

  const reportJson = {
    generatedAt: new Date().toISOString(),
    job: model.job,
    encounterId: opts.encounter,
    encounterName,
    realm: opts.realm,
    level: opts.level,
    gameFactsSnapshot: diff.gameFactsSnapshot,
    modelSummary: {
      id: model.id,
      factsHash: model.factsHash,
      hasSimulationHooks: model.hasSimulationHooks,
      simulationHooksType: model.simulationHooksType,
      potionActionId: model.potion?.actionId ?? null,
      actionCount: model.actions.length,
    },
    parses: analysis.parseSummaries,
    targetHitboxes: [...analysis.targetHitboxes.values()],
    findings: diff.findings,
    observedActions: diff.observedActionReports,
    unexercisedModelActions: diff.unexercisedModelActions,
  };

  const jsonPath = path.join(outDir, "audit-report.json");
  const mdPath = path.join(outDir, "audit-report.md");
  fs.writeFileSync(jsonPath, JSON.stringify(reportJson, null, 2));
  fs.writeFileSync(mdPath, renderMarkdown(opts, model, encounterName, analysis, diff));

  const p0 = diff.findings.filter((f) => f.severity === "P0").length;
  const p1 = diff.findings.filter((f) => f.severity === "P1").length;
  const p2 = diff.findings.filter((f) => f.severity === "P2").length;
  const protectedCount = diff.gameFactsSnapshot.protectedProcStatusCount;
  console.log(`[${model.job}] findings=${diff.findings.length} (P0=${p0}, P1=${p1}, P2=${p2}, protectedProcStatuses=${protectedCount}) -> ${mdPath}`);
  return { job: model.job, p0, p1, p2, protectedProcStatuses: protectedCount, total: diff.findings.length, mdPath, jsonPath };
}

async function main() {
  const opts = parseArgs(process.argv.slice(2));
  const gameSnapshot = loadGameFactsSnapshot(opts.gameSnapshot);
  if (gameSnapshot.loaded) {
    console.error(`[audit] Loaded game facts snapshot: ${gameSnapshot.path} (schemaVersion=${gameSnapshot.schemaVersion})`);
  } else {
    console.error(`[audit] Game facts snapshot not loaded (${gameSnapshot.path}: ${gameSnapshot.reason}); proceeding without snapshot protection.`);
  }
  const jobList = opts.allStandard
    ? STANDARD_JOBS
    : opts.batch
      ? opts.batch.split(",").map((s) => s.trim()).filter(Boolean)
      : [opts.job];

  if (jobList.length === 1) {
    await auditSingleJob(jobList[0], opts, gameSnapshot);
    return;
  }

  const results = [];
  const errors = [];
  let nextIdx = 0;
  const workerCount = Math.min(opts.concurrency, jobList.length);
  await Promise.all(
    Array.from({ length: workerCount }, async () => {
      while (nextIdx < jobList.length) {
        const idx = nextIdx++;
        const j = jobList[idx];
        try {
          const r = await auditSingleJob(j, opts, gameSnapshot);
          results.push(r);
        } catch (err) {
          console.error(`[${j}] ERROR: ${err.message || err}`);
          errors.push({ job: j, error: err.message || String(err) });
        }
      }
    })
  );

  const summaryPath = path.join(opts.cacheDir, `batch-enc${opts.encounter}-summary.json`);
  fs.writeFileSync(summaryPath, JSON.stringify({ encounter: opts.encounter, realm: opts.realm, results, errors }, null, 2));
  console.log(`Batch complete: ok=${results.length}, errors=${errors.length} -> ${summaryPath}`);
  if (errors.length > 0) process.exit(1);
}

main().catch((err) => {
  console.error("[audit] Fatal:", err.stack || err.message || err);
  process.exit(1);
});
