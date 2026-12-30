using System;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Ex71;

/// <summary>
/// Queen Eternal (Extreme) / Ex3QueenEternal (ex71, Territory 1243, CFC 1017).
/// Self-contained zero-allocation encounter script covering P1 and P2 mechanics,
/// dynamic arena splits, bridges, wild charges, exaflares, LoS boulders, and kinematics.
/// </summary>
public sealed class Ex71EncounterScript : EcsEncounterModule
{
    public const string Key = "ex71";
    public const uint MapTerritoryId = 1243u;
    public static readonly Vector2 ArenaCenterXZ = new(100f, 100f);
    public const float ArenaHalfExtent = 20f;
    private const float DegToRad = MathF.PI / 180f;
    private const float SnapshotWindowSec = 0.35f;

    internal float LegitimateForceFirstEndSec;
    internal bool LegitimateForceFirstRight;
    internal bool IsEarthPhase;
    internal byte DestroyedIceBridgeMask = 0x0F;

    // -------------------------------------------------------------------------
    // Object IDs (Ex3QueenEternalEnums.cs)
    // -------------------------------------------------------------------------
    public const uint OidBossP1 = 0x4677u;
    public const uint OidBossP2 = 0x4678u;
    public const uint OidCoronationHelper = 0x467Bu;
    public const uint OidTwister = 0x467Cu; // 18044
    public const uint OidVirtualBoulder = 0x467Du;
    public const uint OidGravityOrb = 0x467Eu;
    public const uint OidIcePillar1 = 0x467Fu;
    public const uint OidIcePillar2 = 0x4680u;
    public const uint OidGravityRayHelper = 0x4709u;

    // -------------------------------------------------------------------------
    // Action IDs (Ex3QueenEternalEnums.cs)
    // -------------------------------------------------------------------------
    public const uint AidProsecutionOfWar = 40970u;
    public const uint AidProsecutionOfWarAoe = 40971u;
    public const uint AidAethertithe = 40972u;
    public const uint AidAethertitheBleed = 40973u;
    public const uint AidAethertitheAoeR = 40974u;
    public const uint AidAethertitheAoeC = 40975u;
    public const uint AidAethertitheAoeL = 40976u;
    public const uint AidRetribute = 40977u;
    public const uint AidRetributeAoe = 40978u;
    public const uint AidCoronation = 40979u;
    public const uint AidRuthlessRegalia = 40980u;
    public const uint AidAtomicRay = 40981u;
    public const uint AidAtomicRayAoe = 40982u;
    public const uint AidDivideAndConquer = 40983u;
    public const uint AidDivideAndConquerBait = 40984u;
    public const uint AidDivideAndConquerAoe = 30505u;
    public const uint AidVirtualShiftWind = 40985u;
    public const uint AidVirtualShiftEarth = 40986u;
    public const uint AidVirtualShiftIce = 40987u;
    public const uint AidWorldShatterP1 = 40988u;
    public const uint AidLegitimateForceFirstR = 40990u;
    public const uint AidLegitimateForceFirstL = 40992u;
    public const uint AidLegitimateForceSecondR = 40993u;
    public const uint AidLegitimateForceSecondL = 40994u;
    public const uint AidLawsOfWind = 40995u;
    public const uint AidWindOfChange = 40996u;
    public const uint AidAeroquell = 40997u;
    public const uint AidTwister = 40999u;
    public const uint AidLawsOfEarth = 41000u;
    public const uint AidLawsOfEarthBurst = 41001u;
    public const uint AidLawsOfEarthBigBurst = 41002u;
    public const uint AidGravitationalEmpire = 41003u;
    public const uint AidGravityPillar = 41004u;
    public const uint AidGravityRay = 41005u;
    public const uint AidMeteorImpact = 41006u;
    public const uint AidMeteorImpactPlatform = 41007u;
    public const uint AidMeteorImpactFall = 41008u;
    public const uint AidLawsOfEarthBigBurst2 = 41009u;
    public const uint AidWeightyBlowDestroy = 41010u;
    public const uint AidWeightyBlow = 41011u;
    public const uint AidWeightyBlowAoe = 41012u;
    public const uint AidLawsOfIce = 41013u;
    public const uint AidLawsOfIceAoe = 41014u;
    public const uint AidRushFirst = 41015u;
    public const uint AidRushSecond = 41016u;
    public const uint AidRushFirstAoe = 41017u;
    public const uint AidRushSecondAoe = 41018u;
    public const uint AidRushFirstFail = 41019u;
    public const uint AidRushSecondFail = 41020u;
    public const uint AidShatter = 41021u;
    public const uint AidIceDart = 41023u;
    public const uint AidRaisedTribute = 41024u;
    public const uint AidAbsoluteAuthorityPuddles = 41025u;
    public const uint AidAbsoluteAuthorityVisual1 = 41026u;
    public const uint AidAbsoluteAuthorityPuddlesAoe = 41027u;
    public const uint AidAbsoluteAuthorityVisual2 = 41028u;
    public const uint AidAbsoluteAuthorityKnockback = 41029u;
    public const uint AidAbsoluteAuthorityExpansion = 41030u;
    public const uint AidAbsoluteAuthorityBoot = 41031u;
    public const uint AidAbsoluteAuthorityHeel = 41032u;
    public const uint AidAbsoluteAuthorityHeelFail = 41033u;
    public const uint AidAuthorityEternal = 41034u;
    public const uint AidAuthorityEternalP2 = 41035u;
    public const uint AidRoyalDomain = 41038u;
    public const uint AidRadicalShift = 41039u;
    public const uint AidRadicalShiftAoe = 41040u;
    public const uint AidWorldShatterP2 = 30354u;
    public const uint AidDimensionalDistortion = 41042u;
    public const uint AidDimensionalDistortionFirst = 41043u;
    public const uint AidDimensionalDistortionRest = 41044u;
    public const uint AidTyrannysGrasp = 41045u;
    public const uint AidTyrannysGraspAoe = 41046u;
    public const uint AidTyrannysGraspTower1 = 41047u;
    public const uint AidTyrannysGraspTower2 = 30418u;
    public const uint AidDyingMemory = 41049u;
    public const uint AidDyingMemoryLast = 20042u;
    public const uint AidRoyalBanishment = 41050u;
    public const uint AidRoyalBanishmentAoe = 41051u;
    public const uint AidRoyalBanishmentLast = 41052u;
    public const uint AidPreservation = 41053u;

    // -------------------------------------------------------------------------
    // Status IDs (Ex3QueenEternalEnums.cs)
    // -------------------------------------------------------------------------
    public const uint SidEastWindOfChange = 4189u;
    public const uint SidWestWindOfChange = 4190u;
    public const uint SidMissingLink = 3587u;
    public const uint SidGravitationalAnomaly = 3770u;
    public const uint SidAuthoritysExpansion = 4186u;
    public const uint SidAuthoritysBoot = 4187u;
    public const uint SidAuthoritysHeel = 4188u;
    public const uint SidFreezingUp = 2540u;
    public const uint SidDeepFreeze = 3519u;

    // -------------------------------------------------------------------------
    // Icon IDs (Ex3QueenEternalEnums.cs)
    // -------------------------------------------------------------------------
    public const uint IconAeroquell = 93u;
    public const uint IconMissingLink = 326u;
    public const uint IconProsecutionOfWar = 218u;
    public const uint IconDivideAndConquer = 521u;
    public const uint IconGravityRay = 219u;
    public const uint IconGravityPillar = 372u;
    public const uint IconMeteorImpact = 559u;
    public const uint IconCoronation = 1u;
    public const uint IconAtomicRay = 555u;
    public const uint IconAuthoritysExpansion = 87u;
    public const uint IconAuthoritysBoot = 161u;
    public const uint IconAuthoritysHeel = 55u;
    public const uint IconLawsOfIce = 554u;
    public const uint IconRaisedTribute = 524u;
    public const uint IconRadicalShift = 556u;
    public const uint IconRoyalBanishmentFirst = 572u;
    public const uint IconRoyalBanishmentLast = 527u;

    // -------------------------------------------------------------------------
    // Tether IDs (Ex3QueenEternalEnums.cs)
    // -------------------------------------------------------------------------
    public const uint TetherMissingLink = 163u;
    public const uint TetherGravityRay = 17u;
    public const uint TetherCoronationR = 270u;
    public const uint TetherCoronationL = 271u;
    public const uint TetherRushShort = 57u;
    public const uint TetherRushLong = 1u;
    public const uint TetherIceDart = 89u;

    public const uint DirectorArenaUpdateId = 0x8000000Du;

    public static readonly Vector2 EarthMidpoint = new(100f, 94f);
    public static readonly Vector2 EarthCenterOffset = new(8f, 0f);
    public static readonly Vector2 EarthHalfExtent = new(4f, 8f);

    internal const ushort ModIdWindArena = 10;
    internal const short ModPrioWindArena = 20;
    internal const ushort ModIdEarthArena = 20;
    internal const short ModPrioEarthArena = 25;
    internal const ushort ModIdIceArena = 30;
    internal const short ModPrioIceArena = 30;
    internal const ushort ModIdP2Arena = 40;
    internal const short ModPrioP2Arena = 40;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public Ex71EncounterScript()
        : base(ArenaBoundsSpec.Rect(ArenaCenterXZ, ArenaHalfExtent, ArenaHalfExtent))
    {
        RegisterComponents();
    }

    public override void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(ArenaBoundsSpec.Rect(ArenaCenterXZ, ArenaHalfExtent, ArenaHalfExtent));
        b.SimpleAoe(AidAbsoluteAuthorityPuddlesAoe, HazardShape.Circle, 8f, 0f, 0f, origin: AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 4.0f);
        b.SimpleAoe(AidTyrannysGraspAoe, HazardShape.Rect, 20f, 20f, 0f, origin: AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.0f);
        b.StayMoveStatus(SidFreezingUp, StatusFactPolarity.Freezing);

        b.CombatHint(CombatHintKind.TankSwap, actionId: AidProsecutionOfWar, severity: 5, hintCode: "tank_swap");
        b.CombatHint(CombatHintKind.TankBuster, actionId: AidProsecutionOfWarAoe, severity: 4, hintCode: "tb_second");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidRoyalDomain, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidVirtualShiftWind, severity: 3, hintCode: "shift_wind");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidVirtualShiftEarth, severity: 3, hintCode: "shift_earth");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidVirtualShiftIce, severity: 3, hintCode: "shift_ice");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidWorldShatterP1, severity: 3, hintCode: "world_shatter");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidWorldShatterP2, severity: 3, hintCode: "world_shatter");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidRadicalShift, severity: 3, hintCode: "radical_shift");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidAuthorityEternal, severity: 5, hintCode: "enrage");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidAuthorityEternalP2, severity: 4, hintCode: "authority_eternal");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidDyingMemory, severity: 3, hintCode: "dying_memory");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidPreservation, severity: 5, hintCode: "enrage");
    }

    internal void SetArenaModifierSynced(ushort modifierId, short priority, ArenaModifierOp op, in ArenaBoundsSpec bounds, float requiredPlayerYBelow = float.NaN)
    {
        SetArenaModifier(modifierId, priority, op, in bounds, requiredPlayerYBelow);
        TriggerRuleSystem.UpsertArenaModifier(MechWorld, modifierId, priority, op, in bounds, requiredPlayerYBelow);
        MechWorld.FlushDestroyQueue();
        ArenaCompositionSystem.Run(MechWorld, Blueprint);
        CurrentBounds = MechWorld.EffectiveArenaBounds;
    }

    internal void ClearArenaModifierSynced(ushort modifierId)
    {
        ClearArenaModifier(modifierId);
        var idx = MechWorld.ArenaModifiers.FindByModifierId(modifierId);
        if (idx >= 0)
        {
            MechWorld.MarkDestroyBySlot(MechWorld.ArenaModifiers.DenseToSlot[idx]);
            MechWorld.FlushDestroyQueue();
        }
        ArenaCompositionSystem.Run(MechWorld, Blueprint);
        CurrentBounds = MechWorld.EffectiveArenaBounds;
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new ArenaAndRadicalShiftComponent(this));
        ActivatePersistentComponent(new AethertitheRetributeComponent(this));
        ActivatePersistentComponent(new DivideAndConquerComponent(this));
        ActivatePersistentComponent(new LegitimateForceComponent(this));
        ActivatePersistentComponent(new CoronationComponent(this));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, AidAtomicRayAoe, 16f, suppressHeadmarkerId: IconAtomicRay));
        ActivatePersistentComponent(new AbsoluteAuthorityComponent(this));
        ActivatePersistentComponent(new KnockbackComponent(this, AidAbsoluteAuthorityKnockback, 30f, isRadial: false, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new StackWithCastComponent(this, AidAeroquell, 5f, isDonutStack: false, donutInnerRadiusYalms: 0f, suppressHeadmarkerId: IconAeroquell));
        ActivatePersistentComponent(new TwisterVoidzoneComponent(this));
        ActivatePersistentComponent(new TetherComponent(this, TetherMissingLink, TetherMechanicKind.Chains, distanceYalms: 25f));
        ActivatePersistentComponent(new WindOfChangeComponent(this));
        ActivatePersistentComponent(new VirtualShiftEarthComponent(this));
        ActivatePersistentComponent(new IceMechanicsComponent(this));
        ActivatePersistentComponent(new RadicalShiftSpreadComponent(this));
        ActivatePersistentComponent(new DimensionalDistortionComponent(this));
        ActivatePersistentComponent(new P2MechanicsComponent(this));
    }

    private sealed class TwisterVoidzoneComponent : EncounterComponent
    {
        private const int MaxCachedTwisters = 8;
        private const float PulseLingerSec = 2.0f;

        private struct CachedTwister
        {
            public ulong EntityId;
            public Vector2 PosXZ;
            public float ExpireSec;
        }

        private readonly CachedTwister[] _cached = new CachedTwister[MaxCachedTwisters];
        private int _cachedCount;

        public TwisterVoidzoneComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _cachedCount = 0;
            Array.Clear(_cached, 0, MaxCachedTwisters);
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidTwister);
        }

        public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId != OidTwister)
                return;
            for (var i = _cachedCount - 1; i >= 0; i--)
            {
                if (_cached[i].EntityId == actor.EntityId)
                {
                    RemoveCachedAt(i);
                    break;
                }
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidWorldShatterP1)
            {
                _cachedCount = 0;
                return;
            }
            if (cast.ActionId != AidTwister)
                return;
            var pos = caster.PosXZ;
            if (pos.LengthSquared() <= 4f)
                return;
            for (var i = 0; i < _cachedCount; i++)
            {
                if (_cached[i].EntityId == caster.EntityId)
                {
                    _cached[i].PosXZ = pos;
                    _cached[i].ExpireSec = nowSec + PulseLingerSec;
                    return;
                }
            }
            if (_cachedCount < MaxCachedTwisters)
            {
                _cached[_cachedCount++] = new CachedTwister
                {
                    EntityId = caster.EntityId,
                    PosXZ = pos,
                    ExpireSec = nowSec + PulseLingerSec
                };
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _cachedCount - 1; i >= 0; i--)
            {
                if (world.NowSec > _cached[i].ExpireSec)
                    RemoveCachedAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var maxHalfX = (world.Arena.HalfWidthOrRadius > 0f ? world.Arena.HalfWidthOrRadius : ArenaHalfExtent) + 5f;
            var maxHalfZ = (world.Arena.HalfLength > 0f ? world.Arena.HalfLength : maxHalfX) + 5f;
            Span<ulong> emittedIds = stackalloc ulong[16];
            var emittedCount = 0;

            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var a = ref world.Actors[i];
                if (a.DataId != OidTwister || a.IsDead || a.RenderFlags != 0u || a.EventState == 7 || a.EventState == 4)
                    continue;
                var pos = a.PosXZ;
                if (pos.LengthSquared() <= 4f && world.Arena.CenterXZ.LengthSquared() > 25f)
                    continue;
                if (world.Arena.Shape != ArenaShape.Unbounded &&
                    (MathF.Abs(pos.X - world.Arena.CenterXZ.X) > maxHalfX || MathF.Abs(pos.Y - world.Arena.CenterXZ.Y) > maxHalfZ))
                    continue;
                var id = OidTwister ^ unchecked((uint)a.EntityId) ^ unchecked((uint)(a.EntityId >> 32));
                sink.SubmitHazard(HazardSpec.Circle(
                    pos,
                    5f,
                    world.NowSec,
                    world.NowSec + 1.0f,
                    id: id,
                    dangerWeight: 5.5f,
                    actionId: AidTwister));
                if (emittedCount < emittedIds.Length)
                    emittedIds[emittedCount++] = a.EntityId;
            }

            // Fallback: pulsing 18044 actors may be omitted from actor snapshots; keep pulsed positions active.
            for (var i = 0; i < _cachedCount; i++)
            {
                ref readonly var c = ref _cached[i];
                if (world.NowSec > c.ExpireSec)
                    continue;
                var alreadyEmitted = false;
                for (var j = 0; j < emittedCount; j++)
                {
                    if (emittedIds[j] == c.EntityId)
                    {
                        alreadyEmitted = true;
                        break;
                    }
                }
                if (alreadyEmitted)
                    continue;
                var pos = c.PosXZ;
                if (world.Arena.Shape != ArenaShape.Unbounded &&
                    (MathF.Abs(pos.X - world.Arena.CenterXZ.X) > maxHalfX || MathF.Abs(pos.Y - world.Arena.CenterXZ.Y) > maxHalfZ))
                    continue;
                var id = OidTwister ^ unchecked((uint)c.EntityId) ^ unchecked((uint)(c.EntityId >> 32));
                sink.SubmitHazard(HazardSpec.Circle(
                    pos,
                    5f,
                    world.NowSec,
                    c.ExpireSec,
                    id: id,
                    dangerWeight: 5.5f,
                    actionId: AidTwister));
            }
        }

        private void RemoveCachedAt(int idx)
        {
            for (var j = idx; j < _cachedCount - 1; j++)
                _cached[j] = _cached[j + 1];
            _cached[--_cachedCount] = default;
        }
    }

    internal bool IsGroup1West() =>
        !string.Equals(ActiveStrategy.GetOption("groups.sides", "g1_west"), "g1_east", StringComparison.OrdinalIgnoreCase);

    internal static bool IsPartyActor(in EncounterActor a) =>
        !a.IsHostile && a.DataId == 0u && (a.IsLocalPlayer || a.PartyPosition != PartyPosition.None || (uint)a.PartySlot < 8u);

    internal static bool IsGroup1Position(PartyPosition pos) =>
        pos is PartyPosition.MT or PartyPosition.H1 or PartyPosition.D1 or PartyPosition.D3;

    internal static bool IsGroup2Position(PartyPosition pos) =>
        pos is PartyPosition.ST or PartyPosition.H2 or PartyPosition.D2 or PartyPosition.D4;

    internal static bool IsOnEarthPlatform(Vector2 pos)
    {
        var ox = MathF.Abs(pos.X - EarthMidpoint.X) - EarthCenterOffset.X;
        return MathF.Abs(ox) <= EarthHalfExtent.X && pos.Y >= 86f && pos.Y <= 103f;
    }

    // -------------------------------------------------------------------------
    // Dynamic Arena Changes + VirtualShiftIce Bridges + RadicalShift Preview
    // -------------------------------------------------------------------------
    private sealed class ArenaAndRadicalShiftComponent : EncounterComponent
    {
        private const byte PlatformNone = 0;
        private const byte PlatformWind = 1;
        private const byte PlatformEarth = 2;
        private const byte PlatformIce = 3;

        private const byte RotNone = 0;
        private const byte RotLeft = 1;
        private const byte RotRight = 2;

        private bool _firstEarthArena = true;
        private bool _enrageCastStarted;
        private byte _leftPlatform;
        private byte _rightPlatform;
        private byte _nextRotation;
        private byte _previewPlatform;
        private float _previewEndSec;
        private byte _destroyedBridgeMask; // bits 0..3 => 0x04..0x07
        private byte _unsafeBridgeMask;
        private float _unsafeBridgeEndSec;
        private bool _inIceArena;

        private static readonly Vector2[] BridgeCenters =
        [
            new(95f, 96f),
            new(95f, 104f),
            new(105f, 96f),
            new(105f, 104f),
        ];

        private readonly Ex71EncounterScript _script;

        public ArenaAndRadicalShiftComponent(Ex71EncounterScript module) : base(module)
        {
            _script = module;
        }

        private void ClearAllArenaModifiers()
        {
            _script.ClearArenaModifierSynced(ModIdP2Arena);
            _script.ClearArenaModifierSynced(ModIdIceArena);
            _script.ClearArenaModifierSynced(ModIdEarthArena);
            _script.ClearArenaModifierSynced(ModIdWindArena);
        }

        public override void Reset()
        {
            _firstEarthArena = true;
            _enrageCastStarted = false;
            _leftPlatform = PlatformNone;
            _rightPlatform = PlatformNone;
            _nextRotation = RotNone;
            _previewPlatform = PlatformNone;
            _previewEndSec = 0f;
            _destroyedBridgeMask = 0x0F;
            _script.DestroyedIceBridgeMask = 0x0F;
            _unsafeBridgeMask = 0;
            _unsafeBridgeEndSec = 0f;
            _inIceArena = false;
            _script.IsEarthPhase = false;
            ClearAllArenaModifiers();
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidProsecutionOfWar);
            sink.RegisterOwnedActionId(AidProsecutionOfWarAoe);
            sink.RegisterOwnedActionId(AidAtomicRay);
            sink.RegisterOwnedActionId(AidRadicalShift);
            sink.RegisterOwnedHeadmarkerId(IconProsecutionOfWar);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidAuthorityEternal)
                _enrageCastStarted = true;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidRadicalShift)
            {
                _leftPlatform = PlatformNone;
                _rightPlatform = PlatformNone;
                _nextRotation = RotNone;
                _previewPlatform = PlatformNone;
                _previewEndSec = 0f;
            }
            else if (cast.ActionId == AidAuthorityEternal && _enrageCastStarted)
            {
                _enrageCastStarted = false;
                ClearAllArenaModifiers();
                _inIceArena = false;
            }
        }

        public override void OnDirectorUpdate(in DirectorUpdateEvent directorUpdate)
        {
            if (directorUpdate.UpdateId != DirectorArenaUpdateId || directorUpdate.Param1 > 0x08u)
                return;

            switch (directorUpdate.Param1)
            {
                case 0x01u:
                    _inIceArena = false;
                    _script.IsEarthPhase = false;
                    ClearAllArenaModifiers();
                    break;
                case 0x02u:
                    _inIceArena = false;
                    _script.IsEarthPhase = false;
                    ClearRadicalPreview();
                    ClearAllArenaModifiers();
                    var windBounds = BuildWindArena();
                    _script.SetArenaModifierSynced(ModIdWindArena, ModPrioWindArena, ArenaModifierOp.ReplaceOuter, in windBounds);
                    break;
                case 0x04u:
                    _inIceArena = false;
                    _script.IsEarthPhase = true;
                    ClearRadicalPreview();
                    ClearAllArenaModifiers();
                    ArenaBoundsSpec earthBounds;
                    if (_firstEarthArena)
                    {
                        _firstEarthArena = false;
                        earthBounds = ArenaBoundsSpec.Rect(ArenaCenterXZ, 21f, 21f);
                    }
                    else
                    {
                        earthBounds = BuildEarthSplitArena();
                    }
                    _script.SetArenaModifierSynced(ModIdEarthArena, ModPrioEarthArena, ArenaModifierOp.ReplaceOuter, in earthBounds);
                    break;
                case 0x08u:
                    _inIceArena = true;
                    _script.IsEarthPhase = false;
                    ClearRadicalPreview();
                    ClearAllArenaModifiers();
                    var iceBounds = BuildIceArena(_destroyedBridgeMask);
                    _script.SetArenaModifierSynced(ModIdIceArena, ModPrioIceArena, ArenaModifierOp.ReplaceOuter, in iceBounds);
                    break;
            }
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            var idx = mapEffect.Index;
            var state = mapEffect.State;

            if (idx == 0x08)
            {
                if (state == 0x01000080u)
                {
                    _inIceArena = false;
                    _script.IsEarthPhase = false;
                    ClearAllArenaModifiers();
                    var p2Bounds = ArenaBoundsSpec.Rect(new Vector2(100f, 110f), 20f, 10f);
                    _script.SetArenaModifierSynced(ModIdP2Arena, ModPrioP2Arena, ArenaModifierOp.ReplaceOuter, in p2Bounds);
                }
                else if (state == 0x02000001u)
                {
                    _inIceArena = false;
                    _script.IsEarthPhase = false;
                    ClearAllArenaModifiers();
                }
                return;
            }

            if (idx is >= 0x04 and <= 0x07)
            {
                var bit = (byte)(1 << (idx - 0x04));
                switch (state)
                {
                    case 0x00020001u:
                        _destroyedBridgeMask = (byte)(_destroyedBridgeMask & ~bit);
                        _script.DestroyedIceBridgeMask = _destroyedBridgeMask;
                        if (_inIceArena)
                        {
                            var iceBounds = BuildIceArena(_destroyedBridgeMask);
                            _script.SetArenaModifierSynced(ModIdIceArena, ModPrioIceArena, ArenaModifierOp.ReplaceOuter, in iceBounds);
                        }
                        break;
                    case 0x00200010u:
                        _unsafeBridgeMask = (byte)(_unsafeBridgeMask | bit);
                        _unsafeBridgeEndSec = mapEffect.ObservedAtSec + 6f;
                        break;
                    case 0x00400001u:
                    case 0x00080004u:
                        _unsafeBridgeMask = (byte)(_unsafeBridgeMask & ~bit);
                        break;
                    case 0x00800004u:
                        _unsafeBridgeMask = (byte)(_unsafeBridgeMask & ~bit);
                        _destroyedBridgeMask = (byte)(_destroyedBridgeMask | bit);
                        _script.DestroyedIceBridgeMask = _destroyedBridgeMask;
                        if (_inIceArena)
                        {
                            var iceBounds = BuildIceArena(_destroyedBridgeMask);
                            _script.SetArenaModifierSynced(ModIdIceArena, ModPrioIceArena, ArenaModifierOp.ReplaceOuter, in iceBounds);
                        }
                        break;
                }
                return;
            }

            if (idx == 0x0C)
            {
                var rot = state switch
                {
                    0x01000080u => RotLeft,
                    0x08000400u => RotRight,
                    _ => RotNone
                };
                if (rot != RotNone)
                {
                    _nextRotation = rot;
                    UpdateRadicalPreview(mapEffect.ObservedAtSec);
                }
                return;
            }

            if (state is 0x00020001u or 0x00200010u)
            {
                var plat = idx switch
                {
                    0x09 => PlatformWind,
                    0x0A => PlatformEarth,
                    0x0B => PlatformIce,
                    _ => PlatformNone
                };
                if (plat != PlatformNone)
                {
                    if (state == 0x00020001u)
                        _rightPlatform = plat;
                    else
                        _leftPlatform = plat;
                    UpdateRadicalPreview(mapEffect.ObservedAtSec);
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_previewPlatform != PlatformNone && world.NowSec > _previewEndSec + 0.5f)
                ClearRadicalPreview();
            if (_unsafeBridgeMask != 0 && world.NowSec > _unsafeBridgeEndSec + 1f)
                _unsafeBridgeMask = 0;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_inIceArena)
            {
                var elevY = world.Player.PositionYalms.Y;
                sink.SubmitPlatformIsland(new PlatformIslandSpec { IslandId = 0, Bounds = ArenaBoundsSpec.Rect(new Vector2(88f, 95f), 4f, 15f), ElevationY = elevY, IsWalkableNow = true });
                sink.SubmitPlatformIsland(new PlatformIslandSpec { IslandId = 1, Bounds = ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 2f, 10f), ElevationY = elevY, IsWalkableNow = true });
                sink.SubmitPlatformIsland(new PlatformIslandSpec { IslandId = 2, Bounds = ArenaBoundsSpec.Rect(new Vector2(112f, 95f), 4f, 15f), ElevationY = elevY, IsWalkableNow = true });

                for (var i = 0; i < 4; i++)
                {
                    if ((_destroyedBridgeMask & (1 << i)) != 0)
                        continue;
                    var isEast = i >= 2;
                    var outerIsland = (byte)(isEast ? 2 : 0);
                    var bc = BridgeCenters[i];
                    var outerX = isEast ? bc.X + 3f : bc.X - 3f;
                    var centerX = isEast ? bc.X - 3f : bc.X + 3f;
                    sink.SubmitAffordance(new AffordanceSpec
                    {
                        Id = 71050u + (uint)(i * 2),
                        TriggerKind = AffordanceTriggerKind.WalkInZone,
                        LaunchMode = AffordanceLaunchMode.FixedLanding,
                        FromIslandId = outerIsland,
                        ToIslandId = 1,
                        TriggerXZ = new Vector2(outerX, bc.Y),
                        TriggerRadiusYalms = 2f,
                        LandingXZ = new Vector2(centerX, bc.Y)
                    });
                    sink.SubmitAffordance(new AffordanceSpec
                    {
                        Id = 71051u + (uint)(i * 2),
                        TriggerKind = AffordanceTriggerKind.WalkInZone,
                        LaunchMode = AffordanceLaunchMode.FixedLanding,
                        FromIslandId = 1,
                        ToIslandId = outerIsland,
                        TriggerXZ = new Vector2(centerX, bc.Y),
                        TriggerRadiusYalms = 2f,
                        LandingXZ = new Vector2(outerX, bc.Y)
                    });
                }
            }

            if (_unsafeBridgeMask != 0)
            {
                for (var i = 0; i < 4; i++)
                {
                    if ((_unsafeBridgeMask & (1 << i)) == 0)
                        continue;
                    sink.SubmitHazard(HazardSpec.Rect(
                        BridgeCenters[i], 0f, 2f, 3f, world.NowSec, _unsafeBridgeEndSec,
                        backLengthYalms: 2f, id: (uint)(71010 + i), dangerWeight: 4f, actionId: AidVirtualShiftIce));
                }
            }

            if (_previewPlatform == PlatformNone)
                return;

            // Emit the unsafe void zones outside the upcoming safe platform shapes.
            if (_previewPlatform == PlatformEarth)
            {
                // Safe: X in [88,96] and [104,112], Z in [86,103]
                sink.SubmitHazard(HazardSpec.Rect(new Vector2(84f, 100f), 0f, 20f, 4f, world.NowSec, _previewEndSec, backLengthYalms: 20f, id: 71020u, dangerWeight: 5f, actionId: AidRadicalShift));
                sink.SubmitHazard(HazardSpec.Rect(new Vector2(116f, 100f), 0f, 20f, 4f, world.NowSec, _previewEndSec, backLengthYalms: 20f, id: 71021u, dangerWeight: 5f, actionId: AidRadicalShift));
                sink.SubmitHazard(HazardSpec.Rect(new Vector2(100f, 100f), 0f, 20f, 4f, world.NowSec, _previewEndSec, backLengthYalms: 20f, id: 71022u, dangerWeight: 5f, actionId: AidRadicalShift));
                sink.SubmitHazard(HazardSpec.Rect(new Vector2(100f, 83f), 0f, 3f, 20f, world.NowSec, _previewEndSec, backLengthYalms: 3f, id: 71023u, dangerWeight: 5f, actionId: AidRadicalShift));
                sink.SubmitHazard(HazardSpec.Rect(new Vector2(100f, 111.5f), 0f, 8.5f, 20f, world.NowSec, _previewEndSec, backLengthYalms: 8.5f, id: 71024u, dangerWeight: 5f, actionId: AidRadicalShift));
            }
            else if (_previewPlatform == PlatformIce)
            {
                // Safe: outer strips [84..92, 80..110], [108..116, 80..110], center [98..102, 90..110] and bridges
                sink.SubmitHazard(HazardSpec.Rect(new Vector2(82f, 100f), 0f, 20f, 2f, world.NowSec, _previewEndSec, backLengthYalms: 20f, id: 71030u, dangerWeight: 5f, actionId: AidRadicalShift));
                sink.SubmitHazard(HazardSpec.Rect(new Vector2(118f, 100f), 0f, 20f, 2f, world.NowSec, _previewEndSec, backLengthYalms: 20f, id: 71031u, dangerWeight: 5f, actionId: AidRadicalShift));
                sink.SubmitHazard(HazardSpec.Rect(new Vector2(100f, 115f), 0f, 5f, 20f, world.NowSec, _previewEndSec, backLengthYalms: 5f, id: 71032u, dangerWeight: 5f, actionId: AidRadicalShift));
                sink.SubmitHazard(HazardSpec.Rect(new Vector2(95f, 87f), 0f, 7f, 3f, world.NowSec, _previewEndSec, backLengthYalms: 7f, id: 71033u, dangerWeight: 5f, actionId: AidRadicalShift));
                sink.SubmitHazard(HazardSpec.Rect(new Vector2(105f, 87f), 0f, 7f, 3f, world.NowSec, _previewEndSec, backLengthYalms: 7f, id: 71034u, dangerWeight: 5f, actionId: AidRadicalShift));
                sink.SubmitHazard(HazardSpec.Rect(new Vector2(100f, 85f), 0f, 5f, 2f, world.NowSec, _previewEndSec, backLengthYalms: 5f, id: 71035u, dangerWeight: 5f, actionId: AidRadicalShift));
                sink.SubmitHazard(HazardSpec.Rect(new Vector2(95f, 100f), 0f, 2f, 3f, world.NowSec, _previewEndSec, backLengthYalms: 2f, id: 71036u, dangerWeight: 5f, actionId: AidRadicalShift));
                sink.SubmitHazard(HazardSpec.Rect(new Vector2(105f, 100f), 0f, 2f, 3f, world.NowSec, _previewEndSec, backLengthYalms: 2f, id: 71037u, dangerWeight: 5f, actionId: AidRadicalShift));
            }
            else if (_previewPlatform == PlatformWind)
            {
                // Safe: North/South bars and central 45-deg X cross within [87.5..112.5, 80..105]
                sink.SubmitHazard(HazardSpec.Rect(new Vector2(83.75f, 100f), 0f, 20f, 3.75f, world.NowSec, _previewEndSec, backLengthYalms: 20f, id: 71040u, dangerWeight: 5f, actionId: AidRadicalShift));
                sink.SubmitHazard(HazardSpec.Rect(new Vector2(116.25f, 100f), 0f, 20f, 3.75f, world.NowSec, _previewEndSec, backLengthYalms: 20f, id: 71041u, dangerWeight: 5f, actionId: AidRadicalShift));
                sink.SubmitHazard(HazardSpec.Rect(new Vector2(100f, 112.5f), 0f, 7.5f, 20f, world.NowSec, _previewEndSec, backLengthYalms: 7.5f, id: 71042u, dangerWeight: 5f, actionId: AidRadicalShift));
                sink.SubmitHazard(HazardSpec.Rect(new Vector2(90.5f, 92.5f), 0f, 2.5f, 3f, world.NowSec, _previewEndSec, backLengthYalms: 2.5f, id: 71043u, dangerWeight: 5f, actionId: AidRadicalShift));
                sink.SubmitHazard(HazardSpec.Rect(new Vector2(109.5f, 92.5f), 0f, 2.5f, 3f, world.NowSec, _previewEndSec, backLengthYalms: 2.5f, id: 71044u, dangerWeight: 5f, actionId: AidRadicalShift));
            }
        }

        private void UpdateRadicalPreview(float nowSec)
        {
            var next = _nextRotation switch
            {
                RotLeft => _leftPlatform,
                RotRight => _rightPlatform,
                _ => PlatformNone
            };
            if (next != PlatformNone)
            {
                _previewPlatform = next;
                _previewEndSec = nowSec + 6f;
            }
        }

        private void ClearRadicalPreview()
        {
            _previewPlatform = PlatformNone;
            _previewEndSec = 0f;
        }

        private static readonly Vector2 EarthArenaCenter = new(100f, 94.5f);

        private static readonly ArenaBoundsSpec WindArena = ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create(
        [
            [new Vector2(87.5f, 80f), new Vector2(112.5f, 80f), new Vector2(112.5f, 85f), new Vector2(87.5f, 85f)],
            [new Vector2(87.5f, 100f), new Vector2(112.5f, 100f), new Vector2(112.5f, 105f), new Vector2(87.5f, 105f)],
            MakeRotatedRect(new Vector2(100f, 92.5f), 15f, 2.5f, 45f * DegToRad),
            MakeRotatedRect(new Vector2(100f, 92.5f), 2.5f, 15f, 45f * DegToRad)
        ]));

        private static Vector2[] MakeRotatedRect(Vector2 center, float halfW, float halfL, float rad)
        {
            var (sin, cos) = MathF.SinCos(rad);
            var rx = new Vector2(cos, -sin) * halfW;
            var rz = new Vector2(sin, cos) * halfL;
            return [center - rx - rz, center + rx - rz, center + rx + rz, center - rx + rz];
        }

        private static ArenaBoundsSpec BuildWindArena() => WindArena;

        private static ArenaBoundsSpec BuildEarthSplitArena()
        {
            Span<ArenaCutout> holes = stackalloc ArenaCutout[1];
            holes[0] = ArenaCutout.Rect(EarthArenaCenter, 4f, 9f);
            return ArenaBoundsSpec.CustomMultiDiff(EarthArenaCenter, 12f, 8.5f, holes);
        }

        private static ArenaBoundsSpec BuildIceArena(byte destroyedBridgeMask)
        {
            Span<ArenaCutout> holes = stackalloc ArenaCutout[11];
            var count = 0;
            holes[count++] = ArenaCutout.Rect(new Vector2(95f, 87f), 3f, 7f);
            holes[count++] = ArenaCutout.Rect(new Vector2(95f, 100f), 3f, 2f);
            holes[count++] = ArenaCutout.Rect(new Vector2(95f, 108f), 3f, 2f);
            holes[count++] = ArenaCutout.Rect(new Vector2(105f, 87f), 3f, 7f);
            holes[count++] = ArenaCutout.Rect(new Vector2(105f, 100f), 3f, 2f);
            holes[count++] = ArenaCutout.Rect(new Vector2(105f, 108f), 3f, 2f);
            holes[count++] = ArenaCutout.Rect(new Vector2(100f, 85f), 2f, 5f);
            for (var i = 0; i < 4; i++)
            {
                if ((destroyedBridgeMask & (1 << i)) != 0)
                    holes[count++] = ArenaCutout.Rect(BridgeCenters[i], 3f, 2f);
            }
            return ArenaBoundsSpec.CustomMultiDiff(new Vector2(100f, 95f), 16f, 15f, holes[..count]);
        }
    }

    // -------------------------------------------------------------------------
    // Aethertithe (3x 70-deg cones via MapEffect 0x00) + Retribute (healer line stacks)
    // -------------------------------------------------------------------------
    private sealed class AethertitheRetributeComponent : EncounterComponent
    {
        private bool _coneActive;
        private float _coneFacingRad;
        private float _coneDirDeg;
        private uint _coneActionId;
        private Vector2 _coneOriginXZ;
        private float _coneEndSec;
        private bool _windupSeen;
        private bool _retributeActive;
        private float _retributeEndSec;
        private ulong _lockedHealerId;
        private int _coneCasts;
        private int _retributeCasts;

        public AethertitheRetributeComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _coneActive = false;
            _coneDirDeg = 0f;
            _coneActionId = AidAethertitheAoeC;
            _windupSeen = false;
            _retributeActive = false;
            _lockedHealerId = 0UL;
            _coneCasts = 0;
            _retributeCasts = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidAethertithe);
            sink.RegisterOwnedActionId(AidAethertitheBleed);
            sink.RegisterOwnedActionId(AidAethertitheAoeR);
            sink.RegisterOwnedActionId(AidAethertitheAoeC);
            sink.RegisterOwnedActionId(AidAethertitheAoeL);
            sink.RegisterOwnedActionId(AidRetribute);
            sink.RegisterOwnedActionId(AidRetributeAoe);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidAethertithe)
            {
                _coneCasts = 0;
                _retributeCasts = 0;
                _windupSeen = false;
                _lockedHealerId = 0UL;
                _coneOriginXZ = caster.PosXZ;
            }
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if (mapEffect.Index != 0x00)
                return;

            float dirDeg;
            uint actionId;
            switch (mapEffect.State)
            {
                case 0x02000100u:
                    // Telegraph windup before the first directional cone locks in; do not emit a damage cone yet.
                    _windupSeen = true;
                    return;
                case 0x04000100u: dirDeg = -55f; actionId = AidAethertitheAoeR; break;
                case 0x08000100u: dirDeg = 0f; actionId = AidAethertitheAoeC; break;
                case 0x10000100u: dirDeg = 55f; actionId = AidAethertitheAoeL; break;
                default: return;
            }
            _windupSeen = false;
            _coneActive = true;
            _coneDirDeg = dirDeg;
            _coneActionId = actionId;
            _coneFacingRad = dirDeg * DegToRad;
            _coneEndSec = mapEffect.ObservedAtSec + 5.1f;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidAethertitheAoeR or AidAethertitheAoeC or AidAethertitheAoeL)
            {
                _coneActive = false;
                _coneCasts++;
                if (_retributeCasts < 6)
                {
                    _retributeActive = true;
                    _retributeEndSec = nowSec + 2.9f;
                }
            }
            else if (cast.ActionId == AidRetributeAoe)
            {
                _retributeCasts++;
                if (_retributeCasts >= 2 && (_retributeCasts % 2) == 0)
                    _retributeActive = false;
                if (_coneCasts >= 3 && _retributeCasts >= 6)
                {
                    _retributeActive = false;
                    _lockedHealerId = 0UL;
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_coneActive && world.HasPrimaryBoss)
                _coneOriginXZ = world.PrimaryBoss.PosXZ;
            if (_coneActive && world.NowSec > _coneEndSec + 0.5f)
                _coneActive = false;
            if (_retributeActive && world.NowSec > _retributeEndSec + 0.5f)
                _retributeActive = false;
            if (!_coneActive && !_retributeActive && !_windupSeen)
                _lockedHealerId = 0UL;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var selfPartyPos = world.Player.PartyPosition;
            var isG1 = IsGroup1Position(selfPartyPos);
            var isG2 = IsGroup2Position(selfPartyPos);

            if (_coneActive)
            {
                var origin = _coneOriginXZ != Vector2.Zero ? _coneOriginXZ : new Vector2(100f, 80f);
                var coneStartSec = MathF.Max(world.NowSec, _coneEndSec - SnapshotWindowSec);
                sink.SubmitHazard(HazardSpec.Cone(
                    origin, _coneFacingRad, 100f, 35f * DegToRad,
                    coneStartSec, _coneEndSec, id: 71100u, dangerWeight: 4f, actionId: _coneActionId));

                // Soft group-side safe hint prevents slight cross-midline positions (e.g. X=100.13) from exiting into the opposite group.
                if (isG1 || isG2)
                {
                    var g1West = !string.Equals(Module.ActiveStrategy.GetOption("groups.sides", "g1_west"), "g1_east", StringComparison.OrdinalIgnoreCase);
                    var myWest = isG1 ? g1West : !g1West;
                    Vector2 sideTarget;
                    if (_coneDirDeg == 0f)
                        sideTarget = myWest ? new Vector2(86f, 95f) : new Vector2(114f, 95f);
                    else if (_coneDirDeg < 0f)
                        sideTarget = myWest ? new Vector2(100f, 98f) : new Vector2(114f, 95f);
                    else
                        sideTarget = myWest ? new Vector2(86f, 95f) : new Vector2(100f, 98f);

                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = sideTarget,
                        RadiusYalms = 3.5f,
                        Weight = 2.0f,
                        StartSec = world.NowSec,
                        EndSec = _coneEndSec,
                        IsMandatory = false
                    });
                }
            }

            if (_retributeActive && world.HasPrimaryBoss)
            {
                var bossPos = world.PrimaryBoss.PosXZ;
                var selfPos = world.Player.PosXZ;
                var selfId = world.Player.EntityId;
                var preferredHealerPos = isG1 ? PartyPosition.H1 : (isG2 ? PartyPosition.H2 : PartyPosition.None);

                var groupHealerIdx = -1;
                var lockedIdx = -1;
                var sameGroupAliveIdx = -1;
                var bestSameGroupDistSq = float.MaxValue;
                var bestAnyHealerIdx = -1;
                var bestAnyHealerDistSq = float.MaxValue;

                for (var i = 0; i < world.Party.Length; i++)
                {
                    var m = world.Party[i];
                    if (m.IsDead)
                        continue;

                    if (m.Role == JobRole.Healer)
                    {
                        var facing = MechanicsMath.FacingBetween(bossPos, m.PosXZ);
                        sink.SubmitRadarMarker(new RadarMarkerSpec
                        {
                            Id = (uint)(71110 + i),
                            Kind = RadarMarkerKind.LineLink,
                            PosXZ = bossPos,
                            SecondaryXZ = bossPos + MechanicsMath.DirectionFromFacing(facing) * 60f,
                            Label = "LINE"
                        });

                        var dSq = Vector2.DistanceSquared(selfPos, m.PosXZ);
                        if (dSq < bestAnyHealerDistSq)
                        {
                            bestAnyHealerDistSq = dSq;
                            bestAnyHealerIdx = i;
                        }
                        if (preferredHealerPos != PartyPosition.None && m.PartyPosition == preferredHealerPos)
                            groupHealerIdx = i;
                    }

                    var inSameGroup = (isG1 && IsGroup1Position(m.PartyPosition)) || (isG2 && IsGroup2Position(m.PartyPosition));
                    if (inSameGroup && m.EntityId != selfId)
                    {
                        var dSq = Vector2.DistanceSquared(selfPos, m.PosXZ);
                        if (dSq < bestSameGroupDistSq)
                        {
                            bestSameGroupDistSq = dSq;
                            sameGroupAliveIdx = i;
                        }
                    }

                    if (_lockedHealerId != 0UL && m.EntityId == _lockedHealerId &&
                        (preferredHealerPos == PartyPosition.None ? m.Role == JobRole.Healer : inSameGroup))
                    {
                        lockedIdx = i;
                    }
                }

                // Priority: fixed group healer (H1 for G1, H2 for G2) > locked same-group anchor > nearest alive same-group > nearest alive healer (unknown position only).
                var chosenIdx = groupHealerIdx >= 0
                    ? groupHealerIdx
                    : (lockedIdx >= 0
                        ? lockedIdx
                        : (sameGroupAliveIdx >= 0
                            ? sameGroupAliveIdx
                            : (preferredHealerPos == PartyPosition.None ? bestAnyHealerIdx : -1)));

                if (chosenIdx >= 0)
                {
                    var chosen = world.Party[chosenIdx];
                    _lockedHealerId = chosen.EntityId;
                    if (chosen.EntityId != selfId)
                    {
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.LineStack,
                            OriginXZ = bossPos,
                            TargetXZ = chosen.PosXZ,
                            RadiusYalms = 4f,
                            LengthYalms = 60f,
                            MinAlongYalms = 1.5f,
                            TargetEntityId = chosen.EntityId,
                            Weight = 3f,
                            StartSec = world.NowSec,
                            EndSec = _retributeEndSec
                        });
                    }
                }
            }
        }
    }

    // -------------------------------------------------------------------------
    // Divide and Conquer (protean baits + delayed line AOEs)
    // -------------------------------------------------------------------------
    private sealed class DivideAndConquerComponent : EncounterComponent
    {
        private const int MaxEntries = 8;

        private struct LineEntry
        {
            public bool Active;
            public ulong CasterId;
            public ulong TargetId;
            public bool FacingLocked;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float EndSec;
        }

        private readonly ulong[] _baitSources = new ulong[MaxEntries];
        private readonly ulong[] _baitTargets = new ulong[MaxEntries];
        private readonly float[] _baitEnds = new float[MaxEntries];
        private int _baitCount;

        private readonly LineEntry[] _aoes = new LineEntry[MaxEntries];
        private int _aoeCount;

        public DivideAndConquerComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _baitCount = 0;
            _aoeCount = 0;
            Array.Clear(_aoes, 0, MaxEntries);
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidDivideAndConquer);
            sink.RegisterOwnedActionId(AidDivideAndConquerBait);
            sink.RegisterOwnedActionId(AidDivideAndConquerAoe);
            sink.RegisterOwnedHeadmarkerId(IconDivideAndConquer);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId == IconDivideAndConquer && _baitCount < MaxEntries)
            {
                var targetId = EncounterWorldView.ResolveIconTargetEntityId(in actor, targetEntityId);
                // Only keep actor as bait origin when it is a hostile boss/helper, never when it is the targeted party member.
                var isHostileSource = actor.EntityId != 0UL
                    && actor.EntityId != targetId
                    && !IsPartyActor(in actor);
                _baitSources[_baitCount] = isHostileSource ? actor.EntityId : 0UL;
                _baitTargets[_baitCount] = targetId;
                _baitEnds[_baitCount] = nowSec + 3.1f;
                _baitCount++;
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidDivideAndConquerAoe)
                return;
            var end = cast.EndSec > nowSec ? cast.EndSec : nowSec + 2.7f;
            // Resync exact server-authoritative facing and end time when the delayed 30505 casts begin.
            for (var i = 0; i < _aoeCount; i++)
            {
                if (_aoes[i].CasterId == caster.EntityId && MathF.Abs(MechanicsMath.NormalizeSignedAngle(_aoes[i].FacingRad - cast.RotationRad)) < 0.25f)
                {
                    _aoes[i].OriginXZ = caster.PosXZ;
                    _aoes[i].FacingRad = cast.RotationRad;
                    _aoes[i].FacingLocked = true;
                    _aoes[i].EndSec = end;
                    return;
                }
            }
            if (_aoeCount < MaxEntries)
            {
                _aoes[_aoeCount++] = new LineEntry
                {
                    Active = true,
                    CasterId = caster.EntityId,
                    FacingLocked = true,
                    OriginXZ = caster.PosXZ,
                    FacingRad = cast.RotationRad,
                    EndSec = end
                };
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidDivideAndConquerBait)
            {
                var removeIdx = -1;
                if (cast.TargetEntityId != 0UL)
                {
                    for (var i = 0; i < _baitCount; i++)
                    {
                        if (_baitTargets[i] == cast.TargetEntityId)
                        {
                            removeIdx = i;
                            break;
                        }
                    }
                }
                if (removeIdx < 0 && _baitCount > 0)
                    removeIdx = 0;
                if (removeIdx >= 0)
                {
                    _baitCount--;
                    for (var i = removeIdx; i < _baitCount; i++)
                    {
                        _baitSources[i] = _baitSources[i + 1];
                        _baitTargets[i] = _baitTargets[i + 1];
                        _baitEnds[i] = _baitEnds[i + 1];
                    }
                }
                if (_aoeCount < MaxEntries)
                {
                    var idx = _aoeCount++;
                    _aoes[idx] = new LineEntry
                    {
                        Active = true,
                        CasterId = caster.EntityId,
                        TargetId = cast.TargetEntityId,
                        FacingLocked = cast.TargetEntityId == 0UL,
                        OriginXZ = caster.PosXZ,
                        FacingRad = cast.RotationRad,
                        EndSec = nowSec + MathF.Max(1.5f, 11.1f - idx)
                    };
                }
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidDivideAndConquerAoe)
            {
                _aoeCount = 0;
                Array.Clear(_aoes, 0, MaxEntries);
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _aoeCount - 1; i >= 0; i--)
            {
                if (!_aoes[i].Active || world.NowSec > _aoes[i].EndSec + 0.5f)
                {
                    for (var j = i; j < _aoeCount - 1; j++)
                        _aoes[j] = _aoes[j + 1];
                    _aoes[--_aoeCount] = default;
                    continue;
                }
                // Snapshot exact target direction once on first frame after bait cast (EventCast RotationRad may lag caster turn).
                if (!_aoes[i].FacingLocked)
                {
                    if (world.TryFindActor(_aoes[i].TargetId, out var target))
                        _aoes[i].FacingRad = MechanicsMath.FacingBetween(_aoes[i].OriginXZ, target.PosXZ);
                    _aoes[i].FacingLocked = true;
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var fallbackOrigin = world.HasPrimaryBoss ? world.PrimaryBoss.PosXZ : new Vector2(100f, 80f);
            for (var i = 0; i < _baitCount; i++)
            {
                if (!world.TryFindActor(_baitTargets[i], out var dst))
                    continue;
                Vector2 srcPos;
                if (_baitSources[i] != 0UL
                    && world.TryFindActor(_baitSources[i], out var src)
                    && src.EntityId != dst.EntityId
                    && !IsPartyActor(in src))
                {
                    srcPos = src.PosXZ;
                }
                else
                {
                    srcPos = fallbackOrigin;
                }
                var facing = MechanicsMath.FacingBetween(srcPos, dst.PosXZ);
                var startSec = MathF.Max(world.NowSec, _baitEnds[i] - SnapshotWindowSec);
                sink.SubmitHazard(HazardSpec.Rect(
                    srcPos, facing, 60f, 2.5f, startSec, _baitEnds[i],
                    certainty: dst.EntityId == world.Player.EntityId ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic,
                    ownerEntityId: dst.EntityId, id: (uint)(71200 + i), dangerWeight: 3f, actionId: AidDivideAndConquerBait));
            }

            for (var i = 0; i < _aoeCount; i++)
            {
                ref readonly var a = ref _aoes[i];
                if (!a.Active)
                    continue;
                var startSec = MathF.Max(world.NowSec, a.EndSec - SnapshotWindowSec);
                var h = HazardSpec.Rect(a.OriginXZ, a.FacingRad, 60f, 2.5f, startSec, a.EndSec, id: (uint)(71220 + i), dangerWeight: 4f, actionId: AidDivideAndConquerAoe);
                if (i == 0)
                    sink.SubmitHazard(in h);
                else
                    sink.SubmitFutureHazard(in h);
            }
        }
    }

    // -------------------------------------------------------------------------
    // Legitimate Force (two consecutive half-arena side cleaves)
    // -------------------------------------------------------------------------
    private sealed class LegitimateForceComponent : EncounterComponent
    {
        private struct CleaveEntry
        {
            public Vector2 OriginXZ;
            public float FacingRad;
            public float EndSec;
        }

        private readonly Ex71EncounterScript _script;
        private readonly CleaveEntry[] _aoes = new CleaveEntry[2];
        private int _count;

        public LegitimateForceComponent(Ex71EncounterScript module) : base(module)
        {
            _script = module;
        }

        public override void Reset()
        {
            _count = 0;
            _script.LegitimateForceFirstEndSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidLegitimateForceFirstR);
            sink.RegisterOwnedActionId(AidLegitimateForceFirstL);
            sink.RegisterOwnedActionId(AidLegitimateForceSecondR);
            sink.RegisterOwnedActionId(AidLegitimateForceSecondL);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is not (AidLegitimateForceFirstR or AidLegitimateForceFirstL))
                return;
            var rightFirst = cast.ActionId == AidLegitimateForceFirstR;
            var localRight = new Vector2(-15f, -10f);
            var localLeft = new Vector2(15f, -10f);
            var cos = MathF.Cos(cast.RotationRad);
            var sin = MathF.Sin(cast.RotationRad);
            var rightOffset = new Vector2(localRight.X * cos + localRight.Y * sin, -localRight.X * sin + localRight.Y * cos);
            var leftOffset = new Vector2(localLeft.X * cos + localLeft.Y * sin, -localLeft.X * sin + localLeft.Y * cos);
            var castEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 8f;
            // ActionEffect lands ~0.27s past cast.EndSec; pad hazard EndSec by +0.35s (cleared immediately on OnEventCast)
            // and LegitimateForceFirstEndSec by +0.20s so Earth Wave 1 towers stay deferred through ActionEffect while still clearing by +0.45s.
            var end = castEnd + 0.35f;
            _aoes[0] = new CleaveEntry { OriginXZ = caster.PosXZ + (rightFirst ? rightOffset : leftOffset), FacingRad = cast.RotationRad, EndSec = end };
            _aoes[1] = new CleaveEntry { OriginXZ = caster.PosXZ + (rightFirst ? leftOffset : rightOffset), FacingRad = cast.RotationRad, EndSec = end + 3.1f };
            _count = 2;
            _script.LegitimateForceFirstEndSec = castEnd + 0.20f;
            _script.LegitimateForceFirstRight = rightFirst;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidLegitimateForceFirstR or AidLegitimateForceFirstL or AidLegitimateForceSecondR or AidLegitimateForceSecondL)
            {
                if (cast.ActionId is AidLegitimateForceFirstR or AidLegitimateForceFirstL)
                    _script.LegitimateForceFirstEndSec = 0f;
                if (_count > 0)
                {
                    _count--;
                    _aoes[0] = _aoes[1];
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            while (_count > 0 && world.NowSec > _aoes[0].EndSec + 0.5f)
            {
                _count--;
                _aoes[0] = _aoes[1];
            }
            if (_script.LegitimateForceFirstEndSec > 0f && world.NowSec > _script.LegitimateForceFirstEndSec + 0.25f)
                _script.LegitimateForceFirstEndSec = 0f;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count <= 0)
                return;
            var firstAid = _script.LegitimateForceFirstRight ? AidLegitimateForceFirstR : AidLegitimateForceFirstL;
            var secondAid = _script.LegitimateForceFirstRight ? AidLegitimateForceSecondL : AidLegitimateForceSecondR;
            // Delay active window to final 2.5s so Wind MissingLink chains (79s..81.2s) can freely cross East before 40992 lands at 86.3s,
            // and floor EndSec until OnEventCast clears it so 40990 never expires 265ms early.
            var firstEnd = MathF.Max(world.NowSec + 0.15f, _aoes[0].EndSec);
            var firstStart = MathF.Max(world.NowSec, firstEnd - 2.5f);
            var first = HazardSpec.Rect(_aoes[0].OriginXZ, _aoes[0].FacingRad, 60f, 15.5f, firstStart, firstEnd, id: 71300u, dangerWeight: 5.5f, actionId: firstAid);
            sink.SubmitHazard(in first);
            if (_count >= 2)
            {
                var secondEnd = MathF.Max(firstEnd + 0.5f, _aoes[1].EndSec);
                var second = HazardSpec.Rect(_aoes[1].OriginXZ, _aoes[1].FacingRad, 60f, 15f, firstEnd + 0.35f, secondEnd, id: 71301u, dangerWeight: 2.0f, actionId: secondAid);
                sink.SubmitFutureHazard(in second);
            }
        }
    }

    // -------------------------------------------------------------------------
    // Coronation (4 helpers with double tethers 270/271 -> 100x12 rect Ruthless Regalia)
    // -------------------------------------------------------------------------
    private sealed class CoronationComponent : EncounterComponent
    {
        private const int MaxGroups = 4;

        private struct GroupEntry
        {
            public ulong SourceId;
            public ulong LeftPartnerId;
            public ulong RightPartnerId;
            public Vector2 SourcePosXZ;
            public float SourceFacingRad;
        }

        private readonly GroupEntry[] _groups = new GroupEntry[MaxGroups];
        private int _count;
        private float _endSec;

        public CoronationComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _count = 0;
            _endSec = 0f;
            Array.Clear(_groups, 0, MaxGroups);
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidCoronation);
            sink.RegisterOwnedActionId(AidRuthlessRegalia);
            sink.RegisterOwnedHeadmarkerId(IconCoronation);
            sink.RegisterOwnedTetherId(TetherCoronationL);
            sink.RegisterOwnedTetherId(TetherCoronationR);
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId is not (TetherCoronationL or TetherCoronationR))
                return;

            _endSec = nowSec + 10.1f;
            var idx = -1;
            for (var i = 0; i < _count; i++)
            {
                if (_groups[i].SourceId == tether.TargetEntityId)
                {
                    idx = i;
                    break;
                }
            }
            if (idx < 0)
            {
                if (_count >= MaxGroups)
                    return;
                idx = _count++;
                _groups[idx] = new GroupEntry { SourceId = tether.TargetEntityId };
            }
            if (tether.TetherId == TetherCoronationL)
                _groups[idx].LeftPartnerId = source.EntityId;
            else
                _groups[idx].RightPartnerId = source.EntityId;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidRuthlessRegalia)
            {
                _count = 0;
                _endSec = 0f;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_count == 0)
                return;
            if (world.NowSec > _endSec + 0.5f)
            {
                _count = 0;
                return;
            }
            for (var i = 0; i < _count; i++)
            {
                if (world.TryFindActor(_groups[i].SourceId, out var src))
                {
                    _groups[i].SourcePosXZ = src.PosXZ;
                    _groups[i].SourceFacingRad = src.FacingRad;
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var selfId = world.Player.EntityId;
            var startSec = MathF.Max(world.NowSec, _endSec - SnapshotWindowSec);
            for (var i = 0; i < _count; i++)
            {
                ref readonly var g = ref _groups[i];
                sink.SubmitHazard(HazardSpec.Rect(
                    g.SourcePosXZ, g.SourceFacingRad, 100f, 6f,
                    startSec, _endSec, id: (uint)(71350 + i), dangerWeight: 5f, actionId: AidRuthlessRegalia));

                if (g.LeftPartnerId == selfId || g.RightPartnerId == selfId)
                {
                    var partnerId = g.LeftPartnerId == selfId ? g.RightPartnerId : g.LeftPartnerId;
                    if (world.TryFindActor(partnerId, out var partner))
                    {
                        sink.SubmitRadarMarker(new RadarMarkerSpec
                        {
                            Id = (uint)(71360 + i),
                            Kind = RadarMarkerKind.LineLink,
                            PosXZ = g.SourcePosXZ,
                            SecondaryXZ = partner.PosXZ,
                            Label = "PAIR"
                        });
                    }
                }
            }
        }
    }

    // -------------------------------------------------------------------------
    // Absolute Authority: Expansion (flare spread), Boot (4-man stack), Heel (enumeration)
    // -------------------------------------------------------------------------
    private sealed class AbsoluteAuthorityComponent : EncounterComponent
    {
        private const int MaxPendingIcons = 16;
        private const int MaxPendingClears = 8;

        private struct PendingIcon
        {
            public ulong TargetId;
            public uint IconId;
            public float EndSec;
        }

        private readonly float[] _flareEnd = new float[8];
        private readonly float[] _bootEnd = new float[8];
        private readonly float[] _heelEnd = new float[8];
        private readonly PendingIcon[] _pendingIcons = new PendingIcon[MaxPendingIcons];
        private int _pendingIconCount;
        private readonly ulong[] _pendingFlareClearIds = new ulong[MaxPendingClears];
        private int _pendingFlareClearCount;
        private readonly ulong[] _pendingBootClearIds = new ulong[MaxPendingClears];
        private int _pendingBootClearCount;
        private readonly ulong[] _pendingHeelClearIds = new ulong[MaxPendingClears];
        private int _pendingHeelClearCount;

        public AbsoluteAuthorityComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_flareEnd, 0, 8);
            Array.Clear(_bootEnd, 0, 8);
            Array.Clear(_heelEnd, 0, 8);
            _pendingIconCount = 0;
            _pendingFlareClearCount = 0;
            _pendingBootClearCount = 0;
            _pendingHeelClearCount = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidAbsoluteAuthorityPuddles);
            sink.RegisterOwnedActionId(AidAbsoluteAuthorityVisual1);
            sink.RegisterOwnedActionId(AidAbsoluteAuthorityVisual2);
            sink.RegisterOwnedActionId(AidAbsoluteAuthorityExpansion);
            sink.RegisterOwnedActionId(AidAbsoluteAuthorityBoot);
            sink.RegisterOwnedActionId(AidAbsoluteAuthorityHeel);
            sink.RegisterOwnedActionId(AidAbsoluteAuthorityHeelFail);
            sink.RegisterOwnedHeadmarkerId(IconAuthoritysExpansion);
            sink.RegisterOwnedHeadmarkerId(IconAuthoritysBoot);
            sink.RegisterOwnedHeadmarkerId(IconAuthoritysHeel);
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            var slot = actor.PartySlot;
            if ((uint)slot >= 8u)
                return;
            if (status.StatusId == SidAuthoritysExpansion)
                _flareEnd[slot] = nowSec + MathF.Max(1f, status.RemainingSec);
            else if (status.StatusId == SidAuthoritysBoot)
                _bootEnd[slot] = nowSec + MathF.Max(1f, status.RemainingSec);
            else if (status.StatusId == SidAuthoritysHeel)
                _heelEnd[slot] = nowSec + MathF.Max(1f, status.RemainingSec);
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            var slot = actor.PartySlot;
            if ((uint)slot >= 8u)
                return;
            if (status.StatusId == SidAuthoritysExpansion)
                _flareEnd[slot] = 0f;
            else if (status.StatusId == SidAuthoritysBoot)
                _bootEnd[slot] = 0f;
            else if (status.StatusId == SidAuthoritysHeel)
                _heelEnd[slot] = 0f;
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId is not (IconAuthoritysExpansion or IconAuthoritysBoot or IconAuthoritysHeel))
                return;
            var targetId = EncounterWorldView.ResolveIconTargetEntityId(in actor, targetEntityId);
            var endSec = iconId == IconAuthoritysHeel ? nowSec + 5.1f : nowSec + 10f;
            if (targetId != 0UL && targetId != actor.EntityId)
            {
                if (_pendingIconCount < MaxPendingIcons)
                    _pendingIcons[_pendingIconCount++] = new PendingIcon { TargetId = targetId, IconId = iconId, EndSec = endSec };
                return;
            }
            var slot = actor.PartySlot;
            if ((uint)slot >= 8u)
                return;
            if (iconId == IconAuthoritysExpansion && _flareEnd[slot] <= nowSec)
                _flareEnd[slot] = endSec;
            else if (iconId == IconAuthoritysBoot && _bootEnd[slot] <= nowSec)
                _bootEnd[slot] = endSec;
            else if (iconId == IconAuthoritysHeel && _heelEnd[slot] <= nowSec)
                _heelEnd[slot] = endSec;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidAbsoluteAuthorityExpansion)
            {
                var targetId = cast.TargetEntityId;
                if (targetId != 0UL)
                {
                    if (caster.EntityId == targetId && (uint)caster.PartySlot < 8u)
                        _flareEnd[caster.PartySlot] = 0f;
                    else if (_pendingFlareClearCount < MaxPendingClears)
                        _pendingFlareClearIds[_pendingFlareClearCount++] = targetId;
                }
                else
                {
                    Array.Clear(_flareEnd, 0, 8);
                }
            }
            else if (cast.ActionId == AidAbsoluteAuthorityBoot)
            {
                var targetId = cast.TargetEntityId;
                if (targetId != 0UL)
                {
                    if (caster.EntityId == targetId && (uint)caster.PartySlot < 8u)
                        _bootEnd[caster.PartySlot] = 0f;
                    else if (_pendingBootClearCount < MaxPendingClears)
                        _pendingBootClearIds[_pendingBootClearCount++] = targetId;
                }
                else
                {
                    Array.Clear(_bootEnd, 0, 8);
                }
            }
            else if (cast.ActionId is AidAbsoluteAuthorityHeel or AidAbsoluteAuthorityHeelFail)
            {
                var targetId = cast.TargetEntityId;
                if (targetId != 0UL)
                {
                    if (caster.EntityId == targetId && (uint)caster.PartySlot < 8u)
                        _heelEnd[caster.PartySlot] = 0f;
                    else if (_pendingHeelClearCount < MaxPendingClears)
                        _pendingHeelClearIds[_pendingHeelClearCount++] = targetId;
                }
                else
                {
                    Array.Clear(_heelEnd, 0, 8);
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _pendingIconCount - 1; i >= 0; i--)
            {
                if (world.TryFindPartySlot(_pendingIcons[i].TargetId, out var slot) && (uint)slot < 8u)
                {
                    if (_pendingIcons[i].IconId == IconAuthoritysExpansion && _flareEnd[slot] <= world.NowSec)
                        _flareEnd[slot] = _pendingIcons[i].EndSec;
                    else if (_pendingIcons[i].IconId == IconAuthoritysBoot && _bootEnd[slot] <= world.NowSec)
                        _bootEnd[slot] = _pendingIcons[i].EndSec;
                    else if (_pendingIcons[i].IconId == IconAuthoritysHeel && _heelEnd[slot] <= world.NowSec)
                        _heelEnd[slot] = _pendingIcons[i].EndSec;
                    _pendingIcons[i] = _pendingIcons[--_pendingIconCount];
                }
                else if (world.NowSec > _pendingIcons[i].EndSec + 0.5f)
                {
                    _pendingIcons[i] = _pendingIcons[--_pendingIconCount];
                }
            }
            for (var i = _pendingFlareClearCount - 1; i >= 0; i--)
            {
                if (world.TryFindPartySlot(_pendingFlareClearIds[i], out var slot) && (uint)slot < 8u)
                    _flareEnd[slot] = 0f;
                _pendingFlareClearIds[i] = _pendingFlareClearIds[--_pendingFlareClearCount];
            }
            for (var i = _pendingBootClearCount - 1; i >= 0; i--)
            {
                if (world.TryFindPartySlot(_pendingBootClearIds[i], out var slot) && (uint)slot < 8u)
                    _bootEnd[slot] = 0f;
                _pendingBootClearIds[i] = _pendingBootClearIds[--_pendingBootClearCount];
            }
            for (var i = _pendingHeelClearCount - 1; i >= 0; i--)
            {
                if (world.TryFindPartySlot(_pendingHeelClearIds[i], out var slot) && (uint)slot < 8u)
                    _heelEnd[slot] = 0f;
                _pendingHeelClearIds[i] = _pendingHeelClearIds[--_pendingHeelClearCount];
            }
            for (var i = 0; i < 8; i++)
            {
                if (_flareEnd[i] > 0f && world.NowSec > _flareEnd[i] + 0.5f)
                    _flareEnd[i] = 0f;
                if (_bootEnd[i] > 0f && world.NowSec > _bootEnd[i] + 0.5f)
                    _bootEnd[i] = 0f;
                if (_heelEnd[i] > 0f && world.NowSec > _heelEnd[i] + 0.5f)
                    _heelEnd[i] = 0f;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var selfSlot = world.PlayerSlot;
            var selfId = world.Player.EntityId;
            var selfHasFlare = selfSlot >= 0 && _flareEnd[selfSlot] > world.NowSec;
            var selfHasHeel = selfSlot >= 0 && _heelEnd[selfSlot] > world.NowSec;
            var flareMask = PartyBitMask.Empty;
            var heelMask = PartyBitMask.Empty;
            var heelCount = 0;
            var earliestHeelEnd = float.PositiveInfinity;
            var iceArenaCenter = new Vector2(100f, 95f);
            var aaMode = Module.ActiveStrategy.GetOption("absolute_authority.mode", "normal");
            var isCheeseMode = string.Equals(aaMode, "cheese", StringComparison.OrdinalIgnoreCase);
            var g1West = !string.Equals(Module.ActiveStrategy.GetOption("groups.sides", "g1_west"), "g1_east", StringComparison.OrdinalIgnoreCase);

            Span<ulong> bootIds = stackalloc ulong[4];
            Span<Vector2> bootPos = stackalloc Vector2[4];
            Span<PartyPosition> bootPartyPos = stackalloc PartyPosition[4];
            Span<int> bootSlots = stackalloc int[4];
            Span<float> bootEnd = stackalloc float[4];
            var bootCount = 0;
            var selfBootIdx = -1;

            for (var i = 0; i < world.Party.Length; i++)
            {
                var m = world.Party[i];
                var slot = m.PartySlot >= 0 ? m.PartySlot : i;
                if ((uint)slot >= 8u || m.IsDead)
                    continue;
                if (_heelEnd[slot] > world.NowSec)
                {
                    heelMask = heelMask.With(slot);
                    heelCount++;
                    if (_heelEnd[slot] < earliestHeelEnd)
                        earliestHeelEnd = _heelEnd[slot];
                }
                if (_flareEnd[slot] > world.NowSec)
                {
                    flareMask = flareMask.With(slot);
                    if (slot != selfSlot)
                    {
                        var flareStart = MathF.Max(world.NowSec, _flareEnd[slot] - SnapshotWindowSec);
                        sink.SubmitHazard(HazardSpec.Circle(
                            m.PosXZ, 15f, flareStart, _flareEnd[slot],
                            certainty: HazardCertainty.AllyOwnedDynamic, ownerEntityId: m.EntityId,
                            id: (uint)(71400 + slot), dangerWeight: 4f, actionId: AidAbsoluteAuthorityExpansion));
                    }
                    else
                    {
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.StayOutside,
                            TargetXZ = iceArenaCenter,
                            RadiusYalms = 15f,
                            Weight = 5f,
                            StartSec = world.NowSec,
                            EndSec = _flareEnd[slot],
                            IsMandatory = true
                        });
                    }
                }
                else if (_bootEnd[slot] > world.NowSec && bootCount < 4)
                {
                    if (m.EntityId == selfId || slot == selfSlot)
                        selfBootIdx = bootCount;
                    bootIds[bootCount] = m.EntityId;
                    bootPos[bootCount] = m.PosXZ;
                    bootPartyPos[bootCount] = m.PartyPosition;
                    bootSlots[bootCount] = slot;
                    bootEnd[bootCount] = _bootEnd[slot];
                    bootCount++;
                }
            }

            if (bootCount > 0)
            {
                if (selfHasFlare)
                {
                    for (var c = 0; c < bootCount; c++)
                    {
                        var hazStart = MathF.Max(world.NowSec, bootEnd[c] - SnapshotWindowSec);
                        sink.SubmitHazard(HazardSpec.Circle(
                            bootPos[c], 6f, hazStart, bootEnd[c],
                            HazardCertainty.DeterministicStatic, bootIds[c], AidAbsoluteAuthorityBoot ^ (uint)(c + 1),
                            dangerWeight: 3.0f, actionId: AidAbsoluteAuthorityBoot));
                    }
                }
                else if (selfBootIdx >= 0)
                {
                    sink.SubmitCombatHint(new CombatHintSpec
                    {
                        Kind = CombatHintKind.PersonalDamage,
                        TargetEntityId = selfId,
                        TargetPartyMask = PartyBitMask.All8 & ~flareMask,
                        ActionOrStatusId = AidAbsoluteAuthorityBoot,
                        TriggerAtSec = bootEnd[selfBootIdx],
                        Severity = 3,
                        HintCode = "stack_soak"
                    });
                    for (var c = 0; c < bootCount; c++)
                    {
                        if (c == selfBootIdx)
                            continue;
                        var hazStart = MathF.Max(world.NowSec, bootEnd[c] - SnapshotWindowSec);
                        sink.SubmitHazard(HazardSpec.Circle(
                            bootPos[c], 6f, hazStart, bootEnd[c],
                            HazardCertainty.DeterministicStatic, bootIds[c], AidAbsoluteAuthorityBoot ^ (uint)(c + 1),
                            dangerWeight: 2.5f, actionId: AidAbsoluteAuthorityBoot));
                    }
                }
                else if (bootCount == 1)
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.StackOnAlly,
                        TargetXZ = bootPos[0],
                        RadiusYalms = 4.8f,
                        TargetEntityId = bootIds[0],
                        TargetPartyMask = PartyBitMask.All8 & ~flareMask,
                        Weight = 5f,
                        StartSec = world.NowSec,
                        EndSec = bootEnd[0],
                        IsMandatory = true
                    });
                }
                else
                {
                    var stackSlots = default(SlotCandidateBuffer8);
                    var slotAllowed = PartyBitMask.All8 & ~flareMask;
                    var selfPosBit = world.Player.PartyPosition != PartyPosition.None
                        ? world.Player.PartyPosition.ToMask()
                        : PartyPositionMask.None;
                    var myBootIdx = -1;
                    var hasGrouping = false;
                    var earliestEnd = float.PositiveInfinity;
                    var groupingMode = isCheeseMode ? PartyGroupingMode.RoleSplit : PartyGroupingMode.LightParty;

                    for (var c = 0; c < bootCount; c++)
                    {
                        if (bootEnd[c] < earliestEnd)
                            earliestEnd = bootEnd[c];
                        if ((uint)bootSlots[c] < 8u && bootSlots[c] != selfSlot)
                            slotAllowed = slotAllowed.Without(bootSlots[c]);

                        PartyPositionMask groupMask;
                        var resolved = PartyGroupHelper.TryResolveCarrierGroupMask(
                            groupingMode, bootPartyPos[..bootCount], c, out groupMask);
                        if (!resolved && bootCount == 2)
                        {
                            var firstIsWest = bootPos[0].X <= bootPos[1].X;
                            if (isCheeseMode)
                            {
                                groupMask = (c == 0) == firstIsWest
                                    ? PartyGroupHelper.SupportsMask
                                    : PartyGroupHelper.DpsMask;
                            }
                            else
                            {
                                var isWestSlot = (c == 0) == firstIsWest;
                                groupMask = isWestSlot == g1West
                                    ? ChoreographyParsing.Group1Mask
                                    : ChoreographyParsing.Group2Mask;
                            }
                            resolved = true;
                        }
                        if (resolved)
                        {
                            hasGrouping = true;
                            if (selfPosBit != PartyPositionMask.None && (groupMask & selfPosBit) != PartyPositionMask.None)
                                myBootIdx = c;
                        }

                        stackSlots[c] = new SlotCandidateSpec
                        {
                            SlotIndex = (byte)c,
                            AnchorXZ = bootPos[c],
                            CoreRadiusYalms = 4.8f,
                            AllowedPositions = resolved ? groupMask : PartyPositionMask.All,
                            ForbiddenPartyMask = flareMask,
                            IsVitalSlot = true,
                            MinSoakers = 3,
                            MaxSoakers = 3
                        };
                    }

                    if (hasGrouping && myBootIdx >= 0)
                    {
                        for (var c = 0; c < bootCount; c++)
                        {
                            if (c == myBootIdx)
                                continue;
                            var hazStart = MathF.Max(world.NowSec, bootEnd[c] - SnapshotWindowSec);
                            sink.SubmitHazard(HazardSpec.Circle(
                                bootPos[c], 6f, hazStart, bootEnd[c],
                                HazardCertainty.DeterministicStatic, bootIds[c], AidAbsoluteAuthorityBoot ^ (uint)(c + 1),
                                dangerWeight: 2.5f, actionId: AidAbsoluteAuthorityBoot));
                        }
                    }

                    sink.SubmitSlotAssignment(new SlotAssignmentSpec
                    {
                        RuleId = AidAbsoluteAuthorityBoot,
                        StageIndex = 0,
                        Mode = SlotAssignmentMode.RoleBalancedPairStack,
                        SlotCount = (byte)bootCount,
                        Slots = stackSlots,
                        ResolveAtSec = earliestEnd,
                        AllowedPartyMask = slotAllowed
                    });
                }
            }

            if (heelCount > 0 && !selfHasFlare)
            {
                var foundPartner = false;
                var bestPos = world.Player.PosXZ;
                var bestId = 0UL;
                var bestPriority = int.MaxValue;
                var bestDistSq = float.MaxValue;

                for (var i = 0; i < world.Party.Length; i++)
                {
                    var p = world.Party[i];
                    var pSlot = p.PartySlot >= 0 ? p.PartySlot : i;
                    if (p.IsDead || p.EntityId == selfId || (uint)pSlot >= 8u)
                        continue;
                    if (flareMask.Has(pSlot))
                        continue;

                    var pHasHeel = heelMask.Has(pSlot);
                    // Heel holders pair with non-Heel non-Flare allies; non-Heel non-Flare allies stack onto a Heel holder.
                    if (!selfHasHeel && !pHasHeel)
                        continue;

                    var priority = selfHasHeel ? (pHasHeel ? 1 : 0) : 0;
                    var dSq = Vector2.DistanceSquared(world.Player.PosXZ, p.PosXZ);
                    if (priority < bestPriority || (priority == bestPriority && dSq < bestDistSq))
                    {
                        bestPriority = priority;
                        bestDistSq = dSq;
                        bestPos = p.PosXZ;
                        bestId = p.EntityId;
                        foundPartner = true;
                    }
                }

                if (foundPartner)
                {
                    var heelEnd = selfHasHeel ? _heelEnd[selfSlot] : earliestHeelEnd;
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.StackOnAlly,
                        TargetXZ = bestPos,
                        RadiusYalms = 1.5f,
                        TargetEntityId = bestId,
                        TargetPartyMask = PartyBitMask.All8 & ~flareMask,
                        Weight = 5f,
                        StartSec = world.NowSec,
                        EndSec = heelEnd,
                        IsMandatory = true
                    });
                }
            }
        }
    }

    // -------------------------------------------------------------------------
    // Wind of Change (East -90 deg / West +90 deg knockback, ignores immunities)
    // -------------------------------------------------------------------------
    private sealed class WindOfChangeComponent : EncounterComponent
    {
        private const float DefaultStatusDurationSec = 19.0f;
        private const float ActiveLeadSec = 4.0f;

        private readonly float[] _dirs = new float[8];
        private readonly bool[] _active = new bool[8];
        private readonly float[] _endSec = new float[8];
        private ulong _playerId;

        public WindOfChangeComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_active, 0, 8);
            Array.Clear(_dirs, 0, 8);
            Array.Clear(_endSec, 0, 8);
            _playerId = 0UL;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidLawsOfWind);
            sink.RegisterOwnedActionId(AidWindOfChange);
            // MissingLink headmarker accompanies TetherMissingLink (163u); claim it so AutoHazardSensor does not flood 8 fake circles.
            sink.RegisterOwnedHeadmarkerId(IconMissingLink);
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            float dir;
            if (status.StatusId == SidWestWindOfChange)
                dir = 90f * DegToRad;
            else if (status.StatusId == SidEastWindOfChange)
                dir = -90f * DegToRad;
            else
                return;

            var slot = actor.PartySlot;
            if ((uint)slot < 8u)
            {
                // combat-log-v1 StatusApplied omits RemainingSec (0f); fall back to the actual 19s debuff duration instead of 1s.
                var dur = status.RemainingSec > 1.0f && float.IsFinite(status.RemainingSec)
                    ? status.RemainingSec
                    : DefaultStatusDurationSec;
                _dirs[slot] = dir;
                _active[slot] = true;
                _endSec[slot] = nowSec + dur;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidWindOfChange)
                return;
            if (cast.TargetEntityId != 0UL && _playerId != 0UL && cast.TargetEntityId != _playerId)
                return;
            Array.Clear(_active, 0, 8);
            Array.Clear(_endSec, 0, 8);
        }

        public override void Update(in EncounterWorldView world)
        {
            _playerId = world.Player.EntityId;
            for (var i = 0; i < 8; i++)
            {
                if (_active[i] && _endSec[i] > 0f && world.NowSec > _endSec[i] + 0.75f)
                {
                    _active[i] = false;
                    _endSec[i] = 0f;
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var slot = world.PlayerSlot;
            if ((uint)slot >= 8u || !_active[slot])
                return;
            var endSec = MathF.Max(world.NowSec + 0.15f, _endSec[slot]);
            var startSec = MathF.Max(world.NowSec, endSec - ActiveLeadSec);
            sink.SubmitKinematicsOverride(new KinematicsSpec
            {
                Kind = KinematicsKind.Knockback,
                OriginXZ = world.Player.PosXZ,
                DirectionRad = _dirs[slot],
                DistanceYalms = 20f,
                StartSec = startSec,
                EndSec = endSec,
                IsRadial = false,
                ImmuneCanNegate = false,
                TargetPartyMask = PartyBitMask.FromSlot(slot)
            });
        }
    }

    // -------------------------------------------------------------------------
    // Radical Shift spread (41040): 9.7s cast on narrow split platforms needs 2.5s active lead + end pad.
    // -------------------------------------------------------------------------
    private sealed class RadicalShiftSpreadComponent : EncounterComponent
    {
        private const int MaxEntries = 16;
        private const float SpreadRadiusWithHitbox = 5.5f;
        private const float ActiveLeadSec = 2.5f;

        private struct Entry
        {
            public bool Active;
            public ulong CasterId;
            public ulong TargetId;
            public float EndSec;
        }

        private readonly Entry[] _entries = new Entry[MaxEntries];

        public RadicalShiftSpreadComponent(EncounterModule module) : base(module) { }

        public override void Reset() => Array.Clear(_entries, 0, MaxEntries);

        public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(AidRadicalShiftAoe);

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidRadicalShiftAoe)
                return;
            var targetId = cast.TargetEntityId != 0UL ? cast.TargetEntityId : caster.CastTargetId;
            if (targetId == 0UL)
                return;
            var endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 9.7f) + 0.30f;
            for (var i = 0; i < MaxEntries; i++)
            {
                if (_entries[i].Active && _entries[i].CasterId == caster.EntityId)
                {
                    _entries[i].TargetId = targetId;
                    _entries[i].EndSec = endSec;
                    return;
                }
            }
            for (var i = 0; i < MaxEntries; i++)
            {
                if (!_entries[i].Active)
                {
                    _entries[i] = new Entry { Active = true, CasterId = caster.EntityId, TargetId = targetId, EndSec = endSec };
                    return;
                }
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidRadicalShiftAoe)
                return;
            ClearByCaster(caster.EntityId);
        }

        public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidRadicalShiftAoe)
                return;
            ClearByCaster(caster.EntityId);
        }

        public override void OnActorDeath(in EncounterActor actor, float nowSec) => ClearByActor(actor.EntityId);

        public override void OnActorDestroyed(in EncounterActor actor, float nowSec) => ClearByActor(actor.EntityId);

        private void ClearByCaster(ulong casterId)
        {
            for (var i = 0; i < MaxEntries; i++)
            {
                if (_entries[i].Active && _entries[i].CasterId == casterId)
                    _entries[i].Active = false;
            }
        }

        private void ClearByActor(ulong actorId)
        {
            for (var i = 0; i < MaxEntries; i++)
            {
                if (_entries[i].Active && (_entries[i].CasterId == actorId || _entries[i].TargetId == actorId))
                    _entries[i].Active = false;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = 0; i < MaxEntries; i++)
            {
                if (_entries[i].Active && world.NowSec > _entries[i].EndSec + 0.5f)
                    _entries[i].Active = false;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var selfId = world.Player.EntityId;
            for (var i = 0; i < MaxEntries; i++)
            {
                if (!_entries[i].Active)
                    continue;
                ref readonly var e = ref _entries[i];
                if (e.TargetId == selfId)
                    continue;
                if (!world.TryFindActor(e.TargetId, out var tgt) || tgt.IsDead)
                    continue;
                var endSec = MathF.Max(world.NowSec + 0.15f, e.EndSec);
                var startSec = MathF.Max(world.NowSec, endSec - ActiveLeadSec);
                sink.SubmitHazard(HazardSpec.Circle(
                    tgt.PosXZ,
                    SpreadRadiusWithHitbox,
                    startSec,
                    endSec,
                    HazardCertainty.AllyOwnedDynamic,
                    tgt.EntityId,
                    AidRadicalShiftAoe ^ (uint)(i + 1),
                    dangerWeight: 3.5f,
                    actionId: AidRadicalShiftAoe));
            }
        }
    }

    // -------------------------------------------------------------------------
    // Virtual Shift Earth: Flying, Towers 1/2, GravityPillar, GravityRay, Meteors, WeightyBlow LoS
    // -------------------------------------------------------------------------
    private sealed class VirtualShiftEarthComponent : EncounterComponent
    {
        private const int MaxTowers = 8;
        private const int MaxBoulders = 8;
        private const int MaxBaits = 8;
        private const int MaxPendingIcons = 8;
        private const float UntetherLingerSec = 0.5f;

        private struct GravityPillarEntry
        {
            public bool Active;
            public ulong TargetId;
            public Vector2 PosXZ;
            public float EndSec;
        }

        private struct GravityRayEntry
        {
            public bool Active;
            public ulong TargetId;
            public Vector2 PosXZ;
            public float EndSec;
        }

        private struct PendingIcon
        {
            public ulong TargetId;
            public uint IconId;
            public float EndSec;
        }

        private readonly Ex71EncounterScript _script;
        private readonly bool[] _flying = new bool[8];
        private readonly Vector2[] _towers = new Vector2[MaxTowers];
        private int _towerCount;
        private float _towerEndSec;
        private bool _isTowerWave2;
        private byte _towerForbiddenMask;

        private readonly GravityPillarEntry[] _pillars = new GravityPillarEntry[MaxBaits];
        private int _pillarCount;

        private readonly GravityRayEntry[] _rays = new GravityRayEntry[MaxBaits];
        private int _rayCount;

        private readonly PendingIcon[] _pendingIcons = new PendingIcon[MaxPendingIcons];
        private int _pendingIconCount;

        private readonly ulong[] _pendingMeteorClearIds = new ulong[MaxBaits];
        private int _pendingMeteorClearCount;

        private byte _activeMeteorMask;
        private int _numPlacedMeteors;
        private float _meteorEndSec;

        private readonly ulong[] _boulderIds = new ulong[MaxBoulders];
        private readonly Vector2[] _boulderPos = new Vector2[MaxBoulders];
        private int _boulderCount;
        private ulong _currentShelterBoulderId;
        private bool _weightyBlowActive;
        private float _weightyBlowEndSec;
        private bool _hasWeightyBlowOriginWest;
        private Vector2 _weightyBlowOriginWest;
        private bool _hasWeightyBlowOriginEast;
        private Vector2 _weightyBlowOriginEast;

        public VirtualShiftEarthComponent(Ex71EncounterScript module) : base(module)
        {
            _script = module;
        }

        public override void Reset()
        {
            Array.Clear(_flying, 0, 8);
            _towerCount = 0;
            _towerEndSec = 0f;
            _isTowerWave2 = false;
            _towerForbiddenMask = 0;
            _pillarCount = 0;
            _rayCount = 0;
            _pendingIconCount = 0;
            _pendingMeteorClearCount = 0;
            _activeMeteorMask = 0;
            _numPlacedMeteors = 0;
            _meteorEndSec = 0f;
            _boulderCount = 0;
            _currentShelterBoulderId = 0UL;
            _weightyBlowActive = false;
            _weightyBlowEndSec = 0f;
            _hasWeightyBlowOriginWest = false;
            _hasWeightyBlowOriginEast = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidLawsOfEarth);
            sink.RegisterOwnedActionId(AidLawsOfEarthBurst);
            sink.RegisterOwnedActionId(AidLawsOfEarthBigBurst);
            sink.RegisterOwnedActionId(AidLawsOfEarthBigBurst2);
            sink.RegisterOwnedActionId(AidGravitationalEmpire);
            sink.RegisterOwnedActionId(AidGravityPillar);
            sink.RegisterOwnedActionId(AidGravityRay);
            sink.RegisterOwnedActionId(AidMeteorImpact);
            sink.RegisterOwnedActionId(AidMeteorImpactPlatform);
            sink.RegisterOwnedActionId(AidMeteorImpactFall);
            sink.RegisterOwnedActionId(AidWeightyBlow);
            sink.RegisterOwnedActionId(AidWeightyBlowAoe);
            sink.RegisterOwnedActionId(AidWeightyBlowDestroy);
            sink.RegisterOwnedHeadmarkerId(IconGravityPillar);
            sink.RegisterOwnedHeadmarkerId(IconGravityRay);
            sink.RegisterOwnedHeadmarkerId(IconMeteorImpact);
            sink.RegisterOwnedTetherId(TetherGravityRay);
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidGravitationalAnomaly && (uint)actor.PartySlot < 8u)
                _flying[actor.PartySlot] = true;
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidGravitationalAnomaly && (uint)actor.PartySlot < 8u)
                _flying[actor.PartySlot] = false;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidLegitimateForceFirstR || cast.ActionId == AidLegitimateForceFirstL)
            {
                // Critical phase gate: Wind-phase LegitimateForce MUST NOT spawn Earth Wave 1 towers (71500).
                if (_script.IsEarthPhase && _towerCount == 0 && _boulderCount == 0 && _numPlacedMeteors == 0 && !_isTowerWave2)
                    InitTowersWave1(nowSec + 13f);
            }
            else if (cast.ActionId == AidLawsOfEarth)
            {
                _script.IsEarthPhase = true;
                InitTowersWave1(nowSec + 18f);
            }
            else if (cast.ActionId == AidGravitationalEmpire)
            {
                _script.IsEarthPhase = true;
                InitTowersWave2(nowSec + 8.8f);
            }
            else if (cast.ActionId == AidGravityPillar)
            {
                if (_pillarCount < MaxBaits)
                {
                    _pillars[_pillarCount++] = new GravityPillarEntry
                    {
                        Active = true,
                        TargetId = cast.TargetEntityId,
                        PosXZ = cast.LocationXZ,
                        EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 8f
                    };
                }
            }
            else if (cast.ActionId == AidWeightyBlow)
            {
                _weightyBlowActive = true;
                _weightyBlowEndSec = nowSec + 14.5f;
            }
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId != TetherGravityRay)
                return;
            // Bidirectional tether resolution: handle both player->boss and boss/helper->player directions.
            ulong targetId;
            Vector2 targetPos;
            if (IsPartyActor(in source))
            {
                targetId = source.EntityId;
                targetPos = source.PosXZ;
                if ((uint)source.PartySlot < 8u)
                    _towerForbiddenMask |= (byte)(1 << source.PartySlot);
            }
            else if (tether.TargetEntityId != 0UL)
            {
                targetId = tether.TargetEntityId;
                targetPos = source.PosXZ;
            }
            else
            {
                return;
            }

            for (var i = 0; i < _rayCount; i++)
            {
                if (_rays[i].TargetId == targetId)
                {
                    _rays[i].Active = true;
                    _rays[i].PosXZ = targetPos;
                    _rays[i].EndSec = nowSec + 8.5f;
                    return;
                }
            }
            if (_rayCount < MaxBaits)
                _rays[_rayCount++] = new GravityRayEntry { Active = true, TargetId = targetId, PosXZ = targetPos, EndSec = nowSec + 8.5f };
        }

        public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId != 0u && tether.TetherId != TetherGravityRay)
                return;
            // Linger GravityRay for 0.5s (capped at original EndSec) because TetherBroken arrives ~150ms before ActionEffect 41005.
            var lingerEnd = nowSec + UntetherLingerSec;
            for (var i = 0; i < _rayCount; i++)
            {
                var matches = _rays[i].TargetId == source.EntityId
                    || (tether.TargetEntityId != 0UL && _rays[i].TargetId == tether.TargetEntityId);
                if (matches && _rays[i].EndSec > lingerEnd)
                    _rays[i].EndSec = lingerEnd;
            }
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId is not (IconMeteorImpact or IconGravityPillar or IconGravityRay))
                return;
            var targetId = targetEntityId != 0UL ? targetEntityId : actor.EntityId;
            if (targetId != 0UL && targetId != actor.EntityId)
            {
                if (_pendingIconCount < MaxPendingIcons)
                    _pendingIcons[_pendingIconCount++] = new PendingIcon { TargetId = targetId, IconId = iconId, EndSec = nowSec + 6.1f };
                return;
            }
            var slot = actor.PartySlot;
            if ((uint)slot >= 8u)
                return;
            if (iconId == IconMeteorImpact)
            {
                _activeMeteorMask |= (byte)(1 << slot);
                _meteorEndSec = nowSec + 6.1f;
            }
            else
            {
                _towerForbiddenMask |= (byte)(1 << slot);
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidLawsOfEarthBurst:
                    _towerCount = 0;
                    _towerForbiddenMask = 0;
                    break;
                case AidGravityPillar:
                    for (var i = _pillarCount - 1; i >= 0; i--)
                    {
                        if (_pillars[i].TargetId == cast.TargetEntityId)
                        {
                            for (var j = i; j < _pillarCount - 1; j++)
                                _pillars[j] = _pillars[j + 1];
                            _pillars[--_pillarCount] = default;
                        }
                    }
                    break;
                case AidGravityRay:
                    for (var i = _rayCount - 1; i >= 0; i--)
                    {
                        if (_rays[i].TargetId == cast.TargetEntityId)
                        {
                            for (var j = i; j < _rayCount - 1; j++)
                                _rays[j] = _rays[j + 1];
                            _rays[--_rayCount] = default;
                        }
                    }
                    break;
                case AidMeteorImpactPlatform:
                    EnqueueMeteorClear(cast.TargetEntityId);
                    _numPlacedMeteors++;
                    AddBoulder(caster.EntityId, caster.PosXZ);
                    break;
                case AidMeteorImpactFall:
                    EnqueueMeteorClear(cast.TargetEntityId);
                    break;
                case AidWeightyBlowDestroy:
                    RemoveBoulder(caster.EntityId, caster.PosXZ);
                    break;
                case AidWeightyBlowAoe:
                    _weightyBlowEndSec = MathF.Max(_weightyBlowEndSec, nowSec + 3.2f);
                    if (caster.PosXZ.X < 100f)
                    {
                        _hasWeightyBlowOriginWest = true;
                        _weightyBlowOriginWest = caster.PosXZ;
                    }
                    else
                    {
                        _hasWeightyBlowOriginEast = true;
                        _weightyBlowOriginEast = caster.PosXZ;
                    }
                    break;
                case AidWorldShatterP1:
                    _script.IsEarthPhase = false;
                    _towerCount = 0;
                    _boulderCount = 0;
                    _currentShelterBoulderId = 0UL;
                    _weightyBlowActive = false;
                    _hasWeightyBlowOriginWest = false;
                    _hasWeightyBlowOriginEast = false;
                    _activeMeteorMask = 0;
                    _pendingIconCount = 0;
                    _pendingMeteorClearCount = 0;
                    _numPlacedMeteors = 0;
                    _isTowerWave2 = false;
                    break;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _pendingIconCount - 1; i >= 0; i--)
            {
                if (world.TryFindPartySlot(_pendingIcons[i].TargetId, out var slot) && (uint)slot < 8u)
                {
                    if (_pendingIcons[i].IconId == IconMeteorImpact)
                    {
                        _activeMeteorMask |= (byte)(1 << slot);
                        _meteorEndSec = MathF.Max(_meteorEndSec, _pendingIcons[i].EndSec);
                    }
                    else
                    {
                        _towerForbiddenMask |= (byte)(1 << slot);
                    }
                    _pendingIcons[i] = _pendingIcons[--_pendingIconCount];
                }
                else if (world.NowSec > _pendingIcons[i].EndSec + 0.5f)
                {
                    _pendingIcons[i] = _pendingIcons[--_pendingIconCount];
                }
            }
            for (var i = _pendingMeteorClearCount - 1; i >= 0; i--)
            {
                if (world.TryFindPartySlot(_pendingMeteorClearIds[i], out var slot) && (uint)slot < 8u)
                    _activeMeteorMask = (byte)(_activeMeteorMask & ~(1 << slot));
                _pendingMeteorClearIds[i] = _pendingMeteorClearIds[--_pendingMeteorClearCount];
            }

            if (_towerCount > 0 && world.NowSec > _towerEndSec + 0.5f)
                _towerCount = 0;
            for (var i = _rayCount - 1; i >= 0; i--)
            {
                if (!_rays[i].Active || world.NowSec > _rays[i].EndSec + 0.25f)
                {
                    for (var j = i; j < _rayCount - 1; j++)
                        _rays[j] = _rays[j + 1];
                    _rays[--_rayCount] = default;
                }
            }
            if (_activeMeteorMask != 0 && world.NowSec > _meteorEndSec + 0.5f)
                _activeMeteorMask = 0;
            if (_weightyBlowActive && (_boulderCount == 0 || world.NowSec > _weightyBlowEndSec + 1f))
            {
                _weightyBlowActive = false;
                _currentShelterBoulderId = 0UL;
            }

            for (var i = 0; i < _pillarCount; i++)
            {
                if (world.TryFindActor(_pillars[i].TargetId, out var a))
                {
                    _pillars[i].PosXZ = a.PosXZ;
                    if ((uint)a.PartySlot < 8u)
                        _towerForbiddenMask |= (byte)(1 << a.PartySlot);
                }
            }
            for (var i = 0; i < _rayCount; i++)
            {
                if (world.TryFindActor(_rays[i].TargetId, out var a))
                {
                    _rays[i].PosXZ = a.PosXZ;
                    if ((uint)a.PartySlot < 8u)
                        _towerForbiddenMask |= (byte)(1 << a.PartySlot);
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var selfSlot = world.PlayerSlot;
            var g1West = _script.IsGroup1West();
            var towerOpt = Module.ActiveStrategy.GetOption("earth.towers", "lp_sides");
            var useClockPriority = string.Equals(towerOpt, "clock_priority", StringComparison.OrdinalIgnoreCase);

            // Defer tower soak slot assignment until the active LegitimateForce first half-arena cleave resolves,
            // preventing vital tower slots on the cleaved side from pulling players into 40990/40992.
            var cleaveActive = _script.LegitimateForceFirstEndSec > 0f && _script.LegitimateForceFirstEndSec + 0.25f > world.NowSec;
            if (!cleaveActive && _towerCount > 0 && (selfSlot < 0 || (_towerForbiddenMask & (1 << selfSlot)) == 0))
            {
                var slots = default(SlotCandidateBuffer8);
                for (var i = 0; i < _towerCount && i < 8; i++)
                {
                    var isWestTower = _towers[i].X < EarthMidpoint.X;
                    var sideMask = isWestTower == g1West
                        ? ChoreographyParsing.Group1Mask
                        : ChoreographyParsing.Group2Mask;
                    slots[i] = new SlotCandidateSpec
                    {
                        SlotIndex = (byte)i,
                        AnchorXZ = _towers[i],
                        CoreRadiusYalms = 2f,
                        AllowedPositions = useClockPriority ? PartyPositionMask.All : sideMask,
                        ForbiddenPartyMask = new PartyBitMask(_towerForbiddenMask),
                        IsVitalSlot = true,
                        MinSoakers = 1,
                        MaxSoakers = 1
                    };
                }
                sink.SubmitSlotAssignment(new SlotAssignmentSpec
                {
                    RuleId = 71500u,
                    StageIndex = (byte)(_isTowerWave2 ? 1 : 0),
                    Mode = SlotAssignmentMode.PriorityQueue,
                    SlotCount = (byte)Math.Min(_towerCount, 8),
                    Slots = slots,
                    ResolveAtSec = _towerEndSec,
                    AllowedPartyMask = new PartyBitMask((byte)(~_towerForbiddenMask)),
                    IsSingleSoakerTowerSet = true
                });
            }

            for (var i = 0; i < _pillarCount; i++)
            {
                ref readonly var p = ref _pillars[i];
                if (!p.Active)
                    continue;
                var pillarStart = MathF.Max(world.NowSec, p.EndSec - SnapshotWindowSec);
                sink.SubmitHazard(HazardSpec.Circle(
                    p.PosXZ, 10f, pillarStart, p.EndSec,
                    certainty: p.TargetId == world.Player.EntityId ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic,
                    ownerEntityId: p.TargetId, id: (uint)(71520 + i), dangerWeight: 4f, actionId: AidGravityPillar));
            }

            if (_rayCount > 0 && world.HasPrimaryBoss)
            {
                var bossPos = world.PrimaryBoss.PosXZ;
                for (var i = 0; i < _rayCount; i++)
                {
                    if (!_rays[i].Active || world.NowSec > _rays[i].EndSec)
                        continue;
                    var facing = MechanicsMath.FacingBetween(bossPos, _rays[i].PosXZ);
                    var rayStart = MathF.Max(world.NowSec, _rays[i].EndSec - SnapshotWindowSec);
                    sink.SubmitHazard(HazardSpec.Cone(
                        bossPos, facing, 50f, 30f * DegToRad, rayStart, _rays[i].EndSec,
                        certainty: _rays[i].TargetId == world.Player.EntityId ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic,
                        ownerEntityId: _rays[i].TargetId, id: (uint)(71540 + i), dangerWeight: 4f, actionId: AidGravityRay));
                }
            }

            if (_activeMeteorMask != 0 && (uint)selfSlot < 8u && (_activeMeteorMask & (1 << selfSlot)) != 0)
            {
                var isFlying = _flying[selfSlot];
                var onPlat = IsOnEarthPlatform(world.Player.PosXZ);
                if (isFlying)
                {
                    // Players with Gravitational Anomaly (3770) resolve 41008 in the middle and must NOT drop boulders on side platforms.
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = EarthMidpoint,
                        RadiusYalms = onPlat ? 3f : 3.5f,
                        Weight = onPlat ? 5f : 3f,
                        StartSec = world.NowSec,
                        EndSec = _meteorEndSec,
                        IsMandatory = onPlat
                    });
                }
                else if (!onPlat && _numPlacedMeteors < 8)
                {
                    var pos = world.Player.PartyPosition;
                    var g1Sign = g1West ? -8f : 8f;
                    var side = IsGroup1Position(pos)
                        ? g1Sign
                        : (IsGroup2Position(pos) ? -g1Sign : (world.Player.PosXZ.X < EarthMidpoint.X ? -8f : 8f));
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = EarthMidpoint + new Vector2(side, 0f),
                        RadiusYalms = 3f,
                        Weight = 5f,
                        StartSec = world.NowSec,
                        EndSec = _meteorEndSec,
                        IsMandatory = true
                    });
                }
            }

            if (_weightyBlowActive && _boulderCount > 0)
            {
                var onWest = world.Player.PosXZ.X < EarthMidpoint.X;
                var origin = onWest
                    ? (_hasWeightyBlowOriginWest ? _weightyBlowOriginWest : new Vector2(92f, 79.5f))
                    : (_hasWeightyBlowOriginEast ? _weightyBlowOriginEast : new Vector2(108f, 79.5f));

                var nextIdx = SelectNextShelterBoulderIndex(world.Player.PosXZ, onWest);
                if (nextIdx >= 0)
                {
                    _currentShelterBoulderId = _boulderIds[nextIdx];
                    var blockers = default(LineOfSightBlockerBuffer16);
                    blockers[0] = new LineOfSightBlocker(_boulderPos[nextIdx], 1.5f);

                    sink.SubmitLineOfSightShelter(new LineOfSightShelterSpec
                    {
                        Id = 71560u,
                        Mode = LineOfSightMode.Radial,
                        OriginXZ = origin,
                        MaxRangeYalms = 40f,
                        StartSec = world.NowSec,
                        EndSec = _weightyBlowEndSec,
                        SafeInsideHitbox = false,
                        BlockersImpassable = true,
                        DangerWeight = 5f,
                        Blockers = blockers,
                        BlockerCount = 1
                    });
                }
            }
        }

        private int SelectNextShelterBoulderIndex(Vector2 playerPos, bool onWest)
        {
            var useSideFilter = false;
            var minZ = float.MaxValue;
            for (var i = 0; i < _boulderCount; i++)
            {
                if ((_boulderPos[i].X < EarthMidpoint.X) == onWest)
                {
                    useSideFilter = true;
                    if (_boulderPos[i].Y < minZ)
                        minZ = _boulderPos[i].Y;
                }
            }
            if (!useSideFilter)
            {
                for (var i = 0; i < _boulderCount; i++)
                {
                    if (_boulderPos[i].Y < minZ)
                        minZ = _boulderPos[i].Y;
                }
            }

            // Restrict to the front-most surviving row (smallest Z band) so we never skip row 3 for row 4.
            var rowMaxZ = minZ + 4.0f;
            var bestIdx = -1;
            var bestDistSq = float.MaxValue;
            var bestX = float.MaxValue;
            for (var i = 0; i < _boulderCount; i++)
            {
                if (useSideFilter && (_boulderPos[i].X < EarthMidpoint.X) != onWest)
                    continue;
                if (_boulderPos[i].Y > rowMaxZ)
                    continue;
                if (_currentShelterBoulderId != 0UL && _boulderIds[i] == _currentShelterBoulderId)
                    return i;
                var dSq = Vector2.DistanceSquared(playerPos, _boulderPos[i]);
                if (dSq < bestDistSq - 0.25f || (MathF.Abs(dSq - bestDistSq) <= 0.25f && _boulderPos[i].X < bestX))
                {
                    bestDistSq = dSq;
                    bestX = _boulderPos[i].X;
                    bestIdx = i;
                }
            }
            return bestIdx;
        }

        private void EnqueueMeteorClear(ulong targetEntityId)
        {
            if (targetEntityId != 0UL && _pendingMeteorClearCount < MaxBaits)
                _pendingMeteorClearIds[_pendingMeteorClearCount++] = targetEntityId;
        }

        private void InitTowersWave1(float endSec)
        {
            _isTowerWave2 = false;
            _towerForbiddenMask = 0;
            _towerEndSec = endSec;
            _towerCount = 0;
            for (var sx = -1; sx <= 1; sx += 2)
                for (var sz = -1; sz <= 1; sz += 2)
                    for (var dx = -1; dx <= 1; dx += 2)
                        _towers[_towerCount++] = EarthMidpoint + new Vector2(sx * 8f + dx * 2f, sz * 6f);
        }

        private void InitTowersWave2(float endSec)
        {
            _isTowerWave2 = true;
            _towerForbiddenMask = 0;
            _towerEndSec = endSec;
            _towerCount = 0;
            for (var sx = -1; sx <= 1; sx += 2)
                for (var sz = -1; sz <= 1; sz += 2)
                    _towers[_towerCount++] = EarthMidpoint + new Vector2(sx * 8f, sz * 5f);
        }

        private void AddBoulder(ulong id, Vector2 pos)
        {
            if (_boulderCount < MaxBoulders)
            {
                _boulderIds[_boulderCount] = id;
                _boulderPos[_boulderCount] = pos;
                _boulderCount++;
            }
        }

        private void RemoveBoulder(ulong id, Vector2 posXZ)
        {
            var matchIdx = -1;
            for (var i = _boulderCount - 1; i >= 0; i--)
            {
                if (_boulderIds[i] == id)
                {
                    matchIdx = i;
                    break;
                }
            }
            if (matchIdx < 0)
            {
                // Coordinate fallback if destruction caster ID ever differs from meteor placement caster ID.
                var bestDistSq = 1.5f * 1.5f;
                for (var i = _boulderCount - 1; i >= 0; i--)
                {
                    var dSq = Vector2.DistanceSquared(_boulderPos[i], posXZ);
                    if (dSq <= bestDistSq)
                    {
                        bestDistSq = dSq;
                        matchIdx = i;
                    }
                }
            }
            if (matchIdx >= 0)
            {
                if (_boulderIds[matchIdx] == _currentShelterBoulderId)
                    _currentShelterBoulderId = 0UL;
                for (var j = matchIdx; j < _boulderCount - 1; j++)
                {
                    _boulderIds[j] = _boulderIds[j + 1];
                    _boulderPos[j] = _boulderPos[j + 1];
                }
                _boulderCount--;
            }
        }
    }

    // -------------------------------------------------------------------------
    // Ice Mechanics: LawsOfIce (icon 554 / AID 41014), Rush tethers, IceDart, RaisedTribute
    // -------------------------------------------------------------------------
    private sealed class IceMechanicsComponent : EncounterComponent
    {
        private const int MaxRush = 8;
        private const int MaxIceDarts = 4;
        private const float IceDartUntetherLingerSec = 0.5f;

        private struct RushEntry
        {
            public bool Active;
            public ulong SourceId;
            public ulong TargetId;
            public Vector2 SourcePosXZ;
            public Vector2 TargetPosXZ;
            public bool Tethered;
            public bool Unstretched;
            public float EndSec;
        }

        private struct IceDartEntry
        {
            public ulong TargetId;
            public float EndSec;
        }

        private readonly Ex71EncounterScript _script;
        private bool _lawsOfIcePending;
        private readonly ulong[] _pendingLawsOfIceIds = new ulong[8];
        private int _pendingLawsOfIceCount;
        private float _lawsOfIceEndSec;
        private ulong _selfEntityId;

        private readonly RushEntry[] _rushes = new RushEntry[MaxRush];
        private int _rushCount;

        private readonly IceDartEntry[] _iceDarts = new IceDartEntry[MaxIceDarts];
        private int _iceDartCount;
        private byte _iceDartMask;

        private ulong _raisedTributeSourceId;
        private ulong _raisedTributeTargetId;
        private float _raisedTributeEndSec;

        public IceMechanicsComponent(Ex71EncounterScript module) : base(module)
        {
            _script = module;
        }

        public override void Reset()
        {
            _lawsOfIcePending = false;
            _pendingLawsOfIceCount = 0;
            Array.Clear(_pendingLawsOfIceIds, 0, 8);
            _lawsOfIceEndSec = 0f;
            _selfEntityId = 0UL;
            _rushCount = 0;
            Array.Clear(_rushes, 0, MaxRush);
            _iceDartCount = 0;
            Array.Clear(_iceDarts, 0, MaxIceDarts);
            _iceDartMask = 0;
            _raisedTributeSourceId = 0UL;
            _raisedTributeTargetId = 0UL;
            _raisedTributeEndSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidLawsOfIce);
            sink.RegisterOwnedActionId(AidLawsOfIceAoe);
            sink.RegisterOwnedActionId(AidRushFirst);
            sink.RegisterOwnedActionId(AidRushSecond);
            sink.RegisterOwnedActionId(AidRushFirstAoe);
            sink.RegisterOwnedActionId(AidRushSecondAoe);
            sink.RegisterOwnedActionId(AidRushFirstFail);
            sink.RegisterOwnedActionId(AidRushSecondFail);
            sink.RegisterOwnedActionId(AidShatter);
            sink.RegisterOwnedActionId(AidIceDart);
            sink.RegisterOwnedActionId(AidRaisedTribute);
            sink.RegisterOwnedHeadmarkerId(IconLawsOfIce);
            sink.RegisterOwnedHeadmarkerId(IconRaisedTribute);
            sink.RegisterOwnedTetherId(TetherRushShort);
            sink.RegisterOwnedTetherId(TetherIceDart);
            sink.RegisterOwnedTetherId(TetherRushLong);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId == IconLawsOfIce)
            {
                var targetId = EncounterWorldView.ResolveIconTargetEntityId(in actor, targetEntityId);
                if (targetId == 0UL)
                    return;
                _lawsOfIceEndSec = MathF.Max(_lawsOfIceEndSec, nowSec + 4.2f);
                if (actor.IsLocalPlayer && targetId == actor.EntityId)
                {
                    _lawsOfIcePending = true;
                    return;
                }
                for (var i = 0; i < _pendingLawsOfIceCount; i++)
                {
                    if (_pendingLawsOfIceIds[i] == targetId)
                        return;
                }
                if (_pendingLawsOfIceCount < _pendingLawsOfIceIds.Length)
                    _pendingLawsOfIceIds[_pendingLawsOfIceCount++] = targetId;
            }
            else if (iconId == IconRaisedTribute)
            {
                var targetId = EncounterWorldView.ResolveIconTargetEntityId(in actor, targetEntityId);
                var isHostileSource = actor.EntityId != 0UL
                    && actor.EntityId != targetId
                    && !IsPartyActor(in actor);
                _raisedTributeSourceId = isHostileSource ? actor.EntityId : 0UL;
                _raisedTributeTargetId = targetId;
                _raisedTributeEndSec = nowSec + 6.1f;
            }
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (actor.IsLocalPlayer && (status.StatusId == SidFreezingUp || status.StatusId == SidDeepFreeze))
                _lawsOfIcePending = false;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidRushFirst or AidRushSecond)
            {
                var end = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 10f) + 0.2f;
                var idx = FindRush(caster.EntityId);
                if (idx < 0 && _rushCount < MaxRush)
                {
                    _rushes[_rushCount++] = new RushEntry
                    {
                        Active = true,
                        SourceId = caster.EntityId,
                        SourcePosXZ = caster.PosXZ,
                        Tethered = false,
                        EndSec = end
                    };
                }
            }
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId is TetherRushShort or TetherRushLong)
            {
                var idx = FindRush(source.EntityId);
                if (idx < 0)
                {
                    if (_rushCount >= MaxRush)
                        return;
                    idx = _rushCount++;
                    _rushes[idx] = new RushEntry { Active = true, SourceId = source.EntityId, EndSec = nowSec + 12f };
                }
                _rushes[idx].TargetId = tether.TargetEntityId;
                _rushes[idx].Tethered = true;
                _rushes[idx].Unstretched = tether.TetherId == TetherRushShort;
            }
            else if (tether.TetherId == TetherIceDart)
            {
                ulong targetId;
                if (IsPartyActor(in source))
                {
                    targetId = source.EntityId;
                    if ((uint)source.PartySlot < 8u)
                        _iceDartMask |= (byte)(1 << source.PartySlot);
                }
                else if (tether.TargetEntityId != 0UL)
                {
                    targetId = tether.TargetEntityId;
                }
                else
                {
                    return;
                }

                var endSec = nowSec + 7f;
                for (var i = 0; i < _iceDartCount; i++)
                {
                    if (_iceDarts[i].TargetId == targetId)
                    {
                        _iceDarts[i].EndSec = endSec;
                        return;
                    }
                }
                if (_iceDartCount < MaxIceDarts)
                    _iceDarts[_iceDartCount++] = new IceDartEntry { TargetId = targetId, EndSec = endSec };
            }
        }

        public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId == 0u || tether.TetherId is TetherRushShort or TetherRushLong)
            {
                var idx = FindRush(source.EntityId);
                if (idx >= 0)
                {
                    _rushes[idx].Tethered = false;
                    _rushes[idx].Unstretched = false;
                    _rushes[idx].TargetId = 0UL;
                }
            }
            if (tether.TetherId == 0u || tether.TetherId == TetherIceDart)
            {
                var lingerEnd = nowSec + IceDartUntetherLingerSec;
                for (var i = 0; i < _iceDartCount; i++)
                {
                    var matches = _iceDarts[i].TargetId == source.EntityId
                        || (tether.TargetEntityId != 0UL && _iceDarts[i].TargetId == tether.TargetEntityId);
                    if (matches && _iceDarts[i].EndSec > lingerEnd)
                        _iceDarts[i].EndSec = lingerEnd;
                }
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidRushFirstAoe or AidRushSecondAoe or AidRushFirstFail or AidRushSecondFail)
            {
                var idx = FindRush(caster.EntityId);
                if (idx >= 0)
                    RemoveRushAt(idx);
            }
            else if (cast.ActionId == AidIceDart)
            {
                if (cast.TargetEntityId != 0UL)
                {
                    for (var i = _iceDartCount - 1; i >= 0; i--)
                    {
                        if (_iceDarts[i].TargetId == cast.TargetEntityId)
                        {
                            RemoveIceDartAt(i);
                            break;
                        }
                    }
                }
                else
                {
                    _iceDartCount = 0;
                    _iceDartMask = 0;
                }
            }
            else if (cast.ActionId == AidRaisedTribute)
            {
                _raisedTributeSourceId = 0UL;
                _raisedTributeTargetId = 0UL;
            }
            else if (cast.ActionId == AidLawsOfIceAoe)
            {
                if (cast.TargetEntityId == 0UL || (_selfEntityId != 0UL && cast.TargetEntityId == _selfEntityId))
                    _lawsOfIcePending = false;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            _selfEntityId = world.Player.EntityId;
            if (_pendingLawsOfIceCount > 0)
            {
                for (var i = 0; i < _pendingLawsOfIceCount; i++)
                {
                    if (_pendingLawsOfIceIds[i] == _selfEntityId)
                    {
                        _lawsOfIcePending = true;
                        break;
                    }
                }
                _pendingLawsOfIceCount = 0;
            }
            if (_lawsOfIcePending && world.NowSec > _lawsOfIceEndSec + 0.5f)
                _lawsOfIcePending = false;

            byte dartMask = 0;
            for (var i = _iceDartCount - 1; i >= 0; i--)
            {
                if (world.NowSec > _iceDarts[i].EndSec + 0.5f)
                {
                    RemoveIceDartAt(i);
                    continue;
                }
                if (world.TryFindPartySlot(_iceDarts[i].TargetId, out var slot) && (uint)slot < 8u)
                    dartMask |= (byte)(1 << slot);
            }
            _iceDartMask = dartMask;

            if (_raisedTributeTargetId != 0UL && world.NowSec > _raisedTributeEndSec + 0.5f)
            {
                _raisedTributeSourceId = 0UL;
                _raisedTributeTargetId = 0UL;
            }

            for (var i = _rushCount - 1; i >= 0; i--)
            {
                if (!_rushes[i].Active || world.NowSec > _rushes[i].EndSec + 0.5f)
                {
                    RemoveRushAt(i);
                    continue;
                }
                if (world.TryFindActor(_rushes[i].SourceId, out var src))
                    _rushes[i].SourcePosXZ = src.PosXZ;
                if (_rushes[i].Tethered && world.TryFindActor(_rushes[i].TargetId, out var dst))
                    _rushes[i].TargetPosXZ = dst.PosXZ;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_lawsOfIcePending)
            {
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Freezing,
                    OriginXZ = world.Player.PosXZ,
                    StartSec = world.NowSec,
                    EndSec = _lawsOfIceEndSec,
                    TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8
                });
            }

            var selfId = world.Player.EntityId;
            for (var i = 0; i < _rushCount; i++)
            {
                ref readonly var r = ref _rushes[i];
                var rushStart = MathF.Max(world.NowSec, r.EndSec - SnapshotWindowSec);
                if (!r.Tethered)
                {
                    sink.SubmitHazard(HazardSpec.Circle(r.SourcePosXZ, 8f, rushStart, r.EndSec, id: (uint)(71600 + i), dangerWeight: 4f, actionId: AidRushFirstAoe));
                }
                else
                {
                    var facing = MechanicsMath.FacingBetween(r.SourcePosXZ, r.TargetPosXZ);
                    sink.SubmitHazard(HazardSpec.Rect(
                        r.SourcePosXZ, facing, 80f, 2f, rushStart, r.EndSec,
                        certainty: r.TargetId == selfId ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic,
                        ownerEntityId: r.TargetId, id: (uint)(71600 + i), dangerWeight: 4f, actionId: AidRushFirstAoe));

                    if (r.TargetId == selfId)
                    {
                        var safe = ComputeRushSafeSpot(r.SourcePosXZ, world.Player.PosXZ, _script.DestroyedIceBridgeMask);
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.PointAnchor,
                            TargetXZ = safe,
                            RadiusYalms = 1f,
                            Weight = 5f,
                            StartSec = world.NowSec,
                            EndSec = r.EndSec,
                            IsMandatory = true
                        });
                    }
                }
            }

            for (var i = 0; i < _iceDartCount; i++)
            {
                ref readonly var dart = ref _iceDarts[i];
                if (!world.TryFindActor(dart.TargetId, out var dartTarget))
                    continue;
                var dartStart = MathF.Max(world.NowSec, dart.EndSec - SnapshotWindowSec);
                sink.SubmitHazard(HazardSpec.Circle(
                    dartTarget.PosXZ, 16f, dartStart, dart.EndSec,
                    certainty: dart.TargetId == selfId ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.AllyOwnedDynamic,
                    ownerEntityId: dart.TargetId, id: (uint)(71620 + i), dangerWeight: 4f, actionId: AidIceDart));
            }

            if (_raisedTributeTargetId != 0UL && world.TryFindActor(_raisedTributeTargetId, out var rtTarget))
            {
                Vector2 originXZ;
                if (_raisedTributeSourceId != 0UL
                    && world.TryFindActor(_raisedTributeSourceId, out var rtSrc)
                    && rtSrc.EntityId != rtTarget.EntityId
                    && !IsPartyActor(in rtSrc))
                {
                    originXZ = rtSrc.PosXZ;
                }
                else
                {
                    originXZ = world.HasPrimaryBoss ? world.PrimaryBoss.PosXZ : new Vector2(100f, 80f);
                }

                var selfSlot = world.PlayerSlot;
                var selfHasIceDart = selfSlot >= 0 && (_iceDartMask & (1 << selfSlot)) != 0;
                if (rtTarget.EntityId == selfId)
                {
                    sink.SubmitCombatHint(new CombatHintSpec
                    {
                        Kind = CombatHintKind.PersonalDamage,
                        TargetEntityId = selfId,
                        TargetPartyMask = PartyBitMask.All8 & ~new PartyBitMask(_iceDartMask),
                        ActionOrStatusId = AidRaisedTribute,
                        TriggerAtSec = _raisedTributeEndSec,
                        Severity = 3,
                        HintCode = "raised_tribute_target"
                    });
                }
                else if (selfHasIceDart)
                {
                    var facing = MechanicsMath.FacingBetween(originXZ, rtTarget.PosXZ);
                    var rtStart = MathF.Max(world.NowSec, _raisedTributeEndSec - SnapshotWindowSec);
                    sink.SubmitHazard(HazardSpec.Rect(
                        originXZ, facing, 80f, 4f, rtStart, _raisedTributeEndSec,
                        certainty: HazardCertainty.AllyOwnedDynamic, ownerEntityId: rtTarget.EntityId,
                        id: 71630u, dangerWeight: 4f, actionId: AidRaisedTribute));
                }
                else
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.LineStack,
                        OriginXZ = originXZ,
                        TargetXZ = rtTarget.PosXZ,
                        RadiusYalms = 4f,
                        LengthYalms = 80f,
                        MinAlongYalms = 1.5f,
                        TargetEntityId = rtTarget.EntityId,
                        TargetPartyMask = PartyBitMask.All8 & ~new PartyBitMask(_iceDartMask),
                        Weight = 4.5f,
                        StartSec = world.NowSec,
                        EndSec = _raisedTributeEndSec,
                        IsMandatory = true
                    });
                }
            }
        }

        private static Vector2 ComputeRushSafeSpot(Vector2 sourcePos, Vector2 playerPos, byte destroyedBridgeMask)
        {
            var safeSide = sourcePos.X > ArenaCenterXZ.X ? -1f : 1f;
            var offX = MathF.Abs(sourcePos.X - ArenaCenterXZ.X);
            var desiredPos = sourcePos.Y > 110f
                ? ArenaCenterXZ + new Vector2(safeSide * (offX < 6f ? 15f : 10f), -19f)
                : ArenaCenterXZ + new Vector2(safeSide * 15f, sourcePos.Y < 96f ? -2f : 9f);

            // Check Ice-arena island connectivity via intact bridges (bits 0..1 = West bridges, bits 2..3 = East bridges).
            var playerIsland = ClassifyIceIsland(playerPos);
            var targetIsland = ClassifyIceIsland(desiredPos);
            if (playerIsland == targetIsland)
                return desiredPos;

            var westConnected = (destroyedBridgeMask & 0x03) != 0x03;
            var eastConnected = (destroyedBridgeMask & 0x0C) != 0x0C;
            var canLeavePlayer = playerIsland switch
            {
                0 => westConnected,
                2 => eastConnected,
                _ => true
            };
            var canReachTarget = targetIsland switch
            {
                0 => westConnected,
                2 => eastConnected,
                _ => true
            };
            if (canLeavePlayer && canReachTarget)
                return desiredPos;

            // Opposite outer island is cut off by destroyed bridges; stretch to the farthest reachable point on our reachable island(s).
            var stretchZ = sourcePos.Y > 95f ? 81.5f : 108.5f;
            if (playerIsland == 0)
            {
                if (westConnected)
                    return new Vector2(100f, sourcePos.Y > 100f ? 91.5f : 108.5f);
                return new Vector2(88f, stretchZ);
            }
            if (playerIsland == 2)
            {
                if (eastConnected)
                    return new Vector2(100f, sourcePos.Y > 100f ? 91.5f : 108.5f);
                return new Vector2(112f, stretchZ);
            }
            if (westConnected && sourcePos.X >= ArenaCenterXZ.X)
                return new Vector2(88f, stretchZ);
            if (eastConnected && sourcePos.X <= ArenaCenterXZ.X)
                return new Vector2(112f, stretchZ);
            return new Vector2(100f, sourcePos.Y > 100f ? 91.5f : 108.5f);
        }

        private static int ClassifyIceIsland(Vector2 pos)
        {
            if (pos.X <= 93f) return 0; // West outer strip
            if (pos.X >= 107f) return 2; // East outer strip
            return 1; // Center island
        }

        private void RemoveIceDartAt(int idx)
        {
            for (var j = idx; j < _iceDartCount - 1; j++)
                _iceDarts[j] = _iceDarts[j + 1];
            _iceDarts[--_iceDartCount] = default;
        }

        private int FindRush(ulong sourceId)
        {
            for (var i = 0; i < _rushCount; i++)
            {
                if (_rushes[i].SourceId == sourceId)
                    return i;
            }
            return -1;
        }

        private void RemoveRushAt(int idx)
        {
            for (var j = idx; j < _rushCount - 1; j++)
                _rushes[j] = _rushes[j + 1];
            _rushes[--_rushCount] = default;
        }
    }

    // -------------------------------------------------------------------------
    // Dimensional Distortion (P2 Exaflare: radius 6, step 8.5, interval 1.1s, 5 explosions)
    // -------------------------------------------------------------------------
    private sealed class DimensionalDistortionComponent : EncounterComponent
    {
        private const int MaxLines = 12;

        private struct ExaLine
        {
            public Vector2 NextPosXZ;
            public Vector2 AdvanceXZ;
            public float NextSec;
            public int ExplosionsLeft;
        }

        private readonly ExaLine[] _lines = new ExaLine[MaxLines];
        private int _count;

        public DimensionalDistortionComponent(EncounterModule module) : base(module) { }

        public override void Reset() => _count = 0;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidDimensionalDistortion);
            sink.RegisterOwnedActionId(AidDimensionalDistortionFirst);
            sink.RegisterOwnedActionId(AidDimensionalDistortionRest);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidDimensionalDistortionFirst || _count >= MaxLines)
                return;
            var dir = MechanicsMath.DirectionFromFacing(cast.RotationRad);
            _lines[_count++] = new ExaLine
            {
                NextPosXZ = caster.PosXZ,
                AdvanceXZ = dir * 8.5f,
                NextSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f,
                ExplosionsLeft = 5
            };
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is not (AidDimensionalDistortionFirst or AidDimensionalDistortionRest))
                return;
            for (var i = 0; i < _count; i++)
            {
                if (Vector2.DistanceSquared(_lines[i].NextPosXZ, caster.PosXZ) <= 1.5f * 1.5f)
                {
                    _lines[i].NextPosXZ = caster.PosXZ + _lines[i].AdvanceXZ;
                    _lines[i].NextSec = nowSec + 1.1f;
                    _lines[i].ExplosionsLeft--;
                    if (_lines[i].ExplosionsLeft <= 0)
                        RemoveAt(i);
                    return;
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_lines[i].ExplosionsLeft <= 0 || world.NowSec > _lines[i].NextSec + 2.5f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                ref readonly var line = ref _lines[i];
                var h0Start = MathF.Max(world.NowSec, line.NextSec - SnapshotWindowSec);
                var h0 = HazardSpec.Circle(line.NextPosXZ, 6f, h0Start, line.NextSec, id: (uint)(71700 + i), dangerWeight: 4f, isTrailingWave: true, actionId: AidDimensionalDistortionFirst);
                sink.SubmitHazard(in h0);
                if (line.ExplosionsLeft >= 2)
                {
                    var h1 = HazardSpec.Circle(line.NextPosXZ + line.AdvanceXZ, 6f, line.NextSec, line.NextSec + 1.1f, id: (uint)(71720 + i), dangerWeight: 3f, isTrailingWave: true, actionId: AidDimensionalDistortionRest);
                    sink.SubmitFutureHazard(in h1);
                }
                if (line.ExplosionsLeft >= 3)
                {
                    var h2 = HazardSpec.Circle(line.NextPosXZ + line.AdvanceXZ * 2f, 6f, line.NextSec + 1.1f, line.NextSec + 2.2f, id: (uint)(71740 + i), dangerWeight: 2f, isTrailingWave: true, actionId: AidDimensionalDistortionRest);
                    sink.SubmitFutureHazard(in h2);
                }
            }
        }

        private void RemoveAt(int idx)
        {
            for (var j = idx; j < _count - 1; j++)
                _lines[j] = _lines[j + 1];
            _lines[--_count] = default;
        }
    }

    // -------------------------------------------------------------------------
    // P2 Mechanics: TyrannysGraspTowers, DyingMemory, RoyalBanishment wild charge
    // -------------------------------------------------------------------------
    private sealed class P2MechanicsComponent : EncounterComponent
    {
        private struct TowerEntry
        {
            public ulong CasterId;
            public Vector2 PosXZ;
            public float EndSec;
        }

        private readonly TowerEntry[] _towers = new TowerEntry[4];
        private int _towerCount;
        private readonly ulong[] _takenTowerEntityIds = new ulong[4];
        private int _takenTowerEntityCount;
        private byte _takenTowerMask;

        private bool _royalBanishmentActive;
        private ulong _royalBanishmentTargetId;
        private float _royalBanishmentEndSec;

        public P2MechanicsComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _towerCount = 0;
            _takenTowerEntityCount = 0;
            _takenTowerMask = 0;
            _royalBanishmentActive = false;
            _royalBanishmentTargetId = 0UL;
            _royalBanishmentEndSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidAuthorityEternalP2);
            sink.RegisterOwnedActionId(AidTyrannysGrasp);
            sink.RegisterOwnedActionId(AidTyrannysGraspTower1);
            sink.RegisterOwnedActionId(AidTyrannysGraspTower2);
            sink.RegisterOwnedActionId(AidDyingMemory);
            sink.RegisterOwnedActionId(AidDyingMemoryLast);
            sink.RegisterOwnedActionId(AidRoyalBanishment);
            sink.RegisterOwnedActionId(AidRoyalBanishmentAoe);
            sink.RegisterOwnedActionId(AidRoyalBanishmentLast);
            sink.RegisterOwnedHeadmarkerId(IconRadicalShift);
            sink.RegisterOwnedHeadmarkerId(IconRoyalBanishmentFirst);
            sink.RegisterOwnedHeadmarkerId(IconRoyalBanishmentLast);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidTyrannysGraspTower1 or AidTyrannysGraspTower2)
            {
                if (_towerCount < _towers.Length)
                {
                    _towers[_towerCount++] = new TowerEntry
                    {
                        CasterId = caster.EntityId,
                        PosXZ = cast.LocationXZ,
                        EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6.2f
                    };
                }
            }
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId == IconRoyalBanishmentFirst || iconId == IconRoyalBanishmentLast)
            {
                _royalBanishmentActive = true;
                _royalBanishmentTargetId = targetEntityId != 0UL ? targetEntityId : actor.EntityId;
                _royalBanishmentEndSec = nowSec + 9.5f;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidTyrannysGraspTower1 or AidTyrannysGraspTower2)
            {
                for (var i = 0; i < _towerCount; i++)
                {
                    if (_towers[i].CasterId == caster.EntityId)
                    {
                        for (var j = i; j < _towerCount - 1; j++)
                            _towers[j] = _towers[j + 1];
                        _towerCount--;
                        break;
                    }
                }
                if (cast.TargetEntityId != 0UL && _takenTowerEntityCount < _takenTowerEntityIds.Length)
                    _takenTowerEntityIds[_takenTowerEntityCount++] = cast.TargetEntityId;
                if (_towerCount == 0)
                {
                    _takenTowerEntityCount = 0;
                    _takenTowerMask = 0;
                }
            }
            else if (cast.ActionId == AidRoyalBanishmentLast)
            {
                _royalBanishmentActive = false;
                _royalBanishmentTargetId = 0UL;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _towerCount - 1; i >= 0; i--)
            {
                if (world.NowSec > _towers[i].EndSec + 0.5f)
                {
                    for (var j = i; j < _towerCount - 1; j++)
                        _towers[j] = _towers[j + 1];
                    _towerCount--;
                }
            }
            if (_towerCount == 0)
            {
                _takenTowerEntityCount = 0;
                _takenTowerMask = 0;
            }
            else if (_takenTowerEntityCount > 0)
            {
                for (var i = 0; i < _takenTowerEntityCount; i++)
                {
                    if (world.TryFindPartySlot(_takenTowerEntityIds[i], out var s) && (uint)s < 8u)
                        _takenTowerMask |= (byte)(1 << s);
                }
            }
            if (_royalBanishmentActive && world.NowSec > _royalBanishmentEndSec + 0.5f)
                _royalBanishmentActive = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_towerCount > 0)
            {
                var selfSlot = world.PlayerSlot;
                var selfIsEligibleTank = world.Player.Role == JobRole.Tank
                    && (selfSlot < 0 || (_takenTowerMask & (1 << selfSlot)) == 0);
                var count = Math.Min(_towerCount, 8);

                if (!selfIsEligibleTank)
                {
                    // Non-tanks and already-soaked tanks must stay clear of the 4y tankbuster towers.
                    for (var i = 0; i < count; i++)
                    {
                        var tEnd = MathF.Max(_towers[i].EndSec, world.NowSec + 0.15f);
                        var tStart = MathF.Max(world.NowSec, tEnd - 0.5f);
                        sink.SubmitHazard(HazardSpec.Circle(
                            _towers[i].PosXZ, 4f, tStart, tEnd,
                            HazardCertainty.DeterministicStatic, id: 71810u + (uint)i, dangerWeight: 4.5f, actionId: AidTyrannysGraspTower1));
                    }
                }
                else
                {
                    var slots = default(SlotCandidateBuffer8);
                    var hasSplitLR = count == 2 && MathF.Abs(_towers[0].PosXZ.X - _towers[1].PosXZ.X) > 1f;
                    var firstIsWest = count >= 2 && _towers[0].PosXZ.X <= _towers[1].PosXZ.X;
                    for (var i = 0; i < count; i++)
                    {
                        var pref = hasSplitLR
                            ? ((i == 0) == firstIsWest ? PartyPosition.MT : PartyPosition.ST)
                            : PartyPosition.None;
                        slots[i] = new SlotCandidateSpec
                        {
                            SlotIndex = (byte)i,
                            AnchorXZ = _towers[i].PosXZ,
                            CoreRadiusYalms = 4f,
                            PreferredPosition = pref,
                            AllowedPositions = PartyPositionMask.Tanks,
                            ForbiddenPartyMask = new PartyBitMask(_takenTowerMask),
                            IsVitalSlot = true
                        };
                    }
                    sink.SubmitSlotAssignment(new SlotAssignmentSpec
                    {
                        RuleId = 71800u,
                        StageIndex = 0,
                        Mode = SlotAssignmentMode.PriorityQueue,
                        SlotCount = (byte)count,
                        Slots = slots,
                        ResolveAtSec = _towers[0].EndSec,
                        AllowedPartyMask = new PartyBitMask((byte)(~_takenTowerMask)),
                        IsSingleSoakerTowerSet = true
                    });
                }
            }

            if (_royalBanishmentActive && world.TryFindActor(_royalBanishmentTargetId, out var target))
            {
                if (target.EntityId == world.Player.EntityId)
                {
                    sink.SubmitCombatHint(new CombatHintSpec
                    {
                        Kind = CombatHintKind.PersonalDamage,
                        TargetEntityId = target.EntityId,
                        TargetPartyMask = PartyBitMask.All8,
                        ActionOrStatusId = AidRoyalBanishmentAoe,
                        TriggerAtSec = _royalBanishmentEndSec,
                        Severity = 3,
                        HintCode = "royal_banishment_target"
                    });
                }
                else
                {
                    var srcPos = world.HasPrimaryBoss ? world.PrimaryBoss.PosXZ : new Vector2(100f, 80f);
                    var dir = MechanicsMath.NormalizeOrDefault(target.PosXZ - srcPos, new Vector2(0f, 1f));
                    var dist = Vector2.Distance(srcPos, target.PosXZ);
                    var goalPos = world.Player.Role == JobRole.Tank
                        ? srcPos + (dir * MathF.Max(2.5f, dist * 0.45f))
                        : target.PosXZ;

                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = goalPos,
                        RadiusYalms = 2.5f,
                        TargetEntityId = target.EntityId,
                        Weight = 5f,
                        StartSec = world.NowSec,
                        EndSec = _royalBanishmentEndSec,
                        IsMandatory = true
                    });
                }
            }
        }
    }
}
