using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M12S.BlackMage;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1");

        plan.AllowBurstWindow("p1", 5000, 25000);
        plan.AllowBurstWindow("p1", 125000, 145000);

        plan.OnMechanic("p1_46295_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("补天之手：P1 首轮致命魔法全屏 AOE，起手爆发段内挂昏乱稳团血", "P1 The Fixer (Magical Raidwide / Lethal) - Addle (party magic mitigation) [opener]")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_46232_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("致命灾变：连续魔法高伤尾段，开启魔罩吸收 30% 最大生命伤害", "P1 Mortal Slayer (Magical Tankbuster / Lethal) - Manaward (personal shield) [finale, 2 hits]")
            .UseCommand("mit.self.manaward")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1_46295_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("补天之手：P1 二轮致命魔法全屏 AOE，昏乱转好即交覆盖 15s 减伤", "P1 The Fixer (Magical Raidwide / Lethal) - Addle (party magic mitigation)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();
    }
}
