using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.MemApi;
using AEAssist4.Jobs;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using DalumdCondition = Dalamud.Plugin.Services.ICondition;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

// 玩家占用闸门判据表：覆盖与 `SpellHelper.IsPlayerOccupied` 对应的 14 项状态（不含由 `MemApiCombat.IsTargetable` 独立处理的 `IsTargetable`）。
public sealed class PlayerOccupancyGateTests
{
    [Theory]
    [InlineData(ConditionFlag.OccupiedInQuestEvent)]
    [InlineData(ConditionFlag.OccupiedInCutSceneEvent)]
    [InlineData(ConditionFlag.Occupied33)]
    [InlineData(ConditionFlag.Occupied38)]
    [InlineData(ConditionFlag.Mounted)]
    [InlineData(ConditionFlag.RolePlaying)]
    [InlineData(ConditionFlag.InFlight)]
    [InlineData(ConditionFlag.Diving)]
    [InlineData(ConditionFlag.Swimming)]
    [InlineData(ConditionFlag.Unconscious)]
    [InlineData(ConditionFlag.InThisState89)]
    [InlineData(ConditionFlag.MeldingMateria)]
    [InlineData(ConditionFlag.BetweenAreas51)]
    public void EachOccupiedConditionBlocksTheGate(ConditionFlag flag)
        => Assert.True(new MemApiAura(new FakeCondition(flag)).IsPlayerOccupied());

    // 反方向：一个只是站着（或者只是在战斗里）的玩家不算被占住。
    // 没有这一条，`IsPlayerOccupied` 恒真的实现也能让上面那组全绿。
    [Fact]
    public void AnIdlePlayerIsNotOccupied()
    {
        Assert.False(new MemApiAura(new FakeCondition()).IsPlayerOccupied());
        Assert.False(new MemApiAura(new FakeCondition(ConditionFlag.InCombat)).IsPlayerOccupied());
    }

    // 读图不在这个方法的范围内：`RunFrame` 把 `IsBetweenAreas` 单独当一位事实报进 `ACR state:`，
    // 两者混起来会让那行日志再也分不出"在读图"和"被占住"。
    [Fact]
    public void BetweenAreasIsReportedSeparatelyInsteadOfThroughOccupancy()
        => Assert.False(new MemApiAura(new FakeCondition(ConditionFlag.BetweenAreas)).IsPlayerOccupied());

    [Fact]
    public void UntargetableLocalPlayerEntityDisablesExecutionGateUntilTargetable()
    {
        const uint selfActionId = 10u;
        var world = new SimulatedCombatWorld();
        Assert.True(world.TryReadLiveEntity(world.Player.ObjectId, out var player));
        world.SetEntities([new(player with { IsTargetable = false }, "Player")]);
        world.SetEncounter(SimulatedCombatWorld.DefaultEncounter with { InCombat = false, IsPvp = false });
        world.DeclareRange([SimulatedActionSpec.Gcd(selfActionId, castMs: 0, recastMs: 2_500, rangeYalms: 0)]);

        var config = new Configuration
        {
            Probe = new ProbeSettings { Enabled = false },
            CombatRoutine = new CombatRoutineSettings { IsEnabled = true }
        };
        var auras = CombatRoutineServiceStubs.Aura();
        var plugins = DispatchProxyStub.Create<IDalamudPluginInterface>((method, _) => method.Name switch
        {
            nameof(IDalamudPluginInterface.GetPluginConfigDirectory) => Path.GetTempPath(),
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        using var service = CombatRoutineTestHost.Create(
            world, auras, CombatRoutineServiceStubs.Client(), world, config, plugins,
            new EncounterTimelineLoader(), null, new WorldProbe(config, world, auras));

        var sessionKey = PackageSessionKey.Create("untargetable-test");
        var registry = new PackageInvocationRegistry();
        registry.RegisterSession(sessionKey, () => { });
        var catalog = new ActionCatalog([
            new(new("prep"), AEAssist4.CombatRoutine.Contracts.ActionKind.Gcd, selfActionId, ActionTargetCompatibility.Self, false)
        ]);
        ResolverCallback resolvePull = (_, _) => ResolverResult.Execute(
            new(new("prep"), AEAssist4.CombatRoutine.Contracts.ActionKind.Gcd, ActionLane.Gcd, AEAssist4.CombatRoutine.Contracts.ActionTarget.Self, Source: "test"));
        var frozen = AEAssist4.CombatRoutine.Contracts.Rotation.Create()
            .ActionCatalog(catalog)
            .Resolver(ResolverLane.Pull, "pull", resolvePull)
            .Freeze();
        var metadata = new RotationMetadata(
            new RotationIdentity(new PackageId("untargetable.test"), new RotationId("untargetable.test")),
            "untargetable-test", "test", [JobId.Bard], 1, 100, "Combat",
            ResolverRegistrations: frozen.Resolvers, ActionCatalog: catalog);
        var callbacks = new PackageCallbackMap
        {
            Resolvers = new Dictionary<string, CallbackId>(StringComparer.Ordinal)
            {
                ["Pull:pull"] = registry.Register(sessionKey, PackageCallbackKind.Resolve, resolvePull)
            },
            Commands = new Dictionary<string, CallbackId>(StringComparer.Ordinal),
            Plans = new Dictionary<string, CallbackId>(StringComparer.Ordinal)
        };
        var proxy = new PackageRotationProxy(registry, sessionKey, metadata, callbacks, new RotationFactStore([], new TimelineInterpreter()));
        var ui = DispatchProxyStub.Create<IRotationUiSession>((method, _) => method.Name switch
        {
            "get_Definition" => RotationUi.Empty,
            "get_ContractSettings" => new Dictionary<string, SettingValue>(),
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        ((ICombatRoutineHost)service).SetCurrentRotation(new LoadedRotation("untargetable-test", "untargetable-test.dll", proxy, ui, metadata.Identity, sessionKey));

        var dispatcher = new RecordingDispatcher();
        var hotkeys = new CombatRoutineHotkeys(new RotationUiService(), dispatcher, new RecordingInput(), new HotkeyCapture());
        var timeline = new TimelineInterpreter();

        // 切图首帧自身不可选中：禁止进入提交，不触发 Self TargetUnavailable。
        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Equal(0, world.ActionRequests);

        // 恢复可选中后正常提交自身准备动作。
        world.SetEntities([new(player with { IsTargetable = true }, "Player")]);
        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Equal(1, world.ActionRequests);
    }

    [Fact]
    public void MemApiDutyRecognizesDawntrailStoneSkySeaTerritoryAsHighEndDuty()
    {
        var dataManager = new MockDataManager();
        Assert.True(MemApiDuty.IsHighEndDutyTerritory(1191, dataManager));
        Assert.False(MemApiDuty.IsHighEndDutyTerritory(1, dataManager));
        Assert.False(MemApiDuty.IsHighEndDutyTerritory(0, dataManager));
    }

    // `ICondition` 的测试替身：只回答"这个字符串集合里有没有那个 flag"，
    // 其余成员按值类型默认值——不列出就是这条用例不需要它，不是它等于默认值。
    private sealed class FakeCondition(params ConditionFlag[] flags) : DalumdCondition
    {
        private readonly HashSet<ConditionFlag> _flags = [.. flags];

        public int MaxEntries => 0;
        public nint Address => nint.Zero;
        public bool this[int flag] => _flags.Contains((ConditionFlag)flag);
        public bool this[ConditionFlag flag] => _flags.Contains(flag);
        public IReadOnlySet<ConditionFlag> AsReadOnlySet() => _flags;
        public bool Any() => _flags.Count > 0;
        public bool Any(params ConditionFlag[] others) => others.Any(_flags.Contains);
        public bool AnyExcept(params ConditionFlag[] except) => _flags.Any(flag => !except.Contains(flag));
        public bool OnlyAny(params ConditionFlag[] other) => _flags.All(other.Contains);
        public bool EqualTo(params ConditionFlag[] other) => _flags.SetEquals(other);
        public event DalumdCondition.ConditionChangeDelegate? ConditionChange
        {
            add { }
            remove { }
        }
    }
}
