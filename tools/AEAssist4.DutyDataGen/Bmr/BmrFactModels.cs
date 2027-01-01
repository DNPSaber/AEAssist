using System.Numerics;

namespace AEAssist4.DutyDataGen.Bmr;

/// <summary>审计发现的严重级别。</summary>
internal enum AuditSeverity
{
    P0 = 0,
    P1 = 1,
    P2 = 2
}

/// <summary>StayMove 组件中单个状态 ID 的语义角色。</summary>
internal enum StayMoveRole
{
    Unknown = 0,
    Pyretic = 1,
    NoMovement = 2,
    Freezing = 3
}

/// <summary>规范化场地事实（供 BMR 与 AE4 双向对比）。</summary>
internal sealed record FactArena(
    bool IsSimpleBossModule,
    bool ArenaResolved,
    bool CenterResolved,
    BmrArenaKind Kind,
    Vector2 CenterXZ,
    float HalfWidthOrRadius,
    float HalfLength,
    float RotationRad,
    bool IsDynamic,
    bool HasSetArenaBounds = false);

/// <summary>规范化 AoE 事实（DonutSector 统一采用 AE4 顺序：Outer, Inner, HalfAngleRad）。</summary>
internal sealed record FactAoe(
    uint ActionId,
    string BmrBaseType,
    bool ExpectCastLocation,
    string OriginSource,
    string Shape,
    float Param1,
    float Param2,
    float Param3,
    bool IsCharge,
    string SourceComponent);

/// <summary>规范化分散/分摊/死刑分摊/直线分摊事实。</summary>
internal sealed record FactSpreadStack(
    string Kind,
    uint ActionId,
    uint IconId,
    float Radius,
    float InnerRadius,
    float HalfWidth,
    string SourceComponent);

/// <summary>规范化击退/吸引事实。</summary>
internal sealed record FactKnockback(
    uint ActionId,
    float Distance,
    bool IsRadial,
    bool IsDrawIn,
    bool IgnoreImmunes,
    string SourceComponent);

/// <summary>规范化视线机制事实。</summary>
internal sealed record FactGaze(
    uint ActionId,
    bool Inverted,
    string SourceComponent);

/// <summary>规范化踩塔事实。</summary>
internal sealed record FactTower(
    uint ActionId,
    float Radius,
    int MinSoakers,
    int MaxSoakers,
    string SourceComponent);

/// <summary>规范化强制位移/停手/混乱/滑冰状态事实。</summary>
internal sealed record FactKinematicsStatus(
    string Kind,
    uint[] StatusIds,
    StayMoveRole[] Roles,
    string SourceComponent);

/// <summary>规范化危险地面事实。</summary>
internal sealed record FactVoidzone(
    float Radius,
    uint ActionId,
    uint[] ObjectDataIds,
    string SourceComponent);

/// <summary>规范化战斗协同提示事实（Raidwide/TankBuster/Cleanse/Interrupt/Dispel/TankSwap/HealCheck）。</summary>
internal sealed record FactCombatHint(
    string Kind,
    uint ActionId,
    uint StatusId,
    byte Severity,
    string HintCode,
    string SourceComponent);

/// <summary>直接构造 HazardSpec 或调用 HazardPrimitive.CreateDonutSector 的参数检查事实。</summary>
internal sealed record FactDirectHazardSwap(
    string Location,
    string Shape,
    float Param1,
    float Param2,
    float Param3);

/// <summary>从 BMR Boss 模块提取的规范化事实。</summary>
internal sealed class BmrBossFact
{
    public string DutyKey { get; set; } = string.Empty;
    public uint TerritoryId { get; set; }
    public uint CfcId { get; set; }
    public string BossClassName { get; init; } = string.Empty;
    public string Namespace { get; init; } = string.Empty;
    public string RelativePath { get; init; } = string.Empty;
    public string GroupType { get; init; } = string.Empty;
    public uint PrimaryActorOid { get; set; }
    public HashSet<uint> SecondaryBossOids { get; } = [];
    public FactArena Arena { get; set; } = new(false, false, false, BmrArenaKind.Circle, Vector2.Zero, 20f, 20f, 0f, false);
    public HashSet<uint> ActionIds { get; } = [];
    public HashSet<uint> StatusIds { get; } = [];
    public HashSet<uint> IconIds { get; } = [];
    public HashSet<uint> TetherIds { get; } = [];
    public HashSet<int> MapEffectIndices { get; } = [];
    public List<FactAoe> AoeFacts { get; } = [];
    public List<FactSpreadStack> SpreadStackFacts { get; } = [];
    public List<FactKnockback> KnockbackFacts { get; } = [];
    public List<FactGaze> GazeFacts { get; } = [];
    public List<FactTower> TowerFacts { get; } = [];
    public List<FactKinematicsStatus> KinematicsStatusFacts { get; } = [];
    public List<FactVoidzone> VoidzoneFacts { get; } = [];
}

/// <summary>从 AE4 副本脚本单个 Boss 阶段提取的规范化事实。</summary>
internal sealed class Ae4StageFact
{
    public string DutyKey { get; init; } = string.Empty;
    public uint TerritoryId { get; init; }
    public string StageName { get; init; } = string.Empty;
    public string ScriptPath { get; init; } = string.Empty;
    public bool IsSingleBoss { get; init; }
    public List<uint> RegisteredOids { get; } = [];
    public FactArena Arena { get; set; } = new(false, false, false, BmrArenaKind.Circle, Vector2.Zero, 20f, 20f, 0f, false);
    public HashSet<uint> AllReferencedUIntIds { get; } = [];
    public HashSet<uint> CustomHandledActionIds { get; } = [];
    public HashSet<uint> RegisteredActionIds { get; } = [];
    public List<FactAoe> AoeFacts { get; } = [];
    public List<FactSpreadStack> SpreadStackFacts { get; } = [];
    public List<FactKnockback> KnockbackFacts { get; } = [];
    public List<FactGaze> GazeFacts { get; } = [];
    public List<FactTower> TowerFacts { get; } = [];
    public List<FactKinematicsStatus> KinematicsStatusFacts { get; } = [];
    public List<FactVoidzone> VoidzoneFacts { get; } = [];
    public List<FactCombatHint> CombatHintFacts { get; } = [];
    public List<FactDirectHazardSwap> DirectDonutSectors { get; } = [];
    public bool HasAnyRuleConsumer { get; set; }
    public bool HasTransformer { get; set; }
    public List<string> InertDeclarations { get; } = [];
}

/// <summary>单条审计差异发现。</summary>
internal sealed record AuditFinding(
    AuditSeverity Severity,
    string RuleCode,
    string DutyKey,
    uint TerritoryId,
    string BossName,
    string StageName,
    string Message,
    string BmrValue,
    string Ae4Value,
    string SourcePath);

/// <summary>保留的手写绝本记录。</summary>
internal sealed record PreservedUltimateEntry(
    string DutyKey,
    uint TerritoryId,
    uint CfcId,
    int BmrBossCount);

/// <summary>未能匹配到 AE4 阶段的 BMR Boss 模块记录。</summary>
internal sealed record UnmatchedBossEntry(
    string DutyKey,
    uint TerritoryId,
    uint CfcId,
    string BossClassName,
    uint PrimaryActorOid,
    string RelativePath);

/// <summary>Layer 1 规范化事实对比审计报告。</summary>
internal sealed class AuditReport
{
    public string GeneratedAtUtc { get; init; } = DateTime.UtcNow.ToString("O");
    public int DutiesAudited { get; set; }
    public int TotalBmrBossModules { get; set; }
    public int MatchedBossModules { get; set; }
    public int UnmatchedBossModules { get; set; }
    public List<PreservedUltimateEntry> PreservedUltimates { get; } = [];
    public List<UnmatchedBossEntry> UnmatchedBosses { get; } = [];
    public List<AuditFinding> Findings { get; } = [];

    public int P0Count => Findings.Count(f => f.Severity == AuditSeverity.P0);
    public int P1Count => Findings.Count(f => f.Severity == AuditSeverity.P1);
    public int P2Count => Findings.Count(f => f.Severity == AuditSeverity.P2);
}
