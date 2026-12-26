using System.Numerics;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Tests.Framework;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Services;
using AEAssist4.Mechanics;
using AEAssist4.Simulator.Mocks;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>
/// 感知、死刑头标假圈抑制与受击追踪回归测试：
/// 覆盖活跃 TankBuster 目标头标抑制（保留真实读条 AoE 与无脚本行为）、
/// 延迟附加负面状态关联（区分预期全屏 DoT、意外受击后续状态与独立状态）
/// 及 KnownRaidwideActionIds 宽限窗口（4.0s）。
/// </summary>
[Collection(CombatLogCollection.Name)]
public sealed class PerceptionTrackerAndTbSuppressionTests : IDisposable
{
    private const ulong LocalPlayerId = 268637223UL;
    private const ulong TankId = 1073749628UL;
    private const ulong BossId = 1073749638UL;
    private const ulong HelperId = 1073749639UL;

    private readonly string _tempDir;

    public PerceptionTrackerAndTbSuppressionTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "ae4-perception-tracker-tb-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
        CombatLog.ClearCurrent();
    }

    public void Dispose()
    {
        CombatLog.ClearCurrent();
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

    private sealed class TestClock : IClock
    {
        public long ElapsedMs { get; set; } = 1_000L;

        public long ElapsedMicroseconds
        {
            get => ElapsedMs * 1_000L;
            set => ElapsedMs = value / 1_000L;
        }

        public DateTimeOffset UtcNow => new(2026, 12, 26, 18, 0, 0, TimeSpan.Zero);
    }

    private static IMemApiData CreateGeometryData(
        Dictionary<uint, ActionGeometryInfo>? geometries = null,
        Dictionary<uint, string>? actions = null,
        Dictionary<uint, string>? statuses = null) =>
        DispatchProxyStub.Create<IMemApiData>((method, args) =>
        {
            switch (method.Name)
            {
                case nameof(IMemApiData.TryGetActionGeometry) when args is { Length: 2 }:
                {
                    var aid = (uint)args[0]!;
                    if (geometries is not null && geometries.TryGetValue(aid, out var info))
                    {
                        args[1] = info;
                        return true;
                    }
                    args[1] = default(ActionGeometryInfo);
                    return false;
                }
                case nameof(IMemApiData.GetActionName) when args is { Length: 1 }:
                    return actions?.GetValueOrDefault((uint)args[0]!);
                case nameof(IMemApiData.GetStatusName) when args is { Length: 1 }:
                    return statuses?.GetValueOrDefault((uint)args[0]!);
                case nameof(IMemApiData.GetStatusCategory) when args is { Length: 1 }:
                    return (byte)2;
                default:
                    return DispatchProxyStub.Default(method.ReturnType);
            }
        });

    private static List<JsonElement> ReadJsonlRecords(string path)
    {
        var list = new List<JsonElement>();
        foreach (var line in File.ReadLines(path))
        {
            if (string.IsNullOrWhiteSpace(line))
                continue;
            using var doc = JsonDocument.Parse(line);
            list.Add(doc.RootElement.Clone());
        }
        return list;
    }

    private static PartyMemberSnapshot MakePartyMember(byte slot, ulong id, Vector3 pos, JobId job, JobRole role) =>
        new(slot, id, job, 100, 150_000u, 150_000u, 10_000u, 10_000u, false)
        {
            PositionYalms = pos,
            IsTargetable = true,
            Role = role
        };

    private static EntitySnapshot MakeAllyEntity(ulong id, Vector3 pos) =>
        new(id, 0u, CombatEntityCategory.PartyMember, pos, 0.5f, 0f, false, false, null, null,
            true, false, false, true, 150_000u, 150_000u, 10_000u, 10_000u, null)
        {
            Role = JobRole.Tank,
            ObjectKind = EntityObjectKind.BattleNpc
        };

    private string BeginFight(CombatLogSession session, TestClock clock)
    {
        var info = new CombatLogStartInfo(
            TerritoryId: 952u,
            ContentId: 783u,
            DutyName: "TowerOfZot",
            JobId: "BlackMage",
            JobCode: "BLM",
            RotationKey: "ai.blm",
            RotationName: "BlackMageAI",
            RuntimeSessionId: 1L,
            Trigger: CombatStartTrigger.InCombat,
            EncounterTimeline: null,
            JobTimeline: null,
            VerboseLog: false,
            CoreVersion: "1.7.0-test",
            StartedAtMonoMs: clock.ElapsedMs);
        session.BeginFight(in info);
        return session.ActiveFilePath!;
    }

    [Fact]
    public void AutoHazardSensor_SuppressesUnownedTankBusterHeadmarker_WithoutSuppressingCastAoeOrUnscriptedMode()
    {
        const uint aidTankBusterHm = 198u;
        const uint aidRealCleaveCast = 25299u;

        var data = CreateGeometryData(
            geometries: new()
            {
                [aidRealCleaveCast] = new ActionGeometryInfo(CastType: 2, EffectRange: 6, XAxisModifier: 0, Range: 30, TargetArea: false, OmenId: 1)
            },
            actions: new()
            {
                [aidRealCleaveCast] = "RealCircleOnTank"
            });
        var sensor = new AutoHazardSensor(data);
        var sink = new EncounterMechanicSink();

        var playerPos = new Vector3(73f, 0f, -128f);
        var tankPos = new Vector3(76f, 0f, -126f);
        var bossPos = new Vector3(68f, 0f, -124f);
        var party = new[]
        {
            MakePartyMember(0, LocalPlayerId, playerPos, JobId.BlackMage, JobRole.MagicDps),
            MakePartyMember(1, TankId, tankPos, JobId.Warrior, JobRole.Tank)
        };
        var baseEntities = new[] { MakeAllyEntity(TankId, tankPos) };
        var player = new PlayerSnapshot(LocalPlayerId, JobId.BlackMage, 100, playerPos, 0f, 100_000u, 100_000u, 10_000u, 10_000u, InCombat: true);

        Span<HazardPrimitive> dest = new HazardPrimitive[8];
        Span<HazardMetadata> meta = new HazardMetadata[8];

        // 1. Unscripted mode (no TankBuster target registered): unowned HM 198 still emits generic 5y circle.
        var unscriptedFrame = new CombatFrame
        {
            Header = new CombatFrameHeader(10_000L, 952u, 1UL),
            Player = player,
            Party = party,
            Entities = baseEntities,
            Events = new CombatEventBatch(9_984L, 10_000L, new EventLoss(EventLossKind.Complete, null),
                new[] { new CombatEvent(CombatEventKind.Headmarker, TankId, aidTankBusterHm, 10_000L, SourceOrdinal: 1, SourceSequence: 1, TargetObjectId: TankId) })
        };
        Assert.Equal(1, sensor.SenseHazards(in unscriptedFrame, dest, meta, nowSec: 10.0f));
        Assert.Equal(aidTankBusterHm, meta[0].ActionId);

        // 2. Script emits TankBuster hint on TankId -> HM 198 is pruned and suppressed (no ghost resurrection).
        sink.BeginFrame(10.1f);
        sink.SubmitCombatHint(new CombatHintSpec
        {
            Kind = CombatHintKind.TankBuster,
            SourceEntityId = BossId,
            TargetEntityId = TankId,
            ActionOrStatusId = 25248u,
            TriggerAtSec = 13.7f,
            Severity = 4,
            HintCode = "tankbuster"
        });
        Assert.Contains(TankId, sink.ActiveTankBusterTargetIds.ToArray());

        var scriptedFrame = unscriptedFrame with
        {
            Header = new CombatFrameHeader(10_100L, 952u, 1UL),
            Events = new CombatEventBatch(10_084L, 10_100L, new EventLoss(EventLossKind.Complete, null), Array.Empty<CombatEvent>())
        };
        Assert.Equal(0, sensor.SenseHazards(in scriptedFrame, dest, meta, nowSec: 10.1f, activeTankBusterTargetIds: sink.ActiveTankBusterTargetIds));
        Assert.Equal(0, sensor.TrackedEventHazardCount);

        // Next frame after TB expiry: pruned HM must NOT resurrect.
        sink.BeginFrame(16.0f);
        Assert.Empty(sink.ActiveTankBusterTargetIds.ToArray());
        var afterExpiry = scriptedFrame with { Header = new CombatFrameHeader(16_000L, 952u, 1UL) };
        Assert.Equal(0, sensor.SenseHazards(in afterExpiry, dest, meta, nowSec: 16.0f, activeTankBusterTargetIds: sink.ActiveTankBusterTargetIds));

        // 3. Real CastStarted AoE targeting TankId during active TB hint MUST NOT be suppressed.
        sink.BeginFrame(20.0f);
        sink.SubmitCombatHint(new CombatHintSpec
        {
            Kind = CombatHintKind.TankBuster,
            SourceEntityId = BossId,
            TargetEntityId = TankId,
            ActionOrStatusId = 25248u,
            TriggerAtSec = 23.0f,
            Severity = 4,
            HintCode = "tankbuster"
        });
        var bossCastingAoe = new EntitySnapshot(
            BossId, 9020u, CombatEntityCategory.Hostile, bossPos, 4f, 0f, null, true, aidRealCleaveCast, 3_000L,
            false, true, false, true, 1_000_000u, 1_000_000u, 0u, 0u, TankId)
        {
            CastTargetObjectId = TankId,
            ObjectKind = EntityObjectKind.BattleNpc
        };
        var aoeOnTankFrame = new CombatFrame
        {
            Header = new CombatFrameHeader(20_000L, 952u, 1UL),
            Player = player,
            Party = party,
            Entities = new[] { MakeAllyEntity(TankId, tankPos), bossCastingAoe },
            Events = new CombatEventBatch(19_984L, 20_000L, new EventLoss(EventLossKind.Complete, null), Array.Empty<CombatEvent>())
        };
        Assert.Equal(1, sensor.SenseHazards(in aoeOnTankFrame, dest, meta, nowSec: 20.0f, activeTankBusterTargetIds: sink.ActiveTankBusterTargetIds));
        Assert.Equal(aidRealCleaveCast, meta[0].ActionId);
        Assert.Equal(HazardSourceKind.AutoCast, meta[0].Source);
    }

    [Fact]
    public void EncounterMechanicSink_ExtendsKnownRaidwideGraceWindowTo4Seconds()
    {
        var sink = new EncounterMechanicSink();
        sink.BeginFrame(10.0f);
        sink.SubmitCombatHint(new CombatHintSpec
        {
            Kind = CombatHintKind.Raidwide,
            SourceEntityId = BossId,
            ActionOrStatusId = 47557u,
            TriggerAtSec = 10.0f,
            Severity = 3,
            HintCode = "raidwide"
        });

        // Still active at +3.5s (covers delayed resolve & multi-hit finishers past the old 2.0s window).
        sink.BeginFrame(13.5f);
        Assert.Contains(47557u, sink.KnownRaidwideActionIds.ToArray());

        // Expires cleanly after +4.0s.
        sink.BeginFrame(14.1f);
        Assert.DoesNotContain(47557u, sink.KnownRaidwideActionIds.ToArray());
    }

    [Fact]
    public void MechanicsUnplannedHitTracker_CorrelatesDelayedDebuffs_WhilePreservingStandaloneDebuffs()
    {
        const uint aidRaidwide = 25245u;
        const uint aidUnplannedHit = 25237u;
        const uint sidBurn = 2082u;
        const uint sidVulnUp = 1789u;
        const uint sidStandalone = 1999u;

        var data = CreateGeometryData(
            actions: new()
            {
                [aidRaidwide] = "DhrupadFire",
                [aidUnplannedHit] = "ManusyaFira"
            },
            statuses: new()
            {
                [sidBurn] = "Burns",
                [sidVulnUp] = "VulnerabilityUp",
                [sidStandalone] = "StandaloneDoom"
            });

        var tracker = new MechanicsUnplannedHitTracker(data);
        var clock = new TestClock();
        using var session = new CombatLogSession(_tempDir, "1.7.0-test", clock);
        CombatLog.SetCurrent(session);
        var path = BeginFight(session, clock);

        var player = new PlayerSnapshot(LocalPlayerId, JobId.BlackMage, 100, Vector3.Zero, 0f, 100_000u, 100_000u, 10_000u, 10_000u, InCombat: true);
        var baseCtx = new UnplannedHitContext
        {
            PlayerThoughtSafe = true,
            ControlMovement = true,
            Arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f)
        };

        // 1. Expected raidwide hit followed +833ms by Burn debuff from same source -> both suppressed (0 unplanned hits).
        var f1 = new CombatFrame
        {
            Header = new CombatFrameHeader(68_589L, 952u, 1UL),
            Player = player,
            Events = new CombatEventBatch(68_573L, 68_589L, new EventLoss(EventLossKind.Complete, null), new CombatEvent[]
            {
                new(CombatEventKind.ActionEffect, HelperId, aidRaidwide, 68_589L, 1, 1, TargetObjectId: LocalPlayerId, AuxiliaryValue: 8_862u)
            })
        };
        var ctxRaidwide = baseCtx with { NowSec = 68.589f, KnownRaidwideActionIds = [aidRaidwide] };
        tracker.ObserveFrame(in f1, in ctxRaidwide);

        var f2 = f1 with
        {
            Header = new CombatFrameHeader(69_422L, 952u, 1UL),
            Events = new CombatEventBatch(69_406L, 69_422L, new EventLoss(EventLossKind.Complete, null), new CombatEvent[]
            {
                new(CombatEventKind.StatusApplied, HelperId, sidBurn, 69_422L, 1, 2, TargetObjectId: LocalPlayerId, AuxiliaryValue: 1u)
            })
        };
        tracker.ObserveFrame(in f2, baseCtx with { NowSec = 69.422f });
        Assert.Equal(0, tracker.TotalHitCount);

        // 2. Unplanned damage hit followed +637ms by VulnUp from same source -> annotated followup_status_of_hit (parentActionId/parentDeltaMs), both tracked.
        var f3 = f1 with
        {
            Header = new CombatFrameHeader(89_650L, 952u, 1UL),
            Events = new CombatEventBatch(89_634L, 89_650L, new EventLoss(EventLossKind.Complete, null), new CombatEvent[]
            {
                new(CombatEventKind.ActionEffect, BossId, aidUnplannedHit, 89_650L, 1, 3, TargetObjectId: LocalPlayerId, AuxiliaryValue: 20_896u)
            })
        };
        tracker.ObserveFrame(in f3, baseCtx with { NowSec = 89.650f });

        var f4 = f1 with
        {
            Header = new CombatFrameHeader(90_287L, 952u, 1UL),
            Events = new CombatEventBatch(90_271L, 90_287L, new EventLoss(EventLossKind.Complete, null), new CombatEvent[]
            {
                new(CombatEventKind.StatusApplied, BossId, sidVulnUp, 90_287L, 1, 4, TargetObjectId: LocalPlayerId, AuxiliaryValue: 1u)
            })
        };
        tracker.ObserveFrame(in f4, baseCtx with { NowSec = 90.287f });
        Assert.Equal(2, tracker.TotalHitCount);

        // 3. Standalone debuff (>1.5s later, no preceding hit in window) -> still flagged untracked_no_cast, TotalHitCount becomes 3.
        var f5 = f1 with
        {
            Header = new CombatFrameHeader(95_000L, 952u, 1UL),
            Events = new CombatEventBatch(94_984L, 95_000L, new EventLoss(EventLossKind.Complete, null), new CombatEvent[]
            {
                new(CombatEventKind.StatusApplied, BossId, sidStandalone, 95_000L, 1, 5, TargetObjectId: LocalPlayerId, AuxiliaryValue: 1u)
            })
        };
        tracker.ObserveFrame(in f5, baseCtx with { NowSec = 95.000f });
        Assert.Equal(3, tracker.TotalHitCount);

        session.EndFight(CombatEndReason.CombatEnded);

        var hits = ReadJsonlRecords(path)
            .Where(r => r.GetProperty("ev").GetString() == "trust.hit.unplanned")
            .ToArray();
        Assert.Equal(3, hits.Length);

        var dParent = hits[0].GetProperty("d");
        Assert.Equal(aidUnplannedHit, dParent.GetProperty("actionId").GetUInt32());

        var dFollowup = hits[1].GetProperty("d");
        Assert.Equal("followup_status_of_hit", dFollowup.GetProperty("coverage").GetString());
        Assert.Equal(aidUnplannedHit, dFollowup.GetProperty("parentActionId").GetUInt32());
        Assert.Equal(637L, dFollowup.GetProperty("parentDeltaMs").GetInt64());

        var dStandalone = hits[2].GetProperty("d");
        Assert.Equal("untracked_no_cast", dStandalone.GetProperty("coverage").GetString());
        Assert.Equal(sidStandalone, dStandalone.GetProperty("actionId").GetUInt32());
    }
}
