using AEAssist4.CombatRoutine.Contracts;

namespace TimelineScripts.Ex74.WhiteMage;

public sealed class P05_P5Script : ITimelineJobScript
{
    public void Configure(ITimelineJobPlan plan)
    {
        plan.Phases("p5");

        plan.AllowBurstWindow("p5", 16718, 31718);
        plan.AllowBurstWindow("p5", 136718, 151718);

        plan.OnMechanic("p5_45706_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("脱轨捶打三连致命死刑：神赐之息第一层", "P5 Derailment Siege (Physical Tankbuster / Lethal) - Divine Benison (single-target shield) [3 hits]")
            .UseCommand("mit.ally.benison")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_45707_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("脱轨捶打尾段致命死刑：神赐之息第二层续盾", "P5 Derailment Siege (Physical Tankbuster / Lethal) - Divine Benison (single-target shield) [finale]")
            .UseCommand("mit.ally.benison")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_45669_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("掉落高伤全屏：全大赦减伤接群抬", "P5 Plummet (Physical Raidwide / High) - Plenary Indulgence (party AoE heal boost) [2 hits]")
            .UseCommand("mit.party.plenary")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_45669_2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
            .Note("掉落三连多段高伤：节制全队减伤与增疗", "P5 Plummet (Physical Multi-Hit / High) - Temperance (party mitigation & healing boost) [3 hits]")
            .UseCommand("mit.party.temperance")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_45715_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("雷电爆发致命死刑：神赐之息护盾", "P5 Lightning Burst (Magical Tankbuster / Lethal) - Divine Benison (single-target shield) [2 hits]")
            .UseCommand("mit.ally.benison")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_45706_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("脱轨捶打四连高伤死刑：神赐之息预铺护盾", "P5 Derailment Siege (Physical Tankbuster / High) - Divine Benison (single-target shield) [4 hits]")
            .UseCommand("mit.ally.benison")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_45707_2", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("脱轨捶打尾段致命死刑：神祝祷单保", "P5 Derailment Siege (Physical Tankbuster / Lethal) - Aquaveil (single-target mitigation) [finale]")
            .UseCommand("mit.ally.aquaveil")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_45681_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("雷转质射线高伤死刑：神赐之息单保", "P5 Electray (Magical Tankbuster / High) - Divine Benison (single-target shield)")
            .UseCommand("mit.ally.benison")
            .RetryUntilWindowEnd();
        plan.OnMechanic("p5_45666_1", TimelineAnchor.Impact, leadMs: 2500, windowMs: 2000)
            .Note("雷光一闪高伤死刑：神赐之息第二层续盾", "P5 Third Rail (Magical Tankbuster / High) - Divine Benison (single-target shield)")
            .UseCommand("mit.ally.benison")
            .RetryUntilWindowEnd();
    }
}
