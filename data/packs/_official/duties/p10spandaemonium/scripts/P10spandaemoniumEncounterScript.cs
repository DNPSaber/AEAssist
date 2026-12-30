using System;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.P10spandaemonium;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 939 for duty 'p10spandaemonium' (Territory 1150).
/// </summary>
public sealed class P10spandaemoniumEncounterScript : EcsEncounterModule
{
    public const string Key = "p10spandaemonium";
    public const uint MapTerritoryId = 1150u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    private static readonly ArenaBoundsSpec MainIsland = ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 13f, 15f);
    private static readonly ArenaBoundsSpec WestIsland = ArenaBoundsSpec.Rect(new Vector2(75f, 85f), 4f, 15f);
    private static readonly ArenaBoundsSpec EastIsland = ArenaBoundsSpec.Rect(new Vector2(125f, 85f), 4f, 15f);

    private static readonly Vector2[] MainPoly = MakeRect(new Vector2(100f, 100f), 13f, 15f);
    private static readonly Vector2[] WestPoly = MakeRect(new Vector2(75f, 85f), 4f, 15f);
    private static readonly Vector2[] EastPoly = MakeRect(new Vector2(125f, 85f), 4f, 15f);
    private static readonly Vector2[] LeftBridgePoly = MakeRect(new Vector2(83f, 92.5f), 4f, 1f);
    private static readonly Vector2[] RightBridgePoly = MakeRect(new Vector2(117f, 92.5f), 4f, 1f);

    private static readonly ArenaBoundsSpec DefaultArena = ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([MainPoly, WestPoly, EastPoly]));
    private static readonly ArenaBoundsSpec ArenaWithLeftBridge = ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([MainPoly, WestPoly, EastPoly, LeftBridgePoly]));
    private static readonly ArenaBoundsSpec ArenaWithRightBridge = ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([MainPoly, WestPoly, EastPoly, RightBridgePoly]));
    private static readonly ArenaBoundsSpec ArenaWithBothBridges = ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([MainPoly, WestPoly, EastPoly, LeftBridgePoly, RightBridgePoly]));

    private static Vector2[] MakeRect(Vector2 center, float halfW, float halfL) =>
    [
        new Vector2(center.X - halfW, center.Y - halfL),
        new Vector2(center.X + halfW, center.Y - halfL),
        new Vector2(center.X + halfW, center.Y + halfL),
        new Vector2(center.X - halfW, center.Y + halfL)
    ];

    public P10spandaemoniumEncounterScript()
        : base(DefaultArena)
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Savage/P10SPandaemonium/P10SPandaemonium.cs
        // 3-platform arena: main (100,100) 13x15, W (75,85) 4x15, E (125,85) 4x15 with dynamic L/R bridges
        b.BaseArena(DefaultArena);
        b.Oid(0x3F1Du, 10, isBoss: true);
        b.SimpleAoe(33447u, HazardShape.Donut, 40f, 12f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(33446u, HazardShape.Circle, 36f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(34736u, HazardShape.Rect, 50f, 3.5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(33415u, HazardShape.Donut, 8f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(33413u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(33406u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(33422u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(33418u, HazardShape.Rect, 30f, 25f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(33430u, HazardShape.Cone, 50f, 0.175f, 0f, AoeOriginSource.CastLocation, isCharge: false);

        // Pandaemoniac Turrets / Jade Passage beams
        b.SimpleAoe(33420u, HazardShape.Rect, 80f, 1f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 1f);
        // Harrowing Hell (33423-33428, 34489-34492) is handled as an 8-man tank-front wild charge stack by HarrowingHellComponent.
        b.CombatHint(CombatHintKind.Raidwide, actionId: 33428u, severity: 4, hintCode: "harrowing_hell_knockback");
        // Meltdown target selection cue
        b.CombatHint(CombatHintKind.Raidwide, actionId: 26708u, severity: 3, hintCode: "meltdown_target_select");
        // Status debuffs: DaemoniacBonds, DuodaemoniacBonds, TetradaemoniacBonds, DarkResistanceDown
        b.Status(3323u, 1323); // DarkResistanceDown
        b.Status(3550u, 1550); // DaemoniacBonds (spread 6y)
        b.Status(3551u, 1551); // DuodaemoniacBonds (pair stack 4y)
        b.Status(3696u, 1696); // TetradaemoniacBonds (party stack 4y)
        // Turret order icons (1-4) and web/meltdown icons
        b.Icon(336u, 1336, 50f, 10f);
        b.Icon(337u, 1337, 50f, 10f);
        b.Icon(338u, 1338, 50f, 10f);
        b.Icon(339u, 1339, 50f, 10f);
        b.Icon(428u, 1428, 6f, 6f, isStack: true);
        b.Icon(430u, 1430, 5f, 6f);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new BorderComponent(this));
        ActivatePersistentComponent(new HarrowingHellComponent(this));
        ActivatePersistentComponent(new BondsComponent(this));
        ActivatePersistentComponent(new TurretOrderComponent(this));
        ActivatePersistentComponent(new TowerComponent(this, 33410u, defaultRadiusYalms: 2f, defaultMinSoakers: 1, defaultMaxSoakers: 1, stageIndex: 0));
        ActivatePersistentComponent(new TowerComponent(this, 33434u, defaultRadiusYalms: 4f, defaultMinSoakers: 2, defaultMaxSoakers: 2, stageIndex: 1));
        ActivatePersistentComponent(new TowerComponent(this, 33435u, defaultRadiusYalms: 4f, defaultMinSoakers: 2, defaultMaxSoakers: 2, stageIndex: 2));
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Cone, 60f, 1.047f, actionId: 33432u, iconId: 0u, tetherId: 242u, isTankBuster: false));
        ActivatePersistentComponent(new SharedTankbusterComponent(this, 4f, actionId: 33440u, iconId: 467u));
        ActivatePersistentComponent(new SpreadFromIconComponent(this, 427u, 7f, durationSec: 5f, clearActionId: 33405u));
        ActivatePersistentComponent(new StackWithIconComponent(this, 428u, 33407u, 6f, durationSec: 6f, minSize: 4, maxSize: 8, groupingMode: PartyGroupingMode.Auto));
        ActivatePersistentComponent(new StackWithCastComponent(this, 33407u, 6f, minSize: 4, maxSize: 8, groupingMode: PartyGroupingMode.Auto));
        ActivatePersistentComponent(new KnockbackComponent(this, 33416u, 17f, isRadial: false, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new LineStackComponent(this, 23u, 33438u, lengthYalms: 50f, halfWidthYalms: 3f, minStackSize: 4, groupingMode: PartyGroupingMode.LightParty, forbiddenStatusId: 3323u));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 33442u, 6f));
        ActivatePersistentComponent(new StackWithCastComponent(this, 33443u, 4f, minSize: 2, maxSize: 2, groupingMode: PartyGroupingMode.PartnerPairs, forbiddenStatusId: 3550u));
        ActivatePersistentComponent(new StackWithCastComponent(this, 34734u, 4f, minSize: 4, maxSize: 4, groupingMode: PartyGroupingMode.LightParty, forbiddenStatusId: 3550u));
        ActivatePersistentComponent(new TetherComponent(this, 226u, TetherMechanicKind.StretchTether, distanceYalms: 15f));
        ActivatePersistentComponent(new TetherComponent(this, 227u, TetherMechanicKind.StretchTether, distanceYalms: 15f));
    }

    private sealed class BondsComponent : EncounterComponent
    {
        private const uint SidSpread = 3550u;
        private const uint SidPairStack = 3551u;
        private const uint SidLpStack = 3696u;
        private const uint AidSpread = 33442u;
        private const uint AidPairStack = 33443u;
        private const uint AidLpStack = 34734u;

        private readonly float[] _spreadEnd = new float[8];
        private readonly float[] _pairEnd = new float[8];
        private readonly float[] _lpEnd = new float[8];
        private PartyBitMask _spreadMask;
        private PartyBitMask _pairMask;
        private PartyBitMask _lpMask;

        public BondsComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_spreadEnd, 0, 8);
            Array.Clear(_pairEnd, 0, 8);
            Array.Clear(_lpEnd, 0, 8);
            _spreadMask = PartyBitMask.Empty;
            _pairMask = PartyBitMask.Empty;
            _lpMask = PartyBitMask.Empty;
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            var slot = actor.PartySlot;
            if ((uint)slot >= 8u)
                return;
            var endSec = nowSec + MathF.Max(0.5f, status.RemainingSec);
            switch (status.StatusId)
            {
                case SidSpread:
                    _spreadMask = _spreadMask.With(slot);
                    _spreadEnd[slot] = endSec;
                    break;
                case SidPairStack:
                    _pairMask = _pairMask.With(slot);
                    _pairEnd[slot] = endSec;
                    break;
                case SidLpStack:
                    _lpMask = _lpMask.With(slot);
                    _lpEnd[slot] = endSec;
                    break;
            }
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            var slot = actor.PartySlot;
            if ((uint)slot >= 8u)
                return;
            switch (status.StatusId)
            {
                case SidSpread: _spreadMask = _spreadMask.Without(slot); _spreadEnd[slot] = 0f; break;
                case SidPairStack: _pairMask = _pairMask.Without(slot); _pairEnd[slot] = 0f; break;
                case SidLpStack: _lpMask = _lpMask.Without(slot); _lpEnd[slot] = 0f; break;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var now = world.NowSec;
            var earliestSpread = float.MaxValue;
            var earliestPair = float.MaxValue;
            var earliestLp = float.MaxValue;
            for (var s = 0; s < 8; s++)
            {
                if (_spreadMask.Has(s) && _spreadEnd[s] > now && _spreadEnd[s] < earliestSpread) earliestSpread = _spreadEnd[s];
                if (_pairMask.Has(s) && _pairEnd[s] > now && _pairEnd[s] < earliestPair) earliestPair = _pairEnd[s];
                if (_lpMask.Has(s) && _lpEnd[s] > now && _lpEnd[s] < earliestLp) earliestLp = _lpEnd[s];
            }

            var earliestAny = MathF.Min(earliestSpread, MathF.Min(earliestPair, earliestLp));
            if (earliestAny > now + 6.5f)
                return;

            // Emit whichever bond wave expires soonest (within 1.5s of earliestAny).
            var windowEnd = earliestAny + 1.5f;
            if (earliestSpread <= windowEnd)
            {
                for (var s = 0; s < 8; s++)
                {
                    if (!_spreadMask.Has(s) || _spreadEnd[s] > windowEnd)
                        continue;
                    if (!world.TryGetPartyMember(s, out var pm) || !pm.IsAlive || pm.EntityId == world.Player.EntityId)
                        continue;
                    sink.SubmitHazard(HazardSpec.Circle(pm.PosXZ, 6f, now, _spreadEnd[s],
                        HazardCertainty.AllyOwnedDynamic, pm.EntityId, AidSpread + (uint)s, dangerWeight: 2.5f, actionId: AidSpread));
                }
            }
            else if (earliestPair <= windowEnd)
            {
                EmitBondStacks(in world, sink, _pairMask, _pairEnd, windowEnd, PartyGroupingMode.PartnerPairs, 1, AidPairStack, 3);
            }
            else if (earliestLp <= windowEnd)
            {
                EmitBondStacks(in world, sink, _lpMask, _lpEnd, windowEnd, PartyGroupingMode.LightParty, 3, AidLpStack, 4);
            }
        }

        private static void EmitBondStacks(
            in EncounterWorldView world,
            IMechanicSink sink,
            PartyBitMask carrierSourceMask,
            float[] carrierEnds,
            float windowEnd,
            PartyGroupingMode mode,
            byte soakersPerCarrier,
            uint ruleId,
            byte stageIndex)
        {
            var now = world.NowSec;
            Span<ulong> carrierIds = stackalloc ulong[4];
            Span<Vector2> carrierPos = stackalloc Vector2[4];
            Span<PartyPosition> carrierPartyPos = stackalloc PartyPosition[4];
            var carrierCount = 0;
            var selfCarrierIdx = -1;
            var activeMask = PartyBitMask.Empty;
            var resolveAt = windowEnd;

            for (var s = 0; s < 8 && carrierCount < 4; s++)
            {
                if (!carrierSourceMask.Has(s) || carrierEnds[s] > windowEnd || carrierEnds[s] <= now)
                    continue;
                if (!world.TryGetPartyMember(s, out var pm) || !pm.IsAlive)
                    continue;
                if (pm.EntityId == world.Player.EntityId)
                    selfCarrierIdx = carrierCount;
                if (carrierEnds[s] < resolveAt)
                    resolveAt = carrierEnds[s];
                carrierIds[carrierCount] = pm.EntityId;
                carrierPos[carrierCount] = pm.PosXZ;
                carrierPartyPos[carrierCount] = pm.PartyPosition;
                activeMask = activeMask.With(s);
                carrierCount++;
            }

            if (carrierCount == 0)
                return;

            var selfPosBit = world.Player.PartyPosition != PartyPosition.None
                ? world.Player.PartyPosition.ToMask()
                : PartyPositionMask.None;

            if (selfCarrierIdx >= 0)
            {
                Span<Vector2> otherCenters = stackalloc Vector2[3];
                var otherCount = 0;
                for (var v = 0; v < carrierCount; v++)
                {
                    if (v == selfCarrierIdx)
                        continue;
                    otherCenters[otherCount++] = carrierPos[v];
                    sink.SubmitHazard(HazardSpec.Circle(carrierPos[v], 4.5f, MathF.Max(now, resolveAt - 0.35f), resolveAt,
                        HazardCertainty.DeterministicStatic, carrierIds[v], ruleId + (uint)v, dangerWeight: 3.0f, actionId: ruleId));
                }
                var selfGroup = PartyGroupHelper.TryResolveCarrierGroupMask(mode, carrierPartyPos[..carrierCount], selfCarrierIdx, out var sg)
                    ? sg
                    : PartyPositionMask.All;
                if (StackGatherHelper.TryResolveSelfGatherTarget(
                        in world, 4f, activeMask, carrierIds[..carrierCount],
                        out var gatherCenter, out var gatherRadius,
                        avoidOtherStackCenters: otherCenters[..otherCount],
                        allowedPositions: selfGroup))
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.StackOnAlly,
                        TargetXZ = gatherCenter,
                        RadiusYalms = gatherRadius,
                        TargetEntityId = 0UL,
                        TargetPartyMask = PartyBitMask.All8,
                        Weight = 5.0f,
                        StartSec = now,
                        EndSec = resolveAt,
                        IsMandatory = true
                    });
                }
                return;
            }

            var slots = default(SlotCandidateBuffer8);
            var myCarrierIdx = -1;
            var hasGrouping = false;
            for (var v = 0; v < carrierCount; v++)
            {
                var resolved = PartyGroupHelper.TryResolveCarrierGroupMask(mode, carrierPartyPos[..carrierCount], v, out var gm);
                if (resolved)
                {
                    hasGrouping = true;
                    if (selfPosBit != PartyPositionMask.None && (gm & selfPosBit) != PartyPositionMask.None)
                        myCarrierIdx = v;
                }
                slots[v] = new SlotCandidateSpec
                {
                    SlotIndex = (byte)v,
                    AnchorXZ = carrierPos[v],
                    CoreRadiusYalms = 3.2f,
                    AllowedPositions = resolved ? gm : PartyPositionMask.All,
                    ForbiddenPartyMask = activeMask,
                    IsVitalSlot = true,
                    MinSoakers = soakersPerCarrier,
                    MaxSoakers = soakersPerCarrier
                };
            }

            if (hasGrouping && myCarrierIdx >= 0)
            {
                for (var v = 0; v < carrierCount; v++)
                {
                    if (v == myCarrierIdx)
                        continue;
                    sink.SubmitHazard(HazardSpec.Circle(carrierPos[v], 4.5f, MathF.Max(now, resolveAt - 0.35f), resolveAt,
                        HazardCertainty.DeterministicStatic, carrierIds[v], ruleId + (uint)v, dangerWeight: 3.0f, actionId: ruleId));
                }
            }

            sink.SubmitSlotAssignment(new SlotAssignmentSpec
            {
                RuleId = ruleId,
                StageIndex = stageIndex,
                Mode = SlotAssignmentMode.PriorityQueue,
                SlotCount = (byte)carrierCount,
                Slots = slots,
                ResolveAtSec = resolveAt,
                AllowedPartyMask = PartyBitMask.All8 & ~activeMask
            });
        }
    }

    private sealed class TurretOrderComponent : EncounterComponent
    {
        private const uint IconTurretBase = 336u;
        private readonly ulong[] _targetByOrder = new ulong[4];
        private float _endSec;

        public TurretOrderComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_targetByOrder, 0, 4);
            _endSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            for (uint i = 0; i < 4u; i++)
                sink.RegisterOwnedHeadmarkerId(IconTurretBase + i);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId is < IconTurretBase or > (IconTurretBase + 3u))
                return;
            var resolved = EncounterWorldView.ResolveIconTargetEntityId(in actor, targetEntityId);
            if (resolved == 0UL)
                return;
            _targetByOrder[iconId - IconTurretBase] = resolved;
            _endSec = nowSec + 10.0f;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_endSec > 0f && world.NowSec > _endSec)
            {
                Array.Clear(_targetByOrder, 0, 4);
                _endSec = 0f;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_endSec <= world.NowSec)
                return;
            for (var i = 0; i < 4; i++)
            {
                var id = _targetByOrder[i];
                if (id == 0UL || id == world.Player.EntityId || !world.TryFindActor(id, out var target) || !target.IsAlive)
                    continue;
                sink.SubmitRadarMarker(new RadarMarkerSpec
                {
                    Id = 0x827000u + (uint)i,
                    Kind = RadarMarkerKind.CircleRing,
                    PosXZ = target.PosXZ,
                    RadiusYalms = 2.0f,
                    Label = i switch { 0 => "TURRET-1", 1 => "TURRET-2", 2 => "TURRET-3", _ => "TURRET-4" },
                    ExpiresAtSec = _endSec
                });
            }
        }
    }

    private sealed class HarrowingHellComponent : EncounterComponent
    {
        private const uint AidHarrowingHellCast = 33423u;
        private const uint AidHarrowingHellHit1 = 33424u;
        private const uint AidHarrowingHellHit2 = 33425u;
        private const uint AidHarrowingHellHit3 = 33426u;
        private const uint AidHarrowingHellHit4 = 33427u;
        private const uint AidHarrowingHellHit5 = 34489u;
        private const uint AidHarrowingHellHit6 = 34490u;
        private const uint AidHarrowingHellHit7 = 34491u;
        private const uint AidHarrowingHellHit8 = 34492u;
        private const uint AidHarrowingHellKb = 33428u;

        private static readonly Vector2 TankFrontSpotXZ = new(100f, 89.5f);
        private static readonly Vector2 PartyStackSpotXZ = new(100f, 94.5f);

        private bool _active;
        private float _endSec;

        public HarrowingHellComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _active = false;
            _endSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidHarrowingHellCast);
            sink.RegisterOwnedActionId(AidHarrowingHellHit1);
            sink.RegisterOwnedActionId(AidHarrowingHellHit2);
            sink.RegisterOwnedActionId(AidHarrowingHellHit3);
            sink.RegisterOwnedActionId(AidHarrowingHellHit4);
            sink.RegisterOwnedActionId(AidHarrowingHellHit5);
            sink.RegisterOwnedActionId(AidHarrowingHellHit6);
            sink.RegisterOwnedActionId(AidHarrowingHellHit7);
            sink.RegisterOwnedActionId(AidHarrowingHellHit8);
            sink.RegisterOwnedActionId(AidHarrowingHellKb);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var dur = cast.DurationSec > 0f ? cast.DurationSec : 1.5f;
            switch (cast.ActionId)
            {
                case AidHarrowingHellCast:
                    _active = true;
                    _endSec = MathF.Max(_endSec, nowSec + dur + 10.0f);
                    break;
                case AidHarrowingHellHit1:
                case AidHarrowingHellHit2:
                case AidHarrowingHellHit3:
                case AidHarrowingHellHit4:
                case AidHarrowingHellHit5:
                case AidHarrowingHellHit6:
                case AidHarrowingHellHit7:
                case AidHarrowingHellHit8:
                    _active = true;
                    _endSec = MathF.Max(_endSec, nowSec + dur + 1.5f);
                    break;
                case AidHarrowingHellKb:
                    _active = true;
                    _endSec = MathF.Max(_endSec, nowSec + MathF.Max(dur, 3.9f));
                    break;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidHarrowingHellHit1:
                case AidHarrowingHellHit2:
                case AidHarrowingHellHit3:
                case AidHarrowingHellHit4:
                case AidHarrowingHellHit5:
                case AidHarrowingHellHit6:
                case AidHarrowingHellHit7:
                case AidHarrowingHellHit8:
                    _active = true;
                    _endSec = MathF.Max(_endSec, nowSec + 1.5f);
                    break;
                case AidHarrowingHellKb:
                    _active = false;
                    _endSec = 0f;
                    break;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec > _endSec + 0.25f)
            {
                _active = false;
                _endSec = 0f;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;

            var now = world.NowSec;
            var endSec = MathF.Max(now + 0.5f, _endSec);
            var isTank = world.Player.Role == JobRole.Tank;
            var selfMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8;

            sink.SubmitGoal(new GoalHintSpec
            {
                Kind = isTank ? GoalHintKind.PointAnchor : GoalHintKind.SoakDisk,
                TargetXZ = isTank ? TankFrontSpotXZ : PartyStackSpotXZ,
                RadiusYalms = isTank ? 2.0f : 2.5f,
                TargetPartyMask = isTank ? selfMask : PartyBitMask.All8,
                Weight = 6.0f,
                StartSec = now,
                EndSec = endSec,
                IsMandatory = true,
                RequiredIslandId = 0
            });

            sink.SubmitCombatHint(new CombatHintSpec
            {
                Kind = CombatHintKind.Mitigation,
                ActionOrStatusId = AidHarrowingHellHit1,
                TargetPartyMask = PartyBitMask.All8,
                TriggerAtSec = endSec,
                Severity = 4,
                HintCode = "p10s_harrowing_hell_stack"
            });
        }
    }

    private sealed class BorderComponent : EncounterComponent
    {
        private const ushort ModIdBridges = 10;
        private const short ModPrioBridges = 20;
        private bool _lBridgeActive;
        private bool _rBridgeActive;

        public BorderComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _lBridgeActive = false;
            _rBridgeActive = false;
            Module.ClearArenaModifier(ModIdBridges);
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if (mapEffect.State is not (0x00020001u or 0x00080004u))
                return;

            if (mapEffect.Index == 0x02)
                _rBridgeActive = mapEffect.State == 0x00020001u;
            else if (mapEffect.Index == 0x03)
                _lBridgeActive = mapEffect.State == 0x00020001u;
            else
                return;

            var bounds = (_lBridgeActive, _rBridgeActive) switch
            {
                (true, true) => ArenaWithBothBridges,
                (true, false) => ArenaWithLeftBridge,
                (false, true) => ArenaWithRightBridge,
                _ => DefaultArena
            };
            Module.SetArenaModifier(ModIdBridges, ModPrioBridges, ArenaModifierOp.ReplaceOuter, in bounds);
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var elevY = world.Player.PositionYalms.Y;
            sink.SubmitPlatformIsland(new PlatformIslandSpec { IslandId = 0, Bounds = MainIsland, ElevationY = elevY, IsWalkableNow = true });
            sink.SubmitPlatformIsland(new PlatformIslandSpec { IslandId = 1, Bounds = WestIsland, ElevationY = elevY, IsWalkableNow = true });
            sink.SubmitPlatformIsland(new PlatformIslandSpec { IslandId = 2, Bounds = EastIsland, ElevationY = elevY, IsWalkableNow = true });

            if (_lBridgeActive)
            {
                sink.SubmitAffordance(new AffordanceSpec
                {
                    Id = 1001u,
                    TriggerKind = AffordanceTriggerKind.WalkInZone,
                    LaunchMode = AffordanceLaunchMode.FixedLanding,
                    FromIslandId = 0,
                    ToIslandId = 1,
                    TriggerXZ = new Vector2(87f, 92.5f),
                    TriggerRadiusYalms = 2f,
                    LandingXZ = new Vector2(78f, 92.5f)
                });
                sink.SubmitAffordance(new AffordanceSpec
                {
                    Id = 1002u,
                    TriggerKind = AffordanceTriggerKind.WalkInZone,
                    LaunchMode = AffordanceLaunchMode.FixedLanding,
                    FromIslandId = 1,
                    ToIslandId = 0,
                    TriggerXZ = new Vector2(79f, 92.5f),
                    TriggerRadiusYalms = 2f,
                    LandingXZ = new Vector2(88f, 92.5f)
                });
            }

            if (_rBridgeActive)
            {
                sink.SubmitAffordance(new AffordanceSpec
                {
                    Id = 1003u,
                    TriggerKind = AffordanceTriggerKind.WalkInZone,
                    LaunchMode = AffordanceLaunchMode.FixedLanding,
                    FromIslandId = 0,
                    ToIslandId = 2,
                    TriggerXZ = new Vector2(113f, 92.5f),
                    TriggerRadiusYalms = 2f,
                    LandingXZ = new Vector2(122f, 92.5f)
                });
                sink.SubmitAffordance(new AffordanceSpec
                {
                    Id = 1004u,
                    TriggerKind = AffordanceTriggerKind.WalkInZone,
                    LaunchMode = AffordanceLaunchMode.FixedLanding,
                    FromIslandId = 2,
                    ToIslandId = 0,
                    TriggerXZ = new Vector2(121f, 92.5f),
                    TriggerRadiusYalms = 2f,
                    LandingXZ = new Vector2(112f, 92.5f)
                });
            }
        }
    }
}
