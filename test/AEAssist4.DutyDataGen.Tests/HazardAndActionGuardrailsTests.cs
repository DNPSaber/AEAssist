using AEAssist4.Scripting;
using Xunit;

namespace AEAssist4.DutyDataGen.Tests;

/// <summary>
/// 危险原语常量几何/时间窗及 ActionId/RegisterOwnedActionId 静态防退化护栏单元测试。
/// </summary>
public sealed class HazardAndActionGuardrailsTests : IDisposable
{
    private readonly string _tempDir;

    public HazardAndActionGuardrailsTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"ae4-hazard-guardrails-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    [Fact]
    public void ConstantHazardFactories_FlagInvalidDimensionsAnglesAndInvertedTimeWindows()
    {
        const string badSource = """
            using System;
            using System.Numerics;
            using AEAssist4.Mechanics;
            public sealed class BadHazardFactoriesComponent : EncounterComponent
            {
                private const float BadRadius = -3f;
                private const float WideHalfAngle = 3.3f;
                public BadHazardFactoriesComponent(EncounterModule m) : base(m) { }
                public override void Emit(in EncounterWorldView world, IMechanicSink sink)
                {
                    sink.SubmitHazard(HazardSpec.Circle(Vector2.Zero, 0f, world.NowSec, world.NowSec + 1f, actionId: 1001u));
                    sink.SubmitHazard(HazardSpec.Circle(Vector2.Zero, BadRadius, world.NowSec, world.NowSec + 1f, actionId: 1002u));
                    sink.SubmitHazard(HazardSpec.Circle(Vector2.Zero, float.NaN, world.NowSec, world.NowSec + 1f, actionId: 1003u));
                    sink.SubmitHazard(HazardSpec.Donut(Vector2.Zero, 10f, 10f, world.NowSec, world.NowSec + 1f, actionId: 1004u));
                    sink.SubmitHazard(HazardSpec.Donut(Vector2.Zero, 12f, 8f, world.NowSec, world.NowSec + 1f, actionId: 1005u));
                    sink.SubmitHazard(HazardSpec.Cone(Vector2.Zero, 0f, 20f, 0f, world.NowSec, world.NowSec + 1f, actionId: 1006u));
                    sink.SubmitHazard(HazardSpec.Cone(Vector2.Zero, 0f, 20f, WideHalfAngle, world.NowSec, world.NowSec + 1f, actionId: 1007u));
                    sink.SubmitHazard(HazardSpec.Rect(Vector2.Zero, 0f, 0f, 4f, world.NowSec, world.NowSec + 1f, actionId: 1008u));
                    sink.SubmitHazard(HazardSpec.Rect(Vector2.Zero, 0f, 20f, -1f, world.NowSec, world.NowSec + 1f, actionId: 1009u));
                    sink.SubmitHazard(HazardSpec.Cross(Vector2.Zero, 0f, -10f, 0f, world.NowSec, world.NowSec + 1f, actionId: 1010u));
                    sink.SubmitHazard(HazardSpec.Polygon([Vector2.Zero, new Vector2(1f, 0f)], world.NowSec, world.NowSec + 1f, actionId: 1011u));
                    sink.SubmitHazard(HazardSpec.Circle(Vector2.Zero, 5f, 10.0f, 4.5f, actionId: 1012u));
                }
            }
            """;

        var (errors, warnings) = RunChecker("bad_factories", badSource);
        Assert.Empty(warnings);
        Assert.Equal(13, errors.Count);
        Assert.Contains(errors, e => e.Contains("HazardSpec.Circle argument 'radiusYalms'", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("outerRadiusYalms (10) > innerRadiusYalms (10)", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("outerRadiusYalms (8) > innerRadiusYalms (12)", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("halfAngleRad' must be in (0, pi]", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("HazardSpec.Rect argument 'lengthYalms'", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("HazardSpec.Rect argument 'halfWidthYalms'", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("HazardSpec.Polygon requires 3..8 vertices (got 2)", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("endSec (4.5) < startSec (10)", StringComparison.Ordinal));

        const string cleanSource = """
            using System;
            using System.Numerics;
            using AEAssist4.Mechanics;
            public sealed class CleanHazardFactoriesComponent : EncounterComponent
            {
                private const float DegToRad = MathF.PI / 180f;
                public CleanHazardFactoriesComponent(EncounterModule m) : base(m) { }
                public override void Emit(in EncounterWorldView world, IMechanicSink sink)
                {
                    sink.SubmitHazard(HazardSpec.Circle(Vector2.Zero, 6f, world.NowSec, world.NowSec + 2f, actionId: 1001u));
                    sink.SubmitHazard(HazardSpec.Donut(Vector2.Zero, 5f, 20f, world.NowSec, float.PositiveInfinity, actionId: 1002u));
                    sink.SubmitHazard(HazardSpec.Cone(Vector2.Zero, 0f, 30f, 180f * DegToRad, 2.0f, 5.0f, actionId: 1003u));
                    sink.SubmitHazard(HazardSpec.Cone(Vector2.Zero, 0f, 30f, MathF.PI, 2.0f, 2.0f, actionId: 1004u));
                    sink.SubmitHazard(HazardSpec.Rect(Vector2.Zero, 0f, 40f, 5f, world.NowSec, world.NowSec + 1f, backLengthYalms: 0f, actionId: 1005u));
                    sink.SubmitHazard(HazardSpec.Polygon([Vector2.Zero, new Vector2(4f, 0f), new Vector2(0f, 4f)], world.NowSec, world.NowSec + 1f, actionId: 1006u));
                }
            }
            """;

        var (cleanErrors, cleanWarnings) = RunChecker("clean_factories", cleanSource);
        Assert.Empty(cleanErrors);
        Assert.Empty(cleanWarnings);
    }

    [Fact]
    public void HazardInitializersAndSimpleAoeBuilders_FlagInvalidConstantsAndAllowChargeRect()
    {
        const string badSource = """
            using System;
            using System.Numerics;
            using AEAssist4.Mechanics;
            public sealed class BadInitializerAndBuilderScript : EcsEncounterModule
            {
                public BadInitializerAndBuilderScript() : base(ArenaBoundsSpec.Circle(Vector2.Zero, 20f))
                {
                    ActivatePersistentComponent(new SimpleAoeComponent(this, 2001u, HazardShape.Donut, 6f, 10f));
                    ActivatePersistentComponent(new SimpleAoeComponent(this, 2002u, HazardShape.Cone, 15f, 0f));
                }

                public override string DutyKey => "bad_init";
                public override uint TerritoryId => 999u;

                protected override void BuildBlueprint(DutyEcsBuilder b)
                {
                    b.SimpleAoe(3001u, HazardShape.Rect, 0f, 4f, isCharge: false);
                    b.SimpleAoe(3002u, HazardShape.Cone, 20f, 3.5f);
                }

                public static void EmitBroken(IMechanicSink sink)
                {
                    var donutSector = new HazardSpec
                    {
                        Shape = HazardShape.DonutSector,
                        Param1 = 10f,
                        Param2 = 14f,
                        Param3 = 3.6f,
                        StartSec = 8f,
                        EndSec = 3f
                    };
                    sink.SubmitHazard(in donutSector);

                    sink.SubmitHazard(new()
                    {
                        Shape = HazardShape.ArcCapsule,
                        Param1 = 0f,
                        Param2 = -0.2f,
                        Param3 = 0f
                    });
                }
            }
            """;

        var (errors, _) = RunChecker("bad_init", badSource);
        Assert.Equal(10, errors.Count);
        Assert.Contains(errors, e => e.Contains("SimpleAoeComponent(Donut) requires OuterRadius (6) > InnerRadius (10)", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("SimpleAoeComponent(Cone) param2(ConeHalfAngleRad)", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("DutyEcsBuilder.SimpleAoe(Rect) param1(Length)", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("DutyEcsBuilder.SimpleAoe(Cone) param2(ConeHalfAngleRad)", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("HazardSpec(DonutSector) requires OuterRadius (10) > InnerRadius (14)", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("HazardSpec(DonutSector).Param3(ConeHalfAngleRad)", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("EndSec (3) < StartSec (8)", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("HazardSpec(ArcCapsule).Param1(ArcRadius)", StringComparison.Ordinal));

        const string cleanChargeSource = """
            using System.Numerics;
            using AEAssist4.Mechanics;
            public sealed class CleanChargeScript : EcsEncounterModule
            {
                public CleanChargeScript() : base(ArenaBoundsSpec.Circle(Vector2.Zero, 20f))
                {
                    ActivatePersistentComponent(new SimpleAoeComponent(this, 2001u, HazardShape.Rect, 0f, 4f, isChargeRect: true));
                }

                public override string DutyKey => "clean_charge";
                public override uint TerritoryId => 999u;

                protected override void BuildBlueprint(DutyEcsBuilder b)
                {
                    b.SimpleAoe(3001u, HazardShape.Rect, 0f, 4f, isCharge: true);
                }
            }
            """;

        var (cleanErrors, cleanWarnings) = RunChecker("clean_charge", cleanChargeSource);
        Assert.Empty(cleanErrors);
        Assert.Empty(cleanWarnings);
    }

    [Fact]
    public void ActionIdHygiene_FlagsZeroRegisterOwnedAndCastDrivenZeroActionIdAsErrors()
    {
        const string badSource = """
            using System.Numerics;
            using AEAssist4.Mechanics;
            public sealed class BadActionIdScript : EcsEncounterModule
            {
                private const uint AidZero = 0u;

                public BadActionIdScript() : base(ArenaBoundsSpec.Circle(Vector2.Zero, 20f))
                {
                    ActivatePersistentComponent(new SimpleAoeComponent(this, 0u, HazardShape.Circle, 6f));
                }

                public override string DutyKey => "bad_aid";
                public override uint TerritoryId => 999u;

                protected override void BuildBlueprint(DutyEcsBuilder b)
                {
                    b.SimpleAoe(AidZero, HazardShape.Circle, 6f);
                    b.Action(0u, 10);
                }

                private sealed class PureCastZeroHazardComponent : EncounterComponent
                {
                    private bool _active;
                    private float _end;
                    public PureCastZeroHazardComponent(EncounterModule m) : base(m) { }

                    public override void RegisterOwnedIds(IMechanicSink sink)
                    {
                        sink.RegisterOwnedActionId(0u);
                        sink.RegisterOwnedHeadmarkerId(AidZero);
                        sink.RegisterOwnedTetherId(0u);
                    }

                    public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
                    {
                        if (cast.ActionId == 12345u)
                        {
                            _active = true;
                            _end = cast.EndSec;
                        }
                    }

                    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
                    {
                        if (!_active) return;
                        sink.SubmitHazard(HazardSpec.Circle(Vector2.Zero, 8f, world.NowSec, _end, actionId: 0u));
                        sink.SubmitHazard(new HazardSpec
                        {
                            Shape = HazardShape.Circle,
                            Param1 = 8f,
                            StartSec = world.NowSec,
                            EndSec = _end,
                            ActionId = AidZero
                        });
                    }
                }
            }
            """;

        var (errors, _) = RunChecker("bad_aid", badSource);
        Assert.Equal(8, errors.Count);
        Assert.Contains(errors, e => e.Contains("SimpleAoeComponent must not use constant zero/non-positive actionId", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("DutyEcsBuilder.SimpleAoe must not use constant zero/non-positive actionId", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("DutyEcsBuilder.Action must not use constant zero/non-positive actionId", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("RegisterOwnedActionId must not register constant zero/non-positive ID", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("RegisterOwnedHeadmarkerId must not register constant zero/non-positive ID", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("RegisterOwnedTetherId must not register constant zero/non-positive ID", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("HazardSpec.Circle must not explicitly pass constant zero/non-positive 'actionId'", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("HazardSpec initializer must not assign constant zero/non-positive ActionId", StringComparison.Ordinal));
    }

    [Fact]
    public void ActionIdCrossCheck_WarnsOnDuplicateOwnedIdsAndUnregisteredCastHazardActionId()
    {
        const string warnSource = """
            using System.Numerics;
            using AEAssist4.Mechanics;
            public sealed class WarnCrossCheckComponent : EncounterComponent
            {
                private const uint AidFirst = 45001u;
                private const uint AidSecond = 45002u;
                private bool _first;
                private bool _second;
                private float _endSec;

                public WarnCrossCheckComponent(EncounterModule m) : base(m) { }

                public override void RegisterOwnedIds(IMechanicSink sink)
                {
                    sink.RegisterOwnedActionId(AidFirst);
                    sink.RegisterOwnedActionId(45001u);
                }

                public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
                {
                    if (cast.ActionId == AidFirst)
                    {
                        _first = true;
                        _endSec = cast.EndSec;
                    }
                    else if (cast.ActionId == AidSecond)
                    {
                        _second = true;
                        _endSec = cast.EndSec;
                    }
                }

                public override void Emit(in EncounterWorldView world, IMechanicSink sink)
                {
                    if (_first)
                        sink.SubmitHazard(HazardSpec.Circle(Vector2.Zero, 6f, world.NowSec, _endSec, actionId: AidFirst));
                    if (_second)
                        sink.SubmitHazard(HazardSpec.Circle(Vector2.Zero, 10f, world.NowSec, _endSec, actionId: AidSecond));
                }
            }
            """;

        var (errors, warnings) = RunChecker("warn_crosscheck", warnSource);
        Assert.Single(errors);
        Assert.Contains(errors, e => e.Contains("[DG_UNREGISTERED_ACTION_ID]", StringComparison.Ordinal) && e.Contains("handles cast ActionId 45002u in OnCastStarted") && e.Contains("omits 45002u from its RegisterOwnedIds", StringComparison.Ordinal));
        Assert.Single(warnings);
        Assert.Contains(warnings, w => w.Contains("Duplicate redundant RegisterOwnedActionId(45001u)", StringComparison.Ordinal));
    }

    [Fact]
    public void ValidateDirectory_RejectsInvalidConstantHazardAndRegisterOwnedZeroInPack()
    {
        var packRoot = Path.Combine(_tempDir, "pack");
        var dutiesMetaDir = Path.Combine(packRoot, "global", "duties");
        var scriptDir = Path.Combine(packRoot, "duties", "synth_bad", "scripts");
        Directory.CreateDirectory(dutiesMetaDir);
        Directory.CreateDirectory(scriptDir);

        File.WriteAllText(
            Path.Combine(dutiesMetaDir, "metadata.json"),
            """
            {
              "schemaVersion": 1,
              "duties": [
                {
                  "dutyKey": "synth_bad",
                  "territoryId": 999,
                  "contentFinderConditionId": 888,
                  "name": "Synth Bad",
                  "contentType": "Dungeon",
                  "partySize": 4,
                  "isHighEnd": false
                }
              ]
            }
            """);

        File.WriteAllText(
            Path.Combine(dutiesMetaDir, "manifest.json"),
            """
            {
              "schemaVersion": 1,
              "dutiesFile": "global/duties/metadata.json",
              "entries": [
                {
                  "dutyKey": "synth_bad",
                  "territoryId": 999,
                  "contentFinderConditionId": 888,
                  "hasCustomScript": true
                }
              ]
            }
            """);

        File.WriteAllText(
            Path.Combine(scriptDir, "SynthBadEncounterScript.cs"),
            """
            using System.Numerics;
            using AEAssist4.CombatRoutine.Contracts;
            using AEAssist4.Mechanics;
            namespace AEAssist4.DutyScripts.SynthBad;
            public sealed class SynthBadEncounterScript : EncounterModule, IEncounterScript
            {
                public SynthBadEncounterScript() : base(ArenaBoundsSpec.Circle(Vector2.Zero, 20f))
                {
                    ActivatePersistentComponent(new BrokenComp(this));
                }

                public string DutyKey => "synth_bad";
                public uint TerritoryId => 999u;
                public void ApplyStrategy(DutyStrategySelection? selection) { }

                private sealed class BrokenComp : EncounterComponent
                {
                    public BrokenComp(EncounterModule m) : base(m) { }
                    public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(0u);
                    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
                    {
                        sink.SubmitHazard(HazardSpec.Circle(Vector2.Zero, -5f, world.NowSec, world.NowSec + 1f, actionId: 100u));
                    }
                }
            }
            """);

        var report = DutyDataValidator.ValidateDirectory(packRoot, Path.Combine(_tempDir, "cache"), bypassScriptCache: true);
        Assert.False(report.IsSuccess);
        Assert.Contains(report.Errors, e => e.Contains("RegisterOwnedActionId must not register constant zero/non-positive ID", StringComparison.Ordinal));
        Assert.Contains(report.Errors, e => e.Contains("HazardSpec.Circle argument 'radiusYalms' must be positive and finite", StringComparison.Ordinal));
    }

    [Fact]
    public void OnUntetheredZeroTolerance_FlagsMissingZeroAndAllowsExplicitZeroGuards()
    {
        const string badSource = """
            using AEAssist4.Mechanics;
            public sealed class BadUntetherComp : EncounterComponent
            {
                private const uint TetherA = 110u;
                private const uint TetherB = 111u;
                private bool _active;
                public BadUntetherComp(EncounterModule m) : base(m) { }

                public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
                {
                    if (tether.TetherId is not (TetherA or TetherB))
                        return;
                    _active = false;
                }
            }

            public sealed class BadUntetherPositiveComp : EncounterComponent
            {
                private const uint TetherX = 267u;
                private bool _active;
                public BadUntetherPositiveComp(EncounterModule m) : base(m) { }

                public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
                {
                    if (tether.TetherId == TetherX)
                        _active = false;
                }
            }
            """;

        var (errors, warnings) = RunChecker("bad_untether", badSource);
        Assert.Empty(warnings);
        Assert.Equal(2, errors.Count);
        Assert.All(errors, e => Assert.Contains("[DG_UNTETHERED_MISSING_ZERO]", e, StringComparison.Ordinal));

        const string cleanSource = """
            using AEAssist4.Mechanics;
            public sealed class CleanUntetherComp : EncounterComponent
            {
                private const uint TetherA = 110u;
                private const uint TetherB = 111u;
                private bool _active;
                public CleanUntetherComp(EncounterModule m) : base(m) { }

                public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
                {
                    if (tether.TetherId != 0u && tether.TetherId is not (TetherA or TetherB))
                        return;
                    _active = false;
                }
            }

            public sealed class CleanUntetherLoopComp : EncounterComponent
            {
                private readonly uint[] _ids = new uint[4];
                public CleanUntetherLoopComp(EncounterModule m) : base(m) { }

                public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
                {
                    for (var i = 0; i < _ids.Length; i++)
                    {
                        if (tether.TetherId != 0u && _ids[i] != tether.TetherId)
                            continue;
                        _ids[i] = 0u;
                    }
                }
            }
            """;

        var (cleanErrors, cleanWarnings) = RunChecker("clean_untether", cleanSource);
        Assert.Empty(cleanErrors);
        Assert.Empty(cleanWarnings);
    }

    [Fact]
    public void ComponentConstructors_FlagInvalidConstantVoidzoneKnockbackAndTetherArgs()
    {
        const string badSource = """
            using System.Numerics;
            using AEAssist4.Mechanics;
            public sealed class BadComponentCtorsModule : EncounterModule
            {
                public BadComponentCtorsModule() : base(ArenaBoundsSpec.Circle(Vector2.Zero, 20f))
                {
                    ActivatePersistentComponent(new VoidzoneComponent(this, radiusYalms: 0f, dropDurationSec: -5f, dangerWeight: 0f, dropActionIds: [0u, 100u]));
                    ActivatePersistentComponent(new KnockbackComponent(this, actionId: 0u, distanceYalms: 0f, durationSec: -1f));
                    ActivatePersistentComponent(new TetherComponent(this, 57u, TetherMechanicKind.StretchTether, distanceYalms: -2f, durationSec: 0f));
                }
            }
            """;

        var (errors, _) = RunChecker("bad_ctors", badSource);
        Assert.Contains(errors, e => e.Contains("VoidzoneComponent argument 'radiusYalms'", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("VoidzoneComponent argument 'dropDurationSec'", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("VoidzoneComponent argument 'dangerWeight'", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("VoidzoneComponent argument 'dropActionIds'", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("KnockbackComponent must not use constant zero/non-positive actionId", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("KnockbackComponent argument 'distanceYalms'", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("KnockbackComponent argument 'durationSec'", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("TetherComponent argument 'distanceYalms'", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("TetherComponent argument 'durationSec'", StringComparison.Ordinal));
    }

    private static (List<string> Errors, List<string> Warnings) RunChecker(string groupKey, string source)
    {
        var errors = new List<string>();
        var warnings = new List<string>();
        HazardAndActionGuardrailChecker.CheckSyntaxTrees(
            groupKey,
            [new ScriptSource($"{groupKey}.cs", $"{groupKey}.cs", source)],
            errors.Add,
            warnings.Add);
        return (errors, warnings);
    }
}
