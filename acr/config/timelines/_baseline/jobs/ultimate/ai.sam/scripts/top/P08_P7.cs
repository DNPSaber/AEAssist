using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Samurai;

public sealed class P08_P7Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey FeintKey = new("feint");

    private static readonly ActionCatalogKey TengentsuKey = new("third-eye");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p7");

        plan.HoldBurstWindow("p7", 0, 58_324);
        plan.AllowBurstWindow("p7", 58_324, 73_324);
        plan.AllowBurstWindow("p7", 92_403, 100_403);
        plan.AllowBurstWindow("p7", 152_403, 160_403);
        plan.AllowBurstWindow("p7", 178_324, 193_324);
        plan.AllowBurstWindow("p7", 212_403, 220_403);
        plan.AllowBurstWindow("p7", 272_403, 280_403);
        plan.AllowBurstWindow("p7", 298_324, 313_324);

        plan.OnMechanic("p7_31649_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P6 宇宙记忆（Magical/Raidwide/Lethal） · 牵制(魔法5% · 错峰条件触发)", "[D2] P6 Cosmo Memory (Magical Raidwide / Lethal) - Feint (5% Magical - conditional stagger)")
            .Poll(TryUseFeint);

        plan.OnMechanic("p7_31656_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P6 宇宙龙炎（Magical/Raidwide/Lethal） · 牵制(魔法5% · 错峰条件触发)", "[D1] P6 Cosmo Dive (Magical Raidwide / Lethal) - Feint (5% Magical - conditional stagger)")
            .Poll(TryUseFeint);

        plan.OnMechanic("p7_31658_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P6 波动炮（Magical/Raidwide/Lethal） · 牵制(魔法5% · 错峰条件触发)", "[D2] P6 Wave Cannon (Magical Raidwide / Lethal) - Feint (5% Magical - conditional stagger)")
            .Poll(TryUseFeint);

        plan.OnMechanic("p7_31656_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P6 宇宙龙炎（Magical/Raidwide/Lethal） · 牵制(魔法5% · 错峰条件触发)", "[D1] P6 Cosmo Dive (Magical Raidwide / Lethal) - Feint (5% Magical - conditional stagger)")
            .Poll(TryUseFeint);

        plan.OnMechanic("p7_31670_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P6 魔数（Magical/Raidwide/Lethal） · 牵制(魔法5% · 错峰条件触发)", "[D2] P6 Magic Number (Magical Raidwide / Lethal) - Feint (5% Magical - conditional stagger)")
            .Poll(TryUseFeint);

        plan.OnMechanic("p7_31649_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P6 宇宙记忆（Magical/Raidwide/Lethal） · 心眼(Lv90)", "[D1] P6 Cosmo Memory (Magical Raidwide / Lethal) - Third Eye (Lv90)")
            .Poll(TryTengentsu);

        plan.OnMechanic("p7_31649_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P6 宇宙记忆（Magical/Raidwide/Lethal） · 心眼(Lv90)", "[D2] P6 Cosmo Memory (Magical Raidwide / Lethal) - Third Eye (Lv90)")
            .Poll(TryTengentsu);

        plan.OnMechanic("p7_31656_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P6 宇宙龙炎（Magical/Raidwide/Lethal） · 心眼(Lv90)", "[D1] P6 Cosmo Dive (Magical Raidwide / Lethal) - Third Eye (Lv90)")
            .Poll(TryTengentsu);

        plan.OnMechanic("p7_31656_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P6 宇宙龙炎（Magical/Raidwide/Lethal） · 心眼(Lv90)", "[D2] P6 Cosmo Dive (Magical Raidwide / Lethal) - Third Eye (Lv90)")
            .Poll(TryTengentsu);

        plan.OnMechanic("p7_31658_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P6 波动炮（Magical/Raidwide/Lethal） · 心眼(Lv90)", "[D1] P6 Wave Cannon (Magical Raidwide / Lethal) - Third Eye (Lv90)")
            .Poll(TryTengentsu);

        plan.OnMechanic("p7_31658_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P6 波动炮（Magical/Raidwide/Lethal） · 心眼(Lv90)", "[D2] P6 Wave Cannon (Magical Raidwide / Lethal) - Third Eye (Lv90)")
            .Poll(TryTengentsu);

        plan.OnMechanic("p7_31658_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P6 波动炮（Magical/Raidwide/Lethal） · 心眼(Lv90)", "[D1] P6 Wave Cannon (Magical Raidwide / Lethal) - Third Eye (Lv90)")
            .Poll(TryTengentsu);

        plan.OnMechanic("p7_31658_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P6 波动炮（Magical/Raidwide/Lethal） · 心眼(Lv90)", "[D2] P6 Wave Cannon (Magical Raidwide / Lethal) - Third Eye (Lv90)")
            .Poll(TryTengentsu);

        plan.OnMechanic("p7_31656_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P6 宇宙龙炎（Magical/Raidwide/Lethal） · 心眼(Lv90)", "[D1] P6 Cosmo Dive (Magical Raidwide / Lethal) - Third Eye (Lv90)")
            .Poll(TryTengentsu);

        plan.OnMechanic("p7_31656_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P6 宇宙龙炎（Magical/Raidwide/Lethal） · 心眼(Lv90)", "[D2] P6 Cosmo Dive (Magical Raidwide / Lethal) - Third Eye (Lv90)")
            .Poll(TryTengentsu);

        plan.OnMechanic("p7_31667_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P6 宇宙流星（Magical/Raidwide/High） · 心眼(Lv90)", "[D1] P6 Cosmo Meteor (Magical Raidwide / High) - Third Eye (Lv90)")
            .Poll(TryTengentsu);

        plan.OnMechanic("p7_31667_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P6 宇宙流星（Magical/Raidwide/High） · 心眼(Lv90)", "[D2] P6 Cosmo Meteor (Magical Raidwide / High) - Third Eye (Lv90)")
            .Poll(TryTengentsu);

        plan.OnMechanic("p7_31670_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P6 魔数（Magical/Raidwide/Lethal） · 心眼(Lv90)", "[D1] P6 Magic Number (Magical Raidwide / Lethal) - Third Eye (Lv90)")
            .Poll(TryTengentsu);

        plan.OnMechanic("p7_31670_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P6 魔数（Magical/Raidwide/Lethal） · 心眼(Lv90)", "[D2] P6 Magic Number (Magical Raidwide / Lethal) - Third Eye (Lv90)")
            .Poll(TryTengentsu);
    }

    private static bool TryUseFeint(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (!FrameQuery.HasAttackableTarget(in frame)
            || FrameQuery.ActionOffCooldown(in frame, FeintKey) != true)
            return false;
        ctx.InvokeCommand("mit.party.feint");
        return true;
    }

    private static bool TryTengentsu(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.ActionOffCooldown(in frame, TengentsuKey) != true)
            return false;
        ctx.InvokeCommand("mit.self.tengentsu");
        return true;
    }
}
