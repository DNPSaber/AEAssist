using System.Globalization;
using System.Text;

namespace AEAssist4.CombatRoutine;

/// <summary>
/// 时间轴战斗复盘环形缓冲中记录的事件类别。
/// </summary>
public enum TimelineRecapEventKind : byte
{
    /// <summary>阶段状态机发生阶段切换。</summary>
    PhaseTransition,
    /// <summary>时间轴或脚本成功派发一次动作（setting/hotkey/command/script）。</summary>
    ActionDispatched,
    /// <summary>时间轴派发请求因未声明或模板缺失被丢弃。</summary>
    ActionDropped,
    /// <summary>时间轴脚本触发熔断停用。</summary>
    ScriptTripped
}

/// <summary>
/// 固定容量的时间轴战斗实测复盘记录器。
/// 稳态记录路径仅写入预分配环形数组，零堆分配、零字符串插值、零 LINQ；
/// 仅在用户点击复制按钮调用 <see cref="BuildMarkdownSummary"/> 时才构造 Markdown 文本。
/// </summary>
public sealed class TimelineFightRecapTracker
{
    /// <summary>默认环形缓冲容量（最多保留最近 128 条关键事件）。</summary>
    public const int DefaultCapacity = 128;

    private readonly RecapEntry[] _entries;
    private int _head;
    private int _count;
    private string? _timelineName;
    private string? _acrId;
    private uint _territoryId;

    /// <summary>初始化指定容量的复盘环形缓冲。</summary>
    public TimelineFightRecapTracker(int capacity = DefaultCapacity)
    {
        if (capacity <= 0)
            throw new ArgumentOutOfRangeException(nameof(capacity));
        _entries = new RecapEntry[capacity];
    }

    /// <summary>当前缓冲中保留的事件条数。</summary>
    public int Count => _count;

    /// <summary>在重载、新战斗或 <see cref="TimelineInterpreter.RunGeneration"/> 切换时清空事件并更新上下文元数据。</summary>
    public void Reset(string? timelineName, string? acrId, uint territoryId)
    {
        _timelineName = timelineName;
        _acrId = acrId;
        _territoryId = territoryId;
        _head = 0;
        _count = 0;
        Array.Clear(_entries);
    }

    /// <summary>记录一次阶段切换事件（零分配）。</summary>
    public void RecordPhaseTransition(long combatElapsedMs, string? fromPhase, string? toPhase)
        => Append(combatElapsedMs, TimelineRecapEventKind.PhaseTransition, toPhase, fromPhase, toPhase);

    /// <summary>记录一次成功派发的动作事件（零分配）。</summary>
    public void RecordActionDispatched(long combatElapsedMs, string? phaseId, string kind, string target)
        => Append(combatElapsedMs, TimelineRecapEventKind.ActionDispatched, phaseId, target, kind);

    /// <summary>记录一次被丢弃的动作派发事件（零分配）。</summary>
    public void RecordActionDropped(long combatElapsedMs, string? phaseId, string target, string reason)
        => Append(combatElapsedMs, TimelineRecapEventKind.ActionDropped, phaseId, target, reason);

    /// <summary>记录一次时间轴脚本熔断事件（零分配）。</summary>
    public void RecordScriptTripped(long combatElapsedMs, string? phaseId, string reason)
        => Append(combatElapsedMs, TimelineRecapEventKind.ScriptTripped, phaseId, "script", reason);

    /// <summary>按时间顺序生成可粘贴给 AI 工具（如 aeassist4-timeline-iterate）的 Markdown 复盘摘要。</summary>
    public string BuildMarkdownSummary(TimelineRuntimeStatus status)
        => BuildMarkdownSummary(status, localize: null, lang: null);

    /// <summary>
    /// 按时间顺序生成 Markdown 复盘摘要；传入 <paramref name="localize"/> 时按当前界面语言输出标题与展示名，
    /// 否则保持稳定的英文默认格式。
    /// </summary>
    public string BuildMarkdownSummary(
        TimelineRuntimeStatus status,
        Func<string, object?[], string>? localize,
        string? lang = null)
    {
        ArgumentNullException.ThrowIfNull(status);

        var sb = new StringBuilder(1024);
        if (localize is null)
        {
            sb.AppendLine("# Timeline Fight Recap");
            sb.Append("- Timeline: ").AppendLine(_timelineName ?? status.ActiveName ?? "<none>");
            sb.Append("- File: ").AppendLine(status.ActiveFilePath ?? "<none>");
            sb.Append("- ACR: ").AppendLine(_acrId ?? "<none>");
            sb.Append("- Territory: ").AppendLine(_territoryId.ToString(CultureInfo.InvariantCulture));
            sb.Append("- LoadOutcome: ").AppendLine(status.LoadOutcome.ToString());
            sb.Append("- Diagnostic: ").AppendLine(status.LastDiagnostic ?? "<none>");
            sb.Append("- CurrentPhase: ")
                .Append(status.CurrentPhaseId ?? "<none>")
                .Append(" (")
                .Append(status.PhaseElapsedMs.ToString(CultureInfo.InvariantCulture))
                .AppendLine("ms)");
            sb.Append("- ScriptState: ").Append(status.ScriptState.ToString());
            if (!string.IsNullOrWhiteSpace(status.ScriptTripReason))
                sb.Append(" (").Append(status.ScriptTripReason).Append(')');
            sb.AppendLine();
            sb.Append("- Events: ").AppendLine(_count.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine();

            if (_count == 0)
            {
                sb.AppendLine("_No events recorded._");
                return sb.ToString();
            }

            sb.AppendLine("| Time (ms) | Kind | Phase | Target | Detail |");
        }
        else
        {
            var none = localize("combat.recap_none", []);
            var timelineDisplay = status.GetDisplayName(lang) ?? _timelineName ?? status.ActiveName ?? none;
            var phaseDisplay = status.GetCurrentPhaseDisplayName(lang) ?? none;
            var outcomeDisplay = TimelineUiLocalizer.LocalizeLoadOutcome(status.LoadOutcome, localize);
            var diagnosticDisplay = string.IsNullOrWhiteSpace(status.LastDiagnostic)
                ? none
                : TimelineUiLocalizer.LocalizeTimelineDiagnostic(status.LastDiagnostic, localize);
            var scriptStateDisplay = TimelineUiLocalizer.LocalizeScriptState(status.ScriptState, localize);
            if (!string.IsNullOrWhiteSpace(status.ScriptTripReason))
                scriptStateDisplay = $"{scriptStateDisplay} ({status.ScriptTripReason})";

            sb.AppendLine(localize("combat.recap_title", []));
            sb.AppendLine(localize("combat.recap_timeline", [timelineDisplay]));
            sb.AppendLine(localize("combat.recap_file", [status.ActiveFilePath ?? none]));
            sb.AppendLine(localize("combat.recap_acr", [_acrId ?? none]));
            sb.AppendLine(localize("combat.recap_territory", [_territoryId.ToString(CultureInfo.InvariantCulture)]));
            sb.AppendLine(localize("combat.recap_outcome", [outcomeDisplay]));
            sb.AppendLine(localize("combat.recap_diagnostic", [diagnosticDisplay]));
            sb.AppendLine(localize("combat.recap_phase", [phaseDisplay, status.PhaseElapsedMs.ToString(CultureInfo.InvariantCulture)]));
            sb.AppendLine(localize("combat.recap_script_state", [scriptStateDisplay]));
            sb.AppendLine(localize("combat.recap_events", [_count.ToString(CultureInfo.InvariantCulture)]));
            sb.AppendLine();

            if (_count == 0)
            {
                sb.AppendLine(localize("combat.recap_empty", []));
                return sb.ToString();
            }

            sb.AppendLine(localize("combat.recap_table_header", []));
        }

        sb.AppendLine("| --- | --- | --- | --- | --- |");

        var capacity = _entries.Length;
        for (var i = 0; i < _count; i++)
        {
            ref readonly var entry = ref _entries[(_head + i) % capacity];
            sb.Append("| ");
            sb.Append(entry.CombatElapsedMs.ToString(CultureInfo.InvariantCulture));
            sb.Append(" | ");
            sb.Append(entry.Kind.ToString());
            sb.Append(" | ");
            AppendCell(sb, entry.PhaseId);
            sb.Append(" | ");
            AppendCell(sb, entry.Target);
            sb.Append(" | ");
            AppendCell(sb, entry.Detail);
            sb.AppendLine(" |");
        }

        return sb.ToString();
    }

    private void Append(long combatElapsedMs, TimelineRecapEventKind kind, string? phaseId, string? target, string? detail)
    {
        var capacity = _entries.Length;
        int writeIndex;
        if (_count < capacity)
        {
            writeIndex = (_head + _count) % capacity;
            _count++;
        }
        else
        {
            writeIndex = _head;
            _head = (_head + 1) % capacity;
        }

        _entries[writeIndex] = new RecapEntry(combatElapsedMs, kind, phaseId, target, detail);
    }

    private static void AppendCell(StringBuilder sb, string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            sb.Append('-');
            return;
        }

        for (var i = 0; i < value.Length; i++)
        {
            var ch = value[i];
            if (ch is '|' or '\r' or '\n')
                sb.Append(' ');
            else
                sb.Append(ch);
        }
    }

    private readonly struct RecapEntry(
        long combatElapsedMs,
        TimelineRecapEventKind kind,
        string? phaseId,
        string? target,
        string? detail)
    {
        public readonly long CombatElapsedMs = combatElapsedMs;
        public readonly TimelineRecapEventKind Kind = kind;
        public readonly string? PhaseId = phaseId;
        public readonly string? Target = target;
        public readonly string? Detail = detail;
    }
}
