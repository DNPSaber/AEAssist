using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.BlackMage;

public sealed class P04_P4Script : ITimelineJobScript
{
    private const string PhaseId = "p4";
    private const string PhaseEndId = "p4-end";

    private const string CmdReserveInstants = "blm.reserve_instants";
    private const string CmdReleaseReserve = "blm.release_reserve";
    private const string CmdHoldLeyLines = "blm.hold_leylines";
    private const string CmdReleaseLeyLines = "blm.release_leylines";
    private const string CmdSetRetracePolicy = "blm.set_retrace_policy";
    private const string CmdSetAmPolicy = "blm.set_am_policy";
    private const string CmdSetTurretMode = "blm.set_turret_mode";
    private const string CmdSetAddRetargetMode = "blm.set_add_retarget_mode";

    private const string ArgMode = "mode";
    private const string ArgDurationMs = "duration_ms";
    private const string ArgMinCharges = "min_charges";
    private const string ArgPrefer = "prefer";
    private const string ArgAllowPolyOvercap = "allow_poly_overcap";
    private const string ArgReason = "reason";
    private const string ArgMinRemainingMs = "min_remaining_ms";
    private const string ArgMinDistanceYalms = "min_distance_yalms";

    private const string ModeConservative = "conservative";
    private const string ModeLazy = "lazy";
    private const string ModePreferMove = "prefer_move";
    private const string PreferTriple = "triple";
    private const string ReasonMechanic = "mechanic";

    private const PartyPositionMask PreferredAllies =
        PartyPositionMask.H2 | PartyPositionMask.D2 | PartyPositionMask.H1;

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases(PhaseId, PhaseEndId);

        plan.AllowBurstWindow(PhaseId, 11808, 31808);
        plan.HoldBurstWindow(PhaseId, 104891, 153733);
        plan.AllowBurstWindow(PhaseId, 153733, 160516);

        plan.OnPhaseEnter(PhaseId)
            .Note("P4 进场：双目标保守炮台、惰性切目标（租约120s上限，二运刷新）与LazyTurret", "P4 enter: conservative turret, lazy add retarget (120s cap, refreshed at CT), LazyTurret for duo bosses 17833/17835")
            .Run(InitPhase4);

        plan.OnMechanic("p4_40239_1", TimelineAnchor.Start, leadMs: 2000, windowMs: 2000)
            .Note("P4 光与暗的龙诗：暂缓黑魔纹35s并预留3瞬发", "P4 Darklit Dragonsong prep: hold Ley Lines 35s and reserve 3 instants")
            .Run(PrepDarklitDragonsong);

        plan.AtPhaseTime(PhaseId, 66000, 2000)
            .Note("P4 一运结束释放限制并优先移纹", "P4 post-Darklit release holds and prefer_move Retrace")
            .Run(ReleaseAfterDarklit);

        plan.OnMechanic("p4_40298_1", TimelineAnchor.Start, leadMs: 2000, windowMs: 2000)
            .Note("P4 时间结晶：保守炮台、刷新惰性切目标、暂缓黑魔纹50s并预留4瞬发", "P4 Crystallize Time prep: refresh lazy retarget, hold Ley Lines 50s, reserve 4 instants, ImmediateMove")
            .Run(PrepCrystallizeTime);

        plan.AtPhaseTime(PhaseId, 142000, 2000)
            .Note("P4 返场释放限制并优先站桩", "P4 final burn: release holds and PreferStay")
            .Run(FinalBurnP4);

        plan.OnMechanic("p4_40250_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P4 无尽顿悟（Magical/Raidwide/Lethal）· 昏乱", "[D4] P4 Morn Afah (Magical Raidwide / Lethal) - Addle")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_40280_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P4 黑暗暴风（Magical/Raidwide/Lethal）· 魔罩", "[D4] P4 Dark Blizzard III (Magical Raidwide / Lethal) - Manaward")
            .UseCommand("mit.self.manaward")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_40229_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P4 神圣之翼（Magical/Raidwide/Medium）· 防击退 · 时间结晶风击退可选防击退（按团队L形/正攻时机微调）", "[D4] P4 Hallowed Wings (Magical Raidwide / Medium) - Anti-KB - Optional CT wind knockback immunity (adjust per strat timing)")
            .Run(TryAntiKb);
    }

    private static void InitPhase4(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand(
            CmdSetTurretMode,
            (ArgMode, TimelineValue.FromUtf8String(ModeConservative)),
            (ArgDurationMs, TimelineValue.FromInt64(120_000)));
        ctx.InvokeCommand(
            CmdSetAddRetargetMode,
            (ArgMode, TimelineValue.FromUtf8String(ModeLazy)),
            (ArgDurationMs, TimelineValue.FromInt64(120_000)));
        ctx.SetTargetSwitchPolicy(TimelineTargetSwitchPolicy.LazyTurret, phaseBound: true);
        ctx.InvokeCommand(
            CmdSetAmPolicy,
            (ArgMode, TimelineValue.FromUtf8String(ModeConservative)),
            (ArgMinDistanceYalms, TimelineValue.FromFiniteDouble(6.0)),
            (ArgDurationMs, TimelineValue.FromInt64(60_000)));
        ctx.SetPreferredAmAllies(PreferredAllies, preferClosestInMask: true, ttlMs: 120_000, phaseBound: true);
    }

    private static void PrepDarklitDragonsong(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand(
            CmdHoldLeyLines,
            (ArgDurationMs, TimelineValue.FromInt64(35_000)),
            (ArgReason, TimelineValue.FromUtf8String(ReasonMechanic)));
        ctx.InvokeCommand(
            CmdReserveInstants,
            (ArgMinCharges, TimelineValue.FromInt64(3)),
            (ArgDurationMs, TimelineValue.FromInt64(35_000)),
            (ArgPrefer, TimelineValue.FromUtf8String(PreferTriple)),
            (ArgAllowPolyOvercap, TimelineValue.FromBool(false)));
    }

    private static void ReleaseAfterDarklit(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand(CmdReleaseLeyLines);
        ctx.InvokeCommand(CmdReleaseReserve);
        ctx.InvokeCommand(
            CmdSetRetracePolicy,
            (ArgMode, TimelineValue.FromUtf8String(ModePreferMove)),
            (ArgMinRemainingMs, TimelineValue.FromInt64(5_000)),
            (ArgDurationMs, TimelineValue.FromInt64(20_000)));
        ctx.InvokeCommand(
            CmdSetAmPolicy,
            (ArgMode, TimelineValue.FromUtf8String(ModeConservative)),
            (ArgMinDistanceYalms, TimelineValue.FromFiniteDouble(6.0)),
            (ArgDurationMs, TimelineValue.FromInt64(60_000)));
    }

    private static void PrepCrystallizeTime(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand(
            CmdSetTurretMode,
            (ArgMode, TimelineValue.FromUtf8String(ModeConservative)),
            (ArgDurationMs, TimelineValue.FromInt64(90_000)));
        ctx.InvokeCommand(
            CmdSetAddRetargetMode,
            (ArgMode, TimelineValue.FromUtf8String(ModeLazy)),
            (ArgDurationMs, TimelineValue.FromInt64(90_000)));
        ctx.InvokeCommand(
            CmdHoldLeyLines,
            (ArgDurationMs, TimelineValue.FromInt64(50_000)),
            (ArgReason, TimelineValue.FromUtf8String(ReasonMechanic)));
        ctx.InvokeCommand(
            CmdReserveInstants,
            (ArgMinCharges, TimelineValue.FromInt64(4)),
            (ArgDurationMs, TimelineValue.FromInt64(50_000)),
            (ArgPrefer, TimelineValue.FromUtf8String(PreferTriple)),
            (ArgAllowPolyOvercap, TimelineValue.FromBool(false)));
        ctx.SetPreferredAmAllies(PreferredAllies, preferClosestInMask: true, ttlMs: 90_000, phaseBound: true);
    }

    private static void FinalBurnP4(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand(CmdReleaseLeyLines);
        ctx.InvokeCommand(CmdReleaseReserve);
        ctx.InvokeCommand(
            CmdSetAmPolicy,
            (ArgMode, TimelineValue.FromUtf8String(ModeConservative)),
            (ArgMinDistanceYalms, TimelineValue.FromFiniteDouble(6.0)),
            (ArgDurationMs, TimelineValue.FromInt64(30_000)));
    }

    private static void TryAntiKb(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand("util.anti_kb");
    }
}
