using System.Text.Json.Nodes;
using AEAssist4.Config;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Diagnostics;
using AEAssist4.Framework.MemApi;
using AEAssist4.Movement;

namespace AEAssist4.DutyFlow;

/// <summary>
/// DutyFlow 调试状态投影器（section: <c>duty-flow</c>）：运行于框架线程，零阻塞、零磁盘 I/O。
/// </summary>
[Service(typeof(IDebugStateProvider))]
public sealed class DutyFlowDebugStateProvider : IDebugStateProvider
{
    /// <summary>Debug RPC section 名称。</summary>
    public const string SectionName = "duty-flow";

    private readonly Configuration _configuration;
    private readonly DutyFlowService _service;
    private readonly DutyFlowTraceBuffer _trace;
    private readonly MovementArbiter _movementArbiter;
    private readonly MacroNavexController _navex;
    private readonly IMemApiNavigation? _navigation;
    private readonly CombatPositioningController? _combatPositioning;

    /// <summary>构造 DutyFlow 调试状态提供者。</summary>
    public DutyFlowDebugStateProvider(
        Configuration configuration,
        DutyFlowService service,
        DutyFlowTraceBuffer trace,
        MovementArbiter movementArbiter,
        MacroNavexController navex,
        IMemApiNavigation? navigation = null,
        CombatPositioningController? combatPositioning = null)
    {
        _configuration = configuration;
        _service = service;
        _trace = trace;
        _movementArbiter = movementArbiter;
        _navex = navex;
        _navigation = navigation;
        _combatPositioning = combatPositioning;
    }

    /// <inheritdoc />
    public IReadOnlyList<DebugSectionInfo> Sections { get; } =
    [
        new(SectionName, "DutyFlow orchestrator, engine node progress, catalog hash, watchdog, movement, ports and trace ring buffer.")
    ];

    /// <inheritdoc />
    public bool Project(string section, JsonObject target, DebugProjectionLimits limits)
    {
        if (!string.Equals(section, SectionName, StringComparison.Ordinal))
            return false;

        var snap = _service.GetDebugSnapshot();
        var flow = snap.FlowSnapshot;
        var watchdog = flow.StuckSnapshot;
        var meta = _service.GetActiveDocumentMeta();
        var reloadResult = _service.LastReloadResult;

        target["enabled"] = _configuration.DutyFlow.Enabled;
        target["isPaused"] = snap.IsPaused;
        target["inDuty"] = _service.LastInDuty;
        target["isRecording"] = _service.IsRecording;

        target["cycle"] = new JsonObject
        {
            ["state"] = snap.State.ToString(),
            ["entryMode"] = snap.EntryMode.ToString(),
            ["selectionMode"] = snap.SelectionMode.ToString(),
            ["completedRuns"] = snap.CompletedRuns,
            ["targetRuns"] = snap.TargetRuns,
            ["consecutiveAbortedRuns"] = snap.ConsecutiveAbortedRuns,
            ["queueAttemptsWithoutQueue"] = snap.QueueAttemptsWithoutQueue,
            ["stateElapsedSec"] = Finite(snap.StateElapsedSec),
            ["foodIssue"] = snap.FoodIssue.ToString(),
            ["npcRepairWindowInUse"] = snap.IsNpcRepairWindowInUse,
            ["errorDetail"] = snap.ErrorDetail
        };

        var errorsNode = new JsonArray();
        var errTotal = reloadResult?.Errors.Count ?? 0;
        var errTake = Math.Min(errTotal, limits.MaxCollectionItems);
        if (reloadResult is not null)
        {
            for (var i = 0; i < errTake; i++)
            {
                var err = reloadResult.Errors[i];
                errorsNode.Add(new JsonObject
                {
                    ["filePath"] = err.FilePath,
                    ["message"] = err.Message
                });
            }
        }

        var docObj = new JsonObject
        {
            ["territoryId"] = snap.SelectedTerritoryId,
            ["conditionId"] = snap.SelectedConditionId,
            ["dutyKey"] = snap.SelectedDutyKey,
            ["displayName"] = snap.SelectedDisplayName,
            ["requiresDirectTeleport"] = _service.ActiveDocumentRequiresDirectTeleport,
            ["filePath"] = meta?.FilePath ?? string.Empty,
            ["sha256"] = meta?.Sha256Hex ?? string.Empty,
            ["byteLength"] = meta?.ByteLength ?? 0L,
            ["lastReloadOk"] = reloadResult is null || reloadResult.ErrorCount == 0,
            ["lastReloadErrorCount"] = reloadResult?.ErrorCount ?? 0,
            ["validationErrors"] = errorsNode
        };
        if (errTake < errTotal)
            docObj["validationErrorsTruncated"] = true;
        target["document"] = docObj;

        target["engine"] = new JsonObject
        {
            ["state"] = flow.State.ToString(),
            ["isPaused"] = flow.IsPaused,
            ["nodeIndex"] = flow.NodeIndex,
            ["totalNodes"] = flow.TotalNodes,
            ["nodeId"] = flow.NodeId,
            ["nodeLabel"] = flow.NodeLabel,
            ["nodeKind"] = flow.NodeKind.ToString(),
            ["nextNodeId"] = flow.NextNodeId,
            ["waypointIndex"] = flow.WaypointIndex,
            ["totalWaypoints"] = flow.TotalWaypoints,
            ["targetPos"] = new JsonObject
            {
                ["x"] = Finite(flow.TargetPosition.X),
                ["y"] = Finite(flow.TargetPosition.Y),
                ["z"] = Finite(flow.TargetPosition.Z)
            },
            ["distance3D"] = Finite(flow.Distance3DYalms),
            ["horizontalDistance"] = Finite(flow.HorizontalDistanceYalms),
            ["heightDelta"] = Finite(flow.HeightDeltaYalms),
            ["toleranceYalms"] = Finite(flow.ToleranceYalms),
            ["waitCondition"] = flow.WaitCondition.ToString(),
            ["waitPhase"] = flow.WaitPhase.ToString(),
            ["waitElapsedSec"] = Finite(flow.WaitElapsedSec),
            ["waitTimeoutSec"] = Finite(flow.WaitTimeoutSec),
            ["waitRemainingSec"] = Finite(flow.WaitRemainingSec),
            ["activeInteractGameObjectId"] = flow.ActiveInteractGameObjectId,
            ["activeInteractDataId"] = flow.ActiveInteractDataId,
            ["interactSubmitted"] = flow.InteractSubmitted,
            ["awaitingYesNoConfirm"] = flow.AwaitingYesNoConfirm,
            ["bossEngaged"] = flow.BossEngaged,
            ["recoveringFromDeath"] = flow.RecoveringFromDeath,
            ["lastReachedCheckpointNodeIndex"] = flow.LastReachedCheckpointNodeIndex,
            ["lastPreDeathNodeIndex"] = flow.LastPreDeathNodeIndex,
            ["failureReason"] = flow.FailureReason.ToString(),
            ["failureDetail"] = flow.FailureDetail
        };

        target["ports"] = new JsonObject
        {
            ["lastFlowResult"] = FormatPortCall(_service.LastFlowPortCall),
            ["lastCycleResult"] = FormatPortCall(_service.LastCyclePortCall)
        };

        target["watchdog"] = new JsonObject
        {
            ["stage"] = watchdog.Stage.ToString(),
            ["stuckDurationSec"] = Finite(watchdog.StuckDurationSec),
            ["remainingToAbortSec"] = Finite(watchdog.RemainingToAbortSec),
            ["deflectCount"] = watchdog.DeflectCount,
            ["replanCount"] = watchdog.ReplanCount,
            ["jumpCount"] = watchdog.JumpCount
        };

        target["movement"] = new JsonObject
        {
            ["mode"] = _configuration.DutyFlow.MovementMode.ToString(),
            ["setPosCooldownSec"] = Finite(_configuration.DutyFlow.SetPosCooldownSec),
            ["setPosPullNpc"] = _configuration.DutyFlow.SetPosPullNpc,
            ["setPosPullNpcBypassedByDocument"] = _service.IsSetPosPullNpcBypassedByDocument,
            ["wasMacroTeleported"] = _movementArbiter.WasMacroTeleportedLastFrame,
            ["owner"] = _movementArbiter.Owner.ToString(),
            ["lockReason"] = _movementArbiter.LastLockReason.ToString(),
            ["navexAvailable"] = _navigation?.IsAvailable ?? false,
            ["isGroundReady"] = _navigation?.IsGroundReady ?? false,
            ["navexStatus"] = _navex.Status.ToString(),
            ["activePlanId"] = _navex.ActivePlanId,
            ["waypointCount"] = _navex.WaypointCount,
            ["waypointIndex"] = _navex.CurrentWaypointIndex,
            ["isDegradedMode"] = _navex.IsDegradedMode,
            ["isPaused"] = _navex.IsPaused,
            ["consecutiveFailures"] = _navex.ConsecutiveFailures,
            ["lastPathStatus"] = _navex.LastPathStatus,
            ["lastIpcError"] = _navigation?.LastIpcError ?? string.Empty,
            ["sessionEpoch"] = _navex.LastKnownSessionEpoch,
            ["arrivalToleranceYalms"] = Finite(_navex.ArrivalToleranceYalms),
            ["destination"] = _navex.CurrentDestination is { } dest
                ? new JsonObject { ["x"] = Finite(dest.X), ["y"] = Finite(dest.Y), ["z"] = Finite(dest.Z) }
                : null
        };

        var dutyCtx = _service.CurrentDutyContext;
        var combatAnchor = _service.LatestCombatAnchor;
        target["combatAnchor"] = new JsonObject
        {
            ["dutyFlowEnabled"] = dutyCtx.IsDutyFlowEnabled,
            ["isActive"] = combatAnchor.IsActive,
            ["isNonBossCombatHold"] = combatAnchor.IsNonBossCombatHold,
            ["isBossArena"] = combatAnchor.IsBossArena,
            ["isInsideBossArena"] = combatAnchor.IsInsideBossArena,
            ["pullPolicy"] = combatAnchor.PullPolicy.ToString(),
            ["leashRadiusYalms"] = Finite(combatAnchor.LeashRadiusYalms),
            ["anchorPosition"] = new JsonObject
            {
                ["x"] = Finite(combatAnchor.AnchorPosition.X),
                ["y"] = Finite(combatAnchor.AnchorPosition.Y),
                ["z"] = Finite(combatAnchor.AnchorPosition.Z)
            }
        };

        if (_combatPositioning is not null)
        {
            var cp = _combatPositioning.LastDiagnostics;
            target["combatPositioning"] = new JsonObject
            {
                ["available"] = true,
                ["enabled"] = cp.Enabled,
                ["hasCapturedFrame"] = cp.HasCapturedFrame,
                ["capturedHostileCount"] = cp.CapturedHostileCount,
                ["partyOrPlayerInCombat"] = cp.PartyOrPlayerInCombat,
                ["effectiveRole"] = cp.EffectiveRole.ToString(),
                ["isActive"] = cp.IsActive,
                ["skipReason"] = cp.SkipReason,
                ["reason"] = cp.Reason,
                ["selectedTargetId"] = cp.SelectedTargetId,
                ["targetDistanceYalms"] = Finite(cp.TargetDistanceYalms),
                ["preferNavex"] = cp.PreferNavex,
                ["destination"] = new JsonObject
                {
                    ["x"] = Finite(cp.Destination3D.X),
                    ["y"] = Finite(cp.Destination3D.Y),
                    ["z"] = Finite(cp.Destination3D.Z)
                },
                ["dutyContext"] = new JsonObject
                {
                    ["isDutyFlowEnabled"] = cp.DutyContext.IsDutyFlowEnabled,
                    ["isActive"] = cp.DutyContext.IsActive,
                    ["isNonBossCombatHold"] = cp.DutyContext.IsNonBossCombatHold,
                    ["isBossArena"] = cp.DutyContext.IsBossArena,
                    ["isInsideBossArena"] = cp.DutyContext.IsInsideBossArena,
                    ["leashRadiusYalms"] = Finite(cp.DutyContext.LeashRadiusYalms),
                    ["anchorPosition"] = new JsonObject
                    {
                        ["x"] = Finite(cp.DutyContext.AnchorPosition.X),
                        ["y"] = Finite(cp.DutyContext.AnchorPosition.Y),
                        ["z"] = Finite(cp.DutyContext.AnchorPosition.Z)
                    }
                }
            };
        }
        else
        {
            target["combatPositioning"] = new JsonObject
            {
                ["available"] = false
            };
        }

        var traceTake = Math.Min(_trace.Count, limits.MaxCollectionItems);
        var traceArray = new JsonArray();
        var startIdx = _trace.Count - traceTake;
        for (var i = 0; i < traceTake; i++)
        {
            var entry = _trace.GetAt(startIdx + i);
            traceArray.Add(new JsonObject
            {
                ["atSec"] = Finite(entry.AtSec),
                ["cycleState"] = entry.CycleState.ToString(),
                ["flowState"] = entry.FlowState.ToString(),
                ["nodeIndex"] = entry.NodeIndex,
                ["nodeId"] = entry.NodeId,
                ["nodeKind"] = entry.NodeKind.ToString(),
                ["eventKind"] = entry.EventKind.ToString(),
                ["detail"] = entry.Detail
            });
        }

        target["trace"] = traceArray;
        if (traceTake < _trace.Count)
            target["traceTruncated"] = true;

        return true;
    }

    private static float? Finite(float value) => float.IsFinite(value) ? value : null;

    private static JsonObject FormatPortCall(DutyFlowPortCallRecord record) => new()
    {
        ["op"] = record.OpName,
        ["status"] = record.Status.ToString(),
        ["reason"] = record.Reason,
        ["gameObjectId"] = record.TargetGameObjectId,
        ["dataId"] = record.DataId,
        ["atSec"] = Finite(record.AtSec)
    };
}
