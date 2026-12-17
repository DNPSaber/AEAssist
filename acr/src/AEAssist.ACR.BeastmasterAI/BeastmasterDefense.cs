using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist.ACR.BeastmasterAI.BeastmasterPolicy;
using static AEAssist4.Jobs.Beastmaster.BeastmasterActions;
using static AEAssist4.Jobs.Beastmaster.BeastmasterJobFacts;

namespace AEAssist.ACR.BeastmasterAI;

/// <summary>响应宿主识别的伤害与按血量使用同调借用/本能防护。</summary>
internal sealed class BeastmasterDefense
{
    private const long MitigationApplicationMs = 650;
    private const long SignaturePendingGraceMs = 1_500;
    private static readonly ActionCatalogKey[] SignatureMoveKeys = [SignatureMove.Key];
    private static readonly uint[] InstinctualAxeFollowUpIds =
    [
        MountainBuster.CanonicalId,
        MountainBuster.AoeReplacementId,
        ColdWind.CanonicalId,
        ColdWind.AoeReplacementId,
        SpinningAxe.CanonicalId,
        SpinningAxe.AoeReplacementId,
        GaleAxe.CanonicalId,
        GaleAxe.AoeReplacementId,
    ];

    private long? _impactAtMs;
    private long _impactRecordedAtSampleMs = long.MinValue;
    private long _lastBeastTechAtMs = long.MinValue;
    private BeastmasterAffinity _lastAffinity;
    private long _confirmedSignatureSequence;
    private FrameSliceMemo<EntitySnapshot, DungeonPackMetrics> _packMemo;
    private BurstAnchorTracker _burstAnchor;

    public void Reset()
    {
        _impactAtMs = null;
        _impactRecordedAtSampleMs = long.MinValue;
        _lastBeastTechAtMs = long.MinValue;
        _lastAffinity = BeastmasterAffinity.None;
        _confirmedSignatureSequence = 0;
        _packMemo.Reset();
        _burstAnchor.Reset();
    }

    internal DungeonPackMetrics MeasurePack(ICombatFrame frame, in EntitySnapshot target)
    {
        if (!DungeonTrashQuery.IsDungeonTrash(frame, in target))
            return new(false, 0, 100f, 100f);

        return FrameMemo.GetDungeonPack(ref _packMemo, frame, in target);
    }

    /// <summary>读取以最近已观测爆发为锚点的相对爆发时钟（零堆分配）。</summary>
    public BurstRelativeClock ReadBurstClock(
        ICombatFrame frame,
        AcrTimelineView? timeline,
        long timelineNowMs,
        long activeRaidRemainingMs,
        long? raidExpectedInMs,
        bool ownAnchorActive) =>
        _burstAnchor.Read(
            frame,
            timeline,
            timelineNowMs,
            activeRaidRemainingMs,
            raidExpectedInMs,
            ownAnchorActive);

    public void Observe(ICombatFrame frame, AcrTimelineView? timeline = null)
    {
        if (frame.Encounter.InCombat != true || frame.Player.IsDead == true
            || frame.Encounter.DutyState == DutyState.Complete || frame.Encounter.IsBetweenAreas == true)
        {
            Reset();
            return;
        }

        var inBurstSignal = HasActiveAffinity(frame, frame.JobGauge?.Beastmaster)
            || RaidBuffQuery.ActiveRemainingMs(frame, null, excludePlayerSource: false) > 0
            || (timeline is { HasBurstWindows: true } && timeline.CurrentAllowedBurstEndMs(TimelineNowMs(frame)) is not null);
        _burstAnchor.Observe(frame, inBurstSignal);

        if (_lastBeastTechAtMs != long.MinValue && frame.Header.SampledAtMs < _lastBeastTechAtMs)
            _lastBeastTechAtMs = long.MinValue;
        if (FrameQuery.RecentlyUsedAction(frame, BeastTech.Key, NormalRecastMs)
            && (_lastBeastTechAtMs == long.MinValue || frame.Header.SampledAtMs - _lastBeastTechAtMs > NormalRecastMs))
            _lastBeastTechAtMs = frame.Header.SampledAtMs;

        if (!frame.AutoMitigationEnabled || _impactAtMs <= frame.Header.SampledAtMs)
            _impactAtMs = null;

        var currentAffinity = ResolveAffinity(frame, frame.JobGauge?.Beastmaster?.CurrentAffinity ?? BeastmasterAffinity.None);
        if (currentAffinity != _lastAffinity)
        {
            if (FrameQuery.TryFindLatestActiveAction(in frame, SignatureMoveKeys, SignaturePendingGraceMs, out var latestSig))
                _confirmedSignatureSequence = Math.Max(_confirmedSignatureSequence, latestSig.Sequence);
            _lastAffinity = currentAffinity;
        }
    }

    public bool IsSignatureMovePending(ICombatFrame frame, BeastmasterGauge? gauge)
    {
        if (!PendingEffectQuery.IsTransitionPending(frame, SignatureMove.Key, SignaturePendingGraceMs, InstinctualAxeFollowUpIds))
            return false;

        if (!HasActiveAffinity(frame, gauge))
            return true;

        return FrameQuery.TryFindLatestActiveAction(in frame, SignatureMoveKeys, SignaturePendingGraceMs, out var latest)
            && latest.Sequence > _confirmedSignatureSequence;
    }

    public bool CanUseAutoBeastTech(ICombatFrame frame) =>
        frame.Encounter.InCombat == true
        && HasAnyBorrowedInstinct(frame)
        && !SkinCovers(frame, 0)
        && !FrameQuery.RecentlyUsedAction(frame, BeastTech.Key, BeastSkinDurationMs)
        && (_lastBeastTechAtMs == long.MinValue || frame.Header.SampledAtMs - _lastBeastTechAtMs >= BeastSkinDurationMs);

    // 借用是能力技，防御本能对应的魔兽技只能在后续 GCD 窗口提交。
    public bool ShouldUseBeastTech(ICombatFrame frame)
    {
        if (!frame.AutoMitigationEnabled || frame.Encounter.InCombat != true || !HasDefensiveInstinct(frame))
            return false;

        var remaining = (_impactAtMs - frame.Header.SampledAtMs).GetValueOrDefault();
        if (remaining > MitigationApplicationMs + (frame.ExecutionWindow.GcdRemainingMs ?? 0))
            return !SkinCovers(frame, remaining);

        return FrameQuery.HpPercent(frame.Player) is <= 65 && !SkinCovers(frame, 0);
    }

    public static ResolverResult? Personal(ICombatFrame frame)
    {
        if (!frame.AutoMitigationEnabled || FrameQuery.HpPercent(frame.Player) is not { } hp || hp > 65)
            return null;

        if (HasStatus(frame, BeastSkinStatus) || HasStatus(frame, BugSkinStatus) || HasStatus(frame, ScaleSkinStatus))
            return null;

        if (frame.JobGauge?.Beastmaster is { ActiveBattlehorn: > 0 }
            && CanSpendKinship(frame)
            && NeedsDefensiveBorrow(frame)
            && Ready(frame, Borrow))
        {
            return SelfOgcd(Borrow);
        }

        return null;
    }

    public MitigationAction? Mitigation(ICombatFrame frame, ICallbackContext context, MitigationRequest request)
    {
        if (frame.Header.SampledAtMs != _impactRecordedAtSampleMs
            && _impactAtMs is { } prevImpact
            && prevImpact <= frame.Header.SampledAtMs)
        {
            _impactAtMs = null;
        }

        var remaining = request.ImpactAtMs - frame.Header.SampledAtMs;
        if (remaining <= MitigationApplicationMs || !TryLevel(frame, out var level)
            || !RangedMitigationQuery.TargetsLocalPlayer(frame, in request)
            || level < BeastTechLevel || SkinCovers(frame, remaining))
            return null;

        if (frame.Header.SampledAtMs != _impactRecordedAtSampleMs
            || _impactAtMs is not { } existing
            || request.ImpactAtMs < existing)
        {
            _impactAtMs = request.ImpactAtMs;
        }
        _impactRecordedAtSampleMs = frame.Header.SampledAtMs;
        if (level >= BorrowLevel
            && frame.JobGauge?.Beastmaster is { ActiveBattlehorn: > 0 }
            && CanSpendKinship(frame)
            && NeedsDefensiveBorrow(frame)
            && Ready(frame, Borrow))
        {
            return new(Borrow.Key, ActionTarget.Self);
        }

        return null;
    }

    internal static bool SkinCovers(ICombatFrame frame, long remaining)
    {
        var self = frame.Player.ObjectId;
        return RangedMitigationQuery.IsStatusCoveringImpact(frame, self, BeastSkinStatus, remaining)
            || RangedMitigationQuery.IsStatusCoveringImpact(frame, self, BugSkinStatus, remaining)
            || RangedMitigationQuery.IsStatusCoveringImpact(frame, self, ScaleSkinStatus, remaining);
    }

    internal static bool IsDefensiveHornConfigured(ICombatFrame frame) =>
        frame.JobGauge?.Beastmaster is { ActiveBattlehorn: 1 or 2 };

    internal static bool NeedsDefensiveBorrow(ICombatFrame frame) =>
        !HasDefensiveInstinct(frame)
        && (IsDefensiveHornConfigured(frame) || !HasAnyBorrowedInstinct(frame));

    internal static bool HasDefensiveInstinct(ICombatFrame frame) =>
        HasStatus(frame, InstinctBeastStatus)
        || HasStatus(frame, InstinctBugStatus)
        || HasStatus(frame, InstinctScaleStatus);

    internal static bool HasAnyBorrowedInstinct(ICombatFrame frame) =>
        HasStatus(frame, InstinctBeastStatus)
        || HasStatus(frame, InstinctBugStatus)
        || HasStatus(frame, InstinctWingStatus)
        || HasStatus(frame, InstinctPlantStatus)
        || HasStatus(frame, InstinctAquaticStatus)
        || HasStatus(frame, InstinctScaleStatus)
        || HasStatus(frame, InstinctCursedStatus)
        || HasStatus(frame, InstinctUndeadStatus);
}
