using System.Text.Json.Nodes;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Diagnostics;
using AEAssist4.Jobs;

namespace AEAssist4.CombatRoutine;

// 战斗循环的调试投影：把 `ICombatRoutineService.Snapshot` 里那些宿主事实摊成可按点查询的 section。
//
// **它跑在框架线程上**（取值必须在那里），所以实现里不许阻塞、不许磁盘 I/O、不许 await；
// 集合类读数一律先按 `limits` 自己截，别先拷一大坨再交给投影器兜底裁。
//
// 两处刻意的取舍：
// 1. **枚举一律写成名字，不写数字**（`"jobId": "Bard"`）。投影不跑在热路径上，而读数的人要的是
//    "这是什么"；数字码在日志与 Contracts 里都有，这里重复一遍只会多一个要对齐的东西。
// 2. **只报名字能一一对上的读数。** 猜字段名换来的"更全"会在第一次真机排障时变成一个安静的错答案，
//    那比缺字段糟得多。缺什么先在 AGENTS.md 里记着。
[Service(typeof(IDebugStateProvider))]
internal sealed class CombatRoutineDebugStateProvider(
    ICombatRoutineService service, Configuration configuration, RotationManager? rotationManager = null) : IDebugStateProvider
{
    private const string IdentitySection = "identity";
    private const string FrameSection = "frame";
    private const string StateSection = "state";
    private const string WindowSection = "window";
    private const string SchedulerSection = "scheduler";
    private const string VerdictsSection = "verdicts";
    private const string TargetSelectionSection = "targetSelection";
    private const string ConfigSection = "config";

    public IReadOnlyList<DebugSectionInfo> Sections { get; } =
    [
        new(IdentitySection, "Which rotation is selected, which job, and whether diagnostics are recording."),
        new(FrameSection, "The last published frame: header, player, target, encounter, and capped party/aura/entity tables."),
        new(StateSection, "The host state the scheduler last ran with: GCD, animation lock, casting, weave budget and world mechanic hints."),
        new(WindowSection, "The execution window the scheduler last computed: what could be submitted right now."),
        new(SchedulerSection, "Plan state, last result, attempt count and the diagnostic ring buffer."),
        new(VerdictsSection, "The last verdict of each kind. Not published when diagnostics are off."),
        new(TargetSelectionSection, "Target admission counters and whether the current frame carried a usable enemy list."),
        new(ConfigSection, "Combat routine settings that change decisions (triple weave, verbose log, selection).")
    ];

    public bool Project(string section, JsonObject target, DebugProjectionLimits limits)
    {
        var snapshot = service.Snapshot;
        switch (section)
        {
            case IdentitySection:
                ProjectIdentity(snapshot, target);
                return true;
            case FrameSection:
                ProjectFrame(snapshot, target, limits);
                return true;
            case StateSection:
                ProjectState(snapshot, target);
                return true;
            case WindowSection:
                ProjectWindow(snapshot, target);
                return true;
            case SchedulerSection:
                ProjectScheduler(snapshot, target, limits);
                return true;
            case VerdictsSection:
                return ProjectVerdicts(snapshot, target);
            case TargetSelectionSection:
                ProjectTargetSelection(snapshot, target);
                return true;
            case ConfigSection:
                ProjectConfig(snapshot.LastFrame.Player.JobId, target);
                return true;
            default:
                return false;
        }
    }

    private static void ProjectIdentity(CombatRoutineSnapshot snapshot, JsonObject target)
    {
        target["epoch"] = snapshot.Epoch;
        target["rotationKey"] = snapshot.CurrentRotationKey;
        target["jobId"] = Name(snapshot.LastFrame.Player.JobId);
        target["isEnabled"] = snapshot.IsEnabled;
        target["isPaused"] = snapshot.IsPaused;
        target["isStopped"] = snapshot.IsStopped;
        target["noCastingStatusId"] = snapshot.NoCastingStatusId;
        // 这个布尔必须在这里：`verdicts` 为空时，读的人得能自己分清"什么都没发生"与"根本没在记"。
        target["diagnosticsEnabled"] = snapshot.Verdicts.DiagnosticsEnabled;
    }

    private static void ProjectFrame(CombatRoutineSnapshot snapshot, JsonObject target, DebugProjectionLimits limits)
    {
        var frame = snapshot.LastFrame;
        var player = frame.Player;

        target["sampledAtMs"] = frame.Header.SampledAtMs;
        target["territoryId"] = frame.Header.TerritoryId;
        target["runtimeSessionId"] = frame.Header.RuntimeSessionId;
        target["player"] = new JsonObject
        {
            ["objectId"] = player.ObjectId,
            ["jobId"] = Name(player.JobId),
            ["level"] = player.Level,
            ["currentHp"] = player.CurrentHp,
            ["maxHp"] = player.MaxHp,
            ["isMoving"] = player.IsMoving,
            ["isCasting"] = player.IsCasting,
            ["castActionId"] = player.CastActionId,
            ["castRemainingMs"] = player.CastRemainingMs,
            ["isDead"] = player.IsDead,
            ["inCombat"] = player.InCombat,
            ["currentTargetObjectId"] = player.CurrentTargetObjectId,
            ["partyPosition"] = player.PartyPosition.ToString()
        };
        target["currentTargetObjectId"] = frame.CurrentTarget.ObjectId;
        target["encounter"] = new JsonObject
        {
            ["inCombat"] = frame.Encounter.InCombat,
            ["countdownRemainingMs"] = frame.Encounter.CountdownRemainingMs
        };
        // 计数与数组都按 limits 截：这是"先自己截"，投影器那道兜底裁是保证不是省。
        target["partyCount"] = frame.Party.Length;
        target["party"] = Capped(frame.Party, limits.MaxCollectionItems, member => new JsonObject
        {
            ["slot"] = member.Slot,
            ["objectId"] = member.ObjectId,
            ["jobId"] = Name(member.JobId),
            ["currentHp"] = member.CurrentHp,
            ["maxHp"] = member.MaxHp,
            ["isDead"] = member.IsDead
        });
        target["entityCount"] = frame.Entities.Length;
        target["entities"] = Capped(frame.Entities, limits.MaxCollectionItems, entity => new JsonObject
        {
            ["objectId"] = entity.ObjectId,
            ["dataId"] = entity.DataId,
            ["category"] = entity.Category.ToString(),
            ["isTargetable"] = entity.IsTargetable,
            ["isDead"] = entity.IsDead
        });
        target["statusCount"] = frame.Statuses.Length;
        target["statuses"] = Capped(frame.Statuses, limits.MaxCollectionItems, status => new JsonObject
        {
            ["targetObjectId"] = status.TargetObjectId,
            ["statusId"] = status.StatusId,
            ["sourceObjectId"] = status.SourceObjectId,
            ["remainingMs"] = status.RemainingMs,
            ["stacks"] = status.Stacks
        });
    }

    private static void ProjectState(CombatRoutineSnapshot snapshot, JsonObject target)
    {
        var state = snapshot.HostState;
        target["nowMs"] = state.NowMs;
        target["actorId"] = state.ActorId;
        target["gcdRemainingMs"] = state.GcdRemainingMs;
        target["gcdDurationMs"] = state.GcdDurationMs;
        target["animationLockMs"] = state.AnimationLockMs;
        target["isCasting"] = state.IsCasting;
        target["gcdCycle"] = state.GcdCycle;
        target["maxWeaves"] = state.MaxWeaves;
        target["allowTripleWeave"] = state.AllowTripleWeave;
        target["latencyMs"] = state.LatencyMs;
        target["safetyMarginMs"] = state.SafetyMarginMs;
        target["weaveLockBudgetMs"] = state.WeaveLockBudgetMs;
        target["actionsSuppressed"] = state.ActionsSuppressed;
        target["raiseInvulnHold"] = state.RaiseInvulnHold;
        target["desiredPositional"] = snapshot.DesiredPositional;
        target["worldHints"] = new JsonObject
        {
            ["holdCasts"] = state.HoldCasts,
            ["forceCancelCast"] = state.ForceCancelCast,
            ["suppressActions"] = state.SuppressActions,
            ["externalNoCasting"] = state.ExternalNoCasting,
            ["maxCastTimeMs"] = state.MaxCastTimeMs,
            ["raidwideAtMs"] = state.RaidwideAtMs,
            ["tankBusterAtMs"] = state.TankBusterAtMs,
            ["knockbackAtMs"] = state.KnockbackAtMs
        };
    }

    private static void ProjectWindow(CombatRoutineSnapshot snapshot, JsonObject target)
    {
        var window = snapshot.Window;
        target["gcdCycle"] = window.GcdCycle;
        target["gcdDurationMs"] = window.GcdDurationMs;
        target["gcdRemainingMs"] = window.GcdRemainingMs;
        target["gcdQueueOpenMs"] = window.GcdQueueOpenMs;
        target["animationLockRemainingMs"] = window.AnimationLockRemainingMs;
        target["weavesThatFit"] = window.WeavesThatFit;
        target["allowedWeaves"] = window.AllowedWeaves;
        target["confirmedWeaveCount"] = window.ConfirmedWeaveCount;
        target["submittedWeaveReservations"] = window.SubmittedWeaveReservations;
        target["remainingWeaveCapacity"] = window.RemainingWeaveCapacity;
        target["canSubmitGcd"] = window.CanSubmitGcd;
        target["ogcdQueueOpen"] = window.OgcdQueueOpen;
        target["canSubmitOgcd"] = window.CanSubmitOgcd;
        target["secondHalfOpen"] = window.SecondHalfOpen;
        target["closedForCycle"] = window.ClosedForCycle;
    }

    private static void ProjectScheduler(CombatRoutineSnapshot snapshot, JsonObject target, DebugProjectionLimits limits)
    {
        target["planState"] = snapshot.PlanState.ToString();
        target["lastResult"] = new JsonObject
        {
            ["succeeded"] = snapshot.LastResult.Succeeded,
            ["errorCode"] = snapshot.LastResult.ErrorCode.ToString()
        };
        target["attemptCount"] = snapshot.Attempts.Count;
        target["diagnosticCount"] = snapshot.Diagnostics.Count;
        // 环形缓冲是**最新的在尾部**，所以从尾部取 N 条再接回来，顺序就是时间序。
        var take = Math.Min(snapshot.Diagnostics.Count, limits.MaxCollectionItems);
        var recent = new JsonArray();
        for (var index = snapshot.Diagnostics.Count - take; index < snapshot.Diagnostics.Count; index++)
            recent.Add(snapshot.Diagnostics[index]);
        target["diagnostics"] = recent;
        if (take < snapshot.Diagnostics.Count)
            target["diagnosticsTruncated"] = true;
    }

    // 目标准入：计数是历史，当前这一帧的列表状态单独回答，否则读的人分不清"现在有没有列表"。
    private static void ProjectTargetSelection(CombatRoutineSnapshot snapshot, JsonObject target)
    {
        var admission = snapshot.TargetSelection;
        target["rejected"] = admission.Rejected;
        target["byCode"] = new JsonObject
        {
            ["missing"] = admission.RejectedMissing,
            ["dead"] = admission.RejectedDead,
            ["notTargetable"] = admission.RejectedNotTargetable,
            ["blocked"] = admission.RejectedBlocked,
            ["notCurrentTarget"] = admission.RejectedNotCurrentTarget,
            ["notHostile"] = admission.RejectedNotHostile,
            ["notListed"] = admission.RejectedNotListed
        };
        target["enemyListUnavailableFrames"] = admission.EnemyListUnavailableFrames;
        var frame = snapshot.LastFrame;
        target["enemyListAvailable"] = frame.EnemyList.IsAvailable;
        target["enemyListCount"] = frame.EnemyList.IsAvailable ? frame.EnemyList.Entries.Length : 0;
        target["blockedTargets"] = frame.BlockedTargets.Length;
    }

    private static bool ProjectVerdicts(CombatRoutineSnapshot snapshot, JsonObject target)
    {
        var verdicts = snapshot.Verdicts;
        // 门控关着时寄存器**永久为空**。报一个空对象会被读成"什么都没发生"，所以这里报
        // "没有内容"（`NotPublished`），让投影器与调用方都看得见区别。
        if (!verdicts.DiagnosticsEnabled)
            return false;

        target["sequence"] = verdicts.Sequence;
        target["atMs"] = verdicts.AtMs;
        target["diagnosticsEnabled"] = true;
        target["frameSequence"] = verdicts.FrameSequence;
        target["lastFrameAtMs"] = verdicts.LastFrameAtMs;
        target["counts"] = new JsonObject
        {
            ["submitOk"] = verdicts.SubmitOkCount,
            ["submitFailure"] = verdicts.SubmitFailureCount,
            ["planAbort"] = verdicts.PlanAbortCount
        };
        target["lastCastBlock"] = verdicts.LastCastBlock is { } block
            ? new JsonObject
            {
                ["reason"] = block.ForceCancelCast ? "MechanicForceCancelCast"
                    : block.CastSettleHold ? "CastSettleHold"
                    : block.Movement ? "MechanicMovement"
                    : "MechanicCastTimeLimit",
                ["actionKey"] = block.ActionKey.Value,
                ["actualId"] = block.ActualId,
                ["castTimeMs"] = block.CastTimeMs,
                ["maxCastTimeMs"] = block.MaxCastTimeMs,
                ["atMs"] = block.AtMs
            }
            : null;
        target["lastCastCancel"] = verdicts.LastCastCancel is { } cancel
            ? new JsonObject
            {
                ["reason"] = cancel.Reason.ToString(),
                ["actionId"] = cancel.ActionId,
                ["targetObjectId"] = cancel.TargetObjectId,
                ["atMs"] = cancel.AtMs
            }
            : null;
        target["lastMitigation"] = verdicts.LastMitigation is { } mitigation
            ? new JsonObject
            {
                ["source"] = mitigation.Incoming.Source.ToString(),
                ["actionKey"] = mitigation.ActionKey.Value,
                ["actualId"] = mitigation.ActualId,
                ["casterObjectId"] = mitigation.Incoming.Request.CasterObjectId,
                ["enemyActionId"] = mitigation.Incoming.Request.EnemyActionId,
                ["targetObjectId"] = mitigation.Incoming.Request.TargetObjectId,
                ["markerKind"] = mitigation.Incoming.Request.MarkerKind.ToString(),
                ["impactAtMs"] = mitigation.Incoming.Request.ImpactAtMs,
                ["isPreparation"] = mitigation.IsPreparation,
                ["atMs"] = mitigation.AtMs
            }
            : null;
        target["lastSubmitOk"] = verdicts.LastSubmitOk is { } ok
            ? new JsonObject
            {
                ["actionKey"] = ok.ActionKey,
                ["actualId"] = ok.ActualId,
                ["lane"] = ok.Lane.ToString(),
                ["source"] = ok.Source,
                ["gcdCycle"] = ok.GcdCycle,
                ["gcdRemainingMs"] = ok.GcdRemainingMs,
                ["atMs"] = ok.AtMs
            }
            : null;
        target["lastSubmitFailure"] = verdicts.LastSubmitFailure is { } failure
            ? new JsonObject
            {
                ["code"] = failure.Code.ToString(),
                ["actionKey"] = failure.ActionKey,
                ["lane"] = failure.Lane.ToString(),
                ["source"] = failure.Source,
                ["canSubmitGcd"] = failure.CanSubmitGcd,
                ["canSubmitOgcd"] = failure.CanSubmitOgcd,
                ["closedForCycle"] = failure.ClosedForCycle,
                ["gcdRemainingMs"] = failure.GcdRemainingMs,
                ["atMs"] = failure.AtMs
            }
            : null;
        target["lastPlanTransition"] = verdicts.LastPlanTransition is { } transition
            ? new JsonObject
            {
                ["planKey"] = transition.PlanKey,
                ["activationId"] = transition.ActivationId,
                ["state"] = transition.State.ToString(),
                ["abort"] = transition.Abort.ToString(),
                ["cancel"] = transition.Cancel.ToString(),
                ["stepKey"] = transition.StepKey,
                ["stepIndex"] = transition.StepIndex,
                ["retryCount"] = transition.RetryCount,
                ["progress"] = transition.Progress,
                ["atMs"] = transition.AtMs
            }
            : null;
        target["lastPlanWait"] = Block(verdicts.LastPlanWait);
        target["lastPlanWindowBlock"] = Block(verdicts.LastPlanWindowBlock);
        target["lastNoDecision"] = verdicts.LastNoDecision is { } noDecision
            ? new JsonObject
            {
                ["forMs"] = noDecision.ForMs,
                ["stopped"] = noDecision.Stopped,
                ["rulesDecided"] = noDecision.RulesDecided,
                ["rulesEvaluated"] = noDecision.RulesEvaluated,
                ["atMs"] = noDecision.AtMs
            }
            : null;
        target["lastRequestRejected"] = verdicts.LastRequestRejected is { } rejected
            ? new JsonObject
            {
                ["sourceKey"] = rejected.SourceKey,
                ["actionKey"] = rejected.ActionKey,
                ["outcome"] = rejected.Outcome.ToString(),
                ["reason"] = rejected.Reason.ToString(),
                ["atMs"] = rejected.AtMs
            }
            : null;
        target["lastFault"] = verdicts.LastFault is { } fault
            ? new JsonObject
            {
                ["kind"] = fault.Kind,
                ["detail"] = fault.Detail,
                ["exceptionType"] = fault.ExceptionType,
                ["atMs"] = fault.AtMs
            }
            : null;
        return true;
    }

    private void ProjectConfig(JobId? job, JsonObject target)
    {
        var settings = configuration.CombatRoutine;
        var preferenceJob = job is { } currentJob
            ? rotationManager?.GetPreferenceJob(currentJob) ?? JobBaseClassFacts.Resolve(currentJob)
            : (JobId?)null;
        var selectedRotationKey = preferenceJob is { } pref ? settings.GetJobRotationKey(pref) : null;
        if (string.IsNullOrWhiteSpace(selectedRotationKey) && job is { } actualJob && actualJob != preferenceJob)
            selectedRotationKey = settings.GetJobRotationKey(actualJob);
        target["selectedRotationKey"] = selectedRotationKey ?? settings.SelectedRotationKey;
        target["verboseLog"] = settings.VerboseLog;
        target["allowTripleWeave"] = settings.AllowTripleWeave;
        target["simulateHotbarPress"] = settings.SimulateHotbarPress;
        target["castSettleHoldMs"] = settings.EffectiveCastSettleHoldMs;
        target["cancelCastOnDeadTarget"] = settings.CancelCastOnDeadTarget;
        target["pauseOnRaiseDanger"] = settings.PauseOnRaiseDanger;
        target["partyPosition"] = service.PartyPosition.ToString();
        target["partyPositionOverride"] = Name(service.PartyPositionOverride);
    }

    private static JsonObject? Block(PlanBlockVerdict? verdict) => verdict is { } value
        ? new JsonObject
        {
            ["planKey"] = value.PlanKey,
            ["stepKey"] = value.StepKey,
            ["actionKey"] = value.ActionKey,
            ["atMs"] = value.AtMs
        }
        : null;

    private static JsonArray Capped<T>(ReadOnlyMemory<T> source, int max, Func<T, JsonNode?> convert)
    {
        var array = new JsonArray();
        var take = Math.Min(source.Length, max);
        for (var index = 0; index < take; index++)
            array.Add(convert(source.Span[index]));
        return array;
    }

    // 枚举写成名字。`JobId` 这类是 uint 底层的，不能直接 (int) 转，统一走 Convert。
    private static JsonValue? Name<T>(T? value) where T : struct, Enum
        => value is { } actual ? JsonValue.Create(actual.ToString()) : null;
}
