using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.BlackMage;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 22397, 42397);
        plan.AllowBurstWindow("p4", 142397, 162397);

        plan.OnMechanic("p4_46510_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("极限火蛇夺浪：终盘致命双蛇魔法大 AOE，提前挂昏乱覆盖合击", "P4 Xtreme Firesnaking (Magical Raidwide / Lethal) - Addle (party magic mitigation) [finale]")
            .UseCommand("mit.party.addle");
        plan.OnMechanic("p4_46586_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("立式水浪：致命高伤判定，开启魔罩吸收 30% 最大生命伤害", "P4 Vertical Plunge (Magical Tankbuster / Lethal) - Manaward (personal shield)")
            .UseCommand("mit.self.manaward");
    }
}
