using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Scholar;

namespace AEAssist.ACR.ScholarAI;

/// <summary>学者单帧栈上求值上下文（<c>readonly ref struct</c>）：聚合帧快照、小队快照、量谱、时间轴视图与开关，供 GCD/oGCD 优先级链零分配读取。</summary>
internal readonly ref struct ScholarContext
{
    public ScholarContext(
        ICombatFrame frame,
        byte level,
        HealerPartySnapshot allies,
        ScholarGauge? gauge,
        AcrTimelineView timeline,
        ScholarTrackerSnapshot tracker,
        bool heal,
        bool esuna,
        bool autoFairy,
        bool dungeonSaveBurst,
        ScholarAetherflowReserveMode aetherflowReserveMode,
        ScholarRuntimeCounters? counters,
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
        Esuna = esuna;
        AutoFairy = autoFairy;
        DungeonSaveBurst = dungeonSaveBurst;
        AetherflowReserveMode = aetherflowReserveMode;
        Counters = counters;
        Potion = potion;
        AimedAt = aimedAt;
        CountdownPull = countdownPull;
    }

    public ICombatFrame Frame { get; }
    public byte Level { get; }
    public HealerPartySnapshot Allies { get; }
    public ScholarGauge? Gauge { get; }
    public AcrTimelineView Timeline { get; }
    public ScholarTrackerSnapshot Tracker { get; }
    public long TimelineNowMs => Tracker.TimelineNowMs(Frame);
    public bool IsSoilSettled => Tracker.IsSoilSettled;
    public bool Heal { get; }
    public bool Esuna { get; }
    public bool AutoFairy { get; }
    public bool DungeonSaveBurst { get; }
    public ScholarAetherflowReserveMode AetherflowReserveMode { get; }
    public ScholarRuntimeCounters? Counters { get; }
    public bool Potion { get; }
    public EntitySnapshot? AimedAt { get; }
    public bool CountdownPull { get; }
}
