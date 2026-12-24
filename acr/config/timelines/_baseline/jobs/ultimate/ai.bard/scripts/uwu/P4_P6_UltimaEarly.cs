using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Bard;

public sealed class P4_P6_UltimaEarlyScript : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4", "p5", "p6");

        plan.AtPhaseTime("p4", 33_357, windowMs: 2000)
            .Note("P4 究极转场不可选中，暂缓爆发至一运开场", "P4 Ultima intermission untargetable — hold burst for P5 Predation opener")
            .HoldBurst(maxDurationMs: 49_841, phaseBound: true);

        plan.OnMechanic("p4", "p4_11147_1", TimelineAnchor.Impact, leadMs: 11_000, windowMs: 2000)
            .Note("P4 究极（转场不可选中前先开行吟覆盖究极判定）", "P4 Ultima (Magical Raidwide / Lethal) - Troubadour (party mitigation) [intermission]")
            .UseCommand("mit.party.troubadour")
            .RetryUntilWindowEnd()
            .Confirm("troubadour", timeoutMs: 4000, phaseBound: true);

        plan.AllowBurstWindow("p5", 74_000, 94_000);

        plan.OnMechanic("p5", "p5_11092_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P5 一运尾段寒风之啸（致命AOE交行吟）", "P5 Mistral Shriek (Magical Raidwide / Lethal) - Troubadour (party mitigation) [finale]")
            .UseCommand("mit.party.troubadour")
            .RetryUntilWindowEnd()
            .Confirm("troubadour", timeoutMs: 4000, phaseBound: true);

        plan.AllowBurstWindow("p6", 38_000, 44_000);

        plan.OnMechanic("p6", "p6_11137_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P6 二运以太炸弹（高伤AOE交大地神增疗）", "P6 Aetheroplasm (Magical Raidwide / High) - Nature's Minne (party healing boost)")
            .UseCommand("mit.party.natures_minne")
            .RetryUntilWindowEnd()
            .Confirm("natures-minne", timeoutMs: 4000, phaseBound: true);
    }
}
