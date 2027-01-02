using System.Numerics;

namespace AEAssist4.DutyFlow;

public sealed partial class DutyFlowEngine
{
    /// <summary>拉怪锚点与行进移动子状态。</summary>
    internal struct PullNodeState
    {
        public PullNodeState() { }

        public int WaypointIndex;
        public bool IsWaitingForHealer;
        public bool WasPullCombatActive;
        public bool HadCombatOnCurrentNode;
        public PausableTimer EngageWaitTimer = PausableTimer.Inactive;
        public PausableTimer HealerWaitTimer = PausableTimer.Inactive;
        public PausableTimer CombatClearTimer = PausableTimer.Inactive;
        public PausableTimer MoveBusyTimer = PausableTimer.Inactive;
        public bool HasLatchedSlopeBypass;
        public Vector3 LatchedSlopeBypassTarget;
        public bool HasSuppressedAutoSlopeBypass;
        public Vector3 SuppressedAutoSlopeTarget;
        public bool WasAutoSlopeBypassLastTick;

        public void ResetAutoSlopeSegment()
        {
            HasLatchedSlopeBypass = false;
            LatchedSlopeBypassTarget = Vector3.Zero;
            HasSuppressedAutoSlopeBypass = false;
            SuppressedAutoSlopeTarget = Vector3.Zero;
            WasAutoSlopeBypassLastTick = false;
        }

        public void ShiftTimers(float delta)
        {
            EngageWaitTimer.Shift(delta);
            HealerWaitTimer.Shift(delta);
            CombatClearTimer.Shift(delta);
            MoveBusyTimer.Shift(delta);
        }

        public void Reset() => this = new();
    }

    /// <summary>物件交互与确认弹窗子状态。</summary>
    internal struct InteractNodeState
    {
        public InteractNodeState() { }

        public ulong ActiveGameObjectId;
        public uint ActiveDataId;
        public bool Submitted;
        public bool Approached;
        public bool Settled;
        public bool AwaitingYesNoConfirm;
        public float TightenedApproachDistYalms = float.NaN;
        public bool StepInBlocked;
        public PausableTimer SettleTimer = PausableTimer.Inactive;
        public PausableTimer DialogStepTimer = PausableTimer.Inactive;
        public PausableTimer StartTimer = PausableTimer.Inactive;
        public PausableTimer BusyTimer = PausableTimer.Inactive;
        public PausableTimer LastAttemptTimer = PausableTimer.Inactive;
        public PausableTimer StepInTimer = PausableTimer.Inactive;

        public void ResetAttemptState()
        {
            AwaitingYesNoConfirm = false;
            Approached = false;
            Settled = false;
            SettleTimer.Reset();
            StartTimer.Reset();
            BusyTimer.Reset();
            LastAttemptTimer.Reset();
            TightenedApproachDistYalms = float.NaN;
            StepInTimer.Reset();
            StepInBlocked = false;
        }

        public void ShiftTimers(float delta)
        {
            SettleTimer.Shift(delta);
            DialogStepTimer.Shift(delta);
            StartTimer.Shift(delta);
            BusyTimer.Shift(delta);
            LastAttemptTimer.Shift(delta);
            StepInTimer.Shift(delta);
        }

        public void Reset() => this = new();
    }

    /// <summary>捷径、转场与返回子状态。</summary>
    internal struct TransitionNodeState
    {
        public TransitionNodeState() { }

        public bool Submitted;
        public bool WalkInsteadOfReturn;
        public uint StartTerritoryId;
        public Vector3 StartPos;
        public bool HasPreTransitionOrigin;
        public Vector3 PreTransitionOriginPos;
        public uint PreTransitionOriginTerritoryId;
        public bool HasDirectMoveApproachOrigin;
        public Vector3 DirectMoveApproachOriginPos;
        public PausableTimer TransitionTimer = PausableTimer.Inactive;
        public PausableTimer ApproachTimer = PausableTimer.Inactive;

        public void ShiftTimers(float delta)
        {
            TransitionTimer.Shift(delta);
            ApproachTimer.Shift(delta);
        }

        public void Reset() => this = new();
    }

    /// <summary>首领场地子状态。</summary>
    internal struct BossNodeState
    {
        public BossNodeState() { }

        public bool ArrivedAtStaging;
        public bool Engaged;
        public uint ObservedDataId;
        public bool NpcTankWaitTimedOut;
        public PausableTimer GoneTimer = PausableTimer.Inactive;
        public PausableTimer EngageWaitTimer = PausableTimer.Inactive;
        public PausableTimer NpcTankWaitTimer = PausableTimer.Inactive;
        public PausableTimer GatherWaitTimer = PausableTimer.Inactive;

        public void ShiftTimers(float delta)
        {
            GoneTimer.Shift(delta);
            EngageWaitTimer.Shift(delta);
            NpcTankWaitTimer.Shift(delta);
            GatherWaitTimer.Shift(delta);
        }

        public void Reset() => this = new();
    }

    /// <summary>自定义流程脚本子状态。</summary>
    internal struct ScriptNodeState
    {
        public ScriptNodeState() { }

        public uint LastCompletedInteractDataId;
        public int CompletedInteractCount;
        public uint ActiveTargetDataId;
        public ulong ActiveTargetGameObjectId;
        public PausableTimer ExecutionTimer = PausableTimer.Inactive;

        public void ShiftTimers(float delta)
        {
            ExecutionTimer.Shift(delta);
        }

        public void Reset() => this = new();
    }

    // new() 触发全部子状态与 PausableTimer 的非零哨兵初始化。
    private struct NodeRuntimeState
    {
        public NodeRuntimeState() { }

        public bool ArrivedAtNode;
        public bool HasNodeEntryPos;
        public Vector3 NodeEntryPos;
        public uint NodeEntryTerritoryId;
        public bool HasLastNodePlayerPos;
        public Vector3 LastNodePlayerPos;
        public bool SawBetweenAreasOnNode;
        public bool SawMacroTeleportOnNode;
        public PausableTimer WaitTimer = PausableTimer.Inactive;
        public uint WaitStartTerritoryId;

        public SetPosPullState SetPosPull = new();
        public PullNodeState Pull = new();
        public InteractNodeState Interact = new();
        public TransitionNodeState Transition = new();
        public BossNodeState Boss = new();
        public ScriptNodeState Script = new();

        public void Reset()
        {
            ArrivedAtNode = false;
            HasNodeEntryPos = false;
            NodeEntryPos = Vector3.Zero;
            NodeEntryTerritoryId = 0u;
            HasLastNodePlayerPos = false;
            LastNodePlayerPos = Vector3.Zero;
            SawBetweenAreasOnNode = false;
            SawMacroTeleportOnNode = false;
            WaitTimer.Reset();
            WaitStartTerritoryId = 0u;
            SetPosPull.Reset();
            Pull.Reset();
            Interact.Reset();
            Transition.Reset();
            Boss.Reset();
            Script.Reset();
        }

        public void ShiftTimers(float delta)
        {
            WaitTimer.Shift(delta);
            SetPosPull.ShiftTimers(delta);
            Pull.ShiftTimers(delta);
            Interact.ShiftTimers(delta);
            Transition.ShiftTimers(delta);
            Boss.ShiftTimers(delta);
            Script.ShiftTimers(delta);
        }
    }

    private void ResetPerNodeState()
    {
        _node.Reset();
        _lastCutscenePauseTickSec = float.NegativeInfinity;
    }

    private void ShiftTimers(float delta)
    {
        if (delta <= 0f || !float.IsFinite(delta))
            return;

        _node.ShiftTimers(delta);
        Shift(ref _lastCutscenePauseTickSec, delta);
        Shift(ref _healerWaitCooldownUntilSec, delta);
        Shift(ref _recoveryShortcutStartSec, delta);
        Shift(ref _recoveryShortcutBusyStartSec, delta);
        Shift(ref _recoveryShortcutLastTickSec, delta);
        Shift(ref _recoveryShortcutSettleUntilSec, delta);
        Shift(ref _recoveryShortcutLastInteractSec, delta);
        Shift(ref _nextReviveAttemptSec, delta);
        ShiftPostDutyChestTimers(delta);
    }

    private static void Shift(ref float value, float delta)
    {
        if (!float.IsNegativeInfinity(value) && float.IsFinite(value))
            value += delta;
    }
}
