using AEAssist4.Framework.MemApi;

namespace AEAssist4.Simulator.Mocks;

/// <summary>Offline no-op substitute for <see cref="IMemApiManualActions"/> that avoids native hotbar hooks.</summary>
public sealed class MockMemApiManualActions : IMemApiManualActions
{
    private Func<ManualActionPress, bool>? _capture;

    public void SetCapture(Func<ManualActionPress, bool>? capture) => _capture = capture;

    /// <summary>Injects a synthetic manual action press into the registered capture callback.</summary>
    public bool SimulatePress(ManualActionPress press) => _capture?.Invoke(press) ?? false;
}
