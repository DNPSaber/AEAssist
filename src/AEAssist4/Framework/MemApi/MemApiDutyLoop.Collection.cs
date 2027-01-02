using System.Globalization;
using System.Text.Json;
using AEAssist4.DutyFlow;
using AEAssist4.Framework.Diagnostics;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;

namespace AEAssist4.Framework.MemApi;

/// <summary>按当前角色读取 CrossSort 的完整副本装备目录。运行判定不复用设置页的预览。</summary>
internal sealed unsafe partial class MemApiDutyLoop
{
    private const string CollectionDetails = "CrossSort.Collection.V2.Duty";
    private sealed record CollectionReport(string Owner, uint Duty, DutyCollectionItem[] Items);
    private static readonly JsonSerializerOptions CollectionJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true
    };
    private (ulong Owner, uint Duty, long RetryAt) _pendingCollection;

    internal static bool HasCollectionDetails(IDalamudPluginInterface plugins) => HasGate(plugins, CollectionDetails);

    public bool TryCollectionItems(uint conditionId, out DutyCollectionItem[] items)
    {
        items = [];
        if (conditionId == 0 || !player.IsLoaded || player.ContentId == 0 || UnsafeState) return false;
        var owner = player.ContentId;
        var now = clock.ElapsedMs;
        if (_pendingCollection.Owner == owner && _pendingCollection.Duty == conditionId &&
            now < _pendingCollection.RetryAt) return false;
        // 过图后 CrossSort 需再次采样。只节流未就绪状态，排本前和出本后始终请求新进度。
        if (!ReadCollectionItems(plugins, player, conditionId, out var read) || UnsafeState)
        {
            _pendingCollection = (owner, conditionId, now + 500);
            return false;
        }
        _pendingCollection = default;
        items = read;
        return true;
    }

    internal static bool ReadCollectionItems(IDalamudPluginInterface plugin, IPlayerState? current, uint conditionId,
        out DutyCollectionItem[] items)
    {
        items = [];
        if (conditionId == 0 || current is not { IsLoaded: true, ContentId: > 0 }) return false;
        var owner = current.ContentId;
        try
        {
            var gate = plugin.GetIpcSubscriber<string, string>(CollectionDetails);
            if (!gate.HasFunction) return false;
            var result = gate.InvokeFunc(string.Create(CultureInfo.InvariantCulture, $"{owner}|{conditionId}"));
            if (!current.IsLoaded || current.ContentId != owner || result is not { Length: > 0 and <= 524288 } ||
                result == "unknown") return false;
            var report = JsonSerializer.Deserialize<CollectionReport>(result, CollectionJson);
            if (report?.Duty != conditionId || report.Owner != owner.ToString(CultureInfo.InvariantCulture) ||
                report.Items is not { Length: > 0 and <= 1024 }) return false;
            var unique = new HashSet<uint>();
            foreach (var item in report.Items)
                if (item is not { Id: > 0, Group: > 0 } || !unique.Add(item.Id) ||
                    string.IsNullOrWhiteSpace(item.Name) || string.IsNullOrWhiteSpace(item.GroupName))
                    return false;
            items = report.Items;
            return true;
        }
        catch (JsonException) { return false; }
        catch (Exception ex) { BoundaryDiagnostics.Record(ex); return false; } // 插件卸载或重载。
    }
}
