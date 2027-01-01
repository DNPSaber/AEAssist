using AEAssist4.DutyFlow;
using AEAssist4.DutyFlow.Repository;

namespace AEAssist4.ContentPacks;

// Select a single installed source after any explicit directory override.
internal static class RepositorySourceArbiter
{
    internal static bool MatchesDuty(
        uint territory, string? duty, uint condition,
        uint? entryTerritory, string? entryDuty, uint? entryCondition, string? officialDuty = null)
    {
        if (territory != 0 && entryTerritory is > 0 && territory != entryTerritory
            || condition != 0 && entryCondition is > 0 && condition != entryCondition)
            return false;

        if (!string.IsNullOrWhiteSpace(duty) && !string.IsNullOrWhiteSpace(entryDuty))
            return string.Equals(duty, entryDuty, StringComparison.OrdinalIgnoreCase);

        return territory != 0 && territory == entryTerritory
            || condition != 0 && condition == entryCondition
            || string.IsNullOrWhiteSpace(duty) && !string.IsNullOrWhiteSpace(officialDuty)
                && string.Equals(officialDuty, entryDuty, StringComparison.OrdinalIgnoreCase);
    }

    internal static bool CanManageTrust(DutyFlowInstalledPackageInfo? installed, string url) =>
        installed is null || (installed.ManagedByRepository && string.Equals(installed.SourceUrl, url, StringComparison.OrdinalIgnoreCase));

    internal static bool CanInstall(ContentPackSourceTracking? tracked, string indexUrl, string sourceId) =>
        string.IsNullOrWhiteSpace(tracked?.IndexUrl) || MatchesSource(tracked, indexUrl, sourceId);

    internal static bool MatchesSource(ContentPackSourceTracking? tracked, string indexUrl, string sourceId)
    {
        return tracked?.IndexUrl is { Length: > 0 } trackedUrl
            && string.Equals(tracked.ExpectedSourceId, sourceId, StringComparison.Ordinal)
            && SameIndex(trackedUrl, indexUrl);
    }

    internal static bool SameIndex(string left, string right) =>
        Uri.TryCreate(left, UriKind.Absolute, out var a)
        && Uri.TryCreate(right, UriKind.Absolute, out var b)
        && a.Equals(b);

    internal static (string? Path, int Priority) Resolve(
        ResolvedPackEntry? local,
        DutyFlowRepositoryService? repositories,
        string? official,
        uint territory,
        string? duty,
        uint condition,
        string? scriptKey = null,
        string? officialDuty = null)
    {
        if (local is { IsOfficial: false } && File.Exists(local.AbsolutePath))
            return (local.AbsolutePath, DutyFlowCatalog.UserPriority);

        if (repositories is not null)
        {
            var found = scriptKey is null
                ? repositories.TryResolveFlowFile(territory, duty, condition, officialDuty, out var path)
                : repositories.TryResolveScriptFile(scriptKey, duty, out path);
            if (found)
                return (path, DutyFlowCatalog.RepositoryPriority);
        }

        return (official, DutyFlowCatalog.BundledPriority);
    }
}
