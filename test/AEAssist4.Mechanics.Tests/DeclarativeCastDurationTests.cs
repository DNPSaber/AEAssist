using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

/// <summary>
/// 回归测试：声明式引擎 <c>CastStarted</c> 规则优先采用施法者实时剩余读条时长，
/// 并在施法尚未结束前按实时读条持续延展，避免 5s 读条因默认 <c>durationSec=4</c> 提前消失。
/// </summary>
public sealed class DeclarativeCastDurationTests
{
    private const uint TestActionId = 38518u;
    private const ulong CasterId = 1073762146UL;

    [Fact]
    public void CastStartedPrefersLiveActorCastRemainingOverShorterRuleDuration()
    {
        var engine = new DeclarativeEncounterEngine(CreateSingleCastRuleDoc(defaultDurationSec: 4f));
        var sink = new RecordingMechanicSink();

        var caster = MakeCaster(isCasting: true, actionId: TestActionId, remainingSec: 5.0f, totalSec: 5.0f);
        var worldStart = MakeWorld(nowSec: 10.0f, [caster]);
        var frameStart = MakeFrame(10_000L, new CombatEvent(CombatEventKind.CastStarted, CasterId, TestActionId, 10_000L, 1, 1UL));

        engine.ProcessFrame(in frameStart, in worldStart);
        engine.Emit(in worldStart, sink);

        var hazard = Assert.Single(sink.Hazards);
        Assert.InRange(hazard.EndSec, 14.99f, 15.01f);
        Assert.InRange(hazard.StartSec, 14.64f, 14.66f);

        // At t + 4.5s (past default durationSec=4), caster is still casting with 0.5s remaining.
        sink.Clear();
        var casterLate = MakeCaster(isCasting: true, actionId: TestActionId, remainingSec: 0.5f, totalSec: 5.0f);
        var worldLate = MakeWorld(nowSec: 14.5f, [casterLate]);
        var frameLate = MakeFrame(14_500L);
        engine.ProcessFrame(in frameLate, in worldLate);
        engine.Emit(in worldLate, sink);

        Assert.Equal(1, engine.ActiveEffectCount);
        Assert.Single(sink.Hazards);

        // CastFinished removes the effect immediately.
        sink.Clear();
        var casterDone = MakeCaster(isCasting: false, actionId: 0u, remainingSec: 0f, totalSec: 0f);
        var worldDone = MakeWorld(nowSec: 15.0f, [casterDone]);
        var frameDone = MakeFrame(15_000L, new CombatEvent(CombatEventKind.CastFinished, CasterId, TestActionId, 15_000L, 1, 2UL));
        engine.ProcessFrame(in frameDone, in worldDone);
        engine.Emit(in worldDone, sink);

        Assert.Equal(0, engine.ActiveEffectCount);
        Assert.Empty(sink.Hazards);
    }

    [Fact]
    public void ActiveCastEffectExtendsEndSecWhenInitialCastDurationWasFallbackOrLagged()
    {
        var engine = new DeclarativeEncounterEngine(CreateSingleCastRuleDoc(defaultDurationSec: 4f));
        var sink = new RecordingMechanicSink();

        // CastStarted arrives before entity cast-time fields populate -> falls back to durationSec=4f (EndSec=14f).
        var unpopulatedCaster = MakeCaster(isCasting: false, actionId: 0u, remainingSec: 0f, totalSec: 0f);
        var world0 = MakeWorld(nowSec: 10.0f, [unpopulatedCaster]);
        var frame0 = MakeFrame(10_000L, new CombatEvent(CombatEventKind.CastStarted, CasterId, TestActionId, 10_000L, 1, 1UL));
        engine.ProcessFrame(in frame0, in world0);
        engine.Emit(in world0, sink);

        var initial = Assert.Single(sink.Hazards);
        Assert.InRange(initial.EndSec, 13.99f, 14.01f);

        // Next frame: caster reports live 4.8s remaining at t=10.2s -> EndSec extends to 15.0s.
        sink.Clear();
        var liveCaster = MakeCaster(isCasting: true, actionId: TestActionId, remainingSec: 4.8f, totalSec: 5.0f);
        var world1 = MakeWorld(nowSec: 10.2f, [liveCaster]);
        var frame1 = MakeFrame(10_200L);
        engine.ProcessFrame(in frame1, in world1);
        engine.Emit(in world1, sink);

        var extended = Assert.Single(sink.Hazards);
        Assert.InRange(extended.EndSec, 14.99f, 15.01f);
        Assert.InRange(extended.StartSec, 14.64f, 14.66f);

        // At t=14.5s (past original 14.0s fallback), effect stays active while caster is still casting.
        sink.Clear();
        var lateCaster = MakeCaster(isCasting: true, actionId: TestActionId, remainingSec: 0.5f, totalSec: 5.0f);
        var worldLate = MakeWorld(nowSec: 14.5f, [lateCaster]);
        var frameLate = MakeFrame(14_500L);
        engine.ProcessFrame(in frameLate, in worldLate);
        engine.Emit(in worldLate, sink);

        Assert.Equal(1, engine.ActiveEffectCount);
        Assert.Single(sink.Hazards);

        // Once caster stops casting and clock passes EndSec + 0.1s, effect expires cleanly.
        sink.Clear();
        var idleCaster = MakeCaster(isCasting: false, actionId: 0u, remainingSec: 0f, totalSec: 0f);
        var worldExpired = MakeWorld(nowSec: 15.2f, [idleCaster]);
        var frameExpired = MakeFrame(15_200L);
        engine.ProcessFrame(in frameExpired, in worldExpired);
        engine.Emit(in worldExpired, sink);

        Assert.Equal(0, engine.ActiveEffectCount);
        Assert.Empty(sink.Hazards);
    }

    [Fact]
    public void CastStartedUsesShorterLiveCastRemainingWhenCastIsFasterThanDefaultDuration()
    {
        var engine = new DeclarativeEncounterEngine(CreateSingleCastRuleDoc(defaultDurationSec: 4f));
        var sink = new RecordingMechanicSink();

        var fastCaster = MakeCaster(isCasting: true, actionId: TestActionId, remainingSec: 2.0f, totalSec: 2.0f);
        var world = MakeWorld(nowSec: 5.0f, [fastCaster]);
        var frame = MakeFrame(5_000L, new CombatEvent(CombatEventKind.CastStarted, CasterId, TestActionId, 5_000L, 1, 1UL));

        engine.ProcessFrame(in frame, in world);
        engine.Emit(in world, sink);

        var hazard = Assert.Single(sink.Hazards);
        Assert.InRange(hazard.EndSec, 6.99f, 7.01f);
        Assert.InRange(hazard.StartSec, 6.64f, 6.66f);
    }

    private static DutyMechanicsDocument CreateSingleCastRuleDoc(float defaultDurationSec) => new()
    {
        DutyKey = "d05origenics",
        TerritoryId = 1208u,
        Stages =
        [
            new MechanicStageDef
            {
                StageId = "d051herpekaris",
                Rules =
                [
                    new MechanicRuleDef
                    {
                        RuleId = "d051herpekaris_selftargetedaoe_38518",
                        Trigger = new MechanicTriggerDef
                        {
                            Kind = MechanicTriggerKind.CastStarted,
                            Id = TestActionId
                        },
                        Action = MechanicActionKind.Hazard,
                        Shape = MechanicShapeKind.Circle,
                        OriginSource = MechanicOriginSource.SourceActor,
                        Param1 = 6f,
                        DurationSec = defaultDurationSec,
                        DangerWeight = 2f
                    }
                ]
            }
        ]
    };

    private static EncounterActor MakeCaster(bool isCasting, uint actionId, float remainingSec, float totalSec) => new()
    {
        EntityId = CasterId,
        PositionYalms = new Vector3(-88f, -120f, -180f),
        IsCasting = isCasting,
        CastActionId = actionId,
        CastRemainingSec = remainingSec,
        CastTotalSec = totalSec
    };

    private static EncounterWorldView MakeWorld(float nowSec, EncounterActor[] actors) => new()
    {
        NowSec = nowSec,
        Actors = actors,
        RunState = new EncounterRunState()
    };

    private static CombatFrame MakeFrame(long sampledAtMs, params CombatEvent[] events) => new()
    {
        Header = new CombatFrameHeader { SampledAtMs = sampledAtMs },
        Events = events.Length > 0
            ? new CombatEventBatch(sampledAtMs - 16L, sampledAtMs, new EventLoss(EventLossKind.Complete, null), events)
            : default
    };
}
