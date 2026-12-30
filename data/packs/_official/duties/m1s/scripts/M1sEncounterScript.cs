using System;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.M1s;

/// <summary>
/// AAC Light-heavyweight M1 (Savage) - Black Cat (M1S).
/// Territory 1226, CFC 986. Complete zero-alloc mechanics translated from BossModReborn.
/// </summary>
public sealed class M1sEncounterScript : EcsEncounterModule
{
    public const string Key = "m1s";
    public const uint MapTerritoryId = 1226u;
    public static readonly Vector2 ArenaCenterXZ = new(100f, 100f);
    public const float ArenaHalfExtentYalms = 20f;
    private const float DegToRad = MathF.PI / 180f;

    internal const ushort ModIdTileCutouts = 10;
    internal const short ModPrioTileCutouts = 20;

    // Object IDs (BMR M01SBlackCatEnums.cs)
    public const uint OidBoss = 0x4329u;
    public const uint OidCopyCat = 0x432Au;
    public const uint OidLeapTarget = 0x432Bu;
    public const uint OidSoulshade = 0x432Cu;

    // Action IDs (BMR M01SBlackCatEnums.cs)
    public const uint AidBiscuitMaker = 38037u;
    public const uint AidBiscuitMakerSecond = 38038u;
    public const uint AidBloodyScratch = 38036u;
    public const uint AidNineLives = 37985u;
    public const uint AidSoulshade = 37986u;
    public const uint AidSoulshadeActivate = 37987u;

    public const uint AidQuadrupleCrossingFirst = 37948u;
    public const uint AidQuadrupleCrossingProtean = 37951u;
    public const uint AidQuadrupleCrossingAoe = 37952u;
    public const uint AidLeapingQuadrupleCrossingBossR = 38959u;
    public const uint AidLeapingQuadrupleCrossingBossL = 37975u;
    public const uint AidLeapingQuadrupleCrossingBossProtean = 37979u;
    public const uint AidLeapingQuadrupleCrossingBossAoe = 37980u;
    public const uint AidLeapingQuadrupleCrossingShadeR = 38995u;
    public const uint AidLeapingQuadrupleCrossingShadeL = 38009u;
    public const uint AidLeapingQuadrupleCrossingShadeProtean = 38013u;
    public const uint AidLeapingQuadrupleCrossingShadeAoe = 38014u;

    public const uint AidOneTwoPawBossRL = 37942u;
    public const uint AidOneTwoPawBossAoeRFirst = 37943u;
    public const uint AidOneTwoPawBossAoeLSecond = 37944u;
    public const uint AidOneTwoPawBossLR = 37945u;
    public const uint AidOneTwoPawBossAoeRSecond = 37946u;
    public const uint AidOneTwoPawBossAoeLFirst = 37947u;
    public const uint AidOneTwoPawShadeRL = 37988u;
    public const uint AidOneTwoPawShadeAoeRFirst = 37989u;
    public const uint AidOneTwoPawShadeAoeLSecond = 37990u;
    public const uint AidOneTwoPawShadeLR = 37991u;
    public const uint AidOneTwoPawShadeAoeRSecond = 37992u;
    public const uint AidOneTwoPawShadeAoeLFirst = 37993u;

    public const uint AidLeapingOneTwoPawBossLRL = 37965u;
    public const uint AidLeapingOneTwoPawBossLLR = 37966u;
    public const uint AidLeapingOneTwoPawBossRRL = 37967u;
    public const uint AidLeapingOneTwoPawBossRLR = 37968u;
    public const uint AidLeapingOneTwoPawBossAoeRFirst = 37970u;
    public const uint AidLeapingOneTwoPawBossAoeLSecond = 37971u;
    public const uint AidLeapingOneTwoPawBossAoeRSecond = 37973u;
    public const uint AidLeapingOneTwoPawBossAoeLFirst = 37974u;
    public const uint AidLeapingOneTwoPawShadeLRL = 37999u;
    public const uint AidLeapingOneTwoPawShadeLLR = 38000u;
    public const uint AidLeapingOneTwoPawShadeRRL = 38001u;
    public const uint AidLeapingOneTwoPawShadeRLR = 38002u;
    public const uint AidLeapingOneTwoPawShadeAoeRFirst = 38004u;
    public const uint AidLeapingOneTwoPawShadeAoeLSecond = 38005u;
    public const uint AidLeapingOneTwoPawShadeAoeRSecond = 38007u;
    public const uint AidLeapingOneTwoPawShadeAoeLFirst = 38008u;

    public const uint AidQuadrupleSwipeBossAoe = 37982u;
    public const uint AidDoubleSwipeBossAoe = 37984u;
    public const uint AidQuadrupleSwipeShadeAoe = 38016u;
    public const uint AidDoubleSwipeShadeAoe = 38018u;

    public const uint AidTempestuousTearTargetSelect = 34722u;
    public const uint AidTempestuousTearAoe = 38020u;
    public const uint AidNailchipperAoe = 38022u;

    public const uint AidMouserTelegraphFirst = 37955u;
    public const uint AidMouserTelegraphSecond = 39276u;
    public const uint AidMouser = 37956u;
    public const uint AidMouserTileDamage = 38054u;
    public const uint AidMouserEnrage = 39822u;

    public const uint AidElevateAndEviscerateKnockback = 37958u;
    public const uint AidElevateAndEviscerateKnockbackAoe = 37959u;
    public const uint AidElevateAndEviscerateHit = 37960u;
    public const uint AidElevateAndEviscerateHitAoe = 37961u;
    public const uint AidElevateAndEviscerateShockwave = 37962u;
    public const uint AidElevateAndEviscerateImpactKnockback = 39251u;
    public const uint AidElevateAndEviscerateImpactHit = 39252u;

    public const uint AidGrimalkinGaleShockwaveAoe = 37964u;
    public const uint AidGrimalkinGaleSpreadAoe = 39812u;
    public const uint AidOvershadowTargetSelect = 26708u;
    public const uint AidOvershadowAoe = 38040u;
    public const uint AidSplinteringNails = 38041u;
    public const uint AidSplinteringNailsAoe = 38042u;

    public const uint AidRainingCatsFirst = 39611u;
    public const uint AidRainingCatsMid = 39612u;
    public const uint AidRainingCatsLast = 39613u;
    public const uint AidRainingCatsTether = 38045u;
    public const uint AidRainingCatsStack = 38047u;

    public const uint AidPredaceousPounceTelegraphCharge1 = 38026u;
    public const uint AidPredaceousPounceTelegraphCircle1 = 38027u;
    public const uint AidPredaceousPounceTelegraphCharge2 = 38028u;
    public const uint AidPredaceousPounceTelegraphCircle2 = 38029u;
    public const uint AidPredaceousPounceTelegraphCharge3 = 38030u;
    public const uint AidPredaceousPounceTelegraphCircle3 = 38031u;
    public const uint AidPredaceousPounceTelegraphCharge4 = 38032u;
    public const uint AidPredaceousPounceTelegraphCircle4 = 38033u;
    public const uint AidPredaceousPounceTelegraphCharge5 = 38034u;
    public const uint AidPredaceousPounceTelegraphCircle5 = 38035u;
    public const uint AidPredaceousPounceTelegraphCharge6 = 39632u;
    public const uint AidPredaceousPounceTelegraphCircle6 = 39633u;
    public const uint AidPredaceousPounceJumpFirst = 39635u;
    public const uint AidPredaceousPounceJumpRest = 38024u;
    public const uint AidPredaceousPounceCharge1 = 39704u;
    public const uint AidPredaceousPounceCircle1 = 39709u;
    public const uint AidPredaceousPounceCharge2 = 39270u;
    public const uint AidPredaceousPounceCircle2 = 38025u;

    // Status IDs (CN Lumina verified)
    public const uint SidSlashingResDown = 3130u;

    // Headmarker / Icon IDs
    public const uint IconBiscuitMaker = 218u;
    public const uint IconElevateAndEviscerate = 538u;
    public const uint IconGrimalkinGale = 376u;
    public const uint IconNailchipper = 244u;

    // Tether IDs
    public const uint TetherSoulshade = 102u;
    public const uint TetherLeap = 12u;
    public const uint TetherRainingCats = 89u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public M1sEncounterScript()
        : base(ArenaBoundsSpec.Rect(ArenaCenterXZ, ArenaHalfExtentYalms, ArenaHalfExtentYalms))
    {
        RegisterComponents();
    }

    public override void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(ArenaBoundsSpec.Rect(ArenaCenterXZ, ArenaHalfExtentYalms, ArenaHalfExtentYalms));

        b.CombatHint(CombatHintKind.TankSwap, actionId: AidBiscuitMaker, severity: 5, hintCode: "tank_swap");
        b.CombatHint(CombatHintKind.TankBuster, actionId: AidBiscuitMakerSecond, severity: 4, hintCode: "biscuit_maker_2");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidBloodyScratch, severity: 3, hintCode: "bloody_scratch");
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
        var arena = new M1sArenaChangesComponent(this);
        var pounce = new M1sPredaceousPounceComponent(this);
        var overshadow = new LineStackComponent(this, 0u, AidOvershadowAoe, lengthYalms: 100f, halfWidthYalms: 2.5f, durationSec: 5.1f, castActionId: AidOvershadowTargetSelect, minStackSize: 7);
        var elevate = new M1sElevateAndEviscerateComponent(this, arena, overshadow);
        var rainingCats = new M1sRainingCatsComponent(this);

        ActivatePersistentComponent(arena);
        ActivatePersistentComponent(new M1sQuadrupleCrossingComponent(this));
        ActivatePersistentComponent(pounce);
        ActivatePersistentComponent(new M1sOneTwoPawComponent(this, pounce));
        ActivatePersistentComponent(new M1sMouserComponent(this));
        ActivatePersistentComponent(elevate);
        ActivatePersistentComponent(new M1sSplinteringNailsComponent(this, elevate));
        ActivatePersistentComponent(rainingCats);

        ActivatePersistentComponent(new StackWithCastComponent(this, AidDoubleSwipeBossAoe, 5f, isDonutStack: false, donutInnerRadiusYalms: 0f, minSize: 4, maxSize: 4, groupingMode: PartyGroupingMode.LightParty));
        ActivatePersistentComponent(new StackWithCastComponent(this, AidQuadrupleSwipeBossAoe, 4f, isDonutStack: false, donutInnerRadiusYalms: 0f, minSize: 2, maxSize: 2, groupingMode: PartyGroupingMode.PartnerPairs));
        ActivatePersistentComponent(new StackWithCastComponent(this, AidDoubleSwipeShadeAoe, 5f, isDonutStack: false, donutInnerRadiusYalms: 0f, minSize: 4, maxSize: 4, groupingMode: PartyGroupingMode.LightParty));
        ActivatePersistentComponent(new StackWithCastComponent(this, AidQuadrupleSwipeShadeAoe, 4f, isDonutStack: false, donutInnerRadiusYalms: 0f, minSize: 2, maxSize: 2, groupingMode: PartyGroupingMode.PartnerPairs));
        ActivatePersistentComponent(new LineStackComponent(this, 0u, AidTempestuousTearAoe, lengthYalms: 100f, halfWidthYalms: 3f, durationSec: 5f, castActionId: AidTempestuousTearTargetSelect, minStackSize: 4, groupingMode: PartyGroupingMode.LightParty));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, AidNailchipperAoe, 5f, suppressHeadmarkerId: IconNailchipper));
        ActivatePersistentComponent(new KnockbackComponent(this, AidGrimalkinGaleShockwaveAoe, 21f, isRadial: true, ignoreImmunity: true, isDrawIn: false));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, AidGrimalkinGaleSpreadAoe, 5f, suppressHeadmarkerId: IconGrimalkinGale));
        ActivatePersistentComponent(overshadow);
    }

    internal static Vector2 DirectionFromFacing(float facingRad) => new(MathF.Sin(facingRad), MathF.Cos(facingRad));

    internal static float FacingFromDirection(Vector2 dir) => MathF.Atan2(dir.X, dir.Y);

    internal static int CellIndex(Vector2 pos)
    {
        var dx = pos.X - ArenaCenterXZ.X;
        var dz = pos.Y - ArenaCenterXZ.Y;
        return (CoordinateIndex(dz) << 2) | CoordinateIndex(dx);
    }

    private static int CoordinateIndex(float coord) => coord switch
    {
        < -10f => 0,
        < 0f => 1,
        < 10f => 2,
        _ => 3
    };

    internal static Vector2 CellCenter(int index)
    {
        var x = -15f + 10f * (index & 3);
        var z = -15f + 10f * (index >> 2);
        return new Vector2(ArenaCenterXZ.X + x, ArenaCenterXZ.Y + z);
    }

    internal static bool IsInsideDefaultArena(Vector2 pos) =>
        MathF.Abs(pos.X - ArenaCenterXZ.X) <= ArenaHalfExtentYalms
        && MathF.Abs(pos.Y - ArenaCenterXZ.Y) <= ArenaHalfExtentYalms;

    /// <summary>
    /// Tracks the 4x4 grid of breakable floor tiles via MapEffect and updates ArenaBoundsSpec cutouts.
    /// </summary>
    private sealed class M1sArenaChangesComponent : EncounterComponent
    {
        private const uint StateDamaged = 0x00020001u;
        private const uint StateDestroyed = 0x00200010u;
        private const uint StateRepairDestroyed = 0x01000004u;
        private const uint StateRepairDamaged = 0x00800004u;
        private const uint StateRepairShort = 0x00080004u;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public ushort DamagedMask;
        public ushort DestroyedMask;

        public M1sArenaChangesComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            DamagedMask = 0;
            DestroyedMask = 0;
            if (Module is M1sEncounterScript script)
                script.ClearArenaModifierSynced(ModIdTileCutouts);
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidBiscuitMaker);
            sink.RegisterOwnedActionId(AidBiscuitMakerSecond);
            sink.RegisterOwnedHeadmarkerId(IconBiscuitMaker);
            sink.RegisterOwnedActionId(AidNineLives);
            sink.RegisterOwnedActionId(AidSoulshade);
            sink.RegisterOwnedActionId(AidSoulshadeActivate);
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if (mapEffect.Index > 0x0Fu)
                return;

            var bit = (ushort)(1u << mapEffect.Index);
            switch (mapEffect.State)
            {
                case StateDamaged:
                    DamagedMask |= bit;
                    break;
                case StateDestroyed:
                    DamagedMask &= (ushort)~bit;
                    DestroyedMask |= bit;
                    break;
                case StateRepairDestroyed:
                case StateRepairDamaged:
                case StateRepairShort:
                    DamagedMask &= (ushort)~bit;
                    DestroyedMask &= (ushort)~bit;
                    break;
                default:
                    return;
            }
            UpdateBounds();
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidGrimalkinGaleSpreadAoe)
            {
                DamagedMask = 0;
                DestroyedMask = 0;
                UpdateBounds();
            }
        }

        private void UpdateBounds()
        {
            if (Module is not M1sEncounterScript script)
                return;

            if (DestroyedMask == 0 || DestroyedMask == 0xFFFF)
            {
                script.ClearArenaModifierSynced(ModIdTileCutouts);
                return;
            }

            Span<ArenaCutout> cutouts = stackalloc ArenaCutout[ArenaBoundsSpec.MaxCutouts];
            var count = 0;
            for (var i = 0; i < 16; i++)
            {
                if ((DestroyedMask & (1u << i)) != 0u)
                    cutouts[count++] = ArenaCutout.Rect(CellCenter(i), 5f, 5f);
            }

            var bounds = ArenaBoundsSpec.CustomMultiDiff(
                ArenaCenterXZ,
                ArenaHalfExtentYalms,
                ArenaHalfExtentYalms,
                cutouts[..count],
                rotationRad: 0f,
                edgeInsetYalms: ArenaBoundsSpec.DefaultEdgeInsetYalms);
            script.SetArenaModifierSynced(ModIdTileCutouts, ModPrioTileCutouts, ArenaModifierOp.ReplaceOuter, in bounds);
        }
    }

    /// <summary>
    /// Tracks Quadruple Crossing (normal, leaping boss, and leaping shade) protean baits and follow-up cones.
    /// </summary>
    private sealed class M1sQuadrupleCrossingComponent : EncounterComponent
    {
        private struct QueuedCone
        {
            public bool Active;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float StartSec;
            public float EndSec;
        }

        private const float ConeRadius = 100f;
        private const float ConeHalfAngle = 22.5f * DegToRad;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        private bool _hasOrigin;
        private Vector2 _originXZ;
        private float _activationSec;
        private bool _expectingShadeTether;
        private float _pendingJumpDirectionRad;
        private float _capturedJumpDirectionRad;
        private ulong _leapCloneId;
        private ulong _leapTetherTargetId;
        private readonly ulong[] _forbiddenEntityIds = new ulong[8];
        private int _forbiddenCount;
        private readonly ulong[] _wave1BaitIds = new ulong[4];
        private int _wave1BaitCount;
        private int _numProteans;
        private bool _aoesReady;
        private int _aoeCount;

        private readonly QueuedCone[] _aoes = new QueuedCone[16];
        private readonly int[] _sortSlots = new int[8];
        private readonly float[] _sortDistSq = new float[8];

        public M1sQuadrupleCrossingComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _hasOrigin = false;
            _originXZ = Vector2.Zero;
            _activationSec = 0f;
            _expectingShadeTether = false;
            _pendingJumpDirectionRad = 0f;
            _capturedJumpDirectionRad = 0f;
            _leapCloneId = 0UL;
            _leapTetherTargetId = 0UL;
            _forbiddenCount = 0;
            Array.Clear(_forbiddenEntityIds);
            _wave1BaitCount = 0;
            Array.Clear(_wave1BaitIds);
            _numProteans = 0;
            _aoesReady = false;
            _aoeCount = 0;
            Array.Clear(_aoes);
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidQuadrupleCrossingFirst);
            sink.RegisterOwnedActionId(AidQuadrupleCrossingProtean);
            sink.RegisterOwnedActionId(AidQuadrupleCrossingAoe);
            sink.RegisterOwnedActionId(AidLeapingQuadrupleCrossingBossR);
            sink.RegisterOwnedActionId(AidLeapingQuadrupleCrossingBossL);
            sink.RegisterOwnedActionId(AidLeapingQuadrupleCrossingBossProtean);
            sink.RegisterOwnedActionId(AidLeapingQuadrupleCrossingBossAoe);
            sink.RegisterOwnedActionId(AidLeapingQuadrupleCrossingShadeR);
            sink.RegisterOwnedActionId(AidLeapingQuadrupleCrossingShadeL);
            sink.RegisterOwnedActionId(AidLeapingQuadrupleCrossingShadeProtean);
            sink.RegisterOwnedActionId(AidLeapingQuadrupleCrossingShadeAoe);
            sink.RegisterOwnedTetherId(TetherLeap);
            sink.RegisterOwnedTetherId(TetherSoulshade);
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId == OidLeapTarget && _leapTetherTargetId != 0UL && actor.EntityId == _leapTetherTargetId)
            {
                _originXZ = actor.PosXZ;
                _hasOrigin = true;
            }
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId == TetherLeap && source.DataId == OidBoss)
            {
                _leapTetherTargetId = tether.TargetEntityId;
                return;
            }

            if (tether.TetherId != TetherSoulshade)
                return;

            // Only activate or capture a Soulshade tether when Leaping Quadruple Crossing primed this Nine Lives cycle.
            if (_leapCloneId != 0UL && source.EntityId == _leapCloneId)
            {
                var dir = DirectionFromFacing(source.FacingRad + _capturedJumpDirectionRad);
                _originXZ = source.PosXZ + dir * 10f;
                _hasOrigin = true;
                _activationSec = nowSec + 17f;
                _leapCloneId = 0UL;
                _capturedJumpDirectionRad = 0f;
            }
            else if (_expectingShadeTether && _leapCloneId == 0UL)
            {
                _leapCloneId = source.EntityId;
                _capturedJumpDirectionRad = _pendingJumpDirectionRad;
                _expectingShadeTether = false;
                _pendingJumpDirectionRad = 0f;
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidNineLives:
                    _expectingShadeTether = false;
                    _pendingJumpDirectionRad = 0f;
                    break;
                case AidQuadrupleCrossingFirst:
                    _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    _hasOrigin = true;
                    _activationSec = cast.EndSec + 0.8f;
                    break;
                case AidLeapingQuadrupleCrossingBossL:
                case AidLeapingQuadrupleCrossingBossR:
                {
                    var jumpDir = cast.ActionId == AidLeapingQuadrupleCrossingBossL ? MathF.PI * 0.5f : -MathF.PI * 0.5f;
                    _expectingShadeTether = true;
                    _pendingJumpDirectionRad = jumpDir;
                    _activationSec = cast.EndSec + 1.8f;
                    _originXZ = caster.PosXZ + DirectionFromFacing(cast.RotationRad + jumpDir) * 10f;
                    _hasOrigin = true;
                    break;
                }
                case AidLeapingQuadrupleCrossingShadeL:
                case AidLeapingQuadrupleCrossingShadeR:
                {
                    var jumpDir = cast.ActionId == AidLeapingQuadrupleCrossingShadeL ? MathF.PI * 0.5f : -MathF.PI * 0.5f;
                    _originXZ = caster.PosXZ + DirectionFromFacing(cast.RotationRad + jumpDir) * 10f;
                    _hasOrigin = true;
                    _activationSec = cast.EndSec + 1.8f;
                    if (_leapCloneId == caster.EntityId)
                    {
                        _leapCloneId = 0UL;
                        _capturedJumpDirectionRad = 0f;
                    }
                    break;
                }
                case AidNailchipperAoe:
                    if ((_numProteans % 8) == 0 && cast.TargetEntityId != 0UL && _forbiddenCount < _forbiddenEntityIds.Length)
                        _forbiddenEntityIds[_forbiddenCount++] = cast.TargetEntityId;
                    break;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidQuadrupleCrossingProtean:
                case AidLeapingQuadrupleCrossingBossProtean:
                case AidLeapingQuadrupleCrossingShadeProtean:
                    if ((_numProteans % 8) < 4 && cast.TargetEntityId != 0UL)
                    {
                        var exists = false;
                        for (var w = 0; w < _wave1BaitCount; w++)
                        {
                            if (_wave1BaitIds[w] == cast.TargetEntityId)
                            {
                                exists = true;
                                break;
                            }
                        }
                        if (!exists && _wave1BaitCount < _wave1BaitIds.Length)
                            _wave1BaitIds[_wave1BaitCount++] = cast.TargetEntityId;
                    }

                    if (_aoeCount < _aoes.Length)
                    {
                        _aoes[_aoeCount++] = new QueuedCone
                        {
                            Active = true,
                            OriginXZ = caster.PosXZ,
                            FacingRad = caster.FacingRad,
                            StartSec = nowSec,
                            EndSec = nowSec + 5.9f
                        };
                    }
                    if (_aoeCount >= 8)
                        _aoesReady = true;

                    _numProteans++;
                    if ((_numProteans % 8) == 4)
                    {
                        _forbiddenCount = 0;
                        Array.Clear(_forbiddenEntityIds);
                    }

                    if ((_numProteans % 8) == 0)
                    {
                        _hasOrigin = false;
                        _activationSec = 0f;
                        _forbiddenCount = 0;
                        Array.Clear(_forbiddenEntityIds);
                        _wave1BaitCount = 0;
                        Array.Clear(_wave1BaitIds);
                    }
                    else if ((_numProteans % 4) == 0)
                    {
                        _activationSec = nowSec + 3f;
                    }
                    break;

                case AidQuadrupleCrossingAoe:
                case AidLeapingQuadrupleCrossingBossAoe:
                case AidLeapingQuadrupleCrossingShadeAoe:
                    if (_aoeCount > 0)
                    {
                        var removeIdx = 0;
                        var bestScore = float.MaxValue;
                        var maxScan = Math.Min(4, _aoeCount);
                        for (var i = 0; i < maxScan; i++)
                        {
                            var dAng = MathF.Abs(MathF.Atan2(
                                MathF.Sin(_aoes[i].FacingRad - caster.FacingRad),
                                MathF.Cos(_aoes[i].FacingRad - caster.FacingRad)));
                            var score = Vector2.DistanceSquared(_aoes[i].OriginXZ, caster.PosXZ) + dAng * 25f;
                            if (score < bestScore)
                            {
                                bestScore = score;
                                removeIdx = i;
                            }
                        }
                        for (var i = removeIdx + 1; i < _aoeCount; i++)
                            _aoes[i - 1] = _aoes[i];
                        _aoes[--_aoeCount] = default;
                    }
                    if (_aoeCount == 0)
                        _aoesReady = false;
                    break;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_hasOrigin && _activationSec > 0f && world.NowSec > _activationSec + 3.0f)
            {
                _hasOrigin = false;
                _activationSec = 0f;
            }

            if (_aoeCount > 0)
            {
                var write = 0;
                for (var i = 0; i < _aoeCount; i++)
                {
                    if (world.NowSec <= _aoes[i].EndSec + 0.5f)
                        _aoes[write++] = _aoes[i];
                }
                for (var i = write; i < _aoeCount; i++)
                    _aoes[i] = default;
                _aoeCount = write;
                if (_aoeCount == 0)
                    _aoesReady = false;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_hasOrigin && _activationSec > world.NowSec)
            {
                var party = world.Party;
                var inWave2 = (_numProteans % 8) >= 4;
                var n = 0;
                var selfForbidden = false;
                var selfId = world.Player.EntityId;
                for (var i = 0; i < party.Length && n < 8; i++)
                {
                    var p = party[i];
                    if (p.IsDead)
                        continue;
                    var isForbidden = false;
                    for (var f = 0; f < _forbiddenCount; f++)
                    {
                        if (_forbiddenEntityIds[f] == p.EntityId)
                        {
                            isForbidden = true;
                            break;
                        }
                    }
                    if (!isForbidden && inWave2)
                    {
                        for (var w = 0; w < _wave1BaitCount; w++)
                        {
                            if (_wave1BaitIds[w] == p.EntityId)
                            {
                                isForbidden = true;
                                break;
                            }
                        }
                    }
                    if (isForbidden)
                    {
                        if (p.EntityId == selfId)
                            selfForbidden = true;
                        continue;
                    }
                    _sortSlots[n] = i;
                    _sortDistSq[n] = Vector2.DistanceSquared(p.PosXZ, _originXZ);
                    n++;
                }

                // Emit wave 1/2 clock-spot bait guidance based on strategy option (qc.bait_order) and Nailchipper exclusions.
                EmitBaitClockGoal(in world, sink, inWave2, selfForbidden);

                var proteanStart = MathF.Max(world.NowSec, _activationSec - 0.35f);
                var targets = Math.Min(4, n);
                for (var i = 0; i < targets; i++)
                {
                    var best = i;
                    for (var j = i + 1; j < n; j++)
                    {
                        if (_sortDistSq[j] < _sortDistSq[best])
                            best = j;
                    }
                    if (best != i)
                    {
                        (_sortSlots[i], _sortSlots[best]) = (_sortSlots[best], _sortSlots[i]);
                        (_sortDistSq[i], _sortDistSq[best]) = (_sortDistSq[best], _sortDistSq[i]);
                    }

                    var target = party[_sortSlots[i]];
                    if (target.EntityId == selfId)
                        continue;
                    var facing = FacingFromDirection(target.PosXZ - _originXZ);
                    sink.SubmitHazard(HazardSpec.Cone(
                        _originXZ,
                        facing,
                        ConeRadius,
                        ConeHalfAngle,
                        proteanStart,
                        _activationSec,
                        HazardCertainty.AllyOwnedDynamic,
                        target.EntityId,
                        AidQuadrupleCrossingProtean ^ unchecked((uint)target.EntityId),
                        dangerWeight: 0.9f, actionId: AidQuadrupleCrossingProtean));
                }
            }

            if (_aoesReady && _aoeCount > 0)
            {
                var activeMax = Math.Min(4, _aoeCount);
                for (var i = 0; i < activeMax; i++)
                {
                    var a = _aoes[i];
                    var startSec = MathF.Max(world.NowSec, a.EndSec - 0.35f);
                    sink.SubmitHazard(HazardSpec.Cone(
                        a.OriginXZ,
                        a.FacingRad,
                        ConeRadius,
                        ConeHalfAngle,
                        startSec,
                        a.EndSec,
                        HazardCertainty.DeterministicStatic,
                        0UL,
                        AidQuadrupleCrossingAoe ^ unchecked((uint)(i + 1)),
                        dangerWeight: 1f, actionId: AidQuadrupleCrossingAoe));
                }

                var futureMax = Math.Min(8, _aoeCount);
                for (var i = activeMax; i < futureMax; i++)
                {
                    var a = _aoes[i];
                    var startSec = MathF.Max(world.NowSec, a.EndSec - 0.35f);
                    sink.SubmitFutureHazard(HazardSpec.Cone(
                        a.OriginXZ,
                        a.FacingRad,
                        ConeRadius,
                        ConeHalfAngle,
                        startSec,
                        a.EndSec,
                        HazardCertainty.DeterministicStatic,
                        0UL,
                        AidQuadrupleCrossingAoe ^ unchecked((uint)(i + 1)),
                        dangerWeight: 0.7f, actionId: AidQuadrupleCrossingAoe));
                }
            }
        }

        private void EmitBaitClockGoal(in EncounterWorldView world, IMechanicSink sink, bool inWave2, bool selfForbidden)
        {
            var pos = world.Player.PartyPosition;
            if (pos == PartyPosition.None || _aoesReady)
                return;

            var isSupport = pos is PartyPosition.MT or PartyPosition.ST or PartyPosition.H1 or PartyPosition.H2;
            bool shouldBaitNow;
            if (selfForbidden)
            {
                shouldBaitNow = false;
            }
            else if (_forbiddenCount > 0)
            {
                shouldBaitNow = true;
            }
            else
            {
                var baitOpt = Module.ActiveStrategy.GetOption("qc.bait_order", "th_first");
                var dpsFirst = string.Equals(baitOpt, "dps_first", StringComparison.OrdinalIgnoreCase);
                var wave1IsSelf = dpsFirst ? !isSupport : isSupport;
                shouldBaitNow = inWave2 ? !wave1IsSelf : wave1IsSelf;
            }

            var clockDir = pos switch
            {
                PartyPosition.MT => new Vector2(0f, -1f),
                PartyPosition.H2 => new Vector2(1f, 0f),
                PartyPosition.ST => new Vector2(0f, 1f),
                PartyPosition.H1 => new Vector2(-1f, 0f),
                PartyPosition.D3 => Vector2.Normalize(new Vector2(-1f, -1f)),
                PartyPosition.D4 => Vector2.Normalize(new Vector2(1f, -1f)),
                PartyPosition.D1 => Vector2.Normalize(new Vector2(-1f, 1f)),
                PartyPosition.D2 => Vector2.Normalize(new Vector2(1f, 1f)),
                _ => new Vector2(0f, -1f)
            };

            var radius = shouldBaitNow ? 5.5f : 11.5f;
            var arena = world.Arena.ToArenaBounds();
            var rawSpot = _originXZ + clockDir * radius;
            var targetSpot = arena.IsUnbounded ? rawSpot : arena.ClampInside(rawSpot, applyPlayerInset: true, extraMargin: 1.0f);
            var selfMask = (uint)world.PlayerSlot < 8u ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8;

            sink.SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.PointAnchor,
                TargetXZ = targetSpot,
                RadiusYalms = 2.0f,
                TargetPartyMask = selfMask,
                Weight = shouldBaitNow ? 2.5f : 1.5f,
                StartSec = world.NowSec,
                EndSec = _activationSec,
                IsMandatory = false
            });
        }
    }

    /// <summary>
    /// Tracks One-Two Paw boss, shade clone, and leaping variants (180-degree alternating cleaves).
    /// </summary>
    private sealed class M1sOneTwoPawComponent : EncounterComponent
    {
        private struct CleaveEntry
        {
            public Vector2 OriginXZ;
            public float FacingRad;
            public float StartSec;
            public float EndSec;
            public uint ActionId;
            public bool IsPredicted;
        }

        private const float CleaveRadius = 100f;
        private const float CleaveHalfAngle = 90f * DegToRad;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        private readonly M1sPredaceousPounceComponent _pounce;
        private readonly CleaveEntry[] _boss = new CleaveEntry[4];
        private int _bossCount;
        private readonly CleaveEntry[] _shade = new CleaveEntry[6];
        private int _shadeCount;
        private readonly CleaveEntry[] _leap = new CleaveEntry[4];
        private int _leapCount;

        private bool _expectingNormalShade;
        private float _shadeFirstDirRad;
        private bool _expectingLeapShade;
        private float _pendingLeapDirRad;
        private float _pendingLeapFirstDirRad;
        private float _capturedLeapDirRad;
        private float _capturedLeapFirstDirRad;
        private ulong _leapCloneId;

        public M1sOneTwoPawComponent(EncounterModule module, M1sPredaceousPounceComponent pounce) : base(module)
        {
            _pounce = pounce;
        }

        public override void Reset()
        {
            _bossCount = 0;
            _shadeCount = 0;
            _leapCount = 0;
            _expectingNormalShade = false;
            _shadeFirstDirRad = 0f;
            _expectingLeapShade = false;
            _pendingLeapDirRad = 0f;
            _pendingLeapFirstDirRad = 0f;
            _capturedLeapDirRad = 0f;
            _capturedLeapFirstDirRad = 0f;
            _leapCloneId = 0UL;
            Array.Clear(_boss);
            Array.Clear(_shade);
            Array.Clear(_leap);
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidOneTwoPawBossRL);
            sink.RegisterOwnedActionId(AidOneTwoPawBossLR);
            sink.RegisterOwnedActionId(AidOneTwoPawBossAoeRFirst);
            sink.RegisterOwnedActionId(AidOneTwoPawBossAoeLSecond);
            sink.RegisterOwnedActionId(AidOneTwoPawBossAoeLFirst);
            sink.RegisterOwnedActionId(AidOneTwoPawBossAoeRSecond);
            sink.RegisterOwnedActionId(AidOneTwoPawShadeRL);
            sink.RegisterOwnedActionId(AidOneTwoPawShadeLR);
            sink.RegisterOwnedActionId(AidOneTwoPawShadeAoeRFirst);
            sink.RegisterOwnedActionId(AidOneTwoPawShadeAoeLSecond);
            sink.RegisterOwnedActionId(AidOneTwoPawShadeAoeLFirst);
            sink.RegisterOwnedActionId(AidOneTwoPawShadeAoeRSecond);
            sink.RegisterOwnedActionId(AidLeapingOneTwoPawBossLRL);
            sink.RegisterOwnedActionId(AidLeapingOneTwoPawBossLLR);
            sink.RegisterOwnedActionId(AidLeapingOneTwoPawBossRRL);
            sink.RegisterOwnedActionId(AidLeapingOneTwoPawBossRLR);
            sink.RegisterOwnedActionId(AidLeapingOneTwoPawBossAoeRFirst);
            sink.RegisterOwnedActionId(AidLeapingOneTwoPawBossAoeLSecond);
            sink.RegisterOwnedActionId(AidLeapingOneTwoPawBossAoeLFirst);
            sink.RegisterOwnedActionId(AidLeapingOneTwoPawBossAoeRSecond);
            sink.RegisterOwnedActionId(AidLeapingOneTwoPawShadeLRL);
            sink.RegisterOwnedActionId(AidLeapingOneTwoPawShadeLLR);
            sink.RegisterOwnedActionId(AidLeapingOneTwoPawShadeRRL);
            sink.RegisterOwnedActionId(AidLeapingOneTwoPawShadeRLR);
            sink.RegisterOwnedActionId(AidLeapingOneTwoPawShadeAoeRFirst);
            sink.RegisterOwnedActionId(AidLeapingOneTwoPawShadeAoeLSecond);
            sink.RegisterOwnedActionId(AidLeapingOneTwoPawShadeAoeLFirst);
            sink.RegisterOwnedActionId(AidLeapingOneTwoPawShadeAoeRSecond);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidNineLives:
                case AidLeapingQuadrupleCrossingBossL:
                case AidLeapingQuadrupleCrossingBossR:
                    _expectingNormalShade = false;
                    _shadeFirstDirRad = 0f;
                    _expectingLeapShade = false;
                    _pendingLeapDirRad = 0f;
                    _pendingLeapFirstDirRad = 0f;
                    break;
                case AidOneTwoPawBossRL:
                    _expectingNormalShade = true;
                    _shadeFirstDirRad = -MathF.PI * 0.5f;
                    _expectingLeapShade = false;
                    break;
                case AidOneTwoPawBossLR:
                    _expectingNormalShade = true;
                    _shadeFirstDirRad = MathF.PI * 0.5f;
                    _expectingLeapShade = false;
                    break;
                case AidOneTwoPawBossAoeRFirst:
                case AidOneTwoPawBossAoeLSecond:
                case AidOneTwoPawBossAoeLFirst:
                case AidOneTwoPawBossAoeRSecond:
                    InsertSorted(_boss, ref _bossCount, new CleaveEntry
                    {
                        OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                        FacingRad = cast.RotationRad,
                        StartSec = nowSec,
                        EndSec = cast.EndSec,
                        ActionId = cast.ActionId
                    });
                    break;
                case AidOneTwoPawShadeAoeRFirst:
                case AidOneTwoPawShadeAoeLSecond:
                case AidOneTwoPawShadeAoeLFirst:
                case AidOneTwoPawShadeAoeRSecond:
                    UpsertCleave(_shade, ref _shadeCount, new CleaveEntry
                    {
                        OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                        FacingRad = cast.RotationRad,
                        StartSec = nowSec,
                        EndSec = cast.EndSec,
                        ActionId = cast.ActionId
                    });
                    break;
                case AidLeapingOneTwoPawBossAoeRFirst:
                case AidLeapingOneTwoPawBossAoeLSecond:
                case AidLeapingOneTwoPawBossAoeLFirst:
                case AidLeapingOneTwoPawBossAoeRSecond:
                case AidLeapingOneTwoPawShadeAoeRFirst:
                case AidLeapingOneTwoPawShadeAoeLSecond:
                case AidLeapingOneTwoPawShadeAoeLFirst:
                case AidLeapingOneTwoPawShadeAoeRSecond:
                    UpsertCleave(_leap, ref _leapCount, new CleaveEntry
                    {
                        OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                        FacingRad = cast.RotationRad,
                        StartSec = nowSec,
                        EndSec = cast.EndSec,
                        ActionId = cast.ActionId
                    });
                    break;
                case AidLeapingOneTwoPawBossLRL:
                    SetLeapParams(MathF.PI * 0.5f, -MathF.PI * 0.5f, caster.PosXZ, cast.RotationRad, cast.EndSec + 1.8f, nowSec, cast.ActionId, isBoss: true);
                    break;
                case AidLeapingOneTwoPawBossLLR:
                    SetLeapParams(MathF.PI * 0.5f, MathF.PI * 0.5f, caster.PosXZ, cast.RotationRad, cast.EndSec + 1.8f, nowSec, cast.ActionId, isBoss: true);
                    break;
                case AidLeapingOneTwoPawBossRRL:
                    SetLeapParams(-MathF.PI * 0.5f, -MathF.PI * 0.5f, caster.PosXZ, cast.RotationRad, cast.EndSec + 1.8f, nowSec, cast.ActionId, isBoss: true);
                    break;
                case AidLeapingOneTwoPawBossRLR:
                    SetLeapParams(-MathF.PI * 0.5f, MathF.PI * 0.5f, caster.PosXZ, cast.RotationRad, cast.EndSec + 1.8f, nowSec, cast.ActionId, isBoss: true);
                    break;
                case AidLeapingOneTwoPawShadeLRL:
                    SetLeapParams(MathF.PI * 0.5f, -MathF.PI * 0.5f, caster.PosXZ, cast.RotationRad, cast.EndSec + 1.8f, nowSec, cast.ActionId, isBoss: false);
                    break;
                case AidLeapingOneTwoPawShadeLLR:
                    SetLeapParams(MathF.PI * 0.5f, MathF.PI * 0.5f, caster.PosXZ, cast.RotationRad, cast.EndSec + 1.8f, nowSec, cast.ActionId, isBoss: false);
                    break;
                case AidLeapingOneTwoPawShadeRRL:
                    SetLeapParams(-MathF.PI * 0.5f, -MathF.PI * 0.5f, caster.PosXZ, cast.RotationRad, cast.EndSec + 1.8f, nowSec, cast.ActionId, isBoss: false);
                    break;
                case AidLeapingOneTwoPawShadeRLR:
                    SetLeapParams(-MathF.PI * 0.5f, MathF.PI * 0.5f, caster.PosXZ, cast.RotationRad, cast.EndSec + 1.8f, nowSec, cast.ActionId, isBoss: false);
                    break;
            }
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId != TetherSoulshade)
                return;

            if (_leapCloneId != 0UL && source.EntityId == _leapCloneId)
            {
                var origin = source.PosXZ + DirectionFromFacing(source.FacingRad + _capturedLeapDirRad) * 10f;
                InsertSorted(_leap, ref _leapCount, new CleaveEntry
                {
                    OriginXZ = origin,
                    FacingRad = source.FacingRad + _capturedLeapFirstDirRad,
                    StartSec = nowSec,
                    EndSec = nowSec + 16f,
                    ActionId = AidLeapingOneTwoPawShadeAoeRFirst,
                    IsPredicted = true
                });
                InsertSorted(_leap, ref _leapCount, new CleaveEntry
                {
                    OriginXZ = origin,
                    FacingRad = source.FacingRad - _capturedLeapFirstDirRad,
                    StartSec = nowSec,
                    EndSec = nowSec + 18f,
                    ActionId = AidLeapingOneTwoPawShadeAoeLSecond,
                    IsPredicted = true
                });
                _leapCloneId = 0UL;
                _capturedLeapDirRad = 0f;
                _capturedLeapFirstDirRad = 0f;
                return;
            }

            if (_expectingLeapShade && _leapCloneId == 0UL)
            {
                _leapCloneId = source.EntityId;
                _capturedLeapDirRad = _pendingLeapDirRad;
                _capturedLeapFirstDirRad = _pendingLeapFirstDirRad;
                _expectingLeapShade = false;
                _pendingLeapDirRad = 0f;
                _pendingLeapFirstDirRad = 0f;
                return;
            }

            if (_expectingNormalShade && _shadeFirstDirRad != 0f && _shadeCount < 4)
            {
                InsertSorted(_shade, ref _shadeCount, new CleaveEntry
                {
                    OriginXZ = source.PosXZ,
                    FacingRad = source.FacingRad + _shadeFirstDirRad,
                    StartSec = nowSec,
                    EndSec = nowSec + 20.3f,
                    ActionId = AidOneTwoPawShadeAoeRFirst,
                    IsPredicted = true
                });
                InsertSorted(_shade, ref _shadeCount, new CleaveEntry
                {
                    OriginXZ = source.PosXZ,
                    FacingRad = source.FacingRad - _shadeFirstDirRad,
                    StartSec = nowSec,
                    EndSec = nowSec + 23.3f,
                    ActionId = AidOneTwoPawShadeAoeLSecond,
                    IsPredicted = true
                });
                _expectingNormalShade = false;
                _shadeFirstDirRad = 0f;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            switch (cast.ActionId)
            {
                case AidOneTwoPawBossAoeRFirst:
                case AidOneTwoPawBossAoeLSecond:
                case AidOneTwoPawBossAoeLFirst:
                case AidOneTwoPawBossAoeRSecond:
                    RemoveMatching(_boss, ref _bossCount, cast.ActionId, origin, cast.RotationRad);
                    break;
                case AidOneTwoPawShadeAoeRFirst:
                case AidOneTwoPawShadeAoeLSecond:
                case AidOneTwoPawShadeAoeLFirst:
                case AidOneTwoPawShadeAoeRSecond:
                    RemoveMatching(_shade, ref _shadeCount, cast.ActionId, origin, cast.RotationRad);
                    break;
                case AidLeapingOneTwoPawBossAoeRFirst:
                case AidLeapingOneTwoPawBossAoeLSecond:
                case AidLeapingOneTwoPawBossAoeLFirst:
                case AidLeapingOneTwoPawBossAoeRSecond:
                case AidLeapingOneTwoPawShadeAoeRFirst:
                case AidLeapingOneTwoPawShadeAoeLSecond:
                case AidLeapingOneTwoPawShadeAoeLFirst:
                case AidLeapingOneTwoPawShadeAoeRSecond:
                    RemoveMatching(_leap, ref _leapCount, cast.ActionId, origin, cast.RotationRad);
                    break;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            PruneExpired(_boss, ref _bossCount, world.NowSec);
            PruneExpired(_shade, ref _shadeCount, world.NowSec);
            PruneExpired(_leap, ref _leapCount, world.NowSec);
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_bossCount > 0)
            {
                EmitCleave(_boss[0], sink, isFuture: false);
                if (_bossCount > 1 && !_pounce.HasActivePounces)
                    EmitCleave(_boss[1], sink, isFuture: true);
            }

            if (_shadeCount > 0)
            {
                var max = Math.Min(2, _shadeCount);
                for (var i = 0; i < max; i++)
                    EmitCleave(_shade[i], sink, isFuture: i > 0);
            }

            if (_leapCount > 0)
            {
                EmitCleave(_leap[0], sink, isFuture: false);
                if (_leapCount > 1)
                    EmitCleave(_leap[1], sink, isFuture: true);
            }
        }

        private void SetLeapParams(float leapDirRad, float firstDirRad, Vector2 pos, float rotRad, float activationSec, float nowSec, uint aid, bool isBoss)
        {
            if (isBoss)
            {
                _expectingNormalShade = false;
                _shadeFirstDirRad = 0f;
                _expectingLeapShade = true;
                _pendingLeapDirRad = leapDirRad;
                _pendingLeapFirstDirRad = firstDirRad;
            }

            var origin = pos + DirectionFromFacing(rotRad + leapDirRad) * 10f;
            UpsertCleave(_leap, ref _leapCount, new CleaveEntry
            {
                OriginXZ = origin,
                FacingRad = rotRad + firstDirRad,
                StartSec = nowSec,
                EndSec = activationSec,
                ActionId = aid,
                IsPredicted = true
            });
            UpsertCleave(_leap, ref _leapCount, new CleaveEntry
            {
                OriginXZ = origin,
                FacingRad = rotRad - firstDirRad,
                StartSec = nowSec,
                EndSec = activationSec + 2f,
                ActionId = aid,
                IsPredicted = true
            });
        }

        private static void EmitCleave(in CleaveEntry entry, IMechanicSink sink, bool isFuture)
        {
            var spec = HazardSpec.Cone(
                entry.OriginXZ,
                entry.FacingRad,
                CleaveRadius,
                CleaveHalfAngle,
                entry.StartSec,
                entry.EndSec,
                HazardCertainty.DeterministicStatic,
                0UL,
                entry.ActionId,
                dangerWeight: isFuture ? 0.6f : 1f, actionId: entry.ActionId);
            if (isFuture)
                sink.SubmitFutureHazard(in spec);
            else
                sink.SubmitHazard(in spec);
        }

        private static void UpsertCleave(CleaveEntry[] arr, ref int count, in CleaveEntry entry)
        {
            for (var i = 0; i < count; i++)
            {
                if (!arr[i].IsPredicted)
                    continue;
                if (Vector2.DistanceSquared(arr[i].OriginXZ, entry.OriginXZ) > 9f)
                    continue;
                var diff = MathF.Abs(arr[i].FacingRad - entry.FacingRad) % (MathF.PI * 2f);
                if (diff > MathF.PI)
                    diff = MathF.PI * 2f - diff;
                if (diff < 0.5f)
                {
                    arr[i] = entry;
                    for (var a = 1; a < count; a++)
                    {
                        var key = arr[a];
                        var b = a - 1;
                        while (b >= 0 && arr[b].EndSec > key.EndSec)
                        {
                            arr[b + 1] = arr[b];
                            b--;
                        }
                        arr[b + 1] = key;
                    }
                    return;
                }
            }
            InsertSorted(arr, ref count, in entry);
        }

        private static void InsertSorted(CleaveEntry[] arr, ref int count, in CleaveEntry entry)
        {
            if (count >= arr.Length)
                return;
            var idx = count++;
            while (idx > 0 && arr[idx - 1].EndSec > entry.EndSec)
            {
                arr[idx] = arr[idx - 1];
                idx--;
            }
            arr[idx] = entry;
        }

        private static void RemoveMatching(CleaveEntry[] arr, ref int count, uint actionId, Vector2 origin, float facingRad)
        {
            if (count == 0)
                return;
            var bestIdx = -1;
            var bestScore = float.MaxValue;
            for (var i = 0; i < count; i++)
            {
                var dAng = MathF.Abs(MathF.Atan2(
                    MathF.Sin(arr[i].FacingRad - facingRad),
                    MathF.Cos(arr[i].FacingRad - facingRad)));
                var distSq = Vector2.DistanceSquared(arr[i].OriginXZ, origin);
                var aidPenalty = arr[i].ActionId == actionId ? 0f : 10f;
                var score = distSq + dAng * 20f + aidPenalty;
                if (score < bestScore && (arr[i].ActionId == actionId || (distSq <= 16f && dAng <= 0.6f)))
                {
                    bestScore = score;
                    bestIdx = i;
                }
            }
            if (bestIdx < 0)
                bestIdx = 0;
            for (var i = bestIdx + 1; i < count; i++)
                arr[i - 1] = arr[i];
            arr[--count] = default;
        }

        private static void PruneExpired(CleaveEntry[] arr, ref int count, float nowSec)
        {
            if (count == 0)
                return;
            var write = 0;
            for (var i = 0; i < count; i++)
            {
                if (nowSec <= arr[i].EndSec + 0.5f)
                    arr[write++] = arr[i];
            }
            for (var i = write; i < count; i++)
                arr[i] = default;
            count = write;
        }
    }

    /// <summary>
    /// Tracks Mouser tile-damage and tile-destroy telegraphs popped by MapEffect.
    /// </summary>
    private sealed class M1sMouserComponent : EncounterComponent
    {
        private struct MouserTile
        {
            public Vector2 OriginXZ;
            public float FacingRad;
            public float StartSec;
            public float EndSec;
            public uint ActionId;
            public bool IsPredicted;
        }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        private readonly MouserTile[] _tiles = new MouserTile[32];
        private int _count;
        private int _numCasts;
        private bool _enrage;

        public M1sMouserComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _count = 0;
            _numCasts = 0;
            _enrage = false;
            Array.Clear(_tiles);
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidMouserTelegraphFirst);
            sink.RegisterOwnedActionId(AidMouserTelegraphSecond);
            sink.RegisterOwnedActionId(AidMouser);
            sink.RegisterOwnedActionId(AidMouserTileDamage);
            sink.RegisterOwnedActionId(AidMouserEnrage);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidMouserTelegraphFirst or AidMouserTelegraphSecond)
            {
                if (_count < _tiles.Length)
                {
                    _tiles[_count++] = new MouserTile
                    {
                        OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                        FacingRad = cast.RotationRad,
                        StartSec = nowSec,
                        EndSec = nowSec + 9.7f,
                        ActionId = cast.ActionId
                    };
                }
            }
            else if (cast.ActionId == AidMouserEnrage)
            {
                _enrage = true;
            }
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if (mapEffect.Index <= 0x0Fu && mapEffect.State is 0x00020001u or 0x00200010u && _count > 0)
            {
                var removeIdx = -1;
                for (var i = 0; i < _count; i++)
                {
                    if (CellIndex(_tiles[i].OriginXZ) == mapEffect.Index)
                    {
                        removeIdx = i;
                        break;
                    }
                }
                if (removeIdx < 0)
                    removeIdx = 0;
                for (var i = removeIdx + 1; i < _count; i++)
                    _tiles[i - 1] = _tiles[i];
                _tiles[--_count] = default;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidMouser)
                _numCasts++;
        }

        public override void Update(in EncounterWorldView world)
        {
            var write = 0;
            for (var i = 0; i < _count; i++)
            {
                if (world.NowSec <= _tiles[i].EndSec + 0.5f)
                    _tiles[write++] = _tiles[i];
            }
            for (var i = write; i < _count; i++)
                _tiles[i] = default;
            _count = write;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_enrage)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Raidwide,
                    ActionOrStatusId = AidMouserEnrage,
                    Severity = 5,
                    HintCode = "mouser_enrage"
                });
            }

            if (_count == 0)
                return;

            var countDanger = _enrage ? 4 : (_numCasts > 23 ? 2 : 3);
            var countFuture = _enrage ? 4 : (_numCasts > 20 ? 4 : 6);
            var max = Math.Min(_count, countDanger + countFuture);
            for (var i = 0; i < max; i++)
            {
                var t = _tiles[i];
                var spec = HazardSpec.Rect(
                    t.OriginXZ,
                    t.FacingRad,
                    lengthYalms: 5f,
                    halfWidthYalms: 5f,
                    startSec: t.StartSec,
                    endSec: t.EndSec,
                    backLengthYalms: 5f,
                    certainty: HazardCertainty.DeterministicStatic,
                    ownerEntityId: 0UL,
                    id: t.ActionId,
                    dangerWeight: i < countDanger ? 1f : 0.6f,
                    actionId: t.ActionId);
                if (i < countDanger)
                    sink.SubmitHazard(in spec);
                else
                    sink.SubmitFutureHazard(in spec);
            }
        }
    }

    /// <summary>
    /// Tracks Elevate and Eviscerate target marker, directional knockback, shockwave cross, and landing impact.
    /// </summary>
    private sealed class M1sElevateAndEviscerateComponent : EncounterComponent
    {
        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        private readonly M1sArenaChangesComponent _arena;
        private readonly LineStackComponent _overshadow;
        private ulong _nextTargetId;
        public ulong CurrentTargetId;
        private ulong _lastTargetId;
        private float _currentDeadlineSec;
        private float _currentKbDist;
        private bool _hasImpactAoe;
        private Vector2 _impactCenterXZ;
        private float _impactEndSec;
        private Vector2 _cachedLandingXZ;

        public M1sElevateAndEviscerateComponent(EncounterModule module, M1sArenaChangesComponent arena, LineStackComponent overshadow) : base(module)
        {
            _arena = arena;
            _overshadow = overshadow;
        }

        public override void Reset()
        {
            _nextTargetId = 0UL;
            CurrentTargetId = 0UL;
            _lastTargetId = 0UL;
            _currentDeadlineSec = 0f;
            _currentKbDist = 0f;
            _hasImpactAoe = false;
            _impactCenterXZ = Vector2.Zero;
            _impactEndSec = 0f;
            _cachedLandingXZ = Vector2.Zero;
            _overshadow.ClearDynamicForbiddenPlayers();
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedHeadmarkerId(IconElevateAndEviscerate);
            sink.RegisterOwnedActionId(AidElevateAndEviscerateKnockback);
            sink.RegisterOwnedActionId(AidElevateAndEviscerateKnockbackAoe);
            sink.RegisterOwnedActionId(AidElevateAndEviscerateHit);
            sink.RegisterOwnedActionId(AidElevateAndEviscerateHitAoe);
            sink.RegisterOwnedActionId(AidElevateAndEviscerateShockwave);
            sink.RegisterOwnedActionId(AidElevateAndEviscerateImpactKnockback);
            sink.RegisterOwnedActionId(AidElevateAndEviscerateImpactHit);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId != IconElevateAndEviscerate)
                return;
            _nextTargetId = EncounterWorldView.ResolveIconTargetEntityId(in actor, targetEntityId);
            InitIfReady();
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidElevateAndEviscerateKnockback or AidElevateAndEviscerateHit)
            {
                _currentDeadlineSec = cast.EndSec + 1.8f;
                _currentKbDist = cast.ActionId == AidElevateAndEviscerateKnockback ? 10f : 0f;
                InitIfReady();
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidElevateAndEviscerateHitAoe:
                case AidElevateAndEviscerateKnockbackAoe:
                    _lastTargetId = CurrentTargetId;
                    if (IsInsideDefaultArena(_cachedLandingXZ))
                    {
                        _hasImpactAoe = true;
                        _impactCenterXZ = CellCenter(CellIndex(_cachedLandingXZ));
                        _impactEndSec = nowSec + (_currentKbDist == 0f ? 1.4f : 3.6f);
                    }
                    break;
                case AidElevateAndEviscerateImpactHit:
                case AidElevateAndEviscerateImpactKnockback:
                    _hasImpactAoe = false;
                    break;
                case AidElevateAndEviscerateShockwave:
                    CurrentTargetId = 0UL;
                    _currentDeadlineSec = 0f;
                    _currentKbDist = 0f;
                    break;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_hasImpactAoe && world.NowSec > _impactEndSec + 0.5f)
                _hasImpactAoe = false;

            if (CurrentTargetId != 0UL)
            {
                var timedOut = _currentDeadlineSec > 0f && world.NowSec > _currentDeadlineSec + 4.5f;
                var found = world.TryFindActor(CurrentTargetId, out var target);
                if (timedOut || !found || target.IsDead)
                {
                    CurrentTargetId = 0UL;
                    _currentDeadlineSec = 0f;
                    _currentKbDist = 0f;
                    _hasImpactAoe = false;
                    _overshadow.ClearDynamicForbiddenPlayers();
                    return;
                }

                if (world.TryFindPartySlot(CurrentTargetId, out var elevSlot) && (uint)elevSlot < 8u)
                    _overshadow.SetForbiddenPlayers(PartyBitMask.FromSlot(elevSlot));
                else
                    _overshadow.ClearDynamicForbiddenPlayers();

                if (_currentKbDist > 0f)
                    _cachedLandingXZ = target.PosXZ + DirectionFromFacing(target.FacingRad) * _currentKbDist;
                else
                    _cachedLandingXZ = target.PosXZ;
            }
            else
            {
                _overshadow.ClearDynamicForbiddenPlayers();
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var isSelfTarget = CurrentTargetId != 0UL && world.Player.EntityId == CurrentTargetId;
            if (CurrentTargetId != 0UL && world.TryFindActor(CurrentTargetId, out var target))
            {
                if (isSelfTarget)
                {
                    var selfMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8;

                    // Cracked tiles are lethal for the elevated player (standing on Slam or landing on KB shatters the tile).
                    for (var i = 0; i < 16; i++)
                    {
                        if ((_arena.DamagedMask & (1u << i)) != 0u)
                        {
                            sink.SubmitHazard(HazardSpec.Rect(
                                CellCenter(i),
                                facingRad: 0f,
                                lengthYalms: 5f,
                                halfWidthYalms: 5f,
                                startSec: world.NowSec,
                                endSec: _currentDeadlineSec + 4.2f,
                                backLengthYalms: 5f,
                                certainty: HazardCertainty.DeterministicStatic,
                                ownerEntityId: 0UL,
                                id: AidElevateAndEviscerateImpactKnockback ^ unchecked((uint)(i + 1)),
                                dangerWeight: 3.0f, actionId: AidElevateAndEviscerateImpactKnockback));
                        }
                    }

                    if (_currentKbDist > 0f)
                    {
                        var solvedFacing = SolveIntactTileLandingFacing(
                            target.PosXZ,
                            target.FacingRad,
                            _arena.DamagedMask,
                            _arena.DestroyedMask,
                            out var launchPos,
                            out var canLandFromCurrent);

                        if (!canLandFromCurrent)
                        {
                            sink.SubmitGoal(new GoalHintSpec
                            {
                                Kind = GoalHintKind.PointAnchor,
                                TargetXZ = launchPos,
                                RadiusYalms = 2.5f,
                                TargetPartyMask = selfMask,
                                Weight = 5.0f,
                                StartSec = world.NowSec,
                                EndSec = _currentDeadlineSec,
                                IsMandatory = true
                            });
                        }

                        // Lock player facing toward an intact landing tile (engages LockedFacingRad & FacingGate).
                        sink.SubmitKinematicsOverride(new KinematicsSpec
                        {
                            Kind = KinematicsKind.ForcedMarch,
                            ActionId = AidElevateAndEviscerateKnockback,
                            OriginXZ = target.PosXZ,
                            DirectionRad = solvedFacing,
                            MarchDirectionOffsetRad = 0f,
                            SolveOptimalFacing = false,
                            DistanceYalms = _currentKbDist,
                            StartSec = world.NowSec,
                            EndSec = _currentDeadlineSec,
                            TargetPartyMask = selfMask
                        });

                        sink.SubmitKinematicsOverride(new KinematicsSpec
                        {
                            Kind = KinematicsKind.Knockback,
                            ActionId = AidElevateAndEviscerateKnockback,
                            OriginXZ = target.PosXZ,
                            DirectionRad = solvedFacing,
                            DistanceYalms = _currentKbDist,
                            StartSec = world.NowSec,
                            EndSec = _currentDeadlineSec,
                            IsRadial = false,
                            ImmuneCanNegate = false,
                            TargetPartyMask = selfMask
                        });
                    }
                    else
                    {
                        var currentCell = CellIndex(target.PosXZ);
                        var unsafeMask = (ushort)(_arena.DamagedMask | _arena.DestroyedMask);
                        if ((unsafeMask & (1u << currentCell)) != 0u
                            && TryFindNearestIntactTileCenter(target.PosXZ, unsafeMask, out var safeTileCenter))
                        {
                            sink.SubmitGoal(new GoalHintSpec
                            {
                                Kind = GoalHintKind.PointAnchor,
                                TargetXZ = safeTileCenter,
                                RadiusYalms = 3.0f,
                                TargetPartyMask = selfMask,
                                Weight = 5.0f,
                                StartSec = world.NowSec,
                                EndSec = _currentDeadlineSec,
                                IsMandatory = true
                            });
                        }
                    }
                }
                else
                {
                    var center = CellCenter(CellIndex(target.PosXZ));
                    sink.SubmitHazard(HazardSpec.Cross(
                        center,
                        facingRad: 0f,
                        lengthYalms: 60f,
                        halfWidthYalms: 5f,
                        startSec: world.NowSec,
                        endSec: _currentDeadlineSec + 3.2f,
                        certainty: HazardCertainty.DeterministicStatic,
                        ownerEntityId: 0UL,
                        id: AidElevateAndEviscerateShockwave,
                        dangerWeight: 1f, actionId: AidElevateAndEviscerateShockwave));

                    if (_currentKbDist == 0f)
                    {
                        sink.SubmitHazard(HazardSpec.Rect(
                            center,
                            facingRad: 0f,
                            lengthYalms: 5f,
                            halfWidthYalms: 5f,
                            startSec: world.NowSec,
                            endSec: _currentDeadlineSec + 2f,
                            backLengthYalms: 5f,
                            certainty: HazardCertainty.DeterministicStatic,
                            ownerEntityId: 0UL,
                            id: AidElevateAndEviscerateImpactHit,
                            dangerWeight: 1f, actionId: AidElevateAndEviscerateImpactHit));
                    }
                    else if (IsInsideDefaultArena(_cachedLandingXZ))
                    {
                        sink.SubmitHazard(HazardSpec.Rect(
                            CellCenter(CellIndex(_cachedLandingXZ)),
                            facingRad: 0f,
                            lengthYalms: 5f,
                            halfWidthYalms: 5f,
                            startSec: world.NowSec,
                            endSec: _currentDeadlineSec + 4.2f,
                            backLengthYalms: 5f,
                            certainty: HazardCertainty.AllyOwnedDynamic,
                            ownerEntityId: 0UL,
                            id: AidElevateAndEviscerateImpactKnockback,
                            dangerWeight: 0.9f, actionId: AidElevateAndEviscerateImpactKnockback));
                    }
                }
            }

            if (_hasImpactAoe && world.Player.EntityId != _lastTargetId)
            {
                sink.SubmitHazard(HazardSpec.Rect(
                    _impactCenterXZ,
                    facingRad: 0f,
                    lengthYalms: 5f,
                    halfWidthYalms: 5f,
                    startSec: world.NowSec,
                    endSec: _impactEndSec,
                    backLengthYalms: 5f,
                    certainty: HazardCertainty.DeterministicStatic,
                    ownerEntityId: 0UL,
                    id: AidElevateAndEviscerateImpactHit,
                    dangerWeight: 1f, actionId: AidElevateAndEviscerateImpactHit));
            }
        }

        private static bool IsSafeLandingPoint(Vector2 pos, ushort unsafeMask)
        {
            if (MathF.Abs(pos.X - ArenaCenterXZ.X) > ArenaHalfExtentYalms - 1.2f
                || MathF.Abs(pos.Y - ArenaCenterXZ.Y) > ArenaHalfExtentYalms - 1.2f)
            {
                return false;
            }
            var cell = CellIndex(pos);
            return (unsafeMask & (1u << cell)) == 0u;
        }

        private static float ScoreLandingPoint(Vector2 landing, float candFacing, float currentFacing, ushort unsafeMask)
        {
            if (!IsSafeLandingPoint(landing, unsafeMask))
                return float.NegativeInfinity;
            var cellCenter = CellCenter(CellIndex(landing));
            var edgeClearance = 5f - MathF.Max(MathF.Abs(landing.X - cellCenter.X), MathF.Abs(landing.Y - cellCenter.Y));
            var turnDelta = MathF.Abs(MechanicsMath.NormalizeSignedAngle(candFacing - currentFacing));
            return edgeClearance * 2.0f - turnDelta * 0.35f;
        }

        private static float SolveIntactTileLandingFacing(
            Vector2 playerPos,
            float currentFacing,
            ushort damagedMask,
            ushort destroyedMask,
            out Vector2 bestLaunchPos,
            out bool canLandFromCurrent)
        {
            var unsafeMask = (ushort)(damagedMask | destroyedMask);
            var normCurrent = float.IsFinite(currentFacing) ? MechanicsMath.NormalizeSignedAngle(currentFacing) : 0f;
            var bestFacing = MechanicsMath.FacingBetween(playerPos, ArenaCenterXZ);
            var bestScore = float.NegativeInfinity;
            const int Samples = 36;

            for (var s = 0; s < Samples; s++)
            {
                var ang = MechanicsMath.NormalizeSignedAngle(s * (MechanicsMath.TwoPi / Samples));
                var landing = playerPos + DirectionFromFacing(ang) * 10f;
                var score = ScoreLandingPoint(landing, ang, normCurrent, unsafeMask);
                if (score > bestScore)
                {
                    bestScore = score;
                    bestFacing = ang;
                }
            }

            if (bestScore > float.NegativeInfinity)
            {
                canLandFromCurrent = true;
                bestLaunchPos = playerPos;
                return bestFacing;
            }

            // No safe 10y landing from current spot -> pick nearest walkable tile center that has an intact 10y landing neighbor.
            canLandFromCurrent = false;
            bestLaunchPos = ArenaCenterXZ;
            var bestLaunchDistSq = float.MaxValue;
            for (var i = 0; i < 16; i++)
            {
                if ((destroyedMask & (1u << i)) != 0u)
                    continue;
                var candLaunch = CellCenter(i);
                var candBestScore = float.NegativeInfinity;
                var candBestFacing = bestFacing;
                for (var s = 0; s < 16; s++)
                {
                    var ang = MechanicsMath.NormalizeSignedAngle(s * (MechanicsMath.TwoPi / 16f));
                    var landing = candLaunch + DirectionFromFacing(ang) * 10f;
                    var score = ScoreLandingPoint(landing, ang, normCurrent, unsafeMask);
                    if (score > candBestScore)
                    {
                        candBestScore = score;
                        candBestFacing = ang;
                    }
                }
                if (candBestScore <= float.NegativeInfinity)
                    continue;

                var distSq = Vector2.DistanceSquared(playerPos, candLaunch);
                if (distSq < bestLaunchDistSq)
                {
                    bestLaunchDistSq = distSq;
                    bestLaunchPos = candLaunch;
                    bestFacing = candBestFacing;
                }
            }
            return bestFacing;
        }

        private static bool TryFindNearestIntactTileCenter(Vector2 playerPos, ushort unsafeMask, out Vector2 bestCenter)
        {
            bestCenter = ArenaCenterXZ;
            var bestDistSq = float.MaxValue;
            var found = false;
            for (var i = 0; i < 16; i++)
            {
                if ((unsafeMask & (1u << i)) != 0u)
                    continue;
                var c = CellCenter(i);
                var dSq = Vector2.DistanceSquared(playerPos, c);
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    bestCenter = c;
                    found = true;
                }
            }
            return found;
        }

        private void InitIfReady()
        {
            if (_nextTargetId != 0UL && _currentDeadlineSec > 0f)
            {
                CurrentTargetId = _nextTargetId;
                _nextTargetId = 0UL;
            }
        }
    }

    /// <summary>
    /// Tracks Splintering Nails role-separated protean cones emitted from the boss.
    /// </summary>
    private sealed class M1sSplinteringNailsComponent : EncounterComponent
    {
        private const float ConeRadius = 100f;
        private const float ConeHalfAngle = 25f * DegToRad;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        private readonly M1sElevateAndEviscerateComponent _elevate;
        private ulong _sourceId;
        private float _endSec;

        public M1sSplinteringNailsComponent(EncounterModule module, M1sElevateAndEviscerateComponent elevate) : base(module)
        {
            _elevate = elevate;
        }

        public override void Reset()
        {
            _sourceId = 0UL;
            _endSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidSplinteringNails);
            sink.RegisterOwnedActionId(AidSplinteringNailsAoe);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidSplinteringNails)
            {
                _sourceId = caster.EntityId;
                _endSec = cast.EndSec;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidSplinteringNailsAoe)
            {
                _sourceId = 0UL;
                _endSec = 0f;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_sourceId == 0UL || world.Player.EntityId == _elevate.CurrentTargetId)
                return;
            if (!world.TryFindActor(_sourceId, out var src))
                return;

            var playerRole = EffectiveRole(world.Player.Role);
            var party = world.Party;
            for (var i = 0; i < party.Length; i++)
            {
                var p = party[i];
                if (p.IsDead || p.EntityId == world.Player.EntityId || p.EntityId == _elevate.CurrentTargetId)
                    continue;
                if (EffectiveRole(p.Role) == playerRole)
                    continue;

                var facing = FacingFromDirection(p.PosXZ - src.PosXZ);
                sink.SubmitHazard(HazardSpec.Cone(
                    src.PosXZ,
                    facing,
                    ConeRadius,
                    ConeHalfAngle,
                    world.NowSec,
                    _endSec,
                    HazardCertainty.AllyOwnedDynamic,
                    src.EntityId,
                    AidSplinteringNailsAoe,
                    dangerWeight: 0.85f, actionId: AidSplinteringNailsAoe));
            }
        }

        private static int EffectiveRole(JobRole role) => role switch
        {
            JobRole.Tank => 0,
            JobRole.Healer => 1,
            _ => 2
        };
    }

    /// <summary>
    /// Tracks Raining Cats tether cones and closest/farthest 4y stack targets.
    /// </summary>
    private sealed class M1sRainingCatsComponent : EncounterComponent
    {
        private const float TetherConeRadius = 100f;
        private const float TetherConeHalfAngle = 35f * DegToRad;
        private const float StackRadius = 4f;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        private float _activationSec;
        private int _waveIndex;
        private int _stackHitsInWave;
        private float _stackFirstHitSec;
        private int _tetherHitsInWave;
        private float _tetherFirstHitSec;
        private readonly ulong[] _tetherSources = new ulong[4];
        private readonly ulong[] _tetherTargets = new ulong[4];
        private int _tetherCount;
        private PartyBitMask _slashingResDownMask;

        public M1sRainingCatsComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _activationSec = 0f;
            _waveIndex = 0;
            _stackHitsInWave = 0;
            _stackFirstHitSec = 0f;
            _tetherHitsInWave = 0;
            _tetherFirstHitSec = 0f;
            _tetherCount = 0;
            _slashingResDownMask = PartyBitMask.Empty;
            Array.Clear(_tetherSources);
            Array.Clear(_tetherTargets);
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidRainingCatsFirst);
            sink.RegisterOwnedActionId(AidRainingCatsMid);
            sink.RegisterOwnedActionId(AidRainingCatsLast);
            sink.RegisterOwnedActionId(AidRainingCatsTether);
            sink.RegisterOwnedActionId(AidRainingCatsStack);
            sink.RegisterOwnedTetherId(TetherRainingCats);
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidSlashingResDown && (uint)actor.PartySlot < 8u)
                _slashingResDownMask = _slashingResDownMask.With(actor.PartySlot);
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidSlashingResDown && (uint)actor.PartySlot < 8u)
                _slashingResDownMask = _slashingResDownMask.Without(actor.PartySlot);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidRainingCatsFirst or AidRainingCatsMid or AidRainingCatsLast)
            {
                if (cast.ActionId == AidRainingCatsFirst)
                    _waveIndex = 0;
                else if (cast.ActionId == AidRainingCatsMid)
                    _waveIndex = Math.Min(_waveIndex + 1, 2);
                else
                    _waveIndex = 3;

                _activationSec = cast.EndSec + 0.8f;
                _stackHitsInWave = 0;
                _stackFirstHitSec = 0f;
                _tetherHitsInWave = 0;
                _tetherFirstHitSec = 0f;
            }
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId != TetherRainingCats)
                return;
            var targetId = source.IsPlayer ? source.EntityId : tether.TargetEntityId;
            if (targetId == 0UL)
                targetId = source.EntityId;
            for (var i = 0; i < _tetherCount; i++)
            {
                if (_tetherTargets[i] == targetId)
                {
                    _tetherSources[i] = source.EntityId;
                    return;
                }
            }
            if (_tetherCount < _tetherTargets.Length)
            {
                _tetherSources[_tetherCount] = source.EntityId;
                _tetherTargets[_tetherCount] = targetId;
                _tetherCount++;
            }
        }

        public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId != 0u && tether.TetherId != TetherRainingCats)
                return;
            var targetId = source.IsPlayer ? source.EntityId : tether.TargetEntityId;
            for (var i = _tetherCount - 1; i >= 0; i--)
            {
                var matchBySource = _tetherSources[i] == source.EntityId
                    && (tether.TargetEntityId == 0UL || _tetherTargets[i] == targetId);
                var matchByTarget = _tetherTargets[i] == source.EntityId
                    || (targetId != 0UL && _tetherTargets[i] == targetId);
                if (matchBySource || matchByTarget)
                {
                    _tetherCount--;
                    _tetherSources[i] = _tetherSources[_tetherCount];
                    _tetherTargets[i] = _tetherTargets[_tetherCount];
                    _tetherSources[_tetherCount] = 0UL;
                    _tetherTargets[_tetherCount] = 0UL;
                }
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidRainingCatsStack)
            {
                if (_stackHitsInWave == 0)
                    _stackFirstHitSec = nowSec;
                _stackHitsInWave++;
                if (_stackHitsInWave >= 2)
                {
                    _activationSec = 0f;
                    _stackHitsInWave = 0;
                    _stackFirstHitSec = 0f;
                }
            }
            else if (cast.ActionId == AidRainingCatsTether)
            {
                if (_tetherHitsInWave == 0)
                    _tetherFirstHitSec = nowSec;
                _tetherHitsInWave++;
                if (cast.TargetEntityId != 0UL)
                {
                    for (var i = _tetherCount - 1; i >= 0; i--)
                    {
                        if (_tetherTargets[i] == cast.TargetEntityId)
                        {
                            _tetherTargets[i] = _tetherTargets[--_tetherCount];
                            _tetherTargets[_tetherCount] = 0UL;
                            break;
                        }
                    }
                }
                if (_tetherHitsInWave >= 2 || _tetherCount == 0)
                {
                    _tetherCount = 0;
                    Array.Clear(_tetherTargets);
                    _tetherHitsInWave = 0;
                    _tetherFirstHitSec = 0f;
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_stackHitsInWave > 0 && world.NowSec > _stackFirstHitSec + 0.5f)
            {
                _activationSec = 0f;
                _stackHitsInWave = 0;
                _stackFirstHitSec = 0f;
            }
            if (_tetherHitsInWave > 0 && world.NowSec > _tetherFirstHitSec + 0.5f)
            {
                _tetherCount = 0;
                Array.Clear(_tetherTargets);
                _tetherHitsInWave = 0;
                _tetherFirstHitSec = 0f;
            }

            var liveSlashMask = _slashingResDownMask;
            for (var i = 0; i < world.Party.Length; i++)
            {
                var p = world.Party[i];
                var slot = p.PartySlot >= 0 ? p.PartySlot : i;
                if ((uint)slot >= 8u)
                    continue;
                if (world.HasStatus(p.EntityId, SidSlashingResDown))
                    liveSlashMask = liveSlashMask.With(slot);
            }
            _slashingResDownMask = liveSlashMask;
        }

        private bool IsDesignatedTetherTaker(PartyPosition pos, int slot, bool isMttt)
        {
            var hasSlashVuln = (uint)slot < 8u && _slashingResDownMask.Has(slot);
            if (isMttt)
            {
                // MTTT: Tanks take waves 0-1 (invuln wave 1) and waves 2-3 (unless debuffed in wave 2-3 -> Melees).
                if (_waveIndex <= 1)
                    return pos is PartyPosition.MT or PartyPosition.ST;
                if (pos is PartyPosition.MT or PartyPosition.ST)
                    return !hasSlashVuln;
                return !hasSlashVuln && pos is PartyPosition.D1 or PartyPosition.D2;
            }

            // Standard tether_swap: Tanks take odd waves (0, 2), Melees take even waves (1, 3), never taking with Slashing Res Down.
            if (hasSlashVuln)
                return false;
            return (_waveIndex % 2) == 0
                ? pos is PartyPosition.MT or PartyPosition.ST
                : pos is PartyPosition.D1 or PartyPosition.D2;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!world.HasPrimaryBoss)
                return;
            var origin = world.PrimaryBoss.PosXZ;
            var stratOpt = Module.ActiveStrategy.GetOption("raining_cats.strat", "tether_swap");
            var isMttt = string.Equals(stratOpt, "mttt", StringComparison.OrdinalIgnoreCase);

            var tetherEndSec = _activationSec > world.NowSec ? _activationSec : world.NowSec + 4f;
            var tetherStartSec = MathF.Max(world.NowSec, tetherEndSec - 0.35f);
            var selfId = world.Player.EntityId;
            var selfSlot = world.PlayerSlot;
            var selfHoldsTether = false;
            for (var i = 0; i < _tetherCount; i++)
            {
                var tid = _tetherTargets[i];
                if (tid == 0UL)
                    continue;
                if (tid == selfId)
                {
                    selfHoldsTether = true;
                    continue;
                }
                if (!world.TryFindActor(tid, out var target))
                    continue;
                var facing = FacingFromDirection(target.PosXZ - origin);
                sink.SubmitHazard(HazardSpec.Cone(
                    origin,
                    facing,
                    TetherConeRadius,
                    TetherConeHalfAngle,
                    tetherStartSec,
                    tetherEndSec,
                    HazardCertainty.AllyOwnedDynamic,
                    target.EntityId,
                    AidRainingCatsTether ^ unchecked((uint)tid),
                    dangerWeight: 1.5f, actionId: AidRainingCatsTether));
            }

            var selfIsDesignated = IsDesignatedTetherTaker(world.Player.PartyPosition, selfSlot, isMttt);
            var selfMask = (uint)selfSlot < 8u ? PartyBitMask.FromSlot(selfSlot) : PartyBitMask.All8;

            // Tether grab goal: designated tether-taker intercepts a tether currently held by a non-designated or debuffed ally.
            if (_tetherCount > 0 && selfIsDesignated && !selfHoldsTether)
            {
                var bestGrabDistSq = float.MaxValue;
                var bestMid = Vector2.Zero;
                var foundGrab = false;
                for (var i = 0; i < _tetherCount; i++)
                {
                    var tid = _tetherTargets[i];
                    if (tid == 0UL || tid == selfId || !world.TryFindActor(tid, out var holder) || holder.IsDead)
                        continue;
                    var holderSlot = holder.PartySlot;
                    if (holderSlot < 0)
                        world.TryFindPartySlot(tid, out holderSlot);
                    var holderValid = IsDesignatedTetherTaker(holder.PartyPosition, holderSlot, isMttt);
                    if (holderValid)
                        continue;

                    var mid = (origin + holder.PosXZ) * 0.5f;
                    var dSq = Vector2.DistanceSquared(world.Player.PosXZ, mid);
                    if (dSq < bestGrabDistSq)
                    {
                        bestGrabDistSq = dSq;
                        bestMid = mid;
                        foundGrab = true;
                    }
                }
                if (foundGrab)
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = bestMid,
                        RadiusYalms = 2.0f,
                        TargetPartyMask = selfMask,
                        Weight = 5.0f,
                        StartSec = world.NowSec,
                        EndSec = tetherEndSec,
                        IsMandatory = true
                    });
                    return;
                }
            }

            // Designated tether holder aims cone toward north-west / north-east flank away from party stacks.
            if (selfHoldsTether && selfIsDesignated)
            {
                var isLeft = world.Player.PartyPosition is PartyPosition.MT or PartyPosition.D1 or PartyPosition.H1 or PartyPosition.D3;
                var flankDir = Vector2.Normalize(new Vector2(isLeft ? -0.8f : 0.8f, -0.6f));
                var arena = world.Arena.ToArenaBounds();
                var rawAim = origin + flankDir * 10f;
                var aimSpot = arena.IsUnbounded ? rawAim : arena.ClampInside(rawAim, applyPlayerInset: true, extraMargin: 1.5f);
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = aimSpot,
                    RadiusYalms = 2.5f,
                    TargetPartyMask = selfMask,
                    Weight = 3.5f,
                    StartSec = world.NowSec,
                    EndSec = tetherEndSec,
                    IsMandatory = false
                });
            }

            if (_activationSec <= world.NowSec)
                return;

            var closestIdx = -1;
            var farthestIdx = -1;
            var minDistSq = float.MaxValue;
            var maxDistSq = -1f;
            var tetheredMask = PartyBitMask.Empty;
            var party = world.Party;
            for (var i = 0; i < party.Length; i++)
            {
                var p = party[i];
                if (p.IsDead)
                    continue;
                var slot = p.PartySlot >= 0 ? p.PartySlot : i;
                var isTethered = false;
                for (var t = 0; t < _tetherCount; t++)
                {
                    if (_tetherTargets[t] == p.EntityId)
                    {
                        isTethered = true;
                        if ((uint)slot < 8u)
                            tetheredMask = tetheredMask.With(slot);
                        break;
                    }
                }
                if (isTethered)
                    continue;
                var d = Vector2.DistanceSquared(p.PosXZ, origin);
                if (d < minDistSq)
                {
                    minDistSq = d;
                    closestIdx = i;
                }
                if (d > maxDistSq)
                {
                    maxDistSq = d;
                    farthestIdx = i;
                }
            }

            if (closestIdx < 0)
                return;

            var selfExcluded = (uint)selfSlot < 8u && tetheredMask.Has(selfSlot);
            var stackHazStart = MathF.Max(world.NowSec, _activationSec - 0.35f);

            if (selfExcluded)
            {
                ref readonly var closeMember = ref party[closestIdx];
                sink.SubmitHazard(HazardSpec.Circle(
                    closeMember.PosXZ,
                    StackRadius,
                    stackHazStart,
                    _activationSec,
                    HazardCertainty.DeterministicStatic,
                    closeMember.EntityId,
                    AidRainingCatsStack ^ unchecked((uint)closeMember.EntityId),
                    dangerWeight: 2.5f,
                    targetPartyMask: selfMask, actionId: AidRainingCatsStack));

                if (farthestIdx >= 0 && farthestIdx != closestIdx)
                {
                    ref readonly var farMember = ref party[farthestIdx];
                    sink.SubmitHazard(HazardSpec.Circle(
                        farMember.PosXZ,
                        StackRadius,
                        stackHazStart,
                        _activationSec,
                        HazardCertainty.DeterministicStatic,
                        farMember.EntityId,
                        AidRainingCatsStack ^ unchecked((uint)farMember.EntityId),
                        dangerWeight: 2.5f,
                        targetPartyMask: selfMask, actionId: AidRainingCatsStack));
                }
                return;
            }

            var eligibleMask = PartyBitMask.All8 & ~tetheredMask;
            if (farthestIdx < 0 || farthestIdx == closestIdx)
            {
                ref readonly var sole = ref party[closestIdx];
                if (sole.EntityId != selfId)
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.StackOnAlly,
                        TargetXZ = sole.PosXZ,
                        RadiusYalms = 3.2f,
                        TargetEntityId = sole.EntityId,
                        TargetPartyMask = eligibleMask,
                        Weight = 4.5f,
                        StartSec = world.NowSec,
                        EndSec = _activationSec,
                        IsMandatory = true
                    });
                }
                return;
            }

            ref readonly var closeTarget = ref party[closestIdx];
            ref readonly var farTarget = ref party[farthestIdx];
            if (closeTarget.EntityId == selfId)
            {
                sink.SubmitHazard(HazardSpec.Circle(
                    farTarget.PosXZ,
                    StackRadius,
                    stackHazStart,
                    _activationSec,
                    HazardCertainty.DeterministicStatic,
                    farTarget.EntityId,
                    AidRainingCatsStack ^ unchecked((uint)farTarget.EntityId),
                    dangerWeight: 2.5f, actionId: AidRainingCatsStack));
                return;
            }
            if (farTarget.EntityId == selfId)
            {
                sink.SubmitHazard(HazardSpec.Circle(
                    closeTarget.PosXZ,
                    StackRadius,
                    stackHazStart,
                    _activationSec,
                    HazardCertainty.DeterministicStatic,
                    closeTarget.EntityId,
                    AidRainingCatsStack ^ unchecked((uint)closeTarget.EntityId),
                    dangerWeight: 2.5f, actionId: AidRainingCatsStack));
                return;
            }

            const PartyPositionMask group1Mask = PartyPositionMask.MT | PartyPositionMask.H1 | PartyPositionMask.D1 | PartyPositionMask.D3;
            const PartyPositionMask group2Mask = PartyPositionMask.ST | PartyPositionMask.H2 | PartyPositionMask.D2 | PartyPositionMask.D4;
            var lpCloseOpt = Module.ActiveStrategy.GetOption("raining_cats.lp_close", "g1");
            var closeMask = string.Equals(lpCloseOpt, "g2", StringComparison.OrdinalIgnoreCase)
                ? group2Mask
                : group1Mask;
            var farMask = closeMask == group1Mask ? group2Mask : group1Mask;

            var selfPosBit = world.Player.PartyPosition != PartyPosition.None
                ? world.Player.PartyPosition.ToMask()
                : PartyPositionMask.None;
            if (selfPosBit != PartyPositionMask.None)
            {
                if ((closeMask & selfPosBit) != PartyPositionMask.None)
                {
                    sink.SubmitHazard(HazardSpec.Circle(
                        farTarget.PosXZ,
                        StackRadius,
                        stackHazStart,
                        _activationSec,
                        HazardCertainty.DeterministicStatic,
                        farTarget.EntityId,
                        AidRainingCatsStack ^ unchecked((uint)farTarget.EntityId),
                        dangerWeight: 2.5f, actionId: AidRainingCatsStack));
                }
                else if ((farMask & selfPosBit) != PartyPositionMask.None)
                {
                    sink.SubmitHazard(HazardSpec.Circle(
                        closeTarget.PosXZ,
                        StackRadius,
                        stackHazStart,
                        _activationSec,
                        HazardCertainty.DeterministicStatic,
                        closeTarget.EntityId,
                        AidRainingCatsStack ^ unchecked((uint)closeTarget.EntityId),
                        dangerWeight: 2.5f, actionId: AidRainingCatsStack));
                }
            }

            var slotAllowed = eligibleMask;
            var closeSlot = closeTarget.PartySlot >= 0 ? closeTarget.PartySlot : closestIdx;
            var farSlot = farTarget.PartySlot >= 0 ? farTarget.PartySlot : farthestIdx;
            if ((uint)closeSlot < 8u && closeSlot != selfSlot)
                slotAllowed = slotAllowed.Without(closeSlot);
            if ((uint)farSlot < 8u && farSlot != selfSlot)
                slotAllowed = slotAllowed.Without(farSlot);

            var slots = default(SlotCandidateBuffer8);
            slots[0] = new SlotCandidateSpec
            {
                SlotIndex = 0,
                AnchorXZ = closeTarget.PosXZ,
                CoreRadiusYalms = 3.2f,
                AllowedPositions = closeMask,
                ForbiddenPartyMask = tetheredMask,
                IsVitalSlot = true,
                MinSoakers = 2,
                MaxSoakers = 3
            };
            slots[1] = new SlotCandidateSpec
            {
                SlotIndex = 1,
                AnchorXZ = farTarget.PosXZ,
                CoreRadiusYalms = 3.2f,
                AllowedPositions = farMask,
                ForbiddenPartyMask = tetheredMask,
                IsVitalSlot = true,
                MinSoakers = 2,
                MaxSoakers = 3
            };

            sink.SubmitSlotAssignment(new SlotAssignmentSpec
            {
                RuleId = AidRainingCatsStack,
                StageIndex = 0,
                Mode = SlotAssignmentMode.PriorityQueue,
                SlotCount = 2,
                Slots = slots,
                ResolveAtSec = _activationSec,
                AllowedPartyMask = slotAllowed
            });
        }
    }

    /// <summary>
    /// Tracks Predaceous Pounce 6 charge-and-circle telegraph pairs (12 total shapes).
    /// </summary>
    private sealed class M1sPredaceousPounceComponent : EncounterComponent
    {
        private struct PounceEntry
        {
            public bool IsRect;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float LengthOrRadius;
            public float HalfWidth;
            public float StartSec;
            public float EndSec;
            public uint ActionId;
            public bool IsPredicted;
        }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        private readonly PounceEntry[] _entries = new PounceEntry[12];
        private int _count;

        public bool HasActivePounces => _count > 0;

        public M1sPredaceousPounceComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _count = 0;
            Array.Clear(_entries);
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidPredaceousPounceTelegraphCharge1);
            sink.RegisterOwnedActionId(AidPredaceousPounceTelegraphCircle1);
            sink.RegisterOwnedActionId(AidPredaceousPounceTelegraphCharge2);
            sink.RegisterOwnedActionId(AidPredaceousPounceTelegraphCircle2);
            sink.RegisterOwnedActionId(AidPredaceousPounceTelegraphCharge3);
            sink.RegisterOwnedActionId(AidPredaceousPounceTelegraphCircle3);
            sink.RegisterOwnedActionId(AidPredaceousPounceTelegraphCharge4);
            sink.RegisterOwnedActionId(AidPredaceousPounceTelegraphCircle4);
            sink.RegisterOwnedActionId(AidPredaceousPounceTelegraphCharge5);
            sink.RegisterOwnedActionId(AidPredaceousPounceTelegraphCircle5);
            sink.RegisterOwnedActionId(AidPredaceousPounceTelegraphCharge6);
            sink.RegisterOwnedActionId(AidPredaceousPounceTelegraphCircle6);
            sink.RegisterOwnedActionId(AidPredaceousPounceJumpFirst);
            sink.RegisterOwnedActionId(AidPredaceousPounceJumpRest);
            sink.RegisterOwnedActionId(AidPredaceousPounceCharge1);
            sink.RegisterOwnedActionId(AidPredaceousPounceCircle1);
            sink.RegisterOwnedActionId(AidPredaceousPounceCharge2);
            sink.RegisterOwnedActionId(AidPredaceousPounceCircle2);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidPredaceousPounceTelegraphCharge1:
                case AidPredaceousPounceTelegraphCharge2:
                case AidPredaceousPounceTelegraphCharge3:
                case AidPredaceousPounceTelegraphCharge4:
                case AidPredaceousPounceTelegraphCharge5:
                case AidPredaceousPounceTelegraphCharge6:
                {
                    var target = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    var delta = target - caster.PosXZ;
                    InsertSorted(new PounceEntry
                    {
                        IsRect = true,
                        OriginXZ = caster.PosXZ,
                        FacingRad = FacingFromDirection(delta),
                        LengthOrRadius = delta.Length(),
                        HalfWidth = 3f,
                        StartSec = nowSec,
                        EndSec = cast.EndSec,
                        ActionId = cast.ActionId
                    }, nowSec);
                    break;
                }
                case AidPredaceousPounceTelegraphCircle1:
                case AidPredaceousPounceTelegraphCircle2:
                case AidPredaceousPounceTelegraphCircle3:
                case AidPredaceousPounceTelegraphCircle4:
                case AidPredaceousPounceTelegraphCircle5:
                case AidPredaceousPounceTelegraphCircle6:
                {
                    InsertSorted(new PounceEntry
                    {
                        IsRect = false,
                        OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                        FacingRad = 0f,
                        LengthOrRadius = 11f,
                        HalfWidth = 0f,
                        StartSec = nowSec,
                        EndSec = cast.EndSec,
                        ActionId = cast.ActionId
                    }, nowSec);
                    break;
                }
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidPredaceousPounceCharge1:
                case AidPredaceousPounceCharge2:
                case AidPredaceousPounceCircle1:
                case AidPredaceousPounceCircle2:
                    if (_count > 0)
                    {
                        for (var i = 1; i < _count; i++)
                            _entries[i - 1] = _entries[i];
                        _entries[--_count] = default;
                    }
                    break;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_count == 0)
                return;
            var write = 0;
            for (var i = 0; i < _count; i++)
            {
                if (world.NowSec <= _entries[i].EndSec + 0.5f)
                    _entries[write++] = _entries[i];
            }
            for (var i = write; i < _count; i++)
                _entries[i] = default;
            _count = write;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                var e = _entries[i];
                var spec = e.IsRect
                    ? HazardSpec.Rect(
                        e.OriginXZ,
                        e.FacingRad,
                        e.LengthOrRadius,
                        e.HalfWidth,
                        e.StartSec,
                        e.EndSec,
                        backLengthYalms: 0f,
                        certainty: HazardCertainty.DeterministicStatic,
                        ownerEntityId: 0UL,
                        id: e.ActionId,
                        dangerWeight: i < 2 ? 1f : 0.6f, actionId: e.ActionId)
                    : HazardSpec.Circle(
                        e.OriginXZ,
                        e.LengthOrRadius,
                        e.StartSec,
                        e.EndSec,
                        HazardCertainty.DeterministicStatic,
                        0UL,
                        e.ActionId,
                        dangerWeight: i < 2 ? 1f : 0.6f, actionId: e.ActionId);
                if (i < 2)
                    sink.SubmitHazard(in spec);
                else
                    sink.SubmitFutureHazard(in spec);
            }
        }

        private void InsertSorted(in PounceEntry entry, float nowSec)
        {
            if (_count >= _entries.Length)
                return;
            var idx = _count++;
            while (idx > 0 && _entries[idx - 1].EndSec > entry.EndSec)
            {
                _entries[idx] = _entries[idx - 1];
                idx--;
            }
            _entries[idx] = entry;

            if (_count == 12)
            {
                for (var i = 0; i < _count; i++)
                    _entries[i].EndSec = nowSec + 13.5f + i * 0.5f;
            }
        }
    }
}
