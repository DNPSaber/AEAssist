using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M12S.Samurai;

public sealed class P03_P3Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey ThirdEyeKey = new("third-eye");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 34849, 49849);
        plan.AllowBurstWindow("p3", 94849, 102849);
        plan.AllowBurstWindow("p3", 154849, 169849);
        plan.AllowBurstWindow("p3", 214849, 222849);
        plan.AllowBurstWindow("p3", 274849, 289849);
        plan.AllowBurstWindow("p3", 334849, 342849);
        plan.AllowBurstWindow("p3", 394849, 409849);
        plan.AllowBurstWindow("p3", 454849, 462849);
        plan.AllowBurstWindow("p3", 514849, 529849);
        plan.AllowBurstWindow("p3", 574849, 582849);
        plan.AllowBurstWindow("p3", 634849, 649849);
        plan.AllowBurstWindow("p3", 694849, 700849);

        plan.OnMechanic("p3_46376_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("后半开场致命AOE · 境中奇焰 (Raidwide/Magical/Lethal) - 天眼通", "P3 Arcadia Aflame (Magical Raidwide / Lethal) - Tengentsu (personal mitigation) [opener]")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46367_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("物理死刑 · 攻击 (TankBuster/Physical/High) - 牵制", "P3 Attack (Physical Tankbuster / High) - Feint (party physical mitigation) [tank swap, 4 hits]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46304_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("全场AOE · 强力魔法 (Raidwide/Magical/High) - 天眼通", "P3 Mighty Magic (Magical Raidwide / High) - Tengentsu (personal mitigation) [2 hits]")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46304_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("多段分摊 · 强力魔法 (MultiHit/Magical/High) - 天眼通", "P3 Mighty Magic (Magical Multi-Hit / High) - Tengentsu (personal mitigation) [4 hits]")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46367_5", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("物理死刑 · 攻击 (TankBuster/Physical/High) - 天眼通", "P3 Attack (Physical Tankbuster / High) - Tengentsu (personal mitigation) [tank swap, 3 hits]")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46367_7", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("物理死刑 · 攻击 (TankBuster/Physical/Low) - 天眼通", "P3 Attack (Physical Tankbuster / Low) - Tengentsu (personal mitigation) [5 hits]")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46367_8", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("物理死刑 · 攻击 (TankBuster/Physical/Medium) - 牵制", "P3 Attack (Physical Tankbuster / Medium) - Feint (party physical mitigation) [3 hits]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46311_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("多段魔法 · 魔力爆发 (MultiHit/Magical/High) - 天眼通", "P3 Mana Burst (Magical Multi-Hit / High) - Tengentsu (personal mitigation) [3 hits]")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46384_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("全场AOE · 阴怒波 (Raidwide/Magical/High) - 天眼通", "P3 Timeless Spite (Magical Raidwide / High) - Tengentsu (personal mitigation) [2 hits]")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46334_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("全场AOE · 魔力扩散 (Raidwide/Magical/High) - 天眼通", "P3 Bloody Burst (Magical Raidwide / High) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46367_14", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("物理死刑 · 攻击 (TankBuster/Physical/High) - 天眼通", "P3 Attack (Physical Tankbuster / High) - Tengentsu (personal mitigation) [tank swap, 2 hits]")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46376_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("致命AOE · 境中奇焰 (Raidwide/Magical/Lethal) - 天眼通", "P3 Arcadia Aflame (Magical Raidwide / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46369_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("致命物理死刑 · 双重飞踢 (TankBuster/Physical/Lethal) - 牵制", "P3 Double Sobat (Physical Tankbuster / Lethal) - Feint (party physical mitigation) [tank swap]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46374_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("致命连击 · 魔力连击 (TankBuster/Magical/Lethal) - 天眼通", "P3 Esoteric Finisher (Magical Tankbuster / Lethal) - Tengentsu (personal mitigation) [tank swap, 2 hits]")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46345_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("致命AOE · 境中奇梦 (Raidwide/Magical/Lethal) - 天眼通", "P3 Idyllic Dream (Magical Raidwide / Lethal) - Tengentsu (personal mitigation)")
            .Poll(PollTengentsu);
        plan.OnMechanic("p3_46367_21", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("物理死刑 · 攻击 (TankBuster/Physical/Medium) - 天眼通", "P3 Attack (Physical Tankbuster / Medium) - Tengentsu (personal mitigation) [3 hits]")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46367_23", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("物理死刑 · 攻击 (TankBuster/Physical/Medium) - 天眼通", "P3 Attack (Physical Tankbuster / Medium) - Tengentsu (personal mitigation) [5 hits]")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46322_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("致命陨石AOE · 林德布鲁姆陨石 (Raidwide/Magical/Lethal) - 天眼通", "P3 Lindwurm's Meteor (Magical Raidwide / Lethal) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46367_27", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("物理死刑 · 攻击 (TankBuster/Physical/Medium) - 牵制", "P3 Attack (Physical Tankbuster / Medium) - Feint (party physical mitigation)")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46367_28", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("物理死刑 · 攻击 (TankBuster/Physical/Medium) - 天眼通", "P3 Attack (Physical Tankbuster / Medium) - Tengentsu (personal mitigation) [6 hits]")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46361_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("全场AOE · 重猛击 (Raidwide/Magical/High) - 天眼通", "P3 Heavy Slam (Magical Raidwide / High) - Tengentsu (personal mitigation) [2 hits]")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46328_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("多段AOE · 林德布鲁姆闪耀 (MultiHit/Magical/High) - 天眼通", "P3 Lindwurm's Glare (Magical Multi-Hit / High) - Tengentsu (personal mitigation) [4 hits]")
            .UseCommand("mit.self.tengentsu");
        plan.OnMechanic("p3_46367_34", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("物理死刑 · 攻击 (TankBuster/Physical/Low) - 天眼通", "P3 Attack (Physical Tankbuster / Low) - Tengentsu (personal mitigation)")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46367_36", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("物理死刑 · 攻击 (TankBuster/Physical/High) - 天眼通", "P3 Attack (Physical Tankbuster / High) - Tengentsu (personal mitigation) [tank swap, 4 hits]")
            .UseCommand("mit.self.tengentsu")
            .Confirm("third-eye", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46345_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("致命AOE · 境中奇梦 (Raidwide/Magical/Lethal) - 天眼通", "P3 Idyllic Dream (Magical Raidwide / Lethal) - Tengentsu (personal mitigation)")
            .Poll(PollTengentsu);
        plan.OnMechanic("p3_46374_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .Note("致命连击 · 魔力连击 (TankBuster/Magical/Lethal) - 天眼通", "P3 Esoteric Finisher (Magical Tankbuster / Lethal) - Tengentsu (personal mitigation) [tank swap, 2 hits]")
            .Poll(PollTengentsu);
        plan.OnMechanic("p3_46367_40", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("终盘致命物理 · 攻击 (TankBuster/Physical/Lethal) - 牵制", "P3 Attack (Physical Tankbuster / Lethal) - Feint (party physical mitigation) [finale, 4 hits]")
            .UseCommand("mit.party.feint")
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
    }

    private static bool PollTengentsu(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.Action(frame, ThirdEyeKey) is not { Availability: Availability.Available, IsUnlocked: true, IsOffCooldown: true })
            return false;

        ctx.InvokeCommand("mit.self.tengentsu");
        return true;
    }
}
