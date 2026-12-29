using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

public sealed class AlaMhigoMindJackTests : IDisposable
{
    private const ulong Player = 1001;
    private const ulong Boss = 2001;
    private const ulong Body = 3001;
    private const float HostOffset = 1087.357f;
    private static readonly StatusSnapshot Spirit = new(Player, 779u, Boss, null, null);
    private static readonly StatusSnapshot Restraint = new(Player, 1055u, Body, 0L, 0);
    private static readonly EntitySnapshot[] Actors =
    [
        new(Boss, 7078u, CombatEntityCategory.Hostile, new Vector3(250f, 106.447f, -70f), 2.1f, 0f,
            false, false, null, null, true, true, false, true, 100_000u, 100_000u, 0u, 0u, Player),
        new(Body, 7087u, CombatEntityCategory.Friendly, new Vector3(253f, 106.447f, -73f), 0.5f, 0f,
            false, false, null, null, false, false, false, false, 1u, 1u, 0u, 0u, null)
    ];

    private readonly EncounterScriptLoadResult _loaded;
    private readonly MultiBossEncounterScript _script;
    private readonly EncounterWorldTracker _tracker = new();
    private readonly EncounterMechanicSink _sink = new();

    public AlaMhigoMindJackTests()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "AEAssist4.sln")))
            root = root.Parent;
        Assert.NotNull(root);
        var path = Path.Combine(root.FullName, "data", "packs", "_official", "duties", "d06ala_mhigo", "scripts", "D06alaMhigoEncounterScript.cs");
        var cache = Path.Combine(AppContext.BaseDirectory, "script-cache", nameof(AlaMhigoMindJackTests));
        _loaded = new EncounterScriptCompiler().CompileFromFile(path, cache);
        Assert.True(_loaded.Succeeded, _loaded.ErrorSummary);
        _script = Assert.IsAssignableFrom<MultiBossEncounterScript>(_loaded.Script);
        Tick(0);
    }

    public void Dispose() => _loaded.Dispose();

    [Fact]
    public void ReturnKeepsBodyGoalUntilSourceBreakAndHoldsForTheFullRestraint()
    {
        Tick(29_974, events: [new(CombatEventKind.Tether, Body, 45u, 29_974, 1, 1, TargetObjectId: Player)]);
        Tick(29_989, [Spirit]);
        Tick(57_787, [Spirit]);
        Assert.True(_sink.HasGoal && _sink.GoalIsMandatory);
        Assert.Equal(new Vector2(253f, -73f), _sink.Goal.TargetPosition);
        Assert.True(_sink.GoalDeadlineSec > HostOffset + 57.787f);
        Assert.False(_sink.StillnessWindow.IsActive);

        Tick(58_132, [Spirit], [new(CombatEventKind.TetherBroken, Body, 0u, 58_132, 1, 2)]);
        AssertReturnHold(58_132);
        // An extra update can run before the restraint reaches the status snapshot.
        Tick(58_140, [Spirit]);
        AssertReturnHold(58_140);
        Tick(58_147, [Restraint],
        [
            new(CombatEventKind.StatusApplied, Body, 1055u, 58_147, 1, 3, TargetObjectId: Player),
            new(CombatEventKind.StatusRemoved, Boss, 779u, 58_147, 1, 4, TargetObjectId: Player)
        ]);
        AssertReturnHold(58_147);
        Tick(58_935, [Restraint]);
        AssertReturnHold(58_935);
        Tick(59_533, [Restraint]);
        AssertReturnHold(59_533);
        Tick(59_577, events: [new(CombatEventKind.StatusRemoved, Body, 1055u, 59_577, 1, 5, TargetObjectId: Player)]);
        Assert.False(_sink.HasGoal);
        Assert.False(_sink.StillnessWindow.IsActive);
        Assert.False(GuardAt(59_577).MovementProhibited);
    }

    [Fact]
    public void LostTetherBreakFallsBackToLocalStatusAndIgnoresOtherPlayers()
    {
        Tick(1_000, [Spirit], [new(CombatEventKind.Tether, Body, 45u, 1_000, 1, 1, TargetObjectId: Player)]);
        Tick(2_000, [Spirit, new StatusSnapshot(1002, 1055u, 3002, null, null)],
            [new(CombatEventKind.TetherBroken, 3002, 0u, 2_000, 1, 2)]);
        Assert.True(_sink.HasGoal);
        Assert.False(_sink.StillnessWindow.IsActive);
        Tick(3_000, [Restraint]);
        AssertReturnHold(3_000);
        Tick(4_500);
        Assert.False(_sink.HasGoal);
        Assert.False(_sink.StillnessWindow.IsActive);
    }

    [Fact]
    public void LostSpiritAloneReleasesTheGoalWithoutLeavingAStopBehind()
    {
        Tick(1_000, [Spirit], [new(CombatEventKind.Tether, Body, 45u, 1_000, 1, 1, TargetObjectId: Player)]);
        Assert.True(_sink.HasGoal);
        Assert.False(GuardAt(1_000).MovementProhibited);
        Tick(27_000, events: [new(CombatEventKind.StatusRemoved, Boss, 779u, 27_000, 1, 2, TargetObjectId: Player)]);
        AssertReturnHold(27_000);
        Tick(27_015);
        Assert.False(_sink.HasGoal);
        Assert.False(GuardAt(27_015).MovementProhibited);
    }

    [Fact]
    public void OrphanedTetherAndResetCannotRestoreAnOldBodyGoal()
    {
        Tick(1_000, events: [new(CombatEventKind.Tether, Body, 45u, 1_000, 1, 1, TargetObjectId: Player)]);
        Assert.True(_sink.HasGoal);
        Tick(40_000);
        Assert.False(_sink.HasGoal);
        Tick(41_000, [Spirit], [new(CombatEventKind.Tether, Body, 45u, 41_000, 1, 2, TargetObjectId: Player)]);
        Assert.True(_sink.HasGoal);
        _script.ResetRun();
        _tracker.Reset();
        Tick(42_000, [Spirit]);
        Assert.False(_sink.HasGoal);
        Assert.False(_sink.StillnessWindow.IsActive);
    }

    private void AssertReturnHold(long ms)
    {
        Assert.False(_sink.HasGoal);
        Assert.Equal(WorldSpecialMode.NoMovement, _sink.StillnessWindow.Mode);
        var guard = GuardAt(ms);
        Assert.True(guard.StillnessEnforced);
        Assert.True(guard.MovementProhibited);
        Assert.True(guard.SprintBlockedBySpecialMode);
    }

    private GuardGateOutput GuardAt(long ms) => StopAndGuardGateSystem.Evaluate(
        _sink.StillnessWindow, _sink.ImminentSpecialMode, _sink.SuppressActions, default,
        HostOffset + ms * 0.001f, LatencyBudgetModel.Default, null);

    private void Tick(long ms, StatusSnapshot[]? statuses = null, CombatEvent[]? events = null)
    {
        var frame = new CombatFrame
        {
            Header = new CombatFrameHeader(ms, 1146u, 1UL),
            Player = new PlayerSnapshot(Player, JobId.BlackMage, 100, new Vector3(260f, 106.447f, -80f), 0f,
                14_301u, 14_301u, 10_000u, 10_000u, InCombat: true, IsDead: false),
            Entities = Actors,
            Statuses = statuses ?? [],
            Events = new CombatEventBatch(Math.Max(0L, ms - 15), ms, new EventLoss(EventLossKind.Complete, null), events ?? [])
        };
        var module = _script.SyncActiveBoss(in frame);
        var world = _tracker.ProcessFrame(in frame, module);
        _sink.BeginFrame(HostOffset + world.NowSec);
        _sink.SetEncounterTimeOffset(HostOffset);
        _script.Update(in world);
        _script.Emit(in world, _sink);
    }
}
