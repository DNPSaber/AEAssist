using System;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Ex70b;

/// <summary>
/// Encounter script for Ex2 Zoraal Ja (CFC 996, Territory 1201).
/// Hand-translated from BossModReborn Dawntrail/Extreme/Ex2ZoraalJa (inherits T02ZoraalJa default bounds).
/// Zero-alloc hot paths, dynamic DawnOfAnAge/DrumOfVollok arena bounds, and complete ID ownership.
/// </summary>
public sealed class Ex70bEncounterScript : EcsEncounterModule
{
    public const string Key = "ex70b";
    public const uint MapTerritoryId = 1201u;
    public static readonly Vector2 BaseArenaCenterXZ = new(100f, 100f);
    public const float DefaultArenaHalfExtent = 20f;
    public const float SmallArenaHalfExtent = 10f;
    public const float QuarterPi = MathF.PI * 0.25f;
    public const float HalfPi = MathF.PI * 0.5f;

    public const uint OidBoss = 0x42B5u;
    public const uint OidFangVollokSmall = 0x42B7u;
    public const uint OidFangVollokLarge = 0x42B8u;
    public const uint OidFangBlade = 0x42ABu;
    public const uint OidProjectionCircle = 0x4156u;
    public const uint OidProjectionDonut = 0x4157u;
    public const uint OidProjectionTurmoil = 0x42BDu;
    public const uint OidBitingWind = 0x42BEu;

    public const uint SidProjection = 4047u;

    public const uint IconChasmOfVollok = 185u;
    public const uint IconBitterWhirlwind = 343u;
    public const uint IconDrumOfVollok = 539u;

    public const uint TetherRegicidalRage = 89u;
    public const uint TetherForgedTrack = 86u;
    public const uint TetherBurningChains = 128u;

    private const float DegToRad = MathF.PI / 180f;

    internal const ushort ModIdSmallSquare = 10;
    internal const short ModPrioSmallSquare = 20;
    internal const ushort ModIdDualPlatform = 20;
    internal const short ModPrioDualPlatform = 30;

    public Ex70bEncounterScript()
        : base(ArenaBoundsSpec.Rect(BaseArenaCenterXZ, DefaultArenaHalfExtent, DefaultArenaHalfExtent, QuarterPi))
    {
        RegisterComponents();
    }

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public override void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(ArenaBoundsSpec.Rect(BaseArenaCenterXZ, DefaultArenaHalfExtent, DefaultArenaHalfExtent, QuarterPi));
        b.SimpleAoe(37794u, HazardShape.Cross, 30f, 2f, 0f, origin: AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(37795u, HazardShape.Cross, 30f, 4f, 0f, origin: AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(37796u, HazardShape.Cross, 40f, 2f, 0f, origin: AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(37793u, HazardShape.Circle, 10f, 0f, 0f, origin: AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(37792u, HazardShape.Donut, 30f, 10f, 0f, origin: AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(37791u, HazardShape.Rect, 60f, 60f, 0f, origin: AoeOriginSource.CastLocation, isCharge: false);

        b.CombatHint(CombatHintKind.TankSwap, actionId: 39229u, severity: 5, hintCode: "tank_swap");
        b.CombatHint(CombatHintKind.TankBuster, actionId: 39230u, severity: 4, hintCode: "bitter_whirlwind_1");
        b.CombatHint(CombatHintKind.TankBuster, actionId: 39232u, severity: 4, hintCode: "bitter_whirlwind_rest");
        b.CombatHint(CombatHintKind.TankBuster, actionId: 39227u, severity: 4, hintCode: "regicidal_rage");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 37781u, severity: 3, hintCode: "burning_chains");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 37782u, severity: 3, hintCode: "burning_chains_aoe");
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
        var arena = new DawnOfAnAgeArenaComponent(this);
        var projection = new ProjectionComponent(this, arena);

        ActivatePersistentComponent(arena);
        ActivatePersistentComponent(new ForwardBackwardHalfComponent(this));
        ActivatePersistentComponent(new ChasmOfVollokComponent(this, arena));
        ActivatePersistentComponent(new ForgedTrackComponent(this, arena));
        ActivatePersistentComponent(new DrumOfVollokKnockbackComponent(this));
        ActivatePersistentComponent(new AeroIIIComponent(this));
        ActivatePersistentComponent(projection);
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 8f, 0f, actionId: 39228u, iconId: 0u, tetherId: TetherRegicidalRage, isTankBuster: true, defaultDurationSec: 8.0f));
        ActivatePersistentComponent(new TetherComponent(this, TetherRegicidalRage, TetherMechanicKind.InterceptTether, distanceYalms: 20f));
        ActivatePersistentComponent(new TetherComponent(this, TetherBurningChains, TetherMechanicKind.Chains, distanceYalms: 20f));
        ActivatePersistentComponent(new StackWithCastComponent(
            this,
            37775u,
            4f,
            isDonutStack: false,
            donutInnerRadiusYalms: 0f,
            groupingMode: PartyGroupingMode.PartnerPairs,
            partnerPreset: PartnerPairPreset.SupportMelee));
        ActivatePersistentComponent(new LineStackComponent(this, 0u, 38055u, lengthYalms: 100f, halfWidthYalms: 4f, durationSec: 5.3f, castActionId: 35567u));
    }

    private static Vector2 OrthoL(Vector2 v) => new(v.Y, -v.X);
    private static Vector2 OrthoR(Vector2 v) => new(-v.Y, v.X);

    /// <summary>
    /// Manages dynamic DawnOfAnAge arena shrinkage (20y -> 10y rotated square),
    /// DrumOfVollokPlatforms dual-square expansion (NW/NE), Actualize reset, and raidwide/enrage hints.
    /// </summary>
    private sealed class DawnOfAnAgeArenaComponent : EncounterComponent
    {
        private bool _shrinkWarningActive;
        private float _shrinkStartSec;
        private float _shrinkEndSec;
        private bool _dualPlatformActive;
        private Vector2 _secondCenterXZ;

        private bool _hintActive;
        private uint _hintActionId;
        private float _hintEndSec;
        private byte _hintSeverity;
        private string _hintCode = string.Empty;

        private readonly Ex70bEncounterScript _script;

        public Vector2 CurrentCenterXZ { get; private set; } = BaseArenaCenterXZ;
        public bool IsDualPlatform => _dualPlatformActive;

        public DawnOfAnAgeArenaComponent(Ex70bEncounterScript module) : base(module)
        {
            _script = module;
        }

        public override void Reset()
        {
            _shrinkWarningActive = false;
            _dualPlatformActive = false;
            _hintActive = false;
            CurrentCenterXZ = BaseArenaCenterXZ;
            _script.ClearArenaModifierSynced(ModIdDualPlatform);
            _script.ClearArenaModifierSynced(ModIdSmallSquare);
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(37783u); // DawnOfAnAge
            sink.RegisterOwnedActionId(37784u); // Actualize
            sink.RegisterOwnedActionId(39274u); // Enrage
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var end = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
            switch (cast.ActionId)
            {
                case 37783u: // DawnOfAnAge
                    _shrinkWarningActive = true;
                    _shrinkStartSec = nowSec;
                    _shrinkEndSec = end + 0.9f;
                    SetHint(37783u, end, 4, "dawn_of_an_age");
                    break;
                case 37784u: // Actualize
                    _dualPlatformActive = false;
                    _shrinkWarningActive = false;
                    CurrentCenterXZ = BaseArenaCenterXZ;
                    _script.ClearArenaModifierSynced(ModIdDualPlatform);
                    _script.ClearArenaModifierSynced(ModIdSmallSquare);
                    SetHint(37784u, end, 4, "actualize");
                    break;
                case 39274u: // Enrage
                    SetHint(39274u, end, 5, "enrage");
                    break;
            }
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if (mapEffect.Index != 0x0B)
                return;

            switch (mapEffect.State)
            {
                case 0x00200010u:
                    _shrinkWarningActive = false;
                    _dualPlatformActive = false;
                    CurrentCenterXZ = BaseArenaCenterXZ;
                    _script.ClearArenaModifierSynced(ModIdDualPlatform);
                    var smallBounds = ArenaBoundsSpec.Rect(
                        BaseArenaCenterXZ, SmallArenaHalfExtent, SmallArenaHalfExtent, QuarterPi);
                    _script.SetArenaModifierSynced(ModIdSmallSquare, ModPrioSmallSquare, ArenaModifierOp.ReplaceOuter, in smallBounds);
                    break;
                case 0x00800040u: // top square NW (BMR coordinates)
                    ApplyDualPlatform(new Vector2(121.2132f, 78.7868f));
                    break;
                case 0x02000100u: // top square NE (BMR coordinates)
                    ApplyDualPlatform(new Vector2(78.7868f, 78.7868f));
                    break;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == 37784u)
            {
                _dualPlatformActive = false;
                CurrentCenterXZ = BaseArenaCenterXZ;
                _script.ClearArenaModifierSynced(ModIdDualPlatform);
                _script.ClearArenaModifierSynced(ModIdSmallSquare);
                _hintActive = false;
            }
            else if (cast.ActionId == 37783u || cast.ActionId == 39274u)
            {
                _hintActive = false;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_shrinkWarningActive && world.NowSec > _shrinkEndSec + 1.5f)
                _shrinkWarningActive = false;
            if (_hintActive && world.NowSec > _hintEndSec + 0.5f)
                _hintActive = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_shrinkWarningActive)
            {
                // Exact outer border outside the 10y rotated square using 4 outer rects.
                var u = MechanicsMath.DirectionFromFacing(QuarterPi);
                var v = MechanicsMath.DirectionFromFacing(-QuarterPi);
                sink.SubmitHazard(HazardSpec.Rect(BaseArenaCenterXZ + u * 20f, QuarterPi, 10f, 30f, _shrinkStartSec, _shrinkEndSec, backLengthYalms: 10f, id: 72001u, dangerWeight: 2.5f, actionId: 37783u));
                sink.SubmitHazard(HazardSpec.Rect(BaseArenaCenterXZ - u * 20f, QuarterPi, 10f, 30f, _shrinkStartSec, _shrinkEndSec, backLengthYalms: 10f, id: 72002u, dangerWeight: 2.5f, actionId: 37783u));
                sink.SubmitHazard(HazardSpec.Rect(BaseArenaCenterXZ + v * 20f, -QuarterPi, 10f, 30f, _shrinkStartSec, _shrinkEndSec, backLengthYalms: 10f, id: 72003u, dangerWeight: 2.5f, actionId: 37783u));
                sink.SubmitHazard(HazardSpec.Rect(BaseArenaCenterXZ - v * 20f, -QuarterPi, 10f, 30f, _shrinkStartSec, _shrinkEndSec, backLengthYalms: 10f, id: 72004u, dangerWeight: 2.5f, actionId: 37783u));
            }

            if (_dualPlatformActive)
            {
                sink.SubmitPlatformIsland(new PlatformIslandSpec
                {
                    IslandId = 0,
                    Bounds = ArenaBoundsSpec.Rect(BaseArenaCenterXZ, SmallArenaHalfExtent, SmallArenaHalfExtent, QuarterPi),
                    ElevationY = 0f,
                    IsWalkableNow = true
                });
                sink.SubmitPlatformIsland(new PlatformIslandSpec
                {
                    IslandId = 1,
                    Bounds = ArenaBoundsSpec.Rect(_secondCenterXZ, SmallArenaHalfExtent, SmallArenaHalfExtent, QuarterPi),
                    ElevationY = 0f,
                    IsWalkableNow = true
                });
            }

            if (_hintActive)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Raidwide,
                    SourceEntityId = world.HasPrimaryBoss ? world.PrimaryBoss.EntityId : 0UL,
                    ActionOrStatusId = _hintActionId,
                    TriggerAtSec = _hintEndSec,
                    Severity = _hintSeverity,
                    HintCode = _hintCode,
                    TargetPartyMask = PartyBitMask.All8
                });
            }
        }

        private void ApplyDualPlatform(Vector2 secondCenter)
        {
            _shrinkWarningActive = false;
            _dualPlatformActive = true;
            _secondCenterXZ = secondCenter;
            var mid = (BaseArenaCenterXZ + secondCenter) * 0.5f;
            var rot = MechanicsMath.FacingBetween(BaseArenaCenterXZ, secondCenter);
            CurrentCenterXZ = mid;
            _script.ClearArenaModifierSynced(ModIdSmallSquare);
            var dualBounds = ArenaBoundsSpec.Rect(mid, SmallArenaHalfExtent, 25f, rot);
            _script.SetArenaModifierSynced(ModIdDualPlatform, ModPrioDualPlatform, ArenaModifierOp.ReplaceOuter, in dualBounds);
        }

        private void SetHint(uint actionId, float endSec, byte severity, string code)
        {
            _hintActive = true;
            _hintActionId = actionId;
            _hintEndSec = endSec;
            _hintSeverity = severity;
            _hintCode = code;
        }
    }

    /// <summary>
    /// Handles ForwardHalfR/L, BackwardHalfR/L (short & long variants), and HalfFullR/L side cleaves.
    /// </summary>
    private sealed class ForwardBackwardHalfComponent : EncounterComponent
    {
        private struct RectEntry
        {
            public bool IsHalfFull;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float Length;
            public float HalfWidth;
            public float BackLength;
            public float StartSec;
            public float EndSec;
            public uint Id;
        }

        private const int MaxEntries = 8;
        private readonly RectEntry[] _entries = new RectEntry[MaxEntries];
        private int _count;
        private uint _nextSeq = 1u;

        public ForwardBackwardHalfComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _count = 0;
            _nextSeq = 1u;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(37736u); // HalfFullR
            sink.RegisterOwnedActionId(37737u); // HalfFullL
            sink.RegisterOwnedActionId(37755u); // ForwardHalfR
            sink.RegisterOwnedActionId(37756u); // ForwardHalfL
            sink.RegisterOwnedActionId(37757u); // BackwardHalfR
            sink.RegisterOwnedActionId(37758u); // BackwardHalfL
            sink.RegisterOwnedActionId(37759u); // ForwardEdge
            sink.RegisterOwnedActionId(37760u); // HalfFullShortAOE
            sink.RegisterOwnedActionId(37790u); // HalfFullLongAOE
            sink.RegisterOwnedActionId(39282u); // BackwardEdge
            sink.RegisterOwnedActionId(39322u); // ForwardHalfLongR
            sink.RegisterOwnedActionId(39323u); // ForwardHalfLongL
            sink.RegisterOwnedActionId(39324u); // BackwardHalfLongR
            sink.RegisterOwnedActionId(39325u); // BackwardHalfLongL
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var end = cast.EndSec > nowSec ? cast.EndSec : nowSec + 8.0f;
            switch (cast.ActionId)
            {
                case 37755u: // ForwardHalfR
                case 39322u: // ForwardHalfLongR
                    AddPair(caster.PosXZ, cast.RotationRad, front: true, left: false, nowSec, end);
                    break;
                case 37756u: // ForwardHalfL
                case 39323u: // ForwardHalfLongL
                    AddPair(caster.PosXZ, cast.RotationRad, front: true, left: true, nowSec, end);
                    break;
                case 37757u: // BackwardHalfR
                case 39324u: // BackwardHalfLongR
                    AddPair(caster.PosXZ, cast.RotationRad, front: false, left: false, nowSec, end);
                    break;
                case 37758u: // BackwardHalfL
                case 39325u: // BackwardHalfLongL
                    AddPair(caster.PosXZ, cast.RotationRad, front: false, left: true, nowSec, end);
                    break;
                case 37736u: // HalfFullR
                case 37737u: // HalfFullL
                {
                    var cleaveDir = cast.RotationRad + (cast.ActionId == 37737u ? HalfPi : -HalfPi);
                    AddRect(isHalfFull: true, cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                        cleaveDir, 60f, 60f, 0f, nowSec, end);
                    break;
                }
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == 37760u || cast.ActionId == 37759u || cast.ActionId == 39282u)
                ClearByKind(isHalfFull: false);
            else if (cast.ActionId == 37790u)
                ClearByKind(isHalfFull: true);
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _entries[i].EndSec + 1.5f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                ref readonly var e = ref _entries[i];
                sink.SubmitHazard(HazardSpec.Rect(
                    e.OriginXZ, e.FacingRad, e.Length, e.HalfWidth, e.StartSec, e.EndSec,
                    backLengthYalms: e.BackLength, id: e.Id, dangerWeight: 2.5f, actionId: e.IsHalfFull ? 37790u : 37760u));
            }
        }

        private void AddPair(Vector2 posXZ, float rotRad, bool front, bool left, float startSec, float endSec)
        {
            var cleaveDir = rotRad + (front ? MathF.PI : 0f);
            AddRect(isHalfFull: false, posXZ, cleaveDir, 50f, 30f, 10f, startSec, endSec);
            AddRect(isHalfFull: false, posXZ, cleaveDir + (left ? HalfPi : -HalfPi), 60f, 60f, 0f, startSec, endSec);
        }

        private void AddRect(bool isHalfFull, Vector2 originXZ, float facingRad, float length, float halfWidth, float backLen, float startSec, float endSec)
        {
            if (_count >= MaxEntries)
                return;
            _entries[_count++] = new RectEntry
            {
                IsHalfFull = isHalfFull,
                OriginXZ = originXZ,
                FacingRad = facingRad,
                Length = length,
                HalfWidth = halfWidth,
                BackLength = backLen,
                StartSec = startSec,
                EndSec = endSec,
                Id = 72100u + (_nextSeq++ & 0x3Fu)
            };
        }

        private void ClearByKind(bool isHalfFull)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_entries[i].IsHalfFull == isHalfFull)
                    RemoveAt(i);
            }
        }

        private void RemoveAt(int idx)
        {
            var last = --_count;
            if (idx < last)
                _entries[idx] = _entries[last];
        }
    }

    /// <summary>
    /// Handles ChasmOfVollokFangSmall (37785/37786), ChasmOfVollokFangLarge (37779/37780),
    /// and ChasmOfVollokPlayer cell mirrors (Icon 185, AID 37769).
    /// </summary>
    private sealed class ChasmOfVollokComponent : EncounterComponent
    {
        private struct FangEntry
        {
            public bool IsLarge;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float StartSec;
            public float EndSec;
            public uint Id;
        }

        private struct PlayerTargetEntry
        {
            public ulong EntityId;
            public float StartSec;
            public float EndSec;
        }

        private const int MaxFangs = 32;
        private const int MaxTargets = 8;
        private const float PlatformOffset = 21.2132f;

        private readonly DawnOfAnAgeArenaComponent _arena;
        private readonly FangEntry[] _fangs = new FangEntry[MaxFangs];
        private int _fangCount;
        private readonly PlayerTargetEntry[] _targets = new PlayerTargetEntry[MaxTargets];
        private int _targetCount;
        private readonly Vector2 _localX = MechanicsMath.DirectionFromFacing(-135f * DegToRad);
        private readonly Vector2 _localZ = MechanicsMath.DirectionFromFacing(135f * DegToRad);
        private uint _nextSeq = 1u;

        public ChasmOfVollokComponent(EncounterModule module, DawnOfAnAgeArenaComponent arena)
            : base(module)
        {
            _arena = arena;
        }

        public override void Reset()
        {
            _fangCount = 0;
            _targetCount = 0;
            _nextSeq = 1u;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedHeadmarkerId(IconChasmOfVollok);
            sink.RegisterOwnedActionId(37769u); // ChasmOfVollokPlayer
            sink.RegisterOwnedActionId(37778u); // VollokLarge
            sink.RegisterOwnedActionId(37779u); // VollokLargeAOE
            sink.RegisterOwnedActionId(37780u); // ChasmOfVollokFangLargeAOE
            sink.RegisterOwnedActionId(37785u); // ChasmOfVollokFangSmall
            sink.RegisterOwnedActionId(37786u); // ChasmOfVollokFangSmallAOE
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var center = _arena.CurrentCenterXZ;
            if (cast.ActionId == 37785u) // ChasmOfVollokFangSmall
            {
                var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                var off = new Vector2(
                    pos.X > center.X ? -PlatformOffset : PlatformOffset,
                    pos.Y > center.Y ? -PlatformOffset : PlatformOffset);
                AddFang(isLarge: false, pos + off, cast.RotationRad, nowSec, cast.EndSec > nowSec ? cast.EndSec : nowSec + 8.0f);
            }
            else if (cast.ActionId == 37779u) // VollokLargeAOE
            {
                var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                var end = cast.EndSec > nowSec ? cast.EndSec : nowSec + 8.0f;
                AddFang(isLarge: true, pos, cast.RotationRad, nowSec, end);
                var mainOffset = BaseArenaCenterXZ - center;
                var fangOffset = pos - center;
                var mirrorOffset = Vector2.Dot(fangOffset, mainOffset) > 0f ? -2f * mainOffset : 2f * mainOffset;
                AddFang(isLarge: true, pos + mirrorOffset, cast.RotationRad, nowSec, end);
            }
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId != IconChasmOfVollok)
                return;
            var id = targetEntityId != 0UL ? targetEntityId : actor.EntityId;
            if (id == 0UL)
                return;
            for (var i = 0; i < _targetCount; i++)
            {
                if (_targets[i].EntityId == id)
                {
                    _targets[i].StartSec = nowSec;
                    _targets[i].EndSec = nowSec + 6.1f;
                    return;
                }
            }
            if (_targetCount < MaxTargets)
            {
                _targets[_targetCount++] = new PlayerTargetEntry
                {
                    EntityId = id,
                    StartSec = nowSec,
                    EndSec = nowSec + 6.1f
                };
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == 37786u)
                ClearFangs(isLarge: false);
            else if (cast.ActionId == 37780u)
                ClearFangs(isLarge: true);
            else if (cast.ActionId == 37769u)
                _targetCount = 0;
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _fangCount - 1; i >= 0; i--)
            {
                if (world.NowSec > _fangs[i].EndSec + 1.0f)
                    RemoveFangAt(i);
            }
            for (var i = _targetCount - 1; i >= 0; i--)
            {
                if (world.NowSec > _targets[i].EndSec + 0.5f)
                {
                    RemoveTargetAt(i);
                    continue;
                }
                if (world.TryFindActor(_targets[i].EntityId, out var a) && a.IsDead)
                    RemoveTargetAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _fangCount; i++)
            {
                ref readonly var f = ref _fangs[i];
                if (f.IsLarge)
                {
                    sink.SubmitHazard(HazardSpec.Rect(
                        f.OriginXZ, f.FacingRad, 10f, 5f, f.StartSec, f.EndSec,
                        backLengthYalms: 0f, id: f.Id, dangerWeight: 2.5f, actionId: 37780u));
                }
                else
                {
                    sink.SubmitHazard(HazardSpec.Rect(
                        f.OriginXZ, f.FacingRad, 5f, 2.5f, f.StartSec, f.EndSec,
                        backLengthYalms: 0f, id: f.Id, dangerWeight: 2.2f, actionId: 37786u));
                }
            }

            if (_targetCount == 0)
                return;

            var selfId = world.Player.EntityId;
            var platformOffset = 2f * (_arena.CurrentCenterXZ - BaseArenaCenterXZ);
            var hasMirror = platformOffset.LengthSquared() > 1e-4f;
            var idBase = 72300u;

            for (var i = 0; i < _targetCount; i++)
            {
                ref readonly var t = ref _targets[i];
                if (t.EntityId == selfId)
                    continue;
                if (!world.TryFindActor(t.EntityId, out var target) || target.IsDead)
                    continue;

                var playerOffset = target.PosXZ - BaseArenaCenterXZ;
                var px = Vector2.Dot(_localX, playerOffset);
                var pz = Vector2.Dot(_localZ, playerOffset);
                if (MathF.Abs(px) >= 15f || MathF.Abs(pz) >= 15f)
                {
                    playerOffset -= platformOffset;
                    px = Vector2.Dot(_localX, playerOffset);
                    pz = Vector2.Dot(_localZ, playerOffset);
                }

                var cx = CoordinateToCell(px);
                var cz = CoordinateToCell(pz);
                var cellCenter = BaseArenaCenterXZ + _localX * CellCenter(cx) + _localZ * CellCenter(cz);

                sink.SubmitHazard(HazardSpec.Rect(
                    cellCenter, QuarterPi, 2.5f, 2.5f, t.StartSec, t.EndSec,
                    backLengthYalms: 2.5f, certainty: HazardCertainty.AllyOwnedDynamic,
                    ownerEntityId: t.EntityId, id: idBase++, dangerWeight: 2.0f, actionId: 37769u));
                if (hasMirror)
                {
                    sink.SubmitHazard(HazardSpec.Rect(
                        cellCenter + platformOffset, QuarterPi, 2.5f, 2.5f, t.StartSec, t.EndSec,
                        backLengthYalms: 2.5f, certainty: HazardCertainty.AllyOwnedDynamic,
                        ownerEntityId: t.EntityId, id: idBase++, dangerWeight: 2.0f, actionId: 37769u));
                }
            }
        }

        private static int CoordinateToCell(float x) => x < -5f ? 0 : (x < 0f ? 1 : (x < 5f ? 2 : 3));
        private static float CellCenter(int c) => -7.5f + c * 5f;

        private void AddFang(bool isLarge, Vector2 originXZ, float facingRad, float startSec, float endSec)
        {
            if (_fangCount >= MaxFangs)
                return;
            _fangs[_fangCount++] = new FangEntry
            {
                IsLarge = isLarge,
                OriginXZ = originXZ,
                FacingRad = facingRad,
                StartSec = startSec,
                EndSec = endSec,
                Id = 72200u + (_nextSeq++ & 0x3Fu)
            };
        }

        private void ClearFangs(bool isLarge)
        {
            for (var i = _fangCount - 1; i >= 0; i--)
            {
                if (_fangs[i].IsLarge == isLarge)
                    RemoveFangAt(i);
            }
        }

        private void RemoveFangAt(int idx)
        {
            var last = --_fangCount;
            if (idx < last)
                _fangs[idx] = _fangs[last];
        }

        private void RemoveTargetAt(int idx)
        {
            var last = --_targetCount;
            if (idx < last)
                _targets[idx] = _targets[last];
        }
    }

    /// <summary>
    /// Handles ForgedTrack lane teleport patterns (MapEffect 2/3/5/8), narrow/wide/knockback lanes,
    /// and StormyEdgeKnockback directional 7y knockback halves.
    /// </summary>
    private sealed class ForgedTrackComponent : EncounterComponent
    {
        private enum Pattern : byte
        {
            Unknown = 0,
            A = 1,
            B = 2
        }

        private enum LaneKind : byte
        {
            Narrow = 0,
            Wide = 1,
            Knockback = 2
        }

        private struct LaneEntry
        {
            public LaneKind Kind;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float StartSec;
            public float EndSec;
            public uint Id;
        }

        private const int MaxLanes = 16;

        private readonly DawnOfAnAgeArenaComponent _arena;
        private Pattern _patternN;
        private Pattern _patternS;
        private readonly LaneEntry[] _lanes = new LaneEntry[MaxLanes];
        private int _laneCount;
        private uint _nextSeq = 1u;

        public ForgedTrackComponent(EncounterModule module, DawnOfAnAgeArenaComponent arena)
            : base(module)
        {
            _arena = arena;
        }

        public override void Reset()
        {
            _patternN = Pattern.Unknown;
            _patternS = Pattern.Unknown;
            _laneCount = 0;
            _nextSeq = 1u;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(37727u); // ForgedTrack
            sink.RegisterOwnedActionId(37763u); // FieryEdgeAOECenter
            sink.RegisterOwnedActionId(37764u); // FieryEdgeAOESide
            sink.RegisterOwnedActionId(37766u); // StormyEdgeAOE
            sink.RegisterOwnedActionId(37767u); // StormyEdgeKnockback
            sink.RegisterOwnedActionId(37788u); // ForgedTrackPreview
            sink.RegisterOwnedActionId(37789u); // ForgedTrackAOE
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            switch (mapEffect.Index)
            {
                case 2:
                    AssignPattern(ref _patternS, 0x00800040u, 0x02000100u, mapEffect.State);
                    break;
                case 3:
                    AssignPattern(ref _patternS, 0x02000100u, 0x00800040u, mapEffect.State);
                    break;
                case 5:
                    AssignPattern(ref _patternN, 0x00020001u, 0x00200010u, mapEffect.State);
                    break;
                case 8:
                    AssignPattern(ref _patternN, 0x00200010u, 0x00020001u, mapEffect.State);
                    break;
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != 37788u) // ForgedTrackPreview
                return;

            var center = _arena.CurrentCenterXZ;
            var casterOffset = caster.PosXZ - center;
            var rightDir = OrthoR(MechanicsMath.DirectionFromFacing(cast.RotationRad));
            var laneOffset = Vector2.Dot(casterOffset, rightDir);
            var laneRight = laneOffset > 0f;
            var laneInner = laneOffset > -5f && laneOffset < 5f;
            var west = casterOffset.X > 0f;
            var castEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 10.9f;

            if (casterOffset.Y < 0f)
            {
                if (_patternN == Pattern.Unknown)
                    return;
                var rightIsWide = west == (_patternN == Pattern.A);
                var adjustedLaneOffset = laneOffset + (laneRight ? -5f : 5f);
                var origin = center + rightDir * adjustedLaneOffset;
                if (rightIsWide == laneRight)
                    AddLane(LaneKind.Wide, origin, cast.RotationRad, nowSec, castEnd + 1.4f);
                else
                    AddLane(LaneKind.Knockback, origin, cast.RotationRad, nowSec, castEnd + 1.9f);
            }
            else
            {
                if (_patternS == Pattern.Unknown)
                    return;
                var crossInner = west == (_patternS == Pattern.A);
                var cross = crossInner == laneInner;
                var adjustedRight = cross ^ laneRight;
                var adjustedLaneOffset = (laneInner ? 7.5f : 2.5f) * (adjustedRight ? 1f : -1f);
                AddLane(LaneKind.Narrow, center + rightDir * adjustedLaneOffset, cast.RotationRad, nowSec, castEnd + 1.3f);
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case 37789u: // ForgedTrackAOE
                    ClearByKind(LaneKind.Narrow);
                    break;
                case 37763u: // FieryEdgeAOECenter
                    ClearByKind(LaneKind.Wide);
                    break;
                case 37766u: // StormyEdgeAOE
                case 37767u: // StormyEdgeKnockback
                    ClearByKind(LaneKind.Knockback);
                    break;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _laneCount - 1; i >= 0; i--)
            {
                if (world.NowSec > _lanes[i].EndSec + 0.5f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var playerPos = world.Player.PosXZ;
            var selfMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8;

            for (var i = 0; i < _laneCount; i++)
            {
                ref readonly var l = ref _lanes[i];
                var halfWidth = l.Kind == LaneKind.Wide ? 7.5f : 2.5f;
                sink.SubmitHazard(HazardSpec.Rect(
                    l.OriginXZ, l.FacingRad, 10f, halfWidth, l.StartSec, l.EndSec,
                    backLengthYalms: 10f, id: l.Id, dangerWeight: 2.5f, actionId: l.Kind == LaneKind.Wide ? 37763u : (l.Kind == LaneKind.Knockback ? 37766u : 37789u)));

                if (l.Kind == LaneKind.Knockback)
                {
                    EmitHalfKb(in l, l.FacingRad + HalfPi, playerPos, selfMask, sink);
                    EmitHalfKb(in l, l.FacingRad - HalfPi, playerPos, selfMask, sink);
                }
            }
        }

        private static void EmitHalfKb(in LaneEntry l, float dirRad, Vector2 playerPos, PartyBitMask selfMask, IMechanicSink sink)
        {
            var fwd = MechanicsMath.DirectionFromFacing(dirRad);
            var side = OrthoL(fwd);
            var rel = playerPos - l.OriginXZ;
            var dotFwd = Vector2.Dot(rel, fwd);
            var dotSide = Vector2.Dot(rel, side);
            if (dotFwd >= 0f && dotFwd <= 20f && MathF.Abs(dotSide) <= 10f)
            {
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    OriginXZ = l.OriginXZ,
                    DirectionRad = dirRad,
                    DistanceYalms = 7f,
                    StartSec = l.StartSec,
                    EndSec = l.EndSec,
                    IsRadial = false,
                    ImmuneCanNegate = true,
                    TargetPartyMask = selfMask
                });
            }
        }

        private static void AssignPattern(ref Pattern field, uint stateA, uint stateB, uint state)
        {
            if (state == 0x00080004u)
                return;
            if (state == stateA)
                field = Pattern.A;
            else if (state == stateB)
                field = Pattern.B;
        }

        private void AddLane(LaneKind kind, Vector2 originXZ, float facingRad, float startSec, float endSec)
        {
            if (_laneCount >= MaxLanes)
                return;
            _lanes[_laneCount++] = new LaneEntry
            {
                Kind = kind,
                OriginXZ = originXZ,
                FacingRad = facingRad,
                StartSec = startSec,
                EndSec = endSec,
                Id = 72400u + (_nextSeq++ & 0x3Fu)
            };
        }

        private void ClearByKind(LaneKind kind)
        {
            for (var i = _laneCount - 1; i >= 0; i--)
            {
                if (_lanes[i].Kind == kind)
                    RemoveAt(i);
            }
        }

        private void RemoveAt(int idx)
        {
            var last = --_laneCount;
            if (idx < last)
                _lanes[idx] = _lanes[last];
        }
    }

    /// <summary>
    /// Handles DrumOfVollok partner 25y immune-ignoring radial knockback (AID 37775, Icon 539).
    /// </summary>
    private sealed class DrumOfVollokKnockbackComponent : EncounterComponent
    {
        private struct StackEntry
        {
            public ulong TargetId;
            public float StartSec;
            public float EndSec;
        }

        private const int MaxStacks = 4;
        private readonly StackEntry[] _stacks = new StackEntry[MaxStacks];
        private int _count;

        public DrumOfVollokKnockbackComponent(EncounterModule module) : base(module) { }

        public override void Reset() => _count = 0;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedHeadmarkerId(IconDrumOfVollok);
            sink.RegisterOwnedActionId(37774u); // DrumOfVollok
            sink.RegisterOwnedActionId(37775u); // DrumOfVollokAOE
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != 37775u)
                return;
            var tgt = cast.TargetEntityId != 0UL ? cast.TargetEntityId : caster.CastTargetId;
            AddStack(tgt, nowSec, cast.EndSec > nowSec ? cast.EndSec : nowSec + 8.0f);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId != IconDrumOfVollok)
                return;
            AddStack(targetEntityId != 0UL ? targetEntityId : actor.EntityId, nowSec, nowSec + 8.0f);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == 37775u)
                _count = 0;
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _stacks[i].EndSec + 0.5f)
                {
                    var last = --_count;
                    if (i < last)
                        _stacks[i] = _stacks[last];
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;

            var selfId = world.Player.EntityId;
            for (var i = 0; i < _count; i++)
            {
                if (_stacks[i].TargetId == selfId)
                    return; // Marked target does not receive partner knockback.
            }

            var selfPos = world.Player.PosXZ;
            var selfMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8;
            for (var i = 0; i < _count; i++)
            {
                ref readonly var s = ref _stacks[i];
                if (!world.TryFindActor(s.TargetId, out var target) || target.IsDead)
                    continue;
                if (Vector2.DistanceSquared(selfPos, target.PosXZ) <= 16f)
                {
                    sink.SubmitKinematicsOverride(new KinematicsSpec
                    {
                        Kind = KinematicsKind.Knockback,
                        OriginXZ = target.PosXZ,
                        DistanceYalms = 25f,
                        StartSec = s.StartSec,
                        EndSec = s.EndSec,
                        IsRadial = true,
                        ImmuneCanNegate = false,
                        TargetPartyMask = selfMask
                    });
                }
            }
        }

        private void AddStack(ulong targetId, float startSec, float endSec)
        {
            if (targetId == 0UL)
                return;
            for (var i = 0; i < _count; i++)
            {
                if (_stacks[i].TargetId == targetId)
                {
                    _stacks[i].StartSec = startSec;
                    _stacks[i].EndSec = endSec;
                    return;
                }
            }
            if (_count < MaxStacks)
            {
                _stacks[_count++] = new StackEntry
                {
                    TargetId = targetId,
                    StartSec = startSec,
                    EndSec = endSec
                };
            }
        }
    }

    /// <summary>
    /// Handles AeroIII BitingWind (OID 0x42BE) r=4 radial knockback zones (25y, ignore immunity).
    /// </summary>
    private sealed class AeroIIIComponent : EncounterComponent
    {
        public AeroIIIComponent(EncounterModule module) : base(module) { }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(37776u); // AeroIII
            sink.RegisterOwnedActionId(37777u); // AeroIIIAOE
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var selfPos = world.Player.PosXZ;
            var selfMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8;
            var idBase = 72500u;

            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var a = ref world.Actors[i];
                if (a.DataId != OidBitingWind || a.IsDead)
                    continue;

                sink.SubmitHazard(HazardSpec.Circle(
                    a.PosXZ, 4f, world.NowSec, world.NowSec + 1.0f, id: idBase++, dangerWeight: 2.2f, actionId: 37777u));
                if (Vector2.DistanceSquared(selfPos, a.PosXZ) <= 16f)
                {
                    sink.SubmitKinematicsOverride(new KinematicsSpec
                    {
                        Kind = KinematicsKind.Knockback,
                        OriginXZ = a.PosXZ,
                        DistanceYalms = 25f,
                        StartSec = world.NowSec,
                        EndSec = world.NowSec + 0.5f,
                        IsRadial = true,
                        ImmuneCanNegate = false,
                        TargetPartyMask = selfMask
                    });
                }
            }
        }
    }

    /// <summary>
    /// Handles ProjectionOfTriumph advancing circle/donut waves (37770/37771/37772)
    /// and ProjectionOfTurmoil moving line stack tracking (39560/37773, SID 4047).
    /// </summary>
    private sealed class ProjectionComponent : EncounterComponent
    {
        private struct LineEntry
        {
            public Vector2 Direction;
            public bool IsDonut;
        }

        private const int MaxLines = 8;

        private readonly DawnOfAnAgeArenaComponent _arena;
        private readonly LineEntry[] _lines = new LineEntry[MaxLines];
        private int _lineCount;
        private int _numCasts;
        private float _nextActivationSec;
        private PartyBitMask _turmoilTargets;

        public ProjectionComponent(EncounterModule module, DawnOfAnAgeArenaComponent arena)
            : base(module)
        {
            _arena = arena;
        }

        public override void Reset()
        {
            _lineCount = 0;
            _numCasts = 0;
            _nextActivationSec = 0f;
            _turmoilTargets = PartyBitMask.Empty;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(37770u); // ProjectionOfTriumph
            sink.RegisterOwnedActionId(37771u); // SiegeOfVollok (donut)
            sink.RegisterOwnedActionId(37772u); // WallsOfVollok (circle)
            sink.RegisterOwnedActionId(37773u); // MightOfVollok
            sink.RegisterOwnedActionId(39560u); // ProjectionOfTurmoil
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId == OidProjectionCircle && _lineCount < MaxLines)
            {
                _lines[_lineCount++] = new LineEntry
                {
                    Direction = MechanicsMath.DirectionFromFacing(actor.FacingRad),
                    IsDonut = false
                };
                _nextActivationSec = nowSec + 9.0f;
            }
            else if (actor.DataId == OidProjectionDonut && _lineCount < MaxLines)
            {
                _lines[_lineCount++] = new LineEntry
                {
                    Direction = MechanicsMath.DirectionFromFacing(actor.FacingRad),
                    IsDonut = true
                };
                _nextActivationSec = nowSec + 9.0f;
            }
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidProjection && actor.PartySlot >= 0)
                _turmoilTargets = _turmoilTargets.With(actor.PartySlot);
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidProjection && actor.PartySlot >= 0)
                _turmoilTargets = _turmoilTargets.Without(actor.PartySlot);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == 37771u || cast.ActionId == 37772u)
            {
                _numCasts++;
                _nextActivationSec = nowSec + 5.0f;
                if (_numCasts >= 64)
                {
                    _lineCount = 0;
                    _numCasts = 0;
                }
            }
            else if (cast.ActionId == 37784u) // Actualize clears lingering projections
            {
                _lineCount = 0;
                _numCasts = 0;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_lineCount > 0)
            {
                var nextOrder = NextOrder(_numCasts);
                var center = _arena.CurrentCenterXZ;
                EmitWave(nextOrder, center, world.NowSec, _nextActivationSec, isFuture: false, 72600u, sink);
                EmitWave(nextOrder + 1, center, _nextActivationSec, _nextActivationSec + 5.0f, isFuture: true, 72640u, sink);
            }

            if (!_turmoilTargets.IsEmpty)
            {
                var selfSlot = world.PlayerSlot;
                var selfId = world.Player.EntityId;
                var selfHasTurmoil = selfSlot >= 0 && _turmoilTargets.Has(selfSlot);
                var selfRank = GetCongaRank(world.Player.PartyPosition, selfSlot);

                var leadCarrierIdx = -1;
                var leadRank = int.MaxValue;

                for (var i = 0; i < world.Party.Length; i++)
                {
                    ref readonly var m = ref world.Party[i];
                    var slot = m.PartySlot >= 0 ? m.PartySlot : i;
                    if (m.IsDead || (uint)slot >= 8u || !_turmoilTargets.Has(slot))
                        continue;

                    sink.SubmitRadarMarker(new RadarMarkerSpec
                    {
                        Id = 72700u + (uint)slot,
                        Kind = RadarMarkerKind.CircleRing,
                        PosXZ = m.PosXZ,
                        RadiusYalms = 8f,
                        Label = "stack"
                    });

                    var rank = GetCongaRank(m.PartyPosition, slot);
                    if (rank < leadRank)
                    {
                        leadRank = rank;
                        leadCarrierIdx = i;
                    }

                    if (selfHasTurmoil && m.EntityId != selfId)
                    {
                        // Congaline: turmoil carriers must cross the line sequentially, never stacking on another carrier.
                        var hazWeight = rank < selfRank ? 3.5f : 2.0f;
                        sink.SubmitHazard(HazardSpec.Circle(
                            m.PosXZ,
                            4f,
                            world.NowSec,
                            world.NowSec + 1.5f,
                            HazardCertainty.AllyOwnedDynamic,
                            m.EntityId,
                            72740u + (uint)slot,
                            dangerWeight: hazWeight,
                            actionId: 37781u));
                    }
                }

                if (selfHasTurmoil)
                {
                    sink.SubmitCombatHint(new CombatHintSpec
                    {
                        Kind = CombatHintKind.PersonalDamage,
                        TargetEntityId = selfId,
                        TargetPartyMask = selfSlot >= 0 ? PartyBitMask.FromSlot(selfSlot) : PartyBitMask.All8,
                        ActionOrStatusId = 37781u,
                        TriggerAtSec = world.NowSec + 1.5f,
                        Severity = 3,
                        HintCode = "turmoil_queue"
                    });
                }
                else if (leadCarrierIdx >= 0)
                {
                    ref readonly var lead = ref world.Party[leadCarrierIdx];
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.StackOnAlly,
                        TargetXZ = lead.PosXZ,
                        RadiusYalms = 6f,
                        TargetEntityId = lead.EntityId,
                        TargetPartyMask = selfSlot >= 0 ? PartyBitMask.FromSlot(selfSlot) : PartyBitMask.All8,
                        Weight = 4.5f,
                        StartSec = world.NowSec,
                        EndSec = world.NowSec + 1.5f,
                        DeadbandYalms = 1.5f,
                        IsMandatory = true
                    });
                }
            }

            // Emit radar line markers for active ProjectionOfTurmoil line actors.
            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var a = ref world.Actors[i];
                if (a.DataId != OidProjectionTurmoil || a.IsDead)
                    continue;
                var halfLen = MathF.Max(0f, 28.28427f - MathF.Abs(a.PosXZ.Y - _arena.CurrentCenterXZ.Y));
                var off = new Vector2(halfLen, 0f);
                sink.SubmitRadarMarker(new RadarMarkerSpec
                {
                    Id = 72720u + (uint)(i & 0xF),
                    Kind = RadarMarkerKind.LineLink,
                    PosXZ = a.PosXZ - off,
                    SecondaryXZ = a.PosXZ + off,
                    Label = "turmoil"
                });
            }
        }

        private static int GetCongaRank(PartyPosition pos, int fallbackSlot) => pos switch
        {
            PartyPosition.MT => 0,
            PartyPosition.ST => 1,
            PartyPosition.D1 => 2,
            PartyPosition.D2 => 3,
            PartyPosition.H1 => 4,
            PartyPosition.H2 => 5,
            PartyPosition.D3 => 6,
            PartyPosition.D4 => 7,
            _ => 8 + Math.Max(0, fallbackSlot)
        };

        private void EmitWave(int waveOrder, Vector2 center, float startSec, float endSec, bool isFuture, uint idBase, IMechanicSink sink)
        {
            var id = idBase;
            for (var i = 0; i < _lineCount; i++)
            {
                var order = i >= 2 ? waveOrder - 2 : waveOrder;
                if (order < 0 || order >= 4)
                    continue;

                ref readonly var line = ref _lines[i];
                var lineCenter = center + (-15f + 10f * order) * line.Direction;
                var ortho = OrthoL(line.Direction);
                for (var j = -15; j <= 15; j += 10)
                {
                    var pos = lineCenter + j * ortho;
                    var spec = line.IsDonut
                        ? HazardSpec.Donut(pos, 3f, 8f, startSec, endSec, id: id++, dangerWeight: 2.2f, actionId: 37771u)
                        : HazardSpec.Circle(pos, 4f, startSec, endSec, id: id++, dangerWeight: 2.2f, actionId: 37772u);
                    if (isFuture)
                        sink.SubmitFutureHazard(in spec);
                    else
                        sink.SubmitHazard(in spec);
                }
            }
        }

        private static int NextOrder(int numCasts) => numCasts switch
        {
            < 8 => 0,
            < 16 => 1,
            < 32 => 2,
            < 48 => 3,
            < 56 => 4,
            < 64 => 5,
            _ => 6
        };
    }
}
