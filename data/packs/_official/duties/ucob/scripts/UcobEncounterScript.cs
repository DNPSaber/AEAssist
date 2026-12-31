using System;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Ucob;

/// <summary>
/// The Unending Coil of Bahamut (Ultimate) (UCOB) P1-P5 self-contained encounter script.
/// Preserves UcobNeurolinkTracker, UcobNaelQuoteTracker, and UcobFellruinAssigner while
/// completing full-phase mechanics from BMR with zero hot-path allocations.
/// </summary>
public sealed class UcobEncounterScript : EcsEncounterModule
{
    public const string Key = "ucob";
    public const uint MapTerritoryId = 733u;
    public const string NeurolinkTag = "neurolink";
    public const int QuoteSequenceLane = 0;
    public static readonly Vector2 ArenaCenterXZ = Vector2.Zero;
    public const float ArenaRadiusYalms = 21f;
    private const float DegToRad = MathF.PI / 180f;

    // -------------------------------------------------------------------------
    // Object IDs (BMR UCOBEnums.cs)
    // -------------------------------------------------------------------------
    public const uint OidTwintania = 0x1FDFu;
    public const uint OidOviform = 0x1FE0u;
    public const uint OidNaelDeusDarnus = 0x1FE1u;
    public const uint OidNaelGeminus = 0x1FE2u;
    public const uint OidFirehorn = 0x1FE3u;
    public const uint OidIceclaw = 0x1FE4u;
    public const uint OidThunderwing = 0x1FE5u;
    public const uint OidTailOfDarkness = 0x1FE6u;
    public const uint OidFangOfLight = 0x1FE7u;
    public const uint OidBahamutPrime = 0x1FE8u;
    public const uint OidPhoenix = 0x1FE9u;
    public const uint OidEventHelper = 0x1EA1A1u;
    public const uint OidVoidzoneTwister = 0x1E8910u;
    public const uint OidVoidzoneLiquidHell = 0x1E88FEu;
    public const uint OidNeurolink = 0x1E88FFu;
    public const uint OidVoidzoneSalvation = 0x1E91D4u;
    public const uint OidVoidzoneHypernova = 0x1E91C1u;
    public const uint OidBahamutMoon = 0x1EA7E5u;
    public const uint OidVoidzoneEarthShaker = 0x1E9663u;

    // -------------------------------------------------------------------------
    // P1 Twintania Action IDs
    // -------------------------------------------------------------------------
    public const uint AidPlummet = 9896u;
    public const uint AidDeathSentence = 9897u;
    public const uint AidTwister = 9898u;
    public const uint AidTwisterAoe = 9899u;
    public const uint AidFireball = 9900u;
    public const uint AidLiquidHell = 9901u;
    public const uint AidGenerate = 9902u;
    public const uint AidHatch = 9903u;
    public const uint AidDeepHatch = 9904u;
    public const uint AidAethericProfusion = 9905u;
    public const uint AidTwistingDive = 9906u;
    public const uint AidTwinFury = 9907u;

    // -------------------------------------------------------------------------
    // P2 Nael Action IDs
    // -------------------------------------------------------------------------
    public const uint AidBahamutsClaw = 9909u;
    public const uint AidRavensbeak = 9910u;
    public const uint AidHeavensfallVisual = 9911u;
    public const uint AidHeavensfall = 9912u;
    public const uint AidThermionicBurst = 9913u;
    public const uint AidMegaflareRaidwide = 9914u;
    public const uint AidIronChariot = 9915u;
    public const uint AidLunarDynamo = 9916u;
    public const uint AidThermionicBeam = 9917u;
    public const uint AidRavenDive = 9918u;
    public const uint AidHypernova = 9919u;
    public const uint AidMeteorStream = 9920u;
    public const uint AidDalamudDive = 9921u;
    public const uint AidBahamutsFavor = 9922u;
    public const uint AidLunarDive = 9923u;
    public const uint AidWhiteFury = 9924u;
    public const uint AidFireballP2 = 9925u;
    public const uint AidIceball = 9926u;
    public const uint AidChainLightning = 9927u;
    public const uint AidChainLightningAoe = 9928u;
    public const uint AidDeathstorm = 9929u;
    public const uint AidWingsOfSalvation = 9930u;
    public const uint AidCauterize1 = 9931u;
    public const uint AidCauterize2 = 9932u;
    public const uint AidCauterize3 = 9933u;
    public const uint AidCauterize4 = 9934u;
    public const uint AidCauterize5 = 9935u;

    // -------------------------------------------------------------------------
    // P3 Bahamut Prime Action IDs (preserves AidFellruinTrio = 9955u)
    // -------------------------------------------------------------------------
    public const uint AidSeventhUmbralEra = 9937u;
    public const uint AidCalamitousFlame = 9938u;
    public const uint AidCalamitousBlaze = 9939u;
    public const uint AidFlareBreath = 9940u;
    public const uint AidFlatten = 9941u;
    public const uint AidGigaflare = 9942u;
    public const uint AidTempestWing = 9943u;
    public const uint AidTempestWingAoe = 9944u;
    public const uint AidEarthShaker = 9945u;
    public const uint AidEarthShakerAoe = 9946u;
    public const uint AidMegaflareSpread = 9948u;
    public const uint AidMegaflarePuddle = 9949u;
    public const uint AidMegaflareStack = 9950u;
    public const uint AidMegaflareTower = 9951u;
    public const uint AidMegaflareStrike = 9952u;
    public const uint AidMegaflareDive = 9953u;
    public const uint AidQuickmarchTrio = 9954u;
    public const uint AidFellruinTrio = 9955u;
    public const uint AidBlackfireTrio = 9955u;
    public const uint AidBmrFellruinTrio = 9956u;
    public const uint AidHeavensfallTrio = 9957u;
    public const uint AidTenstrikeTrio = 9958u;
    public const uint AidGrandOctet = 9959u;

    // -------------------------------------------------------------------------
    // P4 Adds & P5 Golden Bahamut Action IDs
    // -------------------------------------------------------------------------
    public const uint AidBahamutsFavorP4 = 9960u;
    public const uint AidTeraflare = 9961u;
    public const uint AidAkhMorn = 9962u;
    public const uint AidAkhMornAoe = 9963u;
    public const uint AidMornAfah = 9964u;
    public const uint AidEnrage = 9965u;
    public const uint AidEnrageAoe = 9966u;
    public const uint AidExaflare = 9967u;
    public const uint AidExaflareFirst = 9968u;
    public const uint AidExaflareRest = 9969u;
    public const uint AidFlamesOfRebirth = 9970u;
    public const uint AidBecomeGolden = 9991u;

    // -------------------------------------------------------------------------
    // Status, Tether & Icon IDs
    // -------------------------------------------------------------------------
    public const uint SidDoom = 210u;
    public const uint SidParalysis = 216u;
    public const uint SidDamageUp = 290u;
    public const uint SidNeurolink = 344u;
    public const uint SidFirescorched = 464u;
    public const uint SidIcebitten = 465u;
    public const uint SidThunderstruck = 466u;
    public const uint SidDownForTheCount = 783u;
    public const uint SidSlashingResistanceDownII = 1272u;
    public const uint SidManaHypersensitivity = 1434u;

    public const uint TetherTempestWing = 4u;
    public const uint TetherFireball = 5u;

    public const uint IconCauterize = 20u;
    public const uint IconMegaflareStack = 39u;
    public const uint IconEarthshaker = 40u;
    public const uint IconMegaflareDive = 41u;
    public const uint IconTwistingDive = 42u;
    public const uint IconFireball = 117u;
    public const uint IconGenerate = 118u;
    public const uint IconLunarDive = 119u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public UcobEncounterScript()
        : base(ArenaBoundsSpec.Circle(ArenaCenterXZ, ArenaRadiusYalms))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(ArenaBoundsSpec.Circle(ArenaCenterXZ, ArenaRadiusYalms));

        b.Oid(OidTwintania, 1, isBoss: true);
        b.Oid(OidNaelDeusDarnus, 2, isBoss: true);
        b.Oid(OidBahamutPrime, 3, isBoss: true);
        b.Oid(OidPhoenix, 4, isBoss: false);
        b.Oid(OidNeurolink, 5, isBoss: false);

        b.Action(AidDeathSentence, 10);
        b.Action(AidTwister, 11);
        b.Action(AidRavensbeak, 12);
        b.Action(AidCalamitousFlame, 13);
        b.Action(AidCalamitousBlaze, 14);
        b.Action(AidFlatten, 15);
        b.Action(AidGigaflare, 16);
        b.Action(AidQuickmarchTrio, 17);
        b.Action(AidFellruinTrio, 18);
        b.Action(AidHeavensfallTrio, 19);
        b.Action(AidTenstrikeTrio, 20);
        b.Action(AidGrandOctet, 21);
        b.Action(AidTeraflare, 22);
        b.Action(AidAkhMorn, 23);
        b.Action(AidMornAfah, 24);
        b.Action(AidEnrage, 25);

        b.Transformer(new UcobArenaRuleTransformer());
    }

    public override void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new UcobNeurolinkTracker(this));
        ActivatePersistentComponent(new UcobP1TwintaniaComponent(this));
        ActivatePersistentComponent(new UcobNaelQuoteTracker(this));
        ActivatePersistentComponent(new UcobP2NaelComponent(this));
        ActivatePersistentComponent(new UcobP3TransitionComponent(this));
        ActivatePersistentComponent(new UcobP3TrioComponent(this));
        ActivatePersistentComponent(new UcobFellruinAssigner(this));
        ActivatePersistentComponent(new UcobP3HeavensfallTenstrikeComponent(this));
        ActivatePersistentComponent(new UcobP3GrandOctetComponent(this));
        ActivatePersistentComponent(new UcobP4AddsComponent(this));
        ActivatePersistentComponent(new UcobP5GoldenComponent(this));
    }

    private static bool IsDragonOid(uint oid) =>
        oid is OidFirehorn or OidIceclaw or OidThunderwing or OidTailOfDarkness or OidFangOfLight;

    private static bool IsCauterizeAid(uint aid) =>
        aid is AidCauterize1 or AidCauterize2 or AidCauterize3 or AidCauterize4 or AidCauterize5;

    private sealed class EventObjTtlTracker
    {
        private readonly ulong[] _ids = new ulong[32];
        private readonly float[] _firstSeen = new float[32];
        private int _count;

        public void Clear() => _count = 0;

        public bool IsActive(ulong entityId, float nowSec, float ttlSec)
        {
            for (var i = 0; i < _count; i++)
            {
                if (_ids[i] == entityId)
                    return nowSec - _firstSeen[i] <= ttlSec;
            }
            if (_count < _ids.Length)
            {
                _ids[_count] = entityId;
                _firstSeen[_count] = nowSec;
                _count++;
            }
            return true;
        }
    }

    // =========================================================================
    // 1. Neurolink Tracker (preserved contract)
    // =========================================================================
    private sealed class UcobNeurolinkTracker : EncounterComponent
    {
        private static readonly string[] Labels = ["NL-1", "NL-2", "NL-3"];
        private readonly PersistedSpatialMarker[] _markerBuf = new PersistedSpatialMarker[4];
        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public UcobNeurolinkTracker(EncounterModule module) : base(module) { }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId != OidNeurolink)
                return;

            var count = RunState.GetSpatialsByTag(NeurolinkTag, _markerBuf);
            if (count >= 3)
                return;

            for (var i = 0; i < count; i++)
            {
                if (_markerBuf[i].EntityId == actor.EntityId)
                    return;
            }

            RunState.RecordSpatial(
                NeurolinkTag,
                actor.EntityId,
                actor.DataId,
                actor.PosXZ,
                actor.FacingRad,
                "P1",
                nowSec,
                flags: 0u,
                exposeToRadar: true,
                radarLabel: Labels[Math.Clamp(count, 0, Labels.Length - 1)]);
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var count = RunState.GetSpatialsByTag(NeurolinkTag, _markerBuf);
            for (var i = 0; i < count; i++)
            {
                sink.SubmitRadarMarker(new RadarMarkerSpec
                {
                    Id = 0x733100u + (uint)i,
                    Kind = RadarMarkerKind.CircleRing,
                    PosXZ = _markerBuf[i].PosXZ,
                    RadiusYalms = 2.0f,
                    Label = _markerBuf[i].RadarLabel,
                    ExpiresAtSec = 0f
                });
            }
        }
    }

    private static void AddPendingIconTarget(ulong[] pendingIds, ref int pendingCount, ulong targetId)
    {
        if (targetId == 0UL)
            return;
        for (var i = 0; i < pendingCount; i++)
        {
            if (pendingIds[i] == targetId)
                return;
        }
        if (pendingCount < pendingIds.Length)
            pendingIds[pendingCount++] = targetId;
    }

    private static void AddPendingIconOrder(ulong[] pendingIds, byte[] pendingOrders, ref int pendingCount, ulong targetId, byte order)
    {
        if (targetId == 0UL || order == 0)
            return;
        for (var i = 0; i < pendingCount; i++)
        {
            if (pendingIds[i] == targetId)
            {
                pendingOrders[i] = order;
                return;
            }
        }
        if (pendingCount < pendingIds.Length)
        {
            pendingIds[pendingCount] = targetId;
            pendingOrders[pendingCount] = order;
            pendingCount++;
        }
    }

    private static void FlushPendingIconMask(in EncounterWorldView world, ulong[] pendingIds, ref int pendingCount, ref PartyBitMask mask)
    {
        for (var i = pendingCount - 1; i >= 0; i--)
        {
            if (world.TryFindPartySlot(pendingIds[i], out var slot) && (uint)slot < 8u)
            {
                mask = mask.With(slot);
                pendingIds[i] = pendingIds[--pendingCount];
            }
        }
    }

    private static void FlushPendingIconOrders(in EncounterWorldView world, ulong[] pendingIds, byte[] pendingOrders, ref int pendingCount, byte[] orders)
    {
        for (var i = pendingCount - 1; i >= 0; i--)
        {
            if (world.TryFindPartySlot(pendingIds[i], out var slot) && (uint)slot < 8u)
            {
                orders[slot] = pendingOrders[i];
                pendingCount--;
                pendingIds[i] = pendingIds[pendingCount];
                pendingOrders[i] = pendingOrders[pendingCount];
            }
        }
    }

    // =========================================================================
    // 2. P1 Twintania: Plummet, DeathSentence, Twister, Fireball, LiquidHell, Hatch
    // =========================================================================
    private sealed class UcobP1TwintaniaComponent : EncounterComponent
    {
        private struct TimedCircle
        {
            public bool Active;
            public Vector2 PosXZ;
            public float StartSec;
            public float EndSec;
        }

        private readonly PersistedSpatialMarker[] _nlBuf = new PersistedSpatialMarker[4];
        private readonly TimedCircle[] _twisterPred = new TimedCircle[8];
        private int _twisterCount;
        private bool _plummetActive;
        private Vector2 _plummetOriginXZ;
        private float _plummetFacingRad;
        private float _plummetEndSec;
        private ulong _plummetCasterId;
        private bool _dsActive;
        private float _dsEndSec;
        private bool _fireballActive;
        private ulong _fireballTargetId;
        private float _fireballStartSec;
        private float _fireballEndSec;
        private float _liquidHellHintEndSec;
        private int _liquidHellCount;
        private PartyBitMask _hatchTargets;
        private readonly ulong[] _hatchPendingIds = new ulong[8];
        private int _hatchPendingCount;
        private float _hatchEndSec;
        private float _twisterHintEndSec;
        private PartyBitMask _manaHyperMask;
        private readonly EventObjTtlTracker _voidzoneTtl = new();

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public UcobP1TwintaniaComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _twisterCount = 0;
            Array.Clear(_twisterPred, 0, _twisterPred.Length);
            _plummetActive = false;
            _plummetCasterId = 0UL;
            _dsActive = false;
            _fireballActive = false;
            _fireballTargetId = 0UL;
            _liquidHellHintEndSec = 0f;
            _liquidHellCount = 0;
            _hatchTargets = PartyBitMask.Empty;
            _hatchPendingCount = 0;
            _hatchEndSec = 0f;
            _twisterHintEndSec = 0f;
            _manaHyperMask = PartyBitMask.Empty;
            _voidzoneTtl.Clear();
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidPlummet);
            sink.RegisterOwnedActionId(AidDeathSentence);
            sink.RegisterOwnedActionId(AidTwister);
            sink.RegisterOwnedActionId(AidTwisterAoe);
            sink.RegisterOwnedActionId(AidFireball);
            sink.RegisterOwnedActionId(AidLiquidHell);
            sink.RegisterOwnedActionId(AidGenerate);
            sink.RegisterOwnedActionId(AidHatch);
            sink.RegisterOwnedActionId(AidDeepHatch);
            sink.RegisterOwnedHeadmarkerId(IconFireball);
            sink.RegisterOwnedHeadmarkerId(IconGenerate);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidDeathSentence:
                    _dsActive = true;
                    _dsEndSec = nowSec + MathF.Max(0.5f, cast.DurationSec > 0f ? cast.DurationSec : 4f);
                    break;
                case AidTwister:
                    _twisterHintEndSec = nowSec + 3.2f;
                    break;
                case AidGenerate:
                    _hatchEndSec = MathF.Max(_hatchEndSec, nowSec + 8.5f);
                    break;
            }
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId == IconFireball)
            {
                _fireballActive = true;
                _fireballTargetId = EncounterWorldView.ResolveIconTargetEntityId(in actor, targetEntityId);
                _fireballStartSec = nowSec;
                _fireballEndSec = nowSec + 5.3f;
            }
            else if (iconId == IconGenerate)
            {
                if (targetEntityId != 0UL && targetEntityId != actor.EntityId)
                    AddPendingIconTarget(_hatchPendingIds, ref _hatchPendingCount, targetEntityId);
                else if ((uint)actor.PartySlot < 8u)
                    _hatchTargets = _hatchTargets.With(actor.PartySlot);
                _hatchEndSec = nowSec + 9.0f;
            }
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidManaHypersensitivity && actor.PartySlot >= 0 && actor.PartySlot < 8)
                _manaHyperMask = _manaHyperMask.With(actor.PartySlot);
            else if (status.StatusId == SidSlashingResistanceDownII && actor.PartySlot >= 0 && actor.PartySlot < 8)
                _dsEndSec = MathF.Max(_dsEndSec, nowSec + 1.5f);
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidManaHypersensitivity && actor.PartySlot >= 0 && actor.PartySlot < 8)
                _manaHyperMask = _manaHyperMask.Without(actor.PartySlot);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidPlummet:
                    _plummetActive = true;
                    _plummetOriginXZ = caster.PosXZ;
                    _plummetFacingRad = cast.RotationRad;
                    _plummetEndSec = nowSec + 1.2f;
                    _plummetCasterId = caster.EntityId;
                    break;
                case AidDeathSentence:
                    _dsActive = false;
                    break;
                case AidFireball:
                    _fireballActive = false;
                    _fireballTargetId = 0UL;
                    break;
                case AidLiquidHell:
                    _liquidHellCount++;
                    _liquidHellHintEndSec = nowSec + 2.0f;
                    break;
                case AidHatch:
                    if (_hatchTargets.Bits != 0UL && _liquidHellCount >= 0)
                        _hatchEndSec = MathF.Min(_hatchEndSec, nowSec + 0.3f);
                    break;
                case AidDeepHatch:
                    _hatchTargets = PartyBitMask.Empty;
                    _hatchPendingCount = 0;
                    _hatchEndSec = 0f;
                    break;
                case AidTwisterAoe:
                    _twisterCount = 0;
                    break;
                case AidAethericProfusion:
                case AidSeventhUmbralEra:
                    _voidzoneTtl.Clear();
                    break;
            }
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId == OidVoidzoneTwister && _twisterCount < _twisterPred.Length)
            {
                _twisterPred[_twisterCount++] = new TimedCircle
                {
                    Active = true,
                    PosXZ = actor.PosXZ,
                    StartSec = nowSec,
                    EndSec = nowSec + 12f
                };
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            var now = world.NowSec;
            if (_plummetActive && now > _plummetEndSec)
                _plummetActive = false;
            if (_dsActive && now > _dsEndSec)
                _dsActive = false;
            if (_fireballActive && now > _fireballEndSec)
                _fireballActive = false;
            if ((_hatchTargets.Bits != 0UL || _hatchPendingCount > 0) && now > _hatchEndSec)
            {
                _hatchTargets = PartyBitMask.Empty;
                _hatchPendingCount = 0;
            }
            if (_hatchPendingCount > 0)
                FlushPendingIconMask(in world, _hatchPendingIds, ref _hatchPendingCount, ref _hatchTargets);

            var write = 0;
            for (var i = 0; i < _twisterCount; i++)
            {
                if (_twisterPred[i].Active && now <= _twisterPred[i].EndSec)
                    _twisterPred[write++] = _twisterPred[i];
            }
            _twisterCount = write;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var now = world.NowSec;

            if (_plummetActive)
            {
                sink.SubmitHazard(HazardSpec.Cone(_plummetOriginXZ, _plummetFacingRad, 12f, 60f * DegToRad,
                    now, _plummetEndSec, ownerEntityId: _plummetCasterId, id: AidPlummet, dangerWeight: 3.5f, actionId: AidPlummet));
            }

            if (_dsActive)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.TankBuster,
                    ActionOrStatusId = AidDeathSentence,
                    TargetPartyMask = PartyBitMask.All8,
                    TriggerAtSec = _dsEndSec,
                    Severity = 4,
                    HintCode = "ucob_death_sentence"
                });
            }

            // Active Twister voidzones
            for (var i = 0; i < _twisterCount; i++)
            {
                sink.SubmitHazard(HazardSpec.Circle(_twisterPred[i].PosXZ, 2.0f,
                    _twisterPred[i].StartSec, _twisterPred[i].EndSec,
                    id: AidTwisterAoe + (uint)i, dangerWeight: 8f, actionId: AidTwisterAoe));
            }

            if (_twisterHintEndSec > now)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Mitigation,
                    ActionOrStatusId = AidTwister,
                    TargetPartyMask = PartyBitMask.All8,
                    TriggerAtSec = _twisterHintEndSec,
                    Severity = 4,
                    HintCode = "ucob_twister_bait"
                });
            }

            // Active Liquid Hell voidzones (6y)
            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var a = ref world.Actors[i];
                if (a.DataId == OidVoidzoneLiquidHell && a.EventState != 7 && _voidzoneTtl.IsActive(a.EntityId, now, 40.0f))
                {
                    sink.SubmitHazard(HazardSpec.Circle(a.PosXZ, 6.0f, now, now + 1.5f,
                        ownerEntityId: a.EntityId, id: AidLiquidHell ^ unchecked((uint)a.EntityId), dangerWeight: 5f, actionId: AidLiquidHell));
                }
                else if (a.DataId == OidOviform && !a.IsDead && _hatchEndSec > now)
                {
                    sink.SubmitHazard(HazardSpec.Circle(a.PosXZ, 3.0f, now, now + 1.0f,
                        ownerEntityId: a.EntityId, id: AidHatch ^ unchecked((uint)a.EntityId), dangerWeight: 6f, actionId: AidHatch));
                }
            }

            if (_liquidHellHintEndSec > now)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Mitigation,
                    ActionOrStatusId = AidLiquidHell,
                    TargetPartyMask = PartyBitMask.All8,
                    TriggerAtSec = _liquidHellHintEndSec,
                    Severity = 3,
                    HintCode = "ucob_liquid_hell"
                });
            }

            if (_hatchPendingCount > 0)
                FlushPendingIconMask(in world, _hatchPendingIds, ref _hatchPendingCount, ref _hatchTargets);

            // Fireball party stack (MT and active Hatch targets stay out)
            if (_fireballActive && world.TryFindActor(_fireballTargetId, out var fbTarget))
            {
                var forbiddenMask = _hatchTargets;
                for (var i = 0; i < world.Party.Length; i++)
                {
                    ref readonly var m = ref world.Party[i];
                    var s = m.PartySlot >= 0 ? m.PartySlot : i;
                    if ((uint)s < 8u && m.IsAlive && m.PartyPosition == PartyPosition.MT && m.EntityId != fbTarget.EntityId)
                        forbiddenMask = forbiddenMask.With(s);
                }
                if (world.TryFindPartySlot(fbTarget.EntityId, out var fbSlot) && (uint)fbSlot < 8u)
                    forbiddenMask = forbiddenMask.Without(fbSlot);

                var stackMask = PartyBitMask.All8 & ~forbiddenMask;
                var selfSlot = world.PlayerSlot;
                if ((uint)selfSlot < 8u && forbiddenMask.Has(selfSlot))
                {
                    var hazStart = MathF.Max(now, _fireballEndSec - 0.35f);
                    sink.SubmitHazard(HazardSpec.Circle(fbTarget.PosXZ, 4.0f, hazStart, _fireballEndSec,
                        certainty: HazardCertainty.DeterministicStatic, ownerEntityId: fbTarget.EntityId,
                        id: AidFireball, dangerWeight: 4f, targetPartyMask: forbiddenMask, actionId: AidFireball));
                }
                else if (fbTarget.EntityId == world.Player.EntityId)
                {
                    Span<ulong> excluded = stackalloc ulong[1];
                    excluded[0] = fbTarget.EntityId;
                    if (StackGatherHelper.TryResolveSelfGatherTarget(
                            in world, 4.0f, forbiddenMask, excluded, out var gatherCenter, out var gatherRadius))
                    {
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.StackOnAlly,
                            TargetXZ = gatherCenter,
                            RadiusYalms = gatherRadius,
                            TargetEntityId = 0UL,
                            TargetPartyMask = stackMask,
                            Weight = 5.5f,
                            StartSec = _fireballStartSec,
                            EndSec = _fireballEndSec,
                            IsMandatory = true
                        });
                    }
                }
                else
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.StackOnAlly,
                        TargetXZ = fbTarget.PosXZ,
                        RadiusYalms = 3.2f,
                        TargetEntityId = fbTarget.EntityId,
                        IsPartyStack = true,
                        TargetPartyMask = stackMask,
                        Weight = 5.5f,
                        StartSec = _fireballStartSec,
                        EndSec = _fireballEndSec,
                        IsMandatory = true
                    });
                }

                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Mitigation,
                    ActionOrStatusId = AidFireball,
                    TargetPartyMask = PartyBitMask.All8,
                    TriggerAtSec = _fireballEndSec,
                    Severity = 3,
                    HintCode = "ucob_p1_fireball_stack"
                });
            }

            // Hatch target goes to nearest free neurolink
            if (_hatchTargets.Bits != 0UL && world.PlayerSlot >= 0 && _hatchTargets.Has(world.PlayerSlot))
            {
                var nlCount = RunState.GetSpatialsByTag(NeurolinkTag, _nlBuf);
                if (nlCount > 0)
                {
                    var best = _nlBuf[0].PosXZ;
                    var bestDistSq = Vector2.DistanceSquared(world.Player.PosXZ, best);
                    for (var i = 1; i < nlCount; i++)
                    {
                        var dSq = Vector2.DistanceSquared(world.Player.PosXZ, _nlBuf[i].PosXZ);
                        if (dSq < bestDistSq)
                        {
                            bestDistSq = dSq;
                            best = _nlBuf[i].PosXZ;
                        }
                    }

                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = best,
                        RadiusYalms = 1.8f,
                        TargetPartyMask = PartyBitMask.FromSlot(world.PlayerSlot),
                        Weight = 8.5f,
                        StartSec = now,
                        EndSec = _hatchEndSec,
                        IsMandatory = true
                    });
                }
            }
        }
    }

    // =========================================================================
    // 3. Nael Quote Tracker (preserved QuoteSequenceLane = 0 + full quotes)
    // =========================================================================
    private sealed class UcobNaelQuoteTracker : EncounterComponent
    {
        private readonly uint[] _pending = new uint[4];
        private int _pendingCount;
        private ulong _sourceId;
        private float _nextActivationSec;
        private bool _spreadActive;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public UcobNaelQuoteTracker(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _pendingCount = 0;
            _sourceId = 0UL;
            _nextActivationSec = 0f;
            _spreadActive = false;
            RunState.SetInt64("ucob_nael_quote_pending", 0L);
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidIronChariot);
            sink.RegisterOwnedActionId(AidLunarDynamo);
            sink.RegisterOwnedActionId(AidThermionicBeam);
            sink.RegisterOwnedActionId(AidRavenDive);
            sink.RegisterOwnedActionId(AidMeteorStream);
            sink.RegisterOwnedActionId(AidDalamudDive);
        }

        public override void OnActorNpcYell(in EncounterActor actor, ushort yellId, float nowSec)
        {
            if (yellId is < 6492 or > 6508)
                return;

            RunState.SetInt64("ucob_last_quote_yell", yellId);
            RunState.PushSequenceByte(QuoteSequenceLane, (byte)(yellId - 6490));

            _pendingCount = 0;
            switch (yellId)
            {
                case 6492: Push(AidLunarDynamo, AidIronChariot); break;
                case 6493: Push(AidLunarDynamo, AidThermionicBeam); break;
                case 6494: Push(AidThermionicBeam, AidIronChariot); break;
                case 6495: Push(AidThermionicBeam, AidLunarDynamo); break;
                case 6496: Push(AidRavenDive, AidIronChariot); break;
                case 6497: Push(AidRavenDive, AidLunarDynamo); break;
                case 6500: Push(AidMeteorStream, AidDalamudDive); break;
                case 6501: Push(AidDalamudDive, AidThermionicBeam); break;
                case 6502: Push(AidRavenDive, AidLunarDynamo, AidMeteorStream); break;
                case 6503: Push(AidLunarDynamo, AidRavenDive, AidMeteorStream); break;
                case 6504: Push(AidIronChariot, AidThermionicBeam, AidRavenDive); break;
                case 6505: Push(AidIronChariot, AidRavenDive, AidThermionicBeam); break;
                case 6506: Push(AidLunarDynamo, AidRavenDive, AidThermionicBeam); break;
                case 6507: Push(AidLunarDynamo, AidIronChariot, AidRavenDive); break;
            }

            if (_pendingCount > 0)
            {
                _sourceId = actor.EntityId;
                _nextActivationSec = nowSec + 5.1f;
                _spreadActive = _pending[0] is AidRavenDive or AidMeteorStream;
                RunState.SetInt64("ucob_nael_quote_pending", _pendingCount);
            }
        }

        private void Push(uint a, uint b)
        {
            _pending[0] = a;
            _pending[1] = b;
            _pendingCount = 2;
        }

        private void Push(uint a, uint b, uint c)
        {
            _pending[0] = a;
            _pending[1] = b;
            _pending[2] = c;
            _pendingCount = 3;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (_pendingCount == 0)
                return;

            if (cast.ActionId == _pending[0])
            {
                for (var i = 1; i < _pendingCount; i++)
                    _pending[i - 1] = _pending[i];
                _pendingCount--;
                _nextActivationSec = nowSec + 3.1f;
                _spreadActive = _pendingCount > 0 && (_pending[0] is AidRavenDive or AidMeteorStream);
                RunState.SetInt64("ucob_nael_quote_pending", _pendingCount);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var last = RunState.GetInt64("ucob_last_quote_yell");
            if (last == 0L)
                return;

            sink.SubmitCombatHint(new CombatHintSpec
            {
                Kind = CombatHintKind.Mitigation,
                ActionOrStatusId = (uint)last,
                TargetPartyMask = PartyBitMask.All8,
                TriggerAtSec = world.NowSec + 3.0f,
                Severity = 3,
                HintCode = "ucob_nael_quote_active"
            });

            if (_pendingCount == 0)
                return;

            var now = world.NowSec;
            var actSec = MathF.Max(now + 0.2f, _nextActivationSec);
            var origin = ArenaCenterXZ;
            if (_sourceId != 0UL && world.TryFindActor(_sourceId, out var nael))
                origin = nael.PosXZ;

            switch (_pending[0])
            {
                case AidIronChariot:
                    sink.SubmitHazard(HazardSpec.Circle(origin, 8.55f, now, actSec,
                        certainty: HazardCertainty.AllyOwnedDynamic, ownerEntityId: _sourceId,
                        id: AidIronChariot, dangerWeight: 6f, actionId: AidIronChariot));
                    break;
                case AidLunarDynamo:
                    sink.SubmitHazard(HazardSpec.Donut(origin, 6.0f, 22.0f, now, actSec,
                        certainty: HazardCertainty.AllyOwnedDynamic, ownerEntityId: _sourceId,
                        id: AidLunarDynamo, dangerWeight: 6f, actionId: AidLunarDynamo));
                    break;
                case AidThermionicBeam:
                    Span<ulong> tbExcl = stackalloc ulong[1];
                    tbExcl[0] = world.Player.EntityId;
                    if (StackGatherHelper.TryResolveSelfGatherTarget(
                            in world, 5f, PartyBitMask.Empty, tbExcl, out var tbCenter, out var tbRadius))
                    {
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.StackOnAlly,
                            TargetXZ = tbCenter,
                            RadiusYalms = tbRadius,
                            TargetEntityId = 0UL,
                            IsPartyStack = true,
                            TargetPartyMask = PartyBitMask.All8,
                            Weight = 5.5f,
                            StartSec = now,
                            EndSec = actSec,
                            IsMandatory = true
                        });
                    }
                    sink.SubmitCombatHint(new CombatHintSpec
                    {
                        Kind = CombatHintKind.Mitigation,
                        ActionOrStatusId = AidThermionicBeam,
                        TargetPartyMask = PartyBitMask.All8,
                        TriggerAtSec = actSec,
                        Severity = 4,
                        HintCode = "ucob_thermionic_beam_stack"
                    });
                    break;
                case AidRavenDive:
                case AidMeteorStream:
                    if (_spreadActive)
                    {
                        var radius = _pending[0] == AidMeteorStream ? 4.0f : 3.0f;
                        for (var i = 0; i < world.Party.Length; i++)
                        {
                            if (i == world.PlayerSlot)
                                continue;
                            sink.SubmitHazard(HazardSpec.Circle(world.Party[i].PosXZ, radius, now, actSec,
                                certainty: HazardCertainty.AllyOwnedDynamic, ownerEntityId: world.Party[i].EntityId,
                                id: _pending[0] + (uint)i, dangerWeight: 4f, actionId: _pending[0]));
                        }
                    }
                    break;
                case AidDalamudDive:
                    sink.SubmitCombatHint(new CombatHintSpec
                    {
                        Kind = CombatHintKind.TankBuster,
                        ActionOrStatusId = AidDalamudDive,
                        TargetPartyMask = PartyBitMask.All8,
                        TriggerAtSec = actSec,
                        Severity = 4,
                        HintCode = "ucob_dalamud_dive"
                    });
                    break;
            }
        }
    }

    // =========================================================================
    // 4. P2 Nael: Heavensfall, Favor, Fire/Ice/Lightning/Doom, Cauterize, Tankbusters
    // =========================================================================
    private sealed class UcobP2NaelComponent : EncounterComponent
    {
        private struct ActiveRect
        {
            public bool Active;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float Length;
            public float HalfWidth;
            public float EndSec;
            public uint ActionId;
        }

        private readonly ActiveRect[] _cauterizes = new ActiveRect[6];
        private readonly ActiveRect[] _bursts = new ActiveRect[8];
        private readonly byte[] _cauterizeOrder = new byte[8];
        private int _cauterizeAssigned;
        private bool _clawActive;
        private float _clawEndSec;
        private bool _ravensbeakActive;
        private float _ravensbeakEndSec;
        private bool _heavensfallKbActive;
        private float _heavensfallKbStartSec;
        private float _heavensfallKbEndSec;
        private bool _pillarActive;
        private Vector2 _pillarOriginXZ;
        private float _pillarFacingRad;
        private float _pillarEndSec;
        private readonly EventObjTtlTracker _voidzoneTtl = new();
        private bool _favorActive;
        private float _favorEndSec;
        private bool _fireTetherActive;
        private ulong _fireTetherTargetId;
        private float _fireTetherEndSec;
        private int _fireballCount;
        private readonly ulong[] _cauterizePendingIds = new ulong[8];
        private readonly byte[] _cauterizePendingOrders = new byte[8];
        private int _cauterizePendingCount;
        private PartyBitMask _fireMask;
        private PartyBitMask _iceMask;
        private PartyBitMask _thunderMask;
        private PartyBitMask _doomMask;
        private bool _chainLightActive;
        private float _chainLightEndSec;
        private bool _iceballActive;
        private float _iceballEndSec;
        private bool _deathstormActive;
        private float _deathstormEndSec;
        private bool _wingsCastActive;
        private Vector2 _wingsPosXZ;
        private float _wingsEndSec;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public UcobP2NaelComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_cauterizes, 0, _cauterizes.Length);
            Array.Clear(_bursts, 0, _bursts.Length);
            Array.Clear(_cauterizeOrder, 0, _cauterizeOrder.Length);
            _cauterizePendingCount = 0;
            _cauterizeAssigned = 0;
            _clawActive = false;
            _ravensbeakActive = false;
            _heavensfallKbActive = false;
            _pillarActive = false;
            _pillarEndSec = 0f;
            _voidzoneTtl.Clear();
            _favorActive = false;
            _fireTetherActive = false;
            _fireTetherTargetId = 0UL;
            _fireballCount = 0;
            _fireMask = PartyBitMask.Empty;
            _iceMask = PartyBitMask.Empty;
            _thunderMask = PartyBitMask.Empty;
            _doomMask = PartyBitMask.Empty;
            _chainLightActive = false;
            _iceballActive = false;
            _deathstormActive = false;
            _wingsCastActive = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidBahamutsClaw);
            sink.RegisterOwnedActionId(AidRavensbeak);
            sink.RegisterOwnedActionId(AidHeavensfallVisual);
            sink.RegisterOwnedActionId(AidHeavensfall);
            sink.RegisterOwnedActionId(AidThermionicBurst);
            sink.RegisterOwnedActionId(AidHypernova);
            sink.RegisterOwnedActionId(AidBahamutsFavor);
            sink.RegisterOwnedActionId(AidFireballP2);
            sink.RegisterOwnedActionId(AidIceball);
            sink.RegisterOwnedActionId(AidChainLightning);
            sink.RegisterOwnedActionId(AidChainLightningAoe);
            sink.RegisterOwnedActionId(AidDeathstorm);
            sink.RegisterOwnedActionId(AidWingsOfSalvation);
            sink.RegisterOwnedActionId(AidCauterize1);
            sink.RegisterOwnedActionId(AidCauterize2);
            sink.RegisterOwnedActionId(AidCauterize3);
            sink.RegisterOwnedActionId(AidCauterize4);
            sink.RegisterOwnedActionId(AidCauterize5);
            sink.RegisterOwnedHeadmarkerId(IconCauterize);
            sink.RegisterOwnedTetherId(TetherFireball);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var dur = cast.DurationSec > 0f ? cast.DurationSec : 4f;
            if (IsCauterizeAid(cast.ActionId))
            {
                for (var i = 0; i < _cauterizes.Length; i++)
                {
                    if (!_cauterizes[i].Active)
                    {
                        _cauterizes[i] = new ActiveRect
                        {
                            Active = true,
                            OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                            FacingRad = cast.RotationRad,
                            Length = 52f,
                            HalfWidth = 10f,
                            EndSec = nowSec + dur,
                            ActionId = cast.ActionId
                        };
                        break;
                    }
                }
                return;
            }

            switch (cast.ActionId)
            {
                case AidRavensbeak:
                    _ravensbeakActive = true;
                    _ravensbeakEndSec = nowSec + dur;
                    break;
                case AidHeavensfallVisual:
                    _heavensfallKbActive = true;
                    _heavensfallKbStartSec = nowSec;
                    _heavensfallKbEndSec = nowSec + dur;
                    break;
                case AidThermionicBurst:
                    for (var i = 0; i < _bursts.Length; i++)
                    {
                        if (!_bursts[i].Active)
                        {
                            _bursts[i] = new ActiveRect
                            {
                                Active = true,
                                OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                                FacingRad = cast.RotationRad,
                                Length = 24.5f,
                                HalfWidth = 11.25f * DegToRad,
                                EndSec = nowSec + dur,
                                ActionId = AidThermionicBurst
                            };
                            break;
                        }
                    }
                    break;
                case AidBahamutsFavor:
                    _favorActive = true;
                    _favorEndSec = nowSec + 8f;
                    _fireballCount = 0;
                    break;
                case AidWingsOfSalvation:
                    _wingsCastActive = true;
                    _wingsPosXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    _wingsEndSec = nowSec + dur;
                    break;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (IsCauterizeAid(cast.ActionId))
            {
                for (var i = 0; i < _cauterizes.Length; i++)
                {
                    if (_cauterizes[i].Active && _cauterizes[i].ActionId == cast.ActionId)
                        _cauterizes[i].Active = false;
                }
                return;
            }

            switch (cast.ActionId)
            {
                case AidBahamutsClaw:
                    _clawActive = true;
                    _clawEndSec = nowSec + 3.5f;
                    break;
                case AidRavensbeak:
                    _ravensbeakActive = false;
                    break;
                case AidHeavensfall:
                    _heavensfallKbActive = false;
                    break;
                case AidFireballP2:
                    _fireTetherActive = false;
                    _fireTetherTargetId = 0UL;
                    _fireballCount++;
                    break;
                case AidIceball:
                    _iceballActive = true;
                    _iceballEndSec = nowSec + 1.5f;
                    break;
                case AidChainLightning:
                    _chainLightActive = true;
                    _chainLightEndSec = nowSec + 5.0f;
                    break;
                case AidChainLightningAoe:
                    _chainLightActive = false;
                    break;
                case AidDeathstorm:
                    _deathstormActive = true;
                    _deathstormEndSec = nowSec + 3.0f;
                    break;
                case AidWingsOfSalvation:
                    _wingsCastActive = false;
                    break;
                case AidSeventhUmbralEra:
                    _pillarActive = false;
                    _voidzoneTtl.Clear();
                    break;
            }
        }

        public override void OnActorEAnim(in EncounterActor actor, ushort param1, ushort param2, float nowSec)
        {
            if (actor.DataId != OidEventHelper)
                return;

            var state = ((uint)param1 << 16) | param2;
            if (state == 0x00040008u)
            {
                _pillarActive = true;
                _pillarOriginXZ = actor.PosXZ;
                _pillarFacingRad = actor.FacingRad;
                _pillarEndSec = nowSec + 15.0f;
            }
            else if (state == 0x40008000u)
            {
                _pillarActive = false;
            _pillarEndSec = 0f;
            _voidzoneTtl.Clear();
            }
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId == TetherFireball)
            {
                _fireTetherActive = true;
                _fireTetherTargetId = tether.TargetEntityId;
                _fireTetherEndSec = nowSec + 5.1f;
            }
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId == IconCauterize)
            {
                var order = (byte)(++_cauterizeAssigned);
                if (targetEntityId != 0UL && targetEntityId != actor.EntityId)
                    AddPendingIconOrder(_cauterizePendingIds, _cauterizePendingOrders, ref _cauterizePendingCount, targetEntityId, order);
                else if ((uint)actor.PartySlot < 8u)
                    _cauterizeOrder[actor.PartySlot] = order;
            }
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (actor.PartySlot < 0 || actor.PartySlot >= 8)
                return;

            switch (status.StatusId)
            {
                case SidFirescorched: _fireMask = _fireMask.With(actor.PartySlot); break;
                case SidIcebitten: _iceMask = _iceMask.With(actor.PartySlot); break;
                case SidThunderstruck: _thunderMask = _thunderMask.With(actor.PartySlot); break;
                case SidDoom: _doomMask = _doomMask.With(actor.PartySlot); break;
            }
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (actor.PartySlot < 0 || actor.PartySlot >= 8)
                return;

            switch (status.StatusId)
            {
                case SidFirescorched: _fireMask = _fireMask.Without(actor.PartySlot); break;
                case SidIcebitten: _iceMask = _iceMask.Without(actor.PartySlot); break;
                case SidThunderstruck: _thunderMask = _thunderMask.Without(actor.PartySlot); break;
                case SidDoom: _doomMask = _doomMask.Without(actor.PartySlot); break;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            var now = world.NowSec;
            if (_clawActive && now > _clawEndSec) _clawActive = false;
            if (_ravensbeakActive && now > _ravensbeakEndSec) _ravensbeakActive = false;
            if (_heavensfallKbActive && now > _heavensfallKbEndSec) _heavensfallKbActive = false;
            if (_pillarActive && now > _pillarEndSec) _pillarActive = false;
            if (_favorActive && now > _favorEndSec) _favorActive = false;
            if (_fireTetherActive && now > _fireTetherEndSec) _fireTetherActive = false;
            if (_chainLightActive && now > _chainLightEndSec) _chainLightActive = false;
            if (_iceballActive && now > _iceballEndSec) _iceballActive = false;
            if (_deathstormActive && now > _deathstormEndSec) _deathstormActive = false;
            if (_wingsCastActive && now > _wingsEndSec) _wingsCastActive = false;
            if (_cauterizePendingCount > 0)
                FlushPendingIconOrders(in world, _cauterizePendingIds, _cauterizePendingOrders, ref _cauterizePendingCount, _cauterizeOrder);

            for (var i = 0; i < _cauterizes.Length; i++)
            {
                if (_cauterizes[i].Active && now > _cauterizes[i].EndSec)
                    _cauterizes[i].Active = false;
            }
            for (var i = 0; i < _bursts.Length; i++)
            {
                if (_bursts[i].Active && now > _bursts[i].EndSec)
                    _bursts[i].Active = false;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var now = world.NowSec;

            if (_clawActive)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.TankBuster,
                    ActionOrStatusId = AidBahamutsClaw,
                    TargetPartyMask = PartyBitMask.All8,
                    TriggerAtSec = _clawEndSec,
                    Severity = 4,
                    HintCode = "ucob_bahamuts_claw"
                });
            }

            if (_ravensbeakActive)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.TankSwap,
                    ActionOrStatusId = AidRavensbeak,
                    TargetPartyMask = PartyBitMask.All8,
                    TriggerAtSec = _ravensbeakEndSec,
                    Severity = 5,
                    HintCode = "ucob_ravensbeak_swap"
                });
            }

            if (_heavensfallKbActive)
            {
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    OriginXZ = ArenaCenterXZ,
                    DistanceYalms = 11f,
                    StartSec = _heavensfallKbStartSec,
                    EndSec = _heavensfallKbEndSec,
                    IsRadial = true,
                    ImmuneCanNegate = false,
                    TargetPartyMask = PartyBitMask.All8
                });
            }

            if (_pillarActive)
            {
                sink.SubmitHazard(HazardSpec.Rect(_pillarOriginXZ, _pillarFacingRad, 5f, 5f,
                    now, now + 1.5f, backLengthYalms: 5f, id: AidHeavensfall, dangerWeight: 7f, actionId: AidHeavensfall));
            }

            for (var i = 0; i < _bursts.Length; i++)
            {
                if (_bursts[i].Active)
                {
                    sink.SubmitHazard(HazardSpec.Cone(_bursts[i].OriginXZ, _bursts[i].FacingRad,
                        _bursts[i].Length, _bursts[i].HalfWidth, now, _bursts[i].EndSec,
                        id: AidThermionicBurst + (uint)i, dangerWeight: 6f, actionId: AidThermionicBurst));
                }
            }

            for (var i = 0; i < _cauterizes.Length; i++)
            {
                if (_cauterizes[i].Active)
                {
                    sink.SubmitHazard(HazardSpec.Rect(_cauterizes[i].OriginXZ, _cauterizes[i].FacingRad,
                        _cauterizes[i].Length, _cauterizes[i].HalfWidth, now, _cauterizes[i].EndSec,
                        id: _cauterizes[i].ActionId, dangerWeight: 8f, actionId: _cauterizes[i].ActionId));
                }
            }

            // Hypernova voidzones (5y) and Salvation cleanse puddles (4y)
            var salvationSlots = default(SlotCandidateBuffer8);
            var salvationCount = 0;
            GoalHintSpec singleSalvationGoal = default;
            var doomAllowed = _doomMask.Bits != 0UL ? _doomMask : (world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8);
            var nonDoomMask = _doomMask.Bits != 0UL ? (PartyBitMask.All8 & ~_doomMask) : PartyBitMask.Empty;
            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var a = ref world.Actors[i];
                if (a.DataId == OidVoidzoneHypernova && a.EventState != 7 && _voidzoneTtl.IsActive(a.EntityId, now, 20.0f))
                {
                    sink.SubmitHazard(HazardSpec.Circle(a.PosXZ, 5.0f, now, now + 1.5f,
                        ownerEntityId: a.EntityId, id: AidHypernova ^ unchecked((uint)a.EntityId), dangerWeight: 6f, actionId: AidHypernova));
                }
                else if (a.DataId == OidVoidzoneSalvation && a.EventState != 7 && _voidzoneTtl.IsActive(a.EntityId, now, 15.0f) && _doomMask.Bits != 0UL)
                {
                    singleSalvationGoal = new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = a.PosXZ,
                        RadiusYalms = 2.0f,
                        TargetPartyMask = doomAllowed,
                        Weight = 9.0f,
                        StartSec = now,
                        EndSec = now + 2.0f,
                        IsMandatory = true
                    };
                    if (salvationCount < 8)
                    {
                        salvationSlots[salvationCount] = new SlotCandidateSpec
                        {
                            SlotIndex = (byte)salvationCount,
                            AnchorXZ = a.PosXZ,
                            CoreRadiusYalms = 2.0f,
                            AllowedPositions = PartyPositionMask.All,
                            ForbiddenPartyMask = nonDoomMask,
                            IsVitalSlot = true,
                            MinSoakers = 1,
                            MaxSoakers = 1
                        };
                        salvationCount++;
                    }
                }
            }
            if (salvationCount == 1 && world.PlayerSlot >= 0 && _doomMask.Has(world.PlayerSlot))
                sink.SubmitGoal(in singleSalvationGoal);
            else if (salvationCount >= 2)
            {
                sink.SubmitSlotAssignment(new SlotAssignmentSpec
                {
                    RuleId = OidVoidzoneSalvation,
                    StageIndex = 0,
                    Mode = SlotAssignmentMode.PriorityQueue,
                    SlotCount = (byte)salvationCount,
                    Slots = salvationSlots,
                    ResolveAtSec = now + 2.0f,
                    AllowedPartyMask = doomAllowed
                });
            }

            if (_wingsCastActive)
            {
                sink.SubmitHazard(HazardSpec.Circle(_wingsPosXZ, 4.0f, now, _wingsEndSec,
                    id: AidWingsOfSalvation, dangerWeight: 4f, actionId: AidWingsOfSalvation));
            }

            if (_cauterizePendingCount > 0)
                FlushPendingIconOrders(in world, _cauterizePendingIds, _cauterizePendingOrders, ref _cauterizePendingCount, _cauterizeOrder);

            if (_fireTetherActive && world.TryFindActor(_fireTetherTargetId, out var ft))
            {
                // Fire 2 is taken solo away from party; Fires 1, 3, and 4 are party stacks (players with Firescorched stay out).
                var isFireOut = _fireballCount == 1;
                if (isFireOut)
                {
                    if (ft.EntityId != world.Player.EntityId)
                    {
                        sink.SubmitHazard(HazardSpec.Circle(ft.PosXZ, 4.0f, now, _fireTetherEndSec,
                            certainty: HazardCertainty.AllyOwnedDynamic, ownerEntityId: ft.EntityId,
                            id: AidFireballP2, dangerWeight: 4f, actionId: AidFireballP2));
                    }
                }
                else
                {
                    var forbiddenMask = _fireMask;
                    if (world.TryFindPartySlot(ft.EntityId, out var ftSlot) && (uint)ftSlot < 8u)
                        forbiddenMask = forbiddenMask.Without(ftSlot);
                    var stackMask = PartyBitMask.All8 & ~forbiddenMask;
                    var selfSlot = world.PlayerSlot;
                    if ((uint)selfSlot < 8u && forbiddenMask.Has(selfSlot))
                    {
                        var hazStart = MathF.Max(now, _fireTetherEndSec - 0.35f);
                        sink.SubmitHazard(HazardSpec.Circle(ft.PosXZ, 4.0f, hazStart, _fireTetherEndSec,
                            certainty: HazardCertainty.DeterministicStatic, ownerEntityId: ft.EntityId,
                            id: AidFireballP2, dangerWeight: 4f, targetPartyMask: forbiddenMask, actionId: AidFireballP2));
                    }
                    else if (ft.EntityId == world.Player.EntityId)
                    {
                        Span<ulong> excluded = stackalloc ulong[1];
                        excluded[0] = ft.EntityId;
                        if (StackGatherHelper.TryResolveSelfGatherTarget(
                                in world, 4.0f, forbiddenMask, excluded, out var gatherCenter, out var gatherRadius))
                        {
                            sink.SubmitGoal(new GoalHintSpec
                            {
                                Kind = GoalHintKind.StackOnAlly,
                                TargetXZ = gatherCenter,
                                RadiusYalms = gatherRadius,
                                TargetEntityId = 0UL,
                                TargetPartyMask = stackMask,
                                Weight = 5.5f,
                                StartSec = now,
                                EndSec = _fireTetherEndSec,
                                IsMandatory = true
                            });
                        }
                    }
                    else
                    {
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.StackOnAlly,
                            TargetXZ = ft.PosXZ,
                            RadiusYalms = 3.2f,
                            TargetEntityId = ft.EntityId,
                            IsPartyStack = true,
                            TargetPartyMask = stackMask,
                            Weight = 5.5f,
                            StartSec = now,
                            EndSec = _fireTetherEndSec,
                            IsMandatory = true
                        });
                    }
                }
            }

            if (_favorActive)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Raidwide,
                    ActionOrStatusId = AidBahamutsFavor,
                    TargetPartyMask = PartyBitMask.All8,
                    TriggerAtSec = _favorEndSec,
                    Severity = 3,
                    HintCode = "ucob_bahamuts_favor"
                });
            }

            if (_chainLightActive || _thunderMask.Bits != 0UL)
            {
                var tEnd = _chainLightEndSec > now ? _chainLightEndSec : now + 2.5f;
                for (var s = 0; s < 8; s++)
                {
                    if (!_thunderMask.Has(s) || !world.TryGetPartyMember(s, out var tm) || !tm.IsAlive || tm.EntityId == world.Player.EntityId)
                        continue;
                    sink.SubmitHazard(HazardSpec.Circle(tm.PosXZ, 5.0f, now, tEnd,
                        certainty: HazardCertainty.AllyOwnedDynamic, ownerEntityId: tm.EntityId,
                        id: AidChainLightningAoe + (uint)s, dangerWeight: 6f, actionId: AidChainLightningAoe));
                }
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Mitigation,
                    ActionOrStatusId = AidChainLightningAoe,
                    TargetPartyMask = _thunderMask.Bits != 0UL ? _thunderMask : PartyBitMask.All8,
                    TriggerAtSec = tEnd,
                    Severity = 4,
                    HintCode = "ucob_thunderstruck"
                });
            }

            if (_iceballActive)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Mitigation,
                    ActionOrStatusId = AidIceball,
                    TargetPartyMask = _iceMask.Bits != 0UL ? _iceMask : PartyBitMask.All8,
                    TriggerAtSec = _iceballEndSec,
                    Severity = 2,
                    HintCode = "ucob_iceball"
                });
            }

            if (_deathstormActive || _doomMask.Bits != 0UL)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Cleanse,
                    ActionOrStatusId = SidDoom,
                    TargetPartyMask = _doomMask.Bits != 0UL ? _doomMask : PartyBitMask.All8,
                    TriggerAtSec = _deathstormEndSec > now ? _deathstormEndSec : now + 3f,
                    Severity = 5,
                    HintCode = "ucob_p2_doom"
                });
            }
        }
    }

    // =========================================================================
    // 5. P3 Transition: SeventhUmbralEra, CalamitousFlame/Blaze, FlareBreath, Flatten, Gigaflare
    // =========================================================================
    private sealed class UcobP3TransitionComponent : EncounterComponent
    {
        private bool _seventhKbActive;
        private float _seventhKbEndSec;
        private bool _flameActive;
        private float _flameEndSec;
        private bool _blazeActive;
        private float _blazeEndSec;
        private bool _flareBreathActive;
        private Vector2 _flareBreathOriginXZ;
        private float _flareBreathFacingRad;
        private float _flareBreathEndSec;
        private bool _flattenActive;
        private float _flattenEndSec;
        private bool _gigaflareActive;
        private float _gigaflareEndSec;
        private readonly EventObjTtlTracker _voidzoneTtl = new();

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public UcobP3TransitionComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _seventhKbActive = false;
            _flameActive = false;
            _blazeActive = false;
            _flareBreathActive = false;
            _flattenActive = false;
            _gigaflareActive = false;
            _voidzoneTtl.Clear();
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidSeventhUmbralEra);
            sink.RegisterOwnedActionId(AidCalamitousFlame);
            sink.RegisterOwnedActionId(AidCalamitousBlaze);
            sink.RegisterOwnedActionId(AidFlareBreath);
            sink.RegisterOwnedActionId(AidFlatten);
            sink.RegisterOwnedActionId(AidGigaflare);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var dur = cast.DurationSec > 0f ? cast.DurationSec : 4f;
            switch (cast.ActionId)
            {
                case AidFlatten:
                    _flattenActive = true;
                    _flattenEndSec = nowSec + dur;
                    break;
                case AidGigaflare:
                    _gigaflareActive = true;
                    _gigaflareEndSec = nowSec + dur;
                    break;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidSeventhUmbralEra:
                    _seventhKbActive = true;
                    _seventhKbEndSec = nowSec + 1.5f;
                    break;
                case AidCalamitousFlame:
                    _flameActive = true;
                    _flameEndSec = nowSec + 2.0f;
                    break;
                case AidCalamitousBlaze:
                    _blazeActive = true;
                    _blazeEndSec = nowSec + 3.0f;
                    break;
                case AidFlareBreath:
                    _flareBreathActive = true;
                    _flareBreathOriginXZ = caster.PosXZ;
                    _flareBreathFacingRad = cast.RotationRad;
                    _flareBreathEndSec = nowSec + 1.2f;
                    break;
                case AidFlatten:
                    _flattenActive = false;
                    break;
                case AidGigaflare:
                    _gigaflareActive = false;
                    break;
                case AidTeraflare:
                case AidMornAfah:
                    _voidzoneTtl.Clear();
                    break;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            var now = world.NowSec;
            if (_seventhKbActive && now > _seventhKbEndSec) _seventhKbActive = false;
            if (_flameActive && now > _flameEndSec) _flameActive = false;
            if (_blazeActive && now > _blazeEndSec) _blazeActive = false;
            if (_flareBreathActive && now > _flareBreathEndSec) _flareBreathActive = false;
            if (_flattenActive && now > _flattenEndSec) _flattenActive = false;
            if (_gigaflareActive && now > _gigaflareEndSec) _gigaflareActive = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var now = world.NowSec;

            if (_seventhKbActive)
            {
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    OriginXZ = ArenaCenterXZ,
                    DistanceYalms = 11f,
                    StartSec = now,
                    EndSec = _seventhKbEndSec,
                    IsRadial = true,
                    ImmuneCanNegate = false,
                    TargetPartyMask = PartyBitMask.All8
                });
            }

            if (_flameActive)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Raidwide,
                    ActionOrStatusId = AidCalamitousFlame,
                    TargetPartyMask = PartyBitMask.All8,
                    TriggerAtSec = _flameEndSec,
                    Severity = 4,
                    HintCode = "ucob_calamitous_flame"
                });
            }

            if (_blazeActive)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Mitigation,
                    ActionOrStatusId = AidCalamitousBlaze,
                    TargetPartyMask = PartyBitMask.All8,
                    TriggerAtSec = _blazeEndSec,
                    Severity = 5,
                    HintCode = "ucob_calamitous_blaze_tank_lb"
                });
            }

            if (_flareBreathActive)
            {
                sink.SubmitHazard(HazardSpec.Cone(_flareBreathOriginXZ, _flareBreathFacingRad, 29.2f, 45f * DegToRad,
                    now, _flareBreathEndSec, id: AidFlareBreath, dangerWeight: 5f, actionId: AidFlareBreath));
            }

            if (_flattenActive)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.TankBuster,
                    ActionOrStatusId = AidFlatten,
                    TargetPartyMask = PartyBitMask.All8,
                    TriggerAtSec = _flattenEndSec,
                    Severity = 4,
                    HintCode = "ucob_flatten"
                });
            }

            if (_gigaflareActive)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Raidwide,
                    ActionOrStatusId = AidGigaflare,
                    TargetPartyMask = PartyBitMask.All8,
                    TriggerAtSec = _gigaflareEndSec,
                    Severity = 4,
                    HintCode = "ucob_gigaflare"
                });
            }

            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var a = ref world.Actors[i];
                if (a.DataId == OidBahamutMoon && a.EventState != 7 && _voidzoneTtl.IsActive(a.EntityId, now, 35.0f))
                {
                    sink.SubmitHazard(HazardSpec.Circle(a.PosXZ, 8.0f, now, now + 1.5f,
                        ownerEntityId: a.EntityId, id: AidSeventhUmbralEra ^ unchecked((uint)a.EntityId), dangerWeight: 6f, actionId: AidSeventhUmbralEra));
                }
                else if (a.DataId == OidVoidzoneEarthShaker && a.EventState != 7 && _voidzoneTtl.IsActive(a.EntityId, now, 20.0f))
                {
                    sink.SubmitHazard(HazardSpec.Circle(a.PosXZ, 5.0f, now, now + 1.5f,
                        ownerEntityId: a.EntityId, id: AidEarthShakerAoe ^ unchecked((uint)a.EntityId), dangerWeight: 5f, actionId: AidEarthShakerAoe));
                }
            }
        }
    }

    // =========================================================================
    // 6. P3 Trios: Quickmarch + Blackfire (Dives, Megaflare, Towers, EarthShaker, TempestWing)
    // =========================================================================
    private sealed class UcobP3TrioComponent : EncounterComponent
    {
        private struct ActiveDive
        {
            public bool Active;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float Length;
            public float HalfWidth;
            public float EndSec;
            public uint ActionId;
        }

        private struct ActiveCircle
        {
            public bool Active;
            public Vector2 PosXZ;
            public float Radius;
            public float EndSec;
            public uint ActionId;
        }

        private readonly ActiveDive[] _dives = new ActiveDive[8];
        private readonly ActiveCircle[] _puddles = new ActiveCircle[8];
        private readonly ActiveCircle[] _towers = new ActiveCircle[8];
        private readonly ulong[] _esTargets = new ulong[8];
        private int _esCount;
        private float _esEndSec;
        private PartyBitMask _stackTargets;
        private readonly ulong[] _stackPendingIds = new ulong[8];
        private int _stackPendingCount;
        private float _stackEndSec;
        private float _spreadEndSec;
        private float _quickmarchSprintEndSec;
        private PartyBitMask _tempestTargets;
        private float _tempestEndSec;
        private bool _megaflareStrikeActive;
        private float _megaflareStrikeEndSec;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public UcobP3TrioComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_dives, 0, _dives.Length);
            Array.Clear(_puddles, 0, _puddles.Length);
            Array.Clear(_towers, 0, _towers.Length);
            Array.Clear(_esTargets, 0, _esTargets.Length);
            _esCount = 0;
            _esEndSec = 0f;
            _stackTargets = PartyBitMask.Empty;
            _stackPendingCount = 0;
            _stackEndSec = 0f;
            _spreadEndSec = 0f;
            _quickmarchSprintEndSec = 0f;
            _tempestTargets = PartyBitMask.Empty;
            _tempestEndSec = 0f;
            _megaflareStrikeActive = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidTwistingDive);
            sink.RegisterOwnedActionId(AidLunarDive);
            sink.RegisterOwnedActionId(AidMegaflareDive);
            sink.RegisterOwnedActionId(AidMegaflareSpread);
            sink.RegisterOwnedActionId(AidMegaflarePuddle);
            sink.RegisterOwnedActionId(AidMegaflareStack);
            sink.RegisterOwnedActionId(AidMegaflareTower);
            sink.RegisterOwnedActionId(AidMegaflareStrike);
            sink.RegisterOwnedActionId(AidEarthShaker);
            sink.RegisterOwnedActionId(AidEarthShakerAoe);
            sink.RegisterOwnedActionId(AidTempestWing);
            sink.RegisterOwnedActionId(AidTempestWingAoe);
            sink.RegisterOwnedHeadmarkerId(IconMegaflareStack);
            sink.RegisterOwnedHeadmarkerId(IconEarthshaker);
            sink.RegisterOwnedHeadmarkerId(IconMegaflareDive);
            sink.RegisterOwnedHeadmarkerId(IconTwistingDive);
            sink.RegisterOwnedHeadmarkerId(IconLunarDive);
            sink.RegisterOwnedTetherId(TetherTempestWing);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var dur = cast.DurationSec > 0f ? cast.DurationSec : 4f;
            switch (cast.ActionId)
            {
                case AidQuickmarchTrio:
                    _quickmarchSprintEndSec = nowSec + 12f;
                    break;
                case AidTwistingDive:
                    AddDive(cast.HasLocation ? cast.LocationXZ : caster.PosXZ, cast.RotationRad, 63.96f, 4f, nowSec + dur, AidTwistingDive);
                    break;
                case AidLunarDive:
                    AddDive(cast.HasLocation ? cast.LocationXZ : caster.PosXZ, cast.RotationRad, 62.55f, 4f, nowSec + dur, AidLunarDive);
                    break;
                case AidMegaflareDive:
                    AddDive(cast.HasLocation ? cast.LocationXZ : caster.PosXZ, cast.RotationRad, 64.2f, 6f, nowSec + dur, AidMegaflareDive);
                    break;
                case AidMegaflarePuddle:
                    AddCircle(_puddles, cast.HasLocation ? cast.LocationXZ : caster.PosXZ, 6.0f, nowSec + dur, AidMegaflarePuddle);
                    break;
                case AidMegaflareTower:
                    AddCircle(_towers, cast.HasLocation ? cast.LocationXZ : caster.PosXZ, 3.0f, nowSec + dur, AidMegaflareTower);
                    break;
            }
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            switch (iconId)
            {
                case IconMegaflareStack:
                    if (targetEntityId != 0UL && targetEntityId != actor.EntityId)
                        AddPendingIconTarget(_stackPendingIds, ref _stackPendingCount, targetEntityId);
                    else if ((uint)actor.PartySlot < 8u)
                        _stackTargets = _stackTargets.With(actor.PartySlot);
                    _stackEndSec = nowSec + 5.5f;
                    break;
                case IconEarthshaker:
                    var esTargetId = EncounterWorldView.ResolveIconTargetEntityId(in actor, targetEntityId);
                    if (esTargetId != 0UL && _esCount < _esTargets.Length)
                    {
                        var exists = false;
                        for (var i = 0; i < _esCount; i++)
                            if (_esTargets[i] == esTargetId) exists = true;
                        if (!exists) _esTargets[_esCount++] = esTargetId;
                        _esEndSec = nowSec + 5.1f;
                    }
                    break;
                case IconMegaflareDive:
                case IconTwistingDive:
                case IconLunarDive:
                    _spreadEndSec = MathF.Max(_spreadEndSec, nowSec + 4.5f);
                    break;
            }
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId == TetherTempestWing && source.PartySlot >= 0 && source.PartySlot < 8)
            {
                _tempestTargets = _tempestTargets.With(source.PartySlot);
                _tempestEndSec = nowSec + 5.5f;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidTwistingDive:
                case AidLunarDive:
                case AidMegaflareDive:
                    for (var i = 0; i < _dives.Length; i++)
                    {
                        if (_dives[i].Active && _dives[i].ActionId == cast.ActionId)
                            _dives[i].Active = false;
                    }
                    break;
                case AidMegaflareSpread:
                    _spreadEndSec = 0f;
                    break;
                case AidMegaflareStack:
                    _stackTargets = PartyBitMask.Empty;
                    _stackPendingCount = 0;
                    _stackEndSec = 0f;
                    break;
                case AidEarthShaker:
                case AidEarthShakerAoe:
                    _esCount = 0;
                    _esEndSec = 0f;
                    break;
                case AidTempestWing:
                case AidTempestWingAoe:
                    _tempestTargets = PartyBitMask.Empty;
                    _tempestEndSec = 0f;
                    break;
                case AidMegaflareStrike:
                    _megaflareStrikeActive = true;
                    _megaflareStrikeEndSec = nowSec + 1.5f;
                    break;
            }
        }

        private void AddDive(Vector2 origin, float facing, float len, float halfW, float endSec, uint aid)
        {
            for (var i = 0; i < _dives.Length; i++)
            {
                if (!_dives[i].Active)
                {
                    _dives[i] = new ActiveDive { Active = true, OriginXZ = origin, FacingRad = facing, Length = len, HalfWidth = halfW, EndSec = endSec, ActionId = aid };
                    return;
                }
            }
        }

        private static void AddCircle(ActiveCircle[] buf, Vector2 pos, float radius, float endSec, uint aid)
        {
            for (var i = 0; i < buf.Length; i++)
            {
                if (!buf[i].Active)
                {
                    buf[i] = new ActiveCircle { Active = true, PosXZ = pos, Radius = radius, EndSec = endSec, ActionId = aid };
                    return;
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            var now = world.NowSec;
            for (var i = 0; i < _dives.Length; i++)
                if (_dives[i].Active && now > _dives[i].EndSec) _dives[i].Active = false;
            for (var i = 0; i < _puddles.Length; i++)
                if (_puddles[i].Active && now > _puddles[i].EndSec) _puddles[i].Active = false;
            for (var i = 0; i < _towers.Length; i++)
                if (_towers[i].Active && now > _towers[i].EndSec) _towers[i].Active = false;
            if (_esCount > 0 && now > _esEndSec) _esCount = 0;
            if ((_stackTargets.Bits != 0UL || _stackPendingCount > 0) && now > _stackEndSec)
            {
                _stackTargets = PartyBitMask.Empty;
                _stackPendingCount = 0;
            }
            if (_stackPendingCount > 0)
                FlushPendingIconMask(in world, _stackPendingIds, ref _stackPendingCount, ref _stackTargets);
            if (_tempestTargets.Bits != 0UL && now > _tempestEndSec) _tempestTargets = PartyBitMask.Empty;
            if (_megaflareStrikeActive && now > _megaflareStrikeEndSec) _megaflareStrikeActive = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var now = world.NowSec;
            if (_stackPendingCount > 0)
                FlushPendingIconMask(in world, _stackPendingIds, ref _stackPendingCount, ref _stackTargets);

            if (_quickmarchSprintEndSec > now)
            {
                sink.SubmitSprintWindow(new SprintWindowSpec
                {
                    WindowId = AidQuickmarchTrio,
                    Priority = SprintPriority.ContingencySafety,
                    StartSec = now,
                    EndSec = _quickmarchSprintEndSec,
                    MinDistanceYalms = 15f,
                    ReasonCode = "ucob_quickmarch_sprint"
                });
            }

            for (var i = 0; i < _dives.Length; i++)
            {
                if (_dives[i].Active)
                {
                    sink.SubmitHazard(HazardSpec.Rect(_dives[i].OriginXZ, _dives[i].FacingRad,
                        _dives[i].Length, _dives[i].HalfWidth, now, _dives[i].EndSec,
                        id: _dives[i].ActionId, dangerWeight: 8f, actionId: _dives[i].ActionId));
                }
            }

            for (var i = 0; i < _puddles.Length; i++)
            {
                if (_puddles[i].Active)
                {
                    sink.SubmitHazard(HazardSpec.Circle(_puddles[i].PosXZ, _puddles[i].Radius,
                        now, _puddles[i].EndSec, id: AidMegaflarePuddle + (uint)i, dangerWeight: 6f, actionId: AidMegaflarePuddle));
                }
            }

            Span<Vector2> activeTowerPos = stackalloc Vector2[8];
            Span<float> activeTowerEnd = stackalloc float[8];
            var towerCount = 0;
            for (var i = 0; i < _towers.Length && towerCount < 8; i++)
            {
                if (_towers[i].Active)
                {
                    activeTowerPos[towerCount] = _towers[i].PosXZ;
                    activeTowerEnd[towerCount] = _towers[i].EndSec;
                    towerCount++;
                }
            }
            if (towerCount > 0)
            {
                var strategy = Module.ActiveStrategy;
                var towerPrio = strategy.GetOption("heavensfall.tower_priority", "healer_bookends");
                var useStandardRoles = string.Equals(towerPrio, "standard_roles", StringComparison.OrdinalIgnoreCase);
                Span<PartyPosition> prioOrder = stackalloc PartyPosition[8];
                if (useStandardRoles)
                {
                    prioOrder[0] = PartyPosition.MT;
                    prioOrder[1] = PartyPosition.ST;
                    prioOrder[2] = PartyPosition.H1;
                    prioOrder[3] = PartyPosition.H2;
                    prioOrder[4] = PartyPosition.D1;
                    prioOrder[5] = PartyPosition.D2;
                    prioOrder[6] = PartyPosition.D3;
                    prioOrder[7] = PartyPosition.D4;
                }
                else
                {
                    prioOrder[0] = PartyPosition.H1;
                    prioOrder[1] = PartyPosition.MT;
                    prioOrder[2] = PartyPosition.ST;
                    prioOrder[3] = PartyPosition.D1;
                    prioOrder[4] = PartyPosition.D2;
                    prioOrder[5] = PartyPosition.D3;
                    prioOrder[6] = PartyPosition.D4;
                    prioOrder[7] = PartyPosition.H2;
                }

                // Sort towers CW from North (or CCW if PreferClockwise is false).
                Span<float> sortKey = stackalloc float[8];
                for (var i = 0; i < towerCount; i++)
                {
                    var ang = MathF.Atan2(activeTowerPos[i].X, -activeTowerPos[i].Y);
                    if (ang < 0f) ang += MathF.PI * 2f;
                    sortKey[i] = strategy.PreferClockwise ? ang : ((MathF.PI * 2f) - ang);
                }
                for (var i = 0; i < towerCount - 1; i++)
                {
                    for (var j = i + 1; j < towerCount; j++)
                    {
                        if (sortKey[j] < sortKey[i])
                        {
                            (sortKey[i], sortKey[j]) = (sortKey[j], sortKey[i]);
                            (activeTowerPos[i], activeTowerPos[j]) = (activeTowerPos[j], activeTowerPos[i]);
                            (activeTowerEnd[i], activeTowerEnd[j]) = (activeTowerEnd[j], activeTowerEnd[i]);
                        }
                    }
                }

                // Exclude MegaflareStack targets from soaking Megaflare towers.
                var towerAllowed = _stackTargets.Bits != 0UL ? (PartyBitMask.All8 & ~_stackTargets) : PartyBitMask.All8;
                var slots = default(SlotCandidateBuffer8);
                var earliestTowerEnd = activeTowerEnd[0];
                for (var i = 0; i < towerCount; i++)
                {
                    if (activeTowerEnd[i] < earliestTowerEnd)
                        earliestTowerEnd = activeTowerEnd[i];
                    slots[i] = new SlotCandidateSpec
                    {
                        SlotIndex = (byte)i,
                        AnchorXZ = activeTowerPos[i],
                        CoreRadiusYalms = 3.0f,
                        PairGroupId = 1,
                        PreferredPosition = prioOrder[Math.Min(i, prioOrder.Length - 1)],
                        AllowedPositions = PartyPositionMask.All,
                        ForbiddenPartyMask = _stackTargets,
                        IsVitalSlot = true,
                        MinSoakers = 1,
                        MaxSoakers = 1
                    };
                }

                sink.SubmitSlotAssignment(new SlotAssignmentSpec
                {
                    RuleId = AidMegaflareTower,
                    StageIndex = 0,
                    Mode = SlotAssignmentMode.PriorityQueue,
                    SlotCount = (byte)towerCount,
                    Slots = slots,
                    ResolveAtSec = earliestTowerEnd > now ? earliestTowerEnd : now + 4f,
                    AllowedPartyMask = towerAllowed.Bits != 0UL ? towerAllowed : PartyBitMask.All8,
                    IsSingleSoakerTowerSet = true
                });
            }

            if (_esCount > 0)
            {
                var bahaPos = ArenaCenterXZ;
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    if (world.Actors[i].DataId == OidBahamutPrime)
                    {
                        bahaPos = world.Actors[i].PosXZ;
                        break;
                    }
                }
                for (var i = 0; i < _esCount; i++)
                {
                    if (world.TryFindActor(_esTargets[i], out var esTarget))
                    {
                        var dir = MechanicsMath.NormalizeOrDefault(esTarget.PosXZ - bahaPos, MechanicsMath.TrueNorthXZ);
                        var facing = MechanicsMath.FacingFromDirection(dir);
                        sink.SubmitHazard(HazardSpec.Cone(bahaPos, facing, 60f, 45f * DegToRad,
                            now, _esEndSec, certainty: HazardCertainty.AllyOwnedDynamic,
                            ownerEntityId: esTarget.EntityId, id: AidEarthShakerAoe + (uint)i, dangerWeight: 6f, actionId: AidEarthShakerAoe));
                    }
                }
            }

            var stackEndSec = _stackEndSec;
            if (_stackTargets.Bits != 0UL && stackEndSec > now)
            {
                var nonStackMask = PartyBitMask.All8 & ~_stackTargets;
                var selfSlot = world.PlayerSlot;
                var selfIsStacker = (uint)selfSlot < 8u && _stackTargets.Has(selfSlot);

                var stackCenter = Vector2.Zero;
                var stackAlive = 0;
                for (var s = 0; s < 8; s++)
                {
                    if (_stackTargets.Has(s) && world.TryGetPartyMember(s, out var sm) && sm.IsAlive)
                    {
                        stackCenter += sm.PosXZ;
                        stackAlive++;
                    }
                }

                if (selfIsStacker)
                {
                    Span<ulong> excluded = stackalloc ulong[1];
                    excluded[0] = world.Player.EntityId;
                    if (StackGatherHelper.TryResolveSelfGatherTarget(
                            in world, 5f, nonStackMask, excluded, out var gatherCenter, out var gatherRadius))
                    {
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.StackOnAlly,
                            TargetXZ = gatherCenter,
                            RadiusYalms = gatherRadius,
                            TargetEntityId = 0UL,
                            TargetPartyMask = _stackTargets,
                            Weight = 5.5f,
                            StartSec = now,
                            EndSec = stackEndSec,
                            IsMandatory = true
                        });
                    }
                    else if (stackAlive > 0)
                    {
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.StackOnAlly,
                            TargetXZ = stackCenter / stackAlive,
                            RadiusYalms = 3.2f,
                            TargetEntityId = 0UL,
                            TargetPartyMask = _stackTargets,
                            Weight = 5.0f,
                            StartSec = now,
                            EndSec = stackEndSec,
                            IsMandatory = true
                        });
                    }
                }
                else if (stackAlive > 0)
                {
                    sink.SubmitHazard(HazardSpec.Circle(
                        stackCenter / stackAlive, 4.5f, MathF.Max(now, stackEndSec - 0.35f), stackEndSec,
                        HazardCertainty.DeterministicStatic, 0UL, AidMegaflareStack,
                        dangerWeight: 4f, targetPartyMask: nonStackMask, actionId: AidMegaflareStack));
                }

                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Mitigation,
                    ActionOrStatusId = AidMegaflareStack,
                    TargetPartyMask = _stackTargets,
                    TriggerAtSec = stackEndSec,
                    Severity = 4,
                    HintCode = "ucob_megaflare_stack"
                });
            }

            if (_spreadEndSec > now)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Mitigation,
                    ActionOrStatusId = AidMegaflareSpread,
                    TargetPartyMask = PartyBitMask.All8,
                    TriggerAtSec = _spreadEndSec,
                    Severity = 3,
                    HintCode = "ucob_megaflare_spread"
                });
            }

            if (_tempestTargets.Bits != 0UL)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.TankBuster,
                    ActionOrStatusId = AidTempestWingAoe,
                    TargetPartyMask = _tempestTargets,
                    TriggerAtSec = _tempestEndSec,
                    Severity = 4,
                    HintCode = "ucob_tempest_wing"
                });
            }

            if (_megaflareStrikeActive)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Raidwide,
                    ActionOrStatusId = AidMegaflareStrike,
                    TargetPartyMask = PartyBitMask.All8,
                    TriggerAtSec = _megaflareStrikeEndSec,
                    Severity = 5,
                    HintCode = "ucob_megaflare_tower_fail"
                });
            }
        }
    }

    // =========================================================================
    // 7. P3 Fellruin Assigner (preserved CW/CCW neurolink assignment + AethericProfusion)
    // =========================================================================
    private sealed class UcobFellruinAssigner : EncounterComponent
    {
        private readonly PersistedSpatialMarker[] _markerBuf = new PersistedSpatialMarker[4];
        private bool _active;
        private float _activateAfterSec;
        private float _resolveSec;
        private Vector2 _refNorthXZ = MechanicsMath.TrueNorthXZ;
        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public UcobFellruinAssigner(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _active = false;
            _activateAfterSec = 0f;
            _resolveSec = 0f;
            _refNorthXZ = MechanicsMath.TrueNorthXZ;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidAethericProfusion);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is not (AidFellruinTrio or AidBmrFellruinTrio or AidAethericProfusion))
                return;

            _active = true;
            if (cast.ActionId == AidAethericProfusion)
            {
                _activateAfterSec = nowSec;
                _resolveSec = nowSec + MathF.Max(1f, cast.DurationSec > 0f ? cast.DurationSec : 5f);
            }
            else
            {
                // Delay neurolink pull until Nael's Raven Dive / quote resolves (~10.5s into Fellruin).
                _activateAfterSec = nowSec + 10.5f;
                _resolveSec = nowSec + 18f;
            }
            if (caster.PosXZ.LengthSquared() > 1f)
            {
                _refNorthXZ = MechanicsMath.NormalizeOrDefault(caster.PosXZ, MechanicsMath.TrueNorthXZ);
                RunState.SetVector2("ucob_fellruin_ref_north", _refNorthXZ);
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidAethericProfusion)
                _active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active || world.NowSec > _resolveSec)
                return;

            // Do not pull party into neurolinks before quotes/Raven Dive finish unless Aetheric Profusion is imminent.
            if (world.NowSec < _activateAfterSec && RunState.GetInt64("ucob_nael_quote_pending") > 0L)
                return;
            if (world.NowSec < _activateAfterSec)
                return;

            Span<PersistedSpatialMarker> raw = _markerBuf;
            var count = RunState.GetSpatialsByTag(NeurolinkTag, raw);
            if (count < 3)
                return;

            var strategy = Module.ActiveStrategy;
            var rule = strategy.GetOption("fellruin.neurolink_rule", "cn_cw_ot_party_mt");
            var layout = strategy.GetOption("p1.neurolink_layout", "standard");
            var ccw = string.Equals(rule, "jp_ccw", StringComparison.OrdinalIgnoreCase)
                || string.Equals(layout, "mirrored", StringComparison.OrdinalIgnoreCase);

            Span<float> angles = stackalloc float[3];
            Span<int> order = stackalloc int[3] { 0, 1, 2 };
            for (var i = 0; i < 3; i++)
            {
                var ang = MechanicsMath.ClockwiseAngleAround(Vector2.Zero, _refNorthXZ, raw[i].PosXZ);
                angles[i] = ccw ? -ang : ang;
            }
            for (var i = 0; i < 2; i++)
            {
                for (var j = i + 1; j < 3; j++)
                {
                    if (angles[order[j]] < angles[order[i]])
                        (order[i], order[j]) = (order[j], order[i]);
                }
            }

            // [0]=ST, [1]=Party, [2]=MT
            var assigned = world.Player.PartyPosition switch
            {
                PartyPosition.ST => raw[order[0]].PosXZ,
                PartyPosition.MT => raw[order[2]].PosXZ,
                _ => raw[order[1]].PosXZ
            };

            sink.SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.PointAnchor,
                TargetXZ = assigned,
                RadiusYalms = 1.8f,
                TargetPartyMask = PartyBitMask.FromSlot(world.PlayerSlot),
                Weight = 9.0f,
                StartSec = world.NowSec,
                EndSec = _resolveSec,
                IsMandatory = true
            });
        }
    }

    // =========================================================================
    // 8. P3 Heavensfall Trio & Tenstrike Trio
    // =========================================================================
    private sealed class UcobP3HeavensfallTenstrikeComponent : EncounterComponent
    {
        private bool _heavensfallTrioActive;
        private float _heavensfallTrioEndSec;
        private bool _tenstrikeActive;
        private float _tenstrikeEndSec;
        private PartyBitMask _downForTheCountMask;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public UcobP3HeavensfallTenstrikeComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _heavensfallTrioActive = false;
            _tenstrikeActive = false;
            _downForTheCountMask = PartyBitMask.Empty;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidHeavensfallTrio);
            sink.RegisterOwnedActionId(AidTenstrikeTrio);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidHeavensfallTrio)
            {
                _heavensfallTrioActive = true;
                _heavensfallTrioEndSec = nowSec + 18f;
            }
            else if (cast.ActionId == AidTenstrikeTrio)
            {
                _tenstrikeActive = true;
                _tenstrikeEndSec = nowSec + 20f;
            }
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidDownForTheCount && actor.PartySlot >= 0 && actor.PartySlot < 8)
                _downForTheCountMask = _downForTheCountMask.With(actor.PartySlot);
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidDownForTheCount && actor.PartySlot >= 0 && actor.PartySlot < 8)
                _downForTheCountMask = _downForTheCountMask.Without(actor.PartySlot);
        }

        public override void Update(in EncounterWorldView world)
        {
            var now = world.NowSec;
            if (_heavensfallTrioActive && now > _heavensfallTrioEndSec) _heavensfallTrioActive = false;
            if (_tenstrikeActive && now > _tenstrikeEndSec) _tenstrikeActive = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var now = world.NowSec;
            if (_heavensfallTrioActive)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Mitigation,
                    ActionOrStatusId = AidHeavensfallTrio,
                    TargetPartyMask = PartyBitMask.All8,
                    TriggerAtSec = _heavensfallTrioEndSec,
                    Severity = 4,
                    HintCode = "ucob_heavensfall_trio"
                });
            }

            if (_tenstrikeActive || _downForTheCountMask.Bits != 0UL)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Mitigation,
                    ActionOrStatusId = SidDownForTheCount,
                    TargetPartyMask = _downForTheCountMask.Bits != 0UL ? _downForTheCountMask : PartyBitMask.All8,
                    TriggerAtSec = _tenstrikeEndSec > now ? _tenstrikeEndSec : now + 2f,
                    Severity = 4,
                    HintCode = "ucob_tenstrike_trio"
                });
            }
        }
    }

    // =========================================================================
    // 9. P3 Grand Octet
    // =========================================================================
    private sealed class UcobP3GrandOctetComponent : EncounterComponent
    {
        private bool _active;
        private float _endSec;
        private int _dragonCount;
        private readonly ulong[] _dragons = new ulong[6];

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public UcobP3GrandOctetComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _active = false;
            _endSec = 0f;
            _dragonCount = 0;
            Array.Clear(_dragons, 0, _dragons.Length);
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidGrandOctet);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidGrandOctet)
            {
                _active = true;
                _endSec = nowSec + 32f;
                _dragonCount = 0;
            }
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (_active && IsDragonOid(actor.DataId) && _dragonCount < _dragons.Length)
                _dragons[_dragonCount++] = actor.EntityId;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec > _endSec)
                _active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;

            sink.SubmitSprintWindow(new SprintWindowSpec
            {
                WindowId = AidGrandOctet,
                Priority = SprintPriority.ContingencySafety,
                StartSec = world.NowSec,
                EndSec = _endSec,
                MinDistanceYalms = 20f,
                ReasonCode = "ucob_grand_octet_sprint"
            });

            for (var i = 0; i < _dragonCount; i++)
            {
                if (world.TryFindActor(_dragons[i], out var d))
                {
                    sink.SubmitRadarMarker(new RadarMarkerSpec
                    {
                        Id = 0x733200u + (uint)i,
                        Kind = RadarMarkerKind.CircleRing,
                        PosXZ = d.PosXZ,
                        RadiusYalms = 2.0f,
                        Label = "DRK",
                        ExpiresAtSec = world.NowSec + 1.0f
                    });
                }
            }
        }
    }

    // =========================================================================
    // 10. P4 Adds (Twintania + Nael)
    // =========================================================================
    private sealed class UcobP4AddsComponent : EncounterComponent
    {
        private bool _megaflareActive;
        private float _megaflareEndSec;
        private bool _enrageActive;
        private float _enrageEndSec;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public UcobP4AddsComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _megaflareActive = false;
            _enrageActive = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidBahamutsFavorP4);
            sink.RegisterOwnedActionId(AidMegaflareRaidwide);
            sink.RegisterOwnedActionId(AidTwinFury);
            sink.RegisterOwnedActionId(AidWhiteFury);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var dur = cast.DurationSec > 0f ? cast.DurationSec : 5f;
            switch (cast.ActionId)
            {
                case AidMegaflareRaidwide:
                    _megaflareActive = true;
                    _megaflareEndSec = nowSec + dur;
                    break;
                case AidTwinFury:
                case AidWhiteFury:
                    _enrageActive = true;
                    _enrageEndSec = nowSec + dur;
                    break;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidMegaflareRaidwide)
                _megaflareActive = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            var now = world.NowSec;
            if (_megaflareActive && now > _megaflareEndSec) _megaflareActive = false;
            if (_enrageActive && now > _enrageEndSec) _enrageActive = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_megaflareActive)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Raidwide,
                    ActionOrStatusId = AidMegaflareRaidwide,
                    TargetPartyMask = PartyBitMask.All8,
                    TriggerAtSec = _megaflareEndSec,
                    Severity = 4,
                    HintCode = "ucob_p4_megaflare"
                });
            }

            if (_enrageActive)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Raidwide,
                    ActionOrStatusId = AidTwinFury,
                    TargetPartyMask = PartyBitMask.All8,
                    TriggerAtSec = _enrageEndSec,
                    Severity = 5,
                    HintCode = "ucob_p4_enrage"
                });
            }
        }
    }

    // =========================================================================
    // 11. P5 Golden Bahamut: Teraflare, Rebirth, MornAfah, AkhMorn, Exaflare, Enrage
    // =========================================================================
    private sealed class UcobP5GoldenComponent : EncounterComponent
    {
        private struct ExaflareLine
        {
            public bool Active;
            public Vector2 NextXZ;
            public Vector2 StepXZ;
            public float NextSec;
            public float IntervalSec;
            public int Remaining;
        }

        private readonly ExaflareLine[] _lines = new ExaflareLine[8];
        private bool _teraflareActive;
        private float _teraflareEndSec;
        private bool _rebirthActive;
        private float _rebirthEndSec;
        private bool _mornAfahActive;
        private ulong _mornAfahTargetId;
        private float _mornAfahEndSec;
        private bool _akhMornActive;
        private ulong _akhMornTargetId;
        private float _akhMornEndSec;
        private int _akhMornHits;
        private bool _enrageActive;
        private float _enrageEndSec;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public UcobP5GoldenComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_lines, 0, _lines.Length);
            _teraflareActive = false;
            _rebirthActive = false;
            _mornAfahActive = false;
            _akhMornActive = false;
            _akhMornHits = 0;
            _enrageActive = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidTeraflare);
            sink.RegisterOwnedActionId(AidFlamesOfRebirth);
            sink.RegisterOwnedActionId(AidBecomeGolden);
            sink.RegisterOwnedActionId(AidMornAfah);
            sink.RegisterOwnedActionId(AidAkhMorn);
            sink.RegisterOwnedActionId(AidAkhMornAoe);
            sink.RegisterOwnedActionId(AidExaflare);
            sink.RegisterOwnedActionId(AidExaflareFirst);
            sink.RegisterOwnedActionId(AidExaflareRest);
            sink.RegisterOwnedActionId(AidEnrage);
            sink.RegisterOwnedActionId(AidEnrageAoe);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var dur = cast.DurationSec > 0f ? cast.DurationSec : 4f;
            switch (cast.ActionId)
            {
                case AidMornAfah:
                    _mornAfahActive = true;
                    _mornAfahTargetId = cast.TargetEntityId;
                    _mornAfahEndSec = nowSec + dur;
                    break;
                case AidAkhMorn:
                    _akhMornActive = true;
                    _akhMornTargetId = cast.TargetEntityId;
                    _akhMornEndSec = nowSec + dur;
                    _akhMornHits = 0;
                    break;
                case AidExaflareFirst:
                    for (var i = 0; i < _lines.Length; i++)
                    {
                        if (!_lines[i].Active)
                        {
                            _lines[i] = new ExaflareLine
                            {
                                Active = true,
                                NextXZ = caster.PosXZ,
                                StepXZ = MechanicsMath.DirectionFromFacing(cast.RotationRad) * 8.0f,
                                NextSec = nowSec + dur,
                                IntervalSec = 1.5f,
                                Remaining = 6
                            };
                            break;
                        }
                    }
                    break;
                case AidEnrage:
                    _enrageActive = true;
                    _enrageEndSec = nowSec + dur;
                    break;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidTeraflare:
                    _teraflareActive = true;
                    _teraflareEndSec = nowSec + 4.0f;
                    break;
                case AidFlamesOfRebirth:
                    _teraflareActive = false;
                    _rebirthActive = true;
                    _rebirthEndSec = nowSec + 3.0f;
                    break;
                case AidMornAfah:
                    _mornAfahActive = false;
                    break;
                case AidAkhMorn:
                case AidAkhMornAoe:
                    _akhMornHits++;
                    _akhMornEndSec = nowSec + 1.0f;
                    if (_akhMornHits >= 5)
                        _akhMornActive = false;
                    break;
                case AidExaflareFirst:
                case AidExaflareRest:
                    for (var i = 0; i < _lines.Length; i++)
                    {
                        if (_lines[i].Active && Vector2.DistanceSquared(_lines[i].NextXZ, caster.PosXZ) < 4f)
                        {
                            _lines[i].NextXZ += _lines[i].StepXZ;
                            _lines[i].NextSec = nowSec + _lines[i].IntervalSec;
                            _lines[i].Remaining--;
                            if (_lines[i].Remaining <= 0)
                                _lines[i].Active = false;
                            break;
                        }
                    }
                    break;
                case AidEnrageAoe:
                    _enrageEndSec = nowSec + 1.5f;
                    break;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            var now = world.NowSec;
            if (_teraflareActive && now > _teraflareEndSec) _teraflareActive = false;
            if (_rebirthActive && now > _rebirthEndSec) _rebirthActive = false;
            if (_mornAfahActive && now > _mornAfahEndSec) _mornAfahActive = false;
            if (_akhMornActive && now > _akhMornEndSec + 1.5f) _akhMornActive = false;
            if (_enrageActive && now > _enrageEndSec + 2.0f) _enrageActive = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var now = world.NowSec;

            if (_teraflareActive)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Raidwide,
                    ActionOrStatusId = AidTeraflare,
                    TargetPartyMask = PartyBitMask.All8,
                    TriggerAtSec = _teraflareEndSec,
                    Severity = 5,
                    HintCode = "ucob_teraflare"
                });
            }

            if (_rebirthActive)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.HealCheck,
                    ActionOrStatusId = AidFlamesOfRebirth,
                    TargetPartyMask = PartyBitMask.All8,
                    TriggerAtSec = _rebirthEndSec,
                    Severity = 3,
                    HintCode = "ucob_flames_of_rebirth"
                });
            }

            if (_mornAfahActive && world.TryFindActor(_mornAfahTargetId, out var maTarget))
            {
                if (maTarget.EntityId == world.Player.EntityId)
                {
                    Span<ulong> excluded = stackalloc ulong[1];
                    excluded[0] = maTarget.EntityId;
                    if (StackGatherHelper.TryResolveSelfGatherTarget(
                            in world, 4.0f, PartyBitMask.Empty, excluded, out var gatherCenter, out var gatherRadius))
                    {
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.StackOnAlly,
                            TargetXZ = gatherCenter,
                            RadiusYalms = gatherRadius,
                            TargetEntityId = 0UL,
                            TargetPartyMask = PartyBitMask.All8,
                            Weight = 6.0f,
                            StartSec = now,
                            EndSec = _mornAfahEndSec,
                            IsMandatory = true
                        });
                    }
                }
                else
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.StackOnAlly,
                        TargetXZ = maTarget.PosXZ,
                        RadiusYalms = 3.2f,
                        TargetEntityId = maTarget.EntityId,
                        IsPartyStack = true,
                        TargetPartyMask = PartyBitMask.All8,
                        Weight = 6.0f,
                        StartSec = now,
                        EndSec = _mornAfahEndSec,
                        IsMandatory = true
                    });
                }
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Mitigation,
                    ActionOrStatusId = AidMornAfah,
                    TargetPartyMask = PartyBitMask.All8,
                    TriggerAtSec = _mornAfahEndSec,
                    Severity = 5,
                    HintCode = "ucob_morn_afah"
                });
            }

            if (_akhMornActive && world.TryFindActor(_akhMornTargetId, out var amTarget))
            {
                var tankMask = PartyBitMask.Empty;
                for (var i = 0; i < world.Party.Length; i++)
                {
                    ref readonly var m = ref world.Party[i];
                    var s = m.PartySlot >= 0 ? m.PartySlot : i;
                    if ((uint)s < 8u && m.Role == JobRole.Tank)
                        tankMask = tankMask.With(s);
                }
                var nonTankMask = PartyBitMask.All8 & ~tankMask;

                if (world.Player.Role != JobRole.Tank)
                {
                    sink.SubmitHazard(HazardSpec.Circle(amTarget.PosXZ, 4.0f, now, _akhMornEndSec,
                        certainty: HazardCertainty.AllyOwnedDynamic, ownerEntityId: amTarget.EntityId,
                        id: AidAkhMorn, dangerWeight: 6f, targetPartyMask: nonTankMask, actionId: AidAkhMorn));
                }
                else if (amTarget.EntityId != world.Player.EntityId)
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.StackOnAlly,
                        TargetXZ = amTarget.PosXZ,
                        RadiusYalms = 3.2f,
                        TargetEntityId = amTarget.EntityId,
                        TargetPartyMask = tankMask,
                        Weight = 6.0f,
                        StartSec = now,
                        EndSec = _akhMornEndSec,
                        IsMandatory = true
                    });
                }
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.TankBuster,
                    ActionOrStatusId = AidAkhMorn,
                    TargetPartyMask = PartyBitMask.All8,
                    TriggerAtSec = _akhMornEndSec,
                    Severity = 5,
                    HintCode = "ucob_akh_morn"
                });
            }

            // Exaflare current + 2 future steps lookahead
            for (var i = 0; i < _lines.Length; i++)
            {
                if (!_lines[i].Active)
                    continue;

                var line = _lines[i];
                sink.SubmitHazard(HazardSpec.Circle(line.NextXZ, 6.0f, now, MathF.Max(now + 0.1f, line.NextSec),
                    id: AidExaflareFirst + (uint)i, dangerWeight: 8f, isTrailingWave: true, actionId: AidExaflareFirst));

                var maxLook = Math.Min(2, line.Remaining - 1);
                for (var step = 1; step <= maxLook; step++)
                {
                    var futPos = line.NextXZ + (line.StepXZ * step);
                    var futEnd = line.NextSec + (line.IntervalSec * step);
                    sink.SubmitFutureHazard(HazardSpec.Circle(futPos, 6.0f,
                        MathF.Max(now, futEnd - 1.5f), futEnd,
                        certainty: HazardCertainty.DeterministicStatic,
                        id: AidExaflareRest + (uint)(i * 2 + step), dangerWeight: 6f, isTrailingWave: true, actionId: AidExaflareRest));
                }
            }

            if (_enrageActive)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Raidwide,
                    ActionOrStatusId = AidEnrage,
                    TargetPartyMask = PartyBitMask.All8,
                    TriggerAtSec = _enrageEndSec,
                    Severity = 5,
                    HintCode = "ucob_p5_enrage"
                });
            }
        }
    }
}

/// <summary>Stateless ECS rule transformer enforcing UCOB arena boundary invariants.</summary>
public sealed class UcobArenaRuleTransformer : IDutyRuleTransformer
{
    public void Transform(ReadOnlySpan<MechEvent> events, MechWorld world, DutyEcsBlueprint blueprint)
    {
        if (blueprint.BaseArena.Shape == ArenaShape.Unbounded)
            return;

        if (world.EffectiveArenaBounds.Shape == ArenaShape.Unbounded)
            ArenaCompositionSystem.Run(world, blueprint);
    }
}
