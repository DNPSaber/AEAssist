using System.Globalization;
using System.Numerics;
using AEAssist4.Config;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Localization;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Windows;
using AEAssist4.ImGuiEx.Safety;
using AEAssist4.Movement;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Plugin.Services;

namespace AEAssist4.DutyFlow;

/// <summary>
/// 副本内 3D 路点调试可视化叠加层（受 <see cref="DutyFlowSettings.ShowWaypoints3D"/> 控制，默认关闭零开销）。
/// 在 ImGui 背景绘制层以真实 3D 世界坐标绘制流程节点链与子路点、Navex 实时 3D 寻路折线以及战斗走位/拴绳锚点，
/// 线段统一经 <see cref="WorldProjection.TryProjectSegment"/> 做齐次裁剪空间近平面裁剪，零鼠标拦截、零堆分配。
/// </summary>
[Service(typeof(IUiOverlayRenderer))]
public sealed partial class DutyFlowWaypointOverlayRenderer : IUiOverlayRenderer
{
    /// <summary>非当前节点的水平渲染裁剪距离上限（yalms）。</summary>
    internal const float MaxRenderHorizontalDistanceYalms = 120f;

    /// <summary>非当前节点的高度差渲染裁剪上限（yalms）。</summary>
    internal const float MaxRenderHeightDeltaYalms = 25f;

    /// <summary>节点与玩家高度差超过该值时在标签上追加 dY 提示（yalms）。</summary>
    internal const float CrossFloorBadgeThresholdYalms = 5f;

    /// <summary>单帧最多绘制的 3D 文字标签数量上限。</summary>
    internal const int MaxLabelsPerFrame = 24;

    private const float GroundLiftY = 0.08f;
    private const float ActiveBeaconHeightY = 1.4f;
    private const int MaxNavexWaypoints = 128;
    private const int RingSegments = 24;
    private const int MaxNavexCornerLabels = 6;
    private const int LabelBufferLength = 96;

    private readonly Configuration _configuration;
    private readonly ILocalization? _localization;
    private readonly DutyFlowService _service;
    private readonly IMemApiDuty _duty;
    private readonly IObjectTable? _objectTable;
    private readonly IMemApiWorldProjection? _worldProjection;
    private readonly MacroNavexController? _navex;
    private readonly CombatPositioningController? _combatPositioning;

    /// <summary>构造 3D 路点调试可视化渲染器。</summary>
    public DutyFlowWaypointOverlayRenderer(
        Configuration configuration,
        DutyFlowService service,
        IMemApiDuty duty,
        IObjectTable? objectTable = null,
        IMemApiWorldProjection? worldProjection = null,
        MacroNavexController? navex = null,
        CombatPositioningController? combatPositioning = null,
        ILocalization? localization = null)
    {
        _configuration = configuration;
        _localization = localization;
        _service = service;
        _duty = duty;
        _objectTable = objectTable;
        _worldProjection = worldProjection;
        _navex = navex;
        _combatPositioning = combatPositioning;
    }

    /// <inheritdoc />
    public void Draw()
    {
        var editor = _service.WaypointEditor;
        if (editor is null)
            _lastEditor = null;
        if (!_configuration.DutyFlow.ShowWaypoints3D && editor is null)
            return;

        if (_configuration.ShouldDisableInPvp(_duty.IsPvP()))
            return;

        var inDuty = _duty.IsBoundByDuty();
        if (editor is not null)
        {
            if (!_service.TryGetEditorPlayer(out var territory, out var position) || editor.Document.TerritoryId != territory)
                return;
            DrawEditorToolbar(editor, position);
            if (_service.WaypointEditor is null)
                return;
        }
        else if (!inDuty && !_service.IsRecording)
            return;

        if (_worldProjection is null || !_worldProjection.TryGetProjection(out var projection))
            return;

        var viewport = ImGui.GetMainViewport();
        var drawList = ImGui.GetBackgroundDrawList(viewport);
        if (drawList.IsNull)
            return;

        var scale = ImGuiHelpers.GlobalScale;
        var origin = viewport.Pos;
        var playerPos = _objectTable?.LocalPlayer is { } localPlayer
            ? localPlayer.Position
            : _service.LastPlayerPosition;
        var hasPlayerPos = IsFinite(playerPos);
        var territoryId = _duty.GetCurrentTerritoryId();

        var cycleSnap = _service.GetDebugSnapshot();
        var flow = cycleSnap.FlowSnapshot;
        var activeNodeIndex = flow.TotalNodes > 0 && flow.State != DutyFlowState.Idle
            ? flow.NodeIndex
            : -1;
        IReadOnlyList<DutyFlowNode> nodes;
        var isRecordingDraft = false;
        var activeWaypoint = flow.WaypointIndex;
        if (editor is not null)
        {
            nodes = editor.Document.Nodes;
            activeNodeIndex = editor.SelectedIndex;
            activeWaypoint = editor.WaypointIndex;
        }
        else
        {
            _service.TryGetVisualNodes(territoryId, out nodes, out isRecordingDraft);
            if (isRecordingDraft)
                activeNodeIndex = -1;
        }
        var hasVisualNodes = nodes.Count > 0;

        Span<Vector3> navWaypoints = stackalloc Vector3[MaxNavexWaypoints];
        var navIndex = 0;
        var navCount = _navex is not null ? _navex.CopyWaypoints(navWaypoints, out navIndex) : 0;

        // 几何层先画，文字标签按优先级后画以保证活跃目标与导航信息不被远处节点挤占配额。
        if (hasVisualNodes)
            DrawFlowGeometry(drawList, origin, scale, in projection, nodes, playerPos, hasPlayerPos, activeNodeIndex, activeWaypoint, isRecordingDraft);

        if (editor?.SelectedNode is not null)
            DrawEditorSelection(drawList, origin, scale, in projection, editor, playerPos);

        var combatAnchor = _service.LatestCombatAnchor;
        DrawCombatAnchorGeometry(drawList, origin, scale, in projection, in combatAnchor);

        if (_navex is not null)
            DrawNavexGeometry(drawList, origin, scale, in projection, _navex, navWaypoints[..navCount], navIndex, playerPos, hasPlayerPos);

        var hasCombatPos = _combatPositioning is not null;
        var cpDiag = hasCombatPos ? _combatPositioning!.LastDiagnostics : CombatPositioningDiagnostics.None;
        if (hasCombatPos)
            DrawCombatPositioningGeometry(drawList, origin, scale, in projection, in cpDiag, playerPos, hasPlayerPos);

        var labelsDrawn = 0;
        Span<char> labelBuf = stackalloc char[LabelBufferLength];

        // 优先级 1：当前活跃流程节点与活跃子路点。
        if (hasVisualNodes && !isRecordingDraft && (uint)activeNodeIndex < (uint)nodes.Count)
        {
            DrawActiveNodeLabels(
                drawList,
                origin,
                scale,
                in projection,
                nodes[activeNodeIndex],
                activeNodeIndex,
                activeWaypoint,
                editor is null ? flow.StuckSnapshot.Stage : default,
                playerPos,
                hasPlayerPos,
                labelBuf,
                ref labelsDrawn);
        }

        // 优先级 2：Navex 实时当前路点距离、目标/失败/降级状态与近处拐点编号。
        if (_navex is not null)
        {
            DrawNavexLabels(
                drawList,
                origin,
                scale,
                in projection,
                _navex,
                navWaypoints[..navCount],
                navIndex,
                playerPos,
                hasPlayerPos,
                labelBuf,
                ref labelsDrawn);
        }

        // 优先级 3：战斗走位目标与拴绳锚点。
        if (hasCombatPos && cpDiag.IsActive && IsFinite(cpDiag.Destination3D))
        {
            var cpLen = FormatCombatPositioningLabel(labelBuf, cpDiag.Reason, cpDiag.PreferNavex);
            if (cpLen > 0)
            {
                var cpTint = cpDiag.PreferNavex ? UiColors.Highlight : UiColors.Warning;
                TryDrawTag(
                    drawList,
                    origin,
                    scale,
                    in projection,
                    LiftGround(cpDiag.Destination3D, 0.35f),
                    new Vector2(0f, -14f * scale),
                    labelBuf[..cpLen],
                    ImGui.GetColorU32(cpTint),
                    ImGui.GetColorU32(cpTint with { W = 0.78f }),
                    ref labelsDrawn);
            }
        }

        if (combatAnchor.IsActive && IsFinite(combatAnchor.AnchorPosition))
        {
            TryDrawTag(
                drawList,
                origin,
                scale,
                in projection,
                LiftGround(combatAnchor.AnchorPosition, 0.25f),
                new Vector2(0f, 10f * scale),
                "ANCHOR",
                ImGui.GetColorU32(UiColors.PositionalAttackRange),
                ImGui.GetColorU32(UiColors.PositionalAttackRange with { W = 0.70f }),
                ref labelsDrawn);
        }

        // 优先级 4：其余待执行/已完成流程节点与录制草稿标签。
        if (hasVisualNodes)
        {
            DrawRemainingNodeLabels(
                drawList,
                origin,
                scale,
                in projection,
                nodes,
                playerPos,
                hasPlayerPos,
                activeNodeIndex,
                isRecordingDraft,
                labelBuf,
                ref labelsDrawn);
        }
    }

    /// <summary>判定节点是否处于当前渲染范围（活跃节点、其前后邻接节点及录制草稿始终豁免裁剪）。</summary>
    internal static bool ShouldRenderNode(
        Vector3 playerPos,
        Vector3 nodePos,
        int nodeIndex,
        int activeNodeIndex,
        bool isRecordingDraft)
    {
        if (!IsFinite(nodePos))
            return false;

        if (isRecordingDraft)
            return true;

        if (activeNodeIndex >= 0 && Math.Abs(nodeIndex - activeNodeIndex) <= 1)
            return true;

        if (!IsFinite(playerPos))
            return true;

        if (MathF.Abs(nodePos.Y - playerPos.Y) > MaxRenderHeightDeltaYalms)
            return false;

        var dx = nodePos.X - playerPos.X;
        var dz = nodePos.Z - playerPos.Z;
        return (dx * dx) + (dz * dz) <= MaxRenderHorizontalDistanceYalms * MaxRenderHorizontalDistanceYalms;
    }

    /// <summary>返回节点类别对应的单字母 ASCII 徽章，保证状态区分不仅依赖颜色。</summary>
    internal static char GetNodeKindBadge(DutyFlowNodeKind kind) => kind switch
    {
        DutyFlowNodeKind.PullAnchor => 'P',
        DutyFlowNodeKind.Interactable => 'I',
        DutyFlowNodeKind.BossArena => 'B',
        DutyFlowNodeKind.Shortcut => 'S',
        DutyFlowNodeKind.Transition => 'T',
        DutyFlowNodeKind.Wait => 'W',
        DutyFlowNodeKind.Script => 'C',
        _ => '?'
    };

    /// <summary>解析流程节点的下一跳下标（优先按 <see cref="DutyFlowNode.NextNodeId"/> 匹配，否则顺序递增）。</summary>
    internal static int ResolveNextNodeIndex(IReadOnlyList<DutyFlowNode> nodes, int index)
    {
        if ((uint)index >= (uint)nodes.Count)
            return -1;

        var nextId = nodes[index].NextNodeId;
        if (!string.IsNullOrEmpty(nextId))
        {
            for (var i = 0; i < nodes.Count; i++)
            {
                if (string.Equals(nodes[i].Id, nextId, StringComparison.Ordinal))
                    return i;
            }

            return -1;
        }

        return index + 1 < nodes.Count ? index + 1 : -1;
    }

    /// <summary>零分配格式化 3D 流程节点 ASCII 标签。</summary>
    internal static int FormatNodeLabel(
        Span<char> buffer,
        int nodeIndex,
        string? nodeId,
        DutyFlowNodeKind kind,
        bool isActive,
        bool isCompleted,
        bool isRecordingDraft,
        float deltaY,
        StuckRecoveryStage stuckStage,
        uint dataId = 0u)
    {
        var pos = 0;
        if (isRecordingDraft)
        {
            Append(buffer, ref pos, "[REC #");
            AppendInt(buffer, ref pos, nodeIndex);
            Append(buffer, ref pos, "] ");
            AppendTruncated(buffer, ref pos, string.IsNullOrEmpty(nodeId) ? "-" : nodeId, 24);
            return pos;
        }

        if (isCompleted && !isActive)
        {
            Append(buffer, ref pos, "#");
            AppendInt(buffer, ref pos, nodeIndex);
            return pos;
        }

        if (isActive)
        {
            Append(buffer, ref pos, "[#");
            AppendInt(buffer, ref pos, nodeIndex);
            Append(buffer, ref pos, "] ");
        }
        else
        {
            Append(buffer, ref pos, "#");
            AppendInt(buffer, ref pos, nodeIndex);
            Append(buffer, ref pos, " ");
        }

        AppendTruncated(buffer, ref pos, string.IsNullOrEmpty(nodeId) ? "-" : nodeId, 24);
        Append(buffer, ref pos, " (");
        AppendChar(buffer, ref pos, GetNodeKindBadge(kind));
        Append(buffer, ref pos, ")");

        if (kind == DutyFlowNodeKind.Interactable && dataId != 0u)
        {
            Append(buffer, ref pos, " [");
            AppendUInt(buffer, ref pos, dataId);
            Append(buffer, ref pos, "]");
        }

        if (isActive && float.IsFinite(deltaY) && MathF.Abs(deltaY) > CrossFloorBadgeThresholdYalms)
        {
            Append(buffer, ref pos, " dY");
            if (deltaY >= 0f)
                AppendChar(buffer, ref pos, '+');
            AppendFloat1(buffer, ref pos, deltaY);
        }

        if (isActive && stuckStage != StuckRecoveryStage.Normal)
        {
            Append(buffer, ref pos, " STUCK:");
            Append(buffer, ref pos, FormatStuckStageName(stuckStage));
        }

        return pos;
    }

    /// <summary>零分配格式化导航距离文本（例如 <c>12.4y</c>）。</summary>
    internal static int FormatNavDistanceLabel(Span<char> buffer, float distanceYalms)
    {
        if (!float.IsFinite(distanceYalms) || distanceYalms < 0f)
            return 0;

        var pos = 0;
        AppendFloat1(buffer, ref pos, distanceYalms);
        AppendChar(buffer, ref pos, 'y');
        return pos;
    }

    /// <summary>零分配格式化寻路失败标签（例如 <c>NAV FAIL (-1)</c>）。</summary>
    internal static int FormatNavFailLabel(Span<char> buffer, int pathStatus)
    {
        var pos = 0;
        Append(buffer, ref pos, "NAV FAIL (");
        AppendInt(buffer, ref pos, pathStatus);
        AppendChar(buffer, ref pos, ')');
        return pos;
    }

    /// <summary>零分配格式化战斗走位目标标签（例如 <c>CP:MeleeRange (DIRECT)</c>）。</summary>
    internal static int FormatCombatPositioningLabel(Span<char> buffer, string? reason, bool preferNavex)
    {
        var pos = 0;
        Append(buffer, ref pos, "CP:");
        AppendTruncated(buffer, ref pos, string.IsNullOrWhiteSpace(reason) ? "Move" : reason, 20);
        Append(buffer, ref pos, preferNavex ? " (NAVEX)" : " (DIRECT)");
        return pos;
    }

    /// <summary>零分配格式化子路点标签（例如 <c>w0</c>）。</summary>
    internal static int FormatSubWaypointLabel(Span<char> buffer, int waypointIndex)
    {
        var pos = 0;
        AppendChar(buffer, ref pos, 'w');
        AppendInt(buffer, ref pos, waypointIndex);
        return pos;
    }

    /// <summary>零分配格式化跨层传送标签（例如 <c>WARP dY-812.0</c>）。</summary>
    internal static int FormatCrossFloorWarpLabel(Span<char> buffer, float deltaY)
    {
        var pos = 0;
        Append(buffer, ref pos, "WARP dY");
        if (deltaY >= 0f)
            AppendChar(buffer, ref pos, '+');
        AppendFloat1(buffer, ref pos, deltaY);
        return pos;
    }

    private static void DrawFlowGeometry(
        ImDrawListPtr drawList,
        Vector2 origin,
        float scale,
        in WorldProjection projection,
        IReadOnlyList<DutyFlowNode> nodes,
        Vector3 playerPos,
        bool hasPlayerPos,
        int activeNodeIndex,
        int activeWaypointIndex,
        bool isRecordingDraft)
    {
        var accent = UiColors.Accent();
        var completedLineCol = ImGui.GetColorU32(UiColors.IslandGrip with { W = 0.35f });
        var activeLineCol = ImGui.GetColorU32(accent with { W = 0.85f });
        var upcomingLineCol = ImGui.GetColorU32(UiColors.Info with { W = 0.50f });
        var draftLineCol = ImGui.GetColorU32(UiColors.Highlight with { W = 0.78f });
        var subWpIdleCol = ImGui.GetColorU32(UiColors.Info with { W = 0.72f });
        var subWpActiveCol = ImGui.GetColorU32(UiColors.Warning with { W = 0.95f });
        var warpLineCol = ImGui.GetColorU32(UiColors.PositionalAttackRange with { W = 0.72f });
        var arenaCol = ImGui.GetColorU32(UiColors.IslandBorder with { W = 0.65f });

        var effectivePlayerPos = hasPlayerPos ? playerPos : new Vector3(float.NaN);

        for (var i = 0; i < nodes.Count; i++)
        {
            var node = nodes[i];
            var nodePos = node.Position.ToVector3();
            var visible = ShouldRenderNode(effectivePlayerPos, nodePos, i, activeNodeIndex, isRecordingDraft);
            if (!visible)
                continue;

            var isCompleted = !isRecordingDraft && activeNodeIndex >= 0 && i < activeNodeIndex;
            var isActive = !isRecordingDraft && i == activeNodeIndex;
            var liftedPos = LiftGround(nodePos);

            // 1. 绘制当前节点内部的沿途子路点链（waypoints[] -> node.Position）。
            var subWps = node.Waypoints;
            if (subWps.Count > 0)
            {
                var subLineCol = isActive ? activeLineCol : isCompleted ? completedLineCol : upcomingLineCol;
                var prevSub = LiftGround(subWps[0].ToVector3());
                for (var w = 0; w < subWps.Count; w++)
                {
                    var wpPos = LiftGround(subWps[w].ToVector3());
                    if (!IsFinite(wpPos))
                        continue;

                    if (w > 0 && IsFinite(prevSub))
                        DrawWorldSegment3D(drawList, origin, in projection, prevSub, wpPos, subLineCol, 1.5f * scale);

                    var isActiveWp = isActive && w == activeWaypointIndex;
                    DrawWorldPolygon3D(
                        drawList,
                        origin,
                        in projection,
                        wpPos,
                        isActiveWp ? 0.55f : 0.38f,
                        sides: 4,
                        rotationRad: 0f,
                        isActiveWp ? subWpActiveCol : (isCompleted ? completedLineCol : subWpIdleCol),
                        (isActiveWp ? 2.2f : 1.4f) * scale);
                    prevSub = wpPos;
                }

                if (IsFinite(prevSub))
                    DrawWorldSegment3D(drawList, origin, in projection, prevSub, liftedPos, subLineCol, 1.5f * scale);
            }

            // 2. 绘制节点间有向连线（跳过高度差超过同层阈值的跨楼层传送线，避免拉出数百米竖线）。
            var nextIdx = ResolveNextNodeIndex(nodes, i);
            if ((uint)nextIdx < (uint)nodes.Count)
            {
                var nextNode = nodes[nextIdx];
                var nextTarget = nextNode.Waypoints.Count > 0
                    ? nextNode.Waypoints[0].ToVector3()
                    : nextNode.Position.ToVector3();
                if (IsFinite(nextTarget) && MathF.Abs(nextTarget.Y - nodePos.Y) <= MaxRenderHeightDeltaYalms)
                {
                    var segCol = isRecordingDraft
                        ? draftLineCol
                        : (isActive || nextIdx == activeNodeIndex)
                            ? activeLineCol
                            : isCompleted
                                ? completedLineCol
                                : upcomingLineCol;
                    var segThick = (isActive || nextIdx == activeNodeIndex) ? 2.2f * scale : 1.4f * scale;
                    DrawWorldSegment3D(drawList, origin, in projection, liftedPos, LiftGround(nextTarget), segCol, segThick);
                }
            }

            // 3. 捷径/转场节点的预期落点连线（仅同楼层绘制虚线）。
            if (node.ExpectedDestination is { } expDest)
            {
                var destVec = expDest.ToVector3();
                if (IsFinite(destVec) && MathF.Abs(destVec.Y - nodePos.Y) <= MaxRenderHeightDeltaYalms)
                {
                    var liftedDest = LiftGround(destVec);
                    DrawWorldDashedSegment3D(drawList, origin, in projection, liftedPos, liftedDest, 1.2f, 0.8f, warpLineCol, 1.8f * scale);
                    DrawWorldPolygon3D(drawList, origin, in projection, liftedDest, 0.55f, sides: 4, rotationRad: 0f, warpLineCol, 1.5f * scale);
                }
            }

            // 4. Boss 场地边界外框（仅当该节点可见且配置了有界场地时绘制）。
            if (node.Kind == DutyFlowNodeKind.BossArena && node.ArenaBounds is { Shape: not DutyArenaShape.Unbounded } arenaBounds)
                DrawBossArenaBounds3D(drawList, origin, in projection, arenaBounds, arenaCol, 1.4f * scale);

            // 5. 节点本身几何标记（按状态与类别区分形状 + 颜色）。
            DrawNodeMarkerGeometry(drawList, origin, scale, in projection, node, liftedPos, isActive, isCompleted, isRecordingDraft);
        }
    }

    private static void DrawNodeMarkerGeometry(
        ImDrawListPtr drawList,
        Vector2 origin,
        float scale,
        in WorldProjection projection,
        DutyFlowNode node,
        Vector3 liftedPos,
        bool isActive,
        bool isCompleted,
        bool isRecordingDraft)
    {
        if (isRecordingDraft)
        {
            var draftCol = ImGui.GetColorU32(UiColors.Highlight with { W = 0.92f });
            DrawWorldPolygon3D(drawList, origin, in projection, liftedPos, 0.65f, sides: 8, rotationRad: 0f, draftCol, 1.8f * scale);
            DrawWorldSegment3D(drawList, origin, in projection, liftedPos, liftedPos + new Vector3(0f, 0.9f, 0f), draftCol, 1.6f * scale);
            return;
        }

        if (isCompleted)
        {
            var mutedCol = ImGui.GetColorU32(UiColors.IslandGrip with { W = 0.48f });
            DrawWorldPolygon3D(drawList, origin, in projection, liftedPos, 0.45f, sides: 12, rotationRad: 0f, mutedCol, 1.2f * scale);
            if (projection.TryProject(liftedPos, out var sc))
                drawList.AddCircleFilled(sc + origin, 3.0f * scale, mutedCol, 8);
            return;
        }

        if (isActive)
        {
            var accent = UiColors.Accent();
            var innerCol = ImGui.GetColorU32(accent with { W = 0.96f });
            var outerCol = ImGui.GetColorU32(accent with { W = 0.52f });
            var tolRadius = float.IsFinite(node.ToleranceYalms) ? Math.Clamp(node.ToleranceYalms, 0.8f, 8.0f) : 2.5f;

            DrawWorldPolygon3D(drawList, origin, in projection, liftedPos, 0.55f, RingSegments, 0f, innerCol, 2.4f * scale);
            DrawWorldPolygon3D(drawList, origin, in projection, liftedPos, tolRadius, RingSegments, 0f, outerCol, 1.6f * scale);

            var topPos = liftedPos + new Vector3(0f, ActiveBeaconHeightY, 0f);
            DrawWorldSegment3D(drawList, origin, in projection, liftedPos, topPos, innerCol, 2.2f * scale);
            if (projection.TryProject(topPos, out var cap))
            {
                var c = cap + origin;
                var r = 6.0f * scale;
                drawList.AddTriangleFilled(
                    new Vector2(c.X, c.Y - r),
                    new Vector2(c.X + r, c.Y),
                    new Vector2(c.X - r, c.Y),
                    innerCol);
                drawList.AddTriangleFilled(
                    new Vector2(c.X, c.Y + r),
                    new Vector2(c.X - r, c.Y),
                    new Vector2(c.X + r, c.Y),
                    innerCol);
            }

            return;
        }

        // 未到达节点：按 DutyFlowNodeKind 使用不同几何形状 + 语义色。
        var (sides, rot, radius, tint) = node.Kind switch
        {
            DutyFlowNodeKind.Interactable => (4, MathF.PI * 0.25f, 0.75f, UiColors.Warning),
            DutyFlowNodeKind.BossArena => (8, MathF.PI / 8f, 0.95f, UiColors.Error),
            DutyFlowNodeKind.Shortcut => (4, 0f, 0.80f, UiColors.PositionalAttackRange),
            DutyFlowNodeKind.Transition => (4, 0f, 0.85f, UiColors.Highlight),
            DutyFlowNodeKind.Wait => (3, 0f, 0.75f, UiColors.Warning),
            DutyFlowNodeKind.Script => (6, 0f, 0.85f, UiColors.Highlight),
            _ => (16, 0f, 0.72f, UiColors.Info)
        };

        var col = ImGui.GetColorU32(tint with { W = 0.78f });
        DrawWorldPolygon3D(drawList, origin, in projection, liftedPos, radius, sides, rot, col, 1.7f * scale);
        if (node.Kind is DutyFlowNodeKind.Shortcut or DutyFlowNodeKind.Transition)
            DrawWorldPolygon3D(drawList, origin, in projection, liftedPos, radius * 0.55f, sides: 4, rotationRad: 0f, col, 1.3f * scale);
    }

    private static void DrawNavexGeometry(
        ImDrawListPtr drawList,
        Vector2 origin,
        float scale,
        in WorldProjection projection,
        MacroNavexController navex,
        ReadOnlySpan<Vector3> waypoints,
        int currentIndex,
        Vector3 playerPos,
        bool hasPlayerPos)
    {
        var passedCol = ImGui.GetColorU32(UiColors.IslandGrip with { W = 0.35f });
        var activeLegCol = ImGui.GetColorU32(UiColors.Success with { W = 0.95f });
        var remainCol = ImGui.GetColorU32(UiColors.Info with { W = 0.90f });
        var dotBgCol = ImGui.GetColorU32(UiColors.ProgressTrack with { W = 0.85f });
        var dotCol = ImGui.GetColorU32(UiColors.Info with { W = 0.95f });

        if (waypoints.Length > 0)
        {
            var clampedIdx = Math.Clamp(currentIndex, 0, waypoints.Length - 1);

            // 已走过的折线段（浅灰参考轨迹）。
            for (var i = 0; i < clampedIdx; i++)
            {
                DrawWorldSegment3D(
                    drawList,
                    origin,
                    in projection,
                    LiftGround(waypoints[i]),
                    LiftGround(waypoints[i + 1]),
                    passedCol,
                    1.5f * scale);
            }

            // 当前实时段：玩家 -> 当前目标路点（绿色高亮箭头）。
            if (hasPlayerPos)
            {
                DrawWorldArrow3D(
                    drawList,
                    origin,
                    scale,
                    in projection,
                    LiftGround(playerPos),
                    LiftGround(waypoints[clampedIdx]),
                    activeLegCol,
                    2.8f * scale);
            }

            // 剩余折线段与拐点圆点。
            for (var i = clampedIdx; i < waypoints.Length - 1; i++)
            {
                var wpA = LiftGround(waypoints[i]);
                var wpB = LiftGround(waypoints[i + 1]);
                DrawWorldSegment3D(drawList, origin, in projection, wpA, wpB, remainCol, 2.2f * scale);
                if (projection.TryProject(wpA, out var sc))
                {
                    var p = sc + origin;
                    drawList.AddCircleFilled(p, 4.5f * scale, dotBgCol, 8);
                    drawList.AddCircleFilled(p, 3.0f * scale, dotCol, 8);
                }
            }
        }

        // 终点容差双圈或降级直线提示。
        var status = navex.Status;
        if (navex.CurrentDestination is { } dest && IsFinite(dest)
            && status is MacroNavigationStatus.Moving or MacroNavigationStatus.Planning or MacroNavigationStatus.Paused or MacroNavigationStatus.DegradedStraightLine)
        {
            var liftedDest = LiftGround(dest);
            var isDegraded = status == MacroNavigationStatus.DegradedStraightLine;
            var ringTint = isDegraded || status == MacroNavigationStatus.Paused ? UiColors.Warning : UiColors.Success;
            var tol = float.IsFinite(navex.ArrivalToleranceYalms) ? Math.Clamp(navex.ArrivalToleranceYalms, 0.30f, 4.0f) : 0.50f;
            DrawWorldPolygon3D(drawList, origin, in projection, liftedDest, tol, RingSegments, 0f, ImGui.GetColorU32(ringTint with { W = 0.85f }), 2.0f * scale);
            DrawWorldPolygon3D(drawList, origin, in projection, liftedDest, tol * 0.45f, RingSegments, 0f, ImGui.GetColorU32(ringTint with { W = 0.55f }), 1.4f * scale);

            if (isDegraded && hasPlayerPos)
            {
                DrawWorldDashedSegment3D(
                    drawList,
                    origin,
                    in projection,
                    LiftGround(playerPos),
                    liftedDest,
                    1.0f,
                    0.7f,
                    ImGui.GetColorU32(UiColors.Warning with { W = 0.90f }),
                    2.2f * scale);
            }
        }

        // 寻路失败红色 X 标记。
        if (status == MacroNavigationStatus.Failed && navex.LastFailedDestination is { } failedDest && IsFinite(failedDest))
        {
            var liftedFail = LiftGround(failedDest);
            var errCol = ImGui.GetColorU32(UiColors.Error with { W = 0.95f });
            DrawWorldCross3D(drawList, origin, in projection, liftedFail, 0.90f, errCol, 2.6f * scale);
            DrawWorldPolygon3D(drawList, origin, in projection, liftedFail, 1.05f, RingSegments, 0f, ImGui.GetColorU32(UiColors.Error with { W = 0.65f }), 1.6f * scale);
        }
    }

    private static void DrawCombatAnchorGeometry(
        ImDrawListPtr drawList,
        Vector2 origin,
        float scale,
        in WorldProjection projection,
        in DutyFlowCombatAnchor anchor)
    {
        if (!anchor.IsActive || !IsFinite(anchor.AnchorPosition))
            return;

        var lifted = LiftGround(anchor.AnchorPosition);
        var col = ImGui.GetColorU32(UiColors.PositionalAttackRange with { W = 0.35f });
        var centerCol = ImGui.GetColorU32(UiColors.PositionalAttackRange with { W = 0.85f });
        if (anchor.LeashRadiusYalms > 0.25f && float.IsFinite(anchor.LeashRadiusYalms))
            DrawWorldPolygon3D(drawList, origin, in projection, lifted, Math.Min(anchor.LeashRadiusYalms, 45f), RingSegments, 0f, col, 1.5f * scale);

        if (projection.TryProject(lifted, out var sc))
            drawList.AddCircleFilled(sc + origin, 4.0f * scale, centerCol, 10);
    }

    private static void DrawCombatPositioningGeometry(
        ImDrawListPtr drawList,
        Vector2 origin,
        float scale,
        in WorldProjection projection,
        in CombatPositioningDiagnostics cp,
        Vector3 playerPos,
        bool hasPlayerPos)
    {
        if (!cp.IsActive || !IsFinite(cp.Destination3D))
            return;

        var tint = cp.PreferNavex ? UiColors.Highlight : UiColors.Warning;
        var col = ImGui.GetColorU32(tint with { W = 0.92f });
        var liftedDest = LiftGround(cp.Destination3D);
        if (hasPlayerPos)
            DrawWorldArrow3D(drawList, origin, scale, in projection, LiftGround(playerPos), liftedDest, col, 2.4f * scale);

        DrawWorldPolygon3D(drawList, origin, in projection, liftedDest, 0.65f, RingSegments, 0f, col, 1.8f * scale);
        DrawWorldCross3D(drawList, origin, in projection, liftedDest, 0.45f, col, 1.8f * scale);
    }

    private static void DrawActiveNodeLabels(
        ImDrawListPtr drawList,
        Vector2 origin,
        float scale,
        in WorldProjection projection,
        DutyFlowNode node,
        int nodeIndex,
        int activeWaypointIndex,
        StuckRecoveryStage stuckStage,
        Vector3 playerPos,
        bool hasPlayerPos,
        Span<char> labelBuf,
        ref int labelsDrawn)
    {
        var nodePos = node.Position.ToVector3();
        if (!IsFinite(nodePos))
            return;

        var deltaY = hasPlayerPos ? nodePos.Y - playerPos.Y : 0f;
        var len = FormatNodeLabel(
            labelBuf,
            nodeIndex,
            node.Id,
            node.Kind,
            isActive: true,
            isCompleted: false,
            isRecordingDraft: false,
            deltaY,
            stuckStage,
            node.DataId);
        if (len > 0)
        {
            var accent = UiColors.Accent();
            var borderTint = stuckStage != StuckRecoveryStage.Normal ? UiColors.Error : accent;
            TryDrawTag(
                drawList,
                origin,
                scale,
                in projection,
                LiftGround(nodePos, ActiveBeaconHeightY + 0.15f),
                new Vector2(0f, -12f * scale),
                labelBuf[..len],
                ImGui.GetColorU32(UiColors.IslandText),
                ImGui.GetColorU32(borderTint with { W = 0.90f }),
                ref labelsDrawn);
        }

        if ((uint)activeWaypointIndex < (uint)node.Waypoints.Count)
        {
            var wpPos = node.Waypoints[activeWaypointIndex].ToVector3();
            var wpLen = FormatSubWaypointLabel(labelBuf, activeWaypointIndex);
            if (IsFinite(wpPos) && wpLen > 0)
            {
                TryDrawTag(
                    drawList,
                    origin,
                    scale,
                    in projection,
                    LiftGround(wpPos, 0.30f),
                    new Vector2(0f, -10f * scale),
                    labelBuf[..wpLen],
                    ImGui.GetColorU32(UiColors.Warning),
                    ImGui.GetColorU32(UiColors.Warning with { W = 0.80f }),
                    ref labelsDrawn);
            }
        }
    }

    private static void DrawNavexLabels(
        ImDrawListPtr drawList,
        Vector2 origin,
        float scale,
        in WorldProjection projection,
        MacroNavexController navex,
        ReadOnlySpan<Vector3> waypoints,
        int currentIndex,
        Vector3 playerPos,
        bool hasPlayerPos,
        Span<char> labelBuf,
        ref int labelsDrawn)
    {
        var status = navex.Status;
        if (waypoints.Length > 0 && (uint)currentIndex < (uint)waypoints.Length)
        {
            var currentWp = waypoints[currentIndex];
            if (hasPlayerPos && IsFinite(currentWp))
            {
                var dist = Vector3.Distance(playerPos, currentWp);
                var distLen = FormatNavDistanceLabel(labelBuf, dist);
                if (distLen > 0)
                {
                    TryDrawTag(
                        drawList,
                        origin,
                        scale,
                        in projection,
                        LiftGround(currentWp, 0.30f),
                        new Vector2(0f, -12f * scale),
                        labelBuf[..distLen],
                        ImGui.GetColorU32(UiColors.Success),
                        ImGui.GetColorU32(UiColors.Success with { W = 0.82f }),
                        ref labelsDrawn);
                }
            }

            var cornerLabels = 0;
            for (var i = currentIndex + 1; i < waypoints.Length - 1 && cornerLabels < MaxNavexCornerLabels && labelsDrawn < MaxLabelsPerFrame; i++)
            {
                var idxLen = 0;
                AppendInt(labelBuf, ref idxLen, i);
                if (TryDrawTag(
                    drawList,
                    origin,
                    scale,
                    in projection,
                    LiftGround(waypoints[i], 0.22f),
                    new Vector2(0f, -10f * scale),
                    labelBuf[..idxLen],
                    ImGui.GetColorU32(UiColors.Info),
                    ImGui.GetColorU32(UiColors.Info with { W = 0.65f }),
                    ref labelsDrawn))
                {
                    cornerLabels++;
                }
            }
        }

        if (navex.CurrentDestination is { } dest && IsFinite(dest)
            && status is MacroNavigationStatus.Moving or MacroNavigationStatus.Planning or MacroNavigationStatus.Paused or MacroNavigationStatus.DegradedStraightLine)
        {
            var isDegraded = status == MacroNavigationStatus.DegradedStraightLine;
            var tagTint = isDegraded ? UiColors.Warning : UiColors.Success;
            TryDrawTag(
                drawList,
                origin,
                scale,
                in projection,
                LiftGround(dest, 0.45f),
                new Vector2(0f, -14f * scale),
                isDegraded ? "DEGRADED" : "NAV",
                ImGui.GetColorU32(tagTint),
                ImGui.GetColorU32(tagTint with { W = 0.85f }),
                ref labelsDrawn);
        }

        if (status == MacroNavigationStatus.Failed && navex.LastFailedDestination is { } failDest && IsFinite(failDest))
        {
            var failLen = FormatNavFailLabel(labelBuf, navex.LastPathStatus);
            if (failLen > 0)
            {
                TryDrawTag(
                    drawList,
                    origin,
                    scale,
                    in projection,
                    LiftGround(failDest, 0.55f),
                    new Vector2(0f, -14f * scale),
                    labelBuf[..failLen],
                    ImGui.GetColorU32(UiColors.Error),
                    ImGui.GetColorU32(UiColors.Error with { W = 0.90f }),
                    ref labelsDrawn);
            }
        }
    }

    private static void DrawRemainingNodeLabels(
        ImDrawListPtr drawList,
        Vector2 origin,
        float scale,
        in WorldProjection projection,
        IReadOnlyList<DutyFlowNode> nodes,
        Vector3 playerPos,
        bool hasPlayerPos,
        int activeNodeIndex,
        bool isRecordingDraft,
        Span<char> labelBuf,
        ref int labelsDrawn)
    {
        var effectivePlayerPos = hasPlayerPos ? playerPos : new Vector3(float.NaN);

        // 先画待执行节点与录制草稿，再画已完成节点，确保前进方向优先获得标签名额。
        var startUpcoming = (!isRecordingDraft && activeNodeIndex >= 0) ? activeNodeIndex + 1 : 0;
        for (var i = startUpcoming; i < nodes.Count && labelsDrawn < MaxLabelsPerFrame; i++)
        {
            if (!isRecordingDraft && i == activeNodeIndex)
                continue;

            DrawSingleSecondaryNodeLabel(drawList, origin, scale, in projection, nodes[i], i, effectivePlayerPos, activeNodeIndex, isCompleted: false, isRecordingDraft, labelBuf, ref labelsDrawn);
        }

        if (!isRecordingDraft && activeNodeIndex > 0)
        {
            for (var i = activeNodeIndex - 1; i >= 0 && labelsDrawn < MaxLabelsPerFrame; i--)
                DrawSingleSecondaryNodeLabel(drawList, origin, scale, in projection, nodes[i], i, effectivePlayerPos, activeNodeIndex, isCompleted: true, isRecordingDraft: false, labelBuf, ref labelsDrawn);
        }
    }

    private static void DrawSingleSecondaryNodeLabel(
        ImDrawListPtr drawList,
        Vector2 origin,
        float scale,
        in WorldProjection projection,
        DutyFlowNode node,
        int index,
        Vector3 playerPos,
        int activeNodeIndex,
        bool isCompleted,
        bool isRecordingDraft,
        Span<char> labelBuf,
        ref int labelsDrawn)
    {
        var nodePos = node.Position.ToVector3();
        if (!ShouldRenderNode(playerPos, nodePos, index, activeNodeIndex, isRecordingDraft))
            return;

        var len = FormatNodeLabel(
            labelBuf,
            index,
            node.Id,
            node.Kind,
            isActive: false,
            isCompleted,
            isRecordingDraft,
            deltaY: 0f,
            StuckRecoveryStage.Normal,
            node.DataId);
        if (len > 0)
        {
            var textTint = isRecordingDraft
                ? UiColors.Highlight
                : isCompleted
                    ? UiColors.IslandGrip
                    : UiColors.IslandText;
            var borderTint = isRecordingDraft
                ? UiColors.Highlight with { W = 0.72f }
                : isCompleted
                    ? UiColors.IslandBorder with { W = 0.45f }
                    : UiColors.Info with { W = 0.60f };

            TryDrawTag(
                drawList,
                origin,
                scale,
                in projection,
                LiftGround(nodePos, 0.45f),
                new Vector2(0f, -10f * scale),
                labelBuf[..len],
                ImGui.GetColorU32(textTint),
                ImGui.GetColorU32(borderTint),
                ref labelsDrawn);
        }

        // 跨楼层传送节点补充竖向 WARP 标签，明确标注落点高差。
        if (!isCompleted && node.ExpectedDestination is { } expDest)
        {
            var warpDy = expDest.Y - nodePos.Y;
            if (float.IsFinite(warpDy) && MathF.Abs(warpDy) > MaxRenderHeightDeltaYalms)
            {
                var warpLen = FormatCrossFloorWarpLabel(labelBuf, warpDy);
                if (warpLen > 0)
                {
                    TryDrawTag(
                        drawList,
                        origin,
                        scale,
                        in projection,
                        LiftGround(nodePos, 1.05f),
                        new Vector2(0f, -10f * scale),
                        labelBuf[..warpLen],
                        ImGui.GetColorU32(UiColors.PositionalAttackRange),
                        ImGui.GetColorU32(UiColors.PositionalAttackRange with { W = 0.75f }),
                        ref labelsDrawn);
                }
            }
        }
    }

    private static bool TryDrawTag(
        ImDrawListPtr drawList,
        Vector2 origin,
        float scale,
        in WorldProjection projection,
        Vector3 worldPos,
        Vector2 pixelOffset,
        ReadOnlySpan<char> text,
        uint textCol,
        uint borderCol,
        ref int labelsDrawn)
    {
        if (labelsDrawn >= MaxLabelsPerFrame || text.IsEmpty)
            return false;

        if (!projection.TryProject(worldPos, out var sc))
            return false;

        var textSize = ImGui.CalcTextSize(text);
        var padX = 5f * scale;
        var padY = 2f * scale;
        var center = sc + origin + pixelOffset;
        var min = new Vector2(center.X - (textSize.X * 0.5f) - padX, center.Y - (textSize.Y * 0.5f) - padY);
        var max = new Vector2(center.X + (textSize.X * 0.5f) + padX, center.Y + (textSize.Y * 0.5f) + padY);
        var bgCol = ImGui.GetColorU32(UiColors.IslandSurface with { W = 0.72f });
        var rounding = 4f * scale;

        drawList.AddRectFilled(min, max, bgCol, rounding);
        drawList.AddRect(min, max, borderCol, rounding, ImDrawFlags.None, MathF.Max(1f, scale));
        drawList.AddText(new Vector2(min.X + padX, min.Y + padY), textCol, text);
        labelsDrawn++;
        return true;
    }

    private static void DrawWorldSegment3D(
        ImDrawListPtr drawList,
        Vector2 origin,
        in WorldProjection projection,
        Vector3 worldA,
        Vector3 worldB,
        uint color,
        float thickness)
    {
        if (projection.TryProjectSegment(worldA, worldB, out var sa, out var sb))
            drawList.AddLine(sa + origin, sb + origin, color, thickness);
    }

    private static void DrawWorldDashedSegment3D(
        ImDrawListPtr drawList,
        Vector2 origin,
        in WorldProjection projection,
        Vector3 worldA,
        Vector3 worldB,
        float dashLengthYalms,
        float gapLengthYalms,
        uint color,
        float thickness)
    {
        var delta = worldB - worldA;
        var totalLen = delta.Length();
        if (!float.IsFinite(totalLen) || totalLen < 0.05f)
            return;

        var step = MathF.Max(0.2f, dashLengthYalms + gapLengthYalms);
        var maxDashes = 32;
        var count = Math.Min(maxDashes, (int)MathF.Ceiling(totalLen / step));
        var invCount = 1f / Math.Max(1, count);
        var dashRatio = Math.Clamp(dashLengthYalms / step, 0.2f, 0.85f);

        for (var i = 0; i < count; i++)
        {
            var t0 = i * invCount;
            var t1 = MathF.Min(1f, t0 + (invCount * dashRatio));
            DrawWorldSegment3D(drawList, origin, in projection, Vector3.Lerp(worldA, worldB, t0), Vector3.Lerp(worldA, worldB, t1), color, thickness);
        }
    }

    private static void DrawWorldArrow3D(
        ImDrawListPtr drawList,
        Vector2 origin,
        float scale,
        in WorldProjection projection,
        Vector3 from,
        Vector3 to,
        uint color,
        float thickness)
    {
        if (!projection.TryProjectSegment(from, to, out var sa, out var sb, out _, out var clippedEnd))
            return;

        var pa = sa + origin;
        var pb = sb + origin;
        drawList.AddLine(pa, pb, color, thickness);
        if (clippedEnd)
            return;

        var dir = pb - pa;
        var len = dir.Length();
        if (len < 6f * scale)
            return;

        var unit = dir / len;
        var perp = new Vector2(-unit.Y, unit.X);
        var headLen = 9f * scale;
        var headWidth = 5f * scale;
        drawList.AddTriangleFilled(
            pb,
            pb - (unit * headLen) + (perp * headWidth),
            pb - (unit * headLen) - (perp * headWidth),
            color);
    }

    private static void DrawWorldPolygon3D(
        ImDrawListPtr drawList,
        Vector2 origin,
        in WorldProjection projection,
        Vector3 center,
        float radius,
        int sides,
        float rotationRad,
        uint color,
        float thickness)
    {
        if (!float.IsFinite(radius) || radius <= 0.01f || sides < 3)
            return;

        var step = MathF.Tau / sides;
        var prevAngle = rotationRad;
        var prev = new Vector3(
            center.X + (MathF.Cos(prevAngle) * radius),
            center.Y,
            center.Z + (MathF.Sin(prevAngle) * radius));
        for (var i = 1; i <= sides; i++)
        {
            var angle = rotationRad + (step * i);
            var next = new Vector3(
                center.X + (MathF.Cos(angle) * radius),
                center.Y,
                center.Z + (MathF.Sin(angle) * radius));
            DrawWorldSegment3D(drawList, origin, in projection, prev, next, color, thickness);
            prev = next;
        }
    }

    private static void DrawWorldCross3D(
        ImDrawListPtr drawList,
        Vector2 origin,
        in WorldProjection projection,
        Vector3 center,
        float halfSize,
        uint color,
        float thickness)
    {
        var a1 = new Vector3(center.X - halfSize, center.Y, center.Z - halfSize);
        var b1 = new Vector3(center.X + halfSize, center.Y, center.Z + halfSize);
        var a2 = new Vector3(center.X - halfSize, center.Y, center.Z + halfSize);
        var b2 = new Vector3(center.X + halfSize, center.Y, center.Z - halfSize);
        DrawWorldSegment3D(drawList, origin, in projection, a1, b1, color, thickness);
        DrawWorldSegment3D(drawList, origin, in projection, a2, b2, color, thickness);
    }

    private static void DrawBossArenaBounds3D(
        ImDrawListPtr drawList,
        Vector2 origin,
        in WorldProjection projection,
        DutyFlowArenaBounds bounds,
        uint color,
        float thickness)
    {
        switch (bounds.Shape)
        {
            case DutyArenaShape.Circle when bounds.Radius > 0.5f:
                DrawWorldPolygon3D(drawList, origin, in projection, LiftGround(bounds.Center.ToVector3()), bounds.Radius, RingSegments, 0f, color, thickness);
                break;

            case DutyArenaShape.Rect when bounds.HalfWidth > 0.5f && bounds.HalfDepth > 0.5f:
            {
                var c = LiftGround(bounds.Center.ToVector3());
                var cos = MathF.Cos(bounds.RotationRad);
                var sin = MathF.Sin(bounds.RotationRad);
                var right = new Vector3(cos, 0f, -sin) * bounds.HalfWidth;
                var fwd = new Vector3(sin, 0f, cos) * bounds.HalfDepth;
                var p0 = c - right + fwd;
                var p1 = c + right + fwd;
                var p2 = c + right - fwd;
                var p3 = c - right - fwd;
                DrawWorldSegment3D(drawList, origin, in projection, p0, p1, color, thickness);
                DrawWorldSegment3D(drawList, origin, in projection, p1, p2, color, thickness);
                DrawWorldSegment3D(drawList, origin, in projection, p2, p3, color, thickness);
                DrawWorldSegment3D(drawList, origin, in projection, p3, p0, color, thickness);
                break;
            }

            case DutyArenaShape.ConvexPolygon when bounds.Vertices.Count >= 3:
            {
                var n = bounds.Vertices.Count;
                for (var i = 0; i < n; i++)
                {
                    var a = LiftGround(bounds.Vertices[i].ToVector3());
                    var b = LiftGround(bounds.Vertices[(i + 1) % n].ToVector3());
                    DrawWorldSegment3D(drawList, origin, in projection, a, b, color, thickness);
                }
                break;
            }
        }
    }

    private static Vector3 LiftGround(Vector3 pos, float liftY = GroundLiftY) =>
        new(pos.X, pos.Y + liftY, pos.Z);

    private static bool IsFinite(Vector3 v) =>
        float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);

    private static string FormatStuckStageName(StuckRecoveryStage stage) => stage switch
    {
        StuckRecoveryStage.MicroDeflect => "Deflect",
        StuckRecoveryStage.NavexReplan => "Replan",
        StuckRecoveryStage.AbortAndRequeue => "Abort",
        _ => "Normal"
    };

    private static void Append(Span<char> buffer, ref int pos, ReadOnlySpan<char> text)
    {
        var remain = buffer.Length - pos;
        if (remain <= 0 || text.IsEmpty)
            return;

        var copy = Math.Min(remain, text.Length);
        text[..copy].CopyTo(buffer[pos..]);
        pos += copy;
    }

    private static void AppendTruncated(Span<char> buffer, ref int pos, string text, int maxChars)
    {
        if (string.IsNullOrEmpty(text))
            return;

        var take = Math.Min(text.Length, maxChars);
        Append(buffer, ref pos, text.AsSpan(0, take));
    }

    private static void AppendChar(Span<char> buffer, ref int pos, char ch)
    {
        if (pos < buffer.Length)
            buffer[pos++] = ch;
    }

    private static void AppendInt(Span<char> buffer, ref int pos, int value)
    {
        if (pos < buffer.Length && value.TryFormat(buffer[pos..], out var written, default, CultureInfo.InvariantCulture))
            pos += written;
    }

    private static void AppendUInt(Span<char> buffer, ref int pos, uint value)
    {
        if (pos < buffer.Length && value.TryFormat(buffer[pos..], out var written, default, CultureInfo.InvariantCulture))
            pos += written;
    }

    private static void AppendFloat1(Span<char> buffer, ref int pos, float value)
    {
        if (pos < buffer.Length && value.TryFormat(buffer[pos..], out var written, "F1", CultureInfo.InvariantCulture))
            pos += written;
    }
}
