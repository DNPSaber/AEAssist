using AEAssist4.Framework.MemApi;

namespace AEAssist4.Simulator.Mocks;

/// <summary>IMemApiEventDialog 的离线模拟实现：区分交互前就打开的无关确认框与交互后弹出的确认框。</summary>
public sealed class MockMemApiEventDialog : IMemApiEventDialog
{
    private bool _isIgnored;

    /// <summary>当前是否有确认框打开（不论来源）。</summary>
    public bool IsVisible { get; private set; }

    /// <summary>已回答的次数。</summary>
    public int AnswerCount { get; private set; }

    /// <summary>选择“是”后的结果。</summary>
    public Action? OnAccepted { get; set; }

    /// <summary>弹出一个确认框。</summary>
    public void Show()
    {
        IsVisible = true;
        _isIgnored = false;
    }

    public void IgnoreOpenDialogs() => _isIgnored = IsVisible;

    public bool IsOpen() => IsVisible && !_isIgnored;

    public bool TryAnswer(bool accept)
    {
        if (!IsOpen())
            return false;

        AnswerCount++;
        IsVisible = false;
        if (accept)
            OnAccepted?.Invoke();
        return true;
    }
}
