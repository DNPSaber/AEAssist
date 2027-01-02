using System.Numerics;
using AEAssist4.DutyDataGen.Bmr;
using AEAssist4.DutyFlow;
using AEAssist4.Mechanics;
using AEAssist4.Scripting;
using Xunit;

namespace AEAssist4.DutyDataGen.Tests;

/// <summary>Wave 3 护栏升级、NavigationAuditCommand 转场语义、Ae4FactExtractor SemanticModel 与 ResetRun 幂等性测试。</summary>
public sealed class Wave3GuardrailCheckerTests
{
    [Fact]
    public void NavigationAudit_AcceptsCliffDropAndVerticalLift_FlagsUnannotatedDropsAndMissingCliffDest()
    {
        // Unannotated steep drop on Transition without bypass/DirectWalk is caught.
        var unannotated = new DutyFlowDocument
        {
            TerritoryId = 1065u,
            DutyKey = "unannotated_drop",
            Nodes =
            [
                new DutyFlowNode { Id = "n1", Kind = DutyFlowNodeKind.PullAnchor, Position = new DutyFlowVector3(0f, 90f, 0f) },
                new DutyFlowNode
                {
                    Id = "t1",
                    Kind = DutyFlowNodeKind.Transition,
                    Position = new DutyFlowVector3(8f, 40f, 0f),
                    ExpectedDestination = new DutyFlowVector3(10f, 40f, 0f)
                }
            ]
        };
        var unannotatedFindings = NavigationAuditCommand.AuditFlowDocument("unannotated_drop", 1065u, unannotated);
        Assert.Contains(unannotatedFindings, f => f.Code == "FLOW_TRANSITION_LARGE_DROP_NO_BYPASS" && f.NodeId == "t1");

        // Annotated CliffDrop with explicit destination is accepted cleanly.
        var cliffOk = new DutyFlowDocument
        {
            TerritoryId = 1065u,
            DutyKey = "cliff_ok",
            Nodes =
            [
                new DutyFlowNode { Id = "n1", Kind = DutyFlowNodeKind.PullAnchor, Position = new DutyFlowVector3(0f, 90f, 0f) },
                new DutyFlowNode
                {
                    Id = "t1",
                    Kind = DutyFlowNodeKind.Transition,
                    TransitionKind = DutyTransitionKind.CliffDrop,
                    Position = new DutyFlowVector3(8f, 40f, 0f),
                    ExpectedDestination = new DutyFlowVector3(10f, 20f, 0f)
                }
            ]
        };
        Assert.Empty(NavigationAuditCommand.AuditFlowDocument("cliff_ok", 1065u, cliffOk));

        // CliffDrop missing ExpectedDestination is flagged as High.
        var cliffMissing = new DutyFlowDocument
        {
            TerritoryId = 1065u,
            DutyKey = "cliff_missing",
            Nodes =
            [
                new DutyFlowNode { Id = "n1", Kind = DutyFlowNodeKind.PullAnchor, Position = new DutyFlowVector3(0f, 90f, 0f) },
                new DutyFlowNode
                {
                    Id = "t1",
                    Kind = DutyFlowNodeKind.Transition,
                    TransitionKind = DutyTransitionKind.CliffDrop,
                    Position = new DutyFlowVector3(8f, 40f, 0f)
                }
            ]
        };
        var missingFindings = NavigationAuditCommand.AuditFlowDocument("cliff_missing", 1065u, cliffMissing);
        Assert.Contains(missingFindings, f => f.Code == "FLOW_CLIFF_DROP_MISSING_DEST" && f.Severity == "High");

        // VerticalLift with explicit destination is accepted cleanly.
        var liftOk = new DutyFlowDocument
        {
            TerritoryId = 1110u,
            DutyKey = "lift_ok",
            Nodes =
            [
                new DutyFlowNode { Id = "n1", Kind = DutyFlowNodeKind.PullAnchor, Position = new DutyFlowVector3(0f, 10f, 0f) },
                new DutyFlowNode
                {
                    Id = "t1",
                    Kind = DutyFlowNodeKind.Transition,
                    TransitionKind = DutyTransitionKind.VerticalLift,
                    Position = new DutyFlowVector3(2f, 45f, 0f),
                    ExpectedDestination = new DutyFlowVector3(2f, 10f, 0f)
                }
            ]
        };
        Assert.Empty(NavigationAuditCommand.AuditFlowDocument("lift_ok", 1110u, liftOk));
    }

    [Fact]
    public void HazardGuardrail_PromotesUnclampedEndSecToError_ExceptExplicitLegacyBaselineAllowlist()
    {
        const string source = """
            using System;
            using System.Numerics;
            using AEAssist4.Mechanics;
            public sealed class LegacyEndSecComponent : EncounterComponent
            {
                private float _warningEndSec;
                public LegacyEndSecComponent(EncounterModule m) : base(m) { }
                public override void Emit(in EncounterWorldView world, IMechanicSink sink)
                {
                    sink.SubmitHazard(HazardSpec.Circle(
                        Vector2.Zero,
                        5f,
                        MathF.Max(world.NowSec, _warningEndSec - 0.35f),
                        _warningEndSec,
                        actionId: 9001u));
                }
            }
            """;

        // New/unknown script MUST fail as Error.
        var newErrors = new List<string>();
        var newWarnings = new List<string>();
        HazardAndActionGuardrailChecker.CheckSyntaxTrees(
            "brand_new_duty",
            [new ScriptSource("NewDuty.cs", "NewDuty.cs", source)],
            newErrors.Add,
            newWarnings.Add);
        Assert.Single(newErrors);
        Assert.Contains("[DG_UNCLAMPED_ENDSEC_WITH_MAX_NOW]", newErrors[0], StringComparison.Ordinal);
        Assert.Empty(newWarnings);

        // Legacy baseline allowlist must stay empty (all official findings resolved cleanly).
        Assert.Empty(HazardAndActionGuardrailChecker.LegacyBaselineAllowlist);

        var legacyErrors = new List<string>();
        var legacyWarnings = new List<string>();
        HazardAndActionGuardrailChecker.CheckSyntaxTrees(
            "d_d2d2_1065",
            [new ScriptSource("DD2d21065EncounterScript.cs", "DD2d21065EncounterScript.cs", source)],
            legacyErrors.Add,
            legacyWarnings.Add);
        Assert.Single(legacyErrors);
        Assert.Contains("[DG_UNCLAMPED_ENDSEC_WITH_MAX_NOW]", legacyErrors[0], StringComparison.Ordinal);
        Assert.Empty(legacyWarnings);
    }

    [Fact]
    public void Ae4FactExtractor_SemanticModelDetectsRenamedCustomSubclassesAndWrappedEmissions()
    {
        const string source = """
            using System.Numerics;
            using AEAssist4.Mechanics;
            using Hz = AEAssist4.Mechanics.HazardSpec;
            using Kb = AEAssist4.Mechanics.KinematicsSpec;

            public sealed class WrappedWindModule : EcsEncounterModule
            {
                public WrappedWindModule() : base(ArenaBoundsSpec.Circle(Vector2.Zero, 20f))
                {
                    ActivatePersistentComponent(new GustPushWrapper(this));
                    ActivatePersistentComponent(new CustomOrbEmitter(this));
                }

                public override string DutyKey => "synth_semantic";
                public override uint TerritoryId => 9999u;

                protected override void BuildBlueprint(DutyEcsBuilder b) { }

                private abstract class BaseCustomEmitter : EncounterComponent
                {
                    protected BaseCustomEmitter(EncounterModule m) : base(m) { }
                }

                private sealed class GustPushWrapper : EncounterComponent
                {
                    private readonly KnockbackComponent _inner;
                    public GustPushWrapper(EncounterModule m) : base(m)
                    {
                        _inner = new KnockbackComponent(m, 41001u, 15f, isRadial: true);
                    }
                    public override void Emit(in EncounterWorldView world, IMechanicSink sink) => _inner.Emit(in world, sink);
                }

                private sealed class CustomOrbEmitter : BaseCustomEmitter
                {
                    public CustomOrbEmitter(EncounterModule m) : base(m) { }

                    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
                    {
                        sink.SubmitHazard(Hz.Circle(Vector2.Zero, 6f, world.NowSec, world.NowSec + 3f, actionId: 41002u));
                        sink.SubmitKinematicsOverride(new Kb
                        {
                            Kind = KinematicsKind.Knockback,
                            ActionId = 41003u,
                            DistanceYalms = -12f,
                            IsRadial = true,
                            ImmuneCanNegate = false
                        });
                    }
                }
            }
            """;

        var stages = Ae4FactExtractor.ExtractFromSources([("WrappedWindModule.cs", source)], "synth_semantic", 9999u);
        var stage = Assert.Single(stages);

        Assert.Contains(stage.KnockbackFacts, k => k.ActionId == 41001u && MathF.Abs(k.Distance - 15f) < 0.01f && k.IsRadial);
        Assert.Contains(stage.KnockbackFacts, k => k.ActionId == 41003u && MathF.Abs(k.Distance - 12f) < 0.01f && k.IsDrawIn && k.IgnoreImmunes);
        Assert.Contains(stage.AoeFacts, a => a.ActionId == 41002u && a.Shape == "Circle" && MathF.Abs(a.Param1 - 6f) < 0.01f);
    }

    [Fact]
    public void ResetRun_IdempotencySmokeCheck_LeavesBoundsAndStateValid()
    {
        var module = new IdempotentSmokeModule();
        var errors = new List<string>();
        var warnings = new List<string>();

        ArenaScriptInvariantChecker.CheckRuntimeInstance("smoke_reset", module, errors.Add, warnings.Add);

        Assert.Empty(errors);
        Assert.Empty(warnings);
        Assert.True(module.ResetCount >= 2);
        Assert.Equal(20f, module.CurrentBounds.HalfWidthOrRadius);
    }

    private sealed class IdempotentSmokeModule : EncounterModule, IEncounterScript
    {
        public int ResetCount { get; private set; }

        public IdempotentSmokeModule() : base(ArenaBoundsSpec.Circle(Vector2.Zero, 20f)) { }

        public string DutyKey => "smoke_reset";
        public uint TerritoryId => 9998u;
        public string ScriptName => "IdempotentSmokeModule";
        public void ApplyStrategy(DutyStrategySelection? selection) { }

        public override void ResetRun()
        {
            ResetCount++;
            base.ResetRun();
        }
    }
}
