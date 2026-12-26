using System.Globalization;

namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>读条触发器匹配的阶段时机。</summary>
public enum TimelineCastStage : byte
{
    /// <summary>开始读条。</summary>
    Start = 0,

    /// <summary>读条完成。</summary>
    Finish = 1,
}

/// <summary>阶段触发器种类：覆盖时间、血量、读条、效果、生成/退场、状态、标点、连线、场地机关、导演更新、动作时间轴、可选中切换、台词、变量与逻辑组合。</summary>
public enum TimelinePhaseTriggerKind : byte
{
    /// <summary>相对当前阶段已流逝时间（或绝对时刻）触发。</summary>
    Time = 0,

    /// <summary>实体血量低于指定百分比时触发。</summary>
    HpBelow = 1,

    /// <summary>技能读条（开始或完成）时触发。</summary>
    AbilityCast = 2,

    /// <summary>技能产生效果判定时触发。</summary>
    ActionEffect = 3,

    /// <summary>指定实体生成时触发。</summary>
    ActorSpawn = 4,

    /// <summary>实体可选中状态发生边沿切换时触发。</summary>
    TargetableChanged = 5,

    /// <summary>台词文本或 NPC Yell ID 出现时触发。</summary>
    VoiceLine = 6,

    /// <summary>时间轴变量匹配指定值时触发。</summary>
    Variable = 7,

    /// <summary>任一子触发器成立即触发。</summary>
    Any = 8,

    /// <summary>所有子触发器同时成立才触发。</summary>
    All = 9,

    /// <summary>指定状态获得或移除（含可选最低层数）时触发。</summary>
    StatusChanged = 10,

    /// <summary>指定实体退场（单个或全部清除）时触发。</summary>
    ActorDespawn = 11,

    /// <summary>头顶标点出现时触发。</summary>
    Headmarker = 12,

    /// <summary>连线建立或断开时触发。</summary>
    Tether = 13,

    /// <summary>场地机关/地形变化事件匹配时触发。</summary>
    MapEffect = 14,

    /// <summary>副本导演状态更新匹配时触发。</summary>
    DirectorUpdate = 15,

    /// <summary>实体播放指定动作时间轴时触发。</summary>
    ActionTimeline = 16,

    /// <summary>区域天气 ID 变化为指定天气时触发。</summary>
    WeatherChanged = 17,
}

/// <summary>
/// 不可变的阶段触发器值树：支持单一原子触发条件以及 <see cref="TimelinePhaseTriggerKind.Any"/> / <see cref="TimelinePhaseTriggerKind.All"/> 组合。
/// </summary>
public sealed record TimelinePhaseTrigger
{
    private TimelinePhaseTrigger() { }

    /// <summary>触发器的 <c>any</c>/<c>all</c> 最大嵌套深度。</summary>
    public const int MaxDepth = 16;

    private int Depth { get; init; }

    /// <summary>触发器种类。</summary>
    public TimelinePhaseTriggerKind Kind { get; private init; }

    /// <summary><see cref="TimelinePhaseTriggerKind.Time"/> 使用的时间偏移（毫秒）。</summary>
    public long AtMs { get; private init; }

    /// <summary><see cref="TimelinePhaseTriggerKind.HpBelow"/> 使用的血量阈值百分比（(0, 100]）。</summary>
    public float HpPercent { get; private init; }

    /// <summary><see cref="TimelinePhaseTriggerKind.AbilityCast"/> / <see cref="TimelinePhaseTriggerKind.ActionEffect"/> 使用的技能 ID。</summary>
    public uint ActionId { get; private init; }

    /// <summary>
    /// 计数型事件触发器要求第几次出现（从进入当前阶段起计数，1 表示任意一次）。可用于
    /// <see cref="TimelinePhaseTriggerKind.AbilityCast"/>、<see cref="TimelinePhaseTriggerKind.ActionEffect"/>、
    /// <see cref="TimelinePhaseTriggerKind.StatusChanged"/>、<see cref="TimelinePhaseTriggerKind.Headmarker"/>、
    /// <see cref="TimelinePhaseTriggerKind.Tether"/>、<see cref="TimelinePhaseTriggerKind.MapEffect"/>、
    /// <see cref="TimelinePhaseTriggerKind.DirectorUpdate"/> 与 <see cref="TimelinePhaseTriggerKind.ActionTimeline"/>。
    /// </summary>
    public int Occurrence { get; private init; } = 1;

    /// <summary><see cref="TimelinePhaseTriggerKind.AbilityCast"/> 匹配的读条时机（默认 <see cref="TimelineCastStage.Start"/>）。</summary>
    public TimelineCastStage CastStage { get; private init; }

    /// <summary><see cref="TimelinePhaseTriggerKind.ActorSpawn"/> / <see cref="TimelinePhaseTriggerKind.ActorDespawn"/> 使用的实体名称 ID。</summary>
    public uint NameId { get; private init; }

    /// <summary><see cref="TimelinePhaseTriggerKind.ActorDespawn"/> 是否要求所有匹配实体均已退场。</summary>
    public bool AllCleared { get; private init; }

    /// <summary><see cref="TimelinePhaseTriggerKind.VoiceLine"/> 使用的台词片段。</summary>
    public string? Text { get; private init; }

    /// <summary><see cref="TimelinePhaseTriggerKind.VoiceLine"/> 可选匹配的 NPC Yell ID。</summary>
    public uint? YellId { get; private init; }

    /// <summary><see cref="TimelinePhaseTriggerKind.StatusChanged"/> 使用的状态 ID。</summary>
    public uint StatusId { get; private init; }

    /// <summary><see cref="TimelinePhaseTriggerKind.StatusChanged"/> 匹配获得（true）还是移除（false）。</summary>
    public bool StatusGained { get; private init; }

    /// <summary><see cref="TimelinePhaseTriggerKind.StatusChanged"/> 要求的最少层数。</summary>
    public uint? MinStacks { get; private init; }

    /// <summary><see cref="TimelinePhaseTriggerKind.Headmarker"/> 使用的标点图标 ID。</summary>
    public uint IconId { get; private init; }

    /// <summary><see cref="TimelinePhaseTriggerKind.Tether"/> 使用的连线类型 ID。</summary>
    public uint TetherId { get; private init; }

    /// <summary><see cref="TimelinePhaseTriggerKind.Tether"/> 匹配建立（true）还是断开（false）。</summary>
    public bool Active { get; private init; }

    /// <summary><see cref="TimelinePhaseTriggerKind.MapEffect"/> 使用的场地机关索引。</summary>
    public byte MapIndex { get; private init; }

    /// <summary><see cref="TimelinePhaseTriggerKind.MapEffect"/> 使用的场地状态字。</summary>
    public uint MapState { get; private init; }

    /// <summary><see cref="TimelinePhaseTriggerKind.DirectorUpdate"/> 使用的更新命令 ID。</summary>
    public uint DirectorUpdateId { get; private init; }

    /// <summary><see cref="TimelinePhaseTriggerKind.DirectorUpdate"/> 可选匹配的参数 1。</summary>
    public uint? DirectorParam1 { get; private init; }

    /// <summary><see cref="TimelinePhaseTriggerKind.ActionTimeline"/> 使用的动作时间轴 ID。</summary>
    public ushort ActionTimelineId { get; private init; }

    /// <summary><see cref="TimelinePhaseTriggerKind.WeatherChanged"/> 使用的天气 ID。</summary>
    public byte? WeatherId { get; private init; }

    /// <summary><see cref="TimelinePhaseTriggerKind.Variable"/> 使用的变量名。</summary>
    public string? VariableName { get; private init; }

    /// <summary><see cref="TimelinePhaseTriggerKind.Variable"/> 使用的目标值文本。</summary>
    public string? VariableValue { get; private init; }

    /// <summary>可选过滤：实体 DataId。</summary>
    public uint? EntityDataId { get; private init; }

    /// <summary>可选过滤：实体 BNpcNameId。</summary>
    public uint? BnpcNameId { get; private init; }

    /// <summary><see cref="TimelinePhaseTriggerKind.TargetableChanged"/> 目标可选中期望状态。</summary>
    public bool Targetable { get; private init; }

    /// <summary>组合触发器的子条件列表；叶子触发器为空。</summary>
    public IReadOnlyList<TimelinePhaseTrigger> Children { get; private init; } = [];

    /// <summary>是否只依赖纯时间即可在离线展开中自解析。</summary>
    public bool IsSelfResolving => Kind == TimelinePhaseTriggerKind.Time;

    /// <summary>构造时间触发器。</summary>
    public static TimelinePhaseTrigger Time(long atMs)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(atMs);
        return new() { Kind = TimelinePhaseTriggerKind.Time, AtMs = atMs };
    }

    /// <summary>构造血量跌破触发器。</summary>
    public static TimelinePhaseTrigger HpBelow(float hpPercent, uint? entityDataId = null, uint? bnpcNameId = null)
    {
        if (!(hpPercent > 0f && hpPercent <= 100f))
            throw new ArgumentOutOfRangeException(nameof(hpPercent), hpPercent, "HpPercent must be in (0, 100].");
        return new()
        {
            Kind = TimelinePhaseTriggerKind.HpBelow,
            HpPercent = hpPercent,
            EntityDataId = entityDataId,
            BnpcNameId = bnpcNameId,
        };
    }

    /// <summary>构造读条触发器。</summary>
    /// <param name="actionId">技能 ID。</param>
    /// <param name="entityDataId">可选：施法者的 DataId。</param>
    /// <param name="bnpcNameId">可选：施法者的 BNpcNameId。</param>
    /// <param name="occurrence">要求第几次读条出现（进入阶段起计数，1 表示任意一次）。</param>
    /// <param name="stage">读条匹配时机（开始或完成）。</param>
    public static TimelinePhaseTrigger AbilityCast(
        uint actionId,
        uint? entityDataId = null,
        uint? bnpcNameId = null,
        int occurrence = 1,
        TimelineCastStage stage = TimelineCastStage.Start)
    {
        if (actionId == 0)
            throw new ArgumentOutOfRangeException(nameof(actionId), actionId, "ActionId must be non-zero.");
        if (!Enum.IsDefined(stage))
            throw new ArgumentOutOfRangeException(nameof(stage), stage, "Invalid cast stage.");
        return new()
        {
            Kind = TimelinePhaseTriggerKind.AbilityCast,
            ActionId = actionId,
            EntityDataId = entityDataId,
            BnpcNameId = bnpcNameId,
            Occurrence = ValidateOccurrence(occurrence),
            CastStage = stage,
        };
    }

    /// <summary>构造效果判定触发器。</summary>
    /// <param name="actionId">技能 ID。</param>
    /// <param name="entityDataId">可选：施法者的 DataId。</param>
    /// <param name="bnpcNameId">可选：施法者的 BNpcNameId。</param>
    /// <param name="occurrence">要求第几次效果判定出现（进入阶段起计数，1 表示任意一次）。</param>
    public static TimelinePhaseTrigger ActionEffect(uint actionId, uint? entityDataId = null, uint? bnpcNameId = null, int occurrence = 1)
    {
        if (actionId == 0)
            throw new ArgumentOutOfRangeException(nameof(actionId), actionId, "ActionId must be non-zero.");
        return new()
        {
            Kind = TimelinePhaseTriggerKind.ActionEffect,
            ActionId = actionId,
            EntityDataId = entityDataId,
            BnpcNameId = bnpcNameId,
            Occurrence = ValidateOccurrence(occurrence),
        };
    }

    /// <summary>触发器的 occurrence 上限：超过该值的“第 N 次”多半是规格写错。</summary>
    public const int MaxOccurrence = 64;

    private static int ValidateOccurrence(int occurrence)
    {
        if (occurrence is < 1 or > MaxOccurrence)
            throw new ArgumentOutOfRangeException(nameof(occurrence), occurrence, "Occurrence must be in [1, 64].");
        return occurrence;
    }

    /// <summary>构造实体生成触发器。</summary>
    public static TimelinePhaseTrigger ActorSpawn(uint nameId, uint? entityDataId = null)
    {
        if (nameId == 0 && entityDataId is null or 0)
            throw new ArgumentException("ActorSpawn requires nameId or entityDataId.");
        return new()
        {
            Kind = TimelinePhaseTriggerKind.ActorSpawn,
            NameId = nameId,
            EntityDataId = entityDataId,
        };
    }

    /// <summary>构造可选中状态变化触发器。</summary>
    public static TimelinePhaseTrigger TargetableChanged(bool targetable, uint? entityDataId = null, uint? bnpcNameId = null) =>
        new()
        {
            Kind = TimelinePhaseTriggerKind.TargetableChanged,
            Targetable = targetable,
            EntityDataId = entityDataId,
            BnpcNameId = bnpcNameId,
        };

    /// <summary>构造台词触发器。</summary>
    public static TimelinePhaseTrigger VoiceLine(string? text = null, uint? yellId = null)
    {
        if (yellId is 0)
            throw new ArgumentOutOfRangeException(nameof(yellId), yellId, "YellId must be positive.");
        var normalizedText = string.IsNullOrWhiteSpace(text) ? null : text;
        if (normalizedText is null && yellId is null)
            throw new ArgumentException("VoiceLine requires non-empty text or positive yellId.");
        return new()
        {
            Kind = TimelinePhaseTriggerKind.VoiceLine,
            Text = normalizedText,
            YellId = yellId,
        };
    }

    /// <summary>构造状态变化触发器。</summary>
    public static TimelinePhaseTrigger StatusChanged(
        uint statusId,
        bool gained = true,
        uint? minStacks = null,
        uint? entityDataId = null,
        uint? bnpcNameId = null,
        int occurrence = 1)
    {
        if (statusId == 0)
            throw new ArgumentOutOfRangeException(nameof(statusId), statusId, "StatusId must be non-zero.");
        if (minStacks is 0)
            throw new ArgumentOutOfRangeException(nameof(minStacks), minStacks, "MinStacks must be positive.");
        return new()
        {
            Kind = TimelinePhaseTriggerKind.StatusChanged,
            StatusId = statusId,
            StatusGained = gained,
            MinStacks = minStacks,
            EntityDataId = entityDataId,
            BnpcNameId = bnpcNameId,
            Occurrence = ValidateOccurrence(occurrence),
        };
    }

    /// <summary>构造实体退场触发器。</summary>
    public static TimelinePhaseTrigger ActorDespawn(uint nameId = 0, uint? entityDataId = null, bool allCleared = false)
    {
        if (nameId == 0 && entityDataId is null or 0)
            throw new ArgumentException("ActorDespawn requires nameId or entityDataId.");
        return new()
        {
            Kind = TimelinePhaseTriggerKind.ActorDespawn,
            NameId = nameId,
            EntityDataId = entityDataId,
            AllCleared = allCleared,
        };
    }

    /// <summary>构造头顶标点触发器。</summary>
    public static TimelinePhaseTrigger Headmarker(
        uint iconId,
        uint? entityDataId = null,
        uint? bnpcNameId = null,
        int occurrence = 1)
    {
        if (iconId == 0)
            throw new ArgumentOutOfRangeException(nameof(iconId), iconId, "IconId must be non-zero.");
        return new()
        {
            Kind = TimelinePhaseTriggerKind.Headmarker,
            IconId = iconId,
            EntityDataId = entityDataId,
            BnpcNameId = bnpcNameId,
            Occurrence = ValidateOccurrence(occurrence),
        };
    }

    /// <summary>构造连线触发器。</summary>
    public static TimelinePhaseTrigger Tether(
        uint tetherId,
        bool active = true,
        uint? entityDataId = null,
        uint? bnpcNameId = null,
        int occurrence = 1)
    {
        if (tetherId == 0)
            throw new ArgumentOutOfRangeException(nameof(tetherId), tetherId, "TetherId must be non-zero.");
        return new()
        {
            Kind = TimelinePhaseTriggerKind.Tether,
            TetherId = tetherId,
            Active = active,
            EntityDataId = entityDataId,
            BnpcNameId = bnpcNameId,
            Occurrence = ValidateOccurrence(occurrence),
        };
    }

    /// <summary>构造场地机关/地形变化触发器。</summary>
    public static TimelinePhaseTrigger MapEffect(byte mapIndex, uint mapState, int occurrence = 1) =>
        new()
        {
            Kind = TimelinePhaseTriggerKind.MapEffect,
            MapIndex = mapIndex,
            MapState = mapState,
            Occurrence = ValidateOccurrence(occurrence),
        };

    /// <summary>构造副本导演状态更新触发器。</summary>
    public static TimelinePhaseTrigger DirectorUpdate(uint updateId, uint? param1 = null, int occurrence = 1)
    {
        if (updateId == 0)
            throw new ArgumentOutOfRangeException(nameof(updateId), updateId, "DirectorUpdateId must be non-zero.");
        return new()
        {
            Kind = TimelinePhaseTriggerKind.DirectorUpdate,
            DirectorUpdateId = updateId,
            DirectorParam1 = param1,
            Occurrence = ValidateOccurrence(occurrence),
        };
    }

    /// <summary>构造动作时间轴播放触发器。</summary>
    public static TimelinePhaseTrigger ActionTimeline(
        ushort actionTimelineId,
        uint? entityDataId = null,
        uint? bnpcNameId = null,
        int occurrence = 1)
    {
        if (actionTimelineId == 0)
            throw new ArgumentOutOfRangeException(nameof(actionTimelineId), actionTimelineId, "ActionTimelineId must be non-zero.");
        return new()
        {
            Kind = TimelinePhaseTriggerKind.ActionTimeline,
            ActionTimelineId = actionTimelineId,
            EntityDataId = entityDataId,
            BnpcNameId = bnpcNameId,
            Occurrence = ValidateOccurrence(occurrence),
        };
    }

    /// <summary>构造天气变化触发器。</summary>
    public static TimelinePhaseTrigger WeatherChanged(byte weatherId, int occurrence = 1)
    {
        if (weatherId == 0)
            throw new ArgumentOutOfRangeException(nameof(weatherId), weatherId, "WeatherId must be positive.");
        return new()
        {
            Kind = TimelinePhaseTriggerKind.WeatherChanged,
            WeatherId = weatherId,
            Occurrence = ValidateOccurrence(occurrence),
        };
    }

    /// <summary>构造变量匹配触发器。</summary>
    public static TimelinePhaseTrigger Variable(string variableName, string? variableValue)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(variableName);
        return new()
        {
            Kind = TimelinePhaseTriggerKind.Variable,
            VariableName = variableName,
            VariableValue = variableValue,
        };
    }

    /// <summary>构造任一成立即触发的组合触发器。</summary>
    public static TimelinePhaseTrigger Any(IReadOnlyList<TimelinePhaseTrigger> children)
    {
        var (copy, depth) = ValidateChildren(children, "Any");
        return new() { Kind = TimelinePhaseTriggerKind.Any, Children = copy, Depth = depth };
    }

    /// <summary>构造全部成立才触发的组合触发器。</summary>
    public static TimelinePhaseTrigger All(IReadOnlyList<TimelinePhaseTrigger> children)
    {
        var (copy, depth) = ValidateChildren(children, "All");
        return new() { Kind = TimelinePhaseTriggerKind.All, Children = copy, Depth = depth };
    }

    private static (IReadOnlyList<TimelinePhaseTrigger> Copy, int Depth) ValidateChildren(
        IReadOnlyList<TimelinePhaseTrigger> children,
        string kindName)
    {
        ArgumentNullException.ThrowIfNull(children);
        if (children.Count == 0)
            throw new ArgumentException($"{kindName} trigger requires at least one child.", nameof(children));

        var copy = new TimelinePhaseTrigger[children.Count];
        var maxChildDepth = 0;
        for (var i = 0; i < children.Count; i++)
        {
            var child = children[i] ?? throw new ArgumentException($"{kindName} trigger child at index {i} cannot be null.", nameof(children));
            copy[i] = child;
            if (child.Depth > maxChildDepth)
                maxChildDepth = child.Depth;
        }

        var depth = maxChildDepth + 1;
        if (depth > MaxDepth)
            throw new ArgumentException($"{kindName} trigger exceeds max nesting depth {MaxDepth}.", nameof(children));

        return (Array.AsReadOnly(copy), depth);
    }

    /// <summary>生成确定性的摘要文本（用于日志与哈希规范化）。</summary>
    public string Describe() => Kind switch
    {
        TimelinePhaseTriggerKind.Time => string.Create(CultureInfo.InvariantCulture, $"time {AtMs}ms"),
        TimelinePhaseTriggerKind.HpBelow => string.Create(CultureInfo.InvariantCulture, $"hp<{HpPercent:0.##}%"),
        TimelinePhaseTriggerKind.AbilityCast => CastStage == TimelineCastStage.Finish
            ? string.Create(CultureInfo.InvariantCulture, $"cast-finish {ActionId}x{Occurrence}")
            : string.Create(CultureInfo.InvariantCulture, $"cast {ActionId}x{Occurrence}"),
        TimelinePhaseTriggerKind.ActionEffect => string.Create(CultureInfo.InvariantCulture, $"effect {ActionId}x{Occurrence}"),
        TimelinePhaseTriggerKind.ActorSpawn => string.Create(CultureInfo.InvariantCulture, $"spawn {NameId}/{EntityDataId ?? 0}"),
        TimelinePhaseTriggerKind.TargetableChanged => string.Create(CultureInfo.InvariantCulture, $"targetable={Targetable}"),
        TimelinePhaseTriggerKind.VoiceLine => (Text, YellId) switch
        {
            (not null, not null) => string.Create(CultureInfo.InvariantCulture, $"line \"{Text}\" (yell {YellId.Value})"),
            (null, not null) => string.Create(CultureInfo.InvariantCulture, $"yell {YellId.Value}"),
            _ => $"line \"{Text}\"",
        },
        TimelinePhaseTriggerKind.Variable => $"var {VariableName}={VariableValue}",
        TimelinePhaseTriggerKind.Any => $"any({string.Join(",", Children.Select(c => c.Describe()))})",
        TimelinePhaseTriggerKind.All => $"all({string.Join(",", Children.Select(c => c.Describe()))})",
        TimelinePhaseTriggerKind.StatusChanged => string.Create(
            CultureInfo.InvariantCulture,
            $"status {StatusId} {(StatusGained ? "+" : "-")}{(MinStacks is { } stacks ? $">={stacks}" : string.Empty)}x{Occurrence}"),
        TimelinePhaseTriggerKind.ActorDespawn => string.Create(
            CultureInfo.InvariantCulture,
            $"despawn {NameId}/{EntityDataId ?? 0}{(AllCleared ? ":all" : string.Empty)}"),
        TimelinePhaseTriggerKind.Headmarker => string.Create(CultureInfo.InvariantCulture, $"headmarker {IconId}x{Occurrence}"),
        TimelinePhaseTriggerKind.Tether => string.Create(
            CultureInfo.InvariantCulture,
            $"tether {TetherId}={(Active ? "on" : "off")}x{Occurrence}"),
        TimelinePhaseTriggerKind.MapEffect => string.Create(
            CultureInfo.InvariantCulture,
            $"map-effect {MapIndex}:{MapState:X8}x{Occurrence}"),
        TimelinePhaseTriggerKind.DirectorUpdate => string.Create(
            CultureInfo.InvariantCulture,
            $"director {DirectorUpdateId:X8}{(DirectorParam1 is { } p1 ? $":{p1:X8}" : string.Empty)}x{Occurrence}"),
        TimelinePhaseTriggerKind.ActionTimeline => string.Create(CultureInfo.InvariantCulture, $"action-timeline {ActionTimelineId}x{Occurrence}"),
        TimelinePhaseTriggerKind.WeatherChanged => string.Create(CultureInfo.InvariantCulture, $"weather {WeatherId ?? 0}x{Occurrence}"),
        _ => string.Create(CultureInfo.InvariantCulture, $"unknown({(byte)Kind})"),
    };

    /// <summary>按值比较触发器及组合子节点。</summary>
    public bool Equals(TimelinePhaseTrigger? other)
    {
        if (ReferenceEquals(this, other))
            return true;
        if (other is null)
            return false;

        if (Kind != other.Kind
            || AtMs != other.AtMs
            || !HpPercent.Equals(other.HpPercent)
            || ActionId != other.ActionId
            || Occurrence != other.Occurrence
            || CastStage != other.CastStage
            || NameId != other.NameId
            || AllCleared != other.AllCleared
            || !string.Equals(Text, other.Text, StringComparison.Ordinal)
            || YellId != other.YellId
            || StatusId != other.StatusId
            || StatusGained != other.StatusGained
            || MinStacks != other.MinStacks
            || IconId != other.IconId
            || TetherId != other.TetherId
            || Active != other.Active
            || MapIndex != other.MapIndex
            || MapState != other.MapState
            || DirectorUpdateId != other.DirectorUpdateId
            || DirectorParam1 != other.DirectorParam1
            || ActionTimelineId != other.ActionTimelineId
            || WeatherId != other.WeatherId
            || !string.Equals(VariableName, other.VariableName, StringComparison.Ordinal)
            || !string.Equals(VariableValue, other.VariableValue, StringComparison.Ordinal)
            || EntityDataId != other.EntityDataId
            || BnpcNameId != other.BnpcNameId
            || Targetable != other.Targetable)
        {
            return false;
        }

        var children = Children;
        var otherChildren = other.Children;
        if (children.Count != otherChildren.Count)
            return false;
        for (var i = 0; i < children.Count; i++)
        {
            if (!EqualityComparer<TimelinePhaseTrigger>.Default.Equals(children[i], otherChildren[i]))
                return false;
        }
        return true;
    }

    /// <summary>计算触发器及组合子节点的值哈希。</summary>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Kind);
        hash.Add(AtMs);
        hash.Add(HpPercent);
        hash.Add(ActionId);
        hash.Add(Occurrence);
        hash.Add(CastStage);
        hash.Add(NameId);
        hash.Add(AllCleared);
        hash.Add(Text, StringComparer.Ordinal);
        hash.Add(YellId);
        hash.Add(StatusId);
        hash.Add(StatusGained);
        hash.Add(MinStacks);
        hash.Add(IconId);
        hash.Add(TetherId);
        hash.Add(Active);
        hash.Add(MapIndex);
        hash.Add(MapState);
        hash.Add(DirectorUpdateId);
        hash.Add(DirectorParam1);
        hash.Add(ActionTimelineId);
        hash.Add(WeatherId);
        hash.Add(VariableName, StringComparer.Ordinal);
        hash.Add(VariableValue, StringComparer.Ordinal);
        hash.Add(EntityDataId);
        hash.Add(BnpcNameId);
        hash.Add(Targetable);
        var children = Children;
        for (var i = 0; i < children.Count; i++)
            hash.Add(children[i]);
        return hash.ToHashCode();
    }
}

/// <summary>阶段转移边：当 <see cref="Trigger"/> 成立时跳转到 <see cref="TargetPhaseId"/>；按优先级降序竞争。</summary>
public sealed record TimelinePhaseTransition
{
    private readonly long _entryOffsetMs;

    /// <summary>构造一条阶段转移边。</summary>
    public TimelinePhaseTransition(string TargetPhaseId, TimelinePhaseTrigger Trigger, int Priority = 0)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(TargetPhaseId);
        ArgumentNullException.ThrowIfNull(Trigger);
        this.TargetPhaseId = TargetPhaseId;
        this.Trigger = Trigger;
        this.Priority = Priority;
    }

    /// <summary>目标阶段 ID。</summary>
    public string TargetPhaseId { get; init; }

    /// <summary>转移触发条件。</summary>
    public TimelinePhaseTrigger Trigger { get; init; }

    /// <summary>竞争优先级（越大越优先）。</summary>
    public int Priority { get; init; }

    /// <summary>备用锚点恢复时，目标阶段已经流逝的毫秒数。</summary>
    public long EntryOffsetMs
    {
        get => _entryOffsetMs;
        init
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            _entryOffsetMs = value;
        }
    }

    /// <summary>解构为目标阶段 ID、触发器与优先级。</summary>
    public void Deconstruct(out string TargetPhaseId, out TimelinePhaseTrigger Trigger, out int Priority)
    {
        TargetPhaseId = this.TargetPhaseId;
        Trigger = this.Trigger;
        Priority = this.Priority;
    }
}

/// <summary>阶段内时钟校准点：在期望偏移窗口内匹配触发器后，把阶段流逝时钟校准到 <see cref="ExpectedOffsetMs"/>。</summary>
public sealed record TimelinePhaseSyncPoint
{
    /// <summary>构造一个阶段内时钟校准点。</summary>
    public TimelinePhaseSyncPoint(long ExpectedOffsetMs, long WindowBeforeMs, long WindowAfterMs, TimelinePhaseTrigger Trigger)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(ExpectedOffsetMs);
        ArgumentOutOfRangeException.ThrowIfNegative(WindowBeforeMs);
        ArgumentOutOfRangeException.ThrowIfNegative(WindowAfterMs);
        ArgumentNullException.ThrowIfNull(Trigger);
        this.ExpectedOffsetMs = ExpectedOffsetMs;
        this.WindowBeforeMs = WindowBeforeMs;
        this.WindowAfterMs = WindowAfterMs;
        this.Trigger = Trigger;
    }

    /// <summary>期望校准到的阶段内偏移（毫秒）。</summary>
    public long ExpectedOffsetMs { get; init; }

    /// <summary>允许提前匹配的窗口时长（毫秒）。</summary>
    public long WindowBeforeMs { get; init; }

    /// <summary>允许延后匹配的窗口时长（毫秒）。</summary>
    public long WindowAfterMs { get; init; }

    /// <summary>校准触发条件。</summary>
    public TimelinePhaseTrigger Trigger { get; init; }

    /// <summary>解构为期望偏移、前窗口、后窗口与触发器。</summary>
    public void Deconstruct(out long ExpectedOffsetMs, out long WindowBeforeMs, out long WindowAfterMs, out TimelinePhaseTrigger Trigger)
    {
        ExpectedOffsetMs = this.ExpectedOffsetMs;
        WindowBeforeMs = this.WindowBeforeMs;
        WindowAfterMs = this.WindowAfterMs;
        Trigger = this.Trigger;
    }
}

/// <summary>阶段内相对时间偏移窗口脚本。</summary>
public readonly record struct TimelinePhaseScript(
    long OffsetMs,
    long DurationMs,
    TimelineWindowFlags Window,
    string? TargetId = null)
{
    /// <summary>校验单条窗口脚本的偏移、时长与标志有效性。</summary>
    public void Validate(string phaseId)
    {
        if (OffsetMs < 0)
            throw new InvalidOperationException($"Phase '{phaseId}' script offset {OffsetMs}ms must be >= 0.");
        if (DurationMs <= 0)
            throw new InvalidOperationException($"Phase '{phaseId}' script duration {DurationMs}ms must be > 0.");
        if (Window == TimelineWindowFlags.None)
            throw new InvalidOperationException($"Phase '{phaseId}' script must specify at least one window flag.");
    }
}

/// <summary>阶段图中的单个阶段节点：包含入口触发、相对窗口、机制事件、转移边与时钟校准点。</summary>
public sealed record TimelinePhase
{
    /// <summary>构造一个阶段节点；所有集合都会被复制为不可变副本。</summary>
    public TimelinePhase(
        string id,
        string? name,
        TimelinePhaseTrigger? entryTrigger,
        IReadOnlyList<TimelinePhaseScript> windows,
        IReadOnlyList<TimelineEncounterEvent> events,
        IReadOnlyList<TimelinePhaseTransition> transitions,
        IReadOnlyList<TimelinePhaseSyncPoint> syncPoints,
        bool reentrant = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentNullException.ThrowIfNull(windows);
        ArgumentNullException.ThrowIfNull(events);
        ArgumentNullException.ThrowIfNull(transitions);
        ArgumentNullException.ThrowIfNull(syncPoints);

        Id = id;
        Name = name;
        EntryTrigger = entryTrigger;
        Windows = Array.AsReadOnly(windows.ToArray());
        Events = Array.AsReadOnly(events.ToArray());
        Transitions = Array.AsReadOnly(transitions.ToArray());
        SyncPoints = Array.AsReadOnly(syncPoints.ToArray());
        Reentrant = reentrant;

        for (var index = 0; index < Windows.Count; index++)
            Windows[index].Validate(id);
    }

    private readonly IReadOnlyDictionary<string, string>? _nameI18n;

    /// <summary>阶段唯一 ID。</summary>
    public string Id { get; }

    /// <summary>可选显示名。</summary>
    public string? Name { get; }

    /// <summary>可选多语言显示名映射（键为语言标识，如 <c>zh-CN</c>、<c>en</c>）。</summary>
    public IReadOnlyDictionary<string, string>? NameI18n
    {
        get => _nameI18n;
        init => _nameI18n = TimelineLocale.NormalizeOptionalMap(value);
    }

    /// <summary>按指定语言解析阶段展示名，缺失时依次回退 <c>en</c>、<c>zh-CN</c>、<see cref="Name"/> 与 <see cref="Id"/>。</summary>
    public string GetDisplayName(string? lang)
        => TimelineLocale.Resolve(NameI18n, string.IsNullOrWhiteSpace(Name) ? Id : Name, lang);

    /// <summary>可选入口触发器（离线展开或默认起算点）。</summary>
    public TimelinePhaseTrigger? EntryTrigger { get; }

    /// <summary>阶段内相对窗口列表。</summary>
    public IReadOnlyList<TimelinePhaseScript> Windows { get; }

    /// <summary>阶段内机制事件列表。</summary>
    public IReadOnlyList<TimelineEncounterEvent> Events { get; }

    /// <summary>从本阶段出发的转移边列表。</summary>
    public IReadOnlyList<TimelinePhaseTransition> Transitions { get; }

    /// <summary>本阶段内的时钟同步校准点列表。</summary>
    public IReadOnlyList<TimelinePhaseSyncPoint> SyncPoints { get; }

    private readonly long? _expectedDurationMs;
    private readonly IReadOnlyList<TimelinePositionalLock> _positionalLocks = [];

    /// <summary>是否允许从同一阶段或已访问阶段再次进入。</summary>
    public bool Reentrant { get; }

    /// <summary>可选阶段期望持续时间（毫秒）；非空时必须大于 0。</summary>
    public long? ExpectedDurationMs
    {
        get => _expectedDurationMs;
        init
        {
            if (value is <= 0)
                throw new ArgumentOutOfRangeException(nameof(ExpectedDurationMs), value, "ExpectedDurationMs must be positive.");
            _expectedDurationMs = value;
        }
    }

    /// <summary>阶段内声明的可选近战身位锁定窗口列表（空列表表示无显式身位锁窗）。</summary>
    public IReadOnlyList<TimelinePositionalLock> PositionalLocks
    {
        get => _positionalLocks;
        init => _positionalLocks = value is null || value.Count == 0 ? [] : Array.AsReadOnly(value.ToArray());
    }

    /// <summary>按值比较阶段节点及所有集合字段。</summary>
    public bool Equals(TimelinePhase? other)
    {
        if (ReferenceEquals(this, other))
            return true;
        if (other is null)
            return false;

        if (!string.Equals(Id, other.Id, StringComparison.Ordinal)
            || !string.Equals(Name, other.Name, StringComparison.Ordinal)
            || !EqualityComparer<TimelinePhaseTrigger?>.Default.Equals(EntryTrigger, other.EntryTrigger)
            || Reentrant != other.Reentrant
            || ExpectedDurationMs != other.ExpectedDurationMs
            || !TimelineLocale.MapsEqual(NameI18n, other.NameI18n))
        {
            return false;
        }

        return ListEquals(Windows, other.Windows)
            && ListEquals(Events, other.Events)
            && ListEquals(Transitions, other.Transitions)
            && ListEquals(SyncPoints, other.SyncPoints)
            && ListEquals(PositionalLocks, other.PositionalLocks);
    }

    /// <summary>计算阶段节点及所有集合字段的值哈希。</summary>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Id, StringComparer.Ordinal);
        hash.Add(Name, StringComparer.Ordinal);
        hash.Add(EntryTrigger);
        hash.Add(Reentrant);
        hash.Add(ExpectedDurationMs);
        TimelineLocale.AddMapHash(ref hash, NameI18n);
        AddListHash(ref hash, Windows);
        AddListHash(ref hash, Events);
        AddListHash(ref hash, Transitions);
        AddListHash(ref hash, SyncPoints);
        AddListHash(ref hash, PositionalLocks);
        return hash.ToHashCode();
    }

    private static bool ListEquals<T>(IReadOnlyList<T> left, IReadOnlyList<T> right)
    {
        if (left.Count != right.Count)
            return false;
        var comparer = EqualityComparer<T>.Default;
        for (var i = 0; i < left.Count; i++)
        {
            if (!comparer.Equals(left[i], right[i]))
                return false;
        }
        return true;
    }

    private static void AddListHash<T>(ref HashCode hash, IReadOnlyList<T> items)
    {
        hash.Add(items.Count);
        for (var i = 0; i < items.Count; i++)
            hash.Add(items[i]);
    }
}

/// <summary>
/// 副本阶段图：声明初始阶段与阶段集合，并确保初始阶段和所有转移目标都存在且阶段 ID 唯一。
/// </summary>
public sealed record TimelinePhaseGraph
{
    /// <summary>构造并校验阶段图。</summary>
    public TimelinePhaseGraph(string initialPhaseId, IReadOnlyList<TimelinePhase> phases)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(initialPhaseId);
        ArgumentNullException.ThrowIfNull(phases);

        var copy = phases.ToArray();
        var knownIds = new HashSet<string>(StringComparer.Ordinal);
        for (var index = 0; index < copy.Length; index++)
        {
            var phase = copy[index] ?? throw new ArgumentNullException(nameof(phases));
            if (!knownIds.Add(phase.Id))
                throw new ArgumentException($"Duplicate phase id '{phase.Id}'.", nameof(phases));
        }

        if (!knownIds.Contains(initialPhaseId))
            throw new ArgumentException($"InitialPhaseId '{initialPhaseId}' does not exist in phases.", nameof(initialPhaseId));

        for (var index = 0; index < copy.Length; index++)
        {
            var phase = copy[index];
            for (var t = 0; t < phase.Transitions.Count; t++)
            {
                var transition = phase.Transitions[t];
                if (!knownIds.Contains(transition.TargetPhaseId))
                {
                    throw new ArgumentException(
                        $"Phase '{phase.Id}' transition target '{transition.TargetPhaseId}' does not exist.",
                        nameof(phases));
                }
            }
        }

        InitialPhaseId = initialPhaseId;
        Phases = Array.AsReadOnly(copy);
    }

    /// <summary>开场初始阶段 ID。</summary>
    public string InitialPhaseId { get; }

    /// <summary>阶段集合（按声明顺序）。</summary>
    public IReadOnlyList<TimelinePhase> Phases { get; }

    /// <summary>按值比较阶段图及全部阶段节点。</summary>
    public bool Equals(TimelinePhaseGraph? other)
    {
        if (ReferenceEquals(this, other))
            return true;
        if (other is null)
            return false;
        if (!string.Equals(InitialPhaseId, other.InitialPhaseId, StringComparison.Ordinal)
            || Phases.Count != other.Phases.Count)
        {
            return false;
        }
        for (var i = 0; i < Phases.Count; i++)
        {
            if (!Equals(Phases[i], other.Phases[i]))
                return false;
        }
        return true;
    }

    /// <summary>计算阶段图及全部阶段节点的值哈希。</summary>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(InitialPhaseId, StringComparer.Ordinal);
        hash.Add(Phases.Count);
        for (var i = 0; i < Phases.Count; i++)
            hash.Add(Phases[i]);
        return hash.ToHashCode();
    }

    /// <summary>是否包含不能仅靠绝对时间自解析的非时间触发或动态转移。</summary>
    public bool NeedsResolution
    {
        get
        {
            for (var index = 0; index < Phases.Count; index++)
            {
                var phase = Phases[index];
                if (phase.EntryTrigger is { IsSelfResolving: false })
                    return true;
                for (var t = 0; t < phase.Transitions.Count; t++)
                {
                    if (!phase.Transitions[t].Trigger.IsSelfResolving)
                        return true;
                }
            }

            return false;
        }
    }
}
