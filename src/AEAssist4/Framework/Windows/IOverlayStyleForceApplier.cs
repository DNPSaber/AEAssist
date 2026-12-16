using AEAssist4.Config;

namespace AEAssist4.Framework.Windows;

// 「刷新全部 ACR 外观配置」的接缝：宿主设置只认这个接口，
// 实现放在 CombatRoutine 侧（它能枚举已加载的 ACR 会话），避免 Framework 反向依赖 Modules。
public interface IOverlayStyleForceApplier
{
    /// <summary>把宿主默认外观批量应用到当前已加载的全部 ACR（内存即时生效 + 落盘排队），返回成功应用的会话数。</summary>
    int ForceApplyAll(OverlayStyleDefaults defaults);
}
