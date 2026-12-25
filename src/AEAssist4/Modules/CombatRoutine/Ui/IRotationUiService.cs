using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Windows;

namespace AEAssist4.CombatRoutine.Ui;

// ACR 作者 UI 服务接口：管理 ACR 声明式 UI 会话的创建与当前活跃会话切换。
public interface IRotationUiService
{
    /// <summary>建一次会话。<paramref name="catalog"/> 供浮层把热键绑定解析成动作图标（可缺省）；<paramref name="standalonePanels"/> 用于初始化独立面板布局。</summary>
    IRotationUiSession CreateSession(RotationIdentity identity, PackageSessionKey sessionKey, string directory, RotationUi definition, IReadOnlySet<string> commands, ActionCatalog? catalog = null, IReadOnlyList<StandalonePanelDescriptor>? standalonePanels = null);
    IRotationUiSession? Current { get; }
    void SetCurrent(IRotationUiSession? session);
    /// <summary>在框架更新时保存宿主胶囊与共享浮窗设置，不依赖当前 ACR 是否仍然存在。</summary>
    void FlushCapsuleSettings();
    /// <summary>立即将所有待落盘的宿主浮窗与外观设置写入配置文件。</summary>
    void FlushHostOverlaySettings() => FlushCapsuleSettings();
    /// <summary>将宿主全局外观与共享浮窗设置即时投影到当前活跃会话。</summary>
    void SyncCurrentOverlay() { }
    /// <summary>当前是否仍需展示首次浮层开关自定义引导（全局仅一次，确认后写入宿主配置）。</summary>
    bool IsOverlayControlsOnboardingPending => false;
    /// <summary>将首次浮层开关自定义引导标记为已完成，并在下一次 FlushCapsuleSettings 或 Dispose 时持久化落盘。</summary>
    void CompleteOverlayControlsOnboarding() { }
    /// <summary>最近一次热键被宿主门拦截的瞬时诊断快照，供浮层展示非侵入反馈。</summary>
    HotkeyGateDiagnosisSnapshot LastGateDiagnosis => default;
}
