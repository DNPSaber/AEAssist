using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework.Di;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Dalamud.Plugin;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

// 禁用 PVP：PVP 地图中自动停止战斗循环，PVP 中手动点运行也会被再次停止，离开 PVP 后保持停止。
public sealed class PvpDisableTests
{
    [Fact]
    public void DisablingInPvpStopsTheLoopAndItStaysStoppedAfterLeavingPvp()
    {
        using var harness = new Harness(disableInPvp: true);
        Assert.Equal(CombatControlState.Running, StateOf(harness.Routine));

        harness.World.SetEncounter(harness.World.Encounter with { IsPvp = true });
        harness.Step();

        Assert.True(harness.Routine.IsPvpArea);
        Assert.Equal(CombatControlState.Stopped, StateOf(harness.Routine));

        // PVP 中手动点「运行」也会在下一帧被重新停止。
        RotationPanel.ApplyControlState(harness.Routine, CombatControlState.Running);
        Assert.Equal(CombatControlState.Running, StateOf(harness.Routine));
        harness.Step();
        Assert.Equal(CombatControlState.Stopped, StateOf(harness.Routine));

        // 离开 PVP 后保持停止，需手动重新运行。
        harness.World.SetEncounter(harness.World.Encounter with { IsPvp = false });
        harness.Step();
        Assert.Equal(CombatControlState.Stopped, StateOf(harness.Routine));

        RotationPanel.ApplyControlState(harness.Routine, CombatControlState.Running);
        harness.Step();
        Assert.Equal(CombatControlState.Running, StateOf(harness.Routine));
    }

    [Fact]
    public void TurningTheOptionOffKeepsTheLoopRunningInPvp()
    {
        using var harness = new Harness(disableInPvp: false);
        harness.World.SetEncounter(harness.World.Encounter with { IsPvp = true });
        harness.Step();

        Assert.True(harness.Routine.IsPvpArea);
        Assert.Equal(CombatControlState.Running, StateOf(harness.Routine));
    }

    private static CombatControlState StateOf(ICombatRoutineService routine)
        => SegmentedStateBar.MapState(routine.IsEnabled, routine.IsPaused, routine.IsStopped);

    private sealed class Harness : IDisposable
    {
        private readonly MockDalamudHost _host;
        private readonly ServiceProvider _provider;
        private readonly CombatRoutineHotkeys _hotkeys;
        private readonly TimelineInterpreter _timeline;
        private readonly IBindingDispatcher _dispatcher;

        public SimulatedCombatWorld World { get; } = new();
        public CombatRoutineService Routine { get; }

        public Harness(bool disableInPvp)
        {
            _host = new MockDalamudHost(World);
            var services = new ServiceCollection();
            services.AddSingleton<IDalamudHost>(_host);
            ServiceRegistrar.Register(services);
            SimulatorEnvironment.Apply(services, World);
            services.AddSingleton(new Configuration
            {
                Probe = new ProbeSettings { Enabled = false },
                CombatRoutine = new CombatRoutineSettings { IsEnabled = true },
                DisableInPvp = disableInPvp,
            });
            _provider = services.BuildServiceProvider();
            Routine = _provider.GetRequiredService<CombatRoutineService>();
            _hotkeys = _provider.GetRequiredService<CombatRoutineHotkeys>();
            _timeline = _provider.GetRequiredService<TimelineInterpreter>();
            _dispatcher = _provider.GetRequiredService<IBindingDispatcher>();
        }

        public void Step()
        {
            World.Advance(100);
            Routine.ProcessFrame(_hotkeys, _timeline, _dispatcher);
        }

        public void Dispose()
        {
            _provider.Dispose();
            _host.Dispose();
        }
    }
}
