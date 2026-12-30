using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using AEAssist4.Scripting;
using Xunit;

namespace AEAssist4.DutyDataGen.Tests;

/// <summary>
/// 分组机制与攻略配置静态防退化护栏单元测试：
/// 覆盖 OnEventIcon targetEntityId、MinSoakers/MaxSoakers、循环无条件 SubmitGoal 覆写及 strategies.json 完整性校验。
/// </summary>
public sealed class GroupingGuardrailsTests : IDisposable
{
    private readonly string _tempDir;

    public GroupingGuardrailsTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"ae4-guardrails-test-{Guid.NewGuid():N}");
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
    public void OnEventIconGuardrail_FlagsActorSlotAndEntityIdWithoutTargetEntityId()
    {
        const string badSlotSource = """
            using AEAssist4.Mechanics;
            public sealed class BadSlotIconComponent : EncounterComponent
            {
                public BadSlotIconComponent(EncounterModule m) : base(m) { }
                public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
                {
                    if (iconId != 100u) return;
                    var slot = actor.PartySlot;
                    if (slot >= 0) { }
                }
            }
            """;

        const string badEntitySource = """
            using AEAssist4.Mechanics;
            public sealed class BadEntityIconComponent : EncounterComponent
            {
                private ulong _marked;
                public BadEntityIconComponent(EncounterModule m) : base(m) { }
                public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
                {
                    if (iconId == 100u)
                        _marked = actor.EntityId;
                }
            }
            """;

        var slotErrors = RunSyntaxGuardrails("bad_slot", badSlotSource);
        Assert.Single(slotErrors);
        Assert.Contains("OnEventIcon", slotErrors[0], StringComparison.Ordinal);
        Assert.Contains("targetEntityId", slotErrors[0], StringComparison.Ordinal);

        var entityErrors = RunSyntaxGuardrails("bad_entity", badEntitySource);
        Assert.Single(entityErrors);
        Assert.Contains("OnEventIcon", entityErrors[0], StringComparison.Ordinal);
        Assert.Contains("targetEntityId", entityErrors[0], StringComparison.Ordinal);
    }

    [Fact]
    public void OnEventIconGuardrail_AcceptsTargetEntityIdHelpersAndNpcDataIdFilter()
    {
        const string cleanSource = """
            using AEAssist4.Mechanics;
            public sealed class CleanTargetIdComponent : EncounterComponent
            {
                private ulong _target;
                public CleanTargetIdComponent(EncounterModule m) : base(m) { }
                public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
                {
                    _target = targetEntityId != 0UL ? targetEntityId : actor.EntityId;
                }
            }

            public sealed class CleanHelperComponent : EncounterComponent
            {
                private ulong _target;
                public CleanHelperComponent(EncounterModule m) : base(m) { }
                public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
                {
                    _target = EncounterWorldView.ResolveIconTargetEntityId(in actor, targetEntityId);
                }
            }

            public sealed class CleanNpcDataIdComponent : EncounterComponent
            {
                private ulong _addId;
                public CleanNpcDataIdComponent(EncounterModule m) : base(m) { }
                public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
                {
                    if (actor.DataId != 0x1234u) return;
                    _addId = actor.EntityId;
                }
            }
            """;

        var errors = RunSyntaxGuardrails("clean_icon", cleanSource);
        Assert.Empty(errors);
    }

    [Fact]
    public void SoakerBoundsGuardrail_FlagsInvertedMinMaxAndAcceptsValidBounds()
    {
        const string badSource = """
            using System.Numerics;
            using AEAssist4.Mechanics;
            public sealed class BadSoakersScript : EncounterModule
            {
                private readonly TowerComponent _implicitTower = new(null!, 100u, defaultRadiusYalms: 4f, defaultMinSoakers: 3, defaultMaxSoakers: 2);
                public BadSoakersScript() : base(ArenaBoundsSpec.Circle(Vector2.Zero, 20f))
                {
                    ActivatePersistentComponent(new TowerComponent(this, 101u, defaultRadiusYalms: 4f, defaultMinSoakers: 4, defaultMaxSoakers: 1));
                    ActivatePersistentComponent(new TowerComponent(this, 102u, 4f, 3, 2));
                }

                public static SlotCandidateSpec BuildBadSlot() => new SlotCandidateSpec
                {
                    MinSoakers = (byte)4,
                    MaxSoakers = (byte)2
                };
            }
            """;

        var errors = RunSyntaxGuardrails("bad_soakers", badSource);
        Assert.Equal(4, errors.Count);
        Assert.Contains(errors, e => e.Contains("defaultMinSoakers (3) > defaultMaxSoakers (2)", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("defaultMinSoakers (4) > defaultMaxSoakers (1)", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("MinSoakers (4) > MaxSoakers (2)", StringComparison.Ordinal));

        const string cleanSource = """
            using System.Numerics;
            using AEAssist4.Mechanics;
            public sealed class CleanSoakersScript : EncounterModule
            {
                public CleanSoakersScript() : base(ArenaBoundsSpec.Circle(Vector2.Zero, 20f))
                {
                    ActivatePersistentComponent(new TowerComponent(this, 101u, defaultRadiusYalms: 4f, defaultMinSoakers: 2, defaultMaxSoakers: 4));
                    ActivatePersistentComponent(new TowerComponent(this, 102u, defaultRadiusYalms: 4f, defaultMinSoakers: 2, defaultMaxSoakers: 2));
                }

                public static SlotCandidateSpec BuildCleanSlot() => new SlotCandidateSpec
                {
                    MinSoakers = 2,
                    MaxSoakers = 4
                };

                public static SlotCandidateSpec BuildDefaultMaxSlot() => new SlotCandidateSpec
                {
                    MinSoakers = 4,
                    MaxSoakers = 0
                };
            }
            """;

        var cleanErrors = RunSyntaxGuardrails("clean_soakers", cleanSource);
        Assert.Empty(cleanErrors);
    }

    [Fact]
    public void LoopSubmitGoalGuardrail_FlagsUnconditionalLoopOverwriteAndAcceptsGuardedOrExitingLoops()
    {
        const string badSource = """
            using System.Numerics;
            using AEAssist4.Mechanics;
            public sealed class BadLoopGoalComponent : EncounterComponent
            {
                private readonly Vector2[] _towers = new Vector2[4];
                public BadLoopGoalComponent(EncounterModule m) : base(m) { }
                public override void Emit(in EncounterWorldView world, IMechanicSink sink)
                {
                    for (var i = 0; i < _towers.Length; i++)
                    {
                        sink.SubmitGoal(new GoalHintSpec { TargetXZ = _towers[i], TargetPartyMask = PartyBitMask.All8 });
                    }
                    foreach (var pos in _towers)
                        sink.SubmitGoal(new GoalHintSpec { TargetXZ = pos, TargetPartyMask = PartyBitMask.All8 });
                }
            }
            """;

        var badErrors = RunSyntaxGuardrails("bad_loop_goal", badSource);
        Assert.Equal(2, badErrors.Count);
        Assert.Contains(badErrors, e => e.Contains("for loop", StringComparison.Ordinal));
        Assert.Contains(badErrors, e => e.Contains("foreach loop", StringComparison.Ordinal));

        const string cleanSource = """
            using System.Numerics;
            using AEAssist4.Mechanics;
            public sealed class CleanLoopGoalComponent : EncounterComponent
            {
                private readonly Vector2[] _towers = new Vector2[4];
                public CleanLoopGoalComponent(EncounterModule m) : base(m) { }
                public override void Emit(in EncounterWorldView world, IMechanicSink sink)
                {
                    for (var i = 0; i < _towers.Length; i++)
                    {
                        if (i == 0)
                            sink.SubmitGoal(new GoalHintSpec { TargetXZ = _towers[i] });
                    }
                    for (var i = 0; i < _towers.Length; i++)
                    {
                        if (_towers[i].X < 0f)
                            continue;
                        sink.SubmitGoal(new GoalHintSpec { TargetXZ = _towers[i] });
                    }
                    for (var i = 0; i < _towers.Length; i++)
                    {
                        sink.SubmitGoal(new GoalHintSpec { TargetXZ = _towers[i] });
                        break;
                    }
                    for (var i = 0; i < world.Party.Length; i++)
                    {
                        var slot = world.Party[i].PartySlot >= 0 ? world.Party[i].PartySlot : i;
                        sink.SubmitGoal(new GoalHintSpec { TargetXZ = _towers[0], TargetPartyMask = PartyBitMask.FromSlot(slot) });
                    }
                }
            }
            """;

        var cleanErrors = RunSyntaxGuardrails("clean_loop_goal", cleanSource);
        Assert.Empty(cleanErrors);
    }

    [Fact]
    public void StrategiesIntegrityGuardrail_FlagsInvalidProfilesOptionsAndMissingWaymarkAnchors()
    {
        var waymarks = new DutyWaymarksDocument
        {
            DutyKey = "demo_raid",
            MapId = 900u,
            Presets =
            [
                new DutyWaymarkPreset
                {
                    MapId = 900u,
                    StrategyId = "default",
                    Name = "Default",
                    Marks = new Dictionary<string, WaymarkPointDto>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["A"] = new WaymarkPointDto { X = 100f, Y = 0f, Z = 90f },
                        ["1"] = new WaymarkPointDto { X = 108f, Y = 0f, Z = 100f }
                    }
                }
            ]
        };

        var emptyDoc = new DutyStrategiesDocument { DutyKey = "demo_raid", Strategies = [] };
        var emptyErrors = new List<string>();
        GroupingGuardrailChecker.ValidateStrategiesIntegrity("demo_raid", emptyDoc, waymarks, emptyErrors.Add);
        Assert.Single(emptyErrors);
        Assert.Contains("at least one strategy profile", emptyErrors[0], StringComparison.OrdinalIgnoreCase);

        var badDoc = new DutyStrategiesDocument
        {
            DutyKey = "demo_raid",
            Strategies =
            [
                new DutyStrategyProfile
                {
                    DutyKey = "wrong_duty",
                    StrategyId = "default",
                    DisplayName = "",
                    RolePriorityOrder = [PartyPosition.MT, PartyPosition.MT, PartyPosition.ST],
                    Options = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["p1.towers"] = ""
                    },
                    SprintWindows =
                    [
                        new StrategySprintWindowEntry { PhaseId = "p1", OffsetMs = -10, Tag = "" }
                    ],
                    Choreography =
                    [
                        new StrategyChoreographyCueDto
                        {
                            Id = "p1_wm_cue",
                            ResolveOffsetMs = 10000,
                            PreMoveLeadMs = 5000,
                            HardCommitLeadMs = 1500,
                            Kind = "FixedRoleAnchor",
                            Assignments =
                            [
                                new ChoreographyRoleAssignmentDto
                                {
                                    Roles = ["MT"],
                                    Anchor = new ChoreographyAnchorDto
                                    {
                                        Frame = "Waymark",
                                        Waymark = "D",
                                        ToleranceYalms = 1.2f
                                    }
                                }
                            ]
                        }
                    ]
                }
            ]
        };

        var badErrors = new List<string>();
        GroupingGuardrailChecker.ValidateStrategiesIntegrity("demo_raid", badDoc, waymarks, badErrors.Add);
        Assert.Contains(badErrors, e => e.Contains("dutyKey 'wrong_duty'", StringComparison.Ordinal));
        Assert.Contains(badErrors, e => e.Contains("displayName", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(badErrors, e => e.Contains("rolePriorityOrder", StringComparison.Ordinal));
        Assert.Contains(badErrors, e => e.Contains("Option 'p1.towers'", StringComparison.Ordinal));
        Assert.Contains(badErrors, e => e.Contains("negative offsetMs", StringComparison.Ordinal));
        Assert.Contains(badErrors, e => e.Contains("empty tag", StringComparison.Ordinal));
        Assert.Contains(badErrors, e => e.Contains("missing waymark 'D'", StringComparison.Ordinal));
    }

    [Fact]
    public void StrategiesIntegrityGuardrail_PassesValidStrategiesViaValidateDirectory()
    {
        var packRoot = Path.Combine(_tempDir, "valid_pack");
        Directory.CreateDirectory(Path.Combine(packRoot, "global", "duties"));
        Directory.CreateDirectory(Path.Combine(packRoot, "duties", "demo_raid"));

        File.WriteAllText(
            Path.Combine(packRoot, "global", "duties", "metadata.json"),
            """
            {
              "schemaVersion": 1,
              "duties": [
                {
                  "dutyKey": "demo_raid",
                  "territoryId": 1200,
                  "contentFinderConditionId": 900,
                  "name": "Demo Raid"
                }
              ]
            }
            """);

        File.WriteAllText(
            Path.Combine(packRoot, "global", "duties", "manifest.json"),
            """
            {
              "schemaVersion": 1,
              "dutiesFile": "global/duties/metadata.json",
              "entries": [
                {
                  "dutyKey": "demo_raid",
                  "territoryId": 1200,
                  "contentFinderConditionId": 900,
                  "hasCustomScript": false,
                  "strategiesFile": "duties/demo_raid/strategies.json",
                  "waymarksFile": "duties/demo_raid/waymarks.json"
                }
              ]
            }
            """);

        File.WriteAllText(
            Path.Combine(packRoot, "duties", "demo_raid", "waymarks.json"),
            """
            {
              "schemaVersion": 1,
              "dutyKey": "demo_raid",
              "mapId": 900,
              "presets": [
                {
                  "mapId": 900,
                  "strategyId": "default",
                  "name": "Default",
                  "marks": {
                    "A": { "x": 100.0, "y": 0.0, "z": 90.0 }
                  }
                }
              ]
            }
            """);

        File.WriteAllText(
            Path.Combine(packRoot, "duties", "demo_raid", "strategies.json"),
            """
            {
              "schemaVersion": 1,
              "dutyKey": "demo_raid",
              "strategies": [
                {
                  "dutyKey": "demo_raid",
                  "strategyId": "default",
                  "displayName": "Default",
                  "preferClockwise": true,
                  "rolePriorityOrder": [3, 1, 2, 5, 6, 7, 8, 4],
                  "options": {
                    "p1.towers": "cw"
                  },
                  "sprintWindows": [
                    { "phaseId": "p1", "offsetMs": 12000, "tag": "p1_sprint", "isMandatory": true }
                  ],
                  "choreography": [
                    {
                      "id": "p1_anchor",
                      "phaseId": "p1",
                      "resolveOffsetMs": 15000,
                      "preMoveLeadMs": 6000,
                      "hardCommitLeadMs": 1800,
                      "holdAfterResolveMs": 250,
                      "kind": "FixedRoleAnchor",
                      "assignments": [
                        {
                          "roles": ["MT"],
                          "anchor": {
                            "frame": "Waymark",
                            "waymark": "A",
                            "toleranceYalms": 1.2
                          }
                        }
                      ]
                    }
                  ]
                }
              ]
            }
            """);

        var report = DutyDataValidator.ValidateDirectory(packRoot, Path.Combine(_tempDir, "cache"), bypassScriptCache: true);
        Assert.True(report.IsSuccess, string.Join("\n", report.Errors));

        // Now break the waymark reference and confirm ValidateDirectory rejects it.
        var badStrategies = File.ReadAllText(Path.Combine(packRoot, "duties", "demo_raid", "strategies.json"))
            .Replace("\"waymark\": \"A\"", "\"waymark\": \"C\"", StringComparison.Ordinal);
        File.WriteAllText(Path.Combine(packRoot, "duties", "demo_raid", "strategies.json"), badStrategies);

        var badReport = DutyDataValidator.ValidateDirectory(packRoot, Path.Combine(_tempDir, "cache"), bypassScriptCache: true);
        Assert.False(badReport.IsSuccess);
        Assert.Contains(badReport.Errors, e => e.Contains("missing waymark 'C'", StringComparison.Ordinal));
    }

    private static List<string> RunSyntaxGuardrails(string groupKey, string source)
    {
        var errors = new List<string>();
        GroupingGuardrailChecker.CheckSyntaxTrees(
            groupKey,
            [new ScriptSource($"{groupKey}.cs", $"{groupKey}.cs", source)],
            errors.Add);
        return errors;
    }
}
