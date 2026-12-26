using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.RedMage;

public sealed class P08_P7Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p7");

        plan.HoldBurstWindow("p7", 29754, 84086);
        plan.AllowBurstWindow("p7", 84086, 104086);
        plan.AllowBurstWindow("p7", 143550, 151550);
        plan.AllowBurstWindow("p7", 204086, 224086);
        plan.AllowBurstWindow("p7", 263550, 271550);

        plan.OnMechanic("p7_28058_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P7 十亿核爆剑（Magical/Raidwide/Lethal）· 昏乱 · 法系昏乱(魔法)", "[D4] P7 Gigaflare's Edge (Magical Raidwide / Lethal) - Addle - caster Addle (Magical)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd()
            .Confirm("addle", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_28058_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P7 十亿核爆剑（Magical/Raidwide/Lethal）· 抗死", "[D4] P7 Gigaflare's Edge (Magical Raidwide / Lethal) - Magick Barrier")
            .UseCommand("mit.party.magick_barrier")
            .RetryUntilWindowEnd()
            .Confirm("magick-barrier", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_29453_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P7 死亡轮回剑（Magical/Raidwide/Medium）· 昏乱 · 法系昏乱(魔法)", "[D4] P7 Akh Morn's Edge (Magical Raidwide / Medium) - Addle - caster Addle (Magical)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd()
            .Confirm("addle", timeoutMs: 4000, phaseBound: true);
    }
}
