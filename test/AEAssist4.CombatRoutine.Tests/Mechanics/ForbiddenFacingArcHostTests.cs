using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Mechanics;

/// <summary>任意禁止朝向弧段（SubmitForbiddenFacingArc）在 Sink 与安全朝向求解器中的集成测试。</summary>
public sealed class ForbiddenFacingArcHostTests
{
    [Fact]
    public void EncounterMechanicSink_TimeShiftsCapsAndResetsForbiddenFacingArcs()
    {
        var sink = new EncounterMechanicSink();
        sink.BeginFrame(nowSec: 10f);
        sink.SetEncounterTimeOffset(5f);

        sink.SubmitForbiddenFacingArc(new ForbiddenFacingArc
        {
            CenterAngleRad = 0f,
            HalfAngleRad = MathF.PI / 3f,
            ActivateAtSec = 5.2f, // 偏移后 = 10.2s，落在默认 0.30s pre-lock 窗口内
            ExpireAtSec = 6.5f,   // 偏移后 = 11.5s
            IsReturnStun = false,
        });

        Assert.True(sink.ForbiddenDirectionsActive);
        Assert.True(sink.SuppressTargetFacingActions);
        Assert.Equal(1, sink.ForbiddenFacingArcs.Length);
        Assert.Equal(10.2f, sink.ForbiddenFacingArcs[0].ActivateAtSec, precision: 3);
        Assert.Equal(11.5f, sink.ForbiddenFacingArcs[0].ExpireAtSec, precision: 3);

        // 超过 MaxForbiddenFacingArcs 后静默截断，不越界。
        for (var i = 0; i < EncounterMechanicSink.MaxForbiddenFacingArcs + 4; i++)
        {
            sink.SubmitForbiddenFacingArc(new ForbiddenFacingArc
            {
                CenterAngleRad = 1f,
                HalfAngleRad = 0.2f,
                ActivateAtSec = 50f,
                ExpireAtSec = 52f,
            });
        }
        Assert.Equal(EncounterMechanicSink.MaxForbiddenFacingArcs, sink.ForbiddenFacingArcs.Length);

        sink.BeginFrame(nowSec: 20f);
        Assert.Equal(0, sink.ForbiddenFacingArcs.Length);
        Assert.False(sink.ForbiddenDirectionsActive);
        Assert.False(sink.SuppressTargetFacingActions);
    }

    [Fact]
    public void EncounterMechanicSink_DoesNotSuppressTargetFacingOutsidePreLockWindow()
    {
        var sink = new EncounterMechanicSink();
        sink.BeginFrame(nowSec: 1f);

        sink.SubmitForbiddenFacingArc(new ForbiddenFacingArc
        {
            CenterAngleRad = 0f,
            HalfAngleRad = MathF.PI / 4f,
            ActivateAtSec = 10f,
            ExpireAtSec = 11f,
            IsReturnStun = false,
        });

        Assert.True(sink.ForbiddenDirectionsActive);
        Assert.False(sink.SuppressTargetFacingActions);
        Assert.Equal(1, sink.ForbiddenFacingArcs.Length);
    }

    [Fact]
    public void SyncRealtimeGuard_SolvesMinimumSafeFacingOutsideSubmittedForbiddenArcs()
    {
        var sink = new EncounterMechanicSink();
        sink.BeginFrame(nowSec: 5.0f);
        sink.SubmitForbiddenFacingArc(new ForbiddenFacingArc
        {
            CenterAngleRad = 0f,
            HalfAngleRad = MathF.PI / 2f,
            ActivateAtSec = 5.2f,
            ExpireAtSec = 6.0f,
            IsReturnStun = false,
        });

        var budget = LatencyBudgetModel.Default;
        var locked = SyncRealtimeGuard.TrySolveMinimumSafeFacing(
            currentFacingRad: 0.1f,
            nowSec: 5.0f,
            in budget,
            sink.ForbiddenFacingArcs,
            ReadOnlySpan<ForbiddenFacingArc>.Empty,
            out var safeFacingRad);

        Assert.True(locked);
        var distFromForbiddenCenter = MathF.Abs(MechanicsMath.WrapAngleRad(safeFacingRad - 0f));
        Assert.True(distFromForbiddenCenter >= MathF.PI / 2f - 1e-3f);
    }
}
