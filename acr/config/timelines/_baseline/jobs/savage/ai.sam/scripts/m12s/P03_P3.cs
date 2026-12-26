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

        plan.OnMechanic("p3_46376_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] 境中奇焰 (Raidwide/Magical/Lethal) · 牵制（5%魔法减伤，D2轴）", "[D2] Arcadia Aflame (Magical Raidwide / Lethal) - Feint (5% magic mit, D2 rotation)")
            .Run(TryFeint);
        plan.OnMechanic("p3_46376_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D1, PartyPosition.D2)
            .Note("[D1/D2] 境中奇焰 (Raidwide/Magical/Lethal) · 天眼通个人减伤", "[D1/D2] Arcadia Aflame (Magical Raidwide / Lethal) - Tengentsu (personal mit)")
            .Run(TryTengentsu);
        plan.OnMechanic("p3_46304_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D1, PartyPosition.D2)
            .Note("[D1/D2] 强力魔法 (MultiHit/Magical/High) · 天眼通个人减伤", "[D1/D2] Mighty Magic (Magical MultiHit / High) - Tengentsu (personal mit)")
            .Run(TryTengentsu);
        plan.OnMechanic("p3_46311_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D1, PartyPosition.D2)
            .Note("[D1/D2] 魔力爆发 (MultiHit/Magical/High) · 天眼通个人减伤", "[D1/D2] Mana Burst (Magical MultiHit / High) - Tengentsu (personal mit)")
            .Run(TryTengentsu);
        plan.OnMechanic("p3_46384_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D1, PartyPosition.D2)
            .Note("[D1/D2] 阴怒波 (Raidwide/Magical/High) · 天眼通个人减伤", "[D1/D2] Timeless Spite (Magical Raidwide / High) - Tengentsu (personal mit)")
            .Run(TryTengentsu);
        plan.OnMechanic("p3_46334_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D1, PartyPosition.D2)
            .Note("[D1/D2] 魔力扩散 (Raidwide/Magical/High) · 天眼通个人减伤", "[D1/D2] Bloody Burst (Magical Raidwide / High) - Tengentsu (personal mit)")
            .Run(TryTengentsu);
        plan.OnMechanic("p3_46376_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] 境中奇焰 (Raidwide/Magical/Lethal) · 牵制（5%魔法减伤，D2轴）", "[D2] Arcadia Aflame (Magical Raidwide / Lethal) - Feint (5% magic mit, D2 rotation)")
            .Run(TryFeint);
        plan.OnMechanic("p3_46376_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D1, PartyPosition.D2)
            .Note("[D1/D2] 境中奇焰 (Raidwide/Magical/Lethal) · 天眼通个人减伤", "[D1/D2] Arcadia Aflame (Magical Raidwide / Lethal) - Tengentsu (personal mit)")
            .Run(TryTengentsu);
        plan.OnMechanic("p3_46369_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] 双重飞踢 (TankBuster/Physical/Lethal) · 牵制（10%物理死刑，D1轴）", "[D1] Double Sobat (Physical TankBuster / Lethal) - Feint (10% physical TB, D1 rotation)")
            .UseCommand("mit.party.feint")
            .RetryUntilWindowEnd()
            .Confirm("feint", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p3_46345_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D1, PartyPosition.D2)
            .Note("[D1/D2] 境中奇梦 (Raidwide/Magical/Lethal) · 天眼通个人减伤", "[D1/D2] Idyllic Dream (Magical Raidwide / Lethal) - Tengentsu (personal mit)")
            .Poll(PollTengentsu);
        plan.OnMechanic("p3_46322_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] 林德布鲁姆陨石 (Raidwide/Magical/Lethal) · 牵制（5%魔法减伤，D2轴）", "[D2] Lindwurm's Meteor (Magical Raidwide / Lethal) - Feint (5% magic mit, D2 rotation)")
            .Run(TryFeint);
        plan.OnMechanic("p3_46322_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D1, PartyPosition.D2)
            .Note("[D1/D2] 林德布鲁姆陨石 (Raidwide/Magical/Lethal) · 天眼通个人减伤", "[D1/D2] Lindwurm's Meteor (Magical Raidwide / Lethal) - Tengentsu (personal mit)")
            .Run(TryTengentsu);
        plan.OnMechanic("p3_46361_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D1, PartyPosition.D2)
            .Note("[D1/D2] 重猛击 (Raidwide/Magical/High) · 天眼通个人减伤", "[D1/D2] Heavy Slam (Magical Raidwide / High) - Tengentsu (personal mit)")
            .Run(TryTengentsu);
        plan.OnMechanic("p3_46328_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D1, PartyPosition.D2)
            .Note("[D1/D2] 林德布鲁姆闪耀 (MultiHit/Magical/High) · 天眼通个人减伤", "[D1/D2] Lindwurm's Glare (Magical MultiHit / High) - Tengentsu (personal mit)")
            .Run(TryTengentsu);
        plan.OnMechanic("p3_46345_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] 境中奇梦 (Raidwide/Magical/Lethal) · 牵制（5%魔法减伤，D1轴）", "[D1] Idyllic Dream (Magical Raidwide / Lethal) - Feint (5% magic mit, D1 rotation)")
            .Run(TryFeint);
        plan.OnMechanic("p3_46345_2", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D1, PartyPosition.D2)
            .Note("[D1/D2] 境中奇梦 (Raidwide/Magical/Lethal) · 天眼通个人减伤", "[D1/D2] Idyllic Dream (Magical Raidwide / Lethal) - Tengentsu (personal mit)")
            .Poll(PollTengentsu);
    }

    private static void TryFeint(in CombatFrame frame, ITimelineJobContext ctx)
    {
        ctx.InvokeCommand("mit.party.feint");
    }

    private static bool PollTengentsu(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.Action(frame, ThirdEyeKey) is not { Availability: Availability.Available, IsUnlocked: true, IsOffCooldown: true })
            return false;
        ctx.InvokeCommand("mit.self.tengentsu");
        return true;
    }

    private static void TryTengentsu(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.Action(frame, ThirdEyeKey) is { Availability: Availability.Available, IsUnlocked: true, IsOffCooldown: true })
            ctx.InvokeCommand("mit.self.tengentsu");
    }
}
