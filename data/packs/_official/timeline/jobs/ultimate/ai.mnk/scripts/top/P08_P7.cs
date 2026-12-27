using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Top.Monk;

public sealed class P08_P7Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey FeintKey = new("feint");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p7");

        plan.HoldBurstWindow("p7", 0, 58324);
        plan.AllowBurstWindow("p7", 58324, 78324);
        plan.AllowBurstWindow("p7", 92403, 100403);
        plan.AllowBurstWindow("p7", 152403, 160403);
        plan.AllowBurstWindow("p7", 178324, 198324);
        plan.AllowBurstWindow("p7", 212403, 220403);
        plan.AllowBurstWindow("p7", 272403, 280403);
        plan.AllowBurstWindow("p7", 298324, 318324);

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
            .Note("[D1] P6 宇宙记忆（Magical/Raidwide/Lethal） · 金刚极意", "[D1] P6 Cosmo Memory (Magical Raidwide / Lethal) - Riddle of Earth")
            .UseCommand("mit.self.riddle_of_earth")
            .RetryUntilWindowEnd()
            .Confirm("riddle-of-earth", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31649_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P6 宇宙记忆（Magical/Raidwide/Lethal） · 金刚极意", "[D2] P6 Cosmo Memory (Magical Raidwide / Lethal) - Riddle of Earth")
            .UseCommand("mit.self.riddle_of_earth")
            .RetryUntilWindowEnd()
            .Confirm("riddle-of-earth", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31656_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P6 宇宙龙炎（Magical/Raidwide/Lethal） · 金刚极意", "[D1] P6 Cosmo Dive (Magical Raidwide / Lethal) - Riddle of Earth")
            .UseCommand("mit.self.riddle_of_earth")
            .RetryUntilWindowEnd()
            .Confirm("riddle-of-earth", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31656_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P6 宇宙龙炎（Magical/Raidwide/Lethal） · 金刚极意", "[D2] P6 Cosmo Dive (Magical Raidwide / Lethal) - Riddle of Earth")
            .UseCommand("mit.self.riddle_of_earth")
            .RetryUntilWindowEnd()
            .Confirm("riddle-of-earth", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31656_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P6 宇宙龙炎（Magical/Raidwide/Lethal） · 真言 · 团抬增疗", "[D1] P6 Cosmo Dive (Magical Raidwide / Lethal) - Mantra - party healing boost")
            .UseCommand("mit.party.mantra")
            .RetryUntilWindowEnd()
            .Confirm("mantra", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31656_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P6 宇宙龙炎（Magical/Raidwide/Lethal） · 真言 · 团抬增疗", "[D2] P6 Cosmo Dive (Magical Raidwide / Lethal) - Mantra - party healing boost")
            .UseCommand("mit.party.mantra")
            .RetryUntilWindowEnd()
            .Confirm("mantra", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31656_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P6 宇宙龙炎（Magical/Raidwide/Lethal） · 真言 · 团抬增疗", "[D1] P6 Cosmo Dive (Magical Raidwide / Lethal) - Mantra - party healing boost")
            .UseCommand("mit.party.mantra")
            .RetryUntilWindowEnd()
            .Confirm("mantra", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p7_31656_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P6 宇宙龙炎（Magical/Raidwide/Lethal） · 真言 · 团抬增疗", "[D2] P6 Cosmo Dive (Magical Raidwide / Lethal) - Mantra - party healing boost")
            .UseCommand("mit.party.mantra")
            .RetryUntilWindowEnd()
            .Confirm("mantra", timeoutMs: 4000, phaseBound: true);
    }

    private static bool TryUseFeint(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (!FrameQuery.HasAttackableTarget(in frame)
            || FrameQuery.ActionOffCooldown(in frame, FeintKey) != true)
            return false;
        ctx.InvokeCommand("mit.party.feint");
        return true;
    }
}
