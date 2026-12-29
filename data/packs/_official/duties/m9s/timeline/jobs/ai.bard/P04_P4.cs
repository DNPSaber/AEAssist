using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M9S.Bard;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 74_607, 94_607);
        plan.AllowBurstWindow("p4", 194_607, 214_607);

        plan.OnMechanic("p4", "p4_45936_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 致命的闭幕曲 (魔法全屏/致命) · 行吟90s团减", "[D3] P4 Finale Fatale (Magical Raidwide/Lethal) - Troubadour")
            .UseCommand("mit.party.troubadour")
            .RetryUntilWindowEnd()
            .Confirm("troubadour", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_45955_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 粗暴之雨 (魔法收尾AOE/中伤) · 行吟90s团减", "[D3] P4 Brutal Rain (Magical Raidwide/Med, finale) - Troubadour")
            .UseCommand("mit.party.troubadour")
            .RetryUntilWindowEnd()
            .Confirm("troubadour", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_45956_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 魅亡之音2 (魔法全屏/高伤) · 大地神增疗", "[D3] P4 Killer Voice 2 (Magical Raidwide/High) - Nature's Minne")
            .UseCommand("mit.party.natures_minne")
            .RetryUntilWindowEnd()
            .Confirm("natures-minne", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4", "p4_45985_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] 血锁牢狱 (魔法全屏/高伤) · 大地神增疗", "[D3] P4 Bloody Bondage (Magical Raidwide/High, 2 hits) - Nature's Minne")
            .UseCommand("mit.party.natures_minne")
            .RetryUntilWindowEnd()
            .Confirm("natures-minne", timeoutMs: 4000, phaseBound: true);
    }
}
