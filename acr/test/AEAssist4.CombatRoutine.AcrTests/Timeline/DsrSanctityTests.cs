using System.Numerics;
using System.Text.Json;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Tests;
using AEAssist4.Scripting;
using Xunit;

namespace AEAssist4.CombatRoutine.AcrTests.Timeline;

/// <summary>回放检查点后圣杖阶段的读条与站位，验证实际派发的防击退命令。</summary>
public sealed class DsrSanctityTests
{
    private const int CastStartMs = 141_208;
    private const int ImpactMs = 145_173;
    private const string AntiKnockback = "util.anti_kb";

    [Theory]
    [InlineData("drk", 1_500)]
    [InlineData("mnk", 2_500)]
    [InlineData("pld", 3_000)]
    [InlineData("sch", 3_500)]
    public void FaithUnmovingDispatchesOnlyOnceForAnOutsidePlayerDuringTheJobWindow(string job, int maxRemainingMs)
    {
        var baseline = Path.Combine(RepositoryRoots.Find(), "config/timelines/_baseline");
        using var encounter = JsonDocument.Parse(File.ReadAllText(Path.Combine(baseline, "encounters/ultimate/dsr.encounter.json")));
        var schedule = TimelineScheduleReader.Read(encounter.RootElement.GetProperty("schedule"), "dsr");
        const string scriptPath = "scripts/dsr/P01_P1.cs";
        var fullPath = Path.Combine(baseline, "jobs/ultimate", $"ai.{job}", scriptPath);
        var cache = Directory.CreateTempSubdirectory("ae-dsr-sanctity-");
        try
        {
            var compile = TimelineScriptCompiler.CompileOrLoadFromCache(
                [new TimelineScriptSource(scriptPath, fullPath, File.ReadAllText(fullPath))], cache.FullName,
                cancellationToken: TestContext.Current.CancellationToken);
            Assert.True(compile.Success, string.Join(" | ", compile.Diagnostics));
            using var compiled = compile.Compiled!;
            var extraction = TimelineScriptPlanExtractor.Extract(compiled, schedule);
            Assert.True(extraction.Success, string.Join(" | ", extraction.Diagnostics));
            var publication = new TimelinePublication(PackageSessionKey.Create($"ai.{job}"), schedule,
                [scriptPath], extraction.Plan, compiled);
            using var host = new TimelineScriptHost(compiled, extraction.Plan!, schedule,
                new HashSet<string>(["mut.heal.off"], StringComparer.Ordinal),
                new HashSet<string>([AntiKnockback], StringComparer.Ordinal),
                new HashSet<string>(StringComparer.Ordinal));

            // 施法者在玩家上方 4y、水平相距 3y。球面距离为 5y，减半径 1y 后恰为 4y。
            var knight = new EntitySnapshot
            {
                ObjectId = 2,
                DataId = 12602,
                IsCasting = true,
                CastActionId = 25308,
                IsTargetable = false,
                IsHostile = true,
                PositionYalms = new Vector3(3, 4, 0),
                HitboxRadiusYalms = 1,
            };

            var timeline = Start();
            Assert.Equal(0, Dispatch(136_222 - maxRemainingMs));
            Assert.Equal(0, Dispatch(136_222, knight with { CastActionId = 25577, CastRemainingMs = maxRemainingMs }));
            Assert.Equal(0, Dispatch(137_725));
            Assert.Equal(0, Dispatch(CastStartMs, knight with { CastRemainingMs = 3983 }));
            Assert.Equal(0, Dispatch(ImpactMs - maxRemainingMs - 1, knight with { CastRemainingMs = maxRemainingMs + 1 }));
            Assert.Equal(1, Dispatch(ImpactMs - maxRemainingMs, knight with { CastRemainingMs = maxRemainingMs }));
            Assert.Equal(0, Dispatch(ImpactMs - maxRemainingMs + 1, knight with { CastRemainingMs = maxRemainingMs - 1 }));

            timeline = Start();
            Assert.Equal(0, Dispatch(ImpactMs - maxRemainingMs));
            Assert.Equal(0, Dispatch(ImpactMs - maxRemainingMs + 1,
                knight with { CastActionId = 25577, CastRemainingMs = maxRemainingMs - 1 }));
            Assert.Equal(0, Dispatch(ImpactMs - maxRemainingMs + 2,
                knight with { DataId = 12604, CastRemainingMs = maxRemainingMs - 2 }));
            Assert.Equal(0, Dispatch(ImpactMs - maxRemainingMs + 3,
                knight with { HitboxRadiusYalms = 1.25f, CastRemainingMs = maxRemainingMs - 3 }));
            Assert.Equal(0, Dispatch(ImpactMs - 650, knight with { CastRemainingMs = 650 }));

            timeline = Start();
            Assert.Equal(1, Dispatch(ImpactMs - 651, knight with { CastRemainingMs = 651 }));

            TimelineInterpreter Start()
            {
                var interpreter = new TimelineInterpreter();
                Assert.Equal(TimelineRejectionReason.None, interpreter.Publish(publication, publication.OwnerSessionKey));
                // 检查点重开时骑神托尔丹在拉怪首帧出现，应经由 actor-spawn 直接进入骑神阶段。
                interpreter.Tick(Frame(0, [new EntitySnapshot
                {
                    ObjectId = 99,
                    DataId = 12604,
                    BattleNpcNameId = 3632,
                    IsTargetable = true,
                    IsHostile = true,
                    InCombat = true,
                }]), scriptHost: host);
                Assert.Equal("p1", interpreter.PhaseState.PhaseId);
                return interpreter;
            }

            int Dispatch(int elapsedMs, params EntitySnapshot[] entities)
            {
                timeline.Tick(Frame(elapsedMs, entities), scriptHost: host);
                // 同时检查直接派发的命令和 Poll 回调缓冲的命令，防止旧绑定与新回调重复触发。
                var count = host.PendingCommands.Count(static name => name == AntiKnockback)
                    + timeline.DrainDispatched().ToArray().OfType<NamedCommandInvocationAction>()
                        .Count(static action => action.Name == AntiKnockback);
                host.ClearBufferedOutputs();
                return count;
            }
        }
        finally
        {
            cache.Delete(recursive: true);
        }
    }

    [Fact]
    public void DoorTimelineLeavesSecondFaithAndHoliestHallowingToMechanicHandling()
    {
        var baseline = Path.Combine(RepositoryRoots.Find(), "config/timelines/_baseline");
        using var encounter = JsonDocument.Parse(File.ReadAllText(Path.Combine(baseline, "encounters/ultimate/dsr.encounter.json")));
        var schedule = TimelineScheduleReader.Read(encounter.RootElement.GetProperty("schedule"), "dsr");
        var door = schedule.PhaseGraph!.Phases.Single(phase => phase.Id == "p1-door");

        var firstFaith = door.Events.Single(ev => ev.Id == "p1-door_25308_1");
        Assert.Equal(TimelineEncounterEventKind.Knockback, firstFaith.Kind);
        Assert.Contains("knockback-immune-valid", firstFaith.Tags);

        var secondFaith = door.Events.Single(ev => ev.Id == "p1-door_25308_2");
        Assert.Equal(TimelineEncounterEventKind.Mechanic, secondFaith.Kind);
        Assert.DoesNotContain("knockback-immune-valid", secondFaith.Tags);

        foreach (var id in new[] { "p1-door_25296_1", "p1-door_25296_2" })
        {
            var hallowing = door.Events.Single(ev => ev.Id == id);
            Assert.Equal(TimelineEncounterEventKind.Mechanic, hallowing.Kind);
            Assert.Equal(TimelineDamageType.Unknown, hallowing.DamageType);
            Assert.Equal(TimelineEventSeverity.Low, hallowing.Severity);
        }
    }

    private static CombatFrame Frame(int elapsedMs, EntitySnapshot[] entities) => new()
    {
        Header = new(elapsedMs + 1000, 968, 1),
        Encounter = new() { TerritoryId = 968, InCombat = true, DutyState = DutyState.InProgress, CombatElapsedMs = elapsedMs },
        Player = new() { ObjectId = 1, InCombat = true, PositionYalms = Vector3.Zero },
        Entities = entities,
    };
}
