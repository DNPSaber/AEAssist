using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Dancer;

public sealed class P04_P4Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey ImprovisationKey = new("improvisation");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4", "p4-end");

        plan.AllowBurstWindow("p4", 11808, 31808);
        plan.AllowBurstWindow("p4", 64068, 72068);
        plan.HoldBurstWindow("p4", 104891, 153733);
        plan.AllowBurstWindow("p4", 153733, 160516);

        plan.OnMechanic("p4_40250_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P4 无尽顿悟（Magical/Raidwide/Lethal）· 防守之桑巴", "[D3] P4 Morn Afah (Magical Raidwide / Lethal) - Shield Samba")
            .UseCommand("mit.party.shield_samba")
            .RetryUntilWindowEnd()
            .Confirm("shield-samba", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_40280_1", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P4 黑暗暴风（Magical/Raidwide/Lethal）· 治疗之华尔兹", "[D3] P4 Dark Blizzard III (Magical Raidwide / Lethal) - Curing Waltz")
            .UseCommand("mit.party.curing_waltz")
            .RetryUntilWindowEnd();

        plan.OnMechanic("p4_40229_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P4 神圣之翼（Magical/Raidwide/Medium）· 防击退 · 时间结晶风击退可选防击退（按团队L形/正攻时机微调）", "[D3] P4 Hallowed Wings (Magical Raidwide / Medium) - Anti-KB - Optional CT wind knockback immunity (adjust per strat timing)")
            .Run(TryAntiKb);

        plan.OnMechanic("p4_40250_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P4 无尽顿悟（Magical/Raidwide/Lethal）· 即兴表演", "[D3] P4 Morn Afah (Magical Raidwide / Lethal) - Improvisation")
            .Run(TryImprovisation);
    }

    private static void TryImprovisation(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.ActionReady(in frame, ImprovisationKey))
            ctx.InvokeCommand("mit.party.improvisation");
    }

    private static void TryAntiKb(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand("util.anti_kb");
    }
}
