using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.Config;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Localization;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Windows;
using AEAssist4.ImGuiEx.Safety;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace AEAssist4.Mechanics;

/// <summary>3D/2D 场景引导本地化短标签缓存（仅在语言切换时更新，渲染热路径严格零堆分配）。</summary>
internal struct TraversalGuideTagCache
{
    private string? _cachedLanguage;

    /// <summary>弹跳短标签。</summary>
    public string Jump;
    /// <summary>传送短标签。</summary>
    public string Portal;
    /// <summary>交互短标签。</summary>
    public string Interact;
    /// <summary>浮空短标签。</summary>
    public string Levitate;
    /// <summary>取消浮空短标签。</summary>
    public string DropLevitate;
    /// <summary>下沉短标签。</summary>
    public string Submerge;
    /// <summary>上浮短标签。</summary>
    public string DropSubmerge;
    /// <summary>特殊技能 1 短标签。</summary>
    public string DutyActionSlot1;
    /// <summary>特殊技能 2 短标签。</summary>
    public string DutyActionSlot2;

    /// <summary>构造带默认英文回退的短标签缓存。</summary>
    public static TraversalGuideTagCache CreateDefault() => new()
    {
        Jump = "Jump",
        Portal = "Portal",
        Interact = "Interact",
        Levitate = "Levitate",
        DropLevitate = "Drop Float",
        Submerge = "Submerge",
        DropSubmerge = "Surface",
        DutyActionSlot1 = "Duty [1]",
        DutyActionSlot2 = "Duty [2]"
    };

    /// <summary>按当前语言刷新缓存；语言未变时不产生任何托管分配。</summary>
    public void RefreshIfNeeded(ILocalization? localization)
    {
        if (localization is null)
        {
            if (Jump is null)
                this = CreateDefault();
            return;
        }

        var lang = localization.CurrentLanguage;
        if (string.Equals(_cachedLanguage, lang, StringComparison.Ordinal) && Jump is not null)
            return;

        _cachedLanguage = lang;
        Jump = localization.Translate("mechanics.guide.jump"); // 弹跳
        Portal = localization.Translate("mechanics.guide.portal"); // 传送
        Interact = localization.Translate("mechanics.guide.interact"); // 交互
        Levitate = localization.Translate("mechanics.guide.levitate"); // 浮空
        DropLevitate = localization.Translate("mechanics.guide.drop_levitate"); // 取消浮空
        Submerge = localization.Translate("mechanics.guide.submerge"); // 下沉
        DropSubmerge = localization.Translate("mechanics.guide.drop_submerge"); // 上浮
        DutyActionSlot1 = localization.Translate("mechanics.guide.duty_action_slot", 1); // 特殊技能 [1]
        DutyActionSlot2 = localization.Translate("mechanics.guide.duty_action_slot", 2); // 特殊技能 [2]
    }

    /// <summary>按轨迹段元数据解析零分配只读标签片段。</summary>
    public readonly ReadOnlySpan<char> ResolveTag(in TrajectorySegment seg, Span<char> scratch)
    {
        var meta = seg.ActionMeta;
        return meta.Tag switch
        {
            TraversalActionTag.Jump => (Jump ?? "Jump").AsSpan(),
            TraversalActionTag.Portal => (Portal ?? "Portal").AsSpan(),
            TraversalActionTag.Interact => (Interact ?? "Interact").AsSpan(),
            TraversalActionTag.EnterLevitate => (Levitate ?? "Levitate").AsSpan(),
            TraversalActionTag.ExitLevitate => (DropLevitate ?? "Drop Float").AsSpan(),
            TraversalActionTag.EnterSubmerge => (Submerge ?? "Submerge").AsSpan(),
            TraversalActionTag.ExitSubmerge => (DropSubmerge ?? "Surface").AsSpan(),
            TraversalActionTag.DutyAction => ResolveDutySlotTag(meta.DutyActionSlot, scratch),
            _ => seg.MoveMode switch
            {
                TrajectoryMoveMode.JumpPad => (Jump ?? "Jump").AsSpan(),
                TrajectoryMoveMode.Portal => (Portal ?? "Portal").AsSpan(),
                TrajectoryMoveMode.Interact => (Interact ?? "Interact").AsSpan(),
                TrajectoryMoveMode.StateZone => (seg.Flags & TrajectorySegmentFlags.IsStateDropAction) != 0
                    ? (DropLevitate ?? "Drop Float").AsSpan()
                    : (Levitate ?? "Levitate").AsSpan(),
                TrajectoryMoveMode.DutyAction => ResolveDutySlotTag(meta.DutyActionSlot, scratch),
                _ => ReadOnlySpan<char>.Empty
            }
        };
    }

    private readonly ReadOnlySpan<char> ResolveDutySlotTag(byte slot, Span<char> scratch)
    {
        if (slot == 0)
            return (DutyActionSlot1 ?? "Duty [1]").AsSpan();
        if (slot == 1)
            return (DutyActionSlot2 ?? "Duty [2]").AsSpan();

        // 兜底超过 2 个槽位的情况：纯栈上格式化，零堆分配。
        const string prefix = "Duty [";
        if (scratch.Length < prefix.Length + 4)
            return (DutyActionSlot1 ?? "Duty [1]").AsSpan();
        prefix.AsSpan().CopyTo(scratch);
        var pos = prefix.Length;
        if ((slot + 1).TryFormat(scratch[pos..], out var written))
            pos += written;
        if (pos < scratch.Length)
            scratch[pos++] = ']';
        return scratch[..pos];
    }
}

/// <summary>
/// 3D 场景安全点引导浮层：在 ImGui 背景绘制层上经 <see cref="WorldDraw3D"/> 绘制带近平面裁剪与深色描边的
/// 当段紧迫度引导折线（支持读条待机预告、非平面弹跳弧/传送门/交互/状态区/特殊技能徽章）、后续多段虚线预告路径以及
/// 4 态免疫门控的 FFXIV 风格贴地击退/吸引人字纹与落点安全标记（不拦截鼠标、严格零每帧堆分配）。
/// </summary>
[Service(typeof(IUiOverlayRenderer))]
public sealed class MechanicsSceneGuideOverlayRenderer : IUiOverlayRenderer
{
    private const float KnockbackDisplayHorizonSec = 8.0f;
    private const float KnockbackSimultaneousWindowSec = 0.5f;
    private const float CountdownDisplayThresholdSec = 3.0f;

    // 后续前瞻虚线采用柔和冷青蓝，与当段绿→琥珀→珊瑚红实线明确区分层级。
    private static readonly Vector4 FutureSkyCyan = new(0x7D / 255f, 0xD3 / 255f, 0xFC / 255f, 0.60f);
    private static readonly Vector4 FutureSkyCyanRing = new(0x7D / 255f, 0xD3 / 255f, 0xFC / 255f, 0.72f);

    // 非平面遍历引导色板（高辨识度 + 形状/方向冗余，兼顾色觉无障碍）。
    private static readonly Vector4 JumpSkyGoldBase = new(0xFC / 255f, 0xD3 / 255f, 0x4D / 255f, 0.94f);
    private static readonly Vector4 JumpSkyGoldHighlight = new(0xFE / 255f, 0xF0 / 255f, 0x8A / 255f, 1.00f);
    private static readonly Vector4 PortalAetherVioletBase = new(0xC0 / 255f, 0x84 / 255f, 0xFC / 255f, 0.94f);
    private static readonly Vector4 PortalAetherVioletHighlight = new(0xE9 / 255f, 0xD5 / 255f, 0xFF / 255f, 1.00f);
    private static readonly Vector4 InteractMintTeal = new(0x2D / 255f, 0xD4 / 255f, 0xBF / 255f, 0.95f);
    private static readonly Vector4 StateRiseSkyBlueBase = new(0x38 / 255f, 0xBD / 255f, 0xF8 / 255f, 0.92f);
    private static readonly Vector4 StateRiseSkyBlueHighlight = new(0xBA / 255f, 0xE6 / 255f, 0xFD / 255f, 1.00f);
    private static readonly Vector4 StateDropAmberBase = new(0xF5 / 255f, 0x9E / 255f, 0x0B / 255f, 0.94f);
    private static readonly Vector4 StateDropAmberHighlight = new(0xFD / 255f, 0xE6 / 255f, 0x8A / 255f, 1.00f);

    // 击退/吸引人字纹色板：安全暖黄、即将过期琥珀橙、不可免疫深橙、危险落点珊瑚红。
    private static readonly Vector4 KbSafeBase = new(0xFB / 255f, 0xBF / 255f, 0x24 / 255f, 0.90f);
    private static readonly Vector4 KbSafeHighlight = new(0xFE / 255f, 0xF0 / 255f, 0x8A / 255f, 1.00f);
    private static readonly Vector4 KbExpiringBase = new(0xF5 / 255f, 0x9E / 255f, 0x0B / 255f, 0.90f);
    private static readonly Vector4 KbExpiringHighlight = new(0xFD / 255f, 0xE6 / 255f, 0x8A / 255f, 1.00f);
    private static readonly Vector4 KbUnblockableBase = new(0xEA / 255f, 0x58 / 255f, 0x0C / 255f, 0.94f);
    private static readonly Vector4 KbUnblockableHighlight = new(0xFD / 255f, 0xBA / 255f, 0x74 / 255f, 1.00f);
    private static readonly Vector4 KbDangerBase = new(0xF9 / 255f, 0x73 / 255f, 0x16 / 255f, 0.92f);
    private static readonly Vector4 KbDangerHighlight = new(0xFB / 255f, 0x71 / 255f, 0x85 / 255f, 1.00f);
    private static readonly Vector4 KbDangerCoral = new(0xFB / 255f, 0x71 / 255f, 0x85 / 255f, 0.95f);

    private readonly ICombatRoutineService _combat;
    private readonly Configuration _configuration;
    private readonly IMemApiWorldProjection? _worldProjection;
    private readonly IMechanicsRadarStateSource _stateSource;
    private readonly ILocalization? _localization;
    private readonly MechanicsPluginConflictGuard? _conflictGuard;
    private TraversalGuideTagCache _tags = TraversalGuideTagCache.CreateDefault();

    /// <summary>构造 3D 场景引导浮层渲染器。</summary>
    public MechanicsSceneGuideOverlayRenderer(
        ICombatRoutineService combat,
        Configuration configuration,
        IMemApiWorldProjection? worldProjection = null,
        IMechanicsRadarStateSource? stateSource = null,
        ILocalization? localization = null,
        MechanicsPluginConflictGuard? conflictGuard = null)
    {
        _combat = combat;
        _configuration = configuration;
        _worldProjection = worldProjection;
        _stateSource = stateSource ?? NullMechanicsRadarStateSource.Instance;
        _localization = localization;
        _conflictGuard = conflictGuard;
    }

    /// <inheritdoc />
    public void Draw()
    {
        if (_conflictGuard?.IsBlocked == true)
            return;

        if (_configuration.ShouldDisableInPvp(_combat.IsPvpArea))
            return;

        if (!_stateSource.Is3DProjectionEnabled || !_stateSource.TryGetSnapshot(out var snapshot))
            return;

        if (_worldProjection is null || !_worldProjection.TryGetProjection(out var projection))
            return;

        var viewport = ImGui.GetMainViewport();
        var drawList = ImGui.GetBackgroundDrawList(viewport);
        if (drawList.IsNull)
            return;

        _tags.RefreshIfNeeded(_localization);
        var scale = ImGuiHelpers.GlobalScale;
        DrawSceneGuides(
            drawList,
            viewport.Pos,
            scale,
            in projection,
            snapshot,
            _configuration.Mechanics.Radar,
            _configuration.Mechanics.Debug,
            in _tags);
    }

    /// <summary>绘制 3D 场景引导（向后兼容旧签名的重载）。</summary>
    internal static void DrawSceneGuides(
        ImDrawListPtr drawList,
        Vector2 origin,
        float scale,
        in WorldProjection projection,
        RadarRenderSnapshot snapshot,
        MechanicsDebugOverlaySettings? debug)
    {
        var defaultTags = TraversalGuideTagCache.CreateDefault();
        DrawSceneGuides(drawList, origin, scale, in projection, snapshot, radarSettings: null, debug, in defaultTags);
    }

    /// <summary>在 3D 场景中绘制 Stage 0 紧迫度实线路径、后续阶段虚线预告与实时击退/吸引人字纹。</summary>
    internal static void DrawSceneGuides(
        ImDrawListPtr drawList,
        Vector2 origin,
        float scale,
        in WorldProjection projection,
        RadarRenderSnapshot snapshot,
        RadarUiSettings? radarSettings,
        MechanicsDebugOverlaySettings? debug)
    {
        var defaultTags = TraversalGuideTagCache.CreateDefault();
        DrawSceneGuides(drawList, origin, scale, in projection, snapshot, radarSettings, debug, in defaultTags);
    }

    internal static void DrawSceneGuides(
        ImDrawListPtr drawList,
        Vector2 origin,
        float scale,
        in WorldProjection projection,
        RadarRenderSnapshot snapshot,
        RadarUiSettings? radarSettings,
        MechanicsDebugOverlaySettings? debug,
        in TraversalGuideTagCache tags)
    {
        var safeScale = float.IsFinite(scale) && scale > 0f ? scale : 1f;
        var groundY = snapshot.SelfY;
        var liftedY = groundY + WorldDraw3D.GroundLiftY;
        var showTraversal = radarSettings?.ShowTraversalGuides ?? true;

        if (radarSettings?.ShowFuturePathSegments ?? true)
            DrawFutureLookaheadSegments(drawList, origin, safeScale, in projection, snapshot, groundY, showTraversal);

        DrawStage0WalkPath(drawList, origin, safeScale, in projection, snapshot, debug, groundY, liftedY, showTraversal, in tags);

        if (radarSettings?.ShowKnockbackChevrons ?? true)
            DrawKnockbackChevrons(drawList, origin, safeScale, in projection, snapshot, groundY);
    }

    private static void DrawStage0WalkPath(
        ImDrawListPtr drawList,
        Vector2 origin,
        float scale,
        in WorldProjection projection,
        RadarRenderSnapshot snapshot,
        MechanicsDebugOverlaySettings? debug,
        float groundY,
        float liftedY,
        bool showTraversal,
        in TraversalGuideTagCache tags)
    {
        var showDebugWaypoints = debug?.ShowSippPath == true && snapshot.WaypointCount > 0;
        var showActiveTransition = showTraversal && snapshot.HasActiveTransitionAction;
        if (!snapshot.PlanNeedsMove && !snapshot.NeedsMove && !showActiveTransition && !showDebugWaypoints)
            return;

        var tierCode = ResolveUrgencyTierCode(snapshot);
        WorldDraw3D.ComputeUrgencyVisual(
            tierCode,
            snapshot.Urgency01,
            snapshot.NowSec,
            out var guideCol,
            out var pulseFactor,
            out var widthMult);
        if ((guideCol >> 24) == 0u)
        {
            if (!showActiveTransition)
                return;
            guideCol = WorldDraw3D.PackColor(StateRiseSkyBlueBase);
            pulseFactor = 0.5f;
            widthMult = 1.0f;
        }

        var waitCol = WorldDraw3D.PackColor(UiColors.Warning with { W = 0.92f });
        var segCount = Math.Clamp(snapshot.TrajectorySegmentCount, 0, RadarRenderSnapshot.MaxTrajectorySegments);

        var stage0Count = 0;
        var lastStage0GroundWalkIdx = -1;
        var hasInPlaceDutyActionOnly = false;
        var hasGroundMovement = false;
        for (var i = 0; i < segCount; i++)
        {
            ref readonly var seg = ref snapshot.TrajectorySegments[i];
            if ((seg.Flags & TrajectorySegmentFlags.IsFutureLookahead) != 0)
                break;
            if (seg.MoveMode is TrajectoryMoveMode.Knockback or TrajectoryMoveMode.Stop)
                continue;

            stage0Count++;
            if (seg.MoveMode == TrajectoryMoveMode.DutyAction && IsInPlaceDutyAction(in seg, snapshot.SelfPosition))
                continue;

            if (seg.MoveMode != TrajectoryMoveMode.Wait)
            {
                hasGroundMovement = true;
                if (!seg.IsTransitionAction)
                    lastStage0GroundWalkIdx = i;
            }
        }

        if (stage0Count > 0 && !hasGroundMovement && showActiveTransition)
            hasInPlaceDutyActionOnly = true;

        var prev = snapshot.SelfPosition;
        var prevY = groundY;
        var drewWaitMarker = false;
        var drewTransition = false;
        var baseThick = 2.7f * scale * widthMult;
        var arrowThick = 3.0f * scale * widthMult;

        if (stage0Count > 0)
        {
            Span<char> tagScratch = stackalloc char[32];
            for (var i = 0; i < segCount; i++)
            {
                ref readonly var seg = ref snapshot.TrajectorySegments[i];
                if ((seg.Flags & TrajectorySegmentFlags.IsFutureLookahead) != 0)
                    break;
                if (seg.MoveMode is TrajectoryMoveMode.Knockback or TrajectoryMoveMode.Stop)
                    continue;

                var startY = float.IsFinite(seg.StartY) ? seg.StartY : prevY;
                var endY = float.IsFinite(seg.EndY) ? seg.EndY : startY;

                if (seg.MoveMode == TrajectoryMoveMode.Wait)
                {
                    WorldDraw3D.DrawWorldWaitDiamond(drawList, in projection, origin, seg.EndXZ, startY, 0.55f, waitCol, 2.0f * scale);
                    drewWaitMarker = true;
                    continue;
                }

                if (seg.IsTransitionAction)
                {
                    if (showTraversal)
                    {
                        DrawTransitionSegment3D(
                            drawList,
                            origin,
                            scale,
                            in projection,
                            snapshot,
                            in seg,
                            prev,
                            startY,
                            endY,
                            guideCol,
                            baseThick,
                            pulseFactor,
                            in tags,
                            tagScratch);
                        drewTransition = true;
                    }

                    prev = seg.EndXZ;
                    prevY = endY;
                    continue;
                }

                var start3 = new Vector3(prev.X, startY + WorldDraw3D.GroundLiftY, prev.Y);
                var end3 = new Vector3(seg.EndXZ.X, endY + WorldDraw3D.GroundLiftY, seg.EndXZ.Y);
                if (i == lastStage0GroundWalkIdx)
                {
                    WorldDraw3D.DrawOutlinedWorldArrow(drawList, in projection, origin, start3, end3, guideCol, arrowThick, scale);
                }
                else
                {
                    WorldDraw3D.DrawOutlinedWorldSegment(drawList, in projection, origin, start3, end3, guideCol, baseThick);
                    WorldDraw3D.DrawWorldCornerDot(drawList, in projection, origin, seg.EndXZ, endY, 3.8f * scale, guideCol);
                }

                prev = seg.EndXZ;
                prevY = endY;
            }
        }
        else if (showActiveTransition && snapshot.ActiveTransitionSegment.IsTransitionAction)
        {
            Span<char> tagScratch = stackalloc char[32];
            var seg = snapshot.ActiveTransitionSegment;
            var startY = float.IsFinite(seg.StartY) ? seg.StartY : groundY;
            var endY = float.IsFinite(seg.EndY) ? seg.EndY : startY;
            DrawTransitionSegment3D(
                drawList,
                origin,
                scale,
                in projection,
                snapshot,
                in seg,
                prev,
                startY,
                endY,
                guideCol,
                baseThick,
                pulseFactor,
                in tags,
                tagScratch);
            drewTransition = true;
            hasInPlaceDutyActionOnly = seg.MoveMode == TrajectoryMoveMode.DutyAction
                && IsInPlaceDutyAction(in seg, snapshot.SelfPosition);
            prev = seg.EndXZ;
            prevY = endY;
        }
        else if (snapshot.WaypointCount > 0 && (snapshot.NeedsMove || snapshot.PlanNeedsMove || showDebugWaypoints))
        {
            var wpCount = Math.Clamp(snapshot.WaypointCount, 0, RadarRenderSnapshot.MaxWaypoints);
            for (var i = 0; i < wpCount; i++)
            {
                var wp = snapshot.Waypoints[i];
                var start3 = new Vector3(prev.X, liftedY, prev.Y);
                var end3 = new Vector3(wp.X, liftedY, wp.Y);
                if (i == wpCount - 1)
                {
                    WorldDraw3D.DrawOutlinedWorldArrow(drawList, in projection, origin, start3, end3, guideCol, arrowThick, scale);
                }
                else
                {
                    WorldDraw3D.DrawOutlinedWorldSegment(drawList, in projection, origin, start3, end3, guideCol, baseThick);
                    WorldDraw3D.DrawWorldCornerDot(drawList, in projection, origin, wp, groundY, 3.8f * scale, guideCol);
                }

                prev = wp;
            }
        }
        else if (snapshot.PlanNeedsMove || snapshot.NeedsMove)
        {
            var start3 = new Vector3(prev.X, liftedY, prev.Y);
            var end3 = new Vector3(snapshot.TargetPointXZ.X, liftedY, snapshot.TargetPointXZ.Y);
            WorldDraw3D.DrawOutlinedWorldArrow(drawList, in projection, origin, start3, end3, guideCol, arrowThick, scale);
            prev = snapshot.TargetPointXZ;
        }

        if (snapshot.HasSippWait && !drewWaitMarker)
            WorldDraw3D.DrawWorldWaitDiamond(drawList, in projection, origin, snapshot.WaitPointXZ, groundY, 0.55f, waitCol, 2.0f * scale);

        // 原地副本特殊技能：绝不绘制地面步行圆环，只保留玩家头顶悬浮动作徽章。
        if (hasInPlaceDutyActionOnly)
            return;

        if (!snapshot.PlanNeedsMove && !snapshot.NeedsMove && !showDebugWaypoints && drewTransition)
            return;

        var targetCenter = snapshot.PlanNeedsMove || snapshot.NeedsMove ? snapshot.TargetPointXZ : prev;
        var targetY = prevY;
        var isHighUrgency = tierCode is WorldDraw3D.UrgencyCritical or WorldDraw3D.UrgencySprintRequired;
        var innerRadius = 0.55f;
        var outerRadius = isHighUrgency ? 1.02f + (0.16f * pulseFactor) : 1.05f;
        var outerAlphaScale = isHighUrgency ? 0.45f + (0.30f * pulseFactor) : 0.55f;

        WorldDraw3D.DrawWorldRing(drawList, in projection, origin, targetCenter, targetY, innerRadius, guideCol, 2.2f * scale * widthMult);
        WorldDraw3D.DrawWorldRing(drawList, in projection, origin, targetCenter, targetY, outerRadius, ScaleColorAlpha(guideCol, outerAlphaScale), 1.5f * scale);

        if (isHighUrgency && float.IsFinite(snapshot.EarliestThreatSec))
        {
            var remainingSec = snapshot.EarliestThreatSec - snapshot.NowSec;
            if (remainingSec >= 0f && remainingSec <= CountdownDisplayThresholdSec)
            {
                WorldDraw3D.DrawWorldCountdownLabel(
                    drawList,
                    in projection,
                    origin,
                    targetCenter,
                    targetY,
                    remainingSec,
                    guideCol,
                    new Vector2(0f, -18f * scale));
            }
        }
    }

    private static void DrawTransitionSegment3D(
        ImDrawListPtr drawList,
        Vector2 origin,
        float scale,
        in WorldProjection projection,
        RadarRenderSnapshot snapshot,
        in TrajectorySegment seg,
        Vector2 prevXZ,
        float startY,
        float endY,
        uint guideCol,
        float walkThick,
        float pulseFactor,
        in TraversalGuideTagCache tags,
        Span<char> tagScratch)
    {
        var tag = tags.ResolveTag(in seg, tagScratch);
        var remSec = ResolveSegmentRemainingSec(snapshot, in seg);
        var badgeRemSec = float.IsFinite(remSec) && remSec <= CountdownDisplayThresholdSec ? remSec : float.NaN;

        switch (seg.MoveMode)
        {
            case TrajectoryMoveMode.JumpPad:
            {
                if (Vector2.DistanceSquared(prevXZ, seg.StartXZ) > 0.09f)
                {
                    var walkFrom = new Vector3(prevXZ.X, startY + WorldDraw3D.GroundLiftY, prevXZ.Y);
                    var walkTo = new Vector3(seg.StartXZ.X, startY + WorldDraw3D.GroundLiftY, seg.StartXZ.Y);
                    WorldDraw3D.DrawOutlinedWorldSegment(drawList, in projection, origin, walkFrom, walkTo, guideCol, walkThick);
                }

                var goldBase = WorldDraw3D.PackColor(JumpSkyGoldBase);
                var goldHi = WorldDraw3D.PackColor(JumpSkyGoldHighlight);
                var padRadius = Math.Clamp(seg.ActionMeta.TriggerRadiusYalms > 0.1f ? seg.ActionMeta.TriggerRadiusYalms : 0.85f, 0.55f, 1.8f);
                WorldDraw3D.DrawWorldRing(drawList, in projection, origin, seg.StartXZ, startY, padRadius * 0.68f, goldBase, 2.3f * scale);
                WorldDraw3D.DrawWorldRing(drawList, in projection, origin, seg.StartXZ, startY, padRadius, ScaleColorAlpha(goldHi, 0.78f), 1.6f * scale);
                WorldDraw3D.DrawWorldVerticalChevrons(
                    drawList,
                    in projection,
                    origin,
                    seg.StartXZ,
                    startY,
                    goldBase,
                    goldHi,
                    rising: true,
                    snapshot.NowSec,
                    count: 3,
                    halfWidthYalms: 0.34f,
                    thickness: 2.2f * scale);
                WorldDraw3D.DrawWorldActionBadge(
                    drawList,
                    in projection,
                    origin,
                    new Vector3(seg.StartXZ.X, startY + 1.15f, seg.StartXZ.Y),
                    tag,
                    badgeRemSec,
                    goldBase,
                    pulseFactor,
                    new Vector2(0f, -14f * scale));

                var start3 = new Vector3(seg.StartXZ.X, startY, seg.StartXZ.Y);
                var end3 = new Vector3(seg.EndXZ.X, endY, seg.EndXZ.Y);
                var apex = seg.ArcApexLiftY > 0f && float.IsFinite(seg.ArcApexLiftY)
                    ? seg.ArcApexLiftY
                    : WorldDraw3D.ComputeDefaultArcApexLiftY(start3, end3);
                WorldDraw3D.DrawWorldParabolicArc(
                    drawList,
                    in projection,
                    origin,
                    start3,
                    end3,
                    apex,
                    goldBase,
                    goldHi,
                    snapshot.NowSec,
                    thickness: 2.6f * scale);
                WorldDraw3D.DrawWorldRing(drawList, in projection, origin, seg.EndXZ, endY, 0.62f, goldBase, 2.0f * scale);
                break;
            }

            case TrajectoryMoveMode.Portal:
            {
                if (Vector2.DistanceSquared(prevXZ, seg.StartXZ) > 0.09f)
                {
                    var walkFrom = new Vector3(prevXZ.X, startY + WorldDraw3D.GroundLiftY, prevXZ.Y);
                    var walkTo = new Vector3(seg.StartXZ.X, startY + WorldDraw3D.GroundLiftY, seg.StartXZ.Y);
                    WorldDraw3D.DrawOutlinedWorldSegment(drawList, in projection, origin, walkFrom, walkTo, guideCol, walkThick);
                }

                var violetBase = WorldDraw3D.PackColor(PortalAetherVioletBase);
                var violetHi = WorldDraw3D.PackColor(PortalAetherVioletHighlight);
                var portalRadius = Math.Clamp(seg.ActionMeta.TriggerRadiusYalms > 0.1f ? seg.ActionMeta.TriggerRadiusYalms : 0.85f, 0.55f, 1.8f);
                WorldDraw3D.DrawWorldRing(drawList, in projection, origin, seg.StartXZ, startY, portalRadius * 0.65f, violetBase, 2.3f * scale);
                WorldDraw3D.DrawWorldRing(drawList, in projection, origin, seg.StartXZ, startY, portalRadius, ScaleColorAlpha(violetHi, 0.78f), 1.6f * scale);
                WorldDraw3D.DrawWorldActionBadge(
                    drawList,
                    in projection,
                    origin,
                    new Vector3(seg.StartXZ.X, startY + 1.05f, seg.StartXZ.Y),
                    tag,
                    badgeRemSec,
                    violetBase,
                    pulseFactor,
                    new Vector2(0f, -14f * scale));

                var s3 = new Vector3(seg.StartXZ.X, startY + WorldDraw3D.GroundLiftY, seg.StartXZ.Y);
                var e3 = new Vector3(seg.EndXZ.X, endY + WorldDraw3D.GroundLiftY, seg.EndXZ.Y);
                WorldDraw3D.DrawWorldDashedSegment(drawList, in projection, origin, s3, e3, ScaleColorAlpha(violetBase, 0.80f), 2.1f * scale);
                WorldDraw3D.DrawWorldRing(drawList, in projection, origin, seg.EndXZ, endY, 0.62f, violetBase, 2.0f * scale);
                break;
            }

            case TrajectoryMoveMode.Interact:
            {
                if (Vector2.DistanceSquared(prevXZ, seg.StartXZ) > 0.09f)
                {
                    var walkFrom = new Vector3(prevXZ.X, startY + WorldDraw3D.GroundLiftY, prevXZ.Y);
                    var walkTo = new Vector3(seg.StartXZ.X, startY + WorldDraw3D.GroundLiftY, seg.StartXZ.Y);
                    WorldDraw3D.DrawOutlinedWorldSegment(drawList, in projection, origin, walkFrom, walkTo, guideCol, walkThick);
                }

                var mintCol = WorldDraw3D.PackColor(InteractMintTeal);
                var radius = Math.Clamp(seg.ActionMeta.TriggerRadiusYalms > 0.1f ? seg.ActionMeta.TriggerRadiusYalms : 0.85f, 0.55f, 1.8f);
                WorldDraw3D.DrawWorldInteractGlyph(drawList, in projection, origin, seg.StartXZ, startY, radius, mintCol, 2.2f * scale);
                WorldDraw3D.DrawWorldActionBadge(
                    drawList,
                    in projection,
                    origin,
                    new Vector3(seg.StartXZ.X, startY + 1.0f, seg.StartXZ.Y),
                    tag,
                    badgeRemSec,
                    mintCol,
                    pulseFactor,
                    new Vector2(0f, -14f * scale));
                break;
            }

            case TrajectoryMoveMode.StateZone:
            {
                if (Vector2.DistanceSquared(prevXZ, seg.StartXZ) > 0.09f)
                {
                    var walkFrom = new Vector3(prevXZ.X, startY + WorldDraw3D.GroundLiftY, prevXZ.Y);
                    var walkTo = new Vector3(seg.StartXZ.X, startY + WorldDraw3D.GroundLiftY, seg.StartXZ.Y);
                    WorldDraw3D.DrawOutlinedWorldSegment(drawList, in projection, origin, walkFrom, walkTo, guideCol, walkThick);
                }

                var isDrop = IsDescendingStateAction(in seg);
                var baseCol = WorldDraw3D.PackColor(isDrop ? StateDropAmberBase : StateRiseSkyBlueBase);
                var hiCol = WorldDraw3D.PackColor(isDrop ? StateDropAmberHighlight : StateRiseSkyBlueHighlight);
                var radius = Math.Clamp(seg.ActionMeta.TriggerRadiusYalms > 0.1f ? seg.ActionMeta.TriggerRadiusYalms : 0.90f, 0.55f, 2.0f);
                WorldDraw3D.DrawWorldRing(drawList, in projection, origin, seg.StartXZ, startY, radius, baseCol, 2.2f * scale);
                WorldDraw3D.DrawWorldVerticalChevrons(
                    drawList,
                    in projection,
                    origin,
                    seg.StartXZ,
                    startY,
                    baseCol,
                    hiCol,
                    rising: !isDrop,
                    snapshot.NowSec,
                    count: 3,
                    halfWidthYalms: 0.32f,
                    thickness: 2.1f * scale);
                WorldDraw3D.DrawWorldActionBadge(
                    drawList,
                    in projection,
                    origin,
                    new Vector3(seg.StartXZ.X, startY + 1.15f, seg.StartXZ.Y),
                    tag,
                    badgeRemSec,
                    baseCol,
                    pulseFactor,
                    new Vector2(0f, -14f * scale));
                break;
            }

            case TrajectoryMoveMode.DutyAction:
            {
                var isDrop = IsDescendingStateAction(in seg);
                var accentCol = WorldDraw3D.PackColor(isDrop ? StateDropAmberBase : StateRiseSkyBlueBase);
                var inPlace = IsInPlaceDutyAction(in seg, snapshot.SelfPosition);
                if (inPlace)
                {
                    // 原地特殊技能：严禁绘地面步行线，在玩家上方悬浮绘制带倒计时与紧迫度脉动的动作徽章。
                    var anchor = new Vector3(snapshot.SelfPosition.X, snapshot.SelfY + 1.2f, snapshot.SelfPosition.Y);
                    WorldDraw3D.DrawWorldActionBadge(
                        drawList,
                        in projection,
                        origin,
                        anchor,
                        tag,
                        badgeRemSec,
                        accentCol,
                        pulseFactor,
                        new Vector2(0f, -36f * scale));
                }
                else
                {
                    if (Vector2.DistanceSquared(prevXZ, seg.StartXZ) > 0.09f)
                    {
                        var walkFrom = new Vector3(prevXZ.X, startY + WorldDraw3D.GroundLiftY, prevXZ.Y);
                        var walkTo = new Vector3(seg.StartXZ.X, startY + WorldDraw3D.GroundLiftY, seg.StartXZ.Y);
                        WorldDraw3D.DrawOutlinedWorldSegment(drawList, in projection, origin, walkFrom, walkTo, guideCol, walkThick);
                    }

                    WorldDraw3D.DrawWorldActionBadge(
                        drawList,
                        in projection,
                        origin,
                        new Vector3(seg.StartXZ.X, startY + 1.0f, seg.StartXZ.Y),
                        tag,
                        badgeRemSec,
                        accentCol,
                        pulseFactor,
                        new Vector2(0f, -16f * scale));
                }
                break;
            }
        }
    }

    private static bool IsInPlaceDutyAction(in TrajectorySegment seg, Vector2 selfXZ) =>
        Vector2.DistanceSquared(seg.StartXZ, seg.EndXZ) <= 0.04f
        && Vector2.DistanceSquared(selfXZ, seg.StartXZ) <= 0.36f;

    private static bool IsDescendingStateAction(in TrajectorySegment seg) =>
        (seg.Flags & TrajectorySegmentFlags.IsStateDropAction) != 0
        || seg.ActionMeta.Tag is TraversalActionTag.ExitLevitate or TraversalActionTag.EnterSubmerge;

    private static float ResolveSegmentRemainingSec(RadarRenderSnapshot snapshot, in TrajectorySegment seg)
    {
        if (seg.DeadlineSec > 0f && float.IsFinite(seg.DeadlineSec))
            return MathF.Max(0f, seg.DeadlineSec - snapshot.NowSec);
        if (float.IsFinite(snapshot.EarliestThreatSec))
            return MathF.Max(0f, snapshot.EarliestThreatSec - snapshot.NowSec);
        return float.NaN;
    }

    private static void DrawFutureLookaheadSegments(
        ImDrawListPtr drawList,
        Vector2 origin,
        float scale,
        in WorldProjection projection,
        RadarRenderSnapshot snapshot,
        float groundY,
        bool showTraversal)
    {
        var segCount = Math.Clamp(snapshot.TrajectorySegmentCount, 0, RadarRenderSnapshot.MaxTrajectorySegments);
        if (segCount <= 0)
            return;

        var dashCol = WorldDraw3D.PackColor(FutureSkyCyan);
        var ringCol = WorldDraw3D.PackColor(FutureSkyCyanRing);
        var waitCol = WorldDraw3D.PackColor(UiColors.Warning with { W = 0.65f });
        var futureGoldBase = WorldDraw3D.PackColor(JumpSkyGoldBase with { W = 0.58f });
        var futureGoldHi = WorldDraw3D.PackColor(JumpSkyGoldHighlight with { W = 0.72f });
        var dashThick = 1.9f * scale;

        for (var i = 0; i < segCount; i++)
        {
            ref readonly var seg = ref snapshot.TrajectorySegments[i];
            if ((seg.Flags & TrajectorySegmentFlags.IsFutureLookahead) == 0)
                continue;
            if (seg.MoveMode is TrajectoryMoveMode.Knockback or TrajectoryMoveMode.Stop)
                continue;

            var sY = float.IsFinite(seg.StartY) ? seg.StartY : groundY;
            var eY = float.IsFinite(seg.EndY) ? seg.EndY : sY;

            if (seg.MoveMode == TrajectoryMoveMode.Wait)
            {
                WorldDraw3D.DrawWorldWaitDiamond(drawList, in projection, origin, seg.EndXZ, sY, 0.42f, waitCol, 1.6f * scale);
                continue;
            }

            if (showTraversal && seg.MoveMode == TrajectoryMoveMode.JumpPad)
            {
                var p0 = new Vector3(seg.StartXZ.X, sY, seg.StartXZ.Y);
                var p1 = new Vector3(seg.EndXZ.X, eY, seg.EndXZ.Y);
                var apex = seg.ArcApexLiftY > 0f && float.IsFinite(seg.ArcApexLiftY)
                    ? seg.ArcApexLiftY
                    : WorldDraw3D.ComputeDefaultArcApexLiftY(p0, p1);
                WorldDraw3D.DrawWorldParabolicArc(drawList, in projection, origin, p0, p1, apex, futureGoldBase, futureGoldHi, snapshot.NowSec, thickness: dashThick);
                continue;
            }

            var start3 = new Vector3(seg.StartXZ.X, sY + WorldDraw3D.GroundLiftY, seg.StartXZ.Y);
            var end3 = new Vector3(seg.EndXZ.X, eY + WorldDraw3D.GroundLiftY, seg.EndXZ.Y);
            WorldDraw3D.DrawWorldDashedSegment(drawList, in projection, origin, start3, end3, dashCol, dashThick);

            if ((seg.Flags & TrajectorySegmentFlags.IsTerminalOfStage) != 0)
                WorldDraw3D.DrawWorldRing(drawList, in projection, origin, seg.EndXZ, eY, 0.38f, ringCol, 1.6f * scale, segments: 20, outlineExtra: 1.8f);
        }
    }

    private static void DrawKnockbackChevrons(
        ImDrawListPtr drawList,
        Vector2 origin,
        float scale,
        in WorldProjection projection,
        RadarRenderSnapshot snapshot,
        float groundY)
    {
        var kbCount = Math.Clamp(snapshot.KnockbackCount, 0, RadarRenderSnapshot.MaxKnockbacks);
        if (kbCount <= 0)
            return;

        var nowSec = snapshot.NowSec;
        var pulse = 0.5f + (0.5f * MathF.Sin(nowSec * MathF.Tau * 2.8f));
        var hasEarliest = false;
        var earliestRemSec = 0f;

        for (var i = 0; i < kbCount; i++)
        {
            ref readonly var kb = ref snapshot.Knockbacks[i];
            if (kb.ImmunityState == KnockbackImmunityState.ImmuneCovered)
                continue;
            if (!float.IsFinite(kb.RemainingSec) || kb.RemainingSec > KnockbackDisplayHorizonSec)
                continue;

            if (!hasEarliest)
            {
                hasEarliest = true;
                earliestRemSec = kb.RemainingSec;
            }
            else if (kb.RemainingSec - earliestRemSec > KnockbackSimultaneousWindowSec)
            {
                break;
            }

            if (kb.LandingSafety == KnockbackLandingSafety.AmbiguousOrigin)
            {
                var warnCol = WorldDraw3D.PackColor(KbExpiringBase with { W = 0.70f + (0.28f * pulse) });
                WorldDraw3D.DrawWorldRing(drawList, in projection, origin, kb.OriginXZ, groundY, 0.85f, warnCol, 2.2f * scale);
                continue;
            }

            if (kb.LandingSafety == KnockbackLandingSafety.Safe)
            {
                uint baseCol;
                uint hiCol;
                if (kb.ImmunityState == KnockbackImmunityState.Unblockable)
                {
                    baseCol = WorldDraw3D.PackColor(KbUnblockableBase);
                    hiCol = WorldDraw3D.PackColor(KbUnblockableHighlight);
                }
                else if (kb.ImmunityState == KnockbackImmunityState.ImmunityExpiringBeforeImpact)
                {
                    var alphaScale = 0.72f + (0.28f * pulse);
                    baseCol = WorldDraw3D.PackColor(KbExpiringBase with { W = KbExpiringBase.W * alphaScale });
                    hiCol = WorldDraw3D.PackColor(KbExpiringHighlight with { W = alphaScale });
                }
                else
                {
                    baseCol = WorldDraw3D.PackColor(KbSafeBase);
                    hiCol = WorldDraw3D.PackColor(KbSafeHighlight);
                }

                WorldDraw3D.DrawWorldChevrons(
                    drawList,
                    in projection,
                    origin,
                    snapshot.SelfPosition,
                    kb.PredictedLandingXZ,
                    groundY,
                    baseCol,
                    hiCol,
                    nowSec,
                    thickness: 2.6f * scale);

                WorldDraw3D.DrawWorldRing(drawList, in projection, origin, kb.PredictedLandingXZ, groundY, 0.55f, baseCol, 2.1f * scale);
                if (kb.ImmunityState == KnockbackImmunityState.Unblockable)
                    WorldDraw3D.DrawWorldRing(drawList, in projection, origin, kb.PredictedLandingXZ, groundY, 0.88f, ScaleColorAlpha(hiCol, 0.75f), 1.6f * scale);

                continue;
            }

            // OutOfBounds 或 LandsInHazard：橙→珊瑚红危险人字纹 + 脉动危险 X + 警告圆环。
            var dangerEndXZ = Vector2.DistanceSquared(snapshot.SelfPosition, kb.ClampedLandingXZ) >= 0.04f
                ? kb.ClampedLandingXZ
                : kb.PredictedLandingXZ;
            var dangerBaseCol = WorldDraw3D.PackColor(KbDangerBase);
            var dangerHiCol = WorldDraw3D.PackColor(KbDangerHighlight);
            var dangerXCol = WorldDraw3D.PackColor(KbDangerCoral with { W = 0.65f + (0.35f * pulse) });

            WorldDraw3D.DrawWorldChevrons(
                drawList,
                in projection,
                origin,
                snapshot.SelfPosition,
                dangerEndXZ,
                groundY,
                dangerBaseCol,
                dangerHiCol,
                nowSec,
                thickness: 2.7f * scale);

            WorldDraw3D.DrawWorldDangerX(drawList, in projection, origin, dangerEndXZ, groundY, 0.65f, dangerXCol, 2.6f * scale);
            WorldDraw3D.DrawWorldRing(drawList, in projection, origin, dangerEndXZ, groundY, 0.78f, dangerXCol, 2.0f * scale);
            if (kb.ImmunityState == KnockbackImmunityState.Unblockable)
                WorldDraw3D.DrawWorldRing(drawList, in projection, origin, dangerEndXZ, groundY, 1.08f, ScaleColorAlpha(dangerBaseCol, 0.75f), 1.5f * scale);

            if (kb.HasTargetLanding)
            {
                // 仅在起跳安全点对应落点绘低透明参考小环，绝不叠画第二条人字纹链。
                var refCol = WorldDraw3D.PackColor(KbSafeBase with { W = 0.40f });
                WorldDraw3D.DrawWorldRing(drawList, in projection, origin, kb.TargetLandingXZ, groundY, 0.45f, refCol, 1.5f * scale, segments: 20, outlineExtra: 1.6f);
            }
        }
    }

    private static byte ResolveUrgencyTierCode(RadarRenderSnapshot snapshot)
    {
        var tierCode = (byte)snapshot.UrgencyTier;
        if (tierCode != WorldDraw3D.UrgencyNone)
            return tierCode;

        if (snapshot.IsUnavoidable)
            return WorldDraw3D.UrgencyUnavoidable;

        if (snapshot.PlanNeedsMove && !snapshot.NeedsMove)
            return WorldDraw3D.UrgencyPreviewHold;

        return WorldDraw3D.UrgencyComfortable;
    }

    private static uint ScaleColorAlpha(uint abgr, float factor)
    {
        var a = (abgr >> 24) & 0xFFu;
        var scaled = (uint)MathF.Round(Math.Clamp(a * factor, 0f, 255f));
        return (abgr & 0x00FF_FFFFu) | (scaled << 24);
    }
}
