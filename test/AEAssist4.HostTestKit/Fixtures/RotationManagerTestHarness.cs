using System.Reflection;
using System.Runtime.CompilerServices;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework;
using AEAssist4.Framework.Localization;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Services;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using Microsoft.Extensions.DependencyInjection;

namespace AEAssist4.CombatRoutine.Tests;

// 可释放的 `RotationManager` 测试夹具：集中封装最小 `CombatRoutineService` 桩装配，
// 并确保 `RotationManager`、`RotationUiService`、`ServiceProvider` 与托管临时目录一并释放。
public sealed class RotationManagerTestHarness : IDisposable
{
    private readonly TemporaryDirectory? _ownedRoot;
    private bool _disposed;

    public RotationManagerTestHarness(
        string? acrRootDirectory = null,
        IDalamudPluginInterface? pluginInterface = null,
        Configuration? configuration = null,
        IClock? clock = null,
        RuntimePathLayout? pathLayout = null,
        ICombatFrameSnapshotSource? snapshotSource = null,
        IMemApiClient? client = null,
        IMemApiDuty? duty = null,
        ILocalization? localization = null,
        TimelineInterpreter? timeline = null,
        JobId? initialJob = JobId.Bard)
    {
        if (pluginInterface is null)
        {
            _ownedRoot = new TemporaryDirectory("AEAssist4.RotationManager");
            var pluginDir = Path.Combine(_ownedRoot.Path, "plugin");
            var configDir = Path.Combine(_ownedRoot.Path, "config");
            Directory.CreateDirectory(pluginDir);
            Directory.CreateDirectory(configDir);
            PluginInterface = CreatePluginInterface(pluginDir, configDir);
        }
        else
        {
            PluginInterface = pluginInterface;
        }

        Configuration = configuration ?? new Configuration();
        UiService = new RotationUiService();
        Services = new ServiceCollection()
            .AddSingleton<IClock>(clock ?? new Clock())
            .BuildServiceProvider();

        CombatRoutineService = CreateUninitializedService(snapshotSource ?? new EmptySnapshotSource());

        var clientStub = client ?? DispatchProxyStub.Create<IMemApiClient>((method, _) => method.Name switch
        {
            "get_IsLoggedIn" => true,
            "get_CurrentJob" => initialJob,
            _ => DispatchProxyStub.Default(method.ReturnType),
        });
        var commands = DispatchProxyStub.Create<ICommandManager>((method, _) =>
            method.Name is "AddHandler" or "RemoveHandler" ? false : DispatchProxyStub.Default(method.ReturnType));
        var chatGui = DispatchProxyStub.Create<IChatGui>((method, _) => DispatchProxyStub.Default(method.ReturnType));
        var toastGui = DispatchProxyStub.Create<IToastGui>((method, _) => DispatchProxyStub.Default(method.ReturnType));
        var dutyStub = duty ?? DispatchProxyStub.Create<IMemApiDuty>((method, _) => DispatchProxyStub.Default(method.ReturnType));

        Manager = new RotationManager(
            CombatRoutineService,
            clientStub,
            UiService,
            localization ?? new StubLocalization(),
            PluginInterface,
            commands,
            chatGui,
            toastGui,
            Configuration,
            Services,
            timeline ?? new TimelineInterpreter(),
            pathLayout,
            dutyStub);

        if (!string.IsNullOrWhiteSpace(acrRootDirectory))
            Manager.SetAcrRootDirectory(acrRootDirectory);
    }

    public RotationManager Manager { get; }

    public CombatRoutineService CombatRoutineService { get; }

    public RotationUiService UiService { get; }

    public Configuration Configuration { get; }

    public IDalamudPluginInterface PluginInterface { get; }

    public ServiceProvider Services { get; }

    public string? RootDirectory => _ownedRoot?.Path;

    public static IDalamudPluginInterface CreatePluginInterface(string pluginDirectory, string configDirectory, string uiLanguage = "en")
        => DispatchProxyStub.Create<IDalamudPluginInterface>((method, _) => method.Name switch
        {
            "get_AssemblyLocation" => new FileInfo(Path.Combine(pluginDirectory, "AEAssist4.dll")),
            "GetPluginConfigDirectory" => configDirectory,
            "SavePluginConfig" => null,
            "get_UiLanguage" => uiLanguage,
            _ => DispatchProxyStub.Default(method.ReturnType),
        });

    private static CombatRoutineService CreateUninitializedService(ICombatFrameSnapshotSource snapshotSource)
    {
        var service = (CombatRoutineService)RuntimeHelpers.GetUninitializedObject(typeof(CombatRoutineService));
        SetPrivateField(service, "_execution", new CombatScheduler());
        SetPrivateField(service, "_frames", new CombatFramePublisher(snapshotSource, new TargetMemory()));
        SetPrivateField(service, "_rejections", new TargetRejectionMemory());
        SetPrivateField(service, "_targetAdmissionLog", new TargetSelectionLog());
        return service;
    }

    private static void SetPrivateField<T>(CombatRoutineService target, string fieldName, T value)
    {
        var field = typeof(CombatRoutineService).GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new MissingFieldException(typeof(CombatRoutineService).FullName, fieldName);
        field.SetValue(target, value);
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        Manager.Dispose();
        UiService.Dispose();
        Services.Dispose();
        _ownedRoot?.Dispose();
    }

    private sealed class EmptySnapshotSource : ICombatFrameSnapshotSource
    {
        public long MonotonicTimeMs => 0;

        public CombatFrameHeader ReadHeader(long sampledAtMs) => new(sampledAtMs, 1, 1);

        public PlayerSnapshot? ReadPlayer() => null;

        public bool TryCopyEntities(Span<EntitySnapshot> destination, out int count)
        {
            count = 0;
            return true;
        }

        public bool TryCopyParty(Span<PartyMemberSnapshot> destination, out int count)
        {
            count = 0;
            return true;
        }

        public bool TryCopyStatuses(Span<StatusSnapshot> destination, out int count)
        {
            count = 0;
            return true;
        }

        public int CopyEvents(long windowStartMs, long windowEndMs, Span<CombatEvent> destination, out EventLoss loss)
        {
            loss = new(EventLossKind.Complete, null);
            return 0;
        }
    }
}
