using System.Numerics;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Modules;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using AEAssist4.TargetSelector;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

// 回放真实记录里的绝对防御与死亡变化，并通过生产帧发布器验证副本规则。
[Collection(RuntimePerfCollection.Name)]
public sealed class WindurstAlexanderTargetRuleTests
{
    [Fact]
    public void RecordedShieldRemovalMakesTheRemainingAddsEligibleAgain()
    {
        var recording = LoadRecording();
        var world = World(recording);
        var entities = world.Entities.ToArray().ToDictionary(entity => entity.Snapshot.ObjectId);
        var statuses = new Dictionary<(ulong, uint), StatusSnapshot>();
        var ranker = new EnemyTargetRanker([BuiltInDutyTargetRuleCatalog.CreateWindurstAlexander()]);
        var settings = new TargetSelectorSettings { Priority = TargetSelectorPriority.HighestCurrentHp };
        var checkedFrames = 0;
        foreach (var group in recording.Events.GroupBy(entry => entry.ElapsedMs))
        {
            foreach (var entry in group)
                switch (entry.Type)
                {
                    case "actor_snapshot":
                        var entity = entities[entry.SourceId!.Value];
                        entities[entry.SourceId.Value] = entity with
                        {
                            Snapshot = entity.Snapshot with { CurrentHp = entry.Hp, IsDead = entry.Dead }
                        };
                        break;
                    case "status_observed":
                        statuses[(entry.TargetId!.Value, entry.StatusId!.Value)] = new StatusSnapshot(
                            entry.TargetId.Value, entry.StatusId.Value, null, (long?)(entry.RemainingTime * 1_000), null)
                        {
                            IsPermanent = entry.RemainingTime == 0
                        };
                        break;
                    case "status_removed_observed":
                        statuses.Remove((entry.TargetId!.Value, entry.StatusId!.Value));
                        break;
                    default:
                        Assert.Fail($"Unexpected recorded event: {entry.Type}");
                        break;
                }

            world.SetEntities(entities.Values.ToArray());
            world.SetStatuses(statuses.Values.ToArray());
            world.Advance(group.Key - world.MonotonicTimeMs);
            ulong? expected = group.Key switch
            {
                139_989 or 148_578 or 158_741 or 168_914 => 1_073_751_821,
                169_372 => 1_073_751_823,
                172_282 => 1_073_751_824,
                175_659 => null,
                _ => throw new InvalidOperationException($"Unexpected checkpoint: {group.Key}")
            };
            Assert.Equal(expected, Pick(world, ranker, settings)?.ObjectId);
            checkedFrames++;
        }
        Assert.Equal(7, checkedFrames);
    }

    [Theory]
    [InlineData(TargetSelectorPriority.Nearest)]
    [InlineData(TargetSelectorPriority.HighestMaxHp)]
    [InlineData(TargetSelectorPriority.LowestMaxHp)]
    [InlineData(TargetSelectorPriority.HighestCurrentHp)]
    [InlineData(TargetSelectorPriority.LowestCurrentHp)]
    public void ProtectedCurrentAddLosesToAnUnprotectedAddForEveryUserPriority(TargetSelectorPriority priority)
    {
        var recording = LoadRecording();
        var world = World(recording);
        world.SetCurrentTarget(recording.Actors[2].ObjectId);
        ApplyRecordedShields(world, recording);
        var settings = new TargetSelectorSettings { Priority = priority };
        Assert.Null(Pick(world, new EnemyTargetRanker([]), settings));
        Assert.Equal(1_073_751_821UL, Pick(world, new EnemyTargetRanker([BuiltInDutyTargetRuleCatalog.CreateWindurstAlexander()]), settings)?.ObjectId);
    }

    [Fact]
    public void AnyShieldedCornerIsExcludedAndAllShieldedMeansNoCandidate()
    {
        var recording = LoadRecording();
        var ranker = new EnemyTargetRanker([BuiltInDutyTargetRuleCatalog.CreateWindurstAlexander()]);
        for (var mask = 1; mask < 16; mask++)
        {
            var world = World(recording);
            var shielded = recording.Actors.Where((_, index) => (mask & (1 << index)) != 0).Select(actor => actor.ObjectId).ToArray();
            world.SetStatuses(shielded.Select(id => new StatusSnapshot(id, 5377, null, 0, null) { IsPermanent = true }).ToArray());
            var picked = Pick(world, ranker, new TargetSelectorSettings());
            if (mask == 15)
                Assert.Null(picked);
            else
            {
                Assert.NotNull(picked);
                Assert.DoesNotContain(picked.Value.ObjectId, shielded);
            }
        }
    }

    [Theory]
    [InlineData(1368u, 1117u, 19805u, 5377u, null)]
    [InlineData(1368u, 1117u, 19804u, 5376u, null)]
    [InlineData(1368u, 1117u, 19805u, 5376u, 1)]
    [InlineData(1368u, 1117u, 19805u, 0u, 1)]
    [InlineData(1368u, 1117u, 19804u, 0u, 0)]
    [InlineData(1368u, 1117u, 19806u, 5377u, 0)]
    [InlineData(1369u, 1117u, 19805u, 5377u, 0)]
    [InlineData(1368u, 1118u, 19805u, 5377u, 0)]
    public void OnlyTheObservedDutyNpcAndDefenseStatusAreSpecial(uint territory, uint content, uint dataId, uint statusId, int? expected)
    {
        var rule = BuiltInDutyTargetRuleCatalog.CreateWindurstAlexander();
        var entity = EnemyTargetRankerTests.Enemy(10, 5) with { DataId = dataId, ShieldPercent = 100 };
        var frame = default(CombatFrame) with
        {
            Header = new(1, territory, 1),
            Encounter = default(EncounterSnapshot) with { ContentId = content },
            Statuses = new StatusSnapshot[] { new(10, statusId, null, 0, null) { IsPermanent = true } }
        };
        Assert.Equal(expected, rule.GetPriority(frame, entity));
    }

    [Theory]
    [InlineData(false, 1073751821UL)]
    [InlineData(true, 1073751823UL)]
    public void RegisteredDutyRuleSwitchesTargetsWhileRespectingTheKeepCurrentOption(bool keepCurrent, ulong expected)
    {
        var recording = LoadRecording();
        var world = World(recording);
        ApplyRecordedShields(world, recording);
        world.SetCurrentTarget(recording.Actors[2].ObjectId);
        using var host = new MockDalamudHost(world);
        var services = new ServiceCollection();
        services.AddSingleton<IDalamudHost>(host);
        ServiceRegistrar.Register(services);
        SimulatorEnvironment.Apply(services, world);
        services.AddSingleton(new Configuration
        {
            TargetSelector = new TargetSelectorSettings { Enabled = true, KeepCurrentTarget = keepCurrent }
        });
        using var provider = services.BuildServiceProvider();
        var selector = provider.GetRequiredService<ICombatFrameTargetSelector>();
        var publisher = new CombatFramePublisher(world, new TargetMemory());

        Assert.True(publisher.TryPublish(frame => selector.TrySelectTarget(frame, out _)));
        Assert.Equal(expected, world.CurrentTargetObjectId);
    }

    [Fact]
    public void InvulnerableLaterReinforcementsRemainFilteredAndTheStatusIndexLookupAllocatesNothing()
    {
        var recording = LoadRecording();
        var world = World(recording);
        var entities = world.Entities.ToArray();
        world.SetEntities(entities.Select(entity => entity with { Snapshot = entity.Snapshot with { IsTargetable = false } }).ToArray());
        var ranker = new EnemyTargetRanker([BuiltInDutyTargetRuleCatalog.CreateWindurstAlexander()]);
        var settings = new TargetSelectorSettings();
        Assert.Null(Pick(world, ranker, settings));

        world.SetEntities(entities);
        ApplyRecordedShields(world, recording);
        var publisher = new CombatFramePublisher(world, new TargetMemory());
        Assert.True(publisher.TryPublish(frame =>
        {
            Assert.False(frame.StatusIndex.IsEmpty);
            for (var i = 0; i < 512; i++)
                _ = ranker.Pick(frame, settings, false);
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 1_024; i++)
                _ = ranker.Pick(frame, settings, false);
            var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.Equal(0, allocated);
        }));
    }

    [Fact]
    public void LastSwitchTriggeredByDutyRuleReportsFalseForRegularAndNeutralDutySwitches()
    {
        // 普通地图无副本专属规则。
        var normalWorld = new SimulatedCombatWorld();
        normalWorld.SetHeader(100, 1);
        normalWorld.SetPlayer(SimulatedPlayer.Default);
        normalWorld.SetCurrentTarget(null);
        normalWorld.SetEncounter(default(EncounterSnapshot) with { InCombat = true, IsPvp = false });
        normalWorld.SetEntities([
            new SimEntity(EnemyTargetRankerTests.Enemy(10, 5, 100, 100) with { DataId = 1 }, "trash-a"),
            new SimEntity(EnemyTargetRankerTests.Enemy(11, 8, 100, 100) with { DataId = 2 }, "trash-b"),
        ]);
        normalWorld.SetEnemyList([10, 11]);
        var settings = new Configuration { TargetSelector = new TargetSelectorSettings { Enabled = true } };
        var normalSelector = new TargetSelectorService(settings, AcceptingTargets, [BuiltInDutyTargetRuleCatalog.CreateWindurstAlexander()]);
        var switchedNormal = false;
        Assert.True(new CombatFramePublisher(normalWorld, new TargetMemory()).TryPublish(frame =>
            switchedNormal = normalSelector.TrySelectTarget(frame, out _)));
        Assert.True(switchedNormal);
        Assert.False(normalSelector.LastSwitchTriggeredByDutyRule);
        Assert.Null(normalSelector.LastSwitchDutyRuleNameKey);

        // 命中副本规则地图但全为无关小怪（规则全返回 0，无独占/机制/排除）。
        var neutralWorld = new SimulatedCombatWorld();
        neutralWorld.SetHeader(1368u, 1);
        neutralWorld.SetPlayer(SimulatedPlayer.Default);
        neutralWorld.SetCurrentTarget(null);
        neutralWorld.SetEncounter(default(EncounterSnapshot) with { InCombat = true, IsPvp = false, ContentId = 1117u });
        neutralWorld.SetEntities([
            new SimEntity(EnemyTargetRankerTests.Enemy(20, 5, 100, 100) with { DataId = 9999 }, "neutral-a"),
            new SimEntity(EnemyTargetRankerTests.Enemy(21, 8, 100, 100) with { DataId = 9998 }, "neutral-b"),
        ]);
        neutralWorld.SetEnemyList([20, 21]);
        var neutralSelector = new TargetSelectorService(settings, AcceptingTargets, [BuiltInDutyTargetRuleCatalog.CreateWindurstAlexander()]);
        var switchedNeutral = false;
        Assert.True(new CombatFramePublisher(neutralWorld, new TargetMemory()).TryPublish(frame =>
            switchedNeutral = neutralSelector.TrySelectTarget(frame, out _)));
        Assert.True(switchedNeutral);
        Assert.False(neutralSelector.LastSwitchTriggeredByDutyRule);
        Assert.Null(neutralSelector.LastSwitchDutyRuleNameKey);
    }

    [Fact]
    public void LastSwitchTriggeredByDutyRuleReportsTrueForPriorityAndExclusionRules()
    {
        // 温达斯第三巡行：排除受绝对防御保护目标并优先戈耳狄系统。
        var recording = LoadRecording();
        var world = World(recording);
        world.SetCurrentTarget(recording.Actors[2].ObjectId);
        ApplyRecordedShields(world, recording);
        var settings = new Configuration { TargetSelector = new TargetSelectorSettings { Enabled = true } };
        var alexRule = BuiltInDutyTargetRuleCatalog.CreateWindurstAlexander();
        var selector = new TargetSelectorService(settings, AcceptingTargets, [alexRule]);
        var switched = false;
        ulong picked = 0;
        Assert.True(new CombatFramePublisher(world, new TargetMemory()).TryPublish(frame =>
            switched = selector.TrySelectTarget(frame, out picked)));
        Assert.True(switched);
        Assert.Equal(1_073_751_821UL, picked);
        Assert.True(selector.LastSwitchTriggeredByDutyRule);
        Assert.Equal(alexRule.Info!.Value.NameKey, selector.LastSwitchDutyRuleNameKey);

        // 朝圣交错路：规则对两只首领仅返回 null / 0（无正负权重），应因排除了错误首领而标记触发。
        var traverseWorld = new SimulatedCombatWorld();
        traverseWorld.SetHeader(1290, 1);
        traverseWorld.SetPlayer(SimulatedPlayer.Default);
        traverseWorld.SetCurrentTarget(null);
        traverseWorld.SetEncounter(default(EncounterSnapshot) with { InCombat = true, IsPvp = false, ContentId = 1041 });
        traverseWorld.SetEntities([
            new SimEntity(EnemyTargetRankerTests.Enemy(100, 5, 1000, 1000) with { DataId = 18666 }, "grief"),
            new SimEntity(EnemyTargetRankerTests.Enemy(101, 5, 1000, 1000) with { DataId = 18667 }, "eater"),
        ]);
        traverseWorld.SetEnemyList([100, 101]);
        traverseWorld.SetStatuses([new StatusSnapshot(traverseWorld.Player.ObjectId, 4560, null, 30_000, null)]);
        var traverseRule = BuiltInDutyTargetRuleCatalog.CreatePilgrimsTraverse();
        var traverseSelector = new TargetSelectorService(settings, AcceptingTargets, [traverseRule]);
        var traverseSwitched = false;
        ulong traversePicked = 0;
        Assert.True(new CombatFramePublisher(traverseWorld, new TargetMemory()).TryPublish(frame =>
            traverseSwitched = traverseSelector.TrySelectTarget(frame, out traversePicked)));
        Assert.True(traverseSwitched);
        Assert.Equal(100UL, traversePicked);
        Assert.True(traverseSelector.LastSwitchTriggeredByDutyRule);
        Assert.Equal(traverseRule.Info!.Value.NameKey, traverseSelector.LastSwitchDutyRuleNameKey);
    }

    private static readonly IMemApiTarget AcceptingTargets = DispatchProxyStub.Create<IMemApiTarget>((method, _) => method.Name switch
    {
        nameof(IMemApiTarget.TrySetHostileTarget) => true,
        nameof(IMemApiTarget.TrySetMechanicTarget) => true,
        nameof(IMemApiTarget.TryClearTarget) => true,
        nameof(IMemApiTarget.CanAttackUnflaggedBattleNpc) => false,
        _ => DispatchProxyStub.Default(method.ReturnType),
    });

    private static EntitySnapshot? Pick(SimulatedCombatWorld world, EnemyTargetRanker ranker, TargetSelectorSettings settings)
    {
        EntitySnapshot? picked = null;
        Assert.True(new CombatFramePublisher(world, new TargetMemory()).TryPublish(frame => picked = ranker.Pick(frame, settings, false)));
        return picked;
    }

    private static void ApplyRecordedShields(SimulatedCombatWorld world, Recording recording) =>
        world.SetStatuses(recording.Events
            .Where(entry => entry.Type == "status_observed")
            .Select(entry => new StatusSnapshot(entry.TargetId!.Value, entry.StatusId!.Value, null, (long?)(entry.RemainingTime * 1_000), null)
            {
                IsPermanent = entry.RemainingTime == 0
            })
            .ToArray());

    private static SimulatedCombatWorld World(Recording recording)
    {
        var world = new SimulatedCombatWorld();
        world.SetHeader(recording.TerritoryId, 1);
        world.SetPlayer(SimulatedPlayer.Default with { PositionYalms = new Vector3(0, -450, 360) });
        world.SetCurrentTarget(null);
        world.SetEncounter(default(EncounterSnapshot) with { InCombat = true, IsPvp = false, ContentId = recording.ContentId });
        world.SetEntities(recording.Actors.Select(actor => new SimEntity(
            EnemyTargetRankerTests.Enemy(actor.ObjectId, 0, actor.MaxHp, actor.MaxHp) with
            {
                DataId = actor.DataId,
                PositionYalms = new Vector3(actor.Position[0], actor.Position[1], actor.Position[2]),
                HitboxRadiusYalms = actor.HitboxRadius
            }, "recorded-add")).ToArray());
        world.SetEnemyList(recording.Actors.Select(actor => actor.ObjectId).ToArray());
        return world;
    }

    private static Recording LoadRecording()
    {
        using var stream = typeof(WindurstAlexanderTargetRuleTests).Assembly
            .GetManifestResourceStream("AEAssist4.CombatRoutine.Tests.Assets.windurst-alexander-adds.json")!;
        return JsonSerializer.Deserialize<Recording>(stream, new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
    }

    // 夹具只保留本机制的敌人身份与状态、死亡变化；玩家身份不进入夹具。
    private sealed record Recording(uint TerritoryId, uint ContentId, RecordedActor[] Actors, RecordedEvent[] Events);
    // 实体种类、坐标和碰撞箱来自同场框架探针，血量与事件来自战斗记录。
    private sealed record RecordedActor(ulong ObjectId, uint DataId, uint MaxHp, float[] Position, float HitboxRadius);
    // 状态剩余为 0 的记录按原值回放，不能把常驻效果当成已经过期。
    private sealed record RecordedEvent(string Type, long ElapsedMs, ulong? SourceId, ulong? TargetId, uint? StatusId, double? RemainingTime, uint? Hp, bool? Dead);
}
