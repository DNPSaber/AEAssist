using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.TargetSelector;

namespace AEAssist4.Mechanics;

/// <summary>EncounterMechanicSink 单帧危险、场地、目标、提示提交与指纹辅助分部。</summary>
public sealed partial class EncounterMechanicSink
{
    // 本帧最近一次提交的追踪/尾波危险截止时刻（用于禁止魔纹步在活跃地火追踪期间误回跳）。
    private float _trailingWaveHazardUntilSec = float.NegativeInfinity;

    /// <summary>当前帧是否存在活跃追踪/尾波（地火追踪/连爆）危险。</summary>
    internal bool HasActiveTrailingOrChasingHazard(float nowSec) =>
        _trailingWaveCount > 0
        || (float.IsFinite(_trailingWaveHazardUntilSec) && nowSec <= _trailingWaveHazardUntilSec);

    /// <inheritdoc />
    public void SubmitHazard(in HazardSpec hazard)
    {
        if (_hazardCount >= _hazards.Length)
            return;

        if (_timeOffsetSec == 0f)
        {
            AddHazardCore(in hazard);
            return;
        }

        var shifted = hazard with
        {
            StartSec = ShiftTime(hazard.StartSec),
            EndSec = ShiftTime(hazard.EndSec),
            BlinkBarrier = ShiftBarrier(hazard.BlinkBarrier),
            MotionRefSec = hazard.IsMovingOrRotating ? ShiftTime(hazard.MotionRefSec) : hazard.MotionRefSec,
            ActionEffectConfirmedAtSec = ShiftOptionalTime(hazard.ActionEffectConfirmedAtSec)
        };
        AddHazardCore(in shifted);
    }

    private BlinkBarrier ShiftBarrier(BlinkBarrier barrier) => barrier.IsDefined
        ? new BlinkBarrier(ShiftTime(barrier.StartSec), ShiftTime(barrier.EndSec))
        : default;

    /// <summary>带当前帧快照上下文的 <see cref="BeginFrame(float)"/>，启用 TargetPartyMask 本地玩家过滤与搭档坐标解析。</summary>
    public void BeginFrame(float nowSec, in CombatFrame frame)
    {
        BeginFrame(nowSec);
        var selfId = frame.Player.ObjectId;
        _localPlayerEntityId = selfId;
        var slot = -1;
        var pCount = 0;
        var partySpan = frame.Party.Span;
        for (var i = 0; i < partySpan.Length && pCount < _framePartyEntityIds.Length; i++)
        {
            ref readonly var member = ref partySpan[i];
            if (member.ObjectId == 0UL)
                continue;
            if (member.ObjectId == selfId)
                slot = pCount;
            _framePartyEntityIds[pCount] = member.ObjectId;
            _framePartyPositions[pCount] = member.PositionYalms is { } mp
                ? new Vector2(mp.X, mp.Z)
                : (member.ObjectId == selfId && frame.Player.PositionYalms is { } pp ? new Vector2(pp.X, pp.Z) : default);
            pCount++;
        }

        if (slot < 0 && selfId != 0UL && pCount < _framePartyEntityIds.Length)
        {
            slot = pCount;
            _framePartyEntityIds[pCount] = selfId;
            _framePartyPositions[pCount] = frame.Player.PositionYalms is { } pp ? new Vector2(pp.X, pp.Z) : default;
            pCount++;
        }

        _localPlayerSlot = slot;
        _framePartyCount = pCount;
    }

    private bool ExcludesLocalPlayer(PartyBitMask mask) =>
        !mask.IsEmpty && _localPlayerSlot >= 0 && !mask.Has(_localPlayerSlot);

    private bool TryResolveFramePartyPos(ulong entityId, out Vector2 posXZ)
    {
        if (entityId != 0UL)
        {
            for (var i = 0; i < _framePartyCount; i++)
            {
                if (_framePartyEntityIds[i] == entityId)
                {
                    posXZ = _framePartyPositions[i];
                    return posXZ != Vector2.Zero;
                }
            }
        }
        posXZ = default;
        return false;
    }

    private void AddHazardCore(in HazardSpec hazard)
    {
        if (hazard.ActionId != 0u)
            RegisterEngineOwnedActionId(hazard.ActionId);

        if (_hazardCount >= _hazards.Length || ExcludesLocalPlayer(hazard.TargetPartyMask))
            return;

        var actionId = hazard.ActionId != 0u ? hazard.ActionId : MatchRegisteredActionId(hazard.Id);
        var resolvedId = DisambiguateHazardId(hazard.Id);
        _hazards[_hazardCount] = hazard.ToPrimitive() with
        {
            Id = resolvedId,
            ActionId = actionId,
            SourceKind = _activeSource,
            KnockbackDependent = hazard.KnockbackDependent
        };
        _hazardCount++;
        if (hazard.IsTrailingWave && float.IsFinite(hazard.EndSec) && hazard.EndSec > _trailingWaveHazardUntilSec)
            _trailingWaveHazardUntilSec = hazard.EndSec;
        if (hazard.OwnerEntityId != 0UL)
            AddActiveScriptHazardOwner(hazard.OwnerEntityId);
        if (actionId != 0u && hazard.DangerWeight > 0f)
            RecordRecentAvoidableHazard(actionId, MathF.Max(hazard.EndSec, _nowSec) + 2.0f);
        if (actionId != 0u
            && hazard.Shape is HazardShape.Circle or HazardShape.Capsule
            && hazard.OwnerEntityId != 0UL)
            RecordKnownSpread(actionId, hazard.OwnerEntityId, MathF.Max(hazard.EndSec, _nowSec) + 1.5f);
    }

    private uint DisambiguateHazardId(uint requestedId)
    {
        if (requestedId == 0u || !ContainsHazardId(requestedId))
            return requestedId;

        _duplicateHazardIdCount++;
        var salt = unchecked((uint)_duplicateHazardIdCount);
        var candidate = unchecked(requestedId ^ (0x9E37_79B9u * salt));
        while (candidate == 0u || ContainsHazardId(candidate))
            candidate = unchecked(candidate + 0x9E37_79B9u);
        return candidate;
    }

    private bool ContainsHazardId(uint id)
    {
        for (var i = 0; i < _hazardCount; i++)
        {
            if (_hazards[i].Id == id)
                return true;
        }
        return false;
    }

    /// <summary>提交后续波次（Stage +1/+2）的未来威胁，供多波 Cost-to-Go 前瞻与延迟位移校验使用（零堆分配）。</summary>
    public void SubmitFutureHazard(in HazardSpec hazard)
    {
        if (_futureHazardCount >= _futureHazards.Length || ExcludesLocalPlayer(hazard.TargetPartyMask))
            return;

        if (_timeOffsetSec == 0f)
        {
            if (hazard.IsTrailingWave && float.IsFinite(hazard.EndSec) && hazard.EndSec > _trailingWaveHazardUntilSec)
                _trailingWaveHazardUntilSec = hazard.EndSec;
            _futureHazards[_futureHazardCount++] = hazard.ToPrimitive();
            return;
        }

        var shifted = hazard with
        {
            StartSec = ShiftTime(hazard.StartSec),
            EndSec = ShiftTime(hazard.EndSec),
            BlinkBarrier = ShiftBarrier(hazard.BlinkBarrier),
            MotionRefSec = hazard.IsMovingOrRotating ? ShiftTime(hazard.MotionRefSec) : hazard.MotionRefSec,
            ActionEffectConfirmedAtSec = ShiftOptionalTime(hazard.ActionEffectConfirmedAtSec)
        };
        if (shifted.IsTrailingWave && float.IsFinite(shifted.EndSec) && shifted.EndSec > _trailingWaveHazardUntilSec)
            _trailingWaveHazardUntilSec = shifted.EndSec;
        _futureHazards[_futureHazardCount++] = shifted.ToPrimitive();
    }

    /// <inheritdoc />
    public void SetArenaBounds(in ArenaBoundsSpec bounds)
    {
        HasArenaBounds = true;
        if (_hasCachedArenaBounds && _cachedArenaBoundsSpec.GeometricallyEquals(in bounds))
        {
            ArenaBounds = _cachedArenaBounds;
            return;
        }

        var built = bounds.ToArenaBounds();
        _cachedArenaBoundsSpec = bounds;
        _cachedArenaBounds = built;
        _hasCachedArenaBounds = true;
        ArenaBounds = built;
    }

    /// <inheritdoc />
    public void SubmitGoal(in GoalHintSpec goal)
    {
        if (_timeOffsetSec == 0f)
        {
            SetGoalCore(in goal);
            return;
        }

        var shifted = goal with
        {
            StartSec = ShiftTime(goal.StartSec),
            EndSec = ShiftTime(goal.EndSec)
        };
        SetGoalCore(in shifted);
    }

    private void SetGoalCore(in GoalHintSpec goal)
    {
        if (ExcludesLocalPlayer(goal.TargetPartyMask))
            return;
        if (HasGoal && GoalIsMandatory && !goal.IsMandatory)
            return;

        // Walk immediately. Let staggered group markers arrive before authorizing an ally dash.
        const float stackConfirmationSec = 0.2f;
        var submittedPartyStack = goal.IsPartyStack && goal.Kind == GoalHintKind.StackOnAlly
            && goal.IsMandatory && goal.TargetEntityId != 0UL
            && (goal.TargetPartyMask.IsEmpty || goal.TargetPartyMask == PartyBitMask.All8)
            && float.IsFinite(goal.EndSec) && goal.EndSec > _nowSec;
        // Block generic teleport scoring even if clock translation rounds the start into the next frame.
        HasPartyStackSubmission |= submittedPartyStack;
        // A delayed event may already be older than the confirmation window on its first frame.
        if (submittedPartyStack && goal.TargetEntityId != _observedPartyStackTarget)
        {
            _observedPartyStackTarget = goal.TargetEntityId;
            _partyStackFirstSeenSec = _nowSec;
        }
        var isPartyStack = submittedPartyStack && float.IsFinite(goal.StartSec)
            && _nowSec >= MathF.Max(_partyStackFirstSeenSec, goal.StartSec) + stackConfirmationSec
            && !HasGoal && _slotAssignmentCount == 0
            && (_partySoakHintCount == 0 || (_partySoakHintCount == 1 && ActiveStackGoalTargetId == goal.TargetEntityId));
        HasGoal = true;
        GoalIsMandatory = goal.IsMandatory;
        GoalIsKnockbackDependent = goal.KnockbackDependent;
        var requiresExactOccupancy = goal.RequiresExactOccupancy ?? true;
        LastGoalHintKind = goal.Kind;
        GoalDeadlineSec = goal.EndSec > 0f && float.IsFinite(goal.EndSec)
            ? goal.EndSec
            : float.PositiveInfinity;
        if (goal.Kind is GoalHintKind.StackOnAlly or GoalHintKind.LineStack
            || (goal.Kind == GoalHintKind.SoakDisk && goal.IsMandatory))
        {
            if (goal.Kind is GoalHintKind.StackOnAlly or GoalHintKind.LineStack
                && goal.TargetEntityId != 0UL
                && ActiveStackGoalTargetId == 0UL)
                ActiveStackGoalTargetId = goal.TargetEntityId;
            var soakEnd = float.IsFinite(GoalDeadlineSec) ? MathF.Max(GoalDeadlineSec, _nowSec) : _nowSec;
            var expiry = soakEnd + 1.0f;
            if (expiry > _expectedSoakExpirySec)
                _expectedSoakExpirySec = expiry;
        }
        var deadline = float.IsFinite(GoalDeadlineSec) ? GoalDeadlineSec : 0f;
        Goal = (goal.Kind switch
        {
            GoalHintKind.SoakDisk => GoalSpec.CreateSoakDisk(
                goal.TargetXZ,
                GoalSpec.ComputeSafeSoakRadius(goal.RadiusYalms),
                goal.Weight > 0f ? goal.Weight : 12f),
            GoalHintKind.StackOnAlly => GoalSpec.CreateStackDisk(
                goal.TargetXZ,
                MathF.Max(1.0f, goal.RadiusYalms),
                soakWeight: goal.Weight > 0f ? goal.Weight : 8f,
                targetEntityId: goal.TargetEntityId),
            GoalHintKind.LineStack => GoalSpec.CreateLineStackCorridor(
                goal.OriginXZ,
                goal.TargetXZ,
                MathF.Max(1.0f, goal.RadiusYalms),
                goal.LengthYalms,
                goal.MinAlongYalms > 0f ? goal.MinAlongYalms : 1.5f,
                soakWeight: goal.Weight > 0f ? goal.Weight : 8f,
                targetEntityId: goal.TargetEntityId),
            GoalHintKind.StayOutside => GoalSpec.CreateStayOutside(
                goal.TargetXZ,
                MathF.Max(0.5f, goal.RadiusYalms),
                weight: goal.Weight > 0f ? goal.Weight : 8f,
                targetEntityId: goal.TargetEntityId),
            GoalHintKind.FollowNpc => GoalSpec.CreateNpcOracleGoal(
                goal.TargetXZ,
                oracleWeight: goal.Weight > 0f ? goal.Weight : 0.35f,
                deadbandYalms: goal.DeadbandYalms > 0f ? goal.DeadbandYalms : 2.0f),
            _ => GoalSpec.CreatePointAnchor(
                goal.TargetXZ,
                goal.DeadbandYalms > 0f ? goal.DeadbandYalms : (goal.RadiusYalms > 0f ? goal.RadiusYalms : 0.35f),
                goal.Weight > 0f ? goal.Weight : 2.5f,
                requiresExactOccupancy: requiresExactOccupancy)
        }) with
        {
            DeadlineSec = deadline,
            IsPartyStack = isPartyStack,
            RequiredIslandIdPlusOne = goal.RequiredIslandIdPlusOne,
            RequiredStateMask = goal.RequiredStateMask,
            ForbiddenStateMask = goal.ForbiddenStateMask
        };
    }

    /// <inheritdoc />
    public void SubmitSlotAssignment(in SlotAssignmentSpec assignment)
    {
        if (Goal.IsPartyStack)
            Goal = Goal with { IsPartyStack = false };
        if (_slotAssignmentCount >= _slotAssignments.Length)
            return;

        _slotAssignments[_slotAssignmentCount++] = _timeOffsetSec == 0f
            ? assignment
            : assignment with { ResolveAtSec = ShiftTime(assignment.ResolveAtSec) };
    }

    /// <inheritdoc />
    public void SubmitCoupledBand(in CoupledBandSpec band)
    {
        var shifted = _timeOffsetSec == 0f
            ? band
            : band with
            {
                StartSec = ShiftTime(band.StartSec),
                EndSec = ShiftTime(band.EndSec)
            };

        if (shifted.AnchorXZ == Vector2.Zero && shifted.PartnerEntityId != 0UL
            && TryResolveFramePartyPos(shifted.PartnerEntityId, out var resolvedPartnerPos))
        {
            shifted = shifted with { AnchorXZ = resolvedPartnerPos };
        }

        if (_coupledBandCount < _coupledBands.Length)
            _coupledBands[_coupledBandCount++] = shifted;

        var startSec = shifted.EndSec > shifted.StartSec ? shifted.StartSec : _nowSec;
        var endSec = shifted.EndSec > startSec ? shifted.EndSec : startSec + 1.0f;
        var hazardStartSec = shifted.IsContinuous || shifted.Kind == CoupledBandKind.PairDistanceBand
            ? _nowSec
            : MathF.Max(_nowSec, endSec - 0.35f);
        var dangerWeight = shifted.Weight > 0f ? shifted.Weight : 1f;

        var radius = shifted.Kind switch
        {
            CoupledBandKind.AllyCrystalMinkowski => shifted.ExclusionRadiusYalms > 0f
                ? shifted.ExclusionRadiusYalms
                : MathF.Max(0f, shifted.MinDistanceYalms),
            CoupledBandKind.ExtremumBait => MathF.Max(shifted.ExclusionRadiusYalms, shifted.MinDistanceYalms),
            _ => MathF.Max(0f, shifted.MinDistanceYalms) + MathF.Max(0f, shifted.ExclusionRadiusYalms)
        };

        if (radius > 0.05f)
        {
            AddHazardCore(HazardSpec.Circle(
                shifted.AnchorXZ,
                radius,
                hazardStartSec,
                endSec,
                certainty: HazardCertainty.DeterministicStatic,
                ownerEntityId: shifted.PartnerEntityId,
                id: shifted.RuleId,
                dangerWeight: dangerWeight,
                actionId: shifted.ActionId));
        }

        if (shifted.Kind == CoupledBandKind.PairDistanceBand && shifted.MaxDistanceYalms > radius + 0.1f && (!HasGoal || !GoalIsMandatory))
        {
            SetGoalCore(new GoalHintSpec
            {
                Kind = GoalHintKind.SoakDisk,
                TargetXZ = shifted.AnchorXZ,
                RadiusYalms = shifted.MaxDistanceYalms,
                TargetEntityId = shifted.PartnerEntityId,
                Weight = dangerWeight,
                StartSec = startSec,
                EndSec = endSec,
                IsMandatory = false
            });
        }
    }

    /// <inheritdoc />
    public void SubmitTemporalAnchor(in TemporalAnchorSpec anchor)
    {
        var shifted = _timeOffsetSec == 0f
            ? anchor
            : anchor with
            {
                ReturnAtSec = ShiftOptionalTime(anchor.ReturnAtSec),
                FreezeBeforeSec = ShiftOptionalTime(anchor.FreezeBeforeSec)
            };

        if (_temporalAnchorCount < _temporalAnchors.Length)
            _temporalAnchors[_temporalAnchorCount++] = shifted;

        if (shifted.HasFacingLock && float.IsFinite(shifted.LockFacingRad))
        {
            var lockDeadlineSec = shifted.FreezeBeforeSec > 0f && float.IsFinite(shifted.FreezeBeforeSec)
                ? shifted.FreezeBeforeSec
                : shifted.ReturnAtSec;
            if (IsWithinFacingPreLock(lockDeadlineSec, isReturnStun: true))
            {
                LockedFacingRad = shifted.LockFacingRad;
                SuppressTargetFacingActions = true;
                ForbiddenDirectionsActive = true;
            }
        }
    }

    /// <inheritdoc />
    public void SubmitCloneProjection(in CloneProjectionSpec clone)
    {
        var shifted = _timeOffsetSec == 0f
            ? clone
            : clone with { ResolveAtSec = ShiftTime(clone.ResolveAtSec) };

        if (_cloneProjectionCount < _cloneProjections.Length)
            _cloneProjections[_cloneProjectionCount++] = shifted;

        var ownerId = shifted.CloneEntityId != 0UL ? shifted.CloneEntityId : shifted.SourceEntityId;
        var id = unchecked((uint)(ownerId ^ (ownerId >> 32)) ^ 0x434C_0000u);
        var endSec = shifted.ResolveAtSec > _nowSec ? shifted.ResolveAtSec : _nowSec + 0.5f;
        var startSec = MathF.Max(_nowSec, endSec - 0.35f);

        AddHazardCore(new HazardSpec
        {
            Id = id,
            Shape = shifted.Shape,
            Certainty = HazardCertainty.DeterministicStatic,
            OriginXZ = shifted.OriginXZ,
            FacingRad = shifted.FacingRad,
            Param1 = MathF.Max(0f, shifted.Param1),
            Param2 = MathF.Max(0f, shifted.Param2),
            Param3 = MathF.Max(0f, shifted.Param3),
            OwnerEntityId = ownerId,
            TargetPartyMask = PartyBitMask.All8,
            StartSec = startSec,
            EndSec = endSec,
            DangerWeight = 1f
        });
    }

    /// <inheritdoc />
    public void SubmitDebuffWave(in DebuffWaveSpec wave)
    {
        var shifted = _timeOffsetSec == 0f
            ? wave
            : wave with { ResolveAtSec = ShiftTime(wave.ResolveAtSec) };

        if (_debuffWaveCount < _debuffWaves.Length)
            _debuffWaves[_debuffWaveCount++] = shifted;

        var endSec = shifted.ResolveAtSec > _nowSec ? shifted.ResolveAtSec : _nowSec + 1.0f;
        var startSec = MathF.Max(_nowSec, endSec - 0.35f);

        if (shifted.CleanseRequired)
            ShouldCleanseMask |= (byte)(shifted.AffectedPartyMask.Bits & 0xFFu);

        if (shifted.IsMetadataOnly)
            return;

        if (shifted.RequiresSpread && shifted.RadiusYalms > 0f)
        {
            var isSelfOnlySpread = _localPlayerSlot >= 0
                && shifted.AffectedPartyMask.Bits == PartyBitMask.FromSlot(_localPlayerSlot).Bits;
            if (!isSelfOnlySpread)
            {
                var hazardMask = (shifted.AffectedPartyMask.IsEmpty || shifted.AffectedPartyMask.Bits == PartyBitMask.All8.Bits)
                    ? PartyBitMask.All8
                    : (PartyBitMask.All8 & ~shifted.AffectedPartyMask);
                AddHazardCore(HazardSpec.Circle(
                    shifted.TargetXZ,
                    shifted.RadiusYalms,
                    startSec,
                    endSec,
                    certainty: HazardCertainty.DeterministicStatic,
                    id: shifted.WaveId,
                    dangerWeight: 1f,
                    targetPartyMask: hazardMask));
            }
        }

        if (shifted.RequiresStack && !HasGoal && shifted.TargetXZ != Vector2.Zero && !ExcludesLocalPlayer(shifted.AffectedPartyMask))
        {
            SetGoalCore(new GoalHintSpec
            {
                Kind = GoalHintKind.StackOnAlly,
                TargetXZ = shifted.TargetXZ,
                RadiusYalms = MathF.Max(1.0f, shifted.RadiusYalms),
                TargetPartyMask = shifted.AffectedPartyMask,
                Weight = 5f,
                StartSec = startSec,
                EndSec = endSec,
                IsMandatory = true
            });
        }
    }

    /// <inheritdoc />
    public void SubmitTrailingWave(in TrailingWaveSpec wave)
    {
        var shifted = _timeOffsetSec == 0f
            ? wave
            : wave with
            {
                FirstHitAtSec = ShiftTime(wave.FirstHitAtSec),
                ActionEffectConfirmedAtSec = ShiftOptionalTime(wave.ActionEffectConfirmedAtSec)
            };

        if (_trailingWaveCount < _trailingWaves.Length)
            _trailingWaves[_trailingWaveCount++] = shifted;

        var steps = Math.Clamp(shifted.RemainingSteps, 0, MaxTrailingWaveStepsEmitted);
        if (steps <= 0 || shifted.RadiusYalms <= 0f)
            return;

        var dirLenSq = shifted.DirectionXZ.LengthSquared();
        var dir = dirLenSq > 1e-6f ? shifted.DirectionXZ / MathF.Sqrt(dirLenSq) : Vector2.UnitX;
        var radius = MathF.Max(0.5f, shifted.RadiusYalms);
        var interval = MathF.Max(0.05f, shifted.IntervalSec);
        var stepDist = MathF.Max(0f, shifted.StepDistanceYalms);
        var confirmedSec = shifted.ActionEffectConfirmedAtSec;

        for (var k = 0; k < steps && _hazardCount < _hazards.Length; k++)
        {
            var hitAtSec = shifted.FirstHitAtSec + (interval * k);
            if (confirmedSec > 0f && hitAtSec <= confirmedSec)
                continue;

            var endSec = hitAtSec + TrailingWavePostHitSec;
            if (endSec <= _nowSec)
                continue;

            var startSec = MathF.Max(_nowSec, hitAtSec - TrailingWavePreSnapshotSec);
            var center = shifted.OriginXZ + (dir * (stepDist * k));
            AddHazardCore(HazardSpec.Circle(
                center,
                radius,
                startSec,
                endSec,
                certainty: HazardCertainty.DeterministicStatic,
                id: unchecked(shifted.WaveId + (uint)k),
                dangerWeight: 1f,
                isTrailingWave: true,
                actionEffectConfirmedAtSec: confirmedSec,
                actionId: shifted.ActionId));
        }
    }

    /// <inheritdoc />
    public void SubmitKinematicsOverride(in KinematicsSpec kinematics)
    {
        var shifted = _timeOffsetSec == 0f
            ? kinematics
            : kinematics with
            {
                StartSec = ShiftTime(kinematics.StartSec),
                EndSec = ShiftTime(kinematics.EndSec)
            };

        switch (shifted.Kind)
        {
            case KinematicsKind.Gaze:
                ForbiddenDirectionsActive = true;
                if (IsWithinFacingPreLock(shifted.EndSec, isReturnStun: false))
                    SuppressTargetFacingActions = true;
                if (_gazeCount < _gazes.Length)
                    _gazes[_gazeCount++] = shifted;
                break;
            case KinematicsKind.ForcedMarch:
                if (_forcedMarchCount < _forcedMarches.Length)
                    _forcedMarches[_forcedMarchCount++] = shifted;
                if (float.IsFinite(shifted.DirectionRad) && IsWithinFacingPreLock(shifted.EndSec, isReturnStun: false))
                {
                    LockedFacingRad = shifted.DirectionRad;
                    SuppressTargetFacingActions = true;
                    ForbiddenDirectionsActive = true;
                }
                break;
            case KinematicsKind.Knockback:
                NextKnockbackInSec = MinPositive(NextKnockbackInSec, shifted.EndSec - _nowSec);
                if (_knockbackCount < _knockbacks.Length)
                    _knockbacks[_knockbackCount++] = shifted;
                break;
            case KinematicsKind.Pyretic:
                ImminentSpecialMode = WorldSpecialMode.Pyretic;
                SuppressActions = true;
                UpdateStillnessWindow(WorldSpecialMode.Pyretic, shifted.StartSec, shifted.EndSec, shifted.TargetPartyMask);
                break;
            case KinematicsKind.Freezing:
                // 冻结/冰花要求判定时持续移动，绝不误接入 StillnessWindow 或 SuppressActions。
                ImminentSpecialMode = WorldSpecialMode.Freezing;
                break;
            case KinematicsKind.Acceleration:
                if (ImminentSpecialMode == WorldSpecialMode.None)
                    ImminentSpecialMode = WorldSpecialMode.NoMovement;
                UpdateStillnessWindow(WorldSpecialMode.NoMovement, shifted.StartSec, shifted.EndSec, shifted.TargetPartyMask);
                break;
            case KinematicsKind.ThinIce:
                if (_thinIceCount < _thinIces.Length)
                    _thinIces[_thinIceCount++] = shifted;
                if (float.IsFinite(shifted.DirectionRad) && IsWithinFacingPreLock(shifted.EndSec, isReturnStun: false))
                {
                    LockedFacingRad = shifted.DirectionRad;
                    SuppressTargetFacingActions = true;
                    ForbiddenDirectionsActive = true;
                }
                break;
            case KinematicsKind.Misdirection:
                if (_misdirectionCount < _misdirections.Length)
                    _misdirections[_misdirectionCount++] = shifted;
                break;
        }
    }

    private bool IsWithinFacingPreLock(float deadlineSec, bool isReturnStun)
    {
        if (deadlineSec <= 0f || !float.IsFinite(deadlineSec))
            return true;

        var preLockSec = LatencyBudgetModel.Default.ComputeFacingPreLockSec(isReturnStun);
        return _nowSec >= deadlineSec - preLockSec && _nowSec <= deadlineSec + 0.25f;
    }

    private void UpdateStillnessWindow(WorldSpecialMode mode, float startSec, float endSec, PartyBitMask targetPartyMask)
    {
        var effStart = float.IsFinite(startSec) && startSec > 0f ? startSec : _nowSec;
        var effEnd = float.IsFinite(endSec) && endSec > 0f
            ? MathF.Max(effStart, endSec)
            : effStart + 1.0f;

        if (!StillnessWindow.IsActive)
        {
            StillnessWindow = new StillnessWindowSpec
            {
                IsActive = true,
                Mode = mode,
                StartSec = effStart,
                ScheduledEndSec = effEnd,
                StatusRemovedOrResolved = false
            };
            StillnessTargetPartyMask = targetPartyMask;
            return;
        }

        var mergedMode = StillnessWindow.Mode == WorldSpecialMode.Pyretic
            ? StillnessWindow.Mode
            : mode;
        StillnessWindow = new StillnessWindowSpec
        {
            IsActive = true,
            Mode = mergedMode,
            StartSec = MathF.Min(StillnessWindow.StartSec, effStart),
            ScheduledEndSec = MathF.Max(StillnessWindow.ScheduledEndSec, effEnd),
            StatusRemovedOrResolved = false
        };
        if (StillnessTargetPartyMask.IsEmpty || targetPartyMask.IsEmpty)
            StillnessTargetPartyMask = default;
        else
            StillnessTargetPartyMask = new PartyBitMask(StillnessTargetPartyMask.Bits | targetPartyMask.Bits);
    }

    /// <inheritdoc />
    public void SubmitSprintWindow(in SprintWindowSpec sprintWindow)
    {
        WantSprint = true;
    }

    /// <inheritdoc />
    public void SubmitPriorityTarget(in PriorityTargetSpec priorityTarget)
    {
        if (priorityTarget.Kind == PriorityTargetKind.Forbidden)
        {
            if (priorityTarget.EntityId == 0UL && priorityTarget.DataId == 0u)
            {
                ForbidAllTargets = true;
                return;
            }

            for (var i = 0; i < _forbiddenTargetCount; i++)
            {
                if (_forbiddenTargets[i].EntityId == priorityTarget.EntityId
                    && _forbiddenTargets[i].DataId == priorityTarget.DataId)
                {
                    return;
                }
            }

            if (_forbiddenTargetCount < _forbiddenTargets.Length)
                _forbiddenTargets[_forbiddenTargetCount++] = priorityTarget;
            return;
        }

        // 同目标去重：EntityId 非零按 EntityId 去重，否则按 DataId 去重，保留更高优先级并维持降序排列。
        for (var i = 0; i < _priorityTargetCount; i++)
        {
            var sameTarget = priorityTarget.EntityId != 0UL
                ? _priorityTargets[i].EntityId == priorityTarget.EntityId
                : _priorityTargets[i].EntityId == 0UL && _priorityTargets[i].DataId == priorityTarget.DataId;
            if (!sameTarget)
                continue;

            if (priorityTarget.Priority <= _priorityTargets[i].Priority)
                return;

            _priorityTargets[i] = priorityTarget;
            var pos = i;
            while (pos > 0 && _priorityTargets[pos - 1].Priority < priorityTarget.Priority)
            {
                _priorityTargets[pos] = _priorityTargets[pos - 1];
                pos--;
            }

            _priorityTargets[pos] = priorityTarget;
            _priorityTargetsFingerprint = ComputePriorityTargetsFingerprint(_priorityTargets.AsSpan(0, _priorityTargetCount));
            return;
        }

        int insertLimit;
        if (_priorityTargetCount < MaxPriorityTargets)
        {
            insertLimit = _priorityTargetCount;
            _priorityTargetCount++;
        }
        else
        {
            if (priorityTarget.Priority <= _priorityTargets[MaxPriorityTargets - 1].Priority)
                return;
            insertLimit = MaxPriorityTargets - 1;
        }

        var insertPos = insertLimit;
        while (insertPos > 0 && _priorityTargets[insertPos - 1].Priority < priorityTarget.Priority)
        {
            _priorityTargets[insertPos] = _priorityTargets[insertPos - 1];
            insertPos--;
        }

        _priorityTargets[insertPos] = priorityTarget;
        _priorityTargetsFingerprint = ComputePriorityTargetsFingerprint(_priorityTargets.AsSpan(0, _priorityTargetCount));
    }

    /// <inheritdoc />
    public void SubmitForbiddenFacingArc(in ForbiddenFacingArc arc)
    {
        var shifted = _timeOffsetSec == 0f
            ? arc
            : arc with
            {
                ActivateAtSec = ShiftTime(arc.ActivateAtSec),
                ExpireAtSec = ShiftTime(arc.ExpireAtSec)
            };

        if (_forbiddenFacingArcCount < _forbiddenFacingArcs.Length)
            _forbiddenFacingArcs[_forbiddenFacingArcCount++] = shifted;

        ForbiddenDirectionsActive = true;
        if (IsWithinFacingPreLock(shifted.ActivateAtSec, shifted.IsReturnStun))
            SuppressTargetFacingActions = true;
    }

    /// <inheritdoc />
    public void SubmitRadarMarker(in RadarMarkerSpec marker)
    {
        if (_radarMarkerCount >= _radarMarkers.Length)
            return;

        _radarMarkers[_radarMarkerCount++] = _timeOffsetSec == 0f
            ? marker
            : marker with { ExpiresAtSec = ShiftOptionalTime(marker.ExpiresAtSec) };
    }

    /// <inheritdoc />
    public void SubmitCombatHint(in CombatHintSpec hint)
    {
        var triggerAtSec = ShiftTime(hint.TriggerAtSec);
        switch (hint.Kind)
        {
            case CombatHintKind.Raidwide:
                NextRaidwideInSec = MinPositive(NextRaidwideInSec, triggerAtSec - _nowSec);
                if (hint.ActionOrStatusId != 0u)
                    RecordKnownRaidwide(hint.ActionOrStatusId, MathF.Max(triggerAtSec, _nowSec) + KnownRaidwideGraceSec);
                break;
            case CombatHintKind.TankBuster:
                NextTankBusterInSec = MinPositive(NextTankBusterInSec, triggerAtSec - _nowSec);
                TankBusterPlayersMask |= (byte)(hint.TargetPartyMask.Bits & 0xFFu);
                if (hint.TargetEntityId != 0UL)
                {
                    RecordActiveTankBusterTarget(hint.TargetEntityId, MathF.Max(triggerAtSec, _nowSec) + TankBusterTargetGraceSec);
                    RecordLiveTankBusterTarget(hint.TargetEntityId, triggerAtSec);
                }
                break;
            case CombatHintKind.Cleanse:
                ShouldCleanseMask |= (byte)(hint.TargetPartyMask.Bits & 0xFFu);
                break;
            case CombatHintKind.TankSwap:
                NextTankSwapInSec = MinPositive(NextTankSwapInSec, triggerAtSec - _nowSec);
                break;
            case CombatHintKind.Interrupt:
                NextInterruptInSec = MinPositive(NextInterruptInSec, triggerAtSec - _nowSec);
                break;
            case CombatHintKind.Dispel:
                NextDispelInSec = MinPositive(NextDispelInSec, triggerAtSec - _nowSec);
                break;
            case CombatHintKind.DirectionalParry:
                NextDirectionalParryInSec = MinPositive(NextDirectionalParryInSec, triggerAtSec - _nowSec);
                RecordDirectionalParry(in hint, triggerAtSec);
                break;
            case CombatHintKind.HealCheck:
                NextHealCheckInSec = MinPositive(NextHealCheckInSec, triggerAtSec - _nowSec);
                HealCheckPlayersMask |= (byte)(hint.TargetPartyMask.Bits & 0xFFu);
                break;
            case CombatHintKind.Mitigation:
                NextMitigationInSec = MinPositive(NextMitigationInSec, triggerAtSec - _nowSec);
                break;
            case CombatHintKind.PersonalDamage:
                NextPersonalDamageInSec = MinPositive(NextPersonalDamageInSec, triggerAtSec - _nowSec);
                if (hint.TargetPartyMask.Bits == PartyBitMask.All8.Bits)
                {
                    _partySoakHintCount++;
                    if (Goal.IsPartyStack && (_partySoakHintCount > 1 || hint.TargetEntityId != Goal.TargetEntityId))
                        Goal = Goal with { IsPartyStack = false };
                    if (hint.TargetEntityId != 0UL && ActiveStackGoalTargetId == 0UL)
                        ActiveStackGoalTargetId = hint.TargetEntityId;
                    var soakExpiry = MathF.Max(triggerAtSec, _nowSec) + 1.0f;
                    if (soakExpiry > _expectedSoakExpirySec)
                        _expectedSoakExpirySec = soakExpiry;
                }
                else if (hint.HintCode is not null
                    && hint.HintCode.Contains("spread", StringComparison.OrdinalIgnoreCase))
                {
                    HasLocalSpreadMarker = true;
                }
                break;
            case CombatHintKind.EnemySpikes:
                if (hint.TargetEntityId != 0UL && _enemySpikesTargetCount < _enemySpikesTargetIds.Length)
                {
                    var dup = false;
                    for (var i = 0; i < _enemySpikesTargetCount; i++)
                    {
                        if (_enemySpikesTargetIds[i] == hint.TargetEntityId) { dup = true; break; }
                    }
                    if (!dup)
                        _enemySpikesTargetIds[_enemySpikesTargetCount++] = hint.TargetEntityId;
                }
                break;
            case CombatHintKind.CancelOwnStatus:
                if (hint.StatusesToCancelCount > 0)
                {
                    var cancelCount = Math.Min((int)hint.StatusesToCancelCount, 4);
                    for (var i = 0; i < cancelCount && _statusesToCancelCount < _statusesToCancel.Length; i++)
                    {
                        var stId = hint.StatusesToCancel[i];
                        if (stId == 0u) continue;
                        var dup = false;
                        for (var j = 0; j < _statusesToCancelCount; j++)
                        {
                            if (_statusesToCancel[j] == stId) { dup = true; break; }
                        }
                        if (!dup)
                            _statusesToCancel[_statusesToCancelCount++] = stId;
                    }
                }
                else if (hint.ActionOrStatusId != 0u && _statusesToCancelCount < _statusesToCancel.Length)
                {
                    var dup = false;
                    for (var j = 0; j < _statusesToCancelCount; j++)
                    {
                        if (_statusesToCancel[j] == hint.ActionOrStatusId) { dup = true; break; }
                    }
                    if (!dup)
                        _statusesToCancel[_statusesToCancelCount++] = hint.ActionOrStatusId;
                }
                break;
        }
    }

    private void AddActiveScriptHazardOwner(ulong ownerEntityId)
    {
        for (var i = 0; i < _activeScriptHazardOwnerCount; i++)
        {
            if (_activeScriptHazardOwnerIds[i] == ownerEntityId)
                return;
        }

        if (_activeScriptHazardOwnerCount < MaxActiveScriptHazardOwners)
            _activeScriptHazardOwnerIds[_activeScriptHazardOwnerCount++] = ownerEntityId;
    }

    private void RecordActiveTankBusterTarget(ulong targetEntityId, float expirySec)
    {
        if (!float.IsFinite(expirySec))
            expirySec = _nowSec + TankBusterTargetGraceSec;

        var earliestIdx = 0;
        var earliestExpiry = float.PositiveInfinity;
        for (var i = 0; i < _activeTankBusterTargetCount; i++)
        {
            if (_activeTankBusterTargetIds[i] == targetEntityId)
            {
                if (expirySec > _activeTankBusterExpirySec[i])
                    _activeTankBusterExpirySec[i] = expirySec;
                return;
            }

            if (_activeTankBusterExpirySec[i] < earliestExpiry)
            {
                earliestExpiry = _activeTankBusterExpirySec[i];
                earliestIdx = i;
            }
        }

        if (_activeTankBusterTargetCount < MaxActiveTankBusterTargets)
        {
            _activeTankBusterTargetIds[_activeTankBusterTargetCount] = targetEntityId;
            _activeTankBusterExpirySec[_activeTankBusterTargetCount] = expirySec;
            _activeTankBusterTargetCount++;
            return;
        }

        _activeTankBusterTargetIds[earliestIdx] = targetEntityId;
        _activeTankBusterExpirySec[earliestIdx] = expirySec;
    }

    private void RecordLiveTankBusterTarget(ulong targetEntityId, float triggerAtSec)
    {
        if (float.IsFinite(triggerAtSec) && triggerAtSec < _nowSec)
            return;

        for (var i = 0; i < _liveTankBusterTargetCount; i++)
        {
            if (_liveTankBusterTargetIds[i] == targetEntityId)
            {
                if (!float.IsFinite(triggerAtSec)
                    || (float.IsFinite(_liveTankBusterTriggerAtSec[i]) && triggerAtSec > _liveTankBusterTriggerAtSec[i]))
                {
                    _liveTankBusterTriggerAtSec[i] = triggerAtSec;
                }
                return;
            }
        }

        if (_liveTankBusterTargetCount < MaxActiveTankBusterTargets)
        {
            _liveTankBusterTargetIds[_liveTankBusterTargetCount] = targetEntityId;
            _liveTankBusterTriggerAtSec[_liveTankBusterTargetCount] = triggerAtSec;
            _liveTankBusterTargetCount++;
        }
    }

    private void RecordKnownRaidwide(uint actionId, float expirySec)
    {
        if (!float.IsFinite(expirySec))
            expirySec = _nowSec + KnownRaidwideGraceSec;

        var earliestIdx = 0;
        var earliestExpiry = float.PositiveInfinity;
        for (var i = 0; i < _knownRaidwideCount; i++)
        {
            if (_knownRaidwideActionIds[i] == actionId)
            {
                if (expirySec > _knownRaidwideExpirySec[i])
                    _knownRaidwideExpirySec[i] = expirySec;
                return;
            }

            if (_knownRaidwideExpirySec[i] < earliestExpiry)
            {
                earliestExpiry = _knownRaidwideExpirySec[i];
                earliestIdx = i;
            }
        }

        if (_knownRaidwideCount < MaxKnownRaidwideActionIds)
        {
            _knownRaidwideActionIds[_knownRaidwideCount] = actionId;
            _knownRaidwideExpirySec[_knownRaidwideCount] = expirySec;
            _knownRaidwideCount++;
            return;
        }

        _knownRaidwideActionIds[earliestIdx] = actionId;
        _knownRaidwideExpirySec[earliestIdx] = expirySec;
    }

    private void RecordKnownSpread(uint actionId, ulong ownerEntityId, float expirySec)
    {
        if (!float.IsFinite(expirySec))
            expirySec = _nowSec + 1.5f;

        var earliestIdx = 0;
        var earliestExpiry = float.PositiveInfinity;
        for (var i = 0; i < _knownSpreadCount; i++)
        {
            if (_knownSpreadActionIds[i] == actionId && _knownSpreadOwnerIds[i] == ownerEntityId)
            {
                if (expirySec > _knownSpreadExpirySec[i])
                    _knownSpreadExpirySec[i] = expirySec;
                return;
            }

            if (_knownSpreadExpirySec[i] < earliestExpiry)
            {
                earliestExpiry = _knownSpreadExpirySec[i];
                earliestIdx = i;
            }
        }

        if (_knownSpreadCount < MaxKnownSpreadActionIds)
        {
            _knownSpreadActionIds[_knownSpreadCount] = actionId;
            _knownSpreadOwnerIds[_knownSpreadCount] = ownerEntityId;
            _knownSpreadExpirySec[_knownSpreadCount] = expirySec;
            _knownSpreadCount++;
            return;
        }

        _knownSpreadActionIds[earliestIdx] = actionId;
        _knownSpreadOwnerIds[earliestIdx] = ownerEntityId;
        _knownSpreadExpirySec[earliestIdx] = expirySec;
    }

    private void RecordRecentAvoidableHazard(uint actionId, float expirySec)
    {
        if (!float.IsFinite(expirySec))
            expirySec = _nowSec + 2.0f;

        var earliestIdx = 0;
        var earliestExpiry = float.PositiveInfinity;
        for (var i = 0; i < _recentAvoidableHazardCount; i++)
        {
            if (_recentAvoidableHazardActionIds[i] == actionId)
            {
                if (expirySec > _recentAvoidableHazardExpirySec[i])
                    _recentAvoidableHazardExpirySec[i] = expirySec;
                return;
            }

            if (_recentAvoidableHazardExpirySec[i] < earliestExpiry)
            {
                earliestExpiry = _recentAvoidableHazardExpirySec[i];
                earliestIdx = i;
            }
        }

        if (_recentAvoidableHazardCount < MaxRecentAvoidableHazardActionIds)
        {
            _recentAvoidableHazardActionIds[_recentAvoidableHazardCount] = actionId;
            _recentAvoidableHazardExpirySec[_recentAvoidableHazardCount] = expirySec;
            _recentAvoidableHazardCount++;
            return;
        }

        _recentAvoidableHazardActionIds[earliestIdx] = actionId;
        _recentAvoidableHazardExpirySec[earliestIdx] = expirySec;
    }

    /// <inheritdoc />
    public void SetBranchState(byte activeBranchMask, bool hasResolvedBranch, byte resolvedBranchId)
    {
        var hasValidResolved = hasResolvedBranch && resolvedBranchId < TacticalInputSlot.MaxBranches;
        HasResolvedBranch = hasValidResolved;
        ResolvedBranchId = hasValidResolved ? resolvedBranchId : (byte)0;
        var effectiveMask = hasValidResolved
            ? (byte)(1 << resolvedBranchId)
            : activeBranchMask;
        ActiveBranchMask = effectiveMask;

        // Collapse stale branch regions that are no longer present in the effective mask.
        for (var b = 0; b < TacticalInputSlot.MaxBranches; b++)
        {
            if ((effectiveMask & (1 << b)) == 0)
                _branchRegions[b] = default;
        }
    }

    private static float? MinPositive(float? current, float candidate)
    {
        if (!float.IsFinite(candidate) || candidate < 0f)
            return current;

        return current.HasValue ? MathF.Min(current.Value, candidate) : candidate;
    }

    private void RecordDirectionalParry(in CombatHintSpec hint, float triggerAtSec)
    {
        if (float.IsFinite(triggerAtSec) && triggerAtSec < _nowSec)
            return;

        var shifted = _timeOffsetSec == 0f ? hint : hint with { TriggerAtSec = triggerAtSec };
        for (var i = 0; i < _directionalParryCount; i++)
        {
            if (_directionalParries[i].SourceEntityId == shifted.SourceEntityId
                && _directionalParries[i].ActionOrStatusId == shifted.ActionOrStatusId)
            {
                _directionalParries[i] = shifted;
                return;
            }
        }

        if (_directionalParryCount < _directionalParries.Length)
            _directionalParries[_directionalParryCount++] = shifted;
    }

    internal static ulong ComputeSinglePriorityTargetFingerprint(in PriorityTargetSpec spec)
    {
        var entry = HashPriorityTargetEntry(in spec);
        var combined = SplitMix64(entry ^ ((0x9E3779B97F4A7C15UL ^ 1UL ^ entry) * 0xBF58476D1CE4E5B9UL) ^ 1UL);
        return combined == 0UL ? 1UL : combined;
    }

    private static ulong ComputePriorityTargetsFingerprint(ReadOnlySpan<PriorityTargetSpec> specs)
    {
        if (specs.IsEmpty)
            return 0UL;

        var sum = 0UL;
        var xor = 0x9E3779B97F4A7C15UL ^ (ulong)specs.Length;
        for (var i = 0; i < specs.Length; i++)
        {
            var entry = HashPriorityTargetEntry(in specs[i]);
            sum = unchecked(sum + entry);
            xor ^= entry;
        }

        var combined = SplitMix64(sum ^ (xor * 0xBF58476D1CE4E5B9UL) ^ (ulong)specs.Length);
        return combined == 0UL ? 1UL : combined;
    }

    private static ulong HashPriorityTargetEntry(in PriorityTargetSpec spec)
    {
        var entry = SplitMix64(spec.EntityId ^ 0xA0761D6478BD642FUL);
        return SplitMix64(entry ^ ((ulong)spec.DataId << 32) ^ ((ulong)spec.Kind << 16) ^ (uint)spec.Priority);
    }

    private static ulong SplitMix64(ulong x)
    {
        x = unchecked(x + 0x9E3779B97F4A7C15UL);
        x = unchecked((x ^ (x >> 30)) * 0xBF58476D1CE4E5B9UL);
        x = unchecked((x ^ (x >> 27)) * 0x94D049BB133111EBUL);
        return x ^ (x >> 31);
    }
}
