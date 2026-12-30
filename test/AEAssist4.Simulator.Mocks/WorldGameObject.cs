using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using Dalamud.Game.ClientState.Customize;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Game.ClientState.Party;
using Dalamud.Game.ClientState.Statuses;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using Lumina.Excel;
using ClassJobRow = Lumina.Excel.Sheets.ClassJob;
using OnlineStatusRow = Lumina.Excel.Sheets.OnlineStatus;
using WorldRow = Lumina.Excel.Sheets.World;

namespace AEAssist4.Simulation;

// 世界实体在 Dalamud 对象形状下的无缓存视图（`IGameObject` → `ICharacter` → `IBattleChara` → `IPlayerCharacter`）。
// 仅持有 `(world, objectId)`，每次读取实时查世界以保持单源事实；`Address` 恒为 0，`StatusList` 显式抛 `NotSupportedException`（状态应从帧 `StatusSnapshot` 读取）。
public class WorldGameObject(SimulatedCombatWorld world, ulong objectId) : IGameObject
{
    private readonly SimulatedCombatWorld _world = world;
    private readonly ulong _objectId = objectId;

    protected ulong ObjectId => _objectId;

    // 每个成员现读一次。读不到（对象已被移除/从来不存在）就是 default——"没有这个对象"。
    protected WorldObjectFacts Read() => WorldObjectReader.TryRead(_world, _objectId, out var facts) ? facts : default;

    public nint Address => nint.Zero;
    public uint BaseId => Read().DataId;
    public uint DataId => Read().DataId;
    public uint EntityId => Read().EntityId;
    public ulong GameObjectId => _objectId;
    public uint OwnerId => 0;
    public ushort ObjectIndex => Read().ObjectIndex;
    public ObjectKind ObjectKind => Read().Kind;
    public byte SubKind => 0;
    public float HitboxRadius => Read().HitboxRadiusYalms ?? 0f;
    public bool IsDead => Read().IsDead;
    public bool IsTargetable => Read().IsTargetable;
    public SeString Name => new(new TextPayload(Read().Name));
    public Vector3 Position => Read().PositionYalms ?? Vector3.Zero;
    public float Rotation => Read().FacingRadians ?? 0f;

    // 到本地玩家的距离，量化成 byte（Dalamud 这几个成员就是 byte）。
    public byte CurrentDistance => Quantize(WorldObjectReader.DistanceToPlayer(_world, this));
    public byte YalmDistanceX => Quantize(MathF.Abs(Position.X - _world.Player.PositionYalms.X));
    public byte YalmDistanceZ => Quantize(MathF.Abs(Position.Z - _world.Player.PositionYalms.Z));
    // Dalamud 的 `NextDistance` 是"对象表里下一个对象"的距离——模拟环境没有对象表顺序这回事，如实报 0。
    public byte NextDistance => 0;

    // 世界里没有"实体当前选中的目标"这条事实（`EntitySnapshot.CurrentTargetObjectId` 只有场景声明了才有）。
    public ulong TargetObjectId => Read().CurrentTargetObjectId ?? 0;
    public IGameObject? TargetObject => Read().CurrentTargetObjectId is { } id && id != _objectId
        ? WorldObjects.Create(_world, id)
        : null;

    public bool IsValid() => WorldObjectReader.Exists(_world, _objectId);

    // 同一个世界、同一个 objectId 就是同一个对象——两个门面指向同一份状态，按引用比会把它们判成不同的。
    public bool Equals(IGameObject? other) =>
        other is WorldGameObject otherWorld && ReferenceEquals(otherWorld._world, _world) && otherWorld._objectId == _objectId;

    private static byte Quantize(float yalms) => (byte)Math.Clamp(yalms, 0f, 255f);
}

// 角色层：血量/资源/身份。世界给得出这些，给不出的（装饰、自由部队、坐骑）报空。
public class WorldCharacter(SimulatedCombatWorld world, ulong objectId)
    : WorldGameObject(world, objectId), ICharacter
{
    public ulong ContentId => 0;
    public uint CurrentHp => Read().CurrentHp;
    public uint MaxHp => Read().MaxHp;
    public uint CurrentMp => Read().CurrentMp;
    public uint MaxMp => Read().MaxMp;
    // GP/CP 是采集与制作职业的资源，战斗场景里世界不提供，报 0。
    public uint CurrentGp => 0;
    public uint MaxGp => 0;
    public uint CurrentCp => 0;
    public uint MaxCp => 0;
    public byte ShieldPercentage => (byte)Math.Clamp(Read().ShieldPercent, 0u, 100u);
    public byte Level => Read().Level;
    public uint NameId => Read().NameId;
    public StatusFlags StatusFlags => Read().StatusFlags;
    public SeString CompanyTag => SeString.Empty;

    // RowRef 的 rowId 是存储字段，脱离 ExcelModule 也能读出正确的行号——所以这里给得出"职业是哪一行"，
    // 只是 `.Value` 取不到（没有数据表）。世界没有这条事实时 rowId 为 0，也就是"没有"。
    public RowRef<ClassJobRow> ClassJob => RowRef<ClassJobRow>(Read().JobRowId);
    public RowRef<OnlineStatusRow> OnlineStatus => RowRef<OnlineStatusRow>(Read().OnlineStatusRowId);
    // 坐骑与宠物世界不模拟，空。
    public RowRef<Lumina.Excel.Sheets.Mount>? CurrentMount => null;
    public RowRef<Lumina.Excel.Sheets.Companion>? CurrentMinion => null;

    // 装饰数据世界没有，给形状正确的全零（`ICustomizeData` 是非空引用类型，不能用 null 表达"没有"）。
    public ICustomizeData CustomizeData => WorldCustomizeData.Empty;
    public Span<byte> Customize => default;

    private static RowRef<T> RowRef<T>(uint rowId) where T : struct, Lumina.Excel.IExcelRow<T> =>
        new(null!, rowId, null);
}

// 战斗单位层：读条。玩家与场景实体的读条状态均经 `WorldObjectReader` 单一路径读取。
public class WorldBattleChara(SimulatedCombatWorld world, ulong objectId)
    : WorldCharacter(world, objectId), IBattleChara
{
    public bool IsCasting => Read().IsCasting;
    public bool IsCastInterruptible => Read().IsCastInterruptible;
    public byte CastActionType => Read().IsCasting ? (byte)1 : (byte)0;
    public uint CastActionId => Read().CastActionId;
    public ulong CastTargetObjectId => Read().CastTargetObjectId;

    public float CurrentCastTime
    {
        get
        {
            var facts = Read();
            if (!facts.IsCasting || facts.CastTotalMs is not { } totalMs)
                return 0f;
            var remainingMs = Math.Clamp(facts.CastRemainingMs ?? 0L, 0L, totalMs);
            return (totalMs - remainingMs) / 1000f;
        }
    }

    public float BaseCastTime => (Read().CastTotalMs ?? 0L) / 1000f;
    public float TotalCastTime => (Read().CastTotalMs ?? 0L) / 1000f;

    // 构造不出来的那一个。理由见类型注释——这里明确抛，不返回 null 让调用方在更远的地方接到 NRE。
    public StatusList StatusList => throw new NotSupportedException(
        "模拟环境的游戏对象不提供 StatusList（Dalamud 的 StatusList 没有公开构造函数）。状态在帧的 StatusSnapshot 里。");
}

// 玩家层：`IPlayerCharacter` 只比 `IBattleChara` 多两个世界/家乡属性，世界不模拟它们，rowId 报 0。
public sealed class WorldPlayerCharacter(SimulatedCombatWorld world, ulong objectId)
    : WorldBattleChara(world, objectId), IPlayerCharacter
{
    public RowRef<WorldRow> CurrentWorld => new(null!, 0u, null);
    public RowRef<WorldRow> HomeWorld => new(null!, 0u, null);
}

// 队伍成员在 Dalamud 形状下的门面。它读的是世界的队伍表（不是实体表）：队伍分区与对象表分区
// 在真实环境里也是两张表，同一个 id 在两边都出现是常态。
public sealed class WorldPartyMember(SimulatedCombatWorld world, ulong objectId) : IPartyMember
{
    private readonly SimulatedCombatWorld _world = world;
    private readonly ulong _objectId = objectId;

    private bool Read(out PartyMemberSnapshot member)
    {
        foreach (var candidate in _world.Party)
        {
            if (candidate.ObjectId != _objectId)
                continue;
            member = candidate;
            return true;
        }

        member = default;
        return false;
    }

    public IntPtr Address => IntPtr.Zero;
    // `IPartyMember.ObjectId` 在 Dalamud 里是 `EntityId` 的废弃别名，但接口成员仍要实现，
    // 而实现它就得碰这个过时成员——所以这里按成员粒度压掉 CS0618。
    #pragma warning disable CS0618
    public uint ObjectId => (uint)_objectId;
    #pragma warning restore CS0618
    // 与对象层同一个约定：这个仓里 ObjectId 与 EntityId 是同一个游戏实体 id（见 `SimEntity` 的说明）。
    public uint EntityId => (uint)_objectId;
    public ulong ContentId => 0;
    public uint CurrentHP => Read(out var m) ? m.CurrentHp ?? 0 : 0;
    public uint MaxHP => Read(out var m) ? m.MaxHp ?? 0 : 0;
    public ushort CurrentMP => (ushort)Math.Min(Read(out var m) ? m.CurrentMp ?? 0 : 0, ushort.MaxValue);
    public ushort MaxMP => (ushort)Math.Min(Read(out var m) ? m.MaxMp ?? 0 : 0, ushort.MaxValue);
    public byte Level => Read(out var m) ? m.Level ?? (byte)0 : (byte)0;
    public byte Sex => 0;
    public Vector3 Position => Read(out var m) ? m.PositionYalms ?? Vector3.Zero : Vector3.Zero;
    public RowRef<ClassJobRow> ClassJob => new(null!, Read(out var m) ? (uint)(m.JobId ?? 0) : 0u, null);
    // 世界/区域世界不模拟，rowId 报 0。
    public RowRef<Lumina.Excel.Sheets.TerritoryType> Territory => new(null!, 0u, null);
    public RowRef<WorldRow> World => new(null!, 0u, null);
    // 队伍表里没有名字（`SimEntity` 才有），按 id 去实体表里取；取不到报空字符串而不是编一个。
    public SeString Name => new(new TextPayload(
        _world.TryGetEntity(_objectId, out var entity) ? entity.Name : string.Empty));
    // 与游戏对象同一个理由：构造不出来，明确抛。队伍成员的状态在帧的 `StatusSnapshot` 里（按 ObjectId 配对）。
    public StatusList Statuses => throw new NotSupportedException(
        "模拟环境的队伍成员不提供 Statuses（Dalamud 的 StatusList 没有公开构造函数）。状态在帧的 StatusSnapshot 里。");
    // 队伍分区与实体分区是同一批实体，两个门面指向同一个 objectId。
    public IGameObject GameObject => WorldObjects.Create(_world, _objectId) ?? new WorldBattleChara(_world, _objectId);

    public bool Equals(IPartyMember? other) =>
        other is WorldPartyMember otherMember && ReferenceEquals(otherMember._world, _world) && otherMember._objectId == _objectId;
}

// 按 objectId 造一个世界支撑的游戏对象；世界里没有这个 id 时报 null（不造一个空壳）。
public static class WorldObjects
{
    /// <summary>世界里有没有这个对象。对象表据此决定要不要报它。</summary>
    public static bool Exists(SimulatedCombatWorld world, ulong objectId) => WorldObjectReader.Exists(world, objectId);

    /// <summary>造一个世界支撑的游戏对象；世界里没有这个 id 时报 null。</summary>
    public static IGameObject? Create(SimulatedCombatWorld world, ulong objectId)
    {
        if (!WorldObjectReader.TryRead(world, objectId, out var facts))
            return null;

        // 玩家与队友是 Pc（`MemApiTarget.IsPlayer` 就是看这个），其余按分类落到 BattleNpc。
        return facts.Kind == ObjectKind.Pc
            ? new WorldPlayerCharacter(world, objectId)
            : new WorldBattleChara(world, objectId);
    }
}

// 世界实体在 Dalamud 形状下的一次读取结果。
//
// 它是一次读的临时结果，不是缓存的载体：对象层的每个成员都现读一次，读完就丢。存在的理由是
// "怎么把世界的一条记录翻译成这些字段"只有一处，而不是为了让谁把它存下来。
public readonly record struct WorldObjectFacts(
    uint DataId,
    uint EntityId,
    ObjectKind Kind,
    ushort ObjectIndex,
    Vector3? PositionYalms,
    float? HitboxRadiusYalms,
    float? FacingRadians,
    bool IsDead,
    bool IsTargetable,
    bool IsCasting,
    uint CastActionId,
    long? CastRemainingMs,
    uint CurrentHp,
    uint MaxHp,
    uint CurrentMp,
    uint MaxMp,
    uint ShieldPercent,
    byte Level,
    uint JobRowId,
    uint OnlineStatusRowId,
    uint NameId,
    string Name,
    ulong? CurrentTargetObjectId)
{
    // 从帧中的敌对与战斗标记映射；未建模的其余位保持为 None。
    public StatusFlags StatusFlags { get; init; }
    public long? CastTotalMs { get; init; }
    public bool IsCastInterruptible { get; init; }
    public ulong CastTargetObjectId { get; init; }
}

// 世界数据到对象层字段的唯一翻译入口。
// `ObjectId` 与 `EntityId` 共用同一游戏实体 ID（与 `MemApiCombatFrameSnapshotSource` 一致）；
// `ObjectKind` 由实体声明或分类推算（敌对 → `BattleNpc`，其余 → `Pc`）。
// 本地玩家优先读取玩家记录，保持与 `IMemApiClient` 及帧玩家分区同源；其余 ID 依次查实体表与队伍表。
public static class WorldObjectReader
{
    public static bool Exists(SimulatedCombatWorld world, ulong objectId) => TryRead(world, objectId, out _);

    public static bool TryRead(SimulatedCombatWorld world, ulong objectId, out WorldObjectFacts facts)
    {
        if (world.IsSourceLost || objectId == 0)
        {
            facts = default;
            return false;
        }

        if (world.Player.ObjectId == objectId)
        {
            var player = world.Player;
            facts = new WorldObjectFacts(
                DataId: (uint)player.Job,
                EntityId: (uint)player.ObjectId,
                Kind: ObjectKind.Pc,
                ObjectIndex: IndexOf(world, objectId),
                PositionYalms: player.PositionYalms,
                HitboxRadiusYalms: player.HitboxRadiusYalms,
                FacingRadians: player.FacingRadians,
                IsDead: player.IsDead,
                // 活着才能被选中。恒报 true 时，血量归零的玩家经对象表读还是"可选中"，
                // 与帧里的玩家分区（那里 IsDead 会跟着变）是同一批事实的两个答案。
                IsTargetable: !player.IsDead,
                // 读条从世界的咏唱状态来：帧里的玩家分区读的是同一处（`ReadPlayer`）。
                // 写死 false/0/null 会让"世界说在咏唱、对象表说没在咏唱"。
                IsCasting: world.CastingActionId != 0,
                CastActionId: world.CastingActionId,
                CastRemainingMs: world.CastRemainingMs,
                CurrentHp: player.CurrentHp,
                MaxHp: player.MaxHp,
                CurrentMp: player.CurrentMp,
                MaxMp: player.MaxMp,
                ShieldPercent: 0,
                Level: player.Level,
                JobRowId: (uint)player.Job,
                OnlineStatusRowId: 0,
                NameId: 0,
                Name: player.Name,
                CurrentTargetObjectId: world.CurrentTargetObjectId)
            {
                StatusFlags = world.Encounter.InCombat == true ? StatusFlags.InCombat : StatusFlags.None,
                CastTotalMs = world.CastTotalMs,
                IsCastInterruptible = false,
                CastTargetObjectId = world.CastTargetObjectId ?? 0
            };
            return true;
        }

        if (world.TryGetEntity(objectId, out var entity))
        {
            var snapshot = entity.Snapshot;
            facts = new WorldObjectFacts(
                DataId: snapshot.DataId,
                EntityId: (uint)snapshot.ObjectId,
                Kind: entity.ObjectKind is { } kind ? ToDalamudKind(kind) : KindOf(snapshot.Category),
                ObjectIndex: IndexOf(world, objectId),
                PositionYalms: snapshot.PositionYalms,
                HitboxRadiusYalms: snapshot.HitboxRadiusYalms,
                FacingRadians: snapshot.FacingRadians,
                IsDead: snapshot.IsDead ?? false,
                IsTargetable: snapshot.IsTargetable ?? false,
                IsCasting: snapshot.IsCasting ?? false,
                CastActionId: snapshot.CastActionId ?? 0,
                CastRemainingMs: snapshot.CastRemainingMs,
                CurrentHp: snapshot.CurrentHp ?? 0,
                MaxHp: snapshot.MaxHp ?? 0,
                CurrentMp: snapshot.CurrentMp ?? 0,
                MaxMp: snapshot.MaxMp ?? 0,
                ShieldPercent: snapshot.ShieldPercent ?? 0,
                // 实体快照里没有等级这条事实；训练假人的 NameId 是唯一的身份事实（541）。
                Level: 0,
                JobRowId: 0,
                OnlineStatusRowId: 0,
                NameId: snapshot.BattleNpcNameId ?? (snapshot.IsDummy == true ? 541u : 0u),
                Name: entity.Name,
                CurrentTargetObjectId: snapshot.CurrentTargetObjectId)
            {
                StatusFlags = (snapshot.IsHostile == true ? StatusFlags.Hostile : StatusFlags.None)
                            | (snapshot.InCombat == true ? StatusFlags.InCombat : StatusFlags.None),
                CastTotalMs = snapshot.IsCasting == true ? snapshot.CastTotalMs ?? snapshot.CastRemainingMs : null,
                IsCastInterruptible = snapshot.IsCasting == true && snapshot.IsCastInterruptible == true,
                CastTargetObjectId = snapshot.IsCasting == true ? snapshot.CastTargetObjectId ?? 0 : 0
            };
            return true;
        }

        foreach (var member in world.Party)
        {
            if (member.ObjectId != objectId)
                continue;

            facts = new WorldObjectFacts(
                DataId: 0,
                EntityId: (uint)member.ObjectId,
                Kind: member.IsNpcBuddy ? ObjectKind.BattleNpc : ObjectKind.Pc,
                ObjectIndex: 0,
                PositionYalms: member.PositionYalms,
                HitboxRadiusYalms: member.HitboxRadiusYalms,
                FacingRadians: member.FacingRadians,
                IsDead: member.IsDead ?? false,
                IsTargetable: member.IsTargetable ?? false,
                IsCasting: member.IsCasting ?? false,
                CastActionId: member.CastActionId ?? 0,
                CastRemainingMs: member.CastRemainingMs,
                CurrentHp: member.CurrentHp ?? 0,
                MaxHp: member.MaxHp ?? 0,
                CurrentMp: member.CurrentMp ?? 0,
                MaxMp: member.MaxMp ?? 0,
                ShieldPercent: 0,
                Level: member.Level ?? 0,
                JobRowId: (uint)(member.JobId ?? 0),
                OnlineStatusRowId: 0,
                NameId: 0,
                Name: world.TryGetEntity(objectId, out var owner) ? owner.Name : string.Empty,
                CurrentTargetObjectId: null)
            {
                CastTotalMs = member.IsCasting == true ? member.CastRemainingMs : null,
                IsCastInterruptible = false,
                CastTargetObjectId = 0
            };
            return true;
        }

        facts = default;
        return false;
    }

    /// <summary>对象到本地玩家的距离（yalms）。位置读不到的两侧都报 `Vector3.Zero`，所以这里不会失败。</summary>
    public static float DistanceToPlayer(SimulatedCombatWorld world, WorldGameObject obj) =>
        Vector3.Distance(obj.Position, world.Player.PositionYalms);

    private static ObjectKind ToDalamudKind(SimObjectKind kind) => kind switch
    {
        SimObjectKind.Pc => ObjectKind.Pc,
        SimObjectKind.BattleNpc => ObjectKind.BattleNpc,
        _ => (ObjectKind)(byte)kind
    };

    private static ObjectKind KindOf(CombatEntityCategory category) => category switch
    {
        CombatEntityCategory.Hostile => ObjectKind.BattleNpc,
        _ => ObjectKind.Pc
    };

    // 实体在世界的定长表里的下标——`IGameObject.ObjectIndex` 就是"对象表里的位次"，这是最接近的对应物。
    private static ushort IndexOf(SimulatedCombatWorld world, ulong objectId)
    {
        var index = 0;
        foreach (var entity in world.Entities)
        {
            if (entity.Snapshot.ObjectId == objectId)
                return (ushort)index;
            index++;
        }

        return 0;
    }
}

// 装饰数据的空值：全零。世界不模拟外观，而 `ICustomizeData` 是非空引用类型，
// "没有"只能用形状正确的全零表达（不能用 null）。
internal sealed class WorldCustomizeData : ICustomizeData
{
    public static WorldCustomizeData Empty { get; } = new();

    public byte Race => 0;
    public byte Sex => 0;
    public byte BodyType => 0;
    public byte Height => 0;
    public byte Tribe => 0;
    public byte Face => 0;
    public byte Hairstyle => 0;
    public byte SkinColor => 0;
    public byte EyeColorLeft => 0;
    public byte EyeColorRight => 0;
    public byte HairColor => 0;
    public byte HighlightsColor => 0;
    public byte TattooColor => 0;
    public byte Eyebrows => 0;
    public byte Nose => 0;
    public byte Jaw => 0;
    public byte LipColorFurPattern => 0;
    public byte MuscleMass => 0;
    public byte TailShape => 0;
    public byte BustSize => 0;
    public byte FacePaintColor => 0;
    public bool Highlights => false;
    public bool FacialFeature1 => false;
    public bool FacialFeature2 => false;
    public bool FacialFeature3 => false;
    public bool FacialFeature4 => false;
    public bool FacialFeature5 => false;
    public bool FacialFeature6 => false;
    public bool FacialFeature7 => false;
    public bool LegacyTattoo => false;
    public byte EyeShape => 0;
    public bool SmallIris => false;
    public byte Mouth => 0;
    public bool Lipstick => false;
    public byte FacePaint => 0;
    public bool FacePaintReversed => false;
}
