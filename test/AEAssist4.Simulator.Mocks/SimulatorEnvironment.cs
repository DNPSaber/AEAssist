using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Lifecycle;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Services;
using AEAssist4.Simulation;
using Microsoft.Extensions.DependencyInjection;

namespace AEAssist4.Simulator.Mocks;

// 模拟环境服务注册与适配器归属表的唯一出处（由 `SimulatorWindow` 等入口调用 `Apply`）。
// 归属判定准则与详细理由见 `src/AEAssist4/Framework/MemApi/AGENTS.md` 与 `Simulator.Mocks/AGENTS.md`。
public static class SimulatorEnvironment
{
    // ── 环境面：换一个环境必须提供什么 ──────────────────────────────
    //
    // 判据是"这个读数会不会随战斗变化"。会变的那几个就是环境面——它们必须由环境提供，替身提供不了，
    // 因为替身不许持有会随战斗变化的状态。其余 `IMemApiXxx` 是"游戏能告诉你什么"（静态表、图标、纹理、
    // 量谱、队伍、副本、聊天），不随战斗变化，按各自的判据处理而不是当作环境的一部分。

    /// <summary>
    /// 环境面每项在模拟器里由谁提供。<c>Provider</c> 为 null 表示跑真实适配器——
    /// 模拟侧不替换它，只负责让它读的服务由世界供给。
    /// </summary>
    public static readonly EnvironmentMember[] Face =
    [
        new(
            typeof(ICombatFrameSnapshotSource),
            world => world,
            "读世界：一个环境要能把当前战斗状态按帧回填成纯值"),
        new(
            typeof(IMemApiAction),
            world => new MockMemApiAction(world),
            "动作机制：由 MockMemApiAction 透传模拟战斗世界，并支持副本特殊动作与延迟生效测试"),
        new(
            typeof(IClock),
            world => world.Clock,
            "时钟：该环境的唯一时基"),
        new(
            typeof(IMemApiAura),
            null,
            "帧外标量：战斗/读图状态（跳帧时热键门控与执行门也要能判）——跑真实的 MemApiAura，它只读 ICondition"),
        new(
            typeof(IMemApiClient),
            null,
            "帧外标量：死亡状态——跑真实的 MemApiClient，它读 IClientState/IPlayerState/IObjectTable")
    ];

    // ── 逐适配器归属 ──────────────────────────────────────────────
    // 判定准则：适配器全部读取都落在"服务接口 + 标量/纯值"上时跑真实实现，否则经窄口子或整体替身替换；
    // 不构造 FFXIVClientStructs 内存镜像，因其布局随客户端版本变化。

    public static readonly AdapterLedgerEntry[] Ledger =
    [
        new(typeof(IMemApiAura), AdapterVerdict.RunsRealImplementation,
            "每处读都是 ICondition（`MemApiAura`）；MockCondition 由世界供给",
            "不适用"),
        new(typeof(IMemApiClient), AdapterVerdict.RunsRealImplementation,
            "读 IClientState / IPlayerState / IObjectTable（`MemApiClient.cs:22-41`），模拟侧三者都由世界供给",
            "不适用"),
        new(typeof(IMemApiTextures), AdapterVerdict.RunsRealImplementation,
            "每处读都是 ITextureProvider（`MemApiTextures.cs:20-21`）",
            "不适用"),
        new(typeof(IMemApiTexture), AdapterVerdict.RunsRealImplementation,
            "只是一张已经到手的图；`MemApiTexture` 不是注册服务，由 `MemApiTextures` 产出",
            "不适用"),
        new(typeof(IMemApiTarget), AdapterVerdict.RunsRealAfterNarrowPort,
            "只有 3 处撞墙：CanUseActionOn/ShieldPercent 读内存、HasPositional 读 BNpcBase 表。"
            + "其余成员（含身位几何与硬目标切换）使用模拟侧的对象表与目标管理器",
            "不适用，三处读取由 ITargetFacts 回答"),
        new(typeof(IMemApiWorldProjection), AdapterVerdict.RealImplementationStillLive,
            "模拟角色的 Address 为 0，跳过原生相机投影",
            "不适用"),
        new(typeof(IMemApiTargetOutline), AdapterVerdict.RealImplementationStillLive,
            "原生模型描边需要游戏对象地址；模拟对象的 Address 恒为 0，适配器直接跳过",
            "不适用"),
        new(typeof(IMemApiAction), AdapterVerdict.SubstitutedForSimulator,
            "整份适配器有 24 处 `ActionManager.*` 调用，读的是 `RecastDetail*` 这类指针（`MemApiAction.cs:99-102`）",
            "模拟战斗世界整体接走（技能表里有行的动作才有后果）；服务注册已在 Face 完成，此处仅记账并抑制每帧槽",
            Caveat: "接口被世界接走之后，真实 `MemApiAction` 的**具体类型**仍是 Core 注册的每帧服务"
            + "（IFrameworkUpdate，优先级 3），它的 OnFrameworkUpdate 读 ActionManager、脱离游戏进程每帧抛异常。"
            + "该每帧槽由 `Suppress` 声明挡在链外（见 `harden-frame-update-pipeline`）；"
            + "`App` 另有逐项失败隔离兜底，一个服务抛异常不再带走本帧其余服务。",
            Suppress: new FrameworkUpdateSuppression(typeof(MemApiAction),
                "每帧槽读 ActionManager（游戏内存），本环境里没有；它的接口已由模拟战斗世界接走，槽没有作用")),
        new(typeof(IMemApiData), AdapterVerdict.SubstitutedForSimulator,
            "Lumina 数据表（IDataManager 后面是 Excel sheet）",
            "MockMemApiData：内置少量技能/物品名与 5 瓶药；静态数据，不进世界",
            Substitute: _ => new MockMemApiData()),
        new(typeof(IMemApiEnemyActionEffects), AdapterVerdict.RealImplementationStillLive,
            "需要游戏原生动作效果入口；模拟器的 Core 入口不启动采集",
            "不适用"),
        new(typeof(IMemApiCombatEventCapture), AdapterVerdict.SubstitutedForSimulator,
            "原生游戏回调（ActorControl/NpcYell/MapEffect/PlayActionTimelineSync/SetDirectorData）在模拟环境无底层指针与签名",
            "MockMemApiCombatEventCapture：空实现采集器；模拟事件由 SimulatedCombatWorld 直接发布",
            Substitute: _ => new MockMemApiCombatEventCapture()),
        new(typeof(IMemApiDamageVfx), AdapterVerdict.RealImplementationStillLive,
            "需要游戏原生特效创建入口；模拟器的 Core 入口不启动在线名单，也不启动监听",
            "不适用"),
        new(typeof(IMemApiIcon), AdapterVerdict.SubstitutedForSimulator,
            "Lumina 数据表（`MemApiIcon.cs:25`、`:65`）",
            "MockMemApiIcon：取图/id 一律报取不到（id 返 0、纹理返 null），UI 走既有降级分支",
            Substitute: _ => new MockMemApiIcon()),
        new(typeof(IMemApiJobGauge), AdapterVerdict.SubstitutedForSimulator,
            "量谱类型是 Dalamud 那侧不可构造的 sealed 类型（`IJobGauges.Get<T>`）",
            "MockMemApiJobGauge：只报世界当前那一份量谱，其余职业报形状正确的空值",
            Substitute: world => new MockMemApiJobGauge(world)),
        new(typeof(IMemApiDuty), AdapterVerdict.SubstitutedForSimulator,
            "表查询与内存分支并存",
            "MockMemApiDuty：随战斗变化的那部分读世界的遭遇快照，副本名与人数是固定 fixture",
            Substitute: world => new MockMemApiDuty(world)),
        new(typeof(IMemApiCombat), AdapterVerdict.SubstitutedForSimulator,
            "读 FFXIVClientStructs 内存（ActionManager / AgentMap）与 Lumina BNpcBase 表",
            "MockMemApiCombat：从世界读取移动、可选中、GCD 剩余与 Boss/训练假人判定",
            Substitute: world => new MockMemApiCombat(world)),
        new(typeof(IMemApiCountdown), AdapterVerdict.RealImplementationStillLive,
            "纯内存（AgentMap / Director）",
            "今天没有任何替身"),
        new(typeof(IMemApiFieldMarkers), AdapterVerdict.SubstitutedForSimulator,
            "纯内存（MarkingController），离线仿真需要可注入的可选场地标点状态",
            "MockMemApiFieldMarkers：8 槽位内存标点表，默认全未激活（无标点零影响）",
            Substitute: _ => new MockMemApiFieldMarkers()),
        new(typeof(IMemApiMovement), AdapterVerdict.SubstitutedForSimulator,
            "依赖 RMIWalk 原生 Hook、Control/CameraManager/InputManager 内存",
            "MockMemApiMovement：按 dt * speed 积分回写 SimulatedPlayer.PositionYalms 与 IsMoving，支持模拟用户按键抢占与 SetFacing",
            Substitute: world => new MockMemApiMovement(world)),
        new(typeof(IMemApiWorldInteraction), AdapterVerdict.SubstitutedForSimulator,
            "依赖 TargetSystem.InteractWithObject 原生指针与 GameObject.RenderFlags/EventId 内存",
            "MockMemApiWorldInteraction：从 SimulatedCombatWorld 枚举非战斗交互体并模拟距离校验与宝箱开启",
            Substitute: world => new MockMemApiWorldInteraction(world)),
        new(typeof(IMemApiDutyControl), AdapterVerdict.SubstitutedForSimulator,
            "依赖 AgentDawn/AgentDawnStory/ContentsFinder/RaptureAtkUnitManager/RepairManager/RecommendEquipModule 原生内存",
            "MockMemApiDutyControl：离线模拟排本、确认、退本、复活、过场跳过、战利品 Roll 与装备耐久/修理",
            Substitute: world => new MockMemApiDutyControl(world)),
        new(typeof(IMemApiNpcRepair), AdapterVerdict.SubstitutedForSimulator,
            "依赖 ENpcBase 表与 EventHandlerSelector/AgentRepair/RaptureAtkUnitManager 原生内存",
            "MockMemApiNpcRepair：由测试声明修理 NPC，依次模拟修理窗口、费用确认与关闭",
            Substitute: world => new MockMemApiNpcRepair(world)),
        new(typeof(IMemApiEventDialog), AdapterVerdict.SubstitutedForSimulator,
            "依赖 RaptureAtkUnitManager 与 AgentModule 原生内存",
            "MockMemApiEventDialog：由测试弹出确认框，区分交互前后",
            Substitute: _ => new MockMemApiEventDialog()),
        new(typeof(IMemApiReturn), AdapterVerdict.SubstitutedForSimulator,
            "依赖 ActionManager 与 AgentReturn 原生内存",
            "MockMemApiReturn：依次模拟返回确认框与确认结果",
            Substitute: _ => new MockMemApiReturn()),
        new(typeof(IMemApiManualActions), AdapterVerdict.SubstitutedForSimulator,
            "Hooks native RaptureHotbarModule.ExecuteSlot and ActionManager.UseAction",
            "MockMemApiManualActions: no-op substitute with synthetic press injection",
            Substitute: _ => new MockMemApiManualActions()),
        new(typeof(IMemApiStatus), AdapterVerdict.RealImplementationStillLive,
            "取消自身状态走原生 StatusManager.ExecuteStatusOff；模拟角色 Address 为 0，适配器直接返回 false",
            "不适用"),
        new(typeof(IMemApiNavigation), AdapterVerdict.SubstitutedForSimulator,
            "依赖 Navex 插件 IPC 通道（Navex.*）",
            "MockMemApiNavigation：支持可配置可行走边界、圆形障碍物、自定义路径与 SessionEpoch 递增",
            Substitute: world => new MockMemApiNavigation(world)),
        new(typeof(IMemApiCollision), AdapterVerdict.SubstitutedForSimulator,
            "依赖原生 BGCollisionModule 场景指针与 RaycastMaterialFilter",
            "MockMemApiCollision：默认不可用（零行为变更），启用后支持合成地面、挖洞、竖直空气墙与自定义地面求值器",
            Substitute: _ => new MockMemApiCollision())
    ];

    // ── 窄口子的模拟侧绑定 ────────────────────────────────────────
    // 对应归属表 `RunsRealAfterNarrowPort` 项，声明各窄口子接口（如 `ITargetFacts`）的模拟实现。
    // `DeclaredServices` 汇总全部表项，供启动/测试校验与容器注册项完全一致。

    public static readonly NarrowPortBinding[] Ports =
    [
        new(typeof(ITargetFacts), world => new MockTargetFacts(world),
            "`MemApiTarget` 的三处撞墙读取由它回答：护盾读世界实体，另两个由场景声明")
    ];

    /// <summary>把三张表里该注册的项注册进容器。这是模拟器唯一的替换入口。</summary>
    public static void Apply(IServiceCollection services, SimulatedCombatWorld world, bool enableFileLogging = false)
    {
        MockMemApiAction? mockAction = null;
        MockMemApiMovement? mockMovement = null;

        foreach (var member in Face)
        {
            if (member.Provider is { } provider)
            {
                var instance = provider(world);
                if (instance is MockMemApiAction actionMock)
                    mockAction = actionMock;
                Register(services, member.Service, instance);
            }
        }

        foreach (var entry in Ledger)
        {
            if (entry.Substitute is { } substitute)
            {
                var instance = substitute(world);
                if (instance is MockMemApiMovement movementMock)
                    mockMovement = movementMock;
                Register(services, entry.Service, instance);
            }
        }

        if (mockMovement is not null)
        {
            var mockCondition = services
                .Select(descriptor => descriptor.ImplementationInstance)
                .OfType<MockDalamudHost>()
                .FirstOrDefault()?.MockCondition;
            if (mockCondition is not null)
                mockMovement.AttachCondition(mockCondition);

            if (mockAction is not null)
                mockMovement.RegisterAdvanceCallback(_ => mockAction.FlushDueEffects());
        }

        foreach (var port in Ports)
            Register(services, port.Service, port.Binding(world));

        ApplySuppressions(services);
        Register(
            services,
            typeof(CoreRuntimeOptions),
            new CoreRuntimeOptions(EnableFileLogging: enableFileLogging, EnableCombatLog: enableFileLogging));
    }

    // 每帧服务的排除声明。它们是多条，而 `Register` 会先摘掉同 ServiceType 的全部描述符，
    // 所以不能逐条走 `Register`（后一条会把前一条摘掉）——先摘一次，再逐条加。
    private static void ApplySuppressions(IServiceCollection services)
    {
        var suppressions = Ledger
            .Where(entry => entry.Suppress is not null)
            .Select(entry => entry.Suppress!)
            .ToArray();
        if (suppressions.Length == 0)
            return;

        for (var index = services.Count - 1; index >= 0; index--)
        {
            if (services[index].ServiceType == typeof(IFrameworkUpdateSuppression))
                services.RemoveAt(index);
        }

        foreach (var suppression in suppressions)
            services.AddSingleton(suppression);
    }

    /// <summary>环境面里由环境提供的那几项（`Provider` 不为 null）。机械核对拿它与实际注册项比对。</summary>
    public static IEnumerable<Type> ProvidedFaceServices =>
        Face.Where(member => member.Provider is not null).Select(member => member.Service);

    /// <summary>归属表里说"用替身整体替换"的那几项。</summary>
    public static IEnumerable<Type> SubstitutedServices =>
        Ledger.Where(entry => entry.Substitute is not null).Select(entry => entry.Service);

    /// <summary>
    /// 三张表加起来一共会往容器里放哪些服务类型。机械核对拿它与容器里的全部注册项比对——
    /// 加表、加行、或者绕过表手工注册一项，都会当场变红。
    /// </summary>
    public static IEnumerable<Type> DeclaredServices =>
        ProvidedFaceServices
            .Concat(SubstitutedServices)
            .Concat(Ports.Select(port => port.Service))
            .Concat(Ledger.Where(entry => entry.Suppress is not null).Select(_ => typeof(IFrameworkUpdateSuppression)))
            .Append(typeof(CoreRuntimeOptions));

    private static void Register(IServiceCollection services, Type service, object instance)
    {
        // 先摘掉 Core 那一份，再放这一份：两边都留着会变成"谁最后解析谁赢"，而容器不报错。
        for (var index = services.Count - 1; index >= 0; index--)
        {
            if (services[index].ServiceType == service)
                services.RemoveAt(index);
        }

        services.AddSingleton(service, instance);
    }
}

/// <summary>环境面的一项。</summary>
public sealed record EnvironmentMember(
    Type Service,
    Func<SimulatedCombatWorld, object>? Provider,
    string Why);

/// <summary>一个适配器在模拟环境下的归属。</summary>
public enum AdapterVerdict : byte
{
    /// <summary>每处读都落在服务接口 + 标量/纯值上：模拟环境下跑真实实现，不留平行的模拟实现。</summary>
    RunsRealImplementation,
    /// <summary>只差少数几处读取：开窄口子之后整体跑真实实现。</summary>
    RunsRealAfterNarrowPort,
    /// <summary>撞墙：模拟环境用替身整体替换该接口。</summary>
    SubstitutedForSimulator,
    /// <summary>依赖游戏内存且暂无替身，保持真实实现（调用会触碰游戏内存或未实现接口）。</summary>
    RealImplementationStillLive
}

/// <summary>归属表的一行。</summary>
public sealed record AdapterLedgerEntry(
    Type Service,
    AdapterVerdict Verdict,
    string Basis,
    string Degradation,
    Func<SimulatedCombatWorld, object>? Substitute = null,
    string? Caveat = null,
    IFrameworkUpdateSuppression? Suppress = null);

/// <summary>窄口子在模拟环境里的绑定。</summary>
public sealed record NarrowPortBinding(Type Service, Func<SimulatedCombatWorld, object> Binding, string Why);

/// <summary>
/// 每帧服务的排除声明，与归属表同行存放，保证适配器的归属判定与每帧槽抑制一致。
/// </summary>
public sealed record FrameworkUpdateSuppression(Type ServiceType, string Why) : IFrameworkUpdateSuppression;
