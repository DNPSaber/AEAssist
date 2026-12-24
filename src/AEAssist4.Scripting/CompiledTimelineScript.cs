using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Scripting;

/// <summary>
/// 已编译并加载到可回收 <see cref="TimelineScriptLoadContext"/> 的时间轴脚本实例集合。
/// <see cref="Dispose"/> 会立即清空脚本实例引用并卸载 ALC，确保无托管引用泄漏。
/// </summary>
public sealed class CompiledTimelineScript : IDisposable
{
    private TimelineScriptLoadContext? _alc;
    private ITimelineJobScript[] _scripts;
    private ITimelineEncounterScript[] _encounterScripts;
    private bool _disposed;

    internal CompiledTimelineScript(
        TimelineScriptLoadContext alc,
        ITimelineJobScript[] scripts,
        TimelineScriptMetadata metadata,
        TimelineScriptStaticMetadata staticMetadata,
        IReadOnlyList<TimelineScriptDiagnostic> warnings,
        string cacheDllPath,
        bool fromCache)
        : this(
            TimelineScriptKind.Job,
            alc,
            scripts,
            [],
            metadata,
            staticMetadata,
            warnings,
            cacheDllPath,
            fromCache)
    {
    }

    internal CompiledTimelineScript(
        TimelineScriptKind kind,
        TimelineScriptLoadContext alc,
        ITimelineJobScript[] scripts,
        ITimelineEncounterScript[] encounterScripts,
        TimelineScriptMetadata metadata,
        TimelineScriptStaticMetadata staticMetadata,
        IReadOnlyList<TimelineScriptDiagnostic> warnings,
        string cacheDllPath,
        bool fromCache)
    {
        Kind = kind;
        _alc = alc;
        _scripts = scripts;
        _encounterScripts = encounterScripts;
        Metadata = metadata;
        StaticMetadata = staticMetadata;
        Warnings = warnings;
        CacheDllPath = cacheDllPath;
        FromCache = fromCache;
    }

    /// <summary>脚本实例集合是否已释放并卸载。</summary>
    public bool IsDisposed => _disposed;

    /// <summary>脚本种类（职业脚本或副本感知脚本）。</summary>
    public TimelineScriptKind Kind { get; }

    /// <summary>脚本元信息（源码哈希、路径与导出类名）。</summary>
    public TimelineScriptMetadata Metadata { get; }

    /// <summary>确定性静态形状与副作用分析元数据（冷编译与缓存命中一致）。</summary>
    public TimelineScriptStaticMetadata StaticMetadata { get; }

    /// <summary>编译期警告列表（无警告时为空）。</summary>
    public IReadOnlyList<TimelineScriptDiagnostic> Warnings { get; }

    /// <summary>磁盘缓存 DLL 路径。</summary>
    public string CacheDllPath { get; }

    /// <summary>本次装载是否命中了内容哈希磁盘缓存。</summary>
    public bool FromCache { get; }

    /// <summary>已实例化的职业时间轴脚本对象列表（副本脚本或释放后为空）。</summary>
    public IReadOnlyList<ITimelineJobScript> Scripts => _scripts;

    /// <summary>已实例化的副本感知脚本对象列表（职业脚本或释放后为空）。</summary>
    public IReadOnlyList<ITimelineEncounterScript> EncounterScripts => _encounterScripts;

    /// <summary>创建指向底层 <see cref="TimelineScriptLoadContext"/> 的弱引用，供卸载回归验证使用。</summary>
    public WeakReference CreateLoadContextWeakReference() => new(_alc);

    /// <summary>释放全部脚本实例引用并卸载可回收 <see cref="TimelineScriptLoadContext"/>。</summary>
    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;

        Array.Clear(_scripts);
        _scripts = [];
        Array.Clear(_encounterScripts);
        _encounterScripts = [];

        var alc = _alc;
        _alc = null;
        alc?.Unload();
    }
}
