using Lumina.Excel.Sheets;

namespace AEAssist4.Framework.MemApi;
// 副本信息 MemApi 接口。

public interface IMemApiDuty
{
    // ── 副本状态 ──────────────────────────────────────────────────────

    /// <summary>是否在副本中 (进出都有动画锁)</summary>
    bool IsBoundByDuty();
    /// <summary>Includes alternate duty flags during preparation and restarts.</summary>
    bool IsInDutyCondition() => IsBoundByDuty();
    /// <summary>客户端是否已确认当前副本开始，副本外或未采样时为 null。</summary>
    bool? IsDutyStarted();
    /// <summary>副本是否已结束</summary>
    bool IsOver();
    /// <summary>是否在 Boss 战中</summary>
    bool InBossBattle();
    /// <summary>是否在执行副本任务中</summary>
    bool InMission();

    // ── 副本信息 ──────────────────────────────────────────────────────

    /// <summary>当前副本配置信息</summary>
    ContentFinderCondition? DutyInfo();
    /// <summary>当前副本名称</summary>
    string DutyName();
    /// <summary>副本成员数量</summary>
    int DutyMembersNumber();
    /// <summary>
    /// 当前内容的等级同步等级；不在副本内或读不到配置时为 null。
    /// 读的是**同步等级本身**，"是否已被同步"由调用方拿玩家等级与它比较得出，
    /// 见 MemApiCombatFrameSnapshotSource。
    /// </summary>
    byte? LevelSyncLevel();

    // ── 地图 / 天气 / 类型 ────────────────────────────────────────────

    /// <summary>获取当前地图 ID</summary>
    uint GetCurrentTerritoryId();
    /// <summary>获取当前天气 ID</summary>
    byte GetWeatherId();
    /// <summary>是否高难副本</summary>
    bool IsHighEndDuty();
    /// <summary>是否 PvP 区域</summary>
    bool IsPvP();
    /// <summary>是否在深层迷宫中</summary>
    bool InDeepDungeon();
    /// <summary>是否在特殊迷宫探索（V&amp;C Dungeon）中</summary>
    bool InVariantCriterionDungeon();
}
