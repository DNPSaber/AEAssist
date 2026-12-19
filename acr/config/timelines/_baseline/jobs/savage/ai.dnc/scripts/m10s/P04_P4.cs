using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.Dancer;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 22397, 42397);
        plan.AllowBurstWindow("p4", 82397, 90397);
        plan.AllowBurstWindow("p4", 142397, 162397);

        plan.OnMechanic("p4_44487_5", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .Note("混合爆破 · 魔法全屏中伤 → 治疗之华尔兹", "P4 Scathing Steam (Magical Raidwide / Medium) - Curing Waltz (party heal)")
            .UseCommand("mit.party.curing_waltz")
            .Confirm("curing-waltz", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_46521_2", TimelineAnchor.Impact, leadMs: 500, windowMs: 2000)
            .Note("斗志昂扬 · 魔法全屏中伤 → 治疗之华尔兹", "P4 Divers' Dare (Magical Raidwide / Medium) - Curing Waltz (party heal)")
            .UseCommand("mit.party.curing_waltz")
            .Confirm("curing-waltz", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p4_46510_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("极限火蛇夺浪 · 魔法全屏致命 → 守卫之桑巴", "P4 Xtreme Firesnaking (Magical Raidwide / Lethal) - Shield Samba (party mitigation)")
            .UseCommand("mit.party.shield_samba")
            .Confirm("shield-samba", timeoutMs: 4000, phaseBound: true);
    }
}
