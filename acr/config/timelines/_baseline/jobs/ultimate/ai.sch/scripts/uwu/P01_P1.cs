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
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 寒风之歌 · 野战治疗阵", "[H2] Mistral Song - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1", "p1_11093_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 大气爆发 · 野战治疗阵", "[H2] Aerial Blast - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1", "p1_11092_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 寒风之啸 · 炽天 (Lv80+)", "[H2] Mistral Shriek - Summon Seraph (Lv80+)")
            .Poll(TrySeraphWhenReady);
        plan.OnMechanic("p1", "p1_11080_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 烈风刃 · 疾风怒涛之计 (Lv90+)", "[H2] Friction - Expedient (Lv90+)")
            .UseCommand("mit.party.expedient")
            .RetryUntilWindowEnd()
            .Confirm("expedient", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_11083_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 寒风之歌 · 异想的幻光（魔法）", "[H2] Mistral Song - Fey Illumination (Magical)")
            .UseCommand("mit.party.fey_illumination")
            .RetryUntilWindowEnd()
            .Confirm("fey-illumination", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_11077_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 气旋 · 深谋远虑之策 (MT)", "[H2] Cyclone - Excogitation (mt)")
            .UseCommand("mit.ally.excogitation", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1", "p1_11077_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H2)
            .Note("[H2] 气旋 · 生命回生法 (MT) (Lv86+)", "[H2] Cyclone - Protraction (mt) (Lv86+)")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1", "p1_11074_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 寒风之歌 · 野战治疗阵", "[H1] Mistral Song - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1", "p1_11093_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 大气爆发 · 野战治疗阵", "[H1] Aerial Blast - Sacred Soil")
            .UseCommand("mit.party.sacred_soil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1", "p1_11092_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 寒风之啸 · 炽天 (Lv80+)", "[H1] Mistral Shriek - Summon Seraph (Lv80+)")
            .Poll(TrySeraphWhenReady);
        plan.OnMechanic("p1", "p1_11080_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 烈风刃 · 疾风怒涛之计 (Lv90+)", "[H1] Friction - Expedient (Lv90+)")
            .UseCommand("mit.party.expedient")
            .RetryUntilWindowEnd()
            .Confirm("expedient", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_11083_1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 寒风之歌 · 异想的幻光（魔法）", "[H1] Mistral Song - Fey Illumination (Magical)")
            .UseCommand("mit.party.fey_illumination")
            .RetryUntilWindowEnd()
            .Confirm("fey-illumination", timeoutMs: 4000, phaseBound: true);
        plan.OnMechanic("p1", "p1_11077_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 气旋 · 深谋远虑之策 (MT)", "[H1] Cyclone - Excogitation (mt)")
            .UseCommand("mit.ally.excogitation", "target", TimelineValue.FromUtf8String("mt"))
            .RetryUntilWindowEnd();
        plan.OnMechanic("p1", "p1_11077_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .ForPositions(PartyPosition.H1)
            .Note("[H1] 气旋 · 生命回生法 (MT) (Lv86+)", "[H1] Cyclone - Protraction (mt) (Lv86+)")
            .UseCommand("mit.ally.protraction", "target", TimelineValue.FromUtf8String("mt"))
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
