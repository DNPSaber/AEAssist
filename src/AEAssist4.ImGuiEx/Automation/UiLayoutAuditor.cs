using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;

namespace AEAssist4.ImGuiEx.Automation;

/// <summary>
/// 纯托管布局与文案健康审计器：基于窗口快照与控件探针节点，检查窗口越界、零尺寸控件、
/// 横向溢出、同窗控件非预期重叠以及未解析的本地化键泄漏。
/// </summary>
public static partial class UiLayoutAuditor
{
    private const float ViewportTolerancePx = 4f;
    private const float MinInteractiveExtentPx = 4f;
    private const float HorizontalOverflowTolerancePx = 8f;
    private const float OverlapFractionThreshold = 0.25f;

    [GeneratedRegex(@"^[a-z][a-z0-9_]*\.[a-z0-9_.]+$", RegexOptions.Compiled)]
    private static partial Regex RawLocKeyPattern();

    [GeneratedRegex(@"^v?\d+(\.\d+)+$", RegexOptions.Compiled)]
    private static partial Regex VersionStringPattern();

    private static readonly string[] SafeDotExtensions =
    [
        ".json", ".dll", ".pdb", ".md", ".png", ".jpg", ".cs", ".exe", ".bat", ".ps1", ".txt", ".log", ".ini",
    ];

    private static readonly string[] SafeDotPrefixes =
    [
        "aeassist.",
        "http.",
        "https.",
        "github.",
        "gitee.",
    ];

    /// <summary>
    /// 对指定窗口范围执行完整布局审计，返回所有发现的异常列表。
    /// </summary>
    public static IReadOnlyList<UiLayoutAuditFinding> Audit(
        IReadOnlyList<UiWindowAuditInfo> windows,
        IReadOnlyList<UiWidgetNode> nodes,
        int viewportWidth,
        int viewportHeight,
        IReadOnlySet<string>? targetRootWindows = null)
        => Audit(windows, nodes, viewportWidth, viewportHeight, targetRootWindows, extraSafePrefixes: null);

    /// <summary>
    /// 对指定窗口范围执行完整布局审计，允许调用方注入业务侧合法点号前缀白名单（如职业键前缀）。
    /// </summary>
    public static IReadOnlyList<UiLayoutAuditFinding> Audit(
        IReadOnlyList<UiWindowAuditInfo> windows,
        IReadOnlyList<UiWidgetNode> nodes,
        int viewportWidth,
        int viewportHeight,
        IReadOnlySet<string>? targetRootWindows,
        IReadOnlyList<string>? extraSafePrefixes)
    {
        var findings = new List<UiLayoutAuditFinding>();
        var windowByName = new Dictionary<string, UiWindowAuditInfo>(windows.Count, StringComparer.Ordinal);
        for (var i = 0; i < windows.Count; i++)
        {
            var win = windows[i];
            if (!windowByName.TryAdd(win.Name, win))
            {
                findings.Add(new UiLayoutAuditFinding(
                    "DuplicateWindowName",
                    true,
                    win.Name,
                    $"Duplicate window name '{win.Name}' encountered in layout audit snapshot."));
                continue;
            }

            if (!win.Visible || win.IsChild)
                continue;
            if (targetRootWindows is not null && !targetRootWindows.Contains(win.Name))
                continue;

            AuditWindowInViewport(win, viewportWidth, viewportHeight, findings);
        }

        // 按所属直接窗口分组以便做同窗兄弟重叠检查。
        var interactiveByOwner = new Dictionary<string, List<UiWidgetNode>>(StringComparer.Ordinal);

        for (var i = 0; i < nodes.Count; i++)
        {
            var node = nodes[i];
            if (targetRootWindows is not null && !targetRootWindows.Contains(node.RootWindowName))
                continue;

            AuditUnresolvedLocKey(node, extraSafePrefixes, findings);

            if (!IsInteractiveRole(node.Role))
                continue;

            if (!node.Visible)
                continue;

            if (!IsFinite(node.Min) || !IsFinite(node.Max))
            {
                findings.Add(new UiLayoutAuditFinding(
                    "NonFiniteWidgetBounds",
                    true,
                    node.OwnerWindowName,
                    string.Create(CultureInfo.InvariantCulture,
                        $"Widget '{node.Role}:{node.RawId}' in '{node.OwnerWindowName}' has non-finite bounds [{node.Min.X},{node.Min.Y}..{node.Max.X},{node.Max.Y}].")));
                continue;
            }

            if (node.Width < MinInteractiveExtentPx || node.Height < MinInteractiveExtentPx)
            {
                findings.Add(new UiLayoutAuditFinding(
                    "ZeroSizeWidget",
                    true,
                    node.OwnerWindowName,
                    string.Create(CultureInfo.InvariantCulture,
                        $"Widget '{node.Role}:{node.RawId}' in '{node.OwnerWindowName}' has tiny/zero size {node.Width:F1}x{node.Height:F1}.")));
            }

            if (windowByName.TryGetValue(node.OwnerWindowName, out var ownerWin)
                && IsFinite(ownerWin.InnerMin) && IsFinite(ownerWin.InnerMax))
            {
                if (ownerWin.ScrollMax.X <= 1f)
                {
                    if (node.Max.X > ownerWin.InnerMax.X + HorizontalOverflowTolerancePx)
                    {
                        findings.Add(new UiLayoutAuditFinding(
                            "HorizontalOverflow",
                            true,
                            node.OwnerWindowName,
                            string.Create(CultureInfo.InvariantCulture,
                                $"Widget '{node.Role}:{node.RawId}' Max.X ({node.Max.X:F1}) overflows owner '{node.OwnerWindowName}' InnerMax.X ({ownerWin.InnerMax.X:F1}).")));
                    }
                    else if (node.Min.X < ownerWin.InnerMin.X - HorizontalOverflowTolerancePx)
                    {
                        findings.Add(new UiLayoutAuditFinding(
                            "HorizontalOverflow",
                            true,
                            node.OwnerWindowName,
                            string.Create(CultureInfo.InvariantCulture,
                                $"Widget '{node.Role}:{node.RawId}' Min.X ({node.Min.X:F1}) overflows owner '{node.OwnerWindowName}' InnerMin.X ({ownerWin.InnerMin.X:F1}).")));
                    }
                }

                if (ownerWin.ScrollMax.Y <= 1f
                    && node.Max.Y > ownerWin.InnerMax.Y + HorizontalOverflowTolerancePx)
                {
                    findings.Add(new UiLayoutAuditFinding(
                        "VerticalOverflow",
                        true,
                        node.OwnerWindowName,
                        string.Create(CultureInfo.InvariantCulture,
                            $"Widget '{node.Role}:{node.RawId}' Max.Y ({node.Max.Y:F1}) overflows non-scrolling owner '{node.OwnerWindowName}' InnerMax.Y ({ownerWin.InnerMax.Y:F1}).")));
                }
            }

            if (!interactiveByOwner.TryGetValue(node.OwnerWindowName, out var siblings))
            {
                siblings = new List<UiWidgetNode>(16);
                interactiveByOwner[node.OwnerWindowName] = siblings;
            }
            siblings.Add(node);
        }

        foreach (var (owner, siblings) in interactiveByOwner)
            AuditSiblingOverlaps(owner, siblings, findings);

        return findings;
    }

    /// <summary>判断文本是否看起来像未本地化解析的原始 i18n 键名。</summary>
    public static bool LooksLikeUnresolvedLocKey(string? text)
        => LooksLikeUnresolvedLocKey(text, extraSafePrefixes: null);

    /// <summary>判断文本是否看起来像未本地化解析的原始 i18n 键名（支持附加合法前缀白名单）。</summary>
    public static bool LooksLikeUnresolvedLocKey(string? text, IReadOnlyList<string>? extraSafePrefixes)
    {
        if (string.IsNullOrWhiteSpace(text))
            return false;

        var trimmed = text.Trim();
        if (trimmed.StartsWith('[') && trimmed.EndsWith(']') && trimmed.Length > 2)
            trimmed = trimmed[1..^1].Trim();

        if (VersionStringPattern().IsMatch(trimmed))
            return false;

        if (!RawLocKeyPattern().IsMatch(trimmed))
            return false;

        for (var i = 0; i < SafeDotExtensions.Length; i++)
        {
            if (trimmed.EndsWith(SafeDotExtensions[i], StringComparison.OrdinalIgnoreCase))
                return false;
        }

        for (var i = 0; i < SafeDotPrefixes.Length; i++)
        {
            if (trimmed.StartsWith(SafeDotPrefixes[i], StringComparison.OrdinalIgnoreCase))
                return false;
        }

        if (extraSafePrefixes is not null)
        {
            for (var i = 0; i < extraSafePrefixes.Count; i++)
            {
                var prefix = extraSafePrefixes[i];
                if (!string.IsNullOrEmpty(prefix) && trimmed.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    return false;
            }
        }

        return true;
    }

    /// <summary>判断控件角色是否属于需要防重叠与尺寸校验的可交互控件。</summary>
    public static bool IsInteractiveRole(UiWidgetRole role) => role is not (
        UiWidgetRole.Window
        or UiWidgetRole.Card
        or UiWidgetRole.ContextMenu
        or UiWidgetRole.Text
        or UiWidgetRole.Badge
        or UiWidgetRole.Metric);

    private static void AuditWindowInViewport(
        UiWindowAuditInfo win,
        int viewportWidth,
        int viewportHeight,
        List<UiLayoutAuditFinding> findings)
    {
        if (!IsFinite(win.Pos) || !IsFinite(win.Size))
        {
            findings.Add(new UiLayoutAuditFinding(
                "WindowOutOfViewport",
                true,
                win.Name,
                $"Window '{win.Name}' has non-finite bounds [{win.Pos.X},{win.Pos.Y} / {win.Size.X},{win.Size.Y}]."));
            return;
        }

        var right = win.Pos.X + win.Size.X;
        var bottom = win.Pos.Y + win.Size.Y;
        if (win.Pos.X < -ViewportTolerancePx
            || win.Pos.Y < -ViewportTolerancePx
            || right > viewportWidth + ViewportTolerancePx
            || bottom > viewportHeight + ViewportTolerancePx)
        {
            findings.Add(new UiLayoutAuditFinding(
                "WindowOutOfViewport",
                true,
                win.Name,
                string.Create(CultureInfo.InvariantCulture,
                    $"Window '{win.Name}' bounds [{win.Pos.X:F0},{win.Pos.Y:F0}..{right:F0},{bottom:F0}] exceed viewport {viewportWidth}x{viewportHeight}.")));
        }
    }

    private static void AuditUnresolvedLocKey(
        UiWidgetNode node,
        IReadOnlyList<string>? extraSafePrefixes,
        List<UiLayoutAuditFinding> findings)
    {
        if (LooksLikeUnresolvedLocKey(node.Label, extraSafePrefixes))
        {
            findings.Add(new UiLayoutAuditFinding(
                "UnresolvedLocKey",
                true,
                node.OwnerWindowName,
                $"Widget '{node.Role}:{node.RawId}' displays suspected raw localization key '{node.Label}'."));
            return;
        }

        if (node.Role is UiWidgetRole.Badge or UiWidgetRole.Combo or UiWidgetRole.Metric
            && LooksLikeUnresolvedLocKey(node.ValueText, extraSafePrefixes))
        {
            findings.Add(new UiLayoutAuditFinding(
                "UnresolvedLocKey",
                true,
                node.OwnerWindowName,
                $"{node.Role} '{node.RawId}' displays suspected raw localization key '{node.ValueText}'."));
        }
    }

    private static bool IsFinite(Vector2 value)
        => float.IsFinite(value.X) && float.IsFinite(value.Y);

    private static void AuditSiblingOverlaps(
        string owner,
        List<UiWidgetNode> siblings,
        List<UiLayoutAuditFinding> findings)
    {
        for (var i = 0; i < siblings.Count; i++)
        {
            var a = siblings[i];
            if (!TryClipToWindow(a, out var aMin, out var aMax))
                continue;
            var areaA = (aMax.X - aMin.X) * (aMax.Y - aMin.Y);
            if (areaA <= 1f)
                continue;

            for (var j = i + 1; j < siblings.Count; j++)
            {
                var b = siblings[j];
                if (!TryClipToWindow(b, out var bMin, out var bMax))
                    continue;
                var areaB = (bMax.X - bMin.X) * (bMax.Y - bMin.Y);
                if (areaB <= 1f)
                    continue;

                var interW = MathF.Min(aMax.X, bMax.X) - MathF.Max(aMin.X, bMin.X);
                var interH = MathF.Min(aMax.Y, bMax.Y) - MathF.Max(aMin.Y, bMin.Y);
                if (interW <= 0f || interH <= 0f)
                    continue;

                var overlapRatio = (interW * interH) / MathF.Min(areaA, areaB);
                if (overlapRatio > OverlapFractionThreshold)
                {
                    findings.Add(new UiLayoutAuditFinding(
                        "SiblingOverlap",
                        true,
                        owner,
                        string.Create(CultureInfo.InvariantCulture,
                            $"Widgets '{a.Role}:{a.RawId}' and '{b.Role}:{b.RawId}' overlap by {overlapRatio:P0} in '{owner}'.")));
                }
            }
        }
    }

    private static bool TryClipToWindow(UiWidgetNode node, out Vector2 min, out Vector2 max)
    {
        min = Vector2.Max(node.Min, node.ClipMin);
        max = Vector2.Min(node.Max, node.ClipMax);
        return max.X - min.X > 1f && max.Y - min.Y > 1f;
    }
}
