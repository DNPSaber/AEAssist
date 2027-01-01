namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>当前 ACR 热键的绑定快照；冲突键仅用于提示，不改变宿主分发规则。</summary>
public readonly record struct HostHotkeyBindingState(
    string Key,
    string LabelKey,
    bool Enabled,
    HotkeyChord Chord,
    bool DefaultEnabled,
    HotkeyChord DefaultChord,
    IReadOnlyList<string> ConflictKeys);

/// <summary>宿主共享热键录制器的轮询状态。</summary>
public enum HostHotkeyCaptureState : byte
{
    /// <summary>未在录制或本次请求被拒绝；参见结果分类。</summary>
    Idle = 0,
    /// <summary>等待宿主采集新的按键边沿。</summary>
    Recording = 1,
    /// <summary>已应用录制的绑定。</summary>
    Applied = 2,
    /// <summary>录制已取消。</summary>
    Cancelled = 3,
}

/// <summary>宿主共享录制器的状态与本次轮询结果；等待状态不代表已修改绑定。</summary>
public readonly record struct HostHotkeyCaptureResult(HostHotkeyCaptureState State, HostSettingWriteResult Result);

/// <summary>仅在当次 Draw 内有效的热键绑定能力；录制复用宿主输入采集，禁止跨帧缓存门面。</summary>
public interface IHostHotkeyBindings
{
    /// <summary>当前绘制作用域与 ACR 会话是否可用。</summary>
    bool IsAvailable { get; }
    /// <summary>读取当前 ACR 全部热键的当前值、默认值和冲突键。</summary>
    IReadOnlyList<HostHotkeyBindingState> GetSnapshot();
    /// <summary>设置已登记热键的启用状态与组合键。</summary>
    HostSettingWriteResult Set(string key, bool enabled, HotkeyChord chord);
    /// <summary>清除绑定并停用热键。</summary>
    HostSettingWriteResult Clear(string key);
    /// <summary>将热键恢复为声明的默认启用状态与组合键。</summary>
    HostSettingWriteResult Reset(string key);
    /// <summary>本门面正在录制的热键键名；未录制时为空。</summary>
    string? RecordingFor { get; }
    /// <summary>请求使用宿主共享录制器录制已登记的热键。</summary>
    HostSettingWriteResult BeginCapture(string key);
    /// <summary>轮询宿主按键边沿并应用、清除或取消录制；录制期间应逐次 Draw 调用。</summary>
    HostHotkeyCaptureResult PollCapture();
    /// <summary>取消由本门面拥有的录制。</summary>
    void CancelCapture();
}

/// <summary>未接入热键能力的上下文使用的空实现。</summary>
internal sealed class UnavailableHostHotkeyBindings : IHostHotkeyBindings
{
    public static UnavailableHostHotkeyBindings Instance { get; } = new();

    private UnavailableHostHotkeyBindings() { }

    public bool IsAvailable => false;
    public string? RecordingFor => null;
    public IReadOnlyList<HostHotkeyBindingState> GetSnapshot() => [];
    public HostSettingWriteResult Set(string key, bool enabled, HotkeyChord chord) => new(HostSettingWriteOutcome.Unavailable);
    public HostSettingWriteResult Clear(string key) => new(HostSettingWriteOutcome.Unavailable);
    public HostSettingWriteResult Reset(string key) => new(HostSettingWriteOutcome.Unavailable);
    public HostSettingWriteResult BeginCapture(string key) => new(HostSettingWriteOutcome.Unavailable);
    public HostHotkeyCaptureResult PollCapture() => new(HostHotkeyCaptureState.Idle, new(HostSettingWriteOutcome.Unavailable));
    public void CancelCapture() { }
}
