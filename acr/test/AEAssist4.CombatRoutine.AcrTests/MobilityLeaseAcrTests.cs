using System.Numerics;
using System.Runtime.Loader;
using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// 验证 <see cref="AcrMobilityLeasePublisher"/> 与真实生产 ACR（战士/骑士/武士）的位移租约发布语义及稳态零分配。
/// </summary>
public sealed class MobilityLeaseAcrTests
{
    private const ulong PlayerId = 1UL;
    private const ulong BossId = 10UL;

    private sealed class RecordingSink : IMobilityLeaseSink
    {
        public int PublishCount { get; private set; }
        public int ClearCount { get; private set; }
        public MobilityLease LastLease { get; private set; }

        public void PublishMobilityLease(in MobilityLease lease)
        {
            PublishCount++;
            LastLease = lease;
        }

        public void ClearMobilityLease()
        {
            ClearCount++;
            LastLease = default;
        }
    }

    private sealed class StubCallbackContext(
        IMobilityLeaseSink sink,
        IReadOnlyDictionary<string, SettingValue>? settings = null) : ILifecycleContext
    {
        public long ExecutionEpoch => 1L;
        public InvocationIdentity Invocation => new(new RotationIdentity(new("test.acr"), new("rot")), InvocationKind.Update, "update");
        public bool TryGetSetting(string key, out SettingValue value)
        {
            if (settings is not null && settings.TryGetValue(key, out value))
                return true;
            value = default;
            return false;
        }
        public void PublishMobilityLease(in MobilityLease lease) => sink.PublishMobilityLease(in lease);
        public void ClearMobilityLease() => sink.ClearMobilityLease();
    }

    [Fact]
    public void Publisher_DamagingGapCloserPolicy_HandlesOutOfCombatBurstAndOutsideBurst()
    {
        var sink = new RecordingSink();
        var ctx = new StubCallbackContext(sink);

        // 1. 脱战自动清除租约。
        var oocFrame = MakeFrame(JobId.Warrior, JobRole.Tank, inCombat: false, sampledAtMs: 1_000L);
        var idleBurst = MakeBurst(expectedInMs: 30_000L, inActiveBurst: false, forbidden: false);
        AcrMobilityLeasePublisher.PublishDamagingGapCloserPolicy(oocFrame, ctx, in idleBurst, 7386u);
        Assert.Equal(1, sink.ClearCount);
        Assert.Equal(0, sink.PublishCount);

        // 2. 爆发禁用 -> Revoke。
        var disabledFrame = MakeFrame(JobId.Warrior, JobRole.Tank, inCombat: true, sampledAtMs: 2_000L) with { BurstDisabled = true };
        AcrMobilityLeasePublisher.PublishDamagingGapCloserPolicy(disabledFrame, ctx, in idleBurst, 7386u);
        Assert.True(sink.LastLease.IsRevoked);
        Assert.Equal(7386u, sink.LastLease.ActionId);

        // 3. 时间轴禁止爆发 -> Revoke。
        var combatFrame = MakeFrame(JobId.Warrior, JobRole.Tank, inCombat: true, sampledAtMs: 3_000L);
        var forbiddenBurst = MakeBurst(expectedInMs: 10_000L, inActiveBurst: false, forbidden: true);
        AcrMobilityLeasePublisher.PublishDamagingGapCloserPolicy(combatFrame, ctx, in forbiddenBurst, 7386u);
        Assert.True(sink.LastLease.IsRevoked);

        // 4. 距爆发开启 <= 5s -> Revoke（保护充能进爆发）。
        var imminentBurst = MakeBurst(expectedInMs: 4_500L, inActiveBurst: false, forbidden: false);
        AcrMobilityLeasePublisher.PublishDamagingGapCloserPolicy(combatFrame, ctx, in imminentBurst, 7386u);
        Assert.True(sink.LastLease.IsRevoked);

        // 5. 常规爆发外窗口 -> Grant（保留 1 层底仓，允许满充能/非爆发早泄）。
        AcrMobilityLeasePublisher.PublishDamagingGapCloserPolicy(combatFrame, ctx, in idleBurst, 7386u, minChargesToReserveOutsideBurst: 1);
        Assert.True(sink.LastLease.IsActive);
        Assert.Equal(7386u, sink.LastLease.ActionId);
        Assert.Equal((byte)1, sink.LastLease.MinChargesToReserve);
        Assert.True(sink.LastLease.AllowEarlyDamagingConsumption);
    }

    [Fact]
    public void Publisher_BurstPoolOnlyRevoke_SwitchesBetweenRevokeAndConservativeGrant()
    {
        var sink = new RecordingSink();
        var ctx = new StubCallbackContext(sink);
        var combatFrame = MakeFrame(JobId.Dragoon, JobRole.MeleeDps, inCombat: true, sampledAtMs: 5_000L);

        AcrMobilityLeasePublisher.PublishBurstPoolOnlyRevoke(combatFrame, ctx, reserveNow: true, actionId: 96u);
        Assert.True(sink.LastLease.IsRevoked);
        Assert.Equal(96u, sink.LastLease.ActionId);

        AcrMobilityLeasePublisher.PublishBurstPoolOnlyRevoke(combatFrame, ctx, reserveNow: false, actionId: 96u);
        Assert.True(sink.LastLease.IsActive);
        Assert.Equal(96u, sink.LastLease.ActionId);
        Assert.False(sink.LastLease.AllowEarlyDamagingConsumption);
        Assert.Equal((byte)0, sink.LastLease.MinChargesToReserve);
    }

    [Fact]
    public void RealAcrs_WarriorPaladinAndSamurai_EmitExpectedGrantAndRevokeLeases()
    {
        var sink = new RecordingSink();
        var ctx = new StubCallbackContext(sink);

        // WarriorAI (7386u): 爆发外 Grant，禁爆发 Revoke。
        var war = LoadFrozenRotation("WarriorAI", "WarriorAI.dll");
        Assert.NotNull(war.Update);
        var warFrame = MakeFrame(JobId.Warrior, JobRole.Tank, inCombat: true, sampledAtMs: 10_000L);
        war.Update!(warFrame, ctx);
        Assert.True(sink.LastLease.IsActive);
        Assert.Equal(7386u, sink.LastLease.ActionId);
        war.Update!(warFrame with { BurstDisabled = true }, ctx);
        Assert.True(sink.LastLease.IsRevoked);
        Assert.Equal(7386u, sink.LastLease.ActionId);

        // PaladinAI (16461u): 爆发外 Grant，禁爆发 Revoke。
        var pld = LoadFrozenRotation("PaladinAI", "PaladinAI.dll");
        Assert.NotNull(pld.Update);
        var pldFrame = MakeFrame(JobId.Paladin, JobRole.Tank, inCombat: true, sampledAtMs: 10_000L);
        pld.Update!(pldFrame, ctx);
        Assert.True(sink.LastLease.IsActive);
        Assert.Equal(16461u, sink.LastLease.ActionId);
        pld.Update!(pldFrame with { BurstDisabled = true }, ctx);
        Assert.True(sink.LastLease.IsRevoked);
        Assert.Equal(16461u, sink.LastLease.ActionId);

        // SamuraiAI (0u 覆盖 7492u/7493u): 剑气不足 Revoke，剑气充足 Grant（含 Backstep）。
        var sam = LoadFrozenRotation("SamuraiAI", "SamuraiAI.dll");
        Assert.NotNull(sam.Update);
        var samLowKenki = MakeFrame(JobId.Samurai, JobRole.MeleeDps, inCombat: true, sampledAtMs: 10_000L) with
        {
            JobGauge = new JobGaugePayload { Kind = JobGaugeKind.Samurai, SchemaVersion = 1, Samurai = new SamuraiGauge(0, 0, SamuraiSen.None, SamuraiKaeshi.None) },
        };
        sam.Update!(samLowKenki, ctx);
        Assert.True(sink.LastLease.IsRevoked);
        Assert.Equal(0u, sink.LastLease.ActionId);

        var samHighKenki = samLowKenki with
        {
            JobGauge = new JobGaugePayload { Kind = JobGaugeKind.Samurai, SchemaVersion = 1, Samurai = new SamuraiGauge(50, 0, SamuraiSen.None, SamuraiKaeshi.None) },
        };
        sam.Update!(samHighKenki, ctx);
        Assert.True(sink.LastLease.IsActive);
        Assert.True(sink.LastLease.MatchesUsage(MobilityUsageFlags.Backstep));

        // 关闭自动突进时，即便剑气充足也应撤销。
        var dashDisabledCtx = new StubCallbackContext(sink, new Dictionary<string, SettingValue>
        {
            [MobilitySettingKeys.AutoDamageDash] = SettingValue.FromBool(false),
        });
        sam.Update!(samHighKenki, dashDisabledCtx);
        Assert.True(sink.LastLease.IsRevoked);
        Assert.Equal(0u, sink.LastLease.ActionId);

        // NinjaAI (25777u): 关闭自动突进时撤销月影雷兽牙。
        var nin = LoadFrozenRotation("NinjaAI", "NinjaAI.dll");
        Assert.NotNull(nin.Update);
        var ninFrame = MakeFrame(JobId.Ninja, JobRole.MeleeDps, inCombat: true, sampledAtMs: 10_000L);
        nin.Update!(ninFrame, dashDisabledCtx);
        Assert.True(sink.LastLease.IsRevoked);
        Assert.Equal(25777u, sink.LastLease.ActionId);
    }

    [Fact]
    public void RealAcr_DragoonAI_RevokesOnDungeonTrashDisabledDashAndOutsideBurst_GrantsInBossBurst()
    {
        var sink = new RecordingSink();
        var ctx = new StubCallbackContext(sink);
        var dashDisabledCtx = new StubCallbackContext(sink, new Dictionary<string, SettingValue>
        {
            [MobilitySettingKeys.AutoDamageDash] = SettingValue.FromBool(false),
        });
        var drg = LoadFrozenRotation("DragoonAI", "DragoonAI.dll");
        Assert.NotNull(drg.Update);

        var powerSurge = new StatusSnapshot(PlayerId, 2720u, PlayerId, 20_000L, 0);
        var lanceCharge = new StatusSnapshot(PlayerId, 1864u, PlayerId, 15_000L, 0);
        var stardiverKey = new ActionCatalogKey("stardiver");
        var stardiverReady = new ActionStateSnapshot(
            ActionKey: stardiverKey,
            Availability: Availability.Available,
            CanonicalId: 16480u,
            ResolvedId: 16480u,
            IsUnlocked: true,
            IsUsable: true,
            CooldownDurationMs: 30_000L,
            CooldownRemainingMs: 0L,
            CurrentCharges: 1,
            MaximumCharges: 1,
            NextChargeRemainingMs: 0L,
            CastTimeMs: 0L,
            AnimationLockMs: 800L,
            RecastGroup: null,
            RangeYalms: 20f,
            TargetCompatibility: null,
            IsOffCooldown: true);

        var baseFrame = MakeFrame(JobId.Dragoon, JobRole.MeleeDps, inCombat: true, sampledAtMs: 10_000L);
        var bossInBurst = baseFrame with
        {
            Encounter = baseFrame.Encounter with { IsDungeon = true, InBossBattle = true },
            Statuses = new[] { powerSurge, lanceCharge },
            JobGauge = new JobGaugePayload { Kind = JobGaugeKind.Dragoon, SchemaVersion = 1, Dragoon = new DragoonGauge(0, 0, false, 0) },
        };

        // 1. 四人本小怪（目标 IsBoss=false，即使有猛枪与龙枪）-> Revoke(96u)。
        var trashTarget = bossInBurst.Entities.Span[0] with { IsBoss = false };
        var trashFrame = bossInBurst with
        {
            Encounter = bossInBurst.Encounter with { IsDungeon = true, InBossBattle = false },
            Entities = new[] { trashTarget },
        };
        drg.Update!(trashFrame, ctx);
        Assert.True(sink.LastLease.IsRevoked);
        Assert.Equal(96u, sink.LastLease.ActionId);

        // 2. Boss 战关闭 auto-damage-dash -> Revoke(96u)。
        drg.Update!(bossInBurst, dashDisabledCtx);
        Assert.True(sink.LastLease.IsRevoked);
        Assert.Equal(96u, sink.LastLease.ActionId);

        // 3. Boss 战爆发外 -> Revoke(96u)。
        var outsideBurst = bossInBurst with { Statuses = new[] { powerSurge } };
        drg.Update!(outsideBurst, ctx);
        Assert.True(sink.LastLease.IsRevoked);
        Assert.Equal(96u, sink.LastLease.ActionId);

        // 4. Boss 战缺龙枪（即使开着猛枪）-> Revoke(96u)。
        var missingPowerSurge = bossInBurst with { Statuses = new[] { lanceCharge } };
        drg.Update!(missingPowerSurge, ctx);
        Assert.True(sink.LastLease.IsRevoked);
        Assert.Equal(96u, sink.LastLease.ActionId);

        // 5. Boss 战猛枪 + 龙枪 + 开启自动突进 -> Grant(96u)。
        drg.Update!(bossInBurst, ctx);
        Assert.True(sink.LastLease.IsActive);
        Assert.Equal(96u, sink.LastLease.ActionId);

        // 6. Lv.100 红龙血 + 坠星冲就绪 -> Grant(16480u)。
        var lifeWithStardiver = bossInBurst with
        {
            JobGauge = new JobGaugePayload { Kind = JobGaugeKind.Dragoon, SchemaVersion = 1, Dragoon = new DragoonGauge(0, 0, true, 15_000L) },
            ActionStates = new[] { stardiverReady },
        };
        drg.Update!(lifeWithStardiver, ctx);
        Assert.True(sink.LastLease.IsActive);
        Assert.Equal(16480u, sink.LastLease.ActionId);

        // 7. Lv.75 红龙血（未习得坠星冲）-> 保护目标回退 96u。
        var lv75Life = lifeWithStardiver with
        {
            Player = lifeWithStardiver.Player with { Level = 75 },
            ActionStates = Array.Empty<ActionStateSnapshot>(),
        };
        drg.Update!(lv75Life, ctx);
        Assert.True(sink.LastLease.IsActive);
        Assert.Equal(96u, sink.LastLease.ActionId);
        drg.Update!(lv75Life with { BurstDisabled = true }, ctx);
        Assert.True(sink.LastLease.IsRevoked);
        Assert.Equal(96u, sink.LastLease.ActionId);

        // 8. 等级同步至 Lv.76（Player.Level 仍为 100 且带 stardiverReady）-> 应按同步等级回退 96u。
        var syncedLv76Life = lifeWithStardiver with
        {
            Encounter = lifeWithStardiver.Encounter with { IsLevelSynced = true, SyncedLevel = 76 },
        };
        drg.Update!(syncedLv76Life, ctx);
        Assert.True(sink.LastLease.IsActive);
        Assert.Equal(96u, sink.LastLease.ActionId);
    }

    [Fact]
    public void Publisher_SteadyState_AllocatesZeroBytes()
    {
        var sink = new RecordingSink();
        var ctx = new StubCallbackContext(sink);
        // 生产热路径传入复用类实例 ICombatFrame；此处在循环外装箱一次以准确测算发布器稳态分配。
        ICombatFrame frame = MakeFrame(JobId.Warrior, JobRole.Tank, inCombat: true, sampledAtMs: 10_000L);
        var burst = MakeBurst(expectedInMs: 30_000L, inActiveBurst: false, forbidden: false);

        // 预热 JIT 与静态字段。
        for (var i = 0; i < 64; i++)
        {
            AcrMobilityLeasePublisher.PublishDamagingGapCloserPolicy(frame, ctx, in burst, 7386u);
            AcrMobilityLeasePublisher.PublishBurstPoolOnlyRevoke(frame, ctx, reserveNow: (i & 1) == 0, actionId: 96u);
        }

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 10_000; i++)
        {
            AcrMobilityLeasePublisher.PublishDamagingGapCloserPolicy(frame, ctx, in burst, 7386u);
            AcrMobilityLeasePublisher.PublishBurstPoolOnlyRevoke(frame, ctx, reserveNow: (i & 1) == 0, actionId: 96u);
        }
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0L, allocated);
    }

    private static FrozenRotation LoadFrozenRotation(string folder, string dllName)
    {
        var assemblyPath = Path.Combine(RepositoryRoots.OutputRoot(), "Output", RepositoryRoots.Configuration, "ACR", folder, dllName);
        Assert.True(File.Exists(assemblyPath), $"Built package assembly not found: {assemblyPath}");
        var assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(assemblyPath);
        var packageType = assembly.GetTypes().Single(t => typeof(IRoutinePackage).IsAssignableFrom(t) && !t.IsAbstract && !t.IsInterface);
        var package = (IRoutinePackage)Activator.CreateInstance(packageType)!;
        var info = Assert.Single(package.GetRotations());
        return package.CreateRotation(info.RotationId).Freeze();
    }

    private static BurstWindowSnapshot MakeBurst(long expectedInMs, bool inActiveBurst, bool forbidden) =>
        new(
            Source: forbidden ? BurstSource.Timeline : BurstSource.SelfCadence,
            Policy: forbidden ? TimelineBurstPolicy.Forbidden : TimelineBurstPolicy.Allowed,
            TimelineWindowRemainingMs: forbidden ? 0L : 20_000L,
            NextTimelineBurstInMs: forbidden ? expectedInMs : 0L,
            ActiveRaidBuffRemainingMs: inActiveBurst ? 15_000L : 0L,
            NextVulnerableInMs: null,
            RemainingMs: inActiveBurst ? 15_000L : 0L,
            ExpectedInMs: expectedInMs,
            SinceBurstStartMs: inActiveBurst ? 5_000L : null,
            UntilNextBurstMs: expectedInMs,
            InActiveBurst: inActiveBurst,
            OwnBurstCount: 0);

    private static CombatFrame MakeFrame(JobId job, JobRole role, bool inCombat, long sampledAtMs)
    {
        var boss = new EntitySnapshot(
            BossId, 1001u, CombatEntityCategory.Hostile, Vector3.Zero, 2.0f, 0f,
            false, false, null, null, true, true, false, inCombat, 1_000_000u, 1_000_000u, 0u, 0u, null)
        {
            IsBoss = true
        };

        return new CombatFrame
        {
            Header = new CombatFrameHeader(sampledAtMs, 100u, 1UL),
            Player = new PlayerSnapshot(
                PlayerId, job, 100, new Vector3(12f, 0f, 0f), MathF.PI, 100_000u, 100_000u, 10_000u, 10_000u,
                InCombat: inCombat, IsDead: false, IsCasting: false)
            {
                Role = role
            },
            CurrentTarget = new CurrentTargetSnapshot(BossId),
            Encounter = new EncounterSnapshot
            {
                TerritoryId = 100u,
                DutyState = DutyState.InProgress,
                InCombat = inCombat,
                CombatElapsedMs = inCombat ? 15_000L : 0L,
                IsHighEndDuty = true,
                IsPvp = false,
            },
            Entities = new[] { boss },
        };
    }
}
