using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M11S.Ninja;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 19312, 34312);
        plan.AllowBurstWindow("p3", 79312, 87312);
        plan.AllowBurstWindow("p3", 139312, 154312);
        plan.AllowBurstWindow("p3", 199312, 207312);
        plan.AllowBurstWindow("p3", 259312, 274312);
        plan.AllowBurstWindow("p3", 319312, 327312);
        plan.AllowBurstWindow("p3", 379312, 394312);

        plan.OnMechanic("p3_46122_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("举世无双的霸王 (全场AOE · 物理/致命) — 牵制", "P3 One and Only (Physical Raidwide / Lethal) - Feint (party physical mitigation)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_46138_2", TimelineAnchor.Impact, leadMs: 13000, windowMs: 2000)
            .Note("大火 (全场AOE · 魔法/致命) — 提前残影自保", "P3 Fearsome Fireball (Magical Raidwide / Lethal) - Shade Shift (personal shield)")
            .UseCommand("mit.self.shade_shift")
            .RetryUntilWindowEnd()
            .Confirm("shade-shift", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_47760_1", TimelineAnchor.Impact, leadMs: 6500, windowMs: 2000)
            .Note("绝命分断击 (全场AOE · 物理/致命) — 提前牵制", "P3 Flatliner (Physical Raidwide / Lethal) - Feint (party physical mitigation)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_46153_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("重陨石 (多段AOE · 魔法/致命) — 残影自保", "P3 Massive Meteor (Magical Multi-Hit / Lethal) - Shade Shift (personal shield) [8 hits]")
            .UseCommand("mit.self.shade_shift")
            .RetryUntilWindowEnd()
            .Confirm("shade-shift", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_46086_1", TimelineAnchor.Impact, leadMs: 5500, windowMs: 2000)
            .Note("天顶的主宰 (全场AOE · 物理/致命) — 提前牵制", "P3 Crown of Arcadia (Physical Raidwide / Lethal) - Feint (party physical mitigation)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_46169_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("王者陨石震 (多段AOE · 魔法/高伤) — 残影自保", "P3 Majestic Meteowrath (Magical Multi-Hit / High) - Shade Shift (personal shield) [4 hits]")
            .UseCommand("mit.self.shade_shift")
            .RetryUntilWindowEnd()
            .Confirm("shade-shift", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p3_46086_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("天顶的主宰 (全场AOE · 物理/致命) — 牵制", "P3 Crown of Arcadia (Physical Raidwide / Lethal) - Feint (party physical mitigation)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
    }
}
