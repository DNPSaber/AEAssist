using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.WhiteMage;

public sealed class P08_P7Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey TemperanceKey = new("temperance");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p7");

        plan.HoldBurstWindow("p7", 32840, 73112);
        plan.AllowBurstWindow("p7", 73112, 86330);

        plan.OnMechanic("p7_11081_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P7 三运中高压（死刑前交神祝祷）", "P7 Mesohigh (Magical Tankbuster / Low) - Divine Benison (single-target shield)")
            .UseCommand("mit.ally.benison")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7_11101_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P7 三运烈焰碎击（高伤AOE交全大赦）", "P7 Flaming Crush (Magical Raidwide / High) - Plenary Indulgence (party AoE heal boost)")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7_11075_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("P7 三运羽枪（高伤死刑交水流幕）", "P7 Featherlance (Magical Tankbuster / High) - Aquaveil (single-target mitigation)")
            .UseCommand("mit.ally.aquaveil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p7_11147_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2500)
            .Note("P7 三运究极（落地致命AOE交节制）", "P7 Ultima (Magical Raidwide / Lethal) - Temperance on re-target Ultima [post-retarget]")
            .Poll(TryUseTemperanceUltima);
        plan.OnMechanic("p7_11144_1", TimelineAnchor.Impact, leadMs: 3500, windowMs: 2000)
            .Note("P7 以太波动（击退前开沉稳咏唱）", "P7 Aetheric Boom (Magical Knockback / Medium) - Surecast (knockback immunity)")
            .UseCommand("util.anti_kb");
    }

    private static bool TryUseTemperanceUltima(in CombatFrame frame, ITimelineJobContext ctx)
    {
        var state = FrameQuery.Action(frame, TemperanceKey);
        if (state is { CooldownRemainingMs: > 95_000 })
            return true;
        if (state is not { IsUnlocked: true, IsOffCooldown: true })
            return false;
        ctx.InvokeCommand("mit.party.temperance");
        return true;
    }
}
