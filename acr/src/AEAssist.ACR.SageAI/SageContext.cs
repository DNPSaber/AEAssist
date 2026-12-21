using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Sage;

namespace AEAssist.ACR.SageAI;

/// <summary>贤者单帧栈上求值上下文（<c>readonly ref struct</c>）：聚合帧快照、小队快照、量谱、时间轴视图与开关，供 GCD/oGCD 优先级链零分配读取。</summary>
internal readonly ref struct SageContext
{
    public SageContext(
        ICombatFrame frame,
        byte level,
        HealerPartySnapshot allies,
        SageGauge? gauge,
        AcrTimelineView timeline,
        SageTrackerSnapshot tracker,
        bool heal,
        bool autoKardia,
        bool esuna,
        bool dungeonSaveBurst,
        bool potion = false,
        EntitySnapshot? aimedAt = null,
        bool countdownPull = true)
    {
        Frame = frame;
        Level = level;
        Allies = allies;
        Gauge = gauge;
        Timeline = timeline;
        Tracker = tracker;
        Heal = heal;
        AutoKardia = autoKardia;
        Esuna = esuna;
        DungeonSaveBurst = dungeonSaveBurst;
        Potion = potion;
        AimedAt = aimedAt;
        CountdownPull = countdownPull;
    }

    public ICombatFrame Frame { get; }
    public byte Level { get; }
    public HealerPartySnapshot Allies { get; }
    public SageGauge? Gauge { get; }
    public AcrTimelineView Timeline { get; }
    public SageTrackerSnapshot Tracker { get; }
    public long TimelineNowMs => Tracker.TimelineNowMs(Frame);
    public bool Heal { get; }
    public bool AutoKardia { get; }
    public bool Esuna { get; }
    public bool DungeonSaveBurst { get; }
    public bool Potion { get; }
    public EntitySnapshot? AimedAt { get; }
    public bool CountdownPull { get; }
}
