using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.BlueMage.BlueMageActions;
using static AEAssist4.Jobs.BlueMage.BlueMageJobFacts;

namespace AEAssist.ACR.BlueMageAI;

/// <summary>团伤优先昏乱，无法使用时将预计命中时刻交给 GCD lane 判断哥布防御。</summary>
internal sealed class BlueMageMitigation
{
    private const long MinimumCastMitigationLeadMs = 2_200;
    private long? _impactAtMs;
    private long _impactRecordedAtSampleMs = long.MinValue;
    private ulong _caster;

    public void Reset()
    {
        _impactAtMs = null;
        _impactRecordedAtSampleMs = long.MinValue;
        _caster = 0;
    }

    public MitigationAction? Select(ICombatFrame frame, ICallbackContext context, MitigationRequest request)
    {
        if (frame.Header.SampledAtMs != _impactRecordedAtSampleMs
            && _impactAtMs is { } prevImpact
            && prevImpact <= frame.Header.SampledAtMs)
        {
            _impactAtMs = null;
            _caster = 0;
        }

        if (!RangedMitigationQuery.TryTimeToImpactMs(frame, in request, out var remaining)
            || remaining <= CasterMitigationQuery.MitigationApplicationMs
            || !BlueMagePolicy.TryLevel(frame, out var level)
            || Covered(frame, request.CasterObjectId, remaining))
        {
            return null;
        }

        var addlePending = PendingEffectQuery.IsActionOnDebounce(frame, Addle.Key, 1_500, request.CasterObjectId);
        if (level >= AddleLevel
            && !addlePending
            && CasterMitigationQuery.TrySelectAddle(frame, in request, in Addle, AddleStatus, AttackRange, out var addle))
        {
            return addle;
        }

        var available = remaining - (frame.ExecutionWindow.GcdRemainingMs ?? 0);
        if (addlePending
            || available <= CasterMitigationQuery.MitigationApplicationMs || request.MarkerKind == DamageMarkerKind.TankBuster
            || !BlueMagePolicy.Ready(frame, Gobskin, forecast: true)
            || FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, GobskinStatus) is > 0)
            return null;

        if (frame.Header.SampledAtMs != _impactRecordedAtSampleMs
            || _impactAtMs is not { } existing
            || request.ImpactAtMs < existing)
        {
            _impactAtMs = request.ImpactAtMs;
            _caster = request.CasterObjectId;
        }
        _impactRecordedAtSampleMs = frame.Header.SampledAtMs;
        // 正常穿插窗结束后往往已不足两秒读条。复活优先，且不预支尚未生效的即刻咏唱。
        if (!CanCastGobskin(frame, available)
            && !frame.HoldCasts
            && level >= SwiftcastLevel && BlueMagePolicy.Ready(frame, Swiftcast)
            && !BlueMageHealing.NeedsSwiftcastForRaise(frame)
            && !BlueMagePolicy.HasStatus(frame, WaningNocturneStatus)
            && (BlueMagePolicy.IsRecentlyFinishedPhantomFlurry(frame)
                || !ChannelGuard.IsChannelingOrStarting(frame, PhantomFlurryStatus, PhantomFlurry.Key)))
            return new(Swiftcast.Key, ActionTarget.Self);
        return null;
    }

    public bool ShouldUseGobskin(ICombatFrame frame)
    {
        return _impactAtMs is { } impact
            && frame.AutoMitigationEnabled
            && CanCastGobskin(frame, impact - frame.Header.SampledAtMs - (frame.ExecutionWindow.GcdRemainingMs ?? 0))
            && !Covered(frame, _caster, impact - frame.Header.SampledAtMs)
            && BlueMagePolicy.Ready(frame, Gobskin)
            && FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, GobskinStatus) is not > 0;
    }

    private static bool CanCastGobskin(ICombatFrame frame, long available) =>
        BlueMagePolicy.HasStatus(frame, SwiftcastStatus)
            ? available > CasterMitigationQuery.MitigationApplicationMs
            : !FrameQuery.CannotHardcast(frame) && available >= MinimumCastMitigationLeadMs;

    private static bool Covered(ICombatFrame frame, ulong caster, long remaining) =>
        RangedMitigationQuery.IsStatusCoveringImpact(frame, caster, AddleStatus, remaining)
        || RangedMitigationQuery.IsStatusCoveringImpact(frame, frame.Player.ObjectId, DiamondbackStatus, remaining)
        || RangedMitigationQuery.IsStatusCoveringImpact(frame, frame.Player.ObjectId, GobskinStatus, remaining);
}
