# AEAssist4 `ITimelineJobScript` C# API Cheatsheet

In schema v4, `.job.json` attaches C# scripts via `"scripts": [ "scripts/P01_P1.cs", ... ]` (relative `.cs` paths inside the job timeline directory; `..` traversal is rejected). Each script implements `AEAssist4.CombatRoutine.Contracts.ITimelineJobScript`.

## 1. Contract & Shape Rules

- **Entry class (`TLSC007` / `TLSC008`)**: at least one `public`, non-abstract, non-generic class implementing `ITimelineJobScript` with a `public` parameterless constructor.
- **Static analyzability (`TLSC*` shape gate)**:
  - `Configure(ITimelineJobPlan plan)` must be flat registration statements (`plan.Phases(...)`, `plan.DeclareFlag(...)`, `plan.DeclareInt(...)`, `plan.AllowBurstWindow(...)`, `plan.HoldBurstWindow(...)`, `plan.OnMechanic(...)...`, `plan.OnPhaseEnter(...)...`, etc.).
  - **Zero lambdas / anonymous methods / local closures**: pass named `private static` method groups to `.Run(Handler)` and `.Poll(Handler)` so the extractor and L3 validator can resolve `HandlerMethodSpan` and statically extract `HandlerEffects`.
- **Available references & capabilities (unrestricted)**: full .NET BCL (`TRUSTED_PLATFORM_ASSEMBLIES`), `AEAssist4.CombatRoutine.Contracts`, `AEAssist4.Jobs`, and all loaded host/plugin/game assemblies; `unsafe`, pointers, `async`, reflection, IO, networking, threads, and interop are all allowed without compile-time API or language feature restrictions.
- **Runtime circuit breaker & L4 gate**: zero exceptions, `< 0.2ms` average frame time across 200 synthetic frames (`5` consecutive frames `> 1.0ms` or `3` consecutive callback exceptions trip the script), and clean collectible `AssemblyLoadContext` unloadability.

---

## 2. `ITimelineJobPlan` Registration Surface

```csharp
public interface ITimelineJobPlan
{
    ITimelineJobPlan Phases(params string[] phaseIds); // e.g. "p1", "p2", or "*" / "global"
    ITimelineJobPlan DeclareFlag(string name, bool defaultValue = false);
    ITimelineJobPlan DeclareInt(string name, long defaultValue = 0);
    ITimelineJobPlan DeclareOption(string key, string label, string defaultValue, params string[] allowedValues);
    ITimelineJobPlan DeclareOption(string key, string label, string description, string defaultValue, string[] allowedValues);
    ITimelineJobPlan AllowBurstWindow(string phaseId, long startMs, long endMs);
    ITimelineJobPlan HoldBurstWindow(string phaseId, long startMs, long endMs);

    // Mechanic watches (resolved against encounter schedule)
    ITimelineWatchBuilder OnMechanic(string eventId, TimelineAnchor anchor = TimelineAnchor.Start, long leadMs = 0, long windowMs = 2000);
    ITimelineWatchBuilder OnMechanic(string phaseId, string eventId, TimelineAnchor anchor = TimelineAnchor.Start, long leadMs = 0, long windowMs = 2000);
    ITimelineWatchBuilder OnMechanic(string phaseId, uint actionId, int occurrence = 1, TimelineAnchor anchor = TimelineAnchor.Start, long leadMs = 0, long windowMs = 2000);

    // Reactive watches
    ITimelineWatchBuilder OnPhaseEnter(string phaseId);
    ITimelineWatchBuilder AtPhaseTime(string phaseId, long offsetMs, long windowMs = 2000);
    ITimelineWatchBuilder OnCountdown(long remainingMs, long windowMs = 500);
    ITimelineWatchBuilder OnPullInit();
    ITimelineWatchBuilder OnStatusApplied(string phaseId, uint statusId, TimelineStatusScope scope = TimelineStatusScope.Player, int minStacks = 1, long minRemainingMs = 0);
    ITimelineWatchBuilder OnStatusRemoved(uint statusId, TimelineStatusScope scope = TimelineStatusScope.Player);
    ITimelineWatchBuilder OnStatusRemoved(string phaseId, uint statusId, TimelineStatusScope scope = TimelineStatusScope.Player);
    ITimelineWatchBuilder OnBossCast(string phaseId, uint actionId, TimelineCastStage stage = TimelineCastStage.Start, int occurrence = 0);
    ITimelineWatchBuilder OnCombatEvent(string phaseId, CombatEventKind kind, uint actionId = 0, uint? actorDataId = null, int occurrence = 0);
    ITimelineWatchBuilder OnPhaseFrame(string phaseId);
}
```

### `ITimelineWatchBuilder` & `ITimelineCommandConfirmBuilder`

```csharp
public interface ITimelineWatchBuilder
{
    ITimelineWatchBuilder Note(string text);
    ITimelineWatchBuilder Note(string zhCn, string en);
    ITimelineWatchBuilder ForPositions(params PartyPosition[] positions);
    ITimelineWatchBuilder ForPositions(PartyPositionMask positions);
    ITimelineCommandConfirmBuilder UseCommand(string commandName);
    ITimelineCommandConfirmBuilder UseCommand(string commandName, string argName, TimelineValue argValue);
    ITimelineCommandConfirmBuilder UseCommand(string commandName, params (string Name, TimelineValue Value)[] args);
    void ApplyMutation(string mutationKey);
    void UseHotkey(string hotkeyKey);
    void HoldBurst(long maxDurationMs = 60_000, bool phaseBound = false);
    void ReleaseBurst();
    void Run(TimelineActionCallback handler);    // void Handler(in CombatFrame frame, ITimelineJobContext ctx)
    void Poll(TimelinePollingCallback handler);  // bool Handler(in CombatFrame frame, ITimelineJobContext ctx)
}

public interface ITimelineCommandConfirmBuilder
{
    ITimelineCommandConfirmBuilder RetryUntilWindowEnd();
    void Confirm(string actionKey, long timeoutMs = 4000, bool phaseBound = true);
}
```

Enums:
- `TimelineAnchor`: `Start` (`OffsetMs`), `Impact` (`ImpactAtMs`)
- `TimelineStatusScope`: `Player`, `CurrentTarget`, `Boss`, `AnyParty`
- `TimelineCastStage`: `Start`, `Finish`
- `CombatEventKind` (17 values): `RequestAccepted`, `ActionEffect`, `CastStarted`, `CastCancelled`, `ActionRejected`, `StatusApplied`, `StatusRemoved`, `CastFinished`, `Headmarker`, `Tether`, `TetherBroken`, `MapEffect`, `DirectorUpdate`, `PlayActionTimeline`, `EventObjectState`, `EventObjectAnimation`, `NpcYell`

### Framework Host Commands (`FrameworkHostCommands`)

`UseCommand` / `InvokeCommand` can call built-in host commands registered in `FrameworkHostCommands` without declaring them on the ACR:
- `FrameworkHostCommands.Sprint` (`"host.sprint"`): triggers host Sprint when off cooldown.
- `FrameworkHostCommands.Potion` (`"host.potion"`): triggers the player's configured Potion when owned and off cooldown.
- `FrameworkHostCommands.FaceAway` (`"host.face.away"`): faces the local player away from the current target for `durationMs` (default `2000`, max `30000`, `0` stops immediately) without submitting an action:

```csharp
plan.OnBossCast("p1", 12345, TimelineCastStage.Start, occurrence: 1)
    .Note("背对")
    .UseCommand(
        FrameworkHostCommands.FaceAway,               // "host.face.away"
        FrameworkHostCommands.FaceAwayDurationArgument, // "durationMs"
        TimelineValue.FromDurationMs(3000));
```

- `host.face.away` writes facing away from the locked target every frame after scheduler submission and never submits an action (do not append `.Confirm(...)`). Overlapping calls only extend the lease; the lease ends on expiry, combat exit, death, loop stop, timeline select/reload/debug jump, or duty wipe.
- Direct context API: `ctx.FaceAway(durationMs)` / `ctx.StopFaceAway()`. ACR packages can resolve `IFaceAwayControl` from host services; external plugins can use the `AEAssist4.TriggerFaceAway` (seconds) and `AEAssist4.EndFaceAway` IPC endpoints.
- A face-away lease only writes facing and does not suppress target-facing actions; hold target-facing actions separately if needed.

---

## 3. `ITimelineJobContext` & `TimelineFrameQuery`

```csharp
public interface ITimelineJobContext
{
    TimelinePhaseState PhaseState { get; }
    TimelineSchedule? Schedule { get; }
    long CombatElapsedMs { get; }
    PartyPosition PartyPosition { get; }
    ITimelineBlackboardRead? Blackboard { get; }

    bool GetFlag(string name);
    long GetInt(string name);
    string GetOption(string key);
    bool GetOptionEquals(string key, string value);
    bool TryGetFact(string name, out TimelineValue value);

    void SetFlag(string name, bool value);
    void SetInt(string name, long value);

    void InvokeCommand(string commandName);
    void InvokeCommand(string commandName, string argName, TimelineValue argValue);
    void InvokeCommand(string commandName, params (string Name, TimelineValue Value)[] args);
    void ApplyMutation(string mutationKey);
    void InvokeHotkey(string hotkeyKey);
    void HoldBurst(long maxDurationMs = 60_000, bool phaseBound = false);
    void ReleaseBurst();
    void SuspendAutoTarget(bool phaseBound = true);
    void ResumeAutoTarget();
    void SetTargetSelectorPriority(TimelineTargetPriority priority, bool phaseBound = true);
    void SetTargetSwitchPolicy(TimelineTargetSwitchPolicy policy, float maxRangeYalms = 0f, bool phaseBound = true);
    void RequestTarget(ulong entityObjectId, long ttlMs = 1500);
    void SetTurretPrePosition(float x, float z, float toleranceYalms = 1.5f, float maxDetourYalms = 0f, long ttlMs = 10_000, bool phaseBound = true);
    void ClearTurretPrePosition();
    void SetTurretHoldPolicy(TimelineTurretHoldMode mode, long ttlMs = 15_000, bool phaseBound = true);
    void GrantMobilityLease(uint actionId = 0u, int validWindowMs = 5_000, byte maxChargesToConsume = 1, byte minChargesToReserve = 0, MobilityUsageFlags allowedUsage = MobilityUsageFlags.All, bool allowEarlyDamaging = false, bool allowLastCharge = false, bool phaseBound = true);
    void RevokeMobilityLease(uint actionId = 0u, int validWindowMs = 5_000, bool phaseBound = true);
    void SetPreferredAmAllies(PartyPositionMask preferredMask, bool preferClosestInMask = true, long ttlMs = 15_000, bool phaseBound = true);
    void ReserveTrueNorth(byte minCharges = 1, long untilPhaseOffsetMs = 0, ushort priorityPotency = 100, bool phaseBound = true);
    void PlanTrueNorthWindow(long startOffsetMs, long durationMs, PositionalLockMode mode = PositionalLockMode.AnyLocked, byte requiredCharges = 1, ushort potencyWeight = 100, bool phaseBound = true);
    void SetTrueNorthPolicy(TimelineTrueNorthPolicy mode, long ttlMs = 15_000, bool phaseBound = true);
    void FaceAway(long durationMs = FrameworkHostCommands.FaceAwayDefaultDurationMs);
    void StopFaceAway();
    void Notify(string message, TimelineNotifyKind kind = TimelineNotifyKind.Toast);
    void LogInfo(string message);
    void LogWarning(string message);
}
```

Zero-allocation `in CombatFrame` helpers (`TimelineFrameQuery`):
- `frame.HasPlayerStatus(uint statusId, long minRemainingMs = 0)`
- `frame.GetPlayerStatusRemainingMs(uint statusId)`
- `frame.GetEntityStatusRemainingMs(ulong objectId, uint statusId)`
- `frame.HasPartyStatus(uint statusId, long minRemainingMs = 0)`
- `frame.HasBossStatus(uint statusId, long minRemainingMs = 0)`
- `frame.HasTargetableEnemy(uint dataId)`
- `frame.TryFindEnemyByDataId(uint dataId, out EntitySnapshot enemy)`
- `frame.GetEnemyHpPercent(ulong objectId)`
- `frame.CountInjuredParty(double ratioThreshold, out double hpSpread)`
- `frame.IsPartyPosition(PartyPosition position)` / `frame.IsPartyPositionIn(PartyPositionMask mask)` (also `frame.Player.PartyPosition` & `ctx.PartyPosition`)

---

## 4. Examples

### Example 1: Phase-Scoped Burst, Mitigation + Command Confirmation (`scripts/P01_P1.cs`)

```csharp
using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts;

public class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");
        plan.AllowBurstWindow("p1", 5_000, 25_000);
        plan.HoldBurstWindow("p1", 68_000, 75_000);

        plan.OnMechanic("p1", 11074, occurrence: 1, TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("寒风之歌 (Raidwide/Lethal)")
            .UseCommand("mit.party.troubadour")
            .Confirm("Troubadour", timeoutMs: 4000, phaseBound: true);
    }
}
```

### Example 2: Conditional Handler (`Run`) & Polling (`Poll`) (`scripts/P03_Gaols.cs`)

```csharp
using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts;

public class P03_GaolsScript : ITimelineJobScript
{
    private const uint GaolActorDataId = 19292;
    private const uint TargetDebuffId = 1001;

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");
        plan.DeclareFlag("gaolBurstHeld", defaultValue: false);

        plan.OnStatusApplied("p3", TargetDebuffId, TimelineStatusScope.AnyParty, minStacks: 1, minRemainingMs: 1500)
            .Note("Cleanse critical debuff")
            .Run(OnDebuffApplied);

        plan.OnMechanic("p3", 46570, occurrence: 1, TimelineAnchor.Start, leadMs: 1500, windowMs: 4000)
            .Note("Hold burst until gaol targetable/cleared")
            .Poll(PollGaolBurstHold);
    }

    private static void OnDebuffApplied(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.HasPartyStatus(TargetDebuffId, minRemainingMs: 1500))
        {
            ctx.InvokeCommand("util.cleanse.wardens_paean");
        }
    }

    private static bool PollGaolBurstHold(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (!ctx.GetFlag("gaolBurstHeld"))
        {
            ctx.HoldBurst(maxDurationMs: 56_000, phaseBound: true);
            ctx.SetFlag("gaolBurstHeld", true);
        }

        if (frame.HasTargetableEnemy(GaolActorDataId))
        {
            return false; // keep polling until gaol is gone
        }

        if (ctx.PhaseState.ElapsedInPhaseMs >= 10_000)
        {
            ctx.ReleaseBurst();
            return true; // finished
        }

        return false;
    }
}
```
