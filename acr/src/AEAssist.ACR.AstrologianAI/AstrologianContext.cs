using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist.ACR.AstrologianAI;

/// <summary>占星术士单帧栈上求值上下文（<c>readonly ref struct</c>）：聚合帧快照、小队快照、地星状态、时间轴视图与开关，供 GCD/oGCD 优先级链零分配读取。</summary>
internal readonly ref struct AstrologianContext
{
    public AstrologianContext(
        ICombatFrame frame,
        byte level,
        HealerPartySnapshot allies,
        AstrologianStar star,
        AcrTimelineView timeline,
        AstrologianTrackerSnapshot tracker,
        bool heal,
        bool esuna,
        bool saveDungeonBurst,
        bool holdDungeonBurst,
        bool potion = false,
        EntitySnapshot? aimedAt = null)
    {
        Frame = frame;
        Level = level;
        Allies = allies;
        Star = star;
        Timeline = timeline;
        Tracker = tracker;
        Heal = heal;
        Esuna = esuna;
        SaveDungeonBurst = saveDungeonBurst;
        HoldDungeonBurst = holdDungeonBurst;
        Potion = potion;
        AimedAt = aimedAt;
    }

    public ICombatFrame Frame { get; }
    public byte Level { get; }
    public HealerPartySnapshot Allies { get; }
    public AstrologianStar Star { get; }
    public AcrTimelineView Timeline { get; }
    public AstrologianTrackerSnapshot Tracker { get; }
    public long TimelineNowMs => Tracker.TimelineNowMs(Frame);
    public bool Heal { get; }
    public bool Esuna { get; }
    public bool SaveDungeonBurst { get; }
    public bool HoldDungeonBurst { get; }
    public bool Potion { get; }
    public EntitySnapshot? AimedAt { get; }
}
