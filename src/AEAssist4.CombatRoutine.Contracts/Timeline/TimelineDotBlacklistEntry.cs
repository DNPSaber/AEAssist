namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>DoT 黑名单条目：该 DataId 的单位无法被施加 DoT。</summary>
public sealed class TimelineDotBlacklistEntry
{
    /// <summary>构造一个黑名单条目。</summary>
    /// <param name="dataId">游戏 DataId；必须非零。</param>
    /// <param name="name">可选的人读名字，不参与判断。</param>
    public TimelineDotBlacklistEntry(uint dataId, string? name = null)
    {
        if (dataId == 0)
            throw new ArgumentOutOfRangeException(nameof(dataId), dataId, "DataId must be non-zero.");
        DataId = dataId;
        Name = name;
    }

    /// <summary>游戏 DataId；必须非零。</summary>
    public uint DataId { get; }

    /// <summary>可选的人读名字，不参与判断。</summary>
    public string? Name { get; }

    private readonly IReadOnlyDictionary<string, string>? _nameI18n;

    /// <summary>可选多语言名称映射（键为语言标识，如 <c>zh-CN</c>、<c>en</c>），不参与判断。</summary>
    public IReadOnlyDictionary<string, string>? NameI18n
    {
        get => _nameI18n;
        init => _nameI18n = TimelineLocale.NormalizeOptionalMap(value);
    }

    /// <summary>按指定语言解析条目展示名，缺失时依次回退 <c>en</c>、<c>zh-CN</c> 与 <see cref="Name"/>。</summary>
    public string GetDisplayName(string? lang)
        => TimelineLocale.Resolve(NameI18n, Name, lang);
}
