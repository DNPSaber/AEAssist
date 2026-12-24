using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M12S.BlackMage;

public sealed class P02_P2Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p2");

        plan.AllowBurstWindow("p2", 34849, 54849);
        plan.AllowBurstWindow("p2", 154849, 174849);

        plan.OnMechanic("p2_46251_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("分裂灾变：P2 上天落地后致命魔法判定，提前开魔罩自保", "P2 Split Scourge (Magical Tankbuster / Lethal) - Manaward (personal shield) [post-retarget]")
            .UseCommand("mit.self.manaward")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_46295_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("补天之手：P2 致命魔法全屏 AOE，目标可攻击后及时挂昏乱减伤", "P2 The Fixer (Magical Raidwide / Lethal) - Addle (party magic mitigation)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_44489_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("喋血：P2 后半致命魔法全屏 AOE，昏乱转好覆盖连续治疗压力", "P2 Slaughtershed (Magical Raidwide / Lethal) - Addle (party magic mitigation)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p2_47559_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("追猎重击：P2 末段击退判定，交沉稳咏唱防击退保住读条", "P2 Raptor Knuckles (Physical Knockback / Medium) - Surecast (knockback immunity)")
            .UseCommand("util.anti_kb");
    }
}
