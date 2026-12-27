using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace AEAssist4.Studio;

/// <summary>
/// Studio 独立桌面命令行入口：启动本地回环 HTTP 服务并自动打开默认浏览器。
/// </summary>
[SuppressMessage(
    "AEAssist4",
    "AEAS0010",
    Justification = "Standalone CLI entry point runs async loopback HTTP studio server until Ctrl+C.")]
public static class Program
{
    /// <summary>命令行主入口。</summary>
    public static async Task<int> Main(string[] args)
    {
        var port = StudioOptions.DefaultCliPort;
        string? packsDir = null;
        string? bundledPacksDir = null;
        var packId = "local";
        string? overridesDir = null;
        string? logsDir = null;
        string? cacheDir = null;
        string? acrDir = null;
        string? userAcrDir = null;
        string? openDuty = null;
        var lang = "auto";
        var openBrowser = true;

        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            switch (arg)
            {
                case "--port":
                    if (i + 1 >= args.Length)
                    {
                        Console.Error.WriteLine("[Studio] Missing value for --port.");
                        return 2;
                    }
                    if (!int.TryParse(args[++i], NumberStyles.Integer, CultureInfo.InvariantCulture, out port) || port is < 0 or > 65535)
                    {
                        Console.Error.WriteLine("[Studio] Invalid --port value.");
                        return 2;
                    }
                    break;
                case "--packs-dir":
                    if (i + 1 >= args.Length) { Console.Error.WriteLine($"[Studio] Missing value for {arg}."); return 2; }
                    packsDir = args[++i];
                    break;
                case "--bundled-packs-dir":
                    if (i + 1 >= args.Length) { Console.Error.WriteLine($"[Studio] Missing value for {arg}."); return 2; }
                    bundledPacksDir = args[++i];
                    break;
                case "--pack-id":
                    if (i + 1 >= args.Length) { Console.Error.WriteLine($"[Studio] Missing value for {arg}."); return 2; }
                    packId = args[++i];
                    break;
                case "--overrides-dir":
                    if (i + 1 >= args.Length) { Console.Error.WriteLine($"[Studio] Missing value for {arg}."); return 2; }
                    overridesDir = args[++i];
                    break;
                case "--logs-dir":
                    if (i + 1 >= args.Length) { Console.Error.WriteLine($"[Studio] Missing value for {arg}."); return 2; }
                    logsDir = args[++i];
                    break;
                case "--cache-dir":
                    if (i + 1 >= args.Length) { Console.Error.WriteLine($"[Studio] Missing value for {arg}."); return 2; }
                    cacheDir = args[++i];
                    break;
                case "--acr-dir":
                    if (i + 1 >= args.Length) { Console.Error.WriteLine($"[Studio] Missing value for {arg}."); return 2; }
                    acrDir = args[++i];
                    break;
                case "--user-acr-dir":
                    if (i + 1 >= args.Length) { Console.Error.WriteLine($"[Studio] Missing value for {arg}."); return 2; }
                    userAcrDir = args[++i];
                    break;
                case "--lang":
                    if (i + 1 >= args.Length) { Console.Error.WriteLine($"[Studio] Missing value for {arg}."); return 2; }
                    lang = args[++i];
                    break;
                case "--open-duty":
                    if (i + 1 >= args.Length) { Console.Error.WriteLine($"[Studio] Missing value for {arg}."); return 2; }
                    openDuty = args[++i];
                    break;
                case "--no-browser":
                    openBrowser = false;
                    break;
                case "--help":
                case "-h":
                    PrintUsage();
                    return 0;
                default:
                    Console.Error.WriteLine($"[Studio] Unknown argument: {arg}");
                    PrintUsage();
                    return 2;
            }
        }

        // 离线双击启动（位于 .../Tools/Studio/）时，尝试从同级 runtime-paths.json 补齐未显式传入的内置与用户目录。
        var pointer = TryLoadRuntimePathsPointer();
        if (pointer is not null)
        {
            if (string.IsNullOrWhiteSpace(packsDir) && !string.IsNullOrWhiteSpace(pointer.PacksDir))
                packsDir = pointer.PacksDir;
            if (string.IsNullOrWhiteSpace(bundledPacksDir) && !string.IsNullOrWhiteSpace(pointer.BundledPacksDir) && Directory.Exists(pointer.BundledPacksDir))
                bundledPacksDir = pointer.BundledPacksDir;
            if (string.IsNullOrWhiteSpace(acrDir) && !string.IsNullOrWhiteSpace(pointer.BundledAcrDir) && Directory.Exists(pointer.BundledAcrDir))
                acrDir = pointer.BundledAcrDir;
            if (string.IsNullOrWhiteSpace(userAcrDir) && !string.IsNullOrWhiteSpace(pointer.AcrDir) && Directory.Exists(pointer.AcrDir))
                userAcrDir = pointer.AcrDir;
            if (string.IsNullOrWhiteSpace(logsDir) && !string.IsNullOrWhiteSpace(pointer.LogDir))
                logsDir = pointer.LogDir;
        }

        var allowedAcrDirs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(acrDir) && Directory.Exists(acrDir))
        {
            var fullBundledAcr = Path.GetFullPath(acrDir);
            allowedAcrDirs["bundled"] = fullBundledAcr;
            allowedAcrDirs["default"] = fullBundledAcr;
        }
        if (!string.IsNullOrWhiteSpace(userAcrDir) && Directory.Exists(userAcrDir))
        {
            var fullUserAcr = Path.GetFullPath(userAcrDir);
            allowedAcrDirs["user"] = fullUserAcr;
            allowedAcrDirs.TryAdd("default", fullUserAcr);
        }

        if (!StudioWorkspace.TryValidateUserPackId(packId, out var packIdError))
        {
            Console.Error.WriteLine($"[Studio] Invalid --pack-id: {packIdError}");
            return 2;
        }

        var options = new StudioOptions
        {
            Port = port,
            PacksDirectory = packsDir,
            BundledPacksDirectory = bundledPacksDir,
            PackId = packId,
            OverridesDirectory = overridesDir,
            CombatLogsDirectory = logsDir,
            CacheDirectory = cacheDir,
            DefaultAcrDirectory = acrDir,
            UserAcrDirectory = userAcrDir,
            AllowedAcrDirectories = allowedAcrDirs.Count > 0 ? allowedAcrDirs : null,
            Lang = lang,
            OpenDuty = openDuty,
            OpenBrowser = openBrowser,
        };

        await using var server = new StudioServer(options);
        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            cts.Cancel();
        };

        Console.WriteLine($"[Studio] Listening on {server.BaseUri}");
        Console.WriteLine($"[Studio] Packs    : {server.Workspace.PacksDirectory}");
        if (!string.IsNullOrWhiteSpace(server.Workspace.BundledPacksDirectory))
            Console.WriteLine($"[Studio] Bundled  : {server.Workspace.BundledPacksDirectory}");
        Console.WriteLine($"[Studio] UserPack : {server.Workspace.UserDutiesDirectory}");
        Console.WriteLine($"[Studio] Official : {server.Workspace.OfficialDutiesDirectory}");
        Console.WriteLine($"[Studio] Overrides: {server.Workspace.OverridesDirectory}");
        Console.WriteLine($"[Studio] Indexed  : {server.Workspace.DutyCatalog.Count} duties, {server.Workspace.FlowCatalog.Documents.Count} flows loaded.");
        Console.WriteLine("[Studio] Press Ctrl+C to stop.");

        if (openBrowser)
        {
            try
            {
                var launchUrl = BuildLaunchUrl(server.BaseUri, openDuty);
                Process.Start(new ProcessStartInfo(launchUrl) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[Studio] Failed to launch browser automatically: {ex.Message}");
            }
        }

        await server.RunAsync(cts.Token).ConfigureAwait(false);
        return 0;
    }

    private static void PrintUsage()
    {
        Console.WriteLine("AEAssist4 Studio (Loopback Pure-JSON Duty / Flow / 2D Replay Tool)");
        Console.WriteLine("Usage: dotnet AEAssist4.Studio.dll [options]");
        Console.WriteLine("  --port <0..65535>       Loopback port (default: 39480, 0 = auto)");
        Console.WriteLine("  --packs-dir <path>          Writable user Packs root (packs at <packsDir>/<packId>/{duties,timeline})");
        Console.WriteLine("  --bundled-packs-dir <path>  Read-only bundled Packs root (production install; default: auto)");
        Console.WriteLine("  --pack-id <id>              Writable user pack id for saved flows/overrides (default: local; _official is read-only)");
        Console.WriteLine("  --overrides-dir <path>   Directory for user script/waymark overrides");
        Console.WriteLine("  --logs-dir <path>       Allowed directory for local combat-log-v1 .jsonl files");
        Console.WriteLine("  --cache-dir <path>      Roslyn compile cache directory for optional .cs overrides");
        Console.WriteLine("  --acr-dir <path>        Server-whitelisted bundled ACR directory for Tri-Engine replay");
        Console.WriteLine("  --user-acr-dir <path>   Server-whitelisted user/external ACR directory (overrides bundled)");
        Console.WriteLine("  --lang <zh-CN|en|auto>  Initial UI language");
        Console.WriteLine("  --open-duty <key|tid>   Open directly on the Flow tab for a dutyKey or TerritoryId");
        Console.WriteLine("  --no-browser            Do not auto-open browser");
    }

    private static string BuildLaunchUrl(Uri baseUri, string? openDuty)
    {
        if (string.IsNullOrWhiteSpace(openDuty))
            return baseUri.ToString();

        var root = baseUri.ToString().TrimEnd('/');
        return $"{root}/#tab=flow&duty={Uri.EscapeDataString(openDuty.Trim())}";
    }

    internal static RuntimePathsPointer? TryLoadRuntimePathsPointer(string? baseDir = null)
    {
        var start = string.IsNullOrWhiteSpace(baseDir) ? AppContext.BaseDirectory : baseDir;
        if (string.IsNullOrWhiteSpace(start))
            return null;

        try
        {
            var cursor = Path.TrimEndingDirectorySeparator(Path.GetFullPath(start));
            for (var depth = 0; depth < 3 && !string.IsNullOrEmpty(cursor); depth++)
            {
                var candidate = Path.Combine(cursor, "runtime-paths.json");
                if (File.Exists(candidate))
                {
                    var pointer = System.Text.Json.JsonSerializer.Deserialize<RuntimePathsPointer>(
                        File.ReadAllText(candidate),
                        PointerJsonOptions);
                    // 全量迁移：只接受 v2 指针（packsDir/bundledPacksDir）。
                    return pointer is { SchemaVersion: 2 } ? pointer : null;
                }

                var next = Path.GetDirectoryName(cursor);
                if (string.IsNullOrEmpty(next) || string.Equals(next, cursor, StringComparison.OrdinalIgnoreCase))
                    break;
                cursor = next;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
        }

        return null;
    }

    private static readonly System.Text.Json.JsonSerializerOptions PointerJsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    internal sealed record RuntimePathsPointer
    {
        public int SchemaVersion { get; init; } = 2;
        public string? InstallDir { get; init; }
        public string? DataRootDir { get; init; }
        public string? PacksDir { get; init; }
        public string? BundledPacksDir { get; init; }
        public string? BundledAcrDir { get; init; }
        public string? AcrDir { get; init; }
        public string? LogDir { get; init; }
    }
}
