namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>仅在当次 Draw 内有效的宿主机制配置与状态能力；JSON 复用宿主官方机制接口 schema。</summary>
public interface IHostMechanicsControls
{
    /// <summary>当前绘制作用域与 ACR 会话是否可用。</summary>
    bool IsAvailable { get; }
    /// <summary>读取官方机制接口的配置 JSON；不可用时返回空字符串。</summary>
    string GetConfig();
    /// <summary>读取官方机制接口的运行状态 JSON；不可用时返回空字符串。</summary>
    string GetState();
    /// <summary>通过官方机制接口校验并应用配置 JSON。</summary>
    HostSettingWriteResult SetConfig(string json);
}

/// <summary>未接入机制能力的上下文使用的空实现。</summary>
internal sealed class UnavailableHostMechanicsControls : IHostMechanicsControls
{
    public static UnavailableHostMechanicsControls Instance { get; } = new();

    private UnavailableHostMechanicsControls() { }

    public bool IsAvailable => false;
    public string GetConfig() => string.Empty;
    public string GetState() => string.Empty;
    public HostSettingWriteResult SetConfig(string json) => new(HostSettingWriteOutcome.Unavailable);
}
