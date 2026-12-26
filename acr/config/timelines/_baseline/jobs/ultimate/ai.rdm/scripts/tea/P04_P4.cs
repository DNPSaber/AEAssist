using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Tea.RedMage;

public sealed class P04_P4Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p4");

        plan.HoldBurstWindow("p4", 8833, 68430);
        plan.AllowBurstWindow("p4", 68430, 88430);

        plan.OnMechanic("p4_18484_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 1500)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P4 阿尔法之剑（Physical/Knockback/High）· 防击退 · 运动会防击退（按数字号时机微调）", "[D4] P4 Alpha Sword (Physical Knockback / High) - Anti-KB - anti-KB (adjust per LC/Wormhole number)")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p4_19075_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P4 百万神圣（Magical/Raidwide/Lethal）· 昏乱 · 昏乱(魔法)", "[D4] P4 Mega Holy (Magical Raidwide / Lethal) - Addle - Addle (Magical)")
            .UseCommand("mit.party.addle")
            .RetryUntilWindowEnd()
            .Confirm("addle", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p4_19075_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D4)
            .Note("[D4] P4 百万神圣（Magical/Raidwide/Lethal）· 抗死 · Lv86技能，Lv80同步不可用", "[D4] P4 Mega Holy (Magical Raidwide / Lethal) - Magick Barrier - Lv86 skill, N/A synced Lv80")
            .UseCommand("mit.party.magick_barrier")
            .RetryUntilWindowEnd()
            .Confirm("magick-barrier", timeoutMs: 4000, phaseBound: true);
    }
}
