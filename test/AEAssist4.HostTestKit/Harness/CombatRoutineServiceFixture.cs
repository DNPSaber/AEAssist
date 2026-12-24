using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.InteropServices;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
// 逐类型别名：不引入整个 MemApi 命名空间，否则其 ActionKind 会与契约侧同名枚举打架。
using ContractActionKind = AEAssist4.CombatRoutine.Contracts.ActionKind;
using ContractErrorCode = AEAssist4.CombatRoutine.Contracts.ErrorCode;
using ResolvedActionTarget = AEAssist4.Framework.MemApi.ResolvedActionTarget;

namespace AEAssist4.CombatRoutine.Tests;

// 真实 `CombatRoutineService` 的无头夹具：同一实例兼作帧发布来源与实时读取来源（与生产一致）。
// 用于测试 `IActionExecutionHost.Freeze` / `ValidateLive` / `Request` 真实实现；`IMemApiAction` 等底层适配器
// 由替身接管（无头进程内 `ActionManager.Instance()` 不可用）。
// 约束：发帧须经 `Service.TryPublishFrame`；rotation 须使用 `PackageRotationProxy` 才能通过 `ConfigureActions` 建立动作表。
public sealed class CombatRoutineServiceFixture : ICombatFrameSnapshotSource, IDisposable
{
    // 帧里与对象表里那个敌人的 ObjectId。
    public const ulong Slot = 9;
    // 玩家/执行者 ObjectId。
    public const ulong ActorId = 1;
    // 锁定目标那一刻实体的 DataId。
    public const uint DataIdOfA = 100;
    // 槽位回收之后顶替上来的那个实体的 DataId。
    public const uint DataIdOfB = 200;
    // catalog 里那条动作的实际 id。
    public const uint ActualActionId = 1;
    // 第二条动作：目录声明 Friendly，用来证明"非敌对意图不过目标准入闸门"。
    public const uint FriendlyActionId = 2;

    private readonly TemporaryDirectory _configDirectory = new("AEAssist4.PluginConfig");
    private readonly PackageRotationProxy _rotation;
    private bool _disposed;

    public CombatRoutineServiceFixture(uint dataId, ActionCatalog? catalog = null, IMemApiAction? action = null)
    {
        try
        {
            ObjectTable.Add(Enemy(Slot, dataId));
            var configuration = new Configuration
            {
                // 夹具不测探针：关掉它，避免每条用例都往进程级日志 sink 里写 WORLD 行。
                Probe = new ProbeSettings { Enabled = false }
            };
            Configuration = configuration;
            Service = new CombatRoutineService(
                action ?? CombatRoutineServiceStubs.Action(() => RangeCheck),
                CombatRoutineServiceStubs.Aura(),
                CombatRoutineServiceStubs.Client(),
                this,
                configuration,
                CombatRoutineServiceStubs.PluginInterface(_configDirectory.Path),
                new EncounterTimelineLoader(),
                new CombatTimelineService(),
                new WorldProbe(configuration, CombatRoutineServiceStubs.Action(), CombatRoutineServiceStubs.Aura()));
            _rotation = InstallRotation(catalog);
            Host = new ReportingExecutionHost(Service);
            Scheduler = new CombatScheduler();
            Scheduler.InstallPublication(_rotation);
        }
        catch
        {
            _configDirectory.Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        Service.Dispose();
        _configDirectory.Dispose();
    }

    public List<EntitySnapshot> ObjectTable { get; } = [];

    public Configuration Configuration { get; }

    public CombatRoutineService Service { get; }

    public ReportingExecutionHost Host { get; }

    public CombatScheduler Scheduler { get; }

    public PackageRotationProxy Rotation => _rotation;

    // 采样那一刻的钩子：实体分区刚拷进缓冲时调用。回收落在这个点上，快照里就还是旧的那个单位。
    public Action? AfterSampled { get; set; }

    // `CheckActionRange` 的回答。默认 Ok；测试视线阻挡时切成 LineOfSightBlocked。
    public ActionRangeCheck RangeCheck = ActionRangeCheck.Ok;

    // 把槽位换成另一个实体（模拟 actor 槽位回收）。
    public void Recycle(uint dataId)
    {
        ObjectTable.Clear();
        ObjectTable.Add(Enemy(Slot, dataId));
    }

    public ExecutionHostState OpenState() => new(1_000, ActorId, 1_000, 2_500, 0, false);

    // 发一帧并交给调度器。读数取自回调返回之后：`CombatScheduler.ExecuteFrame` 的返回值在
    // 提交路径上会被 attempt 的终态覆写（FireAndForget 当帧就确认），帧内读到的 `LastResult`
    // 不一定是"这一帧最后的结果"。
    public (bool Published, ContractErrorCode ErrorCode, AttemptId? AttemptId) Execute(Action<CombatFrame> body)
    {
        var published = Service.TryPublishFrame(body);
        return (published, Scheduler.LastResult.ErrorCode, Scheduler.LastResult.AttemptId);
    }

    public static EntitySnapshot Enemy(ulong objectId, uint dataId) => new(objectId, dataId, CombatEntityCategory.Hostile, default, 1, 0, null, null, null, null, true, true, false, null, null, null, null, null, null);

    // 非敌对但可选中的单位：训练假人 / 友好 NPC 的形状。
    public static EntitySnapshot Friendly(ulong objectId, uint dataId) => new(objectId, dataId, CombatEntityCategory.Friendly, default, 1, 0, null, null, null, null, true, false, false, null, null, null, null, null, null);

    // 队友：分类与敌对事实都不是敌对，但玩家可以指着他。
    public static EntitySnapshot Member(ulong objectId, uint dataId) => new(objectId, dataId, CombatEntityCategory.PartyMember, default, 1, 0, null, null, null, null, true, false, false, null, null, null, null, null, null);

    public static ActionIntent OgcdAt(ulong objectId) => new(new("recycled"), ContractActionKind.Ogcd, ActionLane.Ogcd, ActionTarget.ForObjectId(objectId), Source: "test");

    public static ActionIntent FriendlyOgcdAt(ulong objectId) => new(new("friendly"), ContractActionKind.Ogcd, ActionLane.Ogcd, ActionTarget.ForObjectId(objectId), Source: "test");


    private PackageRotationProxy InstallRotation(ActionCatalog? catalog = null)
    {
        var sessionKey = PackageSessionKey.Create("recycled");
        var registry = new PackageInvocationRegistry();
        registry.RegisterSession(sessionKey, () => { });
        catalog ??= new ActionCatalog([
            new(new("recycled"), ContractActionKind.Ogcd, ActualActionId, ActionTargetCompatibility.Hostile, false),
            new(new("friendly"), ContractActionKind.Ogcd, FriendlyActionId, ActionTargetCompatibility.Friendly, false)
        ]);
        ResolverCallback resolve = (_, _) => ResolverResult.Execute(OgcdAt(Slot));
        // 全限定：`AEAssist4.CombatRoutine` 命名空间（Core）里也有个 `Rotation` 类型，
        // 简名会被解析到它身上（`Create` 的签名不同，报的是 CS1501）。
        var frozen = AEAssist4.CombatRoutine.Contracts.Rotation.Create()
            .ActionCatalog(catalog)
            .Resolver(ResolverLane.Ogcd, "rule", resolve)
            .Freeze();
        var metadata = new RotationMetadata(
            new RotationIdentity(new PackageId("recycled.package"), new RotationId("recycled.rotation")),
            "recycled",
            "test",
            [JobId.Bard],
            1,
            100,
            "Combat",
            // 必须透传 `ResolverRegistrations`：`ResolverDirectory.Ensure` 仅从此列表扫描 lane（见 `PackageRotationProxy.ResolverRegistrations`）。
            ResolverRegistrations: frozen.Resolvers,
            ActionCatalog: catalog);
        var callbacks = new PackageCallbackMap
        {
            // resolver 的 cell key 格式为 `"{lane}:{name}"`（`Rotation.Resolver`），`PackageRotationProxy.Resolve` 按 `ResolverRegistration.Key` 查表，未命中会静默返回 `NoDecision`。
            Resolvers = new Dictionary<string, CallbackId>(StringComparer.Ordinal) { ["Ogcd:rule"] = registry.Register(sessionKey, PackageCallbackKind.Resolve, resolve) },
            Commands = new Dictionary<string, CallbackId>(StringComparer.Ordinal),
            Plans = new Dictionary<string, CallbackId>(StringComparer.Ordinal),
        };
        var proxy = new PackageRotationProxy(registry, sessionKey, metadata, callbacks, new RotationFactStore([], new TimelineInterpreter()));
        // 装了 rotation 的服务才能过 `ValidateLive` 的第一道闸（`_rotation is null` → `StaleSession`）。
        ((ICombatRoutineHost)Service).SetCurrentRotation(new LoadedRotation("recycled", "recycled.dll", proxy, null!, metadata.Identity, sessionKey));
        return proxy;
    }

    public CombatFrameHeader ReadHeader(long sampledAtMs) => new(sampledAtMs, 1, 1);
    // 帧时钟。默认 1000；测 TTL 的用例把它拨到过期前后。
    public long NowMs = 1_000;
    public long MonotonicTimeMs => NowMs;
    // 帧上的当前目标。默认就是夹具那个敌人，与 `ReadPlayer` 的 `CurrentTargetObjectId` 同一口径。
    public ulong? CurrentTargetObjectId = Slot;
    // 倒计时剩余毫秒；null = 不在倒计时。
    public long? CountdownMs;
    // 敌对列表是否报"支持"。false 时帧上是 Unavailable（列表规则不生效）。
    public bool EnemyListSupported;
    public List<EnemyListEntry> EnemyList { get; } = [];
    public bool TryReadCurrentTarget(out CurrentTargetSnapshot target) { target = new(CurrentTargetObjectId); return true; }
    public bool TryReadEncounter(out EncounterSnapshot encounter)
    {
        // 在战斗中、没有战斗时长/副本信息：这一层只关心倒计时与 InCombat，其余事实给默认值。
        encounter = new EncounterSnapshot(true, 0, CountdownMs, 1, null, DutyState.InProgress, 0, false, false, false, null);
        return true;
    }
    public bool SupportsEnemyList => EnemyListSupported;
    public bool TryCopyEnemyList(Span<EnemyListEntry> destination, out int count)
    {
        count = EnemyList.Count;
        for (var index = 0; index < Math.Min(count, destination.Length); index++)
            destination[index] = EnemyList[index];
        return true;
    }
    // 把实体表换成给定内容（测试非敌对当前目标、队友等形状）。
    public void SetEntities(params EntitySnapshot[] entities) { ObjectTable.Clear(); ObjectTable.AddRange(entities); }
    public PlayerSnapshot? ReadPlayer() => new(ActorId, JobId.Bard, 100, default, 0, 100, 100, 10_000, 10_000, IsMoving: false, IsCasting: false, CastActionId: null, CastRemainingMs: null, IsDead: false, InCombat: true, CurrentTargetObjectId: Slot) { HitboxRadiusYalms = 0.5f };
    public bool TryCopyEntities(Span<EntitySnapshot> destination, out int count)
    {
        count = ObjectTable.Count;
        CollectionsMarshal.AsSpan(ObjectTable).Slice(0, Math.Min(ObjectTable.Count, destination.Length)).CopyTo(destination);
        AfterSampled?.Invoke();
        return true;
    }
    public bool TryCopyParty(Span<PartyMemberSnapshot> destination, out int count) { count = 0; return true; }
    public bool TryCopyStatuses(Span<StatusSnapshot> destination, out int count) { count = 0; return true; }
    // 声明的动作必须一条不多一条不少地回填（数量对不上发布器就整帧跳过），
    // 所以这里照声明逐条填，并把 `ResolvedId` 给成 `CanonicalId`——与
    // `MemApiCombatFrameSnapshotSource` 对"不求动作变形"的条目的做法一致。
    public bool TryCopyActionStates(ReadOnlySpan<ActionSamplerEntry> entries, Span<ActionStateSnapshot> destination, out int count)
    {
        count = entries.Length;
        for (var index = 0; index < entries.Length; index++)
        {
            var entry = entries[index];
            destination[index] = new(entry.Key, Availability.Available, entry.CanonicalId, entry.CanonicalId, true, true, 0, 0, 1, 1, 0, 0, 0, 0, 25, (ActionTargetCompatibility)entry.TargetCompatibility);
        }
        return true;
    }
    public int CopyEvents(long startExclusiveMs, long endInclusiveMs, Span<CombatEvent> destination, out EventLoss loss) { loss = new(EventLossKind.Complete, null); return 0; }
}

// 动作/光环/客户端/职责面：只接住用例真的会读到的成员，其余走值类型默认值——
// 不列出就是"这条用例不需要它"，不是"它等于默认值"。
public static class CombatRoutineServiceStubs
{
    public static IMemApiAction Action(Func<ActionRangeCheck>? rangeCheck = null) => Proxy<IMemApiAction>((method, _) => method.Name switch
    {
        "IsUnlocked" or "IsLevelEnough" or "IsReady" => true,
        "CheckActionRange" => rangeCheck?.Invoke() ?? ActionRangeCheck.Ok,
        _ => DispatchProxyStub.Default(method.ReturnType)
    });

    // 射程 0 的自身动作仅在锁定目标是玩家本人时才算在射程内；此代理读取真实 CheckActionRange 参数，
    // 用于模拟游戏 566 返回值而不调用无头进程中会抛异常的 ActionManager。
    public static IMemApiAction ActionByTarget(Func<uint, ResolvedActionTarget, ActionRangeCheck> check) => Proxy<IMemApiAction>((method, args) => method.Name switch
    {
        "IsUnlocked" or "IsLevelEnough" or "IsReady" => true,
        "CheckActionRange" => check((uint)args![0]!, (ResolvedActionTarget)args[1]!),
        _ => DispatchProxyStub.Default(method.ReturnType)
    });

    public static IMemApiAura Aura() => Proxy<IMemApiAura>((method, _) => method.Name == "IsInCombat" ? true : DispatchProxyStub.Default(method.ReturnType));

    public static IMemApiClient Client() => Proxy<IMemApiClient>((method, _) => method.Name == "get_LocalPlayer" ? new PlayerInfo("test", 100, JobId.Bard, (uint)CombatRoutineServiceFixture.ActorId) : DispatchProxyStub.Default(method.ReturnType));

    private static readonly ConcurrentQueue<string> OwnedConfigDirectories = new();
    private static int _processExitCleanupRegistered;

    // 保留无参重载以兼容既有宿主与 ACR 测试：每次调用分配独立临时目录并在进程退出时兜底清理。
    public static Dalamud.Plugin.IDalamudPluginInterface PluginInterface()
        => CreatePluginInterface(CreateIsolatedConfigDirectory());

    // 由调用方持有目录生命周期的插件界面替身重载（如夹具 Dispose 时即时回收）。
    public static Dalamud.Plugin.IDalamudPluginInterface PluginInterface(string configDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(configDirectory);
        return CreatePluginInterface(configDirectory);
    }

    // 分配隔离临时配置目录并一并返回，供需要显式释放的测试使用。
    public static (Dalamud.Plugin.IDalamudPluginInterface PluginInterface, TemporaryDirectory ConfigDirectory) IsolatedPluginInterface(string category = "AEAssist4.PluginConfig")
    {
        var directory = new TemporaryDirectory(category);
        return (CreatePluginInterface(directory.Path), directory);
    }

    private static Dalamud.Plugin.IDalamudPluginInterface CreatePluginInterface(string configDirectory)
        => Proxy<Dalamud.Plugin.IDalamudPluginInterface>((method, _) => method.Name == "GetPluginConfigDirectory" ? configDirectory : DispatchProxyStub.Default(method.ReturnType));

    private static string CreateIsolatedConfigDirectory()
    {
        var path = Path.Combine(Path.GetTempPath(), "AEAssist4.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        OwnedConfigDirectories.Enqueue(path);
        if (Interlocked.Exchange(ref _processExitCleanupRegistered, 1) == 0)
        {
            AppDomain.CurrentDomain.ProcessExit += static (_, _) =>
            {
                while (OwnedConfigDirectories.TryDequeue(out var dir))
                {
                    try
                    {
                        if (Directory.Exists(dir))
                            Directory.Delete(dir, true);
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        // 退出兜底清理忽略仍被占用的目录，避免干扰测试进程退出码。
                    }
                }
            };
        }

        return path;
    }

    private static T Proxy<T>(Func<MethodInfo, object?[]?, object?> handler) where T : class =>
        DispatchProxyStub.Create<T>(handler);
}

// 报告型执行宿主：`Freeze` 与 `ValidateLive` 仍走真实服务，`Request` 仅累加计数并记录目标。
public sealed class ReportingExecutionHost(CombatRoutineService service) : IActionExecutionHost
{
    private readonly IActionExecutionHost _service = service;

    public int Requests { get; private set; }

    public ResolvedActionTarget? LastTarget { get; private set; }

    public FrozenSubmission Freeze(ActionIntent intent, CombatFrame frame) => _service.Freeze(intent, frame);

    public ContractErrorCode ValidateLive(ActionIntent intent, uint actualId, ResolvedActionTarget target) => _service.ValidateLive(intent, actualId, target);

    public bool Request(ActionIntent intent, uint actualId, ResolvedActionTarget target)
    {
        Requests++;
        LastTarget = target;
        return true;
    }
}
