using AEAssist4.Scripting;
using Xunit;

namespace AEAssist4.DutyDataGen.Tests;

/// <summary>
/// Phase 1 引擎/高难静态审计新增 DutyDataGen 护栏单元测试：
/// 覆盖 switch/早退守卫旁路的 DG_UNTETHERED_MISSING_ZERO、DG_UNTETHERED_TARGET_ZERO、
/// DG_TETHER_ID_RANGE、DG_TETHER_AOE_ZERO_GRACE、DG_UNREGISTERED_ICON_ID/TETHER_ID、
/// DG_LOOP_CONST_HAZARD_ID、DG_UNCLAMPED_ENDSEC_WITH_MAX_NOW、
/// GroupingGuardrailChecker OnEventIcon 部分 targetEntityId 旁路、
/// ArenaScriptInvariantChecker CurrentBounds 直接赋值，以及 NavigationAuditCommand 目标类型 new()/CreatePointAnchor。
/// </summary>
public sealed class EngineAuditGuardrailsTests
{
    private static (List<string> Errors, List<string> Warnings) RunHazardChecker(string groupKey, string source)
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

    [Fact]
    public void OnUntethered_FlagsSwitchMissingZero_EarlyReturnBypass_AndTargetEntityIdWithoutZeroGuard()
    {
        const string badSource = """
            using AEAssist4.Mechanics;
            public sealed class BadUntetherComponent : EncounterComponent
            {
                private const uint TetherA = 17u;
                private const uint TetherB = 18u;
                private ulong _target;
                public BadUntetherComponent(EncounterModule m) : base(m) { }

                public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
                {
                    if (tether.TetherId != 0u && tether.TetherId != TetherA && tether.TetherId != TetherB)
                        return;
                    if (tether.TetherId == TetherA)
                        _target = 0UL;
                    else if (tether.TetherId == TetherB)
                        _target = 0UL;
                }
            }

            public sealed class BadSwitchUntetherComponent : EncounterComponent
            {
                private const uint TetherA = 17u;
                private ulong _target;
                public BadSwitchUntetherComponent(EncounterModule m) : base(m) { }

                public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
                {
                    switch (tether.TetherId)
                    {
                        case TetherA:
                            if (_target == tether.TargetEntityId)
                                _target = 0UL;
                            break;
                    }
                }
            }
            """;

        var (errors, warnings) = RunHazardChecker("bad_untether", badSource);
        Assert.Empty(errors);
        Assert.Contains(warnings, w => w.Contains("[DG_UNTETHERED_MISSING_ZERO]", StringComparison.Ordinal) && w.Contains("TetherA", StringComparison.Ordinal));
        Assert.Contains(warnings, w => w.Contains("[DG_UNTETHERED_MISSING_ZERO]", StringComparison.Ordinal) && w.Contains("switch", StringComparison.Ordinal));
        Assert.Contains(warnings, w => w.Contains("[DG_UNTETHERED_TARGET_ZERO]", StringComparison.Ordinal));

        const string cleanSource = """
            using AEAssist4.Mechanics;
            public sealed class CleanUntetherComponent : EncounterComponent
            {
                private const uint TetherA = 17u;
                private ulong _src;
                private ulong _target;
                public CleanUntetherComponent(EncounterModule m) : base(m) { }

                public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
                {
                    switch (tether.TetherId)
                    {
                        case 0u:
                        case TetherA:
                            if (_src == source.EntityId && (tether.TargetEntityId == 0UL || _target == tether.TargetEntityId))
                                _target = 0UL;
                            break;
                    }
                }
            }
            """;

        var (cleanErrors, cleanWarnings) = RunHazardChecker("clean_untether", cleanSource);
        Assert.Empty(cleanErrors);
        Assert.Empty(cleanWarnings);
    }

    [Fact]
    public void TetherRange_AoeZeroGrace_AndUnregisteredIconTetherIds_AreFlaggedAsWarnings()
    {
        const string badSource = """
            using AEAssist4.Mechanics;
            public sealed class BadTetherAndIconScript : EncounterModule
            {
                public BadTetherAndIconScript() : base(ArenaBoundsSpec.Circle(default, 20f))
                {
                    AddPersistentComponent(new TetherComponent(this, 14318u, TetherMechanicKind.InterceptTether, distanceYalms: 20f));
                    AddPersistentComponent(new TetherComponent(this, 57u, TetherMechanicKind.StretchTether, aoeShape: HazardShape.Rect, aoeParam1: 40f, aoeParam2: 4f));
                }

                private sealed class UnregisteredComponent : EncounterComponent
                {
                    public UnregisteredComponent(EncounterModule m) : base(m) { }
                    public override void RegisterOwnedIds(IMechanicSink sink)
                    {
                        sink.RegisterOwnedTetherId(19693u);
                    }
                    public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
                    {
                        if (iconId == 330u) { }
                    }
                    public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
                    {
                        if (tether.TetherId == 84u) { }
                    }
                }
            }
            """;

        var (errors, warnings) = RunHazardChecker("bad_tether_icon", badSource);
        Assert.Empty(errors);
        Assert.Contains(warnings, w => w.Contains("[DG_TETHER_ID_RANGE]", StringComparison.Ordinal) && w.Contains("14318u", StringComparison.Ordinal));
        Assert.Contains(warnings, w => w.Contains("[DG_TETHER_ID_RANGE]", StringComparison.Ordinal) && w.Contains("19693u", StringComparison.Ordinal));
        Assert.Contains(warnings, w => w.Contains("[DG_TETHER_AOE_ZERO_GRACE]", StringComparison.Ordinal));
        Assert.Contains(warnings, w => w.Contains("[DG_UNREGISTERED_ICON_ID]", StringComparison.Ordinal) && w.Contains("330u", StringComparison.Ordinal));
        Assert.Contains(warnings, w => w.Contains("[DG_UNREGISTERED_TETHER_ID]", StringComparison.Ordinal) && w.Contains("84u", StringComparison.Ordinal));
    }

    [Fact]
    public void LoopConstantHazardId_AndUnclampedEndSecWithMaxNow_AreFlaggedAsWarnings()
    {
        const string badSource = """
            using System;
            using System.Numerics;
            using AEAssist4.Mechanics;
            public sealed class LoopAndEndSecComponent : EncounterComponent
            {
                private const uint AidBurst = 35001u;
                private float _endSec;
                public LoopAndEndSecComponent(EncounterModule m) : base(m) { }

                public override void Emit(in EncounterWorldView world, IMechanicSink sink)
                {
                    for (var i = 0; i < 4; i++)
                    {
                        sink.SubmitHazard(HazardSpec.Circle(
                            new Vector2(i * 4f, 0f),
                            5f,
                            MathF.Max(world.NowSec, _endSec - 0.35f),
                            _endSec,
                            id: AidBurst,
                            actionId: AidBurst));
                    }
                }
            }
            """;

        var (errors, warnings) = RunHazardChecker("bad_loop_endsec", badSource);
        Assert.Empty(errors);
        Assert.Contains(warnings, w => w.Contains("[DG_LOOP_CONST_HAZARD_ID]", StringComparison.Ordinal));
        Assert.Contains(warnings, w => w.Contains("[DG_UNCLAMPED_ENDSEC_WITH_MAX_NOW]", StringComparison.Ordinal));

        const string cleanSource = """
            using System;
            using System.Numerics;
            using AEAssist4.Mechanics;
            public sealed class CleanLoopAndEndSecComponent : EncounterComponent
            {
                private const uint AidBurst = 35001u;
                private float _endSec;
                public CleanLoopAndEndSecComponent(EncounterModule m) : base(m) { }

                public override void Emit(in EncounterWorldView world, IMechanicSink sink)
                {
                    var endSec = MathF.Max(world.NowSec + 0.1f, _endSec);
                    for (var i = 0; i < 4; i++)
                    {
                        sink.SubmitHazard(HazardSpec.Circle(
                            new Vector2(i * 4f, 0f),
                            5f,
                            MathF.Max(world.NowSec, endSec - 0.35f),
                            endSec,
                            id: AidBurst ^ (uint)(i + 1),
                            actionId: AidBurst));
                    }
                }
            }
            """;

        var (cleanErrors, cleanWarnings) = RunHazardChecker("clean_loop_endsec", cleanSource);
        Assert.Empty(cleanErrors);
        Assert.Empty(cleanWarnings);
    }

    [Fact]
    public void GroupingGuardrail_FlagsActorPartySlotEvenWhenTargetEntityIdIsOnlyNullChecked()
    {
        const string bypassSource = """
            using AEAssist4.Mechanics;
            public sealed class PartialTargetIconComponent : EncounterComponent
            {
                public PartialTargetIconComponent(EncounterModule m) : base(m) { }
                public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
                {
                    if (iconId != 100u || targetEntityId == 0UL)
                        return;
                    var slot = actor.PartySlot;
                    if (slot >= 0) { }
                }
            }
            """;

        var errors = new List<string>();
        GroupingGuardrailChecker.CheckSyntaxTrees(
            "partial_target",
            [new ScriptSource("Partial.cs", "Partial.cs", bypassSource)],
            errors.Add);
        Assert.Single(errors);
        Assert.Contains("actor.PartySlot", errors[0], StringComparison.Ordinal);

        const string safeResolvedSource = """
            using AEAssist4.Mechanics;
            public sealed class SafeResolvedIconComponent : EncounterComponent
            {
                public SafeResolvedIconComponent(EncounterModule m) : base(m) { }
                public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
                {
                    var resolved = EncounterWorldView.ResolveIconTargetEntityId(in actor, targetEntityId);
                    if (resolved == actor.EntityId && actor.PartySlot >= 0) { }
                }
            }
            """;

        var safeErrors = new List<string>();
        GroupingGuardrailChecker.CheckSyntaxTrees(
            "safe_resolved",
            [new ScriptSource("Safe.cs", "Safe.cs", safeResolvedSource)],
            safeErrors.Add);
        Assert.Empty(safeErrors);
    }

    [Fact]
    public void ArenaInvariant_AndNavigationAudit_FlagDirectCurrentBoundsAssign_AndImplicitTightPointAnchors()
    {
        const string arenaSource = """
            using AEAssist4.Mechanics;
            public sealed class DirectBoundsComponent : EncounterComponent
            {
                private bool _shrunk;
                public DirectBoundsComponent(EncounterModule m) : base(m) { }
                public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;
                public override void OnMapEffect(in MapEffectEvent ev)
                {
                    _shrunk = true;
                    Module.CurrentBounds = ArenaBoundsSpec.Circle(default, 10f);
                }
            }
            """;

        var arenaErrors = new List<string>();
        var arenaWarnings = new List<string>();
        ArenaScriptInvariantChecker.CheckSyntaxTrees(
            "direct_bounds",
            [new ScriptSource("DirectBounds.cs", "DirectBounds.cs", arenaSource)],
            arenaErrors.Add,
            arenaWarnings.Add);
        Assert.Empty(arenaErrors);
        Assert.Contains(arenaWarnings, w => w.Contains("DirectBoundsComponent", StringComparison.Ordinal));

        const string navSource = """
            using System.Numerics;
            using AEAssist4.Mechanics;
            public sealed class ImplicitAnchorModule : EncounterModule
            {
                private sealed class ImplicitAnchorComponent(EncounterModule module) : EncounterComponent(module)
                {
                    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
                    {
                        sink.SubmitGoal(new()
                        {
                            Kind = GoalHintKind.PointAnchor,
                            TargetXZ = Vector2.Zero,
                            DeadbandYalms = 0.12f,
                            IsMandatory = true
                        });
                        var g = GoalSpec.CreatePointAnchor(Vector2.Zero, deadbandYalms: 0.15f, requiresExactOccupancy: false);
                    }
                }
            }
            """;

        var findings = NavigationAuditCommand.AnalyzeScriptSources("nav_implicit", 1002u, [new ScriptSource("Nav.cs", "Nav.cs", navSource)]);
        Assert.Equal(2, findings.Count(f => f.Code == "NAV_TIGHT_POINT_ANCHOR_MISSING_EXACT"));
    }

    [Fact]
    public void ChargeRectWithExplicitCastLocation_IsFlaggedAsError()
    {
        const string badSource = """
            using AEAssist4.Mechanics;
            public sealed class BadChargeOriginModule : EcsEncounterModule
            {
                public BadChargeOriginModule() : base(ArenaBoundsSpec.Circle(default, 20f))
                {
                    ActivatePersistentComponent(new SimpleAoeComponent(
                        this, 5001u, HazardShape.Rect, 0f, 4f,
                        originSource: AoeOriginSource.CastLocation, isChargeRect: true));
                }
                public override string DutyKey => "bad_charge";
                public override uint TerritoryId => 999u;
                protected override void BuildBlueprint(DutyEcsBuilder b)
                {
                    b.SimpleAoe(5002u, HazardShape.Rect, 0f, 4f, originSource: AoeOriginSource.CastLocation, isCharge: true);
                }
            }
            """;

        var (errors, _) = RunHazardChecker("bad_charge", badSource);
        Assert.Equal(2, errors.Count(e => e.Contains("[DG_CHARGE_RECT_CAST_LOCATION]", StringComparison.Ordinal)));
    }
}
