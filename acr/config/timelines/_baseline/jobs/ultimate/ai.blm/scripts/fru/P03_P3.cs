using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.BlackMage;

public sealed class P03_P3Script : ITimelineJobScript
{
    private const string PhaseId = "p3";
    private const string PhaseEndId = "p3-end";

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
    private const string PreferAny = "any";
    private const string PreferTriple = "triple";
    private const string ReasonMechanic = "mechanic";

    private const PartyPositionMask PreferredAllies =
        PartyPositionMask.H2 | PartyPositionMask.D2 | PartyPositionMask.H1;

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases(PhaseId, PhaseEndId);

        plan.AllowBurstWindow(PhaseId, 53172, 73172);

        plan.OnPhaseEnter(PhaseId)
            .Note("P3 进场：保守炮台、仅打Boss与WaitCastEnd切目标", "P3 enter: conservative turret, boss_only retarget, WaitCastEnd")
            .Run(InitPhase3);

        plan.OnMechanic("p3_40266_1", TimelineAnchor.Start, leadMs: 2000, windowMs: 2000)
            .Note("P3 时间压缩·绝：暂缓黑魔纹42s并预留3瞬发", "P3 Ultimate Relativity prep: hold Ley Lines 42s and reserve 3 instants")
            .Run(PrepUltimateRelativity);

        plan.AtPhaseTime(PhaseId, 52000, 2000)
            .Note("P3 一运后爆发释放限制并优先移纹", "P3 post-Relativity burst: release holds, prefer_move Retrace, PreferStay")
            .Run(BurstAfterRelativity);

        plan.OnMechanic("p3_40290_1", TimelineAnchor.Start, leadMs: 2000, windowMs: 2000)
            .Note("P3 黑色光环/天启：预留3瞬发并暂缓黑魔纹25s", "P3 Apocalypse prep: reserve 3 instants and hold Ley Lines 25s")
            .Run(PrepApocalypse);

        plan.AtPhaseTime(PhaseId, 118000, 2000)
            .Note("P3 尾段释放限制并优先站桩", "P3 final burn: release holds and PreferStay")
            .Run(FinalBurnP3);

        plan.OnMechanic("p3_40266_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P3 时间压缩·绝（Magical/Raidwide/Lethal）· 昏乱", "[D4] P3 Ultimate Relativity (Magical Raidwide / Lethal) - Addle")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3_40266_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P3 时间压缩·绝（Magical/Raidwide/Lethal）· 魔罩", "[D4] P3 Ultimate Relativity (Magical Raidwide / Lethal) - Manaward")
            .UseCommand("mit.self.manaward")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p3_40282_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P3 脉冲星震波（Magical/Raidwide/Lethal）· 昏乱", "[D4] P3 Shockwave Pulsar (Magical Raidwide / Lethal) - Addle")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();
    }

    private static void InitPhase3(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand(
            CmdSetTurretMode,
            (ArgMode, TimelineValue.FromUtf8String(ModeConservative)),
            (ArgDurationMs, TimelineValue.FromInt64(120_000)));
        ctx.InvokeCommand(
            CmdSetAddRetargetMode,
            (ArgMode, TimelineValue.FromUtf8String(ModeBossOnly)),
            (ArgDurationMs, TimelineValue.FromInt64(120_000)));
        ctx.SetTargetSwitchPolicy(TimelineTargetSwitchPolicy.WaitCastEnd, phaseBound: true);
        ctx.InvokeCommand(
            CmdSetAmPolicy,
            (ArgMode, TimelineValue.FromUtf8String(ModeConservative)),
            (ArgMinDistanceYalms, TimelineValue.FromFiniteDouble(6.0)),
            (ArgDurationMs, TimelineValue.FromInt64(60_000)));
        ctx.SetPreferredAmAllies(PreferredAllies, preferClosestInMask: true, ttlMs: 120_000, phaseBound: true);
    }

    private static void PrepUltimateRelativity(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand(
            CmdHoldLeyLines,
            (ArgDurationMs, TimelineValue.FromInt64(42_000)),
            (ArgReason, TimelineValue.FromUtf8String(ReasonMechanic)));
        ctx.InvokeCommand(
            CmdReserveInstants,
            (ArgMinCharges, TimelineValue.FromInt64(3)),
            (ArgDurationMs, TimelineValue.FromInt64(42_000)),
            (ArgPrefer, TimelineValue.FromUtf8String(PreferTriple)),
            (ArgAllowPolyOvercap, TimelineValue.FromBool(false)));
    }

    private static void BurstAfterRelativity(in CombatFrame frame, ITimelineJobContext ctx)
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

    private static void PrepApocalypse(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand(
            CmdReserveInstants,
            (ArgMinCharges, TimelineValue.FromInt64(3)),
            (ArgDurationMs, TimelineValue.FromInt64(40_000)),
            (ArgPrefer, TimelineValue.FromUtf8String(PreferAny)),
            (ArgAllowPolyOvercap, TimelineValue.FromBool(false)));
        ctx.InvokeCommand(
            CmdHoldLeyLines,
            (ArgDurationMs, TimelineValue.FromInt64(25_000)),
            (ArgReason, TimelineValue.FromUtf8String(ReasonMechanic)));
        ctx.InvokeCommand(
            CmdSetTurretMode,
            (ArgMode, TimelineValue.FromUtf8String(ModeConservative)),
            (ArgDurationMs, TimelineValue.FromInt64(90_000)));
        ctx.InvokeCommand(
            CmdSetAddRetargetMode,
            (ArgMode, TimelineValue.FromUtf8String(ModeBossOnly)),
            (ArgDurationMs, TimelineValue.FromInt64(90_000)));
    }

    private static void FinalBurnP3(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand(CmdReleaseLeyLines);
        ctx.InvokeCommand(CmdReleaseReserve);
        ctx.InvokeCommand(
            CmdSetAmPolicy,
            (ArgMode, TimelineValue.FromUtf8String(ModeConservative)),
            (ArgMinDistanceYalms, TimelineValue.FromFiniteDouble(6.0)),
            (ArgDurationMs, TimelineValue.FromInt64(45_000)));
    }
}
