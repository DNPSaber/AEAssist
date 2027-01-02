using System.Globalization;
using AEAssist4.DutyFlow;
using Dalamud.Plugin;
using static AEAssist4.DutyFlow.DutyFlowPortResult;

namespace AEAssist4.Framework.MemApi;

internal sealed unsafe partial class MemApiDutyLoop
{
    // 预览不取得执行权。执行时另生成任务 ID，CrossSort 按当时的实读库存重新规划。
    internal static (int Free, int Predicted)? PreviewStorage(IDalamudPluginInterface plugins, ulong owner,
        DutyLoopPhaseSettings rules)
    {
        var request = InventoryRequest(Guid.NewGuid().ToString("N"), owner, DutyLoopAction.StoreToFreeSlots, rules);
        if (request.Length == 0) return null;
        var response = QueryCrossSort(plugins, StorageChannel + "Preview", request);
        return TryStorageReply(response, out var fields, out var free, out var predicted)
            && fields[0] == "preview" && free >= 0 && (predicted == -1 || predicted >= free)
            ? (free, predicted) : null;
    }

    private static bool TryStorageReply(string? reply, out string[] fields, out int free, out int predicted)
    {
        free = predicted = -1;
        fields = reply is { Length: > 0 and <= 2048 } ? reply.Split('|', 4) : [];
        return fields.Length == 4 &&
            int.TryParse(fields[1], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out free) &&
            int.TryParse(fields[2], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out predicted) &&
            free is >= -1 and <= 140 && predicted is >= -1 and <= 140;
    }

    internal static DutyFlowPortResult StorageResult(string? reply, int target)
    {
        if (target is < 1 or > 140 || !TryStorageReply(reply, out var fields, out var free, out var predicted))
            return Failed("Invalid CrossSort storage response.");
        var progress = $"CrossSort · {free}/{target}";
        return fields[0] switch
        {
            "running" => Waiting(free >= 0 ? progress : "CrossSort"),
            "succeeded" when free >= target && free == predicted => Succeeded,
            // 目标是尽量腾出的格数。复查底线由整阶段最后一步独立执行，不能在后续步骤前抢先停机。
            "partial" when free >= 0 && free < target && free == predicted =>
                new(DutyFlowPortStatus.Succeeded, $"{progress} · {fields[3]}"),
            "failed" or "cancelled" => Failed($"CrossSort · {fields[0]} · {fields[3]}"),
            _ => Failed("Unverified CrossSort storage result.")
        };
    }
}
