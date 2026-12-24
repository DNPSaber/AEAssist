using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace AEAssist4.DutyFlow;

/// <summary>录制数据转流程的生成选项。</summary>
public sealed class DutyFlowRecordingImportOptions
{
    public DutyEntryMode? EntryMode { get; set; }
    public float RouteStepYalms { get; set; } = 8f;
    public float TeleportDistanceYalms { get; set; } = 12f;

    /// <summary>生成路线 PullAnchor 的清怪半径，默认与录制器直接保存的路点一致。</summary>
    public float RouteClearRadiusYalms { get; set; } = 18f;

    /// <summary>
    /// 生成路线时相邻节点 Position 的最大水平距离（雅尔姆），默认 80。
    /// 长走廊会切成多个 PullAnchor，避免超过校验器的相邻节点距离上限。
    /// </summary>
    public float MaxRouteSegmentYalms { get; set; } = 80f;

    /// <summary>导入后自动生成步骤可读名称时使用的语言（默认简体中文）。</summary>
    public DutyFlowLabelLanguage LabelLanguage { get; set; } = DutyFlowLabelLanguage.Zh;
}

/// <summary>录制数据转流程的生成报告。</summary>
public sealed class DutyFlowRecordingImportReport
{
    public int Samples { get; internal set; }
    public int RouteNodes { get; internal set; }
    public int RouteWaypoints { get; internal set; }
    public int Interactables { get; internal set; }
    public int Transitions { get; internal set; }
    public int BossNodes { get; internal set; }

    /// <summary>录制到的首领候选数量（按 DataId 去重）；只提示，不自动生成 BossArena。</summary>
    public int BossCandidates { get; internal set; }
    public int ManualMarks { get; internal set; }
    public int BossArenaManualRequired { get; internal set; }
    public int EmittedNodes { get; internal set; }
    public List<string> Warnings { get; } = [];
    public DutyFlowValidationResult Validation { get; internal set; } = null!;
}

/// <summary>录制数据转流程的结果。</summary>
public readonly record struct DutyFlowRecordingImportResult(
    DutyFlowDocument Document, DutyFlowRecordingImportReport Report);

/// <summary>把原始录制数据转换为可编辑的 DutyFlow 草稿。</summary>
public sealed class DutyFlowRecordingImporter
{
    public DutyFlowRecordingImportResult Import(string json, DutyFlowRecordingImportOptions? options = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(json);
        DutyFlowRecordingDocument? recording;
        try
        {
            recording = JsonSerializer.Deserialize(json, DutyFlowJsonContext.Default.DutyFlowRecordingDocument);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"Invalid recording JSON: {ex.Message}", ex);
        }

        return Import(recording ?? throw new InvalidDataException("Recording is null."), options);
    }

    public DutyFlowRecordingImportResult Import(DutyFlowRecordingDocument recording,
        DutyFlowRecordingImportOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(recording);
        if (recording.SchemaVersion != DutyFlowRecordingDocument.CurrentSchemaVersion)
            throw new InvalidDataException($"Unsupported recording SchemaVersion {recording.SchemaVersion}.");
        if (recording.TerritoryId == 0)
            throw new InvalidDataException("Recording TerritoryId must be positive.");
        if (recording.Samples is not { Count: > 0 })
            throw new InvalidDataException("Recording contains no samples.");
        if (recording.Samples.Any(s => s is null) || recording.Events is null || recording.Events.Any(e => e is null))
            throw new InvalidDataException("Recording contains a null sample or event list entry.");

        options ??= new();
        if (!float.IsFinite(options.RouteStepYalms) || options.RouteStepYalms <= 0 ||
            !float.IsFinite(options.TeleportDistanceYalms) || options.TeleportDistanceYalms <= 0 ||
            !float.IsFinite(options.RouteClearRadiusYalms) || options.RouteClearRadiusYalms <= 0 ||
            !float.IsFinite(options.MaxRouteSegmentYalms) || options.MaxRouteSegmentYalms < 1f ||
            options.MaxRouteSegmentYalms > 120f)
            throw new ArgumentException(
                "Route step, teleport distance and clear radius must be finite and positive; max route segment must be in [1, 120].",
                nameof(options));

        var mode = options.EntryMode;
        var document = new DutyFlowDocument
        {
            TerritoryId = recording.TerritoryId,
            ContentFinderConditionId = recording.ContentFinderConditionId,
            DutyKey = recording.DutyKey,
            DisplayName = recording.DisplayName,
            MinLevel = recording.MinLevel,
            PartySize = recording.PartySize,
            SupportsTrust = mode is null ? recording.SupportsTrust : mode == DutyEntryMode.Trust,
            SupportsDutySupport = mode is null ? recording.SupportsDutySupport : mode == DutyEntryMode.DutySupport,
            SupportsDutyFinder = mode is null ? recording.SupportsDutyFinder : true
        };
        var report = new DutyFlowRecordingImportReport { Samples = recording.Samples.Count };
        var bosses = new HashSet<uint>();
        var bossCandidates = new HashSet<uint>();
        var route = new List<DutyFlowVector3>();
        DutyFlowVector3? lastTarget = null;
        DutyFlowRecordingSample? previous = null;
        var samples = recording.Samples.OrderBy(s => s.ElapsedMs).ToArray();
        var index = 0;

        // 同一帧内录制器先 UpdateFrame 落采样，再记录交互/手动标记事件，因此同毫秒采样先进入路线；
        // 转场事件则在落点所在帧记录，需先于同毫秒采样与其他同毫秒事件处理，防止非转场事件先吞掉落点采样。
        var events = recording.Events
            .OrderBy(e => e.ElapsedMs)
            .ThenBy(e => e.Kind == DutyFlowRecordingEventKind.Transition ? 0 : 1)
            .ToArray();
        for (var ei = 0; ei < events.Length; ei++)
        {
            var evt = events[ei];
            var strict = evt.Kind == DutyFlowRecordingEventKind.Transition;
            while (index < samples.Length &&
                   (strict ? samples[index].ElapsedMs < evt.ElapsedMs : samples[index].ElapsedMs <= evt.ElapsedMs))
                AppendSample(samples[index++]);

            // 首领生命周期事件只作为候选；普通拉怪、灭团或重置不得自动生成 BossArena。
            if (evt.Kind is DutyFlowRecordingEventKind.BossEngaged or DutyFlowRecordingEventKind.BossDefeated)
            {
                if (evt.DataId == 0 || bossCandidates.Add(evt.DataId))
                {
                    report.BossCandidates++;
                    report.Warnings.Add(
                        $"boss candidate {evt.DataId} ({evt.Kind}) at {Format(evt.Position)}: " +
                        "not converted; mark BossArena manually or configure it in Studio.");
                }
                continue;
            }

            FlushRoute();
            var kind = evt.Kind switch
            {
                DutyFlowRecordingEventKind.InteractObject when evt.InteractableKind == DutyInteractableKind.Shortcut
                    => DutyFlowNodeKind.Shortcut,
                DutyFlowRecordingEventKind.InteractObject => DutyFlowNodeKind.Interactable,
                DutyFlowRecordingEventKind.ManualMark => evt.NodeKind ?? DutyFlowNodeKind.PullAnchor,
                DutyFlowRecordingEventKind.Transition when evt.NodeKind == DutyFlowNodeKind.Shortcut
                    => DutyFlowNodeKind.Shortcut,
                DutyFlowRecordingEventKind.Transition => DutyFlowNodeKind.Transition,
                _ => throw new InvalidDataException($"Unknown recording event kind {evt.Kind}.")
            };
            if (kind == DutyFlowNodeKind.Script)
            {
                report.Warnings.Add(
                    $"manual mark Script at {Format(evt.Position)} skipped: Script nodes require explicit scriptKey/scriptStep.");
                continue;
            }
            if (kind == DutyFlowNodeKind.BossArena && evt.DataId != 0 && !bosses.Add(evt.DataId))
                continue;
            if (evt.Kind == DutyFlowRecordingEventKind.ManualMark)
                report.ManualMarks++;

            var isWarpEvent = kind is DutyFlowNodeKind.Transition or DutyFlowNodeKind.Shortcut
                || (kind == DutyFlowNodeKind.Interactable
                    && evt.InteractableKind is DutyInteractableKind.Portal or DutyInteractableKind.Lift);
            if (!isWarpEvent && lastTarget is { } prevTarget)
                BridgeGap(prevTarget, evt.Position);

            var node = new DutyFlowNode
            {
                Id = $"record-event-{document.Nodes.Count + 1}",
                Kind = kind,
                Position = evt.Position,
                Label = evt.Label,
                DataId = evt.DataId,
                RequiresYesNo = evt.RequiresYesNo,
                InteractableKind = evt.InteractableKind ?? DutyInteractableKind.Generic
            };
            switch (kind)
            {
                case DutyFlowNodeKind.PullAnchor:
                    node.ToleranceYalms = 2.5f;
                    node.ClearRadiusYalms = options.RouteClearRadiusYalms;
                    report.RouteNodes++;
                    break;
                case DutyFlowNodeKind.BossArena:
                    node.PrimaryBossDataId = evt.DataId;
                    node.WaitForParty = true;
                    node.ArenaBounds = null;
                    report.BossNodes++;
                    report.BossArenaManualRequired++;
                    report.Warnings.Add($"{node.Id}: configure boss arena bounds manually in Studio.");
                    break;
                case DutyFlowNodeKind.Wait:
                    node.WaitCondition = DutyFlowWaitCondition.OutOfCombat;
                    node.WaitTimeoutSec = 10f;
                    break;
                case DutyFlowNodeKind.Interactable:
                    report.Interactables++;
                    break;
                case DutyFlowNodeKind.Transition:
                case DutyFlowNodeKind.Shortcut:
                    long? nextEventMs = null;
                    for (var j = ei + 1; j < events.Length; j++)
                    {
                        if (events[j].Kind is not (DutyFlowRecordingEventKind.BossEngaged or DutyFlowRecordingEventKind.BossDefeated))
                        {
                            nextEventMs = events[j].ElapsedMs;
                            break;
                        }
                    }
                    var landing = FindLanding(evt, nextEventMs);
                    node.ExpectedDestination = evt.Destination ?? (landing >= 0 ? samples[landing].Position : null);
                    if (node.ExpectedDestination is null)
                        report.Warnings.Add($"{node.Id}: transition has no destination or landing sample.");
                    // 仍停留在起点的采样会再生成一段路线并产生重复转场，直接跳到落点采样。
                    if (landing >= 0)
                        index = landing;
                    previous = null;
                    report.Transitions++;
                    break;
            }
            document.Nodes.Add(node);
            lastTarget = kind is DutyFlowNodeKind.Transition or DutyFlowNodeKind.Shortcut
                ? node.ExpectedDestination
                : node.Position;
        }
        while (index < samples.Length)
            AppendSample(samples[index++]);
        FlushRoute();
        DutyFlowNodeLabeler.ApplyAutoLabels(document, overwriteExisting: false, options.LabelLanguage);
        report.EmittedNodes = document.Nodes.Count;
        report.Validation = DutyFlowValidator.Validate(document);
        return new(document, report);

        int FindLanding(DutyFlowRecordingEvent evt, long? nextEventMs)
        {
            const long TransitionSearchWindowMs = 30_000;
            var originTerritory = evt.TerritoryId != 0 ? evt.TerritoryId : previous?.TerritoryId ?? 0;
            for (var i = index; i < samples.Length; i++)
            {
                var sample = samples[i];
                if (nextEventMs is { } limitMs && sample.ElapsedMs > limitMs)
                    return -1;
                if (evt.Destination is null && sample.ElapsedMs - evt.ElapsedMs > TransitionSearchWindowMs)
                    return -1;
                if (evt.Destination is { } dest && Distance3D(dest, sample.Position) <= 2f)
                    return i;
                if ((evt.DestinationTerritoryId != 0 && sample.TerritoryId == evt.DestinationTerritoryId && sample.TerritoryId != originTerritory) ||
                    (originTerritory != 0 && sample.TerritoryId != 0 && sample.TerritoryId != originTerritory) ||
                    Distance3D(evt.Position, sample.Position) >= options.TeleportDistanceYalms)
                    return i;
            }
            return -1;
        }

        void AppendSample(DutyFlowRecordingSample sample)
        {
            // 小怪或首领战中的走位不可重放；脱战后从下一条非战斗采样重新开始路线。
            if (sample.InCombat)
            {
                FlushRoute();
                previous = null;
                return;
            }

            if (previous is not null &&
                ((previous.TerritoryId != 0 && sample.TerritoryId != 0 && previous.TerritoryId != sample.TerritoryId) ||
                 Distance3D(previous.Position, sample.Position) >= options.TeleportDistanceYalms))
            {
                FlushRoute();
                document.Nodes.Add(new DutyFlowNode
                {
                    Id = $"record-jump-{document.Nodes.Count + 1}",
                    Kind = DutyFlowNodeKind.Transition,
                    Position = previous.Position,
                    ExpectedDestination = sample.Position
                });
                report.Transitions++;
                lastTarget = sample.Position;
            }
            previous = sample;
            if (route.Count == 0 || !route[^1].Equals(sample.Position))
                route.Add(sample.Position);
        }

        void FlushRoute()
        {
            if (route.Count == 0)
                return;

            // 按相邻节点 Position 的水平距离切段：每段末点作为节点 Position，段内点作为 Waypoints。
            var maxSegment = options.MaxRouteSegmentYalms;
            var segmentStart = lastTarget ?? route[0];
            var segment = new List<DutyFlowVector3>();
            foreach (var point in route)
            {
                if (Distance(segmentStart, point) > maxSegment)
                {
                    if (segment.Count > 0)
                    {
                        if (EmitSegment(segmentStart, segment))
                            segmentStart = segment[^1];
                        segment.Clear();
                    }

                    // 单个采样间隔就超过上限（例如战斗窗口后的断点）时，沿直线插入中间节点。
                    segmentStart = BridgeGap(segmentStart, point);
                }
                segment.Add(point);
            }
            if (segment.Count > 0)
                EmitSegment(segmentStart, segment);
            route.Clear();
        }

        DutyFlowVector3 BridgeGap(DutyFlowVector3 start, DutyFlowVector3 destination)
        {
            var maxSegment = options.MaxRouteSegmentYalms;
            var gap = Distance(start, destination);
            if (!float.IsFinite(gap) || gap <= maxSegment)
                return start;

            const int MaxBridgeSegments = 10_000;
            var rawParts = Math.Ceiling((double)gap / maxSegment);
            var parts = rawParts >= MaxBridgeSegments ? MaxBridgeSegments : (int)rawParts;
            var origin = start;
            for (var k = 1; k < parts; k++)
            {
                var mid = Lerp(origin, destination, (float)k / parts);
                if (EmitSegment(start, [mid]))
                    start = mid;
            }
            return start;
        }

        bool EmitSegment(DutyFlowVector3 start, List<DutyFlowVector3> segment)
        {
            var end = segment[^1];
            if (!end.IsFinite)
                return false;

            var waypoints = new List<DutyFlowVector3>();
            var anchor = start;
            var dedupThreshold = MathF.Min(1f, options.MaxRouteSegmentYalms * 0.5f);
            for (var i = 0; i < segment.Count - 1; i++)
            {
                if (!segment[i].IsFinite || Distance3D(anchor, segment[i]) < options.RouteStepYalms)
                    continue;
                anchor = segment[i];
                waypoints.Add(anchor);
            }
            if (waypoints.Count > 0 && Distance3D(waypoints[^1], end) < dedupThreshold)
                waypoints.RemoveAt(waypoints.Count - 1);
            if (waypoints.Count == 0 && lastTarget is { } target && Distance3D(target, end) < dedupThreshold)
                return false;

            document.Nodes.Add(new DutyFlowNode
            {
                Id = $"record-route-{++report.RouteNodes}",
                Kind = DutyFlowNodeKind.PullAnchor,
                Position = end,
                Waypoints = [.. waypoints],
                ToleranceYalms = 2.5f,
                ClearRadiusYalms = options.RouteClearRadiusYalms
            });
            report.RouteWaypoints += waypoints.Count;
            lastTarget = end;
            return true;
        }
    }

    private static string Format(DutyFlowVector3 p) =>
        FormattableString.Invariant($"({p.X:0.##}, {p.Y:0.##}, {p.Z:0.##})");

    private static DutyFlowVector3 Lerp(DutyFlowVector3 a, DutyFlowVector3 b, float t) =>
        new(a.X + ((b.X - a.X) * t), a.Y + ((b.Y - a.Y) * t), a.Z + ((b.Z - a.Z) * t));

    /// <summary>3D 距离：用于跨区/瞬移判断、路线抽稀与转场落点查找，与录制器原生判断一致。</summary>
    private static float Distance3D(DutyFlowVector3 a, DutyFlowVector3 b)
    {
        var dx = a.X - b.X;
        var dy = a.Y - b.Y;
        var dz = a.Z - b.Z;
        return MathF.Sqrt((dx * dx) + (dy * dy) + (dz * dz));
    }

    /// <summary>水平距离：用于最大分段与去重，与校验器相邻节点限制保持一致。</summary>
    private static float Distance(DutyFlowVector3 a, DutyFlowVector3 b)
    {
        var dx = a.X - b.X;
        var dz = a.Z - b.Z;
        return MathF.Sqrt(dx * dx + dz * dz);
    }
}
