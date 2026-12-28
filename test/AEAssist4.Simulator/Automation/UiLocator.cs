using System.Numerics;
using System.Text;
using AEAssist4.ImGuiEx.Automation;
using Dalamud.Bindings.ImGui;

namespace AEAssist4.Simulator.Automation;

// Playwright 风格流畅控件定位器：支持按窗口、角色、标签与稳定 ID 查找、自动滚入视口、合成键鼠交互与状态断言。
internal sealed class UiLocator
{
    private readonly UiTestSession _session;
    private readonly string? _rootSelector;
    private readonly UiWidgetRole? _role;
    private readonly string? _labelExact;
    private readonly string? _labelContains;
    private readonly string? _idContains;
    private readonly string? _idEndsWith;
    private readonly int? _nth;
    private readonly bool? _onlyPopups;
    private readonly string? _ownerContains;
    private readonly string? _valueText;

    public UiLocator(
        UiTestSession session,
        string? rootSelector = null,
        UiWidgetRole? role = null,
        string? labelExact = null,
        string? labelContains = null,
        string? idContains = null,
        string? idEndsWith = null,
        int? nth = null,
        bool? onlyPopups = null,
        string? ownerContains = null,
        string? valueText = null)
    {
        _session = session;
        _rootSelector = rootSelector;
        _role = role;
        _labelExact = labelExact;
        _labelContains = labelContains;
        _idContains = idContains;
        _idEndsWith = idEndsWith;
        _nth = nth;
        _onlyPopups = onlyPopups;
        _ownerContains = ownerContains;
        _valueText = valueText;
    }

    public UiLocator InWindow(string rootSelector) => With(rootSelector: rootSelector);
    public UiLocator OfRole(UiWidgetRole role) => With(role: role);
    public UiLocator WithLabel(string exactLabel) => With(labelExact: exactLabel);
    public UiLocator WithLabelContains(string substring) => With(labelContains: substring);
    public UiLocator WithId(string idSubstring) => With(idContains: idSubstring);
    public UiLocator WithIdEndsWith(string idSuffix) => With(idEndsWith: idSuffix);
    public UiLocator InChild(string ownerSubstring) => With(ownerContains: ownerSubstring);
    public UiLocator WithValueText(string valueText) => With(valueText: valueText);
    public UiLocator At(int index) => With(nth: index);
    public UiLocator InPopup(bool onlyPopups = true) => With(onlyPopups: onlyPopups);

    private UiLocator With(
        string? rootSelector = null,
        UiWidgetRole? role = null,
        string? labelExact = null,
        string? labelContains = null,
        string? idContains = null,
        string? idEndsWith = null,
        int? nth = null,
        bool? onlyPopups = null,
        string? ownerContains = null,
        string? valueText = null)
        => new(
            _session,
            rootSelector ?? _rootSelector,
            role ?? _role,
            labelExact ?? _labelExact,
            labelContains ?? _labelContains,
            idContains ?? _idContains,
            idEndsWith ?? _idEndsWith,
            nth ?? _nth,
            onlyPopups ?? _onlyPopups,
            ownerContains ?? _ownerContains,
            valueText ?? _valueText);

    /// <summary>返回当前帧匹配的所有语义节点。</summary>
    public IReadOnlyList<UiWidgetNode> ResolveAll()
    {
        var nodes = _session.CurrentNodes;
        var matches = new List<UiWidgetNode>();
        for (var i = 0; i < nodes.Count; i++)
        {
            var node = nodes[i];
            if (!Matches(node))
                continue;
            matches.Add(node);
        }
        return matches;
    }

    /// <summary>解析目标节点（未显式指定 <c>At(n)</c> 时取首个匹配项；未找到时抛出含候选列表的诊断异常）。</summary>
    public UiWidgetNode ResolveOne()
    {
        var matches = ResolveAll();
        var index = _nth ?? 0;
        if (matches.Count > index && index >= 0)
            return matches[index];

        var sb = new StringBuilder();
        sb.Append($"Locator {Describe()} matched {matches.Count} node(s) (requested index {index}). Available nodes in scope:");
        var shown = 0;
        foreach (var node in _session.CurrentNodes)
        {
            if (_rootSelector is not null && !MatchesWindow(node.RootWindowName, _rootSelector))
                continue;
            if (shown++ >= 25)
            {
                sb.Append(" ...");
                break;
            }
            sb.Append($"\n  - [{node.Role}] label='{node.Label}' raw='{node.RawId}' root='{node.RootWindowName}' vis={node.Visible} popup={node.IsPopup}");
        }
        throw new InvalidOperationException(sb.ToString());
    }

    public UiWidgetNode ExpectVisible()
    {
        var node = ScrollIntoView();
        if (!node.Visible)
            throw new InvalidOperationException($"Expected {Describe()} to be visible, but Visible=false.");
        return node;
    }

    public void ExpectNotVisible()
    {
        var matches = ResolveAll();
        for (var i = 0; i < matches.Count; i++)
        {
            if (matches[i].Visible)
                throw new InvalidOperationException($"Expected {Describe()} not to be visible, but found '{matches[i].RawId}' visible.");
        }
    }

    public void ExpectCount(int expectedCount)
    {
        var actual = ResolveAll().Count;
        if (actual != expectedCount)
            throw new InvalidOperationException($"Expected count {expectedCount} for {Describe()}, but found {actual}.");
    }

    public void ExpectChecked(bool expectedChecked)
    {
        var node = ResolveOne();
        if (node.Checked != expectedChecked)
            throw new InvalidOperationException($"Expected {Describe()} Checked={expectedChecked}, but was '{node.Checked?.ToString() ?? "<null>"}'.");
    }

    /// <summary>若控件被垂直滚动区或祖先 ChildWindow 裁切，沿着父链向上滚动使其进入可见视口。</summary>
    public UiWidgetNode ScrollIntoView()
    {
        var node = ResolveOne();
        if (string.IsNullOrEmpty(node.OwnerWindowName))
            return node;

        var clipH = node.ClipMax.Y - node.ClipMin.Y;
        var margin = MathF.Min(10f, MathF.Max(2f, clipH * 0.2f));
        var needsScroll = !node.Visible
            || (clipH > 8f && (node.Center.Y < node.ClipMin.Y + margin || node.Center.Y > node.ClipMax.Y - margin));
        if (!needsScroll)
            return node;

        if (ImGuiWindowInspector.ScrollAncestorsToReveal(node.OwnerWindowName, node.Center.Y))
        {
            _session.StepFrame(2);
            return ResolveOne();
        }

        return node;
    }

    public void Hover()
    {
        var node = PrepareForPointer();
        var target = ComputeSafeClickPoint(node);
        _session.Input.MoveMouse(target);
        _session.StepFrame(2);
    }

    public void Click() => ClickButton(ImGuiMouseButton.Left);

    public void RightClick() => ClickButton(ImGuiMouseButton.Right);

    public void Fill(string text, bool pressEnter = true)
    {
        var node = PrepareForPointer();
        var target = ComputeSafeClickPoint(node);
        PerformPointerClick(target, ImGuiMouseButton.Left);

        _session.Input.Key(ImGuiKey.LeftCtrl, true);
        _session.Input.Key(ImGuiKey.A, true);
        _session.StepFrame(1);
        _session.Input.Key(ImGuiKey.A, false);
        _session.Input.Key(ImGuiKey.LeftCtrl, false);
        _session.StepFrame(1);

        _session.Input.Key(ImGuiKey.Backspace, true);
        _session.StepFrame(1);
        _session.Input.Key(ImGuiKey.Backspace, false);
        _session.StepFrame(1);

        if (!string.IsNullOrEmpty(text))
        {
            _session.Input.TypeText(text);
            _session.StepFrame(1);
        }

        if (pressEnter)
        {
            _session.Input.Key(ImGuiKey.Enter, true);
            _session.StepFrame(1);
            _session.Input.Key(ImGuiKey.Enter, false);
            _session.StepFrame(2);
        }
        else
        {
            _session.StepFrame(1);
        }
    }

    /// <summary>通过 ImGui 原生 Ctrl+LeftClick 进入数值滑杆/拖动条文本直输态并提交新值。</summary>
    public void SetSlider(string numericText)
    {
        var node = PrepareForPointer();
        var target = ComputeSliderClickPoint(node);

        _session.Input.MoveMouse(target);
        _session.Input.Key(ImGuiKey.LeftCtrl, true);
        _session.StepFrame(1);

        _session.Input.MouseButton(ImGuiMouseButton.Left, true);
        _session.StepFrame(1);
        _session.Input.MouseButton(ImGuiMouseButton.Left, false);
        _session.StepFrame(1);

        _session.Input.Key(ImGuiKey.LeftCtrl, false);
        _session.StepFrame(1);

        _session.Input.Key(ImGuiKey.LeftCtrl, true);
        _session.Input.Key(ImGuiKey.A, true);
        _session.StepFrame(1);
        _session.Input.Key(ImGuiKey.A, false);
        _session.Input.Key(ImGuiKey.LeftCtrl, false);
        _session.StepFrame(1);

        _session.Input.TypeText(numericText);
        _session.StepFrame(1);
        _session.Input.Key(ImGuiKey.Enter, true);
        _session.StepFrame(1);
        _session.Input.Key(ImGuiKey.Enter, false);
        _session.StepFrame(2);
    }

    /// <summary>展开下拉框并点击匹配的弹出列表项。</summary>
    public void SelectCombo(string optionTextOrSubstring)
    {
        Click();

        var popupWindow = _session.CurrentWindows.FirstOrDefault(w => w.Visible && w.IsPopup);
        if (popupWindow is null)
            throw new InvalidOperationException($"Combo {Describe()} did not open a visible popup window.");

        var exact = new UiLocator(_session, rootSelector: popupWindow.Name, role: UiWidgetRole.Selectable, labelExact: optionTextOrSubstring, onlyPopups: true);
        if (exact.ResolveAll().Count > 0)
        {
            exact.Click();
            return;
        }

        var partial = new UiLocator(_session, rootSelector: popupWindow.Name, role: UiWidgetRole.Selectable, labelContains: optionTextOrSubstring, onlyPopups: true);
        partial.Click();
    }

    private void ClickButton(ImGuiMouseButton button)
    {
        var node = PrepareForPointer();
        var target = ComputeSafeClickPoint(node);
        PerformPointerClick(target, button);
    }

    private UiWidgetNode PrepareForPointer()
    {
        var node = ResolveOne();
        if (!string.IsNullOrEmpty(node.RootWindowName))
        {
            ImGuiWindowInspector.BringToFront(node.RootWindowName);
            _session.StepFrame(1);
            node = ResolveOne();
        }

        node = ScrollIntoView();
        if (!node.Visible)
            throw new InvalidOperationException($"Target {Describe()} is not visible after scroll.");
        if (!node.Enabled)
            throw new InvalidOperationException($"Target {Describe()} is disabled.");
        if (node.Width < 2f || node.Height < 2f)
            throw new InvalidOperationException($"Target {Describe()} has zero/tiny dimensions {node.Width:F1}x{node.Height:F1}.");
        return node;
    }

    private void PerformPointerClick(Vector2 screenPos, ImGuiMouseButton button)
    {
        _session.Input.MoveMouse(screenPos);
        _session.StepFrame(1);
        _session.Input.MouseButton(button, true);
        _session.StepFrame(1);
        _session.Input.MouseButton(button, false);
        _session.StepFrame(2);
    }

    private static Vector2 ComputeSafeClickPoint(UiWidgetNode node)
    {
        var min = Vector2.Max(node.Min, node.ClipMin);
        var max = Vector2.Min(node.Max, node.ClipMax);
        if (max.X - min.X >= 4f && max.Y - min.Y >= 4f)
            return new Vector2((min.X + max.X) * 0.5f, (min.Y + max.Y) * 0.5f);
        return node.Center;
    }

    // ImGui 滑杆/拖动条的可交互区域在控件左侧、文字标签在右侧；取靠左偏移确保长英文标签下仍点中滑杆本体。
    private static Vector2 ComputeSliderClickPoint(UiWidgetNode node)
    {
        var min = Vector2.Max(node.Min, node.ClipMin);
        var max = Vector2.Min(node.Max, node.ClipMax);
        var width = max.X - min.X;
        if (width >= 4f && max.Y - min.Y >= 4f)
            return new Vector2(min.X + MathF.Min(width * 0.25f, 36f), (min.Y + max.Y) * 0.5f);
        return node.Center;
    }

    private bool Matches(UiWidgetNode node)
    {
        if (_onlyPopups is { } popupFilter && node.IsPopup != popupFilter)
            return false;
        if (_rootSelector is not null && !MatchesWindow(node.RootWindowName, _rootSelector))
            return false;
        if (_ownerContains is not null && !node.OwnerWindowName.Contains(_ownerContains, StringComparison.Ordinal))
            return false;
        if (_valueText is not null && !string.Equals(node.ValueText, _valueText, StringComparison.Ordinal))
            return false;
        if (_role is { } role && node.Role != role)
            return false;
        if (_labelExact is not null && !string.Equals(node.Label, _labelExact, StringComparison.Ordinal))
            return false;
        if (_labelContains is not null && !node.Label.Contains(_labelContains, StringComparison.OrdinalIgnoreCase))
            return false;
        if (_idContains is not null && !node.RawId.Contains(_idContains, StringComparison.OrdinalIgnoreCase))
            return false;
        if (_idEndsWith is not null && !node.RawId.EndsWith(_idEndsWith, StringComparison.OrdinalIgnoreCase))
            return false;
        return true;
    }

    private static bool MatchesWindow(string rootWindowName, string selector)
    {
        if (string.Equals(rootWindowName, selector, StringComparison.Ordinal))
            return true;
        var stripped = UiAutomationProbe.StripLabel(rootWindowName);
        if (string.Equals(stripped, selector, StringComparison.Ordinal))
            return true;
        return rootWindowName.Contains(selector, StringComparison.OrdinalIgnoreCase)
            || stripped.Contains(selector, StringComparison.OrdinalIgnoreCase);
    }

    private string Describe()
    {
        var parts = new List<string>();
        if (_rootSelector is not null) parts.Add($"root='{_rootSelector}'");
        if (_ownerContains is not null) parts.Add($"owner~='{_ownerContains}'");
        if (_valueText is not null) parts.Add($"value='{_valueText}'");
        if (_role is not null) parts.Add($"role={_role}");
        if (_labelExact is not null) parts.Add($"label='{_labelExact}'");
        if (_labelContains is not null) parts.Add($"label~='{_labelContains}'");
        if (_idContains is not null) parts.Add($"id~='{_idContains}'");
        if (_idEndsWith is not null) parts.Add($"id$='{_idEndsWith}'");
        if (_nth is not null) parts.Add($"at={_nth}");
        if (_onlyPopups is not null) parts.Add($"popup={_onlyPopups}");
        return $"Locator({string.Join(", ", parts)})";
    }
}
