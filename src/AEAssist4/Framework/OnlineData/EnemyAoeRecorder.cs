using System.Collections.Immutable;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.Async;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Services;
using Dalamud.Plugin;
using Microsoft.Extensions.DependencyInjection;

namespace AEAssist4.Framework.OnlineData;

// 关联实际敌方读条与动作结算，收集全队受伤而在线名单尚未收录的动作 ID。
[Service]
public sealed class EnemyAoeRecorder : IDisposable
{
    private const long CastEvidenceMs = 1_000;
    private const int MaxEffectsPerFrame = 64;
    private readonly IMemApiEnemyActionEffects _effects;
    private readonly Configuration _configuration;
    private readonly Func<IReadOnlySet<uint>?> _onlineActions;
    private readonly Func<IReadOnlySet<uint>?>? _tankBusterActions;
    private readonly AtomicJsonStore<ImmutableSortedSet<uint>> _store;
    private readonly ManagedBackgroundWorkHost _work = new(nameof(EnemyAoeRecorder));
    private readonly Dictionary<(ulong Caster, uint Action), long> _casts = [];
    private ImmutableSortedSet<uint>? _recorded;
    private (ulong Session, uint Territory, ulong Player)? _scope;
    private Task? _restore;
    private long _revision;
    private bool _attempted;
    private bool _disposed;

    [ActivatorUtilitiesConstructor]
    public EnemyAoeRecorder(IMemApiEnemyActionEffects effects, Configuration configuration, OnlineDataCenter data,
        IDalamudPluginInterface pluginInterface, RuntimePathLayout? pathLayout = null)
        : this(effects, configuration, () => data.AoeActions,
            Path.Combine(OnlineDataCenter.ResolveOnlineDataDirectory(pluginInterface, configuration, pathLayout), "RecordedAoeActions.json"),
            () => data.TankDeathSentence) { }

    internal EnemyAoeRecorder(IMemApiEnemyActionEffects effects, Configuration configuration,
        Func<IReadOnlySet<uint>?> onlineActions, string cachePath, Func<IReadOnlySet<uint>?>? tankBusterActions = null)
    {
        _effects = effects;
        _configuration = configuration;
        _onlineActions = onlineActions;
        _tankBusterActions = tankBusterActions;
        _store = new(cachePath, 1, ImmutableSortedSet<uint>.Empty);
    }

    internal ImmutableSortedSet<uint> Recorded => Volatile.Read(ref _recorded) ?? ImmutableSortedSet<uint>.Empty;
    internal string? CaptureFailure { get; private set; }

    internal ContextFreeTask Start() => _restore ??= _work.RunAsync(token => RestoreAsync(token).AsTask());

    // 恢复在池线程上跑，观察在框架线程上跑。`_recorded` 是两道之间的门：它非空之前
    // `Observe` 一律早退，所以"恢复覆盖新记录"的窗口不存在；`_revision` 仍按跨线程字段处理，
    // 免得以后有人把这道门往前挪时留下一条裸 long 的读写。
    private async ContextFreeTask RestoreAsync(CancellationToken token)
    {
        try
        {
            AtomicJsonLoadResult<ImmutableSortedSet<uint>> cached;
            try
            {
                cached = await _store.LoadForEditAsync(token);
            }
            catch (IOException)
            {
                // 文件短暂占用时延迟重试一次，避免把现有记录覆盖为空集合。
                await ManagedBackgroundWorkHost.RetryDelay(75, token);
                cached = await _store.LoadForEditAsync(token);
            }

            // 严格 Release-Acquire 序：先写 _revision 再写 _recorded，确保框架线程看到非空 _recorded 时，
            // 紧随其后的 Interlocked.Increment(ref _revision) 一定基于恢复后的修订号。
            Volatile.Write(ref _revision, cached.Revision);
            Volatile.Write(ref _recorded, cached.Payload ?? ImmutableSortedSet<uint>.Empty);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 文件存在但暂时不可读：保持 _recorded 为 null 暂停写回，防止空集合覆盖磁盘上的历史记录。
            CoreLogger.Warning($"Enemy AoE recorder restore deferred because cache file could not be read; keeping existing file untouched: {ex.Message}");
        }
        catch (Exception ex)
        {
            CoreLogger.Warning($"Enemy AoE recorder restore failed; continuing with empty recorded set: {ex.Message}");
            Volatile.Write(ref _recorded, ImmutableSortedSet<uint>.Empty);
        }
    }

    internal void UpdateSetting()
    {
        if (_restore is null || _attempted == _configuration.RecordEnemyAoes)
            return;

        _attempted = _configuration.RecordEnemyAoes;
        if (_attempted)
        {
            CaptureFailure = _effects.Start();
            if (CaptureFailure is { } failure)
                CoreLogger.Warning($"Enemy AoE recording could not start: {failure}");
            else
                CoreLogger.Info("Enemy AoE recording enabled");
        }
        else
        {
            _effects.Stop();
            _casts.Clear();
            _scope = null;
            CaptureFailure = null;
            CoreLogger.Info("Enemy AoE recording disabled");
        }
    }

    internal void Observe(in CombatFrame frame)
    {
        if (!_attempted || CaptureFailure is not null || Volatile.Read(ref _recorded) is not { } recorded)
            return;
        if (frame.Encounter is not { InCombat: true, IsPvp: false, DutyState: DutyState.InProgress } || frame.Party.Length < 4)
        {
            Idle();
            return;
        }

        var scope = (frame.Header.RuntimeSessionId, frame.Header.TerritoryId, frame.Player.ObjectId);
        if (_scope != scope)
        {
            Idle();
            _scope = scope;
        }

        var online = _onlineActions();
        var tankBusters = _tankBusterActions?.Invoke();
        var now = frame.Header.SampledAtMs;
        var next = recorded;
        for (var i = 0; i < MaxEffectsPerFrame && _effects.TryRead(out var effect); i++)
            if (!next.Contains(effect.ActionId)
                && !(online?.Contains(effect.ActionId) ?? false)
                && !(tankBusters?.Contains(effect.ActionId) ?? false)
                && _casts.TryGetValue((effect.SourceObjectId, effect.ActionId), out var seenAt)
                && seenAt <= effect.ReceivedAtMs && effect.ReceivedAtMs - seenAt <= CastEvidenceMs
                && CoversWholeParty(frame.Party.Span, effect.DamagedTargets.Span))
                next = next.Add(effect.ActionId);

        // 先关联结算再记本帧读条，避免用一笔较新的读条覆盖早已到达的结算。
        foreach (var (key, seenAt) in _casts)
            if (now - seenAt > CastEvidenceMs)
                _casts.Remove(key);
        foreach (ref readonly var actor in frame.Entities.Span)
        {
            if (actor is not { IsHostile: true, IsCasting: true, CastActionId: > 0 and { } actionId }
                || (online?.Contains(actionId) ?? false)
                || (tankBusters?.Contains(actionId) ?? false)
                || next.Contains(actionId))
                continue;
            if (actor.CastTargetObjectId is > 0 and var castTarget
                && castTarget != actor.ObjectId
                && IncomingDamageMitigation.IsPartyTank(frame, castTarget))
                continue;
            _casts[(actor.ObjectId, actionId)] = now;
        }

        _effects.CaptureActive = _casts.Count != 0;
        if (!ReferenceEquals(recorded, next))
        {
            Volatile.Write(ref _recorded, next);
            _store.QueueSave(next, Interlocked.Increment(ref _revision));
        }
    }

    internal void Idle()
    {
        if (!_attempted)
            return;
        _effects.CaptureActive = false;
        _casts.Clear();
        _scope = null;
        for (var i = 0; i < MaxEffectsPerFrame && _effects.TryRead(out _); i++) { }
    }

    private static bool CoversWholeParty(ReadOnlySpan<PartyMemberSnapshot> party, ReadOnlySpan<ulong> damaged)
    {
        Span<ulong> verified = stackalloc ulong[8];
        if (party.Length > verified.Length)
            return false;
        var count = 0;
        foreach (ref readonly var member in party)
        {
            if (member.ObjectId == 0 || verified[..count].Contains(member.ObjectId) || !damaged.Contains(member.ObjectId))
                return false;
            verified[count++] = member.ObjectId;
        }
        return true;
    }

    public void Dispose()
    {
        if (StopCapture())
            _work.StopWithCleanup(DisposeStoreAsync, TimeSpan.FromMilliseconds(500));
    }

    internal ContextFreeTask DisposeAsync() =>
        StopCapture() ? _work.StopAsync(DisposeStoreAsync) : default;

    private bool StopCapture()
    {
        if (_disposed)
            return false;
        _disposed = true;
        if (_attempted)
            _effects.Stop();
        return true;
    }

    private ContextFreeTask DisposeStoreAsync() => _store.DisposeAsync().AsTask();
}
