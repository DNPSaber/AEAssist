using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// ex75（恩欧歼殛战，Territory 1362）机制脚本回归测试：
/// 覆盖 Roslyn 编译、动态场地半径回收（死亡/销毁/P3 读条兜底）、
/// 非 0 槽位下的 Gauntlet 禁打/集火目标归因，以及小怪转火分层优先级。
/// </summary>
public sealed class Ex75EncounterScriptRegressionTests
{
    private const uint TerritoryEx75 = 1362u;
    private const uint OidEnuo = 0x4DC1u;
    private const uint OidLoomingShadow = 0x4DC7u;
    private const uint OidProtectiveShadow = 0x4DC8u;
    private const uint OidAggressiveShadow = 0x4DC9u;
    private const uint OidSoothingShadow = 0x4DCAu;
    private const uint OidBeaconInTheDark = 0x4DCBu;
    private const uint AidLoomingEmptinessKillzone = 49369u;
    private const uint AidLightlessWorldCastbar = 50029u;
    private const uint AidAlmagest = 49972u;

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "AEAssist4.sln")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Unable to locate repository root (AEAssist4.sln).");
    }

    private static EncounterScriptLoadResult LoadEx75Script(out string tempCacheDir)
    {
        tempCacheDir = Path.Combine(Path.GetTempPath(), $"ae4_ex75_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCacheDir);
        var scriptPath = Path.Combine(FindRepoRoot(), "data", "packs", "_official", "duties", "scripts", "ex75", "Ex75EncounterScript.cs");
        var compiler = new EncounterScriptCompiler();
        var loaded = compiler.CompileFromFiles([scriptPath], tempCacheDir);
        Assert.True(loaded.Succeeded, $"Ex75 script compile failed: {loaded.ErrorSummary}");
        Assert.NotNull(loaded.Script);
        return loaded;
    }

    private static void TryDeleteTempDir(string path)
    {
        try
        {
            if (Directory.Exists(path))
                Directory.Delete(path, recursive: true);
        }
        catch
        {
            // 忽略临时目录清理瞬态错误。
        }
    }

    [Fact]
    public void Ex75ArenaChanges_RecoversTo20YalmsOnBeaconDeathBeaconDestroyedAndP3RaidwideCasts()
    {
        using var loaded = LoadEx75Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            Assert.Equal(20f, module.CurrentBounds.HalfWidthOrRadius);

            var boss = new EncounterActor { EntityId = 100UL, DataId = OidEnuo, IsHostile = true };
            var beacon = new EncounterActor { EntityId = 200UL, DataId = OidBeaconInTheDark, IsHostile = true };
            var expandCast = new ActorCastInfo { ActionId = AidLoomingEmptinessKillzone, EndSec = 10f };

            // 1. Beacon 死亡后必须收回 20f。
            module.DispatchCastStarted(in boss, in expandCast, 5f);
            Assert.Equal(40f, module.CurrentBounds.HalfWidthOrRadius);
            module.DispatchActorDeath(in beacon, 20f);
            Assert.Equal(20f, module.CurrentBounds.HalfWidthOrRadius);

            // 2. Beacon 直接销毁（未触发死亡事件）后必须收回 20f。
            module.DispatchCastStarted(in boss, in expandCast, 25f);
            Assert.Equal(40f, module.CurrentBounds.HalfWidthOrRadius);
            module.DispatchActorDestroyed(in beacon, 40f);
            Assert.Equal(20f, module.CurrentBounds.HalfWidthOrRadius);

            // 3. 进入 P3 读条 LightlessWorld / Almagest 兜底必须收回 20f。
            module.DispatchCastStarted(in boss, in expandCast, 45f);
            Assert.Equal(40f, module.CurrentBounds.HalfWidthOrRadius);
            var lightlessCast = new ActorCastInfo { ActionId = AidLightlessWorldCastbar, EndSec = 65f };
            module.DispatchCastStarted(in boss, in lightlessCast, 60f);
            Assert.Equal(20f, module.CurrentBounds.HalfWidthOrRadius);

            module.DispatchCastStarted(in boss, in expandCast, 70f);
            Assert.Equal(40f, module.CurrentBounds.HalfWidthOrRadius);
            var almagestCast = new ActorCastInfo { ActionId = AidAlmagest, EndSec = 85f };
            module.DispatchCastStarted(in boss, in almagestCast, 80f);
            Assert.Equal(20f, module.CurrentBounds.HalfWidthOrRadius);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Ex75Gauntlet_WithLocalPlayerAtSlot5AndSlot0Teammate_EmitsCorrectFocusAndForbiddenTargets()
    {
        using var loaded = LoadEx75Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();

            const ulong basePlayerId = 20_000UL;
            const ulong bossId = 90_000UL;
            var slot0Id = basePlayerId;
            var localSlot5Id = basePlayerId + 5UL;

            var party = new PartyMemberSnapshot[8];
            for (var i = 0; i < 8; i++)
            {
                party[i] = new PartyMemberSnapshot(
                    Slot: (byte)(i + 1),
                    ObjectId: basePlayerId + (ulong)i,
                    JobId: i < 2 ? JobId.Paladin : i < 4 ? JobId.WhiteMage : JobId.BlackMage,
                    Level: 100,
                    CurrentHp: 100_000u,
                    MaxHp: 100_000u,
                    CurrentMp: 10_000u,
                    MaxMp: 10_000u,
                    IsDead: false)
                {
                    Role = i < 2 ? JobRole.Tank : i < 4 ? JobRole.Healer : JobRole.MagicDps,
                    PositionYalms = new Vector3(100f + i, 0f, 100f)
                };
            }

            var entities = new EntitySnapshot[9];
            entities[0] = new EntitySnapshot(
                bossId, OidEnuo, CombatEntityCategory.Hostile, new Vector3(100f, 0f, 100f), 4f, 0f,
                false, false, null, null, true, true, false, true, 1_000_000u, 1_000_000u, 0u, 0u, null)
            {
                IsBoss = true
            };
            for (var i = 0; i < 8; i++)
            {
                entities[i + 1] = new EntitySnapshot(
                    50_000UL + (ulong)i, OidProtectiveShadow, CombatEntityCategory.Hostile,
                    new Vector3(95f + i, 0f, 105f), 1.5f, 0f,
                    false, false, null, null, true, true, false, true, 50_000u, 50_000u, 0u, 0u, null);
            }

            var events = new CombatEvent[10];
            // 本地玩家（slot 5）持有 5364（order=7 -> 对应 5372 小怪）；0 号队友持有 5357（order=0 -> 对应 5365 小怪）。
            events[0] = new CombatEvent(CombatEventKind.StatusApplied, bossId, 5364u, 1_000L, 1, 1, TargetObjectId: localSlot5Id);
            events[1] = new CombatEvent(CombatEventKind.StatusApplied, bossId, 5357u, 1_000L, 1, 2, TargetObjectId: slot0Id);
            for (var i = 0; i < 8; i++)
            {
                events[2 + i] = new CombatEvent(
                    CombatEventKind.StatusApplied, bossId, 5365u + (uint)i, 1_000L, 1, (ulong)(3 + i),
                    TargetObjectId: 50_000UL + (ulong)i);
            }

            var frame = new CombatFrame
            {
                Header = new CombatFrameHeader(1_000L, TerritoryEx75, 1UL),
                Player = new PlayerSnapshot(
                    localSlot5Id, JobId.BlackMage, 100, new Vector3(105f, 0f, 100f), 0f,
                    100_000u, 100_000u, 10_000u, 10_000u, InCombat: true, IsDead: false)
                {
                    Role = JobRole.MagicDps
                },
                Party = party,
                Entities = entities,
                Events = new CombatEventBatch(980L, 1_000L, new EventLoss(EventLossKind.Complete, null), events)
            };

            var world = tracker.ProcessFrame(in frame, module, primaryBossDataId: OidEnuo);
            Assert.Equal(5, world.PlayerSlot);
            Assert.Equal(5, world.Player.PartySlot);

            var sink = new EncounterMechanicSink();
            sink.BeginFrame(world.NowSec);
            module.Emit(in world, sink);

            var focus = Assert.Single(sink.PriorityTargets.ToArray(), p => p.ReasonCode == "gauntlet_target");
            Assert.Equal(50_007UL, focus.EntityId);
            Assert.Equal(PriorityTargetKind.FocusAdd, focus.Kind);
            Assert.Equal(50, focus.Priority);

            var forbidden = sink.ForbiddenTargets.ToArray().Where(p => p.ReasonCode == "gauntlet_forbidden").ToArray();
            Assert.Equal(7, forbidden.Length);
            Assert.All(forbidden, p =>
            {
                Assert.Equal(PriorityTargetKind.Forbidden, p.Kind);
                Assert.Equal(100, p.Priority);
                Assert.NotEqual(50_007UL, p.EntityId);
            });
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }

    [Fact]
    public void Ex75AddsPriority_RanksBeaconAboveSmallAddsAboveLoomingShadow()
    {
        using var loaded = LoadEx75Script(out var cacheDir);
        try
        {
            var module = Assert.IsAssignableFrom<EncounterModule>(loaded.Script);
            var tracker = new EncounterWorldTracker();
            var entities = new[]
            {
                new EntitySnapshot(101UL, OidBeaconInTheDark, CombatEntityCategory.Hostile, new Vector3(100f, 0f, 95f), 2f, 0f, false, false, null, null, true, true, false, true, 100u, 100u, 0u, 0u, null),
                new EntitySnapshot(102UL, OidProtectiveShadow, CombatEntityCategory.Hostile, new Vector3(95f, 0f, 100f), 1.5f, 0f, false, false, null, null, true, true, false, true, 100u, 100u, 0u, 0u, null),
                new EntitySnapshot(103UL, OidSoothingShadow, CombatEntityCategory.Hostile, new Vector3(105f, 0f, 100f), 1.5f, 0f, false, false, null, null, true, true, false, true, 100u, 100u, 0u, 0u, null),
                new EntitySnapshot(104UL, OidAggressiveShadow, CombatEntityCategory.Hostile, new Vector3(100f, 0f, 105f), 1.5f, 0f, false, false, null, null, true, true, false, true, 100u, 100u, 0u, 0u, null),
                new EntitySnapshot(105UL, OidLoomingShadow, CombatEntityCategory.Hostile, new Vector3(100f, 0f, 110f), 2.5f, 0f, false, false, null, null, true, true, false, true, 100u, 100u, 0u, 0u, null)
            };
            var frame = new CombatFrame
            {
                Header = new CombatFrameHeader(1_000L, TerritoryEx75, 1UL),
                Player = new PlayerSnapshot(1UL, JobId.BlackMage, 100, new Vector3(100f, 0f, 100f), 0f, 100_000u, 100_000u, 10_000u, 10_000u, InCombat: true, IsDead: false),
                Entities = entities
            };

            var world = tracker.ProcessFrame(in frame, module);
            var sink = new EncounterMechanicSink();
            sink.BeginFrame(world.NowSec);
            module.Emit(in world, sink);

            var targets = sink.PriorityTargets.ToArray();
            var beacon = Assert.Single(targets, p => p.DataId == OidBeaconInTheDark);
            var protective = Assert.Single(targets, p => p.DataId == OidProtectiveShadow);
            var soothing = Assert.Single(targets, p => p.DataId == OidSoothingShadow);
            var aggressive = Assert.Single(targets, p => p.DataId == OidAggressiveShadow);
            var looming = Assert.Single(targets, p => p.DataId == OidLoomingShadow);

            Assert.Equal(25, beacon.Priority);
            Assert.Equal("focus_beacon", beacon.ReasonCode);
            Assert.Equal(20, protective.Priority);
            Assert.Equal("focus_small_add", protective.ReasonCode);
            Assert.Equal(20, soothing.Priority);
            Assert.Equal("focus_small_add", soothing.ReasonCode);
            Assert.Equal(20, aggressive.Priority);
            Assert.Equal("focus_small_add", aggressive.ReasonCode);
            Assert.Equal(10, looming.Priority);
            Assert.Equal("focus_looming_shadow", looming.ReasonCode);
        }
        finally
        {
            TryDeleteTempDir(cacheDir);
        }
    }
}
