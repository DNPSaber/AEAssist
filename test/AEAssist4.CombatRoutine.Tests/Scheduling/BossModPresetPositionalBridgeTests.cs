using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

// 校验 AE4 通过 BossModReborn 预设接口同步身位的桥接：循环期间只写当前 AI 预设的 GoToPositional 轨道，停手、关闭或卸载时清理。
public sealed class BossModPresetPositionalBridgeTests
{
    private const string Preset = "Movement Only";
    private const string Module = "BossMod.Autorotation.MiscAI.GoToPositional";

    [Fact]
    public void DisabledOrOutOfLoopDoesNotWriteToBossModReborn()
    {
        using var harness = new Harness();

        harness.Ipc.SyncPresetPositional(MeleePositionalAdvisor.Rear, loopActive: true, enabled: false, 100);
        harness.Ipc.SyncPresetPositional(MeleePositionalAdvisor.None, loopActive: false, enabled: true, 200);
        harness.Ipc.SyncPresetPositional(MeleePositionalAdvisor.Rear, loopActive: false, enabled: true, 300);

        Assert.Empty(harness.Calls);
    }

    [Fact]
    public void WritesRearFlankFrontAndAnyOnChangeWithoutSteadyStateDuplicates()
    {
        using var harness = new Harness();

        harness.Ipc.SyncPresetPositional(MeleePositionalAdvisor.Rear, loopActive: true, enabled: true, 1_000);
        harness.Ipc.SyncPresetPositional(MeleePositionalAdvisor.Rear, loopActive: true, enabled: true, 1_100);
        harness.Ipc.SyncPresetPositional(MeleePositionalAdvisor.Flank, loopActive: true, enabled: true, 1_200);
        harness.Ipc.SyncPresetPositional(MeleePositionalAdvisor.Front, loopActive: true, enabled: true, 1_300);
        harness.Ipc.SyncPresetPositional(MeleePositionalAdvisor.None, loopActive: true, enabled: true, 1_400);
        harness.Ipc.SyncPresetPositional(MeleePositionalAdvisor.None, loopActive: true, enabled: true, 1_500);

        Assert.Equal(
        [
            new Call("Add", Preset, Module, "Positional", "Rear"),
            new Call("Add", Preset, Module, "Positional", "Flank"),
            new Call("Add", Preset, Module, "Positional", "Front"),
            new Call("Add", Preset, Module, "Positional", "Any"),
        ], harness.Calls);
    }

    [Fact]
    public void FollowsActivePresetChangeAndClearsOldPreset()
    {
        using var harness = new Harness();

        harness.Ipc.SyncPresetPositional(MeleePositionalAdvisor.Rear, loopActive: true, enabled: true, 1_000);
        harness.ActivePreset = () => "AE4 Positional";
        harness.Ipc.SyncPresetPositional(MeleePositionalAdvisor.Rear, loopActive: true, enabled: true, 2_000);
        harness.Ipc.SyncPresetPositional(MeleePositionalAdvisor.Rear, loopActive: true, enabled: true, 2_100);

        Assert.Equal(
        [
            new Call("Add", Preset, Module, "Positional", "Rear"),
            new Call("Clear", Preset, Module, "Positional", null),
            new Call("Add", "AE4 Positional", Module, "Positional", "Rear"),
        ], harness.Calls);
    }

    [Fact]
    public void UnknownPositionalIsTreatedAsAnyWhileLoopRuns()
    {
        using var harness = new Harness();

        harness.Ipc.SyncPresetPositional(MeleePositionalAdvisor.Flank, loopActive: true, enabled: true, 1_000);
        harness.Ipc.SyncPresetPositional(4, loopActive: true, enabled: true, 1_100);

        Assert.Equal(new Call("Add", Preset, Module, "Positional", "Any"), harness.Calls[^1]);
    }

    [Fact]
    public void OutOfLoopDisableAndDisposeClearAppliedValue()
    {
        using var harness = new Harness();

        harness.Ipc.SyncPresetPositional(MeleePositionalAdvisor.Rear, loopActive: true, enabled: true, 1_000);
        harness.Ipc.SyncPresetPositional(MeleePositionalAdvisor.Rear, loopActive: false, enabled: true, 1_100);
        harness.Ipc.SyncPresetPositional(MeleePositionalAdvisor.Flank, loopActive: true, enabled: true, 1_200);
        harness.Ipc.Dispose();

        Assert.Equal(
        [
            new Call("Add", Preset, Module, "Positional", "Rear"),
            new Call("Clear", Preset, Module, "Positional", null),
            new Call("Add", Preset, Module, "Positional", "Flank"),
            new Call("Clear", Preset, Module, "Positional", null),
        ], harness.Calls);
    }

    [Fact]
    public void FailedAddRetriesAtNextPollIntervalAndThrowingChannelsAreIgnored()
    {
        using var harness = new Harness();
        harness.AddResult = false;

        harness.Ipc.SyncPresetPositional(MeleePositionalAdvisor.Rear, loopActive: true, enabled: true, 1_000);
        harness.Ipc.SyncPresetPositional(MeleePositionalAdvisor.Rear, loopActive: true, enabled: true, 1_500);
        Assert.Single(harness.Calls);

        harness.AddResult = true;
        harness.Ipc.SyncPresetPositional(MeleePositionalAdvisor.Rear, loopActive: true, enabled: true, 2_000);
        Assert.Equal(new Call("Add", Preset, Module, "Positional", "Rear"), harness.Calls[^1]);

        harness.ThrowFromAdd = true;
        harness.Ipc.SyncPresetPositional(MeleePositionalAdvisor.Flank, loopActive: true, enabled: true, 2_100);
        Assert.Equal(new Call("Add", Preset, Module, "Positional", "Flank"), harness.Calls[^1]);
    }

    [Fact]
    public void MissingBossModRebornDoesNotWriteUntilItLoads()
    {
        using var harness = new Harness();
        harness.Loaded = false;

        harness.Ipc.SyncPresetPositional(MeleePositionalAdvisor.Rear, loopActive: true, enabled: true, 1_000);
        Assert.Empty(harness.Calls);

        harness.Loaded = true;
        harness.NotifyPluginsChanged();
        harness.Ipc.SyncPresetPositional(MeleePositionalAdvisor.Rear, loopActive: true, enabled: true, 2_000);
        Assert.Equal(new Call("Add", Preset, Module, "Positional", "Rear"), Assert.Single(harness.Calls));
    }

    [Fact]
    public void PluginListChangeClearsAppliedValue()
    {
        using var harness = new Harness();

        harness.Ipc.SyncPresetPositional(MeleePositionalAdvisor.Rear, loopActive: true, enabled: true, 1_000);
        harness.NotifyPluginsChanged();
        harness.Ipc.SyncPresetPositional(MeleePositionalAdvisor.None, loopActive: true, enabled: true, 1_100);

        Assert.Equal(
        [
            new Call("Add", Preset, Module, "Positional", "Rear"),
            new Call("Clear", Preset, Module, "Positional", null),
            new Call("Add", Preset, Module, "Positional", "Any"),
        ], harness.Calls);
    }

    [Fact]
    public void FallsBackToAiGetPresetAndTemporarilyDisablesFollowRSRDesiredPositional()
    {
        var setCalls = new List<(string Owner, string Path, string Value)>();
        var clearCalls = new List<string>();
        var plugin = DispatchProxyStub.Create<IExposedPlugin>((method, _) => method.Name switch
        {
            "get_InternalName" => "BossModReborn",
            "get_IsLoaded" => true,
            _ => DispatchProxyStub.Default(method.ReturnType),
        });
        var plugins = DispatchProxyStub.Create<IDalamudPluginInterface>((method, args) => method.Name switch
        {
            "get_InstalledPlugins" => new[] { plugin },
            "GetIpcSubscriber" => (string)args![0]! switch
            {
                "BossMod.Presets.GetActive" => DispatchProxyStub.Create<ICallGateSubscriber<string?>>(
                    (m, _) => m.Name == "get_HasFunction" ? false : DispatchProxyStub.Default(m.ReturnType)),
                "BossMod.AI.GetPreset" => DispatchProxyStub.Create<ICallGateSubscriber<string?>>(
                    (m, _) => m.Name switch
                    {
                        "get_HasFunction" => true,
                        "InvokeFunc" => Preset,
                        _ => DispatchProxyStub.Default(m.ReturnType),
                    }),
                "BossMod.Presets.AddTransientStrategy" => DispatchProxyStub.Create<ICallGateSubscriber<string, string, string, string, bool>>(
                    (m, _) => m.Name switch
                    {
                        "get_HasFunction" => true,
                        "InvokeFunc" => true,
                        _ => DispatchProxyStub.Default(m.ReturnType),
                    }),
                "BossMod.Presets.ClearTransientStrategy" => DispatchProxyStub.Create<ICallGateSubscriber<string, string, string, bool>>(
                    (m, _) => m.Name switch
                    {
                        "get_HasFunction" => true,
                        "InvokeFunc" => true,
                        _ => DispatchProxyStub.Default(m.ReturnType),
                    }),
                "BossMod.Config.SetTemporary" => DispatchProxyStub.Create<ICallGateSubscriber<string, string, string, bool>>(
                    (m, a) => m.Name switch
                    {
                        "get_HasFunction" => true,
                        "InvokeFunc" => RecordSet(setCalls, (string)a![0]!, (string)a[1]!, (string)a[2]!),
                        _ => DispatchProxyStub.Default(m.ReturnType),
                    }),
                "BossMod.Config.ClearTemporary" => DispatchProxyStub.Create<ICallGateSubscriber<string, int>>(
                    (m, a) => m.Name switch
                    {
                        "get_HasFunction" => true,
                        "InvokeFunc" => RecordClear(clearCalls, (string)a![0]!),
                        _ => DispatchProxyStub.Default(m.ReturnType),
                    }),
                _ => throw new InvalidOperationException($"Unexpected IPC channel {args[0]}"),
            },
            _ => DispatchProxyStub.Default(method.ReturnType),
        });

        using var ipc = new BossModRebornIpc(plugins);
        ipc.SyncPresetPositional(MeleePositionalAdvisor.Rear, loopActive: true, enabled: true, 1_000);
        Assert.Equal([("AEAssist4.PositionalBridge", "ai.FollowRSRDesiredPositional", "false")], setCalls);

        ipc.SyncPresetPositional(MeleePositionalAdvisor.Flank, loopActive: true, enabled: true, 1_100);
        Assert.Single(setCalls);

        ipc.SyncPresetPositional(MeleePositionalAdvisor.Flank, loopActive: false, enabled: true, 1_200);
        Assert.Equal(["AEAssist4.PositionalBridge"], clearCalls);

        ipc.SyncPresetPositional(MeleePositionalAdvisor.Rear, loopActive: true, enabled: true, 2_000);
        ipc.Dispose();
        Assert.Equal(["AEAssist4.PositionalBridge", "AEAssist4.PositionalBridge"], clearCalls);

        static bool RecordSet(List<(string, string, string)> list, string owner, string path, string value)
        {
            list.Add((owner, path, value));
            return true;
        }

        static int RecordClear(List<string> list, string owner)
        {
            list.Add(owner);
            return 1;
        }
    }

    [Fact]
    public void RebornPrefixDrivesPositionalThroughTemporaryConfigAndClearsOnStopAndDispose()
    {
        var setCalls = new List<(string Owner, string Path, string Value)>();
        var clearCalls = new List<string>();
        var plugin = DispatchProxyStub.Create<IExposedPlugin>((method, _) => method.Name switch
        {
            "get_InternalName" => "BossModReborn",
            "get_IsLoaded" => true,
            _ => DispatchProxyStub.Default(method.ReturnType),
        });
        var plugins = DispatchProxyStub.Create<IDalamudPluginInterface>((method, args) => method.Name switch
        {
            "get_InstalledPlugins" => new[] { plugin },
            "GetIpcSubscriber" => (string)args![0]! switch
            {
                "BossModReborn.ApiVersion" => DispatchProxyStub.Create<ICallGateSubscriber<(int, int)>>((m, _) => m.Name switch
                {
                    "get_HasFunction" => true,
                    "InvokeFunc" => (1, 0),
                    _ => DispatchProxyStub.Default(m.ReturnType),
                }),
                "BossModReborn.Config.SetTemporary" => DispatchProxyStub.Create<ICallGateSubscriber<string, string, string, bool>>((m, a) => m.Name switch
                {
                    "get_HasFunction" => true,
                    "InvokeFunc" => RecordSet(setCalls, (string)a![0]!, (string)a[1]!, (string)a[2]!),
                    _ => DispatchProxyStub.Default(m.ReturnType),
                }),
                "BossModReborn.Config.ClearTemporary" => DispatchProxyStub.Create<ICallGateSubscriber<string, int>>((m, a) => m.Name switch
                {
                    "get_HasFunction" => true,
                    "InvokeFunc" => RecordClear(clearCalls, (string)a![0]!),
                    _ => DispatchProxyStub.Default(m.ReturnType),
                }),
                _ => throw new InvalidOperationException($"Unexpected IPC channel {args[0]}"),
            },
            _ => DispatchProxyStub.Default(method.ReturnType),
        });

        using var ipc = new BossModRebornIpc(plugins);
        ipc.SyncPresetPositional(MeleePositionalAdvisor.Rear, loopActive: true, enabled: true, 1_000);
        ipc.SyncPresetPositional(MeleePositionalAdvisor.Rear, loopActive: true, enabled: true, 1_100);
        ipc.SyncPresetPositional(MeleePositionalAdvisor.Flank, loopActive: true, enabled: true, 1_200);
        ipc.SyncPresetPositional(MeleePositionalAdvisor.Front, loopActive: true, enabled: true, 1_300);
        ipc.SyncPresetPositional(MeleePositionalAdvisor.None, loopActive: true, enabled: true, 1_400);
        ipc.SyncPresetPositional(MeleePositionalAdvisor.None, loopActive: true, enabled: true, 1_500);

        Assert.Equal(
        [
            ("AEAssist4.PositionalBridge", "ai.FollowRSRDesiredPositional", "false"),
            ("AEAssist4.PositionalBridge", "ai.AlwaysGoToPositional", "true"),
            ("AEAssist4.PositionalBridge", "ai.DesiredPositional", "Rear"),
            ("AEAssist4.PositionalBridge", "ai.DesiredPositional", "Flank"),
            ("AEAssist4.PositionalBridge", "ai.DesiredPositional", "Front"),
            ("AEAssist4.PositionalBridge", "ai.DesiredPositional", "Any"),
        ], setCalls);

        ipc.SyncPresetPositional(MeleePositionalAdvisor.Rear, loopActive: false, enabled: true, 1_600);
        Assert.Equal(["AEAssist4.PositionalBridge"], clearCalls);

        ipc.SyncPresetPositional(MeleePositionalAdvisor.Flank, loopActive: true, enabled: true, 2_000);
        ipc.Dispose();
        Assert.Equal(["AEAssist4.PositionalBridge", "AEAssist4.PositionalBridge"], clearCalls);

        static bool RecordSet(List<(string, string, string)> list, string owner, string path, string value)
        {
            list.Add((owner, path, value));
            return true;
        }

        static int RecordClear(List<string> list, string owner)
        {
            list.Add(owner);
            return 1;
        }
    }

    private readonly record struct Call(string Kind, string Preset, string Module, string Track, string? Value);

    private sealed class Harness : IDisposable
    {
        private IDalamudPluginInterface.ActivePluginsChangedDelegate? _activePluginsChanged;

        public Harness()
        {
            var plugin = DispatchProxyStub.Create<IExposedPlugin>((method, _) => method.Name switch
            {
                "get_InternalName" => "BossModReborn",
                "get_IsLoaded" => Loaded,
                "get_Name" => "Boss Mod Reborn",
                _ => DispatchProxyStub.Default(method.ReturnType),
            });
            var getActive = DispatchProxyStub.Create<ICallGateSubscriber<string?>>((method, _) => method.Name switch
            {
                "get_HasFunction" => true,
                "InvokeFunc" => ActivePreset(),
                _ => DispatchProxyStub.Default(method.ReturnType),
            });
            var add = DispatchProxyStub.Create<ICallGateSubscriber<string, string, string, string, bool>>((method, args) => method.Name switch
            {
                "get_HasFunction" => true,
                "InvokeFunc" => Add((string)args![0]!, (string)args[1]!, (string)args[2]!, (string)args[3]!),
                _ => DispatchProxyStub.Default(method.ReturnType),
            });
            var clear = DispatchProxyStub.Create<ICallGateSubscriber<string, string, string, bool>>((method, args) => method.Name switch
            {
                "get_HasFunction" => true,
                "InvokeFunc" => Clear((string)args![0]!, (string)args[1]!, (string)args[2]!),
                _ => DispatchProxyStub.Default(method.ReturnType),
            });
            var plugins = DispatchProxyStub.Create<IDalamudPluginInterface>((method, args) => method.Name switch
            {
                "get_InstalledPlugins" => new[] { plugin },
                "add_ActivePluginsChanged" => AddChanged((IDalamudPluginInterface.ActivePluginsChangedDelegate)args![0]!),
                "remove_ActivePluginsChanged" => RemoveChanged((IDalamudPluginInterface.ActivePluginsChangedDelegate)args![0]!),
                "GetIpcSubscriber" => args?[0] switch
                {
                    "BossMod.Presets.GetActive" => getActive,
                    "BossMod.Presets.AddTransientStrategy" => add,
                    "BossMod.Presets.ClearTransientStrategy" => clear,
                    _ => throw new InvalidOperationException($"Unexpected IPC channel {args?[0]}"),
                },
                _ => DispatchProxyStub.Default(method.ReturnType),
            });
            Ipc = new BossModRebornIpc(plugins);
        }

        public bool Loaded { get; set; } = true;
        public Func<string?> ActivePreset { get; set; } = () => Preset;
        public bool AddResult { get; set; } = true;
        public bool ThrowFromAdd { get; set; }
        public List<Call> Calls { get; } = [];
        public BossModRebornIpc Ipc { get; }

        public void NotifyPluginsChanged() => _activePluginsChanged?.Invoke(null!);

        public void Dispose() => Ipc.Dispose();

        private object? AddChanged(IDalamudPluginInterface.ActivePluginsChangedDelegate handler)
        {
            _activePluginsChanged += handler;
            return null;
        }

        private object? RemoveChanged(IDalamudPluginInterface.ActivePluginsChangedDelegate handler)
        {
            _activePluginsChanged -= handler;
            return null;
        }

        private bool Add(string preset, string module, string track, string value)
        {
            Calls.Add(new Call("Add", preset, module, track, value));
            if (ThrowFromAdd)
                throw new InvalidOperationException("Channel failure.");
            return AddResult;
        }

        private bool Clear(string preset, string module, string track)
        {
            Calls.Add(new Call("Clear", preset, module, track, null));
            return true;
        }
    }
}
