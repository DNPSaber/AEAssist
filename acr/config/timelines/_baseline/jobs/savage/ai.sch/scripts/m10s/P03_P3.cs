using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.Scholar;

public sealed class P03_P3Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p3");

        plan.AllowBurstWindow("p3", 55497, 70497);

        plan.OnMechanic("p3_46577_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("火浪急转 (多段AOE/魔法) - 疾风怒涛 (-10%减伤20s+移速)", "P3 Blasting Snap (Magical Multi-Hit / Medium) - Expedient (party mitigation & sprint) [4 hits]")
            .UseCommand("mit.party.expedient");
        plan.OnMechanic("p3_46585_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("立式火浪 (死刑/高伤魔法) - 生命回生法 (+10%HP上限与受疗)", "P3 Vertical Blast (Magical Tankbuster / High) - Protraction if ready (+10% max HP & healing)")
            .Run(TryProtractionIfReady);
        plan.OnMechanic("p3_46586_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("立式水浪 (死刑/致命魔法) - 豆子就绪时挂深谋远虑之策", "P3 Vertical Plunge (Magical Tankbuster / Lethal) - Excogitation if Aetherflow ready")
            .Run(TryExcogitationIfAetherflow);
        plan.OnMechanic("p3_46581_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("炽红返场 (全场AOE/魔法) - 预铺野战治疗阵", "P3 Re-entry Blast (Magical Raidwide / Medium) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil");
        plan.OnMechanic("p3_46521_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("斗志昂扬 (全场AOE/高伤魔法) - 异想的幻光 (-5%魔法减伤/+10%治疗)", "P3 Divers' Dare (Magical Raidwide / High) - Fey Illumination (party magic mitigation & heal boost)")
            .UseCommand("mit.party.fey_illumination");
        plan.OnMechanic("p3_45953_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("火蛇夺浪/水蛇夺浪 (双Boss高伤AOE) - 召唤炽天覆盖30s双群盾", "P3 Firesnaking (Magical Raidwide / High) - Summon Seraph (party Consolation shields)")
            .UseCommand("mit.party.seraph");
        plan.OnMechanic("p3_46529_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("空中旋火 (多段AOE/魔法) - 预铺野战治疗阵", "P3 Alley-oop Inferno (Magical Multi-Hit / Medium) - Sacred Soil (party 10% mitigation & regen) [4 hits]")
            .UseCommand("mit.party.sacred_soil");
        plan.OnMechanic("p3_47390_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("腾火踏浪连击 (死刑/高伤魔法) - 生命回生法覆盖后续踏浪", "P3 Hot Aerial (Magical Tankbuster / High) - Protraction (max HP & healing boost)")
            .UseCommand("mit.ally.protraction");
        plan.OnMechanic("p3_48639_8", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .Note("双体阶段击退平A (击退/物理) - 沉稳咏唱防击退", "P3 Attack (Physical Knockback / Medium) - Surecast (knockback immunity) [2 hits]")
            .UseCommand("util.anti_kb")
            .Confirm("surecast", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46538_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("火浪回切 (全场AOE/高伤魔法) - 预铺野战治疗阵", "P3 Cutback Blaze (Magical Raidwide / High) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil");
        plan.OnMechanic("p3_44486_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("深海冲击 (死刑/致命物理) - 豆子就绪时挂深谋远虑之策", "P3 Deep Impact (Physical Tankbuster / Lethal) - Excogitation if Aetherflow ready")
            .Run(TryExcogitationIfAetherflow);
    }

    private static void TryExcogitationIfAetherflow(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.JobGauge?.Scholar is { Aetherflow: > 0 })
        {
            ctx.InvokeCommand("mit.ally.excogitation");
        }
    }

    private static void TryProtractionIfReady(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.Action(in frame, ProtractionKey) is { Availability: Availability.Available, IsUnlocked: true, ResolvedId: > 0, IsUsable: true } state
            && (state.CooldownRemainingMs ?? 0) <= 0)
        {
            ctx.InvokeCommand("mit.ally.protraction");
        }
    }

    private static readonly ActionCatalogKey ProtractionKey = new("protraction");
}
