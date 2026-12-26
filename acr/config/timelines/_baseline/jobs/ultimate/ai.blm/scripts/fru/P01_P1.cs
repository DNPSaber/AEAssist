using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.BlackMage;

public sealed class P01_P1Script : ITimelineJobScript
{
    private const string PhaseId = "p1";

    private const string CmdReserveInstants = "blm.reserve_instants";
    private const string CmdReleaseReserve = "blm.release_reserve";
    private const string CmdHoldLeyLines = "blm.hold_leylines";
    private const string CmdReleaseLeyLines = "blm.release_leylines";
    private const string CmdSetRetracePolicy = "blm.set_retrace_policy";
    private const string CmdUseRetrace = "blm.use_retrace";
    private const string CmdSetAmPolicy = "blm.set_am_policy";
    private const string CmdSetTurretMode = "blm.set_turret_mode";
    private const string CmdSetAddRetargetMode = "blm.set_add_retarget_mode";

    private const string FactLlActive = "blm.ll_active";
    private const string FactRetraceReady = "blm.retrace_ready";

    private const string ArgMode = "mode";
    private const string ArgDurationMs = "duration_ms";
    private const string ArgMinCharges = "min_charges";
    private const string ArgPrefer = "prefer";
    private const string ArgAllowPolyOvercap = "allow_poly_overcap";
    private const string ArgReason = "reason";
    private const string ArgMinRemainingMs = "min_remaining_ms";
    private const string ArgWindowMs = "window_ms";
    private const string ArgMinDistanceYalms = "min_distance_yalms";

    private const string ModeConservative = "conservative";
    private const string ModeBossOnly = "boss_only";
    private const string ModePreferMove = "prefer_move";
    private const string PreferTriple = "triple";
    private const string ReasonMechanic = "mechanic";

    private const PartyPositionMask PreferredAllies =
        PartyPositionMask.H2 | PartyPositionMask.D2 | PartyPositionMask.H1;

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases(PhaseId);

        plan.AllowBurstWindow(PhaseId, 5000, 25000);
        plan.AllowBurstWindow(PhaseId, 125000, 145000);

        plan.OnPhaseEnter(PhaseId)
            .Note("P1 进场：保守炮台、仅打Boss、惰性切目标与保守以太步", "P1 enter: conservative turret, boss_only retarget, LazyTurret switch policy, conservative AM")
            .Run(InitPhase1);

        plan.AtPhaseTime(PhaseId, 81000, 2000)
            .Note("P1 返场释放黑魔纹并优先移纹", "P1 return: release Ley Lines and prefer_move Retrace")
            .Run(ReturnFromUtopianSky);

        plan.AtPhaseTime(PhaseId, 98000, 2000)
            .Note("P1 信仰陨落预留3瞬发并暂缓黑魔纹（禁通晓溢出）", "P1 Fall of Faith prep: reserve 3 instants (no poly overcap) and hold Ley Lines 22s")
            .Run(PrepFallOfFaith);

        plan.AtPhaseTime(PhaseId, 124000, 2000)
            .Note("P1 尾段爆发释放限制", "P1 final burn: release holds")
            .Run(FinalBurnP1);

        plan.OnMechanic("p1_40170_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P1 光焰圆光（Magical/Raidwide/Lethal）· 昏乱", "[D4] P1 Burnished Glory (Magical Raidwide / Lethal) - Addle")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p1_40170_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P1 光焰圆光（Magical/Raidwide/Lethal）· 魔罩", "[D4] P1 Burnished Glory (Magical Raidwide / Lethal) - Manaward")
            .UseCommand("mit.self.manaward")
            .RetryUntilWindowEnd();
    }

    private static void InitPhase1(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand(
            CmdSetTurretMode,
            (ArgMode, TimelineValue.FromUtf8String(ModeConservative)),
            (ArgDurationMs, TimelineValue.FromInt64(120_000)));
        ctx.InvokeCommand(
            CmdSetAddRetargetMode,
            (ArgMode, TimelineValue.FromUtf8String(ModeBossOnly)),
            (ArgDurationMs, TimelineValue.FromInt64(120_000)));
        ctx.SetTargetSwitchPolicy(TimelineTargetSwitchPolicy.LazyTurret, phaseBound: true);
        ctx.InvokeCommand(
            CmdSetAmPolicy,
            (ArgMode, TimelineValue.FromUtf8String(ModeConservative)),
            (ArgMinDistanceYalms, TimelineValue.FromFiniteDouble(6.0)),
            (ArgDurationMs, TimelineValue.FromInt64(60_000)));
        ctx.SetPreferredAmAllies(PreferredAllies, preferClosestInMask: true, ttlMs: 120_000, phaseBound: true);
    }

    private static void ReturnFromUtopianSky(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand(CmdReleaseLeyLines);
        ctx.InvokeCommand(CmdReleaseReserve);
        ctx.InvokeCommand(
            CmdSetRetracePolicy,
            (ArgMode, TimelineValue.FromUtf8String(ModePreferMove)),
            (ArgMinRemainingMs, TimelineValue.FromInt64(5_000)),
            (ArgDurationMs, TimelineValue.FromInt64(25_000)));
        ctx.InvokeCommand(
            CmdSetAmPolicy,
            (ArgMode, TimelineValue.FromUtf8String(ModeConservative)),
            (ArgMinDistanceYalms, TimelineValue.FromFiniteDouble(6.0)),
            (ArgDurationMs, TimelineValue.FromInt64(60_000)));
        if (ctx.TryGetFact(FactLlActive, out var llActive)
            && llActive.Kind == TimelineValueKind.Bool
            && llActive.Bool
            && ctx.TryGetFact(FactRetraceReady, out var retraceReady)
            && retraceReady.Kind == TimelineValueKind.Bool
            && retraceReady.Bool)
        {
            ctx.InvokeCommand(CmdUseRetrace, ArgWindowMs, TimelineValue.FromInt64(3_000));
        }
    }

    private static void PrepFallOfFaith(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand(
            CmdReserveInstants,
            (ArgMinCharges, TimelineValue.FromInt64(3)),
            (ArgDurationMs, TimelineValue.FromInt64(24_000)),
            (ArgPrefer, TimelineValue.FromUtf8String(PreferTriple)),
            (ArgAllowPolyOvercap, TimelineValue.FromBool(false)));
        ctx.InvokeCommand(
            CmdHoldLeyLines,
            (ArgDurationMs, TimelineValue.FromInt64(22_000)),
            (ArgReason, TimelineValue.FromUtf8String(ReasonMechanic)));
    }

    private static void FinalBurnP1(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand(CmdReleaseLeyLines);
        ctx.InvokeCommand(CmdReleaseReserve);
        ctx.InvokeCommand(
            CmdSetTurretMode,
            (ArgMode, TimelineValue.FromUtf8String(ModeConservative)),
            (ArgDurationMs, TimelineValue.FromInt64(60_000)));
        ctx.InvokeCommand(
            CmdSetAddRetargetMode,
            (ArgMode, TimelineValue.FromUtf8String(ModeBossOnly)),
            (ArgDurationMs, TimelineValue.FromInt64(60_000)));
        ctx.InvokeCommand(
            CmdSetAmPolicy,
            (ArgMode, TimelineValue.FromUtf8String(ModeConservative)),
            (ArgMinDistanceYalms, TimelineValue.FromFiniteDouble(6.0)),
            (ArgDurationMs, TimelineValue.FromInt64(45_000)));
    }
}
