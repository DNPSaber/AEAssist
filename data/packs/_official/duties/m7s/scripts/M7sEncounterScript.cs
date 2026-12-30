using System;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.M7s;

/// <summary>
/// Full zero-alloc encounter script for M7S Brute Abombinator (CFC 1024, Territory 1261).
/// </summary>
public sealed class M7sEncounterScript : EcsEncounterModule
{
    public const string Key = "m7s";
    public const uint MapTerritoryId = 1261u;

    public static readonly Vector2 P1CenterXZ = new(100f, 100f);
    public static readonly Vector2 P2CenterXZ = new(100f, 5f);
    public const float P1HalfExtent = 20f;
    public const float P2HalfWidth = 12.5f;
    public const float P2HalfLength = 25f;

    private const ushort TagBridgeArena = 10;
    private const ushort TagP1Arena = 11;
    internal const ushort ModIdBridge = 10;
    internal const short ModPrioBridge = 20;
    internal const ushort ModIdNeoCutouts = 20;
    internal const short ModPrioNeoCutouts = 30;

    internal const uint OidBoss = 0x4783u;
    internal const uint OidWall = 0x4785u;
    internal const uint OidBloomingAbomination = 0x4784u;

    internal const uint AidBrutalImpactVisual = 42331u;
    internal const uint AidBrutalImpact = 42332u;
    internal const uint AidBrutishSwingCircle = 42337u;
    internal const uint AidBrutishSwingDonut = 42338u;
    internal const uint AidBrutishSwingCone1 = 42403u;
    internal const uint AidBrutishSwingCone2 = 42386u;
    internal const uint AidBrutishSwingDonutSegment1 = 42387u;
    internal const uint AidBrutishSwingDonutSegment2 = 42405u;
    internal const uint AidSmashHere = 42335u;
    internal const uint AidSmashThere = 42336u;
    internal const uint AidBrutalSmash1 = 42342u;
    internal const uint AidBrutalSmash2 = 42341u;
    internal const uint AidSporeSac = 42346u;
    internal const uint AidPollen = 42347u;
    internal const uint AidSinisterSeeds = 42353u;
    internal const uint AidSinisterSeedsSpread = 42350u;
    internal const uint AidImpact = 42355u;
    internal const uint AidTendrilsOfTerrorCross1 = 42352u;
    internal const uint AidTendrilsOfTerrorCross2 = 42394u;
    internal const uint AidTendrilsOfTerrorCross3 = 42397u;
    internal const uint AidRootsOfEvil = 42354u;
    internal const uint AidCrossingCrosswinds = 43278u;
    internal const uint AidWindingWildwinds = 43277u;
    internal const uint AidHurricaneForce = 42348u;
    internal const uint AidQuarrySwamp = 42357u;
    internal const uint AidExplosion = 42358u;
    internal const uint AidPulpSmash = 42361u;
    internal const uint AidItCameFromTheDirt = 42362u;
    internal const uint AidTheUnpotted = 42363u;
    internal const uint AidNeoBombarianSpecial = 42364u;
    internal const uint AidGlowerPower1 = 43340u;
    internal const uint AidGlowerPower2 = 43358u;
    internal const uint AidGlowerPowerCast = 42373u;
    internal const uint AidElectrogeneticForce = 42374u;
    internal const uint AidRevengeOfTheVines1 = 42375u;
    internal const uint AidRevengeOfTheVines2 = 42553u;
    internal const uint AidAbominableBlink = 43156u;
    internal const uint AidSporesplosion = 42379u;
    internal const uint AidStrangeSeeds = 42392u;
    internal const uint AidKillerSeeds = 42395u;
    internal const uint AidPowerslam = 42398u;
    internal const uint AidLashingLariat1 = 42408u;
    internal const uint AidLashingLariat2 = 42410u;
    internal const uint AidSlaminator = 42414u;
    internal const uint AidSpecialBombarianSpecialVisual1 = 42417u;
    internal const uint AidSpecialBombarianSpecial = 42419u;

    internal const uint IconPulpSmash = 161u;
    internal const uint IconAbominableBlink = 327u;

    internal const uint TetherThornsTank = 338u;
    internal const uint TetherThornsNonTank = 325u;
    internal const uint TetherThornsTakeable = 84u;
    internal const uint TetherWall = 339u;

    internal const uint SidStoneringer = 2056u;

    internal const float DegToRad = MathF.PI / 180f;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public M7sEncounterScript()
        : base(ArenaBoundsSpec.Rect(P1CenterXZ, P1HalfExtent, P1HalfExtent))
    {
        RegisterComponents();
    }

    public override void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(ArenaBoundsSpec.Rect(P1CenterXZ, P1HalfExtent, P1HalfExtent));

        b.MapEffect(0x00, 0x00020001u, TagBridgeArena);
        b.MapEffect(0x01, 0x00020001u, TagP1Arena);

        b.On(MechEventKind.MapEffect, TagBridgeArena)
            .SetArenaModifier(ModIdBridge, ModPrioBridge, ArenaModifierOp.ReplaceOuter, ArenaBoundsSpec.Rect(P2CenterXZ, P2HalfWidth, P2HalfLength));
        b.On(MechEventKind.MapEffect, TagBridgeArena)
            .ClearArenaModifier(ModIdNeoCutouts);
        b.On(MechEventKind.MapEffect, TagP1Arena)
            .ClearArenaModifier(ModIdNeoCutouts);
        b.On(MechEventKind.MapEffect, TagP1Arena)
            .ClearArenaModifier(ModIdBridge);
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
        ActivatePersistentComponent(new ArenaAndKnockbackComponent(this));
        ActivatePersistentComponent(new RaidwideAndEnrageComponent(this));
        ActivatePersistentComponent(new BrutalSwingAndLariatComponent(this));
        ActivatePersistentComponent(new BrutalSmashComponent(this));
        ActivatePersistentComponent(new SporeAndSeedsComponent(this));
        ActivatePersistentComponent(new AddPhaseAndLosComponent(this));
        ActivatePersistentComponent(new PulpSmashAndUnpottedComponent(this));
        ActivatePersistentComponent(new ThornsAndBlinkComponent(this));
        ActivatePersistentComponent(new TowerComponent(this, AidSlaminator, defaultRadiusYalms: 8f, defaultMinSoakers: 8, defaultMaxSoakers: 8));
    }

    private sealed class ArenaAndKnockbackComponent(EncounterModule module) : EncounterComponent(module)
    {
        private bool _kbActive;
        private bool _onBridge;
        private Vector2 _kbOriginXZ;
        private float _kbStartSec;
        private float _kbEndSec;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            _kbActive = false;
            _onBridge = false;
            _kbOriginXZ = P1CenterXZ;
            _kbStartSec = 0f;
            _kbEndSec = 0f;
            if (Module is M7sEncounterScript script)
            {
                script.ClearArenaModifierSynced(ModIdNeoCutouts);
                script.ClearArenaModifierSynced(ModIdBridge);
            }
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidNeoBombarianSpecial);
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if (mapEffect.State != 0x00020001u)
                return;

            if (mapEffect.Index == 0x00)
            {
                _kbActive = false;
                _onBridge = true;
                if (Module is M7sEncounterScript bridgeScript)
                {
                    bridgeScript.ClearArenaModifierSynced(ModIdNeoCutouts);
                    var bridgeBounds = ArenaBoundsSpec.Rect(P2CenterXZ, P2HalfWidth, P2HalfLength);
                    bridgeScript.SetArenaModifierSynced(ModIdBridge, ModPrioBridge, ArenaModifierOp.ReplaceOuter, in bridgeBounds);
                }
            }
            else if (mapEffect.Index == 0x01)
            {
                _kbActive = false;
                _onBridge = false;
                if (Module is M7sEncounterScript p1Script)
                {
                    p1Script.ClearArenaModifierSynced(ModIdNeoCutouts);
                    p1Script.ClearArenaModifierSynced(ModIdBridge);
                }
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidNeoBombarianSpecial)
                return;

            _kbActive = true;
            _kbOriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            _kbStartSec = nowSec;
            _kbEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 8f;

            Span<ArenaCutout> cutouts = stackalloc ArenaCutout[2];
            cutouts[0] = ArenaCutout.Rect(new Vector2(83.75f, 30f), 3.75f, 50f);
            cutouts[1] = ArenaCutout.Rect(new Vector2(116.25f, 30f), 3.75f, 50f);
            if (Module is M7sEncounterScript neoScript)
            {
                var neoBounds = ArenaBoundsSpec.CustomMultiDiff(new Vector2(100f, 50f), 20f, 70f, cutouts);
                neoScript.SetArenaModifierSynced(ModIdNeoCutouts, ModPrioNeoCutouts, ArenaModifierOp.ReplaceOuter, in neoBounds);
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidNeoBombarianSpecial)
                _kbActive = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_onBridge)
            {
                sink.SubmitPlatformIsland(new PlatformIslandSpec
                {
                    IslandId = 1,
                    Bounds = ArenaBoundsSpec.Rect(P2CenterXZ, P2HalfWidth, P2HalfLength),
                    ElevationY = 0f,
                    IsWalkableNow = true
                });
            }

            if (!_kbActive)
                return;

            if (world.NowSec > _kbEndSec + 1.5f)
            {
                _kbActive = false;
                return;
            }

            sink.SubmitPlatformIsland(new PlatformIslandSpec
            {
                IslandId = 0,
                Bounds = ArenaBoundsSpec.Rect(P1CenterXZ, P1HalfExtent, P1HalfExtent),
                ElevationY = 0f,
                IsWalkableNow = true
            });
            sink.SubmitPlatformIsland(new PlatformIslandSpec
            {
                IslandId = 1,
                Bounds = ArenaBoundsSpec.Rect(P2CenterXZ, P2HalfWidth, P2HalfLength),
                ElevationY = 0f,
                IsWalkableNow = true
            });

            var origin = world.HasPrimaryBoss ? world.PrimaryBoss.PosXZ : _kbOriginXZ;
            sink.SubmitKinematicsOverride(new KinematicsSpec
            {
                Kind = KinematicsKind.Knockback,
                OriginXZ = origin,
                DistanceYalms = 58f,
                StartSec = _kbStartSec,
                EndSec = _kbEndSec,
                IsRadial = true,
                ImmuneCanNegate = false,
                TargetPartyMask = PartyBitMask.All8
            });
            sink.SubmitCombatHint(new CombatHintSpec
            {
                Kind = CombatHintKind.Raidwide,
                ActionOrStatusId = AidNeoBombarianSpecial,
                TriggerAtSec = _kbEndSec,
                Severity = 4,
                HintCode = "neo_bombarian_kb",
                TargetPartyMask = PartyBitMask.All8
            });
        }
    }

    private sealed class RaidwideAndEnrageComponent(EncounterModule module) : EncounterComponent(module)
    {
        private uint _activeActionId;
        private CombatHintKind _activeKind;
        private byte _activeSeverity;
        private float _activeEndSec;
        private int _brutalHits;
        private bool _brutalActive;
        private bool _enrageActive;
        private float _enrageEndSec;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            _activeActionId = 0u;
            _activeKind = CombatHintKind.Raidwide;
            _activeSeverity = 0;
            _activeEndSec = 0f;
            _brutalHits = 0;
            _brutalActive = false;
            _enrageActive = false;
            _enrageEndSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidBrutalImpactVisual);
            sink.RegisterOwnedActionId(AidBrutalImpact);
            sink.RegisterOwnedActionId(AidRevengeOfTheVines1);
            sink.RegisterOwnedActionId(AidRevengeOfTheVines2);
            sink.RegisterOwnedActionId(AidPowerslam);
            sink.RegisterOwnedActionId(AidHurricaneForce);
            sink.RegisterOwnedActionId(AidSpecialBombarianSpecialVisual1);
            sink.RegisterOwnedActionId(AidSpecialBombarianSpecial);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidBrutalImpactVisual:
                    _brutalActive = true;
                    _brutalHits = 0;
                    _activeActionId = AidBrutalImpactVisual;
                    _activeKind = CombatHintKind.Raidwide;
                    _activeSeverity = 4;
                    _activeEndSec = cast.EndSec > nowSec ? cast.EndSec + 0.2f : nowSec + 5.2f;
                    break;
                case AidRevengeOfTheVines1:
                    SetHint(AidRevengeOfTheVines1, CombatHintKind.Raidwide, 3, cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f);
                    break;
                case AidPowerslam:
                    SetHint(AidPowerslam, CombatHintKind.Raidwide, 4, cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f);
                    break;
                case AidHurricaneForce:
                    _enrageActive = true;
                    _enrageEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6f;
                    SetHint(AidHurricaneForce, CombatHintKind.Interrupt, 5, _enrageEndSec);
                    break;
                case AidSpecialBombarianSpecialVisual1:
                    _enrageActive = true;
                    _enrageEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 10f;
                    break;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidBrutalImpact:
                    _brutalHits++;
                    _activeEndSec = nowSec + 1f;
                    if (_brutalHits >= 8)
                        _brutalActive = false;
                    break;
                case AidRevengeOfTheVines2:
                    SetHint(AidRevengeOfTheVines2, CombatHintKind.Raidwide, 3, nowSec + 1f);
                    break;
                case AidSpecialBombarianSpecial:
                    _enrageActive = false;
                    break;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidRevengeOfTheVines1 || cast.ActionId == AidPowerslam)
                _activeActionId = 0u;
            else if (cast.ActionId == AidHurricaneForce)
                _enrageActive = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_brutalActive && world.NowSec <= _activeEndSec + 1f)
            {
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Raidwide,
                    ActionOrStatusId = _brutalHits == 0 ? AidBrutalImpactVisual : AidBrutalImpact,
                    TriggerAtSec = _activeEndSec,
                    Severity = 4,
                    HintCode = "brutal_impact",
                    TargetPartyMask = PartyBitMask.All8
                });
            }
            else if (_brutalActive)
            {
                _brutalActive = false;
            }

            if (_activeActionId != 0u && _activeActionId != AidBrutalImpactVisual)
            {
                if (world.NowSec <= _activeEndSec + 0.5f)
                {
                    sink.SubmitCombatHint(new CombatHintSpec
                    {
                        Kind = _activeKind,
                        ActionOrStatusId = _activeActionId,
                        TriggerAtSec = _activeEndSec,
                        Severity = _activeSeverity,
                        HintCode = _activeActionId == AidHurricaneForce ? "add_enrage" : "raidwide",
                        TargetPartyMask = PartyBitMask.All8
                    });
                }
                else
                {
                    _activeActionId = 0u;
                }
            }

            if (_enrageActive)
            {
                if (world.NowSec <= _enrageEndSec + 0.5f)
                {
                    sink.SubmitCombatHint(new CombatHintSpec
                    {
                        Kind = CombatHintKind.Raidwide,
                        ActionOrStatusId = AidSpecialBombarianSpecial,
                        TriggerAtSec = _enrageEndSec,
                        Severity = 5,
                        HintCode = "enrage",
                        TargetPartyMask = PartyBitMask.All8
                    });
                }
                else
                {
                    _enrageActive = false;
                }
            }
        }

        private void SetHint(uint actionId, CombatHintKind kind, byte severity, float endSec)
        {
            _activeActionId = actionId;
            _activeKind = kind;
            _activeSeverity = severity;
            _activeEndSec = endSec;
        }
    }

    private sealed class BrutalSwingAndLariatComponent(EncounterModule module) : EncounterComponent(module)
    {
        private bool _hasSwing;
        private HazardSpec _swingHazard;
        private bool _hasGlower;
        private HazardSpec _glowerHazard;
        private bool _hasGlowerFuture;
        private HazardSpec _glowerFuture;
        private bool _hasSpreadWave;
        private float _spreadEndSec;
        private bool _hasLariat;
        private HazardSpec _lariatHazard;
        private bool _hasWall;
        private Vector2 _wallPos;
        private float _wallFacing;
        private float _stoneringerOffsetRad;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            _hasSwing = false;
            _swingHazard = default;
            _hasGlower = false;
            _glowerHazard = default;
            _hasGlowerFuture = false;
            _glowerFuture = default;
            _hasSpreadWave = false;
            _spreadEndSec = 0f;
            _hasLariat = false;
            _lariatHazard = default;
            _hasWall = false;
            _wallPos = default;
            _wallFacing = 0f;
            _stoneringerOffsetRad = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidBrutishSwingCircle);
            sink.RegisterOwnedActionId(AidBrutishSwingDonut);
            sink.RegisterOwnedActionId(AidBrutishSwingCone1);
            sink.RegisterOwnedActionId(AidBrutishSwingCone2);
            sink.RegisterOwnedActionId(AidBrutishSwingDonutSegment1);
            sink.RegisterOwnedActionId(AidBrutishSwingDonutSegment2);
            sink.RegisterOwnedActionId(AidGlowerPower1);
            sink.RegisterOwnedActionId(AidGlowerPower2);
            sink.RegisterOwnedActionId(AidGlowerPowerCast);
            sink.RegisterOwnedActionId(AidElectrogeneticForce);
            sink.RegisterOwnedActionId(AidLashingLariat1);
            sink.RegisterOwnedActionId(AidLashingLariat2);
            sink.RegisterOwnedTetherId(TetherWall);
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId == TetherWall && source.DataId == OidWall)
            {
                _hasWall = true;
                _wallPos = source.PosXZ;
                _wallFacing = source.FacingRad;
                TryBuildLariatPrediction(nowSec);
            }
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId != SidStoneringer)
                return;

            _stoneringerOffsetRad = status.ExtraParam switch
            {
                0x388 or 0x38A => -90f * DegToRad,
                0x389 or 0x38B => 90f * DegToRad,
                _ => 0f
            };
            TryBuildLariatPrediction(nowSec);
        }

        private void TryBuildLariatPrediction(float nowSec)
        {
            if (!_hasWall || MathF.Abs(_stoneringerOffsetRad) < 0.01f || _hasLariat)
                return;

            _lariatHazard = HazardSpec.Rect(
                _wallPos,
                _wallFacing + _stoneringerOffsetRad,
                lengthYalms: 25f,
                halfWidthYalms: 70f,
                startSec: nowSec,
                endSec: nowSec + 13.8f,
                backLengthYalms: 7f,
                certainty: HazardCertainty.DeterministicStatic,
                id: AidLashingLariat1, actionId: AidLashingLariat1);
            _hasLariat = true;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var end = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f;

            switch (cast.ActionId)
            {
                case AidBrutishSwingCircle:
                    _swingHazard = HazardSpec.Circle(origin, 12f, nowSec, end, ownerEntityId: caster.EntityId, id: cast.ActionId, actionId: cast.ActionId);
                    _hasSwing = true;
                    break;
                case AidBrutishSwingDonut:
                    _swingHazard = HazardSpec.Donut(origin, 9f, 60f, nowSec, end, ownerEntityId: caster.EntityId, id: cast.ActionId, actionId: cast.ActionId);
                    _hasSwing = true;
                    break;
                case AidBrutishSwingCone1:
                    _swingHazard = HazardSpec.Cone(origin, cast.RotationRad, 25f, 90f * DegToRad, nowSec, end, ownerEntityId: caster.EntityId, id: cast.ActionId, actionId: cast.ActionId);
                    _hasSwing = true;
                    _glowerFuture = HazardSpec.Rect(origin, cast.RotationRad, 65f, 7f, end, end + 4.8f, certainty: HazardCertainty.DeterministicStatic, id: AidGlowerPower1, actionId: AidGlowerPower1);
                    _hasGlowerFuture = true;
                    _hasSpreadWave = true;
                    _spreadEndSec = end + 2.9f;
                    break;
                case AidBrutishSwingCone2:
                    _swingHazard = HazardSpec.Cone(origin, cast.RotationRad, 25f, 90f * DegToRad, nowSec, end, ownerEntityId: caster.EntityId, id: cast.ActionId, actionId: cast.ActionId);
                    _hasSwing = true;
                    break;
                case AidBrutishSwingDonutSegment2:
                    _swingHazard = new HazardSpec
                    {
                        Id = cast.ActionId,
                        ActionId = cast.ActionId,
                        Shape = HazardShape.DonutSector,
                        Certainty = HazardCertainty.DeterministicStatic,
                        OriginXZ = origin,
                        FacingRad = cast.RotationRad,
                        Param1 = 88f,
                        Param2 = 22f,
                        Param3 = 90f * DegToRad,
                        OwnerEntityId = caster.EntityId,
                        TargetPartyMask = PartyBitMask.All8,
                        StartSec = nowSec,
                        EndSec = end,
                        DangerWeight = 1f
                    };
                    _hasSwing = true;
                    _glowerFuture = HazardSpec.Rect(origin, cast.RotationRad, 65f, 7f, end, end + 4.8f, certainty: HazardCertainty.DeterministicStatic, id: AidGlowerPower1, actionId: AidGlowerPower1);
                    _hasGlowerFuture = true;
                    _hasSpreadWave = true;
                    _spreadEndSec = end + 2.9f;
                    break;
                case AidBrutishSwingDonutSegment1:
                    _swingHazard = new HazardSpec
                    {
                        Id = cast.ActionId,
                        ActionId = cast.ActionId,
                        Shape = HazardShape.DonutSector,
                        Certainty = HazardCertainty.DeterministicStatic,
                        OriginXZ = origin,
                        FacingRad = cast.RotationRad,
                        Param1 = 88f,
                        Param2 = 22f,
                        Param3 = 90f * DegToRad,
                        OwnerEntityId = caster.EntityId,
                        TargetPartyMask = PartyBitMask.All8,
                        StartSec = nowSec,
                        EndSec = end,
                        DangerWeight = 1f
                    };
                    _hasSwing = true;
                    break;
                case AidGlowerPower1:
                case AidGlowerPower2:
                    _hasGlowerFuture = false;
                    _glowerHazard = HazardSpec.Rect(origin, cast.RotationRad, 65f, 7f, nowSec, end, ownerEntityId: caster.EntityId, id: cast.ActionId, actionId: cast.ActionId);
                    _hasGlower = true;
                    break;
                case AidGlowerPowerCast:
                    _hasSpreadWave = true;
                    _spreadEndSec = end + 1.45f;
                    break;
                case AidLashingLariat1:
                case AidLashingLariat2:
                    _lariatHazard = HazardSpec.Rect(origin, cast.RotationRad, 70f, 16f, nowSec, end, ownerEntityId: caster.EntityId, id: cast.ActionId, actionId: cast.ActionId);
                    _hasLariat = true;
                    break;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;

            switch (cast.ActionId)
            {
                case AidBrutishSwingCircle:
                case AidBrutishSwingDonut:
                case AidBrutishSwingCone1:
                case AidBrutishSwingDonutSegment2:
                    _hasSwing = false;
                    break;
                case AidBrutishSwingCone2:
                case AidBrutishSwingDonutSegment1:
                    _hasSwing = false;
                    _glowerFuture = HazardSpec.Rect(origin, cast.RotationRad, 65f, 7f, nowSec, nowSec + 3f, certainty: HazardCertainty.DeterministicStatic, id: AidGlowerPower2, actionId: AidGlowerPower2);
                    _hasGlowerFuture = true;
                    _hasSpreadWave = true;
                    _spreadEndSec = nowSec + 4.7f;
                    break;
                case AidGlowerPower1:
                case AidGlowerPower2:
                    _hasGlower = false;
                    _hasGlowerFuture = false;
                    break;
                case AidLashingLariat1:
                case AidLashingLariat2:
                    _hasLariat = false;
                    _hasWall = false;
                    _stoneringerOffsetRad = 0f;
                    break;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidElectrogeneticForce)
                _hasSpreadWave = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_hasSwing)
            {
                if (world.NowSec <= _swingHazard.EndSec + 0.5f)
                    sink.SubmitHazard(in _swingHazard);
                else
                    _hasSwing = false;
            }

            if (_hasGlower)
            {
                if (world.NowSec <= _glowerHazard.EndSec + 0.5f)
                    sink.SubmitHazard(in _glowerHazard);
                else
                    _hasGlower = false;
            }
            else if (_hasGlowerFuture)
            {
                if (world.NowSec <= _glowerFuture.EndSec + 0.5f)
                    sink.SubmitFutureHazard(in _glowerFuture);
                else
                    _hasGlowerFuture = false;
            }

            if (_hasLariat)
            {
                if (world.NowSec <= _lariatHazard.EndSec + 1f)
                    sink.SubmitHazard(in _lariatHazard);
                else
                    _hasLariat = false;
            }

            if (_hasSpreadWave)
            {
                if (world.NowSec > _spreadEndSec + 0.5f)
                {
                    _hasSpreadWave = false;
                }
                else
                {
                    var party = world.Party;
                    for (var i = 0; i < party.Length; i++)
                    {
                        var p = party[i];
                        if (!p.IsAlive || p.EntityId == world.Player.EntityId)
                            continue;
                        var slot = p.PartySlot >= 0 ? p.PartySlot : i;
                        var mask = PartyBitMask.All8.Without(slot);
                        sink.SubmitHazard(HazardSpec.Circle(
                            p.PosXZ,
                            6f,
                            world.NowSec,
                            _spreadEndSec,
                            HazardCertainty.AllyOwnedDynamic,
                            p.EntityId,
                            AidElectrogeneticForce ^ ((uint)i << 20),
                            targetPartyMask: mask, actionId: AidElectrogeneticForce));
                    }
                }
            }
        }
    }

    private sealed class BrutalSmashComponent(EncounterModule module) : EncounterComponent(module)
    {
        private bool _active;
        private bool _findClosest;
        private float _startSec;
        private float _endSec;
        private ulong _sourceEntityId;
        private ulong _targetEntityId;
        private Vector2 _targetPos;
        private bool _targetIsTank;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            _active = false;
            _findClosest = false;
            _startSec = 0f;
            _endSec = 0f;
            _sourceEntityId = 0UL;
            _targetEntityId = 0UL;
            _targetPos = default;
            _targetIsTank = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidSmashHere);
            sink.RegisterOwnedActionId(AidSmashThere);
            sink.RegisterOwnedActionId(AidBrutalSmash1);
            sink.RegisterOwnedActionId(AidBrutalSmash2);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidSmashHere && cast.ActionId != AidSmashThere)
                return;

            _active = true;
            _findClosest = cast.ActionId == AidSmashHere;
            _sourceEntityId = caster.EntityId;
            _startSec = nowSec;
            _endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 3f) + 2.1f;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidBrutalSmash1 || cast.ActionId == AidBrutalSmash2)
            {
                _active = false;
                _targetEntityId = 0UL;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (!_active)
                return;

            if (world.NowSec > _endSec + 1f)
            {
                _active = false;
                return;
            }

            var origin = world.HasPrimaryBoss ? world.PrimaryBoss.PosXZ : P1CenterXZ;
            var bestDistSq = _findClosest ? float.MaxValue : float.MinValue;
            var found = false;
            ulong bestId = 0UL;
            Vector2 bestPos = default;
            var bestTank = false;

            var party = world.Party;
            for (var i = 0; i < party.Length; i++)
            {
                var p = party[i];
                if (!p.IsAlive)
                    continue;
                var d = Vector2.DistanceSquared(p.PosXZ, origin);
                var better = _findClosest ? d < bestDistSq : d > bestDistSq;
                if (better)
                {
                    bestDistSq = d;
                    bestId = p.EntityId;
                    bestPos = p.PosXZ;
                    bestTank = p.Role == JobRole.Tank;
                    found = true;
                }
            }

            if (found)
            {
                _targetEntityId = bestId;
                _targetPos = bestPos;
                _targetIsTank = bestTank;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active || _targetEntityId == 0UL)
                return;

            var aid = _findClosest ? AidBrutalSmash1 : AidBrutalSmash2;
            var hazStart = MathF.Max(world.NowSec, _endSec - 0.35f);
            var selfIsTank = world.Player.Role == JobRole.Tank;

            if (!selfIsTank)
            {
                var avoidMask = PartyBitMask.Empty;
                var party = world.Party;
                for (var i = 0; i < party.Length; i++)
                {
                    var p = party[i];
                    if (!p.IsAlive || p.Role == JobRole.Tank)
                        continue;
                    var slot = p.PartySlot >= 0 ? p.PartySlot : i;
                    avoidMask = avoidMask.With(slot);
                }

                if (!avoidMask.IsEmpty)
                {
                    sink.SubmitHazard(HazardSpec.Circle(
                        _targetPos,
                        6f,
                        hazStart,
                        _endSec,
                        HazardCertainty.AllyOwnedDynamic,
                        _targetEntityId,
                        aid,
                        dangerWeight: 2.5f,
                        targetPartyMask: avoidMask, actionId: aid));
                }
            }
            else if (_targetIsTank && _targetEntityId != world.Player.EntityId)
            {
                // Off-tank stacks with baiting tank to share Brutal Smash.
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.StackOnAlly,
                    TargetXZ = _targetPos,
                    RadiusYalms = 4.5f,
                    TargetEntityId = _targetEntityId,
                    TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                    Weight = 5f,
                    StartSec = world.NowSec,
                    EndSec = _endSec,
                    IsMandatory = true
                });
            }
            else if (!_targetIsTank && world.HasPrimaryBoss)
            {
                // Tanks move to take closest/farthest bait from non-tanks.
                var bossPos = world.PrimaryBoss.PosXZ;
                var anchor = bossPos;
                if (!_findClosest)
                {
                    var away = world.Player.PosXZ - bossPos;
                    var len = away.Length();
                    var dir = len > 0.1f ? away / len : new Vector2(0f, -1f);
                    anchor = world.Arena.CenterXZ + dir * 18f;
                }
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = anchor,
                    RadiusYalms = 3f,
                    TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                    Weight = 5f,
                    StartSec = world.NowSec,
                    EndSec = _endSec,
                    IsMandatory = true
                });
            }

            sink.SubmitCombatHint(new CombatHintSpec
            {
                Kind = CombatHintKind.TankBuster,
                SourceEntityId = _sourceEntityId,
                TargetEntityId = _targetEntityId,
                ActionOrStatusId = _findClosest ? AidSmashHere : AidSmashThere,
                TriggerAtSec = _endSec,
                Severity = 4,
                HintCode = _targetIsTank
                    ? "smash_tank_stack"
                    : (_findClosest ? "smash_here_tb" : "smash_there_tb"),
                TargetPartyMask = PartyBitMask.All8
            });
        }
    }

    private sealed class SporeAndSeedsComponent(EncounterModule module) : EncounterComponent(module)
    {
        private const int MaxCircles = 24;
        private const int MaxSeedCasts = 8;
        private const int MaxTendrils = 16;
        private const int MaxImpactStacks = 2;

        private readonly HazardSpec[] _circles = new HazardSpec[MaxCircles];
        private int _circleCount;

        private struct SeedEntry
        {
            public uint ActionId;
            public ulong CasterId;
            public ulong TargetId;
            public Vector2 PosXZ;
            public float StartSec;
            public float EndSec;
            public bool IsStack;
        }

        private readonly SeedEntry[] _seeds = new SeedEntry[MaxSeedCasts];
        private int _seedCount;

        private readonly HazardSpec[] _tendrilPreds = new HazardSpec[MaxTendrils];
        private int _tendrilPredCount;

        private readonly HazardSpec[] _tendrils = new HazardSpec[MaxTendrils];
        private int _tendrilCount;

        private readonly ulong[] _impactTargets = new ulong[MaxImpactStacks];
        private int _impactCount;
        private float _impactEndSec;
        private int _impactHits;
        private float _impactFirstHitSec;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            Array.Clear(_circles, 0, _circleCount);
            _circleCount = 0;
            Array.Clear(_seeds, 0, _seedCount);
            _seedCount = 0;
            Array.Clear(_tendrilPreds, 0, _tendrilPredCount);
            _tendrilPredCount = 0;
            Array.Clear(_tendrils, 0, _tendrilCount);
            _tendrilCount = 0;
            Array.Clear(_impactTargets, 0, _impactTargets.Length);
            _impactCount = 0;
            _impactEndSec = 0f;
            _impactHits = 0;
            _impactFirstHitSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidSporeSac);
            sink.RegisterOwnedActionId(AidPollen);
            sink.RegisterOwnedActionId(AidRootsOfEvil);
            sink.RegisterOwnedActionId(AidSinisterSeeds);
            sink.RegisterOwnedActionId(AidExplosion);
            sink.RegisterOwnedActionId(AidSporesplosion);
            sink.RegisterOwnedActionId(AidItCameFromTheDirt);
            sink.RegisterOwnedActionId(AidSinisterSeedsSpread);
            sink.RegisterOwnedActionId(AidStrangeSeeds);
            sink.RegisterOwnedActionId(AidKillerSeeds);
            sink.RegisterOwnedActionId(AidImpact);
            sink.RegisterOwnedActionId(AidTendrilsOfTerrorCross1);
            sink.RegisterOwnedActionId(AidTendrilsOfTerrorCross2);
            sink.RegisterOwnedActionId(AidTendrilsOfTerrorCross3);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var end = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f;

            switch (cast.ActionId)
            {
                case AidSporeSac:
                    AddCircle(origin, 8f, nowSec, end, caster.EntityId, cast.ActionId);
                    break;
                case AidPollen:
                    AddCircle(origin, 8f, nowSec, end, caster.EntityId, cast.ActionId);
                    break;
                case AidRootsOfEvil:
                    AddCircle(origin, 12f, nowSec, end, caster.EntityId, cast.ActionId);
                    break;
                case AidSinisterSeeds:
                    AddCircle(origin, 7f, nowSec, end, caster.EntityId, cast.ActionId);
                    break;
                case AidExplosion:
                    AddCircle(origin, 25f, nowSec, end, caster.EntityId, cast.ActionId);
                    break;
                case AidSporesplosion:
                    AddCircle(origin, 8f, nowSec, end, caster.EntityId, cast.ActionId);
                    break;
                case AidItCameFromTheDirt:
                    AddCircle(origin, 6f, nowSec, end, caster.EntityId, cast.ActionId);
                    break;
                case AidSinisterSeedsSpread:
                case AidStrangeSeeds:
                    AddSeed(cast.ActionId, caster.EntityId, cast.TargetEntityId, origin, nowSec, end, isStack: false);
                    break;
                case AidKillerSeeds:
                    AddSeed(cast.ActionId, caster.EntityId, cast.TargetEntityId, origin, nowSec, end, isStack: true);
                    break;
                case AidTendrilsOfTerrorCross1:
                case AidTendrilsOfTerrorCross2:
                case AidTendrilsOfTerrorCross3:
                    _tendrilPredCount = 0;
                    if (_tendrilCount < MaxTendrils)
                    {
                        _tendrils[_tendrilCount++] = HazardSpec.Cross(origin, cast.RotationRad, 60f, 2f, nowSec, end, ownerEntityId: caster.EntityId, id: cast.ActionId, actionId: cast.ActionId);
                    }
                    break;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidSporeSac:
                case AidPollen:
                case AidRootsOfEvil:
                case AidSinisterSeeds:
                case AidExplosion:
                case AidSporesplosion:
                case AidItCameFromTheDirt:
                    RemoveCircleByOwner(caster.EntityId, cast.ActionId);
                    break;
                case AidSinisterSeedsSpread:
                case AidStrangeSeeds:
                case AidKillerSeeds:
                {
                    var pos = caster.PosXZ;
                    var removed = false;
                    for (var i = _seedCount - 1; i >= 0; i--)
                    {
                        if (_seeds[i].CasterId == caster.EntityId && _seeds[i].ActionId == cast.ActionId)
                        {
                            pos = _seeds[i].PosXZ;
                            _seeds[i] = _seeds[--_seedCount];
                            removed = true;
                            break;
                        }
                    }

                    if (removed)
                    {
                        AddTendrilPrediction(pos, nowSec, nowSec + 4f);
                        if (cast.ActionId == AidSinisterSeedsSpread && _impactCount == 0)
                        {
                            _impactEndSec = nowSec + 4.6f;
                            _impactCount = -1;
                        }
                    }
                    break;
                }
                case AidTendrilsOfTerrorCross1:
                case AidTendrilsOfTerrorCross2:
                case AidTendrilsOfTerrorCross3:
                    for (var i = _tendrilCount - 1; i >= 0; i--)
                    {
                        if (_tendrils[i].OwnerEntityId == caster.EntityId)
                        {
                            _tendrils[i] = _tendrils[--_tendrilCount];
                            break;
                        }
                    }
                    break;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidImpact && _impactCount > 0)
            {
                if (_impactHits == 0)
                    _impactFirstHitSec = nowSec;
                _impactHits++;
                if (_impactHits >= 2)
                {
                    _impactCount = 0;
                    _impactHits = 0;
                    _impactFirstHitSec = 0f;
                    Array.Clear(_impactTargets, 0, _impactTargets.Length);
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = 0; i < _seedCount; i++)
            {
                if (world.TryFindActor(_seeds[i].TargetId, out var t))
                    _seeds[i].PosXZ = t.PosXZ;
            }

            if (_impactCount == -1)
            {
                var found = 0;
                var party = world.Party;
                for (var i = 0; i < party.Length && found < MaxImpactStacks; i++)
                {
                    if (party[i].IsAlive && party[i].Role == JobRole.Healer)
                        _impactTargets[found++] = party[i].EntityId;
                }
                _impactCount = found;
                _impactHits = 0;
                _impactFirstHitSec = 0f;
            }
            else if (_impactCount > 0 && _impactHits > 0 && world.NowSec > _impactFirstHitSec + 0.5f)
            {
                _impactCount = 0;
                _impactHits = 0;
                _impactFirstHitSec = 0f;
                Array.Clear(_impactTargets, 0, _impactTargets.Length);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var earliestExplosionEnd = float.MaxValue;
            for (var i = 0; i < _circleCount; i++)
            {
                if (_circles[i].ActionId == AidExplosion && _circles[i].EndSec < earliestExplosionEnd)
                    earliestExplosionEnd = _circles[i].EndSec;
            }

            for (var i = _circleCount - 1; i >= 0; i--)
            {
                if (world.NowSec > _circles[i].EndSec + 0.5f)
                {
                    _circles[i] = _circles[--_circleCount];
                    continue;
                }
                if (_circles[i].ActionId == AidExplosion)
                {
                    var isCurrent = _circles[i].EndSec <= earliestExplosionEnd + 0.5f;
                    var exp = _circles[i] with
                    {
                        Id = _circles[i].ActionId ^ ((uint)i << 20),
                        StartSec = isCurrent
                            ? MathF.Max(world.NowSec, _circles[i].EndSec - 3.0f)
                            : MathF.Max(world.NowSec, earliestExplosionEnd),
                        DangerWeight = 3.5f
                    };
                    if (isCurrent)
                        sink.SubmitHazard(in exp);
                    else
                        sink.SubmitFutureHazard(in exp);
                }
                else
                {
                    sink.SubmitHazard(in _circles[i]);
                }
            }

            var selfId = world.Player.EntityId;
            var selfSlot = world.PlayerSlot;
            Span<int> stackSeedIdx = stackalloc int[4];
            Span<PartyPosition> stackCarrierPos = stackalloc PartyPosition[4];
            var stackSeedCount = 0;
            var selfStackCarrierIdx = -1;
            var stackEndSec = 0f;

            for (var i = _seedCount - 1; i >= 0; i--)
            {
                ref readonly var s = ref _seeds[i];
                if (world.NowSec > s.EndSec + 0.5f)
                {
                    _seeds[i] = _seeds[--_seedCount];
                    continue;
                }

                if (!s.IsStack)
                {
                    if (s.TargetId == selfId)
                        continue;
                    var mask = PartyBitMask.All8;
                    if (world.TryFindPartySlot(s.TargetId, out var slot))
                        mask = mask.Without(slot);
                    sink.SubmitHazard(HazardSpec.Circle(
                        s.PosXZ, 6f, MathF.Max(world.NowSec, s.EndSec - 0.35f), s.EndSec,
                        HazardCertainty.AllyOwnedDynamic,
                        s.TargetId, s.ActionId ^ unchecked((uint)s.TargetId), targetPartyMask: mask, actionId: s.ActionId));
                }
                else if (stackSeedCount < 4)
                {
                    if (s.TargetId == selfId)
                        selfStackCarrierIdx = stackSeedCount;
                    var pos = PartyPosition.None;
                    if (world.TryFindActor(s.TargetId, out var carrier))
                        pos = carrier.PartyPosition;
                    stackSeedIdx[stackSeedCount] = i;
                    stackCarrierPos[stackSeedCount] = pos;
                    if (s.EndSec > stackEndSec)
                        stackEndSec = s.EndSec;
                    stackSeedCount++;
                }
            }

            // Killer Seeds: 4x 2-man partner stacks via single SlotAssignmentSpec (no SubmitGoal overwrite).
            if (stackSeedCount == 1)
            {
                ref readonly var sole = ref _seeds[stackSeedIdx[0]];
                if (sole.TargetId != selfId)
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.StackOnAlly,
                        TargetXZ = sole.PosXZ,
                        RadiusYalms = 5.5f,
                        TargetEntityId = sole.TargetId,
                        TargetPartyMask = PartyBitMask.All8,
                        Weight = 4.5f,
                        StartSec = world.NowSec,
                        EndSec = sole.EndSec,
                        IsMandatory = true
                    });
                }
            }
            else if (stackSeedCount >= 2)
            {
                var ksHazStart = MathF.Max(world.NowSec, stackEndSec - 0.35f);
                if (selfStackCarrierIdx >= 0)
                {
                    for (var k = 0; k < stackSeedCount; k++)
                    {
                        if (k == selfStackCarrierIdx)
                            continue;
                        ref readonly var other = ref _seeds[stackSeedIdx[k]];
                        sink.SubmitHazard(HazardSpec.Circle(
                            other.PosXZ, 6f, ksHazStart, other.EndSec,
                            HazardCertainty.AllyOwnedDynamic, other.TargetId, AidKillerSeeds ^ unchecked((uint)other.TargetId),
                            dangerWeight: 2.5f, actionId: AidKillerSeeds));
                    }
                }
                else
                {
                    var ksSlots = default(SlotCandidateBuffer8);
                    var ksAllowed = PartyBitMask.All8;
                    var selfPosBit = world.Player.PartyPosition != PartyPosition.None
                        ? world.Player.PartyPosition.ToMask()
                        : PartyPositionMask.None;
                    var myGroupIdx = -1;
                    var hasGrouping = false;
                    var groupMode = stackSeedCount >= 3 ? PartyGroupingMode.PartnerPairs : PartyGroupingMode.Auto;
                    byte perSlot = (byte)(stackSeedCount >= 3 ? 1 : 3);

                    for (var k = 0; k < stackSeedCount; k++)
                    {
                        ref readonly var s = ref _seeds[stackSeedIdx[k]];
                        if (world.TryFindPartySlot(s.TargetId, out var cSlot) && (uint)cSlot < 8u && cSlot != selfSlot)
                            ksAllowed = ksAllowed.Without(cSlot);

                        var resolved = PartyGroupHelper.TryResolveCarrierGroupMask(
                            groupMode, stackCarrierPos[..stackSeedCount], k, out var groupMask);
                        if (resolved)
                        {
                            hasGrouping = true;
                            if (selfPosBit != PartyPositionMask.None && (groupMask & selfPosBit) != PartyPositionMask.None)
                                myGroupIdx = k;
                        }

                        ksSlots[k] = new SlotCandidateSpec
                        {
                            SlotIndex = (byte)k,
                            AnchorXZ = s.PosXZ,
                            CoreRadiusYalms = 5.0f,
                            AllowedPositions = resolved ? groupMask : PartyPositionMask.All,
                            IsVitalSlot = true,
                            MinSoakers = perSlot,
                            MaxSoakers = perSlot
                        };
                    }

                    if (hasGrouping && myGroupIdx >= 0)
                    {
                        for (var k = 0; k < stackSeedCount; k++)
                        {
                            if (k == myGroupIdx)
                                continue;
                            ref readonly var other = ref _seeds[stackSeedIdx[k]];
                            sink.SubmitHazard(HazardSpec.Circle(
                                other.PosXZ, 6f, ksHazStart, other.EndSec,
                                HazardCertainty.AllyOwnedDynamic, other.TargetId, AidKillerSeeds ^ unchecked((uint)other.TargetId),
                                dangerWeight: 2.5f, actionId: AidKillerSeeds));
                        }
                    }

                    sink.SubmitSlotAssignment(new SlotAssignmentSpec
                    {
                        RuleId = AidKillerSeeds,
                        StageIndex = 0,
                        Mode = SlotAssignmentMode.RoleBalancedPairStack,
                        SlotCount = (byte)stackSeedCount,
                        Slots = ksSlots,
                        ResolveAtSec = stackEndSec,
                        AllowedPartyMask = ksAllowed
                    });
                }
            }

            for (var i = _tendrilPredCount - 1; i >= 0; i--)
            {
                if (world.NowSec > _tendrilPreds[i].EndSec + 0.5f)
                {
                    _tendrilPreds[i] = _tendrilPreds[--_tendrilPredCount];
                    continue;
                }
                sink.SubmitFutureHazard(in _tendrilPreds[i]);
            }

            for (var i = _tendrilCount - 1; i >= 0; i--)
            {
                if (world.NowSec > _tendrils[i].EndSec + 0.5f)
                {
                    _tendrils[i] = _tendrils[--_tendrilCount];
                    continue;
                }
                sink.SubmitHazard(in _tendrils[i]);
            }

            if (_impactCount > 0)
            {
                if (world.NowSec > _impactEndSec + 0.5f)
                {
                    _impactCount = 0;
                    _impactHits = 0;
                }
                else
                {
                    Span<ulong> validIds = stackalloc ulong[2];
                    Span<Vector2> validPos = stackalloc Vector2[2];
                    Span<PartyPosition> healerPositions = stackalloc PartyPosition[2];
                    var validCount = 0;
                    var selfCarrierIdx = -1;

                    for (var i = 0; i < _impactCount && validCount < 2; i++)
                    {
                        if (!world.TryFindActor(_impactTargets[i], out var healer) || !healer.IsAlive)
                            continue;
                        if (healer.EntityId == selfId)
                            selfCarrierIdx = validCount;
                        validIds[validCount] = healer.EntityId;
                        validPos[validCount] = healer.PosXZ;
                        healerPositions[validCount] = healer.PartyPosition;
                        validCount++;
                    }

                    if (validCount > 0)
                    {
                        var impHazStart = MathF.Max(world.NowSec, _impactEndSec - 0.35f);
                        if (selfCarrierIdx >= 0)
                        {
                            if (validCount == 2)
                            {
                                var otherIdx = 1 - selfCarrierIdx;
                                sink.SubmitHazard(HazardSpec.Circle(
                                    validPos[otherIdx], 6f, impHazStart, _impactEndSec,
                                    HazardCertainty.AllyOwnedDynamic, validIds[otherIdx], AidImpact ^ unchecked((uint)validIds[otherIdx]),
                                    dangerWeight: 2.5f, actionId: AidImpact));
                            }
                        }
                        else if (validCount == 1)
                        {
                            sink.SubmitGoal(new GoalHintSpec
                            {
                                Kind = GoalHintKind.StackOnAlly,
                                TargetXZ = validPos[0],
                                RadiusYalms = 5.5f,
                                TargetEntityId = validIds[0],
                                TargetPartyMask = PartyBitMask.All8,
                                Weight = 4.5f,
                                StartSec = world.NowSec,
                                EndSec = _impactEndSec,
                                IsMandatory = true
                            });
                        }
                        else
                        {
                            var slots = default(SlotCandidateBuffer8);
                            var slotAllowed = PartyBitMask.All8;
                            var selfPosBit = world.Player.PartyPosition != PartyPosition.None
                                ? world.Player.PartyPosition.ToMask()
                                : PartyPositionMask.None;
                            var myGroupIdx = -1;
                            var hasGrouping = false;

                            for (var k = 0; k < validCount; k++)
                            {
                                if (world.TryFindPartySlot(validIds[k], out var cSlot) && (uint)cSlot < 8u && cSlot != selfSlot)
                                    slotAllowed = slotAllowed.Without(cSlot);

                                var resolved = PartyGroupHelper.TryResolveCarrierGroupMask(
                                    PartyGroupingMode.LightParty, healerPositions[..validCount], k, out var lpMask);
                                if (resolved)
                                {
                                    hasGrouping = true;
                                    if (selfPosBit != PartyPositionMask.None && (lpMask & selfPosBit) != PartyPositionMask.None)
                                        myGroupIdx = k;
                                }

                                slots[k] = new SlotCandidateSpec
                                {
                                    SlotIndex = (byte)k,
                                    AnchorXZ = validPos[k],
                                    CoreRadiusYalms = 5.0f,
                                    PairGroupId = (byte)(k + 1),
                                    AllowedPositions = resolved ? lpMask : PartyPositionMask.All,
                                    IsVitalSlot = true,
                                    MinSoakers = 3,
                                    MaxSoakers = 3
                                };
                            }

                            if (hasGrouping && myGroupIdx >= 0)
                            {
                                var otherIdx = 1 - myGroupIdx;
                                sink.SubmitHazard(HazardSpec.Circle(
                                    validPos[otherIdx], 6f, impHazStart, _impactEndSec,
                                    HazardCertainty.AllyOwnedDynamic, validIds[otherIdx], AidImpact ^ unchecked((uint)validIds[otherIdx]),
                                    dangerWeight: 2.5f, actionId: AidImpact));
                            }

                            sink.SubmitSlotAssignment(new SlotAssignmentSpec
                            {
                                RuleId = AidImpact,
                                StageIndex = 0,
                                Mode = SlotAssignmentMode.RoleBalancedPairStack,
                                SlotCount = (byte)validCount,
                                Slots = slots,
                                ResolveAtSec = _impactEndSec,
                                AllowedPartyMask = slotAllowed
                            });
                        }
                    }
                }
            }
        }

        private void AddCircle(Vector2 origin, float radius, float startSec, float endSec, ulong ownerId, uint actionId)
        {
            if (_circleCount < MaxCircles)
                _circles[_circleCount++] = HazardSpec.Circle(origin, radius, startSec, endSec, ownerEntityId: ownerId, id: actionId, actionId: actionId);
        }

        private void RemoveCircleByOwner(ulong ownerId, uint actionId)
        {
            for (var i = _circleCount - 1; i >= 0; i--)
            {
                if (_circles[i].OwnerEntityId == ownerId && _circles[i].Id == actionId)
                    _circles[i] = _circles[--_circleCount];
            }
        }

        private void AddSeed(uint actionId, ulong casterId, ulong targetId, Vector2 pos, float startSec, float endSec, bool isStack)
        {
            if (_seedCount < MaxSeedCasts)
            {
                _seeds[_seedCount++] = new SeedEntry
                {
                    ActionId = actionId,
                    CasterId = casterId,
                    TargetId = targetId,
                    PosXZ = pos,
                    StartSec = startSec,
                    EndSec = endSec,
                    IsStack = isStack
                };
            }
        }

        private void AddTendrilPrediction(Vector2 pos, float startSec, float endSec)
        {
            if (_tendrilPredCount + 2 <= MaxTendrils)
            {
                _tendrilPreds[_tendrilPredCount++] = HazardSpec.Cross(pos, 0f, 60f, 2f, startSec, endSec, HazardCertainty.DeterministicStatic, id: AidTendrilsOfTerrorCross1, actionId: AidTendrilsOfTerrorCross1);
                _tendrilPreds[_tendrilPredCount++] = HazardSpec.Cross(pos, 45f * DegToRad, 60f, 2f, startSec, endSec, HazardCertainty.DeterministicStatic, id: AidTendrilsOfTerrorCross1, actionId: AidTendrilsOfTerrorCross1);
            }
        }
    }

    private sealed class AddPhaseAndLosComponent(EncounterModule module) : EncounterComponent(module)
    {
        private const int MaxAddCasts = 4;

        private readonly HazardSpec[] _addHazards = new HazardSpec[MaxAddCasts];
        private int _addHazardCount;
        private bool _losActive;
        private Vector2 _losOriginXZ;
        private ulong _losOwnerId;
        private float _losStartSec;
        private float _losEndSec;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            Array.Clear(_addHazards, 0, _addHazardCount);
            _addHazardCount = 0;
            _losActive = false;
            _losOriginXZ = P1CenterXZ;
            _losOwnerId = 0UL;
            _losStartSec = 0f;
            _losEndSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidCrossingCrosswinds);
            sink.RegisterOwnedActionId(AidWindingWildwinds);
            sink.RegisterOwnedActionId(AidQuarrySwamp);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var end = cast.EndSec > nowSec ? cast.EndSec : nowSec + 7f;

            switch (cast.ActionId)
            {
                case AidCrossingCrosswinds:
                    if (_addHazardCount < MaxAddCasts)
                        _addHazards[_addHazardCount++] = HazardSpec.Cross(origin, cast.RotationRad, 50f, 5f, nowSec, end, ownerEntityId: caster.EntityId, id: AidCrossingCrosswinds, actionId: AidCrossingCrosswinds);
                    break;
                case AidWindingWildwinds:
                    if (_addHazardCount < MaxAddCasts)
                        _addHazards[_addHazardCount++] = HazardSpec.Donut(origin, 5f, 60f, nowSec, end, ownerEntityId: caster.EntityId, id: AidWindingWildwinds, actionId: AidWindingWildwinds);
                    break;
                case AidQuarrySwamp:
                    _losActive = true;
                    _losOriginXZ = origin;
                    _losOwnerId = caster.EntityId;
                    _losStartSec = nowSec;
                    _losEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f;
                    break;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidCrossingCrosswinds || cast.ActionId == AidWindingWildwinds)
            {
                for (var i = _addHazardCount - 1; i >= 0; i--)
                {
                    if (_addHazards[i].OwnerEntityId == caster.EntityId && _addHazards[i].Id == cast.ActionId)
                        _addHazards[i] = _addHazards[--_addHazardCount];
                }
            }
            else if (cast.ActionId == AidQuarrySwamp)
            {
                _losActive = false;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var actors = world.Actors;
            for (var i = 0; i < actors.Length; i++)
            {
                var a = actors[i];
                if (a.DataId != OidBloomingAbomination || !a.IsAlive)
                    continue;
                sink.SubmitPriorityTarget(new PriorityTargetSpec
                {
                    EntityId = a.EntityId,
                    DataId = a.DataId,
                    Kind = PriorityTargetKind.FocusAdd,
                    Priority = 80,
                    ReasonCode = "blooming_add"
                });
            }

            for (var i = _addHazardCount - 1; i >= 0; i--)
            {
                ref readonly var h = ref _addHazards[i];
                if (world.NowSec > h.EndSec + 0.5f)
                {
                    _addHazards[i] = _addHazards[--_addHazardCount];
                    continue;
                }
                sink.SubmitHazard(in h);
                var isDonut = h.Id == AidWindingWildwinds;
                sink.SubmitPriorityTarget(new PriorityTargetSpec
                {
                    EntityId = h.OwnerEntityId,
                    DataId = OidBloomingAbomination,
                    Kind = PriorityTargetKind.Interrupt,
                    Priority = isDonut ? 100 : 90,
                    ReasonCode = isDonut ? "interrupt_donut_add" : "interrupt_cross_add"
                });
            }

            if (_losActive)
            {
                if (world.NowSec > _losEndSec + 0.5f)
                {
                    _losActive = false;
                    return;
                }

                var blockers = default(LineOfSightBlockerBuffer16);
                var count = 0;
                for (var i = 0; i < actors.Length && count < LineOfSightShelterSpec.MaxBlockers; i++)
                {
                    var a = actors[i];
                    if (a.DataId != OidBloomingAbomination)
                        continue;
                    blockers[count++] = new LineOfSightBlocker(a.PosXZ, a.HitboxRadius > 0.5f ? a.HitboxRadius : 3.4f);
                }

                if (count > 0)
                {
                    var origin = world.TryFindActor(_losOwnerId, out var boss) ? boss.PosXZ : _losOriginXZ;
                    sink.SubmitLineOfSightShelter(new LineOfSightShelterSpec
                    {
                        Id = AidQuarrySwamp,
                        Mode = LineOfSightMode.Radial,
                        OriginXZ = origin,
                        MaxRangeYalms = 60f,
                        StartSec = _losStartSec,
                        EndSec = _losEndSec,
                        SafeInsideHitbox = false,
                        BlockersImpassable = false,
                        DangerWeight = 5f,
                        OwnerEntityId = _losOwnerId,
                        TargetPartyMask = PartyBitMask.All8,
                        Blockers = blockers,
                        BlockerCount = (byte)count
                    });
                }
            }
        }
    }

    private sealed class PulpSmashAndUnpottedComponent(EncounterModule module) : EncounterComponent(module)
    {
        private bool _pulpActive;
        private ulong _pulpTargetId;
        private Vector2 _pulpPos;
        private float _pulpEndSec;

        private bool _unpottedActive;
        private float _unpottedStartSec;
        private float _unpottedEndSec;
        private int _unpottedHits;
        private float _unpottedFirstHitSec;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            _pulpActive = false;
            _pulpTargetId = 0UL;
            _pulpPos = default;
            _pulpEndSec = 0f;
            _unpottedActive = false;
            _unpottedStartSec = 0f;
            _unpottedEndSec = 0f;
            _unpottedHits = 0;
            _unpottedFirstHitSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedHeadmarkerId(IconPulpSmash);
            sink.RegisterOwnedActionId(AidPulpSmash);
            sink.RegisterOwnedActionId(AidTheUnpotted);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId != IconPulpSmash)
                return;

            var tid = EncounterWorldView.ResolveIconTargetEntityId(in actor, targetEntityId);
            if (tid == 0UL)
                return;
            _pulpActive = true;
            _pulpTargetId = tid;
            _pulpPos = actor.PosXZ;
            _pulpEndSec = nowSec + 5.1f;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidItCameFromTheDirt)
                return;

            _unpottedActive = true;
            _unpottedHits = 0;
            _unpottedFirstHitSec = 0f;
            _unpottedStartSec = nowSec;
            _unpottedEndSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 2f) + 0.1f;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidPulpSmash)
            {
                _pulpActive = false;
            }
            else if (cast.ActionId == AidTheUnpotted && _unpottedActive)
            {
                if (_unpottedHits == 0)
                    _unpottedFirstHitSec = nowSec;
                _unpottedHits++;
                if (_unpottedHits >= 8)
                {
                    _unpottedActive = false;
                    _unpottedHits = 0;
                    _unpottedFirstHitSec = 0f;
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_pulpActive && world.TryFindActor(_pulpTargetId, out var t))
                _pulpPos = t.PosXZ;
            if (_unpottedActive && _unpottedHits > 0 && world.NowSec > _unpottedFirstHitSec + 0.5f)
            {
                _unpottedActive = false;
                _unpottedHits = 0;
                _unpottedFirstHitSec = 0f;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_pulpActive)
            {
                if (world.NowSec > _pulpEndSec + 0.5f)
                {
                    _pulpActive = false;
                }
                else if (world.Player.EntityId != _pulpTargetId)
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.StackOnAlly,
                        TargetXZ = _pulpPos,
                        RadiusYalms = 5.5f,
                        TargetEntityId = _pulpTargetId,
                        TargetPartyMask = PartyBitMask.All8,
                        Weight = 4.5f,
                        StartSec = world.NowSec,
                        EndSec = _pulpEndSec,
                        IsMandatory = true
                    });
                }
            }

            if (_unpottedActive)
            {
                if (world.NowSec > _unpottedEndSec + 0.5f)
                {
                    _unpottedActive = false;
                }
                else
                {
                    var origin = world.HasPrimaryBoss ? world.PrimaryBoss.PosXZ : P1CenterXZ;
                    var hazStart = MathF.Max(world.NowSec, _unpottedEndSec - 0.35f);
                    var party = world.Party;
                    for (var i = 0; i < party.Length; i++)
                    {
                        var p = party[i];
                        if (!p.IsAlive || p.EntityId == world.Player.EntityId)
                            continue;
                        var slot = p.PartySlot >= 0 ? p.PartySlot : i;
                        var dir = p.PosXZ - origin;
                        if (dir.LengthSquared() < 0.01f)
                            continue;
                        var facing = MechanicsMath.FacingFromDirection(dir);
                        sink.SubmitHazard(HazardSpec.Cone(
                            origin,
                            facing,
                            60f,
                            15f * DegToRad,
                            hazStart,
                            _unpottedEndSec,
                            HazardCertainty.AllyOwnedDynamic,
                            p.EntityId,
                            AidTheUnpotted ^ unchecked((uint)p.EntityId),
                            targetPartyMask: PartyBitMask.All8.Without(slot), actionId: AidTheUnpotted));
                    }
                }
            }
        }
    }

    private sealed class ThornsAndBlinkComponent(EncounterModule module) : EncounterComponent(module)
    {
        private const int MaxTethers = 8;

        private struct ThornEntry
        {
            public ulong SourceId;
            public ulong TargetId;
            public uint TetherId;
            public float StartSec;
        }

        private readonly ThornEntry[] _tethers = new ThornEntry[MaxTethers];
        private int _tetherCount;

        private bool _blinkActive;
        private ulong _blinkTargetId;
        private Vector2 _blinkPos;
        private float _blinkStartSec;
        private float _blinkEndSec;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            Array.Clear(_tethers, 0, _tetherCount);
            _tetherCount = 0;
            _blinkActive = false;
            _blinkTargetId = 0UL;
            _blinkPos = default;
            _blinkStartSec = 0f;
            _blinkEndSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedHeadmarkerId(IconAbominableBlink);
            sink.RegisterOwnedActionId(AidAbominableBlink);
            sink.RegisterOwnedTetherId(TetherThornsTank);
            sink.RegisterOwnedTetherId(TetherThornsNonTank);
            sink.RegisterOwnedTetherId(TetherThornsTakeable);
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId != TetherThornsTank && tether.TetherId != TetherThornsNonTank && tether.TetherId != TetherThornsTakeable)
                return;

            for (var i = 0; i < _tetherCount; i++)
            {
                if (_tethers[i].SourceId == source.EntityId && _tethers[i].TargetId == tether.TargetEntityId)
                    return;
            }
            if (_tetherCount < MaxTethers)
            {
                _tethers[_tetherCount++] = new ThornEntry
                {
                    SourceId = source.EntityId,
                    TargetId = tether.TargetEntityId,
                    TetherId = tether.TetherId,
                    StartSec = nowSec
                };
            }
        }

        public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId != 0u && tether.TetherId != TetherThornsTank && tether.TetherId != TetherThornsNonTank && tether.TetherId != TetherThornsTakeable)
                return;

            for (var i = _tetherCount - 1; i >= 0; i--)
            {
                var match = _tethers[i].SourceId == source.EntityId && (tether.TargetEntityId == 0UL || _tethers[i].TargetId == tether.TargetEntityId);
                var reverseMatch = tether.TargetEntityId != 0UL && _tethers[i].SourceId == tether.TargetEntityId && _tethers[i].TargetId == source.EntityId;
                if (match || reverseMatch)
                    _tethers[i] = _tethers[--_tetherCount];
            }
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId != IconAbominableBlink)
                return;

            var tid = EncounterWorldView.ResolveIconTargetEntityId(in actor, targetEntityId);
            if (tid == 0UL)
                return;
            _blinkActive = true;
            _blinkTargetId = tid;
            _blinkPos = actor.PosXZ;
            _blinkStartSec = nowSec;
            _blinkEndSec = nowSec + 6.4f;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidAbominableBlink)
                _blinkActive = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_blinkActive && world.TryFindActor(_blinkTargetId, out var t))
                _blinkPos = t.PosXZ;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var selfId = world.Player.EntityId;
            for (var i = 0; i < _tetherCount; i++)
            {
                ref readonly var e = ref _tethers[i];
                var partnerId = 0UL;
                if (e.TargetId == selfId)
                    partnerId = e.SourceId;
                else if (e.SourceId == selfId)
                    partnerId = e.TargetId;

                if (partnerId != 0UL && world.TryFindActor(partnerId, out var partner))
                {
                    sink.SubmitCoupledBand(new CoupledBandSpec
                    {
                        RuleId = e.TetherId,
                        Kind = CoupledBandKind.PairDistanceBand,
                        PartnerEntityId = partnerId,
                        AnchorXZ = partner.PosXZ,
                        MinDistanceYalms = 0f,
                        MaxDistanceYalms = 15f,
                        StartSec = e.StartSec,
                        EndSec = world.NowSec + 10f,
                        Weight = 2f,
                        IsContinuous = true
                    });
                }

                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.TankBuster,
                    SourceEntityId = e.SourceId,
                    TargetEntityId = e.TargetId,
                    ActionOrStatusId = e.TetherId,
                    TriggerAtSec = world.NowSec + 1f,
                    Severity = 3,
                    HintCode = "thorns_of_death"
                });
            }

            if (_blinkActive)
            {
                if (world.NowSec > _blinkEndSec + 0.5f)
                {
                    _blinkActive = false;
                    return;
                }

                var isTarget = world.Player.EntityId == _blinkTargetId;
                if (isTarget)
                {
                    // Guide marked Tank to the far bridge corner away from party centroid (never blanket the arena).
                    var partySum = Vector2.Zero;
                    var partyCount = 0;
                    var party = world.Party;
                    for (var i = 0; i < party.Length; i++)
                    {
                        if (!party[i].IsAlive || party[i].EntityId == selfId)
                            continue;
                        partySum += party[i].PosXZ;
                        partyCount++;
                    }
                    var center = world.Arena.CenterXZ;
                    var avgPos = partyCount > 0 ? partySum / partyCount : center;
                    var signZ = avgPos.Y <= center.Y ? 1f : -1f;
                    var signX = world.Player.PosXZ.X >= center.X ? 1f : -1f;
                    var halfW = MathF.Max(4f, world.Arena.HalfWidthOrRadius - 2f);
                    var halfL = MathF.Max(4f, (world.Arena.HalfLength > 1f ? world.Arena.HalfLength : world.Arena.HalfWidthOrRadius) - 2.5f);
                    var farCorner = new Vector2(center.X + signX * halfW, center.Y + signZ * halfL);
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = farCorner,
                        RadiusYalms = 3f,
                        TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                        Weight = 6f,
                        StartSec = world.NowSec,
                        EndSec = _blinkEndSec,
                        IsMandatory = true
                    });
                }
                else
                {
                    var mask = PartyBitMask.All8;
                    if (world.TryFindPartySlot(_blinkTargetId, out var slot))
                        mask = mask.Without(slot);
                    sink.SubmitHazard(HazardSpec.Circle(
                        _blinkPos,
                        24f,
                        MathF.Max(world.NowSec, _blinkEndSec - 0.35f),
                        _blinkEndSec,
                        HazardCertainty.AllyOwnedDynamic,
                        _blinkTargetId,
                        AidAbominableBlink,
                        targetPartyMask: mask, actionId: AidAbominableBlink));
                }
            }
        }
    }
}
