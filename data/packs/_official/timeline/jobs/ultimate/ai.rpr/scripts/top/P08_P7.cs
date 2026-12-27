using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Reaper;

public sealed class P08_P7Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey FeintKey = new("feint");

    private static readonly ActionCatalogKey ArcaneCrestKey = new("arcane-crest");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p7");

        plan.HoldBurstWindow("p7", 0, 58_324);
        plan.AllowBurstWindow("p7", 58_324, 78_324);
        plan.AllowBurstWindow("p7", 92_403, 100_403);
        plan.AllowBurstWindow("p7", 152_403, 160_403);
        plan.AllowBurstWindow("p7", 178_324, 198_324);
        plan.AllowBurstWindow("p7", 212_403, 220_403);
        plan.AllowBurstWindow("p7", 272_403, 280_403);
        plan.AllowBurstWindow("p7", 298_324, 318_324);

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
            .Note("[D1] P6 宇宙记忆（Magical/Raidwide/Lethal） · 神秘纹", "[D1] P6 Cosmo Memory (Magical Raidwide / Lethal) - Arcane Crest")
            .Poll(TryArcaneCrest);

        plan.OnMechanic("p7_31649_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P6 宇宙记忆（Magical/Raidwide/Lethal） · 神秘纹", "[D2] P6 Cosmo Memory (Magical Raidwide / Lethal) - Arcane Crest")
            .Poll(TryArcaneCrest);

        plan.OnMechanic("p7_31656_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P6 宇宙龙炎（Magical/Raidwide/Lethal） · 神秘纹", "[D1] P6 Cosmo Dive (Magical Raidwide / Lethal) - Arcane Crest")
            .Poll(TryArcaneCrest);

        plan.OnMechanic("p7_31656_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P6 宇宙龙炎（Magical/Raidwide/Lethal） · 神秘纹", "[D2] P6 Cosmo Dive (Magical Raidwide / Lethal) - Arcane Crest")
            .Poll(TryArcaneCrest);

        plan.OnMechanic("p7_31658_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P6 波动炮（Magical/Raidwide/Lethal） · 神秘纹", "[D1] P6 Wave Cannon (Magical Raidwide / Lethal) - Arcane Crest")
            .Poll(TryArcaneCrest);

        plan.OnMechanic("p7_31658_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P6 波动炮（Magical/Raidwide/Lethal） · 神秘纹", "[D2] P6 Wave Cannon (Magical Raidwide / Lethal) - Arcane Crest")
            .Poll(TryArcaneCrest);

        plan.OnMechanic("p7_31658_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P6 波动炮（Magical/Raidwide/Lethal） · 神秘纹", "[D1] P6 Wave Cannon (Magical Raidwide / Lethal) - Arcane Crest")
            .Poll(TryArcaneCrest);

        plan.OnMechanic("p7_31658_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P6 波动炮（Magical/Raidwide/Lethal） · 神秘纹", "[D2] P6 Wave Cannon (Magical Raidwide / Lethal) - Arcane Crest")
            .Poll(TryArcaneCrest);

        plan.OnMechanic("p7_31656_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P6 宇宙龙炎（Magical/Raidwide/Lethal） · 神秘纹", "[D1] P6 Cosmo Dive (Magical Raidwide / Lethal) - Arcane Crest")
            .Poll(TryArcaneCrest);

        plan.OnMechanic("p7_31656_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P6 宇宙龙炎（Magical/Raidwide/Lethal） · 神秘纹", "[D2] P6 Cosmo Dive (Magical Raidwide / Lethal) - Arcane Crest")
            .Poll(TryArcaneCrest);

        plan.OnMechanic("p7_31670_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P6 魔数（Magical/Raidwide/Lethal） · 神秘纹", "[D1] P6 Magic Number (Magical Raidwide / Lethal) - Arcane Crest")
            .Poll(TryArcaneCrest);

        plan.OnMechanic("p7_31670_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P6 魔数（Magical/Raidwide/Lethal） · 神秘纹", "[D2] P6 Magic Number (Magical Raidwide / Lethal) - Arcane Crest")
            .Poll(TryArcaneCrest);
    }

    private static bool TryUseFeint(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (!FrameQuery.HasAttackableTarget(in frame)
            || FrameQuery.ActionOffCooldown(in frame, FeintKey) != true)
            return false;
        ctx.InvokeCommand("mit.party.feint");
        return true;
    }

    private static bool TryArcaneCrest(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.ActionOffCooldown(in frame, ArcaneCrestKey) != true)
            return false;
        ctx.InvokeCommand("mit.self.arcane_crest");
        return true;
    }
}
