using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Tests.Content;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>Delayed cleanup and missing hit events must not extend encounter hazard windows.</summary>
public sealed class HazardExpirationRegressionTests
{
    [Fact]
    public void CoriolisKick_PreservesSnapshotWindowAndStopsAtDeadlineWithoutFinish()
    {
        using var run = new ScriptRun("d02shisui_of_the_violet_tides", 0x1B0Eu, stage: 1);
        const uint kick = 8059u;
        run.Start(kick, 10f, 15f);

        Window(Assert.Single(run.Hazards(11f, kick)), 14.65f, 15f);
        Window(Assert.Single(run.Hazards(14.95f, kick)), 14.95f, 15f);
        Assert.Empty(run.Hazards(15f, kick));
        Assert.Empty(run.Hazards(15.1f, kick));

        run.Start(kick, 15.2f, 20.2f);
        Window(Assert.Single(run.Hazards(16f, kick)), 19.85f, 20.2f);
    }

    [Fact]
    public void MeteorImpact_ExpiresOnlyTheResolvedEntryDuringCleanupDelay()
    {
        using var run = new ScriptRun("d_d2d1_1064", 0xE96u, stage: 2);
        const uint visual = 4999u;
        const uint impact = 4997u;
        var second = new Vector2(117f, 85f);
        run.Start(visual, 10f, 15f, new Vector2(98f, 103f));
        run.Start(visual, 11.5f, 16.5f, second);

        Assert.Equal(2, run.Hazards(16f, impact).Count);
        var remaining = Assert.Single(run.Hazards(16.6f, impact));
        Assert.Equal(second, remaining.Origin);
        Window(remaining, 17.65f, 18f);
        Assert.Empty(run.Hazards(18.1f, impact));
    }

    [Fact]
    public void EclipticMeteor_StopsRequiringCoverEvenWhenTheBlockerRemains()
    {
        using var run = new ScriptRun("d16great_gubal_library_hard", 0x176Eu, stage: 2);
        run.Add = new EncounterActor
        {
            EntityId = 0x4000_0002UL, DataId = 0x1770u, PartySlot = -1,
            PositionYalms = new Vector3(365f, 0f, -147f), HitboxRadius = 2.4f
        };
        run.Start(6493u, 10f, 34f);

        var shelter = Assert.Single(run.Hazards(34.7f, 6492u));
        Assert.Equal(HazardKind.LineOfSight, shelter.Kind);
        Window(shelter, 34.7f, 35f);
        Assert.Empty(run.Hazards(35.2f, 6492u));
    }

    [Fact]
    public void OpeningFire_KeepsDelayedOnsetAndOriginalExpiration()
    {
        using var run = new ScriptRun("d15ghimlyt_dark", 0x25DAu, stage: 0);
        run.Module.DispatchEventCast(run.Boss, new ActorCastInfo { ActionId = 14196u }, 10f);

        Window(Assert.Single(run.HazardsForRule(0x1EA1A1u, 10.1f)), 10.8f, 14.8f);
        Window(Assert.Single(run.HazardsForRule(0x1EA1A1u, 14f)), 14f, 14.8f);
        Assert.Empty(run.HazardsForRule(0x1EA1A1u, 14.9f));
    }

    [Fact]
    public void OctoboomDive_MissingFirstHitDoesNotSuppressTheFollowUpSpread()
    {
        using var run = new ScriptRun("m3s", 0x42D7u);
        const uint proximity = 37868u;
        const uint spread = 37858u;
        run.Start(37854u, 10f, 18f);

        Window(Assert.Single(run.Hazards(17.8f, proximity)), 17.8f, 18f);
        Assert.Empty(run.Hazards(18.1f, proximity));
        Window(Assert.Single(run.Hazards(18.2f, spread)), 21.95f, 22.3f);
        Assert.Empty(run.Hazards(22.4f, spread));
    }

    [Fact]
    public void WolvesReign_TeleportsKeepTheirOwnResolveActionAndDeadline()
    {
        using var run = new ScriptRun("m8s", 0x4727u);
        run.Start(41880u, 10f, 15f, new Vector2(102f, 108f));
        var cone = Assert.Single(run.Hazards(18.4f, 42929u));
        Assert.Equal(HazardKind.Cone, cone.Kind);
        Window(cone, 18.25f, 18.6f);
        Assert.Empty(run.Hazards(18.7f, 42929u));

        run.Start(42927u, 19f, 24f, new Vector2(105f, 100f));
        var circle = Assert.Single(run.Hazards(25f, 42930u));
        Assert.Equal(HazardKind.Circle, circle.Kind);
        Window(circle, 27.25f, 27.6f);
        Assert.Empty(run.Hazards(27.7f, 42930u));
    }

    [Fact]
    public void TwofoldTempest_DelayedUntetherCannotRefreshAnExpiredWave()
    {
        using var run = new ScriptRun("m8s", 0x472Eu);
        const uint circle = 42098u;
        run.Start(42097u, 10f, 17f);
        var tether = new ActorTetherEvent { TetherId = 84u, TargetEntityId = ScriptRun.AllyId };
        run.Module.DispatchTethered(run.Boss, tether, 10.5f);

        Window(Assert.Single(run.Hazards(17f, circle)), 17f, 17.1f);
        Assert.Empty(run.Hazards(17.2f, circle));
        run.Module.DispatchEventCast(run.Boss, new ActorCastInfo { ActionId = 42099u }, 17.3f);
        Window(Assert.Single(run.Hazards(17.4f, circle)), 22.15f, 22.5f);
    }

    [Fact]
    public void RearLasers_MissingStepRetainsOnlyUnresolvedPredictions()
    {
        using var run = new ScriptRun("top", 0x3D68u);
        const uint first = 31631u;
        run.Start(first, 10f, 15f);

        Window(Assert.Single(run.Hazards(13f, first)), 13.85f, 15f);
        Assert.Empty(run.Hazards(15.1f, first));
        Assert.Equal(2, run.Emit(15.2f).FutureHazardCount);
        Window(Assert.Single(run.Emit(15.7f).FutureHazards.ToArray()), 15.86f, 16.16f);
        Assert.Empty(run.Emit(16.2f).FutureHazards.ToArray());
    }

    [Fact]
    public void WildRampageRestoresCraterAvoidanceWhenTheFinishIsMissing()
    {
        using var run = new ScriptRun("d11heroes_gauntlet", 0x2EFDu, stage: 2);
        var crater = run.Boss with { EntityId = 9, DataId = 0x1EA1A1u };
        run.Module.DispatchActorEAnim(crater, 1, 2, 1f);
        Assert.Single(run.HazardsForRule(0x113C00u, 1.1f));
        run.Start(20999u, 2f, 7.5f);
        Assert.True(run.Emit(3f).HasGoal);
        Assert.Empty(run.HazardsForRule(0x113C00u, 4f));
        Assert.Single(run.HazardsForRule(0x113C00u, 7.5f));
        Assert.False(run.Emit(8f).HasGoal);
    }

    [Fact]
    public void CorrosiveBileSurvivesTheLongFirstGapAndStopsOnTheLastPulse()
    {
        using var run = new ScriptRun("d02dohn_mheg", 0xF14u, stage: 2);
        run.Start(13547u, 1f, 5f);
        var initial = Assert.Single(run.Hazards(4f, 13547u));
        Assert.Equal(5f, initial.EndSec);
        var first = new ActorCastInfo { ActionId = 13547u };
        run.Module.DispatchEventCast(run.Boss, first, 5f);
        var next = Assert.Single(run.Hazards(6.55f, 13547u));
        Assert.Equal(initial.Id, next.Id);
        Assert.InRange(next.EndSec, 6.652f, 6.75f);
        var pulse = new ActorCastInfo { ActionId = 13548u };
        foreach (var time in new[] { 6.652f, 7.722f, 8.792f, 9.862f })
        {
            run.Module.DispatchEventCast(run.Boss, pulse, time);
            var pending = Assert.Single(run.Hazards(time + 0.05f, 13547u));
            Assert.InRange(pending.EndSec - time, 1.072f, 1.2f);
            Assert.True(pending.StartSec < pending.EndSec);
        }
        run.Module.DispatchEventCast(run.Boss, pulse, 10.932f);
        Assert.Empty(run.Hazards(10.94f, 13547u));

        run.Start(13547u, 20f, 24f);
        run.Module.DispatchEventCast(run.Boss, first, 24f);
        Assert.Empty(run.Hazards(25.8f, 13547u));
        run.Module.DispatchEventCast(run.Boss, pulse, 28f);
        Assert.Empty(run.Hazards(28.1f, 13547u));
    }

    [Fact]
    public void FlailingTentaclesKeepsOneWaveAcrossFourSimultaneousHelpers()
    {
        using var run = new ScriptRun("d02dohn_mheg", 0xF14u, stage: 2);
        run.Start(13952u, 1f, 6f);
        run.Module.DispatchEventCast(run.Boss, new ActorCastInfo { ActionId = 13952u }, 6.3f);
        var wave = Assert.Single(run.Hazards(7.05f, 13953u));
        Assert.InRange(wave.EndSec, 7.104f, 7.35f);
        for (ulong helper = 1; helper <= 4; helper++)
        {
            var actor = run.Boss with { EntityId = helper + 100 };
            run.Module.DispatchEventCast(actor, new ActorCastInfo { ActionId = 13953u }, 7.104f);
        }
        Assert.Empty(run.Hazards(7.11f, 13953u));
    }

    [Fact]
    public void ElectrocutionBaitsLeaveNoExpiredRectangles()
    {
        using var run = new ScriptRun("d_d2d2_1065", 0xEA6u, stage: 0);
        run.Start(3890u, 1f, 4f);
        Assert.NotEmpty(run.Hazards(4.8f, 3891u));
        Assert.Empty(run.Hazards(5f, 3891u));
    }

    private static void Window(HazardPrimitive hazard, float startSec, float endSec)
    {
        Assert.InRange(MathF.Abs(hazard.StartSec - startSec), 0f, 0.0001f);
        Assert.InRange(MathF.Abs(hazard.EndSec - endSec), 0f, 0.0001f);
        Assert.True(hazard.StartSec < hazard.EndSec);
    }

    /// <summary>Drives the official script through its public events and host sink.</summary>
    private sealed class ScriptRun : IDisposable
    {
        public const ulong AllyId = 0x1000_0002UL;
        private readonly EncounterScriptLoadResult _loaded;
        private readonly EncounterActor[] _party =
        [
            new() { EntityId = 0x1000_0001UL, PartySlot = 0, PartyPosition = PartyPosition.D1, Role = JobRole.MeleeDps,
                IsPlayer = true, IsLocalPlayer = true, PositionYalms = new Vector3(100f, 0f, 107f) },
            new() { EntityId = AllyId, PartySlot = 1, PartyPosition = PartyPosition.D2, Role = JobRole.MeleeDps,
                IsPlayer = true, PositionYalms = new Vector3(106f, 0f, 103f) }
        ];

        public EncounterModule Module { get; }
        public EncounterActor Boss { get; }
        public EncounterActor? Add { get; set; }

        public ScriptRun(string duty, uint bossDataId, int? stage = null)
        {
            var directory = ContentAuditFixtures.RepoPath("data", "packs", "_official", "duties", duty, "scripts");
            using var cache = new ContentPackTestFixtures.TempDirectory("hazard-expiry");
            _loaded = new EncounterScriptCompiler().CompileFromFiles(Directory.GetFiles(directory, "*.cs"), cache.Path);
            Assert.True(_loaded.Succeeded, _loaded.ErrorSummary);
            Module = stage is int index
                ? Assert.IsAssignableFrom<MultiBossEncounterScript>(_loaded.Script).GetBossModule(index)
                : Assert.IsAssignableFrom<EncounterModule>(_loaded.Script);
            var center = Module.CurrentBounds.CenterXZ;
            Boss = new EncounterActor
            {
                EntityId = 0x4000_0001UL, DataId = bossDataId, PartySlot = -1,
                IsHostile = true, IsTargetable = true, InCombat = true,
                PositionYalms = new Vector3(center.X, 0f, center.Y)
            };
        }

        public void Start(uint actionId, float nowSec, float endSec, Vector2? location = null) =>
            Module.DispatchCastStarted(Boss, new ActorCastInfo
            {
                ActionId = actionId, EndSec = endSec, HasLocation = location.HasValue, LocationXZ = location.GetValueOrDefault()
            }, nowSec);

        public EncounterMechanicSink Emit(float nowSec)
        {
            EncounterActor[] actors = Add is { } add ? [Boss, .. _party, add] : [Boss, .. _party];
            var world = new EncounterWorldView
            {
                NowSec = nowSec, TerritoryId = _loaded.Script!.TerritoryId,
                HasPrimaryBoss = true, PrimaryBoss = Boss, Arena = Module.CurrentBounds,
                PlayerSlot = 0, Player = _party[0], Party = _party, Actors = actors
            };
            var sink = new EncounterMechanicSink();
            sink.BeginFrame(nowSec);
            Module.Update(in world);
            Module.Emit(in world, sink);
            return sink;
        }

        public List<HazardPrimitive> Hazards(float nowSec, uint actionId) =>
            Filter(Emit(nowSec), meta => meta.ActionId == actionId);

        public List<HazardPrimitive> HazardsForRule(uint ruleId, float nowSec) =>
            Filter(Emit(nowSec), meta => meta.RuleId == ruleId);

        private static List<HazardPrimitive> Filter(EncounterMechanicSink sink, Func<HazardMetadata, bool> matches)
        {
            var hazards = new List<HazardPrimitive>();
            for (var i = 0; i < sink.Hazards.Length; i++)
            {
                if (matches(sink.HazardMeta[i]))
                    hazards.Add(sink.Hazards[i]);
            }
            return hazards;
        }

        public void Dispose() => _loaded.Dispose();
    }
}
