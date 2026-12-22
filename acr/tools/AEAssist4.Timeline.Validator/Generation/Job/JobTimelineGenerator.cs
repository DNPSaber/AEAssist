using System.Globalization;
using System.Text;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Timeline.Validator.Generation.Encounter;
using AEAssist4.Timeline.Validator.Studio;

namespace AEAssist4.Timeline.Validator.Generation.Job;

/// <summary>职业时间轴生成选项。</summary>
public sealed record JobGenerationOptions
{
    /// <summary>副本 ID（缺省时由副本文件名或文档 id 推断）。</summary>
    public string? EncounterId { get; init; }

    /// <summary>生成文档标题。</summary>
    public string? Title { get; init; }

    /// <summary>可选多语言文档标题映射（<c>zh-CN</c> / <c>en</c>）。</summary>
    public IReadOnlyDictionary<string, string>? TitleI18n { get; init; }

    /// <summary>可选区域 ID（缺省时自动从副本轴顶层 <c>territoryId</c> 读取）。</summary>
    public uint? TerritoryId { get; init; }

    /// <summary>可选快速击杀时长（毫秒，用于验证延迟爆发是否损失总爆发次数）。</summary>
    public long? FastKillDurationMs { get; init; }

    /// <summary>可选中位击杀时长（毫秒）。</summary>
    public long? MedianKillDurationMs { get; init; }

    /// <summary>可选 FFLogs 观测到的实际爆发施放时间点（毫秒）。</summary>
    public IReadOnlyList<long>? ObservedBurstCastMs { get; init; }

    /// <summary>可选脚本输出子目录（如 <c>m9s</c> 时生成 <c>scripts/m9s/P01_*.cs</c>），避免多副本共用同职业目录时文件名冲突。</summary>
    public string? ScriptsSubdir { get; init; }
}

/// <summary>
/// 职业时间轴多脚本脚手架生成器：
/// 依据 <see cref="JobProfileDocument"/> 与 schema v4 <see cref="TimelineSchedule"/>，
/// 生成精简 <c>.job.json</c> 清单与按逻辑阶段组拆分的 <c>scripts/P*.cs</c>（<see cref="ITimelineJobScript"/>），
/// 包含阶段声明、爆发允许/禁止窗与 <c>OnMechanic(..., TimelineAnchor.Impact)</c> 减伤监听链。
/// </summary>
public static class JobTimelineGenerator
{
    private const long DefaultMechanicWindowMs = 2_000L;

    private static readonly HashSet<string> EnemyTargetedCommands = new(StringComparer.OrdinalIgnoreCase)
    {
        "mit.party.addle",
        "mit.party.feint",
        "mit.party.reprisal",
        "mit.party.dismantle",
    };

    // 固定时间轴无法判断无敌是否真的点名当前玩家，基线脚本统一不生成坦克无敌命令。
    private static readonly HashSet<string> TimelineExcludedMitigationCommands = new(StringComparer.Ordinal)
    {
        "mit.self.hallowed_ground",
        "mit.self.holmgang",
        "mit.self.superbolide",
        "mit.self.living_dead",
    };

    /// <summary>从副本轴 JSON 文本生成精简清单与多 <c>.cs</c> 脚本内容（纯内存，不落盘）。</summary>
    public static (JobTimelineDocument Document, IReadOnlyList<(string RelativePath, string Content)> Scripts) GenerateScriptFilesFromEncounterJson(
        string encounterJson,
        JobProfileDocument profile,
        JobGenerationOptions? options = null,
        string origin = "<encounter>")
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(encounterJson);
        ArgumentNullException.ThrowIfNull(profile);

        using var doc = JsonDocument.Parse(encounterJson);
        var root = doc.RootElement;
        TimelineDocumentValidator.Validate(root, origin, requireAcrId: false);

        var schedule = TimelineScheduleReader.Read(root.GetProperty("schedule"), origin);
        var encId = options?.EncounterId
            ?? (root.TryGetProperty("id", out var idEl) && idEl.ValueKind == JsonValueKind.String ? idEl.GetString() : null)
            ?? "encounter";
        var encTitle = root.TryGetProperty("title", out var titleEl) && titleEl.ValueKind == JsonValueKind.String
            ? titleEl.GetString()
            : encId;

        uint? territoryId = options?.TerritoryId;
        if (territoryId is null && root.TryGetProperty("territoryId", out var tidEl) && tidEl.ValueKind == JsonValueKind.Number && tidEl.TryGetUInt32(out var parsedTid) && parsedTid > 0)
            territoryId = parsedTid;
        uint? contentId = root.TryGetProperty("contentId", out var cidEl) && cidEl.ValueKind == JsonValueKind.Number && cidEl.TryGetUInt32(out var parsedCid) && parsedCid > 0
            ? parsedCid
            : null;

        var encTitleI18n = TimelineLocale.ReadOptionalJsonMap(root, "titleI18n", origin);
        var dict = StudioGameDictionaryLoader.Load();
        var dictEncI18n = StudioGameDictionaryLoader.TryGetEncounterI18n(dict, territoryId, contentId);
        var (jobZh, jobEn) = StudioGameDictionaryLoader.TryGetJobNames(dict, profile.AcrId);
        var zhEnc = TimelineLocale.Resolve(encTitleI18n ?? dictEncI18n, encTitle, TimelineLocale.ZhCn);
        var enEnc = TimelineLocale.Resolve(encTitleI18n ?? dictEncI18n, encTitle, TimelineLocale.En);
        var resolvedJobZh = !string.IsNullOrWhiteSpace(jobZh) ? jobZh : profile.JobName;
        var resolvedJobEn = !string.IsNullOrWhiteSpace(jobEn) ? jobEn : profile.JobName;

        var titleI18n = options?.TitleI18n ?? TimelineLocale.CreateBilingualMap(
            $"{zhEnc} · {resolvedJobZh} ({profile.AcrId})",
            $"{enEnc} · {resolvedJobEn} ({profile.AcrId})");

        long? fastDur = options?.FastKillDurationMs;
        long? medianDur = options?.MedianKillDurationMs;
        if ((fastDur is null || medianDur is null) && root.TryGetProperty("evidence", out var evEl) && evEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in evEl.EnumerateArray())
            {
                if (item.TryGetProperty("metrics", out var mEl) && mEl.ValueKind == JsonValueKind.Object)
                {
                    if (fastDur is null && mEl.TryGetProperty("minDurationMs", out var minD) && minD.TryGetDouble(out var minV))
                        fastDur = (long)minV;
                    if (medianDur is null && mEl.TryGetProperty("medianDurationMs", out var medD) && medD.TryGetDouble(out var medV))
                        medianDur = (long)medV;
                }
            }
        }

        var mergedOptions = (options ?? new JobGenerationOptions()) with
        {
            EncounterId = encId,
            Title = options?.Title ?? $"{zhEnc} · {resolvedJobZh} ({profile.AcrId})",
            TitleI18n = titleI18n,
            TerritoryId = territoryId,
            FastKillDurationMs = fastDur,
            MedianKillDurationMs = medianDur,
        };

        return GenerateScriptFiles(schedule, profile, mergedOptions);
    }

    /// <summary>从副本轴 JSON 文本生成并落盘 <c>.job.json</c> 与所有 <c>scripts/*.cs</c> 文件。</summary>
    public static (JobTimelineDocument Document, IReadOnlyList<string> WrittenFiles) GenerateFiles(
        string encounterJson,
        JobProfileDocument profile,
        string outJobPath,
        JobGenerationOptions? options = null,
        string? origin = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(encounterJson);
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentException.ThrowIfNullOrWhiteSpace(outJobPath);

        var fullJobPath = Path.GetFullPath(outJobPath);
        var jobDir = Path.GetDirectoryName(fullJobPath)
            ?? throw new ArgumentException($"Invalid output job path: '{outJobPath}'.", nameof(outJobPath));

        var effectiveOptions = options ?? new JobGenerationOptions();
        var (document, scripts) = GenerateScriptFilesFromEncounterJson(
            encounterJson,
            profile,
            effectiveOptions,
            origin ?? "<encounter>");

        var jobJson = JobTimelineSerializer.Serialize(document);
        TimelineDocumentValidator.Validate(jobJson, fullJobPath, requireAcrId: true);

        Directory.CreateDirectory(jobDir);
        var written = new List<string>(1 + scripts.Count);
        File.WriteAllText(fullJobPath, jobJson, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        written.Add(fullJobPath);

        var jobDirWithSep = jobDir.EndsWith(Path.DirectorySeparatorChar) ? jobDir : jobDir + Path.DirectorySeparatorChar;
        var utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        foreach (var (relPath, content) in scripts)
        {
            var destPath = Path.GetFullPath(Path.Combine(jobDir, relPath));
            if (!destPath.StartsWith(jobDirWithSep, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"Generated script path '{relPath}' escapes output directory.");

            var parent = Path.GetDirectoryName(destPath);
            if (!string.IsNullOrEmpty(parent))
                Directory.CreateDirectory(parent);

            File.WriteAllText(destPath, content, utf8NoBom);
            written.Add(destPath);
        }

        return (document, written);
    }

    /// <summary>从纯值 <see cref="TimelineSchedule"/> 与职业档案生成精简清单与多 <c>.cs</c> 脚本。</summary>
    public static (JobTimelineDocument Document, IReadOnlyList<(string RelativePath, string Content)> Scripts) GenerateScriptFiles(
        TimelineSchedule schedule,
        JobProfileDocument profile,
        JobGenerationOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        ArgumentNullException.ThrowIfNull(profile);
        options ??= new JobGenerationOptions();

        var encounterId = string.IsNullOrWhiteSpace(options.EncounterId) ? "encounter" : options.EncounterId!;
        var encounterHash = TimelineScheduleHash.Of(schedule);
        var docId = $"{profile.JobName.ToLowerInvariant()}-{encounterId}";
        var title = !string.IsNullOrWhiteSpace(options.Title) ? options.Title! : $"{profile.JobName} {encounterId}";

        var evidence = new List<EncounterEvidenceEntry>();
        var unresolved = new List<EncounterUnresolvedEntry>();

        // 1. 规划典型路径上的爆发窗（并拆分为阶段本地坐标）。
        var (slices, scheduledBursts) = ScheduleBursts(schedule, profile, options, evidence);

        // 2. 规划全部阶段与分支上的减伤响应（含最短路径 CD 可达性与互斥组校验）。
        var scheduledMitigations = ScheduleMitigations(schedule, profile, evidence, unresolved);

        // 3. 分组阶段：将紧随 Boss 阶段后的空微阶段（如 wind-end / fire-end / earth-end）折叠进前驱阶段组。
        var groups = BuildPhaseGroups(schedule);
        var localBursts = SplitBurstsToPhaseLocal(schedule, slices, scheduledBursts);
        var dualFocusPhases = DetectDualFocusPhases(schedule, slices);

        var scripts = new List<(string RelativePath, string Content)>(groups.Count);
        var scriptPaths = new List<string>(groups.Count);
        var usedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var scriptsPrefix = string.IsNullOrWhiteSpace(options.ScriptsSubdir)
            ? "scripts"
            : $"scripts/{SanitizePathSegment(options.ScriptsSubdir!)}";

        var targetBalanceOptionEmitted = false;
        for (var i = 0; i < groups.Count; i++)
        {
            var group = groups[i];
            var prefix = $"P{i + 1:00}";
            var safeName = SanitizePascalIdentifier(group.PrimaryPhaseId);
            var relPath = $"{scriptsPrefix}/{prefix}_{safeName}.cs";
            var suffix = 2;
            while (!usedPaths.Add(relPath))
            {
                relPath = $"{scriptsPrefix}/{prefix}_{safeName}_{suffix}.cs";
                suffix++;
            }

            var groupDualPhases = group.PhaseIds
                .Where(dualFocusPhases.Contains)
                .ToList();
            var emitTargetBalanceOption = groupDualPhases.Count > 0 && !targetBalanceOptionEmitted;
            if (emitTargetBalanceOption)
                targetBalanceOptionEmitted = true;

            var className = Path.GetFileNameWithoutExtension(relPath) + "Script";
            var content = RenderPhaseGroupScript(
                className,
                group,
                localBursts,
                scheduledMitigations,
                groupDualPhases,
                emitTargetBalanceOption);

            scriptPaths.Add(relPath);
            scripts.Add((relPath, content));
        }

        evidence.Add(new EncounterEvidenceEntry(
            "script-scaffold",
            $"Generated {scripts.Count} phase script(s) covering {groups.Sum(static g => g.PhaseIds.Count)} phase(s)."));

        var dict = StudioGameDictionaryLoader.Load();
        var (jobZh, jobEn) = StudioGameDictionaryLoader.TryGetJobNames(dict, profile.AcrId);
        var titleI18n = options.TitleI18n ?? TimelineLocale.CreateBilingualMap(
            $"{encounterId} · {(string.IsNullOrWhiteSpace(jobZh) ? profile.JobName : jobZh)} ({profile.AcrId})",
            $"{encounterId} · {(string.IsNullOrWhiteSpace(jobEn) ? profile.JobName : jobEn)} ({profile.AcrId})");

        var document = new JobTimelineDocument
        {
            SchemaVersion = TimelineDocumentValidator.SupportedSchemaVersion,
            Kind = "job",
            AcrId = profile.AcrId,
            Id = docId,
            Title = title,
            TitleI18n = titleI18n,
            TerritoryId = options.TerritoryId,
            EncounterId = encounterId,
            EncounterHash = encounterHash,
            Scripts = scriptPaths,
            Evidence = evidence,
            Unresolved = unresolved,
        };

        return (document, scripts);
    }

    private static List<PhaseGroup> BuildPhaseGroups(TimelineSchedule schedule)
    {
        if (schedule.PhaseGraph is not { } graph || graph.Phases.Count == 0)
            return [new PhaseGroup("global", ["global"])];

        var groups = new List<PhaseGroup>(graph.Phases.Count);
        for (var i = 0; i < graph.Phases.Count; i++)
        {
            var phase = graph.Phases[i];
            var distinctTargets = phase.Transitions
                .Select(static t => t.TargetPhaseId)
                .Distinct(StringComparer.Ordinal)
                .Count();

            var isFoldableMicroPhase = groups.Count > 0
                && !string.Equals(phase.Id, graph.InitialPhaseId, StringComparison.Ordinal)
                && !phase.Reentrant
                && phase.Events.Count == 0
                && distinctTargets <= 1;

            if (isFoldableMicroPhase)
                groups[^1].PhaseIds.Add(phase.Id);
            else
                groups.Add(new PhaseGroup(phase.Id, [phase.Id]));
        }

        return groups;
    }

    private static List<LocalBurstEntry> SplitBurstsToPhaseLocal(
        TimelineSchedule schedule,
        List<PhaseSlice> slices,
        List<ScheduledBurst> bursts)
    {
        var result = new List<LocalBurstEntry>();
        if (bursts.Count == 0)
            return result;

        if (schedule.PhaseGraph is not { } graph)
        {
            foreach (var b in bursts)
            {
                if (b.EndMs > b.StartMs)
                    result.Add(new LocalBurstEntry("global", b.StartMs, b.EndMs, b.Allowed));
            }
            return result;
        }

        var nominalStarts = ComputeNominalPhaseStarts(graph, schedule.LengthMs);
        var sliceIntervals = new List<(string PhaseId, long StartMs, long EndMs)>(slices.Count);
        for (var i = 0; i < slices.Count; i++)
        {
            var s = slices[i];
            var start = nominalStarts.TryGetValue(s.PhaseId, out var ns) ? ns : s.StartMs;
            var duration = Math.Max(1_000L, s.EndMs - s.StartMs);
            var end = start + duration;
            if (i + 1 < slices.Count && nominalStarts.TryGetValue(slices[i + 1].PhaseId, out var nextStart) && nextStart > start)
                end = nextStart;
            else if (i == slices.Count - 1 && schedule.LengthMs > start)
                end = Math.Max(end, schedule.LengthMs);
            sliceIntervals.Add((s.PhaseId, start, end));
        }

        foreach (var b in bursts)
        {
            var matchedAny = false;
            foreach (var (phaseId, pStart, pEnd) in sliceIntervals)
            {
                var segStart = Math.Max(b.StartMs, pStart);
                var segEnd = Math.Min(b.EndMs, pEnd);
                if (segEnd <= segStart)
                    continue;

                var localStart = segStart - pStart;
                var localEnd = segEnd - pStart;
                if (b.Allowed && localEnd - localStart < 1_000L)
                    continue;

                result.Add(new LocalBurstEntry(phaseId, localStart, localEnd, b.Allowed));
                matchedAny = true;
            }

            if (!matchedAny && sliceIntervals.Count > 0)
            {
                var (phaseId, pStart, _) = sliceIntervals[^1];
                var localStart = Math.Max(0L, b.StartMs - pStart);
                var localEnd = Math.Max(localStart + 1L, b.EndMs - pStart);
                result.Add(new LocalBurstEntry(phaseId, localStart, localEnd, b.Allowed));
            }
        }

        return result;
    }

    private static HashSet<string> DetectDualFocusPhases(TimelineSchedule schedule, List<PhaseSlice> slices)
    {
        var result = new HashSet<string>(StringComparer.Ordinal);
        var focusTargets = schedule.Targets.Where(static t => t.Role == TimelineTargetRole.Focus).ToList();
        if (focusTargets.Count < 2)
            return result;

        var phaseWindows = new List<(string PhaseId, long StartMs, long EndMs)>();
        if (schedule.PhaseGraph is { } graph)
        {
            var nominalStarts = ComputeNominalPhaseStarts(graph, schedule.LengthMs);
            var byId = graph.Phases.ToDictionary(static p => p.Id, StringComparer.Ordinal);
            foreach (var phase in graph.Phases)
            {
                if (!nominalStarts.TryGetValue(phase.Id, out var start))
                    continue;
                var duration = EstimatePhaseDurationForBfs(phase);
                var end = Math.Min(schedule.LengthMs, start + duration);
                if (end > start)
                    phaseWindows.Add((phase.Id, start, end));
            }
        }
        else if (slices.Count > 0)
        {
            foreach (var s in slices)
                phaseWindows.Add((s.PhaseId, s.StartMs, s.EndMs));
        }
        else
        {
            phaseWindows.Add(("global", 0L, schedule.LengthMs));
        }

        // 对每个阶段窗口执行焦点目标并发扫描，存在 >=5000ms 双焦点并存即判定为双 Boss 阶段。
        foreach (var (phaseId, pStart, pEnd) in phaseWindows)
        {
            var sweep = new List<(long TimeMs, int Delta)>();
            foreach (var target in focusTargets)
            {
                var intervals = target.Targetable.Count > 0
                    ? target.Targetable
                    : [new TimelineInterval(target.SpawnMs, target.DespawnMs ?? schedule.LengthMs)];
                foreach (var iv in intervals)
                {
                    var s = Math.Max(iv.StartMs, pStart);
                    var e = Math.Min(iv.EndMs, pEnd);
                    if (e > s)
                    {
                        sweep.Add((s, 1));
                        sweep.Add((e, -1));
                    }
                }
            }

            if (sweep.Count < 4)
                continue;

            sweep.Sort(static (a, b) => a.TimeMs != b.TimeMs ? a.TimeMs.CompareTo(b.TimeMs) : a.Delta.CompareTo(b.Delta));
            var active = 0;
            long? dualStart = null;
            long dualDuration = 0;
            foreach (var (timeMs, delta) in sweep)
            {
                var prevActive = active;
                active += delta;
                if (prevActive < 2 && active >= 2)
                {
                    dualStart = timeMs;
                }
                else if (prevActive >= 2 && active < 2 && dualStart is { } ds)
                {
                    dualDuration += timeMs - ds;
                    dualStart = null;
                }
            }

            var phaseDuration = pEnd - pStart;
            if (dualDuration >= Math.Max(15_000L, phaseDuration / 4))
                result.Add(phaseId);
        }

        return result;
    }

    private static string RenderPhaseGroupScript(
        string className,
        PhaseGroup group,
        List<LocalBurstEntry> localBursts,
        List<ScheduledUse> scheduledMitigations,
        List<string> groupDualFocusPhases,
        bool emitTargetBalanceOption)
    {
        var ownedSet = group.PhaseIds.ToHashSet(StringComparer.Ordinal);
        var groupBursts = localBursts
            .Where(b => ownedSet.Contains(b.PhaseId))
            .OrderBy(static b => b.PhaseId, StringComparer.Ordinal)
            .ThenBy(static b => b.StartMs)
            .ToList();

        var groupMitigations = scheduledMitigations
            .Where(m => ownedSet.Contains(m.PhaseId ?? "global"))
            .ToList();

        var sb = new StringBuilder(1024);
        sb.AppendLine("using AEAssist4.CombatRoutine.Contracts;");
        sb.AppendLine();
        sb.AppendLine("namespace TimelineScripts;");
        sb.AppendLine();
        sb.AppendLine(CultureInfo.InvariantCulture, $"public sealed class {className} : ITimelineJobScript");
        sb.AppendLine("{");
        sb.AppendLine("    public void Configure(ITimelineJobPlan plan)");
        sb.AppendLine("    {");

        var phaseArgs = string.Join(", ", group.PhaseIds.Select(QuoteCSharpString));
        sb.AppendLine(CultureInfo.InvariantCulture, $"        plan.Phases({phaseArgs});");

        if (emitTargetBalanceOption)
        {
            sb.AppendLine();
            sb.AppendLine("        plan.DeclareOption(\"target_balance\", \"Dual-Target Balance\", \"highest_hp\", \"highest_hp\", \"default\");");
        }

        if (groupDualFocusPhases.Count > 0)
        {
            sb.AppendLine();
            foreach (var phaseId in groupDualFocusPhases)
            {
                sb.AppendLine(CultureInfo.InvariantCulture, $"        plan.OnPhaseEnter({QuoteCSharpString(phaseId)})");
                sb.AppendLine("            .Note(\"Dual-focus target balance (HighestCurrentHp)\", \"Dual-focus target balance (HighestCurrentHp)\")");
                sb.AppendLine("            .Run(ApplyTargetBalance);");
            }
        }

        if (groupBursts.Count > 0)
        {
            sb.AppendLine();
            foreach (var b in groupBursts)
            {
                var method = b.Allowed ? "AllowBurstWindow" : "HoldBurstWindow";
                sb.AppendLine(CultureInfo.InvariantCulture,
                    $"        plan.{method}({QuoteCSharpString(b.PhaseId)}, {b.StartMs}, {b.EndMs});");
            }
        }

        if (groupMitigations.Count > 0)
        {
            var dict = StudioGameDictionaryLoader.Load();
            sb.AppendLine();
            foreach (var m in groupMitigations)
            {
                var actionI18n = m.Event.NameI18n ?? StudioGameDictionaryLoader.TryGetActionI18n(dict, m.Event.ActionId);
                var zhName = TimelineLocale.Resolve(actionI18n, m.Event.Name, TimelineLocale.ZhCn);
                var enName = TimelineLocale.Resolve(actionI18n, m.Event.Name, TimelineLocale.En);
                var zhNote = string.IsNullOrWhiteSpace(zhName)
                    ? $"{m.Event.Kind}/{m.Event.Severity}"
                    : $"{zhName} ({m.Event.Kind}/{m.Event.Severity})";
                var enNote = string.IsNullOrWhiteSpace(enName)
                    ? $"{m.Event.Kind}/{m.Event.Severity}"
                    : $"{enName} ({m.Event.Kind}/{m.Event.Severity})";

                sb.AppendLine(CultureInfo.InvariantCulture,
                    $"        plan.OnMechanic({QuoteCSharpString(m.Event.Id)}, TimelineAnchor.Impact, leadMs: {m.LeadMs}, windowMs: {m.WindowMs})");
                sb.AppendLine(CultureInfo.InvariantCulture,
                    $"            .Note({QuoteCSharpString(zhNote)}, {QuoteCSharpString(enNote)})");
                sb.AppendLine(CultureInfo.InvariantCulture,
                    $"            .UseCommand({QuoteCSharpString(m.Skill.Command)})");
                sb.AppendLine("            .RetryUntilWindowEnd();");
            }
        }

        sb.AppendLine("    }");

        if (groupDualFocusPhases.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("    private static void ApplyTargetBalance(in CombatFrame frame, ITimelineJobContext ctx)");
            sb.AppendLine("    {");
            sb.AppendLine("        if (ctx.GetOptionEquals(\"target_balance\", \"highest_hp\"))");
            sb.AppendLine("            ctx.SetTargetSelectorPriority(TimelineTargetPriority.HighestCurrentHp, phaseBound: true);");
            sb.AppendLine("    }");
        }

        sb.AppendLine("}");
        return sb.ToString();
    }

    private static string QuoteCSharpString(string value)
    {
        var sb = new StringBuilder(value.Length + 4);
        sb.Append('"');
        foreach (var ch in value)
        {
            switch (ch)
            {
                case '\\': sb.Append("\\\\"); break;
                case '"': sb.Append("\\\""); break;
                case '\r': sb.Append("\\r"); break;
                case '\n': sb.Append("\\n"); break;
                case '\t': sb.Append("\\t"); break;
                default: sb.Append(ch); break;
            }
        }
        sb.Append('"');
        return sb.ToString();
    }

    private static string SanitizePascalIdentifier(string raw)
    {
        var sb = new StringBuilder(raw.Length);
        var upperNext = true;
        foreach (var ch in raw)
        {
            if (char.IsLetterOrDigit(ch))
            {
                sb.Append(upperNext ? char.ToUpperInvariant(ch) : ch);
                upperNext = false;
            }
            else
            {
                upperNext = true;
            }
        }

        if (sb.Length == 0)
            return "Phase";
        if (char.IsDigit(sb[0]))
            sb.Insert(0, 'P');
        return sb.ToString();
    }

    private static string SanitizePathSegment(string raw)
    {
        var sb = new StringBuilder(raw.Length);
        foreach (var ch in raw.Trim())
        {
            if (char.IsAsciiLetterOrDigit(ch) || ch is '-' or '_')
                sb.Append(ch);
        }
        return sb.Length > 0 ? sb.ToString() : "encounter";
    }

    private static (List<PhaseSlice> Slices, List<ScheduledBurst> Bursts) ScheduleBursts(
        TimelineSchedule schedule,
        JobProfileDocument profile,
        JobGenerationOptions options,
        List<EncounterEvidenceEntry> evidence)
    {
        var bp = profile.BurstProfile;
        var lengthMs = schedule.LengthMs;
        var (slices, downtime) = ProjectTypicalPath(schedule);
        if (lengthMs <= bp.OpenerOffsetMs)
            return (slices, []);

        var fastKillMs = Math.Min(lengthMs, options.FastKillDurationMs ?? lengthMs);
        var medianKillMs = Math.Min(lengthMs, options.MedianKillDurationMs ?? lengthMs);

        var windows = new List<ScheduledBurst>();
        var cursor = bp.OpenerOffsetMs;
        var lastEndMs = 0L;

        while (cursor < lengthMs)
        {
            var windowEnd = Math.Min(cursor + bp.WindowDurationMs, lengthMs);
            var overlappingDown = FindFirstOverlappingDowntime(downtime, cursor, windowEnd, bp.MinUptimeBeforeDowntimeMs);

            if (overlappingDown is { } down)
            {
                var insideDowntime = cursor >= down.StartMs && cursor < down.EndMs;
                var uptimeBefore = down.StartMs - cursor;

                if (insideDowntime || uptimeBefore < bp.MinUptimeBeforeDowntimeMs)
                {
                    var resumeT = down.EndMs;
                    var countOnTimeFast = CountFutureBursts(cursor, bp.CycleMs, fastKillMs);
                    var countDelayedFast = CountFutureBursts(resumeT, bp.CycleMs, fastKillMs);
                    var countOnTimeMedian = CountFutureBursts(cursor, bp.CycleMs, medianKillMs);
                    var countDelayedMedian = CountFutureBursts(resumeT, bp.CycleMs, medianKillMs);

                    var canDelay = insideDowntime
                        || (countDelayedFast >= countOnTimeFast && countDelayedMedian >= countOnTimeMedian);

                    if (canDelay && resumeT < lengthMs)
                    {
                        var holdStart = Math.Max(lastEndMs, Math.Min(cursor, down.StartMs));
                        if (resumeT > holdStart)
                        {
                            windows.Add(new ScheduledBurst(holdStart, resumeT, Allowed: false, IsMinor: false));
                            lastEndMs = resumeT;
                        }

                        cursor = resumeT;
                        continue;
                    }
                }
            }

            var effectiveStart = Math.Max(lastEndMs, cursor);
            if (effectiveStart >= lengthMs)
                break;

            var effectiveEnd = Math.Min(effectiveStart + bp.WindowDurationMs, lengthMs);
            foreach (var d in downtime)
            {
                if (d.StartMs > effectiveStart && d.StartMs < effectiveEnd)
                {
                    effectiveEnd = d.StartMs;
                    break;
                }
            }

            if (effectiveEnd - effectiveStart >= 3_000L)
            {
                windows.Add(new ScheduledBurst(effectiveStart, effectiveEnd, Allowed: true, IsMinor: false));
                lastEndMs = effectiveEnd;
            }

            cursor = effectiveStart + bp.CycleMs;
        }

        ScheduleMinorBursts(bp, windows, downtime, lengthMs);

        var allowedCount = windows.Count(static w => w.Allowed);
        var minorCount = windows.Count(static w => w.IsMinor);
        var holdCount = windows.Count(static w => !w.Allowed);
        var potionMinutes = bp.PotionPreferredMinutes.Count > 0
            ? string.Join(",", bp.PotionPreferredMinutes)
            : "none";

        var claim = $"Scheduled {allowedCount} burst windows ({minorCount} minor) and {holdCount} downtime holds "
                    + $"(cycle={bp.CycleMs}ms, minorCycle={bp.MinorCycleMs}ms, potionPreferredMin=[{potionMinutes}]).";
        if (options.ObservedBurstCastMs is { Count: > 0 } observed)
        {
            var matched = windows
                .Where(static w => w.Allowed)
                .Count(w => observed.Any(o => Math.Abs(o - w.StartMs) <= 5_000));
            claim += $" Matched {matched}/{observed.Count} observed FFLogs burst samples within 5000ms.";
        }

        evidence.Add(new EncounterEvidenceEntry("burst-schedule", claim));
        return (slices, windows);
    }

    private static void ScheduleMinorBursts(
        BurstProfileSpec bp,
        List<ScheduledBurst> windows,
        List<TimelineInterval> downtime,
        long lengthMs)
    {
        if (bp.MinorCycleMs <= 0 || bp.MinorWindowDurationMs <= 0)
            return;

        var duration = Math.Min(bp.MinorWindowDurationMs, Math.Max(1_000L, bp.MinorCycleMs / 2));
        for (var start = bp.OpenerOffsetMs + bp.MinorCycleMs; start + 3_000L <= lengthMs; start += bp.MinorCycleMs)
        {
            var end = Math.Min(start + duration, lengthMs);
            if (windows.Any(w => start < w.EndMs && end > w.StartMs))
                continue;
            if (downtime.Any(d => start < d.EndMs && end > d.StartMs))
                continue;

            windows.Add(new ScheduledBurst(start, end, Allowed: true, IsMinor: true));
        }

        windows.Sort(static (left, right) => left.StartMs.CompareTo(right.StartMs));
    }

    private static List<ScheduledUse> ScheduleMitigations(
        TimelineSchedule schedule,
        JobProfileDocument profile,
        List<EncounterEvidenceEntry> evidence,
        List<EncounterUnresolvedEntry> unresolved)
    {
        var navigator = PhaseGraphNavigator.Build(schedule);
        var allEvents = CollectAllEvents(schedule);
        var phaseDowntime = BuildPhaseDowntimeMap(schedule);

        var usableMitigation = profile.MitigationProfile
            .Where(static skill => !TimelineExcludedMitigationCommands.Contains(skill.Command))
            .ToList();
        if (allEvents.Count == 0 || usableMitigation.Count == 0)
            return [];

        var scheduled = new List<ScheduledUse>();

        // 1. 优先处理击退（anti-kb）。
        foreach (var ev in allEvents.Where(static e => e.Event.Kind == TimelineEncounterEventKind.Knockback))
        {
            TryScheduleSingleForEvent(
                ev,
                usableMitigation.Where(static s => s.EffectiveAgainst.Contains("Knockback", StringComparer.OrdinalIgnoreCase)),
                navigator,
                allEvents,
                phaseDowntime,
                scheduled,
                unresolved,
                requiredIfHigh: ev.Event.Severity >= TimelineEventSeverity.Medium);
        }

        // 2. 处理坦克死刑（TankBuster）。
        foreach (var ev in allEvents
            .Where(static e => e.Event.Kind == TimelineEncounterEventKind.TankBuster)
            .OrderByDescending(static e => e.Event.Severity)
            .ThenBy(static e => e.PhaseOrder)
            .ThenBy(static e => e.Event.OffsetMs))
        {
            var tankSkills = usableMitigation
                .Where(static s => s.EffectiveAgainst.Contains("TankBuster", StringComparer.OrdinalIgnoreCase))
                .ToList();

            if (tankSkills.Count == 0)
                continue;

            var assigned = TryScheduleSingleForEvent(
                ev,
                tankSkills,
                navigator,
                allEvents,
                phaseDowntime,
                scheduled,
                unresolved,
                requiredIfHigh: ev.Event.Severity >= TimelineEventSeverity.High && !profile.Role.Equals("Ranged", StringComparison.OrdinalIgnoreCase));

            if (assigned && ev.Event.Severity == TimelineEventSeverity.Lethal
                && profile.Role.Equals("Tank", StringComparison.OrdinalIgnoreCase))
            {
                TryScheduleSingleForEvent(
                    ev,
                    tankSkills,
                    navigator,
                    allEvents,
                    phaseDowntime,
                    scheduled,
                    unresolved,
                    requiredIfHigh: false);
            }
        }

        // 3. 处理全屏团伤 / 多段 / 流血 / 分摊 / 分散。
        var partyEvents = allEvents
            .Where(static e => e.Event.Kind is TimelineEncounterEventKind.Raidwide
                or TimelineEncounterEventKind.MultiHit
                or TimelineEncounterEventKind.Bleed
                or TimelineEncounterEventKind.Stack
                or TimelineEncounterEventKind.Spread)
            .Where(static e => e.Event.Severity >= TimelineEventSeverity.Medium)
            .OrderByDescending(static e => e.Event.Severity)
            .ThenBy(static e => e.PhaseOrder)
            .ThenBy(static e => e.Event.OffsetMs)
            .ToList();

        foreach (var ev in partyEvents)
        {
            if (ev.Event.Severity != TimelineEventSeverity.Lethal && IsAlreadyCoveredByPartyMit(ev, scheduled))
                continue;

            var kindName = ev.Event.Kind.ToString();
            var candidates = usableMitigation
                .Where(s => s.Scope.Equals("party", StringComparison.OrdinalIgnoreCase)
                    && s.EffectiveAgainst.Contains(kindName, StringComparer.OrdinalIgnoreCase));

            TryScheduleSingleForEvent(
                ev,
                candidates,
                navigator,
                allEvents,
                phaseDowntime,
                scheduled,
                unresolved,
                requiredIfHigh: ev.Event.Severity >= TimelineEventSeverity.High);
        }

        scheduled.Sort(static (left, right) =>
        {
            var cmp = left.PhaseOrder.CompareTo(right.PhaseOrder);
            if (cmp != 0) return cmp;
            cmp = left.TriggerOffsetMs.CompareTo(right.TriggerOffsetMs);
            if (cmp != 0) return cmp;
            cmp = string.CompareOrdinal(left.Event.Id, right.Event.Id);
            return cmp != 0 ? cmp : string.CompareOrdinal(left.Skill.Command, right.Skill.Command);
        });

        evidence.Add(new EncounterEvidenceEntry(
            "mitigation-schedule",
            $"Scheduled {scheduled.Count} mitigation watch(es) across {navigator.PhaseCount} phase(s) with shortest-path CD & exclusivity verification."));

        return scheduled;
    }

    private static bool TryScheduleSingleForEvent(
        EventInPhase target,
        IEnumerable<MitigationSkillSpec> candidateSkills,
        PhaseGraphNavigator navigator,
        List<EventInPhase> allEvents,
        Dictionary<string, List<TimelineInterval>> phaseDowntime,
        List<ScheduledUse> scheduled,
        List<EncounterUnresolvedEntry> unresolved,
        bool requiredIfHigh)
    {
        MitigationSkillSpec? bestSkill = null;
        var bestScore = int.MinValue;
        long bestLead = 0;
        long bestWindow = DefaultMechanicWindowMs;
        long bestTrigger = 0;

        foreach (var skill in candidateSkills)
        {
            if (target.Event.DamageType != TimelineDamageType.Unknown
                && skill.EffectiveDamageTypes.Count > 0
                && !skill.EffectiveDamageTypes.Any(dt => string.Equals(dt, target.Event.DamageType.ToString(), StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            // 按伤害命中时刻（ImpactAtMs）倒推提前量，避免长读条阶段浪费减伤持续时间。
            var anchorMs = target.Event.ImpactAtMs;
            var lead = Math.Min(skill.LeadMs, anchorMs);
            var triggerOffset = Math.Max(0L, anchorMs - lead);
            var windowMs = ResolveMechanicWindowMs(skill, lead);

            if (EnemyTargetedCommands.Contains(skill.Command)
                && (IsInsideDowntime(phaseDowntime, target.PhaseId, triggerOffset)
                    || IsInsideDowntime(phaseDowntime, target.PhaseId, triggerOffset + windowMs)))
                continue;

            if (scheduled.Any(u => u.Event.Id == target.Event.Id && u.Skill.Command == skill.Command))
                continue;

            if (HasExclusivityConflict(skill, target.PhaseId, triggerOffset, scheduled, navigator))
                continue;

            if (!IsCooldownReachable(skill, target.PhaseId, triggerOffset, scheduled, navigator))
                continue;

            var extraCovered = 0;
            if (skill.Scope.Equals("party", StringComparison.OrdinalIgnoreCase))
            {
                var coverEnd = triggerOffset + skill.DurationMs;
                foreach (var other in allEvents)
                {
                    if (!string.Equals(other.PhaseId, target.PhaseId, StringComparison.Ordinal))
                        continue;
                    if (other.Event.Id == target.Event.Id)
                        continue;
                    if (other.Event.ImpactAtMs >= triggerOffset && other.Event.ImpactAtMs <= coverEnd
                        && other.Event.Kind is TimelineEncounterEventKind.Raidwide or TimelineEncounterEventKind.MultiHit or TimelineEncounterEventKind.Bleed)
                    {
                        extraCovered++;
                    }
                }
            }

            var score = skill.Priority * 10 + extraCovered * 15;
            if (score > bestScore)
            {
                bestScore = score;
                bestSkill = skill;
                bestLead = lead;
                bestWindow = windowMs;
                bestTrigger = triggerOffset;
            }
        }

        if (bestSkill is null)
        {
            if (requiredIfHigh)
            {
                unresolved.Add(new EncounterUnresolvedEntry(
                    $"uncovered-{target.Event.Id}",
                    "uncovered-high-severity",
                    $"No available mitigation for {target.Event.Severity} {target.Event.Kind} '{target.Event.Name ?? target.Event.Id}' ({target.PhaseId ?? "global"}@{target.Event.OffsetMs}ms).",
                    "Left uncovered; consider co-healer/co-tank mitigation or manual script override."));
            }
            return false;
        }

        scheduled.Add(new ScheduledUse(target.Event, target.PhaseId, target.PhaseOrder, bestTrigger, bestLead, bestWindow, bestSkill));
        return true;
    }

    private static long ResolveMechanicWindowMs(MitigationSkillSpec skill, long leadMs) =>
        string.Equals(skill.Command, "util.anti_kb", StringComparison.Ordinal)
            ? Math.Min(DefaultMechanicWindowMs, Math.Max(500L, leadMs - 1_000L))
            : DefaultMechanicWindowMs;

    private static bool IsAlreadyCoveredByPartyMit(EventInPhase target, List<ScheduledUse> scheduled)
    {
        foreach (var use in scheduled)
        {
            if (!string.Equals(use.PhaseId, target.PhaseId, StringComparison.Ordinal))
                continue;
            if (!use.Skill.Scope.Equals("party", StringComparison.OrdinalIgnoreCase))
                continue;
            if (use.TriggerOffsetMs <= target.Event.ImpactAtMs
                && use.TriggerOffsetMs + use.Skill.DurationMs >= target.Event.ImpactAtMs + 500)
            {
                return true;
            }
        }
        return false;
    }

    private static Dictionary<string, List<TimelineInterval>> BuildPhaseDowntimeMap(TimelineSchedule schedule)
    {
        var map = new Dictionary<string, List<TimelineInterval>>(StringComparer.Ordinal);
        var globalDowntime = schedule.Segments
            .Where(static s => (s.Window & (TimelineWindowFlags.Untargetable | TimelineWindowFlags.Invulnerable)) != 0 && s.EndMs > s.StartMs)
            .Select(static s => new TimelineInterval(s.StartMs, s.EndMs))
            .ToList();

        if (schedule.PhaseGraph is not { } graph)
        {
            if (globalDowntime.Count > 0)
                map["global"] = MergeIntervals(globalDowntime);
            return map;
        }

        var nominalStarts = globalDowntime.Count > 0 ? ComputeNominalPhaseStarts(graph, schedule.LengthMs) : null;
        foreach (var phase in graph.Phases)
        {
            var list = new List<TimelineInterval>();
            foreach (var w in phase.Windows)
            {
                if (w.TargetId is null
                    && w.DurationMs > 0
                    && (w.Window & (TimelineWindowFlags.Untargetable | TimelineWindowFlags.Invulnerable)) != 0)
                {
                    list.Add(new TimelineInterval(w.OffsetMs, w.OffsetMs + w.DurationMs));
                }
            }

            if (nominalStarts is not null && nominalStarts.TryGetValue(phase.Id, out var pStart))
            {
                var pEnd = pStart + EstimatePhaseDurationForBfs(phase);
                foreach (var seg in globalDowntime)
                {
                    var s = Math.Max(seg.StartMs, pStart);
                    var e = Math.Min(seg.EndMs, pEnd);
                    if (e > s)
                        list.Add(new TimelineInterval(s - pStart, e - pStart));
                }
            }

            if (list.Count > 0)
                map[phase.Id] = MergeIntervals(list);
        }

        return map;
    }

    private static bool IsInsideDowntime(
        Dictionary<string, List<TimelineInterval>> phaseDowntime,
        string? phaseId,
        long offsetMs)
    {
        var key = string.IsNullOrWhiteSpace(phaseId) ? "global" : phaseId;
        if (!phaseDowntime.TryGetValue(key, out var intervals))
            return false;

        foreach (var interval in intervals)
        {
            if (offsetMs >= interval.StartMs && offsetMs < interval.EndMs)
                return true;
        }
        return false;
    }

    private static bool HasExclusivityConflict(
        MitigationSkillSpec candidate,
        string? phaseId,
        long triggerOffset,
        List<ScheduledUse> scheduled,
        PhaseGraphNavigator navigator)
    {
        if (string.IsNullOrWhiteSpace(candidate.ExclusivityGroup))
            return false;

        var candStart = triggerOffset;
        var candEnd = triggerOffset + candidate.DurationMs;

        foreach (var existing in scheduled)
        {
            if (!string.Equals(existing.Skill.ExclusivityGroup, candidate.ExclusivityGroup, StringComparison.Ordinal))
                continue;
            if (string.Equals(existing.Skill.Command, candidate.Command, StringComparison.Ordinal))
                continue;

            if (string.Equals(existing.PhaseId, phaseId, StringComparison.Ordinal))
            {
                var exStart = existing.TriggerOffsetMs;
                var exEnd = existing.TriggerOffsetMs + existing.Skill.DurationMs;
                if (Math.Min(candEnd, exEnd) > Math.Max(candStart, exStart))
                    return true;
            }
            else if (navigator.TryMinElapsedMs(existing.PhaseId, existing.TriggerOffsetMs, phaseId, candStart, out var gap)
                     && gap < existing.Skill.DurationMs)
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsCooldownReachable(
        MitigationSkillSpec candidate,
        string? phaseId,
        long triggerOffset,
        List<ScheduledUse> scheduled,
        PhaseGraphNavigator navigator)
    {
        var candidateRecast = Validation.TimelineL3Validator.ResolveRecastGroup(candidate.Command);
        foreach (var existing in scheduled)
        {
            var sameCommand = string.Equals(existing.Skill.Command, candidate.Command, StringComparison.Ordinal);
            var sameRecastGroup = candidateRecast is not null
                && string.Equals(Validation.TimelineL3Validator.ResolveRecastGroup(existing.Skill.Command), candidateRecast, StringComparison.OrdinalIgnoreCase);
            if (!sameCommand && !sameRecastGroup)
                continue;

            if (navigator.TryMinElapsedMs(existing.PhaseId, existing.TriggerOffsetMs, phaseId, triggerOffset, out var forwardGap)
                && forwardGap < candidate.CooldownMs)
            {
                return false;
            }

            if (navigator.TryMinElapsedMs(phaseId, triggerOffset, existing.PhaseId, existing.TriggerOffsetMs, out var reverseGap)
                && reverseGap < candidate.CooldownMs)
            {
                return false;
            }
        }

        return true;
    }

    private static List<EventInPhase> CollectAllEvents(TimelineSchedule schedule)
    {
        var list = new List<EventInPhase>();
        for (var i = 0; i < schedule.Events.Count; i++)
            list.Add(new EventInPhase(schedule.Events[i], schedule.Events[i].PhaseId, 0));

        if (schedule.PhaseGraph is { } graph)
        {
            for (var p = 0; p < graph.Phases.Count; p++)
            {
                var phase = graph.Phases[p];
                for (var e = 0; e < phase.Events.Count; e++)
                    list.Add(new EventInPhase(phase.Events[e], phase.Id, p + 1));
            }
        }

        return list;
    }

    /// <summary>沿典型路径推算战斗中的不可选中/免疫停手区间。</summary>
    internal static List<TimelineInterval> TypicalDowntime(TimelineSchedule schedule) => ProjectTypicalPath(schedule).Downtime;

    /// <summary>沿阶段图 BFS 推算各阶段名义起始绝对时刻（与 <c>TimelineScriptPlanExtractor</c> 保持同口径）。</summary>
    internal static Dictionary<string, long> ComputeNominalPhaseStarts(TimelinePhaseGraph graph, long scheduleLengthMs)
    {
        var starts = new Dictionary<string, long>(StringComparer.Ordinal);
        var byId = new Dictionary<string, TimelinePhase>(graph.Phases.Count, StringComparer.Ordinal);
        for (var i = 0; i < graph.Phases.Count; i++)
            byId[graph.Phases[i].Id] = graph.Phases[i];
        if (!byId.ContainsKey(graph.InitialPhaseId))
            return starts;

        // 1) 典型路径：与 ProjectTypicalPath 同口径按 priority 选下一条未访问边，经过的过渡阶段同样计入耗时。
        var pathVisited = new HashSet<string>(StringComparer.Ordinal);
        string? cursorId = graph.InitialPhaseId;
        var currentStart = 0L;
        while (cursorId is not null && byId.TryGetValue(cursorId, out var phase) && pathVisited.Add(cursorId))
        {
            starts[phase.Id] = scheduleLengthMs > 0 ? Math.Min(scheduleLengthMs, currentStart) : currentStart;
            currentStart += EstimatePhaseDurationForBfs(phase);
            string? next = null;
            var bestPriority = int.MinValue;
            for (var t = 0; t < phase.Transitions.Count; t++)
            {
                var tr = phase.Transitions[t];
                if (pathVisited.Contains(tr.TargetPhaseId) || !byId.ContainsKey(tr.TargetPhaseId))
                    continue;
                if (next is null || tr.Priority > bestPriority)
                {
                    next = tr.TargetPhaseId;
                    bestPriority = tr.Priority;
                }
            }
            cursorId = next;
        }

        // 2) 其余分支/池阶段：从已确定起点的阶段按最短耗时向上松弛。
        var changed = true;
        while (changed)
        {
            changed = false;
            for (var i = 0; i < graph.Phases.Count; i++)
            {
                var phase = graph.Phases[i];
                if (starts.ContainsKey(phase.Id))
                    continue;
                long? best = null;
                for (var s = 0; s < graph.Phases.Count; s++)
                {
                    var source = graph.Phases[s];
                    if (!starts.TryGetValue(source.Id, out var sourceStart))
                        continue;
                    for (var t = 0; t < source.Transitions.Count; t++)
                    {
                        if (!string.Equals(source.Transitions[t].TargetPhaseId, phase.Id, StringComparison.Ordinal))
                            continue;
                        var candidate = sourceStart + EstimatePhaseDurationForBfs(source);
                        if (best is null || candidate < best.Value)
                            best = candidate;
                    }
                }
                if (best is { } value)
                {
                    starts[phase.Id] = scheduleLengthMs > 0 ? Math.Min(scheduleLengthMs, value) : value;
                    changed = true;
                }
            }
        }

        return starts;
    }

    private static long EstimatePhaseDurationForBfs(TimelinePhase phase)
    {
        if (phase.ExpectedDurationMs is { } expectedMs)
            return expectedMs;

        var maxEvent = 0L;
        for (var i = 0; i < phase.Events.Count; i++)
        {
            var ev = phase.Events[i];
            var end = ev.OffsetMs + Math.Max(1_000L, ev.CastMs);
            if (end > maxEvent)
                maxEvent = end;
        }

        var maxWin = 0L;
        for (var i = 0; i < phase.Windows.Count; i++)
        {
            var win = phase.Windows[i];
            var end = win.OffsetMs + win.DurationMs;
            if (end > maxWin)
                maxWin = end;
        }

        var maxTime = 0L;
        for (var i = 0; i < phase.Transitions.Count; i++)
        {
            var tr = phase.Transitions[i];
            if (tr.Trigger.Kind == TimelinePhaseTriggerKind.Time && tr.Trigger.AtMs > maxTime)
                maxTime = tr.Trigger.AtMs;
        }

        return Math.Max(1_000L, Math.Max(maxEvent, Math.Max(maxWin, maxTime)));
    }

    private static (List<PhaseSlice> Slices, List<TimelineInterval> Downtime) ProjectTypicalPath(TimelineSchedule schedule)
    {
        var downtime = schedule.Segments
            .Where(static s => (s.Window & (TimelineWindowFlags.Untargetable | TimelineWindowFlags.Invulnerable)) != 0)
            .Select(static s => new TimelineInterval(s.StartMs, s.EndMs))
            .ToList();

        var slices = new List<PhaseSlice>();
        if (schedule.PhaseGraph is not { } graph)
        {
            slices.Add(new PhaseSlice("global", 0L, schedule.LengthMs));
            return (slices, MergeIntervals(downtime));
        }

        var byId = graph.Phases.ToDictionary(static p => p.Id, StringComparer.Ordinal);
        var visited = new HashSet<string>(StringComparer.Ordinal);
        var cursorId = graph.InitialPhaseId;
        var currentStart = 0L;

        while (cursorId is not null && currentStart < schedule.LengthMs && byId.TryGetValue(cursorId, out var phase) && visited.Add(cursorId))
        {
            var dur = EstimateTypicalPhaseDuration(phase, schedule.LengthMs - currentStart);
            var end = Math.Min(schedule.LengthMs, currentStart + dur);
            slices.Add(new PhaseSlice(phase.Id, currentStart, end));

            foreach (var w in phase.Windows)
            {
                if (w.TargetId is null && w.OffsetMs < end - currentStart
                    && (w.Window & (TimelineWindowFlags.Untargetable | TimelineWindowFlags.Invulnerable)) != 0)
                    downtime.Add(new TimelineInterval(currentStart + w.OffsetMs, Math.Min(end, currentStart + w.OffsetMs + w.DurationMs)));
            }

            currentStart = end;
            var next = phase.Transitions
                .OrderByDescending(static t => t.Priority)
                .Select(static t => t.TargetPhaseId)
                .FirstOrDefault(id => !visited.Contains(id));
            cursorId = next;
        }

        if (slices.Count == 0)
            slices.Add(new PhaseSlice(graph.InitialPhaseId, 0L, schedule.LengthMs));

        return (slices, MergeIntervals(downtime));
    }

    private static long EstimateTypicalPhaseDuration(TimelinePhase phase, long remainingMs)
    {
        var maxEvent = phase.Events.Count > 0 ? phase.Events.Max(static e => e.OffsetMs + Math.Max(1_000L, e.CastMs)) : 0L;
        var maxWindow = phase.Windows.Count > 0 ? phase.Windows.Max(static w => w.OffsetMs + w.DurationMs) : 0L;
        var timeTrans = phase.Transitions
            .Where(static t => t.Trigger.Kind == TimelinePhaseTriggerKind.Time)
            .Select(static t => t.Trigger.AtMs)
            .DefaultIfEmpty(0L)
            .Max();

        var est = Math.Max(maxEvent, Math.Max(maxWindow, timeTrans));
        if (phase.ExpectedDurationMs is { } expectedMs)
            est = Math.Max(est, expectedMs);
        return phase.Transitions.Count == 0 ? Math.Max(est, remainingMs) : Math.Max(est, 1_000L);
    }

    private static TimelineInterval? FindFirstOverlappingDowntime(
        List<TimelineInterval> downtime,
        long startMs,
        long endMs,
        long minUptimeBeforeDowntimeMs)
    {
        for (var i = 0; i < downtime.Count; i++)
        {
            var d = downtime[i];
            if (d.EndMs <= startMs)
                continue;
            if (d.StartMs < endMs && d.StartMs - startMs < minUptimeBeforeDowntimeMs)
                return d;
            if (d.StartMs < endMs)
                return d;
        }
        return null;
    }

    private static long CountFutureBursts(long firstStartMs, long cycleMs, long killMs)
    {
        if (firstStartMs >= killMs)
            return 0;
        return 1L + (killMs - firstStartMs) / Math.Max(1L, cycleMs);
    }

    private static List<TimelineInterval> MergeIntervals(List<TimelineInterval> intervals)
    {
        if (intervals.Count <= 1)
            return intervals;
        intervals.Sort(static (a, b) => a.StartMs.CompareTo(b.StartMs));
        var merged = new List<TimelineInterval>(intervals.Count) { intervals[0] };
        for (var i = 1; i < intervals.Count; i++)
        {
            var prev = merged[^1];
            var cur = intervals[i];
            if (cur.StartMs <= prev.EndMs)
                merged[^1] = new TimelineInterval(prev.StartMs, Math.Max(prev.EndMs, cur.EndMs));
            else
                merged.Add(cur);
        }
        return merged;
    }

    private sealed record PhaseGroup(string PrimaryPhaseId, List<string> PhaseIds);
    private sealed record ScheduledBurst(long StartMs, long EndMs, bool Allowed, bool IsMinor);
    private sealed record LocalBurstEntry(string PhaseId, long StartMs, long EndMs, bool Allowed);
    private sealed record EventInPhase(TimelineEncounterEvent Event, string? PhaseId, int PhaseOrder);
    private sealed record PhaseSlice(string PhaseId, long StartMs, long EndMs);
    private sealed record ScheduledUse(
        TimelineEncounterEvent Event,
        string? PhaseId,
        int PhaseOrder,
        long TriggerOffsetMs,
        long LeadMs,
        long WindowMs,
        MitigationSkillSpec Skill);

    /// <summary>阶段图最短路径可达性计算器（用于验证最坏情况下的技能 CD 冷却是否足够）。</summary>
    internal sealed class PhaseGraphNavigator
    {
        private readonly Dictionary<string, int> _indexById;
        private readonly long[] _minPhaseDurations;
        private readonly long[,] _minInterPhaseMs;

        private PhaseGraphNavigator(
            Dictionary<string, int> indexById,
            long[] minPhaseDurations,
            long[,] minInterPhaseMs)
        {
            _indexById = indexById;
            _minPhaseDurations = minPhaseDurations;
            _minInterPhaseMs = minInterPhaseMs;
        }

        public int PhaseCount => Math.Max(1, _indexById.Count);

        public static PhaseGraphNavigator Build(TimelineSchedule schedule)
        {
            var indexById = new Dictionary<string, int>(StringComparer.Ordinal);
            if (schedule.PhaseGraph is not { } graph)
                return new PhaseGraphNavigator(indexById, [], new long[0, 0]);

            var n = graph.Phases.Count;
            var durations = new long[n];
            var dist = new long[n, n];

            for (var i = 0; i < n; i++)
            {
                indexById[graph.Phases[i].Id] = i;
                durations[i] = ComputeMinDuration(graph.Phases[i]);
                for (var j = 0; j < n; j++)
                    dist[i, j] = long.MaxValue;
            }

            for (var u = 0; u < n; u++)
            {
                foreach (var tr in graph.Phases[u].Transitions)
                {
                    if (indexById.TryGetValue(tr.TargetPhaseId, out var v))
                        dist[u, v] = 0L;
                }
            }

            for (var k = 0; k < n; k++)
            {
                for (var i = 0; i < n; i++)
                {
                    if (dist[i, k] == long.MaxValue)
                        continue;
                    for (var j = 0; j < n; j++)
                    {
                        if (dist[k, j] == long.MaxValue)
                            continue;
                        var cand = dist[i, k] + durations[k] + dist[k, j];
                        if (cand < dist[i, j])
                            dist[i, j] = cand;
                    }
                }
            }

            return new PhaseGraphNavigator(indexById, durations, dist);
        }

        public bool TryMinElapsedMs(
            string? fromPhaseId,
            long fromOffsetMs,
            string? toPhaseId,
            long toOffsetMs,
            out long minElapsedMs)
        {
            if (fromPhaseId is null || toPhaseId is null || _indexById.Count == 0)
            {
                if (toOffsetMs >= fromOffsetMs)
                {
                    minElapsedMs = toOffsetMs - fromOffsetMs;
                    return true;
                }
                minElapsedMs = 0;
                return false;
            }

            if (!_indexById.TryGetValue(fromPhaseId, out var u) || !_indexById.TryGetValue(toPhaseId, out var v))
            {
                minElapsedMs = 0;
                return false;
            }

            if (u == v)
            {
                if (toOffsetMs >= fromOffsetMs)
                {
                    minElapsedMs = toOffsetMs - fromOffsetMs;
                    return true;
                }

                if (_minInterPhaseMs[u, u] != long.MaxValue)
                {
                    var tail = Math.Max(0L, _minPhaseDurations[u] - fromOffsetMs);
                    minElapsedMs = tail + _minInterPhaseMs[u, u] + toOffsetMs;
                    return true;
                }

                minElapsedMs = 0;
                return false;
            }

            var mid = _minInterPhaseMs[u, v];
            if (mid == long.MaxValue)
            {
                minElapsedMs = 0;
                return false;
            }

            var remainInFrom = Math.Max(0L, _minPhaseDurations[u] - fromOffsetMs);
            minElapsedMs = remainInFrom + mid + toOffsetMs;
            return true;
        }

        private static long ComputeMinDuration(TimelinePhase phase)
        {
            var maxEvent = phase.Events.Where(static e => !e.Skippable).Select(static e => e.OffsetMs).DefaultIfEmpty().Max();
            var maxWin = phase.Windows.Count > 0 ? phase.Windows.Max(static w => w.OffsetMs + w.DurationMs) : 0L;
            var firstTime = phase.Transitions
                .Where(static t => t.Trigger.Kind == TimelinePhaseTriggerKind.Time)
                .Select(static t => t.Trigger.AtMs)
                .DefaultIfEmpty(long.MaxValue)
                .Min();
            if (firstTime != long.MaxValue && phase.Transitions.All(static t => t.Trigger.Kind == TimelinePhaseTriggerKind.Time))
                return firstTime;
            var structural = Math.Max(maxEvent, maxWin);
            if (phase.ExpectedDurationMs is { } expectedMs)
                structural = Math.Max(structural, expectedMs);
            return Math.Min(firstTime, structural);
        }
    }
}
