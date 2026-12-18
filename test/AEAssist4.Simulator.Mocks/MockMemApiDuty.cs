using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.MemApi;
using AEAssist4.Simulation;
using Lumina.Excel.Sheets;

namespace AEAssist4.Simulator.Mocks;

// IMemApiDuty 的模拟实现：随战斗变化的那部分读模拟战斗世界，静态读数留在原处。
//
// 副本状态、Boss 战、任务中、深层迷宫、高难、PvP、区域与天气全部来自世界里的同一份遭遇快照
// （帧里的遭遇分区就是那一份）——恒报"在副本/Boss/8 人"会让帧里另有一套值，同一批事实两个答案。
// 副本名与人数不随战斗变化，是固定 fixture，留在原地。
public sealed class MockMemApiDuty(SimulatedCombatWorld world) : IMemApiDuty
{
    public bool IsBoundByDuty() => world.Encounter.DutyState == DutyState.InProgress;
    public bool? IsDutyStarted() => world.Encounter.IsDutyStarted;
    public bool IsOver() => world.Encounter.DutyState == DutyState.Complete;
    public bool InBossBattle() => world.Encounter.InBossBattle == true;
    public bool InMission() => world.Encounter.InMission == true;
    public ContentFinderCondition? DutyInfo() => null;
    public string DutyName() => "Simulator Duty";
    public int DutyMembersNumber() => 8;
    // 等级同步与帧里的遭遇分区同源，未同步时返回 null。
    public byte? LevelSyncLevel() => world.Encounter.IsLevelSynced == true ? world.Encounter.SyncedLevel : null;
    public uint GetCurrentTerritoryId() => world.TerritoryId;
    // 天气 id 的签名不可空，读不到时 0 是"没有天气"这个事实本身，不是编一个值。
    public byte GetWeatherId() => world.Encounter.WeatherId ?? 0;
    public bool IsHighEndDuty() => world.Encounter.IsHighEndDuty == true;
    public bool IsPvP() => world.Encounter.IsPvp == true;
    public bool InDeepDungeon() => world.Encounter.InDeepDungeon == true;
    public bool InVariantCriterionDungeon() => false;
}
