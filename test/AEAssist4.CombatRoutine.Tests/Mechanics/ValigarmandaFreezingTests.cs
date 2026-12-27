using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

public sealed class ValigarmandaFreezingTests : IDisposable
{
    private readonly TemporaryDirectory _cache = new();
    private readonly EncounterScriptLoadResult _script;
    private readonly EncounterModule _module;
    private readonly EncounterRunState _state = new();
    private readonly EncounterMechanicSink _sink = new();
    private readonly EncounterActor _me = new() { EntityId = 1, IsPlayer = true, PositionYalms = new Vector3(100.55f, 0f, 87.62f) };
    private readonly EncounterActor _ally = new() { EntityId = 2, IsPlayer = true };
    private readonly EncounterActor _boss = new() { EntityId = 3, DataId = 16661u, IsHostile = true };
    private readonly ActorStatusEvent _cold = new() { StatusId = 3523u, RemainingSec = 1.988f, SourceEntityId = 3 };
    private readonly ActorStatusEvent _frozen = new() { StatusId = 4150u, RemainingSec = 11.987f, SourceEntityId = 3 };

    public ValigarmandaFreezingTests()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "AEAssist4.sln")))
            root = root.Parent;
        Assert.NotNull(root);
        var file = Path.Combine(root.FullName, "data", "packs", "_official", "duties", "scripts", "t_y6fa_1195", "TY6fa1195EncounterScript.cs");
        _script = new EncounterScriptCompiler().CompileFromFiles([file], _cache.Path);
        Assert.True(_script.Succeeded, _script.ErrorSummary);
        _module = Assert.IsAssignableFrom<EncounterModule>(_script.Script);
    }

    public void Dispose()
    {
        _script.Dispose();
        _cache.Dispose();
    }

    private bool MustMove(float t, params EncounterStatus[] statuses)
    {
        var world = new EncounterWorldView
        {
            NowSec = t, Player = _me, PlayerSlot = 0, Party = new[] { _me, _ally },
            Actors = new[] { _boss, _me, _ally }, PrimaryBoss = _boss, HasPrimaryBoss = true,
            Statuses = statuses, RunState = _state, Arena = _module.CurrentBounds
        };
        _module.Update(in world);
        _sink.BeginFrame(t);
        _module.Emit(in world, _sink);
        return _sink.ImminentSpecialMode == WorldSpecialMode.Freezing;
    }

    private void StartCast()
    {
        Assert.False(MustMove(217.055f));
        var cast = new ActorCastInfo { ActionId = 36177u, StartSec = 217.055f, EndSec = 222.843f };
        _module.DispatchCastStarted(in _boss, in cast, 217.055f);
        Assert.True(MustMove(218f));
        _module.DispatchEventCast(in _boss, in cast, 222.008f);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void LocalCold_CoversTheEndOfTheCastAndStopsOnResolution(bool frozen)
    {
        StartCast();
        _module.DispatchStatusGain(in _me, in _cold, 222.995f);
        Assert.True(MustMove(223.901f));
        Assert.True(MustMove(223.947f));
        Assert.True(MustMove(224.407f));
        Assert.True(MustMove(224.783f));
        Assert.False(_sink.HasGoal);
        if (frozen)
            _module.DispatchStatusGain(in _me, in _frozen, 224.786f);
        else
            _module.DispatchStatusLose(in _me, in _cold, 224.786f);
        Assert.False(MustMove(224.787f));
    }

    [Fact]
    public void OtherPlayers_CannotShortenOrExtendOurMovement()
    {
        StartCast();
        _module.DispatchStatusLose(in _ally, in _cold, 222.5f);
        Assert.True(MustMove(222.6f));
        _module.DispatchStatusGain(in _ally, in _frozen, 222.8f);
        Assert.True(MustMove(222.9f));
        _module.DispatchStatusGain(in _ally, in _cold, 222.995f);
        Assert.False(MustMove(223.947f));
        _module.DispatchStatusGain(in _me, in _cold, 224f);
        _module.DispatchStatusLose(in _ally, in _cold, 224.2f);
        _module.DispatchStatusGain(in _ally, in _frozen, 224.3f);
        Assert.True(MustMove(224.4f));
        Assert.False(MustMove(226.2f));
    }

    [Fact]
    public void Snapshot_RecoversMissedGainButCannotRearmAfterLoss()
    {
        var cold = new EncounterStatus { TargetEntityId = 1, StatusId = 3523u, RemainingSec = 1.988f };
        Assert.True(MustMove(222.995f, cold));
        _module.DispatchStatusLose(in _me, in _cold, 224.786f);
        Assert.False(MustMove(224.787f, cold));
        Assert.False(MustMove(225.2f, cold with { TargetEntityId = 2 }));
    }

    [Fact]
    public void DelayedSnapshot_DoesNotRestartAnUnknownDuration()
    {
        StartCast();
        var gain = _cold with { RemainingSec = 0f };
        var snapshot = new EncounterStatus { TargetEntityId = _me.EntityId, StatusId = 3523u };
        _module.DispatchStatusGain(in _me, in gain, 222.995f);
        Assert.True(MustMove(223.10f));
        Assert.True(MustMove(223.40f, snapshot));
        Assert.False(MustMove(225.15f, snapshot));
    }

    [Fact]
    public void StaleSnapshotAfterAnEmptyFrame_CannotRestartMovement()
    {
        StartCast();
        _module.DispatchStatusGain(in _me, in _cold, 222.995f);
        _module.DispatchStatusLose(in _me, in _cold, 224.786f);
        Assert.False(MustMove(224.79f));
        var stale = new EncounterStatus { TargetEntityId = _me.EntityId, StatusId = 3523u, RemainingSec = 0.2f };
        Assert.False(MustMove(224.8f, stale));
        _module.DispatchCastStarted(in _boss, new ActorCastInfo { ActionId = 36177u, EndSec = 554.8f }, 549f);
        Assert.True(MustMove(555.05f, stale with { RemainingSec = 1.989f }));
        Assert.True(MustMove(556.85f));
    }

    [Fact]
    public void MissingDuration_IsBoundedAndResetClearsState()
    {
        StartCast();
        var unknown = _cold with { RemainingSec = 0f };
        _module.DispatchStatusGain(in _me, in unknown, 222.995f);
        Assert.True(MustMove(224.783f));
        Assert.False(MustMove(225.2f));
        _module.DispatchStatusGain(in _me, in _cold, 230f);
        Assert.True(MustMove(230.01f));
        _module.ResetRun();
        Assert.False(MustMove(230.1f));
    }
}
