using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.ContentPacks;
using AEAssist4.Framework.Async;
using AEAssist4.Framework.Diagnostics;
using AEAssist4.Framework.Services;

namespace AEAssist4.CombatRoutine;

// 让纯脚本机制预报跟随当前生效的副本脚本，即使未启用职业时间轴也能按实测读条生效。
internal sealed class ScriptForecastSource(IContentPackRuntime runtime, FrameworkDispatcher? dispatcher) : IDisposable
{
    private readonly ManagedBackgroundWorkHost _work = new(nameof(ScriptForecastSource));
    private ContentPackRuntimeSnapshot? _snapshot;
    private uint _territoryId;
    private EncounterForecastAnnotation? _profile;
    private bool _disposed;
    private long _generation;

    internal EncounterForecastAnnotation? Current(uint territoryId) =>
        territoryId == _territoryId && ReferenceEquals(_snapshot, runtime.Current) ? _profile : null;

    internal void Prepare(uint territoryId)
    {
        var snapshot = runtime.Current;
        if (_disposed || territoryId == _territoryId && ReferenceEquals(snapshot, _snapshot))
            return;

        _profile = null;
        _generation++;
        _territoryId = territoryId;
        _snapshot = snapshot;
        if (territoryId == 0u)
            return;

        if (dispatcher is null)
        {
            _profile = Load(snapshot, territoryId);
            return;
        }

        QueueLoad(snapshot, territoryId, _generation, dispatcher);
    }

    private void QueueLoad(ContentPackRuntimeSnapshot snapshot, uint territoryId, long generation, FrameworkDispatcher target)
    {
        _ = _work.Run(token =>
        {
            token.ThrowIfCancellationRequested();
            var result = Load(snapshot, territoryId);
            if (token.IsCancellationRequested)
                return;
            target.Post(() =>
            {
                if (!_disposed && generation == _generation && ReferenceEquals(runtime.Current, snapshot))
                    _profile = result;
            });
        });
    }

    internal static EncounterForecastAnnotation? Load(ContentPackRuntimeSnapshot snapshot, uint territoryId)
    {
        try
        {
            var duty = snapshot.OfficialResolver?.GetEncounterScriptDutyKey(territoryId);
            foreach (var candidate in snapshot.AllEntries)
            {
                if (candidate.Role != ContentPackRoles.EncounterScript || candidate.TerritoryId != territoryId)
                    continue;
                if (duty is not null && !string.Equals(duty, candidate.DutyKey, StringComparison.OrdinalIgnoreCase))
                    return null;
                duty = candidate.DutyKey;
            }

            if (duty is null || !snapshot.TryResolve(duty, ContentPackRoles.EncounterScript, "main", null, out var script, out _)
                || script is null || script.TerritoryId is > 0 && script.TerritoryId != territoryId
                || !snapshot.TryResolve(duty, ContentPackRoles.Forecast, null, script.SourceId, out var forecast, out _)
                || forecast is null || forecast.PackId != script.PackId
                || forecast.TerritoryId is > 0 && forecast.TerritoryId != territoryId
                || forecast.EncounterId is null || forecast.EncounterHash is null
                || !string.Equals(ContentPackPathPolicy.Sha256File(forecast.AbsolutePath), forecast.Sha256, StringComparison.OrdinalIgnoreCase))
                return null;

            TimelineSchedule? schedule = null;
            if (forecast.EncounterId != ContentPackForecastBinding.ScriptId(duty))
            {
                if (!snapshot.TryResolve(duty, ContentPackRoles.EncounterAxis, forecast.EncounterId, script.SourceId, out var axis, out _)
                    || axis is null || axis.PackId != script.PackId || axis.TerritoryId != territoryId
                    || !string.Equals(ContentPackPathPolicy.Sha256File(axis.AbsolutePath), axis.Sha256, StringComparison.OrdinalIgnoreCase))
                    return null;
                schedule = ContentPackForecastBinding.ReadSchedule(axis.AbsolutePath, forecast.EncounterId, territoryId);
            }
            var annotation = ContentPackForecastBinding.Read(forecast.AbsolutePath, duty, forecast.EncounterId,
                forecast.EncounterHash, script.Sha256, schedule);
            return annotation.LiveCasts is not null && annotation.AppliesToStrategy(null) ? annotation : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
        {
            BoundaryDiagnostics.Record(ex);
            return null;
        }
    }

    public void Dispose()
    {
        _disposed = true;
        _profile = null;
        _snapshot = null;
        _work.Dispose();
    }
}
