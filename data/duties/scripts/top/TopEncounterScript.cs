using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Top;

/// <summary>
/// TOP dynamic cross-phase encounter script (non-compiled runtime script).
/// Includes BUG FIX: TopP1ProgramLoopComponent now binds tower/tether slots to InLine1..4 orders
/// and places outer tether bait spots perpendicular to the actual tower axis to avoid tower overlap.
/// </summary>
public sealed class TopEncounterScript : EncounterModule, IEncounterScript
{
    public const string Key = "top";
    public const uint MapTerritoryId = 1122u;
    public static readonly Vector2 ArenaCenterXZ = new(100f, 100f);

    public const uint OidTower2 = 0x1EB83Du;
    public const uint AidProgramLoop = 0x7B03u;
    public const uint AidStorageViolation1 = 0x7B04u;
    public const uint AidStorageViolationObliteration = 0x7B06u;
    public const uint AidBlaster = 0x7B07u;
    public const uint AidBlasterAoe = 0x7B0Au;
    public const uint SidInLine1 = 0xBBCu;
    public const uint SidInLine2 = 0xBBDu;
    public const uint SidInLine3 = 0xBBEu;
    public const uint SidInLine4 = 0xBBFu;
    public const uint TetherBlaster = 0x59u;

    public string DutyKey => Key;
    public uint TerritoryId => MapTerritoryId;

    private readonly TopP1ProgramLoopComponent _p1Looper;

    public TopEncounterScript()
        : base(ArenaBoundsSpec.Circle(ArenaCenterXZ, 20f))
    {
        _p1Looper = new TopP1ProgramLoopComponent(this);
        ActivatePersistentComponent(_p1Looper);
    }

    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);

    public new void ResetRun() => base.ResetRun();

    public void Update(in EncounterWorldView world) => _p1Looper.Update(in world);

    public void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        sink.SetArenaBounds(CurrentBounds);
        _p1Looper.Emit(in world, sink);
    }

    /// <summary>
    /// BUG FIXED:
    /// 1) Tower and tether slot assignments now enforce InLine1..4 eligibility masks.
    /// 2) Outer tether bait anchors are computed orthogonal to the actual active tower angles.
    /// </summary>
    private sealed class TopP1ProgramLoopComponent : EncounterComponent
    {
        private const float TowerRadius = 3f;
        private const float PantokratorReserveDelaySec = 63f;

        private readonly byte[] _playerOrder = new byte[8];
        private readonly Vector2[] _towers = new Vector2[8];
        private int _towerCount;
        private float _looperStartSec;
        private float _nextWaveResolveSec;
        private bool _hasStartSec;
        private int _numTowersDone;
        private int _numTethersDone;
        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public TopP1ProgramLoopComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_playerOrder, 0, _playerOrder.Length);
            Array.Clear(_towers, 0, _towers.Length);
            _towerCount = 0;
            _looperStartSec = 0f;
            _nextWaveResolveSec = 0f;
            _hasStartSec = false;
            _numTowersDone = 0;
            _numTethersDone = 0;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidProgramLoop)
            {
                _looperStartSec = nowSec;
                _hasStartSec = true;
                _nextWaveResolveSec = nowSec + 18f;
                RunState.SetFloat("top_p1_looper_start_sec", nowSec);
            }
            else if (cast.ActionId == AidBlaster)
            {
                if (!_hasStartSec)
                {
                    _looperStartSec = nowSec;
                    _hasStartSec = true;
                    RunState.SetFloat("top_p1_looper_start_sec", nowSec);
                }
                _nextWaveResolveSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 7.9f;
            }
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            byte order = status.StatusId switch
            {
                SidInLine1 => 1,
                SidInLine2 => 2,
                SidInLine3 => 3,
                SidInLine4 => 4,
                _ => 0
            };
            if (order == 0)
                return;

            var slot = actor.PartySlot >= 0 ? actor.PartySlot : (actor.IsPlayer ? 0 : -1);
            if ((uint)slot < 8u)
            {
                _playerOrder[slot] = order;
                RunState.SetInt64("top_p1_inline_slot_" + slot, order);
            }
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId == OidTower2 && _towerCount < _towers.Length)
                _towers[_towerCount++] = actor.PosXZ;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidStorageViolation1 or AidStorageViolationObliteration)
            {
                _numTowersDone++;
                if ((_numTowersDone & 1) == 0)
                    _nextWaveResolveSec = nowSec + 9f;
            }
            else if (cast.ActionId == AidBlasterAoe)
            {
                _numTethersDone++;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = 0; i < world.Statuses.Length; i++)
            {
                var st = world.Statuses[i];
                byte order = st.StatusId switch
                {
                    SidInLine1 => 1,
                    SidInLine2 => 2,
                    SidInLine3 => 3,
                    SidInLine4 => 4,
                    _ => 0
                };
                if (order != 0 && world.TryFindPartySlot(st.TargetEntityId, out var slot) && (uint)slot < 8u)
                    _playerOrder[slot] = order;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_hasStartSec)
                return;

            var nowSec = world.NowSec;
            var baseStart = _looperStartSec;

            // Reserve Sprint across phase boundary for Pantokrator (+63s).
            var reserveStart = baseStart + PantokratorReserveDelaySec;
            if (nowSec <= baseStart + 75f && reserveStart > nowSec + 1f)
            {
                sink.SubmitSprintWindow(new SprintWindowSpec
                {
                    WindowId = 0x7B0Bu,
                    Priority = SprintPriority.MandatoryHard,
                    StartSec = reserveStart,
                    EndSec = reserveStart + 10f,
                    MinDistanceYalms = 24f,
                    ReasonCode = "top_p1_pantokrator_reserve_63s"
                });
            }

            if ((_numTowersDone >= 8 && _numTethersDone >= 8) || nowSec > baseStart + 55f)
                return;

            var center = world.Arena.Shape != ArenaShape.Unbounded ? world.Arena.CenterXZ : ArenaCenterXZ;
            var roundIdx = Math.Clamp(_numTowersDone >> 1, 0, 3);
            var nextTowerOrder = (byte)(roundIdx + 1);
            var nextTetherOrder = (byte)(((roundIdx + 2) & 3) + 1);
            var resolveSec = _nextWaveResolveSec > nowSec ? _nextWaveResolveSec : nowSec + 6f;

            var towerEligible = BuildOrderMask(nextTowerOrder);
            var tetherEligible = BuildOrderMask(nextTetherOrder);
            var strategy = Module.ActiveStrategy;
            var useStandard = string.Equals(strategy.GetOption("p1.looper_priority", "H1MTSTD1D2D3D4H2"), "MTSTH1H2D1D2D3D4", StringComparison.OrdinalIgnoreCase);

            var startTowerIdx = Math.Min(_numTowersDone, Math.Max(0, _towerCount - 2));
            var activeTowers = Math.Min(2, Math.Max(0, _towerCount - startTowerIdx));

            // 1. Tower slots restricted to players with matching InLine order.
            if (activeTowers > 0)
            {
                var towerSlots = default(SlotCandidateBuffer8);
                for (var i = 0; i < activeTowers; i++)
                {
                    var towerPos = _towers[startTowerIdx + i];
                    towerSlots[i] = new SlotCandidateSpec
                    {
                        SlotIndex = (byte)i,
                        AnchorXZ = towerPos,
                        CoreRadiusYalms = TowerRadius,
                        PairGroupId = nextTowerOrder,
                        PreferredPosition = useStandard ? (i == 0 ? PartyPosition.MT : PartyPosition.ST) : (i == 0 ? PartyPosition.H1 : PartyPosition.MT),
                        AllowedPositions = PartyPositionMask.All,
                        IsVitalSlot = true,
                        UptimeAffinity = i == 0 ? SlotUptimeAffinity.MeleeMaxUptime : SlotUptimeAffinity.CasterLowMove
                    };

                    sink.SubmitRadarMarker(new RadarMarkerSpec
                    {
                        Id = 0x7B0400u + (uint)((roundIdx * 4) + i),
                        Kind = RadarMarkerKind.CircleRing,
                        PosXZ = towerPos,
                        RadiusYalms = TowerRadius,
                        Label = i == 0 ? "TWR-1" : "TWR-2",
                        ExpiresAtSec = resolveSec + 0.5f
                    });

                    var selfSlot = world.PlayerSlot;
                    var selfOrder = (uint)selfSlot < 8u ? _playerOrder[selfSlot] : (byte)0;
                    if (selfOrder != 0 && selfOrder != nextTowerOrder)
                    {
                        sink.SubmitHazard(HazardSpec.Circle(towerPos, TowerRadius, nowSec, resolveSec, id: 0x7B0410u + (uint)i, dangerWeight: 2.5f));
                    }
                }

                sink.SubmitSlotAssignment(new SlotAssignmentSpec
                {
                    RuleId = AidProgramLoop,
                    StageIndex = (byte)roundIdx,
                    Mode = SlotAssignmentMode.PriorityQueue,
                    SlotCount = (byte)activeTowers,
                    Slots = towerSlots,
                    ResolveAtSec = resolveSec,
                    AllowedPartyMask = towerEligible.Bits != 0UL ? towerEligible : PartyBitMask.All8
                });
            }

            // 2. Outer tether bait spots positioned orthogonal to the ACTUAL tower axis so they never overlap towers.
            var tetherAxisRad = MathF.PI * 0.5f;
            if (activeTowers > 0)
            {
                var t0 = _towers[startTowerIdx] - center;
                var towerAngle = MathF.Atan2(t0.X, t0.Y);
                var candA = MechanicsMath.NormalizeSignedAngle(towerAngle + (MathF.PI * 0.5f));
                var candB = MechanicsMath.NormalizeSignedAngle(towerAngle - (MathF.PI * 0.5f));
                tetherAxisRad = candA;
                if (activeTowers == 2)
                {
                    var t1 = _towers[startTowerIdx + 1] - center;
                    var a1 = MathF.Atan2(t1.X, t1.Y);
                    var sepA = MathF.Min(MathF.Abs(MechanicsMath.AngleDelta(candA, towerAngle)), MathF.Abs(MechanicsMath.AngleDelta(candA, a1)));
                    var sepB = MathF.Min(MathF.Abs(MechanicsMath.AngleDelta(candB, towerAngle)), MathF.Abs(MechanicsMath.AngleDelta(candB, a1)));
                    if (sepB > sepA)
                        tetherAxisRad = candB;
                }
            }
            else if (!strategy.PreferClockwise)
            {
                tetherAxisRad = -MathF.PI * 0.5f;
            }

            var tetherSlots = default(SlotCandidateBuffer8);
            for (var k = 0; k < 2; k++)
            {
                var ang = tetherAxisRad + (k == 0 ? 0f : MathF.PI);
                tetherSlots[k] = new SlotCandidateSpec
                {
                    SlotIndex = (byte)k,
                    AnchorXZ = center + (MechanicsMath.DirectionFromFacing(ang) * 18f),
                    CoreRadiusYalms = 1.5f,
                    PairGroupId = nextTetherOrder,
                    PreferredPosition = k == 0 ? PartyPosition.D3 : PartyPosition.D4,
                    AllowedPositions = PartyPositionMask.All,
                    IsVitalSlot = true,
                    UptimeAffinity = k == 0 ? SlotUptimeAffinity.OuterBait : SlotUptimeAffinity.RangedFlex
                };
            }

            if (tetherEligible.Bits != 0UL || activeTowers > 0)
            {
                sink.SubmitSlotAssignment(new SlotAssignmentSpec
                {
                    RuleId = AidBlaster,
                    StageIndex = (byte)roundIdx,
                    Mode = SlotAssignmentMode.PriorityQueue,
                    SlotCount = 2,
                    Slots = tetherSlots,
                    ResolveAtSec = resolveSec,
                    AllowedPartyMask = tetherEligible.Bits != 0UL ? tetherEligible : PartyBitMask.All8
                });
            }
        }

        private PartyBitMask BuildOrderMask(byte order)
        {
            var mask = PartyBitMask.Empty;
            for (var s = 0; s < 8; s++)
            {
                if (_playerOrder[s] == order)
                    mask = mask.With(s);
            }
            return mask;
        }
    }
}
