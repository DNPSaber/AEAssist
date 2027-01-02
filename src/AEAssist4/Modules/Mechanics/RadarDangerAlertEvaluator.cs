using System.Numerics;
using AEAssist4.ImGuiEx.Safety;

namespace AEAssist4.Mechanics;

/// <summary>战术雷达危险高亮判定结果（玩家身处危险区 / 即将因机制处理失误受到高伤害）。</summary>
internal readonly record struct RadarDangerAlert(bool InsideHazard, bool ImminentHighDamage)
{
    /// <summary>是否需要显示雷达危险外框高亮。</summary>
    public bool IsActive => InsideHazard || ImminentHighDamage;
}

/// <summary>从现有雷达渲染快照纯逻辑推导危险高亮状态，不依赖 ImGui 上下文且零堆分配。</summary>
internal static class RadarDangerAlertEvaluator
{
    private const float MaxKnockbackWarningRemainingSec = 8f;
    private const float WindowBorderInsetLogical = 1.5f;
    private const float WindowBorderStrokeLogical = 2.4f;
    private const float WindowBorderGlowLogical = 6.5f;

    /// <summary>判断快照是否包含可高亮的场地范围边框（多岛屿、有界场地或已学习死亡墙）。</summary>
    public static bool HasBoundedArenaBorder(RadarRenderSnapshot? snapshot)
    {
        if (snapshot is null)
            return false;

        return snapshot.IslandCount > 0
            || !snapshot.Arena.IsUnbounded
            || !snapshot.LearnedDeathwall.IsUnbounded;
    }

    /// <summary>评估当前快照是否处于需要外框高亮的危险状态。</summary>
    public static RadarDangerAlert Evaluate(RadarRenderSnapshot? snapshot)
    {
        if (snapshot is null)
            return default;

        var insideHazard = false;
        var hazardCount = Math.Clamp(snapshot.HazardCount, 0, RadarRenderSnapshot.MaxHazards);
        for (var i = 0; i < hazardCount; i++)
        {
            ref readonly var item = ref snapshot.Hazards[i];
            if (item.RemainingSec <= 0f || item.Primitive.DangerWeight <= 0f)
                continue;
            // 自身携带的点名/分散圆随玩家移动，正确分散时 SDF 依然为负，跳过以免整个读条周期常驻误报。
            if (item.Primitive.Certainty == HazardCertainty.SelfOwnedDynamic)
                continue;

            // SignedDistanceAt 已处理移动原语与反向安全区，负值即玩家当前站在危险几何内部。
            var sdf = item.Primitive.SignedDistanceAt(snapshot.SelfPosition, snapshot.NowSec);
            if (float.IsFinite(sdf) && sdf < 0f)
            {
                insideHazard = true;
                break;
            }
        }

        return new RadarDangerAlert(insideHazard, HasImminentHighDamage(snapshot));
    }

    /// <summary>外框高亮主描边颜色（使用统一语义错误色，非危险态不参与绘制）。</summary>
    public static Vector4 ResolveStrokeColor() => UiColors.Error with { W = 0.96f };

    /// <summary>外框高亮柔和光晕颜色，增强余光辨识度且不遮挡内部机制图形。</summary>
    public static Vector4 ResolveGlowColor() => UiColors.Error with { W = 0.24f };

    /// <summary>外框高亮线宽与内缩（供无头测试校验 DPI 缩放口径）。</summary>
    public static (float StrokeThickness, float GlowThickness, float Inset) ComputeWindowBorderMetrics(float scale)
    {
        var safeScale = float.IsFinite(scale) && scale > 0f ? scale : 1f;
        return (
            WindowBorderStrokeLogical * safeScale,
            WindowBorderGlowLogical * safeScale,
            WindowBorderInsetLogical * safeScale);
    }

    private static bool HasImminentHighDamage(RadarRenderSnapshot snapshot)
    {
        // 求解器无法给出可行逃生解、紧急断读条，或步行余量已跌破死线，代表常规走位已难以避免受击。
        if (snapshot.IsUnavoidable
            || snapshot.LastTier == SolveTier.Unavoidable
            || snapshot.UrgencyTier == GuideUrgencyTier.Unavoidable
            || snapshot.MustInterruptCast
            || (snapshot.NeedsMove && float.IsFinite(snapshot.SlackToDeadlineSec) && snapshot.SlackToDeadlineSec < 0f))
        {
            return true;
        }

        // 未被防击退覆盖且即将把玩家推入出界/危险落点时，属于高伤害或即死风险。
        var knockbackCount = Math.Clamp(snapshot.KnockbackCount, 0, RadarRenderSnapshot.MaxKnockbacks);
        for (var i = 0; i < knockbackCount; i++)
        {
            ref readonly var kb = ref snapshot.Knockbacks[i];
            if (kb.ImmunityState == KnockbackImmunityState.ImmuneCovered
                || kb.RemainingSec <= 0f
                || !float.IsFinite(kb.RemainingSec)
                || kb.RemainingSec > MaxKnockbackWarningRemainingSec)
            {
                continue;
            }

            if (kb.LandingSafety is KnockbackLandingSafety.OutOfBounds
                or KnockbackLandingSafety.LandsInHazard
                or KnockbackLandingSafety.AmbiguousOrigin)
            {
                return true;
            }
        }

        return false;
    }
}
