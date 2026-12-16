using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Dancer.DancerGaugeModel;
using static AEAssist4.Jobs.Dancer.DancerJobFacts;

namespace AEAssist4.Jobs.Dancer;

/// <summary>结算舞者起舞状态机、舞步校验、灵光与幻扇生成、以及拂晓舞/剑舞切换。</summary>
internal sealed class DancerSimulationHooks : IJobSimulationHooks
{
    public bool? EvaluateCondition(uint actionId, ISimulatedWorldView world)
    {
        var dancing = Read(world, IsDancingSlot) != 0;
        var completed = Read(world, CompletedStepsSlot);
        var nextStep = (uint)Read(world, NextStepActionIdSlot);

        if (dancing)
        {
            if (IsDanceStep(actionId))
                return nextStep == actionId;

            if (actionId == DoubleStandardFinishId)
                return !world.HasPlayerStatus(TechnicalStepStatus) && completed >= StandardStepsRequired;
            if (actionId == SingleStandardFinishId)
                return !world.HasPlayerStatus(TechnicalStepStatus) && completed == 1;
            if (actionId == StandardFinishId)
                return !world.HasPlayerStatus(TechnicalStepStatus) && completed == 0;

            if (actionId == QuadrupleTechnicalFinishId)
                return world.HasPlayerStatus(TechnicalStepStatus) && completed >= TechnicalStepsRequired;
            if (actionId == TripleTechnicalFinishId)
                return world.HasPlayerStatus(TechnicalStepStatus) && completed == 3;
            if (actionId == DoubleTechnicalFinishId)
                return world.HasPlayerStatus(TechnicalStepStatus) && completed == 2;
            if (actionId == SingleTechnicalFinishId)
                return world.HasPlayerStatus(TechnicalStepStatus) && completed == 1;
            if (actionId == TechnicalFinishId)
                return world.HasPlayerStatus(TechnicalStepStatus) && completed == 0;

            // 跳舞期间仅允许舞步、结束舞步、移位、防御与职能动作。
            return actionId is EnAvantId or ShieldSambaId or CuringWaltzId or SecondWindId or ArmsLengthId or PelotonId
                ? null
                : false;
        }

        if (IsDanceStep(actionId) || IsStandardFinish(actionId) || IsTechnicalFinish(actionId))
            return false;

        return actionId switch
        {
            StandardStepId => !world.HasPlayerStatus(FinishingMoveReadyStatus),
            TechnicalStepId => !world.HasPlayerStatus(FlourishingFinishStatus),
            FinishingMoveId => world.HasPlayerStatus(FinishingMoveReadyStatus),
            SaberDanceId => Read(world, EspritSlot) >= EspritCost && !HasDanceOfTheDawnReady(world),
            DanceOfTheDawnId => Read(world, EspritSlot) >= EspritCost && HasDanceOfTheDawnReady(world),
            FanDanceId or FanDanceIIId => Read(world, FeathersSlot) >= 1,
            ClosedPositionId => !world.HasPlayerStatus(ClosedPositionStatus),
            _ => null
        };
    }

    public void ApplyAfterAction(uint actionId, ISimulatedWorldView world, ISimulatedWorldMutator mutator)
    {
        if (actionId == StandardStepId)
        {
            StartDance(world, mutator);
            return;
        }

        if (actionId == TechnicalStepId)
        {
            StartDance(world, mutator);
            return;
        }

        if (IsDanceStep(actionId))
        {
            var required = world.HasPlayerStatus(TechnicalStepStatus) ? TechnicalStepsRequired : StandardStepsRequired;
            var completed = Math.Min(required, Read(world, CompletedStepsSlot) + 1);
            mutator.TryWriteCustomGaugeField(CompletedStepsSlot, completed);
            var next = completed >= required ? 0 : (int)NextStepFrom(actionId);
            mutator.TryWriteCustomGaugeField(NextStepActionIdSlot, next);
            return;
        }

        if (IsStandardFinish(actionId))
        {
            mutator.RemovePlayerStatus(StandardStepStatus);
            EndDance(mutator);
            GrantStandardFinishEffects(world, mutator);
            return;
        }

        if (actionId == FinishingMoveId)
        {
            GrantStandardFinishEffects(world, mutator);
            return;
        }

        if (IsTechnicalFinish(actionId))
        {
            mutator.RemovePlayerStatus(TechnicalStepStatus);
            EndDance(mutator);
            mutator.ApplyPlayerStatus(TechnicalFinishStatus, TechnicalFinishDurationMs);
            if (world.PlayerLevel >= SaberDanceLevel)
                mutator.ApplyPlayerStatus(TechnicalEspritStatus, TechnicalFinishDurationMs);
            if (world.PlayerLevel >= TillanaLevel)
                mutator.ApplyPlayerStatus(FlourishingFinishStatus, ProcDurationMs);
            if (world.PlayerLevel >= DanceOfTheDawnLevel)
                mutator.ApplyPlayerStatus(DanceOfTheDawnReadyStatus, ProcDurationMs);
            return;
        }

        if (actionId == TillanaId)
        {
            if (world.PlayerLevel >= SaberDanceLevel)
                AddGauge(world, mutator, EspritSlot, TillanaEspritGain, EspritCap);
            return;
        }

        if (actionId == SaberDanceId)
        {
            AddGauge(world, mutator, EspritSlot, -EspritCost, EspritCap);
            return;
        }

        if (actionId == DanceOfTheDawnId)
        {
            AddGauge(world, mutator, EspritSlot, -EspritCost, EspritCap);
            mutator.RemovePlayerStatus(DanceOfTheDawnReadyStatus);
            mutator.RemovePlayerStatus(DanceOfTheDawnAffinityStatus);
            return;
        }

        if (actionId is FanDanceId or FanDanceIIId)
        {
            AddGauge(world, mutator, FeathersSlot, -1, FeatherCap);
            return;
        }

        if (actionId is ReverseCascadeId or FountainfallId or RisingWindmillId or BloodshowerId)
        {
            if (((world.NowMs / 100) + actionId) % 2 == 0)
                AddGauge(world, mutator, FeathersSlot, 1, FeatherCap);
            GrantGcdEsprit(actionId, world, mutator, baseGain: 10);
            return;
        }

        if (actionId is CascadeId or FountainId or WindmillId or BladeshowerId or LastDanceId or StarfallDanceId)
        {
            var baseGain = actionId is LastDanceId or StarfallDanceId ? 10 : 5;
            GrantGcdEsprit(actionId, world, mutator, baseGain);
        }
    }

    private static void StartDance(ISimulatedWorldView world, ISimulatedWorldMutator mutator)
    {
        var firstStep = EmboiteId + (uint)((world.NowMs / 100) % 4);
        mutator.TryWriteCustomGaugeField(IsDancingSlot, 1);
        mutator.TryWriteCustomGaugeField(CompletedStepsSlot, 0);
        mutator.TryWriteCustomGaugeField(NextStepActionIdSlot, (int)firstStep);
    }

    private static void EndDance(ISimulatedWorldMutator mutator)
    {
        mutator.TryWriteCustomGaugeField(IsDancingSlot, 0);
        mutator.TryWriteCustomGaugeField(CompletedStepsSlot, 0);
        mutator.TryWriteCustomGaugeField(NextStepActionIdSlot, 0);
    }

    private static void GrantStandardFinishEffects(ISimulatedWorldView world, ISimulatedWorldMutator mutator)
    {
        mutator.ApplyPlayerStatus(StandardFinishStatus, StandardFinishDurationMs);
        if (world.PlayerLevel >= SaberDanceLevel)
            mutator.ApplyPlayerStatus(EspritStatus, StandardFinishDurationMs);
        if (world.PlayerLevel >= LastDanceLevel)
            mutator.ApplyPlayerStatus(LastDanceReadyStatus, ProcDurationMs);
    }

    private static void GrantGcdEsprit(uint actionId, ISimulatedWorldView world, ISimulatedWorldMutator mutator, int baseGain)
    {
        if (world.PlayerLevel < SaberDanceLevel)
            return;

        var gain = 0;
        if (world.HasPlayerStatus(EspritStatus) || world.HasPlayerStatus(TechnicalEspritStatus))
            gain += baseGain;

        // 舞伴与技巧舞步期间队友战技稳定贡献伶俐（确定性按刻采样）。
        if (world.HasPlayerStatus(ClosedPositionStatus) && ((world.NowMs / 100 + actionId) % 2 == 0))
            gain += 5;
        if (world.HasPlayerStatus(TechnicalEspritStatus))
            gain += 5;

        if (gain > 0)
            AddGauge(world, mutator, EspritSlot, gain, EspritCap);
    }

    private static bool HasDanceOfTheDawnReady(ISimulatedWorldView world) =>
        world.HasPlayerStatus(DanceOfTheDawnReadyStatus) || world.HasPlayerStatus(DanceOfTheDawnAffinityStatus);

    private static bool IsDanceStep(uint id) => id is EmboiteId or EntrechatId or JeteId or PirouetteId;

    private static bool IsStandardFinish(uint id) => id is StandardFinishId or SingleStandardFinishId or DoubleStandardFinishId;

    private static bool IsTechnicalFinish(uint id) =>
        id is TechnicalFinishId or SingleTechnicalFinishId or DoubleTechnicalFinishId or TripleTechnicalFinishId or QuadrupleTechnicalFinishId;

    private static uint NextStepFrom(uint current) => EmboiteId + ((current - EmboiteId + 1) % 4);

    private static int Read(ISimulatedWorldView world, byte slot) =>
        world.TryReadCustomGaugeField(slot, out var value) ? value : 0;

    private static void AddGauge(ISimulatedWorldView world, ISimulatedWorldMutator mutator, byte slot, int delta, int cap) =>
        mutator.TryWriteCustomGaugeField(slot, Math.Clamp(Read(world, slot) + delta, 0, cap));
}
