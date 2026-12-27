using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.M10S.Reaper;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.AllowBurstWindow("p4", 22397, 42397);
        plan.AllowBurstWindow("p4", 82397, 90397);
        plan.AllowBurstWindow("p4", 142397, 162397);

        plan.OnMechanic("p4", "p4_46540_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P4 惊涛骇浪（Magical/Knockback/Medium）· 亲疏自行防击退", "[D1] P4 Sick Swell (Magical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p4", "p4_46540_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P4 惊涛骇浪（Magical/Knockback/Medium）· 亲疏自行防击退", "[D2] P4 Sick Swell (Magical Knockback / Medium) - Arm's Length (knockback immunity)")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p4", "p4_44487_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P4 混合爆破（Magical/Raidwide/Medium）· 神秘纹护盾（就绪时）", "[D1] P4 Scathing Steam (Magical Raidwide / Medium) - Arcane Crest if ready (personal shield & HoT)")
            .Run(TryArcaneCrestIfReady);

        plan.OnMechanic("p4", "p4_46529_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P4 空中旋火（Magical/MultiHit/Medium）· 神秘纹护盾（就绪时）", "[D1] P4 Alley-oop Inferno (Magical MultiHit / Medium) - Arcane Crest if ready (personal shield & HoT)")
            .Run(TryArcaneCrestIfReady);

        plan.OnMechanic("p4", "p4_46510_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D1)
            .Note("[D1] P4 极限火蛇夺浪（Magical/Raidwide/Lethal）· 神秘纹护盾（就绪时）", "[D1] P4 Xtreme Firesnaking (Magical Raidwide / Lethal) - Arcane Crest if ready (personal shield & HoT)")
            .Run(TryArcaneCrestIfReady);

        plan.OnMechanic("p4", "p4_44487_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P4 混合爆破（Magical/Raidwide/Medium）· 神秘纹护盾（就绪时）", "[D2] P4 Scathing Steam (Magical Raidwide / Medium) - Arcane Crest if ready (personal shield & HoT)")
            .Run(TryArcaneCrestIfReady);

        plan.OnMechanic("p4", "p4_46529_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P4 空中旋火（Magical/MultiHit/Medium）· 神秘纹护盾（就绪时）", "[D2] P4 Alley-oop Inferno (Magical MultiHit / Medium) - Arcane Crest if ready (personal shield & HoT)")
            .Run(TryArcaneCrestIfReady);

        plan.OnMechanic("p4", "p4_46510_1", TimelineAnchor.Impact, leadMs: 2000, windowMs: 2000)
            .ForPositions(PartyPosition.D2)
            .Note("[D2] P4 极限火蛇夺浪（Magical/Raidwide/Lethal）· 神秘纹护盾（就绪时）", "[D2] P4 Xtreme Firesnaking (Magical Raidwide / Lethal) - Arcane Crest if ready (personal shield & HoT)")
            .Run(TryArcaneCrestIfReady);
    }

    private static void TryArcaneCrestIfReady(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (FrameQuery.Action(in frame, ArcaneCrestKey) is { Availability: Availability.Available, IsUnlocked: true, IsOffCooldown: true })
            ctx.InvokeCommand("mit.self.arcane_crest");
    }

    private static readonly ActionCatalogKey ArcaneCrestKey = new("arcane-crest");
}
