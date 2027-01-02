using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.ContentPacks;
using AEAssist4.DutyFlow;
using AEAssist4.Integrations;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Hosting;

/// <summary>Wave 3B 宿主大服务拆分、外部 IPC 租约、仓库源隔离与副本战斗钩子回归测试。</summary>
public sealed class Wave3ServiceDecompositionTests
{
    [Fact]
    public void ExternalIpcLease_AcquireRenewReleaseAndDisposeAreIdempotent()
    {
        var acquired = new List<string>();
        var renewed = new List<string>();
        var released = new List<string>();

        using (var lease = new ExternalIpcLease<string>(
                   onAcquire: acquired.Add,
                   onRelease: released.Add,
                   onRenew: renewed.Add))
        {
            Assert.False(lease.IsActive);
            Assert.True(lease.Release());
            Assert.Empty(released);

            Assert.True(lease.Acquire("v1"));
            Assert.True(lease.IsActive);
            Assert.Equal("v1", lease.State);
            // 相同状态重复获取必须幂等跳过。
            Assert.False(lease.Acquire("v1"));
            Assert.Single(acquired);

            // 续期保留激活态并通知续期回调。
            Assert.True(lease.Renew("v1-renewed"));
            Assert.Equal("v1-renewed", lease.State);
            Assert.Equal(["v1-renewed"], renewed);

            // 切换状态时先释放旧状态再获取新状态。
            Assert.True(lease.Acquire("v2"));
            Assert.Equal(["v1-renewed"], released);
            Assert.Equal(["v1", "v2"], acquired);
        }

        // Dispose 必释放激活覆写且重复 Dispose 无副作用。
        Assert.Equal(["v1-renewed", "v2"], released);
    }

    [Fact]
    public void ExternalIpcLease_RetryPendingReleaseAndThrowingDisposeNeverLeakActiveState()
    {
        var attempts = 0;
        var succeedRelease = false;
        using (var retryLease = new ExternalIpcLease<int>(
                   onAcquire: null,
                   tryRelease: _ =>
                   {
                       attempts++;
                       return succeedRelease;
                   }))
        {
            Assert.True(retryLease.Acquire(7));
            Assert.False(retryLease.Release(force: false));
            Assert.False(retryLease.IsActive);
            Assert.True(retryLease.IsReleasePending);
            Assert.False(retryLease.RetryPendingRelease());
            Assert.Equal(2, attempts);

            succeedRelease = true;
            Assert.True(retryLease.RetryPendingRelease());
            Assert.False(retryLease.IsReleasePending);
            Assert.Equal(3, attempts);
            // 已释放后再调用 RetryPendingRelease 零副作用。
            Assert.True(retryLease.RetryPendingRelease());
            Assert.Equal(3, attempts);
        }

        var throwingLease = new ExternalIpcLease<bool>(
            onAcquire: null,
            onRelease: _ => throw new InvalidOperationException("ipc offline"));
        Assert.True(throwingLease.Acquire(true));
        Assert.Throws<InvalidOperationException>(() => throwingLease.Dispose());
        Assert.False(throwingLease.IsActive);
        Assert.False(throwingLease.IsReleasePending);
        // 再次 Dispose 不会重复触发释放回调。
        throwingLease.Dispose();
    }

    [Fact]
    public void ExternalIpcLease_SteadyStateNoOpReleaseAllocatesZeroBytes()
    {
        using var lease = new ExternalIpcLease<bool>(_ => { }, _ => { });
        _ = lease.Release();
        _ = lease.RetryPendingRelease();

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 10_000; i++)
        {
            _ = lease.Release();
            _ = lease.RetryPendingRelease();
        }
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0L, allocated);
    }

    [Fact]
    public void RepositorySourceStore_SeparatesUserNoteFromManifestDisplayNameAndNormalizesUrls()
    {
        var store = new RepositorySourceStore();
        const string urlWithNote = "https://github.com/org/my-flows/raw/main/trust-repo.json";
        const string urlNoNote = "https://github.com/org/other-pack/releases/latest/download/index.json";

        Assert.True(store.TryAdd("  " + urlWithNote + "  ", "My Team Note", enabled: true, out var addedWithNote));
        Assert.Equal("My Team Note", addedWithNote.UserNote);
        Assert.Equal("My Team Note", addedWithNote.DisplayName);
        Assert.False(store.TryAdd(urlWithNote.ToUpperInvariant(), "Duplicate", enabled: true, out _));

        // 清单同步绝不可覆写用户自撰 UserNote。
        Assert.True(store.UpdateManifestName(urlWithNote, "Upstream Official Name", out var afterManifestWithNote));
        Assert.Equal("My Team Note", afterManifestWithNote.UserNote);
        Assert.Equal("My Team Note", afterManifestWithNote.DisplayName);
        Assert.Equal("Upstream Official Name", afterManifestWithNote.ManifestName);

        // 无用户备注时，DisplayName 随清单名更新，同时保持 UserNote 为空。
        Assert.True(store.TryAdd(urlNoNote, urlNoNote, enabled: true, out var addedNoNote));
        Assert.Equal(string.Empty, addedNoNote.UserNote);
        Assert.True(store.UpdateManifestName(urlNoNote, "Pack Index Name", out var afterManifestNoNote));
        Assert.Equal(string.Empty, afterManifestNoNote.UserNote);
        Assert.Equal("Pack Index Name", afterManifestNoNote.DisplayName);

        // SyncFromConfigured 保留既有 ManifestName 并刷新 UserNote / Enabled。
        store.SyncFromConfigured(
        [
            (urlWithNote, "Renamed Note", false),
            (urlNoNote, string.Empty, true),
        ]);
        Assert.True(store.TryGet(urlWithNote, out var syncedWithNote));
        Assert.Equal("Renamed Note", syncedWithNote.UserNote);
        Assert.Equal("Renamed Note", syncedWithNote.DisplayName);
        Assert.Equal("Upstream Official Name", syncedWithNote.ManifestName);
        Assert.False(syncedWithNote.Enabled);

        Assert.True(store.TryGet(urlNoNote, out var syncedNoNote));
        Assert.Equal(string.Empty, syncedNoNote.UserNote);
        Assert.Equal("Pack Index Name", syncedNoNote.DisplayName);

        Assert.Equal("https://example.com/repo.json", RepositorySourceStore.NormalizeUrl("  https://example.com/repo.json "));
        Assert.Equal(string.Empty, RepositorySourceStore.NormalizeUserNote("https://example.com/repo.json"));
        Assert.True(store.Remove(urlWithNote));
        Assert.False(store.Contains(urlWithNote));
    }

    [Fact]
    public void EncounterCombatHook_DsrSanctityKnockbackDecouplesOverrideAndResets()
    {
        var phase = new TimelinePhaseState("p1", 130_000, 1);
        IEncounterCombatHook hook = new DsrSanctityKnockback(() => phase);
        Assert.Equal(968u, hook.TerritoryId);

        var otherTerritoryFrame = new CombatFrame
        {
            Header = new CombatFrameHeader(1_000, 999u, 1),
            Encounter = new EncounterSnapshot { InCombat = true, DutyState = DutyState.InProgress, CombatElapsedMs = 130_000 },
        };
        Assert.False(hook.TryEvaluateKnockbackOverride(in otherTerritoryFrame, out var otherOverride));
        Assert.Null(otherOverride);

        var dsrFrame = new CombatFrame
        {
            Header = new CombatFrameHeader(10_000, DsrSanctityKnockback.TerritoryId, 1),
            Player = new PlayerSnapshot { ObjectId = 1, PositionYalms = Vector3.Zero },
            Encounter = new EncounterSnapshot { InCombat = true, DutyState = DutyState.InProgress, CombatElapsedMs = 130_000 },
            Entities = new[]
            {
                new EntitySnapshot
                {
                    ObjectId = 42,
                    DataId = DsrSanctityKnockback.GrinnauxDataId,
                    IsCasting = true,
                    CastActionId = DsrSanctityKnockback.FaithUnmovingCastId,
                    CastRemainingMs = 2_400,
                    PositionYalms = new Vector3(10f, 0f, 0f),
                    HitboxRadiusYalms = 1f,
                }
            },
        };
        Assert.True(hook.TryEvaluateKnockbackOverride(in dsrFrame, out var dsrOverride));
        Assert.Equal(12_400L, dsrOverride);

        hook.Reset();
        var afterReset = dsrFrame with
        {
            Header = dsrFrame.Header with { SampledAtMs = 15_000 },
            Encounter = new EncounterSnapshot { InCombat = false, DutyState = DutyState.None },
        };
        Assert.False(hook.TryEvaluateKnockbackOverride(in afterReset, out _));
    }

    [Fact]
    public void EncounterCombatHook_DsrTryEvaluateAllocatesZeroBytesOnHotPath()
    {
        var phase = new TimelinePhaseState("p1", 130_000, 1);
        IEncounterCombatHook hook = new DsrSanctityKnockback(() => phase);
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(10_000, DsrSanctityKnockback.TerritoryId, 1),
            Encounter = new EncounterSnapshot { InCombat = true, DutyState = DutyState.InProgress, CombatElapsedMs = 130_000 },
        };
        _ = hook.TryEvaluateKnockbackOverride(in frame, out _);

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 10_000; i++)
            _ = hook.TryEvaluateKnockbackOverride(in frame, out _);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0L, allocated);
    }

    [Fact]
    public void NativeActionExecutionHost_RecognizesCustomHotkeyAndUnblockedHostile()
    {
        Assert.True(NativeActionExecutionHost.IsCustomHotkeyKey(new ActionCatalogKey("host.custom-hotkey.123")));
        Assert.False(NativeActionExecutionHost.IsCustomHotkeyKey(new ActionCatalogKey("host.utility.3")));

        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(5_000, 100, 1),
            Player = new PlayerSnapshot { ObjectId = 1, InCombat = true },
            Encounter = new EncounterSnapshot { InCombat = true },
            Entities = new[]
            {
                new EntitySnapshot
                {
                    ObjectId = 10,
                    Category = CombatEntityCategory.Hostile,
                    IsHostile = true,
                    IsDead = false,
                    CurrentHp = 1000,
                    IsTargetable = true,
                    InCombat = true,
                },
                new EntitySnapshot
                {
                    ObjectId = 20,
                    Category = CombatEntityCategory.Hostile,
                    IsHostile = true,
                    IsDead = false,
                    CurrentHp = 1000,
                    IsTargetable = true,
                    InCombat = true,
                },
            },
            BlockedTargets = new[]
            {
                new BlockedTarget(10, 9_000),
            },
        };

        Assert.True(NativeActionExecutionHost.HasAlternativeUnblockedHostile(in frame, blockedTargetId: 99));
        Assert.False(NativeActionExecutionHost.HasAlternativeUnblockedHostile(in frame, blockedTargetId: 20));
    }

    [Fact]
    public void DutyFlowCatalogCoordinator_ValidatesDutyKeysAndCacheDirectories()
    {
        Assert.True(DutyFlowCatalogCoordinator.IsValidDutyKeySegment("d01_sastasha-normal"));
        Assert.False(DutyFlowCatalogCoordinator.IsValidDutyKeySegment("../escape"));
        Assert.False(DutyFlowCatalogCoordinator.IsValidDutyKeySegment(" "));
        Assert.Equal("duty_1036", DutyFlowCatalogCoordinator.ResolveSafeDutyKeySegment("invalid/key", 1036u));
        Assert.Equal("d01sastasha", DutyFlowCatalogCoordinator.ResolveSafeDutyKeySegment("d01sastasha", 1036u));

        var root = Path.Combine(Path.GetTempPath(), "df-cache-check");
        Assert.True(DutyFlowCatalogCoordinator.IsInCacheDirectory(root, Path.Combine(root, ".cache", "foo.flow.json")));
        Assert.False(DutyFlowCatalogCoordinator.IsInCacheDirectory(root, Path.Combine(root, "duties", "d01", "flow.json")));
    }

    [Fact]
    public void CombatRoutineService_ContainsNoHardcodedDsrIds()
    {
        var repoRoot = FindRepoRoot();
        var source = File.ReadAllText(Path.Combine(repoRoot, "src", "AEAssist4", "Modules", "CombatRoutine", "Scheduling", "CombatRoutineService.cs"));
        Assert.DoesNotContain("25569", source, StringComparison.Ordinal);
        Assert.DoesNotContain("25576", source, StringComparison.Ordinal);
        Assert.DoesNotContain("25577", source, StringComparison.Ordinal);
        Assert.DoesNotContain("28650", source, StringComparison.Ordinal);
        Assert.DoesNotContain("12604", source, StringComparison.Ordinal);
        Assert.DoesNotContain("12602", source, StringComparison.Ordinal);
        Assert.DoesNotContain("25308", source, StringComparison.Ordinal);
    }

    [Fact]
    public void ExternalIpcLease_PreservesPendingReleaseAcrossThrowAndRollsBackFailedAcquire()
    {
        var releasedStates = new List<int>();
        var throwOnRelease = true;
        var throwOnAcquire = true;

        using var lease = new ExternalIpcLease<int>(
            onAcquire: state =>
            {
                if (throwOnAcquire)
                    throw new InvalidOperationException("acquire boom");
            },
            tryRelease: state =>
            {
                releasedStates.Add(state);
                if (throwOnRelease)
                    throw new InvalidOperationException("release boom");
                return true;
            });

        Assert.Throws<InvalidOperationException>(() => lease.Acquire(1));
        Assert.False(lease.IsActive);
        Assert.False(lease.IsReleasePending);

        throwOnAcquire = false;
        Assert.True(lease.Acquire(1));
        Assert.True(lease.IsActive);

        Assert.Throws<InvalidOperationException>(() => lease.Release());
        Assert.False(lease.IsActive);
        Assert.True(lease.IsReleasePending);

        // 重试释放成功前重新 Acquire 新状态必须先强制释放旧状态。
        throwOnRelease = false;
        Assert.True(lease.Acquire(2));
        Assert.Equal([1, 1], releasedStates);
        Assert.True(lease.IsActive);
        Assert.False(lease.IsReleasePending);

        Assert.True(lease.Release());
        Assert.Equal([1, 1, 2], releasedStates);
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "AEAssist4.sln")))
                return dir.FullName;
            dir = dir.Parent;
        }

        throw new InvalidOperationException("Could not locate AEAssist4.sln.");
    }
}
