using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.WhiteMage;

namespace AEAssist.ACR.WhiteMageAI;

/// <summary>白魔法师单帧栈上求值上下文（<c>readonly ref struct</c>）：聚合帧快照、小队快照、时间轴视图与开关，供 GCD/oGCD 优先级链零分配读取。</summary>
internal readonly ref struct WhiteMageContext
{
    public WhiteMageContext(
        WhiteMageHealing healing,
        ICombatFrame frame,
        byte level,
        HealerPartySnapshot allies,
        WhiteMageGauge? lilies,
        AcrTimelineView timeline,
        WhiteMageTrackerSnapshot tracker,
        bool heal,
        bool delayCaress,
        bool esuna,
        bool allowLilyForDamage,
        bool dungeonSaveBurst,
        bool potion = false,
        EntitySnapshot? aimedAt = null,
        bool countdownPull = true)
    {
        Healing = healing;
        Frame = frame;
        Level = level;
        Allies = allies;
        Lilies = lilies;
        Timeline = timeline;
        Tracker = tracker;
        Heal = heal;
        DelayCaress = delayCaress;
        Esuna = esuna;
        AllowLilyForDamage = allowLilyForDamage;
        DungeonSaveBurst = dungeonSaveBurst;
        Potion = potion;
        AimedAt = aimedAt;
        CountdownPull = countdownPull;
    }

    public WhiteMageHealing Healing { get; }
    public ICombatFrame Frame { get; }
    public byte Level { get; }
    public HealerPartySnapshot Allies { get; }
    public WhiteMageGauge? Lilies { get; }
    public AcrTimelineView Timeline { get; }
    public WhiteMageTrackerSnapshot Tracker { get; }
    public long TimelineNowMs => Tracker.TimelineNowMs(Frame);
    public bool Heal { get; }
    public bool DelayCaress { get; }
    public bool Esuna { get; }
    public bool AllowLilyForDamage { get; }
    public bool DungeonSaveBurst { get; }
    public bool Potion { get; }
    public EntitySnapshot? AimedAt { get; }
    public bool CountdownPull { get; }
}
