using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AEAssist4.Loader.Updater;

// 更新状态：记录上次发布版本、各可选包版本、受管文件、哈希缓存与未完成的应用日志。
// 放在插件配置目录，跨游戏重启保留；损坏时改名留存并从空状态开始（宁可少删，不可误删）。
internal sealed class UpdateState
{
    public int SchemaVersion { get; set; } = 1;

    public string? ReleaseVersion { get; set; }

    public string? ReleaseId { get; set; }

    public string? ManifestETag { get; set; }

    public string? RuntimeRoot { get; set; }

    public List<string> ManagedFiles { get; set; } = [];

    // 用户勾选/已启用的可选内容包；null = 尚未迁移，Loader 会按「本地已存在该包或清单默认勾选」初始化一次。
    public List<string>? EnabledOptionalModules { get; set; }

    // 每个可选内容包各自安装的版本号（键为 module id，如 timelines / timeline-skills）。
    public Dictionary<string, string> ModuleVersions { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public Dictionary<string, LocalFileStamp> LocalFiles { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    // Core 更新的未确认事务日志（待 Core 加载成功后确认清理，失败时回滚）。
    public PendingApply? PendingApply { get; set; }

    // 可选内容包独立更新/卸载的事务日志，与 Core 的 PendingApply 互不干扰。
    public PendingApply? PendingModuleApply { get; set; }

    public DateTimeOffset? LastUpdatedUtc { get; set; }
}

// 本地文件校验缓存（大小、修改时间与 SHA-256）。
internal sealed class LocalFileStamp
{
    public long Size { get; set; }

    public long MtimeUtcTicks { get; set; }

    public string Sha256 { get; set; } = string.Empty;
}

// 待确认的原子更新事务记录：崩溃或加载失败时据此还原受管文件与先前版本信息。
internal sealed class PendingApply
{
    public UpdatePlanScope Scope { get; set; } = UpdatePlanScope.All;

    public string? TargetModuleId { get; set; }

    public string BackupDirectory { get; set; } = string.Empty;

    public bool HasPreviousSnapshot { get; set; }

    [JsonPropertyName("applyCompleted")]
    public bool ApplyCompleted { get; set; }

    [JsonPropertyName("launchAttempted")]
    public bool LaunchAttempted { get; set; }

    public string? PreviousReleaseVersion { get; set; }

    public string? PreviousReleaseId { get; set; }

    public List<string> PreviousManagedFiles { get; set; } = [];

    public Dictionary<string, LocalFileStamp> PreviousLocalFiles { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public Dictionary<string, string> PreviousModuleVersions { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public List<PendingApplyEntry> Entries { get; set; } = [];
}

// 事务日志中单个受管文件的还原信息。
internal sealed class PendingApplyEntry
{
    public string Path { get; set; } = string.Empty;

    public bool Existed { get; set; }

    public string? BackupPath { get; set; }

    // 应用时的绝对落点；旧状态文件没有该字段（null）时回退到按当前布局重新映射。
    public string? TargetPath { get; set; }
}

// `runtime-state.json` 读写与规范化。
internal sealed class UpdateStateStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    private readonly string _statePath;

    public UpdateStateStore(string configDirectory)
    {
        ConfigDirectory = configDirectory;
        _statePath = Path.Combine(configDirectory, "runtime-state.json");
    }

    public string ConfigDirectory { get; }

    public string StatePath => _statePath;

    public UpdateState Load()
    {
        if (!File.Exists(_statePath))
            return new UpdateState();

        try
        {
            var bytes = File.ReadAllBytes(_statePath);
            var state = JsonSerializer.Deserialize<UpdateState>(bytes, JsonOptions) ?? new UpdateState();
            return Normalize(state);
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            TryQuarantine();
            return new UpdateState();
        }
    }

    public void Save(UpdateState state)
    {
        Directory.CreateDirectory(ConfigDirectory);

        var bytes = JsonSerializer.SerializeToUtf8Bytes(state, JsonOptions);
        var tempPath = _statePath + ".tmp-" + Guid.NewGuid().ToString("N")[..8];
        try
        {
            using (var stream = new FileStream(
                tempPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                bufferSize: 4096,
                FileOptions.WriteThrough))
            {
                stream.Write(bytes);
                stream.Flush(flushToDisk: true);
            }

            File.Move(tempPath, _statePath, overwrite: true);
        }
        catch
        {
            try
            {
                if (File.Exists(tempPath))
                    File.Delete(tempPath);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Best-effort cleanup of temp file.
            }
            throw;
        }
    }

    public void SavePendingApply(PendingApply? pendingApply, UpdateState state)
    {
        state.PendingApply = pendingApply;
        Save(state);
    }

    private static UpdateState Normalize(UpdateState state)
    {
        state.ManagedFiles ??= [];
        state.LocalFiles = NormalizeDictionary(state.LocalFiles);
        state.ModuleVersions = NormalizeDictionary(state.ModuleVersions);

        NormalizePendingApply(state.PendingApply);
        NormalizePendingApply(state.PendingModuleApply);

        return state;
    }

    private static void NormalizePendingApply(PendingApply? pending)
    {
        if (pending is null)
            return;

        pending.Entries ??= [];
        pending.Entries.RemoveAll(entry => string.IsNullOrWhiteSpace(entry.Path));
        pending.PreviousManagedFiles ??= [];
        pending.PreviousLocalFiles = NormalizeDictionary(pending.PreviousLocalFiles);
        pending.PreviousModuleVersions = NormalizeDictionary(pending.PreviousModuleVersions);
    }

    private static Dictionary<string, TValue> NormalizeDictionary<TValue>(Dictionary<string, TValue>? source)
    {
        if (source is null)
            return new Dictionary<string, TValue>(StringComparer.OrdinalIgnoreCase);

        if (ReferenceEquals(source.Comparer, StringComparer.OrdinalIgnoreCase))
            return source;

        var copy = new Dictionary<string, TValue>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in source)
            copy[pair.Key] = pair.Value;
        return copy;
    }

    private void TryQuarantine()
    {
        try
        {
            var quarantine = _statePath + ".corrupt-" + UpdateClock.UtcDateTime.ToString("yyyyMMddHHmmss");
            File.Move(_statePath, quarantine, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 无法改名时保持原文件，下次仍会走损坏回退；不向调用方抛异常。
        }
    }
}
