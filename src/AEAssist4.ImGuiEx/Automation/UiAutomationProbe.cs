using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace AEAssist4.ImGuiEx.Automation;

/// <summary>
/// 零生产开销的 ImGui 语义化自动化探针。
/// 默认关闭（仅一次静态布尔分支，生产与零分配基准下零堆分配）；在模拟器自动化测试期间开启以采集控件树。
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("AEAssist4", "AEAS0011", Justification = "UI-thread-only probe buffers; Enabled and published snapshot use volatile read/write.")]
public static class UiAutomationProbe
{
    private static readonly List<UiWidgetNode> RecordedNodes = new(256);
    private static UiWidgetNode[] _publishedNodes = [];
    private static int _orderCounter;
    private static volatile bool _enabled;
    private static volatile bool _pendingDisable;

    /// <summary>是否开启语义节点采集。默认 false；关闭时延迟到帧边界安全清空缓冲，避免跨线程竞争。</summary>
    public static bool Enabled
    {
        get => _enabled;
        set
        {
            if (value)
            {
                _pendingDisable = false;
                _enabled = true;
            }
            else
            {
                _enabled = false;
                _pendingDisable = true;
                Volatile.Write(ref _publishedNodes, []);
            }
        }
    }

    /// <summary>可选的窗口上下文提供器异常回调（供测试宿主记录排查）。</summary>
    public static Action<Exception>? OnContextProviderError { get; set; }

    /// <summary>
    /// 当前绘制窗口上下文提供器；由测试宿主在 ImGui 上下文内注入。
    /// 为 null 或调用抛异常时安全回退到空上下文。
    /// </summary>
    public static Func<UiWindowContext>? WindowContextProvider { get; set; }

    /// <summary>最近一次 <see cref="EndFrame"/> 发布的不可变控件节点快照。</summary>
    public static IReadOnlyList<UiWidgetNode> Nodes => Volatile.Read(ref _publishedNodes);

    /// <summary>在每帧开始绘制 UI 前清空上一帧采集缓冲。</summary>
    public static void BeginFrame()
    {
        RecordedNodes.Clear();
        _orderCounter = 0;
        if (!_enabled || _pendingDisable)
        {
            _pendingDisable = false;
            Volatile.Write(ref _publishedNodes, []);
        }
    }

    /// <summary>在每帧结束绘制 UI 后发布不可变节点快照并清空采集缓冲；未开启时清空保留快照。</summary>
    public static void EndFrame()
    {
        if (!_enabled || _pendingDisable || RecordedNodes.Count == 0)
        {
            _pendingDisable = false;
            Volatile.Write(ref _publishedNodes, []);
            RecordedNodes.Clear();
            return;
        }

        Volatile.Write(ref _publishedNodes, RecordedNodes.ToArray());
        RecordedNodes.Clear();
    }

    /// <summary>规范化拼接可见标签与控件 ID（<paramref name="id"/> 未以 <c>##</c> 开头时自动补齐）。</summary>
    public static string CombineRawId(string label, string id)
    {
        if (string.IsNullOrEmpty(id))
            return label;
        return id.StartsWith("##", StringComparison.Ordinal)
            ? string.Concat(label, id)
            : string.Concat(label, "##", id);
    }

    /// <summary>剥离 ImGui 标签中的 `##` / `###` 稳定 ID 后缀，返回用户可见文本。</summary>
    public static string StripLabel(string? raw)
        => AEAssist4.ImGuiEx.Primitives.UiText.VisibleSpan(raw).ToString();

    /// <summary>采集刚提交给 ImGui 的上一个控件状态与矩形。</summary>
    public static void RecordLastItem(
        UiWidgetRole role,
        string rawLabel,
        bool? isChecked = null,
        string? valueText = null,
        bool enabled = true,
        bool stripId = true)
    {
        if (!Enabled)
            return;

        var min = ImGui.GetItemRectMin();
        var max = ImGui.GetItemRectMax();
        var id = ImGuiP.GetItemID();
        var hovered = ImGui.IsItemHovered();
        var active = ImGui.IsItemActive();
        var visible = ImGui.IsItemVisible();
        var effectiveEnabled = enabled && ImGui.GetCurrentContext().DisabledStackSize == 0;

        AppendNode(
            role,
            rawLabel,
            stripId ? StripLabel(rawLabel) : rawLabel,
            min,
            max,
            id,
            hovered,
            active,
            visible,
            effectiveEnabled,
            isChecked,
            valueText);
    }

    /// <summary>采集自定义绘制控件（如 DrawList 胶囊、卡片、自定义分段页签等）的语义与几何矩形。</summary>
    public static void RecordCustom(
        UiWidgetRole role,
        string rawLabel,
        Vector2 min,
        Vector2 max,
        uint imguiId = 0,
        bool hovered = false,
        bool active = false,
        bool visible = true,
        bool enabled = true,
        bool? isChecked = null,
        string? valueText = null,
        bool stripId = true)
    {
        if (!Enabled)
            return;

        AppendNode(
            role,
            rawLabel,
            stripId ? StripLabel(rawLabel) : rawLabel,
            min,
            max,
            imguiId,
            hovered,
            active,
            visible,
            enabled,
            isChecked,
            valueText);
    }

    private static void AppendNode(
        UiWidgetRole role,
        string rawId,
        string visibleLabel,
        Vector2 min,
        Vector2 max,
        uint imguiId,
        bool hovered,
        bool active,
        bool visible,
        bool enabled,
        bool? isChecked,
        string? valueText)
    {
        // 同一控件在同一位置被封装与外层重复调用 RecordLastItem 时去重，防止布局审计器误报自身重叠。
        if (imguiId != 0 && RecordedNodes.Count > 0)
        {
            var last = RecordedNodes[^1];
            if (last.ImGuiId == imguiId
                && last.Role == role
                && string.Equals(last.RawId, rawId, StringComparison.Ordinal)
                && last.Min == min
                && last.Max == max)
            {
                return;
            }
        }

        UiWindowContext context;
        if (WindowContextProvider is { } provider)
        {
            try
            {
                context = provider();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"UiAutomationProbe.WindowContextProvider failed: {ex.Message}");
                OnContextProviderError?.Invoke(ex);
                context = new UiWindowContext(string.Empty, string.Empty, min, max, false);
            }
        }
        else
        {
            context = new UiWindowContext(string.Empty, string.Empty, min, max, false);
        }

        RecordedNodes.Add(new UiWidgetNode(
            _orderCounter++,
            context.RootWindowName,
            context.OwnerWindowName,
            role,
            rawId,
            visibleLabel,
            imguiId,
            min,
            max,
            context.ClipMin,
            context.ClipMax,
            hovered,
            active,
            visible,
            enabled,
            isChecked,
            valueText,
            context.IsPopup));
    }
}
