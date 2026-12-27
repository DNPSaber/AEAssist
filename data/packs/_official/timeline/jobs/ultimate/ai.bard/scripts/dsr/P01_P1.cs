using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Dsr.Bard;

public sealed class P01_P1Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1-door", "p1");

        plan.AllowBurstWindow("p1-door", 5000, 25000);
        plan.AllowBurstWindow("p1-door", 125000, 145000);
        plan.AllowBurstWindow("p1", 5_000, 25_000);
        plan.HoldBurstWindow("p1", 101_891, 152_528);
        plan.AllowBurstWindow("p1", 152_528, 172_528);

        plan.OnMechanic("p1-door_25309_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P1-DOOR 苍穹炽焰（Magical/MultiHit/High）· 行吟 · 远敏90s团减", "[D3] P1-DOOR Heavensblaze (Magical MultiHit / High) - Troubadour - ranged 90s party mit")
            .UseCommand("mit.party.troubadour")
            .RetryUntilWindowEnd()
            .Confirm("troubadour", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1-door_25308_1", TimelineAnchor.Impact, leadMs: 2400, windowMs: 1500)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P1-DOOR 坚定信仰（Physical/Knockback/Medium）· 防击退 · 机制防击退", "[D3] P1-DOOR Faith Unmoving (Physical Knockback / Medium) - Anti-KB - anti-KB mechanic immunity")
            .UseCommand("util.anti_kb");

        plan.OnMechanic("p1_25565_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P1 穿天（Magical/MultiHit/Lethal）· 行吟 · 远敏90s团减", "[D3] P1 Skyward Leap (Magical MultiHit / Lethal) - Troubadour - ranged 90s party mit")
            .UseCommand("mit.party.troubadour")
            .RetryUntilWindowEnd()
            .Confirm("troubadour", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_25571_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.D3)
            .Note("[D3] P1 神圣裂斩（Physical/MultiHit/High）· 大地神的抒情恋歌", "[D3] P1 Sacred Sever (Physical MultiHit / High) - Nature's Minne")
            .UseCommand("mit.party.natures_minne")
            .RetryUntilWindowEnd()
            .Confirm("natures-minne", timeoutMs: 4000, phaseBound: true);

        plan.OnMechanic("p1_25308_1", TimelineAnchor.Start, leadMs: 0, windowMs: 6500)
            .Note("P1 圣杖·坚定信仰（远离骑士时防击退）", "P1 Faith Unmoving (prevent knockback away from the knight)")
            .Poll(TryPreventFaithUnmovingKnockback);
    }

    private static bool TryPreventFaithUnmovingKnockback(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.GetDistantCastRemainingMs(12602, 25308, 4f) is not (> 650 and <= 2500))
            return false;

        ctx.InvokeCommand("util.anti_kb");
        return true;
    }
}
