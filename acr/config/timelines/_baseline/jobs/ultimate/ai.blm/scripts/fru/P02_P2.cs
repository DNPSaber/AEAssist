using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.BlackMage;

public sealed class P02_P2Script : ITimelineJobScript
{
    private const string PhaseId = "p2";
    private const uint IceVeilDataId = 17829u;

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
    private const string ModeBossOnly = "boss_only";
    private const string ModeLazy = "lazy";
    private const string ModePreferMove = "prefer_move";
    private const string PreferAny = "any";
    private const string PreferTriple = "triple";
    private const string ReasonDowntime = "downtime";
    private const string ReasonMechanic = "mechanic";

    private const PartyPositionMask PreferredAllies =
        PartyPositionMask.H2 | PartyPositionMask.D2 | PartyPositionMask.ST;

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases(PhaseId);

        plan.AllowBurstWindow(PhaseId, 77047, 97047);
        plan.HoldBurstWindow(PhaseId, 179036, 204787);
        plan.AllowBurstWindow(PhaseId, 204787, 224787);

        plan.OnPhaseEnter(PhaseId)
            .Note("P2 进场：保守炮台、读条结束切目标、仅打Boss与保守以太步", "P2 enter: conservative turret, WaitCastEnd, boss_only retarget, preferred AM allies")
            .Run(InitPhase2);

        plan.AtPhaseTime(PhaseId, 18000, 2000)
            .Note("P2 钻石星尘前置预留瞬发并暂缓黑魔纹（避开p2_40197_1昏乱监听）", "P2 Diamond Dust prep via AtPhaseTime: reserve instants and hold Ley Lines")
            .Run(PrepDiamondDust);

        plan.AtPhaseTime(PhaseId, 77000, 2000)
            .Note("P2 镜中奇遇爆发期释放限制并优先移纹", "P2 Mirror, Mirror burst: release holds, prefer_move Retrace, PreferStay")
            .Run(ReturnMirrorMirror);

        plan.AtPhaseTime(PhaseId, 114000, 2000)
            .Note("P2 光之失控安全优先、暂缓黑魔纹并预留3瞬发", "P2 Light Rampant prep: conservative turret, hold Ley Lines, reserve 3 instants")
            .Run(PrepLightRampant);

        plan.AtPhaseTime(PhaseId, 179000, 2000)
            .Note("P2 绝对零度上天前暂缓黑魔纹并清除预站位", "P2 intermission jump: hold Ley Lines 26s and clear pre-position")
            .Run(PrepIntermissionJump);

        plan.AtPhaseTime(PhaseId, 205000, 2000)
            .Note("P2.5 冰晶转火：惰性切目标、LazyTurret与宽松中场预站位", "P2.5 intermission: lazy add retarget 45s, LazyTurret, wide center pre-position")
            .Run(InitIntermissionP25);

        plan.AtPhaseTime(PhaseId, 211200, 12000)
            .Note("P2.5 永久冰晶(17829)可选后请求切换目标（遵循LazyTurret）", "P2.5 request Ice Veil (17829) target once targetable under LazyTurret")
            .Poll(TryTargetIceVeil);

        plan.OnMechanic("p2_40191_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 开场四剑斩（强死刑分摊开魔罩自保）", "P2 Quadruple Slap (Physical Tankbuster / Lethal) - Manaward (personal shield) [opener, tank swap]")
            .UseCommand("mit.self.manaward");
        plan.OnMechanic("p2_40197_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 钻石星尘（一运前置致命魔法AOE交昏乱）", "P2 Diamond Dust (Magical Raidwide / Lethal) - Addle (party magic mitigation)")
            .UseCommand("mit.party.addle");
        plan.OnMechanic("p2_40212_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 光之失控（三运前置致命魔法AOE交昏乱）", "P2 Light Rampant (Magical Raidwide / Lethal) - Addle (party magic mitigation)")
            .UseCommand("mit.party.addle");
        plan.OnMechanic("p2_40218_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 光流侵蚀（光爆期间点名开魔罩自保）", "P2 Luminous Hammer (Magical Tankbuster / Medium) - Manaward (personal shield) [8 hits]")
            .UseCommand("mit.self.manaward");
        plan.OnMechanic("p2_40226_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P2 融合光波（光暗结晶后群体致命魔法AOE交昏乱）", "P2 Junction (Magical Raidwide / Lethal) - Addle (party magic mitigation)")
            .UseCommand("mit.party.addle");
    }

    private static void InitPhase2(in CombatFrame frame, ITimelineJobContext ctx)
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

    private static void PrepDiamondDust(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand(
            CmdReserveInstants,
            (ArgMinCharges, TimelineValue.FromInt64(2)),
            (ArgDurationMs, TimelineValue.FromInt64(15_000)),
            (ArgPrefer, TimelineValue.FromUtf8String(PreferAny)),
            (ArgAllowPolyOvercap, TimelineValue.FromBool(true)));
        ctx.InvokeCommand(
            CmdHoldLeyLines,
            (ArgDurationMs, TimelineValue.FromInt64(48_000)),
            (ArgReason, TimelineValue.FromUtf8String(ReasonDowntime)));
        ctx.SetTurretHoldPolicy(TimelineTurretHoldMode.AllowSlidecast, ttlMs: 12_000, phaseBound: true);
    }

    private static void ReturnMirrorMirror(in CombatFrame frame, ITimelineJobContext ctx)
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
        ctx.SetTurretHoldPolicy(TimelineTurretHoldMode.PreferStay, ttlMs: 12_000, phaseBound: true);
        ctx.SetPreferredAmAllies(PreferredAllies, preferClosestInMask: true, ttlMs: 120_000, phaseBound: true);
    }

    private static void PrepLightRampant(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand(
            CmdSetTurretMode,
            (ArgMode, TimelineValue.FromUtf8String(ModeConservative)),
            (ArgDurationMs, TimelineValue.FromInt64(120_000)));
        ctx.InvokeCommand(
            CmdSetAddRetargetMode,
            (ArgMode, TimelineValue.FromUtf8String(ModeBossOnly)),
            (ArgDurationMs, TimelineValue.FromInt64(90_000)));
        ctx.InvokeCommand(
            CmdHoldLeyLines,
            (ArgDurationMs, TimelineValue.FromInt64(42_000)),
            (ArgReason, TimelineValue.FromUtf8String(ReasonMechanic)));
        ctx.InvokeCommand(
            CmdReserveInstants,
            (ArgMinCharges, TimelineValue.FromInt64(3)),
            (ArgDurationMs, TimelineValue.FromInt64(20_000)),
            (ArgPrefer, TimelineValue.FromUtf8String(PreferTriple)),
            (ArgAllowPolyOvercap, TimelineValue.FromBool(true)));
        ctx.SetTurretHoldPolicy(TimelineTurretHoldMode.ImmediateMove, ttlMs: 16_000, phaseBound: true);
    }

    private static void PrepIntermissionJump(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand(
            CmdHoldLeyLines,
            (ArgDurationMs, TimelineValue.FromInt64(26_000)),
            (ArgReason, TimelineValue.FromUtf8String(ReasonDowntime)));
        ctx.InvokeCommand(CmdReleaseReserve);
        ctx.ClearTurretPrePosition();
    }

    private static void InitIntermissionP25(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand(CmdReleaseLeyLines);
        ctx.InvokeCommand(
            CmdSetTurretMode,
            (ArgMode, TimelineValue.FromUtf8String(ModeConservative)),
            (ArgDurationMs, TimelineValue.FromInt64(70_000)));
        ctx.InvokeCommand(
            CmdSetAddRetargetMode,
            (ArgMode, TimelineValue.FromUtf8String(ModeLazy)),
            (ArgDurationMs, TimelineValue.FromInt64(45_000)));
        ctx.SetTargetSwitchPolicy(TimelineTargetSwitchPolicy.LazyTurret, phaseBound: true);
        ctx.SetTurretPrePosition(100.0f, 100.0f, toleranceYalms: 8.0f, ttlMs: 8_000, phaseBound: true);
        ctx.InvokeCommand(
            CmdSetAmPolicy,
            (ArgMode, TimelineValue.FromUtf8String(ModeConservative)),
            (ArgMinDistanceYalms, TimelineValue.FromFiniteDouble(6.0)),
            (ArgDurationMs, TimelineValue.FromInt64(60_000)));
        ctx.SetPreferredAmAllies(PreferredAllies, preferClosestInMask: true, ttlMs: 65_000, phaseBound: true);
    }

    private static bool TryTargetIceVeil(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (!frame.TryFindEnemyByDataId(IceVeilDataId, out var iceVeil))
            return false;

        ctx.RequestTarget(iceVeil.ObjectId, ttlMs: 5_000);
        return true;
    }
}
