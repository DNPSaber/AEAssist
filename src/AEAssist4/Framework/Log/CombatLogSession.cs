using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using AEAssist4.Framework.Async;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Services;
using Microsoft.Extensions.DependencyInjection;

namespace AEAssist4.Framework.Log;

// 战斗日志会话管理器：管理单场战斗 JSONL 文件生命周期、上下文富化（t/m/f/phase/pt）、计数器与 50 份滚动保留。
[Service]
public sealed partial class CombatLogSession : IDisposable
{
    public const int DefaultMaxRetainedFiles = 50;
    private static readonly TimeSpan FlushTimeout = TimeSpan.FromSeconds(2);

    private readonly IClock? _clock;
    private readonly Func<DateTime>? _utcNowProvider;
    private readonly int[] _countsByLevel = new int[4];
    private readonly int[] _countsByCategory = new int[10];

    private CombatLogWriter? _writer;
    private LogPeriodicGate _openRetryGate;
    private string? _defaultCoreVersion;
    private volatile bool _isFightActive;
    private volatile string? _activeFilePath;
    private volatile string? _activeFileName;
    private volatile string? _activeFightId;
    private volatile string? _currentPhase;
    private volatile string? _encounterTimeline;
    private volatile string? _jobTimeline;
    private volatile bool _hadCombat;
    private volatile bool _hadCountdown;
    private bool _disposed;

    private int _fightSequence;
    private int _eventSeq;
    private long _totalEvents;
    private long _startedAtMonoMs;
    private long _countdownZeroMonoMs;
    private long _currentT;
    private long _currentM;
    private long _currentF;
    private long _currentPt;

    [ActivatorUtilitiesConstructor]
    public CombatLogSession(RuntimePathLayout pathLayout, IClock clock)
        : this(
            pathLayout?.LogDirectory ?? throw new ArgumentNullException(nameof(pathLayout)),
            coreVersion: null,
            clock ?? throw new ArgumentNullException(nameof(clock)),
            DefaultMaxRetainedFiles)
    {
    }

    internal CombatLogSession(RuntimePathLayout pathLayout, CoreVersionInfo versionInfo, IClock clock)
        : this(
            pathLayout?.LogDirectory ?? throw new ArgumentNullException(nameof(pathLayout)),
            versionInfo?.DisplayText,
            clock ?? throw new ArgumentNullException(nameof(clock)),
            DefaultMaxRetainedFiles)
    {
    }

    internal CombatLogSession(
        string logDirectory,
        string? coreVersion,
        IClock? clock = null,
        int maxRetainedFiles = DefaultMaxRetainedFiles,
        Func<DateTime>? utcNowProvider = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(logDirectory);

        CombatsDirectory = Path.Combine(logDirectory, "combats");
        _defaultCoreVersion = coreVersion;
        _clock = clock;
        _utcNowProvider = utcNowProvider;
        MaxRetainedFiles = Math.Max(1, maxRetainedFiles);
    }

    public string CombatsDirectory { get; }

    public int MaxRetainedFiles { get; }

    public bool IsFightActive => _isFightActive;

    public string? ActiveFilePath => _activeFilePath;

    public string? ActiveFightId => _activeFightId;

    internal void SetDefaultCoreVersion(string? coreVersion)
    {
        if (!string.IsNullOrWhiteSpace(coreVersion))
            _defaultCoreVersion = coreVersion;
    }

    public void BeginFight(in CombatLogStartInfo info)
    {
        ArgumentNullException.ThrowIfNull(info);

        if (_disposed)
            return;

        if (_isFightActive)
            EndFight(CombatEndReason.ScopeChanged);

        // 日志目录不可写时让战斗继续，避免后续每帧都发起文件操作。
        if (!_openRetryGate.ShouldLog(info.StartedAtMonoMs, 5_000))
            return;

        var utcNow = UtcNow();
        var startedAtUtc = utcNow.ToString("O", CultureInfo.InvariantCulture);
        var fileStamp = utcNow.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);

        var rawJobCode = string.IsNullOrWhiteSpace(info.JobCode) ? "UNK" : info.JobCode.Trim().ToUpperInvariant();
        var jobCode = SanitizeFileToken(rawJobCode);
        string fileName;
        string filePath;
        CombatLogWriter writer;
        for (var collisions = 0; ; collisions++)
        {
            var fightSeq = ++_fightSequence;
            fileName = $"{fileStamp}_T{info.TerritoryId}_{jobCode}_{fightSeq:D4}.jsonl";
            filePath = Path.Combine(CombatsDirectory, fileName);
            var targetPath = filePath;
            try
            {
                // 将旧日志文件清理投递到写入器后台线程，避免开战首帧同步扫盘阻塞。
                writer = new CombatLogWriter(
                    targetPath,
                    _clock,
                    startupMaintenance: () => PruneOldFiles(CombatsDirectory, MaxRetainedFiles - 1, targetPath));
                break;
            }
            catch (IOException) when (collisions < MaxRetainedFiles && File.Exists(filePath))
            {
                // 多个会话可能在同一秒开战，只有同名文件冲突才立即尝试下一序号。
                continue;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or PathTooLongException)
            {
                CoreLogger.Warning($"Cannot start combat log: {ex.Message}");
                return;
            }
        }

        var fightId = Path.GetFileNameWithoutExtension(fileName);
        _openRetryGate.Reset();

        var hadCombat = info.Trigger == CombatStartTrigger.InCombat || info.CombatElapsedMs.HasValue;
        var hadCountdown = info.Trigger == CombatStartTrigger.Countdown || info.CountdownRemainingMs.HasValue;
        var countdownZeroMonoMs = info.CountdownRemainingMs.HasValue
            ? info.StartedAtMonoMs + info.CountdownRemainingMs.Value
            : info.StartedAtMonoMs;

        Volatile.Write(ref _startedAtMonoMs, info.StartedAtMonoMs);
        Volatile.Write(ref _countdownZeroMonoMs, countdownZeroMonoMs);
        _hadCombat = hadCombat;
        _hadCountdown = hadCountdown;

        var initialT = ComputeRelativeT(
            info.StartedAtMonoMs,
            info.StartedAtMonoMs,
            info.CombatElapsedMs,
            info.CountdownRemainingMs,
            hadCountdown,
            hadCombat,
            countdownZeroMonoMs);

        Volatile.Write(ref _currentT, initialT);
        Volatile.Write(ref _currentM, info.StartedAtMonoMs);
        Volatile.Write(ref _currentF, info.FrameSeq);
        Volatile.Write(ref _currentPt, info.PhaseElapsedMs);
        _currentPhase = string.IsNullOrEmpty(info.PhaseId) ? null : info.PhaseId;
        _encounterTimeline = info.EncounterTimeline;
        _jobTimeline = info.JobTimeline;

        _eventSeq = 1;
        Interlocked.Exchange(ref _totalEvents, 0);
        Array.Clear(_countsByLevel);
        Array.Clear(_countsByCategory);

        _activeFilePath = filePath;
        _activeFileName = fileName;
        _activeFightId = fightId;
        Volatile.Write(ref _writer, writer);
        _isFightActive = true;

        var coreVersion = !string.IsNullOrWhiteSpace(info.CoreVersion)
            ? info.CoreVersion
            : _defaultCoreVersion ?? CoreVersionInfo.Create().DisplayText;

        var startFields = new List<CombatLogField>(24)
        {
            CombatLogField.Int("schemaVersion", 1),
            CombatLogField.Str("fightId", fightId),
            CombatLogField.Str("startedAtUtc", startedAtUtc),
            CombatLogField.Str("coreVersion", coreVersion),
            CombatLogField.Int("territoryId", info.TerritoryId),
            info.ContentId.HasValue
                ? CombatLogField.Int("contentId", info.ContentId.Value)
                : CombatLogField.Null("contentId"),
            CombatLogField.Str("dutyName", info.DutyName),
            CombatLogField.Str("jobId", info.JobId),
            CombatLogField.Str("jobCode", rawJobCode),
            CombatLogField.Str("rotationKey", info.RotationKey),
            CombatLogField.Str("rotationName", info.RotationName),
            CombatLogField.Int("runtimeSessionId", info.RuntimeSessionId),
            CombatLogField.Str("trigger", info.Trigger.ToJsonValue()),
            CombatLogField.Str("encounterTimeline", info.EncounterTimeline),
            CombatLogField.Str("jobTimeline", info.JobTimeline),
            CombatLogField.Bool("verboseLog", info.VerboseLog),
        };
        if (info.AoeEnabled.HasValue)
            startFields.Add(CombatLogField.Bool("aoeEnabled", info.AoeEnabled.Value));
        if (info.BurstEnabled.HasValue)
            startFields.Add(CombatLogField.Bool("burstEnabled", info.BurstEnabled.Value));
        if (info.AutoMitigationEnabled.HasValue)
            startFields.Add(CombatLogField.Bool("autoMitigation", info.AutoMitigationEnabled.Value));
        if (info.AutoInterruptEnabled.HasValue)
            startFields.Add(CombatLogField.Bool("autoInterrupt", info.AutoInterruptEnabled.Value));
        if (info.ProactiveAttackEnabled.HasValue)
            startFields.Add(CombatLogField.Bool("proactiveAttack", info.ProactiveAttackEnabled.Value));
        if (!string.IsNullOrWhiteSpace(info.DutyMode))
            startFields.Add(CombatLogField.Str("dutyMode", info.DutyMode));
        if (!string.IsNullOrWhiteSpace(info.PartyPosition))
            startFields.Add(CombatLogField.Str("partyPosition", info.PartyPosition));
        if (info.WeatherId is > 0 and var weatherId)
            startFields.Add(CombatLogField.Int("weatherId", weatherId));

        writer.WriteStartRecord(
            seq: 1,
            t: initialT,
            m: info.StartedAtMonoMs,
            f: info.FrameSeq,
            phase: _currentPhase,
            pt: info.PhaseElapsedMs,
            src: nameof(CombatLogSession),
            msg: null,
            fields: startFields);

        CoreLogger.Info($"Combat log started: {fileName}");
    }

    public void UpdateContext(
        long sampledAtMs,
        long? combatElapsedMs,
        long? countdownRemainingMs,
        long frameSeq,
        string? phaseId,
        long phaseElapsedMs,
        bool inCombat)
    {
        if (!_isFightActive)
            return;

        if (countdownRemainingMs.HasValue)
        {
            _hadCountdown = true;
            Volatile.Write(ref _countdownZeroMonoMs, sampledAtMs + countdownRemainingMs.Value);
        }

        var t = ComputeRelativeT(
            sampledAtMs,
            Volatile.Read(ref _startedAtMonoMs),
            combatElapsedMs,
            countdownRemainingMs,
            _hadCountdown,
            _hadCombat,
            Volatile.Read(ref _countdownZeroMonoMs));

        Volatile.Write(ref _currentT, t);
        Volatile.Write(ref _currentM, sampledAtMs);
        Volatile.Write(ref _currentF, frameSeq);
        _currentPhase = string.IsNullOrEmpty(phaseId) ? null : phaseId;
        Volatile.Write(ref _currentPt, phaseElapsedMs);
        if (inCombat)
            _hadCombat = true;
    }

    public void UpdateTimelines(string? encounterTimeline, string? jobTimeline)
    {
        if (!_isFightActive)
            return;

        _encounterTimeline = encounterTimeline;
        _jobTimeline = jobTimeline;
    }

    public void Write(
        CombatLogLevel level,
        CombatLogCategory category,
        string ev,
        string? src = null,
        string? msg = null)
    {
        WriteCore(level, category, ev, src, msg, fields: null);
    }

    public void Write(
        CombatLogLevel level,
        CombatLogCategory category,
        string ev,
        string? src,
        string? msg,
        params ReadOnlySpan<CombatLogField> fields)
    {
        if (!_isFightActive || Volatile.Read(ref _writer) is null)
            return;

        WriteCore(level, category, ev, src, msg, fields.IsEmpty ? null : fields.ToArray());
    }

    public void EndFight(CombatEndReason reason)
    {
        _isFightActive = false;
        var writer = Interlocked.Exchange(ref _writer, null);
        if (writer is null)
            return;

        var fileName = _activeFileName ?? string.Empty;
        var startMono = Volatile.Read(ref _startedAtMonoMs);
        var lastM = Volatile.Read(ref _currentM);
        var clockMs = _clock?.ElapsedMs ?? lastM;
        var endMono = Math.Max(clockMs, lastM);
        var durationMs = Math.Max(0L, endMono - startMono);
        var deltaSinceLastUpdate = Math.Max(0L, endMono - lastM);
        var endT = Volatile.Read(ref _currentT) + deltaSinceLastUpdate;
        var endF = Volatile.Read(ref _currentF);
        var finalPhase = _currentPhase;
        var finalPt = Volatile.Read(ref _currentPt);
        var totalEvents = Interlocked.Read(ref _totalEvents);
        var droppedEvents = writer.DroppedCount;
        var endedAtUtc = UtcNow().ToString("O", CultureInfo.InvariantCulture);

        var levelCounts = new CombatLogField[]
        {
            CombatLogField.Int("dbg", Volatile.Read(ref _countsByLevel[(int)CombatLogLevel.Debug])),
            CombatLogField.Int("inf", Volatile.Read(ref _countsByLevel[(int)CombatLogLevel.Info])),
            CombatLogField.Int("wrn", Volatile.Read(ref _countsByLevel[(int)CombatLogLevel.Warning])),
            CombatLogField.Int("err", Volatile.Read(ref _countsByLevel[(int)CombatLogLevel.Error])),
        };

        var categoryCounts = new CombatLogField[]
        {
            CombatLogField.Int("combat", Volatile.Read(ref _countsByCategory[(int)CombatLogCategory.Combat])),
            CombatLogField.Int("sched", Volatile.Read(ref _countsByCategory[(int)CombatLogCategory.Sched])),
            CombatLogField.Int("plan", Volatile.Read(ref _countsByCategory[(int)CombatLogCategory.Plan])),
            CombatLogField.Int("req", Volatile.Read(ref _countsByCategory[(int)CombatLogCategory.Req])),
            CombatLogField.Int("target", Volatile.Read(ref _countsByCategory[(int)CombatLogCategory.Target])),
            CombatLogField.Int("frame", Volatile.Read(ref _countsByCategory[(int)CombatLogCategory.Frame])),
            CombatLogField.Int("enc", Volatile.Read(ref _countsByCategory[(int)CombatLogCategory.Enc])),
            CombatLogField.Int("job", Volatile.Read(ref _countsByCategory[(int)CombatLogCategory.Job])),
            CombatLogField.Int("acr", Volatile.Read(ref _countsByCategory[(int)CombatLogCategory.Acr])),
            CombatLogField.Int("trust", Volatile.Read(ref _countsByCategory[(int)CombatLogCategory.Trust])),
        };

        var endFields = new CombatLogField[]
        {
            CombatLogField.Str("endedAtUtc", endedAtUtc),
            CombatLogField.Str("endReason", reason.ToJsonValue()),
            CombatLogField.Bool("hadCombat", _hadCombat),
            CombatLogField.Int("durationMs", durationMs),
            CombatLogField.Int("totalEvents", totalEvents),
            CombatLogField.Int("droppedEvents", droppedEvents),
            CombatLogField.Obj("countsByLevel", levelCounts),
            CombatLogField.Obj("countsByCategory", categoryCounts),
            CombatLogField.Str("finalPhaseId", finalPhase),
            CombatLogField.Int("finalPhaseElapsedMs", finalPt),
            CombatLogField.Str("encounterTimeline", _encounterTimeline),
            CombatLogField.Str("jobTimeline", _jobTimeline),
        };

        var seq = Interlocked.Increment(ref _eventSeq);
        writer.WriteEndRecord(
            seq,
            endT,
            endMono,
            endF,
            finalPhase,
            finalPt,
            nameof(CombatLogSession),
            msg: null,
            endFields);

        writer.CloseAndFlush(FlushTimeout);
        writer.Dispose();

        _activeFilePath = null;
        _activeFileName = null;
        _activeFightId = null;

        CoreLogger.Info($"Combat log ended: {fileName} reason={reason} durationMs={durationMs} events={totalEvents}");
    }

    internal ContextFreeTask WaitForFlushAsync(CancellationToken cancellationToken = default)
    {
        var writer = Volatile.Read(ref _writer);
        if (writer is null)
            return Task.CompletedTask;

        return writer.WaitForFlushAsync(cancellationToken);
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        if (_isFightActive || Volatile.Read(ref _writer) is not null)
            EndFight(CombatEndReason.Shutdown);
    }

    private void WriteCore(
        CombatLogLevel level,
        CombatLogCategory category,
        string ev,
        string? src,
        string? msg,
        IReadOnlyList<CombatLogField>? fields)
    {
        if (!_isFightActive)
            return;

        var writer = Volatile.Read(ref _writer);
        if (writer is null)
            return;

        Interlocked.Increment(ref _countsByLevel[(int)level]);
        Interlocked.Increment(ref _countsByCategory[(int)category]);
        Interlocked.Increment(ref _totalEvents);

        var seq = Interlocked.Increment(ref _eventSeq);
        var t = Volatile.Read(ref _currentT);
        var m = Volatile.Read(ref _currentM);
        var f = Volatile.Read(ref _currentF);
        var phase = _currentPhase;
        var pt = Volatile.Read(ref _currentPt);

        writer.WriteEventRecord(seq, t, m, f, level, category, ev, phase, pt, src, msg, fields);
    }

    private static long ComputeRelativeT(
        long sampledAtMs,
        long startedAtMonoMs,
        long? combatElapsedMs,
        long? countdownRemainingMs,
        bool hadCountdown,
        bool hadCombat,
        long countdownZeroMonoMs)
    {
        if (combatElapsedMs.HasValue)
            return combatElapsedMs.Value;

        if (countdownRemainingMs.HasValue)
            return -countdownRemainingMs.Value;

        // 倒计时归零后、进入战斗前的开怪窗口帧以归零单调时刻为 0 点，避免回退为 sampledAtMs - startedAtMonoMs 导致跳变。
        if (hadCountdown && !hadCombat)
            return Math.Max(0L, sampledAtMs - countdownZeroMonoMs);

        return sampledAtMs - startedAtMonoMs;
    }

    private void PruneOldFiles(string combatsDir, int maxToKeep, string protectedPath)
    {
        if (!Directory.Exists(combatsDir))
            return;

        string[] existing;
        try
        {
            existing = Directory.GetFiles(combatsDir, "*.jsonl");
        }
        catch (IOException)
        {
            return;
        }
        catch (UnauthorizedAccessException)
        {
            return;
        }

        if (existing.Length <= maxToKeep)
            return;

        var candidates = new List<(DateTime LastWriteUtc, string FileName, string FullPath)>(existing.Length);
        foreach (var path in existing)
        {
            if (string.Equals(path, protectedPath, StringComparison.OrdinalIgnoreCase)
                || string.Equals(path, _activeFilePath, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            DateTime lastWriteUtc;
            try
            {
                lastWriteUtc = File.GetLastWriteTimeUtc(path);
            }
            catch (IOException)
            {
                lastWriteUtc = DateTime.MinValue;
            }
            catch (UnauthorizedAccessException)
            {
                continue;
            }

            candidates.Add((lastWriteUtc, Path.GetFileName(path), path));
        }

        if (candidates.Count <= maxToKeep)
            return;

        candidates.Sort(static (a, b) =>
        {
            var cmp = a.LastWriteUtc.CompareTo(b.LastWriteUtc);
            return cmp != 0 ? cmp : StringComparer.OrdinalIgnoreCase.Compare(a.FileName, b.FileName);
        });

        var toDelete = candidates.Count - maxToKeep;
        for (var i = 0; i < toDelete; i++)
        {
            try
            {
                File.Delete(candidates[i].FullPath);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }

    private static string SanitizeFileToken(string token)
    {
        if (string.IsNullOrEmpty(token))
            return "UNK";

        Span<char> buffer = stackalloc char[Math.Min(token.Length, 16)];
        var len = 0;
        for (var i = 0; i < token.Length && len < buffer.Length; i++)
        {
            var ch = token[i];
            if (char.IsAsciiLetterOrDigit(ch) || ch == '-' || ch == '_')
                buffer[len++] = ch;
        }

        return len == 0 ? "UNK" : new string(buffer[..len]);
    }

    private DateTime UtcNow() => _utcNowProvider?.Invoke() ?? DefaultUtcNow();

    [SuppressMessage("AEAssist4", "AEAS0008", Justification = "Wall-clock UTC metadata for combat log filenames and start/end headers.")]
    private static DateTime DefaultUtcNow() => DateTime.UtcNow;
}
