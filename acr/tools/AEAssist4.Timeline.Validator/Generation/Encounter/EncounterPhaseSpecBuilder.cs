namespace AEAssist4.Timeline.Validator.Generation.Encounter;

/// <summary>
/// 离线副本阶段规格流式构建器：收集副本元信息与各阶段定义并生成 <see cref="EncounterPhaseSpecDocument"/>（schema v1）。
/// </summary>
public sealed class EncounterPhaseSpecBuilder
{
    private string? _encounterId;
    private string? _title;
    private string? _author;
    private string? _notes;
    private List<uint>? _excludeActions;
    private readonly List<EncounterPhaseBuilder> _phases = [];
    private readonly HashSet<string> _phaseIds = new(StringComparer.Ordinal);

    /// <summary>初始化空阶段规格构建器（供脚本经 <see cref="Encounter"/> 指定副本标识）。</summary>
    public EncounterPhaseSpecBuilder()
    {
    }

    /// <summary>使用已知副本标识与可选标题初始化阶段规格构建器。</summary>
    public EncounterPhaseSpecBuilder(string encounterId, string? title = null)
    {
        Encounter(encounterId, title);
    }

    /// <summary>声明目标副本标识与可选显示标题。</summary>
    public EncounterPhaseSpecBuilder Encounter(string encounterId, string? title = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(encounterId);
        _encounterId = encounterId;
        if (title is not null)
            _title = title;
        return this;
    }

    /// <summary>声明阶段规格作者署名。</summary>
    public EncounterPhaseSpecBuilder Author(string author)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(author);
        _author = author;
        return this;
    }

    /// <summary>附加整份阶段规格的说明备注。</summary>
    public EncounterPhaseSpecBuilder Notes(string notes)
    {
        _notes = notes;
        return this;
    }

    /// <summary>声明整份副本中应排除的无名或特殊自动攻击技能 ID 列表。</summary>
    public EncounterPhaseSpecBuilder ExcludeActions(params uint[] actionIds)
    {
        ArgumentNullException.ThrowIfNull(actionIds);
        if (actionIds.Length == 0)
            return this;

        _excludeActions ??= [];
        foreach (var id in actionIds)
        {
            if (id != 0 && !_excludeActions.Contains(id))
                _excludeActions.Add(id);
        }
        return this;
    }

    /// <summary>声明或追加一个阶段并返回其流式配置构建器。</summary>
    public EncounterPhaseBuilder Phase(string id, string? name = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        if (!_phaseIds.Add(id))
            throw new InvalidOperationException($"Duplicate phase id '{id}' in EncounterPhaseSpecBuilder.");

        var builder = new EncounterPhaseBuilder(this, id, name);
        _phases.Add(builder);
        return builder;
    }

    /// <summary>构造最终的 <see cref="EncounterPhaseSpecDocument"/>（<c>SchemaVersion = 1</c>）。</summary>
    public EncounterPhaseSpecDocument Build()
    {
        if (string.IsNullOrWhiteSpace(_encounterId))
            throw new InvalidOperationException("EncounterPhaseSpecBuilder requires Encounter(encounterId) before Build().");
        if (_phases.Count == 0)
            throw new InvalidOperationException("EncounterPhaseSpecBuilder requires at least one Phase(...) before Build().");

        var builtPhases = new EncounterPhaseSpecPhase[_phases.Count];
        for (var i = 0; i < _phases.Count; i++)
            builtPhases[i] = _phases[i].BuildPhase();

        return new EncounterPhaseSpecDocument(
            SchemaVersion: 1,
            EncounterId: _encounterId,
            Phases: builtPhases,
            Title: _title,
            Author: _author,
            Notes: _notes,
            ExcludeActions: _excludeActions is { Count: > 0 } ? _excludeActions.ToArray() : null);
    }
}

/// <summary>
/// 单个副本阶段的流式构建器：配置切分理由、可重入/可选属性、乱序池、停手探测目标、保留技能、起点锚点与转移边。
/// </summary>
public sealed class EncounterPhaseBuilder
{
    private readonly EncounterPhaseSpecBuilder _parent;
    private readonly string _id;
    private readonly string? _name;
    private string? _rationale;
    private bool? _reentrant;
    private bool _optional;
    private string? _pool;
    private List<long>? _windowGameIds;
    private List<uint>? _keepActions;
    private List<uint>? _excludeActions;
    private EncounterPhaseAnchor? _start;
    private readonly List<EncounterPhaseTransitionSpec> _transitions = [];

    internal EncounterPhaseBuilder(EncounterPhaseSpecBuilder parent, string id, string? name)
    {
        _parent = parent;
        _id = id;
        _name = name;
    }

    /// <summary>结束当前阶段配置并继续在所属 <see cref="EncounterPhaseSpecBuilder"/> 上声明下一个阶段。</summary>
    public EncounterPhaseBuilder Phase(string id, string? name = null) => _parent.Phase(id, name);

    /// <summary>结束所有阶段配置并构造最终的 <see cref="EncounterPhaseSpecDocument"/>。</summary>
    public EncounterPhaseSpecDocument Build() => _parent.Build();

    /// <summary>记录切分该阶段的理由说明。</summary>
    public EncounterPhaseBuilder Rationale(string rationale)
    {
        _rationale = rationale;
        return this;
    }

    /// <summary>声明该阶段是否允许从自身重入。</summary>
    public EncounterPhaseBuilder Reentrant(bool reentrant = true)
    {
        _reentrant = reentrant;
        return this;
    }

    /// <summary>声明该阶段在部分对局中是否允许缺席。</summary>
    public EncounterPhaseBuilder Optional(bool optional = true)
    {
        _optional = optional;
        return this;
    }

    /// <summary>将本阶段归入连续声明的乱序池分组。</summary>
    public EncounterPhaseBuilder Pool(string poolName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(poolName);
        _pool = poolName;
        return this;
    }

    /// <summary>追加单个用于本阶段停手窗交集探测的 Boss GameId。</summary>
    public EncounterPhaseBuilder WindowActor(long gameId)
    {
        _windowGameIds ??= [];
        if (!_windowGameIds.Contains(gameId))
            _windowGameIds.Add(gameId);
        return this;
    }

    /// <summary>
    /// 指定本阶段停手窗交集探测的 Boss GameId 列表；传入空数组显式设置 <c>windowGameIds = []</c> 以禁用停手推导。
    /// </summary>
    public EncounterPhaseBuilder WindowActors(params long[] gameIds)
    {
        ArgumentNullException.ThrowIfNull(gameIds);
        _windowGameIds = gameIds.Length == 0 ? [] : gameIds.Distinct().ToList();
        return this;
    }

    /// <summary>声明即便低存在率或无玩家受击也应强制保留在本阶段的 Boss 技能 ID 列表。</summary>
    public EncounterPhaseBuilder KeepActions(params uint[] actionIds)
    {
        ArgumentNullException.ThrowIfNull(actionIds);
        if (actionIds.Length == 0)
            return this;

        _keepActions ??= [];
        foreach (var id in actionIds)
        {
            if (id != 0 && !_keepActions.Contains(id))
                _keepActions.Add(id);
        }
        return this;
    }

    /// <summary>声明在本阶段中应排除的无名或特殊自动攻击技能 ID 列表。</summary>
    public EncounterPhaseBuilder ExcludeActions(params uint[] actionIds)
    {
        ArgumentNullException.ThrowIfNull(actionIds);
        if (actionIds.Length == 0)
            return this;

        _excludeActions ??= [];
        foreach (var id in actionIds)
        {
            if (id != 0 && !_excludeActions.Contains(id))
                _excludeActions.Add(id);
        }
        return this;
    }

    /// <summary>按技能开始读条（<c>eventKind = "cast"</c>）锚定阶段起点。</summary>
    public EncounterPhaseBuilder StartOnCast(uint actionId, int occurrence = 1, bool optional = false)
    {
        if (actionId == 0)
            throw new ArgumentOutOfRangeException(nameof(actionId), actionId, "ActionId must be non-zero.");
        if (occurrence < 1)
            throw new ArgumentOutOfRangeException(nameof(occurrence), occurrence, "Occurrence must be >= 1.");

        _start = new EncounterPhaseAnchor(
            ActionId: actionId,
            Occurrence: occurrence,
            EventKind: "cast",
            Optional: optional);
        return this;
    }

    /// <summary>按技能效果判定（<c>eventKind = "effect"</c>）锚定阶段起点。</summary>
    public EncounterPhaseBuilder StartOnEffect(uint actionId, int occurrence = 1, bool optional = false)
    {
        if (actionId == 0)
            throw new ArgumentOutOfRangeException(nameof(actionId), actionId, "ActionId must be non-zero.");
        if (occurrence < 1)
            throw new ArgumentOutOfRangeException(nameof(occurrence), occurrence, "Occurrence must be >= 1.");

        _start = new EncounterPhaseAnchor(
            ActionId: actionId,
            Occurrence: occurrence,
            EventKind: "effect",
            Optional: optional);
        return this;
    }

    /// <summary>按状态获得事件（<c>eventKind = "status"</c>）锚定阶段起点。</summary>
    public EncounterPhaseBuilder StartOnStatus(uint statusId, uint? entityDataId = null, int occurrence = 1, bool optional = false)
    {
        if (statusId == 0)
            throw new ArgumentOutOfRangeException(nameof(statusId), statusId, "StatusId must be non-zero.");
        if (occurrence < 1)
            throw new ArgumentOutOfRangeException(nameof(occurrence), occurrence, "Occurrence must be >= 1.");

        _start = new EncounterPhaseAnchor(
            Occurrence: occurrence,
            EventKind: "status",
            StatusId: statusId,
            EntityDataId: entityDataId,
            Optional: optional);
        return this;
    }

    /// <summary>按指定实体退场时间（若早于下一技能读条则取退场时刻）锚定阶段起点。</summary>
    public EncounterPhaseBuilder StartOnRetirementBeforeCast(uint nextCastActionId, long retirementGameId, bool optional = false)
    {
        if (nextCastActionId == 0)
            throw new ArgumentOutOfRangeException(nameof(nextCastActionId), nextCastActionId, "ActionId must be non-zero.");

        _start = new EncounterPhaseAnchor(
            ActionId: nextCastActionId,
            RetirementGameId: retirementGameId,
            Optional: optional);
        return this;
    }

    /// <summary>按绝对战斗偏移时间吸附最近事件锚定阶段起点。</summary>
    public EncounterPhaseBuilder StartAtTime(long atMs, long toleranceMs = 5000, bool optional = false)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(atMs);
        ArgumentOutOfRangeException.ThrowIfNegative(toleranceMs);

        _start = new EncounterPhaseAnchor(
            AtMs: atMs,
            ToleranceMs: toleranceMs,
            Optional: optional);
        return this;
    }

    /// <summary>添加一条离开本阶段跳转到 <paramref name="targetPhaseId"/> 的转移边。</summary>
    public EncounterPhaseBuilder TransitionTo(
        string targetPhaseId,
        EncounterTriggerSpec trigger,
        int priority = 0,
        long entryOffsetMs = 0)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(targetPhaseId);
        ArgumentNullException.ThrowIfNull(trigger);
        if (entryOffsetMs < 0)
            throw new ArgumentOutOfRangeException(nameof(entryOffsetMs), entryOffsetMs, "EntryOffsetMs must be non-negative.");

        _transitions.Add(new EncounterPhaseTransitionSpec(targetPhaseId, trigger, priority, entryOffsetMs));
        return this;
    }

    internal EncounterPhaseSpecPhase BuildPhase()
    {
        long? singleWindowGameId = _windowGameIds is { Count: 1 } ? _windowGameIds[0] : null;
        IReadOnlyList<long>? windowGameIds = _windowGameIds is null ? null : _windowGameIds.ToArray();

        return new EncounterPhaseSpecPhase(
            Id: _id,
            Name: _name,
            Rationale: _rationale,
            Start: _start,
            Transitions: _transitions.Count > 0 ? _transitions.ToArray() : null,
            Reentrant: _reentrant,
            WindowGameId: singleWindowGameId,
            WindowGameIds: windowGameIds,
            Pool: _pool,
            KeepActions: _keepActions is { Count: > 0 } ? _keepActions.ToArray() : null,
            Optional: _optional,
            ExcludeActions: _excludeActions is { Count: > 0 } ? _excludeActions.ToArray() : null);
    }
}
