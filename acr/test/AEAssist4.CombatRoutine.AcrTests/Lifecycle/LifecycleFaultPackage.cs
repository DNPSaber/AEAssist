using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.CombatRoutine.Tests;

// 测试专用的「作者生命周期回调会抛」ACR 包入口：整个测试程序集按 `<目录名>.dll` 铺进 ACR 目录当入口
// （`TestPackage.InstallEntryAssemblyOnlyInto`），用来在真 `RotationManager` + 真包 ALC 下验 selection
// 失败、不持久化与日志。
// ① 本程序集只能有这一个 `IRoutinePackage` 实现（多一个即 `entryTypes.Length != 1` 的 `InvalidEntry`），
// 断言在 `LifecycleFaultPackageConstraint`，由夹具在铺包前调一次。
// ② 包 ALC 里跑的是程序集的另一份拷贝，测试那份的静态字段看不见，所以模式经环境变量进、观测经文件出。
// 这不是产品代码，也不是「最小 ACR 示例」。
public sealed class LifecycleFaultPackage : IRoutinePackage
{
    /// <summary>`OnEnter` 的模式变量：等于 <see cref="ThrowMode"/> 时抛异常，否则正常返回。</summary>
    public const string EnterModeVariable = "AEASSIST_TEST_LIFECYCLE_ENTER_MODE";
    /// <summary>`OnExit` 的模式变量：等于 <see cref="ThrowMode"/> 时抛异常，否则正常返回。</summary>
    public const string ExitModeVariable = "AEASSIST_TEST_LIFECYCLE_EXIT_MODE";
    /// <summary>标记文件路径：每个被投递的时机追加一行（`enter` / `exit`），用来数投了几次。</summary>
    public const string MarkerVariable = "AEASSIST_TEST_LIFECYCLE_MARKER";
    /// <summary>`OnEnter` 的 fault 种类：等于 <see cref="SettingFaultMode"/> 时抛 <see cref="SettingAccessException"/>，否则抛 <see cref="EnterFaultException"/>。</summary>
    public const string EnterFaultVariable = "AEASSIST_TEST_LIFECYCLE_ENTER_FAULT";
    /// <summary>模式值：抛异常。</summary>
    public const string ThrowMode = "throw";
    /// <summary>模式值：`OnEnter` 抛 <see cref="SettingAccessException"/>——作者 fault 的真实形状（读设置写错）。</summary>
    public const string SettingFaultMode = "setting";
    /// <summary>读到但没声明过的设置 key（`SettingAccessException` 的原文里会带上它）。</summary>
    public const string UndeclaredSettingKey = "lifecycle.undeclared";
    /// <summary>本包唯一 rotation 的 id。</summary>
    public const string RotationIdValue = "fault.lifecycle";

    public PackageId PackageId => new("AEAssist4.Tests.LifecycleFaultPackage");

    public IReadOnlyList<RotationInfo> GetRotations() =>
    [
        // 诗人用于生命周期异常测试，机工与钐镰用于多职业循环的选择测试。
        new(new RotationId(RotationIdValue), "Lifecycle Fault", "Tests", [JobId.Bard, JobId.Machinist, JobId.Reaper])
    ];

    public Rotation CreateRotation(RotationId rotationId)
    {
        // 铺包前先验约束，多一个实现时报出来的是「谁多了」而不是宿主的 `InvalidEntry`。
        LifecycleFaultPackageConstraint.EnsureSingleImplementation();
        return rotationId.Value switch
        {
            // 返回未冻结的 builder：冻结是宿主的事（`RotationManager` 调 `rotation.Freeze()`）。
            RotationIdValue => Rotation.Create()
                // 宿主要求至少一条 resolver（`ValidateRegistrations`），所以声明一条永远不决策的守卫。
                .Resolver(ResolverLane.Always, (_, _) => ResolverResult.NoDecision)
                .OnEnter(_ => { Mark("enter"); Fail(EnterModeVariable, EnterFaultVariable, static () => new EnterFaultException()); })
                .OnExit(_ => { Mark("exit"); Fail(ExitModeVariable, null, static () => new ExitFaultException()); }),
            _ => throw new ArgumentOutOfRangeException(nameof(rotationId))
        };
    }

    // 先记标记再抛：「投递发生了但回调炸了」与「投递根本没发生」因此在文件里可区分。
    private static void Mark(string step)
    {
        var path = Environment.GetEnvironmentVariable(MarkerVariable);
        if (!string.IsNullOrEmpty(path))
            File.AppendAllText(path, step + Environment.NewLine);
    }

    private static void Fail(string variable, string? kindVariable, Func<Exception> fault)
    {
        if (!string.Equals(Environment.GetEnvironmentVariable(variable), ThrowMode, StringComparison.Ordinal))
            return;
        // `setting` 走 `SettingAccessException`（宿主据此停用该 rotation），其余一律普通异常：
        // `Observe` 只对前者置 `Faulted`，停用之后补偿 Exit 还投不投正是两条测试的分界。
        if (string.Equals(Environment.GetEnvironmentVariable(kindVariable ?? string.Empty), SettingFaultMode, StringComparison.Ordinal))
            throw new SettingAccessException(UndeclaredSettingKey, SettingValueKind.Bool, null);
        throw fault();
    }

    // 两个时机各一个异常类型：日志断言要能分辨哪一次投递炸了。
    /// <summary>`OnEnter` 抛出的异常（类型名会被断言）。</summary>
    public sealed class EnterFaultException : Exception
    {
        public EnterFaultException() : base("the author OnEnter callback faulted on purpose") { }
    }

    /// <summary>`OnExit` 抛出的异常（类型名会被断言）。</summary>
    public sealed class ExitFaultException : Exception
    {
        public ExitFaultException() : base("the author OnExit callback faulted on purpose") { }
    }
}
