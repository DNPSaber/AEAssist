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
        string? dutiesDir = null;
        string? overridesDir = null;
        string? logsDir = null;
        string? cacheDir = null;
        string? acrDir = null;
        string? openDuty = null;
        var lang = "auto";
        var openBrowser = true;

        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            switch (arg)
            {
                case "--port" when i + 1 < args.Length:
                    if (!int.TryParse(args[++i], NumberStyles.Integer, CultureInfo.InvariantCulture, out port) || port is < 0 or > 65535)
                    {
                        Console.Error.WriteLine("[Studio] Invalid --port value.");
                        return 2;
                    }
                    break;
                case "--duties-dir" when i + 1 < args.Length:
                case "--scripts-dir" when i + 1 < args.Length:
                    dutiesDir = args[++i];
                    break;
                case "--overrides-dir" when i + 1 < args.Length:
                    overridesDir = args[++i];
                    break;
                case "--logs-dir" when i + 1 < args.Length:
                    logsDir = args[++i];
                    break;
                case "--cache-dir" when i + 1 < args.Length:
                    cacheDir = args[++i];
                    break;
                case "--acr-dir" when i + 1 < args.Length:
                    acrDir = args[++i];
                    break;
                case "--lang" when i + 1 < args.Length:
                    lang = args[++i];
                    break;
                case "--open-duty" when i + 1 < args.Length:
                    openDuty = args[++i];
                    break;
                case "--no-browser":
                    openBrowser = false;
                    break;
                case "--help":
                case "-h":
                    PrintUsage();
                    return 0;
            }
        }

        var allowedAcrDirs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(acrDir) && Directory.Exists(acrDir))
            allowedAcrDirs["default"] = Path.GetFullPath(acrDir);

        var options = new StudioOptions
        {
            Port = port,
            ScriptsDirectory = dutiesDir,
            OverridesDirectory = overridesDir,
            CombatLogsDirectory = logsDir,
            CacheDirectory = cacheDir,
            DefaultAcrDirectory = acrDir,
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
        Console.WriteLine($"[Studio] Duties   : {server.Workspace.ScriptsDirectory}");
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
        Console.WriteLine("  --duties-dir <path>     Directory containing data/duties/manifest.json");
        Console.WriteLine("  --overrides-dir <path>  Directory for Config/Mechanics/Overrides/<DutyKey>/*");
        Console.WriteLine("  --logs-dir <path>       Allowed directory for local combat-log-v1 .jsonl files");
        Console.WriteLine("  --cache-dir <path>      Roslyn compile cache directory for optional .cs overrides");
        Console.WriteLine("  --acr-dir <path>        Server-whitelisted ACR directory for Tri-Engine replay");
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
}
