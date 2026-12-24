using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Uwu.Scholar;

public sealed class P01_P1Script : ITimelineJobScript
{
    private static readonly ActionCatalogKey SummonSeraphKey = new("summon-seraph");

    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p1", "wind-end");

        plan.OnPhaseEnter("p1").ApplyMutation("mut.heal.off");

        plan.AllowBurstWindow("p1", 5000, 20000);
        plan.HoldBurstWindow("p1", 125000, 132344);
        plan.HoldBurstWindow("wind-end", 0, 6331);

        plan.OnMechanic("p1", "p1_11074_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 寒风之歌（起手致命全屏AOE交野战治疗阵）", "P1 Mistral Song (Magical Raidwide / Lethal) - Sacred Soil (party 10% mitigation & regen) [opener]")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd()
            .Confirm("sacred-soil", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_11077_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 气旋 #1（死刑交深谋远虑之策）", "P1 Cyclone (Magical Tankbuster / High) - Excogitation (single-target heal)")
            .UseCommand("mit.ally.excogitation")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1", "p1_11077_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 气旋 #2（上天前死刑交生命回生法）", "P1 Cyclone (Magical Tankbuster / High) - Protraction (max HP & healing boost)")
            .UseCommand("mit.ally.protraction")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1", "p1_11092_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 寒风之啸（连续AOE前召唤炽天铺慰藉盾）", "P1 Mistral Shriek (Magical Raidwide / High) - Summon Seraph before consecutive AoEs")
            .Poll(TrySeraphWhenReady);
        plan.OnMechanic("p1", "p1_11080_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 烈风刃连击（跑位+超级气旋开疾风怒涛之计）", "P1 Friction (Magical Raidwide / High) - Expedient (party mitigation & sprint)")
            .UseCommand("mit.party.expedient")
            .RetryUntilWindowEnd()
            .Confirm("expedient", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_11093_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 大气爆发（觉醒致命全屏AOE交野战治疗阵）", "P1 Aerial Blast (Magical Raidwide / Lethal) - Sacred Soil (party 10% mitigation & regen)")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1", "p1_11083_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 寒风之歌 #2（全屏魔法AOE交异想的幻光）", "P1 Mistral Song (Magical Raidwide / High) - Fey Illumination (party magic mitigation & heal boost) [2 hits]")
            .UseCommand("mit.party.fey_illumination")
            .RetryUntilWindowEnd()
            .Confirm("fey-illumination", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_11088_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 下行突风 #2（高伤死刑交深谋远虑之策）", "P1 Downburst (Physical Tankbuster / High) - Excogitation (single-target heal)")
            .UseCommand("mit.ally.excogitation")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1", "p1_11189_3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("P1 超级气旋 #3（压血尾段AOE交野战治疗阵）", "P1 Super Cyclone (Magical Raidwide / High) - Sacred Soil (party 10% mitigation & regen) [finale]")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
    }

    private static bool TrySeraphWhenReady(in CombatFrame frame, ITimelineJobContext ctx)
    {
        if (frame.JobGauge?.Scholar is { HasPet: true }
            && FrameQuery.Action(in frame, SummonSeraphKey) is { Availability: Availability.Available, IsUnlocked: true, ResolvedId: > 0, IsUsable: true } state
            && (state.CooldownRemainingMs ?? 0) <= 0)
        {
            ctx.InvokeCommand("mit.party.seraph");
            return true;
        }

        return false;
    }
}
