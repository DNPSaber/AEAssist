using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Mechanics;

/// <summary>公开宿主构造注入使用的窄机制配置入口，具体实现与求解器生命周期保持内部封装。</summary>
public interface IMechanicsControlService
{
    /// <summary>读取官方机制配置 JSON。</summary>
    string GetConfig();
    /// <summary>读取官方机制运行状态 JSON。</summary>
    string GetState();
    /// <summary>校验并原子应用配置部分补丁。</summary>
    HostSettingWriteResult SetConfig(string json);
}
