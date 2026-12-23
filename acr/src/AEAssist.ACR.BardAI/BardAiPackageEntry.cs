using AEAssist.ACR.BardAI.Core;
using AEAssist4.CombatRoutine.Contracts;

[assembly: CombatRoutinePackage("AEAssist.ACR.BardAI", ContractVersion = CombatRoutineContractVersion.Current)]

namespace AEAssist.ACR.BardAI;

/// <summary>
/// 诗人 ACR 包入口：只对满级（100）负责；控制状态保存在包入口实例上，
/// 确保 rotation 重建后玩家按下的限时开关仍然有效。
/// </summary>
public sealed class BardAiPackageEntry : IRoutinePackage, ICombatRoutinePackageHost
{
    private readonly BardControl _control = new();
    private ICombatRoutineHostAbilities? _host;

    public PackageId PackageId => new("AEAssist.ACR.BardAI");

    public IReadOnlyList<RotationInfo> GetRotations() =>
    [
        new(
            new RotationId(BardAiRotationEntry.RotationId),
            "AI Bard",
            "AEAssist4",
            [JobId.Bard],
            MinLevel: 1,
            MaxLevel: 100)
    ];

    public Rotation CreateRotation(RotationId rotationId)
    {
        if (rotationId.Value != BardAiRotationEntry.RotationId)
            throw new ArgumentOutOfRangeException(nameof(rotationId));

        return new BardAiRotationEntry().Create(_control, _host);
    }

    /// <summary>会话启动：保存宿主门面用于热键聊天提示与时间轴读取。</summary>
    public void Start(ICombatRoutineHostAbilities host) => _host = host;

    /// <summary>会话结束：释放宿主门面引用。</summary>
    public void Stop() => _host = null;
}
