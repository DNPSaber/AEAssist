namespace AEAssist4.Simulation;

// 世界事件种类。序号即同一时刻的消费顺序：值是全序里的第二段（见 `WorldEventQueue.Compare`）。
//
// 为什么不复用 `AEAssist4.CombatRoutine.Ai.Planning.PlanEventOrder`：那一份是 planner 事件的全序，
// 而这里有一半事件（排队窗口、诗心判定、时间轴边、死亡）
// 在那边没有语义位置。两边共用的只是"按 (时刻, 种类序, 来源序号) 排"这个形状。
public enum WorldEventKind : byte
{
    // GCD 冷却完成前 500ms：可以提前把动作排进队列，也是策略"知道 GCD 快好了"的求值点。
    InputQueueOpen = 0,

    // 时间轴某一段的起点或终点（机制窗、可选中窗、爆发窗的边）。
    ScheduleBoundary = 1,

    // 时间轴目标出现。
    TargetSpawn = 2,

    // 时间轴目标离场。
    TargetDespawn = 3,

    // 时间轴目标的可选中区间起止。
    TargetableChange = 4,

    // 玩家进入死亡窗口。
    Death = 5,

    // 玩家复活（死亡窗口结束）。
    Resurrect = 6,

    // GCD 复唱完毕。
    GcdReady = 7,

    // 某个复唱组转好（技能复唱完毕或充能恢复）。
    CooldownReady = 8,

    // 读条/引导结束。
    CastComplete = 9,

    // 动画锁结束：下一次可以织入 oGCD 的时刻。
    AnimationLockEnd = 10,

    // 歌生效期间的 3 秒诗心判定边界。
    ProcTick = 11,

    // 量谱的定时边界：歌结束、Army's Muse 到期、Army's Ethos 到期。
    GaugeBoundary = 12,

    // 一发动作声明的状态真正落地（use 之后 `StatusLandDelayMs`）。索引落在世界侧的待落地槽里，
    // 落地时刻才挂状态、锁 DoT 快照、起算持续时间。排在跳伤/到期之前：同一毫秒落地先于消费它们。
    StatusLand = 13,

    // 一条 DoT 的一次跳伤。逐条 DoT 各自一条事件，落在真实的全局 3 秒网格上。
    DotTick = 14,

    // 挂在玩家/队友身上的状态到期。
    BuffExpire = 15,

    // 挂在敌对目标身上的状态到期。
    DebuffExpire = 16,

    // 战斗结束（时间轴总长）。
    CombatEnd = 17,

    // 按预定时刻主动取消自身状态，SourceOrdinal 为状态 ID。
    RemoveOwnedStatus = 18,

    // NPC 读条结束，SourceOrdinal 为 NPC 读条代次。
    NpcCastComplete = 19,

    // 玩家动作战果延迟落地（EffectLandDelayMs > 0 时结算 MP、量谱、连击并发送 ActionEffect 事件）。
    ActionEffectLand = 20,
}
