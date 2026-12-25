using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using AEAssist4.Framework.Di;
using Microsoft.Extensions.DependencyInjection;

namespace AEAssist4.Framework.Log;

/// <summary>纯托管战斗日志打包结果。</summary>
public readonly record struct CombatLogPackResult(
    bool Ok,
    string? ZipPath,
    int CombatLogCount,
    int GeneralLogCount,
    string? Error);

// 战斗日志工具启动器：打开日志目录及使用纯托管 ZipArchive 打包近期战斗日志与常规日志。
[Service]
public sealed class CombatLogToolsLauncher
{
    private const string PackScriptFileName = "pack-combat-logs.bat";
    private const int CopyBufferSize = 65_536;
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);
    private static readonly JsonSerializerOptions ManifestJsonOptions = new()
    {
        WriteIndented = true,
    };

    private readonly Func<ProcessStartInfo, Process?> _startProcess;
    private readonly bool _hasCustomStartProcess;

    [ActivatorUtilitiesConstructor]
    public CombatLogToolsLauncher()
        : this(static psi => Process.Start(psi), hasCustomStartProcess: false)
    {
    }

    internal CombatLogToolsLauncher(Func<ProcessStartInfo, Process?> startProcess)
        : this(startProcess, hasCustomStartProcess: true)
    {
    }

    private CombatLogToolsLauncher(Func<ProcessStartInfo, Process?> startProcess, bool hasCustomStartProcess)
    {
        _startProcess = startProcess ?? throw new ArgumentNullException(nameof(startProcess));
        _hasCustomStartProcess = hasCustomStartProcess;
    }

    public (bool Ok, string? Error) OpenLogDirectory(string logDir)
    {
        if (string.IsNullOrWhiteSpace(logDir))
            return (false, "Log directory is empty.");

        try
        {
            Directory.CreateDirectory(logDir);
            using var _ = _startProcess(new ProcessStartInfo
            {
                FileName = logDir,
                UseShellExecute = true,
            });
            return (true, null);
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    public static string? ResolvePackScriptPath(string? runtimeRoot, string? coreDir)
    {
        if (!string.IsNullOrWhiteSpace(runtimeRoot))
        {
            var directRuntime = Path.Combine(runtimeRoot, PackScriptFileName);
            if (File.Exists(directRuntime))
                return Path.GetFullPath(directRuntime);
        }

        if (!string.IsNullOrWhiteSpace(coreDir))
        {
            var directCore = Path.Combine(coreDir, PackScriptFileName);
            if (File.Exists(directCore))
                return Path.GetFullPath(directCore);
        }

        return SearchToolsInParents(runtimeRoot) ?? SearchToolsInParents(coreDir);
    }

    /// <summary>纯托管流式打包近期战斗日志（combats/*.jsonl）与常规日志（Log-*），产出包含 bundle-manifest.json 的 zip。</summary>
    public static CombatLogPackResult PackRecentLogs(
        string logDir,
        int count = 10,
        int? generalLogCount = null,
        string? outputZipPath = null)
    {
        if (string.IsNullOrWhiteSpace(logDir))
            return new(false, null, 0, 0, "Log directory is empty.");

        if (ContainsInvalidControlChars(logDir))
            return new(false, null, 0, 0, "Log directory contains invalid control characters.");

        if (!string.IsNullOrWhiteSpace(outputZipPath) && ContainsInvalidControlChars(outputZipPath))
            return new(false, null, 0, 0, "Output zip path contains invalid control characters.");

        string fullLogDir;
        try
        {
            fullLogDir = Path.GetFullPath(logDir);
        }
        catch (Exception ex)
        {
            return new(false, null, 0, 0, ex.Message);
        }

        var effectiveCount = count > 0 ? count : 10;
        var effectiveGeneralCount = generalLogCount is >= 0 ? generalLogCount.Value : effectiveCount;

        var selectedCombats = SelectNewestFiles(
            Path.Combine(fullLogDir, "combats"),
            "*.jsonl",
            effectiveCount,
            static _ => true);
        var selectedGenerals = effectiveGeneralCount > 0
            ? SelectNewestFiles(fullLogDir, "Log-*", effectiveGeneralCount, IsGeneralLogFile)
            : [];

        if (selectedCombats.Count == 0 && selectedGenerals.Count == 0)
            return new(false, null, 0, 0, $"No combat logs (*.jsonl) or general logs (Log-*) found in: {fullLogDir}");

        string zipPath;
        try
        {
            zipPath = !string.IsNullOrWhiteSpace(outputZipPath)
                ? Path.GetFullPath(outputZipPath)
                : Path.Combine(fullLogDir, $"combat-logs-{ReadWallClockLocal():yyyyMMdd_HHmmss}.zip");
            var zipParent = Path.GetDirectoryName(zipPath);
            if (!string.IsNullOrWhiteSpace(zipParent))
                Directory.CreateDirectory(zipParent);
        }
        catch (Exception ex)
        {
            return new(false, null, 0, 0, ex.Message);
        }

        var compressionLevel = CompressionLevel.SmallestSize;
        var tmpZipPath = $"{zipPath}.tmp-{Environment.ProcessId}-{Guid.NewGuid():N}";
        var buffer = new byte[CopyBufferSize];
        var manifestFiles = new List<BundleFileEntry>(selectedCombats.Count);
        var manifestGeneralFiles = new List<BundleFileEntry>(selectedGenerals.Count);

        try
        {
            using (var zipStream = new FileStream(tmpZipPath, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
            using (var archive = new ZipArchive(zipStream, ZipArchiveMode.Create, leaveOpen: false))
            {
                AddFilesToArchive(archive, selectedCombats, "combats/", compressionLevel, buffer, manifestFiles);
                AddFilesToArchive(archive, selectedGenerals, "logs/", compressionLevel, buffer, manifestGeneralFiles);

                var manifest = new BundleManifest(
                    PackedAtUtc: ReadWallClockUtc().ToString("o", CultureInfo.InvariantCulture),
                    Count: manifestFiles.Count,
                    GeneralLogCount: manifestGeneralFiles.Count,
                    CompressionLevel: compressionLevel.ToString(),
                    Files: manifestFiles,
                    GeneralLogs: manifestGeneralFiles);
                var manifestJson = JsonSerializer.Serialize(manifest, ManifestJsonOptions) + "\n";
                var manifestBytes = Utf8NoBom.GetBytes(manifestJson);
                var manifestEntry = archive.CreateEntry("bundle-manifest.json", compressionLevel);
                using var manifestStream = manifestEntry.Open();
                manifestStream.Write(manifestBytes, 0, manifestBytes.Length);
            }

            File.Move(tmpZipPath, zipPath, overwrite: true);
            return new(true, zipPath, manifestFiles.Count, manifestGeneralFiles.Count, null);
        }
        catch (Exception ex)
        {
            return new(false, null, 0, 0, ex.Message);
        }
        finally
        {
            if (File.Exists(tmpZipPath))
            {
                try { File.Delete(tmpZipPath); } catch { }
            }
        }
    }

    public (bool Ok, string? Error) LaunchPackRecentLogs(
        string logDir,
        string? runtimeRoot,
        string? coreDir,
        int count = 10,
        int? generalLogCount = null)
    {
        _ = runtimeRoot;
        _ = coreDir;

        var pack = PackRecentLogs(logDir, count, generalLogCount);
        if (!pack.Ok || string.IsNullOrWhiteSpace(pack.ZipPath))
            return (false, pack.Error);

        if (!OperatingSystem.IsWindows() && !_hasCustomStartProcess)
            return (true, null);

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "explorer.exe",
                UseShellExecute = false,
            };
            psi.ArgumentList.Add("/select,");
            psi.ArgumentList.Add(pack.ZipPath);

            using var process = _startProcess(psi);
            if (process is null)
                return (false, "Failed to locate packed archive in Explorer.");

            return (true, null);
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    private static List<FileInfo> SelectNewestFiles(
        string directory,
        string pattern,
        int limit,
        Func<FileInfo, bool> filter)
    {
        if (limit <= 0 || !Directory.Exists(directory))
            return [];

        var matches = new List<FileInfo>();
        foreach (var file in new DirectoryInfo(directory).EnumerateFiles(pattern, SearchOption.TopDirectoryOnly))
        {
            if (filter(file))
                matches.Add(file);
        }

        if (matches.Count == 0)
            return matches;

        matches.Sort(static (a, b) =>
        {
            var timeCmp = b.LastWriteTimeUtc.CompareTo(a.LastWriteTimeUtc);
            return timeCmp != 0 ? timeCmp : StringComparer.OrdinalIgnoreCase.Compare(b.Name, a.Name);
        });

        if (matches.Count > limit)
            matches.RemoveRange(limit, matches.Count - limit);

        return matches;
    }

    private static bool IsGeneralLogFile(FileInfo fileInfo)
    {
        if (!fileInfo.Name.StartsWith("Log-", StringComparison.OrdinalIgnoreCase))
            return false;
        if (fileInfo.Name.Contains(".tmp-", StringComparison.OrdinalIgnoreCase))
            return false;
        var ext = fileInfo.Extension;
        return !ext.Equals(".zip", StringComparison.OrdinalIgnoreCase)
            && !ext.Equals(".7z", StringComparison.OrdinalIgnoreCase);
    }

    private static void AddFilesToArchive(
        ZipArchive archive,
        List<FileInfo> files,
        string entryPrefix,
        CompressionLevel compressionLevel,
        byte[] buffer,
        List<BundleFileEntry> manifestEntries)
    {
        foreach (var file in files)
        {
            using var srcStream = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var entry = archive.CreateEntry(entryPrefix + file.Name, compressionLevel);
            var writeUtc = file.LastWriteTimeUtc;
            if (writeUtc.Year is >= 1980 and <= 2107)
                entry.LastWriteTime = new DateTimeOffset(writeUtc);

            long bytesCopied = 0;
            using (var entryStream = entry.Open())
            {
                int read;
                while ((read = srcStream.Read(buffer, 0, buffer.Length)) > 0)
                {
                    entryStream.Write(buffer, 0, read);
                    bytesCopied += read;
                }
            }

            manifestEntries.Add(new BundleFileEntry(
                Name: file.Name,
                Size: bytesCopied,
                LastWriteTimeUtc: writeUtc.ToString("o", CultureInfo.InvariantCulture)));
        }
    }

    [SuppressMessage("AEAssist4", "AEAS0008", Justification = "Wall-clock metadata for packed combat log archive filename.")]
    private static DateTime ReadWallClockLocal() => DateTime.Now;

    [SuppressMessage("AEAssist4", "AEAS0008", Justification = "Wall-clock UTC metadata for bundle-manifest.json packedAtUtc field.")]
    private static DateTime ReadWallClockUtc() => DateTime.UtcNow;

    private static bool ContainsInvalidControlChars(string value)
        => value.IndexOfAny(['\0', '\r', '\n']) >= 0;

    private static string? SearchToolsInParents(string? startDirectory)
    {
        if (string.IsNullOrWhiteSpace(startDirectory))
            return null;

        DirectoryInfo? current;
        try
        {
            current = new DirectoryInfo(Path.GetFullPath(startDirectory));
        }
        catch (Exception)
        {
            return null;
        }

        var sawBuildOutputDir = false;
        while (current is not null)
        {
            if (sawBuildOutputDir)
            {
                var candidate = Path.Combine(current.FullName, "tools", PackScriptFileName);
                if (File.Exists(candidate))
                    return Path.GetFullPath(candidate);
            }

            if (string.Equals(current.Name, "Output", StringComparison.OrdinalIgnoreCase)
                || string.Equals(current.Name, "bin", StringComparison.OrdinalIgnoreCase))
            {
                sawBuildOutputDir = true;
            }

            current = current.Parent;
        }

        return null;
    }

    private sealed record BundleManifest(
        [property: JsonPropertyName("packedAtUtc")] string PackedAtUtc,
        [property: JsonPropertyName("count")] int Count,
        [property: JsonPropertyName("generalLogCount")] int GeneralLogCount,
        [property: JsonPropertyName("compressionLevel")] string CompressionLevel,
        [property: JsonPropertyName("files")] List<BundleFileEntry> Files,
        [property: JsonPropertyName("generalLogs")] List<BundleFileEntry> GeneralLogs);

    private sealed record BundleFileEntry(
        [property: JsonPropertyName("name")] string Name,
        [property: JsonPropertyName("size")] long Size,
        [property: JsonPropertyName("lastWriteTimeUtc")] string LastWriteTimeUtc);
}
