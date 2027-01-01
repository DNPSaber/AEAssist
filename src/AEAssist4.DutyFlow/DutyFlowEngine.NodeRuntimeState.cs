using System.Numerics;

namespace AEAssist4.DutyFlow;

public sealed partial class DutyFlowEngine
{
    // new() also restores the nonzero sentinels used by timers and waypoint indices.
    private struct NodeRuntimeState
    {
        public NodeRuntimeState() { }

        public int WaypointIndex;
        public bool ArrivedAtNode;
        public bool ArrivedAtStaging;
        public bool BossEngaged;
        public uint ObservedBossDataId;
        public float BossGoneSinceSec = float.NegativeInfinity;
        public float EngageWaitStartSec = float.NegativeInfinity;
        public float NpcTankWaitStartSec = float.NegativeInfinity;
        public bool NpcTankWaitTimedOut;
        public float HealerWaitStartSec = float.NegativeInfinity;

        public bool IsWaitingForHealer;
        public bool WasPullCombatActive;
        public float CombatClearSinceSec = float.NegativeInfinity;
        public float MoveBusyStartSec = float.NegativeInfinity;
        public float ApproachStartSec = float.NegativeInfinity;
        public float LastApproachTickSec = float.NegativeInfinity;

        public ulong ActiveInteractGameObjectId;
        public uint ActiveInteractDataId;
        public bool InteractSubmitted;
        public bool InteractApproached;
        public bool InteractSettled;
        public float InteractSettleUntilSec = float.NegativeInfinity;
        public bool AwaitingYesNoConfirm;
        public float NextDialogStepSec = float.NegativeInfinity;
        public float InteractStartSec = float.NegativeInfinity;
        public float InteractBusyStartSec = float.NegativeInfinity;
        public float LastInteractAttemptSec = float.NegativeInfinity;
        public float InteractTightenedApproachDistYalms = float.NaN;
        public float InteractStepInStartSec = float.NegativeInfinity;
        public bool InteractStepInBlocked;

        public bool TransitionSubmitted;
        public bool WalkInsteadOfReturn;
        public float TransitionStartSec = float.NegativeInfinity;
        public float LastTransitionTickSec = float.NegativeInfinity;
        public uint TransitionStartTerritoryId;
        public Vector3 TransitionStartPos;
        public bool HasPreTransitionOrigin;
        public Vector3 PreTransitionOriginPos;
        public uint PreTransitionOriginTerritoryId;

        public bool HasNodeEntryPos;
        public Vector3 NodeEntryPos;
        public uint NodeEntryTerritoryId;
        public bool HasDirectMoveApproachOrigin;
        public Vector3 DirectMoveApproachOriginPos;
        public bool HasLastNodePlayerPos;
        public Vector3 LastNodePlayerPos;
        public bool SawBetweenAreasOnNode;
        public bool HasLatchedSlopeBypass;
        public Vector3 LatchedSlopeBypassTarget;
        public bool HasSuppressedAutoSlopeBypass;
        public Vector3 SuppressedAutoSlopeTarget;
        public bool WasAutoSlopeBypassLastTick;

        public float WaitStartSec = float.NegativeInfinity;
        public uint WaitStartTerritoryId;

        public float ScriptStartSec = float.NegativeInfinity;
        public float ScriptCombatHoldSinceSec = float.NegativeInfinity;
        public uint ScriptLastCompletedInteractDataId;
        public int ScriptCompletedInteractCount;
        public uint ScriptActiveTargetDataId;
        public ulong ScriptActiveTargetGameObjectId;

        public float LastPauseTickSec = float.NegativeInfinity;

        public bool SetPosPullNpcActive;
        public int SetPosPullNpcWaypointIndex = -1;
        public Vector3 SetPosPullNpcGroundTarget;
        public Vector3 SetPosPullNpcHoverPos;
        public float SetPosPullNpcStartSec = float.NegativeInfinity;
        public float SetPosPullNpcLastPauseTickSec = float.NegativeInfinity;
        public int SetPosPullNpcCompletedWaypointIndex = -1;
        public bool SetPosPullNpcPendingLanding;
        public Vector3 SetPosPullNpcLandingTarget;
        public float SetPosPullNpcLandingStartSec = float.NegativeInfinity;
        public float SetPosPullNpcLandingLastPauseTickSec = float.NegativeInfinity;
        public float SetPosPullNpcPostLandingStartSec = float.NegativeInfinity;
        public float SetPosPullNpcPostLandingLastPauseTickSec = float.NegativeInfinity;
        public float SetPosPullNpcWaypointSettleStartSec = float.NegativeInfinity;
        public float SetPosPullNpcWaypointSettleLastPauseTickSec = float.NegativeInfinity;
        public bool SetPosPullNpcSawBetweenAreas;
        public bool SetPosPullNpcRelowered;
        public bool SawMacroTeleportOnNode;
        public bool HadCombatOnCurrentNode;
    }

    private void ResetPerNodeState() => _node = new();

    private void ShiftTimers(float delta)
    {
        if (delta <= 0f || !float.IsFinite(delta))
            return;

        Shift(ref _node.BossGoneSinceSec, delta);
        Shift(ref _node.EngageWaitStartSec, delta);
        Shift(ref _node.NpcTankWaitStartSec, delta);
        Shift(ref _node.HealerWaitStartSec, delta);
        Shift(ref _healerWaitCooldownUntilSec, delta);
        Shift(ref _node.CombatClearSinceSec, delta);
        Shift(ref _node.MoveBusyStartSec, delta);
        Shift(ref _node.ApproachStartSec, delta);
        Shift(ref _node.LastApproachTickSec, delta);
        Shift(ref _node.NextDialogStepSec, delta);
        Shift(ref _node.InteractSettleUntilSec, delta);
        Shift(ref _node.InteractStartSec, delta);
        Shift(ref _node.InteractBusyStartSec, delta);
        Shift(ref _node.LastInteractAttemptSec, delta);
        Shift(ref _node.InteractStepInStartSec, delta);
        Shift(ref _node.TransitionStartSec, delta);
        Shift(ref _node.LastTransitionTickSec, delta);
        Shift(ref _node.WaitStartSec, delta);
        Shift(ref _node.SetPosPullNpcStartSec, delta);
        Shift(ref _node.SetPosPullNpcLastPauseTickSec, delta);
        Shift(ref _node.SetPosPullNpcLandingStartSec, delta);
        Shift(ref _node.SetPosPullNpcLandingLastPauseTickSec, delta);
        Shift(ref _node.SetPosPullNpcPostLandingStartSec, delta);
        Shift(ref _node.SetPosPullNpcPostLandingLastPauseTickSec, delta);
        Shift(ref _node.SetPosPullNpcWaypointSettleStartSec, delta);
        Shift(ref _node.SetPosPullNpcWaypointSettleLastPauseTickSec, delta);
        Shift(ref _node.ScriptStartSec, delta);
        Shift(ref _node.ScriptCombatHoldSinceSec, delta);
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
