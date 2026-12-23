using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.BlackMage;

public sealed class P05_P5Script : ITimelineJobScript
{
    private const string PhaseId = "p5";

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
    private const string ModePreferMove = "prefer_move";
    private const string PreferAny = "any";
    private const string PreferTriple = "triple";
    private const string ReasonMechanic = "mechanic";

    private const PartyPositionMask PreferredAllies =
        PartyPositionMask.H2 | PartyPositionMask.D2 | PartyPositionMask.H1;

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases(PhaseId);

        plan.AllowBurstWindow(PhaseId, 0, 10605);
        plan.AllowBurstWindow(PhaseId, 113217, 133217);
        plan.AllowBurstWindow(PhaseId, 233217, 253217);
        plan.AllowBurstWindow(PhaseId, 353217, 363552);

        plan.OnPhaseEnter(PhaseId)
            .Note("P5 进场：保守炮台、仅打Boss与WaitCastEnd", "P5 enter: conservative turret, boss_only retarget, WaitCastEnd")
            .Run(InitPhase5);

        plan.OnMechanic("p5_40306_1", TimelineAnchor.Start, leadMs: 0, windowMs: 2000)
            .Note("P5 第一次光尘之剑：预留3瞬发、暂缓黑魔纹22s并优先移纹", "P5 Fulgent Blade #1 prep: reserve 3 instants, hold Ley Lines 22s, prefer_move Retrace")
            .Run(PrepFulgentBlade);

        plan.OnMechanic("p5_40317_1", TimelineAnchor.Start, leadMs: 2000, windowMs: 2000)
            .Note("P5 第一次光/暗之波涛：预留2瞬发并保持保守以太步", "P5 Polarizing Strikes #1 prep: reserve 2 instants and conservative AM")
            .Run(PrepPolarizingStrikes);

        plan.OnMechanic("p5_40326_1", TimelineAnchor.Start, leadMs: 2000, windowMs: 2000)
            .Note("P5 潘多拉魔盒：刷新炮台租约并站桩", "P5 Pandora's Box: refresh conservative turret leases and PreferStay")
            .Run(HandlePandorasBox);

        plan.OnMechanic("p5_40306_2", TimelineAnchor.Start, leadMs: 2000, windowMs: 2000)
            .Note("P5 第二次光尘之剑：预留3瞬发、暂缓黑魔纹22s并优先移纹", "P5 Fulgent Blade #2 prep: reserve 3 instants, hold Ley Lines 22s, prefer_move Retrace")
            .Run(PrepFulgentBlade);

        plan.OnMechanic("p5_40317_5", TimelineAnchor.Start, leadMs: 2000, windowMs: 2000)
            .Note("P5 第二次光/暗之波涛：预留2瞬发并保持保守以太步", "P5 Polarizing Strikes #2 prep: reserve 2 instants and conservative AM")
            .Run(PrepPolarizingStrikes);

        plan.AtPhaseTime(PhaseId, 225000, 2000)
            .Note("P5 狂暴前释放限制并优先站桩", "P5 enrage burn: release holds and PreferStay")
            .Run(EnrageBurnP5);

        plan.OnMechanic("p5_40311_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 第一次死亡轮回（连续分摊致命魔法AOE交昏乱）", "P5 Akh Morn (Magical Raidwide / Lethal) - Addle (party magic mitigation)")
            .UseCommand("mit.party.addle");
        plan.OnMechanic("p5_40315_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 第一次光与暗的孤翼（高伤点名死刑开魔罩自保）", "P5 Wings Dark and Light (Physical Tankbuster / Lethal) - Manaward (personal shield) [tank swap]")
            .UseCommand("mit.self.manaward");
        plan.OnMechanic("p5_40312_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 第二次死亡轮回（连续分摊致命魔法AOE交昏乱）", "P5 Akh Morn (Magical Raidwide / Lethal) - Addle (party magic mitigation)")
            .UseCommand("mit.party.addle");
        plan.OnMechanic("p5_40314_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 第二次光与暗的孤翼（高伤点名死刑开魔罩自保）", "P5 Wings Dark and Light (Physical Tankbuster / Lethal) - Manaward (personal shield)")
            .UseCommand("mit.self.manaward");
        plan.OnMechanic("p5_40312_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 第三次死亡轮回（狂暴前致命魔法AOE交昏乱）", "P5 Akh Morn (Magical Raidwide / Lethal) - Addle (party magic mitigation)")
            .UseCommand("mit.party.addle");
    }

    private static void InitPhase5(in CombatFrame frame, ITimelineJobContext ctx)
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

    private static void PrepFulgentBlade(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand(
            CmdReserveInstants,
            (ArgMinCharges, TimelineValue.FromInt64(3)),
            (ArgDurationMs, TimelineValue.FromInt64(26_000)),
            (ArgPrefer, TimelineValue.FromUtf8String(PreferTriple)),
            (ArgAllowPolyOvercap, TimelineValue.FromBool(true)));
        ctx.InvokeCommand(
            CmdHoldLeyLines,
            (ArgDurationMs, TimelineValue.FromInt64(22_000)),
            (ArgReason, TimelineValue.FromUtf8String(ReasonMechanic)));
        ctx.InvokeCommand(
            CmdSetRetracePolicy,
            (ArgMode, TimelineValue.FromUtf8String(ModePreferMove)),
            (ArgMinRemainingMs, TimelineValue.FromInt64(5_000)),
            (ArgDurationMs, TimelineValue.FromInt64(25_000)));
        ctx.SetTurretHoldPolicy(TimelineTurretHoldMode.AllowSlidecast, ttlMs: 20_000, phaseBound: true);
    }

    private static void PrepPolarizingStrikes(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand(
            CmdReserveInstants,
            (ArgMinCharges, TimelineValue.FromInt64(2)),
            (ArgDurationMs, TimelineValue.FromInt64(22_000)),
            (ArgPrefer, TimelineValue.FromUtf8String(PreferAny)),
            (ArgAllowPolyOvercap, TimelineValue.FromBool(true)));
        ctx.InvokeCommand(
            CmdSetAmPolicy,
            (ArgMode, TimelineValue.FromUtf8String(ModeConservative)),
            (ArgMinDistanceYalms, TimelineValue.FromFiniteDouble(6.0)),
            (ArgDurationMs, TimelineValue.FromInt64(35_000)));
        ctx.SetTurretHoldPolicy(TimelineTurretHoldMode.AllowSlidecast, ttlMs: 18_000, phaseBound: true);
    }

    private static void HandlePandorasBox(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand(CmdReleaseReserve);
        ctx.InvokeCommand(
            CmdSetTurretMode,
            (ArgMode, TimelineValue.FromUtf8String(ModeConservative)),
            (ArgDurationMs, TimelineValue.FromInt64(120_000)));
        ctx.InvokeCommand(
            CmdSetAddRetargetMode,
            (ArgMode, TimelineValue.FromUtf8String(ModeBossOnly)),
            (ArgDurationMs, TimelineValue.FromInt64(120_000)));
        ctx.SetTurretHoldPolicy(TimelineTurretHoldMode.PreferStay, ttlMs: 14_000, phaseBound: true);
        ctx.SetPreferredAmAllies(PreferredAllies, preferClosestInMask: true, ttlMs: 120_000, phaseBound: true);
    }

    private static void EnrageBurnP5(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand(CmdReleaseLeyLines);
        ctx.InvokeCommand(CmdReleaseReserve);
        ctx.InvokeCommand(
            CmdSetTurretMode,
            (ArgMode, TimelineValue.FromUtf8String(ModeConservative)),
            (ArgDurationMs, TimelineValue.FromInt64(45_000)));
        ctx.InvokeCommand(
            CmdSetAmPolicy,
            (ArgMode, TimelineValue.FromUtf8String(ModeConservative)),
            (ArgMinDistanceYalms, TimelineValue.FromFiniteDouble(6.0)),
            (ArgDurationMs, TimelineValue.FromInt64(45_000)));
        ctx.SetTurretHoldPolicy(TimelineTurretHoldMode.PreferStay, ttlMs: 40_000, phaseBound: true);
    }
}
