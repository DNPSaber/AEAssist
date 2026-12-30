using System.Numerics;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.TargetSelector;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.TargetSelector;

/// <summary>验证目标选择器 IPC 端点的开关/优先级读写、JSON 配置局部更新原子校验、运行时状态与节流失效。</summary>
public sealed class TargetSelectorIpcProviderTests
{
    private const uint DutyTerritoryId = 1234;
    private const ulong PlayerId = 100;
    private const ulong TankId = 200;
    private const ulong EnemyAId = 300;
    private const ulong EnemyBId = 301;
    private const uint EnemyDataId = 9001;

    [Fact]
    public void EnabledAndPriorityIpcReadWriteValidateAndPersist()
    {
        var config = new Configuration
        {
            TargetSelector = new TargetSelectorSettings
            {
                Enabled = false,
                Priority = (TargetSelectorPriority)99,
            }
        };
        var hub = new TargetSelectorIpcHub();
        using var provider = new TargetSelectorIpcProvider(hub.Plugins, config);

        // 非法持久化枚举值读取时归一为 Nearest(0)。
        Assert.False(hub.GetEnabled());
        Assert.Equal((int)TargetSelectorPriority.Nearest, hub.GetPriority());

        // 幂等写 false 不落盘。
        hub.SetEnabled(false);
        Assert.Equal(0, hub.SaveCalls);

        // 切换开关写盘，重复同值不写盘。
        hub.SetEnabled(true);
        Assert.True(hub.GetEnabled());
        Assert.True(config.TargetSelector.Enabled);
        Assert.Equal(1, hub.SaveCalls);
        hub.SetEnabled(true);
        Assert.Equal(1, hub.SaveCalls);

        // 0..4 全枚举读写验证。
        foreach (var expected in Enum.GetValues<TargetSelectorPriority>())
        {
            Assert.True(hub.SetPriority((int)expected));
            Assert.Equal((int)expected, hub.GetPriority());
            Assert.Equal(expected, config.TargetSelector.Priority);
        }

        var savesAfterValid = hub.SaveCalls;
        // 同值幂等不重复落盘。
        Assert.True(hub.SetPriority((int)TargetSelectorPriority.LowestCurrentHp));
        Assert.Equal(savesAfterValid, hub.SaveCalls);

        // 越界值返回 false，且不改动配置、不落盘。
        Assert.False(hub.SetPriority(-1));
        Assert.False(hub.SetPriority(5));
        Assert.False(hub.SetPriority(99));
        Assert.Equal((int)TargetSelectorPriority.LowestCurrentHp, hub.GetPriority());
        Assert.Equal(savesAfterValid, hub.SaveCalls);
    }

    [Fact]
    public void ConfigJsonIpcSupportsRoundTripPartialPatchCaseInsensitiveKeysAndAtomicValidation()
    {
        var config = new Configuration
        {
            TargetSelector = new TargetSelectorSettings()
        };
        var hub = new TargetSelectorIpcHub();
        using var provider = new TargetSelectorIpcProvider(hub.Plugins, config);

        // 初始 9 字段往返回传应成功且不触发落盘。
        var initialJson = hub.GetConfig();
        using (var doc = JsonDocument.Parse(initialJson))
        {
            Assert.Equal(9, doc.RootElement.EnumerateObject().Count());
            Assert.False(doc.RootElement.GetProperty("enabled").GetBoolean());
            Assert.Equal(0, doc.RootElement.GetProperty("priority").GetInt32());
        }
        Assert.True(hub.SetConfig(initialJson));
        Assert.Equal(0, hub.SaveCalls);

        // 空对象幂等返回 true 且不落盘。
        Assert.True(hub.SetConfig("{}"));
        Assert.Equal(0, hub.SaveCalls);

        // 支持 camelCase / PascalCase 局部更新与多种 priority 格式。
        Assert.True(hub.SetConfig("""{"enabled":true,"KeepCurrentTarget":true,"priority":"highest_max_hp"}"""));
        Assert.Equal(1, hub.SaveCalls);
        Assert.True(config.TargetSelector.Enabled);
        Assert.True(config.TargetSelector.KeepCurrentTarget);
        Assert.Equal(TargetSelectorPriority.HighestMaxHp, config.TargetSelector.Priority);

        Assert.True(hub.SetConfig("""{"priority":"near"}"""));
        Assert.Equal(TargetSelectorPriority.Nearest, config.TargetSelector.Priority);
        Assert.True(hub.SetConfig("""{"priority":"LowestCurrentHp"}"""));
        Assert.Equal(TargetSelectorPriority.LowestCurrentHp, config.TargetSelector.Priority);
        Assert.True(hub.SetConfig("""{"priority":2}"""));
        Assert.Equal(TargetSelectorPriority.LowestMaxHp, config.TargetSelector.Priority);

        // 覆盖其余全部布尔配置字段并确认 GetConfig 往返一致。
        var fullPatch = """
            {
              "enabled": true,
              "disableOnDeath": true,
              "prioritizeAttackMarkers": true,
              "excludeIgnoreMarkedTargets": true,
              "excludeTrainingDummies": true,
              "allowUnengagedInDeepDungeon": true,
              "keepCurrentTarget": true,
              "attackEnemiesWhileTargetingAlly": true,
              "priority": 3
            }
            """;
        Assert.True(hub.SetConfig(fullPatch));
        var savesBeforeInvalid = hub.SaveCalls;
        using (var doc = JsonDocument.Parse(hub.GetConfig()))
        {
            Assert.True(doc.RootElement.GetProperty("enabled").GetBoolean());
            Assert.True(doc.RootElement.GetProperty("disableOnDeath").GetBoolean());
            Assert.True(doc.RootElement.GetProperty("prioritizeAttackMarkers").GetBoolean());
            Assert.True(doc.RootElement.GetProperty("excludeIgnoreMarkedTargets").GetBoolean());
            Assert.True(doc.RootElement.GetProperty("excludeTrainingDummies").GetBoolean());
            Assert.True(doc.RootElement.GetProperty("allowUnengagedInDeepDungeon").GetBoolean());
            Assert.True(doc.RootElement.GetProperty("keepCurrentTarget").GetBoolean());
            Assert.True(doc.RootElement.GetProperty("attackEnemiesWhileTargetingAlly").GetBoolean());
            Assert.Equal(3, doc.RootElement.GetProperty("priority").GetInt32());
        }

        // 各类非法输入必须原子拒绝：不改动任何字段、不落盘。
        string?[] invalidInputs =
        [
            null,
            "",
            "   ",
            "{invalid",
            "[]",
            "\"text\"",
            "true",
            """{"enabled":"true"}""",
            """{"priority":9}""",
            """{"priority":"unknown_mode"}""",
            """{"priority":true}""",
            """{"enabled":false,"unknownField":true}""",
            """{"disableOnDeath":false,"priority":99}""",
        ];
        foreach (var invalid in invalidInputs)
        {
            Assert.False(hub.SetConfig(invalid!));
        }

        Assert.Equal(savesBeforeInvalid, hub.SaveCalls);
        Assert.True(config.TargetSelector.Enabled);
        Assert.True(config.TargetSelector.DisableOnDeath);
        Assert.Equal(TargetSelectorPriority.HighestCurrentHp, config.TargetSelector.Priority);
    }

    [Fact]
    public void StateJsonIpcReportsRuntimeStateAndInvalidatesEvaluationThrottle()
    {
        var config = new Configuration
        {
            TargetSelector = new TargetSelectorSettings
            {
                Enabled = true,
                Priority = TargetSelectorPriority.HighestMaxHp,
                KeepCurrentTarget = false,
            }
        };
        var setCalls = new List<ulong>();
        var currentTarget = 0UL;
        var targetApi = DispatchProxyStub.Create<IMemApiTarget>((method, args) => method.Name switch
        {
            nameof(IMemApiTarget.TrySetHostileTarget) or nameof(IMemApiTarget.TrySetMechanicTarget) =>
                RecordTarget(setCalls, ref currentTarget, args?[0] is ulong id ? id : 0UL),
            nameof(IMemApiTarget.CanAttackUnflaggedBattleNpc) => false,
            _ => DispatchProxyStub.Default(method.ReturnType),
        });
        var selector = new TargetSelectorService(config, targetApi, []);
        var hub = new TargetSelectorIpcHub();
        var provider = new TargetSelectorIpcProvider(hub.Plugins, config, selector);

        // 尚未评估帧时 activeScene 为 None。
        using (var doc = JsonDocument.Parse(hub.GetState()))
        {
            Assert.Equal("None", doc.RootElement.GetProperty("activeScene").GetString());
            Assert.True(doc.RootElement.GetProperty("enabled").GetBoolean());
            Assert.True(doc.RootElement.GetProperty("isActive").GetBoolean());
            Assert.False(doc.RootElement.GetProperty("isSuspended").GetBoolean());
            Assert.Equal((int)TargetSelectorPriority.HighestMaxHp, doc.RootElement.GetProperty("priority").GetInt32());
            Assert.Equal("HighestMaxHp", doc.RootElement.GetProperty("priorityName").GetString());
            Assert.Equal("Default", doc.RootElement.GetProperty("timelinePriorityOverride").GetString());
            Assert.Equal(9, doc.RootElement.GetProperty("config").EnumerateObject().Count());
        }

        // 先锁定 KeepCurrentTarget 并选中血量更高的远目标 EnemyB（1000 HP，10m）。
        var enemyA = Hostile(EnemyAId, new Vector3(3f, 0f, 0f), hp: 500_000, maxHp: 500_000);
        var enemyB = Hostile(EnemyBId, new Vector3(10f, 0f, 0f), hp: 900_000, maxHp: 900_000);
        var frame1 = BuildFrame(1_000, currentTargetId: 0, [enemyA, enemyB], [EnemyAId, EnemyBId]);
        Assert.True(selector.TrySelectTarget(in frame1, out var selected1));
        Assert.Equal(EnemyBId, selected1);

        selector.SetTimelineAutoTargetSuspended(true, phaseBound: true);
        selector.SetExternalSuspendAutoTarget(true);
        selector.SetTimelinePriorityOverride(TimelineTargetPriority.LowestCurrentHp, phaseBound: true);
        using (var doc = JsonDocument.Parse(hub.GetState()))
        {
            Assert.Equal("Fixed", doc.RootElement.GetProperty("activeScene").GetString());
            Assert.Equal(EnemyBId, doc.RootElement.GetProperty("automaticTargetObjectId").GetUInt64());
            Assert.Equal(0UL, doc.RootElement.GetProperty("virtualAttackTargetObjectId").GetUInt64());
            Assert.False(doc.RootElement.GetProperty("lastSelectionIsVirtualTarget").GetBoolean());
            Assert.True(doc.RootElement.GetProperty("isTimelineSuspended").GetBoolean());
            Assert.True(doc.RootElement.GetProperty("isExternalSuspended").GetBoolean());
            Assert.True(doc.RootElement.GetProperty("isSuspended").GetBoolean());
            Assert.False(doc.RootElement.GetProperty("isActive").GetBoolean());
            Assert.Equal("LowestCurrentHp", doc.RootElement.GetProperty("timelinePriorityOverride").GetString());
        }

        // 恢复挂起并验证节流失效：在 150ms 节流窗内经 IPC 改写优先级为 Nearest，下一帧立刻切到更近的 EnemyA。
        selector.SetTimelineAutoTargetSuspended(false, phaseBound: true);
        selector.SetExternalSuspendAutoTarget(false);
        selector.SetTimelinePriorityOverride(TimelineTargetPriority.Default, phaseBound: true);
        var frame2 = BuildFrame(1_020, currentTargetId: EnemyBId, [enemyA, enemyB], [EnemyAId, EnemyBId]);
        Assert.False(selector.TrySelectTarget(in frame2, out _));

        Assert.True(hub.SetPriority((int)TargetSelectorPriority.Nearest));
        var frame3 = BuildFrame(1_040, currentTargetId: EnemyBId, [enemyA, enemyB], [EnemyAId, EnemyBId]);
        Assert.True(selector.TrySelectTarget(in frame3, out var selected3));
        Assert.Equal(EnemyAId, selected3);

        // 切换为友方硬目标并开启 AttackEnemiesWhileTargetingAlly，验证虚拟攻击目标字段。
        Assert.True(hub.SetConfig("""{"attackEnemiesWhileTargetingAlly":true}"""));
        var tank = PartyMember(TankId);
        var frame4 = BuildFrame(1_200, currentTargetId: TankId, [tank, enemyA, enemyB], [EnemyAId, EnemyBId]);
        Assert.True(selector.TrySelectTarget(in frame4, out var virtualSelected));
        Assert.Equal(EnemyAId, virtualSelected);
        using (var doc = JsonDocument.Parse(hub.GetState()))
        {
            Assert.Equal(EnemyAId, doc.RootElement.GetProperty("virtualAttackTargetObjectId").GetUInt64());
            Assert.True(doc.RootElement.GetProperty("lastSelectionIsVirtualTarget").GetBoolean());
        }

        // Dispose 后全部 7 个通道按注册类型注销，且直接调用回调引用返回安全默认值。
        var rawGetEnabled = hub.RawGetEnabled!;
        var rawSetEnabled = hub.RawSetEnabled!;
        var rawGetPriority = hub.RawGetPriority!;
        var rawSetPriority = hub.RawSetPriority!;
        var rawGetConfig = hub.RawGetConfig!;
        var rawSetConfig = hub.RawSetConfig!;
        var rawGetState = hub.RawGetState!;
        var savesBeforeDispose = hub.SaveCalls;

        provider.Dispose();
        Assert.Equal(7, hub.UnregisteredChannels.Count);
        Assert.Equal(
            [
                TargetSelectorIpcProvider.GetEnabledChannel,
                TargetSelectorIpcProvider.SetEnabledChannel,
                TargetSelectorIpcProvider.GetPriorityChannel,
                TargetSelectorIpcProvider.SetPriorityChannel,
                TargetSelectorIpcProvider.GetConfigChannel,
                TargetSelectorIpcProvider.SetConfigChannel,
                TargetSelectorIpcProvider.GetStateChannel,
            ],
            hub.UnregisteredChannels);
        Assert.False(rawGetEnabled());
        rawSetEnabled(false);
        Assert.Equal(0, rawGetPriority());
        Assert.False(rawSetPriority(1));
        Assert.Equal("{}", rawGetConfig());
        Assert.False(rawSetConfig("""{"enabled":false}"""));
        Assert.Equal("{}", rawGetState());
        Assert.Equal(savesBeforeDispose, hub.SaveCalls);
        Assert.True(config.TargetSelector.Enabled);
    }

    private static bool RecordTarget(List<ulong> calls, ref ulong current, ulong id)
    {
        calls.Add(id);
        current = id;
        return true;
    }

    private static CombatFrame BuildFrame(
        long sampledAtMs,
        ulong? currentTargetId,
        EntitySnapshot[] entities,
        ulong[] enemyIds)
    {
        var enemyList = new EnemyListEntry[enemyIds.Length];
        for (var i = 0; i < enemyIds.Length; i++)
            enemyList[i] = new EnemyListEntry(enemyIds[i], 100);

        return default(CombatFrame) with
        {
            Header = new CombatFrameHeader(sampledAtMs, DutyTerritoryId, 1),
            Player = new PlayerSnapshot(
                PlayerId, JobId.WhiteMage, 100, Vector3.Zero, 0f, 100_000, 100_000, 10_000, 10_000,
                IsMoving: false, IsCasting: false, CastActionId: null, CastRemainingMs: null,
                IsDead: false, InCombat: true, CurrentTargetObjectId: currentTargetId)
            {
                HitboxRadiusYalms = 0.5f,
            },
            CurrentTarget = new CurrentTargetSnapshot(currentTargetId),
            Encounter = new EncounterSnapshot(true, sampledAtMs, null, DutyTerritoryId, 1, DutyState.InProgress, 1, false, false, false, null),
            EnemyList = new EnemyListSnapshot(Availability.Available, enemyList),
            Party = new PartyMemberSnapshot[]
            {
                new(1, PlayerId, JobId.WhiteMage, 100, 100_000, 100_000, 10_000, 10_000, IsDead: false),
                new(2, TankId, JobId.Paladin, 100, 150_000, 150_000, 10_000, 10_000, IsDead: false),
            },
            Entities = entities,
        };
    }

    private static EntitySnapshot PartyMember(ulong objectId) =>
        new(
            objectId, 0, CombatEntityCategory.PartyMember, new Vector3(2f, 0f, 0f), 0.5f, 0f,
            false, false, null, null, IsTargetable: true, IsHostile: false, IsDead: false, InCombat: true,
            100_000, 100_000, 0, 0, null)
        {
            IsPlayerCharacter = true,
        };

    private static EntitySnapshot Hostile(ulong objectId, Vector3 pos, uint hp, uint maxHp) =>
        new(
            objectId, EnemyDataId, CombatEntityCategory.Hostile, pos, 1f, 0f,
            false, false, null, null, IsTargetable: true, IsHostile: true, IsDead: false, InCombat: true,
            hp, maxHp, 0, 0, null);

    private sealed class TargetSelectorIpcHub
    {
        public Func<bool>? RawGetEnabled { get; private set; }
        public Action<bool>? RawSetEnabled { get; private set; }
        public Func<int>? RawGetPriority { get; private set; }
        public Func<int, bool>? RawSetPriority { get; private set; }
        public Func<string>? RawGetConfig { get; private set; }
        public Func<string, bool>? RawSetConfig { get; private set; }
        public Func<string>? RawGetState { get; private set; }
        public int SaveCalls { get; private set; }
        public List<string> UnregisteredChannels { get; } = [];
        public IDalamudPluginInterface Plugins { get; }

        public TargetSelectorIpcHub()
        {
            var getEnabled = FuncProvider<bool>(TargetSelectorIpcProvider.GetEnabledChannel, f => RawGetEnabled = f);
            var setEnabled = ActionProvider<bool>(TargetSelectorIpcProvider.SetEnabledChannel, a => RawSetEnabled = a);
            var getPriority = FuncProvider<int>(TargetSelectorIpcProvider.GetPriorityChannel, f => RawGetPriority = f);
            var setPriority = Func1Provider<int, bool>(TargetSelectorIpcProvider.SetPriorityChannel, f => RawSetPriority = f);
            var getConfig = FuncProvider<string>(TargetSelectorIpcProvider.GetConfigChannel, f => RawGetConfig = f);
            var setConfig = Func1Provider<string, bool>(TargetSelectorIpcProvider.SetConfigChannel, f => RawSetConfig = f);
            var getState = FuncProvider<string>(TargetSelectorIpcProvider.GetStateChannel, f => RawGetState = f);

            Plugins = DispatchProxyStub.Create<IDalamudPluginInterface>((method, args) => method.Name switch
            {
                "GetPluginConfigDirectory" => Path.GetTempPath(),
                "SavePluginConfig" => RecordSave(),
                "GetIpcProvider" => args?[0] switch
                {
                    TargetSelectorIpcProvider.GetEnabledChannel => getEnabled,
                    TargetSelectorIpcProvider.SetEnabledChannel => setEnabled,
                    TargetSelectorIpcProvider.GetPriorityChannel => getPriority,
                    TargetSelectorIpcProvider.SetPriorityChannel => setPriority,
                    TargetSelectorIpcProvider.GetConfigChannel => getConfig,
                    TargetSelectorIpcProvider.SetConfigChannel => setConfig,
                    TargetSelectorIpcProvider.GetStateChannel => getState,
                    _ => throw new NotImplementedException(),
                },
                _ => DispatchProxyStub.Default(method.ReturnType),
            });
        }

        private object? RecordSave()
        {
            SaveCalls++;
            return null;
        }

        private ICallGateProvider<TRet> FuncProvider<TRet>(string channel, Action<Func<TRet>> register) =>
            DispatchProxyStub.Create<ICallGateProvider<TRet>>((method, args) =>
            {
                switch (method.Name)
                {
                    case "RegisterFunc":
                        register((Func<TRet>)args![0]!);
                        return true;
                    case "UnregisterFunc":
                        UnregisteredChannels.Add(channel);
                        return null;
                    default:
                        return DispatchProxyStub.Default(method.ReturnType);
                }
            });

        private ICallGateProvider<T1, TRet> Func1Provider<T1, TRet>(string channel, Action<Func<T1, TRet>> register) =>
            DispatchProxyStub.Create<ICallGateProvider<T1, TRet>>((method, args) =>
            {
                switch (method.Name)
                {
                    case "RegisterFunc":
                        register((Func<T1, TRet>)args![0]!);
                        return true;
                    case "UnregisterFunc":
                        UnregisteredChannels.Add(channel);
                        return null;
                    default:
                        return DispatchProxyStub.Default(method.ReturnType);
                }
            });

        private ICallGateProvider<T1, object?> ActionProvider<T1>(string channel, Action<Action<T1>> register) =>
            DispatchProxyStub.Create<ICallGateProvider<T1, object?>>((method, args) =>
            {
                switch (method.Name)
                {
                    case "RegisterAction":
                        register((Action<T1>)args![0]!);
                        return true;
                    case "UnregisterAction":
                        UnregisteredChannels.Add(channel);
                        return null;
                    default:
                        return DispatchProxyStub.Default(method.ReturnType);
                }
            });

        public bool GetEnabled() => RawGetEnabled!.Invoke();
        public void SetEnabled(bool enabled) => RawSetEnabled!.Invoke(enabled);
        public int GetPriority() => RawGetPriority!.Invoke();
        public bool SetPriority(int priority) => RawSetPriority!.Invoke(priority);
        public string GetConfig() => RawGetConfig!.Invoke();
        public bool SetConfig(string json) => RawSetConfig!.Invoke(json);
        public string GetState() => RawGetState!.Invoke();
    }
}
