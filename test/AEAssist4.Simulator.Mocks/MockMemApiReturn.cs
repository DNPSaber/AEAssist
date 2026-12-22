using AEAssist4.Framework.MemApi;

namespace AEAssist4.Simulator.Mocks;

/// <summary>IMemApiReturn 的离线模拟实现：先弹出确认框，再确认并触发返回结果。</summary>
public sealed class MockMemApiReturn : IMemApiReturn
{
    private bool _dialogOpen;

    /// <summary>返回当前能否使用（复唱中为 false）。</summary>
    public bool IsAvailable { get; set; } = true;

    /// <summary>已确认的次数。</summary>
    public int ConfirmedCount { get; private set; }

    /// <summary>确认后的结果；不设置则相当于读条被打断，角色留在原地。</summary>
    public Action? OnConfirmed { get; set; }

    public bool TryAdvance()
    {
        if (_dialogOpen)
        {
            _dialogOpen = false;
            ConfirmedCount++;
            OnConfirmed?.Invoke();
            return true;
        }

        _dialogOpen = IsAvailable;
        return false;
    }
}
