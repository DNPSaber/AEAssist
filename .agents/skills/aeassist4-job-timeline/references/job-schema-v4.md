# AEAssist4 Job Timeline Schema v4 Reference

In schema v4, a `.job.json` document is a minimal manifest that binds an `acrId` and an encounter (`encounterId` + `encounterHash`) to one or more phase-scoped C# scripts (`scripts[]`) implementing `AEAssist4.CombatRoutine.Contracts.ITimelineJobScript`.

## Top-Level Whitelist (`TimelineDocumentValidator`)

| Field | Required | Description |
|---|---|---|
| `schemaVersion` | Yes | Must be `4` |
| `kind` | Recommended | `"job"` |
| `id` | Recommended | Document identifier (e.g. `"ai.bard-uwu"`) |
| `title` | Optional | Display title (canonical fallback) |
| `titleI18n` | Optional | Localized title map `{ "zh-CN": "...", "en": "..." }` (non-empty string keys/values) |
| `territoryId` | Optional | Duty territory ID (`uint`) used for repository layout & fallback pairing |
| `acrId` | Yes | Target rotation ID (e.g. `"ai.bard"`, `"ai.mch"`, `"ai.pct"`, `"ai.war"`, `"ai.whm"`) |
| `encounterId` | Recommended | Paired `.encounter.json` ID |
| `encounterHash` | Recommended | 16-hex-char `TimelineScheduleHash` of the paired encounter schedule |
| `scripts` | Optional | Array of unique relative `.cs` script file paths inside the job timeline directory (no `..` traversal) |
| `evidence` | Optional | Provenance entries |
| `unresolved` | Optional | Open items / uncovered mechanics |

> Legacy JSON fields (`burstPlan`, `mitigationPlan`, `rules`, `variables`, `root`, `jobResponse`) are **not** allowed in schema v4 `.job.json` manifests; `TimelineDocumentValidator` enforces the whitelist above.

## Minimal `.job.json` Example

```json
{
  "schemaVersion": 4,
  "kind": "job",
  "acrId": "ai.bard",
  "id": "ai.bard-uwu",
  "title": "Bard 究极神兵绝境战",
  "titleI18n": {
    "zh-CN": "究极神兵绝境战 · 吟游诗人 (ai.bard)",
    "en": "The Weapon's Refrain (Ultimate) · Bard (ai.bard)"
  },
  "territoryId": 777,
  "encounterId": "uwu",
  "encounterHash": "8b3e3fb3fcc1aa86",
  "scripts": [
    "scripts/P01_P1.cs",
    "scripts/P02_P2.cs"
  ]
}
```

## C# Script Contract (`ITimelineJobScript`)

Each file in `scripts[]` declares one or more `public class <Name> : ITimelineJobScript` (non-abstract, non-generic) types with a public parameterless constructor:

```csharp
using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts;

public class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");
        plan.AllowBurstWindow("p1", 5_000, 25_000);
        plan.OnMechanic("p1", 11074, occurrence: 1, TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("寒风之歌 (Raidwide/Lethal)", "P1 Mistral Song (Magical Raidwide / Lethal) - Troubadour")
            .UseCommand("mit.party.troubadour");
    }
}
```

At load/validation time, `TimelineScriptCompiler` compiles the scripts into a collectible `AssemblyLoadContext`, and `TimelineScriptPlanExtractor` deterministically extracts a `TimelineCompiledJobPlan` (`DeclaredPhases`, `Flags`, `Ints`, `Options`, `PhaseBurstWindows`, `Watches`, `StaticMetadata`). Both `ITimelineWatchBuilder` and `ITimelineEncounterSensorBuilder` support single-string `.Note(text)` as well as bilingual `.Note(zhCn, en)` (which populates `NoteI18n` for multi-language Studio/HTML display without affecting runtime behavior).

### `ITimelineJobPlan` & `ITimelineJobContext` Capabilities

- **Options**: `plan.DeclareOption(key, label, defaultValue, params allowedValues)` / `DeclareOption(key, label, description, defaultValue, allowedValues)` (up to 32 options, 16 values each; validated by `TLPL015`, read via `ctx.GetOption(key)` / `ctx.GetOptionEquals(key, value)` validated by `TLPL016`).
- **Pre-pull & Status Removal Watches**: `plan.OnCountdown(remainingMs, windowMs = 500)`, `plan.OnPullInit()`, `plan.OnStatusRemoved(statusId, scope = Player)` / `plan.OnStatusRemoved(phaseId, statusId, scope = Player)` (validated by `TLPL013`).
- **Command Retry**: `.UseCommand(...).RetryUntilWindowEnd()` retries throttled dispatches if initially rejected (e.g. cooldown about to finish) until accepted or the watch window ends (at most once).
- **Framework Mutations & Host Commands**: `"burst.on"` / `"burst.off"`, `"interrupt.on"` / `"interrupt.off"`, `"aoe.on"` / `"aoe.off"`, and `FrameworkHostCommands` (`"host.sprint"`, `"host.potion"`, `"host.face.away"`) are built-in to the L3/L4/runtime whitelist.
- **TargetSelector, Guidance & Native Notify (`ITimelineJobContext`)**: `SuspendAutoTarget(phaseBound = true)`, `ResumeAutoTarget()`, `SetTargetSelectorPriority(TimelineTargetPriority, phaseBound = true)`, `SetTargetSwitchPolicy(...)`, `RequestTarget(entityObjectId, ttlMs = 1500)`, `FaceAway(durationMs)` / `StopFaceAway()`, turret/mobility/TrueNorth guidance (`SetTurretPrePosition`, `SetTurretHoldPolicy`, `GrantMobilityLease`, `RevokeMobilityLease`, `SetPreferredAmAllies`, `ReserveTrueNorth`, `PlanTrueNorthWindow`, `SetTrueNorthPolicy`), and `Notify(message, TimelineNotifyKind.Toast | Warning)`.
- **Frame Query Helpers (`TimelineFrameQuery`)**: `GetPlayerStatusRemainingMs(statusId)`, `GetEntityStatusRemainingMs(objectId, statusId)`, `TryFindEnemyByDataId(dataId, out EntitySnapshot)`, and `GetEnemyHpPercent(objectId)` (in addition to `HasPlayerStatus`, `HasPartyStatus`, `HasBossStatus`, `HasTargetableEnemy`, `IsPartyPosition`, `IsPartyPositionIn`, `CountInjuredParty`).

## `JobPlanProjection` Schema (`parse-job` Output)

`AEAssist4.Timeline.Validator parse-job --encounter <enc> --job <job>` outputs `{ ok, projection, diagnostics }`:

- `projection.schemaVersion`: `1`
- `projection.encounterId`, `projection.encounterHash`, `projection.acrId`
- `projection.scripts[]`: `{ relativePath, scriptClassName, declaredPhases[] }`
- `projection.flags[]`: `{ name, defaultValue, sourceSpan }`
- `projection.ints[]`: `{ name, defaultValue, sourceSpan }`
- `projection.options[]`: `{ key, label, defaultValue, allowedValues[], sourceSpan, description? }`
- `projection.burstWindows[]`: `{ phaseId, startMs, endMs, nominalStartMs, nominalEndMs, mode, sourceSpan }`
- `projection.mechanicWatches[]`: `{ index, phaseId, eventId, eventName, actionId, kind, damageType, severity, skippable, anchor, leadMs, eventOffsetMs, eventImpactMs, triggerOffsetMs, windowMs, nominalPlotMs, note, actionKind, isConditional, directCommand, directCommandArgs, confirmActionKey, confirmTimeoutMs, confirmPhaseBound, mutationKey, hotkeyKey, holdBurstMaxDurationMs, holdBurstPhaseBound, handlerMethodName, extractedCommands, extractedMutations, extractedHotkeys, cooldownMs, displayName, sourceSpan, handlerMethodSpan, retryUntilWindowEnd? }`
- `projection.reactiveWatches[]`: `{ index, kind, phaseId, offsetMs, windowMs, triggerSummary, note, actionKind, isConditional, directCommand, handlerMethodName, extractedCommands, extractedMutations, extractedHotkeys, cooldownMs, sourceSpan, handlerMethodSpan, triggerParams?, retryUntilWindowEnd? }` (covers `PhaseEnter`, `PhaseTime`, `Countdown`, `PullInit`, `StatusApplied`, `StatusRemoved`, `BossCast`, `CombatEvent`, `PhaseFrame`)
- `projection.uncoveredEvents[]`: `{ eventId, phaseId, name, offsetMs, impactAtMs, kind, severity, damageType }`
- `diagnostics[]`: `{ level, severity, code, message, location }` (where `location` preserves `"scripts/Foo.cs:15"`).
