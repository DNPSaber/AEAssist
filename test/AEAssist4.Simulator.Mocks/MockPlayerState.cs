using AEAssist4.Simulation;
using Dalamud.Game.Player;
using Dalamud.Plugin.Services;
using Lumina.Excel;
using Lumina.Excel.Sheets;
using ClassJobRow = Lumina.Excel.Sheets.ClassJob;

namespace AEAssist4.Simulator.Mocks;

// IPlayerState 的模拟实现：真实 `MemApiClient` 读的那四项（名字/等级/职业/EntityId）由世界供给。
//
// 这四项写死在替身里（"SimPlayer" 90 级）会与帧里的玩家分区（读世界）变成同一批事实的两个答案，
// 场景换玩家时只有一边跟着变；两边同源之后 `MemApiClient` 才能在模拟环境下跑真实实现。
//
// 其余成员（属性点、出生日月、导师状态、收藏点……）和战斗无关，世界不提供，报固定值。
public class MockPlayerState(SimulatedCombatWorld world) : IPlayerState
{
    public string CharacterName => world.Player.Name;
    public short Level => world.Player.Level;
    // 与 `WorldObjectReader` 同一个约定：这个仓里 ObjectId 与 EntityId 是同一个游戏实体 id。
    public uint EntityId => (uint)world.Player.ObjectId;
    // RowRef 的 rowId 是存储字段，没有 ExcelModule 也读得出正确的行号——`MemApiClient.ToJobId` 要的就是它。
    public RowRef<ClassJobRow> ClassJob => new(null!, (uint)world.Player.Job, null);
    public RowRef<ClassJobRow> FirstClass => ClassJob;

    public short EffectiveLevel => world.EffectivePlayerLevel;
    public short GetClassJobLevel(ClassJob classJob) => Level;

    public int BaseDexterity => 100;
    public int BaseIntelligence => 100;
    public int BaseMind => 100;
    public int BasePiety => 100;
    public uint BaseRestedExperience => 0;
    public int BaseStrength => 100;
    public int BaseVitality => 100;
    public byte BirthDay => 1;
    public byte BirthMonth => 1;
    public ulong ContentId { get; set; }
    public RowRef<World> CurrentWorld => new(null!, 0u, null);
    public byte DeliveryLevel => 0;
    public IReadOnlyList<RowRef<Aetheryte>> FavoriteAetherytes => [];
    public RowRef<Aetheryte> FreeAetheryte => new(null!, 0u, null);
    public RowRef<GrandCompany> GrandCompany => new(null!, 0u, null);
    public RowRef<GuardianDeity> GuardianDeity => new(null!, 0u, null);
    public RowRef<Aetheryte> HomeAetheryte => new(null!, 0u, null);
    public RowRef<World> HomeWorld => new(null!, 0u, null);
    public bool IsBattleMentor => false;
    public bool IsLevelSynced => world.Encounter.IsLevelSynced == true;
    public bool IsLoaded => true;
    public bool IsMentor => false;
    public bool IsNovice => false;
    public bool IsReturner => false;
    public bool IsTradeMentor => false;
    public bool IsAwayFromKeyboard => false;
    public MentorVersion MentorVersion => MentorVersion.None;
    public short PlayerCommendations => 0;
    public RowRef<Race> Race => new(null!, 0u, null);
    public Sex Sex => Sex.Male;
    public RowRef<Town> StartTown => new(null!, 0u, null);
    public RowRef<Tribe> Tribe => new(null!, 0u, null);

    public int GetAttribute(PlayerAttribute attribute) => 100;
    public int GetClassJobExperience(ClassJob classJob) => 0;
    public float GetDesynthesisLevel(ClassJob classJob) => 0f;
    public byte GetGrandCompanyRank(GrandCompany grandCompany) => 0;
}
