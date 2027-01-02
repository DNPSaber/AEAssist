using System.Reflection;
using AEAssist4.Config;
using Dalamud.Configuration;
using Dalamud.Game;
using Dalamud.Game.Text;
using Dalamud.Game.Text.Sanitizer;
using Dalamud.Interface;
using Dalamud.Plugin;
using Dalamud.Plugin.Internal.Types.Manifest;
using Dalamud.Plugin.Ipc;
using Dalamud.Plugin.VersionInfo;
using Newtonsoft.Json;

namespace AEAssist4.Simulator.Mocks;

// IDalamudPluginInterface 的模拟实现：默认按实例分配独立临时目录并在释放时清理，避免并行测试共享配置文件冲突。
public class MockPluginInterface : IDalamudPluginInterface, IDisposable
{
    private readonly Dictionary<string, object> _sharedData = new(StringComparer.Ordinal);
    private IPluginConfiguration? _config;
    private readonly string _configDir;
    private readonly string _configFile;
    private readonly string _uiLanguage;
    private readonly bool _ownsConfigDir;
    private readonly bool _ownedByHost;
    private readonly MockManifest _manifest = new();
    private bool _disposed;

    public MockPluginInterface(
        IUiBuilder uiBuilder,
        string? configDirectory = null,
        string uiLanguage = "en",
        bool isolateRuntimeDirectory = true)
        : this(uiBuilder, configDirectory, uiLanguage, isolateRuntimeDirectory, ownedByHost: false)
    {
    }

    internal MockPluginInterface(
        IUiBuilder uiBuilder,
        string? configDirectory,
        string uiLanguage,
        bool isolateRuntimeDirectory,
        bool ownedByHost)
    {
        UiBuilder = uiBuilder;
        _ownsConfigDir = configDirectory is null;
        _ownedByHost = ownedByHost;
        _configDir = configDirectory ?? Path.Combine(Path.GetTempPath(), "AEAssist4Sim", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_configDir);
        // 指定隔离目录且启用运行时隔离时，让宿主也从这里解析 ACR，避免并行测试互相覆盖包文件；未启用时回落到产物目录以加载本地 ACR。
        AssemblyLocation = configDirectory is not null && isolateRuntimeDirectory
            ? new(Path.Combine(_configDir, "AEAssist4.dll"))
            : ResolveAssemblyLocation(_configDir);
        _configFile = Path.Combine(_configDir, "config.json");
        _uiLanguage = string.IsNullOrWhiteSpace(uiLanguage) ? "en" : uiLanguage;
    }

    private static FileInfo ResolveAssemblyLocation(string configDirectory)
    {
        var coreLocation = typeof(CoreEntry).Assembly.Location;
        var coreDir = string.IsNullOrWhiteSpace(coreLocation) ? null : Path.GetDirectoryName(coreLocation);
        var parent = string.IsNullOrWhiteSpace(coreDir) ? null : Directory.GetParent(coreDir);
        // 测试工程输出位于 bin/x64/<Config>/：按实例隔离运行时根目录，防止多分片进程并发向同一 bin/x64/<Config>/ACR 复制包触发文件锁冲突；
        // 离线模拟器位于 Output/<Config>/Simulator/（父目录为 Debug/Release），保留真实位置以直连同级 Output/<Config>/ACR。
        if (parent is not null && string.Equals(parent.Name, "x64", StringComparison.OrdinalIgnoreCase))
        {
            var isolatedRuntimeDir = Path.Combine(configDirectory, "Runtime");
            Directory.CreateDirectory(isolatedRuntimeDir);
            return new FileInfo(Path.Combine(isolatedRuntimeDir, "AEAssist4.dll"));
        }

        return new FileInfo(coreLocation);
    }

    ~MockPluginInterface() => Dispose(disposing: false);

    public void Dispose()
    {
        // 由 MockDalamudHost 持有时跳过容器级释放，避免 ServiceProvider.Dispose() 在 CoreLogger.Shutdown() 前提前删除临时目录。
        if (_ownedByHost)
            return;

        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }

    internal void DisposeFromHost()
    {
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing)
    {
        if (_disposed)
            return;
        _disposed = true;
        if (!_ownsConfigDir)
            return;
        try
        {
            DeleteDirectoryWithRetry(_configDir);
        }
        catch
        {
            // 临时目录清理受文件句柄延迟影响时静默忽略，不中断宿主卸载。
        }
    }

    private static void DeleteDirectoryWithRetry(string path, int timeoutMs = 3_000)
    {
        var deadline = Environment.TickCount64 + Math.Max(0, timeoutMs);
        for (var delayMs = 10; Directory.Exists(path); delayMs = Math.Min(250, delayMs * 2))
        {
            try
            {
                Directory.Delete(path, recursive: true);
                return;
            }
            catch (IOException ex) when (OperatingSystem.IsWindows()
                && (ex.HResult & 0xffff) is 32 or 33 or 145)
            {
                var remainingMs = deadline - Environment.TickCount64;
                if (remainingMs <= 0)
                    throw;
                Thread.Sleep((int)Math.Min(delayMs, remainingMs));
            }
        }
    }

    public IUiBuilder UiBuilder { get; }
    public IPluginManifest Manifest => _manifest;
    public FileInfo AssemblyLocation { get; }
    public DirectoryInfo ConfigDirectory => new(_configDir);
    public FileInfo ConfigFile => new(_configFile);
    public DirectoryInfo DalamudAssetDirectory => new(Path.GetTempPath());
    public string InternalName => "AEAssist4";
    public Guid WorkingPluginId => Guid.Empty;
    public Assembly Assembly => typeof(CoreEntry).Assembly;
    public string SourceRepository => "dev";
    public bool IsDev => true;
    public bool IsDevMenuOpen => false;
    public bool IsDebugging => false;
    public bool IsTesting => false;
    public bool IsInProfile => false;
    public bool IsAutoUpdateComplete => true;
    public bool AllowSeasonalEvents => true;
    public string UiLanguage => _uiLanguage;
    public PluginLoadReason Reason => PluginLoadReason.Installer;
    public DateTime LoadTime => DateTime.Now;
    public DateTime LoadTimeUTC => DateTime.UtcNow;
    public TimeSpan LoadTimeDelta => TimeSpan.Zero;
    public XivChatType GeneralChatType => XivChatType.Echo;
    private IReadOnlyList<IExposedPlugin> _installedPlugins = [];
    public IEnumerable<IExposedPlugin> InstalledPlugins => _installedPlugins;
    public ISanitizer Sanitizer => new MockSanitizer();

    /// <summary>设置模拟的已安装插件列表，并可选触发 <see cref="ActivePluginsChanged"/> 事件。</summary>
    public void SetInstalledPlugins(IReadOnlyList<IExposedPlugin>? plugins, bool notify = true)
    {
        _installedPlugins = plugins ?? [];
        if (notify)
            ActivePluginsChanged?.Invoke(null!);
    }

    public event IDalamudPluginInterface.ActivePluginsChangedDelegate? ActivePluginsChanged;
    public event IDalamudPluginInterface.LanguageChangedDelegate? LanguageChanged;

    public object? GetService(Type serviceType) => null;

    public IPluginConfiguration? GetPluginConfig()
    {
        if (_config != null) return _config;
        if (File.Exists(_configFile))
        {
            try
            {
                var json = File.ReadAllText(_configFile);
                _config = JsonConvert.DeserializeObject<Configuration>(json);
            }
            catch { _config = null; }
        }
        return _config;
    }

    public void SavePluginConfig(IPluginConfiguration? currentConfig)
    {
        _config = currentConfig;
        if (currentConfig != null)
        {
            var json = JsonConvert.SerializeObject(currentConfig, Formatting.Indented);
            File.WriteAllText(_configFile, json);
        }
    }

    public string GetPluginConfigDirectory() => _configDir;
    public string GetPluginLocDirectory() => _configDir;

    public Task<PluginUpdate?> CheckForUpdateAsync() => Task.FromResult<PluginUpdate?>(null);
    public T? Create<T>(params object[] scopedObjects) where T : class => throw new NotImplementedException();
    public Task<T> CreateAsync<T>(params object[] scopedObjects) where T : class => throw new NotImplementedException();
    public bool Inject(object instance, params object[] scopedObjects) => false;
    public Task InjectAsync(object instance, params object[] scopedObjects) => Task.CompletedTask;
    public bool OpenPluginInstallerTo(Dalamud.Interface.PluginInstallerOpenKind openTo, string? searchText) => false;
    public bool OpenDalamudSettingsTo(Dalamud.Interface.SettingsOpenKind openTo, string? searchText) => false;
    public bool OpenDeveloperMenu() => false;
    public IExposedPlugin? GetPlugin(Assembly assembly) => null;
    public IExposedPlugin? GetPlugin(System.Runtime.Loader.AssemblyLoadContext context) => null;
    public IDalamudVersionInfo GetDalamudVersion() => throw new NotImplementedException();
    public T? GetData<T>(string tag) where T : class =>
        _sharedData.TryGetValue(tag, out var value) ? value as T : default;

    public T GetOrCreateData<T>(string tag, Func<T> dataGenerator) where T : class
    {
        if (_sharedData.TryGetValue(tag, out var existing) && existing is T typed)
            return typed;
        var created = dataGenerator();
        _sharedData[tag] = created;
        return created;
    }

    public void RelinquishData(string tag) => _sharedData.Remove(tag);

    public bool TryGetData<T>(string tag, out T data) where T : class
    {
        if (_sharedData.TryGetValue(tag, out var value) && value is T typed)
        {
            data = typed;
            return true;
        }
        data = null!;
        return false;
    }

    public ICallGateProvider<TRet> GetIpcProvider<TRet>(string name) => throw new NotImplementedException();
    public ICallGateProvider<T1, TRet> GetIpcProvider<T1, TRet>(string name) => throw new NotImplementedException();
    public ICallGateProvider<T1, T2, TRet> GetIpcProvider<T1, T2, TRet>(string name) => throw new NotImplementedException();
    public ICallGateProvider<T1, T2, T3, TRet> GetIpcProvider<T1, T2, T3, TRet>(string name) => throw new NotImplementedException();
    public ICallGateProvider<T1, T2, T3, T4, TRet> GetIpcProvider<T1, T2, T3, T4, TRet>(string name) => throw new NotImplementedException();
    public ICallGateProvider<T1, T2, T3, T4, T5, TRet> GetIpcProvider<T1, T2, T3, T4, T5, TRet>(string name) => throw new NotImplementedException();
    public ICallGateProvider<T1, T2, T3, T4, T5, T6, TRet> GetIpcProvider<T1, T2, T3, T4, T5, T6, TRet>(string name) => throw new NotImplementedException();
    public ICallGateProvider<T1, T2, T3, T4, T5, T6, T7, TRet> GetIpcProvider<T1, T2, T3, T4, T5, T6, T7, TRet>(string name) => throw new NotImplementedException();
    public ICallGateProvider<T1, T2, T3, T4, T5, T6, T7, T8, TRet> GetIpcProvider<T1, T2, T3, T4, T5, T6, T7, T8, TRet>(string name) => throw new NotImplementedException();

    public ICallGateSubscriber<TRet> GetIpcSubscriber<TRet>(string name) => throw new NotImplementedException();
    public string? CompanyOffers { get; set; }
    public bool InventoryRulesAvailable { get; set; }
    public Func<string, string>? StoragePreview { get; set; }
    public bool DesynthRulesAvailable { get; set; }
    public bool GearsetterAvailable { get; set; }
    public bool GearUpgradesAvailable { get; set; }
    public bool GlamourCollectionAvailable { get; set; }
    public bool CrossSortCollectionAvailable { get; set; }
    public Func<string, string>? CrossSortCollectionQuery { get; set; }
    public Func<string, string>? CrossSortCollectionDetails { get; set; }
    public Func<uint, bool>? GlamourCollectionQuery { get; set; }

    public ICallGateSubscriber<T1, TRet> GetIpcSubscriber<T1, TRet>(string name)
    {
        const string prefix = "CrossSort.Company.V1.";
        const string inventory = "CrossSort.Inventory.V1.";
        const string storage = "CrossSort.Storage.V1.";
        var space = name.StartsWith(storage, StringComparison.Ordinal) &&
                    name[storage.Length..] is "Preview" or "Begin" or "Poll" or "Cancel";
        const string desynth = "CrossSort.Inventory.V2.";
        var upgrades = name == "CrossSort.Gear.V1.Recommend";
        var glamour = name == "GlamourLog.IsContentComplete" && typeof(T1) == typeof(uint) && typeof(TRet) == typeof(bool);
        var collection = name is "CrossSort.Collection.V1.Duty" or "CrossSort.Collection.V2.Duty";
        var gearsetter = name == "Gearsetter.GetRecommendationsForGearset" && typeof(T1) == typeof(byte);
        var rules = (name.StartsWith(inventory, StringComparison.Ordinal) ||
                     name.StartsWith(desynth, StringComparison.Ordinal)) &&
                    name[inventory.Length..] is "Begin" or "Poll" or "Cancel";
        var company = name.StartsWith(prefix, StringComparison.Ordinal) &&
                      name[prefix.Length..] is "Offers" or "Check" or "Begin" or "Poll" or "Cancel";
        if (!gearsetter && !glamour && (typeof(T1) != typeof(string) || typeof(TRet) != typeof(string) ||
                (!rules && !company && !upgrades && !collection && !space)))
            throw new NotImplementedException();
        var gate = DispatchProxy.Create<ICallGateSubscriber<T1, TRet>, CompanyGate>();
        var proxy = (CompanyGate)(object)gate;
        proxy.Plugin = this;
        proxy.IsInventory = rules;
        proxy.IsStorage = space;
        proxy.IsPreview = name == storage + "Preview";
        proxy.IsDesynth = name.StartsWith(desynth, StringComparison.Ordinal);
        proxy.IsGearsetter = gearsetter;
        proxy.IsGearUpgrade = upgrades;
        proxy.IsGlamourCollection = glamour;
        proxy.IsCrossSortCollection = collection;
        proxy.IsCollectionDetails = name == "CrossSort.Collection.V2.Duty";
        proxy.IsCatalog = name == prefix + "Offers";
        return gate;
    }

    // 仅用于模拟器选品测试，交易入口始终拒绝执行。
    public class CompanyGate : DispatchProxy
    {
        internal MockPluginInterface Plugin = null!;
        internal bool IsCatalog;
        internal bool IsInventory;
        internal bool IsStorage;
        internal bool IsPreview;
        internal bool IsDesynth;
        internal bool IsGearsetter;
        internal bool IsGearUpgrade;
        internal bool IsGlamourCollection;
        internal bool IsCrossSortCollection;
        internal bool IsCollectionDetails;
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => targetMethod?.Name switch
        {
            "get_HasFunction" when IsGlamourCollection => Plugin.GlamourCollectionAvailable,
            "get_HasFunction" when IsCollectionDetails => Plugin.CrossSortCollectionDetails != null,
            "InvokeFunc" when IsCollectionDetails && args is [string request] => Plugin.CrossSortCollectionDetails?.Invoke(request) ?? "unknown",
            "get_HasFunction" when IsCrossSortCollection => Plugin.CrossSortCollectionAvailable,
            "InvokeFunc" when IsGlamourCollection && args is [uint duty] => Plugin.GlamourCollectionQuery?.Invoke(duty) ?? false,
            "InvokeFunc" when IsCrossSortCollection && args is [string input] => Plugin.CrossSortCollectionQuery?.Invoke(input) ?? "1|2",
            "get_HasFunction" when IsGearUpgrade => Plugin.GearUpgradesAvailable,
            "get_HasFunction" when IsGearsetter => Plugin.GearsetterAvailable,
            "get_HasFunction" when IsDesynth => Plugin.DesynthRulesAvailable,
            "get_HasFunction" when IsStorage => Plugin.StoragePreview != null,
            "InvokeFunc" when IsPreview && args is [string query] => Plugin.StoragePreview?.Invoke(query) ?? "unknown",
            "get_HasFunction" => IsInventory ? Plugin.InventoryRulesAvailable : Plugin.CompanyOffers != null,
            "InvokeFunc" when IsCatalog && args is [""] => Plugin.CompanyOffers ?? "",
            "InvokeFunc" => "failed:Simulator",
            _ => throw new NotImplementedException()
        };
    }
    public ICallGateSubscriber<T1, T2, TRet> GetIpcSubscriber<T1, T2, TRet>(string name) => throw new NotImplementedException();
    public ICallGateSubscriber<T1, T2, T3, TRet> GetIpcSubscriber<T1, T2, T3, TRet>(string name) => throw new NotImplementedException();
    public ICallGateSubscriber<T1, T2, T3, T4, TRet> GetIpcSubscriber<T1, T2, T3, T4, TRet>(string name) => throw new NotImplementedException();
    public ICallGateSubscriber<T1, T2, T3, T4, T5, TRet> GetIpcSubscriber<T1, T2, T3, T4, T5, TRet>(string name) => throw new NotImplementedException();
    public ICallGateSubscriber<T1, T2, T3, T4, T5, T6, TRet> GetIpcSubscriber<T1, T2, T3, T4, T5, T6, TRet>(string name) => throw new NotImplementedException();
    public ICallGateSubscriber<T1, T2, T3, T4, T5, T6, T7, TRet> GetIpcSubscriber<T1, T2, T3, T4, T5, T6, T7, TRet>(string name) => throw new NotImplementedException();
    public ICallGateSubscriber<T1, T2, T3, T4, T5, T6, T7, T8, TRet> GetIpcSubscriber<T1, T2, T3, T4, T5, T6, T7, T8, TRet>(string name) => throw new NotImplementedException();
}

// ISanitizer 的模拟实现：直接原样返回，不做净化。
public class MockSanitizer : ISanitizer
{
    public string Sanitize(string text) => text;
    public string Sanitize(string text, ClientLanguage language) => text;
    public IEnumerable<string> Sanitize(IEnumerable<string> texts) => texts;
    public IEnumerable<string> Sanitize(IEnumerable<string> texts, ClientLanguage language) => texts;
}
