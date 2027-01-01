using System.Text.Json;
using AEAssist4.CombatReplay.Engine;
using AEAssist4.CombatReplay.Waymarks;
using AEAssist4.ContentPacks;

namespace AEAssist4.CombatReplay.Data;

/// <summary>
/// 标准化 <see cref="EncounterTape"/> 构建器：
/// 串联输入加载 → 可选标点解析（无标点零影响）→ 自动坐标标定 → 副本信号反推合成 →
/// 团辅窗口提取 → 0 死亡候选人评估。
/// </summary>
public static class EncounterTapeBuilder
{
    private static readonly Lazy<IReadOnlyDictionary<uint, string>> DutyKeyByTerritoryId =
        new(LoadDutyKeyByTerritoryId, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>按官方内容包 <c>global/duties/manifest.json</c> 将 <c>TerritoryId</c> 解析为规范 <c>dutyKey</c>。</summary>
    public static string? TryResolveDutyKeyByTerritoryId(uint territoryId) =>
        territoryId != 0u && DutyKeyByTerritoryId.Value.TryGetValue(territoryId, out var dutyKey)
            ? dutyKey
            : null;
    /// <summary>从 FFLogs JSON 文件与可选增补/标点构建标准剧本。</summary>
    public static EncounterTape BuildFromFflogsFiles(
        string fflogsPath,
        string? augmentPath = null,
        string? encounterKey = null,
        string? strategyId = null,
        string? explicitWaymarksJson = null,
        bool disableWaymarks = false,
        WaymarkLibrary? waymarkLibrary = null)
    {
        var timeline = ReplayInputLoader.LoadFromFflogsFiles(fflogsPath, augmentPath);
        return Build(timeline, encounterKey, strategyId, explicitWaymarksJson, disableWaymarks, waymarkLibrary);
    }

    /// <summary>从 <c>combat-log-v1</c> JSONL 构建标准剧本。</summary>
    public static EncounterTape BuildFromCombatLogFile(
        string combatLogPath,
        string? encounterKey = null,
        string? strategyId = null,
        string? explicitWaymarksJson = null,
        bool disableWaymarks = false,
        WaymarkLibrary? waymarkLibrary = null)
    {
        var timeline = ReplayInputLoader.LoadFromCombatLogFile(combatLogPath);
        return Build(timeline, encounterKey, strategyId, explicitWaymarksJson, disableWaymarks, waymarkLibrary);
    }

    /// <summary>从已加载的 <see cref="ReplayFightTimeline"/> 装配标准 <see cref="EncounterTape"/>。</summary>
    public static EncounterTape Build(
        ReplayFightTimeline rawTimeline,
        string? encounterKey = null,
        string? strategyId = null,
        string? explicitWaymarksJson = null,
        bool disableWaymarks = false,
        WaymarkLibrary? waymarkLibrary = null,
        IReadOnlyList<PhaseTransitionMarker>? phaseTransitions = null)
    {
        ArgumentNullException.ThrowIfNull(rawTimeline);

        var lib = waymarkLibrary ?? new WaymarkLibrary();
        var explicitKey = NormalizeNonUnknownKey(encounterKey);
        var hintKey = NormalizeNonUnknownKey(rawTimeline.ModuleKeyHint);
        var territoryDutyKey = (explicitKey is null && hintKey is null)
            ? TryResolveDutyKeyByTerritoryId(rawTimeline.TerritoryId)
            : null;
        var canonicalKey = lib.CanonicalizeEncounterKey(
            explicitKey ?? hintKey ?? territoryDutyKey,
            rawTimeline.TerritoryId)
            ?? hintKey
            ?? territoryDutyKey
            ?? "unknown";

        // 标点严格可选：无标点返回 None，不影响后续任何步骤。
        var waymarkRes = lib.Resolve(
            canonicalKey,
            strategyId,
            rawTimeline.TerritoryId,
            explicitWaymarksJson,
            disableWaymarks);

        // 1. 坐标标定（无标点亦可独立完成）。
        var (calibrated, calibration) = ArenaCoordinateCalibrator.Calibrate(
            rawTimeline,
            canonicalKey,
            waymarkRes.HasWaymarks ? waymarkRes.Preset : null);

        // 2. 缺失客户端信号反推合成 + 忠实度报告。
        var (synthesized, fidelity) = EncounterSignalSynthesizer.Synthesize(calibrated, canonicalKey);

        // 3. 提取真实队友团辅窗口。
        var raidBuffs = RaidBuffCatalog.ExtractPartyRaidBuffs(synthesized);

        // 4. 评估全部玩家 0 死亡替身候选资格。
        var candidates = SubstitutionTargetSelector.EvaluateCandidates(synthesized);

        // 5. 若未显式传入转阶段标记，按 Boss 不可选中→可选中边界推断基础阶段。
        var phases = phaseTransitions ?? ResolvePhaseMarkers(rawTimeline.RecordedPhaseStartMs.Count > 0 ? rawTimeline : synthesized);

        return new EncounterTape
        {
            EncounterKey = canonicalKey,
            Timeline = synthesized,
            Calibration = calibration,
            Waymarks = waymarkRes.HasWaymarks ? waymarkRes.Preset : WaymarkPresetDocument.Empty,
            WaymarkSource = waymarkRes.Source,
            PhaseTransitions = phases,
            PartyRaidBuffs = raidBuffs,
            EligibleTargets = candidates,
            Fidelity = fidelity,
        };
    }

    /// <summary>Prefer logged phase boundaries over inferred returns to targetability.</summary>
    public static IReadOnlyList<PhaseTransitionMarker> ResolvePhaseMarkers(ReplayFightTimeline timeline)
    {
        var phases = new List<PhaseTransitionMarker> { new(1, "P1", 0L, 100f) };
        foreach (var atMs in timeline.RecordedPhaseStartMs)
        {
            if (atMs > phases[^1].AtMs && atMs < timeline.DurationMs)
                phases.Add(new PhaseTransitionMarker(phases.Count + 1, $"P{phases.Count + 1}", atMs));
        }
        if (phases.Count > 1)
            return phases;

        var bossIds = new HashSet<long>();
        foreach (var actor in timeline.Actors)
        {
            if (actor.Kind == ReplayEntityKind.Boss)
                bossIds.Add(actor.ActorId);
        }

        if (bossIds.Count == 0)
            return phases;

        var phaseIndex = 1;
        var lastPhaseAtMs = 0L;
        var targetableByBoss = new Dictionary<long, bool>(bossIds.Count);
        foreach (var ev in timeline.Events)
        {
            if (!bossIds.Contains(ev.SourceActorId) || ev.Kind != ReplayTimelineEventKind.TargetabilityChanged)
                continue;

            var lastTargetable = targetableByBoss.GetValueOrDefault(ev.SourceActorId, true);
            var nowTargetable = ev.AuxValue != 0;
            if (!lastTargetable && nowTargetable && ev.AtMs > 10_000L && ev.AtMs - lastPhaseAtMs >= 5_000L)
            {
                phaseIndex++;
                lastPhaseAtMs = ev.AtMs;
                phases.Add(new PhaseTransitionMarker(phaseIndex, $"P{phaseIndex}", ev.AtMs));
            }

            targetableByBoss[ev.SourceActorId] = nowTargetable;
        }

        return phases;
    }

    private static string? NormalizeNonUnknownKey(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return null;
        var trimmed = raw.Trim();
        return string.Equals(trimmed, "unknown", StringComparison.OrdinalIgnoreCase)
            ? null
            : trimmed;
    }

    private static IReadOnlyDictionary<uint, string> LoadDutyKeyByTerritoryId()
    {
        var map = new Dictionary<uint, string>();
        try
        {
            var packRoot = ReplayActionGeometryFactory.ResolveDutiesDirectory();
            if (string.IsNullOrWhiteSpace(packRoot))
                return map;

            if (!ContentPackPathPolicy.TryResolveWithinRoot(packRoot, "global/duties/manifest.json",
                    out var manifestPath, out _, out _) || !File.Exists(manifestPath))
                return map;

            using var stream = File.OpenRead(manifestPath);
            using var doc = JsonDocument.Parse(stream);
            if (!doc.RootElement.TryGetProperty("entries", out var entries) || entries.ValueKind != JsonValueKind.Array)
                return map;

            foreach (var entry in entries.EnumerateArray())
            {
                if (!entry.TryGetProperty("territoryId", out var terrEl) || !terrEl.TryGetUInt32(out var terrId) || terrId == 0u)
                    continue;
                if (!entry.TryGetProperty("dutyKey", out var keyEl) || keyEl.ValueKind != JsonValueKind.String)
                    continue;

                var key = keyEl.GetString()?.Trim();
                if (!string.IsNullOrWhiteSpace(key))
                    map.TryAdd(terrId, key);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // 离线缺省目录或临时沙箱中无官方包时安全退化为空映射。
        }

        return map;
    }
}
