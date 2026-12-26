using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.WhiteMage;

public sealed class P08_P7Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey TemperanceKey = new("temperance");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p7");

        plan.HoldBurstWindow("p7", 32840, 73112);
        plan.AllowBurstWindow("p7", 73112, 86330);

        plan.OnMechanic("p7_11101_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 烈焰碎击 · 全大赦", "[H1] Flaming Crush - Plenary Indulgence")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7_11147_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 究极 · 节制（落地判定）(Lv80+)", "[H1] Ultima - Temperance (Lv80+)")
            .Poll(TryUseTemperanceUltima);
        plan.OnMechanic("p7_11145_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 以太炸弹 · 礼仪之铃（就绪兜底）(Lv90+)", "[H1] Aetheroplasm - Liturgy of the Bell fallback if ready (Lv90+)")
            .Run(TryCastLiturgy);
        plan.OnMechanic("p7_11075_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 羽枪 · 水流幕 (ST) (Lv86+)", "[H1] Featherlance - Aquaveil (st) (Lv86+)")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7_11075_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 羽枪 · 神祝祷 (ST)", "[H1] Featherlance - Divine Benison (st)")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7_11101_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 烈焰碎击 · 全大赦", "[H2] Flaming Crush - Plenary Indulgence")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7_11147_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 究极 · 节制（落地判定）(Lv80+)", "[H2] Ultima - Temperance (Lv80+)")
            .Poll(TryUseTemperanceUltima);
        plan.OnMechanic("p7_11145_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 以太炸弹 · 礼仪之铃（就绪兜底）(Lv90+)", "[H2] Aetheroplasm - Liturgy of the Bell fallback if ready (Lv90+)")
            .Run(TryCastLiturgy);
        plan.OnMechanic("p7_11075_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 羽枪 · 水流幕 (ST) (Lv86+)", "[H2] Featherlance - Aquaveil (st) (Lv86+)")
            .UseCommand("mit.ally.aquaveil", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7_11075_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 羽枪 · 神祝祷 (ST)", "[H2] Featherlance - Divine Benison (st)")
            .UseCommand("mit.ally.benison", "target", TimelineValue.FromUtf8String("st"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7_11144_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 以太波动 · 沉稳咏唱防击退", "[H1] Aetheric Boom - Surecast (anti-KB)")
            .UseCommand("util.anti_kb");
        plan.OnMechanic("p7_11144_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 以太波动 · 沉稳咏唱防击退", "[H2] Aetheric Boom - Surecast (anti-KB)")
            .UseCommand("util.anti_kb");
    }

    private static void TryCastLiturgy(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand("mit.party.liturgy");
    }

    private static bool TryUseTemperanceUltima(in CombatFrame frame, ITimelineJobContext ctx)
    {
        var state = FrameQuery.Action(frame, TemperanceKey);
        if (state is { CooldownRemainingMs: > 95_000 })
            return true;
        if (state is not { IsUnlocked: true, IsOffCooldown: true })
            return false;
        ctx.InvokeCommand("mit.party.temperance");
        return true;
    }
}
