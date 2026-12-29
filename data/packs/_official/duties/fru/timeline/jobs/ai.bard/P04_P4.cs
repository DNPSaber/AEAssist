using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Fru.Bard;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4", "p4-end");

        plan.AllowBurstWindow("p4", 11_808, 31_808);
        plan.HoldBurstWindow("p4", 104_891, 153_733);
        plan.AllowBurstWindow("p4", 153_733, 160_516);

        plan.OnMechanic("p4_40250_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P4 无尽顿悟（Magical/Raidwide/Lethal）· 行吟", "[D3] P4 Morn Afah (Magical Raidwide / Lethal) - Troubadour")
            .UseCommand("mit.party.troubadour")
            .RetryUntilWindowEnd()
            .Confirm("troubadour", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_40229_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P4 神圣之翼（Magical/Raidwide/Medium）· 防击退 · 时间结晶风击退可选防击退（按团队L形/正攻时机微调）", "[D3] P4 Hallowed Wings (Magical Raidwide / Medium) - Anti-KB - Optional CT wind knockback immunity (adjust per strat timing)")
            .Run(TryAntiKb);

        plan.OnMechanic("p4_40250_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P4 无尽顿悟（Magical/Raidwide/Lethal）· 大地神的抒情恋歌", "[D3] P4 Morn Afah (Magical Raidwide / Lethal) - Nature's Minne")
            .UseCommand("mit.party.natures_minne")
            .RetryUntilWindowEnd()
            .Confirm("natures-minne", timeoutMs: 4000, phaseBound: true);
    }

    private static void TryAntiKb(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand("util.anti_kb");
    }
}
