namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>
/// 时间轴上的一个目标：稳定身份、角色、存活期与可选中时段。
/// 纯值；绑定到 live actor 由消费方按 <see cref="DataId"/> 完成。
/// </summary>
public sealed class TimelineTarget
{
    /// <summary>构造一个目标。</summary>
    /// <param name="id">人读/日志用的稳定 id。</param>
    /// <param name="dataId">游戏 DataId；与 live actor 绑定的稳定键。</param>
    /// <param name="role">焦点或 AoE。</param>
    /// <param name="spawnMs">预计出现时刻（战斗毫秒）。</param>
    /// <param name="despawnMs">预计死亡时刻；null = 打到战斗结束。</param>
    /// <param name="targetable">可选中区间；空 = 整个存活期都可选中。</param>
    /// <param name="bnpcNameId">可选的 BNpcNameId，辅助绑定。</param>
    /// <param name="name">可选的人读名字，不参与绑定。</param>
    /// <param name="objectId">可选显式绑定的 live ObjectId；非 0 时跳过 <paramref name="dataId"/> 匹配（供同模板多目标合成世界使用，实战路径恒为 0）。</param>
    public TimelineTarget(
        string id,
        uint dataId,
        TimelineTargetRole role,
        long spawnMs,
        long? despawnMs,
        IReadOnlyList<TimelineInterval> targetable,
        uint? bnpcNameId = null,
        string? name = null,
        ulong objectId = 0)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentNullException.ThrowIfNull(targetable);
        if (!Enum.IsDefined(role))
            throw new ArgumentOutOfRangeException(nameof(role), role, "Invalid target role.");
        // 显式按 ObjectId 绑定时允许 DataId 为 0；两者皆为 0 则无法绑定任何实体。
        if (dataId == 0 && objectId == 0)
            throw new ArgumentOutOfRangeException(nameof(dataId), dataId, "DataId must be non-zero unless the target is bound by ObjectId.");
        if (spawnMs < 0)
            throw new ArgumentOutOfRangeException(nameof(spawnMs), spawnMs, "Spawn time cannot be negative.");
        if (despawnMs is { } despawn && despawn <= spawnMs)
            throw new ArgumentOutOfRangeException(nameof(despawnMs), despawn, "Despawn must be later than spawn.");

        Id = id;
        DataId = dataId;
        Role = role;
        SpawnMs = spawnMs;
        DespawnMs = despawnMs;
        Targetable = Array.AsReadOnly(targetable.ToArray());
        BnpcNameId = bnpcNameId;
        Name = name;
        ObjectId = objectId;
    }

    private readonly IReadOnlyDictionary<string, string>? _nameI18n;

    /// <summary>人读/日志用的稳定 id。</summary>
    public string Id { get; }

    /// <summary>游戏 DataId；与 live actor 绑定的稳定键。</summary>
    public uint DataId { get; }

    /// <summary>可选的 BNpcNameId，辅助绑定。</summary>
    public uint? BnpcNameId { get; }

    /// <summary>可选的人读名字，不参与绑定。</summary>
    public string? Name { get; }

    /// <summary>可选多语言名称映射（键为语言标识，如 <c>zh-CN</c>、<c>en</c>），不参与绑定。</summary>
    public IReadOnlyDictionary<string, string>? NameI18n
    {
        get => _nameI18n;
        init => _nameI18n = TimelineLocale.NormalizeOptionalMap(value);
    }

    /// <summary>按指定语言解析目标展示名，缺失时依次回退 <c>en</c>、<c>zh-CN</c>、<see cref="Name"/> 与 <see cref="Id"/>。</summary>
    public string GetDisplayName(string? lang)
        => TimelineLocale.Resolve(NameI18n, string.IsNullOrWhiteSpace(Name) ? Id : Name, lang);

    /// <summary>焦点或 AoE。</summary>
    public TimelineTargetRole Role { get; }

    /// <summary>预计出现时刻（战斗毫秒）。</summary>
    public long SpawnMs { get; }

    /// <summary>预计死亡时刻；null = 打到战斗结束。</summary>
    public long? DespawnMs { get; }

    /// <summary>可选中区间；空 = 整个存活期都可选中。</summary>
    public IReadOnlyList<TimelineInterval> Targetable { get; }

    /// <summary>
    /// 显式绑定的 live ObjectId；0 = 未指定，按 <see cref="DataId"/> 找。
    /// 只给已经知道目标是谁的合成世界用，实战路径恒为 0。
    /// </summary>
    public ulong ObjectId { get; }

    /// <summary>
    /// 复制一份、把绑定改成 <paramref name="objectId"/>。其余字段（尤其可选中区间）逐位不变——
    /// 绑定是"这条目标在世界里是谁"，不是"它什么时候能打"。
    /// </summary>
    public TimelineTarget BindTo(ulong objectId) =>
        new(Id, DataId, Role, SpawnMs, DespawnMs, Targetable, BnpcNameId, Name, objectId)
        {
            NameI18n = NameI18n,
        };
}
