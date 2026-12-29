using System.Collections.Frozen;
using System.Numerics;
using System.Reflection;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using AEAssist4.Scripting;
using Xunit;

namespace AEAssist4.DutyDataGen.Tests;

/// <summary>
/// Regression tests for GitHub Issue #338 (d03qitana_ravel, Territory 823):
/// Verifies Boss 1 Lozatl RonkanLight pillar side detection and gate/stub filtering,
/// and Boss 2 Batsquatch Subsonics2 (15508u) raidwide hint persistence across all 11 ticks.
/// </summary>
public sealed class D03QitanaRavelIssue338RegressionTests
{
    [Fact]
    public void Lozatl_RonkanLight_EastPillarLightsRightHalfAndSolverMovesWest()
    {
        using var duty = new Duty("d03qitana_ravel");

        foreach (var eastX in new[] { 8.01f, 10f })
        {
            var m = duty.Stage(0x27AFu);
            var statue = new EncounterActor { EntityId = 500UL, DataId = 2007457u, PositionYalms = new(eastX, 5.33f, 328.78f) };
            m.DispatchActorEAnim(in statue, 0x0004, 0x0008, nowSec: 10f);

            var sink = Step(m, time: 11f, x: 5f, z: 315f);
            var haz = Assert.Single(sink.Hazards);
            Assert.Equal(15500u, haz.ActionId);
            Assert.True(MathF.Abs(haz.FacingRad - (MathF.PI * 0.5f)) < 0.01f,
                $"East pillar X={eastX} must emit +PI/2 facing right half, got {haz.FacingRad}");

            var domain = WalkableDomain.FromArena(m.CurrentBounds.ToArenaBounds());
            var res = Solve(in domain, sink.Hazards, new Vector2(5f, 315f), nowSec: 11f);
            Assert.NotEqual(SolveTier.Unavoidable, res.Tier);
            Assert.True(res.TargetPoint.X < -0.5f,
                $"Expected solver to move west (X < -0.5) for east pillar X={eastX}, got {res.TargetPoint}");

            // EventCast 15500 clears the hazard.
            m.DispatchEventCast(new EncounterActor { EntityId = 100UL }, new ActorCastInfo { ActionId = 15500u }, nowSec: 18f);
            Assert.Empty(Step(m, time: 18.2f, x: res.TargetPoint.X, z: res.TargetPoint.Y).Hazards);
        }
    }

    [Fact]
    public void Lozatl_RonkanLight_WestPillarLightsLeftHalfAndIgnoresGateAndStub()
    {
        using var duty = new Duty("d03qitana_ravel");
        var m = duty.Stage(0x27AFu);

        // Gate and unresolved stub EAnims must be ignored.
        var gate = new EncounterActor { EntityId = 501UL, DataId = 2000000u, PositionYalms = new(-3.15f, 5f, 337.80f) };
        var stub = new EncounterActor { EntityId = 502UL, DataId = 0u, PositionYalms = Vector3.Zero };
        m.DispatchActorEAnim(in gate, 0x0004, 0x0008, nowSec: 5f);
        m.DispatchActorEAnim(in stub, 0x0004, 0x0008, nowSec: 5f);
        Assert.Empty(Step(m, time: 6f, x: 0f, z: 315f).Hazards);

        // Real west pillar at (-7.22, 328.78) lights left half (-PI/2, 15725u).
        var westPillar = new EncounterActor { EntityId = 503UL, DataId = 2007457u, PositionYalms = new(-7.22f, 5.35f, 328.78f) };
        m.DispatchActorEAnim(in westPillar, 0x0004, 0x0008, nowSec: 10f);

        var sink = Step(m, time: 11f, x: -5f, z: 315f);
        var haz = Assert.Single(sink.Hazards);
        Assert.Equal(15725u, haz.ActionId);
        Assert.True(MathF.Abs(haz.FacingRad + (MathF.PI * 0.5f)) < 0.01f,
            $"West pillar must emit -PI/2 facing left half, got {haz.FacingRad}");

        var domain = WalkableDomain.FromArena(m.CurrentBounds.ToArenaBounds());
        var res = Solve(in domain, sink.Hazards, new Vector2(-5f, 315f), nowSec: 11f);
        Assert.NotEqual(SolveTier.Unavoidable, res.Tier);
        Assert.True(res.TargetPoint.X > 0.5f,
            $"Expected solver to move east (X > 0.5) for west pillar, got {res.TargetPoint}");

        // Auto-expires after _endSec + 1.5f (= 19.5f).
        Assert.Empty(Step(m, time: 20.0f, x: res.TargetPoint.X, z: res.TargetPoint.Y).Hazards);
    }

    [Fact]
    public void Batsquatch_Subsonics2_15508EmitsRaidwideHintAcrossAllElevenTicks()
    {
        using var duty = new Duty("d03qitana_ravel");
        var m = duty.Stage(0x27B0u);
        var boss = new EncounterActor { EntityId = 100UL, DataId = 0x27B0u, PositionYalms = new(61.17f, -21f, -41.15f), IsHostile = true };
        var helper = new EncounterActor { EntityId = 101UL, DataId = 9020u, PositionYalms = new(61.20f, -21f, -41.13f) };

        m.DispatchCastStarted(in boss, new ActorCastInfo { ActionId = 15507u, EndSec = 42.08f }, nowSec: 36.09f);
        var duringCast = Step(m, time: 38.0f, x: 63.56f, z: -39.18f);
        Assert.Contains(duringCast.CombatHints, h =>
            h.Kind == CombatHintKind.Raidwide && h.ActionOrStatusId == 15508u && MathF.Abs(h.TriggerAtSec - 42.08f) < 0.05f);

        m.DispatchCastFinished(in boss, new ActorCastInfo { ActionId = 15507u }, nowSec: 42.08f);

        for (var i = 0; i < 11; i++)
        {
            var tickSec = 43.3f + (i * 0.55f);
            m.DispatchEventCast(in helper, new ActorCastInfo { ActionId = 15508u }, nowSec: tickSec);
            if (i == 0 || i == 10)
            {
                var sink = Step(m, time: tickSec, x: 63.56f, z: -39.18f);
                Assert.Contains(15508u, sink.OwnedActionIds);
                Assert.Contains(sink.CombatHints, h =>
                    h.Kind == CombatHintKind.Raidwide && h.ActionOrStatusId == 15508u && h.TriggerAtSec < tickSec);
            }
        }

        // Expires after final tick (48.8f) + 2.5f = 51.3f.
        var afterExpiry = Step(m, time: 52.0f, x: 63.56f, z: -39.18f);
        Assert.DoesNotContain(afterExpiry.CombatHints, h => h.ActionOrStatusId == 15508u);
    }

    private static SolverResult Solve(in WalkableDomain domain, List<HazardSpec> specs, Vector2 playerPos, float nowSec)
    {
        var haz = new HazardPrimitive[specs.Count];
        for (var i = 0; i < specs.Count; i++)
            haz[i] = specs[i].ToPrimitive();
        var solver = new HybridAvoidanceSolver();
        var ws = new SolverWorkspace();
        var cfg = SolverConfig.Default with { SafetyMarginYalms = 0.25f, ArrivalDeadbandYalms = 0.25f };
        var player = SolverPlayerState.Standing(playerPos, 6.0f);
        return solver.Solve(ws, in domain, haz, GoalSpec.None(), in player, nowSec, in cfg);
    }

    private static RecordingSink Step(EncounterModule m, float time, float x, float z)
    {
        var player = new EncounterActor { EntityId = 1UL, PartySlot = 0, PositionYalms = new(x, 0f, z) };
        var view = new EncounterWorldView { Player = player, PlayerSlot = 0, Actors = [player], NowSec = time, Arena = m.CurrentBounds, RunState = m.RunState };
        m.Update(view);
        var sink = new RecordingSink();
        m.Emit(view, sink);
        return sink;
    }

    private sealed class Duty : IDisposable
    {
        private readonly RoslynScriptCompileResult _result;
        private readonly IEncounterScript _script;

        public Duty(string key)
        {
            var root = new DirectoryInfo(AppContext.BaseDirectory);
            while (!File.Exists(Path.Combine(root.FullName, "AEAssist4.sln")))
                root = root.Parent ?? throw new DirectoryNotFoundException();
            var dir = Path.Combine(root.FullName, "data", "packs", "_official", "duties", key, "scripts");
            var sources = Directory.GetFiles(dir, "*.cs").Order().Select(p => new ScriptSource(Path.GetFileName(p), p, File.ReadAllText(p))).ToArray();
            var mechanics = typeof(EncounterModule).Assembly;
            _result = new RoslynScriptCompiler().CompileOrLoadFromCache(sources, Path.Combine(root.FullName, "artifacts", "script-validate-cache"),
                new RoslynScriptCompileOptions
                {
                    CacheVersionSalt = "encounter-script-v1",
                    AssemblyNamePrefix = "EncScript_",
                    LoadContextPrefix = "EncScript",
                    SafetyPolicy = ScriptSafetyPolicy.CreateTrustEcsPolicy(),
                    ImplicitGlobalUsingsSource = "global using System;\nglobal using System.Numerics;\n",
                    ExtraSharedAssemblies = new Dictionary<string, Assembly> { [mechanics.GetName().Name!] = mechanics }.ToFrozenDictionary()
                });
            Assert.True(_result.Success, string.Join("\n", _result.Diagnostics.Select(d => d.ToString())));
            var type = _result.Assembly!.GetExportedTypes().Single(t => typeof(IEncounterScript).IsAssignableFrom(t) && !t.IsAbstract);
            _script = (IEncounterScript)Activator.CreateInstance(type)!;
        }

        public EncounterModule Stage(uint dataId)
        {
            var boss = new EncounterActor { EntityId = 100UL, DataId = dataId, IsHostile = true };
            var m = Assert.IsAssignableFrom<EncounterModule>(((MultiBossEncounterScript)_script).SyncActiveBoss(new EncounterWorldView { Actors = [boss] }));
            m.ResetRun();
            return m;
        }

        public void Dispose() => _result.LoadContext?.Unload();
    }

    private sealed class RecordingSink : IMechanicSink
    {
        public List<HazardSpec> Hazards { get; } = [];
        public List<CombatHintSpec> CombatHints { get; } = [];
        public HashSet<uint> OwnedActionIds { get; } = [];

        public void SubmitHazard(in HazardSpec hazard) => Hazards.Add(hazard);
        public void SubmitFutureHazard(in HazardSpec hazard) { }
        public void SubmitGoal(in GoalHintSpec goal) { }
        public void SubmitKinematicsOverride(in KinematicsSpec kinematics) { }
        public void RegisterOwnedActionId(uint actionId) => OwnedActionIds.Add(actionId);
        public void SetArenaBounds(in ArenaBoundsSpec bounds) { }
        public void SubmitSlotAssignment(in SlotAssignmentSpec assignment) { }
        public void SubmitCoupledBand(in CoupledBandSpec band) { }
        public void SubmitTemporalAnchor(in TemporalAnchorSpec anchor) { }
        public void SubmitCloneProjection(in CloneProjectionSpec clone) { }
        public void SubmitDebuffWave(in DebuffWaveSpec wave) { }
        public void SubmitTrailingWave(in TrailingWaveSpec wave) { }
        public void SubmitSprintWindow(in SprintWindowSpec sprintWindow) { }
        public void SubmitPriorityTarget(in PriorityTargetSpec priorityTarget) { }
        public void SubmitRadarMarker(in RadarMarkerSpec marker) { }
        public void SubmitCombatHint(in CombatHintSpec hint) => CombatHints.Add(hint);
        public void SetBranchState(byte activeBranchMask, bool hasResolvedBranch, byte resolvedBranchId) { }
    }
}
