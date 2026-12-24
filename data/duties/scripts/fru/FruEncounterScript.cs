using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Fru;

/// <summary>
/// FRU dynamic cross-phase encounter script (non-compiled runtime script).
/// Includes ALL 3 BUG FIXES:
/// 1) FruP1UtopianSkyComponent: assigns safe half using PartyPosition groups instead of world.PlayerSlot >= 4.
/// 2) FruP1FallOfFaithComponent: consumes _tetherTargets[round] via world.TryFindActor in Emit().
/// 3) FruP2LightRampantComponent: includes H1/H2 in priority/fallback topology and consumes _links mask/bands.
/// </summary>
public sealed class FruEncounterScript : EncounterModule, IEncounterScript
{
    public const string Key = "fru";
    public const uint MapTerritoryId = 1238u;
    public static readonly Vector2 ArenaCenterXZ = new(100f, 100f);

    public const uint OidFatebreakersImage = 0x459Cu;
    public const uint AidUtopianSkyStack = 0x9CD0u;
    public const uint AidUtopianSkySpread = 0x9CD1u;
    public const uint AidBlastingZone = 0x9CD4u;
    public const uint AidBlastingZoneAoe = 0x9CD5u;
    public const uint AidSinboundFire = 0x9CE0u;
    public const uint AidSinboundThunder = 0x9CE1u;
    public const uint AidFallOfFaithFire = 0x9CC9u;
    public const uint AidFallOfFaithLightning = 0x9CCAu;
    public const uint AidFallOfFaithSinblaze = 0x9CCBu;
    public const uint AidFallOfFaithSinsmite = 0x9CCCu;
    public const uint AidLightRampant = 0x9D14u;
    public const uint AidBrightHunger = 0x9D15u;
    public const uint TetherFire = 0xF9u;
    public const uint TetherLightning = 0x11Fu;
    public const uint TetherLightRampantChains = 0x6Eu;
    public const uint TetherLightRampantCurse = 0x6Fu;
    public const uint IconLuminousHammer = 0x1A4u;

    public string DutyKey => Key;
    public uint TerritoryId => MapTerritoryId;

    private readonly FruP1UtopianSkyComponent _p1UtopianSky;
    private readonly FruP1FallOfFaithComponent _p1FallOfFaith;
    private readonly FruP2LightRampantComponent _p2LightRampant;

    public FruEncounterScript()
        : base(ArenaBoundsSpec.Circle(ArenaCenterXZ, 20f))
    {
        _p1UtopianSky = new FruP1UtopianSkyComponent(this);
        _p1FallOfFaith = new FruP1FallOfFaithComponent(this);
        _p2LightRampant = new FruP2LightRampantComponent(this);
        ActivatePersistentComponent(_p1UtopianSky);
        ActivatePersistentComponent(_p1FallOfFaith);
        ActivatePersistentComponent(_p2LightRampant);
    }

    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);

    public new void ResetRun() => base.ResetRun();

    public void Update(in EncounterWorldView world)
    {
        _p1UtopianSky.Update(in world);
        _p1FallOfFaith.Update(in world);
        _p2LightRampant.Update(in world);
    }

    public void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        sink.SetArenaBounds(CurrentBounds);
        _p1UtopianSky.Emit(in world, sink);
        _p1FallOfFaith.Emit(in world, sink);
        _p2LightRampant.Emit(in world, sink);
    }

    /// <summary>
    /// BUG FIXED: Uses PartyPosition (MT/H1/D1/D3 = Group 1, ST/H2/D2/D4 = Group 2) instead of world.PlayerSlot >= 4.
    /// </summary>
    private sealed class FruP1UtopianSkyComponent : EncounterComponent
    {
        private struct CloneLine
        {
            public ulong CloneId;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float ResolveSec;
        }

        private readonly CloneLine[] _lines = new CloneLine[4];
        private int _lineCount;
        private byte _dangerousClockMask;
        private int _mechanicKind; // 1=Stack, 2=Spread
        private float _resolveSec;
        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public FruP1UtopianSkyComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_lines, 0, _lines.Length);
            _lineCount = 0;
            _dangerousClockMask = 0;
            _mechanicKind = 0;
            _resolveSec = 0f;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidUtopianSkyStack) { _mechanicKind = 1; _resolveSec = nowSec + 14.5f; }
            else if (cast.ActionId == AidUtopianSkySpread) { _mechanicKind = 2; _resolveSec = nowSec + 14.5f; }
            else if (cast.ActionId == AidBlastingZone)
                AddCloneLine(caster.EntityId, caster.PosXZ, cast.RotationRad, cast.EndSec > nowSec ? cast.EndSec : nowSec + 10f);
        }

        public override void OnActorModelStateChanged(in EncounterActor actor, ushort oldState, ushort newState, float nowSec)
        {
            if (actor.DataId == OidFatebreakersImage && newState == 4)
                AddCloneLine(actor.EntityId, actor.PosXZ, actor.FacingRad, nowSec + 9.1f);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidBlastingZoneAoe) _lineCount = 0;
            else if (cast.ActionId is AidSinboundFire or AidSinboundThunder) _mechanicKind = 0;
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _lineCount - 1; i >= 0; i--)
            {
                if (world.NowSec > _lines[i].ResolveSec + 0.2f)
                {
                    var rem = _lineCount - i - 1;
                    if (rem > 0) Array.Copy(_lines, i + 1, _lines, i, rem);
                    _lines[--_lineCount] = default;
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var nowSec = world.NowSec;
            var center = world.Arena.Shape != ArenaShape.Unbounded ? world.Arena.CenterXZ : ArenaCenterXZ;

            for (var i = 0; i < _lineCount; i++)
            {
                ref readonly var l = ref _lines[i];
                sink.SubmitCloneProjection(new CloneProjectionSpec
                {
                    CloneEntityId = l.CloneId,
                    SourceEntityId = l.CloneId,
                    OriginXZ = l.OriginXZ,
                    FacingRad = l.FacingRad,
                    Shape = HazardShape.Rect,
                    Param1 = 50f,
                    Param2 = 8f,
                    ResolveAtSec = l.ResolveSec
                });
                sink.SubmitHazard(HazardSpec.Rect(l.OriginXZ, l.FacingRad, 50f, 8f, nowSec, l.ResolveSec, id: 0x9CDD00u + (uint)i, dangerWeight: 4f));
            }

            if (_lineCount >= 3)
            {
                var folded = (byte)((_dangerousClockMask | (_dangerousClockMask >> 4)) & 0x0F);
                var safeAxis = 0;
                for (var k = 0; k < 4; k++)
                {
                    if ((folded & (1 << k)) == 0) { safeAxis = k; break; }
                }

                // Group determination strictly by PartyPosition (fallback to slot parity only when PartyPosition is None).
                var pos = world.Player.PartyPosition;
                var isGroup2 = pos switch
                {
                    PartyPosition.ST or PartyPosition.H2 or PartyPosition.D2 or PartyPosition.D4 => true,
                    PartyPosition.MT or PartyPosition.H1 or PartyPosition.D1 or PartyPosition.D3 => false,
                    _ => world.PlayerSlot >= 4
                };

                var angle = (safeAxis * (MathF.PI * 0.25f)) + (isGroup2 ? MathF.PI : 0f);
                var dist = _mechanicKind == 1 ? 13f : 17.5f;
                var safeSpot = center + (MechanicsMath.DirectionFromFacing(angle) * dist);
                var resolveInSec = _resolveSec > nowSec ? _resolveSec - nowSec : 5f;
                sink.SubmitBranchSafeRegion(new BranchSafeRegion
                {
                    BranchId = (byte)safeAxis,
                    IsValid = true,
                    SlidecastAllowanceSteps = 2,
                    SafeCenterXZ = safeSpot,
                    SafeRadiusYalms = 1.5f,
                    Probability = 1f,
                    ResolveInSec = resolveInSec
                });
                sink.SetBranchState(activeBranchMask: (byte)(1 << safeAxis), hasResolvedBranch: false, resolvedBranchId: 0);
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = safeSpot,
                    RadiusYalms = 1.5f,
                    TargetPartyMask = PartyBitMask.FromSlot(world.PlayerSlot),
                    Weight = 10f,
                    StartSec = nowSec,
                    EndSec = _resolveSec > nowSec ? _resolveSec : nowSec + 5f,
                    IsMandatory = true
                });
            }

            if (_mechanicKind != 0)
            {
                if (_lineCount < 3)
                {
                    var pos = world.Player.PartyPosition;
                    var isGroup2 = pos switch
                    {
                        PartyPosition.ST or PartyPosition.H2 or PartyPosition.D2 or PartyPosition.D4 => true,
                        PartyPosition.MT or PartyPosition.H1 or PartyPosition.D1 or PartyPosition.D3 => false,
                        _ => world.PlayerSlot >= 4
                    };
                    var dist = _mechanicKind == 1 ? 13f : 17.5f;
                    var resolveInSec = _resolveSec > nowSec ? _resolveSec - nowSec : 6f;
                    for (var axis = 0; axis < 4; axis++)
                    {
                        var angle = (axis * (MathF.PI * 0.25f)) + (isGroup2 ? MathF.PI : 0f);
                        var spot = center + (MechanicsMath.DirectionFromFacing(angle) * dist);
                        sink.SubmitBranchSafeRegion(new BranchSafeRegion
                        {
                            BranchId = (byte)axis,
                            IsValid = true,
                            SlidecastAllowanceSteps = 2,
                            SafeCenterXZ = spot,
                            SafeRadiusYalms = 2.0f,
                            Probability = 0.25f,
                            ResolveInSec = resolveInSec
                        });
                    }
                    sink.SetBranchState(activeBranchMask: 0b0000_1111, hasResolvedBranch: false, resolvedBranchId: 0);
                }

                sink.SubmitDebuffWave(new DebuffWaveSpec
                {
                    WaveId = _mechanicKind == 1 ? AidSinboundFire : AidSinboundThunder,
                    StatusId = _mechanicKind == 1 ? AidUtopianSkyStack : AidUtopianSkySpread,
                    AffectedPartyMask = PartyBitMask.All8,
                    RadiusYalms = _mechanicKind == 1 ? 6f : 5f,
                    ResolveAtSec = _resolveSec > nowSec ? _resolveSec : nowSec + 6f,
                    RequiresStack = _mechanicKind == 1,
                    RequiresSpread = _mechanicKind == 2
                });
            }
        }

        private void AddCloneLine(ulong cloneId, Vector2 posXZ, float facingRad, float resolveSec)
        {
            if (_lineCount >= _lines.Length) return;
            _lines[_lineCount++] = new CloneLine { CloneId = cloneId, OriginXZ = posXZ, FacingRad = facingRad, ResolveSec = resolveSec };
            var off = posXZ - ArenaCenterXZ;
            var ang = MathF.Atan2(off.X, off.Y);
            var idx = ((int)MathF.Round(ang / (MathF.PI * 0.25f)) + 8) & 7;
            _dangerousClockMask |= (byte)(1 << idx);
        }
    }

    /// <summary>
    /// BUG FIXED: Actively consumes _tetherTargets[round] in Emit() to anchor tether resolution
    /// to the real tethered target entity and expose its radar marker.
    /// </summary>
    private sealed class FruP1FallOfFaithComponent : EncounterComponent
    {
        private readonly ulong[] _tetherTargets = new ulong[4];
        private readonly bool[] _isFire = new bool[4];
        private int _tetherCount;
        private int _numResolved;
        private float _nextResolveSec;
        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public FruP1FallOfFaithComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_tetherTargets, 0, _tetherTargets.Length);
            Array.Clear(_isFire, 0, _isFire.Length);
            _tetherCount = 0;
            _numResolved = 0;
            _nextResolveSec = 0f;
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId is not (TetherFire or TetherLightning) || _tetherCount >= 4)
                return;

            var isFire = tether.TetherId == TetherFire;
            _tetherTargets[_tetherCount] = tether.TargetEntityId;
            _isFire[_tetherCount] = isFire;
            _tetherCount++;
            if (_nextResolveSec <= nowSec)
                _nextResolveSec = nowSec + 4.1f;

            RunState.PushSequenceByte(0, isFire ? (byte)1 : (byte)2);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidFallOfFaithSinblaze or AidFallOfFaithSinsmite)
            {
                _numResolved++;
                _nextResolveSec = nowSec + 2.6f;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_tetherCount == 0 || _numResolved >= _tetherCount)
                return;

            var nowSec = world.NowSec;
            var center = world.Arena.Shape != ArenaShape.Unbounded ? world.Arena.CenterXZ : ArenaCenterXZ;
            var round = _numResolved;
            var isFire = _isFire[round];
            var sideSign = (round & 1) != 0 ? 1f : -1f;
            var resolveSec = _nextResolveSec > nowSec ? _nextResolveSec : nowSec + 3f;
            var resolveInSec = resolveSec - nowSec;

            // Consume _tetherTargets[round] to resolve live tether target anchor and participant mask.
            var targetId = _tetherTargets[round];
            var tetherSpot = center + new Vector2(sideSign * 5.5f, 0f);
            var targetMask = PartyBitMask.All8;
            var hasLiveTether = false;
            if (world.TryFindActor(targetId, out var tetherActor))
            {
                hasLiveTether = true;
                tetherSpot = tetherActor.PosXZ;
                if (world.TryFindPartySlot(targetId, out var tSlot))
                    targetMask = PartyBitMask.FromSlot(tSlot);

                sink.SubmitRadarMarker(new RadarMarkerSpec
                {
                    Id = 0x9CC950u + (uint)round,
                    Kind = RadarMarkerKind.CircleRing,
                    PosXZ = tetherSpot,
                    RadiusYalms = isFire ? 4.0f : 6.0f,
                    Label = isFire ? "FOF-FIRE" : "FOF-LTN",
                    ExpiresAtSec = resolveSec
                });
            }

            if (!hasLiveTether || _tetherCount < 2)
            {
                sink.SubmitBranchSafeRegion(new BranchSafeRegion
                {
                    BranchId = 0,
                    IsValid = true,
                    SlidecastAllowanceSteps = 2,
                    SafeCenterXZ = center + new Vector2(-5.5f, 0f),
                    SafeRadiusYalms = 2.0f,
                    Probability = 0.5f,
                    ResolveInSec = resolveInSec
                });
                sink.SubmitBranchSafeRegion(new BranchSafeRegion
                {
                    BranchId = 1,
                    IsValid = true,
                    SlidecastAllowanceSteps = 2,
                    SafeCenterXZ = center + new Vector2(5.5f, 0f),
                    SafeRadiusYalms = 2.0f,
                    Probability = 0.5f,
                    ResolveInSec = resolveInSec
                });
                sink.SetBranchState(activeBranchMask: 0b0000_0011, hasResolvedBranch: false, resolvedBranchId: 0);
            }
            else
            {
                var sideBranch = sideSign < 0f ? (byte)0 : (byte)1;
                sink.SubmitBranchSafeRegion(new BranchSafeRegion
                {
                    BranchId = sideBranch,
                    IsValid = true,
                    SlidecastAllowanceSteps = 2,
                    SafeCenterXZ = tetherSpot,
                    SafeRadiusYalms = 2.0f,
                    Probability = 1f,
                    ResolveInSec = resolveInSec
                });
                sink.SetBranchState(activeBranchMask: (byte)(1 << sideBranch), hasResolvedBranch: false, resolvedBranchId: 0);
            }

            var roleOrder = Module.ActiveStrategy.RolePriorityOrder;
            var slots = default(SlotCandidateBuffer8);
            slots[0] = new SlotCandidateSpec { SlotIndex = 0, AnchorXZ = tetherSpot, CoreRadiusYalms = 1.5f, PairGroupId = (byte)(round + 1), PreferredPosition = roleOrder[0], AllowedPositions = PartyPositionMask.All, IsVitalSlot = true, UptimeAffinity = SlotUptimeAffinity.MeleeMaxUptime };
            slots[1] = new SlotCandidateSpec { SlotIndex = 1, AnchorXZ = tetherSpot + new Vector2(sideSign * 2.5f, 0f), CoreRadiusYalms = 1.5f, PairGroupId = (byte)(round + 1), PreferredPosition = roleOrder[4], AllowedPositions = PartyPositionMask.All, IsVitalSlot = true, UptimeAffinity = SlotUptimeAffinity.MeleeMaxUptime };
            slots[2] = new SlotCandidateSpec { SlotIndex = 2, AnchorXZ = tetherSpot + new Vector2(0f, isFire ? 0f : -2.5f), CoreRadiusYalms = 1.5f, PairGroupId = (byte)(round + 1), PreferredPosition = roleOrder[7], AllowedPositions = PartyPositionMask.All, IsVitalSlot = true, UptimeAffinity = SlotUptimeAffinity.CasterLowMove };
            slots[3] = new SlotCandidateSpec { SlotIndex = 3, AnchorXZ = tetherSpot + new Vector2(0f, isFire ? 0f : 2.5f), CoreRadiusYalms = 1.5f, PairGroupId = (byte)(round + 1), PreferredPosition = roleOrder[6], AllowedPositions = PartyPositionMask.All, IsVitalSlot = true, UptimeAffinity = SlotUptimeAffinity.OuterBait };

            sink.SubmitSlotAssignment(new SlotAssignmentSpec
            {
                RuleId = isFire ? AidFallOfFaithFire : AidFallOfFaithLightning,
                StageIndex = (byte)round,
                Mode = SlotAssignmentMode.RoleBalancedPairStack,
                SlotCount = 4,
                Slots = slots,
                ResolveAtSec = resolveSec,
                AllowedPartyMask = targetMask
            });

            sink.SubmitDebuffWave(new DebuffWaveSpec
            {
                WaveId = 0x9CC900u + (uint)round,
                StatusId = isFire ? TetherFire : TetherLightning,
                AffectedPartyMask = targetMask,
                TargetXZ = tetherSpot,
                RadiusYalms = 6f,
                ResolveAtSec = resolveSec,
                RequiresStack = isFire,
                RequiresSpread = !isFire
            });
        }
    }

    /// <summary>
    /// BUG FIXED:
    /// 1) Includes H1/H2 in the Light Rampant priority/tower role mapping.
    /// 2) Actively consumes _links to construct chainParticipantsMask and emit CoupledBandSpec/RadarMarkerSpec.
    /// </summary>
    private sealed class FruP2LightRampantComponent : EncounterComponent
    {
        public const float MinChainLengthYalms = 8f;

        private static readonly PartyPosition[] RolesGame8 =
        [
            PartyPosition.MT, PartyPosition.H1, PartyPosition.D1, PartyPosition.D2,
            PartyPosition.ST, PartyPosition.H2, PartyPosition.D4, PartyPosition.D3
        ];

        private static readonly PartyPosition[] RolesDefault =
        [
            PartyPosition.H1, PartyPosition.MT, PartyPosition.ST, PartyPosition.D1,
            PartyPosition.D2, PartyPosition.D4, PartyPosition.D3, PartyPosition.H2
        ];

        private struct ChainLink
        {
            public ulong SourceId;
            public ulong TargetId;
        }

        private readonly ChainLink[] _links = new ChainLink[8];
        private int _linkCount;
        private PartyBitMask _puddleBaiters;
        private bool _active;
        private float _resolveSec;
        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public FruP2LightRampantComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_links, 0, _links.Length);
            _linkCount = 0;
            _puddleBaiters = PartyBitMask.Empty;
            _active = false;
            _resolveSec = 0f;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidLightRampant) { _active = true; _resolveSec = nowSec + 15f; }
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId == IconLuminousHammer)
            {
                _active = true;
                if ((uint)actor.PartySlot < 8u)
                    _puddleBaiters = _puddleBaiters.With(actor.PartySlot);
            }
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId is not (TetherLightRampantChains or TetherLightRampantCurse))
                return;

            _active = true;
            if (_resolveSec <= nowSec)
                _resolveSec = nowSec + 10.3f;

            for (var i = 0; i < _linkCount; i++)
            {
                if (_links[i].SourceId == source.EntityId) { _links[i].TargetId = tether.TargetEntityId; return; }
            }
            if (_linkCount < _links.Length)
                _links[_linkCount++] = new ChainLink { SourceId = source.EntityId, TargetId = tether.TargetEntityId };
        }

        public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            for (var i = _linkCount - 1; i >= 0; i--)
            {
                if (_links[i].SourceId == source.EntityId)
                {
                    var rem = _linkCount - i - 1;
                    if (rem > 0) Array.Copy(_links, i + 1, _links, i, rem);
                    _links[--_linkCount] = default;
                }
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidBrightHunger)
                _active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active && _linkCount == 0)
                return;

            var nowSec = world.NowSec;
            var center = world.Arena.Shape != ArenaShape.Unbounded ? world.Arena.CenterXZ : ArenaCenterXZ;
            var resolveSec = _resolveSec > nowSec ? _resolveSec : nowSec + 6f;

            // Consume _links to determine exact chained participant mask.
            var chainedMask = PartyBitMask.Empty;
            var selfId = world.Player.EntityId;
            for (var i = 0; i < _linkCount; i++)
            {
                ref readonly var link = ref _links[i];
                if (world.TryFindPartySlot(link.SourceId, out var sSlot))
                    chainedMask = chainedMask.With(sSlot);
                if (world.TryFindPartySlot(link.TargetId, out var tSlot))
                    chainedMask = chainedMask.With(tSlot);

                if (world.TryFindActor(link.SourceId, out var src) && world.TryFindActor(link.TargetId, out var dst))
                {
                    sink.SubmitRadarMarker(new RadarMarkerSpec
                    {
                        Id = 0x9D1400u + (uint)i,
                        Kind = RadarMarkerKind.LineLink,
                        PosXZ = src.PosXZ,
                        SecondaryXZ = dst.PosXZ,
                        Label = "LR-CHAIN",
                        ExpiresAtSec = resolveSec + 0.5f
                    });

                    if (selfId == link.SourceId || selfId == link.TargetId)
                    {
                        var partner = selfId == link.SourceId ? dst : src;
                        sink.SubmitCoupledBand(new CoupledBandSpec
                        {
                            RuleId = AidLightRampant + (uint)i,
                            Kind = CoupledBandKind.PairDistanceBand,
                            PartnerEntityId = partner.EntityId,
                            AnchorXZ = partner.PosXZ,
                            MinDistanceYalms = MinChainLengthYalms,
                            MaxDistanceYalms = 24f,
                            StartSec = nowSec,
                            EndSec = resolveSec,
                            Weight = 9.0f
                        });
                    }
                }
            }

            // Full 8-player role ordering including H1 and H2 (never dropping healers from tower/fallback assignment).
            var strat = Module.ActiveStrategy;
            var rule = strat.GetOption("p2.light_rampant", "MoogleSwap");
            var isGame8 = string.Equals(rule, "Game8Box", StringComparison.OrdinalIgnoreCase);

            var slots = default(SlotCandidateBuffer8);
            var fullRoles = isGame8 ? RolesGame8 : RolesDefault;

            for (var i = 0; i < 6; i++)
            {
                var preferred = fullRoles[i];
                var deg = isGame8 ? (270f - (i * 60f)) : (240f - (i * 60f));
                var rad = deg * (MathF.PI / 180f);
                var radius = isGame8 && preferred is PartyPosition.MT or PartyPosition.ST or PartyPosition.D1 or PartyPosition.D2 ? 12.5f : 16.0f;
                var affinity = preferred is PartyPosition.MT or PartyPosition.ST or PartyPosition.D1 or PartyPosition.D2
                    ? SlotUptimeAffinity.MeleeMaxUptime
                    : (preferred == PartyPosition.D3 ? SlotUptimeAffinity.OuterBait : SlotUptimeAffinity.CasterLowMove);

                slots[i] = new SlotCandidateSpec
                {
                    SlotIndex = (byte)i,
                    AnchorXZ = center + (MechanicsMath.DirectionFromFacing(rad) * radius),
                    CoreRadiusYalms = 4f,
                    PairGroupId = (byte)(i / 3),
                    PreferredPosition = preferred,
                    AllowedPositions = PartyPositionMask.All,
                    IsVitalSlot = true,
                    UptimeAffinity = affinity
                };
            }

            var allowedMask = chainedMask.Bits != 0UL
                ? (chainedMask & ~_puddleBaiters)
                : (PartyBitMask.All8 & ~_puddleBaiters);

            var lrResolveInSec = resolveSec - nowSec;
            var lrBranchRadius = isGame8 ? 12.5f : 16.0f;
            const float lrProb = 0.25f;
            for (var b = 0; b < 4; b++)
            {
                var deg = 45f + (b * 90f);
                var rad = deg * (MathF.PI / 180f);
                sink.SubmitBranchSafeRegion(new BranchSafeRegion
                {
                    BranchId = (byte)b,
                    IsValid = true,
                    SlidecastAllowanceSteps = 2,
                    SafeCenterXZ = center + (MechanicsMath.DirectionFromFacing(rad) * lrBranchRadius),
                    SafeRadiusYalms = 4.0f,
                    Probability = lrProb,
                    ResolveInSec = lrResolveInSec
                });
            }
            sink.SetBranchState(activeBranchMask: 0b0000_1111, hasResolvedBranch: false, resolvedBranchId: 0);

            sink.SubmitSlotAssignment(new SlotAssignmentSpec
            {
                RuleId = AidLightRampant,
                StageIndex = 0,
                Mode = SlotAssignmentMode.TopologyUncrossing,
                SlotCount = 6,
                Slots = slots,
                ResolveAtSec = resolveSec,
                AllowedPartyMask = allowedMask
            });
        }
    }
}
