using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Warrior;

public sealed class P08_P7Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p7");

        plan.HoldBurstWindow("p7", 29754, 84086);
        plan.AllowBurstWindow("p7", 84086, 99086);
        plan.AllowBurstWindow("p7", 143550, 151550);
        plan.AllowBurstWindow("p7", 204086, 219086);
        plan.AllowBurstWindow("p7", 263550, 271550);

        plan.OnMechanic("p7_28064_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 三剑一体（首轮一刀高伤平A开铁壁）", "P7 Trinity (Magical Tankbuster / High) - Rampart (20% personal mitigation) [tank swap]")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_28063_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P7 三剑一体（首轮一刀补原初的血气）", "P7 Trinity (Magical Tankbuster / High) - Bloodwhetting (personal mitigation & heal) [tank swap]")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7_29454_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 死亡轮回剑（首轮分摊死刑开复仇）", "P7 Akh Morn's Edge (Magical Tankbuster / High) - Damnation (major personal mitigation) [tank swap]")
            .UseCommand("mit.self.vengeance")
            .RetryUntilWindowEnd()
            .Confirm("vengeance", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_28065_4", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P7 三剑一体（二轮二刀高伤平A开原初的血气）", "P7 Trinity (Physical Tankbuster / High) - Bloodwhetting (personal mitigation & heal)")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_28058_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 十亿核爆剑（首轮致命全团AOE交雪仇）", "P7 Gigaflare's Edge (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_28063_5", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P7 三剑一体（三轮一刀高伤平A开原初的血气）", "P7 Trinity (Magical Tankbuster / High) - Bloodwhetting (personal mitigation & heal) [tank swap]")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_28063_7", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P7 三剑一体（四轮一刀开战栗抬血线）", "P7 Trinity (Magical Tankbuster / High) - Thrill of Battle (max HP & healing boost) [tank swap]")
            .UseCommand("mit.self.thrill")
            .RetryUntilWindowEnd()
            .Confirm("thrill-of-battle", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_28063_8", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P7 三剑一体（四轮二刀给搭档原初的闪光）", "P7 Trinity (Magical Tankbuster / High) - Nascent Flash on co-tank [tank swap]")
            .Poll(TryNascentFlashP7);
        plan.OnMechanic("p7_28065_10", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P7 三剑一体（五轮二刀开原初的血气）", "P7 Trinity (Physical Tankbuster / High) - Bloodwhetting (personal mitigation & heal)")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7_28058_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 十亿核爆剑（二轮致命全团AOE交雪仇）", "P7 Gigaflare's Edge (Magical Raidwide / Lethal) - Reprisal (party mitigation)")
            .UseCommand("mit.party.reprisal")
            .RetryUntilWindowEnd()
            .Confirm("reprisal", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_28065_11", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P7 三剑一体（六轮一刀开原初的血气）", "P7 Trinity (Physical Tankbuster / High) - Bloodwhetting (personal mitigation & heal)")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_28055_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 死亡轮回剑（三轮致命死刑开铁壁）", "P7 Akh Morn's Edge (Magical Tankbuster / Lethal) - Rampart (20% personal mitigation) [tank swap, 6 hits]")
            .UseCommand("mit.self.rampart")
            .RetryUntilWindowEnd()
            .Confirm("rampart", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_28055_3", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("P7 死亡轮回剑（三轮致命死刑补原初的血气）", "P7 Akh Morn's Edge (Magical Tankbuster / Lethal) - Bloodwhetting (personal mitigation & heal) [tank swap, 6 hits]")
            .UseCommand("mit.self.bloodwhetting")
            .RetryUntilWindowEnd()
            .Confirm("raw-intuition", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p7_28064_15", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P7 三剑一体（八轮收尾致命平A开复仇）", "P7 Trinity (Magical Tankbuster / Lethal) - Damnation (major personal mitigation) [finale]")
            .UseCommand("mit.self.vengeance")
            .RetryUntilWindowEnd();
    }

    private static readonly ActionCatalogKey NascentFlashKey = new("nascent-flash");

    private static bool TryNascentFlashP7(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (!FrameQuery.ActionReadyForExplicitTarget(in frame, NascentFlashKey))
            return false;

        ctx.InvokeCommand("mit.ally.nascent_flash");
        return true;
    }
}
